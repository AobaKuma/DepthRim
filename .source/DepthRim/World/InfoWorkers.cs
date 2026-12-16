using Fortified;
using Verse;

namespace DepthRim
{
    /// <summary>資訊卡條目（FFF 的 <see cref="FFF_InfoDef"/>）：把實際數值帶入內文的 {0}、{1}，文字不寫死數字。</summary>
    public abstract class InfoWorker_Args : InfoWorker
    {
        protected abstract NamedArgument[] Args(InfoContext ctx);

        public override string GetDescription(FFF_InfoDef def, InfoContext ctx) => def.description.Formatted(Args(ctx)).Resolve();
    }

    public class InfoWorker_CageDepth : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { ctx.SourceAs<CompProperties_NetCage>().minWaterDepth.ToString("0.##") };
    }

    public class InfoWorker_BoardingRange : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { Building_BoardingCraft.RangeTiles, BoardingCraftFuel.PerTile.ToString("0.##") };
    }

    public class InfoWorker_CraneRange : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { Building_HullCrane.BellRange.ToString("0.##") };
    }

    public class InfoWorker_BellCapacity : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { Building_DivingBell.MaxPeople };
    }

    public class InfoWorker_BoatPassengers : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { ctx.SourceAs<CompProperties_ShuttleBoatShuttle>().maxPeople };
    }

    public class InfoWorker_BoatFuel : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { ShuttleBoatMath.FuelPerTile.ToString("0.##") };
    }

    public class InfoWorker_ChamberSize : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { ctx.SourceAs<CompProperties_Pressurizer>().maxRoomCells };
    }

    public class InfoWorker_RopeLines : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { RopeTetherMath.Reach, RopeTetherMath.MaxTethers };
    }

    public class InfoWorker_GangwayReach : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { ctx.owner.GetModExtension<RetractableBridgeExtension>().maxReach };
    }

    public class InfoWorker_SonarLayer : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { SonarMath.AcrossLayerFactor.ToStringPercent(), SonarMath.InLayerFactor.ToStringPercent() };
    }

    public class InfoWorker_BallastLift : InfoWorker_Args
    {
        protected override NamedArgument[] Args(InfoContext ctx) => new NamedArgument[] { BallastMath.CellsPerTank, BallastMath.MaxSlowdown.ToString("0.##") };
    }
}
