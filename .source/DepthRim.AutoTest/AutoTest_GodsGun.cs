using DepthRim;
using RimWorld;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// M4 耶和華之槍（設計稿 §5、§10 的驗證項目）：
    /// 鎖定淺海地圖永遠不打（三道檢查都驗）、海面鎖定滿 1 天後充能 6 小時擊發、冷卻 5 天、
    /// 倒數中鎖定等級達到上限的人離開就落空、倒數中存檔再讀檔照樣只打海面。
    /// 襲擊排到很後面，光束一出現就清掉，免得殖民者被燒死。
    /// </summary>
    public static partial class AutoTest
    {
        private const int Hour = GenDate.TicksPerHour;
        private static int savedGunFireTick = -1;

        private static int Beams(Map map) => map.listerThings.ThingsOfDef(ThingDefOf.PowerBeam).Count;

        private static int BeamsEverywhere() => Find.Maps.Sum(Beams);

        private static void ClearBeams()
        {
            foreach (Map map in Find.Maps)
            {
                foreach (Thing beam in map.listerThings.ThingsOfDef(ThingDefOf.PowerBeam).ToList())
                {
                    beam.Destroy();
                }
            }
        }

        /// <summary>不讓排好的機械襲擊在測試耶和華之槍時插進來。</summary>
        private static void HoldRaids(HuntLock l) => l.nextRaidTick = int.MaxValue / 2;

        /// <summary>逐 tick 跑，直到擊發（或出現光束）；擊發的那一刻馬上把光束清掉前先記下數量。</summary>
        private static int TickUntilFired(HuntLock l, int maxTicks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                Find.TickManager.DoSingleTick();
                int beams = BeamsEverywhere();
                if (beams > 0 || !l.GunCharging)
                {
                    return beams;
                }
            }
            return BeamsEverywhere();
        }

        private static HuntLock LockStartMap()
        {
            ScenPart_OrbitalHunters part = Hunters;
            Map start = StartMap_;
            foreach (Pawn p in Colonists.Where(p => p.MapHeld == start))
            {
                part.DebugSetTicksToLock(p, 0f);
            }
            part.UpdateLocks();
            HuntLock l = part.LockOf(start);
            if (l != null)
            {
                HoldRaids(l);
            }
            return l;
        }

        private static void RestoreStartLevels()
        {
            ScenPart_OrbitalHunters part = Hunters;
            foreach (Pawn p in Colonists)
            {
                part.DebugSetTicksToLock(p, 3f * Day);
            }
            part.UpdateLocks();
        }

        /// <summary>殘骸被鎖定（一名殖民者在上面、鎖定等級達到上限），襲擊延後。</summary>
        private static HuntLock LockWreck()
        {
            ScenPart_OrbitalHunters part = Hunters;
            Map wreck = EnsureWreckMap();
            exposedPawn = Colonists.FirstOrDefault(p => p.MapHeld == wreck) ?? Colonists.First();
            if (exposedPawn.MapHeld != wreck)
            {
                MovePawnTo(exposedPawn, wreck);
            }
            part.DebugSetTicksToLock(exposedPawn, 0f);
            part.UpdateLocks();
            HuntLock l = part.LockOf(wreck);
            if (l != null)
            {
                HoldRaids(l);
            }
            return l;
        }

        // ---------------------------------------------------------------- steps

        private static void GunNeverUnderwater()
        {
            Section("Jehovah's Gun never fires underwater");
            ScenPart_OrbitalHunters part = Hunters;
            Map start = StartMap_;
            Map wreck = EnsureWreckMap();
            Check(!GodsGun.CanTarget(start), "CanTarget refuses the shallow start map");
            Check(wreck != null && GodsGun.CanTarget(wreck), "CanTarget accepts the sea-surface wreck");
            Check(!GodsGun.CanTarget(null), "CanTarget refuses no map");

            HuntLock l = LockStartMap();
            Check(l != null && l.Underwater, "The start map is locked (shallows)");
            if (l == null)
            {
                return;
            }
            Check(l.nextGunTick - l.lockedTick == GenDate.TicksPerDay, "Jehovah's Gun is due 1 day after a lock", ((l.nextGunTick - l.lockedTick) / Day).ToString("0.00") + " d");
            // 1. 開始充能前：到期了也不排充能
            l.nextGunTick = Find.TickManager.TicksGame;
            TickFor(ScenPart_OrbitalHunters.Interval);
            Check(!l.GunCharging, "Check 1: an underwater lock never starts charging");
            string charging = "DepthRim.HuntedCrew.GunChargingLabel".Translate();
            Check(!Find.LetterStack.LettersListForReading.Any(x => x.Label == charging), "No charging letter for the underwater map");

            // 2. 倒數結束時：狀態對不上（例如舊存檔）也會重新判定而落空
            int missed = Find.LetterStack.LettersListForReading.Count(x => x.Label == "DepthRim.HuntedCrew.GunMissedLabel".Translate());
            l.gunFireTick = Find.TickManager.TicksGame + 1;
            TickFor(5);
            Check(!l.GunCharging && Beams(start) == 0, "Check 2: a stale countdown on an underwater map ends without a beam", Beams(start) + " beams");
            Check(Find.LetterStack.LettersListForReading.Count(x => x.Label == "DepthRim.HuntedCrew.GunMissedLabel".Translate()) == missed + 1, "It is reported as a miss");

            // 3. 生成光束之前：直接呼叫打擊也會拒絕並記警告
            int warningsBefore = warnings.Count;
            Check(GodsGun.Strike(start, part, 3, 600) == 0 && Beams(start) == 0, "Check 3: a direct strike on the underwater map spawns nothing");
            Check(warnings.Skip(warningsBefore).Any(w => w.Contains("Jehovah's Gun refused")), "Check 3 logs a warning");
            RestoreStartLevels();
            Check(part.Locks.Count == 0, "The start map is released again", part.Locks.Count.ToString());
        }

        private static void GunSurfaceStrike()
        {
            Section("Jehovah's Gun strikes the surface");
            ScenPart_OrbitalHunters part = Hunters;
            HuntLock l = LockWreck();
            Check(l != null && !l.Underwater, "The wreck is locked");
            if (l == null)
            {
                return;
            }
            l.nextGunTick = Find.TickManager.TicksGame;
            int letters = Find.LetterStack.LettersListForReading.Count;
            TickFor(2);
            Check(l.GunCharging, "Charging starts once due");
            int countdown = l.gunFireTick - Find.TickManager.TicksGame;
            Check(countdown >= 6 * Hour - 2 && countdown <= 6 * Hour, "Countdown is 6 hours", (countdown / (float)Hour).ToString("0.00") + " h");
            Check(Find.LetterStack.LettersListForReading.Skip(letters).Any(x => x.Label == "DepthRim.HuntedCrew.GunChargingLabel".Translate()), "A charging letter was sent");
            Alert_HuntedExposure alert = new Alert_HuntedExposure();
            alert.GetReport();
            string chargingLabel = "DepthRim.Alert.HuntedGunCharging".Translate("X").ToString().Split('X')[0];
            Check(alert.GetLabel().StartsWith(chargingLabel), "The alert shows the countdown", alert.GetLabel());
            Check(alert.GetExplanation().ToString().Contains("DepthRim.Alert.HuntedExposure.GunCharging".Translate("X").ToString().Split('X')[0]), "The alert explanation lists the countdown");

            int fireAt = l.gunFireTick;
            int beams = TickUntilFired(l, 6 * Hour + 10);
            if (beams == 0)
            {
                ReportDeadColonists();
            }
            int firedTick = Find.TickManager.TicksGame;
            Check(beams > 0 && Beams(l.map) == beams, "A power beam struck the wreck", beams + " beams");
            Check(firedTick >= fireAt && firedTick <= fireAt + 1, "It fired when the countdown ended", (firedTick - fireAt) + " ticks late");
            Thing beam = l.map.listerThings.ThingsOfDef(ThingDefOf.PowerBeam).FirstOrDefault();
            Check(beam != null && beam.Position.DistanceTo(exposedPawn.PositionHeld) <= 9f, "It struck near the exhausted colonist",
                beam != null ? beam.Position.DistanceTo(exposedPawn.PositionHeld).ToString("0.0") : "none");
            ClearBeams();
            Check(l.strikes == 1, "The strike was counted");
            Check(Find.LetterStack.LettersListForReading.Skip(letters).Any(x => x.Label == "DepthRim.HuntedCrew.GunStrikeLabel".Translate()), "A strike letter was sent");
            float cooldown = (l.nextGunTick - firedTick) / Day;
            Check(System.Math.Abs(cooldown - 5f) < 0.01f, "Cooldown is 5 days at sea", cooldown.ToString("0.00") + " d");
            Check(!l.GunCharging, "No longer charging after firing");
        }

        private static void GunMissWhenLeaving()
        {
            Section("Jehovah's Gun misses when the target leaves");
            ScenPart_OrbitalHunters part = Hunters;
            HuntLock l = LockWreck();
            if (l == null)
            {
                Check(false, "The wreck is locked");
                return;
            }
            part.StartGodsGun(l);
            Check(l.GunCharging, "Charging");
            int letters = Find.LetterStack.LettersListForReading.Count;
            // 撤回潛艇裡、回到深處開始恢復（這裡用把鎖定等級調低代表；達到上限的人留在淺海會讓那裡被鎖定）
            MovePawnTo(exposedPawn, StartMap_);
            part.DebugSetTicksToLock(exposedPawn, 3f * Day);
            part.UpdateLocks();
            Check(part.LockOf(EnsureWreckMap()) == null, "The wreck lock is released");
            Check(Find.LetterStack.LettersListForReading.Skip(letters).Any(x => x.Label == "DepthRim.HuntedCrew.GunMissedLabel".Translate()), "A miss letter was sent at once");
            TickFor(6 * Hour + 100);
            Check(BeamsEverywhere() == 0, "No beam anywhere after the countdown", BeamsEverywhere().ToString());
            Check(Colonists.Count == 3, "All three colonists are alive", Colonists.Count.ToString());
        }

        private static void GunSave()
        {
            Section("Jehovah's Gun countdown survives save and load");
            HuntLock wreckLock = LockWreck();
            HuntLock startLock = LockStartMap();
            if (wreckLock == null || startLock == null)
            {
                Check(false, "Both maps are locked", (wreckLock != null) + " / " + (startLock != null));
                return;
            }
            Hunters.StartGodsGun(wreckLock);
            savedGunFireTick = wreckLock.gunFireTick;
            Check(!startLock.GunCharging, "Only the surface lock is charging");
            phase = "saving";
            GameDataSaveLoader.SaveGame(SaveName + "_Gun");
            phase = "loading";
            GameDataSaveLoader.LoadGame(SaveName + "_Gun");
            wreckMap = null;
            exposedPawn = null;
            waitFrames = 60;
        }

        private static void GunLoaded()
        {
            phase = "Jehovah's Gun after load";
            ScenPart_OrbitalHunters part = Hunters;
            Map start = StartMap_;
            Map wreck = EnsureWreckMap();
            HuntLock wreckLock = part.LockOf(wreck);
            HuntLock startLock = part.LockOf(start);
            Check(wreckLock != null && wreckLock.GunCharging && wreckLock.gunFireTick == savedGunFireTick, "The countdown was saved and loaded",
                (wreckLock?.gunFireTick ?? -1) + " vs " + savedGunFireTick);
            Check(startLock != null && !startLock.GunCharging, "The underwater lock is still not charging");
            if (wreckLock == null || startLock == null)
            {
                return;
            }
            HoldRaids(wreckLock);
            HoldRaids(startLock);
            startLock.nextGunTick = Find.TickManager.TicksGame;
            int beams = TickUntilFired(wreckLock, 6 * Hour + 10);
            Check(beams > 0 && Beams(wreck) == beams, "After loading, the beam strikes the surface wreck", beams.ToString());
            Check(Beams(start) == 0 && !startLock.GunCharging, "and never the underwater start map");
            ClearBeams();
            exposedPawn = Colonists.FirstOrDefault(p => p.MapHeld == wreck);
            if (exposedPawn != null)
            {
                MovePawnTo(exposedPawn, start);
            }
            RestoreStartLevels();
            ClearMechs();
            Check(part.Locks.Count == 0, "Everything is released at the end", part.Locks.Count.ToString());
            Check(Colonists.Count == 3, "All three colonists are alive", Colonists.Count.ToString());
            ReportDeadColonists();
        }
    }
}
