using DepthRim;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>劇本「深淵逃亡」M1 的檢查：開局、劇本部件、平台殘骸地點與地圖、原版機械追兵沒有跑。</summary>
    public static partial class AutoTest
    {
        /// <summary>原版機械追兵第一次襲擊在 30000 tick；多跑一點確認沒有發生。</summary>
        private const int PursuitTicks = 31000;

        private static MapParent wreckSite;
        private static Map wreckMap;

        // ---------------------------------------------------------------- start

        private static void StartMap()
        {
            Section("Start map");
            Map map = StartMap_;
            Check(map != null, "The start map is a player home on the ocean layer", Find.Maps.Select(m => m.Tile.LayerDef?.defName + ":" + m.generatorDef?.defName).ToCommaList());
            if (map == null)
            {
                return;
            }
            Check(map.generatorDef?.defName == "DepthRim_OceanStart", "Start map uses the submarine start generator", map.generatorDef?.defName);
            Check(DepthTierUtility.MaxTierAt(map.Tile) == DepthTier.Shallow, "Start tile is shallow sea", DepthTierUtility.MaxTierAt(map.Tile).ToString());

            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned.ToList();
            Check(colonists.Count == 3, "Three colonists spawned", colonists.Count.ToString());
            hullCell = colonists.FirstOrDefault()?.Position ?? IntVec3.Invalid;
            crewAtStart.Clear();
            crewAtStart.AddRange(colonists.Select(p => p.ThingID));
            Info("Starting crew: " + colonists.Select(p => p.LabelShort + " " + p.ThingID + " " + p.ageTracker.AgeBiologicalYears + " y").ToCommaList());
            List<Pawn> outside = colonists.Where(p => !p.Position.Roofed(map)).ToList();
            Check(outside.Count == 0, "Every colonist starts under a roof (inside the hull)", outside.Select(p => p.LabelShort + "@" + p.Position).ToCommaList());
            Check(map.listerBuildings.allBuildingsColonist.Count > 0, "The submarine was spawned", map.listerBuildings.allBuildingsColonist.Count + " buildings");
            Check(map.listerThings.ThingsOfDef(ThingDefOf.Steel).Sum(t => t.stackCount) >= 150, "Starting steel is aboard",
                map.listerThings.ThingsOfDef(ThingDefOf.Steel).Sum(t => t.stackCount).ToString());
        }

        private static void HuntedScenPart()
        {
            Section("Scenario part");
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            Check(part != null, "ScenPart_OrbitalHunters is in the scenario");
            if (part == null)
            {
                return;
            }
            Check(part is ScenPart_PursuingMechanoids, "It is a ScenPart_PursuingMechanoids (the mechhive ending notifies it)");
            Check(Find.Scenario.AllParts.OfType<ScenPart_PursuingMechanoids>().FirstOrDefault() == part,
                "It is the first pursuing-mechanoids part (CompCerebrexCore.DeactivateCore picks the first)");
            Check(!part.HuntEnded, "The hunt has not ended at the start (questCompleted readable through reflection)");
            Check(!part.OverrideDangerMusic, "Vanilla danger music override is off");
            Check(!part.GetAlerts().Any(), "No vanilla mech threat alert");
            Check(part.lockDaysRange.min == 2f && part.lockDaysRange.max == 5f, "Lock level limit loaded from XML is 2~5 days", part.lockDaysRange.ToString());
            Check(part.startDaysToLockRange.min == 2f && part.startDaysToLockRange.max == 3f, "The crew starts 2~3 days from the limit", part.startDaysToLockRange.ToString());
            Check("DepthRim.HuntedCrew.Summary".CanTranslate(), "Summary text is translated");
            Info("Summary: " + part.Summary(Find.Scenario));
        }

        // ---------------------------------------------------------------- wreck

        private static void WreckSitePlaced()
        {
            Section("Wrecked platform site");
            Map start = StartMap_;
            PlanetTile above = start != null ? OceanWorldView.TileAbove(start.Tile) : PlanetTile.Invalid;
            Check(above.Valid, "There is a surface tile above the start", above.ToString());
            List<WorldObject> sites = Find.WorldObjects.AllWorldObjects.Where(o => o.def == DepthRimDefOf.DepthRim_WreckedPlatformSite).ToList();
            Check(sites.Count == 1, "Exactly one wrecked platform site", sites.Count.ToString());
            wreckSite = sites.FirstOrDefault() as MapParent;
            if (wreckSite == null)
            {
                return;
            }
            Check(wreckSite.Tile == above, "The site is right above the start", wreckSite.Tile + " vs " + above);
            Check(wreckSite.Tile.LayerDef != DepthRimDefOf.DepthRim_Ocean, "The site is on the surface layer", wreckSite.Tile.LayerDef?.defName);
            Check(wreckSite.Tile.Tile?.WaterCovered == true, "The site is on open water");
            Check(wreckSite is WorldObject_SeaSurfaceSite, "The site is a sea-surface site", wreckSite.GetType().Name);
            Check(wreckSite.Faction == Faction.OfPlayer, "The site belongs to the player", wreckSite.Faction?.Name);
            Check(!wreckSite.HasMap, "The wreck map is not generated until the player goes there");
        }

        private static void WreckMapGenerate()
        {
            Section("Wrecked platform map");
            if (wreckSite == null)
            {
                Check(false, "Wreck site exists");
                return;
            }
            phase = "wreck map generation";
            wreckMap = GetOrGenerateMapUtility.GetOrGenerateMap(wreckSite.Tile, Find.World.info.initialMapSize, wreckSite.def);
            Check(wreckMap != null, "The wreck map generated");
            waitFrames = 30;
        }

        private static void WreckMapChecks()
        {
            phase = "wreck map checks";
            Map map = wreckMap;
            if (map == null)
            {
                Check(false, "Wreck map exists");
                return;
            }
            Check(map.generatorDef?.defName == "DepthRim_WreckedPlatform", "The wreck map uses the wreck generator", map.generatorDef?.defName);
            Check(SeaSurface.IsSeaSurfaceMap(map), "It is a sea-surface map");

            TerrainDef deck = DefDatabase<TerrainDef>.GetNamed("DepthRim_HullPlatform");
            int deckCells = map.AllCells.Count(c => map.terrainGrid.TerrainAt(c) == deck);
            Check(deckCells >= 100, "Wreck decks were laid on the sea", deckCells + " cells");
            int openSea = map.AllCells.Count(c => SeaSurface.IsOpenSea(c, map));
            Check(openSea > map.cellIndices.NumGridCells / 2, "Most of the map is still open sea", openSea + " / " + map.cellIndices.NumGridCells);

            // 潛艇上浮時從中央往外找開放海面（SubmarineSurfacing.TryFindSpot）：中央要留得下一艘潛艇
            CellRect middle = CellRect.CenteredOn(map.Center, 30, 20);
            int blocked = middle.Cells.Count(c => !SeaSurface.IsOpenSea(c, map));
            Check(blocked == 0, "The map centre is clear open sea for the submarine to surface", blocked + " blocked cells in 30x20");

            List<Thing> walls = map.listerThings.ThingsOfDef(ThingDefOf.Wall);
            Check(walls.Count > 0, "Ruined walls were built", walls.Count.ToString());
            Check(walls.All(w => w.HitPoints < w.MaxHitPoints), "Every wall is damaged", walls.Count(w => w.HitPoints >= w.MaxHitPoints) + " undamaged");
            Check(walls.All(w => map.terrainGrid.TerrainAt(w.Position) == deck), "Walls stand on the deck, not on water");

            List<Thing> items = map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item && t.Spawned).ToList();
            List<Thing> wet = items.Where(t => SeaSurface.IsOpenSea(t.Position, map)).ToList();
            Check(wet.Count == 0, "No item lies on open water", wet.Select(t => t.LabelShort).ToCommaList());
            CheckSalvage(map, ThingDefOf.Steel, 80);
            CheckSalvage(map, ThingDefOf.ComponentIndustrial, 4);
            CheckSalvage(map, ThingDefOf.MedicineIndustrial, 4);
            CheckSalvage(map, ThingDefOf.MealSurvivalPack, 8);
            CheckSalvage(map, ThingDefOf.Chemfuel, 40);
            CheckSalvage(map, DefDatabase<ThingDef>.GetNamed("Gun_BoltActionRifle"), 1);

            List<Corpse> corpses = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>().ToList();
            Check(corpses.Count >= 2 && corpses.Count <= 3, "Two or three corpses", corpses.Count.ToString());
            Check(corpses.All(c => c.InnerPawn?.Faction == Find.FactionManager.OfAncients), "The corpses belong to the ancients faction",
                corpses.Select(c => c.InnerPawn?.Faction?.Name ?? "none").ToCommaList());
            Check(!Find.LetterStack.LettersListForReading.Any(l => l.def == LetterDefOf.Death), "No colonist-death letter was sent");
            CheckCrew("All three colonists are alive");

            int fires = map.listerThings.ThingsOfDef(ThingDefOf.Fire).Count;
            Info("Fires burning: " + fires + ", deck cells: " + deckCells + ", walls: " + walls.Count + ", items: " + items.Count);
            Check(fires > 0, "Fires are burning on the wreck", fires.ToString());

            // 暈船只在海面：同樣是暴風雨，海面有暴露量，水下的開局地圖沒有
            OverboardHazard.debugSeaFactor = SeaSway.MaxWeatherFactor;
            try
            {
                float surface = SeasicknessExposure.Of(map);
                float underwater = SeasicknessExposure.Of(StartMap_);
                Check(surface > 0.99f, "A storm causes seasickness on the sea surface", surface.ToString("0.00"));
                Check(StartMap_ != null && underwater == 0f, "Nothing causes seasickness underwater (start map)", underwater.ToString("0.00"));
            }
            finally
            {
                OverboardHazard.debugSeaFactor = null;
            }
        }

        private static void CheckSalvage(Map map, ThingDef def, int min)
        {
            int count = map.listerThings.ThingsOfDef(def).Sum(t => t.stackCount);
            Check(count >= min, "Salvage: at least " + min + " " + def.label, count.ToString());
        }

        // ---------------------------------------------------------------- pursuit

        /// <summary>原版機械追兵（ScenPart_PursuingMechanoids）的計時襲擊被覆寫掉了：跑過它第一次襲擊的時間，不應該有警告信或機械出現。</summary>
        private static void VanillaPursuitDisabled()
        {
            Section("Vanilla mechanoid pursuit is disabled");
            Map start = StartMap_;
            if (start == null)
            {
                Check(false, "Start map exists");
                return;
            }
            Current.Game.CurrentMap = start;
            phase = "ticking " + PursuitTicks;
            int before = Find.TickManager.TicksGame;
            TickFor(PursuitTicks);
            Info("Ticked " + (Find.TickManager.TicksGame - before) + " ticks.");
            string threatLabel = "LetterLabelMechanoidThreat".Translate();
            Check(!Find.LetterStack.LettersListForReading.Any(l => l.Label == threatLabel), "No vanilla mechanoid threat letter");
            int mechs = Find.Maps.Sum(m => m.mapPawns.SpawnedPawnsInFaction(Faction.OfMechanoids).Count);
            Check(mechs == 0, "No mechanoids arrived on any map", mechs.ToString());
            CheckCrew("All three colonists are still alive");
            ReportDeadColonists();
            Check(!ScenPart_OrbitalHunters.Current.HuntEnded, "The hunt is still on");
        }
    }
}
