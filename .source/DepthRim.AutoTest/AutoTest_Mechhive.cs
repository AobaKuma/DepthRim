using DepthRim;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI.Group;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// M7 路線 B（奧德賽機巢，設計稿 §7.2）：解讀遺跡資料後淺海出現墜毀的機械船（不會被聲納隨機掃到、只有一艘）；
    /// 船上有原版的重力引擎、機械船殘塊與重力石板；檢查引擎後直接生成劇本的機巢任務，機巢放在軌道層（海洋層上的玩家也找得到）；
    /// 原版重力核心任務鏈不再給第二座機巢；重力基座能蓋在海面的浮動船體平台上、不能蓋在開放海面；
    /// 大腦核心處理掉之後，鎖定與耶和華之槍的倒數取消、鎖定等級不再變動，存讀檔後仍然停用。
    /// 這組會結束追獵，所以排在最後。沒有奧德賽時整組跳過。
    /// </summary>
    public static partial class AutoTest
    {
        private static WorldObject_LandmarkSite CrashSite => Find.WorldObjects.AllWorldObjects.OfType<WorldObject_LandmarkSite>()
            .FirstOrDefault(s => s.LandmarkDef?.defName == ScenPart_OrbitalHunters.CrashLandmarkDefName);

        private static bool SkipWithoutOdyssey()
        {
            if (ModsConfig.OdysseyActive)
            {
                return false;
            }
            Info("Odyssey is not active: route B is skipped");
            return true;
        }

        private static void MechhiveCrashSite()
        {
            Section("Decoding the ruin data marks a crashed mechanoid ship in the shallows");
            if (SkipWithoutOdyssey())
            {
                return;
            }
            ScenPart_OrbitalHunters part = Hunters;
            int letters = Find.LetterStack.LettersListForReading.Count;
            bool decodedHere = !part.RuinDecoded;
            if (decodedHere)
            {
                part.DecodeRuin(Colonists.FirstOrDefault(p => p.MapHeld == StartMap_));
            }
            WorldObject_LandmarkSite site = CrashSite;
            Check(part.CrashSiteSpawned && site != null, "The crashed mechanoid ship is on the world map");
            if (site == null)
            {
                return;
            }
            if (decodedHere)
            {
                Check(LetterSince(letters, "DepthRim.HuntedCrew.CrashSiteLabel"), "A letter marks its location");
            }
            Check(OceanRouting.IsOcean(site.Tile), "It lies on the ocean layer");
            DepthTier tier = WorldObject_Submarine.SeafloorAt(site.Tile);
            Check(tier == DepthTier.Shallow, "It lies in the shallows", tier.ToString());
            Check(site.expireTick == -1, "It never fades");
            Check(part.SpawnCrashSite(site.Tile) == null && Find.WorldObjects.AllWorldObjects.OfType<WorldObject_LandmarkSite>()
                .Count(s => s.LandmarkDef?.defName == ScenPart_OrbitalHunters.CrashLandmarkDefName) == 1, "There is only ever one");
            OceanLandmarkDef def = site.LandmarkDef;
            int picks = 0;
            for (int i = 0; i < 300; i++)
            {
                if (WorldComponent_OceanLandmarks.PickFor(DepthTier.Shallow, true, out OceanLandmarkDef d) && d == def)
                {
                    picks++;
                }
            }
            Check(picks == 0, "Sonar never finds it at random", picks.ToString());
        }

        private static void MechhiveCrashMap()
        {
            Section("The crashed ship holds a grav engine; inspecting it brings the mechhive");
            if (SkipWithoutOdyssey())
            {
                return;
            }
            ScenPart_OrbitalHunters part = Hunters;
            WorldObject_LandmarkSite site = CrashSite;
            if (site == null)
            {
                Check(false, "The crash site exists");
                return;
            }
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.MapSize, site.def);
            Building_GravEngine engine = map.listerThings.ThingsOfDef(ThingDefOf.GravEngine).OfType<Building_GravEngine>().FirstOrDefault();
            Check(engine != null && engine.Position == GenStep_CrashedMechShip.lastEngine, "A grav engine lies at the crash site");
            Check(engine != null && engine.Faction == null, "Nobody owns it yet");
            Check(engine != null && engine.def.Minifiable, "It can be uninstalled and carried away");
            int chunks = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("ShipChunk_Mech")).Count;
            Check(chunks >= 3, "Mechanoid ship chunks lie around it", chunks.ToString());
            List<Thing> panels = map.listerThings.ThingsOfDef(ThingDefOf.GravlitePanel);
            int count = panels.Sum(t => t.stackCount);
            Check(count >= 250 && count <= 375 && panels.All(t => t.IsForbidden(Faction.OfPlayer)), "Gravlite panels to salvage (forbidden at first)", count.ToString());
            Check(ExposureUtility.ForMap(map) == ExposureKind.Shallow, "The shallow crash site pauses the lock level", ExposureUtility.ForMap(map).ToString());
            Check(!part.MechhiveQuestGiven, "No mechhive quest before the inspection");

            // 海洋層的格子沒有相連的軌道層，所以原版找不到機巢的位置；劇本的 root 換成正上方的地表格
            PlanetTile ocean = StartMap_.Tile;
            PlanetTile surface = QuestNode_Root_HuntedCrewMechhive.SurfaceRootFor(ocean);
            Check(!Find.WorldGrid.TryGetFirstAdjacentLayerOfDef(ocean, PlanetLayerDefOf.Orbit, out _), "The ocean layer has no orbit next to it (why vanilla fails)");
            Check(surface != ocean && Find.WorldGrid.TryGetFirstAdjacentLayerOfDef(surface, PlanetLayerDefOf.Orbit, out _), "The tile above the submarine reaches orbit");

            if (engine == null)
            {
                return;
            }
            int quests = Find.QuestManager.QuestsListForReading.Count;
            engine.Inspect(silent: true);
            Check(Find.ResearchManager.gravEngineInspected && engine.Faction == Faction.OfPlayer, "Inspecting the engine makes it the colony's");
            Check(part.MechhiveQuestGiven, "The scenario's mechhive quest was generated");
            List<Quest> added = Find.QuestManager.QuestsListForReading.Skip(quests).ToList();
            Quest hive = added.FirstOrDefault(q => q.root?.defName == "DepthRim_HuntedCrew_Mechhive");
            Check(hive != null && hive.State == QuestState.Ongoing, "It is accepted and ongoing", string.Join(", ", added.Select(q => q.root?.defName + " " + q.State)));
            Check(added.Any(q => q.root == QuestScriptDefOf.GravEngine), "The vanilla gravship quest started too");
            WorldObject mechhive = Find.WorldObjects.AllWorldObjects.FirstOrDefault(o => o.def == WorldObjectDefOf.Mechhive);
            Check(mechhive != null && mechhive.Tile.LayerDef == PlanetLayerDefOf.Orbit, "The mechhive is in orbit", mechhive?.Tile.LayerDef?.defName);
            QuestScriptDef vanilla = DefDatabase<QuestScriptDef>.GetNamed("Gravcore_Mechhive");
            Check(!vanilla.CanRun(StorytellerUtility.DefaultThreatPointsNow(Find.World), Find.World), "The vanilla gravcore chain will not give a second mechhive");
            int before = added.Count(q => q.root?.defName == "DepthRim_HuntedCrew_Mechhive");
            part.Notify_GravEngineInspected();
            Check(Find.QuestManager.QuestsListForReading.Count(q => q.root?.defName == "DepthRim_HuntedCrew_Mechhive") == before, "Inspecting again gives no second quest");

            ClearMechs();
            Current.Game.DeinitAndRemoveMap(map, false);
            if (!site.Destroyed)
            {
                site.Destroy();
            }
        }

        private static void MechhiveSubstructure()
        {
            Section("Gravship substructure goes on the floating hull platform, not on open sea");
            if (SkipWithoutOdyssey())
            {
                return;
            }
            Map wreck = EnsureWreckMap();
            TerrainDef sub = DefDatabase<TerrainDef>.GetNamedSilentFail("Substructure");
            TerrainDef deck = DefDatabase<TerrainDef>.GetNamed("DepthRim_HullPlatform");
            IntVec3 onDeck = wreck.AllCells.FirstOrDefault(c => c.GetTerrain(wreck) == deck && c.GetEdifice(wreck) == null);
            IntVec3 sea = wreck.AllCells.FirstOrDefault(c => SeaSurface.IsOpenSea(c, wreck));
            Check(sub != null && onDeck.IsValid && GenConstruct.CanBuildOnTerrain(sub, onDeck, wreck, Rot4.North), "Substructure can be built on the hull platform", onDeck.ToString());
            Check(sub != null && sea.IsValid && !GenConstruct.CanBuildOnTerrain(sub, sea, wreck, Rot4.North), "but not on open sea", sea.ToString());
        }

        private static void MechhiveHuntEnd()
        {
            Section("Dealing with the cerebrex core ends the hunt");
            ScenPart_OrbitalHunters part = Hunters;
            HuntLock wreckLock = LockWreck();
            HuntLock startLock = LockStartMap();
            if (wreckLock != null)
            {
                part.StartGodsGun(wreckLock);
            }
            Check(part.Locks.Count == 2 && wreckLock?.GunCharging == true, "Two maps are locked and Jehovah's Gun is charging", part.Locks.Count.ToString());
            int letters = Find.LetterStack.LettersListForReading.Count;
            // 原版 CompCerebrexCore.DeactivateCore 對劇本裡第一個 ScenPart_PursuingMechanoids 呼叫的就是這個
            ((ScenPart_PursuingMechanoids)part).Notify_QuestCompleted();
            TickFor(5);
            Check(part.HuntEnded && part.HuntEndHandled, "The hunt is over");
            Check(part.Locks.Count == 0, "Every lock, raid and countdown is cancelled", part.Locks.Count.ToString());
            Check(Find.LetterStack.LettersListForReading.Skip(letters).OfType<ChoiceLetter>()
                .Any(x => x.Label == "DepthRim.HuntedCrew.HuntEndedLabel".Translate() && x.Text == "DepthRim.HuntedCrew.HuntEndedTextGun".Translate()), "A letter says so (and that the gun went dark)");
            Dictionary<Pawn, float> left = Colonists.ToDictionary(p => p, p => part.LockLevelOf(p)?.levelTicks ?? -1f);
            TickFor(ScenPart_OrbitalHunters.Interval * 3);
            Check(Colonists.All(p => part.LockLevelOf(p)?.levelTicks == left[p]), "Lock levels no longer change");
            Check(part.Locks.Count == 0 && BeamsEverywhere() == 0, "Exhausted colonists on the surface are not locked again, and no beam falls");
            Check(!new Alert_HuntedExposure().GetReport().active, "The exposure alert is gone");
            phase = "saving";
            GameDataSaveLoader.SaveGame(SaveName + "_Hive");
            phase = "loading";
            GameDataSaveLoader.LoadGame(SaveName + "_Hive");
            wreckMap = null;
            exposedPawn = null;
            waitFrames = 60;
        }

        private static void MechhiveLoaded()
        {
            phase = "hunt over after load";
            ScenPart_OrbitalHunters part = Hunters;
            Check(part.HuntEnded && part.HuntEndHandled, "The hunt stays over after loading");
            int letters = Find.LetterStack.LettersListForReading.Count;
            TickFor(ScenPart_OrbitalHunters.Interval * 2);
            Check(part.Locks.Count == 0, "Still nothing is locked");
            Check(!LetterSince(letters, "DepthRim.HuntedCrew.HuntEndedLabel"), "The end letter is not sent twice");
            if (ModsConfig.OdysseyActive)
            {
                Check(part.MechhiveQuestGiven && part.CrashSiteSpawned, "The route B flags were saved and loaded");
            }
            Map wreck = EnsureWreckMap();
            foreach (Pawn p in Colonists.Where(p => p.MapHeld == wreck).ToList())
            {
                MovePawnTo(p, StartMap_);
            }
            Check(Colonists.Count == 3, "All three starting colonists are alive", Colonists.Count.ToString());
            foreach (Map m in Find.Maps)
            {
                List<Pawn> hostile = m.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList();
                if (hostile.Any())
                {
                    Info("Hostiles on " + m.Parent?.def.defName + ": " + string.Join(", ", hostile.Select(p => p.kindDef.defName + "@" + p.Position + " " + p.mindState.duty?.def.defName + " lord " + p.GetLord()?.LordJob?.GetType().Name)));
                }
            }
            ReportDeadColonists();
        }
    }
}
