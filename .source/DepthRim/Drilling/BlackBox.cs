using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace DepthRim
{
    /// <summary>「回收黑匣子」的地點：一艘沉船。黑匣子還在船裡時離開地圖＝失敗；帶出去再上浮也算完成。</summary>
    public class WorldObject_BlackBoxSite : WorldObject_OceanQuestSite
    {
        public Thing box;

        public override void Notify_MyMapAboutToBeRemoved()
        {
            base.Notify_MyMapAboutToBeRemoved();
            if (box == null || (!box.Destroyed && box.MapHeld == Map))
            {
                Resolve(LostSignal);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref box, "box");
        }
    }

    /// <summary>沉船，黑匣子卡在有屋頂的艙室裡。</summary>
    public class GenStep_BlackBoxWreck : GenStep_Shipwreck
    {
        public override int SeedPart => 98127345;

        public override void Generate(Map map, GenStepParams parms)
        {
            base.Generate(map, parms);
            CellRect inner = lastHull.ContractedBy(1);
            IntVec3 at = inner.Cells.Where(c => c.Standable(map) && c.GetFirstItem(map) == null).RandomElementWithFallback(inner.CenterCell);
            foreach (IntVec3 c in GenAdj.CellsAdjacent8Way(new TargetInfo(at, map)).Append(at))
            {
                if (inner.Contains(c))
                {
                    map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                }
            }
            Thing box = ThingMaker.MakeThing(DrillingDefOf.DepthRim_BlackBox);
            if (map.Parent is WorldObject_BlackBoxSite site)
            {
                site.box = box;
                box.questTags = site.questTags?.ToList();
            }
            GenPlace.TryPlaceThing(box, at, map, ThingPlaceMode.Near);
        }
    }

    public class CompProperties_BlackBox : CompProperties
    {
        public CompProperties_BlackBox()
        {
            compClass = typeof(CompBlackBox);
        }
    }

    /// <summary>黑匣子：搬到露天的水裡之後，用 Gizmo 解開固定架讓它上浮，任務完成。</summary>
    public class CompBlackBox : ThingComp
    {
        private bool released;

        public static bool OpenAt(IntVec3 c, Map map)
        {
            return c.InBounds(map) && !c.Roofed(map) && (!FloodingUtility.IsWaterMap(map) || c.WaterLevelAt(map) >= 0.5f);
        }

        public AcceptanceReport CanRelease()
        {
            if (!parent.Spawned)
            {
                return false;
            }
            return OpenAt(parent.Position, parent.Map) ? AcceptanceReport.WasAccepted : "DepthRim.BlackBox.NeedsOpenWater".Translate();
        }

        public void Release()
        {
            released = true;
            Map map = parent.Map;
            Vector3 at = parent.DrawPos;
            for (int i = 0; i < 6; i++)
            {
                FleckMaker.ThrowDustPuffThick(at + Gen.RandomHorizontalVector(0.6f), map, Rand.Range(0.8f, 1.6f), new Color(0.75f, 0.88f, 0.95f, 0.8f));
            }
            Messages.Message("DepthRim.BlackBox.Released".Translate(), new TargetInfo(parent.Position, map), MessageTypeDefOf.PositiveEvent);
            List<string> tags = parent.questTags;
            parent.Destroy();
            QuestUtility.SendQuestTargetSignals(tags, WorldObject_OceanQuestSite.CompletedSignal);
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            if (!released)
            {
                QuestUtility.SendQuestTargetSignals(parent.questTags, WorldObject_OceanQuestSite.LostSignal);
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Command_Action release = new Command_Action
            {
                defaultLabel = "DepthRim.BlackBox.Release".Translate(),
                defaultDesc = "DepthRim.BlackBox.ReleaseDesc".Translate(),
                icon = parent.def.uiIcon,
                action = Release,
            };
            AcceptanceReport can = CanRelease();
            if (!can.Accepted)
            {
                release.Disable(can.Reason);
            }
            yield return release;
        }

        public override string CompInspectStringExtra() => CanRelease().Accepted ? "DepthRim.BlackBox.Ready".Translate() : "DepthRim.BlackBox.Stuck".Translate();

        /// <summary>離黑匣子最近、走得到的露天水域。</summary>
        public static bool TryFindOpenCell(Pawn pawn, Thing box, out IntVec3 cell)
        {
            Map map = box.Map;
            cell = GenRadial.RadialCellsAround(box.Position, 40f, true)
                .FirstOrFallback(c => OpenAt(c, map) && c.Standable(map) && c.GetFirstItem(map) == null
                    && pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Deadly), IntVec3.Invalid);
            return cell.IsValid;
        }
    }

    /// <summary>黑匣子右鍵「搬到艙外」。</summary>
    public class FloatMenuOptionProvider_BlackBox : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;

        protected override bool Undrafted => true;

        protected override bool Multiselect => false;

        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            CompBlackBox comp = clickedThing.TryGetComp<CompBlackBox>();
            if (comp == null || !clickedThing.Spawned || comp.CanRelease().Accepted)
            {
                return null;
            }
            Pawn pawn = context.FirstSelectedPawn;
            string label = "DepthRim.BlackBox.CarryOut".Translate();
            if (!pawn.CanReserveAndReach(clickedThing, PathEndMode.ClosestTouch, Danger.Deadly) || !CompBlackBox.TryFindOpenCell(pawn, clickedThing, out IntVec3 cell))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            }
            return new FloatMenuOption(label, () => pawn.jobs.TryTakeOrderedJob(CarryJob(clickedThing, cell), JobTag.Misc));
        }

        public static Job CarryJob(Thing box, IntVec3 cell)
        {
            box.SetForbidden(false, false);
            Job job = JobMaker.MakeJob(JobDefOf.HaulToCell, box, cell);
            job.count = 1;
            job.haulOpportunisticDuplicates = false;
            job.haulMode = HaulMode.ToCellNonStorage;
            return job;
        }
    }
}
