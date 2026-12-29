using DepthRim;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;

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
            harmony.Patch(AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)), prefix: new HarmonyMethod(typeof(AutoTest), nameof(KillPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Building_Door), "DoorOpen"), postfix: new HarmonyMethod(typeof(AutoTest), nameof(DoorOpenPostfix)));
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
            Info("DEATH in phase \"" + phase + "\", tick " + Find.TickManager.TicksGame + ": " + p.LabelShort + " " + p.ThingID + (crewAtStart.Contains(p.ThingID) ? " (starting crew)" : "")
                + ", " + p.ageTracker.AgeBiologicalYears + " y, at " + where + "; job " + p.CurJobDef?.defName + ", drafted " + p.Drafted
                + "; damage " + dinfo?.Def?.defName + " from " + dinfo?.Instigator?.def.defName + ", culprit " + exactCulprit?.def.defName
                + "; wears " + p.apparel?.WornApparel.Select(a => a.def.defName).ToCommaList()
                + "; hediffs " + p.health.hediffSet.hediffs.GroupBy(h => h.def.defName).Select(g => g.Key + " x" + g.Count() + " " + g.Sum(h => h.Severity).ToString("0.00")).ToCommaList());
        }

        public static void DoorOpenPostfix(Building_Door __instance)
        {
            if (logDoors && __instance.Spawned)
            {
                IEnumerable<string> near = GenRadial.RadialDistinctThingsAround(__instance.Position, __instance.Map, 2.9f, true).OfType<Pawn>()
                    .Select(p => p.def.defName + "@" + p.Position + " " + p.CurJobDef?.defName + (p.pather.Moving ? " to " + p.pather.Destination.Cell : ""));
                Info("Door " + __instance.Position + " opened at tick " + Find.TickManager.TicksGame + " by " + near.ToCommaList());
            }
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
