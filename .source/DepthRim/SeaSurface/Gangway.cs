using System.Collections.Generic;
using Fortified;
using HarmonyLib;
using RimWorld;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 舷梯（<see cref="DepthRimDefOf.DepthRim_Gangway"/>）用 FFF 的 <see cref="Building_RetractableBridge"/>。
    /// 開放海面不是 FFF 認得的水或虛空，這裡讓它算空隙。不用 <see cref="IMapVoidTerrain"/>：那會連船體範圍的判定與拆平台時還原的地形一起改掉。
    /// </summary>
    [HarmonyPatch(typeof(RetractableBridgeUtility), nameof(RetractableBridgeUtility.IsGap))]
    public static class Patch_BridgeGap_OpenSea
    {
        [HarmonyPostfix]
        public static void Postfix(IntVec3 c, Map map, ref bool __result)
        {
            // IsOpenSea 看 TerrainAt：鋪了地基（橋、臨時甲板）的格子不算
            if (!__result && SeaSurface.IsOpenSea(c, map) && c.GetEdifice(map) == null)
            {
                __result = true;
            }
        }
    }

    /// <summary>舷梯只能蓋在水面層的甲板上（正前方是不是空隙由 <see cref="PlaceWorker_RetractableBridge"/> 檢查）。</summary>
    public class PlaceWorker_Gangway : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            // 海面地圖，或原版海岸地圖上的船（靠岸時接岸，M3）
            bool vanilla = SeaLevels.IsVanillaSurface(map);
            if (!SeaLevels.IsSeaLevel(map) && !vanilla)
            {
                return "DepthRim.Gangway.SeaLevelOnly".Translate();
            }
            if (SeaSurface.IsOpenSea(loc, map) || (vanilla && !MapComponent_SeabedMemory.IsPlatform(map.terrainGrid.TerrainAt(loc))))
            {
                return "DepthRim.Gangway.MustBeOnDeck".Translate();
            }
            return true;
        }
    }

    /// <summary>海面地圖上有人或物品掉進海裡：物品沉下去，人爬回最近的甲板（受點傷），附近沒有甲板就失蹤。</summary>
    public static class SeaDrop
    {
        /// <summary>爬回甲板的搜尋半徑（格）。</summary>
        public const float ClimbRadius = 12f;

        /// <summary>給驗收測試：累計爬回甲板、失蹤的人數。</summary>
        public static int climbedBack;

        public static int lost;

        private static readonly List<Thing> tmp = new List<Thing>();

        /// <summary>這一格變成開放海面了：處理上面的東西。</summary>
        public static void FellIntoSea(IntVec3 c, Map map)
        {
            tmp.Clear();
            tmp.AddRange(c.GetThingList(map));
            foreach (Thing t in tmp)
            {
                if (t is Pawn pawn && pawn.Spawned && !pawn.Destroyed)
                {
                    Rescue(pawn);
                }
            }
            tmp.Clear();
            Patch_AbyssSwallowsItems.SwallowAt(c, map);
        }

        public static void Rescue(Pawn pawn)
        {
            Map map = pawn.Map;
            IntVec3 from = pawn.Position;
            IntVec3 safe = IntVec3.Invalid;
            int n = GenRadial.NumCellsInRadius(ClimbRadius);
            for (int i = 1; i < n; i++)
            {
                IntVec3 c = from + GenRadial.RadialPattern[i];
                if (c.InBounds(map) && !SeaSurface.IsOpenSea(c, map) && c.Standable(map))
                {
                    safe = c;
                    break;
                }
            }
            map.GetComponent<MapComponent_PlatformSupport>()?.Splash(from);
            if (!safe.IsValid)
            {
                lost++;
                Messages.Message("DepthRim.Gangway.PawnLost".Translate(pawn.LabelShort, pawn), new LookTargets(new TargetInfo(from, map)), MessageTypeDefOf.PawnDeath);
                pawn.Kill(null);
                if (pawn.Corpse != null && !pawn.Corpse.Destroyed)
                {
                    pawn.Corpse.Destroy();
                }
                return;
            }
            climbedBack++;
            pawn.pather?.StopDead();
            pawn.Position = safe;
            pawn.Notify_Teleported(true, true);
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Blunt, Rand.Range(3f, 8f)));
            Messages.Message("DepthRim.Gangway.PawnFell".Translate(pawn.LabelShort, pawn), new LookTargets(pawn), MessageTypeDefOf.NegativeHealthEvent);
        }
    }

    /// <summary>
    /// 地基（原版的橋、重型橋）被拆掉或炸毀後露出開放海面：上面的人落海、物品沉下去。
    /// 原版只處理建築（<c>destroyBuildingsOnDestroyed</c>）；開放海面不可通行，不處理的話人會卡在海上。
    /// </summary>
    [HarmonyPatch(typeof(TerrainGrid), nameof(TerrainGrid.RemoveFoundation))]
    public static class Patch_FoundationRemovedOverSea
    {
        [HarmonyPostfix]
        public static void Postfix(IntVec3 c, Map ___map)
        {
            if (___map == null || !SeaLevels.IsSeaLevel(___map) || !SeaSurface.IsOpenSea(c, ___map))
            {
                return;
            }
            SeaDrop.FellIntoSea(c, ___map);
        }
    }
}
