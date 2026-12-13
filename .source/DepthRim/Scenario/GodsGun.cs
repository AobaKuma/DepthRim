using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 耶和華之槍（設計稿 §5）：全球軌道打擊。鐵則是<b>水面下的地圖絕對不打</b>（§5.1），所以有三道檢查：
    /// <list type="number">
    /// <item>開始充能前 <see cref="CanTarget"/>；</item>
    /// <item>倒數結束時再判定一次（<see cref="ScenPart_OrbitalHunters"/>）；</item>
    /// <item>生成 <see cref="PowerBeam"/> 之前 <see cref="SafeToStrike"/>：海洋層或航行中的潛艇一律放棄並記警告。</item>
    /// </list>
    /// 旅隊的直接傷害結算在 M5。
    /// </summary>
    public static class GodsGun
    {
        /// <summary>這張地圖在水面以上、打得到（§5.1 的表）。</summary>
        public static bool CanTarget(Map map)
        {
            if (map == null || map.Disposed)
            {
                return false;
            }
            // 海面的兩層、上浮或破冰的地點：在水面上
            if (SeaLevels.IsAnyLevel(map) || SubmarineSurfacing.IsSurfacedMap(map))
            {
                return true;
            }
            // 航行中的潛艇（任何深度）、其他有深度的父物件
            if (map.Parent is WorldObject_Submarine || map.Parent is IDepthTierProvider)
            {
                return false;
            }
            // 其他口袋地圖（洞穴等）在地底下，光束打不進去
            if (map.Parent is PocketMapParent)
            {
                return false;
            }
            // 海洋層上的地圖就是水下地圖
            return !OceanRouting.IsOcean(map.Tile);
        }

        /// <summary>
        /// 第三道檢查：真的要生成光束前，地圖在海洋層、或父物件是潛艇，就放棄（前兩道漏掉的狀況，例如讀檔時狀態對不上）。
        /// </summary>
        public static bool SafeToStrike(Map map)
        {
            if (map == null || map.Disposed)
            {
                return false;
            }
            if (OceanRouting.IsOcean(map.Tile) || map.Parent is WorldObject_Submarine)
            {
                Log.Warning($"[DepthRim] Jehovah's Gun refused to strike {map} ({map.Parent?.def?.defName}): it is underwater.");
                return false;
            }
            return CanTarget(map);
        }

        /// <summary>
        /// 打擊：在鎖定等級達到上限的殖民者附近生成原版 <see cref="PowerBeam"/>（§5.3）。回傳生成的光束數，0 = 沒打。
        /// </summary>
        public static int Strike(Map map, ScenPart_OrbitalHunters part, int beams, int durationTicks)
        {
            if (!SafeToStrike(map))
            {
                return 0;
            }
            int spawned = 0;
            Pawn[] targets = part.HuntedColonistsOn(map).ToArray();
            for (int i = 0; i < beams; i++)
            {
                IntVec3 near = targets.Length > 0 ? targets[i % targets.Length].PositionHeld : map.Center;
                if (!CellFinder.TryFindRandomCellNear(near, map, 6, c => true, out IntVec3 cell))
                {
                    cell = near;
                }
                PowerBeam beam = (PowerBeam)GenSpawn.Spawn(ThingDefOf.PowerBeam, cell, map);
                beam.duration = durationTicks;
                beam.StartStrike();
                spawned++;
            }
            return spawned;
        }
    }
}
