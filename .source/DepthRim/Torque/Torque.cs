using System.Collections.Generic;
using System.Linq;
using Fortified;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace DepthRim
{
    public enum TorquePropulsion
    {
        None,
        Surface,
        Underwater,
    }

    /// <summary>扭矩不夠分時誰先拿；同一級裡推進器軸承先，其餘依建造先後。</summary>
    public enum TorquePriority
    {
        Low,
        Normal,
        High,
    }

    public class CompProperties_Torque : CompProperties
    {
        /// <summary>扭矩（TD）：正值 = 引擎供應，負值 = 消耗。</summary>
        public float torque = 1f;

        /// <summary>推進器軸承的種類；None = 引擎或發電機。</summary>
        public TorquePropulsion propulsion = TorquePropulsion.None;

        /// <summary>電動馬達：用電產生扭矩，只在需要時出力，而且不供應發電機。</summary>
        public bool electric;

        /// <summary>運轉時的噪音（<see cref="ShipNoise"/>）；電動馬達依負載按比例計。</summary>
        public float noise;

        public CompProperties_Torque()
        {
            compClass = typeof(CompTorque);
        }
    }

    /// <summary>
    /// 船舶扭矩（TD，torque-day）：以龍骨網路（<see cref="PileNetwork"/>）為一套傳動系統，同一艘船上的引擎供應、軸承與發電機分用，
    /// 不走電線也不能存。分配由 <see cref="MapComponent_Torque"/> 結算。
    /// </summary>
    public class CompTorque : ThingComp
    {
        private CompRefuelable refuelable;

        private CompFlickable flickable;

        private CompBreakdownable breakdownable;

        private CompFloodPump pump;

        private CompPowerTrader power;

        private bool generator;

        /// <summary>電動馬達目前的負載（0..1）。</summary>
        public float load;

        /// <summary>玩家設定的分配順序（只對消耗者有意義）。</summary>
        public TorquePriority priority = TorquePriority.Normal;

        /// <summary>分到的比例（消耗者）。推進器只會是 0 或 1。</summary>
        public float share;

        public float netSupply;

        public float netDemand;

        public bool onShip;

        public CompProperties_Torque Props => (CompProperties_Torque)props;

        public bool IsSource => Props.torque > 0f;

        public float Demand => Mathf.Max(0f, -Props.torque);

        public CompRefuelable Refuelable => refuelable;

        /// <summary>現在用得到扭矩：動力水泵只有艙室裡有水可抽時才佔用。</summary>
        public bool WantsTorque => CanRun && (pump == null || pump.HasWork);

        /// <summary>自身能不能運轉（開關、故障、燃料），不管在不在船上。</summary>
        public bool CanRun => parent.Spawned && (flickable == null || flickable.SwitchIsOn)
            && (breakdownable == null || !breakdownable.BrokenDown) && (refuelable == null || refuelable.HasFuel)
            && (!Props.electric || (power != null && power.PowerOn));

        /// <summary>發電機只能用引擎的扭矩：電動馬達帶發電機只會白白耗電。</summary>
        public bool IsGenerator => generator;

        /// <summary>目前發出的噪音。</summary>
        public float Noise => !IsSource || !CanRun ? 0f : Props.electric ? Props.noise * load : Props.noise;

        /// <summary>依負載設定馬達的耗電；沒有負載時只吃待機電力。</summary>
        public void SetLoad(float value)
        {
            load = Mathf.Clamp01(value);
            if (power != null)
            {
                power.PowerOutput = -Mathf.Lerp(power.Props.idlePowerDraw, power.Props.PowerConsumption, load);
            }
        }

        public override void CompTick()
        {
            base.CompTick();
            if (Props.electric && parent.IsHashIntervalTick(MapComponent_Torque.Interval))
            {
                parent.Map?.GetComponent<MapComponent_Torque>()?.Refresh();
            }
        }

        public float Share
        {
            get
            {
                parent.Map?.GetComponent<MapComponent_Torque>()?.EnsureFresh();
                return share;
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            refuelable = parent.GetComp<CompRefuelable>();
            flickable = parent.GetComp<CompFlickable>();
            breakdownable = parent.GetComp<CompBreakdownable>();
            pump = parent.GetComp<CompFloodPump>();
            power = parent.GetComp<CompPowerTrader>();
            generator = parent.GetComp<CompPowerPlantTorque>() != null;
            parent.Map.GetComponent<MapComponent_Torque>()?.Register(this);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            map.GetComponent<MapComponent_Torque>()?.Deregister(this);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref priority, "torquePriority", TorquePriority.Normal);
        }

        public void SetPriority(TorquePriority value)
        {
            priority = value;
            if (parent.Spawned)
            {
                parent.Map.GetComponent<MapComponent_Torque>()?.Refresh();
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra())
            {
                yield return g;
            }
            if (!IsSource && parent.Spawned && parent.Faction == Faction.OfPlayer)
            {
                yield return new Command_TorquePriority(this);
            }
        }

        public override string CompInspectStringExtra()
        {
            if (!parent.Spawned)
            {
                return null;
            }
            float got = Share;
            if (!onShip)
            {
                return "DepthRim.Torque.NotOnShip".Translate().Colorize(ColorLibrary.RedReadable);
            }
            string own = Props.electric
                ? "DepthRim.Torque.MotorOutput".Translate(((CanRun ? load : 0f) * Props.torque).ToString("0.##"), Props.torque.ToString("0.##"))
                : IsSource
                ? "DepthRim.Torque.Supplies".Translate((CanRun ? Props.torque : 0f).ToString("0.##"))
                : CanRun && !WantsTorque ? "DepthRim.Torque.Standby".Translate(Demand.ToString("0.##"))
                : "DepthRim.Torque.Uses".Translate((Demand * got).ToString("0.##"), Demand.ToString("0.##"));
            string text = own + "\n" + "DepthRim.Torque.Network".Translate(netSupply.ToString("0.##"), netDemand.ToString("0.##"));
            if (IsSource && Props.noise > 0f)
            {
                text += "\n" + "DepthRim.Noise.Engine".Translate(Noise.ToString("0.#"));
            }
            if (Props.propulsion != TorquePropulsion.None && got <= 0f)
            {
                text += "\n" + "DepthRim.Torque.NotEnough".Translate().Colorize(ColorLibrary.RedReadable);
            }
            return text;
        }
    }

    /// <summary>
    /// 每艘船各自結算扭矩：依玩家設定的優先順序由高到低，同一級裡推進器軸承先（一具一具給滿），
    /// 其餘設備再依建造先後（可以只給一部分）。引擎的扭矩先用，不夠的才由電動馬達補；發電機只能用引擎的扭矩。
    /// 沒在航行的軸承不佔扭矩，只標記「開船時夠不夠」，出航前檢查與推進器狀態讀它。
    /// </summary>
    public class MapComponent_Torque : MapComponent
    {
        public const int Interval = 30;

        private readonly List<CompTorque> comps = new List<CompTorque>();

        private int lastTick = -1;

        private bool refreshing;

        public MapComponent_Torque(Map map) : base(map)
        {
        }

        public List<CompTorque> Comps => comps;

        public void Register(CompTorque comp)
        {
            if (!comps.Contains(comp))
            {
                comps.Add(comp);
            }
            lastTick = -1;
        }

        public void Deregister(CompTorque comp)
        {
            comps.Remove(comp);
            lastTick = -1;
        }

        public void EnsureFresh()
        {
            int now = Find.TickManager.TicksGame;
            if (!refreshing && (lastTick < 0 || now - lastTick >= Interval || now < lastTick))
            {
                Refresh();
            }
        }

        public void Refresh()
        {
            refreshing = true;
            try
            {
                lastTick = Find.TickManager.TicksGame;
                MapComponent_PileNetwork piles = MapComponent_PileNetwork.For(map);
                Dictionary<PileNetwork, List<CompTorque>> ships = new Dictionary<PileNetwork, List<CompTorque>>();
                foreach (CompTorque comp in comps)
                {
                    comp.share = 0f;
                    comp.netSupply = 0f;
                    comp.netDemand = 0f;
                    PileNetwork net = piles?.NetworkContaining(comp.parent);
                    comp.onShip = net != null;
                    if (net == null)
                    {
                        continue;
                    }
                    if (!ships.TryGetValue(net, out List<CompTorque> list))
                    {
                        ships[net] = list = new List<CompTorque>();
                    }
                    list.Add(comp);
                }
                foreach (List<CompTorque> ship in ships.Values)
                {
                    Allocate(ship, c => CompThrusterDraw.IsUnderWay(c.parent));
                }
            }
            finally
            {
                refreshing = false;
            }
        }

        /// <summary>分配一艘船的扭矩。<paramref name="underWay"/>：這具軸承現在是否在出力。</summary>
        public static void Allocate(List<CompTorque> ship, System.Func<CompTorque, bool> underWay)
        {
            float engines = ship.Where(c => c.IsSource && !c.Props.electric && c.CanRun).Sum(c => c.Props.torque);
            float motors = ship.Where(c => c.Props.electric && c.CanRun).Sum(c => c.Props.torque);
            float supply = engines + motors;
            float motorsLeft = motors;
            float demand = 0f;
            // 馬達應該要出力卻沒電時的缺口：沒電的馬達照樣要求全額電力，電網撐得住才會重新啟動，不會一開一關
            float unmet = 0f;
            // 停著的軸承不佔扭矩，只試算「開船時夠不夠」；水面與水下的不會同時用，各算各的
            float idleSurface = 0f, idleUnderwater = 0f;
            float Take(float want, bool allowMotors)
            {
                float fromEngines = Mathf.Min(engines, want);
                engines -= fromEngines;
                float fromMotors = allowMotors ? Mathf.Min(motorsLeft, want - fromEngines) : 0f;
                motorsLeft -= fromMotors;
                return fromEngines + fromMotors;
            }
            foreach (CompTorque c in ship.Where(c => !c.IsSource)
                .OrderByDescending(c => c.priority)
                .ThenBy(c => c.Props.propulsion == TorquePropulsion.None ? 1 : 0)
                .ThenBy(c => c.parent.thingIDNumber))
            {
                c.share = 0f;
                if (!c.WantsTorque || c.Demand <= 0f)
                {
                    continue;
                }
                if (c.Props.propulsion == TorquePropulsion.None)
                {
                    demand += c.Demand;
                    float give = Take(c.Demand, !c.IsGenerator);
                    unmet += c.IsGenerator ? 0f : c.Demand - give;
                    c.share = give / c.Demand;
                    continue;
                }
                bool surface = c.Props.propulsion == TorquePropulsion.Surface;
                bool active = underWay(c);
                demand += active ? c.Demand : 0f;
                if (engines + motorsLeft - (surface ? idleSurface : idleUnderwater) + 0.001f < c.Demand)
                {
                    unmet += active ? c.Demand : 0f;
                    continue;
                }
                c.share = 1f;
                if (active)
                {
                    Take(c.Demand, true);
                }
                else if (surface)
                {
                    idleSurface += c.Demand;
                }
                else
                {
                    idleUnderwater += c.Demand;
                }
            }
            foreach (CompTorque c in ship.Where(c => c.Props.electric))
            {
                c.SetLoad(c.CanRun ? (motors - motorsLeft) / motors : unmet > 0.001f ? 1f : 0f);
            }
            foreach (CompTorque c in ship)
            {
                c.netSupply = supply;
                c.netDemand = demand;
            }
        }
    }

    /// <summary>選優先順序的指令：開選單，一次套用到所有選取的扭矩設備。</summary>
    [StaticConstructorOnStartup]
    public class Command_TorquePriority : Command
    {
        private static readonly Texture2D Icon = ContentFinder<Texture2D>.Get("UI/Commands/DR_TorquePriority");

        public Command_TorquePriority(CompTorque comp)
        {
            List<CompTorque> targets = Targets().ToList();
            bool mixed = targets.Any(c => c.priority != comp.priority);
            defaultLabel = "DepthRim.Torque.Priority".Translate(mixed ? "DepthRim.Torque.Priority.Mixed".Translate().ToString() : LabelOf(comp.priority));
            defaultDesc = "DepthRim.Torque.PriorityDesc".Translate();
            icon = Icon;
        }

        public static string LabelOf(TorquePriority priority) => ("DepthRim.Torque.Priority." + priority).Translate();

        private static IEnumerable<CompTorque> Targets() => Find.Selector.SelectedObjects.OfType<ThingWithComps>()
            .Where(t => t.Spawned && t.Faction == Faction.OfPlayer).Select(t => t.GetComp<CompTorque>()).Where(c => c != null && !c.IsSource);

        public override void ProcessInput(Event ev)
        {
            base.ProcessInput(ev);
            List<CompTorque> targets = Targets().ToList();
            Find.WindowStack.Add(new FloatMenu(new[] { TorquePriority.High, TorquePriority.Normal, TorquePriority.Low }
                .Select(p => new FloatMenuOption(LabelOf(p), () => targets.Where(c => c.parent.Spawned).ToList().ForEach(c => c.SetPriority(p)))).ToList()));
        }

        public override bool GroupsWith(Gizmo other) => other is Command_TorquePriority;

        public override bool InheritInteractionsFrom(Gizmo other) => false;
    }

    public static class TorqueUtility
    {
        /// <summary>沒有扭矩需求，或分到足夠的扭矩。</summary>
        public static bool Ready(Thing thing)
        {
            CompTorque comp = thing.TryGetComp<CompTorque>();
            return comp == null || comp.IsSource || comp.Share > 0f;
        }

        /// <summary>
        /// 這艘船用 <paramref name="kind"/> 軸承航行時的動力來源：不用燃料的引擎、燒燃料的引擎，不夠的由電動馬達吃電池補上。
        /// </summary>
        public static DriveEstimate DriveFor(Map map, ICollection<IntVec3> footprint, TorquePropulsion kind)
        {
            DriveEstimate drive = new DriveEstimate { fuelHours = float.PositiveInfinity, sustainable = true };
            if (map == null || footprint == null)
            {
                return drive;
            }
            float need = 0f, free = 0f, fuelled = 0f, fuel = 0f, rate = 0f, motors = 0f, motorWatts = 0f;
            foreach (Building b in map.listerBuildings.allBuildingsColonist)
            {
                CompTorque c = b.GetComp<CompTorque>();
                if (c == null || !footprint.Contains(b.Position) || !c.CanRun)
                {
                    continue;
                }
                if (!c.IsSource)
                {
                    need += c.Props.propulsion == kind && c.Share > 0f ? c.Demand : 0f;
                }
                else if (c.Props.electric)
                {
                    motors += c.Props.torque;
                    motorWatts += b.GetComp<CompPowerTrader>()?.Props.PowerConsumption ?? 0f;
                }
                else if (c.Refuelable == null)
                {
                    free += c.Props.torque;
                }
                else
                {
                    fuelled += c.Props.torque;
                    fuel += c.Refuelable.Fuel;
                    rate += c.Refuelable.Props.fuelConsumptionRate;
                }
            }
            float perTorque = motors > 0f ? motorWatts / motors : 0f;
            float afterFuel = Mathf.Max(0f, need - free);
            drive.motorWatts = Mathf.Max(0f, afterFuel - fuelled) * perTorque;
            drive.motorWattsAfterFuel = afterFuel * perTorque;
            drive.fuelHours = afterFuel <= 0f || rate <= 0f ? float.PositiveInfinity : fuel / rate * 24f;
            drive.sustainable = afterFuel <= motors + 0.001f;
            return drive;
        }
    }

    /// <summary>航程估算用的動力狀況：先燒引擎燃料，燒完後（馬達撐得住的話）改用電池。</summary>
    public struct DriveEstimate
    {
        /// <summary>引擎燃料能用幾小時（不需要燃料時無限）。</summary>
        public float fuelHours;

        /// <summary>有燃料時馬達的耗電（W）。</summary>
        public float motorWatts;

        /// <summary>燃料燒完後馬達的耗電（W）。</summary>
        public float motorWattsAfterFuel;

        /// <summary>燃料燒完後光靠馬達（與不用燃料的引擎）還能繼續走。</summary>
        public bool sustainable;

        /// <summary>儲電與燃料能走幾小時；<paramref name="otherWatts"/> 是電動推進器本身的耗電。</summary>
        public float Hours(float storedWd, float otherWatts)
        {
            float first = Lasts(storedWd, otherWatts + motorWatts);
            if (first <= fuelHours)
            {
                return first;
            }
            return sustainable
                ? fuelHours + Lasts(storedWd - EnergyWd(fuelHours, otherWatts), otherWatts + motorWattsAfterFuel)
                : fuelHours;
        }

        /// <summary>航行 <paramref name="hours"/> 小時要用多少電（Wd）。</summary>
        public float EnergyWd(float hours, float otherWatts)
        {
            float withFuel = Mathf.Min(hours, fuelHours);
            return VoyageMath.EnergyWd(otherWatts + motorWatts, withFuel) + VoyageMath.EnergyWd(otherWatts + motorWattsAfterFuel, hours - withFuel);
        }

        /// <summary>最多走幾格；連固定時間都撐不過回傳 -1，沒有限制回傳 <see cref="int.MaxValue"/>。</summary>
        public int RangeTiles(float storedWd, float otherWatts, float fixedHours, float hoursPerTile)
        {
            float hours = Hours(storedWd, otherWatts);
            if (float.IsInfinity(hours) || hoursPerTile <= 0f)
            {
                return int.MaxValue;
            }
            hours -= fixedHours;
            return hours < 0f ? -1 : (int)System.Math.Min(int.MaxValue, System.Math.Floor((double)hours / hoursPerTile));
        }

        private static float Lasts(float storedWd, float watts) => watts <= 0f ? float.PositiveInfinity : storedWd * 24f / watts;
    }

    /// <summary>船用發電機：輸出 = 額定功率 × 分到的扭矩比例。</summary>
    public class CompPowerPlantTorque : CompPowerPlant
    {
        private CompTorque torque;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            torque = parent.GetComp<CompTorque>();
            base.PostSpawnSetup(respawningAfterLoad);
        }

        protected override float DesiredPowerOutput => base.DesiredPowerOutput * (torque?.Share ?? 0f);
    }

    /// <summary>引擎廢熱：只在引擎真的運轉時放熱。</summary>
    public class CompHeatPusherTorque : CompHeatPusher
    {
        public override bool ShouldPushHeatNow => base.ShouldPushHeatNow && (parent.GetComp<CompTorque>()?.CanRun ?? true);
    }

    /// <summary>
    /// 只能蓋在船體平台上。平台上鋪了地板也算（看底下的地形）。引擎靠外部水體冷卻，而船體平台只能鋪在水上，所以陸地上蓋不了。
    /// </summary>
    public class PlaceWorker_OnHullPlatform : PlaceWorker
    {
        public static bool IsHull(IntVec3 c, Map map)
        {
            TerrainDef hull = DefDatabase<TerrainDef>.GetNamed("DepthRim_HullPlatform");
            return c.InBounds(map) && (map.terrainGrid.TerrainAt(c) == hull || map.terrainGrid.UnderTerrainAt(c) == hull);
        }

        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            foreach (IntVec3 c in GenAdj.OccupiedRect(loc, rot, checkingDef.Size))
            {
                if (!IsHull(c, map))
                {
                    return "DepthRim.Torque.MustBeOnHull".Translate();
                }
            }
            return true;
        }
    }

    /// <summary>水下推進器軸承沿用 FFF 的轉移引擎，但動力是扭矩：扭矩不夠就算沒有動力。</summary>
    [HarmonyPatch(typeof(CompTransferEngine), nameof(CompTransferEngine.SelfStatus))]
    public static class Patch_TransferEngine_Torque
    {
        public static void Postfix(CompTransferEngine __instance, ref TransferEngineStatus __result)
        {
            if (__result == TransferEngineStatus.Operational && !TorqueUtility.Ready(__instance.parent))
            {
                __result = TransferEngineStatus.NoPower;
            }
        }
    }
}
