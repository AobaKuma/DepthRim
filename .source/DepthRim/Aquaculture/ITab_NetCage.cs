using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using static DepthRim.ITab_Vessel;

namespace DepthRim
{
    // ── 設計約束（Refactoring UI）──
    // 原本所有數字都擠在檢視面板的六行字裡，每個數字一樣重，網況還重複出現（名稱、血條、內文）。
    // 內容排序：
    //   主要（一個）：養的是什麼、離收成多久（進度條）。
    //   次要：六項狀況，先寫判讀（良好／偏低…）再寫數字；有問題才上色，並在下一行寫後果與對策。
    //   第三：精確數字與成因（鄰近箱網、曝氣機、每日耗餌），放在滑鼠提示。
    // 檢視面板只留主要的一行，加上最嚴重的兩個問題。
    // 間距、文字三色、狀態色與列的畫法沿用 ITab_Vessel。
    /// <summary>箱網的檢視分頁。</summary>
    public class ITab_NetCage : ITab
    {
        private const float Width = 440f;
        private const float Pad = 12f;
        private const float Gap = 8f;
        private const float SectionGap = 16f;
        private const float LabelWidth = 100f;
        private const float BarWidth = 130f;
        private const float CloseButtonSpace = 24f;

        private static readonly Color BarBack = new Color(1f, 1f, 1f, 0.1f);
        private static readonly Color BarNeutral = new Color(0.55f, 0.62f, 0.68f);

        private float lastHeight = 320f;

        private CompNetCage Cage => SelThing?.TryGetComp<CompNetCage>();

        public override bool IsVisible => Cage != null;

        public ITab_NetCage()
        {
            size = new Vector2(Width, lastHeight);
            labelKey = "DepthRim.NetCageTab.Tab";
        }

        protected override void UpdateSize()
        {
            base.UpdateSize();
            size = new Vector2(Width, lastHeight + Pad * 2f);
        }

        protected override void FillTab()
        {
            CompNetCage cage = Cage;
            if (cage == null || !cage.parent.Spawned)
            {
                return;
            }
            cage.EnsureConditions();
            Listing_Standard listing = new Listing_Standard { verticalSpacing = 2f };
            listing.Begin(new Rect(Pad, Pad, size.x - Pad * 2f, 9999f));
            if (!MapComponent_Aquaculture.Enabled)
            {
                Colored(listing, "DepthRim.NetCage.Disabled".Translate(), Warning);
                listing.Gap(Gap);
            }
            if (cage.HasFish)
            {
                DrawFish(listing, cage);
            }
            else
            {
                DrawEmpty(listing, cage);
            }
            listing.Gap(SectionGap);
            SectionLabel(listing, "DepthRim.NetCageTab.Conditions".Translate());
            foreach (CageReading reading in CageReading.All(cage))
            {
                DrawReading(listing, reading);
            }
            lastHeight = listing.CurHeight;
            listing.End();
        }

        // ── 主要：魚與收成 ──

        private static void DrawFish(Listing_Standard listing, CompNetCage cage)
        {
            Title(listing, cage.Species.LabelCap);
            Colored(listing, "DepthRim.NetCageTab.FishSummary".Translate(cage.Count, cage.AvgWeight.ToString("0.00")), Muted);
            listing.Gap(Gap);
            Rect bar = listing.GetRect(12f);
            // 收成門檻（上市體重的 90%）就是滿格
            DrawBar(bar, cage.WeightRatio / NetCageMath.HarvestReady, cage.Ready ? Success : BarNeutral);
            TooltipHandler.TipRegion(bar, "DepthRim.NetCageTab.GrowthTip".Translate(cage.AvgWeight.ToString("0.00"),
                (cage.Species.harvestWeight * NetCageMath.HarvestReady).ToString("0.00"), cage.Species.harvestWeight.ToString("0.00")));
            listing.Gap(4f);
            Colored(listing, cage.HarvestStatus.CapitalizeFirst(), cage.Ready ? Success : cage.DaysToHarvest() < 0f ? Error : Color.white);
            if (cage.OverripeDays > 0f)
            {
                Colored(listing, "DepthRim.NetCageTab.Overripe".Translate(NetCageMath.OverripeFactor(cage.OverripeDays).ToStringPercent()), Warning);
            }
            if (cage.WantsHarvest)
            {
                Colored(listing, "DepthRim.NetCageTab.HarvestOrdered".Translate(), Muted);
            }
        }

        private static void DrawEmpty(Listing_Standard listing, CompNetCage cage)
        {
            Title(listing, "DepthRim.NetCage.Empty".Translate());
            if (cage.PendingSpecies != null)
            {
                Colored(listing, "DepthRim.NetCage.PendingStock".Translate(cage.PendingSpecies.LabelCap, cage.PendingCount), Color.white);
                return;
            }
            if (cage.WaitingToRestock != null)
            {
                Colored(listing, "DepthRim.NetCage.RestockWaiting".Translate(cage.WaitingToRestock.LabelCap), Color.white);
                string reason = cage.CannotStockReason(cage.WaitingToRestock);
                if (reason != null)
                {
                    Colored(listing, reason.CapitalizeFirst(), Warning);
                }
                return;
            }
            List<string> species = DefDatabase<AquacultureSpeciesDef>.AllDefsListForReading
                .Where(s => cage.CannotStockReason(s) == null).Select(s => s.label).ToList();
            Colored(listing, species.Count > 0
                ? "DepthRim.NetCage.PreviewSpecies".Translate(species.ToCommaList()).ToString()
                : "DepthRim.NetCage.NoSpecies".Translate(cage.WaterTemp.ToString("0.0")).ToString(), Muted);
        }

        private static void Title(Listing_Standard listing, string text)
        {
            Text.Font = GameFont.Medium;
            Rect rect = listing.GetRect(Text.LineHeight);
            rect.width -= CloseButtonSpace;
            Widgets.Label(rect, text.Truncate(rect.width));
            Text.Font = GameFont.Small;
        }

        // ── 次要：狀況 ──

        /// <summary>標籤｜長條｜判讀與數字；有問題時下一行寫後果與對策。</summary>
        private static void DrawReading(Listing_Standard listing, CageReading reading)
        {
            Color color = reading.level == CageLevel.Bad ? Error : reading.level == CageLevel.Warning ? Warning : Color.white;
            float valueX = LabelWidth + BarWidth + Gap * 2f;
            float valueWidth = listing.ColumnWidth - valueX;
            Rect row = listing.GetRect(Mathf.Max(Text.LineHeight, Text.CalcHeight(reading.value, valueWidth)));
            GUI.color = Muted;
            Widgets.Label(new Rect(row.x, row.y, LabelWidth, row.height), reading.label);
            GUI.color = Color.white;
            if (reading.fill.HasValue)
            {
                Rect bar = new Rect(row.x + LabelWidth + Gap, row.y + (Text.LineHeight - 8f) / 2f, BarWidth, 8f);
                DrawBar(bar, reading.fill.Value, reading.level == CageLevel.Good ? BarNeutral : color);
            }
            GUI.color = color;
            Widgets.Label(new Rect(row.x + valueX, row.y, valueWidth, row.height), reading.value);
            GUI.color = Color.white;
            Widgets.DrawHighlightIfMouseover(row);
            if (reading.tip != null)
            {
                TooltipHandler.TipRegion(row, reading.tip);
            }
            if (reading.advice != null)
            {
                Colored(listing, reading.advice, Muted, Indent);
            }
            listing.Gap(4f);
        }

        private static void DrawBar(Rect rect, float fill, Color color)
        {
            Widgets.DrawBoxSolid(rect, BarBack);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fill), rect.height), color);
        }
    }

    public enum CageLevel
    {
        Good,
        Warning,
        Bad
    }

    /// <summary>箱網的一項狀況：數字換成判讀。分頁與檢視面板共用，門檻沿用 <see cref="NetCageMath"/> 與警報。</summary>
    public class CageReading
    {
        public string label;

        /// <summary>判讀（「偏低」），檢視面板用。</summary>
        public string verdict;

        /// <summary>判讀＋數字，分頁用。</summary>
        public string value;

        /// <summary>長條比例；沒有長條就是 null。</summary>
        public float? fill;

        public CageLevel level;

        /// <summary>有問題時的後果與對策。</summary>
        public string advice;

        public string tip;

        /// <summary>要不要在檢視面板列為問題（養到最後密度本來就高，不列）。</summary>
        public bool inspectorProblem = true;

        /// <summary>飼料剩不到幾天算偏低。</summary>
        public const float LowFeedDays = 2f;

        /// <summary>病害警報的門檻（<see cref="Alert_CageDisease"/>）。</summary>
        public const float SevereDisease = 0.2f;

        private static string Key(string key) => ("DepthRim.NetCageTab." + key).Translate();

        private static CageReading Make(string key, CageLevel level, string verdict, string number, float? fill)
        {
            string word = Key(verdict);
            return new CageReading
            {
                label = Key(key),
                verdict = word,
                value = number == null ? word : word + " · " + number,
                level = level,
                fill = fill,
                advice = level == CageLevel.Good ? null : Key(key + "Advice")
            };
        }

        public static IEnumerable<CageReading> All(CompNetCage cage)
        {
            if (cage.HasFish)
            {
                yield return Feed(cage);
            }
            yield return Oxygen(cage);
            yield return Water(cage);
            yield return Net(cage);
            if (cage.HasFish)
            {
                yield return Space(cage);
                yield return Disease(cage);
            }
        }

        /// <summary>檢視面板要列的問題，嚴重的在前。</summary>
        public static IEnumerable<CageReading> Problems(CompNetCage cage)
        {
            return All(cage).Where(r => r.level != CageLevel.Good && r.inspectorProblem).OrderByDescending(r => r.level);
        }

        private static CageReading Feed(CompNetCage cage)
        {
            float daily = NetCageMath.DailyFeed(cage.Biomass, cage.Species.feedRate, cage.FeedRateSetting);
            float fill = cage.FeedStore / cage.Props.feedCapacity;
            CageReading r;
            if (cage.FeedStore <= 0f)
            {
                r = Make("Feed", CageLevel.Bad, "FeedOut", null, fill);
            }
            else if (daily <= 0f)
            {
                r = Make("Feed", CageLevel.Warning, "FeedPaused", null, fill);
                r.advice = Key("FeedPausedAdvice");
            }
            else
            {
                float days = cage.FeedStore / daily;
                bool low = days < LowFeedDays;
                r = Make("Feed", low ? CageLevel.Warning : CageLevel.Good, low ? "Low" : "Enough",
                    "DepthRim.NetCageTab.Days".Translate(days.ToString(days < 10f ? "0.#" : "0")), fill);
            }
            r.tip = "DepthRim.NetCageTab.FeedTip".Translate(cage.FeedStore.ToString("0"), cage.Props.feedCapacity.ToString("0"), daily.ToString("0.0"), cage.FeedRateSetting.ToStringPercent());
            return r;
        }

        private static CageReading Oxygen(CompNetCage cage)
        {
            float o = cage.Oxygen;
            CageLevel level = o < NetCageMath.OxygenLow ? CageLevel.Bad : o < NetCageMath.OxygenWarning ? CageLevel.Warning : CageLevel.Good;
            CageReading r = Make("Oxygen", level, level == CageLevel.Bad ? "Critical" : level == CageLevel.Warning ? "Low" : "Good", o.ToStringPercent(), o);
            CageEnvironment env = cage.Environment;
            r.tip = "DepthRim.NetCageTab.OxygenTip".Translate(env.neighbors, env.aerators, NetCageMath.MaxAerators);
            if (env.bloom)
            {
                r.tip += "\n" + Key("OxygenBloom");
            }
            return r;
        }

        private static CageReading Water(CompNetCage cage)
        {
            string temp = cage.WaterTemp.ToString("0.0") + " °C";
            string depth = "DepthRim.NetCageTab.WaterTip".Translate(cage.Props.netDepth.ToString("0"));
            if (!cage.HasFish)
            {
                return new CageReading { label = Key("Water"), verdict = temp, value = temp, tip = depth };
            }
            FloatRange range = cage.Species.Temperature;
            float distance = cage.Species.TemperatureDistance(cage.WaterTemp);
            // 離適溫 6 °C 以上：停止成長並開始死亡（TempFactor、DailyMortality）
            CageLevel level = distance >= 6f ? CageLevel.Bad : distance > 0f ? CageLevel.Warning : CageLevel.Good;
            CageReading r = Make("Water", level, level == CageLevel.Good ? "Suitable" : cage.WaterTemp > range.max ? "TooWarm" : "TooCold", temp, null);
            r.tip = "DepthRim.NetCageTab.WaterRangeTip".Translate(cage.Species.LabelCap, range.min.ToString("0"), range.max.ToString("0")) + "\n" + depth;
            return r;
        }

        private static CageReading Net(CompNetCage cage)
        {
            float i = cage.Integrity;
            CageLevel level = i < NetCageMath.DangerIntegrity ? CageLevel.Bad : i < NetCageMath.BreachIntegrity ? CageLevel.Warning : CageLevel.Good;
            CageReading r = Make("Net", level, level == CageLevel.Bad ? "NetFailing" : level == CageLevel.Warning ? "NetDamaged" : "Good", i.ToStringPercent(), i);
            if (cage.ReplaceNetOrdered)
            {
                r.advice = "DepthRim.NetCage.ReplaceOrdered".Translate(cage.ClothStored, CompNetCage.ReplaceCloth);
            }
            r.tip = "DepthRim.NetCageTab.NetTip".Translate(cage.parent.HitPoints, cage.parent.MaxHitPoints);
            return r;
        }

        private static CageReading Space(CompNetCage cage)
        {
            float d = cage.Density;
            // 0.8 起成長變慢（DensityFactor），0.9 起死亡增加（DailyMortality）
            CageLevel level = d > 0.9f ? CageLevel.Warning : CageLevel.Good;
            CageReading r = Make("Space", level, d > 0.9f ? "Overcrowded" : d > 0.8f ? "Crowded" : "Roomy", null, d);
            r.tip = "DepthRim.NetCageTab.SpaceTip".Translate(cage.Biomass.ToString("0"), cage.Props.capacityKg.ToString("0"));
            r.inspectorProblem = false;
            return r;
        }

        private static CageReading Disease(CompNetCage cage)
        {
            float s = cage.DiseaseSeverity;
            CageLevel level = s > SevereDisease ? CageLevel.Bad : s > 0f ? CageLevel.Warning : CageLevel.Good;
            CageReading r = Make("Disease", level, s > 0f ? "Sick" : "Healthy", s > 0f ? s.ToStringPercent() : null, s > 0f ? s : (float?)null);
            List<Building_NetCage> near = new List<Building_NetCage>();
            cage.MapComp?.CentersWithin(cage.Cage, DiseaseSpread.NeighborRadius, near);
            r.tip = "DepthRim.NetCageTab.DiseaseTip".Translate(near.Count, DiseaseSpread.NeighborRadius.ToString("0"));
            return r;
        }
    }
}
