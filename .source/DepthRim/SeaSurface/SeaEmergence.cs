using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace DepthRim
{
    [DefOf]
    public static class SeaEmergenceDefOf
    {
        public static ThingDef DepthRim_FullHelmet;
        public static ThingDef DepthRim_WraithVeil;
        public static ThingDef DepthRim_SeaDisturbance;
        public static ThingDef DepthRim_PawnFlyer_SeaLeap;
        public static JobDef DepthRim_DiveIntoSea;
        public static DutyDef DepthRim_DiveAway;
        public static RaidStrategyDef DepthRim_SeaEmergence;
        public static PawnsArrivalModeDef DepthRim_SeaEmergenceArrival;
        public static IncidentDef DepthRim_SeaEmergenceRaid;
        public static PawnGroupKindDef DepthRim_FrogmanRaid;

        /// <summary>原版的水柱。</summary>
        public static FleckDef GroundWaterSplash;

        static SeaEmergenceDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(SeaEmergenceDefOf));
        }
    }

    /// <summary>
    /// 水中浮現襲擊的位置判斷。只在水面層：襲擊者從海面躍出，跳到浮船、甲板的邊緣內側。平台層離海面太高，不會被打。
    /// </summary>
    public static class SeaEmergence
    {
        /// <summary>浮現點離甲板邊緣最遠／最近幾格。</summary>
        public const int MaxDistance = 4;

        public const int MinDistance = 2;

        /// <summary>落點離甲板邊緣最遠幾格。</summary>
        public const float LandingRadius = 6f;

        /// <summary>空曠的海面。</summary>
        public static bool IsClearSea(IntVec3 c, Map map)
        {
            return SeaSurface.ShowsSea(c, map) && c.GetEdifice(map) == null;
        }

        /// <summary>甲板邊緣：站得住、露天、緊鄰海（四方向）。</summary>
        public static bool IsDeckEdge(IntVec3 c, Map map)
        {
            if (!c.InBounds(map) || SeaSurface.ShowsSea(c, map) || !c.Standable(map) || c.Roofed(map))
            {
                return false;
            }
            for (int i = 0; i < 4; i++)
            {
                if (SeaSurface.ShowsSea(c + GenAdj.CardinalDirections[i], map))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 找一處浮現點：<paramref name="water"/> 是海面上的格子，<paramref name="edge"/> 是對應的甲板邊緣（走得到玩家的人或建築，而且旁邊有空格可以落腳：
        /// 只有一個人站在一格大的甲板碎片上時沒有，不檢查的話襲擊信件發了、人卻全部消失）。
        /// </summary>
        public static bool TryFindSpot(Map map, out IntVec3 water, out IntVec3 edge)
        {
            foreach (IntVec3 c in map.AllCells.Where(c => IsDeckEdge(c, map)).InRandomOrder())
            {
                if (TryFindWater(c, map, out water) && map.reachability.CanReachColony(c) && TryFindLanding(c, map, out _))
                {
                    edge = c;
                    return true;
                }
            }
            water = IntVec3.Invalid;
            edge = IntVec3.Invalid;
            return false;
        }

        /// <summary>從甲板邊緣往外找一塊 3×3 的空曠海面，越遠越好。</summary>
        public static bool TryFindWater(IntVec3 edge, Map map, out IntVec3 water)
        {
            for (int dist = MaxDistance; dist >= MinDistance; dist--)
            {
                for (int i = 0; i < 4; i++)
                {
                    IntVec3 dir = GenAdj.CardinalDirections[i];
                    IntVec3 c = edge + dir * dist;
                    if (SeaSurface.ShowsSea(edge + dir, map) && CellRect.CenteredOn(c, 1).Cells.All(x => IsClearSea(x, map)))
                    {
                        water = c;
                        return true;
                    }
                }
            }
            water = IntVec3.Invalid;
            return false;
        }

        /// <summary>跳上甲板的落點：邊緣附近露天、站得住、沒人、和邊緣同一片甲板的格子。</summary>
        public static bool TryFindLanding(IntVec3 edge, Map map, out IntVec3 landing)
        {
            landing = IntVec3.Invalid;
            if (!IsDeckEdge(edge, map))
            {
                return false;
            }
            return GenRadial.RadialCellsAround(edge, LandingRadius, useCenter: true)
                .Where(c => c.InBounds(map) && !SeaSurface.ShowsSea(c, map) && c.Standable(map) && !c.Roofed(map) && !c.Fogged(map)
                    && c.GetDoor(map) == null && c.GetFirstPawn(map) == null && GenSight.LineOfSight(edge, c, map)
                    && map.reachability.CanReach(edge, c, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors)))
                .TryRandomElement(out landing);
        }

        /// <summary>撤退時跳海的位置：最近的、走得到的甲板邊緣。</summary>
        public static bool TryFindDiveCell(Pawn pawn, out IntVec3 cell)
        {
            Map map = pawn.Map;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(pawn.Position, 50f, useCenter: true))
            {
                if (IsDeckEdge(c, map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                {
                    cell = c;
                    return true;
                }
            }
            return map.AllCells.Where(c => IsDeckEdge(c, map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly)).TryRandomElement(out cell);
        }

        /// <summary>可以被襲擊的地圖：水面層、有玩家的人或建築，而且有跳得上去的甲板邊緣。</summary>
        public static bool CanRaid(Map map)
        {
            return SeaLevels.IsSeaLevel(map)
                && (map.mapPawns.FreeColonistsSpawnedCount > 0 || map.listerBuildings.allBuildingsColonist.Count > 0)
                && TryFindSpot(map, out _, out _);
        }

        /// <summary>
        /// 躍出／跳進海面的水柱。不用原版的 PawnEmergeFromWater：它帶的 WaterChurnNoise 在這片自訂海面上會畫成一團黃霧。
        /// </summary>
        public static void EmergeEffect(IntVec3 c, Map map, bool large)
        {
            Vector3 at = c.ToVector3Shifted();
            float scale = large ? 5f : 2.5f;
            if (at.ShouldSpawnMotesAt(map))
            {
                for (int i = 0; i < 3; i++)
                {
                    map.flecks.CreateFleck(FleckMaker.GetDataStatic(at + Gen.RandomHorizontalVector(0.3f), map, SeaEmergenceDefOf.GroundWaterSplash, scale * Rand.Range(0.7f, 1.2f)));
                }
                for (int i = 0; i < 6; i++)
                {
                    FleckMaker.WaterSplash(at + Gen.RandomHorizontalVector(0.9f), map, scale * Rand.Range(0.5f, 0.9f), 1.5f);
                }
            }
            SoundDefOf.EmergeFromWater.PlayOneShot(new TargetInfo(c, map));
        }
    }

    /// <summary>
    /// 水面異動：裝著還沒跳出來的襲擊者（作用等同原版的 PitBurrow）。預兆期間海面下的黑影變大、水面翻騰，
    /// 時間到後每隔 <see cref="LeapInterval"/> 跳出一人，跳完就消失。
    /// </summary>
    [StaticConstructorOnStartup]
    public class SeaDisturbance : Thing, IThingHolder
    {
        public static readonly IntRange WarningTicks = new IntRange(480, 660);

        public static readonly IntRange LeapInterval = new IntRange(20, 45);

        private const int MaxShadows = 6;

        private static readonly Material ShadowMat = MaterialPool.MatFrom("Things/Skyfaller/SkyfallerShadowCircle", ShaderDatabase.Transparent, new Color(0.02f, 0.08f, 0.12f));

        private ThingOwner<Pawn> pawns;

        private IntVec3 edge;

        private int startTick;

        private int nextLeapTick;

        private bool leaping;

        public SeaDisturbance()
        {
            pawns = new ThingOwner<Pawn>(this);
        }

        public int PawnsWaiting => pawns.Count;

        public int NextLeapTick => nextLeapTick;

        /// <summary>預兆的進度 0..1。</summary>
        private float Progress => leaping ? 1f : Mathf.InverseLerp(startTick, nextLeapTick, Find.TickManager.TicksGame);

        public static SeaDisturbance Make(IntVec3 water, IntVec3 edge, Map map, IEnumerable<Pawn> emerging, int extraDelay)
        {
            SeaDisturbance d = (SeaDisturbance)ThingMaker.MakeThing(SeaEmergenceDefOf.DepthRim_SeaDisturbance);
            d.edge = edge;
            d.startTick = Find.TickManager.TicksGame;
            d.nextLeapTick = d.startTick + WarningTicks.RandomInRange + extraDelay;
            foreach (Pawn p in emerging)
            {
                d.pawns.TryAddOrTransfer(p);
            }
            return (SeaDisturbance)GenSpawn.Spawn(d, water, map);
        }

        public ThingOwner GetDirectlyHeldThings() => pawns;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned)
            {
                return;
            }
            TickChurn();
            if (Find.TickManager.TicksGame < nextLeapTick)
            {
                return;
            }
            if (!leaping)
            {
                leaping = true;
                if (Find.CurrentMap == Map)
                {
                    Find.CameraDriver.shaker.DoShake(0.1f, 60);
                }
            }
            if (pawns.Count > 0)
            {
                Leap(pawns[0]);
                nextLeapTick = Find.TickManager.TicksGame + LeapInterval.RandomInRange;
            }
            if (pawns.Count == 0)
            {
                Destroy();
            }
        }

        private void TickChurn()
        {
            if (Rand.MTBEventOccurs(Mathf.Lerp(50f, 10f, Progress), 1f, 1f))
            {
                FleckMaker.WaterSplash(DrawPos + Gen.RandomHorizontalVector(1.3f), Map, Mathf.Lerp(0.8f, 2f, Progress), 0.6f);
            }
        }

        private void Leap(Pawn pawn)
        {
            Map map = Map;
            Lord lord = pawn.GetLord();
            // 撤退或停戰了：還在水裡的人不用再上來
            if (!pawn.HostileTo(Faction.OfPlayer) || lord?.CurLordToil is LordToil_DiveAway)
            {
                Withdraw(pawn);
                return;
            }
            if (!SeaEmergence.TryFindLanding(edge, map, out IntVec3 landing))
            {
                // 原本的甲板沒了（崩塌、拆掉、收起）或擠滿人：換個地方，都不行就放棄
                if (!SeaEmergence.TryFindSpot(map, out IntVec3 water, out edge) || !SeaEmergence.TryFindLanding(edge, map, out landing))
                {
                    Withdraw(pawn);
                    return;
                }
                Position = water;
            }
            pawns.Remove(pawn);
            // 同原版 PitBurrow：先生成再交給 PawnFlyer
            GenSpawn.Spawn(pawn, Position, map);
            pawn.rotationTracker.FaceCell(landing);
            PawnFlyer flyer = PawnFlyer.MakeFlyer(SeaEmergenceDefOf.DepthRim_PawnFlyer_SeaLeap, pawn, landing, null, null,
                overrideStartVec: DrawPos + Gen.RandomHorizontalVector(0.8f));
            GenSpawn.Spawn(flyer, landing, map);
            SeaEmergence.EmergeEffect(Position, map, pawn.BodySize > 1.5f);
        }

        private void Withdraw(Pawn pawn)
        {
            pawns.Remove(pawn);
            pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ExitedMap);
            if (!pawn.IsWorldPawn())
            {
                Find.WorldPawns.PassToWorld(pawn);
            }
        }

        /// <summary>海面下的黑影：每人一團，預兆期間往浮現點聚攏、變大、變深。</summary>
        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            int count = Mathf.Min(pawns.Count, MaxShadows);
            float t = Progress;
            Material mat = FadedMaterialPool.FadedVersionOf(ShadowMat, Mathf.Lerp(0.15f, 0.9f, t));
            float time = Find.TickManager.TicksGame / 60f;
            for (int i = 0; i < count; i++)
            {
                // 每團有自己的距離、大小、速度與方向，繞著浮現點游（朝前進方向拉長）
                int seed = Gen.HashCombineInt(thingIDNumber, i);
                float speed = Rand.RangeSeeded(18f, 40f, seed) * ((seed & 1) == 0 ? 1f : -1f);
                float angle = Rand.RangeSeeded(0f, 360f, seed + 1) + time * speed;
                float radius = Rand.RangeSeeded(0.3f, 1.3f, seed + 2) * Mathf.Lerp(2f, 1f, t);
                Vector3 pos = drawLoc + Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward * radius;
                pos.y = AltitudeLayer.MoteLow.AltitudeFor();
                float size = Rand.RangeSeeded(0.8f, 1.25f, seed + 3) * Mathf.Lerp(0.8f, 1.9f, t);
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos, Quaternion.AngleAxis(angle + 90f, Vector3.up), new Vector3(size * 0.65f, 1f, size * 1.4f)), mat, 0);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref pawns, "pawns", this);
            Scribe_Values.Look(ref edge, "edge");
            Scribe_Values.Look(ref startTick, "startTick", 0);
            Scribe_Values.Look(ref nextLeapTick, "nextLeapTick", 0);
            Scribe_Values.Look(ref leaping, "leaping", false);
        }
    }

    /// <summary>抵達：每 <see cref="PawnsPerSpot"/> 人一處水面異動，各在不同的甲板邊緣外。</summary>
    public class PawnsArrivalModeWorker_SeaEmergence : PawnsArrivalModeWorker
    {
        public const int PawnsPerSpot = 6;

        /// <summary>後面幾處比前一處晚多少（ticks）。</summary>
        private const int SpotStagger = 90;

        public override bool CanUseOnMap(Map map)
        {
            return SeaLevels.IsSeaLevel(map) && base.CanUseOnMap(map);
        }

        public override void Arrive(List<Pawn> pawns, IncidentParms parms)
        {
            Map map = (Map)parms.target;
            List<Pawn> list = pawns.ToList();
            IntVec3 water = parms.spawnCenter;
            // 指定的浮現點可能被別的模組或任務改過：找不到對應的甲板邊緣就另外挑
            if (!TryEdgeFor(water, map, out IntVec3 edge) && !SeaEmergence.TryFindSpot(map, out water, out edge))
            {
                Log.Error("[DepthRim] Sea emergence raid found no deck edge to climb on " + map + ".");
            }
            for (int start = 0; start < list.Count; start += PawnsPerSpot)
            {
                if (start > 0 && SeaEmergence.TryFindSpot(map, out IntVec3 nextWater, out IntVec3 nextEdge))
                {
                    water = nextWater;
                    edge = nextEdge;
                }
                List<Pawn> group = list.Skip(start).Take(PawnsPerSpot).ToList();
                foreach (Pawn pawn in group)
                {
                    MarineXenotypes.TryAssignCrew(pawn);
                    BoardingUtility.GiveEmergenceGear(pawn);
                }
                SeaDisturbance.Make(water.IsValid ? water : map.Center, edge, map, group, start / PawnsPerSpot * SpotStagger);
            }
        }

        private static bool TryEdgeFor(IntVec3 water, Map map, out IntVec3 edge)
        {
            edge = IntVec3.Invalid;
            return water.IsValid && GenRadial.RadialCellsAround(water, SeaEmergence.MaxDistance + 1, useCenter: false)
                .Where(c => SeaEmergence.IsDeckEdge(c, map) && map.reachability.CanReachColony(c))
                .TryMinBy(c => c.DistanceToSquared(water), out edge);
        }

        public override bool TryResolveRaidSpawnCenter(IncidentParms parms)
        {
            parms.spawnRotation = Rot4.North;
            return parms.spawnCenter.IsValid || SeaEmergence.TryFindSpot((Map)parms.target, out parms.spawnCenter, out _);
        }
    }

    public class RaidStrategyWorker_SeaEmergence : RaidStrategyWorker
    {
        protected override LordJob MakeLordJob(IncidentParms parms, Map map, List<Pawn> pawns, int raidSeed)
        {
            return new LordJob_SeaEmergence(parms.faction);
        }

        /// <summary>陣營的戰鬥編組可能混有野獸（例如海盜的野豬）：陸地動物不會潛水過來。</summary>
        public override bool CanUsePawnGenOption(float pointsTotal, PawnGenOption g, List<PawnGenOptionWithXenotype> chosenGroups, Faction faction = null)
        {
            return !g.kind.RaceProps.Animal && base.CanUsePawnGenOption(pointsTotal, g, chosenGroups, faction);
        }
    }

    /// <summary>浮現襲擊：突擊，打夠了、傷亡過半或時間到就跳回海裡（海面地圖沒有可以走出去的地圖邊）。</summary>
    public class LordJob_SeaEmergence : LordJob
    {
        /// <summary>開發／測試：送這個訊號就撤退。</summary>
        public const string RetreatSignal = "DepthRim.SeaEmergenceRetreat";

        private Faction faction;

        public LordJob_SeaEmergence()
        {
        }

        public LordJob_SeaEmergence(Faction faction)
        {
            this.faction = faction;
        }

        public override bool AddFleeToil => false;

        public override bool GuiltyOnDowned => true;

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_AssaultColony assault = new LordToil_AssaultColony();
            graph.AddToil(assault);
            LordToil_DiveAway dive = new LordToil_DiveAway();
            graph.AddToil(dive);

            void Retreat(Trigger trigger, string messageKey)
            {
                Transition t = new Transition(assault, dive);
                t.AddTrigger(trigger);
                if (messageKey != null)
                {
                    t.AddPreAction(new TransitionAction_Message(messageKey.Translate(faction?.def.pawnsPlural.CapitalizeFirst() ?? "", faction?.Name ?? "")));
                }
                graph.AddTransition(t);
            }

            Retreat(new Trigger_FractionPawnsLost(0.5f), "DepthRim.SeaEmergence.RetreatLosses");
            Retreat(new Trigger_TicksPassed(new IntRange(26000, 38000).RandomInRange), "DepthRim.SeaEmergence.RetreatTimeout");
            Retreat(new Trigger_FractionColonyDamageTaken(new FloatRange(0.25f, 0.35f).RandomInRange, 900f), "DepthRim.SeaEmergence.RetreatSatisfied");
            Retreat(new Trigger_BecameNonHostileToPlayer(), null);
            Retreat(new Trigger_Signal(RetreatSignal), null);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
        }
    }

    public class LordToil_DiveAway : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(SeaEmergenceDefOf.DepthRim_DiveAway) { locomotion = LocomotionUrgency.Jog };
            }
            // 已經站在甲板邊緣的人會當場跳海並離開 lord，所以走訪複本
            foreach (Pawn pawn in lord.ownedPawns.ToList())
            {
                if (pawn.Spawned && pawn.CurJob != null && pawn.CurJobDef != SeaEmergenceDefOf.DepthRim_DiveIntoSea)
                {
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
            }
        }
    }

    public class JobGiver_DiveIntoSea : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!SeaEmergence.TryFindDiveCell(pawn, out IntVec3 cell))
            {
                return null;
            }
            Job job = JobMaker.MakeJob(SeaEmergenceDefOf.DepthRim_DiveIntoSea, cell);
            job.locomotionUrgency = LocomotionUrgency.Jog;
            return job;
        }
    }

    public class JobDriver_DiveIntoSea : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            // 甲板在途中變了（舷梯收起、崩塌）就重新找
            this.FailOn(() => !SeaEmergence.IsDeckEdge(job.targetA.Cell, Map));
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            Toil dive = ToilMaker.MakeToil("DiveIntoSea");
            dive.initAction = delegate
            {
                Map map = pawn.Map;
                IntVec3 sea = GenAdj.CardinalDirections.Select(d => pawn.Position + d).First(c => SeaSurface.ShowsSea(c, map));
                SeaEmergence.EmergeEffect(sea, map, pawn.BodySize > 1.5f);
                pawn.ExitMap(allowedToJoinOrCreateCaravan: false, Rot4.FromIntVec3(sea - pawn.Position));
            };
            dive.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return dive;
        }
    }

    /// <summary>
    /// 水中浮現襲擊事件（說書人以海面地點為目標）。只打水面層，見 <see cref="SeaEmergence.CanRaid"/>。
    /// </summary>
    public class IncidentWorker_SeaEmergence : IncidentWorker_RaidEnemy
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            if (!(parms.target is Map map) || !SeaEmergence.CanRaid(map))
            {
                return false;
            }
            float points = parms.points > 0f ? parms.points : StorytellerUtility.DefaultThreatPointsNow(map);
            return TryFindFaction(points, out _);
        }

        /// <summary>這個陣營有沒有水鬼編組（<see cref="SeaEmergenceDefOf.DepthRim_FrogmanRaid"/>）。</summary>
        public static bool HasFrogmen(Faction faction)
        {
            return faction?.def.pawnGroupMakers?.Any(g => g.kindDef == SeaEmergenceDefOf.DepthRim_FrogmanRaid) == true;
        }

        /// <summary>
        /// 優先找有水鬼編組的敵對陣營（海盜）；點數不夠一個水鬼時，原版的 AdjustedRaidPoints 會補到夠。
        /// 都沒有（海盜被消滅或沒加入世界）才由其他陣營的一般戰鬥編組上場，抵達時再配潛水裝備。
        /// </summary>
        public static bool TryFindFaction(float points, out Faction faction)
        {
            return Find.FactionManager.AllFactionsListForReading
                .Where(f => !f.IsPlayer && !f.defeated && !f.deactivated && !f.temporary && !f.def.hidden && f.HostileTo(Faction.OfPlayer) && HasFrogmen(f))
                .TryRandomElement(out faction) || BoardingUtility.TryFindRaidFaction(points, out faction);
        }

        protected override bool TryResolveRaidFaction(IncidentParms parms)
        {
            if ((parms.faction == null || !parms.faction.HostileTo(Faction.OfPlayer)) && !TryFindFaction(parms.points, out parms.faction))
            {
                return false;
            }
            if (parms.pawnGroupKind == null && HasFrogmen(parms.faction))
            {
                parms.pawnGroupKind = SeaEmergenceDefOf.DepthRim_FrogmanRaid;
            }
            return true;
        }

        /// <summary>兒童襲擊者沒有成套的潛水裝備外觀，也不適合這種突擊。</summary>
        public override void ResolveRaidAgeRestriction(IncidentParms parms)
        {
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (!(parms.target is Map map) || !SeaEmergence.CanRaid(map))
            {
                return false;
            }
            parms.raidStrategy = SeaEmergenceDefOf.DepthRim_SeaEmergence;
            parms.raidArrivalMode = SeaEmergenceDefOf.DepthRim_SeaEmergenceArrival;
            if (parms.points <= 0f)
            {
                parms.points = StorytellerUtility.DefaultThreatPointsNow(map);
            }
            return base.TryExecuteWorker(parms);
        }
    }
}
