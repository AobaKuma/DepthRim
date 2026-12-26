using RimWorld;
using UnityEngine;
using Verse;

namespace DepthRim
{
    public class CompProperties_MethaneIce : CompProperties
    {
        /// <summary>高於這個溫度就會分解。</summary>
        public float meltAbove = 0f;

        /// <summary>高出 10°C 時整堆融化要幾天；溫差越大越快。</summary>
        public float daysToMeltAt10C = 1f;

        /// <summary>每單位可燃冰融成多少化合燃料。</summary>
        public float fuelPerIce = 1f;

        public CompProperties_MethaneIce()
        {
            compClass = typeof(CompMethaneIce);
        }
    }

    /// <summary>
    /// 可燃冰：在變溫層以下的海水裡靠水壓保持固態，離開高壓環境後在零度以上會慢慢融化，整堆變成化合燃料。
    /// </summary>
    public class CompMethaneIce : ThingComp
    {
        private float melted;

        public CompProperties_MethaneIce Props => (CompProperties_MethaneIce)props;

        public float Melted => melted;

        /// <summary>泡在變溫層以下的水裡：水壓讓它保持固態。</summary>
        public bool UnderPressure
        {
            get
            {
                Map map = parent.MapHeld;
                return map != null && FloodingUtility.IsWaterMap(map) && FloodingUtility.DepthTierOf(map) >= DepthTier.Thermocline
                    && parent.PositionHeld.InBounds(map) && parent.PositionHeld.WaterLevelAt(map) >= 0.5f;
            }
        }

        public float MeltPerDay => UnderPressure ? 0f : Mathf.Max(0f, (parent.AmbientTemperature - Props.meltAbove) / 10f / Props.daysToMeltAt10C);

        public override void CompTickRare()
        {
            base.CompTickRare();
            melted += MeltPerDay * GenTicks.TickRareInterval / GenDate.TicksPerDay;
            if (melted >= 1f)
            {
                Melt();
            }
        }

        /// <summary>整堆變成化合燃料，放回原處（地上或容器裡）。</summary>
        public void Melt()
        {
            Thing fuel = ThingMaker.MakeThing(ThingDefOf.Chemfuel);
            fuel.stackCount = Mathf.Max(1, Mathf.RoundToInt(parent.stackCount * Props.fuelPerIce));
            // 在地上時 holdingOwner 是地圖自己的清單，不能直接加進去
            ThingOwner owner = parent.Spawned ? null : parent.holdingOwner;
            Map map = parent.MapHeld;
            IntVec3 at = parent.PositionHeld;
            bool forbidden = parent.Spawned && parent.IsForbidden(Faction.OfPlayer);
            parent.Destroy();
            if (owner != null && owner.TryAdd(fuel))
            {
                return;
            }
            if (map != null && GenPlace.TryPlaceThing(fuel, at, map, ThingPlaceMode.Near, out Thing placed) && forbidden)
            {
                placed.SetForbidden(true, false);
            }
        }

        public override void PreAbsorbStack(Thing otherStack, int count)
        {
            float other = (otherStack as ThingWithComps)?.GetComp<CompMethaneIce>()?.melted ?? 0f;
            melted = Mathf.Lerp(melted, other, (float)count / (parent.stackCount + count));
        }

        public override void PostSplitOff(Thing piece)
        {
            CompMethaneIce comp = (piece as ThingWithComps)?.GetComp<CompMethaneIce>();
            if (comp != null)
            {
                comp.melted = melted;
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref melted, "melted", 0f);
        }

        public override string CompInspectStringExtra()
        {
            if (UnderPressure)
            {
                return "DepthRim.MethaneIce.Stable".Translate();
            }
            float rate = MeltPerDay;
            return rate <= 0f ? "DepthRim.MethaneIce.Frozen".Translate()
                : "DepthRim.MethaneIce.Melting".Translate(Mathf.CeilToInt((1f - melted) / rate * GenDate.TicksPerDay).ToStringTicksToPeriod());
        }
    }

    /// <summary>可燃冰礦脈：海床上一團團的冰體，越深越多。排在熱液泉之後、迷霧之前。</summary>
    public class GenStep_MethaneIce : GenStep
    {
        public ThingDef thingDef;

        public IntRange thermoclineVeins = new IntRange(0, 1);

        public IntRange deepVeins = new IntRange(2, 4);

        public IntRange veinSize = new IntRange(8, 20);

        public override int SeedPart => 652093417;

        public override void Generate(Map map, GenStepParams parms)
        {
            DepthTier? tier = map.Biome?.GetModExtension<WaterMapExtension>()?.depthTier;
            if (thingDef == null || tier == null || tier == DepthTier.Shallow)
            {
                return;
            }
            int veins = (tier == DepthTier.Thermocline ? thermoclineVeins : deepVeins).RandomInRange;
            for (int i = 0; i < veins; i++)
            {
                if (CellFinderLoose.TryFindRandomNotEdgeCellWith(12, c => GenStep_OceanVents.CanPlace(CellRect.CenteredOn(c, 2), map), map, out IntVec3 at))
                {
                    foreach (IntVec3 c in GridShapeMaker.IrregularLump(at, map, veinSize.RandomInRange, c => Free(c, map)))
                    {
                        if (Free(c, map))
                        {
                            GenSpawn.Spawn(thingDef, c, map);
                        }
                    }
                }
            }
        }

        private static bool Free(IntVec3 c, Map map) => GenStep_OceanVents.CanPlace(CellRect.SingleCell(c), map) && c.GetFirstBuilding(map) == null;
    }
}
