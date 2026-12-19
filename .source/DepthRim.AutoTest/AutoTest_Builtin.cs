using DepthRim;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 2026-12-17 改用原版／FFF 功能的部分：改名對照（FFF 的 DefRenameDef）、跳幫襲擊排程（原版 SingleMTB）、
    /// 暈船心情（原版 ThoughtWorker_Hediff）、空投到達方式（海洋層的白名單）。
    /// </summary>
    public static partial class AutoTest
    {
        private static int RollRaids(StorytellerComp comp, Map map, IncidentDef raid)
        {
            int fired = 0;
            for (int i = 0; i < 20000; i++)
            {
                fired += comp.MakeIntervalIncidents(map).Count(f => f.def == raid);
            }
            return fired;
        }

        private static void BuiltinReplacements()
        {
            Section("Vanilla / FFF replacements");
            foreach ((Type type, string old, string now) in new (Type, string, string)[]
            {
                (typeof(PlanetLayerDef), "DepthRim_IceOcean", "DepthRim_Ocean"),
                (typeof(BiomeDef), "DepthRim_IceOcean", "DepthRim_PolarIceCap"),
                (typeof(MapGeneratorDef), "DepthRim_IceOcean", "DepthRim_Ocean"),
                (typeof(PlanetLayerSettingsDef), "DepthRim_IceOcean_Settings", "DepthRim_Ocean_Settings"),
                (typeof(WorldObjectDef), "DepthRim_IceOceanSite", "DepthRim_OceanSite"),
                (typeof(WorldGenStepDef), "DepthRim_IceOceanTiles", "DepthRim_OceanTiles"),
                (typeof(GenStepDef), "DepthRim_IceOceanFog", "DepthRim_OceanFog"),
                (typeof(ThingDef), "DepthRim_BellDavit", "DepthRim_HullCrane"),
                (typeof(ThingDef), "DepthRim_DivingSuit", "DepthRim_HeavyDiveSuit"),
                (typeof(RecipeDef), "Make_DepthRim_DivingSuit", "Make_DepthRim_HeavyDiveSuit"),
            })
            {
                string got = BackCompatibility.BackCompatibleDefName(type, old);
                Check(got == now && GenDefDatabase.GetDefSilentFail(type, got, false) != null, "Old " + type.Name + " " + old + " becomes " + now, got);
            }
            foreach ((Type baseType, string old, Type now) in new (Type, string, Type)[]
            {
                (typeof(WorldObject), "DepthRim.WorldObject_IceOceanSite", typeof(WorldObject_OceanSite)),
                (typeof(Thing), "DepthRim.Building_BellDavit", typeof(Building_HullCrane)),
                (typeof(Thing), "DepthRim.Building_Gangway", typeof(Fortified.Building_RetractableBridge)),
            })
            {
                Type got = BackCompatibility.GetBackCompatibleType(baseType, old, null);
                Check(got == now, "Old class " + old + " becomes " + now.Name, got?.FullName);
            }

            Map map = StartMap_;
            IncidentDef raid = DefDatabase<IncidentDef>.GetNamed("DepthRim_BoardingRaid");
            foreach (StorytellerDef teller in DefDatabase<StorytellerDef>.AllDefs)
            {
                List<StorytellerCompProperties_SingleMTB> found = teller.comps.OfType<StorytellerCompProperties_SingleMTB>().Where(c => c.incident == raid).ToList();
                Check(found.Count == 1 && found[0].mtbDays == 12f && found[0].minDaysPassed == 10f, "Storyteller " + teller.defName + " schedules the boarding raid once", found.Count.ToString());
            }
            StorytellerComp comp = Find.Storyteller.storytellerComps.FirstOrDefault(c => c is StorytellerComp_SingleMTB && ((StorytellerCompProperties_SingleMTB)c.props).incident == raid);
            Check(comp != null, "The running storyteller has the boarding raid comp");
            if (comp != null)
            {
                // 劇本開局地圖的父物件是原版據點：靠 WorldObjectComp_OceanMapTag 帶海洋地圖標籤
                Check(map.Parent.def.defName == "Settlement" && raid.TargetAllowed(map), "The start settlement on the ocean layer is a boarding raid target", map.Parent.def.defName);
                Settlement land = Find.WorldObjects.Settlements.FirstOrDefault(x => x.Tile.Valid && !OceanRouting.IsOcean(x.Tile));
                Check(land?.GetComponent<WorldObjectComp_OceanMapTag>() != null && !land.GetComponent<WorldObjectComp_OceanMapTag>().IncidentTargetTags().Any(), "Settlements on other layers do not get the ocean tag", land?.Label);
                Check(BoardingUtility.RaidableOceanMap(map), "The start map has an active sonar");
                // 原版開局約 3.3 天內不發大威脅：測試時跳過
                int wanderers = Find.GameEnder.newWanderersCreatedTick;
                Find.GameEnder.newWanderersCreatedTick = -300000;
                // CanFireNow 的結果每 tick 快取一次（快取的預設 tick 是 0，開局時就會撞上）
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
                Check(raid.Worker.CanFireNow(StorytellerUtility.DefaultParmsNow(raid.category, map)), "The boarding raid can fire on a tagged ocean map");
                int fired = RollRaids(comp, map, raid);
                // 每次間隔 1000 tick、平均 12 天一次：20000 次約 28 次
                Check(fired > 8 && fired < 60, "SingleMTB schedules it about once per 12 days", fired + " in 20000 intervals");
                // 聲納斷電：事件自己擋下
                List<CompPowerTrader> powered = map.listerBuildings.allBuildingsColonist.Select(x => x.GetComp<CompPowerTrader>()).Where(x => x != null && x.PowerOn).ToList();
                powered.ForEach(x => x.PowerOn = false);
                Check(!BoardingUtility.RaidableOceanMap(map), "Cutting power silences the sonar");
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
                fired = RollRaids(comp, map, raid);
                Check(fired == 0, "No boarding raid without active sonar", fired.ToString());
                powered.ForEach(x => x.PowerOn = true);
                Find.GameEnder.newWanderersCreatedTick = wanderers;
            }

            foreach (PawnsArrivalModeDef mode in DefDatabase<PawnsArrivalModeDef>.AllDefs.Where(UnderwaterSkyfallerBlock.IsDropArrival))
            {
                Check(!mode.Worker.CanUseWith(new IncidentParms { target = map }), "Drop arrival " + mode.defName + " cannot be used underwater");
            }

            Pawn pawn = map.mapPawns.FreeColonistsSpawned.First();
            ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamed("DepthRim_Seasick");
            HediffDef def = DepthRimDefOf.DepthRim_Seasick;
            Check(thought.stages.Count == def.stages.Count && !thought.stages[0].visible && thought.stages[0].baseMoodEffect == 0f, "Seasick thought has one stage per hediff stage, the first hidden and without mood");
            Check(thought.stages.Skip(1).All(s => !s.label.NullOrEmpty() && !s.description.NullOrEmpty()), "Every shown seasick stage has text", string.Join(", ", thought.stages.Select(s => s.label)));
            Check(!thought.Worker.CurrentState(pawn).Active, "No seasick thought without the hediff");
            Hediff old_ = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            Hediff hediff = old_ ?? HediffMaker.MakeHediff(def, pawn);
            if (old_ == null)
            {
                pawn.health.AddHediff(hediff);
            }
            float[] moods = { 0f, -3f, -6f, -10f };
            for (int i = 0; i < def.stages.Count; i++)
            {
                hediff.Severity = def.stages[i].minSeverity + 0.01f;
                ThoughtState state = thought.Worker.CurrentState(pawn);
                Check(state.Active && state.StageIndex == i && thought.stages[i].baseMoodEffect == moods[i], "Seasick hediff stage " + i + " gives mood " + moods[i], state.Active ? state.StageIndex + " " + thought.stages[state.StageIndex].baseMoodEffect : "inactive");
            }
            pawn.health.RemoveHediff(hediff);
        }
    }
}
