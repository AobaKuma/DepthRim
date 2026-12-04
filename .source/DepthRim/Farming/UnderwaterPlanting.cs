using HarmonyLib;
using RimWorld;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 水生植物標記：掛在植物 ThingDef 上。水下地圖（<see cref="FloodingUtility.IsWaterMap"/>）的地面只長水生植物，
    /// 水生植物也只長在水下地圖的地面；種植盆、水耕槽等 <see cref="Building_PlantGrower"/> 不受影響（潛艇艙內照常水耕）。
    /// 可播種的水生作物另外要有 <c>sowTags</c>（例如 <c>DepthRim_Seabed</c>），種植區的作物清單才看得到它。
    /// </summary>
    public class AquaticPlantExtension : DefModExtension
    {
    }

    public static class UnderwaterPlanting
    {
        public static bool IsAquatic(ThingDef plantDef) => plantDef != null && plantDef.HasModExtension<AquaticPlantExtension>();

        /// <summary>這格的地面（不在種植建築裡）在這張地圖上能不能長這種植物。</summary>
        public static bool GroundSuits(ThingDef plantDef, Map map) => IsAquatic(plantDef) == FloodingUtility.IsWaterMap(map);
    }

    /// <summary>種植區的作物清單：水下地圖只列水生作物（原版只認 <c>Ground</c> 標籤，水生作物不帶它，陸上種植區本來就看不到）。</summary>
    [HarmonyPatch(typeof(PlantUtility), nameof(PlantUtility.CanSowOnGrower))]
    public static class Patch_PlantUtility_CanSowOnGrower
    {
        public static void Postfix(ThingDef plantDef, object obj, ref bool __result)
        {
            if (obj is Zone zone && FloodingUtility.IsWaterMap(zone.Map))
            {
                __result = UnderwaterPlanting.IsAquatic(plantDef) && plantDef.plant.Sowable;
            }
        }
    }

    /// <summary>
    /// 實際能不能種（播種工作、野生植物生成、手動指定都走這裡）：地面上陸生/水生植物放錯地圖一律拒絕。
    /// 也擋住舊存檔裡已經設成馬鈴薯的水下種植區。
    /// </summary>
    [HarmonyPatch(typeof(PlantUtility), nameof(PlantUtility.CanEverPlantAt),
        new[] { typeof(ThingDef), typeof(IntVec3), typeof(Map), typeof(Thing), typeof(bool), typeof(bool), typeof(bool) },
        new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal })]
    public static class Patch_PlantUtility_CanEverPlantAt
    {
        public static void Postfix(ThingDef plantDef, IntVec3 c, Map map, bool writeNoReason, ref AcceptanceReport __result)
        {
            if (!__result.Accepted || plantDef?.plant == null || UnderwaterPlanting.GroundSuits(plantDef, map)
                || c.GetFirstThing<Building_PlantGrower>(map) != null)
            {
                return;
            }
            __result = writeNoReason
                ? false
                :new AcceptanceReport((UnderwaterPlanting.IsAquatic(plantDef) ? "DepthRim.Planting.NeedsSeabed" : "DepthRim.Planting.NotUnderwater").Translate());
        }
    }

    /// <summary>水下新劃的種植區預設種水生作物，而不是原版的馬鈴薯。</summary>
    [HarmonyPatch(typeof(Zone_Growing), nameof(Zone_Growing.PlantDefToGrow), MethodType.Getter)]
    public static class Patch_Zone_Growing_PlantDefToGrow
    {
        public static void Prefix(Zone_Growing __instance, ref ThingDef ___plantDefToGrow)
        {
            if (___plantDefToGrow == null && FloodingUtility.IsWaterMap(__instance.Map))
            {
                ___plantDefToGrow = DepthRimDefOf.DepthRim_Plant_SeaGrapes;
            }
        }
    }
}
