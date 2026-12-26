using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 任務放在海裡的地點（鑽井維修、黑匣子）：不用聲納就知道是什麼，不會自己過期（任務管時限）。
    /// 完成送 <c>Completed</c>、失敗送 <c>Lost</c> 任務訊號，各只送一次。
    /// </summary>
    public abstract class WorldObject_OceanQuestSite : WorldObject_LandmarkSite
    {
        public const string CompletedSignal = "Completed";

        public const string LostSignal = "Lost";

        public float threatPoints;

        /// <summary>委託的派系；任務完成後設施交還給它。</summary>
        public Faction client;

        protected bool resolved;

        public bool Resolved => resolved;

        public override void PostAdd()
        {
            base.PostAdd();
            landmarkDef ??= DefDatabase<OceanLandmarkDef>.AllDefs.FirstOrDefault(d => d.worldObjectDef == def);
            expireTick = -1;
        }

        public override string Label => landmarkDef?.LabelCap.ToString() ?? def.label;

        public override string GetDescription() => landmarkDef?.description ?? def.description;

        protected void Resolve(string signal)
        {
            if (!resolved)
            {
                resolved = true;
                QuestUtility.SendQuestTargetSignals(questTags, signal, this.Named("SUBJECT"));
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref threatPoints, "threatPoints", 0f);
            Scribe_Values.Look(ref resolved, "resolved", false);
            Scribe_References.Look(ref client, "client");
        }
    }

    /// <summary>
    /// 任務根節點：在玩家的海域附近放一個 <see cref="WorldObject_OceanQuestSite"/>，完成給獎勵、失敗或逾時結束。
    /// 委託人是一個不敵對的派系。
    /// </summary>
    public class QuestNode_Root_OceanSite : QuestNode
    {
        public WorldObjectDef worldObjectDef;

        public FloatRange distance = new FloatRange(3f, 25f);

        public IntRange timeoutDays = new IntRange(15, 25);

        /// <summary>點數達到這個值時會有海盜來襲（0 = 沒有）。</summary>
        public float raidMinPoints;

        public float rewardFactor = 1f;

        private const string SiteVar = "oceanSite";

        private static readonly SimpleCurve RewardValue = new SimpleCurve
        {
            new CurvePoint(200f, 550f),
            new CurvePoint(400f, 900f),
            new CurvePoint(800f, 1500f),
            new CurvePoint(1600f, 2400f),
            new CurvePoint(3200f, 3600f),
            new CurvePoint(10000f, 6000f),
        };

        private OceanLandmarkDef Landmark => DefDatabase<OceanLandmarkDef>.AllDefs.FirstOrDefault(d => d.worldObjectDef == worldObjectDef);

        /// <summary>玩家到得了海裡的地點：有潛艇，或已經會造船。</summary>
        private static bool CanReachSites()
        {
            return Find.WorldObjects.AllWorldObjects.Any(o => o is WorldObject_Submarine && o.Faction == Faction.OfPlayer)
                || DefDatabase<ResearchProjectDef>.GetNamed("DepthRim_CoastalShipbuilding").IsFinished;
        }

        private bool TryFindTile(out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            PlanetTile near = SeabedStarship.PlayerOceanTile();
            OceanLandmarkDef landmark = Landmark;
            if (!near.Valid || landmark == null)
            {
                return false;
            }
            Vector3 at = Fortified.MissileWorldUtility.TileCenter(near);
            return WorldComponent_OceanLandmarks.CandidateTiles(near, distance.max)
                .Where(t => landmark.AllowsTier(WorldObject_Submarine.SeafloorAt(t))
                    && Fortified.MissileWorldUtility.SurfaceTilesBetween(at, Fortified.MissileWorldUtility.TileCenter(t)) >= distance.min)
                .TryRandomElement(out tile);
        }

        private static bool TryFindClient(out Faction faction)
        {
            return Find.FactionManager.AllFactionsVisible
                .Where(f => !f.IsPlayer && !f.defeated && !f.temporary && f.def.humanlikeFaction && f.def.techLevel >= TechLevel.Industrial
                    && !f.HostileTo(Faction.OfPlayer) && f.leader != null)
                .TryRandomElement(out faction);
        }

        protected override bool TestRunInt(Slate slate)
        {
            return CanReachSites() && TryFindClient(out _) && Find.AnyPlayerHomeMap != null && TryFindTile(out _);
        }

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            if (!TryFindTile(out PlanetTile tile) || !TryFindClient(out Faction client))
            {
                Log.Error("[DepthRim] " + QuestGen.Root.defName + ": no tile or client faction.");
                return;
            }
            float points = slate.Get("points", 0f);
            if (slate.Get<Map>("map") == null)
            {
                slate.Set("map", Find.AnyPlayerHomeMap);
            }

            WorldObject_OceanQuestSite site = (WorldObject_OceanQuestSite)WorldObjectMaker.MakeWorldObject(worldObjectDef);
            site.Tile = tile;
            site.client = client;
            bool raid = raidMinPoints > 0f && points >= raidMinPoints;
            site.threatPoints = raid ? points : 0f;
            int timeout = timeoutDays.RandomInRange * GenDate.TicksPerDay;
            slate.Set(SiteVar, site);
            slate.Set("clientFaction", client);
            slate.Set("asker", client.leader);
            slate.Set("raid", raid ? 1 : 0);
            slate.Set("timeoutTicks", timeout);
            slate.Set("siteDepth", ("DepthRim.DepthTier." + WorldObject_Submarine.SeafloorAt(tile)).Translate().ToString());

            quest.SpawnWorldObject(site);
            string timedOut = QuestGen.GenerateNewSignal("SiteTimedOut");
            quest.WorldObjectTimeout(site, timeout, inSignalDisable: SiteVar + ".MapGenerated", outSignalsCompleted: new List<string> { timedOut });

            string completed = QuestGenUtility.HardcodedSignalWithQuestID(SiteVar + "." + WorldObject_OceanQuestSite.CompletedSignal);
            string lost = QuestGenUtility.HardcodedSignalWithQuestID(SiteVar + "." + WorldObject_OceanQuestSite.LostSignal);
            RewardsGeneratorParams rewards = new RewardsGeneratorParams
            {
                rewardValue = RewardValue.Evaluate(points) * rewardFactor,
                giverFaction = client,
                allowGoodwill = true,
                allowRoyalFavor = false,
            };
            quest.GiveRewards(rewards, completed, asker: client.leader);
            quest.End(QuestEndOutcome.Success, 0, null, completed, sendStandardLetter: true);
            quest.End(QuestEndOutcome.Fail, 0, null, lost, sendStandardLetter: true);
            quest.End(QuestEndOutcome.Fail, 0, null, timedOut, sendStandardLetter: true);
        }
    }
}
