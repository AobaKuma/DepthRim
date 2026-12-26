using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace DepthRim
{
    /// <summary>
    /// 「水下鑽井維修」的地點：受損的井口、管路與控制站。全部修滿之後在控制站做重啟的研究工作；
    /// 高點數時重啟到一半海盜搭突擊艇來襲，擊退之前不能繼續。重啟完成後設施交還委託派系。
    /// </summary>
    public class WorldObject_DrillSite : WorldObject_OceanQuestSite
    {
        /// <summary>重啟需要的工作量（研究速度 100%、控制站效率 100% 時的 tick 數）。</summary>
        public const float RestartWork = 6000f;

        /// <summary>重啟進度到這裡時來襲。</summary>
        public const float RaidAtProgress = 0.3f;

        public List<Building> structures = new List<Building>();

        public float restartWorkDone;

        public bool raidDone;

        public float Progress => Mathf.Clamp01(restartWorkDone / RestartWork);

        public Building Wellhead => structures.FirstOrDefault(b => b?.def == DrillingDefOf.DepthRim_Wellhead);

        public Building Station => structures.FirstOrDefault(b => b?.def == DrillingDefOf.DepthRim_DrillStation);

        public bool FullyRepaired => structures.All(b => b == null || b.Destroyed || b.HitPoints >= b.MaxHitPoints);

        public static WorldObject_DrillSite Of(Thing t) => t?.Map?.Parent is WorldObject_DrillSite site && site.structures.Contains(t) ? site : null;

        /// <summary>任務設施雖然暫時算玩家的（才修得了），但不能讓地圖永遠留著。</summary>
        protected override bool KeepsMap(Building building) => !structures.Contains(building);

        /// <summary>現在能不能做重啟工作；不能時回傳原因。</summary>
        public AcceptanceReport CanRestart()
        {
            if (resolved)
            {
                return false;
            }
            if (!FullyRepaired)
            {
                return "DepthRim.Drill.NotRepaired".Translate();
            }
            if (GenHostility.AnyHostileActiveThreatToPlayer(Map))
            {
                return "DepthRim.Drill.UnderAttack".Translate();
            }
            return true;
        }

        public void DoRestartWork(float amount)
        {
            restartWorkDone += amount;
            if (!raidDone && threatPoints > 0f && Progress >= RaidAtProgress)
            {
                raidDone = true;
                SendRaid();
            }
            if (Progress >= 1f)
            {
                Messages.Message("DepthRim.Drill.Restarted".Translate(), Station, MessageTypeDefOf.PositiveEvent);
                foreach (Building b in structures)
                {
                    if (b != null && b.Spawned)
                    {
                        b.SetFaction(client != null && !client.defeated ? client : null);
                    }
                }
                Resolve(CompletedSignal);
            }
        }

        private void SendRaid()
        {
            IncidentDef boarding = DefDatabase<IncidentDef>.GetNamed("DepthRim_BoardingRaid");
            if (BoardingUtility.TryFindRaidFaction(threatPoints, out Faction pirates) && BoardingUtility.TryFindLandingCell(Map, out _, out _))
            {
                boarding.Worker.TryExecute(new IncidentParms { target = Map, faction = pirates, points = threatPoints, forced = true });
            }
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (HasMap && !resolved && structures.Count > 0 && (Gone(Wellhead) || Gone(Station)))
            {
                Resolve(LostSignal);
            }
        }

        private static bool Gone(Building b) => b == null || b.Destroyed;

        public override void Notify_MyMapAboutToBeRemoved()
        {
            base.Notify_MyMapAboutToBeRemoved();
            Resolve(LostSignal);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref structures, "structures", LookMode.Reference);
            Scribe_Values.Look(ref restartWorkDone, "restartWorkDone", 0f);
            Scribe_Values.Look(ref raidDone, "raidDone", false);
            structures ??= new List<Building>();
        }
    }

    /// <summary>鑽井地點：井口—三段管路—控制站排成一列，全都受損。</summary>
    public class GenStep_DrillSite : GenStep
    {
        public FloatRange health = new FloatRange(0.15f, 0.5f);

        public override int SeedPart => 410982376;

        public override void Generate(Map map, GenStepParams parms)
        {
            CellRect area = GenStep_Shipwreck.FindSpot(map, 17, 9);
            TerrainDef floor = GenStep_Shipwreck.SeabedTerrain(map, area);
            foreach (IntVec3 c in area.ExpandedBy(1).ClipInsideMap(map))
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t.def.destroyable && t.def.category != ThingCategory.Pawn)
                    {
                        t.Destroy();
                    }
                }
                if (map.terrainGrid.TerrainAt(c) == DepthRimDefOf.DepthRim_Abyss && floor != null)
                {
                    map.terrainGrid.SetTerrain(c, floor);
                }
                map.roofGrid.SetRoof(c, null);
                map.areaManager.Home[c] = true;
            }
            IntVec3 row = new IntVec3(area.minX, 0, area.CenterCell.z);
            WorldObject_DrillSite site = map.Parent as WorldObject_DrillSite;
            Place(DrillingDefOf.DepthRim_Wellhead, row + new IntVec3(2, 0, 0), Rot4.North, map, site);
            for (int i = 0; i < 3; i++)
            {
                Place(DrillingDefOf.DepthRim_DrillPipe, row + new IntVec3(5 + i * 3, 0, 0), Rot4.East, map, site);
            }
            Place(DrillingDefOf.DepthRim_DrillStation, row + new IntVec3(14, 0, 0), Rot4.North, map, site);
        }

        private void Place(ThingDef def, IntVec3 at, Rot4 rot, Map map, WorldObject_DrillSite site)
        {
            Building b = (Building)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            b.SetFactionDirect(Faction.OfPlayer);
            b.HitPoints = Mathf.Max(1, Mathf.RoundToInt(b.MaxHitPoints * health.RandomInRange));
            GenSpawn.Spawn(b, at, map, rot);
            site?.structures.Add(b);
        }
    }

    /// <summary>研究工作：在任務地點的控制站重啟鑽井。</summary>
    public class WorkGiver_RestartDrill : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(DrillingDefOf.DepthRim_DrillStation);

        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) => !(pawn.Map.Parent is WorldObject_DrillSite site) || site.Resolved;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            WorldObject_DrillSite site = WorldObject_DrillSite.Of(t);
            if (site == null || site.Resolved || !pawn.CanReserve(t, 1, -1, null, forced))
            {
                return false;
            }
            AcceptanceReport can = site.CanRestart();
            if (!can.Accepted)
            {
                JobFailReason.Is(can.Reason);
                return false;
            }
            return true;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => JobMaker.MakeJob(DrillingDefOf.DepthRim_RestartDrill, t);
    }

    public class JobDriver_RestartDrill : JobDriver
    {
        private WorldObject_DrillSite Site => WorldObject_DrillSite.Of(TargetThingA);

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Site == null || !Site.CanRestart().Accepted);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            Toil work = ToilMaker.MakeToil("RestartDrill");
            work.tickIntervalAction = delta =>
            {
                WorldObject_DrillSite site = Site;
                if (site == null)
                {
                    return;
                }
                pawn.rotationTracker.FaceTarget(TargetA);
                pawn.skills?.Learn(SkillDefOf.Intellectual, 0.1f * delta);
                float speed = pawn.GetStatValue(StatDefOf.ResearchSpeed) * TargetThingA.GetStatValue(DrillingDefOf.DepthRim_DrillControlEfficiency);
                site.DoRestartWork(speed * delta);
                if (site.Resolved)
                {
                    ReadyForNextToil();
                }
            };
            work.defaultCompleteMode = ToilCompleteMode.Never;
            work.activeSkill = () => SkillDefOf.Intellectual;
            work.WithProgressBar(TargetIndex.A, () => Site?.Progress ?? 1f);
            yield return work;
        }
    }

    /// <summary>受損的鑽井設施右鍵「用零件維修」：消耗一個零件，一次修滿。</summary>
    public class FloatMenuOptionProvider_RepairWithComponent : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;

        protected override bool Undrafted => true;

        protected override bool Multiselect => false;

        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            Pawn pawn = context.FirstSelectedPawn;
            WorldObject_DrillSite site = WorldObject_DrillSite.Of(clickedThing);
            if (site == null || site.Resolved || clickedThing.HitPoints >= clickedThing.MaxHitPoints)
            {
                return null;
            }
            string label = "DepthRim.Drill.RepairWithComponent".Translate(clickedThing.LabelShort);
            if (pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction))
            {
                return new FloatMenuOption(label + ": " + "CannotPrioritizeWorkTypeDisabled".Translate(WorkTypeDefOf.Construction.gerundLabel), null);
            }
            if (!pawn.CanReach(clickedThing, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            }
            Thing component = ComponentFor(pawn);
            if (component == null)
            {
                return new FloatMenuOption(label + ": " + "DepthRim.Drill.NoComponent".Translate(), null);
            }
            return new FloatMenuOption(label, () =>
            {
                Job job = JobMaker.MakeJob(DrillingDefOf.DepthRim_RepairWithComponent, clickedThing, component);
                job.count = 1;
                pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }

        public static Thing ComponentFor(Pawn pawn)
        {
            return GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(ThingDefOf.ComponentIndustrial), PathEndMode.ClosestTouch,
                TraverseParms.For(pawn), 9999f, t => !t.IsForbidden(pawn) && pawn.CanReserve(t, 1, 1));
        }
    }

    public class JobDriver_RepairWithComponent : JobDriver
    {
        private const int Duration = 600;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed) && pawn.Reserve(TargetB, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil wait = Toils_General.Wait(Duration);
            wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            wait.WithEffect(TargetThingA.def.repairEffect, TargetIndex.A);
            wait.WithProgressBarToilDelay(TargetIndex.A);
            wait.activeSkill = () => SkillDefOf.Construction;
            yield return wait;
            yield return Toils_General.Do(() =>
            {
                Thing building = TargetThingA;
                pawn.carryTracker.CarriedThing?.SplitOff(1).Destroy();
                building.HitPoints = building.MaxHitPoints;
                building.Map.listerBuildingsRepairable.Notify_BuildingRepaired((Building)building);
                pawn.skills?.Learn(SkillDefOf.Construction, 150f);
            });
        }
    }
}
