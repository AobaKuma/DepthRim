using RimWorld;
using RimWorld.Planet;
using Verse;

namespace DepthRim
{
    /// <summary>殖民者所在地點對鎖定等級的影響（設計稿 §3.2）。</summary>
    public enum ExposureKind
    {
        /// <summary>飛行中的運輸艙、重力船、機巢地圖等：不上升也不下降。</summary>
        Paused,

        /// <summary>變溫層以下：每 1 天下降 1 天。</summary>
        Recovering,

        /// <summary>水下淺海：不上升也不下降；但已經達到上限的人待在這裡，鎖定照樣跟著（<see cref="ExposureUtility.HoldsLock"/>）。</summary>
        Shallow,

        /// <summary>海面、平台層、上浮的潛艇、海面船舶、軌道：上升 ×1。</summary>
        Surface,

        /// <summary>陸地地圖與地面旅隊：上升 ×1.5。</summary>
        Land,
    }

    /// <summary>
    /// 判斷一個殖民者現在在哪種地點（設計稿 §3.2 的表）。只看殖民者在哪裡，不看屋頂或建築。
    /// 主動聲納不影響鎖定等級（§3.2）。
    /// </summary>
    public static class ExposureUtility
    {
        /// <summary>每 tick 的鎖定等級變化倍率：正數是上升，負數是下降。</summary>
        public static float Rate(ExposureKind kind)
        {
            switch (kind)
            {
                case ExposureKind.Recovering: return -1f;
                case ExposureKind.Surface: return 1f;
                case ExposureKind.Land: return 1.5f;
                default: return 0f;
            }
        }

        /// <summary>鎖定等級在這裡會上升。</summary>
        public static bool Drains(ExposureKind kind) => Rate(kind) > 0f;

        /// <summary>鎖定等級已經達到上限的人待在這裡，地點就會被鎖定：會上升的地點，加上淺海（淺海擋不住已經鎖定的目標）。</summary>
        public static bool HoldsLock(ExposureKind kind) => Drains(kind) || kind == ExposureKind.Shallow;

        public static ExposureKind ForTier(DepthTier tier) => tier == DepthTier.Shallow ? ExposureKind.Shallow : ExposureKind.Recovering;

        /// <summary>一張地圖對待在上面的殖民者算哪種地點。</summary>
        public static ExposureKind ForMap(Map map)
        {
            if (map == null)
            {
                return ExposureKind.Paused;
            }
            // 海面的兩層（水面層、平台層）與破冰或上浮的地點：都在水面以上
            if (SeaLevels.IsAnyLevel(map) || SubmarineSurfacing.IsSurfacedMap(map))
            {
                return ExposureKind.Surface;
            }
            // 海底星艦的反應爐啟動中：訊號穿透到軌道上，無視水深（終局設計稿 §8、劇本路線 A）。耶和華之槍照樣打不到（GodsGun.CanTarget 看的是水下）
            if (SeabedStarship.SiteOf(map)?.StartingUp == true)
            {
                return ExposureKind.Surface;
            }
            // 航行中的潛艇（自己的地圖）：看目前的深度
            if (map.Parent is IDepthTierProvider)
            {
                return ForTier(FloodingUtility.DepthTierOf(map));
            }
            // 其他口袋地圖（洞穴等）跟著來源地圖
            if (map.Parent is PocketMapParent pocket && pocket.sourceMap != null && pocket.sourceMap != map)
            {
                return ForMap(pocket.sourceMap);
            }
            PlanetTile tile = map.Tile;
            if (OceanRouting.IsOcean(tile))
            {
                return ForTier(FloodingUtility.DepthTierOf(map));
            }
            if (tile.Valid && tile.LayerDef != null && tile.LayerDef.isSpace)
            {
                // 機巢本身已經有襲擊，原版機械追兵也排除它
                return map.generatorDef == MapGeneratorDefOf.Mechhive ? ExposureKind.Paused : ExposureKind.Surface;
            }
            return tile.Valid && tile.Tile != null && tile.Tile.WaterCovered ? ExposureKind.Surface : ExposureKind.Land;
        }

        /// <summary>
        /// 一個殖民者現在算哪種地點，<paramref name="location"/> 是他所在的地圖或旅隊（暫停時為 null）。
        /// 鎖定與襲擊以這個地點為單位（§3.1）。
        /// </summary>
        public static ExposureKind ForPawn(Pawn pawn, out object location)
        {
            Caravan caravan = pawn.GetCaravan();
            if (caravan != null)
            {
                // 旅隊只會在地表上（海洋層不能組旅隊），一律算陸地
                location = caravan;
                return ExposureKind.Land;
            }
            Map map = pawn.MapHeld;
            if (map != null)
            {
                location = map;
                return ForMap(map);
            }
            location = null;
            return ExposureKind.Paused;
        }

        /// <summary>鎖定等級只記在人形殖民者身上（含奴隸）；動物、機械體、囚犯、客人不算（§3.1）。</summary>
        public static bool Counts(Pawn pawn)
        {
            return pawn != null && !pawn.Dead && pawn.RaceProps.Humanlike && pawn.IsColonist;
        }

        public static string LocationLabel(object location)
        {
            switch (location)
            {
                case Caravan caravan: return caravan.LabelCap;
                case Map map: return map.Parent?.LabelCap ?? map.ToString();
                default: return "?";
            }
        }

        public static GlobalTargetInfo LocationTarget(object location)
        {
            switch (location)
            {
                case Caravan caravan: return caravan;
                case Map map when map.Parent != null: return map.Parent;
                default: return GlobalTargetInfo.Invalid;
            }
        }
    }
}
