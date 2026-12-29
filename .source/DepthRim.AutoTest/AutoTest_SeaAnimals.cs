using DepthRim;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 海洋動物（DR_Animals_Races.xml，Docs/DR_Animals_海洋動物_實作計畫.md）：Def 與貼圖、水生判定、屠宰產物、生態區生成；
    /// 在開局地圖的海水裡活得下去，在船殼裡（沒水）會窒息。
    /// </summary>
    public static partial class AutoTest
    {
        private static readonly string[] SeaAnimalKinds = { "DepthRim_GiantOctopus", "DepthRim_HumboldtSquid", "DepthRim_HorseshoeCrab", "DepthRim_AbyssalVentWorm" };

        private static ThingDef InsectMeat => DefDatabase<ThingDef>.GetNamedSilentFail("Megaspider")?.race?.meatDef;
        private static ThingDef Neutroamine => DefDatabase<ThingDef>.GetNamedSilentFail("Neutroamine");

        private static void SeaAnimalDefs()
        {
            Section("Sea animals: defs");
            foreach (string name in SeaAnimalKinds)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(name);
                ThingDef race = kind?.race;
                Check(kind != null && race != null, "def loaded: " + name);
                if (race == null)
                {
                    continue;
                }
                Check(race.HasModExtension<AquaticAnimalExtension>(), name + " has AquaticAnimalExtension");
                Check(race.GetCompProperties<CompProperties_FishCatch>() == null, name + " is not a generic fish (keeps its corpse)");
                Check(!race.race.herdMigrationAllowed && !race.race.canBecomeShambler && race.race.neverIncludeInQuests, name + " only spawns from ocean biomes");
                GraphicData gd = kind.lifeStages[0].bodyGraphicData;
                foreach (string dir in new[] { "north", "east", "south" })
                {
                    Check(ContentFinder<Texture2D>.Get(gd.texPath + "_" + dir, false) != null, name + " texture " + dir, gd.texPath + "_" + dir);
                }
                Check(kind.lifeStages[0].dessicatedBodyGraphicData != null, name + " has a dessicated graphic");
                List<BiomeDef> biomes = DefDatabase<BiomeDef>.AllDefs.Where(b => b.CommonalityOfAnimal(kind) > 0f).ToList();
                Check(biomes.Count > 0 && biomes.All(b => b.defName.StartsWith("DepthRim_")), name + " spawns only in ocean biomes", biomes.Select(b => b.defName).ToCommaList());
            }
            ThingDef crab = DefDatabase<ThingDef>.GetNamedSilentFail("DepthRim_HorseshoeCrab");
            ThingDef worm = DefDatabase<ThingDef>.GetNamedSilentFail("DepthRim_AbyssalVentWorm");
            ThingDef insectMeat = InsectMeat;
            Check(crab?.race.meatDef == insectMeat && worm?.race.meatDef == insectMeat, "horseshoe crab and vent worm give insect meat", crab?.race.meatDef?.defName + ", " + worm?.race.meatDef?.defName);
            Check(crab?.butcherProducts?.Any(t => t.thingDef == Neutroamine && t.count > 0) == true, "horseshoe crab butchers into neutroamine too");
            Check(worm?.race.foodType == FoodTypeFlags.None, "vent worm needs no food (chemosynthesis)", worm?.race.foodType.ToString());

            PawnKindDef fishKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("DepthRim_Fish_Medium");
            Pawn fish = fishKind != null ? PawnGenerator.GeneratePawn(fishKind) : null;
            Pawn muffalo = PawnGenerator.GeneratePawn(PawnKindDefOf.Muffalo ?? PawnKindDefOf.Thrumbo);
            Check(fish != null && CompFishCatch.IsAquatic(fish), "generic fish are still aquatic");
            Check(!CompFishCatch.IsAquatic(muffalo), "land animals are not aquatic", muffalo.def.defName);
            fish?.Destroy();
            muffalo.Destroy();
        }

        private static void SeaAnimalLive()
        {
            Section("Sea animals: in and out of water");
            Map map = StartMap_;
            MapComponent_Flooding flooding = map?.GetComponent<MapComponent_Flooding>();
            Check(flooding != null && flooding.Active, "start map has water levels");
            if (flooding == null || !flooding.Active)
            {
                return;
            }
            int errorsBefore = errors.Count;
            List<Pawn> crew = map.mapPawns.FreeColonistsSpawned.ToList();
            List<Pawn> wet = new List<Pawn>();
            foreach (string name in SeaAnimalKinds)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(name);
                if (kind == null)
                {
                    continue;
                }
                if (!CellFinder.TryFindRandomCellNear(map.Center, map, 60,
                        c => c.Standable(map) && flooding.LevelAt(c) >= 1f && c.GetFirstPawn(map) == null && crew.All(p => p.Position.DistanceTo(c) > 20f), out IntVec3 cell))
                {
                    Check(false, "found an open-water cell for " + name);
                    continue;
                }
                Pawn animal = PawnGenerator.GeneratePawn(kind);
                GenSpawn.Spawn(animal, cell, map);
                Check(CompFishCatch.IsAquatic(animal), name + " counts as aquatic");
                wet.Add(animal);
            }

            // 船殼裡是乾的：放一隻章魚在殖民者旁邊
            Pawn dry = null;
            Pawn mate = crew.FirstOrDefault(p => p.Position.Roofed(map));
            PawnKindDef octopus = DefDatabase<PawnKindDef>.GetNamedSilentFail("DepthRim_GiantOctopus");
            if (mate != null && octopus != null)
            {
                IntVec3 dryCell = CellFinder.RandomClosewalkCellNear(mate.Position, map, 4,
                    c => c.Roofed(map) && c.Standable(map) && FishHabitat.OutOfWater(flooding.LevelAt(c)));
                if (dryCell.IsValid && FishHabitat.OutOfWater(flooding.LevelAt(dryCell)))
                {
                    dry = PawnGenerator.GeneratePawn(octopus);
                    GenSpawn.Spawn(dry, dryCell, map);
                }
            }
            Check(dry != null, "found a dry cell inside the hull for the octopus", mate == null ? "nobody under a roof" : mate.LabelShort + " " + mate.Position + " water " + flooding.LevelAt(mate.Position).ToString("0.00")
                + " room " + mate.GetRoom()?.CellCount + ", " + mate.CurJobDef?.defName + "; crew " + string.Join(" ", crew.Select(p => p.LabelShort + p.Position + (p.Position.Roofed(map) ? "" : " unroofed")))
                + "; nearest dry " + DryHullCell(map) + ", hull cell " + hullCell + " water " + (hullCell.IsValid ? flooding.LevelAt(hullCell) : -1f).ToString("0.00"));

            TickFor(250 * (FishHabitat.UpdatesToDeath + 1) + 10);

            foreach (Pawn animal in wet)
            {
                Check(!animal.Dead && animal.Spawned, animal.def.defName + " lives in open water", animal.Dead ? "dead" : animal.Position.ToString());
                Check(!animal.health.hediffSet.HasHediff(DepthRimDefOf.DepthRim_FishOutOfWater), animal.def.defName + " is not suffocating in water");
            }
            if (dry != null)
            {
                Check(dry.Dead, "octopus suffocates in the dry hull", dry.Dead ? "dead" : "severity " + dry.health.hediffSet.GetFirstHediffOfDef(DepthRimDefOf.DepthRim_FishOutOfWater)?.Severity.ToString("F2"));
                Check(dry.Corpse != null, "dead octopus leaves a corpse (not a fish catch)");
            }

            Pawn crab = wet.FirstOrDefault(p => p.def.defName == "DepthRim_HorseshoeCrab" && !p.Dead);
            if (crab != null && mate != null)
            {
                List<Thing> products = crab.ButcherProducts(mate, 1f).ToList();
                Check(products.Any(t => t.def == Neutroamine), "butchering a horseshoe crab yields neutroamine", products.Select(t => t.def.defName + "x" + t.stackCount).ToCommaList());
                Check(products.Any(t => t.def == InsectMeat), "butchering a horseshoe crab yields insect meat");
            }

            foreach (Pawn animal in wet.Append(dry))
            {
                if (animal == null)
                {
                    continue;
                }
                if (animal.Corpse != null && !animal.Corpse.Destroyed)
                {
                    animal.Corpse.Destroy();
                }
                else if (!animal.Destroyed)
                {
                    animal.Destroy();
                }
            }
            Check(errors.Count == errorsBefore, "no errors while sea animals live", errors.Skip(errorsBefore).ToCommaList());
        }
    }
}
