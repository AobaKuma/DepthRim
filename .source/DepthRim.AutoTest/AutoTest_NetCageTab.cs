using DepthRim;
using RimWorld;
using System;
using System.Linq;
using UnityEngine;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>箱網分頁與精簡後的檢視面板：正常、出問題、空箱三種狀態。附截圖（Screenshots\DepthRim_NetCageTab_*.png）。</summary>
    public static partial class AutoTest
    {
        private static CompNetCage tabCage;

        private static string[] CageLines() => tabCage.CompInspectStringExtra().Split('\n').Select(l => l.Trim()).ToArray();

        private static void ShowCage(string shot)
        {
            Map map = tabCage.parent.Map;
            LookAt(map, tabCage.parent.Position, 14f);
            Find.Selector.ClearSelection();
            Find.Selector.Select(tabCage.parent, playSound: false);
            InspectPaneUtility.OpenTab(typeof(ITab_NetCage));
            Info(shot + ": " + string.Join(" | ", CageLines()));
            foreach (CageReading r in CageReading.All(tabCage))
            {
                Info("  " + r.label + " = " + r.value + (r.advice != null ? " -> " + r.advice : "") + "   (" + r.tip?.Replace("\n", "; ") + ")");
            }
            waitFrames = 60;
        }

        private static void NetCageTabHealthy()
        {
            Section("Net cage tab");
            Map map = EnsureWreckMap();
            IntVec3 spot = map.AllCells.First(c => c.DistanceToEdge(map) > 20 && CellRect.CenteredOn(c, 5).Cells.All(x => SeaEmergence.IsClearSea(x, map)));
            Thing thing = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("DepthRim_NetCage_Shallow"));
            thing.SetFaction(Faction.OfPlayer);
            tabCage = GenSpawn.Spawn(thing, spot, map).TryGetComp<CompNetCage>();
            Check(tabCage.parent.def.inspectorTabsResolved?.Any(t => t is ITab_NetCage) == true, "The net cage has its tab");
            // 選水溫最適合的品種，讓「正常」真的正常
            AquacultureSpeciesDef species = DefDatabase<AquacultureSpeciesDef>.AllDefs.OrderBy(s => s.TemperatureDistance(tabCage.CurrentWaterTemp())).First();
            tabCage.Stock(species, species.stockCount);
            tabCage.AddFeed(86f);
            CompNetCage.debugOxygen = 0.79f;
            tabCage.Advance(CompNetCage.TickInterval);
            string[] lines = CageLines();
            int problems = CageReading.Problems(tabCage).Count();
            Check(lines.Length == 1 + Math.Min(2, problems), "The inspect pane shows one line plus problems", string.Join(" | ", lines));
            Check(CageReading.All(tabCage).Count() == 6 && !CageReading.All(tabCage).Any(r => (r.label + r.value + r.advice + r.tip).Contains("DepthRim.")), "All six readings are translated");
            ShowCage("healthy");
        }

        private static void NetCageTabShotHealthy()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_NetCageTab_healthy");
            waitFrames = 20;
        }

        private static void NetCageTabTrouble()
        {
            tabCage.AddFeed(-9999f);
            tabCage.SetDisease(0.35f);
            tabCage.parent.HitPoints = Mathf.RoundToInt(tabCage.parent.MaxHitPoints * 0.4f);
            CompNetCage.debugOxygen = 0.42f;
            tabCage.Advance(CompNetCage.TickInterval);
            Check(CageLines().Length == 3, "The inspect pane never lists more than two problems", string.Join(" | ", CageLines()));
            Check(CageReading.Problems(tabCage).First().level == CageLevel.Bad, "The worst problem comes first");
            ShowCage("trouble");
        }

        private static void NetCageTabShotTrouble()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_NetCageTab_trouble");
            waitFrames = 20;
        }

        private static void NetCageTabEmpty()
        {
            CompNetCage.debugOxygen = null;
            tabCage.ClearFish();
            tabCage.parent.HitPoints = tabCage.parent.MaxHitPoints;
            tabCage.Advance(CompNetCage.TickInterval);
            Check(CageReading.All(tabCage).Count() == 3, "An empty cage shows only water, oxygen and net");
            Check(tabCage.CompGetGizmosExtra().OfType<Command>().All(g => g.icon != null && g.icon != BaseContent.BadTex), "Every button of an empty cage has an icon");
            ShowCage("empty");
        }

        private static void NetCageTabShotEmpty()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_NetCageTab_empty");
            waitFrames = 20;
        }

        private static void GrowAndHarvest(AquacultureSpeciesDef species)
        {
            tabCage.Stock(species, species.stockCount);
            GrowFully(species);
            tabCage.Harvest(tabCage.parent.Position);
        }

        private static void GrowFully(AquacultureSpeciesDef species)
        {
            typeof(CompNetCage).GetField("avgWeight", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(tabCage, species.harvestWeight);
        }

        /// <summary>「無法重新放養」的訊息數。遊戲用玩家設定的語言跑，所以用翻譯鍵組出原因之前的文字來比對，不寫死英文。</summary>
        private static int RestockMessages(string label)
        {
            const string Mark = "@@";
            string start = "DepthRim.NetCage.RestockBlocked".Translate(tabCage.parent.LabelCapNoCount, label, Mark).ToString().Split(new[] { Mark }, StringSplitOptions.None)[0];
            return Find.Archive.ArchivablesListForReading.OfType<Message>().Count(m => m.text.StartsWith(start, StringComparison.OrdinalIgnoreCase));
        }

        private static void NetCageRestock()
        {
            Section("Net cage auto restock");
            float temp = tabCage.CurrentWaterTemp();
            AquacultureSpeciesDef good = DefDatabase<AquacultureSpeciesDef>.AllDefs.First(s => tabCage.CannotStockReason(s) == null);
            Check(tabCage.AutoRestock, "Auto restock is on by default");
            foreach (string name in new[] { "DR_CageStock", "DR_CageAutoRestock", "DR_CageHarvest", "DR_CageEmergencyHarvest", "DR_Investigate" })
            {
                Check(ContentFinder<Texture2D>.Get("UI/Commands/" + name, false) != null, name + " is loaded");
            }
            // 收成開關沿用到下一批，緊急收成不沿用
            Command_Toggle Toggle(string key) { return tabCage.CompGetGizmosExtra().OfType<Command_Toggle>().First(g => g.defaultLabel == key.Translate()); }
            tabCage.Stock(good, good.stockCount);
            Toggle("DepthRim.NetCage.Harvest").toggleAction();
            Toggle("DepthRim.NetCage.EmergencyHarvest").toggleAction();
            GrowAndHarvest(good);
            tabCage.Stock(good, good.stockCount);
            Check(tabCage.HarvestOrdered && !tabCage.EmergencyHarvestOrdered && !tabCage.WantsHarvest, "The harvest switch carries over; young fish are left alone");
            GrowFully(good);
            Check(tabCage.WantsHarvest, "The next batch is harvested without a new order");
            Toggle("DepthRim.NetCage.Harvest").toggleAction();
            Check(!tabCage.WantsHarvest, "Turning it off stops that");

            GrowAndHarvest(good);
            Check(tabCage.PendingSpecies == good && tabCage.PendingCount == good.stockCount && RestockMessages(good.label) == 0, "A harvest orders the same species again");
            tabCage.CancelStock();
            tabCage.Advance(CompNetCage.TickInterval);
            Check(tabCage.PendingSpecies == null, "Cancelling the order ends the cycle");

            tabCage.Stock(good, good.stockCount);
            tabCage.Harvest(tabCage.parent.Position);
            Check(tabCage.PendingSpecies == null && tabCage.WaitingToRestock == null, "Harvesting immature fish does not restock");

            tabCage.SetAutoRestock(false);
            GrowAndHarvest(good);
            Check(tabCage.PendingSpecies == null && tabCage.WaitingToRestock == null, "Nothing is restocked when it is off");
            tabCage.SetAutoRestock(true);

            // 每次開局的水溫不同：直接改品種的適溫，讓「不適合」與「恢復」都確定發生
            AquacultureSpeciesDef bad = good;
            FloatRange range = bad.variant.temperature;
            FloatRange tooCold = new FloatRange(temp + 10f, temp + 20f);
            bad.variant.temperature = tooCold;
            string reason = tabCage.CannotStockReason(bad);
            GrowAndHarvest(bad);
            tabCage.Advance(CompNetCage.TickInterval);
            tabCage.Advance(CompNetCage.TickInterval);
            Check(reason != null && tabCage.PendingSpecies == null && tabCage.WaitingToRestock == bad, "Unsuitable water: it waits", bad.label + ": " + reason);
            Check(RestockMessages(bad.label) == 1, "and shows exactly one message", RestockMessages(bad.label).ToString());

            bad.variant.temperature = range;
            tabCage.Advance(CompNetCage.TickInterval);
            Check(tabCage.PendingSpecies == bad, "Once conditions allow, it is ordered");
            bad.variant.temperature = tooCold;
            tabCage.Advance(CompNetCage.TickInterval);
            Check(tabCage.PendingSpecies == null && tabCage.WaitingToRestock == bad, "The order is withdrawn if conditions turn bad again");
            Check(RestockMessages(bad.label) == 1, "without repeating the message the same day");
            Check(tabCage.CompGetGizmosExtra().OfType<Command>().All(g => g.icon != null && g.icon != BaseContent.BadTex), "Every button has an icon");
            ShowCage("restock");
            bad.variant.temperature = range;
            waitFrames = 10;
        }

        private static void NetCageRestockShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_NetCageTab_restock");
            waitFrames = 20;
        }

        private static void NetCageTabCleanup()
        {
            Find.Selector.ClearSelection();
            tabCage.parent.Destroy();
            tabCage = null;
        }
    }
}
