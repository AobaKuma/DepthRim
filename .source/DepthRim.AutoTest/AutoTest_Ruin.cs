using DepthRim;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// M6 遺跡訊號（設計稿 §7）：劇本研究解鎖；只有主動聲納、只在深海與海床掃得到；全世界最多一個、不會消失；
    /// 遺跡地圖有耐壓牆圍成的乾燥艙室、沉睡的古代機械與遺跡資料，水壓不會壓壞；
    /// 解讀資料後遺跡訊號不再出現，解讀狀態存讀檔後保留。
    /// </summary>
    public static partial class AutoTest
    {
        private static OceanLandmarkDef RuinDef => DefDatabase<OceanLandmarkDef>.GetNamedSilentFail("DR_Landmark_AncientRuin");

        private static ResearchProjectDef RuinResearch => DefDatabase<ResearchProjectDef>.GetNamedSilentFail("DepthRim_RuinSignal");

        private static WorldObject_LandmarkSite RuinSite => Find.WorldObjects.AllWorldObjects.OfType<WorldObject_LandmarkSite>().FirstOrDefault(s => s.LandmarkDef == RuinDef);

        private static Pawn ruinKeeper;

        private static int Picks(DepthTier tier, bool active, int tries = 300)
        {
            int n = 0;
            for (int i = 0; i < tries; i++)
            {
                if (WorldComponent_OceanLandmarks.PickFor(tier, active, out OceanLandmarkDef def) && def == RuinDef)
                {
                    n++;
                }
            }
            return n;
        }

        private static void RuinResearchGate()
        {
            Section("Ruin signal research gates the ruin landmark");
            OceanLandmarkDef def = RuinDef;
            ResearchProjectDef research = RuinResearch;
            Check(def != null && research != null, "The ruin landmark and its research exist");
            if (def == null || research == null)
            {
                return;
            }
            Check(!research.IsHidden, "The scenario research is visible in this scenario");
            Check(research.prerequisites?.Any(p => p.defName == "DepthRim_UnderwaterCombat") == true, "It needs underwater combat (active sonar) first");
            Check(!research.IsFinished && !def.Available, "Before the research, no ruin signal can appear");
            Check(Picks(DepthTier.Deep, true) == 0, "Active sonar on the deep sea never picks it yet");
            Find.ResearchManager.FinishProject(research, false, null, false);
            Check(def.Available, "After the research, the ruin signal is available");
            Check(def.CanSpawn(DepthTier.Deep, true) && def.CanSpawn(DepthTier.Seabed, true), "Active sonar can find it on the deep sea and the seabed");
            Check(!def.CanSpawn(DepthTier.Deep, false), "Passive sonar cannot find it");
            Check(!def.CanSpawn(DepthTier.Shallow, true) && !def.CanSpawn(DepthTier.Thermocline, true), "It never appears in the shallows or the thermocline");
            int active = Picks(DepthTier.Deep, true);
            Check(active > 0, "Active sonar on the deep sea picks it among the other landmarks", active + "/300");
            Check(Picks(DepthTier.Deep, false) == 0 && Picks(DepthTier.Shallow, true) == 0, "Passive sonar and the shallows never pick it");
        }

        private static void RuinDiscover()
        {
            Section("The ruin signal is placed on the deep sea and never fades");
            OceanLandmarkDef def = RuinDef;
            Map start = StartMap_;
            PlanetTile tile = PlanetTile.Invalid;
            foreach (float range in new[] { 20f, 40f, 80f })
            {
                tile = WorldComponent_OceanLandmarks.CandidateTiles(start.Tile, range)
                    .Where(t => WorldObject_Submarine.SeafloorAt(t) == DepthTier.Deep || WorldObject_Submarine.SeafloorAt(t) == DepthTier.Seabed)
                    .FirstOrFallback(PlanetTile.Invalid); // default(PlanetTile) 是地表第 0 格，而且 Valid
                if (tile.Valid)
                {
                    break;
                }
            }
            Check(tile.Valid, "Found a deep tile near the start");
            if (!tile.Valid)
            {
                return;
            }
            WorldObject o = WorldComponent_OceanLandmarks.Spawn(def, tile);
            WorldObject_LandmarkSite site = o as WorldObject_LandmarkSite;
            Check(site != null && site.def.defName == "DR_LandmarkSite_AncientRuin", "The ruin is a site landmark");
            Check(site != null && site.expireTick == -1, "It never fades", site?.expireTick.ToString());
            Check(!def.Available, "Only one ruin signal at a time");
            TickFor(GenDate.TicksPerDay / 4);
            Check(site != null && !site.Destroyed, "It is still there later");
        }

        private static void RuinMap()
        {
            Section("The ruin map: sealed dry chambers, sleeping mechanoids and the data core");
            WorldObject_LandmarkSite site = RuinSite;
            if (site == null)
            {
                Check(false, "The ruin site exists");
                return;
            }
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.MapSize, site.def);
            Check(map != null && site.HasMap, "The ruin map was generated");
            Info("Ruin site tile " + site.Tile + " layer " + site.Tile.LayerDef?.defName + ", map tile " + map?.Tile + " layer " + map?.Tile.LayerDef?.defName
                + ", parent " + map?.Parent?.def.defName + ", biome " + map?.Biome?.defName + ", start tile " + StartMap_?.Tile + " " + StartMap_?.Tile.LayerDef?.defName);
            if (map == null)
            {
                return;
            }
            string Contents(CellRect r) => string.Join(", ", r.Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.category != ThingCategory.Building && t.def.category != ThingCategory.Filth)
                .GroupBy(t => t.def.defName).Select(g => g.Key + "x" + g.Count()));
            Info("Right after generation: hall [" + Contents(GenStep_AncientRuin.lastHall) + "], vault [" + Contents(GenStep_AncientRuin.lastVault) + "], mechs on map " + Mechs(map).Count()
                + ", all pawns " + map.mapPawns.AllPawnsSpawnedCount);
            // 沒有玩家的人，地點地圖會自己移除（設計如此）：放一個殖民者在資料庫裡守著（征召，免得他去開艙門吵醒機械）
            ruinKeeper = Colonists.FirstOrDefault(p => p.MapHeld == StartMap_);
            if (ruinKeeper != null)
            {
                IntVec3 keep = GenStep_AncientRuin.lastVault.ContractedBy(1).Cells.FirstOrDefault(c => c.Standable(map) && c.GetFirstPawn(map) == null && c.GetFirstItem(map) == null);
                ruinKeeper.DeSpawn();
                GenSpawn.Spawn(ruinKeeper, keep, map);
                ruinKeeper.drafter.Drafted = true;
            }
            ThingDef wallDef = DefDatabase<ThingDef>.GetNamed("DepthRim_PressureHullWall");
            ThingDef hatchDef = DefDatabase<ThingDef>.GetNamed("DepthRim_PressureHatch");
            List<Thing> walls = map.listerThings.ThingsOfDef(wallDef);
            Check(walls.Count > 60, "The ruin is walled with pressure hull walls", walls.Count.ToString());
            Check(map.listerThings.ThingsOfDef(hatchDef).Count == 4, "It has four pressure hatches (airlock in and out, two wings)", map.listerThings.ThingsOfDef(hatchDef).Count.ToString());
            Check(GenStep_AncientRuin.lastOuterHatch.GetDoor(map)?.def == hatchDef && GenStep_AncientRuin.lastInnerHatch.GetDoor(map)?.def == hatchDef, "The airlock has an outer and an inner hatch");
            Check(map.listerThings.ThingsOfDef(hatchDef).All(h => h is Building_Door d && !d.Open && !d.BlockedOpenMomentary), "Nothing wedges a hatch open",
                string.Join(" ", map.listerThings.ThingsOfDef(hatchDef).Select(h => h.Position + ": " + string.Join("+", h.Position.GetThingList(map).Select(t => t.def.defName)))));
            MapComponent_Flooding flooding = map.GetComponent<MapComponent_Flooding>();
            logDoors = true;
            Info("Hatches: outer " + GenStep_AncientRuin.lastOuterHatch + ", inner " + GenStep_AncientRuin.lastInnerHatch);
            TickFor(500);
            logDoors = false;
            float hall = flooding.LevelAt(GenStep_AncientRuin.lastHall.CenterCell);
            float vault = flooding.LevelAt(GenStep_AncientRuin.lastVault.ContractedBy(1).CenterCell);
            float airlock = flooding.LevelAt(GenStep_AncientRuin.lastAirlock.CenterCell);
            IntVec3 outside = GenStep_AncientRuin.lastOuterHatch + IntVec3.West * 3;
            Check(hall < 0.05f && vault < 0.05f, "The hall and the vault hold air", hall.ToString("0.00") + " / " + vault.ToString("0.00"));
            Check(airlock < 0.05f, "The airlock starts dry too", airlock.ToString("0.00"));
            Check(flooding.LevelAt(outside) > 0.5f, "The sea outside the outer hatch is flooded", flooding.LevelAt(outside).ToString("0.00"));
            // 遺跡的艙門沒有陣營，原版讓動物打開這種門：游過的海中動物會把氣閘放滿水
            Pawn squid = PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed("DepthRim_HumboldtSquid"));
            GenSpawn.Spawn(squid, GenStep_AncientRuin.lastOuterHatch + IntVec3.West, map);
            Check(!squid.CanReach(GenStep_AncientRuin.lastAirlock.CenterCell, PathEndMode.OnCell, Danger.Deadly), "A sea animal cannot open the ruin's hatch and swim into the airlock");
            squid.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, GenStep_AncientRuin.lastAirlock.CenterCell), JobCondition.InterruptForced);
            TickFor(500);
            airlock = flooding.LevelAt(GenStep_AncientRuin.lastAirlock.CenterCell);
            Check(airlock < 0.05f, "The airlock stays dry with a sea animal at the hatch", airlock.ToString("0.00"));
            squid.Destroy();
            Thing core = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("DepthRim_RuinDataCore")).FirstOrDefault();
            Check(core != null && GenStep_AncientRuin.lastVault.Contains(core.Position), "The data core lies in the vault", core?.Position.ToString());
            Thing navCore = map.listerThings.ThingsOfDef(SeabedStarship.NavCoreDef).FirstOrDefault();
            Check(navCore != null && GenStep_AncientRuin.lastVault.Contains(navCore.Position), "The starship navigation core lies in the vault (route A)", navCore?.Position.ToString());
            Check(GenStep_AncientRuin.lastStore.Cells.Any(c => c.GetFirstItem(map) != null), "The store room has loot");
            List<Pawn> mechs = Mechs(map).ToList();
            // 沉睡的機械開始「躺下」時會挪幾格，可能穿過艙門進到側翼或氣閘：只要求還在遺跡裡
            CellRect ruin = CellRect.FromLimits(GenStep_AncientRuin.lastAirlock.minX, GenStep_AncientRuin.lastHall.minZ, GenStep_AncientRuin.lastVault.maxX, GenStep_AncientRuin.lastHall.maxZ);
            Check(mechs.Count > 0 && mechs.All(m => ruin.Contains(m.Position)), "Ancient mechanoids sleep inside the ruin",
                mechs.Count + "; outside: " + string.Join(" ", mechs.Where(m => !ruin.Contains(m.Position)).Select(m => m.def.defName + "@" + m.Position)) + " ruin " + ruin);
            Check(mechs.All(m => m.TryGetComp<CompCanBeDormant>()?.Awake == false), "They are asleep");
            Check(ExposureUtility.ForMap(map) == ExposureKind.Recovering, "The deep ruin counts as hidden (the lock level falls)", ExposureUtility.ForMap(map).ToString());
            Check(!GodsGun.CanTarget(map), "Jehovah's Gun cannot target the ruin");
            Info("Mechanoids after 500 ticks: " + string.Join("; ", PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Where(p => p.Faction == Faction.OfMechanoids && (p.MapHeld == map || p.Corpse?.MapHeld == map || p.Dead))
                .Select(p => p.def.defName + (p.Dead ? " dead(" + (p.Corpse?.Position.ToString() ?? "-") + ")" : p.Spawned ? "@" + p.Position + (p.TryGetComp<CompCanBeDormant>()?.Awake == true ? " awake" : " asleep") + " job " + p.CurJobDef?.defName : " unspawned"))));
            Info("After 500 ticks: hall [" + Contents(GenStep_AncientRuin.lastHall) + "], vault [" + Contents(GenStep_AncientRuin.lastVault) + "]");
            int hp = walls.Sum(w => w.HitPoints);
            TickFor(2500);
            List<Thing> hurt = map.listerThings.ThingsOfDef(wallDef).Where(w => w.HitPoints < w.MaxHitPoints).ToList();
            Check(map.listerThings.ThingsOfDef(wallDef).Sum(w => w.HitPoints) == hp, "The water pressure does not damage the walls",
                hurt.Count + " damaged walls, e.g. " + string.Join(" ", hurt.Take(5).Select(w => w.Position + ":" + w.HitPoints + "/" + w.MaxHitPoints)));
            Check(flooding.LevelAt(GenStep_AncientRuin.lastVault.ContractedBy(1).CenterCell) < 0.05f, "The vault is still dry an hour later");
            Check(Mechs(map).All(m => m.TryGetComp<CompCanBeDormant>()?.Awake == false), "The mechanoids sleep on while a colonist waits behind the vault hatch");
            Check(ruinKeeper != null && !ruinKeeper.Dead && ruinKeeper.Map == map && !ruinKeeper.health.hediffSet.hediffs.Any(h => h.def.defName.Contains("Drown")), "The colonist in the dry vault is fine");
        }

        private static void RuinDecode()
        {
            Section("Decoding the ruin data starts both routes and stops the signal");
            ScenPart_OrbitalHunters part = Hunters;
            WorldObject_LandmarkSite site = RuinSite;
            Thing core = site?.Map?.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("DepthRim_RuinDataCore")).FirstOrDefault();
            Pawn decoder = Colonists.FirstOrDefault();
            if (core == null || decoder == null)
            {
                Check(false, "The data core and a colonist are there");
                return;
            }
            core.DeSpawn();
            if (ruinKeeper != null && ruinKeeper.Spawned)
            {
                ruinKeeper.drafter.Drafted = false;
                MovePawnTo(ruinKeeper, StartMap_);
            }
            CompUseEffect_DecodeRuinData comp = core.TryGetComp<CompUseEffect_DecodeRuinData>();
            Check(comp != null && comp.CanBeUsedBy(decoder).Accepted, "A colonist can decode the data core");
            Check(!part.RuinDecoded, "Not decoded yet");
            int letters = Find.LetterStack.LettersListForReading.Count;
            comp.DoEffect(decoder);
            core.Destroy();
            Check(part.RuinDecoded && part.RuinDecodedTick == Find.TickManager.TicksGame, "The ruin data is decoded");
            Check(LetterSince(letters, "DepthRim.HuntedCrew.RuinDecodedLabel"), "A letter describes the routes");
            string expected = (ModsConfig.OdysseyActive ? "DepthRim.HuntedCrew.RuinDecodedText" : "DepthRim.HuntedCrew.RuinDecodedTextNoOdyssey").Translate(decoder.LabelShortCap).ToString();
            Check(Find.LetterStack.LettersListForReading.Skip(letters).OfType<ChoiceLetter>().Any(x => x.Text.ToString() == expected),
                "The letter matches the active DLCs (Odyssey " + ModsConfig.OdysseyActive + ")");
            Check(!comp.CanBeUsedBy(decoder).Accepted, "Another data core cannot be decoded again");
            Check(Find.QuestManager.QuestsListForReading.Any(q => q.root == SeabedStarship.QuestDef && q.State == QuestState.Ongoing), "The seabed starship quest started (route A)");
            // 遺跡地圖收掉，之後不會再有遺跡訊號
            Map map = site.Map;
            ClearMechs();
            Current.Game.DeinitAndRemoveMap(map, false);
            if (!site.Destroyed)
            {
                site.Destroy();
            }
            Check(!RuinDef.Available && Picks(DepthTier.Deep, true) == 0, "No new ruin signal appears once decoded");
            phase = "saving";
            GameDataSaveLoader.SaveGame(SaveName + "_Ruin");
            phase = "loading";
            GameDataSaveLoader.LoadGame(SaveName + "_Ruin");
            wreckMap = null;
            exposedPawn = null;
            waitFrames = 60;
        }

        private static void RuinLoaded()
        {
            phase = "ruin after load";
            ScenPart_OrbitalHunters part = Hunters;
            Check(part.RuinDecoded && part.RuinDecodedTick > 0, "The decoded state was saved and loaded");
            Check(!RuinDef.Available, "The ruin signal stays gone after loading");
            CheckCrew("All three starting colonists are alive");
            ReportDeadColonists();
        }
    }
}
