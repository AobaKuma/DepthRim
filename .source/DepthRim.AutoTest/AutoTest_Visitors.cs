using DepthRim;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>事件送來的人生成在水下時自帶潛水裝備；殖民者與被放下的囚犯不會憑空得到裝備。</summary>
    public static partial class AutoTest
    {
        private static List<Pawn> FireArrival(string incident, Map map, Faction faction)
        {
            HashSet<Pawn> before = new HashSet<Pawn>(map.mapPawns.AllPawnsSpawned);
            IncidentDef def = DefDatabase<IncidentDef>.GetNamed(incident);
            bool fired = def.Worker.TryExecute(new IncidentParms { target = map, faction = faction, forced = true });
            List<Pawn> arrived = map.mapPawns.AllPawnsSpawned.Where(p => !before.Contains(p)).ToList();
            Check(fired && arrived.Count > 0, incident + " arrives underwater", arrived.Count + " pawns");
            return arrived;
        }

        private static void CheckSupplied(string what, List<Pawn> pawns)
        {
            List<Pawn> people = pawns.Where(p => p.RaceProps.Humanlike).ToList();
            Check(people.Count > 0 && people.All(FloodingPawnEffects.CanBreatheUnderwater), what + ": everyone can breathe underwater",
                people.Where(p => !FloodingPawnEffects.CanBreatheUnderwater(p)).Select(p => p.LabelShort + " " + p.DevelopmentalStage).ToCommaList());
        }

        private static void VisitorGear()
        {
            Section("Visitors arriving underwater");
            Map map = StartMap_;
            MapComponent_Flooding flooding = map.Flooding();
            TickFor(MapComponent_Flooding.UpdateInterval + 1);
            Faction friendly = Find.FactionManager.AllFactionsVisible.First(f => !f.IsPlayer && !f.HostileTo(Faction.OfPlayer)
                && f.def.humanlikeFaction && !f.def.caravanTraderKinds.NullOrEmpty());

            List<Pawn> visitors = FireArrival("VisitorGroup", map, friendly);
            CheckSupplied("Visitors", visitors);
            List<Pawn> travelers = FireArrival("TravelerGroup", map, friendly);
            CheckSupplied("Travelers", travelers);

            // 流浪者加入是任務：接受後由 QuestPart_PawnsArrive 送來，生成前就已經是玩家陣營
            Pawn wanderer = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Villager, null, forceGenerateNewPawn: true, fixedBiologicalAge: 30f));
            Find.WorldPawns.PassToWorld(wanderer);
            Quest quest = Quest.MakeRaw();
            quest.root = DefDatabase<QuestScriptDef>.GetNamed("WandererJoins");
            QuestPart_PawnsArrive part = new QuestPart_PawnsArrive
            {
                inSignal = "DepthRimAutoTestArrive",
                mapParent = map.Parent,
                joinPlayer = true,
                sendStandardLetter = false,
            };
            part.pawns.Add(wanderer);
            quest.AddPart(part);
            part.Notify_QuestSignalReceived(new Signal("DepthRimAutoTestArrive"));
            List<Pawn> joiner = new List<Pawn> { wanderer };
            Check(wanderer.Spawned && wanderer.Faction == Faction.OfPlayer, "The wanderer joins and arrives");
            CheckSupplied("Wanderer", joiner);

            IntVec3 sea = map.AllCells.First(c => c.Standable(map) && flooding.LevelAt(c) >= 0.75f);
            Pawn muffalo = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Muffalo, friendly));
            GenSpawn.Spawn(muffalo, sea, map);
            List<Pawn> guests = visitors.Concat(travelers).Append(muffalo).ToList();
            // 氣量見底附近：和平訪客不再往下扣，馱獸不溺水
            foreach (CompDivingAir air in guests.Select(CompDivingAir.WornBy).Where(a => a != null))
            {
                air.TryConsume((int)(air.Air - air.Props.capacityTicks * 0.205f));
            }
            TickFor(MapComponent_Flooding.UpdateInterval * 12);
            Check(guests.All(p => !p.Dead && !p.health.hediffSet.HasHediff(DepthRimDefOf.DepthRim_Drowning)), "No visitor drowns, their animals included",
                guests.Where(p => p.Dead || p.health.hediffSet.HasHediff(DepthRimDefOf.DepthRim_Drowning)).Select(p => p.LabelShort).ToCommaList());

            Pawn child = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Villager, friendly, forceGenerateNewPawn: true,
                fixedBiologicalAge: 9f, fixedChronologicalAge: 9f, developmentalStages: DevelopmentalStage.Child));
            GenSpawn.Spawn(child, sea, map);
            Check(FloodingPawnEffects.CanBreatheUnderwater(child), "A visiting child can breathe underwater", child.apparel.WornApparel.Select(a => a.def.defName).ToCommaList());

            Pawn colonist = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 30f));
            colonist.apparel.DestroyAll();
            GenSpawn.Spawn(colonist, sea, map);
            Check(colonist.apparel.WornApparelCount == 0, "A colonist put down in the water gets no free gear");
            Pawn prisoner = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Villager, friendly, forceGenerateNewPawn: true, fixedBiologicalAge: 30f));
            prisoner.apparel.DestroyAll();
            prisoner.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            GenSpawn.Spawn(prisoner, sea, map);
            Check(prisoner.apparel.WornApparelCount == 0, "A prisoner put down in the water gets no free gear");

            foreach (Pawn p in guests.Concat(joiner).Concat(new[] { child, colonist, prisoner }))
            {
                if (!p.Destroyed)
                {
                    p.Destroy();
                }
            }
        }
    }
}
