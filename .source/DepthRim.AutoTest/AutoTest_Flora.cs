using System.Collections.Generic;
using System.IO;
using System.Linq;
using DepthRim;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 海底植物與珊瑚的貼圖（Textures/Things/Plant/DepthRim，由 .source/Art/Flora 產生）：每種擺兩株在海床上截圖
    /// （Screenshots\DepthRim_Flora_all.png），旁邊站一個人比大小。
    /// 接著每個海洋生態區各生成一張地圖，檢查自然生成的物種、密度與能不能存活，三種代表性的地圖截圖（DepthRim_Flora_<生態區>.png）。
    /// </summary>
    public static partial class AutoTest
    {
        /// <summary>貼圖資料夾與展示大小（格）。</summary>
        private static readonly (string name, float size)[] FloraShown =
        {
            ("Kelp", 1.9f), ("Seagrass", 1f), ("RedAlgae", 1f), ("SeaGrapes", 1f), ("StaghornCoral", 1.2f), ("BrainCoral", 1.1f),
            ("TableCoral", 1.7f), ("SeaFan", 1.5f), ("TubeSponge", 1.2f), ("GiantClam", 1.3f), ("SeaAnemone", 1f),
            ("BubblegumCoral", 1.7f), ("IvoryCoral", 1.2f), ("BambooCoral", 1.6f), ("VaseSponge", 1.6f), ("PolarSoftCoral", 1.1f), ("SeaPen", 1.6f),
            ("SeaLily", 1.7f), ("Xenophyophore", 0.9f), ("TubeWorm", 1.7f), ("VentMussels", 1f), ("BacterialMat", 1.1f),
        };

        private static IntVec3 floraCenter;

        /// <summary>真的 Def，只把展示大小固定住（複製一份，不動遊戲裡的 Def）。</summary>
        private static ThingDef FloraDef(string name, float size)
        {
            ThingDef def = (ThingDef)Gen.MemberwiseClone(FloraReal(name));
            def.plant = (PlantProperties)Gen.MemberwiseClone(def.plant);
            def.plant.visualSizeRange = new FloatRange(size, size);
            return def;
        }

        private static ThingDef FloraReal(string name) => DefDatabase<ThingDef>.GetNamed(name == "SeaGrapes" ? "DepthRim_Plant_SeaGrapes" : "DepthRim_" + name, false);

        private static void FloraPlace()
        {
            Section("Seabed plants and corals: pictures");
            foreach ((string name, float _) in FloraShown)
            {
                int count = ContentFinder<Texture2D>.GetAllInFolder("Things/Plant/DepthRim/" + name).Count();
                Check(count >= 3, name + " pictures load", count.ToString());
                ThingDef def = FloraReal(name);
                Check(def != null && def.graphicData.texPath == "Things/Plant/DepthRim/" + name && UnderwaterPlanting.IsAquatic(def), name + " has a Def with its own pictures and grows under water");
                Check(def != null && !def.label.NullOrEmpty() && def.label != def.defName && def.label.Any(ch => ch > 0x2E80), name + " is translated", def?.label);
            }

            Map map = StartMap_;
            IntVec3 near = map.mapPawns.FreeColonistsSpawned.First().Position;
            CellRect Area(IntVec3 c) => new CellRect(c.x - 12, c.z - 7, 25, 15);
            floraCenter = map.AllCells.Where(c => Area(c).InBounds(map) && Area(c).Cells.All(x => !x.Roofed(map) && x.GetEdifice(map) == null && x.GetTerrain(map).passability != Traversability.Impassable))
                .OrderBy(c => c.DistanceToSquared(near)).FirstOrFallback(IntVec3.Invalid);
            Check(floraCenter.IsValid, "found open seabed for the display");
            if (!floraCenter.IsValid)
            {
                return;
            }
            foreach (Thing old in Area(floraCenter).Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.destroyable && !(t is Pawn)).Distinct().ToList())
            {
                old.Destroy();
            }
            foreach (IntVec3 c in Area(floraCenter))
            {
                map.fogGrid.Unfog(c);
            }
            for (int i = 0; i < FloraShown.Length; i++)
            {
                ThingDef def = FloraDef(FloraShown[i].name, FloraShown[i].size);
                for (int k = 0; k < 2; k++)      // 每種並排兩株
                {
                    Plant plant = (Plant)ThingMaker.MakeThing(def);
                    plant.Growth = 1f;
                    GenSpawn.Spawn(plant, floraCenter + new IntVec3(-11 + i % 6 * 4 + k * 2, 0, 6 - i / 6 * 4), map, WipeMode.Vanish);
                }
            }
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true));
            GenSpawn.Spawn(pawn, floraCenter + new IntVec3(9, 0, -6), map);
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            Current.Game.CurrentMap = map;
            Find.CameraDriver.SetRootPosAndSize(floraCenter.ToVector3Shifted(), 9f);
            waitFrames = 60;
        }

        private static void FloraShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Flora_all");
            waitFrames = 20;
        }

        // ================ 自然生成 ================

        private static readonly string[] FloraViews = { "DepthRim_ShallowReef", "DepthRim_KelpForest", "DepthRim_DeepReef", "DepthRim_HydrothermalField" };
        private static readonly List<Map> floraMaps = new List<Map>();

        private static void FloraWild()
        {
            Section("Seabed plants and corals: natural growth");
            HashSet<ThingDef> everywhere = new HashSet<ThingDef>();
            PlanetLayer ocean = Find.WorldGrid.FirstLayerOfDef(DepthRimDefOf.DepthRim_Ocean);
            foreach (BiomeDef biome in DefDatabase<BiomeDef>.AllDefs.Where(b => b.HasModExtension<WaterMapExtension>() && b.AllWildPlants.Any()))
            {
                Tile found = ocean.Tiles.Where(x => x.PrimaryBiome == biome && Find.WorldObjects.MapParentAt(x.tile) == null)
                    .FirstOrDefault();
                if (found == null)
                {
                    Info(biome.defName + ": not in this world, skipped");
                    continue;
                }
                MapParent site = (MapParent)WorldObjectMaker.MakeWorldObject(DepthRimDefOf.DepthRim_OceanSite);
                site.Tile = found.tile;
                site.SetFaction(Faction.OfPlayer);
                Find.WorldObjects.Add(site);
                Map map = GetOrGenerateMapUtility.GetOrGenerateMap(found.tile, new IntVec3(100, 1, 100), site.def);
                List<Plant> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.Plant).OfType<Plant>().ToList();
                int open = map.AllCells.Count(c => c.GetEdifice(map) == null && map.fertilityGrid.FertilityAt(c) > 0f);
                string made = plants.GroupBy(p => p.def.defName).OrderByDescending(g => g.Count()).Select(g => g.Key.Replace("DepthRim_", "") + " " + g.Count()).ToCommaList();
                float cover = plants.Count / (float)System.Math.Max(1, open);
                Check(plants.Count >= 10 && cover < 0.6f, biome.defName + " grows its plants", (cover * 100f).ToString("0.0") + "% of " + open + " open cells, " + map.mapTemperature.OutdoorTemp.ToString("0") + "C: " + made);
                Check(plants.All(p => biome.AllWildPlants.Contains(p.def)), biome.defName + " has nothing foreign");
                Check(plants.All(p => p.GrowthRate > 0f || p.LifeStage == PlantLifeStage.Mature || !p.def.defName.StartsWith("DepthRim_")), biome.defName + ": all of them can grow here",
                    plants.Where(p => p.GrowthRate <= 0f && p.LifeStage != PlantLifeStage.Mature).Select(p => p.def.defName).Distinct().ToCommaList());
                everywhere.AddRange(plants.Select(p => p.def));
                if (FloraViews.Contains(biome.defName))
                {
                    floraMaps.Add(map);
                    continue;
                }
                Current.Game.DeinitAndRemoveMap(map, false);
                site.Destroy();
            }
            foreach ((string name, float _) in FloraShown.Where(x => x.name != "SeaGrapes"))
            {
                Check(everywhere.Contains(FloraReal(name)), name + " grew somewhere");
            }
            waitFrames = 30;
        }

        /// <summary>看下一張留下來的地圖：鏡頭對準植物最密的地方。</summary>
        private static void FloraWildView()
        {
            if (floraMaps.Count == 0)
            {
                return;
            }
            Map map = floraMaps[0];
            map.fogGrid.ClearAllFog();
            List<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.Plant).ToList();
            IntVec3 best = plants.Where(p => p.Position.DistanceToEdge(map) > 14).DefaultIfEmpty(plants[0])
                .MaxBy(p => plants.Where(q => q.Position.InHorDistOf(p.Position, 9f)).Select(q => q.def).Distinct().Count() * 100 + plants.Count(q => q.Position.InHorDistOf(p.Position, 9f))).Position;
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            Current.Game.CurrentMap = map;
            // 海底沒有天光：放幾個會發光的東西，截圖才看得清楚
            foreach (IntVec3 offset in new[] { new IntVec3(-9, 0, 4), new IntVec3(-3, 0, -4), new IntVec3(3, 0, 4), new IntVec3(9, 0, -4), new IntVec3(-14, 0, -4), new IntVec3(14, 0, 4) })
            {
                if (CellFinder.TryFindRandomCellNear(best + offset, map, 3, c => c.Standable(map) && c.GetPlant(map) == null, out IntVec3 cell))
                {
                    GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("GlowPod"), cell, map);
                }
            }
            Find.CameraDriver.SetRootPosAndSize(best.ToVector3Shifted(), 11f);
            waitFrames = 60;
        }

        private static void FloraWildShot()
        {
            if (floraMaps.Count == 0)
            {
                return;
            }
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Flora_" + floraMaps[0].Biome.defName.Replace("DepthRim_", ""));
            floraMaps.RemoveAt(0);
            waitFrames = 20;
        }

        private static void FloraCleanup()
        {
            Current.Game.CurrentMap = StartMap_;
            foreach (Map map in Find.Maps.Where(m => FloraViews.Contains(m.Biome.defName) && m != StartMap_ && m.Parent is WorldObject_OceanSite).ToList())
            {
                MapParent site = map.Parent;
                Current.Game.DeinitAndRemoveMap(map, false);
                site.Destroy();
            }
            waitFrames = 20;
        }
    }
}
