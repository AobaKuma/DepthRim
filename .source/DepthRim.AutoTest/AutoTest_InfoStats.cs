using DepthRim;
using Fortified;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>資訊卡條目（FFF 的 <see cref="FFF_InfoDef"/>）：每一條都翻譯到、佔位符都帶入數值，Def 改了數值就跟著變。</summary>
    public static partial class AutoTest
    {
        private static List<StatDrawEntry> InfoStatsOf(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamed(defName);
            // 內文比對 DepthRim 自己的條目：FFF 也會自動附加它自己的條目
            StatRequest req = StatRequest.For(def, GenStuff.DefaultStuffFor(def));
            HashSet<string> ours = InfoDisplayUtility.CollectEntries(def, req).Select(c => c.entry.def).Where(d => d.defName.StartsWith("DepthRim_Info_")).Select(d => d.LabelCap.ToString()).ToHashSet();
            return def.SpecialDisplayStats(req).Where(e => e.category == FFF_DefOf.FFF_Mechanics && ours.Contains(e.LabelCap)).ToList();
        }

        private static void InfoStats()
        {
            Section("infostats");
            var expected = new Dictionary<string, int>
            {
                { "DepthRim_NetCage_Shallow", 1 }, { "DepthRim_NetCage_Midwater", 1 }, { "DepthRim_NetCage_Deep", 1 },
                { "DepthRim_PlayerBoardingCraft", 1 }, { "DepthRim_HullCrane", 1 }, { "DepthRim_DivingBell", 1 },
                { "DepthRim_ShuttleBoat", 3 }, { "DepthRim_IceBreakerFrame", 1 }, { "DepthRim_Pressurizer", 2 },
                { "DR_RopeAnchor", 1 }, { "DepthRim_Gangway", 1 }, { "DepthRim_ActiveSonar", 1 }, { "DepthRim_BallastTank", 1 },
            };
            foreach (KeyValuePair<string, int> pair in expected)
            {
                List<StatDrawEntry> stats = InfoStatsOf(pair.Key);
                List<string> lines = stats.Select(e => e.LabelCap + ": " + e.GetExplanationText(StatRequest.ForEmpty())).ToList();
                Check(stats.Count == pair.Value && lines.All(l => !l.Contains("{")), pair.Key + " info card rows are filled in", string.Join(" | ", lines));
            }

            CompProperties_ShuttleBoatShuttle boat = DefDatabase<ThingDef>.GetNamed("DepthRim_ShuttleBoat").GetCompProperties<CompProperties_ShuttleBoatShuttle>();
            int people = boat.maxPeople;
            boat.maxPeople = 37;
            Check(InfoStatsOf("DepthRim_ShuttleBoat").Any(e => e.GetExplanationText(StatRequest.ForEmpty()).Contains("37")), "The info card follows the def value");
            boat.maxPeople = people;
        }
    }
}
