using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 路線 B 的墜毀機械船（劇本「深淵逃亡」設計稿 §7.2、M7）：淺海海床上散落的機械船殘骸，中間是一具還能用的重力引擎。
    /// 比照奧德賽「機械訊號」任務（<c>QuestNode_Root_MechanoidSignal</c>）的內容：引擎、4～6 塊機械船殘塊、
    /// 每塊 0～2 具機械殘骸、總共 350～375 片重力石板（禁止搬運，玩家自己解禁）。
    /// 引擎不屬於任何派系；殖民者檢查之後（原版 <see cref="Building_GravEngine.Inspect"/>）才歸玩家，之後可以拆下帶走。
    /// </summary>
    public class GenStep_CrashedMechShip : GenStep
    {
        public IntRange chunks = new IntRange(4, 6);

        public IntRange deadMechsPerChunk = new IntRange(0, 2);

        public IntRange gravlitePanels = new IntRange(350, 375);

        public override int SeedPart => 902337415;

        /// <summary>最後一次生成的引擎位置（測試用）。</summary>
        public static IntVec3 lastEngine = IntVec3.Invalid;

        public override void Generate(Map map, GenStepParams parms)
        {
            ThingDef engineDef = ThingDefOf.GravEngine;
            if (engineDef == null)
            {
                return;
            }
            IntVec3 center = FindSpot(map, 14);
            lastEngine = center;
            TerrainDef seabed = SeabedNear(map, center);
            foreach (IntVec3 c in GenRadial.RadialCellsAround(center, 14f, true).Where(c => c.InBounds(map)))
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t.def.destroyable && (t.def.category == ThingCategory.Building || t.def.category == ThingCategory.Plant))
                    {
                        t.Destroy();
                    }
                }
                if (map.terrainGrid.TerrainAt(c) == DepthRimDefOf.DepthRim_Abyss && seabed != null)
                {
                    map.terrainGrid.SetTerrain(c, seabed);
                }
                map.roofGrid.SetRoof(c, null);
            }
            Thing engine = ThingMaker.MakeThing(engineDef);
            GenSpawn.Spawn(engine, center, map, engineDef.defaultPlacingRot, WipeMode.Vanish);

            int n = chunks.RandomInRange;
            int panelsEach = gravlitePanels.RandomInRange / Mathf.Max(1, n);
            List<IntVec3> used = new List<IntVec3> { center };
            ThingDef chunkDef = DefDatabase<ThingDef>.GetNamedSilentFail("ShipChunk_Mech");
            List<PawnKindDef> kinds = new List<PawnKindDef> { PawnKindDefOf.Mech_Pikeman, PawnKindDefOf.Mech_Scyther }.Where(k => k != null).ToList();
            for (int i = 0; i < n; i++)
            {
                if (!CellFinder.TryFindRandomCellNear(center, map, 12, c => c.Standable(map) && !c.InHorDistOf(center, 4f) && used.All(u => !c.InHorDistOf(u, 3f)), out IntVec3 at))
                {
                    continue;
                }
                used.Add(at);
                if (chunkDef != null)
                {
                    GenSpawn.Spawn(ThingMaker.MakeThing(chunkDef), at, map, WipeMode.Vanish);
                }
                for (int m = deadMechsPerChunk.RandomInRange; m > 0 && kinds.Count > 0 && Faction.OfMechanoids != null; m--)
                {
                    Pawn mech = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kinds.RandomElement(), Faction.OfMechanoids, forceDead: true));
                    if (mech?.Corpse != null)
                    {
                        mech.Corpse.SetForbidden(true, false);
                        GenPlace.TryPlaceThing(mech.Corpse, at, map, ThingPlaceMode.Near);
                    }
                }
                Thing panels = ThingMaker.MakeThing(ThingDefOf.GravlitePanel);
                panels.stackCount = Mathf.Min(panelsEach, panels.def.stackLimit);
                panels.SetForbidden(true, false);
                GenPlace.TryPlaceThing(panels, at, map, ThingPlaceMode.Near);
                for (int k = Rand.RangeInclusive(1, 3); k > 0; k--)
                {
                    IntVec3 slag = CellFinder.RandomClosewalkCellNear(at, map, 3);
                    if (slag.Standable(map) && slag.GetFirstItem(map) == null)
                    {
                        GenSpawn.Spawn(ThingDefOf.ChunkSlagSteel, slag, map);
                    }
                }
            }
        }

        private static TerrainDef SeabedNear(Map map, IntVec3 center)
        {
            return GenRadial.RadialCellsAround(center, 20f, true).Where(c => c.InBounds(map)).Select(c => map.terrainGrid.TerrainAt(c))
                .Where(t => t != null && t != DepthRimDefOf.DepthRim_Abyss && t.passability != Traversability.Impassable)
                .GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }

        private static IntVec3 FindSpot(Map map, int radius)
        {
            IntVec3 best = map.Center;
            int bestScore = int.MaxValue;
            for (int i = 0; i < 40; i++)
            {
                IntVec3 c = map.Center + new IntVec3(Rand.RangeInclusive(-map.Size.x / 5, map.Size.x / 5), 0, Rand.RangeInclusive(-map.Size.z / 5, map.Size.z / 5));
                if (!CellRect.CenteredOn(c, radius).InBounds(map))
                {
                    continue;
                }
                int score = GenRadial.RadialCellsAround(c, radius, true).Count(x => map.terrainGrid.TerrainAt(x) == DepthRimDefOf.DepthRim_Abyss || x.GetEdifice(map) != null);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// 劇本的機巢任務（§7.2.1）：原版 <see cref="QuestNode_Root_Gravcore_Mechhive"/>，只改找地點的方式。
    /// 原版從玩家所在的格子找相連的軌道層；海洋層沒有和任何圖層相連，挑到潛艇或水下地圖就會失敗，
    /// 所以玩家在海洋層時，先換成正上方的地表格（<see cref="OceanWorldView.TileAbove"/>）再找軌道層。
    /// </summary>
    public class QuestNode_Root_HuntedCrewMechhive : QuestNode_Root_Gravcore_Mechhive
    {
        public static PlanetTile SurfaceRootFor(PlanetTile tile)
        {
            if (tile.Valid && OceanRouting.IsOcean(tile))
            {
                PlanetTile above = OceanWorldView.TileAbove(tile);
                if (above.Valid)
                {
                    return above;
                }
            }
            return tile;
        }

        protected override bool TryFindSiteTile(out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            if (!TileFinder.TryFindRandomPlayerTile(out PlanetTile root, allowCaravans: false, null, canBeSpace: true))
            {
                return false;
            }
            root = SurfaceRootFor(root);
            PlanetLayer target = null;
            if (layer != null && !Find.WorldGrid.TryGetFirstAdjacentLayerOfDef(root, layer, out target))
            {
                return false;
            }
            target ??= root.Layer;
            FastTileFinder.LandmarkMode landmarks = Rand.Chance(selectLandmarkChance) ? FastTileFinder.LandmarkMode.Required : FastTileFinder.LandmarkMode.Forbidden;
            int min = distanceFromColonyRange.TrueMin;
            int max = distanceFromColonyRange.TrueMax;
            FastTileFinder.TileQueryParams query = new FastTileFinder.TileQueryParams(root, min, max, landmarks, reachable: true, Hilliness.Undefined, Hilliness.Undefined);
            FastTileFinder.TileQueryParams desperate = new FastTileFinder.TileQueryParams(root, 1f, float.MaxValue, FastTileFinder.LandmarkMode.Any, reachable: true,
                Hilliness.Undefined, Hilliness.Undefined, checkBiome: false);
            List<PlanetTile> list = target.FastTileFinder.Query(query, allowedBiomes, allowedLandmarks, desperate);
            if (list.NullOrEmpty())
            {
                return false;
            }
            tile = list.RandomElement();
            return true;
        }
    }

    /// <summary>劇本裡檢查了重力引擎（不論來自墜毀機械船還是原版事件），就直接生成劇本的機巢任務（§7.2 第 3 點）。</summary>
    [HarmonyPatch(typeof(Building_GravEngine), nameof(Building_GravEngine.Inspect))]
    public static class Patch_GravEngineInspect_HuntedCrew
    {
        public static void Postfix()
        {
            ScenPart_OrbitalHunters.Current?.Notify_GravEngineInspected();
        }
    }

    /// <summary>劇本的機巢任務已經生成時，原版重力核心任務鏈不再給第二座機巢。</summary>
    [HarmonyPatch(typeof(QuestNode_Root_Gravcore_Mechhive), "TestRunInt")]
    public static class Patch_VanillaMechhive_HuntedCrew
    {
        public static void Postfix(QuestNode_Root_Gravcore_Mechhive __instance, ref bool __result)
        {
            if (__result && !(__instance is QuestNode_Root_HuntedCrewMechhive) && ScenPart_OrbitalHunters.Current?.MechhiveQuestGiven == true)
            {
                __result = false;
            }
        }
    }
}
