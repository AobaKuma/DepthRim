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
    /// M8 路線 A ＝ 終局「海底星艦」（Docs/終局_海底星艦_機制設計.md）：
    /// 解讀遺跡資料就給星艦任務（每局一次），星艦放在海床；機庫有空氣、有屋頂，原版星艦零件完好、屬於玩家、休眠中；
    /// 沒裝導航核心不能啟動，裝上之後可以；啟動期間這張地圖算水面（鎖定等級上升）但耶和華之槍打不到，
    /// 說書人的一般威脅擋掉、改成水下進場的襲擊，追獵襲擊間隔縮短；啟動完成前不能發射。
    /// 一般遊戲用的古代設施：劇本裡不出現，地圖裡有星艦訊號資料與導航核心。
    /// 這組不發射（發射會結束遊戲），所以放在機巢組前面。
    /// </summary>
    public static partial class AutoTest
    {
        private static Quest StarshipQuest => Find.QuestManager.QuestsListForReading.FirstOrDefault(q => q.root == SeabedStarship.QuestDef);

        private static void StarshipQuestGiven()
        {
            Section("Decoding the ruin data gives the seabed starship quest (route A)");
            ScenPart_OrbitalHunters part = Hunters;
            if (!part.RuinDecoded)
            {
                part.DecodeRuin(Colonists.FirstOrDefault(p => p.MapHeld == StartMap_));
            }
            Quest quest = StarshipQuest;
            Check(quest != null && quest.State == QuestState.Ongoing, "The starship quest is ongoing", quest?.State.ToString());
            WorldObject_StarshipSite site = SeabedStarship.Site;
            Check(site != null, "The starship site is on the world map");
            if (site == null)
            {
                return;
            }
            Check(site.LandmarkDef?.defName == WorldObject_StarshipSite.LandmarkDefName && site.expireTick == -1, "It is the starship landmark and never fades");
            Check(OceanRouting.IsOcean(site.Tile) && WorldObject_Submarine.SeafloorAt(site.Tile) == DepthTier.Seabed, "It lies on the seabed",
                WorldObject_Submarine.SeafloorAt(site.Tile).ToString());
            float dist = Fortified.MissileWorldUtility.SurfaceTilesBetween(Fortified.MissileWorldUtility.TileCenter(StartMap_.Tile), Fortified.MissileWorldUtility.TileCenter(site.Tile));
            Info("Distance from the start map: " + dist.ToString("0.0") + " tiles");
            Check(site.Label == site.LandmarkDef.LabelCap.ToString(), "It is labelled without a sonar contact", site.Label);
            Check(site.GetComponent<EscapeShipComp>() != null, "It carries the vanilla escape ship comp");
            Check(SeabedStarship.TryGiveQuest(site.Tile) == null && Find.QuestManager.QuestsListForReading.Count(q => q.root == SeabedStarship.QuestDef) == 1,
                "There is only ever one starship quest");
            OceanLandmarkDef facility = DefDatabase<OceanLandmarkDef>.GetNamed("DR_Landmark_AncientFacility");
            Check(!facility.Available, "The general ancient facility never appears in this scenario");
        }

        private static void StarshipHangarMap()
        {
            Section("The hangar holds air and an intact, hibernating starship");
            WorldObject_StarshipSite site = SeabedStarship.Site;
            if (site == null)
            {
                Check(false, "The starship site exists");
                return;
            }
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.MapSize, site.def);
            CellRect hangar = GenStep_StarshipHangar.lastHangar;
            CellRect inner = hangar.ContractedBy(1);
            Check(inner.Cells.All(c => c.Roofed(map)), "The whole hangar is roofed");
            MapComponent_Flooding flooding = map.GetComponent<MapComponent_Flooding>();
            float level = flooding?.LevelAt(inner.CenterCell) ?? 1f;
            Check(level < 0.05f, "The hangar holds air", level.ToString("0.00"));
            Check(GenStep_StarshipHangar.lastOuterHatch.GetEdifice(map)?.def.defName == "DepthRim_PressureHatch"
                && GenStep_StarshipHangar.lastInnerHatch.GetEdifice(map)?.def.defName == "DepthRim_PressureHatch", "An airlock with two pressure hatches");
            Building_ShipReactor reactor = site.Reactor;
            Check(reactor != null && hangar.Contains(reactor.Position), "The ship reactor stands in the hangar");
            if (reactor == null)
            {
                return;
            }
            List<Building> parts = ShipUtility.ShipBuildingsAttachedTo(reactor).ToList();
            Check(parts.All(b => b.Faction == Faction.OfPlayer), "Every ship part belongs to the colony", parts.Count + " parts");
            Check(parts.All(b => b.HitPoints == b.MaxHitPoints), "Every ship part is intact");
            List<string> reasons = ShipUtility.LaunchFailReasons(reactor).ToList();
            Check(!reasons.Any(r => r.StartsWith("ShipReportMissingPart".Translate())), "No ship part is missing", string.Join(" | ", reasons));
            Check(site.ReactorComp.State == HibernatableStateDefOf.Hibernating, "The reactor hibernates");
            Check(reactor.charlonsReactor, "The reactor is wired to the quest (escape ship comp)");
            Check(inner.Cells.All(c => c.Roofed(map)), "The ship did not clear the hangar roof");
            List<Pawn> mechs = Mechs(map);
            Check(mechs.Count > 0 && mechs.All(m => m.TryGetComp<CompCanBeDormant>()?.Awake == false), "Ancient mechanoids sleep in the hangar", mechs.Count.ToString());
            Check(ExposureUtility.ForMap(map) != ExposureKind.Surface, "Before the startup the seabed map does not count as the surface", ExposureUtility.ForMap(map).ToString());
        }

        private static void StarshipNavCore()
        {
            Section("The reactor will not start until the navigation core is installed");
            WorldObject_StarshipSite site = SeabedStarship.Site;
            Map map = site?.Map;
            Building_ShipReactor reactor = site?.Reactor;
            Building_ShipComputerCore core = map?.listerBuildings.AllBuildingsColonistOfClass<Building_ShipComputerCore>().FirstOrDefault();
            if (reactor == null || core == null)
            {
                Check(false, "The reactor and the computer core exist");
                return;
            }
            ClearMechs();
            Command startup = ShipUtility.ShipStartupGizmos(reactor).OfType<Command>().FirstOrDefault();
            Check(startup != null && startup.Disabled, "Without the navigation core the startup button is disabled", startup?.disabledReason);
            // 從水下的起始地圖找人（其他地圖可能只剩他一個，帶走之後那張地圖會被收掉）
            Pawn pawn = Colonists.FirstOrDefault(p => p.Map == StartMap_ && !p.Downed) ?? Colonists.FirstOrDefault(p => p.Spawned && !p.Downed);
            if (pawn == null)
            {
                Check(false, "A colonist can walk to the hangar");
                return;
            }
            starshipVisitor = pawn;
            starshipHome = (pawn.Map, pawn.Position);
            IntVec3 near = CellFinder.RandomClosewalkCellNear(core.InteractionCell.IsValid ? core.InteractionCell : core.Position, map, 4,
                c => c.Standable(map) && c.Roofed(map) && GenStep_StarshipHangar.lastHangar.Contains(c));
            pawn.DeSpawn();
            GenSpawn.Spawn(pawn, near, map);
            Check(FloatMenuOptionProvider_InstallNavCore.NavCoreFor(pawn) == null, "No navigation core on the map yet");
            Thing nav = GenSpawn.Spawn(ThingMaker.MakeThing(SeabedStarship.NavCoreDef), CellFinder.RandomClosewalkCellNear(near, map, 3, c => c.Standable(map) && c.Roofed(map)), map);
            Check(FloatMenuOptionProvider_InstallNavCore.NavCoreFor(pawn) == nav, "The navigation core is within reach");
            Job job = JobMaker.MakeJob(StarshipDefOf.DepthRim_InstallNavCore, core, nav);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            int limit = JobDriver_InstallNavCore.InstallTicks + 900;
            int used = 0;
            string State() => used + " ticks: " + pawn.LabelShort + " " + pawn.Position + ", core " + core.Position + ", nav core " + (nav.Destroyed ? "used" : nav.PositionHeld.ToString())
                + ", job " + pawn.CurJobDef?.defName + " toil " + pawn.jobs.curDriver?.CurToilIndex + ", moving " + pawn.pather.Moving + ", capacity " + pawn.health.capacities.GetLevel(PawnCapacityDefOf.Moving).ToString("0.00")
                + ", " + pawn.GetStatValue(StatDefOf.MoveSpeed).ToString("0.00") + " cells/s, water " + map.Flooding().LevelAt(pawn.Position).ToString("0.00")
                + ", hediffs " + pawn.health.hediffSet.hediffs.Select(h => h.def.defName + " " + h.Severity.ToString("0.00")).ToCommaList();
            // 時限內沒裝完就先記下狀態，再多等一段：分得出是走得慢還是卡住
            for (; used < limit * 5 && !site.navCoreInstalled; used++)
            {
                if (used % limit == 0)
                {
                    Info("Installing, " + State());
                }
                TickFor(1);
            }
            Info("Done after " + State());
            Check(site.navCoreInstalled, "The colonist installed the navigation core", pawn.CurJobDef?.defName);
            Check(nav.Destroyed && map.listerThings.ThingsOfDef(SeabedStarship.NavCoreDef).Count == 0, "The navigation core was used up");
            startup = ShipUtility.ShipStartupGizmos(reactor).OfType<Command>().FirstOrDefault();
            Check(startup != null && !startup.Disabled, "Now the startup button works");
        }

        private static Pawn starshipVisitor;

        private static (Map map, IntVec3 cell) starshipHome;

        private static void StarshipStartup()
        {
            Section("During the startup: exposed to the hunters, raids come through the water, no launch yet");
            ScenPart_OrbitalHunters part = Hunters;
            WorldObject_StarshipSite site = SeabedStarship.Site;
            Map map = site?.Map;
            Building_ShipReactor reactor = site?.Reactor;
            if (reactor == null)
            {
                Check(false, "The reactor exists");
                return;
            }
            ShipUtility.StartupHibernatingParts(reactor);
            Check(site.StartingUp, "The reactor is starting up");
            Check(ExposureUtility.ForMap(map) == ExposureKind.Surface, "The starting ship counts as the surface for the lock level", ExposureUtility.ForMap(map).ToString());
            Check(!GodsGun.CanTarget(map), "Jehovah's Gun still cannot reach the seabed");
            Check(ShipUtility.LaunchFailReasons(reactor).Any(), "It cannot launch before the startup is complete");

            IncidentParms storyteller = new IncidentParms { target = map, points = 800f };
            Check(!IncidentDefOf.RaidEnemy.Worker.CanFireNow(storyteller), "Ordinary storyteller raids cannot target the starship map");

            int before = site.threats;
            int pawnsBefore = map.mapPawns.AllPawnsSpawned.Count(p => p.HostileTo(Faction.OfPlayer));
            int boardingBefore = map.listerThings.AllThings.Count(t => t.def.defName.Contains("Boarding"));
            bool ran = false;
            for (int i = 0; i < 4 && !ran; i++)
            {
                ran = site.RunThreat();
            }
            int pods = map.listerThings.AllThings.OfType<Skyfaller>().Count();
            int boarding = map.listerThings.AllThings.Count(t => t.def.defName.Contains("Boarding")) - boardingBefore;
            Check(ran && site.threats > before, "A startup raid fires", "sinking pods " + pods + ", boarding things " + boarding);
            Check(pods > 0 || boarding > 0 || map.mapPawns.AllPawnsSpawned.Count(p => p.HostileTo(Faction.OfPlayer)) > pawnsBefore, "It arrives through the water");

            // 襲擊進場就檢查完了：清掉襲擊者、殖民者回去，之後推進時間時不會打起來（不發射：發射會結束遊戲）
            ClearMechs();
            foreach (Pawn hostile in map.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList())
            {
                hostile.Destroy();
            }
            foreach (Thing craft in map.listerThings.AllThings.Where(t => t.def.defName.Contains("Boarding") && !t.Destroyed).ToList())
            {
                craft.Destroy();
            }
            if (starshipVisitor != null && !starshipVisitor.Dead)
            {
                starshipVisitor.jobs.StopAll();
                if (starshipHome.map != null && Find.Maps.Contains(starshipHome.map))
                {
                    if (starshipVisitor.Spawned)
                    {
                        starshipVisitor.DeSpawn();
                    }
                    GenSpawn.Spawn(starshipVisitor, starshipHome.cell, starshipHome.map);
                }
                else
                {
                    MovePawnTo(starshipVisitor, StartMap_);
                }
                Info("The visitor " + starshipVisitor.LabelShort + " went back to " + starshipVisitor.MapHeld?.Parent?.LabelCap);
            }
            // 啟動期間的追獵襲擊間隔
            Check(part.starshipRaidIntervalDays.max <= 1f, "Hunt raids come every 0.5–1 day during the startup", part.starshipRaidIntervalDays.ToString());
            int startTick = Find.TickManager.TicksGame;
            site.nextThreatTick = -1;
            TickFor(GenDate.TicksPerHour);
            Check(site.nextThreatTick > startTick && site.nextThreatTick - startTick <= WorldObject_StarshipSite.FirstThreatDays.max * GenDate.TicksPerDay + GenDate.TicksPerHour,
                "The next startup raid is scheduled soon", ((site.nextThreatTick - startTick) / (float)GenDate.TicksPerDay).ToString("0.00") + " days");

            // 啟動完成：只差冬眠艙裡有人
            foreach (Building b in ShipUtility.ShipBuildingsAttachedTo(reactor))
            {
                CompHibernatable h = b.TryGetComp<CompHibernatable>();
                if (h != null)
                {
                    h.State = HibernatableStateDefOf.Running;
                }
            }
            List<string> reasons = ShipUtility.LaunchFailReasons(reactor).ToList();
            Check(reasons.Count == 1 && reasons[0] == "ShipReportNoFullPods".Translate().ToString(), "Once running, only an occupied casket is missing for launch", string.Join(" | ", reasons));
            Check(!site.StartingUp && ExposureUtility.ForMap(map) != ExposureKind.Surface, "After the startup the map is the seabed again", ExposureUtility.ForMap(map).ToString());
            Check(StarshipQuest?.State == QuestState.Ongoing, "The quest waits for the launch");
            Check(!part.HuntEnded, "The hunt goes on until the launch");

            Current.Game.DeinitAndRemoveMap(map, false);
            Check(!site.Destroyed && StarshipQuest?.State == QuestState.Ongoing, "The site and the quest stay after leaving");
            ReportDeadColonists();
        }

        private static void StarshipFacility()
        {
            Section("The general ancient facility holds the starship signal data and the navigation core");
            OceanLandmarkDef def = DefDatabase<OceanLandmarkDef>.GetNamed("DR_Landmark_AncientFacility");
            List<PlanetTile> tiles = WorldComponent_OceanLandmarks.CandidateTiles(StartMap_.Tile, 20f);
            if (tiles.Count == 0)
            {
                Check(false, "A free ocean tile for the facility");
                return;
            }
            WorldObject_LandmarkSite site = WorldComponent_OceanLandmarks.Spawn(def, tiles.RandomElement()) as WorldObject_LandmarkSite;
            if (site == null)
            {
                Check(false, "The facility site was made");
                return;
            }
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.MapSize, site.def);
            Thing data = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("DepthRim_StarshipSignalData")).FirstOrDefault();
            Thing nav = map.listerThings.ThingsOfDef(SeabedStarship.NavCoreDef).FirstOrDefault();
            Check(data != null && GenStep_AncientRuin.lastVault.Contains(data.Position), "The starship signal data lies in the vault");
            Check(nav != null && GenStep_AncientRuin.lastVault.Contains(nav.Position), "The navigation core lies in the vault");
            Check(map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("DepthRim_RuinDataCore")).Count == 0, "No hunted-crew ruin data in the general facility");
            CompUseEffect_DecodeStarshipSignal comp = data?.TryGetComp<CompUseEffect_DecodeStarshipSignal>();
            Pawn pawn = Colonists.FirstOrDefault();
            Check(comp != null && pawn != null && !comp.CanBeUsedBy(pawn).Accepted, "With the starship already found, the signal cannot be decoded again");
            ClearMechs();
            Current.Game.DeinitAndRemoveMap(map, false);
            if (!site.Destroyed)
            {
                site.Destroy();
            }
            ReportDeadColonists();
        }
    }
}
