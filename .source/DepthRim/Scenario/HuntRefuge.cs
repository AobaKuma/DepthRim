using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace DepthRim
{
    /// <summary>
    /// 被鎖定的地面旅隊遭到的追獵（設計稿 §3.6、§3.6.1）：
    /// <list type="bullet">
    /// <item>停在對玩家不敵對的 NPC 據點：生成那個據點的基地地圖與守軍，旅隊放進中央，機械空投進來（<see cref="TryShelter"/>）。</item>
    /// <item>其他情況（野外、移動中、敵對據點）：原版的旅隊伏擊地圖，機械從邊緣走進來（<see cref="TryAmbush"/>）。</item>
    /// <item>耶和華之槍打中還是旅隊的人：不生成地圖，直接結算燒傷與物品損失（<see cref="StrikeCaravan"/>）。</item>
    /// </list>
    /// 地圖生成和原版伏擊一樣排進長事件（載入畫面），生成後鎖定轉到那張地圖，照一般地圖的規則處理。
    /// </summary>
    public static class HuntRefuge
    {
        /// <summary>據點派系對玩家扣的好感（§3.6.1：「你把追兵帶來了」）。原版會依自然好感調整，實際變化可能到 -19；信件寫實際的變化。</summary>
        public const int GoodwillPenalty = -15;

        /// <summary>旅隊停著的、可以躲進去的 NPC 據點（派系不是玩家、對玩家不敵對）。</summary>
        public static Settlement RefugeAt(Caravan caravan)
        {
            if (caravan == null || caravan.pather.Moving)
            {
                return null;
            }
            Settlement s = Find.WorldObjects.SettlementAt(caravan.Tile);
            if (s == null || s.Faction == null || s.Faction == Faction.OfPlayer || s.Faction.HostileTo(Faction.OfPlayer))
            {
                return null;
            }
            return s;
        }

        private static List<Pawn> GenerateMechs(PlanetTile tile, float points)
        {
            Faction mechs = Faction.OfMechanoids;
            PawnGroupMakerParms parms = new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = tile,
                faction = mechs,
                points = Mathf.Max(points, mechs.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat)),
                generateFightersOnly = true,
                dontUseSingleUseRocketLaunchers = true,
            };
            return PawnGroupMakerUtility.GeneratePawns(parms).ToList();
        }

        /// <summary>野外伏擊（§3.6）：原版 <see cref="CaravanIncidentUtility.SetupCaravanAttackMap"/>，機械族立即進攻。</summary>
        public static bool TryAmbush(HuntLock l, float points)
        {
            Caravan caravan = l.caravan;
            if (Faction.OfMechanoids == null || caravan == null)
            {
                return false;
            }
            List<Pawn> enemies = GenerateMechs(caravan.Tile, points);
            if (enemies.Count == 0)
            {
                return false;
            }
            LongEventHandler.QueueLongEvent(() =>
            {
                if (caravan.Destroyed || !caravan.Spawned)
                {
                    enemies.ForEach(p => Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Discard));
                    return;
                }
                Map map = CaravanIncidentUtility.SetupCaravanAttackMap(caravan, enemies, sendLetterIfRelatedPawns: false);
                LordMaker.MakeNewLord(Faction.OfMechanoids, new LordJob_AssaultColony(Faction.OfMechanoids, canKidnap: false, canTimeoutOrFlee: false), map, enemies);
                l.MoveTo(map);
                Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.AmbushLabel".Translate(), "DepthRim.HuntedCrew.AmbushText".Translate(caravan.Name),
                    LetterDefOf.ThreatBig, enemies[0]);
                Find.TickManager.Notify_GeneratedPotentiallyHostileMap();
            }, "GeneratingMapForNewEncounter", doAsynchronously: false, null);
            return true;
        }

        /// <summary>
        /// 停在友善據點（§3.6.1）：生成據點的基地地圖（守軍由據點派系的地圖生成器負責），旅隊放進中央，機械空投。
        /// 不呼叫原版的「攻擊據點」流程：不影響關係、不發進入敵方基地的信件。
        /// </summary>
        public static bool TryShelter(HuntLock l, Settlement settlement, ScenPart_OrbitalHunters part, float points)
        {
            Caravan caravan = l.caravan;
            if (Faction.OfMechanoids == null || caravan == null || settlement == null)
            {
                return false;
            }
            LongEventHandler.QueueLongEvent(() =>
            {
                if (caravan.Destroyed || !caravan.Spawned || settlement.Destroyed)
                {
                    return;
                }
                // 先登記：據點地圖一生成，原版的攻陷判定就會把友善據點當成被玩家打下（見 Patch_SettlementDefeat_HuntRefuge）
                part.AddRefuge(settlement);
                Map map = GetOrGenerateMapUtility.GetOrGenerateMap(settlement.Tile, settlement.def);
                CaravanEnterMapUtility.Enter(caravan, map, CaravanEnterMode.Center, CaravanDropInventoryMode.DoNotDrop, draftColonists: false);
                l.MoveTo(map);
                Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.RefugeLabel".Translate(),
                    "DepthRim.HuntedCrew.RefugeText".Translate(caravan.Name, settlement.LabelCap, settlement.Faction.NameColored),
                    LetterDefOf.ThreatBig, settlement);
                HuntRaid.TryExecute(map, points, underwater: false);
            }, "GeneratingMap", doAsynchronously: false, null);
            return true;
        }

        /// <summary>機械攻陷了避難的據點：沒有站著的據點人形守軍，而且還有機械在場。</summary>
        public static bool OverrunByMechs(Map map, Faction faction)
        {
            bool defenders = map.mapPawns.SpawnedPawnsInFaction(faction).Any(p => p.RaceProps.Humanlike && !p.Dead && !p.Downed);
            bool mechs = Faction.OfMechanoids != null && map.mapPawns.SpawnedPawnsInFaction(Faction.OfMechanoids).Any(p => !p.Dead && !p.Downed);
            return !defenders && mechs;
        }

        /// <summary>
        /// 據點被機械摧毀（§3.6.1）：照原版換成廢墟，但信件不同、不記玩家襲擊、其他派系的好感不變；
        /// 只有據點派系對玩家扣 <see cref="GoodwillPenalty"/>。
        /// </summary>
        public static void DestroyedByMechs(Settlement settlement, ScenPart_OrbitalHunters part)
        {
            Map map = settlement.Map;
            Faction faction = settlement.Faction;
            DestroyedSettlement ruin = (DestroyedSettlement)WorldObjectMaker.MakeWorldObject(settlement.Tile.LayerDef.DestroyedSettlementWorldObjectDef);
            ruin.Tile = settlement.Tile;
            ruin.SetFaction(faction);
            Find.WorldObjects.Add(ruin);
            part.RemoveRefuge(settlement);
            int goodwill = faction.GoodwillWith(Faction.OfPlayer);
            Faction.OfPlayer.TryAffectGoodwillWith(faction, GoodwillPenalty, canSendMessage: true, canSendHostilityLetter: true, DepthRimDefOf.DepthRim_BroughtHuntersToSettlement);
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.RefugeDestroyedLabel".Translate(),
                "DepthRim.HuntedCrew.RefugeDestroyedText".Translate(settlement.LabelCap, faction.NameColored, (faction.GoodwillWith(Faction.OfPlayer) - goodwill).ToStringWithSign()),
                LetterDefOf.NegativeEvent, new GlobalTargetInfo(settlement.Tile), faction);
            if (map != null)
            {
                map.info.parent = ruin;
            }
            settlement.Destroy();
        }

        /// <summary>
        /// 耶和華之槍打中旅隊（§3.6）：每個 pawn 受到數處燒傷，馱獸的傷處較多；攜帶的物品有一部分燒毀；寄信列出損失。
        /// 回傳受影響的 pawn 數。
        /// </summary>
        public static int StrikeCaravan(Caravan caravan)
        {
            StringBuilder losses = new StringBuilder();
            int hit = 0;
            foreach (Pawn pawn in caravan.PawnsListForReading.ToList())
            {
                int burns = pawn.RaceProps.Humanlike ? Rand.RangeInclusive(2, 4) : Rand.RangeInclusive(3, 6);
                for (int i = 0; i < burns && !pawn.Dead; i++)
                {
                    pawn.TakeDamage(new DamageInfo(DamageDefOf.Burn, Rand.Range(6f, 14f)));
                }
                hit++;
                if (pawn.Dead)
                {
                    losses.AppendLine("  - " + "DepthRim.HuntedCrew.CaravanStrikeDied".Translate(pawn.LabelShortCap));
                }
                else if (pawn.Downed)
                {
                    losses.AppendLine("  - " + "DepthRim.HuntedCrew.CaravanStrikeDowned".Translate(pawn.LabelShortCap));
                }
            }
            foreach (Thing thing in CaravanInventoryUtility.AllInventoryItems(caravan).ToList())
            {
                if (thing.Destroyed || !Rand.Chance(0.25f))
                {
                    continue;
                }
                int lose = Mathf.Clamp(Mathf.RoundToInt(thing.stackCount * Rand.Range(0.5f, 1f)), 1, thing.stackCount);
                losses.AppendLine("  - " + "DepthRim.HuntedCrew.CaravanStrikeBurned".Translate(thing.LabelNoCount, lose));
                if (lose >= thing.stackCount)
                {
                    thing.Destroy();
                }
                else
                {
                    thing.SplitOff(lose).Destroy();
                }
            }
            string list = losses.Length > 0 ? losses.ToString().TrimEndNewlines() : "DepthRim.HuntedCrew.CaravanStrikeNoLoss".Translate().ToString();
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.CaravanStrikeLabel".Translate(), "DepthRim.HuntedCrew.CaravanStrikeText".Translate(caravan.Name, list),
                LetterDefOf.ThreatBig, caravan.Destroyed ? LookTargets.Invalid : new LookTargets(caravan));
            return hit;
        }
    }

    /// <summary>
    /// 原版的陷阱（§3.6.1）：友善據點的守軍不算玩家的威脅，所以地圖一生成，原版就判定據點被攻陷
    /// （變廢墟、記玩家襲擊、其他派系加好感）。追獵生成的避難據點改用自己的判定：只有被機械攻陷才算。
    /// </summary>
    [HarmonyPatch(typeof(SettlementDefeatUtility), nameof(SettlementDefeatUtility.CheckDefeated))]
    public static class Patch_SettlementDefeat_HuntRefuge
    {
        public static bool Prefix(Settlement factionBase)
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part == null || !part.IsRefuge(factionBase))
            {
                return true;
            }
            Map map = factionBase.Map;
            if (map != null && HuntRefuge.OverrunByMechs(map, factionBase.Faction))
            {
                HuntRefuge.DestroyedByMechs(factionBase, part);
            }
            return false;
        }
    }
}
