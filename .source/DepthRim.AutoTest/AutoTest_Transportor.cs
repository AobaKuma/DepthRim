using DepthRim;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 水下運輸艙（取代空投艙）：水下地圖找得到送貨點、原版空投（任務獎勵、貿易）改成運輸艙、
    /// 依目的地用下沉或上浮的艙、抵達後開艙放出貨物、沒有原版空投艙、不記錯誤。
    /// </summary>
    public static partial class AutoTest
    {
        private static readonly List<Thing> transportCargo = new List<Thing>();

        private static IntVec3 transportSpot;

        private static List<Skyfaller> Transportors(Map map) => map.listerThings.AllThings.OfType<Skyfaller>()
            .Where(s => s.def == DepthRimDefOf.DR_Skyfaller_Transportor_down || s.def == DepthRimDefOf.DR_Skyfaller_Transportor_up).ToList();

        private static void TransportorDefs()
        {
            Section("Transport capsule defs");
            foreach (ThingDef def in new[] { DepthRimDefOf.DR_ActiveTransportor, DepthRimDefOf.DR_Skyfaller_Transportor_down, DepthRimDefOf.DR_Skyfaller_Transportor_up })
            {
                Check(def != null, "def loaded: " + def?.defName);
                if (def == null)
                {
                    continue;
                }
                Check(def.graphic != null && def.graphic != BaseContent.BadGraphic, def.defName + " graphic loads", def.graphicData?.texPath);
                Check(def.uiIcon != null && def.uiIcon != BaseContent.BadTex, def.defName + " icon loads");
            }
            Check(DepthRimDefOf.DR_Skyfaller_Transportor_up?.GetModExtension<TransportorExtension>()?.rising == true, "up capsule is flagged rising");
            Check(DepthRimDefOf.DR_Skyfaller_Transportor_down?.GetModExtension<TransportorExtension>()?.rising == false, "down capsule is not rising");
            Check(DepthRimDefOf.DR_Skyfaller_Transportor_down?.skyfaller.hitRoof == false && DepthRimDefOf.DR_Skyfaller_Transportor_up?.skyfaller.hitRoof == false, "capsules don't punch roofs");
        }

        /// <summary>送去的貨：def → 數量。</summary>
        private static Dictionary<ThingDef, int> TransportSent => new Dictionary<ThingDef, int>
        {
            { ThingDefOf.Steel, 50 }, { ThingDefOf.Silver, 30 }, { ThingDefOf.Gold, 5 }, { ThingDefOf.Plasteel, 7 },
        };

        /// <summary>送貨前地圖上各有多少：貨物可能被搬去和既有的一疊合併，原本的物件就不在了。</summary>
        private static Dictionary<ThingDef, int> transportBefore;

        /// <summary>地上和被人拿著的總數（還在艙裡的不算）。</summary>
        private static int CountOnMap(Map map, ThingDef def)
        {
            return map.listerThings.ThingsOfDef(def).Sum(t => t.stackCount)
                + map.mapPawns.AllPawnsSpawned.Select(p => p.carryTracker?.CarriedThing).Where(t => t?.def == def).Sum(t => t.stackCount);
        }

        private static void TransportorDeliver()
        {
            Section("Underwater drop pods become transport capsules");
            Map map = StartMap_;
            Check(map != null, "start map exists");
            if (map == null)
            {
                return;
            }
            Check(UnderwaterTransportor.Applies(map), "start map counts as underwater", map.Parent?.GetType().Name);
            bool rising = UnderwaterTransportor.Rising(map);
            Info("start map parent " + map.Parent?.GetType().Name + ", expects " + (rising ? "rising" : "sinking") + " capsules");

            int errorsBefore = errors.Count;
            transportSpot = DropCellFinder.TradeDropSpot(map);
            Check(transportSpot.IsValid && transportSpot.InBounds(map) && transportSpot.Standable(map), "trade drop spot is a valid standable cell", transportSpot.ToString());

            transportCargo.Clear();
            transportBefore = TransportSent.Keys.ToDictionary(d => d, d => CountOnMap(map, d));
            Thing steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            steel.stackCount = TransportSent[steel.def];
            Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
            silver.stackCount = TransportSent[silver.def];
            transportCargo.Add(steel);
            transportCargo.Add(silver);
            // 原版任務獎勵的呼叫方式（QuestPart_DropPods，useTradeDropSpot）
            DropPodUtility.DropThingsNear(transportSpot, map, transportCargo.ToList(), 110, canInstaDropDuringInit: false, leaveSlag: false, canRoofPunch: false, forbid: false);

            List<Skyfaller> capsules = Transportors(map);
            ThingDef expected = rising ? DepthRimDefOf.DR_Skyfaller_Transportor_up : DepthRimDefOf.DR_Skyfaller_Transportor_down;
            Check(capsules.Count == 2, "one capsule per cargo group", capsules.Count.ToString());
            Check(capsules.All(c => c.def == expected), "capsules use " + expected?.defName, capsules.Select(c => c.def.defName).ToCommaList());
            Check(!map.listerThings.AllThings.Any(t => t.def == ThingDefOf.DropPodIncoming || t.def == ThingDefOf.ActiveDropPod), "no vanilla drop pods");
            FloatRange angles = expected.GetModExtension<TransportorExtension>().angle;
            Check(capsules.All(c => c.angle >= angles.min && c.angle <= angles.max), "capsules arrive from " + (rising ? "below" : "above"), capsules.Select(c => c.angle.ToString("F0")).ToCommaList());

            // 其他直接生成空投艙的路徑
            Thing gold = ThingMaker.MakeThing(ThingDefOf.Gold);
            gold.stackCount = TransportSent[gold.def];
            transportCargo.Add(gold);
            ActiveTransporterInfo info = new ActiveTransporterInfo();
            info.innerContainer.TryAdd(gold);
            IntVec3 cell = CellFinder.StandableCellNear(transportSpot, map, 10);
            DropPodUtility.MakeDropPodAt(cell, map, info);
            Check(Transportors(map).Count == 3, "MakeDropPodAt also spawns a capsule");

            // 開局地圖是海床（下沉）；上浮的艙直接生成一個，確認也能抵達、開艙
            ThingDef other = rising ? DepthRimDefOf.DR_Skyfaller_Transportor_down : DepthRimDefOf.DR_Skyfaller_Transportor_up;
            Thing plasteel = ThingMaker.MakeThing(ThingDefOf.Plasteel);
            plasteel.stackCount = TransportSent[plasteel.def];
            transportCargo.Add(plasteel);
            ActiveTransporter otherCapsule = (ActiveTransporter)ThingMaker.MakeThing(DepthRimDefOf.DR_ActiveTransportor);
            otherCapsule.Contents = new ActiveTransporterInfo { openDelay = 110 };
            otherCapsule.Contents.innerContainer.TryAdd(plasteel);
            Skyfaller otherFaller = SkyfallerMaker.SpawnSkyfaller(other, otherCapsule, CellFinder.StandableCellNear(transportSpot, map, 10), map);
            FloatRange otherAngles = other.GetModExtension<TransportorExtension>().angle;
            Check(otherFaller.angle >= otherAngles.min && otherFaller.angle <= otherAngles.max, other.defName + " arrives from " + (rising ? "above" : "below"), otherFaller.angle.ToString("F0"));
            Check(errors.Count == errorsBefore, "no errors while delivering", errors.Skip(errorsBefore).ToCommaList());
        }

        private static void TransportorLanded()
        {
            Section("Transport capsules land and open");
            Map map = StartMap_;
            if (map == null)
            {
                return;
            }
            int errorsBefore = errors.Count;
            TickFor(600);
            Check(Transportors(map).Count == 0, "capsules have arrived");
            Check(!map.listerThings.ThingsOfDef(DepthRimDefOf.DR_ActiveTransportor).Any(), "landed capsules opened and are gone");
            foreach (Thing t in transportCargo)
            {
                int gained = CountOnMap(map, t.def) - transportBefore[t.def];
                int sent = TransportSent[t.def];
                Check(gained == sent, t.def.defName + " delivered onto the map", gained + " of " + sent + (t.Spawned ? " at " + t.Position : ", original stack: destroyed " + t.Destroyed + ", holder " + t.ParentHolder?.GetType().Name));
                if (t.Spawned)
                {
                    Check(t.Position.DistanceTo(transportSpot) <= 15f, t.def.defName + " landed near the delivery spot", t.Position.DistanceTo(transportSpot).ToString("F1"));
                    t.Destroy();
                }
            }
            transportCargo.Clear();
            Check(errors.Count == errorsBefore, "no errors while landing", errors.Skip(errorsBefore).ToCommaList());
        }
    }
}
