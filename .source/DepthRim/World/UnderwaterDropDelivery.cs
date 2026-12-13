using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 水下地圖（海洋層）與航行中的潛艇沒有天空，原版空投艙掉不進來。
    /// <para>原版的任務獎勵（<c>QuestPart_DropPods</c>）、軌道貿易、援助都走 <see cref="DropPodUtility"/>：
    /// 原版的落點搜尋要求露天、可空投，水下找不到，會把無效座標一路傳下去，接任務後遊戲崩潰。
    /// 所以落點改成殖民地旁可站立的格子，並把空投艙換成水下運輸艙（<c>DR_Skyfaller_Transportor_down／up</c>）。</para>
    /// </summary>
    public static class UnderwaterTransportor
    {
        public static bool Applies(Map map)
        {
            return map != null && (OceanRouting.IsOcean(map.Tile) || VoyageView.IsVoyageMap(map));
        }

        /// <summary>
        /// 運輸艙怎麼抵達：航行中的潛艇在水層中間，艙靠浮力氣球從下方浮上來；
        /// 其他水下地圖（海床）艙從海面沉下來。
        /// </summary>
        public static bool Rising(Map map)
        {
            return VoyageView.IsVoyageMap(map);
        }

        public static ThingDef FallerFor(Map map)
        {
            return Rising(map) ? DepthRimDefOf.DR_Skyfaller_Transportor_up : DepthRimDefOf.DR_Skyfaller_Transportor_down;
        }

        /// <summary>在 <paramref name="c"/> 生成一個運輸艙（取代 <see cref="DropPodUtility.MakeDropPodAt"/>）。</summary>
        public static void MakeTransportorAt(IntVec3 c, Map map, ActiveTransporterInfo info)
        {
            ActiveTransporter capsule = (ActiveTransporter)ThingMaker.MakeThing(DepthRimDefOf.DR_ActiveTransportor);
            capsule.Contents = info;
            SkyfallerMaker.SpawnSkyfaller(FallerFor(map), capsule, c, map);
            foreach (Thing item in (IEnumerable<Thing>)capsule.Contents.innerContainer)
            {
                if (item is Pawn pawn && pawn.IsWorldPawn())
                {
                    Find.WorldPawns.RemovePawn(pawn);
                    pawn.psychicEntropy?.SetInitialPsyfocusLevel();
                }
            }
        }

        /// <summary>找一格運輸艙可以落下的位置：先用指定的中心，再找信標、通訊台、殖民者、任何我方建築附近。</summary>
        public static IntVec3 FindDeliverySpot(Map map, IntVec3 preferred)
        {
            if (preferred.IsValid && GoodSpot(preferred, map))
            {
                return preferred;
            }
            foreach (IntVec3 anchor in Anchors(map, preferred))
            {
                for (int radius = 4; radius <= 30; radius += 6)
                {
                    if (CellFinder.TryFindRandomCellNear(anchor, map, radius, c => GoodSpot(c, map), out IntVec3 cell))
                    {
                        return cell;
                    }
                }
            }
            if (CellFinderLoose.TryGetRandomCellWith(c => GoodSpot(c, map), map, 2000, out IntVec3 any))
            {
                return any;
            }
            return CellFinder.StandableCellNear(map.Center, map, 60);
        }

        public static void Deliver(IntVec3 dropCenter, Map map, List<List<Thing>> thingsGroups, int openDelay, bool instaDrop, bool leaveSlag, bool forbid)
        {
            IntVec3 center = FindDeliverySpot(map, dropCenter);
            if (!center.IsValid)
            {
                Log.Error($"[DepthRim] no cell to deliver drop-pod contents on map {map}; using map center.");
                center = map.Center;
            }
            foreach (List<Thing> group in thingsGroups)
            {
                group.RemoveAll(t => t == null || t.Destroyed || t.Spawned);
                if (group.Count == 0)
                {
                    continue;
                }
                if (forbid)
                {
                    foreach (Thing thing in group)
                    {
                        thing.SetForbidden(true, warnOnFail: false);
                    }
                }
                if (instaDrop)
                {
                    foreach (Thing thing in group)
                    {
                        thing.holdingOwner?.Remove(thing);
                        if (!GenPlace.TryPlaceThing(thing, center, map, ThingPlaceMode.Near))
                        {
                            GenSpawn.Spawn(thing, center, map);
                        }
                    }
                    continue;
                }
                // 每一組一個艙，彼此錯開
                IntVec3 cell = CellFinder.TryFindRandomCellNear(center, map, 6, c => GoodSpot(c, map), out IntVec3 near) ? near : center;
                ActiveTransporterInfo info = new ActiveTransporterInfo
                {
                    openDelay = openDelay,
                    leaveSlag = leaveSlag,
                };
                foreach (Thing thing in group)
                {
                    thing.holdingOwner?.Remove(thing);
                    info.innerContainer.TryAdd(thing);
                }
                MakeTransportorAt(cell, map, info);
            }
        }

        private static bool GoodSpot(IntVec3 c, Map map)
        {
            if (!c.InBounds(map) || !c.Standable(map) || c.Fogged(map) || c.GetEdifice(map) != null)
            {
                return false;
            }
            List<Thing> things = c.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is IActiveTransporter || things[i] is Skyfaller)
                {
                    return false;
                }
            }
            return true;
        }

        private static IEnumerable<IntVec3> Anchors(Map map, IntVec3 preferred)
        {
            if (preferred.IsValid && preferred.InBounds(map))
            {
                yield return preferred;
            }
            List<Building> buildings = map.listerBuildings.allBuildingsColonist;
            foreach (Building b in buildings)
            {
                if (b.def.IsOrbitalTradeBeacon)
                {
                    yield return b.Position;
                }
            }
            foreach (Building b in buildings)
            {
                if (b.def.IsCommsConsole)
                {
                    yield return b.Position;
                }
            }
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
            {
                yield return p.Position;
            }
            foreach (Building b in buildings)
            {
                yield return b.Position;
            }
        }
    }

    /// <summary>運輸艙的抵達角度。</summary>
    public class TransportorExtension : DefModExtension
    {
        /// <summary>來向（度）：0 = 從正上方沉下來，180 = 從正下方浮上來。</summary>
        public FloatRange angle = new FloatRange(-8f, 8f);

        /// <summary>從下方浮上來：落地時不揚起泥沙、不發出撞擊聲響。</summary>
        public bool rising;
    }

    /// <summary>
    /// 抵達中的運輸艙：和原版 <see cref="DropPodIncoming"/> 一樣帶著 <see cref="ActiveTransporter"/>，
    /// 但抵達角度由 <see cref="TransportorExtension"/> 決定，也不畫原版的落地閃光。上浮的艙落地時不揚塵。
    /// </summary>
    public class TransportorIncoming : Skyfaller, IActiveTransporter
    {
        public ActiveTransporterInfo Contents
        {
            get => ((ActiveTransporter)innerContainer[0]).Contents;
            set => ((ActiveTransporter)innerContainer[0]).Contents = value;
        }

        private bool IsRising => def.GetModExtension<TransportorExtension>()?.rising ?? false;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                TransportorExtension ext = def.GetModExtension<TransportorExtension>();
                if (ext != null)
                {
                    angle = ext.angle.RandomInRange;
                }
            }
        }

        protected override void SpawnThings()
        {
            if (!Contents.spawnWipeMode.HasValue)
            {
                base.SpawnThings();
                return;
            }
            for (int i = innerContainer.Count - 1; i >= 0; i--)
            {
                GenSpawn.Spawn(innerContainer[i], Position, Map, Contents.spawnWipeMode.Value);
            }
        }

        protected override void Impact()
        {
            if (!IsRising)
            {
                // 沉到海床上揚起的泥沙
                for (int i = 0; i < 6; i++)
                {
                    FleckMaker.ThrowDustPuff(Position.ToVector3Shifted() + Gen.RandomHorizontalVector(1f), Map, 1.2f);
                }
                GenClamor.DoClamor(this, 15f, ClamorDefOf.Impact);
            }
            base.Impact();
        }
    }

    /// <summary>水下沒有能接收空投艙的開放天空：直接回傳殖民地旁的位置，不讓原版記錯誤、回傳無效座標。</summary>
    [HarmonyPatch(typeof(DropCellFinder), nameof(DropCellFinder.TradeDropSpot))]
    public static class Patch_DropCellFinder_TradeDropSpot_Underwater
    {
        public static bool Prefix(Map map, ref IntVec3 __result)
        {
            if (!UnderwaterTransportor.Applies(map))
            {
                return true;
            }
            __result = UnderwaterTransportor.FindDeliverySpot(map, IntVec3.Invalid);
            return false;
        }
    }

    /// <summary>經由空投艙送來的東西（任務獎勵、貿易、援助）在水下改用運輸艙，落點也改用水下能用的格子。</summary>
    [HarmonyPatch(typeof(DropPodUtility), nameof(DropPodUtility.DropThingGroupsNear))]
    public static class Patch_DropPodUtility_DropThingGroupsNear_Underwater
    {
        public static bool Prefix(IntVec3 dropCenter, Map map, List<List<Thing>> thingsGroups, int openDelay, bool instaDrop, bool leaveSlag, bool forbid)
        {
            if (!UnderwaterTransportor.Applies(map))
            {
                return true;
            }
            UnderwaterTransportor.Deliver(dropCenter, map, thingsGroups, openDelay, instaDrop, leaveSlag, forbid);
            return false;
        }
    }

    /// <summary>其他直接生成空投艙的路徑（玩家運輸艙、其他模組）在水下也換成運輸艙；自帶特殊落下物（穿梭機等）的不動。</summary>
    [HarmonyPatch(typeof(DropPodUtility), nameof(DropPodUtility.MakeDropPodAt))]
    public static class Patch_DropPodUtility_MakeDropPodAt_Underwater
    {
        public static bool Prefix(IntVec3 c, Map map, ActiveTransporterInfo info, Faction faction)
        {
            if (!UnderwaterTransportor.Applies(map))
            {
                return true;
            }
            ThingDef faller = info?.sentTransporterDef?.dropPodFaller ?? faction?.def.dropPodIncoming ?? ThingDefOf.DropPodIncoming;
            if (faller.thingClass == null || !typeof(DropPodIncoming).IsAssignableFrom(faller.thingClass))
            {
                return true;
            }
            UnderwaterTransportor.MakeTransportorAt(c, map, info);
            return false;
        }
    }
}
