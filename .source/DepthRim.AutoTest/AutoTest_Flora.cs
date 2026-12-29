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
        private static int floraHullWalls;

        /// <summary>展示場：兩段展示（單株、複合礁）共用，會清空。選地時外面再留 <see cref="ShowMargin"/> 格，才不會拆到緊鄰的船殼。</summary>
        private static CellRect ShowArea(IntVec3 c) => new CellRect(c.x - 14, c.z - 9, 29, 19);
        private const int ShowMargin = 3;

        private static int HullWalls(Map map) => map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("DepthRim_PressureHullWall")).Count;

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
            floraHullWalls = HullWalls(map);
            CellRect Area(IntVec3 c) => ShowArea(c).ExpandedBy(ShowMargin);
            floraCenter = map.AllCells.Where(c => Area(c).InBounds(map) && Area(c).Cells.All(x => !x.Roofed(map) && x.GetEdifice(map) == null && x.GetTerrain(map).passability != Traversability.Impassable))
                .OrderBy(c => c.DistanceToSquared(near)).FirstOrFallback(IntVec3.Invalid);
            Check(floraCenter.IsValid, "found open seabed for the display");
            if (!floraCenter.IsValid)
            {
                return;
            }
            foreach (Thing old in ShowArea(floraCenter).Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.destroyable && !(t is Pawn)).Distinct().ToList())
            {
                old.Destroy();
            }
            foreach (IntVec3 c in ShowArea(floraCenter))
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

        // ================ 複合珊瑚礁與上色 ================

        private static readonly string[] ReefNames = { "DR_ReefStaghorn", "DR_ReefBrain", "DR_ReefIvory", "DR_ReefTable", "DR_ReefGarden", "DR_ReefMound" };
        private static readonly List<Thing> reefThings = new List<Thing>();
        private static CellRect reefArea;

        /// <summary>每種礁三座排開，下面兩列是單株珊瑚；檢查遮罩、兩色上色與採樣器。</summary>
        private static void ReefPlace()
        {
            Section("Compound coral reefs and coral colours");
            Map map = StartMap_;
            reefArea = ShowArea(floraCenter);
            foreach (Thing old in reefArea.Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.destroyable && !(t is Pawn)).Distinct().ToList())
            {
                old.Destroy();
            }
            foreach (IntVec3 c in reefArea)
            {
                map.fogGrid.Unfog(c);
            }
            CompProperties_SeafloorSampler sampler = DefDatabase<ThingDef>.GetNamed("DR_SeafloorSampler").GetCompProperties<CompProperties_SeafloorSampler>();
            for (int i = 0; i < ReefNames.Length; i++)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed(ReefNames[i], false);
                Check(def != null && def.label.Any(ch => ch > 0x2E80), ReefNames[i] + " exists and is translated", def?.label);
                if (def == null)
                {
                    continue;
                }
                Graphic_Random graphic = def.graphicData.Graphic as Graphic_Random;
                Check(graphic != null && graphic.SubGraphicsCount == 3, def.defName + " has 3 pictures");
                Check(graphic != null && Enumerable.Range(0, 3).All(k => graphic.SubGraphicAtIndex(k).MatSingle.GetMaskTexture() != null), def.defName + " pictures have masks");
                Graphic_Random rock = def.GetModExtension<CoralColorExtension>()?.rock?.Graphic as Graphic_Random;
                Check(rock != null && rock.SubGraphicsCount == 3 && rock.Shader == ShaderDatabase.Transparent, def.defName + " has a rock that fades into the ground");
                Check(sampler.SourceFor(def)?.totalPoints > 0f, def.defName + " is a research source", sampler.SourceFor(def)?.totalPoints.ToString());
                for (int k = 0; k < 3; k++)
                {
                    IntVec3 c = floraCenter + new IntVec3(-12 + (i % 3) * 9 + k * 3 + (i % 3 == 0 ? 0 : 1), 0, i < 3 ? 6 : 1);
                    Thing reef = GenSpawn.Spawn(def, c, map, WipeMode.Vanish);
                    reef.overrideGraphicIndex = k;
                    reefThings.Add(reef);
                }
            }
            List<Thing> made = Enumerable.Range(0, 30).Select(k => ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("DR_ReefGarden"))).ToList();
            Check(made.Select(t => t.DrawColor.ToString() + t.DrawColorTwo).Distinct().Count() == 3, "Reefs of one kind come in 3 colour pairs");
            Check(made.All(t => t.Graphic.Color.IndistinguishableFrom(t.DrawColor) && t.Graphic.ColorTwo.IndistinguishableFrom(t.DrawColorTwo)), "Both colours reach the picture");

            string[] corals = { "StaghornCoral", "BrainCoral", "TableCoral", "SeaFan", "BubblegumCoral", "IvoryCoral", "BambooCoral", "PolarSoftCoral" };
            for (int i = 0; i < corals.Length; i++)
            {
                ThingDef def = FloraReal(corals[i]);
                List<Thing> some = Enumerable.Range(0, 30).Select(k => ThingMaker.MakeThing(def)).ToList();
                Check(some.All(t => t is Plant_Coral) && some.Select(t => t.DrawColor).Distinct().Count() == 3 && some.All(t => t.Graphic.Color.IndistinguishableFrom(t.DrawColor)) && def.graphicData.Graphic.Shader == ShaderDatabase.Cutout, corals[i] + " is coloured in game, 3 shades");
                for (int k = 0; k < 3; k++)
                {
                    Plant plant = (Plant)some.Where(t => !t.Spawned).DistinctBy(t => t.DrawColor).ElementAt(k);
                    plant.Growth = 1f;
                    GenSpawn.Spawn(plant, floraCenter + new IntVec3(-13 + i % 4 * 7 + k * 2, 0, i < 4 ? -4 : -7), map, WipeMode.Vanish);
                }
            }

            // 採樣器：貼著一座礁能找到來源、會扣點，存檔識別用 thingIDNumber
            Thing target = reefThings.Last();
            IntVec3 beside = new IntVec3(target.OccupiedRect().maxX + 1, 0, target.Position.z);
            CompSeafloorSampler comp = GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("DR_SeafloorSampler"), beside, map, Rot4.North, WipeMode.Vanish).TryGetComp<CompSeafloorSampler>();
            Check(comp.Source == target, "The sampler beside a reef samples it", comp.Source?.def.defName);
            // 有 Anomaly 時分頁要選了專案才會推進
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.AllDefs.FirstOrDefault(p => p.knowledgeCategory == comp.Props.knowledgeCategory && !p.IsFinished && p.PrerequisitesCompleted);
            if (project != null && !comp.HasResearchTarget)
            {
                Find.ResearchManager.SetCurrentProject(project);
            }
            float before = comp.SourceRemaining;
            comp.Extract(GenDate.TicksPerHour);
            Check(comp.HasResearchTarget && comp.SourceRemaining < before, "and draws research from it", before + " -> " + comp.SourceRemaining + (comp.HasResearchTarget ? "" : " (no project available)"));
            Info("Sampler: " + comp.CompInspectStringExtra());
            Check(HullWalls(map) == floraHullWalls, "The displays leave the hull alone", floraHullWalls + " -> " + HullWalls(map) + " hull walls");

            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            Current.Game.CurrentMap = map;
            Find.CameraDriver.SetRootPosAndSize(floraCenter.ToVector3Shifted(), 10.5f);
            waitFrames = 60;
        }

        private static void ReefShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Reefs_all");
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
                List<Thing> reefs = ReefNames.SelectMany(n => map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed(n))).ToList();
                bool reefBiome = biome.defName == "DepthRim_ShallowReef" || biome.defName == "DepthRim_DeepReef";
                Check(reefBiome ? reefs.Count >= 3 : reefs.Count == 0, biome.defName + (reefBiome ? " has compound reefs" : " has no compound reefs"), reefs.GroupBy(t => t.def.defName).Select(g => g.Key + " " + g.Count()).ToCommaList());
                Check(!reefs.Any(t => t.OccupiedRect().Cells.Any(c => c.GetPlant(map) != null)), biome.defName + ": no plants inside reefs");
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
            Thing reef = map.listerThings.AllThings.Where(t => t is Building_CoralReef && t.Position.DistanceToEdge(map) > 14).OrderByDescending(t => t.def.size.x).FirstOrDefault();
            if (reef != null)
            {
                best = reef.Position;      // 有複合珊瑚礁就拍它
            }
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
