using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace DepthRim
{
    public class CompProperties_OilRig : CompProperties
    {
        /// <summary>鑽到重油層總共要多少鋼鐵（組裝鑽管）。</summary>
        public float steelToDrill = 300f;

        /// <summary>供電與鋼鐵都充足時，鑽到重油層要幾天。</summary>
        public float daysToDrill = 4f;

        public ThingDef product;

        public float productPerDay = 60f;

        public int batch = 15;

        /// <summary>控制站效率 100% 時增加的產量比例。</summary>
        public float stationBonus = 0.25f;

        public float stationRadius = 12f;

        /// <summary>上層塔架，和底座分開畫。</summary>
        public GraphicData towerGraphic;

        public CompProperties_OilRig()
        {
            compClass = typeof(CompOilRig);
        }
    }

    /// <summary>
    /// 重油鑽井：先消耗鋼鐵組裝鑽管、在海床上往下打（<see cref="CompRefuelable"/> 裝鋼鐵，由這裡扣），打通之後不再需要鋼鐵，持續泵出重油。
    /// 附近有鑽井控制站時產量增加，控制站的效率由油路管道提高。
    /// </summary>
    public class CompOilRig : ThingComp
    {
        private CompPowerTrader power;

        private CompRefuelable steel;

        private float drilled;

        private float pumped;

        public CompProperties_OilRig Props => (CompProperties_OilRig)props;

        public float DrillProgress => drilled;

        public bool ReachedOil => drilled >= 1f;

        public bool Working => parent.Spawned && (power == null || power.PowerOn) && !parent.IsBrokenDown() && (ReachedOil || steel == null || steel.HasFuel);

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            power = parent.GetComp<CompPowerTrader>();
            steel = parent.GetComp<CompRefuelable>();
        }

        public Thing Station()
        {
            Thing best = null;
            float bestEfficiency = 0f;
            foreach (Thing t in parent.Map.listerThings.ThingsOfDef(DrillingDefOf.DepthRim_DrillStation))
            {
                if (t.Faction != parent.Faction || !t.Position.InHorDistOf(parent.Position, Props.stationRadius) || !(t.TryGetComp<CompPowerTrader>()?.PowerOn ?? true) || t.IsBrokenDown())
                {
                    continue;
                }
                float e = t.GetStatValue(DrillingDefOf.DepthRim_DrillControlEfficiency);
                if (e > bestEfficiency)
                {
                    best = t;
                    bestEfficiency = e;
                }
            }
            return best;
        }

        public float OutputPerDay
        {
            get
            {
                float efficiency = Station()?.GetStatValue(DrillingDefOf.DepthRim_DrillControlEfficiency) ?? 0f;
                return Props.productPerDay * (1f + Props.stationBonus * efficiency);
            }
        }

        public override void CompTickRare()
        {
            base.CompTickRare();
            if (Working)
            {
                Advance((float)GenTicks.TickRareInterval / GenDate.TicksPerDay);
            }
        }

        /// <summary>運轉 <paramref name="days"/> 天的進度（測試也用）。</summary>
        public void Advance(float days)
        {
            if (!ReachedOil)
            {
                float step = Mathf.Min(days / Props.daysToDrill, 1f - drilled);
                if (steel != null)
                {
                    step = Mathf.Min(step, steel.Fuel / Props.steelToDrill);
                    steel.ConsumeFuel(step * Props.steelToDrill);
                }
                drilled += step;
                if (drilled >= 0.9999f)
                {
                    drilled = 1f;
                    if (steel != null)
                    {
                        steel.allowAutoRefuel = false;
                    }
                    Messages.Message("DepthRim.OilRig.Reached".Translate(parent.LabelCap), parent, MessageTypeDefOf.PositiveEvent);
                }
                return;
            }
            pumped += OutputPerDay * days;
            while (pumped >= Props.batch)
            {
                Thing oil = ThingMaker.MakeThing(Props.product);
                oil.stackCount = Props.batch;
                if (!GenPlace.TryPlaceThing(oil, parent.InteractionCell, parent.Map, ThingPlaceMode.Near))
                {
                    oil.Destroy();
                    pumped = Props.batch;
                    break;
                }
                pumped -= Props.batch;
            }
        }

        public override void PostDraw()
        {
            base.PostDraw();
            if (Props.towerGraphic != null)
            {
                Vector3 pos = parent.DrawPos;
                pos.y = AltitudeLayer.BuildingOnTop.AltitudeFor();
                Props.towerGraphic.Graphic.Draw(pos, Rot4.North, parent);
            }
        }

        public override string CompInspectStringExtra()
        {
            if (!ReachedOil)
            {
                return "DepthRim.OilRig.Drilling".Translate(drilled.ToStringPercent(), Mathf.CeilToInt((1f - drilled) * Props.steelToDrill));
            }
            return "DepthRim.OilRig.Pumping".Translate(OutputPerDay.ToString("0"), Props.product.label);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (DebugSettings.ShowDevGizmos && !ReachedOil)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: Finish drilling",
                    action = () => drilled = 1f,
                };
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref drilled, "drilled", 0f);
            Scribe_Values.Look(ref pumped, "pumped", 0f);
        }
    }

    /// <summary>重油鑽井與控制設備只能蓋在水下地圖的天然海床上（不能在深淵或船體平台上）。</summary>
    public class PlaceWorker_OnSeabed : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (!FloodingUtility.IsWaterMap(map))
            {
                return "DepthRim.OilRig.MustBeSeabed".Translate();
            }
            foreach (IntVec3 c in GenAdj.OccupiedRect(loc, rot, checkingDef.Size))
            {
                List<TerrainAffordanceDef> affordances = c.InBounds(map) ? map.terrainGrid.TerrainAt(c).affordances : null;
                if (affordances == null || !affordances.Contains(TerrainAffordanceDefOf.Heavy) || !affordances.Contains(DrillingDefOf.DepthRim_HullBase))
                {
                    return "DepthRim.OilRig.MustBeSeabed".Translate();
                }
            }
            return true;
        }
    }

    [DefOf]
    public static class DrillingDefOf
    {
        public static ThingDef DepthRim_DrillStation;

        public static ThingDef DepthRim_DrillPipe;

        public static ThingDef DepthRim_Wellhead;

        public static ThingDef DepthRim_BlackBox;

        public static StatDef DepthRim_DrillControlEfficiency;

        public static TerrainAffordanceDef DepthRim_HullBase;

        public static JobDef DepthRim_RestartDrill;

        public static JobDef DepthRim_RepairWithComponent;

        static DrillingDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(DrillingDefOf));
        }
    }
}
