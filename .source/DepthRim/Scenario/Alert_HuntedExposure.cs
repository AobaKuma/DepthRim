using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 警報（設計稿 §3.7）：列出每個在軌道視線下的地點（地圖或旅隊）、已暴露的天數，以及鎖定等級是否已經達到上限。
    /// 擲出的上限不公開，只顯示已暴露多久。點一下跳到那個地點。不在「深淵逃亡」劇本裡時不出現。
    /// </summary>
    public class Alert_HuntedExposure : Alert
    {
        private List<ScenPart_OrbitalHunters.ExposedSite> sites = new List<ScenPart_OrbitalHunters.ExposedSite>();

        private readonly List<GlobalTargetInfo> targets = new List<GlobalTargetInfo>();

        public Alert_HuntedExposure()
        {
            defaultLabel = "DepthRim.Alert.HuntedExposure".Translate();
            defaultPriority = AlertPriority.Medium;
        }

        private List<ScenPart_OrbitalHunters.ExposedSite> Sites
        {
            get
            {
                ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
                sites = part != null && !part.HuntEnded ? part.ExposedSites() : new List<ScenPart_OrbitalHunters.ExposedSite>();
                return sites;
            }
        }

        public override AlertPriority Priority => sites.Any(s => s.maxed || s.locked) ? AlertPriority.High : AlertPriority.Medium;

        public override string GetLabel()
        {
            if (sites.Any(s => s.gunFireTick >= 0))
            {
                int left = sites.Where(s => s.gunFireTick >= 0).Min(s => s.gunFireTick) - Find.TickManager.TicksGame;
                return "DepthRim.Alert.HuntedGunCharging".Translate(System.Math.Max(0, left).ToStringTicksToPeriod());
            }
            if (sites.Any(s => s.locked))
            {
                return "DepthRim.Alert.HuntedLocked".Translate();
            }
            return sites.Any(s => s.maxed) ? "DepthRim.Alert.HuntedExposureMaxed".Translate().ToString() : defaultLabel;
        }

        public override TaggedString GetExplanation()
        {
            StringBuilder list = new StringBuilder();
            foreach (ScenPart_OrbitalHunters.ExposedSite site in sites)
            {
                string state = site.gunFireTick >= 0 ? "DepthRim.Alert.HuntedExposure.GunCharging".Translate(System.Math.Max(0, site.gunFireTick - Find.TickManager.TicksGame).ToStringTicksToPeriod()).ToString()
                    : site.locked ? "DepthRim.Alert.HuntedExposure.Locked".Translate().ToString()
                    : site.maxed ? "DepthRim.Alert.HuntedExposure.Maxed".Translate().ToString()
                    : site.warned ? "DepthRim.Alert.HuntedExposure.Warned".Translate().ToString() : "";
                list.AppendLine("  - " + "DepthRim.Alert.HuntedExposure.Line".Translate(ExposureUtility.LocationLabel(site.location),
                    site.exposedTicks.ToStringTicksToDays("0.#"), ("DepthRim.Exposure." + site.kind).Translate()) + state);
            }
            return "DepthRim.Alert.HuntedExposure.Desc".Translate(list.ToString().TrimEndNewlines());
        }

        public override AlertReport GetReport()
        {
            targets.Clear();
            foreach (ScenPart_OrbitalHunters.ExposedSite site in Sites)
            {
                if (site.location is Caravan caravan)
                {
                    targets.Add(caravan);
                    continue;
                }
                foreach (Pawn pawn in site.pawns)
                {
                    targets.Add(pawn.SpawnedOrAnyParentSpawned ? new GlobalTargetInfo(pawn.SpawnedParentOrMe) : ExposureUtility.LocationTarget(site.location));
                }
            }
            return targets.Count > 0 ? AlertReport.CulpritsAre(targets) : AlertReport.Inactive;
        }
    }

    /// <summary>殖民者的檢視面板多一行鎖定等級狀態（§3.7）。</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    public static class Patch_PawnLockLevelInspect
    {
        public static void Postfix(Pawn __instance, ref string __result)
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part == null || part.HuntEnded)
            {
                return;
            }
            string line = part.LockLevelInspectLine(__instance);
            if (!line.NullOrEmpty())
            {
                __result = __result.NullOrEmpty() ? line : __result + "\n" + line;
            }
        }
    }

    /// <summary>旅隊的檢視面板顯示已暴露多久，以及隊上是否有人鎖定等級達到上限（§3.6）。</summary>
    [HarmonyPatch(typeof(Caravan), nameof(Caravan.GetInspectString))]
    public static class Patch_CaravanLockLevelInspect
    {
        public static void Postfix(Caravan __instance, ref string __result)
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part == null || part.HuntEnded)
            {
                return;
            }
            ScenPart_OrbitalHunters.ExposedSite site = part.ExposedSites().FirstOrDefault(s => s.location == __instance);
            if (site == null)
            {
                return;
            }
            string line = site.maxed ? "DepthRim.HuntedCrew.CaravanMaxed".Translate().ToString()
                : "DepthRim.HuntedCrew.CaravanExposed".Translate(site.exposedTicks.ToStringTicksToDays("0.#")).ToString();
            if (site.locked)
            {
                line += "\n" + "DepthRim.HuntedCrew.CaravanLocked".Translate();
            }
            if (site.gunFireTick >= 0)
            {
                line += "\n" + "DepthRim.HuntedCrew.CaravanGunCharging".Translate((site.gunFireTick - Find.TickManager.TicksGame).ToStringTicksToPeriod());
            }
            __result = __result.NullOrEmpty() ? line : __result + "\n" + line;
        }
    }
}
