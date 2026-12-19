using Fortified;
using RimWorld;
using Verse;

namespace DepthRim
{
    public class CompProperties_DiveMask : CompProperties
    {
        public CompProperties_DiveMask()
        {
            compClass = typeof(CompDiveMask);
        }
    }

    /// <summary>
    /// 全罩面鏡的配戴狀態：在水中拉下泳鏡，離開水面推到額頭。只影響外觀（<see cref="PawnRenderNodeWorker_DiveMask"/>）。
    /// 狀態存在這裡而不是每次繪製現算：Pawn 的繪製有快取，改變時要主動讓圖形失效。
    /// </summary>
    public class CompDiveMask : ThingComp
    {
        private const int Interval = 15;

        private bool lowered;

        /// <summary>泳鏡是否拉下（穿著者在水中）。</summary>
        public bool Lowered
        {
            get => lowered;
            set
            {
                if (lowered == value)
                {
                    return;
                }
                lowered = value;
                (parent as Apparel)?.Wearer?.Drawer?.renderer?.SetAllGraphicsDirty();
            }
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent.IsHashIntervalTick(Interval))
            {
                Lowered = InWater((parent as Apparel)?.Wearer);
            }
        }

        /// <summary>沒入水中（淹水的艙室、開放水域），或在地面地圖的水裡游泳。涉水（沒沒頂）不算。</summary>
        public static bool InWater(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned)
            {
                return false;
            }
            return FloodingPawnEffects.IsSubmerged(pawn, pawn.Position.WaterLevelAt(pawn.Map))
                || (pawn.Swimming && pawn.Position.GetTerrain(pawn.Map).IsWater);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref lowered, "diveMaskLowered", false);
        }
    }

    public class PawnRenderNodeProperties_DiveMask : PawnRenderNodeProperties_MaskedApparel
    {
        /// <summary>true = 在水中才畫；false = 不在水中才畫。</summary>
        public bool inWater;

        public PawnRenderNodeProperties_DiveMask()
        {
            nodeClass = typeof(PawnRenderNode_DiveMask);
            workerClass = typeof(PawnRenderNodeWorker_DiveMask);
        }
    }

    /// <summary>FFF 的可染色衣物節點，改用頭部網格。</summary>
    public class PawnRenderNode_DiveMask : PawnRenderNode_MaskedApparel
    {
        public PawnRenderNode_DiveMask(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree)
        {
        }

        public override GraphicMeshSet MeshSetFor(Pawn pawn)
        {
            return HumanlikeMeshPoolUtility.GetHumanlikeHeadSetForPawn(pawn);
        }
    }

    /// <summary>顯示條件同原版頭部衣物，再加上 <see cref="CompDiveMask.Lowered"/>。</summary>
    public class PawnRenderNodeWorker_DiveMask : PawnRenderNodeWorker_Apparel_Head
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            bool lowered = node.apparel?.GetComp<CompDiveMask>()?.Lowered ?? false;
            return ((PawnRenderNodeProperties_DiveMask)node.Props).inWater == lowered && base.CanDrawNow(node, parms);
        }
    }
}
