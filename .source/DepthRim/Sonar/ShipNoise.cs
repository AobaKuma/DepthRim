using System.Collections.Generic;
using Fortified;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 船的噪音：運轉中的引擎加上航行中的螺旋槳。敵方的魚雷艇與海盜潛艇靠它找到玩家的潛艇（<see cref="Hears"/>），
    /// 太吵時和開著主動聲納一樣會引來跳幫襲擊（<see cref="BoardingUtility.RaidableOceanMap"/>）。
    /// 固定的據點位置早就暴露了，不看噪音。
    /// </summary>
    public static class ShipNoise
    {
        /// <summary>完全安靜的潛艇，敵方在幾格內仍找得到。</summary>
        public const float QuietRange = 3f;

        /// <summary>螺旋槳轉動的噪音（不論幾具）。</summary>
        public const float PropellerNoise = 1f;

        /// <summary>到這個噪音就會引來跳幫襲擊：一具運轉中的柴油機。</summary>
        public const float LoudThreshold = 3f;

        public static float Of(Map map)
        {
            if (map == null)
            {
                return 0f;
            }
            float noise = Moving(map.Parent) ? PropellerNoise : 0f;
            List<CompTorque> comps = map.GetComponent<MapComponent_Torque>()?.Comps;
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++)
                {
                    noise += comps[i].parent.Faction == Faction.OfPlayer ? comps[i].Noise : 0f;
                }
            }
            return noise;
        }

        private static bool Moving(MapParent parent)
            => (parent is WorldObject_Submarine sub && sub.InFlight && !sub.Stalled)
                || (parent is WorldObject_SurfaceShip ship && ship.underWay && !ship.stalled);

        public static bool Loud(Map map) => Of(map) >= LoudThreshold;

        /// <summary>沒有溫躍層阻隔時，敵方在幾格海路內找得到（開著主動聲納時無限）。</summary>
        public static float HeardWithin(float noise, bool activeSonar) => activeSonar ? float.PositiveInfinity : QuietRange + noise;

        /// <summary>純判斷：隔著溫躍層時和聲納一樣打折。</summary>
        public static bool Audible(float distance, float noise, bool activeSonar, DepthTier listener, DepthTier ship)
            => distance <= HeardWithin(noise, activeSonar) * SonarMath.LayerFactor(listener, ship);

        /// <summary>這艘敵艇找不找得到這個目標。潛艇以外的目標一律找得到。</summary>
        public static bool Hears(WorldObject enemy, MapParent target)
        {
            if (!(target is WorldObject_Submarine sub) || !sub.HasMap)
            {
                return true;
            }
            DepthTier listener = enemy is WorldObject_EnemyTorpedoBoat boat ? boat.depth
                : enemy is WorldObject_PirateSubmarine pirate ? pirate.depth : sub.CurrentDepthTier;
            return Audible(OceanRouting.Distance(enemy.Tile, sub.Tile), Of(sub.Map), SonarUtility.HasActiveSonar(sub.Map, Faction.OfPlayer), listener, sub.CurrentDepthTier);
        }

        /// <summary>給介面用的「敵方幾格內找得到」。</summary>
        public static string RangeLabel(Map map)
        {
            float within = HeardWithin(Of(map), SonarUtility.HasActiveSonar(map, Faction.OfPlayer));
            return float.IsInfinity(within)
                ? "DepthRim.Noise.Exposed".Translate().ToString()
                : "DepthRim.VesselTab.RangeTiles".Translate(Mathf.FloorToInt(within)).ToString();
        }
    }

    /// <summary>海洋層的敵艇只對聽得到的潛艇發射魚雷。</summary>
    [HarmonyPatch(typeof(WorldObjectComp_MissileBase), "FindTargetsInRange")]
    public static class Patch_MissileBase_Noise
    {
        public static void Postfix(WorldObjectComp_MissileBase __instance, List<MapParent> __result)
        {
            if (__instance.parent is WorldObject_EnemyTorpedoBoat || __instance.parent is WorldObject_PirateSubmarine)
            {
                __result?.RemoveAll(t => !ShipNoise.Hears(__instance.parent, t));
            }
        }
    }
}
