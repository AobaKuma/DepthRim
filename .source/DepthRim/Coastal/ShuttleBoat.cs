using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace DepthRim
{
    [DefOf]
    public static class ShuttleBoatDefOf
    {
        public static ThingDef DepthRim_ShuttleBoat;

        public static WorldObjectDef DepthRim_TravelingShuttleBoat;

        public static ThingDef DepthRim_ShuttleBoatPassage;

        static ShuttleBoatDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ShuttleBoatDefOf));
        }
    }

    /// <summary>交通艇的數值（純函式）。</summary>
    public static class ShuttleBoatMath
    {
        /// <summary>每格海路燒多少化學燃料（單程，沒有回程預留）。</summary>
        public const float FuelPerTile = 4f;

        /// <summary>水面上每格海路要幾 tick。</summary>
        public const int TicksPerTile = 500;

        /// <summary>吊架離艇最遠幾格還算「掛在吊架上」（同潛水鐘）。</summary>
        public const float CraneRange = Building_HullCrane.BellRange;

        public static float FuelFor(int tiles) => Mathf.Max(0, tiles) * FuelPerTile;

        public static int RangeTiles(float fuel) => Mathf.FloorToInt((fuel + 0.001f) / FuelPerTile);

        /// <summary>上浮時間：同潛水鐘收放（淺海 20 秒、最深 60 秒）。</summary>
        public static int AscentTicks(DepthTier tier) => BellMath.TransitTicks(tier);
    }

    public class CompProperties_ShuttleBoatShuttle : CompProperties_UnderwaterShuttle
    {
        public int maxPeople = 6;

        public CompProperties_ShuttleBoatShuttle()
        {
            compClass = typeof(CompShuttleBoatShuttle);
        }
    }

    /// <summary>登艇：沿用 <see cref="CompUnderwaterShuttle"/> 的原版載入流程，只覆寫誰可以上艇（玩家的人，最多 maxPeople 人）與右鍵文字。</summary>
    public class CompShuttleBoatShuttle : CompUnderwaterShuttle
    {
        public CompProperties_ShuttleBoatShuttle BoatProps => (CompProperties_ShuttleBoatShuttle)props;

        public Building_ShuttleBoat Boat => parent as Building_ShuttleBoat;

        public override bool IsAllowed(Thing t)
        {
            if (t is Pawn pawn)
            {
                if (pawn.Dead || pawn.Destroyed || pawn.Faction != Faction.OfPlayer)
                {
                    return false;
                }
                ThingOwner held = Transporter?.innerContainer;
                return held == null || held.Contains(pawn) || held.OfType<Pawn>().Count() < BoatProps.maxPeople;
            }
            return t != null && t.def.category == ThingCategory.Item;
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            if (Boat == null || parent.Faction != Faction.OfPlayer || !selPawn.CanReach(parent, PathEndMode.Touch, Danger.Deadly))
            {
                yield break;
            }
            string label = "DepthRim.ShuttleBoat.BoardOption".Translate(parent.LabelShort);
            if (!IsAllowedNow(selPawn))
            {
                yield return new FloatMenuOption(label + " (" + "DepthRim.ShuttleBoat.Full".Translate(BoatProps.maxPeople) + ")", null);
                yield break;
            }
            yield return new FloatMenuOption(label, delegate { OrderEnterBoat(selPawn); }, MenuOptionPriority.High);
        }

        public override IEnumerable<FloatMenuOption> CompMultiSelectFloatMenuOptions(IEnumerable<Pawn> selPawns)
        {
            if (Boat == null || parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }
            int room = Mathf.Max(0, BoatProps.maxPeople - Boat.PeopleAboard);
            List<Pawn> able = selPawns.Where(p => p.CanReach(parent, PathEndMode.Touch, Danger.Deadly) && IsAllowedNow(p)).Take(room).ToList();
            string label = "DepthRim.ShuttleBoat.BoardOption".Translate(parent.LabelShort);
            if (able.Count == 0)
            {
                yield return new FloatMenuOption(label + " (" + "DepthRim.ShuttleBoat.Full".Translate(BoatProps.maxPeople) + ")", null);
                yield break;
            }
            yield return new FloatMenuOption(label, delegate
            {
                foreach (Pawn pawn in able)
                {
                    OrderEnterBoat(pawn);
                }
            }, MenuOptionPriority.High);
        }

        private void OrderEnterBoat(Pawn pawn)
        {
            if (!Transporter.LoadingInProgressOrReadyToLaunch)
            {
                TransporterUtility.InitiateLoading(Gen.YieldSingle(Transporter));
            }
            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterTransporter, parent), JobTag.Misc);
        }
    }

    /// <summary>
    /// 交通艇：小型封閉式船隻，用於交通往返或應急逃生。人與貨在原版 <see cref="CompTransporter"/> 容器裡（艙內常壓、有空氣）。
    /// <list type="bullet">
    /// <item>海底（海洋層的地圖）：放在哪裡都可以；「上浮」不燒燃料，頭頂是開放水域（或月池）時依深度浮到正上方的海面。</item>
    /// <item>船上（地表的地圖）：要停在甲板吊架（<see cref="Building_HullCrane"/>）旁才能帶著走；「放艇下水」把艇吊到吊架旁的海面上，「吊回甲板」反向。
    /// 艇掛在吊架旁的海面上時，船不能出航（<see cref="DiveBellLock"/>）。</item>
    /// <item>水面：艇浮在海面上才能「出航」，沿海路走、每格燒 <see cref="ShuttleBoatMath.FuelPerTile"/> 化學燃料；
    /// 抵達後優先靠在吊架旁、其次靠在甲板或岸邊（人與貨下艇），都沒有就漂在海上。</item>
    /// </list>
    /// </summary>
    public class Building_ShuttleBoat : Building, Fortified.IRelocationBlocker
    {
        public const int AirInterval = 250;

        public CompTransporter Transporter => GetComp<CompTransporter>();

        public CompShuttle Shuttle => GetComp<CompShuttle>();

        public CompRefuelable Fuel => GetComp<CompRefuelable>();

        public ThingOwner HeldThings => Transporter?.innerContainer;

        public IEnumerable<Pawn> PeopleInside => HeldThings == null ? Enumerable.Empty<Pawn>() : HeldThings.OfType<Pawn>();

        public int PeopleAboard => PeopleInside.Count();

        public int MaxPeople => (Shuttle?.props as CompProperties_ShuttleBoatShuttle)?.maxPeople ?? 6;

        public int FuelRangeTiles => Fuel == null ? 0 : ShuttleBoatMath.RangeTiles(Fuel.Fuel);

        // ── 位置判斷 ──

        /// <summary>這張地圖在海洋層（海底：海床地點、潛艇）。</summary>
        public static bool IsUnderwaterMap(Map map)
        {
            return map != null && map.Tile.Valid && map.Tile.LayerDef == DepthRimDefOf.DepthRim_Ocean;
        }

        /// <summary>艇能浮在這一格：水面層的開放海面，或原版地圖上沒有建築的水。</summary>
        public static bool IsWaterCell(Map map, IntVec3 c)
        {
            if (!c.InBounds(map))
            {
                return false;
            }
            if (SeaSurface.IsOpenSea(c, map))
            {
                return true;
            }
            TerrainDef t = map.terrainGrid.TerrainAt(c);
            return t != null && t.IsWater && map.terrainGrid.FoundationAt(c) == null;
        }

        /// <summary>艇整個浮在水上（不在甲板上）。</summary>
        public bool Afloat => Spawned && !IsUnderwaterMap(Map) && this.OccupiedRect().Cells.All(c => IsWaterCell(Map, c));

        /// <summary>
        /// 艇旁 <see cref="ShuttleBoatMath.CraneRange"/> 格內的船體吊架。水面層的艇也算上方平台層的吊架（座標對齊）：
        /// 海上平台可以把艇直接放到下面的水面、再吊回去。<paramref name="otherLevel"/> = false 時只看同一張地圖（出航封鎖用）。
        /// </summary>
        public static IEnumerable<Building_HullCrane> CranesNear(Map map, CellRect rect, bool otherLevel = true)
        {
            if (map == null)
            {
                yield break;
            }
            foreach (Building_HullCrane d in map.listerBuildings.allBuildingsColonist.OfType<Building_HullCrane>())
            {
                if (d.InRange(rect, ShuttleBoatMath.CraneRange))
                {
                    yield return d;
                }
            }
            Map platform = otherLevel && SeaLevels.IsSeaLevel(map) ? SeaLevels.PlatformLevelOf(map) : null;
            if (platform == null)
            {
                yield break;
            }
            foreach (Building_HullCrane d in platform.listerBuildings.allBuildingsColonist.OfType<Building_HullCrane>())
            {
                if (d.InRange(rect, ShuttleBoatMath.CraneRange))
                {
                    yield return d;
                }
            }
        }

        /// <summary>吊著這艘艇的吊架（艇旁 <see cref="ShuttleBoatMath.CraneRange"/> 格內最近的一座；同一張地圖的優先）。</summary>
        public Building_HullCrane Crane => !Spawned ? null : CranesNear(Map, this.OccupiedRect())
            .OrderBy(d => d.Map == Map ? 0 : 1).ThenBy(d => d.Position.DistanceToSquared(Position)).FirstOrDefault();

        /// <summary>吊架放艇的水面：平台層的吊架放到下面的水面層，其他放在同一張地圖。</summary>
        public static Map WaterMapOf(Building_HullCrane crane)
        {
            return crane?.Map != null && SeaLevels.IsPlatformLevel(crane.Map) ? SeaLevels.SeaLevelOf(crane.Map) : crane?.Map;
        }

        /// <summary>水面層上這個矩形沒有被上方平台的甲板蓋住（艇不能停在平台底下）。</summary>
        public static bool OpenSky(Map map, CellRect r)
        {
            Map platform = SeaLevels.IsSeaLevel(map) ? SeaLevels.PlatformLevelOf(map) : null;
            if (platform == null)
            {
                return true;
            }
            foreach (IntVec3 c in r)
            {
                if (c.InBounds(platform) && platform.terrainGrid.TerrainAt(c) != DepthRimDefOf.DepthRim_OpenAir)
                {
                    return false;
                }
            }
            return true;
        }

        private static CellRect RectAt(IntVec3 pos, Rot4 rot, IntVec2 size) => GenAdj.OccupiedRect(pos, rot, size);

        /// <summary>這一格沒有別的建築擋著（<paramref name="self"/> 本身不算）。</summary>
        private static bool Clear(Map map, IntVec3 c, Thing self)
        {
            List<Thing> things = c.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (t != self && (t.def.category == ThingCategory.Building || t is Pawn || t.def.IsBlueprint || t.def.IsFrame))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>艇旁邊（四周一圈）有人能站的格子：上下艇、加油要用。</summary>
        public static bool BesideStandable(Map map, CellRect rect)
        {
            foreach (IntVec3 c in rect.ExpandedBy(1).EdgeCells)
            {
                if (c.InBounds(map) && c.Standable(map) && !IsWaterCell(map, c))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool FitsOnWater(Map map, IntVec3 pos, Rot4 rot, IntVec2 size, Thing self)
        {
            CellRect r = RectAt(pos, rot, size);
            if (!r.ExpandedBy(1).InBounds(map))
            {
                return false;
            }
            foreach (IntVec3 c in r)
            {
                if (!IsWaterCell(map, c) || !Clear(map, c, self))
                {
                    return false;
                }
            }
            return true;
        }

        public static bool FitsOnDeck(Map map, IntVec3 pos, Rot4 rot, IntVec2 size, Thing self)
        {
            CellRect r = RectAt(pos, rot, size);
            if (!r.InBounds(map))
            {
                return false;
            }
            foreach (IntVec3 c in r)
            {
                if (!c.Standable(map) || IsWaterCell(map, c) || !Clear(map, c, self))
                {
                    return false;
                }
            }
            return true;
        }

        private static IEnumerable<Rot4> RotationsFrom(Rot4 first)
        {
            yield return first;
            for (int i = 1; i < 4; i++)
            {
                yield return new Rot4((first.AsInt + i) % 4);
            }
        }

        /// <summary>吊架旁、在 <paramref name="map"/> 上符合 <paramref name="fits"/> 而且還在吊架範圍內的位置（<paramref name="map"/> 可以是平台下的水面層，座標對齊）。</summary>
        private static bool TryFindNearCrane(Map map, Building_HullCrane crane, Rot4 rot, IntVec2 size, System.Func<IntVec3, Rot4, bool> fits, bool needStandableBeside, out IntVec3 pos, out Rot4 outRot)
        {
            int cells = GenRadial.NumCellsInRadius(6f);
            foreach (Rot4 r in RotationsFrom(rot))
            {
                for (int i = 0; i < cells; i++)
                {
                    IntVec3 c = crane.Position + GenRadial.RadialPattern[i];
                    if (!c.InBounds(map) || !fits(c, r))
                    {
                        continue;
                    }
                    CellRect rect = RectAt(c, r, size);
                    if (!crane.InRange(rect, ShuttleBoatMath.CraneRange))
                    {
                        continue;
                    }
                    if (needStandableBeside && !BesideStandable(map, rect))
                    {
                        continue;
                    }
                    pos = c;
                    outRot = r;
                    return true;
                }
            }
            pos = IntVec3.Invalid;
            outRot = rot;
            return false;
        }

        /// <summary>吊架放艇下水的位置：浮得起來、不在平台底下；同一張地圖時旁邊要有甲板（上下艇）。能從地圖邊緣駛出的位置優先。</summary>
        private static bool TryFindWaterBesideCrane(Building_HullCrane crane, Rot4 rot, IntVec2 size, Thing self, out Map water, out IntVec3 pos, out Rot4 outRot)
        {
            water = WaterMapOf(crane);
            pos = IntVec3.Invalid;
            outRot = rot;
            if (water == null)
            {
                return false;
            }
            Map m = water;
            bool sameMap = m == crane.Map;
            ShuttleBoatLanes.LaneGrid grid = new ShuttleBoatLanes.LaneGrid(m, self);
            bool Fits(IntVec3 c, Rot4 r) => FitsOnWater(m, c, r, size, self) && OpenSky(m, RectAt(c, r, size));
            bool Laned(IntVec3 c, Rot4 r) => Fits(c, r) && (ShuttleBoatLanes.CanEnter(grid, c, r, size, out _) || grid.Clear(RectAt(c, r, size), r, out _));
            return TryFindNearCrane(m, crane, rot, size, Laned, sameMap, out pos, out outRot)
                || TryFindNearCrane(m, crane, rot, size, Fits, sameMap, out pos, out outRot);
        }

        /// <summary>
        /// 駛入的停靠點（<paramref name="laneLength"/> 是從地圖邊緣駛進來的距離）：依序找
        /// 吊架旁（同一張地圖或上方平台的吊架）→ 緊鄰甲板或岸邊 → 任何能從邊緣駛入的水面；全部都要能沿直線從邊緣水體駛入，船頭朝駛入方向。
        /// 都找不到時（例如水體沒有通到地圖邊緣）退回 <paramref name="preferred"/> 附近任何能浮的水面，<paramref name="laneLength"/> = -1（原地淡入）。
        /// <paramref name="requireLane"/> = false（從海底上浮）時不看水道，盡量停在 <paramref name="preferred"/>。
        /// </summary>
        public static bool TryFindMooring(Map map, IntVec3 preferred, Rot4 rot, IntVec2 size, bool requireLane, out IntVec3 pos, out Rot4 outRot, out bool beside, out int laneLength)
        {
            laneLength = -1;
            beside = true;
            ShuttleBoatLanes.LaneGrid grid = requireLane ? new ShuttleBoatLanes.LaneGrid(map, null) : null;
            int len = -1;
            bool Fits(IntVec3 c, Rot4 r) => FitsOnWater(map, c, r, size, null) && OpenSky(map, RectAt(c, r, size));
            bool Laned(IntVec3 c, Rot4 r)
            {
                if (!Fits(c, r))
                {
                    return false;
                }
                if (grid == null)
                {
                    len = -1;
                    return true;
                }
                return ShuttleBoatLanes.CanEnter(grid, c, r, size, out len);
            }
            IntVec3 start = preferred.InBounds(map) ? preferred : map.Center;
            List<Building_HullCrane> cranes = map.listerBuildings.allBuildingsColonist.OfType<Building_HullCrane>().ToList();
            Map platform = SeaLevels.IsSeaLevel(map) ? SeaLevels.PlatformLevelOf(map) : null;
            if (platform != null)
            {
                cranes.AddRange(platform.listerBuildings.allBuildingsColonist.OfType<Building_HullCrane>());
            }
            foreach (Building_HullCrane d in cranes.OrderBy(d => d.Position.DistanceToSquared(start)))
            {
                if (TryFindNearCrane(map, d, rot, size, Laned, d.Map == map, out pos, out outRot))
                {
                    laneLength = len;
                    return true;
                }
            }
            List<IntVec3> water = map.AllCells.Where(x => IsWaterCell(map, x)).OrderBy(x => x.DistanceToSquared(start)).ToList();
            for (int pass = 0; pass < 2; pass++)
            {
                beside = pass == 0;
                foreach (IntVec3 c in water)
                {
                    foreach (Rot4 r in RotationsFrom(rot))
                    {
                        if (Laned(c, r) && (!beside || BesideStandable(map, RectAt(c, r, size))))
                        {
                            pos = c;
                            outRot = r;
                            laneLength = len;
                            return true;
                        }
                    }
                }
            }
            beside = false;
            laneLength = -1;
            foreach (IntVec3 c in water)
            {
                foreach (Rot4 r in RotationsFrom(rot))
                {
                    if (Fits(c, r))
                    {
                        pos = c;
                        outRot = r;
                        beside = BesideStandable(map, RectAt(c, r, size));
                        return true;
                    }
                }
            }
            pos = IntVec3.Invalid;
            outRot = rot;
            return false;
        }

        // ── 條件 ──

        private string CommonBlock()
        {
            if (!Spawned)
            {
                return "DepthRim.ShuttleBoat.NotSpawned".Translate();
            }
            CompBreakdownable breakdown = GetComp<CompBreakdownable>();
            if (breakdown != null && breakdown.BrokenDown)
            {
                return "DepthRim.ShuttleBoat.BrokenDown".Translate();
            }
            return null;
        }

        /// <summary>正上方的海面格（不能上浮時無效、<paramref name="reason"/> 說明原因）。</summary>
        public PlanetTile SurfaceTileAbove(out string reason)
        {
            reason = CommonBlock();
            if (reason != null)
            {
                return PlanetTile.Invalid;
            }
            if (!IsUnderwaterMap(Map))
            {
                reason = "DepthRim.ShuttleBoat.NotUnderwater".Translate();
                return PlanetTile.Invalid;
            }
            if (Map.Parent is WorldObject_Submarine sub && sub.InFlight)
            {
                reason = "DepthRim.Bell.UnderWay".Translate();
                return PlanetTile.Invalid;
            }
            bool moonPool = this.OccupiedRect().Cells.Any(c => c.GetThingList(Map).Any(t => t.def == BoardingDefOf.DepthRim_MoonPool));
            if (!moonPool && this.OccupiedRect().Cells.Any(c => Map.roofGrid.Roofed(c)))
            {
                reason = "DepthRim.ShuttleBoat.Roofed".Translate();
                return PlanetTile.Invalid;
            }
            PlanetTile above = OceanWorldView.TileAbove(Map.Tile);
            if (!above.Valid)
            {
                reason = "DepthRim.Surface.Land".Translate();
                return PlanetTile.Invalid;
            }
            IceConditions.Info ice = IceConditions.At(above);
            if (ice.kind == IceKind.Shelf)
            {
                reason = "DepthRim.Surface.Shelf".Translate();
                return PlanetTile.Invalid;
            }
            if (ice.land)
            {
                reason = "DepthRim.Surface.Land".Translate();
                return PlanetTile.Invalid;
            }
            if (!ice.OpenSea)
            {
                reason = "DepthRim.ShuttleBoat.IceAbove".Translate();
                return PlanetTile.Invalid;
            }
            MapParent other = Find.WorldObjects.MapParentAt(above);
            if (other != null && !(other is WorldObject_SeaSurfaceSite))
            {
                reason = "DepthRim.Surface.Occupied".Translate(other.LabelCap);
                return PlanetTile.Invalid;
            }
            return above;
        }

        public string LowerBlockReason(out Building_HullCrane crane, out Map water, out IntVec3 spot, out Rot4 rot)
        {
            crane = null;
            water = null;
            spot = IntVec3.Invalid;
            rot = Rotation;
            string reason = CommonBlock();
            if (reason != null)
            {
                return reason;
            }
            if (IsUnderwaterMap(Map) || Afloat)
            {
                return "DepthRim.ShuttleBoat.NotOnDeck".Translate();
            }
            crane = Crane;
            if (crane == null)
            {
                return "DepthRim.ShuttleBoat.NoCrane".Translate(ShuttleBoatMath.CraneRange);
            }
            if (!crane.PowerOn)
            {
                return "DepthRim.Bell.NoPower".Translate();
            }
            if (crane.State != BellState.Stowed)
            {
                return "DepthRim.Bell.Busy".Translate();
            }
            if (Map.Parent is WorldObject_SurfaceShip ship && ship.underWay)
            {
                return "DepthRim.Bell.UnderWay".Translate();
            }
            if (!TryFindWaterBesideCrane(crane, Rotation, def.size, this, out water, out spot, out rot))
            {
                return "DepthRim.ShuttleBoat.NoSeaBeside".Translate();
            }
            return null;
        }

        public string HoistBlockReason(out Building_HullCrane crane, out IntVec3 spot, out Rot4 rot)
        {
            spot = IntVec3.Invalid;
            rot = Rotation;
            crane = null;
            string reason = CommonBlock();
            if (reason != null)
            {
                return reason;
            }
            if (!Afloat)
            {
                return "DepthRim.ShuttleBoat.NotAfloat".Translate();
            }
            crane = Crane;
            if (crane == null)
            {
                return "DepthRim.ShuttleBoat.NoCrane".Translate(ShuttleBoatMath.CraneRange);
            }
            if (!crane.PowerOn)
            {
                return "DepthRim.Bell.NoPower".Translate();
            }
            Map deck = crane.Map;
            IntVec2 size = def.size;
            Building_ShuttleBoat self = this;
            if (!TryFindNearCrane(deck, crane, Rotation, size, (c, r) => FitsOnDeck(deck, c, r, size, self), false, out spot, out rot))
            {
                return "DepthRim.ShuttleBoat.NoDeckRoom".Translate();
            }
            return null;
        }

        public string SailBlockReason()
        {
            return SailBlockReason(out _, out _);
        }

        /// <summary>出航條件；可以時 <paramref name="exit"/> 是駛出地圖的方向、<paramref name="laneLength"/> 是到邊緣的距離。</summary>
        public string SailBlockReason(out Rot4 exit, out int laneLength)
        {
            exit = Rotation;
            laneLength = 0;
            string reason = CommonBlock();
            if (reason != null)
            {
                return reason;
            }
            if (!Afloat)
            {
                return "DepthRim.ShuttleBoat.NotAfloat".Translate();
            }
            if (Map.Parent is WorldObject_SurfaceShip ship && ship.underWay)
            {
                return "DepthRim.Bell.UnderWay".Translate();
            }
            if (!Map.Tile.Valid || Map.Tile.LayerDef != PlanetLayerDefOf.Surface)
            {
                return "DepthRim.ShuttleBoat.NotAfloat".Translate();
            }
            if (PeopleAboard == 0)
            {
                return "DepthRim.ShuttleBoat.NoCrew".Translate();
            }
            if (FuelRangeTiles < 1)
            {
                return "DepthRim.ShuttleBoat.NoFuel".Translate();
            }
            if (!ShuttleBoatLanes.TryFindExit(this, out exit, out laneLength))
            {
                return "DepthRim.ShuttleBoat.NoExitLane".Translate();
            }
            return null;
        }

        public string DestinationBlockReason(PlanetTile from, PlanetTile to, out int tiles)
        {
            tiles = OceanRouting.Unreachable;
            if (!to.Valid || to == from)
            {
                return "DepthRim.Boarding.SameTile".Translate();
            }
            if (to.LayerDef != PlanetLayerDefOf.Surface)
            {
                return "DepthRim.ShuttleBoat.SurfaceOnly".Translate();
            }
            MapParent parent = Find.WorldObjects.MapParentAt(to);
            bool berthable = ShuttleBoatRouting.Passable(to) || ShuttleBoatRouting.Coastal(to) || (parent?.HasMap ?? false);
            if (!berthable)
            {
                return "DepthRim.ShuttleBoat.NoWaterway".Translate();
            }
            int range = FuelRangeTiles;
            tiles = ShuttleBoatRouting.Distance(from, to, Mathf.Max(range, 1) + 30);
            if (tiles < 0 || tiles >= OceanRouting.Unreachable)
            {
                return "DepthRim.Route.Unreachable".Translate();
            }
            if (tiles > range)
            {
                return "DepthRim.ShuttleBoat.OutOfFuel".Translate(ShuttleBoatMath.FuelFor(tiles).ToString("0"), (Fuel?.Fuel ?? 0f).ToString("0"));
            }
            WorldObject other = Find.WorldObjects.AllWorldObjects.FirstOrDefault(o => o.Tile == to && !(o is MapParent) && !(o is WorldObject_OceanLandmark) && !(o is WorldObject_TravelingShuttleBoat) && !(o is Caravan));
            if (other != null)
            {
                return "DepthRim.Boarding.Occupied".Translate();
            }
            if (parent != null && !parent.HasMap && !(parent is WorldObject_SeaSurfaceSite))
            {
                return "DepthRim.Surface.Occupied".Translate(parent.LabelCap);
            }
            return null;
        }

        // ── 動作 ──

        /// <summary>收掉原版載入程序（不倒出內容物），準備離開這張地圖。</summary>
        public void PrepareToMove()
        {
            CompTransporter transporter = Transporter;
            if (transporter == null || !Spawned)
            {
                return;
            }
            transporter.TryRemoveLord(Map);
            transporter.groupID = -1;
            transporter.leftToLoad?.Clear();
            Shuttle?.CleanUpLoadingVars();
        }

        /// <summary>
        /// 下艇的地方：在甲板或海床上＝艇的位置；浮在水上＝旁邊的甲板或岸邊，或上方平台層吊著它的吊架旁。都沒有時 false（漂在海上）。
        /// </summary>
        public bool TryGetDisembarkSpot(out Map map, out IntVec3 cell)
        {
            map = Map;
            cell = Position;
            if (!Spawned)
            {
                return false;
            }
            if (!Afloat)
            {
                return true;
            }
            Map m = Map;
            cell = this.OccupiedRect().ExpandedBy(1).EdgeCells.FirstOrDefault(c => c.InBounds(m) && c.Standable(m) && !IsWaterCell(m, c));
            if (cell.IsValid && cell.InBounds(m) && cell.Standable(m) && !IsWaterCell(m, cell))
            {
                return true;
            }
            Building_HullCrane crane = Crane;
            if (crane != null && crane.Map != Map)
            {
                map = crane.Map;
                cell = crane.Position;
                return true;
            }
            cell = IntVec3.Invalid;
            return false;
        }

        /// <summary>放出艇上的人與貨（在海上漂著、旁邊沒有甲板或吊架時不放）。</summary>
        public void Eject()
        {
            CompTransporter transporter = Transporter;
            if (transporter == null || !Spawned)
            {
                return;
            }
            if (!TryGetDisembarkSpot(out Map map, out IntVec3 drop))
            {
                Messages.Message("DepthRim.ShuttleBoat.NowhereToStep".Translate(), this, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            if (transporter.LoadingInProgressOrReadyToLaunch)
            {
                transporter.CancelLoad(Map);
            }
            if (!transporter.innerContainer.Any)
            {
                return;
            }
            transporter.innerContainer.TryDropAll(drop, map, ThingPlaceMode.Near);
        }

        /// <summary>換位置（吊上吊下，可能換到平台的另一層）：DeSpawn 再生成，內容物留在艇裡。</summary>
        private void MoveTo(Map map, IntVec3 spot, Rot4 rot, bool splash)
        {
            PrepareToMove();
            DeSpawn(DestroyMode.WillReplace);
            GenSpawn.Spawn(this, spot, map, rot);
            if (splash)
            {
                SubmarineSurfacing.Splash(map, this.OccupiedRect().Cells.ToList(), 6, 0.8f);
            }
            SoundDefOf.Building_Complete?.PlayOneShot(new TargetInfo(spot, map));
        }

        public void LowerToSea()
        {
            string block = LowerBlockReason(out _, out Map water, out IntVec3 spot, out Rot4 rot);
            if (block != null)
            {
                Messages.Message(block, this, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            MoveTo(water, spot, rot, splash: true);
            Messages.Message("DepthRim.ShuttleBoat.Lowered".Translate(), this, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        public void HoistToDeck()
        {
            string block = HoistBlockReason(out Building_HullCrane crane, out IntVec3 spot, out Rot4 rot);
            if (block != null)
            {
                Messages.Message(block, this, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            MoveTo(crane.Map, spot, rot, splash: false);
            Messages.Message("DepthRim.ShuttleBoat.Hoisted".Translate(), this, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        /// <summary>上浮：艇離開海底的地圖，依深度計時後浮到正上方的海面（不燒燃料）。</summary>
        public void Ascend()
        {
            PlanetTile above = SurfaceTileAbove(out string reason);
            if (!above.Valid)
            {
                Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Map map = Map;
            PlanetTile below = map.Tile;
            IntVec3 pos = Position;
            // 上浮總時間依深度（20～60 秒）；先在海底播約 5 秒的上浮淡出，剩下的在世界地圖上計時
            int total = ShuttleBoatMath.AscentTicks(WorldObject_Submarine.SeafloorAt(below));
            int worldTicks = Mathf.Max(1, total - ShuttleBoatPassage.DurationTicks);
            Messages.Message("DepthRim.ShuttleBoat.Ascending".Translate(total.ToStringTicksToPeriod()), new TargetInfo(pos, map), MessageTypeDefOf.NeutralEvent);
            ShuttleBoatPassage.StartAscent(this, below, above, worldTicks);
        }

        public void SailTo(PlanetTile destination)
        {
            string block = SailBlockReason(out Rot4 exit, out int laneLength);
            PlanetTile from = Map?.Tile ?? PlanetTile.Invalid;
            int tiles = OceanRouting.Unreachable;
            if (block == null)
            {
                block = DestinationBlockReason(from, destination, out tiles);
            }
            if (block != null)
            {
                Messages.Message(block, this, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Fuel?.ConsumeFuel(Mathf.Min(Fuel.Fuel, ShuttleBoatMath.FuelFor(tiles)));
            Messages.Message("DepthRim.ShuttleBoat.Departed".Translate(tiles), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent);
            // 駛出動畫（約 5 秒）結束才上世界地圖
            ShuttleBoatPassage.StartDeparture(this, exit, laneLength, from, destination, tiles);
        }

        private void StartChoosingDestination()
        {
            string block = SailBlockReason();
            if (block != null)
            {
                Messages.Message(block, this, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            PlanetTile from = Map.Tile;
            CameraJumper.TryJump(CameraJumper.GetWorldTarget(this));
            if (PlanetLayer.Selected != from.Layer)
            {
                PlanetLayer.Selected = from.Layer;
            }
            Find.WorldSelector.ClearSelection();
            Find.WorldTargeter.BeginTargeting(target =>
            {
                string reason = DestinationBlockReason(from, target.Tile, out _);
                if (reason != null)
                {
                    Messages.Message(reason, MessageTypeDefOf.RejectInput, historical: false);
                    return false;
                }
                SailTo(target.Tile);
                return true;
            }, canTargetTiles: true, closeWorldTabWhenFinished: true,
            extraLabelGetter: target =>
            {
                string reason = DestinationBlockReason(from, target.Tile, out int tiles);
                if (reason != null)
                {
                    return reason;
                }
                return "DepthRim.Boarding.SeaDistance".Translate(tiles) + "\n"
                    + "DepthRim.ShuttleBoat.FuelNeeded".Translate(ShuttleBoatMath.FuelFor(tiles).ToString("0"), (Fuel?.Fuel ?? 0f).ToString("0"));
            });
        }

        // ── 艙內空氣 ──

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || !this.IsHashIntervalTick(AirInterval))
            {
                return;
            }
            // 封閉艙：艙內常壓、有空氣——溺水消退，潛水服不耗氣
            foreach (Pawn p in PeopleInside)
            {
                if (!p.Dead && p.health.hediffSet.HasHediff(DepthRimDefOf.DepthRim_Drowning))
                {
                    HealthUtility.AdjustSeverity(p, DepthRimDefOf.DepthRim_Drowning, -BellMath.RecoveryPerUpdate);
                }
            }
        }

        // ── 指令與檢視 ──

        private readonly Dictionary<string, (int frame, string reason)> blockCache = new Dictionary<string, (int, string)>();

        /// <summary>指令的停用原因每半秒左右算一次：水道檢查要掃整張地圖，不能每幀做。</summary>
        private string CachedBlock(string key, System.Func<string> compute)
        {
            int frame = Time.frameCount;
            if (blockCache.TryGetValue(key, out (int frame, string reason) c) && frame - c.frame < 30 && frame >= c.frame)
            {
                return c.reason;
            }
            string r = compute();
            blockCache[key] = (frame, r);
            return r;
        }

        private static Command_Action Make(string key, Texture2D icon, System.Action action, string block)
        {
            Command_Action cmd = new Command_Action
            {
                defaultLabel = ("DepthRim.ShuttleBoat." + key + "Label").Translate(),
                defaultDesc = ("DepthRim.ShuttleBoat." + key + "Desc").Translate(),
                icon = icon ?? BaseContent.BadTex,
                action = action,
            };
            if (block != null)
            {
                cmd.Disable(block);
            }
            return cmd;
        }

        /// <summary>FFF 推移：浮在水上（要用吊架收放）或正在載入時不能推。</summary>
        public bool BlocksRelocation(out string reason)
        {
            reason = null;
            if (Afloat)
            {
                reason = "DepthRim.ShuttleBoat.CannotPushAfloat".Translate();
                return true;
            }
            if (Transporter != null && Transporter.LoadingInProgressOrReadyToLaunch)
            {
                reason = "DepthRim.ShuttleBoat.CannotPushLoading".Translate();
                return true;
            }
            return false;
        }

        /// <summary>船體吊架上替這艘艇顯示的收放指令：在甲板上＝放艇下水，在水面上＝吊回甲板。</summary>
        public Command CraneGizmo()
        {
            Command_Action cmd = Afloat
                ? Make("Hoist", SubmarineIcons.Ascent, HoistToDeck, CachedBlock("hoist", () => HoistBlockReason(out _, out _, out _)))
                : Make("Lower", SubmarineIcons.Descent, LowerToSea, CachedBlock("lower", () => LowerBlockReason(out _, out _, out _, out _)));
            cmd.defaultLabel += " (" + LabelShortCap + ")";
            return cmd;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }
            if (Faction != Faction.OfPlayer || !Spawned)
            {
                yield break;
            }
            if (HeldThings != null && HeldThings.Any)
            {
                yield return Make("Unload", ContentFinder<Texture2D>.Get("UI/Commands/PodEject", reportFailure: false), Eject, null);
            }
            if (IsUnderwaterMap(Map))
            {
                SurfaceTileAbove(out string reason);
                yield return Make("Ascend", SubmarineIcons.Ascent, Ascend, reason);
                yield break;
            }
            if (Afloat)
            {
                yield return Make("Sail", ContentFinder<Texture2D>.Get("UI/Commands/LaunchShip", reportFailure: false), StartChoosingDestination, CachedBlock("sail", () => SailBlockReason()));
                if (Crane != null)
                {
                    yield return Make("Hoist", SubmarineIcons.Ascent, HoistToDeck, CachedBlock("hoist", () => HoistBlockReason(out _, out _, out _)));
                }
            }
            else
            {
                yield return Make("Lower", SubmarineIcons.Descent, LowerToSea, CachedBlock("lower", () => LowerBlockReason(out _, out _, out _, out _)));
            }
        }

        public override string GetInspectString()
        {
            List<string> lines = new List<string>();
            string s = base.GetInspectString();
            if (!s.NullOrEmpty())
            {
                lines.Add(s);
            }
            lines.Add("DepthRim.ShuttleBoat.Aboard".Translate(PeopleAboard, MaxPeople));
            if (Fuel != null)
            {
                lines.Add("DepthRim.ShuttleBoat.Range".Translate(FuelRangeTiles));
            }
            if (Spawned && !IsUnderwaterMap(Map))
            {
                bool crane = Crane != null;
                if (Afloat)
                {
                    lines.Add(crane ? "DepthRim.ShuttleBoat.StateAtCrane".Translate().ToString() : "DepthRim.ShuttleBoat.StateAdrift".Translate().ToString());
                }
                else
                {
                    lines.Add(crane ? "DepthRim.ShuttleBoat.StateStowed".Translate().ToString() : "DepthRim.ShuttleBoat.StateNoCrane".Translate().ToString());
                }
            }
            return string.Join("\n", lines);
        }
    }

    /// <summary>
    /// 交通艇的放置：不限制位置（只有在水上才能出航，放哪裡都可以）。放置時標出各船體吊架的收放範圍，方便停在吊架旁。
    /// </summary>
    public class PlaceWorker_ShuttleBoat : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            Map map = Find.CurrentMap;
            if (map == null || Building_ShuttleBoat.IsUnderwaterMap(map))
            {
                return;
            }
            foreach (Building_HullCrane d in map.listerBuildings.allBuildingsColonist.OfType<Building_HullCrane>())
            {
                CellRect r = d.OccupiedRect();
                GenDraw.DrawFieldEdges(r.ExpandedBy(Mathf.FloorToInt(ShuttleBoatMath.CraneRange)).ClipInsideMap(map).Cells.Where(c => Building_HullCrane.Gap(r, CellRect.SingleCell(c)) <= ShuttleBoatMath.CraneRange).ToList());
            }
        }
    }

    /// <summary>
    /// 交通艇在世界地圖上：上浮（海底 → 正上方的海面，同一格）或水面航行（沿海路到目的地）。
    /// 抵達後停在目的地的地圖上（沒有地圖就開一個海面地點），見 <see cref="Building_ShuttleBoat.TryFindMooring"/>。
    /// </summary>
    public class WorldObject_TravelingShuttleBoat : WorldObject, IThingHolder
    {
        private ThingOwner<Building_ShuttleBoat> holder;

        public PlanetTile from = PlanetTile.Invalid;

        public PlanetTile to = PlanetTile.Invalid;

        public int departTick;

        public int arriveTick;

        public bool ascent;

        /// <summary>上浮時：在海底地圖上的座標（浮上去的海面盡量在同一個位置）。</summary>
        public IntVec3 origin = IntVec3.Invalid;

        public Rot4 rotation = Rot4.North;

        public WorldObject_TravelingShuttleBoat()
        {
            holder = new ThingOwner<Building_ShuttleBoat>(this, oneStackOnly: true);
        }

        public Building_ShuttleBoat Boat => holder.InnerListForReading.FirstOrDefault();

        public ThingOwner GetDirectlyHeldThings() => holder;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
        }

        public void SetupAscent(Building_ShuttleBoat boat, PlanetTile below, PlanetTile above, IntVec3 pos, int ticks)
        {
            rotation = boat.Rotation;
            holder.TryAdd(boat);
            ascent = true;
            from = above;
            to = above;
            Tile = above;
            origin = pos;
            SetFaction(boat.Faction);
            departTick = Find.TickManager.TicksGame;
            arriveTick = departTick + Mathf.Max(1, ticks);
        }

        public void SetupSail(Building_ShuttleBoat boat, PlanetTile origin, PlanetTile destination, int tiles)
        {
            rotation = boat.Rotation;
            holder.TryAdd(boat);
            ascent = false;
            from = origin;
            to = destination;
            Tile = origin;
            SetFaction(boat.Faction);
            departTick = Find.TickManager.TicksGame;
            arriveTick = departTick + Mathf.Max(1, tiles) * ShuttleBoatMath.TicksPerTile;
        }

        public float Progress => arriveTick <= departTick ? 1f
            : Mathf.Clamp01((float)(Find.TickManager.TicksGame - departTick) / (arriveTick - departTick));

        public override Vector3 DrawPos => Vector3.Slerp(Find.WorldGrid.GetTileCenter(from), Find.WorldGrid.GetTileCenter(to), Progress);

        public override string GetInspectString()
        {
            string s = base.GetInspectString();
            string line = ascent ? "DepthRim.ShuttleBoat.WorldAscending".Translate(Progress.ToStringPercent()).ToString()
                : "DepthRim.ShuttleBoat.WorldSailing".Translate(Progress.ToStringPercent()).ToString();
            int people = Boat?.PeopleAboard ?? 0;
            line += "\n" + "DepthRim.ShuttleBoat.Aboard".Translate(people, Boat?.MaxPeople ?? 0);
            return s.NullOrEmpty() ? line : s + "\n" + line;
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (Find.TickManager.TicksGame >= arriveTick)
            {
                Arrive();
            }
        }

        public void Arrive()
        {
            Building_ShuttleBoat boat = Boat;
            if (boat == null)
            {
                Destroy();
                return;
            }
            Tile = to;
            MapParent parent = Find.WorldObjects.MapParentAt(to);
            Map map = parent?.Map;
            if (map == null)
            {
                if (parent != null)
                {
                    map = GetOrGenerateMapUtility.GetOrGenerateMap(to, Find.World.info.initialMapSize, parent.def);
                }
                else if (SurfaceRouting.Navigable(to))
                {
                    // 海上：開一個海面地點
                    map = DebugActions_SeaSurface.CreateAt(to);
                    parent = map.Parent;
                }
                else
                {
                    // 沿海或有河流的陸地：比照原版商隊紮營，開一個營地地圖
                    map = GetOrGenerateMapUtility.GetOrGenerateMap(to, WorldObjectDefOf.Camp.overrideMapSize ?? Find.World.info.initialMapSize, WorldObjectDefOf.Camp);
                    parent = map.Parent;
                    parent.SetFaction(Faction.OfPlayer);
                }
            }
            IntVec3 preferred = ascent && origin.IsValid && origin.InBounds(map) ? origin : map.Center;
            // 水面航行：只能沿直線從地圖邊緣的水體駛入；從海底上浮：原地浮上來（淡入）
            if (!Building_ShuttleBoat.TryFindMooring(map, preferred, rotation, boat.def.size, requireLane: !ascent, out IntVec3 spot, out Rot4 rot, out bool beside, out int laneLength))
            {
                // 整張地圖都沒有水（不該發生）：放到能站的地方
                spot = CellFinder.TryFindRandomCellNear(map.Center, map, 40, c => Building_ShuttleBoat.FitsOnDeck(map, c, rotation, boat.def.size, null), out IntVec3 any) ? any : map.Center;
                rot = rotation;
                beside = true;
                laneLength = -1;
            }
            holder.Remove(boat);
            if (ascent)
            {
                DepthRimDefOf.DepthRim_Breach?.PlayOneShot(new TargetInfo(spot, map));
                laneLength = -1;
            }
            ShuttleBoatPassage.StartArrival(boat, map, spot, rot, laneLength, beside, parent.LabelCap);
            Destroy();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref holder, "boat", this);
            Scribe_Values.Look(ref from, "from", PlanetTile.Invalid);
            Scribe_Values.Look(ref to, "to", PlanetTile.Invalid);
            Scribe_Values.Look(ref departTick, "departTick", 0);
            Scribe_Values.Look(ref arriveTick, "arriveTick", 0);
            Scribe_Values.Look(ref ascent, "ascent", false);
            Scribe_Values.Look(ref origin, "origin", IntVec3.Invalid);
            Scribe_Values.Look(ref rotation, "rotation", Rot4.North);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                holder ??= new ThingOwner<Building_ShuttleBoat>(this, oneStackOnly: true);
            }
        }
    }

    /// <summary>出航封鎖的交通艇部分：掛在吊架旁海面上的艇要先吊回甲板，船才能出航（否則艇會被留在原地）。</summary>
    public static class ShuttleBoatLock
    {
        public static string Reason(Map map, ICollection<IntVec3> footprint = null)
        {
            if (map == null)
            {
                return null;
            }
            foreach (Building_ShuttleBoat boat in map.listerBuildings.allBuildingsColonist.OfType<Building_ShuttleBoat>())
            {
                if (!boat.Afloat)
                {
                    continue;
                }
                foreach (Building_HullCrane d in Building_ShuttleBoat.CranesNear(map, boat.OccupiedRect(), otherLevel: false))
                {
                    if (footprint == null || footprint.Contains(d.Position))
                    {
                        return "DepthRim.ShuttleBoat.NotStowedLock".Translate();
                    }
                }
            }
            return null;
        }
    }
}
