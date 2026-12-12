using DepthRim;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI.Group;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// M3 鎖定與機械襲擊（設計稿 §3.4、§4）：鎖定等級達到上限的人所在的地圖被鎖定、6 小時後第一次襲擊、點數遞增、
    /// 海面用原版空投、淺海用下沉的機械艙（機械不溺水）、達到上限的人離開後解除並取消之後的襲擊。
    /// 每次襲擊檢查完就把機械清掉，免得後面的步驟死人。
    /// </summary>
    public static partial class AutoTest
    {
        private static Map lockedSurface;

        private static readonly List<string> startingCrew = new List<string>();

        /// <summary>開局的殖民者不再算殖民者時，寫出他現在的狀態（死亡、被銷毀、換了派系、倒地、精神崩潰、在哪裡）。</summary>
        private static void ReportMissingCrew()
        {
            if (startingCrew.Count == 0)
            {
                return;
            }
            List<Pawn> all = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Concat(Find.WorldPawns.AllPawnsAliveOrDead).Distinct().ToList();
            foreach (string id in startingCrew)
            {
                Pawn p = all.FirstOrDefault(x => x.ThingID == id);
                if (p != null && ExposureUtility.Counts(p))
                {
                    continue;
                }
                if (p == null)
                {
                    Info("Missing colonist " + id + ": not found anywhere (destroyed and discarded)");
                    continue;
                }
                Thing held = p.Dead ? (Thing)p.Corpse : p;
                Map map = held?.MapHeld;
                Info("Missing colonist " + p.LabelShort + ": dead " + p.Dead + ", destroyed " + p.Destroyed + ", faction " + p.Faction?.Name + ", downed " + p.Downed
                    + ", mental " + p.MentalStateDef?.defName + ", holder " + p.ParentHolder?.GetType().Name
                    + (map != null ? ", at " + held.PositionHeld + " on " + map.Parent?.LabelCap + " terrain " + held.PositionHeld.GetTerrain(map).defName : "")
                    + ", hediffs " + p.health.hediffSet.hediffs.Select(h => h.def.defName + (h.Part != null ? "(" + h.Part.Label + ")" : "")).ToCommaList());
            }
        }

        /// <summary>死掉的殖民者：死因（傷病）、地點、地形。</summary>
        private static void ReportDeadColonists()
        {
            ReportMissingCrew();
            foreach (Pawn p in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Where(p => p.Dead && p.Faction == Faction.OfPlayer && p.RaceProps.Humanlike))
            {
                Corpse c = p.Corpse;
                Info("Dead colonist " + p.LabelShort + ": " + p.health.hediffSet.hediffs.Select(h => h.LabelCap + (h.Part != null ? "(" + h.Part.Label + ")" : "")).ToCommaList()
                    + (c != null && c.Spawned ? " at " + c.Position + " on " + c.Map.Parent?.LabelCap + ", terrain " + c.Position.GetTerrain(c.Map).defName : "")
                    + (c != null ? ", dead for " + c.Age + " ticks" : ""));
            }
        }

        private static List<Pawn> Mechs(Map map) => map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == Faction.OfMechanoids).ToList();

        private static int MechsEverywhere() => Find.Maps.Sum(m => Mechs(m).Count);

        private static void ClearMechs()
        {
            foreach (Map map in Find.Maps)
            {
                foreach (Skyfaller pod in map.listerThings.AllThings.OfType<Skyfaller>().ToList())
                {
                    pod.Destroy();
                }
                foreach (Pawn mech in Mechs(map))
                {
                    mech.Destroy();
                }
            }
        }

        /// <summary>殘骸上有一個鎖定等級達到上限的殖民者（-Only lock 時前面的 level 組沒跑，這裡自己弄）。</summary>
        private static Pawn EnsureMaxedOnWreck(Map wreck)
        {
            ScenPart_OrbitalHunters part = Hunters;
            Pawn pawn = Colonists.FirstOrDefault(p => p.MapHeld == wreck && part.LockLevelOf(p).Maxed);
            if (pawn == null)
            {
                pawn = Colonists.FirstOrDefault(p => p.MapHeld == wreck) ?? Colonists.First();
                if (pawn.MapHeld != wreck)
                {
                    MovePawnTo(pawn, wreck);
                }
                part.DebugSetTicksToLock(pawn, 0f);
                part.UpdateLocks();
            }
            return pawn;
        }

        private static void LockSurface()
        {
            Section("Surface map is locked");
            ScenPart_OrbitalHunters part = Hunters;
            lockedSurface = EnsureWreckMap();
            exposedPawn = EnsureMaxedOnWreck(lockedSurface);
            HuntLock l = part.LockOf(lockedSurface);
            Check(l != null, "The wreck map is locked once a colonist there reaches the limit");
            if (l == null)
            {
                return;
            }
            Check(!l.Underwater, "The wreck lock is above water");
            Check(l.nextRaidTick - l.lockedTick == 12 * GenDate.TicksPerHour, "First raid 12 hours after the lock", ((l.nextRaidTick - l.lockedTick) / (float)GenDate.TicksPerHour).ToString("0.0") + " h");
            Check(!part.IsLocked(StartMap_), "The start map (nobody exhausted there) is not locked");
            string label = "DepthRim.HuntedCrew.LockedLabel".Translate();
            Check(Find.LetterStack.LettersListForReading.Count(x => x.Label == label) == 1, "One \"locked on\" letter");
            Alert_HuntedExposure alert = new Alert_HuntedExposure();
            alert.GetReport();
            Check(alert.GetLabel() == "DepthRim.Alert.HuntedLocked".Translate(), "The alert says locked on", alert.GetLabel());
        }

        private static void LockSurfaceRaid()
        {
            Section("Mechanoid raid on the surface (drop pods)");
            ScenPart_OrbitalHunters part = Hunters;
            HuntLock l = part.LockOf(lockedSurface);
            if (l == null)
            {
                Check(false, "Wreck lock exists");
                return;
            }
            float basePoints = StorytellerUtility.DefaultThreatPointsNow(lockedSurface);
            Check(System.Math.Abs(part.RaidPoints(l) - basePoints * 0.8f) < 0.5f, "First raid points = threat points x 0.8", part.RaidPoints(l).ToString("0") + " of " + basePoints.ToString("0"));
            int letters = Find.LetterStack.LettersListForReading.Count;
            int now = Find.TickManager.TicksGame;
            Check(part.RunRaid(l), "The raid was sent");
            Check(lockedSurface.listerThings.AllThings.OfType<Skyfaller>().Any() || Mechs(lockedSurface).Count > 0, "Drop pods are falling on the wreck");
            for (int i = 0; i < 1500 && Mechs(lockedSurface).Count == 0; i++)
            {
                Find.TickManager.DoSingleTick();
            }
            List<Pawn> mechs = Mechs(lockedSurface);
            Check(mechs.Count > 0, "Mechanoids landed on the wreck", mechs.Count.ToString());
            Check(mechs.All(m => m.RaceProps.IsMechanoid), "They are mechanoids");
            Check(mechs.All(m => m.GetLord() != null), "They have a raid lord");
            Check(mechs.All(m => !SeaSurface.IsOpenSea(m.Position, lockedSurface)), "No mechanoid landed in the open sea", mechs.Count(m => SeaSurface.IsOpenSea(m.Position, lockedSurface)).ToString());
            Check(Find.LetterStack.LettersListForReading.Skip(letters).Any(x => x.def == LetterDefOf.ThreatBig), "A raid letter was sent");
            Check(l.raids == 1 && l.lastRaidPoints > 0f, "The raid was counted", l.raids + " raids, " + l.lastRaidPoints.ToString("0") + " points");
            float gap = (l.nextRaidTick - now) / (float)GenDate.TicksPerDay;
            Check(gap >= 1f && gap <= 2f, "Next raid in 1~2 days", gap.ToString("0.00") + " d");
            Check(System.Math.Abs(part.RaidPoints(l) - StorytellerUtility.DefaultThreatPointsNow(lockedSurface) * 0.8f * 1.2f) < 0.5f, "Second raid points grow x1.2",
                part.RaidPoints(l).ToString("0"));
            Check(System.Math.Abs(part.RaidGrowth(6) - 1.2f * 1.2f * 1.2f * 1.2f * 1.2f * 1.2f) < 0.001f && part.RaidGrowth(7) == 3f && part.RaidGrowth(20) == 3f,
                "Raid growth stops at x3 (from the 7th raid on)", part.RaidGrowth(6).ToString("0.00") + " / " + part.RaidGrowth(7).ToString("0.00") + " / " + part.RaidGrowth(20).ToString("0.00"));
            ClearMechs();
        }

        private static void LockShallow()
        {
            Section("Mechanoid raid in the shallows (sinking pods)");
            ScenPart_OrbitalHunters part = Hunters;
            Map start = StartMap_;
            foreach (Pawn p in Colonists.Where(p => p.MapHeld == start))
            {
                part.DebugSetTicksToLock(p, 0f);
            }
            part.UpdateLocks();
            HuntLock l = part.LockOf(start);
            Check(l != null && l.Underwater, "The shallow start map is locked (underwater)");
            if (l == null)
            {
                return;
            }
            Check(part.IsLocked(lockedSurface), "The wreck stays locked separately");
            Check(Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Any(x => x.Text.ToString() == "DepthRim.HuntedCrew.LockedTextUnderwater".Translate(start.Parent.LabelCap).ToString()),
                "The underwater lock letter was sent");
            int letters = Find.LetterStack.LettersListForReading.Count;
            Check(part.RunRaid(l), "The raid was sent");
            List<Pawn> mechs = Mechs(start);
            Check(mechs.Count > 0, "Mechanoids arrived at once on the seabed", mechs.Count.ToString());
            Check(!start.listerThings.AllThings.OfType<Skyfaller>().Any(), "No drop pod fell underwater");
            Check(mechs.All(m => !m.Position.Roofed(start)), "They arrived outside the hull (unroofed seabed)");
            int far = mechs.Count(m => m.Position.DistanceToEdge(start) > PawnsArrivalModeWorker_SinkingMechPods.EdgeDepth + 3);
            Check(far == 0, "They arrived near the map edge", far + " far from the edge");
            Check(Find.LetterStack.LettersListForReading.Skip(letters).Any(x => x.def == LetterDefOf.ThreatBig), "A raid letter was sent");
            TickFor(3 * 250);
            List<Pawn> after = Mechs(start);
            Check(after.Count == mechs.Count, "No mechanoid died in the water", after.Count + " of " + mechs.Count);
            Check(after.All(m => !m.health.hediffSet.HasHediff(DepthRimDefOf.DepthRim_Drowning)), "Mechanoids do not drown");
            ClearMechs();
        }

        private static void LockRelease()
        {
            Section("Lock released by leaving");
            ScenPart_OrbitalHunters part = Hunters;
            Map start = StartMap_;
            MovePawnTo(exposedPawn, start);
            Check(exposedPawn.Position.Roofed(start), "The colonist was moved back inside the hull");
            part.UpdateLocks();
            Check(!part.IsLocked(lockedSurface), "The wreck is released once the exhausted colonist leaves");
            Check(part.IsLocked(start), "The start map is still locked (exhausted colonists aboard)");
            foreach (Pawn p in Colonists.Where(p => p.MapHeld == start))
            {
                part.DebugSetTicksToLock(p, 3f * Day);
            }
            part.UpdateLocks();
            Check(part.Locks.Count == 0, "No lock remains once nobody is exhausted", part.Locks.Count.ToString());
            int letters = Find.LetterStack.LettersListForReading.Count;
            TickFor(GenDate.TicksPerDay * 3 / 2);
            Check(MechsEverywhere() == 0, "Scheduled raids were cancelled (no mechanoids 1.5 days later)", MechsEverywhere().ToString());
            Check(!Find.LetterStack.LettersListForReading.Skip(letters).Any(x => x.def == LetterDefOf.ThreatBig), "No raid letter after the release");
            Check(Colonists.Count == 3, "All three colonists survived the raids", Colonists.Count.ToString());
            ReportDeadColonists();
        }
    }
}
