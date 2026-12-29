using DepthRim;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// M2 鎖定等級（設計稿 §3.1–3.2、§3.7）：開局的鎖定等級、地點判斷、上升速度（淺海暫停）、警告信、達到上限、下降與重擲、警報、檢視面板、存讀檔。
    /// </summary>
    public static partial class AutoTest
    {
        private const float Day = GenDate.TicksPerDay;
        private const string SaveName = "DepthRim_AutoTest_LockLevel";

        private static Pawn exposedPawn;
        private static int savedLockTick = -1;
        private static readonly Dictionary<string, (float max, float level, int exposed, bool warned)> savedLevels =
            new Dictionary<string, (float, float, int, bool)>();

        private static ScenPart_OrbitalHunters Hunters => ScenPart_OrbitalHunters.Current;

        private static List<Pawn> Colonists => PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists.Where(ExposureUtility.Counts).ToList();

        /// <summary>平台殘骸地圖（-Only level 時 wreck 組沒跑，這裡補生成）。</summary>
        private static Map EnsureWreckMap()
        {
            if (wreckMap != null && !wreckMap.Disposed && Find.Maps.Contains(wreckMap))
            {
                return wreckMap;
            }
            MapParent site = Find.WorldObjects.AllWorldObjects.FirstOrDefault(o => o.def == DepthRimDefOf.DepthRim_WreckedPlatformSite) as MapParent;
            if (site == null)
            {
                // 沒人留在殘骸上時，海面地點連同地圖會被移除（設計如此）：在開局正上方重新放一個
                PlanetTile above = OceanWorldView.TileAbove(StartMap_.Tile);
                if (!above.Valid || Find.WorldObjects.AnyMapParentAt(above))
                {
                    return null;
                }
                site = (MapParent)WorldObjectMaker.MakeWorldObject(DepthRimDefOf.DepthRim_WreckedPlatformSite);
                site.Tile = above;
                site.SetFaction(Faction.OfPlayer);
                Find.WorldObjects.Add(site);
                Info("Recreated the wreck site (the old one was removed once nobody was left on it).");
            }
            wreckMap = site.HasMap ? site.Map : GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, Find.World.info.initialMapSize, site.def);
            return wreckMap;
        }

        /// <summary>
        /// 把殖民者移到另一張地圖。水下地圖放進船殼裡（有屋頂、乾的格子），不然會在艙外的海床上溺死；
        /// 海面地圖放在甲板上（不是開放海面、不在火裡）。
        /// </summary>
        private static void MovePawnTo(Pawn pawn, Map map)
        {
            IntVec3 cell;
            if (OceanRouting.IsOcean(map.Tile))
            {
                cell = DryHullCell(map);
            }
            else
            {
                // 殘骸上的餘火（設計如此）會在長時間的測試裡把人燒死：放人上去前撲滅（wreck 組已經檢查過有火）
                foreach (Thing fire in map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList())
                {
                    fire.Destroy();
                }
                // 只挑最大的一片甲板：殘骸周圍有孤立的碎片，站在上面走不到別處
                cell = map.AllCells.Where(c => c.Standable(map) && !SeaSurface.IsOpenSea(c, map) && c.GetFirstPawn(map) == null && !c.ContainsStaticFire(map))
                    .GroupBy(c => c.GetDistrict(map)).Where(g => g.Key != null).MaxBy(g => g.Count()).RandomElement();
            }
            if (pawn.Spawned)
            {
                pawn.DeSpawn();
            }
            GenSpawn.Spawn(pawn, cell, map);
        }

        // ---------------------------------------------------------------- steps

        private static void LevelStart()
        {
            Section("Lock level at the start");
            ScenPart_OrbitalHunters part = Hunters;
            List<Pawn> colonists = Colonists;
            List<LockLevel> records = colonists.Select(p => part.LockLevelOf(p)).ToList();
            Check(records.All(r => r != null), "Every colonist has a lock level", colonists.Count.ToString());
            Check(records.Select(r => r.maxTicks).Distinct().Count() == 1, "The starting crew shares one roll of the limit",
                records.Select(r => (r.maxTicks / Day).ToString("0.00")).ToCommaList());
            float max = records[0].maxTicks;
            Check(max >= 2f * Day && max <= 5f * Day, "The limit is 2~5 days", (max / Day).ToString("0.00"));
            // 開局離上限 1～2 天；船員待在淺海（暫停），前面的步驟不會讓它變動
            float left = records.Min(r => r.TicksToMax);
            Check(left >= System.Math.Min(2f * Day, max) - 1f && left <= 3f * Day && left <= max, "The starting crew is 2~3 days from the limit (never past the limit itself)", (left / Day).ToString("0.00"));
            Check(records.All(r => !r.cleared && r.levelTicks > 0f), "The starting lock level is not 0 (the crew just escaped)");
        }

        private static void LevelClassification()
        {
            Section("Exposure by location");
            Map start = StartMap_;
            Map wreck = EnsureWreckMap();
            Check(ExposureUtility.ForMap(start) == ExposureKind.Shallow, "The shallow start map is the shallows", ExposureUtility.ForMap(start).ToString());
            Check(!ExposureUtility.Drains(ExposureKind.Shallow) && ExposureUtility.HoldsLock(ExposureKind.Shallow), "The shallows pause the lock level but still hold a lock");
            Check(!ExposureUtility.HoldsLock(ExposureKind.Recovering) && !ExposureUtility.HoldsLock(ExposureKind.Paused), "The depths and in-flight hold no lock");
            Check(wreck != null && ExposureUtility.ForMap(wreck) == ExposureKind.Surface, "Sea-surface wreck map is above the waves", wreck != null ? ExposureUtility.ForMap(wreck).ToString() : "no map");
            Check(ExposureUtility.ForTier(DepthTier.Thermocline) == ExposureKind.Recovering && ExposureUtility.ForTier(DepthTier.Deep) == ExposureKind.Recovering
                && ExposureUtility.ForTier(DepthTier.Seabed) == ExposureKind.Recovering, "Thermocline and deeper lower the lock level");
            Check(ExposureUtility.Rate(ExposureKind.Surface) == 1f && ExposureUtility.Rate(ExposureKind.Shallow) == 0f && ExposureUtility.Rate(ExposureKind.Land) == 1.5f
                && ExposureUtility.Rate(ExposureKind.Recovering) == -1f && ExposureUtility.Rate(ExposureKind.Paused) == 0f, "Rates are x1 / shallows paused / x1.5 / falls 1:1 / paused");
            Check(ExposureUtility.ForMap(null) == ExposureKind.Paused, "No map (in flight) is paused");
            Pawn pawn = Colonists.FirstOrDefault(p => p.MapHeld == start);
            Check(pawn != null && ExposureUtility.ForPawn(pawn, out object loc) == ExposureKind.Shallow && loc == start, "A colonist aboard the start submarine is located on the start map");
        }

        private static void LevelRise()
        {
            Section("Lock level rises");
            ScenPart_OrbitalHunters part = Hunters;
            Map start = StartMap_;
            Map wreck = EnsureWreckMap();
            List<Pawn> colonists = Colonists;
            exposedPawn = colonists[0];
            Pawn stay = colonists[1];
            MovePawnTo(exposedPawn, wreck);
            Check(exposedPawn.Map == wreck, "Moved " + exposedPawn.LabelShort + " to the wreck");
            part.DebugSetTicksToLock(exposedPawn, 3f * Day);
            part.DebugSetTicksToLock(stay, 3f * Day);
            float surfaceBefore = part.LockLevelOf(exposedPawn).levelTicks;
            float shallowBefore = part.LockLevelOf(stay).levelTicks;
            int ticks = ScenPart_OrbitalHunters.Interval * 4;
            TickFor(ticks);
            float onSurface = part.LockLevelOf(exposedPawn).levelTicks - surfaceBefore;
            float inShallows = part.LockLevelOf(stay).levelTicks - shallowBefore;
            Check(onSurface == ticks, "On the surface the lock level rises at x1", onSurface + " of " + ticks);
            Check(inShallows == 0f && part.LockLevelOf(stay).exposedTicks == 0, "In the shallows the lock level does not move", inShallows.ToString());
            Check(part.LockLevelOf(exposedPawn).exposedTicks >= ticks, "Exposure time is counted", part.LockLevelOf(exposedPawn).exposedTicks.ToString());

            List<ScenPart_OrbitalHunters.ExposedSite> sites = part.ExposedSites();
            Check(sites.Any(s => s.location == wreck) && !sites.Any(s => s.location == start), "The wreck is listed as exposed, the shallow start map is not",
                sites.Select(s => ExposureUtility.LocationLabel(s.location)).ToCommaList());
            Check(!part.IsLocked(start), "Nobody at the limit in the shallows: the start map is not locked");
            Alert_HuntedExposure alert = new Alert_HuntedExposure();
            AlertReport report = alert.GetReport();
            Check(report.active, "The exposure alert is active");
            Check(report.AllCulprits.Any(t => t.Thing == exposedPawn), "The alert points at the exposed colonist");
            string explanation = alert.GetExplanation();
            Check(explanation.Contains(wreck.Parent.LabelCap), "The alert lists the wreck", explanation.Replace("\n", " | "));
            string inspect = exposedPawn.GetInspectString();
            string rising = "DepthRim.HuntedCrew.LockLevelRising".Translate("X").ToString().Split('X')[0];
            Check(inspect.Contains(rising), "The colonist's inspect pane says the lock level is rising", inspect.Replace("\n", " | "));
            string paused = "DepthRim.HuntedCrew.LockLevelLine".Translate("DepthRim.HuntedCrew.LockLevelPaused".Translate()).ToString();
            Check(stay.GetInspectString().Contains(paused), "The one in the shallows reads paused", stay.GetInspectString().Replace("\n", " | "));
        }

        /// <summary>移到殘骸上的殖民者還活著、還是殖民者；不是的話寫出原因（之後的步驟都靠他）。</summary>
        private static bool ExposedPawnOk()
        {
            if (exposedPawn != null && ExposureUtility.Counts(exposedPawn))
            {
                return true;
            }
            string why = exposedPawn == null ? "null" : exposedPawn.Dead
                ? "dead: " + (exposedPawn.health.hediffSet.hediffs.Select(h => h.LabelCap).ToCommaList()) + " at " + exposedPawn.Corpse?.Position + " terrain " + exposedPawn.Corpse?.Position.GetTerrain(exposedPawn.Corpse.Map)?.defName
                : "faction " + exposedPawn.Faction + ", downed " + exposedPawn.Downed;
            Check(false, "The colonist moved to the wreck is still a living colonist", why);
            return false;
        }

        private static void LevelWarning()
        {
            Section("Lock level warning letter");
            if (!ExposedPawnOk())
            {
                return;
            }
            ScenPart_OrbitalHunters part = Hunters;
            int lettersBefore = Find.LetterStack.LettersListForReading.Count;
            part.DebugSetTicksToLock(exposedPawn, ScenPart_OrbitalHunters.WarnTicks + 1000);
            TickFor(ScenPart_OrbitalHunters.Interval);
            string label = "DepthRim.HuntedCrew.LockWarningLabel".Translate();
            List<Letter> warnings = Find.LetterStack.LettersListForReading.Skip(lettersBefore).Where(l => l.Label == label).ToList();
            Check(warnings.Count == 1, "One warning letter at 12 hours from the limit", warnings.Count.ToString());
            Check(part.LockLevelOf(exposedPawn).warned, "The colonist is marked as warned");
            int total = Find.LetterStack.LettersListForReading.Count(l => l.Label == label);
            TickFor(ScenPart_OrbitalHunters.Interval);
            Check(Find.LetterStack.LettersListForReading.Count(l => l.Label == label) == total, "The warning is not repeated");
        }

        private static void LevelMaxed()
        {
            Section("Lock level at the limit");
            if (!ExposedPawnOk())
            {
                return;
            }
            ScenPart_OrbitalHunters part = Hunters;
            part.DebugSetTicksToLock(exposedPawn, 100f);
            TickFor(ScenPart_OrbitalHunters.Interval);
            Check(part.LockLevelOf(exposedPawn).Maxed, "The lock level reached the limit");
            Alert_HuntedExposure alert = new Alert_HuntedExposure();
            Check(alert.GetReport().active && alert.GetLabel() == "DepthRim.Alert.HuntedLocked".Translate(), "The alert shows the place is locked on as soon as the limit is reached", alert.GetLabel());
            Check(alert.Priority == AlertPriority.High, "The alert is high priority at the limit", alert.Priority.ToString());
            TickFor(ScenPart_OrbitalHunters.Interval);
            LockLevel r = part.LockLevelOf(exposedPawn);
            Check(r.levelTicks == r.maxTicks, "The lock level stays at the limit, never above", r.levelTicks + " / " + r.maxTicks);
            savedLockTick = part.LockOf(exposedPawn.Map)?.lockedTick ?? -1;
        }

        private static void LevelFall()
        {
            Section("Falling and re-roll");
            LockLevel r = new LockLevel { maxTicks = 1000f, levelTicks = 1000f, exposedTicks = 400, warned = true };
            r.Apply(ExposureKind.Recovering, 500, () => 9999f);
            Check(r.levelTicks == 500f && !r.cleared && r.exposedTicks == 0, "The depths lower it 1:1 and reset the exposure time", r.levelTicks.ToString());
            Check(r.warned, "Still warned while within 12 hours of the limit");
            r.Apply(ExposureKind.Recovering, 800, () => 9999f);
            Check(r.levelTicks == 0f && r.cleared, "It stops at 0 and is marked cleared", r.levelTicks.ToString());
            r.Apply(ExposureKind.Paused, 5000, () => 9999f);
            r.Apply(ExposureKind.Shallow, 5000, () => 9999f);
            Check(r.levelTicks == 0f && r.cleared && r.maxTicks == 1000f, "Paused and the shallows change nothing (no re-roll either)");
            r.Apply(ExposureKind.Surface, 10, () => 5000f);
            Check(r.maxTicks == 5000f && r.levelTicks == 10f && !r.cleared, "Exposure after reaching 0 re-rolls the limit", r.maxTicks + " / " + r.levelTicks);
            LockLevel partial = new LockLevel { maxTicks = 1000f, levelTicks = 700f };
            partial.Apply(ExposureKind.Surface, 10, () => 5000f);
            Check(partial.maxTicks == 1000f && partial.levelTicks == 710f, "Exposure before reaching 0 keeps the old limit (no reset by moving)");
            LockLevel full = new LockLevel { maxTicks = 1000f, levelTicks = 1000f };
            full.Apply(ExposureKind.Shallow, 5000, () => 5000f);
            Check(full.Maxed, "At the limit, the shallows keep it there");

            // 同一地點、同一次結算需要重擲的人共用一次擲骰（殘骸在水面上，會上升）
            ScenPart_OrbitalHunters part = Hunters;
            Map wreck = EnsureWreckMap();
            List<Pawn> together = Colonists.Where(p => p != exposedPawn).Take(2).ToList();
            // 穿著潛水裝備的人本來就可能在艙外：不放回原位，一律放進船殼裡
            Info("Before: " + together.Select(p => p.LabelShort + " " + p.MapHeld?.Parent?.LabelCap + " " + p.PositionHeld + (p.PositionHeld.Roofed(p.MapHeld) ? " roofed" : " unroofed")
                + ", breathes " + FloodingPawnEffects.CanBreatheUnderwater(p) + ", job " + p.CurJobDef?.defName).ToCommaList());
            foreach (Pawn p in together)
            {
                MovePawnTo(p, wreck);
                LockLevel g = part.LockLevelOf(p);
                g.levelTicks = 0f;
                g.maxTicks = 1f;
                g.cleared = true;
            }
            part.Evaluate(ScenPart_OrbitalHunters.Interval);
            List<float> caps = together.Select(p => part.LockLevelOf(p).maxTicks).ToList();
            Check(together.Count == 2 && caps.Distinct().Count() == 1 && caps[0] >= 2f * Day, "Colonists exposed together share the new roll",
                caps.Select(c => (c / Day).ToString("0.00")).ToCommaList());
            foreach (Pawn p in together)
            {
                part.DebugSetTicksToLock(p, 3f * Day);
                MovePawnTo(p, StartMap_);
            }
            Check(together.All(p => p.Map == StartMap_ && p.Position.Roofed(StartMap_)), "Both were put back inside the hull");
            part.UpdateLocks();
        }

        private static void LevelSave()
        {
            Section("Lock levels survive save and load");
            savedLevels.Clear();
            foreach (Pawn p in Colonists)
            {
                LockLevel g = Hunters.LockLevelOf(p);
                savedLevels[p.ThingID] = (g.maxTicks, g.levelTicks, g.exposedTicks, g.warned);
            }
            phase = "saving";
            GameDataSaveLoader.SaveGame(SaveName);
            phase = "loading";
            GameDataSaveLoader.LoadGame(SaveName);
            wreckMap = null;
            exposedPawn = null;
            waitFrames = 60;
        }

        private static void LevelLoaded()
        {
            phase = "lock levels after load";
            ScenPart_OrbitalHunters part = Hunters;
            Check(part != null, "The scenario part is back after loading");
            List<Pawn> colonists = Colonists;
            int matched = 0;
            foreach (Pawn p in colonists)
            {
                if (savedLevels.TryGetValue(p.ThingID, out var before))
                {
                    LockLevel g = part.LockLevelOf(p);
                    if (g.maxTicks == before.max && g.levelTicks == before.level && g.exposedTicks == before.exposed && g.warned == before.warned)
                    {
                        matched++;
                    }
                    else
                    {
                        Info(p.LabelShort + ": before " + before + ", after (" + g.maxTicks + ", " + g.levelTicks + ", " + g.exposedTicks + ", " + g.warned + ")");
                    }
                }
            }
            Check(colonists.Count == savedLevels.Count && matched == savedLevels.Count, "Every colonist's lock level was saved and loaded", matched + " / " + savedLevels.Count);
            Check(part.ExposedSites().Any(s => s.maxed), "The colonist at the limit is still at the limit after loading");
            HuntLock l = part.Locks.FirstOrDefault();
            Check(part.Locks.Count == 1 && l.Valid && l.lockedTick == savedLockTick, "The orbital lock was saved and loaded with its map",
                part.Locks.Count + " locks, tick " + (l?.lockedTick ?? -1) + " vs " + savedLockTick);
        }
    }
}
