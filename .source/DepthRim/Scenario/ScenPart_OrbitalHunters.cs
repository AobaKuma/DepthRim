using System.Collections.Generic;
using System.Text;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 劇本「深淵逃亡」（<c>DepthRim_HuntedCrew</c>）的核心部件。設計見 Docs/劇本_遠古機械獵殺_機制設計.md。
    ///
    /// <para>繼承原版奧德賽的 <see cref="ScenPart_PursuingMechanoids"/>：機巢的大腦核心被處理掉時，
    /// <c>CompCerebrexCore.DeactivateCore</c> 會找劇本裡第一個這種部件呼叫 <c>Notify_QuestCompleted</c>（設計稿 §2.1），
    /// 繼承它就能收到通知，不用 patch。原版的計時襲擊全部覆寫掉，不呼叫 base。</para>
    ///
    /// <para>M1：開局時在潛艇正上方的海面放一個平台殘骸地點（<see cref="DepthRimDefOf.DepthRim_WreckedPlatformSite"/>）。
    /// M2：每個殖民者的鎖定等級（§3.1–3.2）、鎖定等級將滿的信件、警報與檢視面板（§3.7）。
    /// M3：鎖定等級達到上限的殖民者所在的地圖被鎖定（<see cref="HuntLock"/>），之後機械襲擊陸續到來（§3.4、§4）。
    /// M4：水面以上被鎖定的地圖，滿 1 天後耶和華之槍充能、倒數 6 小時擊發（§5）。水下的地圖絕對不打（<see cref="GodsGun"/>）。
    /// 旅隊（M5）在之後的里程碑。</para>
    /// </summary>
    public class ScenPart_OrbitalHunters : ScenPart_PursuingMechanoids
    {
        private static readonly AccessTools.FieldRef<ScenPart_PursuingMechanoids, bool> QuestCompletedRef =
            AccessTools.FieldRefAccess<ScenPart_PursuingMechanoids, bool>("questCompleted");

        /// <summary>每次暴露的鎖定等級上限（天）。降回 0 後再次暴露時重擲（設計稿 §3.1）。</summary>
        public FloatRange lockDaysRange = new FloatRange(2f, 5f);

        /// <summary>開局時船員離鎖定等級上限還差幾天：剛從平台逃下來（設計稿 §6）。</summary>
        public FloatRange startDaysToLockRange = new FloatRange(2f, 3f);

        /// <summary>開局時是否在潛艇正上方的海面放平台殘骸。</summary>
        public bool spawnWreckedPlatform = true;

        private bool wreckPlaced;

        /// <summary>襲擊點數 = 原版威脅點數 × 這個倍率 × 遞增倍率（§4）。</summary>
        public float raidPointsFactor = 0.8f;

        /// <summary>每次襲擊後點數乘上這個倍率（§3.4）。</summary>
        public float raidPointsGrowth = 1.2f;

        /// <summary>遞增倍率的上限（M9）：鎖定很久時（例如路線 A 星艦啟動的 14 天）點數不會無限翻倍。1.2 倍成長時第 7 次襲擊起封頂。</summary>
        public float raidPointsGrowthMax = 3f;

        /// <summary>鎖定後第一次襲擊的延遲（小時）。</summary>
        public float firstRaidHours = 12f;

        /// <summary>之後每次襲擊的間隔（天）。</summary>
        public FloatRange raidIntervalDays = new FloatRange(1f, 2f);

        /// <summary>耶和華之槍：鎖定後幾天開始充能（§3.4）。</summary>
        public float godsGunDelayDays = 1f;

        /// <summary>耶和華之槍：充能倒數（小時，§5.2）。</summary>
        public float godsGunCountdownHours = 6f;

        /// <summary>耶和華之槍：同一地點打擊後的冷卻（天）；陸地乘上 <see cref="godsGunLandCooldownFactor"/>（§5.3）。</summary>
        public float godsGunCooldownDays = 5f;

        public float godsGunLandCooldownFactor = 0.5f;

        /// <summary>耶和華之槍：每次打擊的光束數與持續時間（tick）。</summary>
        public int godsGunBeams = 1;

        public int godsGunBeamTicks = 600;

        /// <summary>被鎖定的地圖與旅隊（§3.4、§3.6）。</summary>
        private List<HuntLock> locks = new List<HuntLock>();

        /// <summary>追獵襲擊生成地圖的友善據點（§3.6.1）：它們的攻陷判定改由 <see cref="Patch_SettlementDefeat_HuntRefuge"/> 處理。</summary>
        private List<Settlement> refuges = new List<Settlement>();

        /// <summary>結算間隔（比照原版機械追兵）。</summary>
        public const int Interval = 2500;

        /// <summary>鎖定等級離上限剩這麼多時發警告信（§3.7）。</summary>
        public const int WarnTicks = GenDate.TicksPerDay / 2;

        /// <summary>每個殖民者的鎖定等級（§8：狀態全部存在 ScenPart）。</summary>
        private Dictionary<Pawn, LockLevel> lockLevels = new Dictionary<Pawn, LockLevel>();

        private bool levelsStarted;

        /// <summary>讀的是 M7 以前的存檔（鎖定等級存成往下扣的「寬限」）：之後每個讀檔階段都用舊的標籤。</summary>
        private bool legacyGraceSave;

        /// <summary>遺跡資料已經解讀（§7、M6）：遺跡訊號不再出現，兩條路線的起點。</summary>
        private bool ruinDecoded;

        private int ruinDecodedTick = -1;

        /// <summary>路線 B：遺跡資料指向的墜毀機械船已經放到世界上（§7.2 第 1 點）。</summary>
        private bool crashSiteSpawned;

        /// <summary>路線 B：劇本的機巢任務已經生成（§7.2 第 3 點）。</summary>
        private bool mechhiveQuestGiven;

        /// <summary>機巢關閉後的收尾（清掉鎖定、寄信）已經做過。</summary>
        private bool huntEndHandled;

        // 存檔用
        private List<Pawn> tmpPawns;
        private List<LockLevel> tmpRecords;

        /// <summary>目前劇本裡的這個部件（沒有時為 null）。之後的所有追獵邏輯都在它不是 null 時才做事。</summary>
        public static ScenPart_OrbitalHunters Current => Find.Scenario?.AllParts.OfType<ScenPart_OrbitalHunters>().FirstOrDefault();

        /// <summary>機巢的大腦核心已經被摧毀或拿來用（設計稿 §7.2）：之後追獵系統全部停用。</summary>
        public bool HuntEnded => QuestCompletedRef(this);

        // 原版機械追兵的計時襲擊、警報與危險音樂全部關掉（不呼叫 base）
        public override bool OverrideDangerMusic => false;

        public override void Tick()
        {
            if (HuntEnded)
            {
                if (!huntEndHandled)
                {
                    EndHunt();
                }
                return;
            }
            if (!levelsStarted)
            {
                StartLevels();
            }
            if (Find.TickManager.TicksGame % Interval == 0)
            {
                Evaluate(Interval);
            }
            TickLocks();
        }

        // ---------------------------------------------------------------- lock level (§3.1–3.2)

        public float RollMaxTicks() => lockDaysRange.RandomInRange * GenDate.TicksPerDay;

        /// <summary>開局：船員剛從平台逃下來，鎖定等級離上限只差 2～3 天、但一定大於 0（§6）。整隊共用一次擲骰。</summary>
        private void StartLevels()
        {
            levelsStarted = true;
            float left = startDaysToLockRange.RandomInRange * GenDate.TicksPerDay;
            // 上限擲得比剩下的天數還短時，開局鎖定等級會是 0（像沒暴露過一樣）：上限至少比剩下的多一天，不超過擲骰範圍
            float max = Mathf.Max(RollMaxTicks(), Mathf.Min(left + GenDate.TicksPerDay, lockDaysRange.max * GenDate.TicksPerDay));
            left = Mathf.Min(max, left);
            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
            {
                if (ExposureUtility.Counts(pawn) && !lockLevels.ContainsKey(pawn))
                {
                    lockLevels[pawn] = new LockLevel { maxTicks = max, levelTicks = max - left };
                }
            }
        }

        /// <summary>這個殖民者的鎖定等級；沒有記錄時建立一個 0 的（之後加入的殖民者）。不算殖民者時為 null。</summary>
        public LockLevel LockLevelOf(Pawn pawn)
        {
            if (!ExposureUtility.Counts(pawn))
            {
                return null;
            }
            if (!lockLevels.TryGetValue(pawn, out LockLevel record))
            {
                record = LockLevel.Cleared(RollMaxTicks());
                lockLevels[pawn] = record;
            }
            return record;
        }

        /// <summary>結算一次：每個殖民者依所在地點上升、下降或暫停。同一地點需要重擲的人共用一次擲骰（§3.1）。</summary>
        public void Evaluate(int ticks)
        {
            Dictionary<object, float> rolls = new Dictionary<object, float>();
            Dictionary<object, List<Pawn>> warn = new Dictionary<object, List<Pawn>>();
            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
            {
                LockLevel record = LockLevelOf(pawn);
                if (record == null)
                {
                    continue;
                }
                ExposureKind kind = ExposureUtility.ForPawn(pawn, out object location);
                object key = location ?? pawn;
                record.Apply(kind, ticks, () =>
                {
                    if (!rolls.TryGetValue(key, out float roll))
                    {
                        roll = RollMaxTicks();
                        rolls[key] = roll;
                    }
                    return roll;
                });
                if (ExposureUtility.Drains(kind) && !record.warned && !record.Maxed && record.TicksToMax <= WarnTicks)
                {
                    record.warned = true;
                    if (!warn.TryGetValue(key, out List<Pawn> list))
                    {
                        warn[key] = list = new List<Pawn>();
                    }
                    list.Add(pawn);
                }
            }
            foreach (KeyValuePair<object, List<Pawn>> entry in warn)
            {
                SendLockWarning(entry.Key, entry.Value);
            }
            Cleanup();
            UpdateLocks();
        }

        // ---------------------------------------------------------------- ruin signal (§7, M6)

        public bool RuinDecoded => ruinDecoded;

        public int RuinDecodedTick => ruinDecodedTick;

        /// <summary>
        /// 解讀從遺跡帶回的資料：之後的路線 A（海底星艦，M8）與路線 B（奧德賽機巢，M7）從這裡開始。
        /// 奧德賽沒啟用時只提路線 A。
        /// </summary>
        public void DecodeRuin(Pawn decoder)
        {
            if (ruinDecoded)
            {
                return;
            }
            ruinDecoded = true;
            ruinDecodedTick = Find.TickManager.TicksGame;
            string who = decoder?.LabelShortCap ?? Faction.OfPlayer.Name;
            TaggedString text = ModsConfig.OdysseyActive
                ? "DepthRim.HuntedCrew.RuinDecodedText".Translate(who)
                : "DepthRim.HuntedCrew.RuinDecodedTextNoOdyssey".Translate(who);
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.RuinDecodedLabel".Translate(), text, LetterDefOf.PositiveEvent, decoder);
            PlanetTile near = WorldComponent_OceanLandmarks.OceanCenter(decoder?.MapHeld?.Parent);
            if (!near.Valid)
            {
                near = Find.Maps.Where(m => m.IsPlayerHome).Select(m => WorldComponent_OceanLandmarks.OceanCenter(m.Parent)).FirstOrDefault(t => t.Valid);
            }
            if (!near.Valid)
            {
                near = SeabedStarship.PlayerOceanTile();
            }
            // 路線 A（M8）：遺跡資料直接觸發海底星艦的終局任務（終局設計稿 §8）
            SeabedStarship.TryGiveQuest(near);
            if (ModsConfig.OdysseyActive)
            {
                SpawnCrashSite(near);
            }
        }

        /// <summary>路線 A：星艦的反應爐啟動期間，追獵襲擊的間隔（天，終局設計稿 §8）。</summary>
        public FloatRange starshipRaidIntervalDays = new FloatRange(0.5f, 1f);

        public bool CrashSiteSpawned => crashSiteSpawned;

        public bool MechhiveQuestGiven => mechhiveQuestGiven;

        public const string CrashLandmarkDefName = "DR_Landmark_CrashedMechShip";

        /// <summary>
        /// 路線 B 第 1 點：在 <paramref name="near"/> 附近（5～30 格）的淺海放墜毀的機械船，寄信標出位置。
        /// 找不到淺海時放寬到任何可航行的海洋格。回傳放好的地點。
        /// </summary>
        public WorldObject SpawnCrashSite(PlanetTile near)
        {
            OceanLandmarkDef def = DefDatabase<OceanLandmarkDef>.GetNamedSilentFail(CrashLandmarkDefName);
            if (def == null || crashSiteSpawned || !near.Valid)
            {
                return null;
            }
            List<PlanetTile> tiles = WorldComponent_OceanLandmarks.CandidateTiles(near, 30f);
            Vector3 at = Fortified.MissileWorldUtility.TileCenter(near);
            List<PlanetTile> far = tiles.Where(t => Fortified.MissileWorldUtility.SurfaceTilesBetween(at, Fortified.MissileWorldUtility.TileCenter(t)) >= 5f).ToList();
            PlanetTile tile = far.Where(t => WorldObject_Submarine.SeafloorAt(t) == DepthTier.Shallow).RandomElementWithFallback(PlanetTile.Invalid);
            if (!tile.Valid)
            {
                tile = far.Concat(tiles).RandomElementWithFallback(PlanetTile.Invalid);
            }
            if (!tile.Valid)
            {
                Log.Warning("[DepthRim] Hunted crew: no ocean tile for the crashed mechanoid ship near " + near);
                return null;
            }
            crashSiteSpawned = true;
            WorldObject site = WorldComponent_OceanLandmarks.Spawn(def, tile);
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.CrashSiteLabel".Translate(), "DepthRim.HuntedCrew.CrashSiteText".Translate(), LetterDefOf.PositiveEvent, site);
            return site;
        }

        /// <summary>路線 B 第 3 點：檢查了重力引擎，就生成劇本的機巢任務（只一次）。</summary>
        public void Notify_GravEngineInspected()
        {
            if (mechhiveQuestGiven || HuntEnded || !ModsConfig.OdysseyActive)
            {
                return;
            }
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("DepthRim_HuntedCrew_Mechhive");
            if (def == null)
            {
                return;
            }
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, StorytellerUtility.DefaultThreatPointsNow(Find.World));
            mechhiveQuestGiven = quest != null;
            if (quest == null)
            {
                Log.Warning("[DepthRim] Hunted crew: could not generate the mechhive quest.");
            }
        }

        /// <summary>
        /// 機巢的大腦核心被摧毀或拿來用（§7.2 第 5 點）：鎖定等級、鎖定與耶和華之槍全部停用，排好的追獵襲擊與倒數取消，寄一封信。
        /// 原版的結局字幕由 <c>CompCerebrexCore</c> 自己播，遊戲照常繼續。
        /// </summary>
        private void EndHunt()
        {
            huntEndHandled = true;
            int charging = locks.Count(l => l.GunCharging);
            locks.Clear();
            refuges.Clear();
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.HuntEndedLabel".Translate(),
                (charging > 0 ? "DepthRim.HuntedCrew.HuntEndedTextGun" : "DepthRim.HuntedCrew.HuntEndedText").Translate(), LetterDefOf.PositiveEvent);
        }

        public bool HuntEndHandled => huntEndHandled;

        // ---------------------------------------------------------------- locks (§3.4)

        public IReadOnlyList<HuntLock> Locks => locks;

        public HuntLock LockOf(Map map) => map == null ? null : locks.FirstOrDefault(l => l.map == map && l.caravan == null);

        public HuntLock LockOf(Caravan caravan) => caravan == null ? null : locks.FirstOrDefault(l => l.caravan == caravan);

        public HuntLock LockOf(object location) => location is Caravan c ? LockOf(c) : LockOf(location as Map);

        public bool IsLocked(Map map) => LockOf(map) != null;

        public bool IsLocked(Caravan caravan) => LockOf(caravan) != null;

        public IReadOnlyList<Settlement> Refuges => refuges;

        public bool IsRefuge(Settlement s) => s != null && refuges.Contains(s);

        public void AddRefuge(Settlement s)
        {
            if (!refuges.Contains(s))
            {
                refuges.Add(s);
            }
        }

        public void RemoveRefuge(Settlement s) => refuges.Remove(s);

        /// <summary>
        /// 鎖定等級達到上限、而且還待在軌道看得到的地點（地圖或旅隊；淺海也算，見 <see cref="ExposureUtility.HoldsLock"/>）的殖民者，
        /// 讓那個地點被鎖定；這種殖民者全部離開後解除（§3.1、§3.4）。
        /// 地點上沒有殖民者時不會被鎖定（§3.2）。旅隊的鎖定跟著人走（§3.6）：旅隊進入地圖、併隊時，鎖定轉到他們現在的地點，排程不變。
        /// </summary>
        public void UpdateLocks()
        {
            Dictionary<object, List<Pawn>> hunted = new Dictionary<object, List<Pawn>>();
            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
            {
                if (!lockLevels.TryGetValue(pawn, out LockLevel record) || !record.Maxed || !ExposureUtility.Counts(pawn))
                {
                    continue;
                }
                ExposureKind kind = ExposureUtility.ForPawn(pawn, out object location);
                if (ExposureUtility.HoldsLock(kind) && (location is Map || location is Caravan))
                {
                    if (!hunted.TryGetValue(location, out List<Pawn> list))
                    {
                        hunted[location] = list = new List<Pawn>();
                    }
                    list.Add(pawn);
                }
            }
            for (int i = locks.Count - 1; i >= 0; i--)
            {
                HuntLock l = locks[i];
                if (l.caravan != null && !hunted.ContainsKey(l.caravan))
                {
                    // 旅隊不見了（進入地圖、併隊）或解散：鎖定跟著原本被鎖定的人走
                    object moved = l.hunted.Select(p => hunted.FirstOrDefault(e => e.Value.Contains(p)).Key).FirstOrDefault(loc => loc != null && LockOf(loc) == null);
                    if (moved is Map m)
                    {
                        l.MoveTo(m);
                    }
                    else if (moved is Caravan c)
                    {
                        l.caravan = c;
                    }
                }
                if (!l.Valid)
                {
                    locks.RemoveAt(i);
                    if (l.GunCharging)
                    {
                        SendGunMissed(null);
                    }
                }
                else if (!hunted.ContainsKey(l.Location))
                {
                    locks.RemoveAt(i);
                    if (l.GunCharging)
                    {
                        SendGunMissed(l);
                    }
                    Messages.Message("DepthRim.HuntedCrew.Unlocked".Translate(l.Label), l.LookTargets, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    l.hunted = hunted[l.Location];
                }
            }
            foreach (KeyValuePair<object, List<Pawn>> e in hunted)
            {
                if (LockOf(e.Key) == null)
                {
                    Lock(e.Key, e.Value);
                }
            }
            refuges.RemoveAll(r => r == null || r.Destroyed || !r.HasMap);
        }

        private void Lock(object location, List<Pawn> pawns)
        {
            int now = Find.TickManager.TicksGame;
            HuntLock l = new HuntLock
            {
                map = location as Map,
                caravan = location as Caravan,
                hunted = pawns,
                lockedTick = now,
                nextRaidTick = now + Mathf.RoundToInt(firstRaidHours * GenDate.TicksPerHour),
                nextGunTick = now + Mathf.RoundToInt(godsGunDelayDays * GenDate.TicksPerDay),
            };
            locks.Add(l);
            TaggedString text = l.caravan != null ? "DepthRim.HuntedCrew.LockedTextCaravan".Translate(l.Label)
                : l.Underwater ? "DepthRim.HuntedCrew.LockedTextUnderwater".Translate(l.Label) : "DepthRim.HuntedCrew.LockedText".Translate(l.Label);
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.LockedLabel".Translate(), text, LetterDefOf.ThreatSmall, l.LookTargets);
        }

        /// <summary>耶和華之槍打不打得到這個地點：旅隊一定在地表上；地圖看 <see cref="GodsGun.CanTarget"/>。</summary>
        public static bool GunCanTarget(HuntLock l) => l.caravan != null ? l.Valid : GodsGun.CanTarget(l.map);

        private void TickLocks()
        {
            int now = Find.TickManager.TicksGame;
            for (int i = 0; i < locks.Count; i++)
            {
                HuntLock l = locks[i];
                if (!l.Valid)
                {
                    continue;
                }
                if (now >= l.nextRaidTick)
                {
                    RunRaid(l);
                }
                if (l.GunCharging)
                {
                    if (now >= l.gunFireTick)
                    {
                        FireGodsGun(l);
                    }
                }
                else if (now >= l.nextGunTick && GunCanTarget(l))
                {
                    // 第一道檢查：水下的地圖不排充能（之後上浮了才會開始）
                    StartGodsGun(l);
                }
            }
        }

        // ---------------------------------------------------------------- Jehovah's Gun (§5)

        /// <summary>鎖定等級達到上限、還待在這張地圖上的殖民者（耶和華之槍瞄準他們）。</summary>
        public IEnumerable<Pawn> HuntedColonistsOn(Map map)
        {
            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
            {
                if (pawn.MapHeld == map && lockLevels.TryGetValue(pawn, out LockLevel r) && r.Maxed && ExposureUtility.Counts(pawn))
                {
                    yield return pawn;
                }
            }
        }

        /// <summary>鎖定等級達到上限、還在這個鎖定地點的殖民者。</summary>
        public IEnumerable<Pawn> HuntedColonistsAt(HuntLock l)
        {
            if (l.caravan == null)
            {
                return HuntedColonistsOn(l.map);
            }
            return l.caravan.PawnsListForReading.Where(p => p.IsColonist && lockLevels.TryGetValue(p, out LockLevel r) && r.Maxed && ExposureUtility.Counts(p));
        }

        public void StartGodsGun(HuntLock l)
        {
            l.gunFireTick = Find.TickManager.TicksGame + Mathf.RoundToInt(godsGunCountdownHours * GenDate.TicksPerHour);
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.GunChargingLabel".Translate(),
                "DepthRim.HuntedCrew.GunChargingText".Translate(l.Label, godsGunCountdownHours.ToString("0.#")),
                LetterDefOf.ThreatBig, l.caravan != null ? l.LookTargets : new LookTargets(HuntedColonistsOn(l.map)));
        }

        /// <summary>
        /// 倒數結束（第二道檢查）：地圖還在水面以上、上面還有鎖定等級達到上限的殖民者，才打；否則落空。
        /// 不管打沒打，都進入冷卻。
        /// </summary>
        public void FireGodsGun(HuntLock l)
        {
            int now = Find.TickManager.TicksGame;
            l.gunFireTick = -1;
            bool land = l.caravan != null || ExposureUtility.ForMap(l.map) == ExposureKind.Land;
            float cooldown = godsGunCooldownDays * (land ? godsGunLandCooldownFactor : 1f);
            l.nextGunTick = now + Mathf.RoundToInt(cooldown * GenDate.TicksPerDay);
            if (!GunCanTarget(l) || !HuntedColonistsAt(l).Any())
            {
                SendGunMissed(l);
                return;
            }
            if (l.caravan != null)
            {
                // 旅隊：不生成地圖，直接結算（§3.6）
                HuntRefuge.StrikeCaravan(l.caravan);
                l.strikes++;
                return;
            }
            if (GodsGun.Strike(l.map, this, godsGunBeams, godsGunBeamTicks) == 0)
            {
                SendGunMissed(l);
                return;
            }
            l.strikes++;
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.GunStrikeLabel".Translate(),
                "DepthRim.HuntedCrew.GunStrikeText".Translate(l.Label, cooldown.ToString("0.#")),
                LetterDefOf.ThreatBig, new LookTargets(l.map.listerThings.ThingsOfDef(ThingDefOf.PowerBeam)));
        }

        private static void SendGunMissed(HuntLock l)
        {
            string place = l != null && l.Valid ? l.Label : "DepthRim.HuntedCrew.GunMissedNowhere".Translate().ToString();
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.GunMissedLabel".Translate(), "DepthRim.HuntedCrew.GunMissedText".Translate(place),
                LetterDefOf.PositiveEvent);
        }

        public float RaidPoints(HuntLock l)
        {
            return StorytellerUtility.DefaultThreatPointsNow(l.Target) * raidPointsFactor * RaidGrowth(l.raids);
        }

        /// <summary>第 <paramref name="raids"/> 次襲擊之後的遞增倍率（有上限）。</summary>
        public float RaidGrowth(int raids)
        {
            return Mathf.Min(raidPointsGrowthMax, Mathf.Pow(raidPointsGrowth, raids));
        }

        /// <summary>送一次機械襲擊，排下一次（§3.4）。失敗時一小時後再試。</summary>
        public bool RunRaid(HuntLock l)
        {
            int now = Find.TickManager.TicksGame;
            float points = RaidPoints(l);
            bool sent;
            if (l.caravan != null)
            {
                // 旅隊（§3.6）：停在友善據點就躲進據點，否則野外伏擊。兩者都在長事件裡生成地圖，之後鎖定轉到那張地圖
                Settlement refuge = HuntRefuge.RefugeAt(l.caravan);
                sent = refuge != null ? HuntRefuge.TryShelter(l, refuge, this, points) : HuntRefuge.TryAmbush(l, points);
            }
            else
            {
                sent = HuntRaid.TryExecute(l.map, points, l.Underwater);
            }
            if (!sent)
            {
                Log.Warning($"[DepthRim] Hunted crew: mechanoid raid on {l.Label} failed ({points:0} points); retrying in an hour.");
                l.nextRaidTick = now + GenDate.TicksPerHour;
                return false;
            }
            l.lastRaidPoints = points;
            l.raids++;
            FloatRange interval = SeabedStarship.SiteOf(l.map)?.StartingUp == true ? starshipRaidIntervalDays : raidIntervalDays;
            l.nextRaidTick = now + Mathf.RoundToInt(interval.RandomInRange * GenDate.TicksPerDay);
            return true;
        }

        private static void SendLockWarning(object location, List<Pawn> pawns)
        {
            string names = pawns.Select(p => p.LabelShortCap).ToCommaList(useAnd: true);
            Find.LetterStack.ReceiveLetter("DepthRim.HuntedCrew.LockWarningLabel".Translate(),
                "DepthRim.HuntedCrew.LockWarningText".Translate(names, ExposureUtility.LocationLabel(location)),
                LetterDefOf.ThreatSmall, new LookTargets(pawns.Where(p => p.SpawnedOrAnyParentSpawned || p.GetCaravan() != null)));
        }

        /// <summary>清掉已死亡、已離開玩家派系或已被銷毀的 pawn（§8）。</summary>
        private void Cleanup()
        {
            lockLevels.RemoveAll(e => e.Key == null || e.Key.Dead || e.Key.Destroyed || e.Key.Faction != Faction.OfPlayer);
        }

        /// <summary>一個在軌道視線下的地點（地圖或旅隊）：鎖定等級正在上升，或有人帶著已滿的鎖定等級待著。給警報與檢視面板用。</summary>
        public class ExposedSite
        {
            public object location;
            public List<Pawn> pawns = new List<Pawn>();
            public int exposedTicks;
            public bool maxed;
            public bool warned;
            public bool locked;
            public int gunFireTick = -1;
            public ExposureKind kind;
        }

        /// <summary>現在所有在軌道視線下的地點（依殖民者目前的位置即時計算）。</summary>
        public List<ExposedSite> ExposedSites()
        {
            Dictionary<object, ExposedSite> sites = new Dictionary<object, ExposedSite>();
            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
            {
                if (!ExposureUtility.Counts(pawn))
                {
                    continue;
                }
                ExposureKind kind = ExposureUtility.ForPawn(pawn, out object location);
                lockLevels.TryGetValue(pawn, out LockLevel record);
                if (location == null || !(ExposureUtility.Drains(kind) || (ExposureUtility.HoldsLock(kind) && record != null && record.Maxed)))
                {
                    continue;
                }
                if (!sites.TryGetValue(location, out ExposedSite site))
                {
                    sites[location] = site = new ExposedSite { location = location, kind = kind };
                }
                site.pawns.Add(pawn);
                if (record != null)
                {
                    site.exposedTicks = Mathf.Max(site.exposedTicks, record.exposedTicks);
                    site.maxed |= record.Maxed;
                    site.warned |= record.warned;
                }
            }
            foreach (ExposedSite site in sites.Values)
            {
                HuntLock l = LockOf(site.location);
                site.locked = l != null;
                site.gunFireTick = l?.gunFireTick ?? -1;
            }
            return sites.Values.ToList();
        }

        /// <summary>殖民者檢視面板的一行（§3.7）：只說上升中、下降中或暫停，不顯示數字。</summary>
        public string LockLevelInspectLine(Pawn pawn)
        {
            if (!lockLevels.TryGetValue(pawn, out LockLevel record) || !ExposureUtility.Counts(pawn))
            {
                return null;
            }
            ExposureKind kind = ExposureUtility.ForPawn(pawn, out _);
            string state;
            if (ExposureUtility.Drains(kind) || (ExposureUtility.HoldsLock(kind) && record.Maxed))
            {
                state = record.Maxed ? "DepthRim.HuntedCrew.LockLevelMaxed".Translate().ToString()
                    : "DepthRim.HuntedCrew.LockLevelRising".Translate(record.exposedTicks.ToStringTicksToDays("0.#")).ToString();
            }
            else if (kind == ExposureKind.Recovering)
            {
                state = record.cleared ? "DepthRim.HuntedCrew.LockLevelCleared".Translate().ToString() : "DepthRim.HuntedCrew.LockLevelFalling".Translate().ToString();
            }
            else
            {
                state = "DepthRim.HuntedCrew.LockLevelPaused".Translate().ToString();
            }
            return "DepthRim.HuntedCrew.LockLevelLine".Translate(state);
        }

        /// <summary>dev：把鎖定等級設成離上限還差 <paramref name="ticksToMax"/> 個 tick（0 = 立刻達到上限）。</summary>
        public void DebugSetTicksToLock(Pawn pawn, float ticksToMax)
        {
            LockLevel record = LockLevelOf(pawn);
            if (record == null)
            {
                return;
            }
            float ticks = ticksToMax;
            record.cleared = false;
            record.maxTicks = Mathf.Max(record.maxTicks, ticks);
            record.levelTicks = record.maxTicks - Mathf.Clamp(ticks, 0f, record.maxTicks);
            if (ticks > WarnTicks)
            {
                record.warned = false;
            }
        }

        public override void PostWorldGenerate()
        {
            wreckPlaced = false;
        }

        public override void PostMapGenerate(Map map)
        {
        }

        public override void PostGravshipLanded(Map map)
        {
        }

        public override IEnumerable<Alert> GetAlerts()
        {
            yield break;
        }

        public override void PostGameStart()
        {
            if (spawnWreckedPlatform && !wreckPlaced)
            {
                wreckPlaced = true;
                TryPlaceWreckedPlatform();
            }
            if (!levelsStarted)
            {
                StartLevels();
            }
        }

        /// <summary>在開局地圖（海洋層）正上方的地表海面放平台殘骸地點。地圖要等玩家上浮到那裡才生成。</summary>
        private void TryPlaceWreckedPlatform()
        {
            Map start = Find.Maps.FirstOrDefault(m => m.IsPlayerHome && OceanRouting.IsOcean(m.Tile));
            if (start == null)
            {
                Log.Warning("[DepthRim] Hunted crew: no ocean start map; wrecked platform not placed.");
                return;
            }
            PlanetTile above = OceanWorldView.TileAbove(start.Tile);
            if (!above.Valid || above.Tile == null || !above.Tile.WaterCovered || Find.WorldObjects.AnyMapParentAt(above))
            {
                Log.Warning($"[DepthRim] Hunted crew: tile above the start ({above}) is not free open sea; wrecked platform not placed.");
                return;
            }
            MapParent site = (MapParent)WorldObjectMaker.MakeWorldObject(DepthRimDefOf.DepthRim_WreckedPlatformSite);
            site.Tile = above;
            site.SetFaction(Faction.OfPlayer);
            Find.WorldObjects.Add(site);
        }

        public override void ExposeData()
        {
            // base 存原版機械追兵的欄位（計時表是空的）與機巢的關閉旗標 questCompleted
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                legacyGraceSave = false;
                // 上次結算之後被銷毀的人存不了參考，讀檔時會變成 null 鍵
                Cleanup();
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // M7 以前的存檔：鎖定等級叫「寬限」，存的標籤不同
                legacyGraceSave = Scribe.loader.curXmlParent?["lockLevels"] == null && Scribe.loader.curXmlParent?["grace"] != null;
            }
            Scribe_Values.Look(ref lockDaysRange, legacyGraceSave ? "graceDaysRange" : "lockDaysRange", new FloatRange(2f, 5f));
            Scribe_Values.Look(ref startDaysToLockRange, legacyGraceSave ? "startGraceDaysRange" : "startDaysToLockRange", new FloatRange(2f, 3f));
            Scribe_Values.Look(ref spawnWreckedPlatform, "spawnWreckedPlatform", true);
            Scribe_Values.Look(ref wreckPlaced, "wreckPlaced", false);
            Scribe_Values.Look(ref levelsStarted, legacyGraceSave ? "graceStarted" : "levelsStarted", false);
            Scribe_Values.Look(ref ruinDecoded, "ruinDecoded", false);
            Scribe_Values.Look(ref ruinDecodedTick, "ruinDecodedTick", -1);
            Scribe_Values.Look(ref crashSiteSpawned, "crashSiteSpawned", false);
            Scribe_Values.Look(ref mechhiveQuestGiven, "mechhiveQuestGiven", false);
            Scribe_Values.Look(ref huntEndHandled, "huntEndHandled", false);
            Scribe_Values.Look(ref raidPointsFactor, "raidPointsFactor", 0.8f);
            Scribe_Values.Look(ref raidPointsGrowth, "raidPointsGrowth", 1.2f);
            Scribe_Values.Look(ref raidPointsGrowthMax, "raidPointsGrowthMax", 3f);
            Scribe_Values.Look(ref firstRaidHours, "firstRaidHours", 12f);
            Scribe_Values.Look(ref raidIntervalDays, "raidIntervalDays", new FloatRange(1f, 2f));
            Scribe_Values.Look(ref starshipRaidIntervalDays, "starshipRaidIntervalDays", new FloatRange(0.5f, 1f));
            Scribe_Values.Look(ref godsGunDelayDays, "godsGunDelayDays", 1f);
            Scribe_Values.Look(ref godsGunCountdownHours, "godsGunCountdownHours", 6f);
            Scribe_Values.Look(ref godsGunCooldownDays, "godsGunCooldownDays", 5f);
            Scribe_Values.Look(ref godsGunLandCooldownFactor, "godsGunLandCooldownFactor", 0.5f);
            Scribe_Values.Look(ref godsGunBeams, "godsGunBeams", 1);
            Scribe_Values.Look(ref godsGunBeamTicks, "godsGunBeamTicks", 600);
            Scribe_Collections.Look(ref lockLevels, legacyGraceSave ? "grace" : "lockLevels", LookMode.Reference, LookMode.Deep, ref tmpPawns, ref tmpRecords);
            Scribe_Collections.Look(ref locks, "locks", LookMode.Deep);
            Scribe_Collections.Look(ref refuges, "refuges", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                lockLevels ??= new Dictionary<Pawn, LockLevel>();
                lockLevels.RemoveAll(e => e.Key == null || e.Value == null);
                legacyGraceSave = false;
                locks ??= new List<HuntLock>();
                locks.RemoveAll(l => l == null || (l.map == null && l.caravan == null));
                refuges ??= new List<Settlement>();
                refuges.RemoveAll(r => r == null);
            }
        }

        public override string Summary(Scenario scen)
        {
            return "DepthRim.HuntedCrew.Summary".Translate(lockDaysRange.min.ToString("0.#"), lockDaysRange.max.ToString("0.#"));
        }

        public override void DoEditInterface(Listing_ScenEdit listing)
        {
            Rect rect = listing.GetScenPartRect(this, ScenPart.RowHeight);
            Widgets.FloatRange(rect, listing.CurHeight.GetHashCode(), ref lockDaysRange, 0.5f, 15f, "DepthRim.HuntedCrew.LockDays", ToStringStyle.FloatOne);
        }

        public override int GetHashCode()
        {
            return base.GetHashCode() ^ lockDaysRange.GetHashCode();
        }
    }
}
