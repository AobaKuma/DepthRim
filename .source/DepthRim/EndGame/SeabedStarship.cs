using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;

namespace DepthRim
{
    /// <summary>
    /// 終局：啟動海底星艦（Docs/終局_海底星艦_機制設計.md）。原版「星艦逃脫」的水下版：
    /// 星艦訊號資料 → 任務 <c>DepthRim_EndGame_SeabedStarship</c> 在海床放星艦地點 → 機庫裡的原版星艦 →
    /// 裝上導航核心 → 原版反應爐啟動 14 天、期間連續襲擊（水下進場）→ 原版發射與結局。
    /// </summary>
    public static class SeabedStarship
    {
        public const string QuestDefName = "DepthRim_EndGame_SeabedStarship";

        public static QuestScriptDef QuestDef => DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName);

        public static ThingDef NavCoreDef => DefDatabase<ThingDef>.GetNamedSilentFail("DepthRim_StarshipNavCore");

        /// <summary>這局已經給過星艦任務（不論結果）：每局只有一艘（§2）。</summary>
        public static bool QuestGiven => QuestDef != null && Find.QuestManager.QuestsListForReading.Any(q => q.root == QuestDef);

        public static WorldObject_StarshipSite Site => Find.WorldObjects?.AllWorldObjects.OfType<WorldObject_StarshipSite>().FirstOrDefault();

        public static WorldObject_StarshipSite SiteOf(Map map) => map?.Parent as WorldObject_StarshipSite;

        /// <summary>生成星艦任務，星艦放在 <paramref name="near"/> 附近（無效時找玩家的海洋地圖）。已經給過時回傳 null。</summary>
        public static Quest TryGiveQuest(PlanetTile near)
        {
            QuestScriptDef def = QuestDef;
            if (def == null || QuestGiven)
            {
                return null;
            }
            Slate slate = new Slate();
            if (near.Valid)
            {
                slate.Set("nearTile", near);
            }
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(Find.World));
            if (!def.CanRun(slate, Find.World))
            {
                Log.Warning("[DepthRim] Seabed starship: no seabed tile for the starship near " + near);
                return null;
            }
            return QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        }

        /// <summary>玩家所在的海洋格（基地或潛艇），找星艦位置用。</summary>
        public static PlanetTile PlayerOceanTile()
        {
            foreach (Map map in Find.Maps)
            {
                if (map.IsPlayerHome || map.Parent is WorldObject_Submarine)
                {
                    PlanetTile t = WorldComponent_OceanLandmarks.OceanCenter(map.Parent);
                    if (t.Valid)
                    {
                        return t;
                    }
                }
            }
            WorldObject sub = Find.WorldObjects.AllWorldObjects.FirstOrDefault(o => o is WorldObject_Submarine && o.Faction == Faction.OfPlayer);
            return sub != null && OceanRouting.IsOcean(sub.Tile) ? sub.Tile : PlanetTile.Invalid;
        }

        /// <summary>
        /// 星艦的格子：海路到得了、沒有世界物件。先找 8～30 格的海床（<see cref="DepthTier.Seabed"/>），再放寬到 60 格、200 格；
        /// 整片海都沒有海床時退到深海（這片海撐得住的最深處）。
        /// </summary>
        public static bool TryFindSeabedTile(PlanetTile near, out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            if (!near.Valid)
            {
                return false;
            }
            Vector3 at = Fortified.MissileWorldUtility.TileCenter(near);
            float Dist(PlanetTile t) => Fortified.MissileWorldUtility.SurfaceTilesBetween(at, Fortified.MissileWorldUtility.TileCenter(t));
            List<PlanetTile> nearby = WorldComponent_OceanLandmarks.CandidateTiles(near, 60f);
            List<PlanetTile> seabed = nearby.Where(t => WorldObject_Submarine.SeafloorAt(t) == DepthTier.Seabed).ToList();
            tile = seabed.Where(t => Dist(t) >= 8f && Dist(t) <= 30f).RandomElementWithFallback(PlanetTile.Invalid);
            if (!tile.Valid)
            {
                tile = seabed.Where(t => Dist(t) >= 8f).RandomElementWithFallback(PlanetTile.Invalid);
            }
            if (!tile.Valid && seabed.Count > 0)
            {
                tile = seabed.OrderBy(Dist).First();
            }
            if (!tile.Valid)
            {
                List<PlanetTile> far = WorldComponent_OceanLandmarks.CandidateTiles(near, 200f).Where(t => WorldObject_Submarine.SeafloorAt(t) == DepthTier.Seabed).ToList();
                if (far.Count > 0)
                {
                    tile = far.OrderBy(Dist).First();
                }
            }
            if (!tile.Valid)
            {
                List<PlanetTile> deep = nearby.Where(t => WorldObject_Submarine.SeafloorAt(t) == DepthTier.Deep).ToList();
                if (deep.Count > 0)
                {
                    tile = deep.Where(t => Dist(t) >= 8f && Dist(t) <= 30f).RandomElementWithFallback(deep.OrderBy(Dist).First());
                    Log.Message("[DepthRim] Seabed starship: no seabed in this ocean, using a deep-sea tile " + tile);
                }
            }
            return tile.Valid;
        }
    }

    /// <summary>
    /// 海底星艦的地點（§3）：海床上的古代機庫。掛原版 <see cref="EscapeShipComp"/>（反應爐的任務訊號）。
    /// 地圖上有玩家的船體零件，所以殖民者離開也不會被移除（<see cref="WorldObject_OceanSite"/>）。
    /// 自己記導航核心有沒有裝（§5），以及啟動期間的襲擊排程（§6）。
    /// </summary>
    public class WorldObject_StarshipSite : WorldObject_LandmarkSite
    {
        public const string LandmarkDefName = "DR_Landmark_SeabedStarship";

        /// <summary>啟動後第一次襲擊（天）。</summary>
        public static readonly FloatRange FirstThreatDays = new FloatRange(0.2f, 0.4f);

        /// <summary>
        /// 之後每次襲擊的間隔（天）。原版的襲擊信標（<c>StorytellerCompProperties_ThreatsGenerator</c>：開 1 天、關 0.5 天、每輪 1～2 次）
        /// 平均約一天一次，這裡照那個節奏直接排。
        /// </summary>
        public static readonly FloatRange ThreatIntervalDays = new FloatRange(0.5f, 1.25f);

        /// <summary>原版襲擊信標的最低點數。</summary>
        public const float MinThreatPoints = 500f;

        public bool navCoreInstalled;

        public int nextThreatTick = -1;

        public int threats;

        public override void PostAdd()
        {
            base.PostAdd();
            landmarkDef ??= DefDatabase<OceanLandmarkDef>.GetNamedSilentFail(LandmarkDefName);
            expireTick = -1;
        }

        /// <summary>任務標出來的位置，不用聲納辨識就知道是什麼。</summary>
        public override string Label => landmarkDef?.LabelCap.ToString() ?? def.label;

        public override string GetDescription() => landmarkDef?.description ?? def.description;

        public Building_ShipReactor Reactor => HasMap ? Map.listerBuildings.AllBuildingsColonistOfClass<Building_ShipReactor>().FirstOrDefault() : null;

        public CompHibernatable ReactorComp => Reactor?.TryGetComp<CompHibernatable>();

        /// <summary>反應爐正在啟動（14 天倒數中）。</summary>
        public bool StartingUp => ReactorComp?.State == HibernatableStateDefOf.Starting;

        public void InstallNavCore(Pawn by)
        {
            navCoreInstalled = true;
            Messages.Message("DepthRim.Starship.NavCoreInstalled".Translate(by?.LabelShort ?? "?"), Reactor != null ? new LookTargets(Reactor) : LookTargets.Invalid,
                MessageTypeDefOf.PositiveEvent);
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!StartingUp)
            {
                nextThreatTick = -1;
                return;
            }
            int now = Find.TickManager.TicksGame;
            if (nextThreatTick < 0)
            {
                nextThreatTick = now + Mathf.RoundToInt(FirstThreatDays.RandomInRange * GenDate.TicksPerDay);
            }
            else if (now >= nextThreatTick)
            {
                RunThreat();
                nextThreatTick = now + Mathf.RoundToInt(ThreatIntervalDays.RandomInRange * GenDate.TicksPerDay);
            }
        }

        /// <summary>
        /// 一次啟動期間的襲擊（§6）：原版的空投與走邊緣都進不了水下，所以海盜搭跳幫突擊艇切進機庫，
        /// 機械族用下沉的機械艙；海盜找不到派系或降落點時改成機械族。
        /// </summary>
        public bool RunThreat()
        {
            if (!HasMap)
            {
                return false;
            }
            float points = Mathf.Max(MinThreatPoints, StorytellerUtility.DefaultThreatPointsNow(Map));
            bool ok = false;
            IncidentDef boarding = DefDatabase<IncidentDef>.GetNamedSilentFail("DepthRim_BoardingRaid");
            if (boarding != null && Rand.Bool && BoardingUtility.TryFindRaidFaction(points, out Faction pirates) && BoardingUtility.TryFindLandingCell(Map, out _, out _))
            {
                ok = boarding.Worker.TryExecute(new IncidentParms { target = Map, faction = pirates, points = points, forced = true });
            }
            if (!ok)
            {
                ok = HuntRaid.TryExecute(Map, points, underwater: true);
            }
            if (ok)
            {
                threats++;
            }
            return ok;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref navCoreInstalled, "navCoreInstalled", false);
            Scribe_Values.Look(ref nextThreatTick, "nextThreatTick", -1);
            Scribe_Values.Look(ref threats, "threats", 0);
        }
    }

    /// <summary>任務節點：找星艦的海床格子（slate 的 <c>nearTile</c>，沒有時用玩家的海洋格）。</summary>
    public class QuestNode_FindSeabedStarshipTile : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> storeAs;

        private static bool TryFind(Slate slate, out PlanetTile tile)
        {
            PlanetTile near = slate.TryGet("nearTile", out PlanetTile n) && n.Valid ? n : SeabedStarship.PlayerOceanTile();
            return SeabedStarship.TryFindSeabedTile(near, out tile);
        }

        protected override bool TestRunInt(Slate slate) => TryFind(slate, out _);

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            if (TryFind(slate, out PlanetTile tile))
            {
                slate.Set(storeAs.GetValue(slate), tile);
            }
        }
    }

    /// <summary>解讀星艦訊號資料（§2）：生成星艦任務。不需要研究；劇本「深淵逃亡」裡用遺跡資料，不會有這個物品。</summary>
    public class CompUseEffect_DecodeStarshipSignal : CompUseEffect
    {
        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (SeabedStarship.QuestGiven)
            {
                return "DepthRim.Starship.SignalAlready".Translate();
            }
            return base.CanBeUsedBy(p);
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            PlanetTile near = WorldComponent_OceanLandmarks.OceanCenter(usedBy?.MapHeld?.Parent);
            if (SeabedStarship.TryGiveQuest(near) == null)
            {
                Messages.Message("DepthRim.Starship.SignalFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }

    /// <summary>電腦核心右鍵「安裝導航核心」（§5）。</summary>
    public class FloatMenuOptionProvider_InstallNavCore : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;

        protected override bool Undrafted => true;

        protected override bool Multiselect => false;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            if (!(clickedThing is Building_ShipComputerCore core) || !core.Spawned)
            {
                return null;
            }
            WorldObject_StarshipSite site = SeabedStarship.SiteOf(core.Map);
            Pawn pawn = context.FirstSelectedPawn;
            if (site == null || site.navCoreInstalled || pawn == null || pawn.Map != core.Map)
            {
                return null;
            }
            string label = "DepthRim.Starship.NavCoreInstall".Translate();
            Thing nav = NavCoreFor(pawn);
            if (nav == null)
            {
                return new FloatMenuOption(label + ": " + "DepthRim.Starship.NavCoreMissing".Translate(), null);
            }
            if (!pawn.CanReach(core, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            }
            return new FloatMenuOption(label, () =>
            {
                Job job = JobMaker.MakeJob(StarshipDefOf.DepthRim_InstallNavCore, core, nav);
                job.count = 1;
                pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }

        /// <summary>這個殖民者拿得到的導航核心：自己拿著的，或地圖上沒被禁止、到得了的。</summary>
        public static Thing NavCoreFor(Pawn pawn)
        {
            ThingDef def = SeabedStarship.NavCoreDef;
            if (def == null)
            {
                return null;
            }
            if (pawn.carryTracker.CarriedThing?.def == def)
            {
                return pawn.carryTracker.CarriedThing;
            }
            return pawn.Map.listerThings.ThingsOfDef(def).FirstOrDefault(t => !t.IsForbidden(pawn) && pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Deadly));
        }
    }

    /// <summary>拿導航核心走到電腦核心，裝 5 秒，核心被消耗、地點記成已裝。</summary>
    public class JobDriver_InstallNavCore : JobDriver
    {
        public const int InstallTicks = 300;

        private Thing Core => job.GetTarget(TargetIndex.A).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(TargetIndex.B), job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            if (pawn.carryTracker.CarriedThing != job.GetTarget(TargetIndex.B).Thing)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(TargetIndex.B);
                yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            }
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil install = Toils_General.Wait(InstallTicks).WithProgressBarToilDelay(TargetIndex.A);
            install.FailOn(() => pawn.carryTracker.CarriedThing?.def != SeabedStarship.NavCoreDef);
            yield return install;
            yield return Toils_General.Do(() =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                WorldObject_StarshipSite site = SeabedStarship.SiteOf(Core.Map);
                if (carried == null || site == null)
                {
                    return;
                }
                if (carried.stackCount > 1)
                {
                    carried.SplitOff(1).Destroy();
                }
                else
                {
                    pawn.carryTracker.DestroyCarriedThing();
                }
                site.InstallNavCore(pawn);
            });
        }
    }

    [DefOf]
    public static class StarshipDefOf
    {
        public static JobDef DepthRim_InstallNavCore;

        static StarshipDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(StarshipDefOf));
        }
    }

    /// <summary>星艦地圖上沒裝導航核心時，反應爐與電腦核心的「啟動」停用（§5）。</summary>
    [HarmonyPatch(typeof(ShipUtility), nameof(ShipUtility.ShipStartupGizmos))]
    public static class Patch_ShipStartupGizmos_NavCore
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Building building)
        {
            WorldObject_StarshipSite site = SeabedStarship.SiteOf(building?.Map);
            foreach (Gizmo g in __result)
            {
                if (site != null && !site.navCoreInstalled && g is Command c)
                {
                    c.Disable("DepthRim.Starship.NeedNavCore".Translate());
                }
                yield return g;
            }
        }
    }

    /// <summary>
    /// 星艦地圖不吃說書人一般的威脅事件（原版的空投與走邊緣進不了水下）：啟動期間的襲擊由 <see cref="WorldObject_StarshipSite"/> 自己排。
    /// 強制觸發（任務、劇本、開發者選單）不擋。
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.CanFireNow))]
    public static class Patch_StarshipMapNoStorytellerThreats
    {
        public static void Postfix(IncidentWorker __instance, IncidentParms parms, ref bool __result)
        {
            if (__result && parms != null && !parms.forced && parms.target is Map map && map.Parent is WorldObject_StarshipSite
                && (__instance.def.category == IncidentCategoryDefOf.ThreatBig || __instance.def.category == IncidentCategoryDefOf.ThreatSmall))
            {
                __result = false;
            }
        }
    }

    /// <summary>劇本「深淵逃亡」裡發射星艦：追獵跟著結束（劇本路線 A，終局設計稿 §8），之後才是原版的結局。</summary>
    [HarmonyPatch(typeof(Building_ShipComputerCore), nameof(Building_ShipComputerCore.ForceLaunch))]
    public static class Patch_ShipLaunch_EndsHunt
    {
        public static void Prefix()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part != null && !part.HuntEnded)
            {
                ((ScenPart_PursuingMechanoids)part).Notify_QuestCompleted();
            }
        }
    }
}
