using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 交通艇在本地地圖的進出水道：艇只能沿直線從地圖邊緣的水體駛入、駛出（外海、深海、河流都算，橋下可以穿過，建築擋路）。
    /// 每張地圖算一次四個方向的「一路通到邊緣」表（<see cref="LaneGrid"/>），矩形的水道查詢就只要看靠邊那一排。
    /// </summary>
    public static class ShuttleBoatLanes
    {
        /// <summary>水道上的一格：能浮的水，或橋下的水；沒有建築（<paramref name="ignore"/> 本身不算）。</summary>
        public static bool LaneCell(Map map, IntVec3 c, Thing ignore)
        {
            if (!c.InBounds(map))
            {
                return false;
            }
            bool water = Building_ShuttleBoat.IsWaterCell(map, c);
            if (!water)
            {
                TerrainDef under = map.terrainGrid.UnderTerrainAt(c);
                water = map.terrainGrid.FoundationAt(c) != null && under != null && under.IsWater;
            }
            if (!water)
            {
                return false;
            }
            List<Thing> things = c.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (t != ignore && (t.def.category == ThingCategory.Building || t.def.IsFrame) && t.def.passability != Traversability.Standable)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>四個方向（北、東、南、西）各一張表：這一格往該方向到地圖邊緣是否全是水道。</summary>
        public sealed class LaneGrid
        {
            private readonly Map map;

            private readonly bool[][] run = new bool[4][];

            public LaneGrid(Map map, Thing ignore)
            {
                this.map = map;
                int w = map.Size.x;
                int h = map.Size.z;
                bool[] ok = new bool[w * h];
                for (int z = 0; z < h; z++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        ok[z * w + x] = LaneCell(map, new IntVec3(x, 0, z), ignore);
                    }
                }
                for (int d = 0; d < 4; d++)
                {
                    run[d] = new bool[w * h];
                }
                // 北（往 z 大）：從上緣往下累積；南：從下緣往上；東：從右緣；西：從左緣
                for (int x = 0; x < w; x++)
                {
                    for (int z = h - 1; z >= 0; z--)
                    {
                        int i = z * w + x;
                        run[Rot4.North.AsInt][i] = ok[i] && (z == h - 1 || run[Rot4.North.AsInt][i + w]);
                    }
                    for (int z = 0; z < h; z++)
                    {
                        int i = z * w + x;
                        run[Rot4.South.AsInt][i] = ok[i] && (z == 0 || run[Rot4.South.AsInt][i - w]);
                    }
                }
                for (int z = 0; z < h; z++)
                {
                    for (int x = w - 1; x >= 0; x--)
                    {
                        int i = z * w + x;
                        run[Rot4.East.AsInt][i] = ok[i] && (x == w - 1 || run[Rot4.East.AsInt][i + 1]);
                    }
                    for (int x = 0; x < w; x++)
                    {
                        int i = z * w + x;
                        run[Rot4.West.AsInt][i] = ok[i] && (x == 0 || run[Rot4.West.AsInt][i - 1]);
                    }
                }
            }

            private bool Run(Rot4 dir, int x, int z) => run[dir.AsInt][z * map.Size.x + x];

            /// <summary>矩形往 <paramref name="toward"/> 方向一路到地圖邊緣都是水道；<paramref name="length"/> 是矩形邊到地圖邊的格數。</summary>
            public bool Clear(CellRect r, Rot4 toward, out int length)
            {
                int w = map.Size.x;
                int h = map.Size.z;
                length = 0;
                if (toward == Rot4.South)
                {
                    length = r.minZ;
                    for (int x = r.minX; x <= r.maxX; x++)
                    {
                        if (r.minZ > 0 && !Run(toward, x, r.minZ - 1))
                        {
                            return false;
                        }
                    }
                    return true;
                }
                if (toward == Rot4.North)
                {
                    length = h - 1 - r.maxZ;
                    for (int x = r.minX; x <= r.maxX; x++)
                    {
                        if (r.maxZ < h - 1 && !Run(toward, x, r.maxZ + 1))
                        {
                            return false;
                        }
                    }
                    return true;
                }
                if (toward == Rot4.West)
                {
                    length = r.minX;
                    for (int z = r.minZ; z <= r.maxZ; z++)
                    {
                        if (r.minX > 0 && !Run(toward, r.minX - 1, z))
                        {
                            return false;
                        }
                    }
                    return true;
                }
                length = w - 1 - r.maxX;
                for (int z = r.minZ; z <= r.maxZ; z++)
                {
                    if (r.maxX < w - 1 && !Run(toward, r.maxX + 1, z))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        private static readonly Rot4[] All = { Rot4.North, Rot4.East, Rot4.South, Rot4.West };

        /// <summary>
        /// 駛出的方向：艇目前的矩形往某個方向一路到邊緣都是水道。先試船頭方向，再試最近的邊。
        /// </summary>
        public static bool TryFindExit(Building_ShuttleBoat boat, out Rot4 dir, out int length)
        {
            dir = boat.Rotation;
            length = 0;
            if (!boat.Spawned)
            {
                return false;
            }
            LaneGrid grid = new LaneGrid(boat.Map, boat);
            CellRect r = boat.OccupiedRect();
            if (grid.Clear(r, boat.Rotation, out length))
            {
                return true;
            }
            int best = int.MaxValue;
            bool found = false;
            foreach (Rot4 d in All)
            {
                if (grid.Clear(r, d, out int len) && len < best)
                {
                    best = len;
                    dir = d;
                    found = true;
                }
            }
            length = found ? best : 0;
            return found;
        }

        /// <summary>這個位置能沿直線從地圖邊緣駛入（船頭朝 <paramref name="rot"/>，從背後那一側的邊緣進來）。</summary>
        public static bool CanEnter(LaneGrid grid, IntVec3 pos, Rot4 rot, IntVec2 size, out int length)
        {
            return grid.Clear(GenAdj.OccupiedRect(pos, rot, size), rot.Opposite, out length);
        }
    }

    public enum PassageMode
    {
        /// <summary>從地圖邊緣駛入停靠點。</summary>
        Arrive,

        /// <summary>從所在位置駛出地圖邊緣，接著上世界地圖航行。</summary>
        Depart,

        /// <summary>原地淡入（從海底上浮、或沒有水道時）。</summary>
        Appear,

        /// <summary>在海底放開：原地往上浮（畫面上略往上移）並淡出，接著在世界地圖上浮到海面。</summary>
        Ascend,
    }

    /// <summary>
    /// 交通艇駛入、駛出的動畫（約 5 秒）：艇在動畫期間收在這個物件裡，畫面上沿直線移動。
    /// 離地圖邊緣太遠時只走最後（或最先）的 <see cref="MaxVisibleCells"/> 格，並在遠端淡入、淡出；沒有水道時原地淡入。
    /// 動畫結束：駛入＝艇生成在停靠點、人與貨下艇；駛出＝艇上世界地圖。
    /// </summary>
    public class ShuttleBoatPassage : Thing, IThingHolder
    {
        public const int DurationTicks = 300;

        public const int AppearTicks = 150;

        public const float MaxVisibleCells = 30f;

        /// <summary>上浮動畫：畫面上往北（上方）移多少格（貼圖不縮放）。</summary>
        public const float AscendRise = 1.5f;

        private ThingOwner<Building_ShuttleBoat> holder;

        public PassageMode mode;

        /// <summary>畫面上的起點與終點（格座標，含小數）。</summary>
        private Vector3 from;

        private Vector3 to;

        private Rot4 boatRot = Rot4.North;

        private int ticks;

        private int duration = DurationTicks;

        private float fadeIn;

        private float fadeOut;

        // 駛入：停靠點與是否能下艇
        private IntVec3 berth = IntVec3.Invalid;

        private bool disembark;

        private string arrivalLabel;

        // 駛出：世界航行的起訖
        private PlanetTile fromTile = PlanetTile.Invalid;

        private PlanetTile toTile = PlanetTile.Invalid;

        private int tiles;

        // 上浮：海底那一格、上方的海面格、在海底的座標、世界地圖上剩下的上浮時間
        private IntVec3 ascentOrigin = IntVec3.Invalid;

        private int ascentTicks;

        public ShuttleBoatPassage()
        {
            holder = new ThingOwner<Building_ShuttleBoat>(this, oneStackOnly: true);
        }

        public Building_ShuttleBoat Boat => holder.InnerListForReading.FirstOrDefault();

        public ThingOwner GetDirectlyHeldThings() => holder;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
        }

        private static Vector3 Center(IntVec3 pos, Rot4 rot, IntVec2 size) => GenThing.TrueCenter(pos, rot, size, 0f);

        /// <summary>駛入：艇從 <paramref name="rot"/> 背後的邊緣駛到 <paramref name="spot"/>。<paramref name="laneLength"/> &lt; 0 表示沒有水道（原地淡入）。</summary>
        public static void StartArrival(Building_ShuttleBoat boat, Map map, IntVec3 spot, Rot4 rot, int laneLength, bool disembark, string label)
        {
            ShuttleBoatPassage p = (ShuttleBoatPassage)ThingMaker.MakeThing(ShuttleBoatDefOf.DepthRim_ShuttleBoatPassage);
            p.holder.TryAdd(boat);
            p.boatRot = rot;
            p.berth = spot;
            p.disembark = disembark;
            p.arrivalLabel = label;
            p.to = Center(spot, rot, boat.def.size);
            Vector3 dir = rot.FacingCell.ToVector3();
            if (laneLength < 0)
            {
                p.mode = PassageMode.Appear;
                p.duration = AppearTicks;
                p.from = p.to;
                p.fadeIn = 1f;
            }
            else
            {
                p.mode = PassageMode.Arrive;
                // 走到地圖外一點（艇身長的一半再多一格）才算從邊緣進來
                float full = laneLength + Mathf.Max(boat.def.size.x, boat.def.size.z) * 0.5f + 1f;
                float shown = Mathf.Min(full, MaxVisibleCells);
                p.from = p.to - dir * shown;
                p.fadeIn = full > MaxVisibleCells ? 0.35f : 0.12f;
            }
            GenSpawn.Spawn(p, spot, map, WipeMode.VanishOrMoveAside);
        }

        /// <summary>駛出：艇沿 <paramref name="dir"/> 駛向地圖邊緣，動畫結束後上世界地圖往 <paramref name="destination"/>。</summary>
        public static void StartDeparture(Building_ShuttleBoat boat, Rot4 dir, int laneLength, PlanetTile origin, PlanetTile destination, int tiles)
        {
            Map map = boat.Map;
            IntVec3 pos = boat.Position;
            Vector3 start = boat.TrueCenter().WithY(0f);
            boat.PrepareToMove();
            boat.DeSpawn(DestroyMode.WillReplace);
            ShuttleBoatPassage p = (ShuttleBoatPassage)ThingMaker.MakeThing(ShuttleBoatDefOf.DepthRim_ShuttleBoatPassage);
            p.holder.TryAdd(boat);
            p.mode = PassageMode.Depart;
            p.boatRot = dir;
            p.fromTile = origin;
            p.toTile = destination;
            p.tiles = tiles;
            float full = laneLength + Mathf.Max(boat.def.size.x, boat.def.size.z) * 0.5f + 1f;
            float shown = Mathf.Min(full, MaxVisibleCells);
            p.from = start;
            p.to = start + dir.FacingCell.ToVector3() * shown;
            p.fadeOut = full > MaxVisibleCells ? 0.35f : 0.12f;
            GenSpawn.Spawn(p, pos, map, WipeMode.VanishOrMoveAside);
        }

        /// <summary>上浮：艇在海底原地往上浮並淡出（約 5 秒），結束後在世界地圖上浮到 <paramref name="above"/>（再花 <paramref name="worldTicks"/>）。</summary>
        public static void StartAscent(Building_ShuttleBoat boat, PlanetTile below, PlanetTile above, int worldTicks)
        {
            Map map = boat.Map;
            IntVec3 pos = boat.Position;
            Vector3 start = boat.TrueCenter().WithY(0f);
            Rot4 rot = boat.Rotation;
            boat.PrepareToMove();
            boat.DeSpawn(DestroyMode.WillReplace);
            ShuttleBoatPassage p = (ShuttleBoatPassage)ThingMaker.MakeThing(ShuttleBoatDefOf.DepthRim_ShuttleBoatPassage);
            p.holder.TryAdd(boat);
            p.mode = PassageMode.Ascend;
            p.boatRot = rot;
            p.from = start;
            p.to = start + new Vector3(0f, 0f, AscendRise);
            p.fadeOut = 0.7f;
            p.fromTile = below;
            p.toTile = above;
            p.ascentOrigin = pos;
            p.ascentTicks = worldTicks;
            GenSpawn.Spawn(p, pos, map, WipeMode.VanishOrMoveAside);
        }

        private float T => Mathf.Clamp01((float)ticks / Mathf.Max(1, duration));

        /// <summary>駛入減速停下、駛出由慢加速。</summary>
        private float Eased
        {
            get
            {
                float t = T;
                return mode == PassageMode.Depart || mode == PassageMode.Ascend ? t * t : 1f - (1f - t) * (1f - t);
            }
        }

        private float Alpha
        {
            get
            {
                float t = T;
                float a = 1f;
                if (fadeIn > 0f)
                {
                    a = Mathf.Min(a, Mathf.Clamp01(t / fadeIn));
                }
                if (fadeOut > 0f)
                {
                    a = Mathf.Min(a, Mathf.Clamp01((1f - t) / fadeOut));
                }
                return a;
            }
        }

        public override Vector3 DrawPos => Vector3.Lerp(from, to, Eased).WithY(AltitudeLayer.Building.AltitudeFor());

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            Building_ShuttleBoat boat = Boat;
            if (boat == null)
            {
                return;
            }
            Graphic g = boat.Graphic;
            Material mat = g.MatAt(boatRot, boat);
            float alpha = Alpha;
            if (alpha < 0.999f)
            {
                if (alpha <= 0.01f)
                {
                    return;
                }
                // 遮罩著色器（CutoutComplex）不能半透明：淡入淡出時換成同一張貼圖的透明材質
                int step = Mathf.Clamp(Mathf.RoundToInt(alpha * 20f), 1, 19);
                mat = MaterialPool.MatFrom(new MaterialRequest((Texture2D)mat.mainTexture, ShaderDatabase.Transparent, new Color(1f, 1f, 1f, step / 20f)));
            }
            Graphics.DrawMesh(g.MeshAt(boatRot), drawLoc, Quaternion.identity, mat, 0);
        }

        protected override void Tick()
        {
            base.Tick();
            if (ticks == 0 && mode != PassageMode.Appear)
            {
                if (mode == PassageMode.Ascend)
                {
                    SplashAt(from, 6, 0.6f);
                }
                else
                {
                    // 駛入／駛出：只在船尾翻起一點小水花（原版涉水水花），不用上浮破水那種大爆濺
                    Ripple(mode == PassageMode.Arrive ? DrawPos : from, 0.9f);
                }
            }
            ticks++;
            if (mode == PassageMode.Ascend)
            {
                // 放開時翻起的沙與一路往上的氣泡
                if (this.IsHashIntervalTick(45) && Alpha > 0.15f)
                {
                    SplashAt(from, 2, 0.4f);
                }
            }
            else if (mode != PassageMode.Appear && this.IsHashIntervalTick(20) && Alpha > 0.3f)
            {
                // 航跡：船尾一串小水花
                Vector3 stern = DrawPos - boatRot.FacingCell.ToVector3() * (Mathf.Max(Boat?.def.size.x ?? 2, Boat?.def.size.z ?? 3) * 0.5f);
                Ripple(stern, 0.6f);
            }
            if (ticks >= duration)
            {
                Finish();
            }
        }

        /// <summary>原版的小水花（人走進水裡那種），在地圖內才放。</summary>
        private void Ripple(Vector3 v, float size)
        {
            if (v.ToIntVec3().InBounds(Map))
            {
                FleckMaker.WaterSplash(v, Map, size, 0.6f);
            }
        }

        private void SplashAt(Vector3 v, int max, float scale)
        {
            IntVec3 c = v.ToIntVec3();
            if (c.InBounds(Map))
            {
                SubmarineSurfacing.Splash(Map, new List<IntVec3> { c }, max, scale);
            }
        }

        private void Finish()
        {
            Building_ShuttleBoat boat = Boat;
            Map map = Map;
            if (boat == null)
            {
                Destroy();
                return;
            }
            holder.Remove(boat);
            if (mode == PassageMode.Ascend)
            {
                Destroy();
                WorldObject_TravelingShuttleBoat rise = (WorldObject_TravelingShuttleBoat)WorldObjectMaker.MakeWorldObject(ShuttleBoatDefOf.DepthRim_TravelingShuttleBoat);
                rise.SetupAscent(boat, fromTile, toTile, ascentOrigin, ascentTicks);
                Find.WorldObjects.Add(rise);
                return;
            }
            if (mode == PassageMode.Depart)
            {
                Destroy();
                WorldObject_TravelingShuttleBoat travel = (WorldObject_TravelingShuttleBoat)WorldObjectMaker.MakeWorldObject(ShuttleBoatDefOf.DepthRim_TravelingShuttleBoat);
                travel.SetupSail(boat, fromTile, toTile, tiles);
                Find.WorldObjects.Add(travel);
                return;
            }
            IntVec3 spot = berth.IsValid ? berth : Position;
            Destroy();
            GenSpawn.Spawn(boat, spot, map, boatRot, WipeMode.VanishOrMoveAside);
            if (mode == PassageMode.Appear)
            {
                SubmarineSurfacing.Splash(map, boat.OccupiedRect().Cells.ToList(), 8, 1f);
            }
            else
            {
                FleckMaker.WaterSplash(boat.TrueCenter(), map, 1f, 0.5f);
            }
            FloodFillerFog.FloodUnfog(spot, map);
            if (disembark)
            {
                boat.Eject();
            }
            Messages.Message((disembark ? "DepthRim.ShuttleBoat.Moored" : "DepthRim.ShuttleBoat.Adrift").Translate(arrivalLabel ?? map.Parent?.LabelCap ?? ""), new TargetInfo(spot, map), MessageTypeDefOf.PositiveEvent);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref holder, "boat", this);
            Scribe_Values.Look(ref mode, "mode");
            Scribe_Values.Look(ref from, "from");
            Scribe_Values.Look(ref to, "to");
            Scribe_Values.Look(ref boatRot, "boatRot", Rot4.North);
            Scribe_Values.Look(ref ticks, "ticks");
            Scribe_Values.Look(ref duration, "duration", DurationTicks);
            Scribe_Values.Look(ref fadeIn, "fadeIn");
            Scribe_Values.Look(ref fadeOut, "fadeOut");
            Scribe_Values.Look(ref berth, "berth", IntVec3.Invalid);
            Scribe_Values.Look(ref disembark, "disembark");
            Scribe_Values.Look(ref arrivalLabel, "arrivalLabel");
            Scribe_Values.Look(ref fromTile, "fromTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref toTile, "toTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref tiles, "tiles");
            Scribe_Values.Look(ref ascentOrigin, "ascentOrigin", IntVec3.Invalid);
            Scribe_Values.Look(ref ascentTicks, "ascentTicks");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                holder ??= new ThingOwner<Building_ShuttleBoat>(this, oneStackOnly: true);
            }
        }
    }

    /// <summary>
    /// 交通艇的世界航線：海（<see cref="SurfaceRouting.Navigable"/>）與有河流的地塊都能走；
    /// 目的地可以是這些地塊，或沿海的陸地（緊鄰可航行的海）、已經有地圖的地塊。航程短（滿箱十幾格），直接有界 BFS。
    /// </summary>
    public static class ShuttleBoatRouting
    {
        private static readonly Dictionary<(PlanetTile, int, int), Dictionary<int, int>> cache = new Dictionary<(PlanetTile, int, int), Dictionary<int, int>>();

        public static bool HasRiver(PlanetTile tile)
        {
            return tile.Valid && tile.Tile is SurfaceTile s && s.Rivers != null && s.Rivers.Count > 0;
        }

        /// <summary>艇能經過的地塊：可航行的海，或有河流的地塊。</summary>
        public static bool Passable(PlanetTile tile)
        {
            return tile.Valid && tile.LayerDef == PlanetLayerDefOf.Surface && (SurfaceRouting.Navigable(tile) || HasRiver(tile));
        }

        public static bool Coastal(PlanetTile tile)
        {
            return tile.Valid && tile.LayerDef == PlanetLayerDefOf.Surface && Find.World.CoastDirectionAt(tile).IsValid;
        }

        private static Dictionary<int, int> Flood(PlanetTile from, int maxTiles)
        {
            (PlanetTile, int, int) key = (from, maxTiles, Find.TickManager.TicksAbs / GenDate.TicksPerDay);
            if (cache.TryGetValue(key, out Dictionary<int, int> dist))
            {
                return dist;
            }
            if (cache.Count > 8)
            {
                cache.Clear();
            }
            dist = new Dictionary<int, int> { [from.tileId] = 0 };
            Queue<PlanetTile> open = new Queue<PlanetTile>();
            open.Enqueue(from);
            List<PlanetTile> nb = new List<PlanetTile>();
            while (open.Count > 0)
            {
                PlanetTile cur = open.Dequeue();
                int d = dist[cur.tileId];
                if (d >= maxTiles)
                {
                    continue;
                }
                nb.Clear();
                Find.WorldGrid.GetTileNeighbors(cur, nb);
                foreach (PlanetTile n in nb)
                {
                    if (dist.ContainsKey(n.tileId) || !Passable(n))
                    {
                        continue;
                    }
                    dist[n.tileId] = d + 1;
                    open.Enqueue(n);
                }
            }
            cache[key] = dist;
            return dist;
        }

        /// <summary>到 <paramref name="to"/> 的格數（最多 <paramref name="maxTiles"/>）；到不了時 <see cref="OceanRouting.Unreachable"/>。</summary>
        public static int Distance(PlanetTile from, PlanetTile to, int maxTiles)
        {
            if (!from.Valid || !to.Valid || from.Layer != to.Layer || maxTiles < 1)
            {
                return OceanRouting.Unreachable;
            }
            Dictionary<int, int> dist = Flood(from, maxTiles);
            if (dist.TryGetValue(to.tileId, out int direct))
            {
                return direct;
            }
            // 不能經過、但可以停靠的地塊（沿海陸地、已有地圖的地塊）：走到旁邊再進去
            bool berth = Coastal(to) || (Find.WorldObjects.MapParentAt(to)?.HasMap ?? false);
            if (!berth)
            {
                return OceanRouting.Unreachable;
            }
            List<PlanetTile> nb = new List<PlanetTile>();
            Find.WorldGrid.GetTileNeighbors(to, nb);
            int best = OceanRouting.Unreachable;
            foreach (PlanetTile n in nb)
            {
                if (dist.TryGetValue(n.tileId, out int d) && d + 1 <= maxTiles && d + 1 < best)
                {
                    best = d + 1;
                }
            }
            return best;
        }
    }
}
