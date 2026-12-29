using DepthRim;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 診斷：玩家的人死掉、遺跡的艙門打開時，當場把原因寫進報告。等到檢查失敗才看，現場早就變了。
    /// </summary>
    public static partial class AutoTest
    {
        /// <summary>只在遺跡地圖那一步記錄開門。</summary>
        private static bool logDoors;

        public static void PatchDiagnostics(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(SeaDisturbance), "Withdraw"), prefix: new HarmonyMethod(typeof(AutoTest), nameof(WithdrawPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)), prefix: new HarmonyMethod(typeof(AutoTest), nameof(KillPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Building_Door), "DoorOpen"), postfix: new HarmonyMethod(typeof(AutoTest), nameof(DoorOpenPostfix)));
            harmony.Patch(AccessTools.Method(typeof(MentalStateHandler), nameof(MentalStateHandler.TryStartMentalState)), prefix: new HarmonyMethod(typeof(AutoTest), nameof(MentalStatePrefix)), postfix: new HarmonyMethod(typeof(AutoTest), nameof(MentalStatePostfix)));
            harmony.Patch(AccessTools.Method(typeof(Building), nameof(Building.Kill)) is System.Reflection.MethodInfo m && m.DeclaringType == typeof(Building) ? m : AccessTools.Method(typeof(Thing), nameof(Thing.Kill)),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(ThingKillPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Building), nameof(Building.DeSpawn)), prefix: new HarmonyMethod(typeof(AutoTest), nameof(BuildingDeSpawnPrefix)));
            harmony.Patch(AccessTools.PropertySetter(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted)), prefix: new HarmonyMethod(typeof(AutoTest), nameof(DraftedPrefix)));
        }

        /// <summary>
        /// 船員和潛水員不會隨機精神崩潰：心情不是這裡測的，崩潰的人會離開測試安排的位置（遺跡裡看守的人走出資料庫，吵醒機械）。
        /// 擋下的都寫進報告；測試或模組強制（forced）的照常發生。
        /// </summary>
        private static bool MentalStatePrefix(ref bool __result, Pawn ___pawn, MentalStateDef stateDef, bool forced)
        {
            if (!Active || forced || !___pawn.IsColonist)
            {
                return true;
            }
            if (withheldBreaks.Add(___pawn.ThingID + stateDef.defName))
            {
                Info("Mental break withheld: " + stateDef.defName + ", " + ___pawn.LabelShort + ", mood " + (___pawn.needs.mood?.CurLevel ?? -1f).ToString("0.00") + ", tick " + Find.TickManager.TicksGame);
            }
            __result = false;
            return false;
        }

        private static readonly HashSet<string> withheldBreaks = new HashSet<string>();

        /// <summary>開局船員精神崩潰：他會丟下測試安排的位置亂走，後面的失敗都是從這裡開始的。</summary>
        private static void MentalStatePostfix(bool __result, Pawn ___pawn, MentalStateDef stateDef, string reason, bool causedByMood)
        {
            if (__result && Active && crewAtStart.Contains(___pawn.ThingID))
            {
                Info("Mental state " + stateDef.defName + ": " + ___pawn.LabelShort + " " + ___pawn.PositionHeld + " on " + ___pawn.MapHeld?.Parent?.def.defName + ", tick " + Find.TickManager.TicksGame
                    + ", by mood " + causedByMood + ", mood " + (___pawn.needs.mood?.CurLevel ?? -1f).ToString("0.00") + ", food " + (___pawn.needs.food?.CurLevel ?? -1f).ToString("0.00")
                    + ", rest " + (___pawn.needs.rest?.CurLevel ?? -1f).ToString("0.00") + ", reason " + (reason ?? "none").Replace("\n", " | "));
            }
        }

        /// <summary>測試以外的東西解除了徵召：寫出是誰呼叫的。</summary>
        private static void DraftedPrefix(Pawn_DraftController __instance, bool value)
        {
            if (!value && __instance.Drafted && Active && crewAtStart.Contains(__instance.pawn.ThingID))
            {
                string from = string.Join(" < ", new System.Diagnostics.StackTrace(2).GetFrames().Take(6).Select(x => x.GetMethod()?.DeclaringType?.Name + "." + x.GetMethod()?.Name));
                Info("Undrafted: " + __instance.pawn.LabelShort + " " + __instance.pawn.PositionHeld + ", tick " + Find.TickManager.TicksGame + ", by " + from);
            }
        }

        public static void ThingKillPrefix(Thing __instance, DamageInfo? dinfo)
        {
            if (__instance is Building b)
            {
                BuildingKillPrefix(b, dinfo);
            }
        }

        public static void KillPrefix(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit)
        {
            Pawn p = __instance;
            if (p.Dead || p.Faction == null || p.Faction != Faction.OfPlayerSilentFail || !p.RaceProps.Humanlike)
            {
                return;
            }
            Map map = p.MapHeld;
            string where = map == null ? "no map" : map.Parent?.LabelCap + " " + p.PositionHeld + " " + p.PositionHeld.GetTerrain(map)?.defName + (p.PositionHeld.Roofed(map) ? " roofed" : " unroofed")
                + ", " + p.AmbientTemperature.ToString("0") + " C, " + map.weatherManager.curWeather?.defName + ", " + map.listerThings.ThingsOfDef(ThingDefOf.Fire).Count + " fires"
                + ", " + map.mapPawns.AllPawnsSpawned.Count(x => x.HostileTo(Faction.OfPlayer)) + " hostiles";
            if (crewTrail.TryGetValue(p.ThingID, out List<string> trail))
            {
                trail.ForEach(line => Info("  trail " + line));
            }
            Info("DEATH in phase \"" + phase + "\", tick " + Find.TickManager.TicksGame + ": " + p.LabelShort + " " + p.ThingID + (crewAtStart.Contains(p.ThingID) ? " (starting crew)" : "")
                + ", " + p.ageTracker.AgeBiologicalYears + " y, at " + where + "; job " + p.CurJobDef?.defName + ", drafted " + p.Drafted
                + "; damage " + dinfo?.Def?.defName + " from " + dinfo?.Instigator?.def.defName + ", culprit " + exactCulprit?.def.defName
                + "; wears " + p.apparel?.WornApparel.Select(a => a.def.defName).ToCommaList()
                + "; hediffs " + p.health.hediffSet.hediffs.GroupBy(h => h.def.defName).Select(g => g.Key + " x" + g.Count() + " " + g.Sum(h => h.Severity).ToString("0.00")).ToCommaList());
        }

        /// <summary>開局船員最近的行蹤（每 60 tick 一筆，留最後 60 筆），死亡時才寫進報告：只看死亡當下，分不出水是從哪裡來的。</summary>
        private static readonly Dictionary<string, List<string>> crewTrail = new Dictionary<string, List<string>>();

        public static void RecordCrewTrail()
        {
            CheckHullOpen();
            foreach (Pawn p in Find.Maps.SelectMany(m => m.mapPawns.FreeColonistsSpawned).Where(p => crewAtStart.Contains(p.ThingID)))
            {
                if (!crewTrail.TryGetValue(p.ThingID, out List<string> trail))
                {
                    crewTrail[p.ThingID] = trail = new List<string>();
                }
                MapComponent_Flooding flooding = p.Map.Flooding();
                Room room = p.GetRoom();
                trail.Add("t" + Find.TickManager.TicksGame + " " + p.Position + (p.Position.Roofed(p.Map) ? "" : " unroofed") + " water " + (flooding?.LevelAt(p.Position) ?? 0f).ToString("0.00")
                    + " room " + (room == null ? "none" : room.CellCount + " cells" + (room.IsDoorway ? " doorway" : "")) + ", " + p.CurJobDef?.defName + (p.pather.Moving ? " to " + p.pather.Destination.Cell : "")
                    + (p.Downed ? ", downed" : "") + (p.MentalStateDef != null ? ", " + p.MentalStateDef.defName : "") + ", breathes " + FloodingPawnEffects.CanBreatheUnderwater(p)
                    + (lastDoor != null ? "; last hatch " + lastDoor : ""));
                if (trail.Count > 60)
                {
                    trail.RemoveAt(0);
                }
                // 在有屋頂的地方泡到水：船殼進水了，或是他跑到不該去的地方。每人隔 5000 tick 最多寫一次
                if (p.Position.Roofed(p.Map) && (flooding?.LevelAt(p.Position) ?? 0f) >= 0.25f && !FloodingPawnEffects.CanBreatheUnderwater(p)
                    && (!lastSoaked.TryGetValue(p.ThingID, out int soaked) || Find.TickManager.TicksGame - soaked > 5000 || Find.TickManager.TicksGame < soaked))
                {
                    lastSoaked[p.ThingID] = Find.TickManager.TicksGame;
                    Info("Crew in water under a roof: " + p.LabelShort + " on " + p.Map.Parent?.def.defName + ", hull cell " + hullCell + " water " + (hullCell.IsValid && hullCell.InBounds(p.Map) ? flooding.LevelAt(hullCell) : -1f).ToString("0.00"));
                    trail.Skip(trail.Count - 25).ToList().ForEach(line => Info("  trail " + line));
                }
            }
        }

        private static readonly List<string> removedWalls = new List<string>();

        private static bool hullOpen;

        /// <summary>起始地圖上有牆或門被移除：先記著，船艙真的通到海裡時才寫出來。</summary>
        private static void BuildingDeSpawnPrefix(Building __instance)
        {
            if (Active && __instance.Spawned && __instance.Map == StartMap_ && (__instance is Building_Door || __instance.def.passability == Traversability.Impassable)
                && GenAdj.CellsAdjacent8Way(__instance).Any(c => c.InBounds(__instance.Map) && c.Roofed(__instance.Map)))
            {
                removedWalls.Add("t" + Find.TickManager.TicksGame + " " + __instance.def.defName + " " + __instance.Position + " in phase \"" + phase + "\" by "
                    + string.Join(" < ", new System.Diagnostics.StackTrace(2).GetFrames().Take(8).Select(x => x.GetMethod()?.DeclaringType?.Name + "." + x.GetMethod()?.Name)));
            }
        }

        /// <summary>船艙（地圖中央）和外海相通時，寫出最短通路上的每一格與最近移除的牆。</summary>
        private static void CheckHullOpen()
        {
            Map map = StartMap_;
            if (map == null || !map.Center.Roofed(map))
            {
                return;
            }
            bool open = (map.Center.GetRoom(map)?.CellCount ?? 0) > 2000;
            if (open == hullOpen)
            {
                return;
            }
            hullOpen = open;
            Info("Hull at " + map.Center + (open ? " open to the sea" : " closed again") + ", tick " + Find.TickManager.TicksGame + ", phase \"" + phase + "\"");
            if (open)
            {
                Dictionary<IntVec3, IntVec3> from = new Dictionary<IntVec3, IntVec3> { [map.Center] = map.Center };
                Queue<IntVec3> queue = new Queue<IntVec3>(new[] { map.Center });
                IntVec3 end = IntVec3.Invalid;
                while (queue.Count > 0 && !end.IsValid)
                {
                    IntVec3 c = queue.Dequeue();
                    foreach (IntVec3 d in GenAdj.CardinalDirections)
                    {
                        IntVec3 n = c + d;
                        if (!n.InBounds(map) || from.ContainsKey(n) || n.Impassable(map) || n.GetDoor(map) != null)
                        {
                            continue;
                        }
                        from[n] = c;
                        if (!n.Roofed(map))
                        {
                            end = n;
                            break;
                        }
                        queue.Enqueue(n);
                    }
                }
                for (IntVec3 c = end; c.IsValid && c != map.Center; c = from[c])
                {
                    Info("  path " + c + " " + c.GetTerrain(map).defName + (c.Roofed(map) ? "" : " unroofed") + " " + string.Join("+", c.GetThingList(map).Select(t => t.def.defName))
                        + " | sides " + string.Join(" ", GenAdj.CardinalDirections.Select(d => (c + d).GetEdifice(map)?.def.defName ?? "-")));
                }
                removedWalls.Skip(removedWalls.Count - 15).ToList().ForEach(line => Info("  removed " + line));
            }
        }

        private static readonly Dictionary<string, int> lastSoaked = new Dictionary<string, int>();

        /// <summary>艙門、耐壓牆被打掉（不含測試自己的 Destroy）。</summary>
        public static void BuildingKillPrefix(Building __instance, DamageInfo? dinfo)
        {
            if (Active && __instance.Spawned && __instance.Faction == Faction.OfPlayer && (__instance is Building_WatertightDoor || __instance.def.defName.Contains("PressureHull")))
            {
                Info("Hull broken: " + __instance.def.defName + " " + __instance.Position + " on " + __instance.Map.Parent?.def.defName + ", tick " + Find.TickManager.TicksGame
                    + ", by " + (dinfo?.Def?.defName ?? "no damage") + " from " + (dinfo?.Instigator?.LabelShort ?? "nobody"));
            }
        }

        private static string lastDoor;

        public static void DoorOpenPostfix(Building_Door __instance)
        {
            if (__instance is Building_WatertightDoor hatch && hatch.Spawned && hatch.FloodedSide)
            {
                lastDoor = hatch.Position + " at t" + Find.TickManager.TicksGame + " by " + GenRadial.RadialDistinctThingsAround(hatch.Position, hatch.Map, 1.9f, true).OfType<Pawn>()
                    .Select(p => p.LabelShort + "@" + p.Position + " " + p.CurJobDef?.defName + (p.pather.Moving ? " to " + p.pather.Destination.Cell : "")).ToCommaList();
            }
            if (logDoors && __instance.Spawned)
            {
                IEnumerable<string> near = GenRadial.RadialDistinctThingsAround(__instance.Position, __instance.Map, 2.9f, true).OfType<Pawn>()
                    .Select(p => p.def.defName + "@" + p.Position + " " + p.CurJobDef?.defName + (p.pather.Moving ? " to " + p.pather.Destination.Cell : ""));
                Info("Door " + __instance.Position + " opened at tick " + Find.TickManager.TicksGame + " by " + near.ToCommaList());
            }
        }

        /// <summary>還在水裡的襲擊者被收回（不跳上來）：寫出理由，正常只發生在撤退時。</summary>
        private static void WithdrawPrefix(SeaDisturbance __instance, Pawn pawn, IntVec3 ___edge)
        {
            Map map = __instance.Map;
            Lord lord = pawn.GetLord();
            Info("Raider withdrawn, tick " + Find.TickManager.TicksGame + ": hostile " + pawn.HostileTo(Faction.OfPlayer) + ", lord " + (lord?.CurLordToil?.GetType().Name ?? "none")
                + " for " + (lord?.ticksInToil ?? -1) + " ticks, lost violently " + (lord?.numPawnsLostViolently ?? -1) + "/" + (lord?.numPawnsEverGained ?? -1)
                + ", damage " + map.damageWatcher.DamageTakenEver + " of colony " + (lord?.initialColonyHealthTotal ?? -1f)
                + ", edge " + ___edge + " deck " + SeaEmergence.IsDeckEdge(___edge, map) + " landing " + SeaEmergence.TryFindLanding(___edge, map, out _)
                + " reaches colony " + map.reachability.CanReachColony(___edge) + ", player buildings " + map.listerBuildings.allBuildingsColonist.Count
                + ", colonists " + map.mapPawns.FreeColonistsSpawned.Select(p => p.LabelShort + (p.Downed ? " downed" : "") + " " + p.Position + " " + p.CurJobDef?.defName).ToCommaList());
        }

        // ---------------------------------------------------------------- isolation between groups

        /// <summary>開局三名殖民者的 ThingID（StartMap 記下，之後死了、換了人都查得到）。</summary>
        private static readonly List<string> crewAtStart = new List<string>();

        /// <summary>開局時第一名殖民者的位置（船殼裡）。</summary>
        private static IntVec3 hullCell = IntVec3.Invalid;

        /// <summary>
        /// 隨機開局格不受種子控制，可能落在只有幾格的內海：任務地點、遺跡、星艦、敵艇距離都放不下，失敗的是位置而不是功能。
        /// 重抽到附近有夠大的海、也有深海與海床為止。
        /// </summary>
        private static void ChooseStartInOpenSea()
        {
            if (GenCommandLine.TryGetCommandLineArg("drstart", out string forced) && int.TryParse(forced, out int startTile))
            {
                Find.GameInitData.startingTile = new PlanetTile(startTile, Find.WorldGrid.Surface);
                Info("Start " + Find.GameInitData.startingTile + " (given)");
                return;
            }
            for (int i = 1; i <= 200; i++)
            {
                Find.GameInitData.ChooseRandomStartingTile();
                PlanetTile ocean = ScenPart_SubmarineStart.Current?.FindOceanStart(Find.GameInitData.startingTile) ?? PlanetTile.Invalid;
                if (!ocean.Valid)
                {
                    continue;
                }
                List<PlanetTile> sea = WorldComponent_OceanLandmarks.CandidateTiles(ocean, 20f);
                int deep = sea.Count(t => WorldObject_Submarine.SeafloorAt(t) == DepthTier.Deep);
                int seabed = sea.Count(t => WorldObject_Submarine.SeafloorAt(t) == DepthTier.Seabed);
                if (sea.Count >= 200 && deep >= 5 && seabed >= 5)
                {
                    Info("Start " + Find.GameInitData.startingTile + " (draw " + i + "): " + sea.Count + " sea tiles within 20, " + deep + " deep, " + seabed + " seabed");
                    return;
                }
            }
            Check(false, "Found a start tile in open sea");
        }

        /// <summary>一組結束時，把它留下的殖民者（與屍體）清掉：沒有潛水裝備的模特兒會在之後的組裡溺死、寄死亡信件、被當成船員。</summary>
        private static void RemoveLeftoverColonists(string group)
        {
            if (crewAtStart.Count == 0)
            {
                return;
            }
            bool Extra(Pawn p) => p != null && p.RaceProps.Humanlike && p.Faction == Faction.OfPlayer && !crewAtStart.Contains(p.ThingID);
            foreach (Map map in Find.Maps)
            {
                List<Thing> left = map.mapPawns.AllPawns.Where(Extra).Cast<Thing>()
                    .Concat(map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).Where(t => Extra((t as Corpse)?.InnerPawn))).ToList();
                foreach (Thing t in left.Where(t => !t.Destroyed))
                {
                    Info("Removed " + t.LabelShort + " " + t.ThingID + " left behind by group " + group);
                    t.Destroy();
                }
            }
        }

        /// <summary>
        /// 開局船員要在殘骸甲板上站好幾天（鎖定、耶和華之槍），天氣與火災不是這裡測的：海面地圖維持晴天、撲滅火、船員不失溫也不中暑。
        /// </summary>
        public static void CalmSeaSurface()
        {
            foreach (Map map in Find.Maps.Where(SeaSurface.IsSeaSurfaceMap))
            {
                List<Pawn> crew = map.mapPawns.FreeColonistsSpawned.Where(p => crewAtStart.Contains(p.ThingID)).ToList();
                if (crew.Count == 0)
                {
                    continue;
                }
                List<Thing> fires = map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList();
                if (fires.Count > 0)
                {
                    Info("Put out " + fires.Count + " fires on " + map.Parent?.LabelCap + " in phase \"" + phase + "\", tick " + Find.TickManager.TicksGame + ", weather "
                        + map.weatherManager.curWeather.defName + ", near " + fires[0].Position + ", crew at " + crew[0].Position);
                    fires.ForEach(f => f.Destroy());
                }
                if (map.weatherManager.curWeather != WeatherDefOf.Clear)
                {
                    map.weatherManager.TransitionTo(WeatherDefOf.Clear);
                }
                foreach (Hediff h in crew.SelectMany(p => p.health.hediffSet.hediffs).Where(h => h.def == HediffDefOf.Hypothermia || h.def == HediffDefOf.Heatstroke).ToList())
                {
                    if (h.Severity > 0.2f)
                    {
                        Info(h.pawn.LabelShort + " had " + h.def.defName + " " + h.Severity.ToString("0.00") + " at " + h.pawn.AmbientTemperature.ToString("0") + " C in phase \"" + phase + "\"");
                    }
                    h.pawn.health.RemoveHediff(h);
                }
            }
        }

        /// <summary>開局的三名船員都活著，而且沒有多出別的殖民者（死一個又多一個時，只數人數看不出來）。</summary>
        private static void CheckCrew(string what)
        {
            List<Pawn> now = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists;
            int crew = now.Count(p => crewAtStart.Contains(p.ThingID) && ExposureUtility.Counts(p));
            Check(crew == 3 && Colonists.Count == 3, what, crew + " of 3, " + Colonists.Count + " colonists");
        }

        /// <summary>船殼裡一格乾的、空的位置（開局殖民者附近）。</summary>
        private static IntVec3 DryHullCell(Map map)
        {
            MapComponent_Flooding flooding = map.Flooding();
            IntVec3 near = hullCell.IsValid ? hullCell : map.Center;
            return map.AllCells.Where(c => c.Roofed(map) && c.Standable(map) && flooding.LevelAt(c) <= 0f && c.GetFirstPawn(map) == null)
                .OrderBy(c => c.DistanceToSquared(near)).FirstOrFallback(IntVec3.Invalid);
        }
    }
}
