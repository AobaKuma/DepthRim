using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 一個被軌道機械軍團鎖定的地點（設計稿 §3.4）：一張地圖或一支旅隊（§3.6），記下鎖定的時刻與下一次機械襲擊。
    /// 鎖定等級達到上限的殖民者全部離開後鎖定解除，排好但還沒發生的襲擊跟著取消（整筆記錄拿掉）。
    /// 水面以上的地點鎖定滿 1 天後，耶和華之槍開始充能（§5.2）。
    /// 旅隊進入地圖（伏擊、據點、玩家自己進去）時，鎖定跟著人轉到那張地圖，排程不變。
    /// </summary>
    public class HuntLock : IExposable
    {
        /// <summary>被鎖定的地圖（旅隊時為 null）。</summary>
        public Map map;

        /// <summary>被鎖定的旅隊（地圖時為 null）。</summary>
        public Caravan caravan;

        /// <summary>上一次結算時，在這裡鎖定等級達到上限的殖民者（旅隊進入地圖時用來把鎖定轉過去）。</summary>
        public List<Pawn> hunted = new List<Pawn>();

        public int lockedTick;

        public int nextRaidTick;

        /// <summary>已經來過幾次襲擊（點數每次 ×<see cref="ScenPart_OrbitalHunters.raidPointsGrowth"/>）。</summary>
        public int raids;

        /// <summary>最近一次襲擊的點數（顯示與測試用）。</summary>
        public float lastRaidPoints;

        /// <summary>耶和華之槍可以開始充能的時刻（鎖定滿 1 天，或上次打擊後的冷卻結束）。</summary>
        public int nextGunTick;

        /// <summary>耶和華之槍倒數結束、擊發的時刻；-1 = 沒有在充能。</summary>
        public int gunFireTick = -1;

        /// <summary>打擊過幾次（落空不算）。</summary>
        public int strikes;

        public bool GunCharging => gunFireTick >= 0;

        public bool Valid => caravan != null ? caravan.Spawned && !caravan.Destroyed : map != null && !map.Disposed && Find.Maps.Contains(map);

        /// <summary>地圖或旅隊。</summary>
        public object Location => caravan != null ? caravan : (object)map;

        public IIncidentTarget Target => caravan != null ? caravan : (IIncidentTarget)map;

        public string Label => caravan != null ? caravan.LabelCap : map?.Parent?.LabelCap ?? map?.ToString() ?? "?";

        public LookTargets LookTargets => caravan != null ? new LookTargets(caravan) : map?.Parent != null ? new LookTargets(map.Parent) : LookTargets.Invalid;

        /// <summary>水下（海洋層）的地圖：空投艙進不來，改用下沉的機械艙（§4）。</summary>
        public bool Underwater => caravan == null && Valid && OceanRouting.IsOcean(map.Tile);

        /// <summary>地點改成另一張地圖（旅隊進入地圖）。</summary>
        public void MoveTo(Map newMap)
        {
            caravan = null;
            map = newMap;
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref map, "map");
            Scribe_References.Look(ref caravan, "caravan");
            Scribe_Collections.Look(ref hunted, "hunted", LookMode.Reference);
            Scribe_Values.Look(ref lockedTick, "lockedTick");
            Scribe_Values.Look(ref nextRaidTick, "nextRaidTick");
            Scribe_Values.Look(ref raids, "raids");
            Scribe_Values.Look(ref lastRaidPoints, "lastRaidPoints");
            Scribe_Values.Look(ref nextGunTick, "nextGunTick");
            Scribe_Values.Look(ref gunFireTick, "gunFireTick", -1);
            Scribe_Values.Look(ref strikes, "strikes");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                hunted ??= new List<Pawn>();
                hunted.RemoveAll(p => p == null);
            }
        }
    }

    /// <summary>追獵的機械襲擊（設計稿 §4）：原版敵襲，機械族、立即進攻；水面以上用原版空投，水下淺海用下沉的機械艙。</summary>
    public static class HuntRaid
    {
        public static bool TryExecute(Map map, float points, bool underwater)
        {
            Faction mechs = Faction.OfMechanoids;
            if (mechs == null || map == null)
            {
                return false;
            }
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = mechs,
                points = Mathf.Max(points, mechs.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat)),
                forced = true,
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = underwater ? DepthRimDefOf.DepthRim_SinkingMechPods : PawnsArrivalModeDefOf.RandomDrop,
            };
            // 直接呼叫 TryExecute：水下的海洋層有事件白名單，UnderwaterSkyfallerBlock 也只看 CanFireNow；下沉機械艙不是空投
            return IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        }
    }

    /// <summary>
    /// 下沉的機械艙（設計稿 §4）：水下地圖沒有天空，空投艙被 <see cref="UnderwaterSkyfallerBlock"/> 擋掉。
    /// 機械艙沉到地圖邊緣附近、沒有屋頂的海床上，機械從那裡走過來。機械不呼吸，不會溺水；水壓照常。
    /// </summary>
    public class PawnsArrivalModeWorker_SinkingMechPods : PawnsArrivalModeWorker
    {
        public const int PawnsPerPod = 4;

        /// <summary>落點離地圖邊緣最多幾格。</summary>
        public const int EdgeDepth = 12;

        public override void Arrive(List<Pawn> pawns, IncidentParms parms)
        {
            Map map = (Map)parms.target;
            List<Pawn> list = pawns.ToList();
            for (int start = 0; start < list.Count; start += PawnsPerPod)
            {
                IntVec3 center = start == 0 && parms.spawnCenter.IsValid ? parms.spawnCenter : FindSeabedNearEdge(map, parms.spawnCenter);
                if (!center.IsValid)
                {
                    center = CellFinder.RandomEdgeCell(map);
                }
                FleckMaker.ThrowDustPuffThick(center.ToVector3Shifted(), map, 3f, new Color(0.6f, 0.7f, 0.8f));
                GenSpawn.Spawn(ThingDefOf.ChunkSlagSteel, center, map);
                foreach (Pawn pawn in list.Skip(start).Take(PawnsPerPod))
                {
                    IntVec3 cell = CellFinder.RandomClosewalkCellNear(center, map, 3, c => c.Standable(map) && !c.Roofed(map));
                    GenSpawn.Spawn(pawn, cell, map, parms.spawnRotation);
                }
            }
        }

        public override bool TryResolveRaidSpawnCenter(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            parms.spawnRotation = Rot4.Random;
            if (!parms.spawnCenter.IsValid)
            {
                parms.spawnCenter = FindSeabedNearEdge(map, IntVec3.Invalid);
            }
            return parms.spawnCenter.IsValid;
        }

        /// <summary>地圖邊緣 <see cref="EdgeDepth"/> 格內、沒有屋頂、可站、能走到地圖中央的海床格；有 <paramref name="near"/> 時優先找它附近的（同一批艙落在一起）。</summary>
        public static IntVec3 FindSeabedNearEdge(Map map, IntVec3 near)
        {
            bool Ok(IntVec3 c) => c.InBounds(map) && c.Standable(map) && !c.Roofed(map) && !c.Fogged(map) && c.DistanceToEdge(map) <= EdgeDepth
                && map.reachability.CanReachColony(c);
            if (near.IsValid && CellFinder.TryFindRandomCellNear(near, map, 15, Ok, out IntVec3 close))
            {
                return close;
            }
            for (int i = 0; i < 200; i++)
            {
                IntVec3 edge = CellFinder.RandomEdgeCell(map);
                if (CellFinder.TryFindRandomCellNear(edge, map, EdgeDepth, Ok, out IntVec3 cell))
                {
                    return cell;
                }
            }
            return IntVec3.Invalid;
        }
    }
}
