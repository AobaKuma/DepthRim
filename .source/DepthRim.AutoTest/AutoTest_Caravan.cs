using DepthRim;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// M5 旅隊（設計稿 §3.6、§3.6.1、§10 的驗證項目）：
    /// 旅隊有人鎖定等級達到上限就被鎖定；耶和華之槍不生成地圖、直接結算；野外襲擊生成伏擊地圖，鎖定轉過去；
    /// 停在友善據點時生成據點地圖，地圖生成後不會立刻變廢墟（存讀檔後也一樣）；
    /// 守軍全滅時是「被機械摧毀」的信件、只扣據點派系 15 好感、沒有原版的攻陷信件、其他派系好感不變。
    /// 旅隊用另外生成的兩個殖民者和一頭馱獸，不動開局船員；結束時清掉。
    /// </summary>
    public static partial class AutoTest
    {
        private static readonly List<string> caravanPawnIds = new List<string>();
        private static int refugeSettlementId = -1;
        private static int refugeGoodwill;
        private static Dictionary<int, int> otherGoodwill = new Dictionary<int, int>();
        private static int caravanLetters;

        private static List<Pawn> CaravanPawns => PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive
            .Where(p => caravanPawnIds.Contains(p.ThingID)).ToList();

        private static Caravan TestCaravan => Find.WorldObjects.Caravans.FirstOrDefault(c => c.PawnsListForReading.Any(p => caravanPawnIds.Contains(p.ThingID)));

        private static Settlement RefugeSettlement => Find.WorldObjects.Settlements.FirstOrDefault(s => s.ID == refugeSettlementId);

        private static bool LetterSince(int count, string labelKey) =>
            Find.LetterStack.LettersListForReading.Skip(count).Any(x => x.Label == labelKey.Translate());

        /// <summary>對玩家不敵對的 NPC 據點（地表）；沒有的話把一個非永久敵對派系的好感拉上來。</summary>
        private static Settlement FindFriendlySettlement()
        {
            IEnumerable<Settlement> candidates = Find.WorldObjects.Settlements.Where(s => s.Faction != null && !s.Faction.IsPlayer && !s.Faction.Hidden
                && s.Tile.LayerDef == PlanetLayerDefOf.Surface && !s.Faction.def.permanentEnemy);
            Settlement friendly = candidates.FirstOrDefault(s => !s.Faction.HostileTo(Faction.OfPlayer));
            if (friendly == null && (friendly = candidates.FirstOrDefault()) != null)
            {
                Faction.OfPlayer.TryAffectGoodwillWith(friendly.Faction, 150, false, false, null);
                Info("Raised goodwill with " + friendly.Faction.Name + " to " + friendly.Faction.PlayerGoodwill);
            }
            return friendly;
        }

        private static void CaravanLock()
        {
            Section("A caravan with an exhausted colonist is locked");
            Settlement settlement = FindFriendlySettlement();
            if (settlement == null)
            {
                Check(false, "The world has a non-hostile NPC settlement");
                return;
            }
            refugeSettlementId = settlement.ID;
            if (!TileFinder.TryFindPassableTileWithTraversalDistance(settlement.Tile, 3, 12, out PlanetTile wild,
                t => !Find.WorldObjects.AnyWorldObjectAt(t) && CaravanIncidentUtility.CanFireIncidentWhichWantsToGenerateMapAt(t)))
            {
                Check(false, "Found a wild tile near " + settlement.LabelCap);
                return;
            }
            caravanPawnIds.Clear();
            List<Pawn> pawns = new List<Pawn>();
            for (int i = 0; i < 2; i++)
            {
                pawns.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true,
                    mustBeCapableOfViolence: true)));
            }
            pawns.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("Muffalo"), Faction.OfPlayer)));
            caravanPawnIds.AddRange(pawns.Select(p => p.ThingID));
            Caravan caravan = CaravanMaker.MakeCaravan(pawns, Faction.OfPlayer, wild, true);
            ScenPart_OrbitalHunters part = Hunters;
            Check(!part.IsLocked(caravan), "A fresh caravan is not locked");
            Check(ExposureUtility.ForPawn(pawns[0], out object loc) == ExposureKind.Land && loc == caravan, "A caravan drains like land (x1.5)");
            caravanLetters = Find.LetterStack.LettersListForReading.Count;
            foreach (Pawn p in pawns.Where(p => p.IsColonist))
            {
                part.DebugSetTicksToLock(p, 0f);
            }
            part.UpdateLocks();
            HuntLock l = part.LockOf(caravan);
            Check(l != null && l.caravan == caravan && l.map == null, "The caravan is locked");
            Check(Find.LetterStack.LettersListForReading.Skip(caravanLetters).OfType<ChoiceLetter>()
                .Any(x => x.Text.ToString().Contains("DepthRim.HuntedCrew.LockedTextCaravan".Translate(caravan.LabelCap).ToString())), "The caravan lock letter was sent");
            Check(caravan.GetInspectString().Contains("DepthRim.HuntedCrew.CaravanLocked".Translate()), "The caravan inspect pane says it is locked");
        }

        private static void CaravanStrike()
        {
            Section("Jehovah's Gun resolves directly on a caravan");
            ScenPart_OrbitalHunters part = Hunters;
            Caravan caravan = TestCaravan;
            HuntLock l = part.LockOf(caravan);
            if (l == null)
            {
                Check(false, "The caravan is still locked");
                return;
            }
            HoldRaids(l);
            Check(ScenPart_OrbitalHunters.GunCanTarget(l), "Jehovah's Gun can target a caravan");
            List<Map> maps = Find.Maps.ToList();
            int letters = Find.LetterStack.LettersListForReading.Count;
            part.StartGodsGun(l);
            string countdown = "DepthRim.HuntedCrew.CaravanGunCharging".Translate((l.gunFireTick - Find.TickManager.TicksGame).ToStringTicksToPeriod());
            Check(caravan.GetInspectString().Contains(countdown), "The caravan inspect pane shows the countdown", countdown);
            int start = Find.TickManager.TicksGame;
            TickUntilFired(l, 6 * Hour + 10);
            Check(!l.GunCharging && Find.TickManager.TicksGame - start <= 6 * Hour + 1, "Jehovah's Gun fired at the end of the countdown");
            Check(l.strikes == 1, "The strike hit the caravan", l.strikes.ToString());
            // 沒人的殘骸地圖可能在這 6 小時裡被移除，所以只看有沒有多出新地圖
            Check(!Find.Maps.Except(maps).Any() && BeamsEverywhere() == 0, "No map and no beam were made", string.Join(", ", Find.Maps.Except(maps)));
            Check(LetterSince(letters, "DepthRim.HuntedCrew.CaravanStrikeLabel"), "A caravan strike letter lists the losses");
            List<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Where(p => caravanPawnIds.Contains(p.ThingID)).ToList();
            Check(pawns.All(p => p.Dead || p.health.hediffSet.hediffs.Any(h => h.def.defName == "Burn")), "Every caravan pawn was burned (or died)",
                string.Join(", ", pawns.Select(p => p.LabelShort + (p.Dead ? " dead" : " " + p.health.hediffSet.hediffs.Count(h => h.def.defName == "Burn") + " burns"))));
            float cooldownDays = (l.nextGunTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay;
            Check(cooldownDays > 2.4f && cooldownDays < 2.6f, "A caravan is on land, so the cooldown is halved (2.5 days)", cooldownDays.ToString("0.00"));
            foreach (Pawn p in CaravanPawns)
            {
                HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(p);
            }
        }

        private static void CaravanAmbush()
        {
            Section("A locked caravan in the wilds is ambushed");
            ScenPart_OrbitalHunters part = Hunters;
            Caravan caravan = TestCaravan;
            HuntLock l = part.LockOf(caravan);
            if (l == null || CaravanPawns.Count(p => p.IsColonist) == 0)
            {
                Check(false, "The caravan is still locked with colonists", (l != null) + " / " + CaravanPawns.Count);
                return;
            }
            Check(HuntRefuge.RefugeAt(caravan) == null, "No refuge on a wild tile");
            caravanLetters = Find.LetterStack.LettersListForReading.Count;
            Check(part.RunRaid(l), "The ambush was queued");
            waitFrames = 30;
        }

        private static void CaravanAmbushed()
        {
            ScenPart_OrbitalHunters part = Hunters;
            HuntLock l = part.Locks.FirstOrDefault(x => x.hunted.Any(p => caravanPawnIds.Contains(p.ThingID)));
            Map map = CaravanPawns.FirstOrDefault()?.MapHeld;
            Check(map != null && !(map.Parent is Settlement), "The caravan was dropped into an ambush map", map?.Parent?.def.defName);
            Check(l != null && l.caravan == null && l.map == map, "The lock moved to the ambush map with the caravan");
            Check(l != null && l.raids == 1, "The ambush counts as a raid", l?.raids.ToString());
            Check(map != null && Mechs(map).Any(), "Mechanoids are on the ambush map", map == null ? null : Mechs(map).Count().ToString());
            Check(LetterSince(caravanLetters, "DepthRim.HuntedCrew.AmbushLabel"), "An ambush letter was sent");
            if (map == null)
            {
                return;
            }
            // 回到世界上，走到據點去
            ClearMechs();
            List<Pawn> pawns = CaravanPawns.Where(p => p.Spawned).ToList();
            foreach (Pawn p in pawns)
            {
                p.DeSpawn();
            }
            Caravan caravan = CaravanMaker.MakeCaravan(pawns, Faction.OfPlayer, RefugeSettlement.Tile, true);
            Current.Game.DeinitAndRemoveMap(map, false);
            if (map.Parent != null && !map.Parent.Destroyed)
            {
                map.Parent.Destroy();
            }
            part.UpdateLocks();
            Check(part.LockOf(map) == null, "Leaving the ambush map releases it");
            Check(part.IsLocked(caravan), "The new caravan is locked again");
        }

        private static void CaravanRefuge()
        {
            Section("A locked caravan at a friendly settlement shelters there");
            ScenPart_OrbitalHunters part = Hunters;
            Caravan caravan = TestCaravan;
            Settlement settlement = RefugeSettlement;
            HuntLock l = part.LockOf(caravan);
            if (l == null || settlement == null)
            {
                Check(false, "The caravan is locked at the settlement", (l != null) + " / " + (settlement != null));
                return;
            }
            Check(HuntRefuge.RefugeAt(caravan) == settlement, "The settlement is a refuge for the caravan");
            refugeGoodwill = settlement.Faction.GoodwillWith(Faction.OfPlayer);
            otherGoodwill = Find.FactionManager.AllFactionsVisible.Where(f => !f.IsPlayer && f != settlement.Faction && f.HasGoodwill)
                .ToDictionary(f => f.loadID, f => f.GoodwillWith(Faction.OfPlayer));
            caravanLetters = Find.LetterStack.LettersListForReading.Count;
            Check(part.RunRaid(l), "The settlement shelter was queued");
            waitFrames = 30;
        }

        private static void CaravanRefuged()
        {
            ScenPart_OrbitalHunters part = Hunters;
            Settlement settlement = RefugeSettlement;
            Check(settlement != null && settlement.HasMap, "The settlement map was generated");
            if (settlement == null || !settlement.HasMap)
            {
                return;
            }
            Map map = settlement.Map;
            HuntLock l = part.LockOf(map);
            Check(part.IsRefuge(settlement), "The settlement is recorded as a refuge");
            // 離開伏擊地圖時舊的鎖定解除，旅隊是重新被鎖定的，所以這是新鎖定的第一次襲擊
            Check(l != null && l.raids == 1, "The lock moved to the settlement map", l?.raids.ToString());
            Check(CaravanPawns.All(p => p.MapHeld == map), "The caravan entered the settlement");
            Check(map.mapPawns.SpawnedPawnsInFaction(settlement.Faction).Any(p => p.RaceProps.Humanlike), "The settlement has its defenders");
            Check(LetterSince(caravanLetters, "DepthRim.HuntedCrew.RefugeLabel"), "A refuge letter was sent");
            TickFor(900);
            Check(!settlement.Destroyed && RefugeSettlement != null, "The friendly settlement is not turned into ruins right away");
            Check(!LetterSince(caravanLetters, "LetterLabelFactionBaseDefeated"), "No vanilla 'settlement defeated' letter");
            Check(Mechs(map).Any() || map.listerThings.AllThings.OfType<Skyfaller>().Any(), "Mechanoids dropped in", Mechs(map).Count().ToString());
            if (l != null)
            {
                HoldRaids(l);
                l.nextGunTick = int.MaxValue / 2;
            }
            phase = "saving";
            GameDataSaveLoader.SaveGame(SaveName + "_Caravan");
            phase = "loading";
            GameDataSaveLoader.LoadGame(SaveName + "_Caravan");
            wreckMap = null;
            exposedPawn = null;
            waitFrames = 60;
        }

        private static void CaravanRefugeLoaded()
        {
            phase = "refuge after load";
            Section("The refuge survives save and load, then falls to the mechanoids");
            ScenPart_OrbitalHunters part = Hunters;
            Settlement settlement = RefugeSettlement;
            Check(settlement != null && part.IsRefuge(settlement), "The refuge record was saved and loaded");
            if (settlement == null || !settlement.HasMap)
            {
                Check(false, "The settlement map was loaded");
                return;
            }
            Map map = settlement.Map;
            int letters = Find.LetterStack.LettersListForReading.Count;
            TickFor(300);
            Check(!settlement.Destroyed, "After loading, the settlement is still standing");
            if (!Mechs(map).Any())
            {
                Pawn mech = PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed("Mech_Scyther"), Faction.OfMechanoids);
                GenSpawn.Spawn(mech, CellFinder.RandomClosewalkCellNear(map.Center, map, 20), map);
                Info("Spawned a scyther (the dropped mechanoids were already gone)");
            }
            foreach (Pawn p in map.mapPawns.SpawnedPawnsInFaction(settlement.Faction).Where(p => p.RaceProps.Humanlike).ToList())
            {
                p.Kill(null);
            }
            Faction faction = settlement.Faction;
            int before = faction.GoodwillWith(Faction.OfPlayer);
            // 原版會把「往自然好感方向」的變化放大最多 25%（Faction.CalculateAdjustedGoodwillChange），-15 可能變成 -16～-19
            int expected = Faction.OfPlayer.CalculateAdjustedGoodwillChange(faction, HuntRefuge.GoodwillPenalty);
            TickFor(300);
            Check(settlement.Destroyed, "With every defender dead and mechanoids present, the settlement falls");
            Check(Find.WorldObjects.ObjectsAt(settlement.Tile).OfType<DestroyedSettlement>().Any(), "A destroyed settlement is left behind");
            Check(LetterSince(letters, "DepthRim.HuntedCrew.RefugeDestroyedLabel"), "The letter says the mechanoids destroyed it");
            Check(!LetterSince(letters, "LetterLabelFactionBaseDefeated"), "No vanilla 'settlement defeated' letter");
            int change = faction.GoodwillWith(Faction.OfPlayer) - before;
            Check(before == refugeGoodwill, "The settlement's goodwill does not change before it falls", refugeGoodwill + " -> " + before);
            Check(change == expected, "The settlement's faction loses 15 goodwill (after the vanilla adjustment)", change + ", expected " + expected + ", natural " + faction.NaturalGoodwill);
            List<string> changed = Find.FactionManager.AllFactionsVisible.Where(f => otherGoodwill.ContainsKey(f.loadID) && otherGoodwill[f.loadID] != f.GoodwillWith(Faction.OfPlayer))
                .Select(f => f.Name + " " + otherGoodwill[f.loadID] + " -> " + f.GoodwillWith(Faction.OfPlayer)).ToList();
            Check(changed.Count == 0, "Other factions' goodwill is unchanged (no player raid recorded)", string.Join("; ", changed));
            Check(!part.IsRefuge(settlement), "The refuge record is cleared");
        }

        private static void CaravanCleanup()
        {
            ScenPart_OrbitalHunters part = Hunters;
            ClearMechs();
            foreach (Pawn p in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Where(p => caravanPawnIds.Contains(p.ThingID)).ToList())
            {
                p.GetCaravan()?.RemovePawn(p);
                if (p.Spawned)
                {
                    p.DeSpawn();
                }
                if (!p.Destroyed)
                {
                    p.Destroy();
                }
            }
            foreach (Map map in Find.Maps.Where(m => m.Parent is DestroyedSettlement || m.Parent is Settlement s && s.Faction != Faction.OfPlayer).ToList())
            {
                Current.Game.DeinitAndRemoveMap(map, false);
            }
            part.UpdateLocks();
            Check(!part.Locks.Any(x => x.caravan != null || x.map?.Parent is DestroyedSettlement), "No caravan or refuge lock remains",
                string.Join(", ", part.Locks.Select(x => x.Label)));
            CheckCrew("All three starting colonists are untouched");
            ReportDeadColonists();
        }
    }
}
