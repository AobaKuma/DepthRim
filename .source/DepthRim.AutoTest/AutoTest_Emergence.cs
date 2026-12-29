using DepthRim;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 裝甲潛水頭盔、幽影面紗與水中浮現襲擊：水面層走完預兆、存讀檔、跳上甲板、跳海撤退；有平台層時也只打水面層。
    /// 截圖在 Screenshots\DepthRim_Emergence_*.png。
    /// </summary>
    public static partial class AutoTest
    {
        private static readonly List<Pawn> models = new List<Pawn>();

        private static CellRect gearStage;

        private static List<SeaDisturbance> Disturbances(Map map) =>
            map.listerThings.ThingsOfDef(SeaEmergenceDefOf.DepthRim_SeaDisturbance).Cast<SeaDisturbance>().ToList();

        private static Lord EmergenceLord(Map map) => map.lordManager.lords.LastOrDefault(l => l.LordJob is LordJob_SeaEmergence);

        private static void LookAt(Map map, IntVec3 c, float size)
        {
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            Current.Game.CurrentMap = map;
            Find.CameraDriver.SetRootPosAndSize(c.ToVector3Shifted(), size);
        }

        private static void EmergenceGear()
        {
            Section("Armored diving helmet and wraith veil");
            foreach (string name in new[] { "DepthRim_FullHelmet", "DepthRim_WraithVeil" })
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed(name);
                Check(new[] { "north", "east", "south" }.All(d => ContentFinder<Texture2D>.Get(def.apparel.wornGraphicPath + "_" + d, false) != null), name + " has all worn textures");
                Check(DefDatabase<RecipeDef>.GetNamedSilentFail("Make_" + name)?.AllRecipeUsers.Any() == true, name + " can be crafted");
            }
            // 擺在海面地圖的一塊臨時甲板上，截圖才不會和艙內的東西疊在一起
            Map map = EnsureWreckMap();
            IntVec3 stage = map.AllCells.First(c => c.DistanceToEdge(map) > 20 && CellRect.CenteredOn(c, 7).Cells.All(x => SeaEmergence.IsClearSea(x, map)));
            CellRect floor = CellRect.CenteredOn(stage, 6);
            foreach (IntVec3 c in floor)
            {
                map.terrainGrid.SetFoundation(c, DefDatabase<TerrainDef>.GetNamed("HeavyBridge"));
            }
            gearStage = floor;
            string[][] sets =
            {
                new[] { "DepthRim_FullHelmet" },
                new[] { "DepthRim_WraithVeil" },
                new[] { "DepthRim_DiveSuit", "DepthRim_DiveRig", "DepthRim_FullHelmet" },
                new[] { "DepthRim_DiveSuit", "DepthRim_DiveRig", "DepthRim_FullHelmet", "DepthRim_WraithVeil" },
                new[] { "DepthRim_DiveSuit", "DepthRim_DiveRig", "DepthRim_DiveFullMask", "DepthRim_WraithVeil" },
            };
            for (int i = 0; i < sets.Length * 3; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 30f));
                p.apparel.DestroyAll();
                p.equipment?.DestroyAllEquipment();
                GenSpawn.Spawn(p, stage + new IntVec3(i / 3 * 2 - 4, 0, 2 - i % 3 * 2), map);
                foreach (string name in sets[i / 3])
                {
                    Dress(p, name);
                }
                p.jobs.StopAll();
                p.Rotation = i % 3 == 0 ? Rot4.South : (i % 3 == 1 ? Rot4.East : Rot4.North);
                models.Add(p);
                if (i % 3 == 0)
                {
                    Check(p.apparel.WornApparel.Count == sets[i / 3].Length, "Can be worn together: " + sets[i / 3].ToCommaList(), p.apparel.WornApparel.Select(a => a.def.defName).ToCommaList());
                    Check((CompDivingAir.WornBy(p) != null) == sets[i / 3].Contains("DepthRim_DiveRig"), "Air supply only with the rig", sets[i / 3].ToCommaList());
                }
            }
            Pawn swap = models[6];
            Dress(swap, "DepthRim_DiveFullMask");
            Check(!swap.apparel.WornApparel.Any(a => a.def.defName == "DepthRim_FullHelmet"), "Helmet and full-face mask replace each other");
            Dress(swap, "DepthRim_FullHelmet");
            CheckCombatExtendedGear();
            CheckFrogmen();
            Section("Armored diving helmet and wraith veil: screenshot");
            LookAt(map, stage, 5f);
            waitFrames = 60;
        }

        /// <summary>只在載入 Combat Extended 時（run_autotest.ps1 -CE）檢查 1.7/CE 的裝備補丁。</summary>
        private static void CheckCombatExtendedGear()
        {
            if (!ModsConfig.IsActive("CETeam.CombatExtended"))
            {
                return;
            }
            StatDef Stat(string name) => DefDatabase<StatDef>.GetNamed(name);
            // Bulk、WornBulk、利器、鈍器
            var expected = new Dictionary<string, float[]>
            {
                ["DepthRim_DiveSuit"] = new[] { 8f, 3f, 0.4f, 0.8f },
                ["DepthRim_DiveRig"] = new[] { 10f, 4f, 0.01f, 0.01f },
                ["DepthRim_DiveFullMask"] = new[] { 3f, 1f, 0.25f, 0.5f },
                ["DepthRim_FullHelmet"] = new[] { 5f, 1f, 10f, 18f },
                ["DepthRim_WraithVeil"] = new[] { 1f, 0.5f, 0.01f, 0.01f },
                ["DepthRim_HeavyDiveSuit"] = new[] { 80f, 12f, 5f, 12f },
            };
            string[] stats = { "Bulk", "WornBulk", "ArmorRating_Sharp", "ArmorRating_Blunt" };
            foreach (KeyValuePair<string, float[]> pair in expected)
            {
                Thing thing = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(pair.Key));
                thing.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
                List<float> actual = stats.Select(s => thing.GetStatValue(Stat(s))).ToList();
                Check(actual.Zip(pair.Value, (a, b) => Mathf.Abs(a - b) < 0.011f).All(ok => ok), "CE values: " + pair.Key, actual.Select(a => a.ToString("0.##")).ToCommaList());
            }
            Pawn veiled = models[3];
            Apparel veil = veiled.apparel.WornApparel.Single();
            float with = veiled.GetStatValue(StatDefOf.MeleeDodgeChance);
            veiled.apparel.Remove(veil);
            float without = veiled.GetStatValue(StatDefOf.MeleeDodgeChance);
            veiled.apparel.Wear(veil);
            Check(with > without && with < without * 1.4f + 0.01f, "CE: the veil raises melee dodge moderately", without.ToString("P1") + " -> " + with.ToString("P1"));
        }

        /// <summary>海盜水鬼的 PawnKindDef：大量生成，檢查每個人都配齊裝備與武器。</summary>
        private static void CheckFrogmen()
        {
            Section("Pirate frogman");
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("DepthRim_PirateFrogman");
            List<FactionDef> pirates = DefDatabase<FactionDef>.AllDefs.Where(d => d.defName.StartsWith("Pirate") || d.defName == "CannibalPirate").ToList();
            Check(pirates.Count > 0 && pirates.All(d => d.pawnGroupMakers.Count(g => g.kindDef == SeaEmergenceDefOf.DepthRim_FrogmanRaid) == 1), "Every pirate faction has one frogman group", pirates.Select(d => d.defName).ToCommaList());
            Faction faction = Find.FactionManager.AllFactionsVisible.FirstOrDefault(IncidentWorker_SeaEmergence.HasFrogmen);
            Check(faction != null, "A faction with frogmen is in the world", faction?.def.defName);
            Info("Weapon prices: " + new[] { "DepthRim_MeleeWeapon_Harpoon", "DepthRim_Gun_HarpoonGun", "DepthRim_Gun_UnderwaterRifle" }.Select(n => n + " " + DefDatabase<ThingDef>.GetNamed(n).BaseMarketValue.ToString("0")).ToCommaList());
            List<Pawn> pawns = new List<Pawn>();
            for (int i = 0; i < 60; i++)
            {
                pawns.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true, mustBeCapableOfViolence: true)));
            }
            bool Wears(Pawn p, string name) => p.apparel.WornApparel.Any(a => a.def.defName == name);
            Check(pawns.All(p => p.equipment.Primary != null), "Every frogman is armed", pawns.GroupBy(p => p.equipment.Primary?.def.defName ?? "none").Select(g => g.Key + " " + g.Count()).ToCommaList());
            Check(pawns.All(p => CompDivingAir.WornBy(p) != null), "Every frogman can breathe underwater");
            Check(pawns.All(p => Wears(p, "DepthRim_DiveSuit") && Wears(p, "DepthRim_FullHelmet") != Wears(p, "DepthRim_DiveFullMask")), "Diving suit, and either a helmet or a mask");
            Check(pawns.All(p => p.apparel.WornApparel.All(a => a.def.defName.StartsWith("DepthRim_"))), "Nothing but diving gear",
                pawns.SelectMany(p => p.apparel.WornApparel).Select(a => a.def.defName).Where(n => !n.StartsWith("DepthRim_")).Distinct().ToCommaList());
            int helmets = pawns.Count(p => Wears(p, "DepthRim_FullHelmet"));
            int veils = pawns.Count(p => Wears(p, "DepthRim_WraithVeil"));
            Check(helmets > 10 && helmets < 50 && veils > 15 && veils < 55, "Some wear helmets and veils", helmets + " helmets, " + veils + " veils of 60");
            if (ModsConfig.IsActive("CETeam.CombatExtended"))
            {
                List<Pawn> riflemen = pawns.Where(p => p.equipment.Primary?.def.defName == "DepthRim_Gun_UnderwaterRifle").ToList();
                Check(riflemen.Count > 0 && riflemen.All(p => p.inventory.innerContainer.Any(t => t.def.defName.Contains("UnderwaterDart"))), "CE: riflemen carry spare darts",
                    riflemen.FirstOrDefault()?.inventory.innerContainer.Select(t => t.LabelCap).ToCommaList());
            }
            foreach (Pawn p in pawns)
            {
                p.Destroy();
            }
        }

        private static void EmergenceGearShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Emergence_gear");
            waitFrames = 20;
        }

        /// <summary>襲擊要有人可以打，海面地點沒有人時也會連地圖一起移除：用另外生成的殖民者，開局船員不上去挨槍。這組結束時會清掉。</summary>
        private static void EnsureSeaTarget(Map map)
        {
            if (map.mapPawns.FreeColonistsSpawned.Any(p => !p.Downed))
            {
                return;
            }
            MovePawnTo(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 30f)), map);
        }

        private static void EmergenceStart()
        {
            foreach (Pawn p in models)
            {
                p.Destroy();
            }
            models.Clear();
            foreach (IntVec3 c in gearStage)
            {
                wreckMap.terrainGrid.RemoveFoundation(c, doLeavings: false);
            }
            Section("Raid from the sea: water level");
            Map map = EnsureWreckMap();
            Check(map.Parent.IncidentTargetTags().Any(t => t.defName == "DepthRim_SeaSurfaceMap"), "The sea-surface site carries the incident tag");
            Check(!StartMap_.Parent.IncidentTargetTags().Any(t => t.defName == "DepthRim_SeaSurfaceMap"), "The underwater start map does not");
            EnsureSeaTarget(map);

            // 唯一的殖民者站在一格大的甲板碎片上：沒有地方跳上來，襲擊不能發生（以前會發信件，然後整隊消失）
            Pawn alone = map.mapPawns.FreeColonistsSpawned.Single();
            IntVec3 fragment = map.AllCells.First(c => c.DistanceToEdge(map) > 12 && CellRect.CenteredOn(c, 8).Cells.All(x => SeaEmergence.IsClearSea(x, map)));
            map.terrainGrid.SetFoundation(fragment, DefDatabase<TerrainDef>.GetNamed("HeavyBridge"));
            alone.DeSpawn();
            GenSpawn.Spawn(alone, fragment, map);
            Check(map.reachability.CanReachColony(fragment) && !SeaEmergence.CanRaid(map), "No raid when the only colonist stands on a fragment nobody can land on");
            MovePawnTo(alone, map);
            map.terrainGrid.RemoveFoundation(fragment, doLeavings: false);
            Check(SeaEmergence.CanRaid(map), "Back on the deck a raid can come again");
            IncidentParms under = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, StartMap_);
            under.forced = true;
            Check(!SeaEmergenceDefOf.DepthRim_SeaEmergenceRaid.Worker.CanFireNow(under), "Cannot fire underwater");
            Check(DefDatabase<RaidStrategyDef>.AllDefs.All(s => s != SeaEmergenceDefOf.DepthRim_SeaEmergence || !s.Worker.CanUseWith(under, PawnGroupKindDefOf.Combat)), "Ordinary raids never pick this strategy");

            // 換一個 tick：CanFireNow 每 tick 快取一次結果
            TickFor(1);
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            parms.points = 900f;
            parms.forced = true;
            Check(SeaEmergenceDefOf.DepthRim_SeaEmergenceRaid.Worker.CanFireNow(parms), "Can fire on the wreck");
            int letters = Find.LetterStack.LettersListForReading.Count;
            Check(SeaEmergenceDefOf.DepthRim_SeaEmergenceRaid.Worker.TryExecute(parms), "The raid starts");
            Check(Find.LetterStack.LettersListForReading.Count == letters + 1, "One letter", Find.LetterStack.LettersListForReading.Last().Label);
            List<SeaDisturbance> spots = Disturbances(map);
            Lord lord = EmergenceLord(map);
            int waiting = spots.Sum(s => s.PawnsWaiting);
            Check(lord != null && lord.ownedPawns.All(p => p.kindDef.defName == "DepthRim_PirateFrogman"), "The raid is made of pirate frogmen", lord?.faction?.def.defName + ": " + lord?.ownedPawns.Select(p => p.kindDef.defName).Distinct().ToCommaList());
            Check(spots.Count > 0 && lord != null && waiting == lord.ownedPawns.Count, "Raiders wait under the disturbed water", spots.Count + " spots, " + waiting + " pawns");
            Check(spots.Count == Mathf.CeilToInt(waiting / (float)PawnsArrivalModeWorker_SeaEmergence.PawnsPerSpot), "One spot per six raiders");
            Check(spots.All(s => SeaSurface.IsOpenSea(s.Position, map)), "Every spot is on open sea");
            Check(lord.ownedPawns.All(p => !p.Spawned && !p.RaceProps.Animal && (!p.RaceProps.Humanlike || CompDivingAir.WornBy(p) != null)), "Raiders wear working diving gear",
                string.Join(" | ", lord.ownedPawns.Where(p => p.RaceProps.Animal || CompDivingAir.WornBy(p) == null).Select(p => p.kindDef.defName + "/" + p.def.defName + "/" + p.DevelopmentalStage + ": " + (p.apparel?.WornApparel.Select(a => a.def.defName).ToCommaList() ?? "no apparel"))));
            Info("Gear: " + lord.ownedPawns.Count(p => p.apparel?.WornApparel.Any(a => a.def == SeaEmergenceDefOf.DepthRim_FullHelmet) == true) + " helmets, "
                + lord.ownedPawns.Count(p => p.apparel?.WornApparel.Any(a => a.def == SeaEmergenceDefOf.DepthRim_WraithVeil) == true) + " veils of " + waiting);
            LookAt(map, spots[0].Position, 9f);
            TickFor(420);
            Check(Disturbances(map).Sum(s => s.PawnsWaiting) == waiting, "Nobody surfaces during the warning");
            waitFrames = 5;
        }

        private static void EmergenceShotWarning()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Emergence_warning");
            waitFrames = 20;
        }

        private static int emergenceCount;

        private static void EmergenceSave()
        {
            emergenceCount = Disturbances(wreckMap).Sum(s => s.PawnsWaiting);
            GameDataSaveLoader.SaveGame(SaveName + "_Emergence");
            phase = "loading";
            GameDataSaveLoader.LoadGame(SaveName + "_Emergence");
            wreckMap = null;
            exposedPawn = null;
            waitFrames = 60;
        }

        private static void EmergenceLoaded()
        {
            phase = "sea emergence after load";
            Map map = EnsureWreckMap();
            Lord lord = EmergenceLord(map);
            LookAt(map, Disturbances(map).FirstOrDefault()?.Position ?? map.Center, 9f);
            Check(Disturbances(map).Sum(s => s.PawnsWaiting) == emergenceCount && lord?.ownedPawns.Count == emergenceCount, "Waiting raiders and their lord survive a save", emergenceCount.ToString());
            for (int i = 0; i < 600 && !map.listerThings.ThingsOfDef(SeaEmergenceDefOf.DepthRim_PawnFlyer_SeaLeap).Any(); i++)
            {
                Find.TickManager.DoSingleTick();
            }
            TickFor(18);
            Thing flyer = map.listerThings.ThingsOfDef(SeaEmergenceDefOf.DepthRim_PawnFlyer_SeaLeap).FirstOrDefault();
            Check(flyer != null, "A raider leaps out of the water");
            waitFrames = 5;
        }

        private static void EmergenceShotLeap()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Emergence_leap");
            waitFrames = 20;
        }

        private static void TickUntilLanded(Map map)
        {
            for (int i = 0; i < 2000 && (Disturbances(map).Any() || map.listerThings.ThingsOfDef(SeaEmergenceDefOf.DepthRim_PawnFlyer_SeaLeap).Any()); i++)
            {
                Find.TickManager.DoSingleTick();
            }
        }

        private static void CheckLanded(Map map)
        {
            TickUntilLanded(map);
            Lord lord = EmergenceLord(map);
            Check(!Disturbances(map).Any(), "The water calms once everyone is out");
            List<Pawn> raiders = lord?.ownedPawns.ToList() ?? new List<Pawn>();
            Check(raiders.Count > 0 && raiders.All(p => p.Spawned && p.Map == map && !SeaSurface.ShowsSea(p.Position, map)), "All raiders stand on the deck",
                raiders.Count + " in lord, " + raiders.Count(p => !p.Spawned) + " not spawned");
            Check(lord?.CurLordToil is LordToil_AssaultColony, "They assault", lord?.CurLordToil?.GetType().Name);
        }

        private static void CheckRetreat(Map map)
        {
            Lord lord = EmergenceLord(map);
            List<Pawn> raiders = lord.ownedPawns.ToList();
            Find.SignalManager.SendSignal(new Signal(LordJob_SeaEmergence.RetreatSignal, global: true));
            TickFor(2);
            Check(lord.CurLordToil is LordToil_DiveAway, "They fall back to the sea on the retreat trigger");
            for (int i = 0; i < 2500 && raiders.Any(p => p.Spawned && !p.Downed); i++)
            {
                Find.TickManager.DoSingleTick();
            }
            List<Pawn> stuck = raiders.Where(p => p.Spawned && !p.Downed).ToList();
            Check(!stuck.Any(), "Everyone able to walk dived away", stuck.Select(p => p.LabelShort + " " + p.CurJobDef?.defName + " " + p.Position).ToCommaList());
            Check(raiders.Any(p => p.IsWorldPawn()), "Escaped raiders became world pawns", raiders.Count(p => p.IsWorldPawn()) + "/" + raiders.Count);
            foreach (Pawn p in raiders.Where(p => p.Spawned))
            {
                p.Destroy();
            }
        }

        private static void EmergenceLanded()
        {
            CheckLanded(wreckMap);
        }

        private static void EmergenceRetreat()
        {
            CheckRetreat(wreckMap);
        }

        private static void EmergencePlatformLevel()
        {
            Section("Raid from the sea: platform level");
            Map sea = EnsureWreckMap();
            EnsureSeaTarget(sea);
            IntVec3 pillarCell = sea.AllCells.First(c => c.DistanceToEdge(sea) > 30 && CellRect.CenteredOn(c, 8).Cells.All(x => SeaEmergence.IsClearSea(x, sea)));
            Thing foot = ThingMaker.MakeThing(DepthRimDefOf.DepthRim_PlatformPillar);
            foot.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(foot, pillarCell, sea);
            Map platform = SeaLevels.PlatformLevelOf(sea);
            Check(platform != null, "The pillar opens the platform level");
            foreach (IntVec3 c in CellRect.CenteredOn(pillarCell, 5).Cells.Where(c => platform.terrainGrid.TerrainAt(c) == DepthRimDefOf.DepthRim_OpenAir))
            {
                platform.terrainGrid.SetTerrain(c, DepthRimDefOf.DepthRim_OceanPlatform);
            }
            // 平台層有玩家的人和露天邊緣，還是不能當目標
            Pawn guard = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 30f));
            GenSpawn.Spawn(guard, CellRect.CenteredOn(pillarCell, 5).Cells.First(c => c.Standable(platform)), platform);
            Check(platform.AllCells.Any(c => SeaEmergence.IsDeckEdge(c, platform)), "The platform has open edges");
            IncidentParms above = new IncidentParms { target = platform, points = 900f, forced = true };
            Check(!SeaEmergenceDefOf.DepthRim_SeaEmergenceRaid.Worker.CanFireNow(above) && !SeaEmergenceDefOf.DepthRim_SeaEmergenceRaid.Worker.TryExecute(above), "The platform level is never raided");
            Check(!SeaEmergenceDefOf.DepthRim_SeaEmergenceArrival.Worker.CanUseOnMap(platform), "The arrival mode refuses the platform level");
            Check(!SeaEmergenceDefOf.DepthRim_SeaEmergenceArrival.canBeBackup, "Quest arrivals never fall back to this arrival mode");

            // 有平台層時，襲擊照樣落在水面層
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, sea);
            parms.points = 900f;
            parms.forced = true;
            Check(SeaEmergenceDefOf.DepthRim_SeaEmergenceRaid.Worker.TryExecute(parms), "A second raid starts with the platform present");
            Check(Disturbances(sea).Any() && !Disturbances(platform).Any(), "It comes to the water level only");
            guard.Destroy();
            CheckLanded(sea);
            Check(!platform.mapPawns.AllPawnsSpawned.Any(p => p.HostileTo(Faction.OfPlayer)), "No raider reached the platform level");
            CheckRetreat(sea);
        }
    }
}
