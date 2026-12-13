using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace DepthRim
{
    /// <summary>「深淵逃亡」劇本的 dev 動作（設計稿 §10）。不在這個劇本裡時不做事。</summary>
    public static class DebugActions_HuntedCrew
    {
        [DebugAction("DepthRim", "Hunted: lock level to max", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LockLevelToMax(Pawn pawn) => Set(pawn, 0f);

        [DebugAction("DepthRim", "Hunted: lock level 13h from max", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LockLevelToWarn(Pawn pawn) => Set(pawn, ScenPart_OrbitalHunters.WarnTicks + GenDate.TicksPerHour);

        [DebugAction("DepthRim", "Hunted: lock level to 0", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LockLevelClear(Pawn pawn)
        {
            LockLevel record = ScenPart_OrbitalHunters.Current?.LockLevelOf(pawn);
            if (record != null)
            {
                record.levelTicks = 0f;
                record.cleared = true;
                record.warned = false;
                record.exposedTicks = 0;
            }
        }

        [DebugAction("DepthRim", "Hunted: log lock levels", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        private static void LogLockLevels()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part == null)
            {
                Log.Message("[DepthRim] Not in the Hunted from Orbit scenario.");
                return;
            }
            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
            {
                LockLevel r = part.LockLevelOf(pawn);
                if (r == null)
                {
                    continue;
                }
                ExposureKind kind = ExposureUtility.ForPawn(pawn, out object location);
                Log.Message($"[DepthRim] {pawn.LabelShort}: {kind} at {ExposureUtility.LocationLabel(location)}, "
                    + $"lock level {r.levelTicks / GenDate.TicksPerDay:0.00} / {r.maxTicks / GenDate.TicksPerDay:0.00} days, exposed {r.exposedTicks / (float)GenDate.TicksPerDay:0.00} d, cleared {r.cleared}, warned {r.warned}");
            }
        }

        [DebugAction("DepthRim", "Hunted: lock current map", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LockCurrentMap()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part == null)
            {
                return;
            }
            foreach (Pawn pawn in Find.CurrentMap.mapPawns.AllPawns)
            {
                if (ExposureUtility.Counts(pawn))
                {
                    part.DebugSetTicksToLock(pawn, 0f);
                }
            }
            part.UpdateLocks();
            if (!part.IsLocked(Find.CurrentMap))
            {
                Messages.Message("Not locked: no colonist here, or nobody here can be locked on (below the thermocline, or no maxed lock level in the shallows).", MessageTypeDefOf.RejectInput, false);
            }
        }

        [DebugAction("DepthRim", "Hunted: hunt raid now", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void RaidNow()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            HuntLock l = part?.LockOf(Find.CurrentMap);
            if (l == null)
            {
                Messages.Message("The current map is not locked.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            part.RunRaid(l);
        }

        [DebugAction("DepthRim", "Hunted: Jehovah's Gun charge now", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void GunChargeNow()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            HuntLock l = part?.LockOf(Find.CurrentMap);
            if (l == null || !GodsGun.CanTarget(l.map))
            {
                Messages.Message("The current map is not locked, or it is underwater (Jehovah's Gun never fires underwater).", MessageTypeDefOf.RejectInput, false);
                return;
            }
            part.StartGodsGun(l);
        }

        [DebugAction("DepthRim", "Hunted: Jehovah's Gun fire now", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void GunFireNow()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            HuntLock l = part?.LockOf(Find.CurrentMap);
            if (l == null || !l.GunCharging)
            {
                Messages.Message("Jehovah's Gun is not charging at the current map.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            part.FireGodsGun(l);
        }

        /// <summary>世界地圖上選取的旅隊（只取第一支）。</summary>
        private static Caravan SelectedCaravan => Find.WorldSelector.SelectedObjects.OfType<Caravan>().FirstOrDefault(c => c.IsPlayerControlled);

        [DebugAction("DepthRim", "Hunted: lock selected caravan", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        private static void LockSelectedCaravan()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            Caravan caravan = SelectedCaravan;
            if (part == null || caravan == null)
            {
                Messages.Message("Select a player caravan on the world map first.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            foreach (Pawn pawn in caravan.PawnsListForReading.Where(ExposureUtility.Counts))
            {
                part.DebugSetTicksToLock(pawn, 0f);
            }
            part.UpdateLocks();
        }

        [DebugAction("DepthRim", "Hunted: caravan hunt raid now", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        private static void CaravanRaidNow()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            HuntLock l = part?.LockOf(SelectedCaravan);
            if (l == null)
            {
                Messages.Message("Select a locked caravan on the world map first.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            part.RunRaid(l);
        }

        [DebugAction("DepthRim", "Hunted: caravan Jehovah's Gun charge now", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        private static void CaravanGunChargeNow()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            HuntLock l = part?.LockOf(SelectedCaravan);
            if (l == null)
            {
                Messages.Message("Select a locked caravan on the world map first.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (l.GunCharging)
            {
                part.FireGodsGun(l);
            }
            else
            {
                part.StartGodsGun(l);
            }
        }

        [DebugAction("DepthRim", "Hunted: spawn ruin signal nearby", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SpawnRuinNearby()
        {
            OceanLandmarkDef def = DefDatabase<OceanLandmarkDef>.GetNamedSilentFail("DR_Landmark_AncientRuin");
            PlanetTile center = WorldComponent_OceanLandmarks.OceanCenter(Find.CurrentMap.Parent);
            PlanetTile tile = WorldComponent_OceanLandmarks.CandidateTiles(center, 30f)
                .FirstOrDefault(t => def != null && def.AllowsTier(WorldObject_Submarine.SeafloorAt(t)));
            if (!tile.Valid)
            {
                Messages.Message("No deep-sea or seabed tile within 30 tiles of the current map.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            WorldComponent_OceanLandmarks.Spawn(def, tile);
        }

        [DebugAction("DepthRim", "Hunted: decode ruin data now", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        private static void DecodeRuinNow()
        {
            ScenPart_OrbitalHunters.Current?.DecodeRuin(PawnsFinder.AllMaps_FreeColonists.FirstOrDefault());
        }

        [DebugAction("DepthRim", "Hunted: spawn crashed mech ship nearby", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SpawnCrashNearby()
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part == null || !ModsConfig.OdysseyActive || part.CrashSiteSpawned)
            {
                Messages.Message("Needs the Hunted from Orbit scenario and Odyssey, and only one crashed ship ever spawns.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            part.SpawnCrashSite(WorldComponent_OceanLandmarks.OceanCenter(Find.CurrentMap.Parent));
        }

        [DebugAction("DepthRim", "Hunted: end the hunt (as if the mechhive fell)", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        private static void EndHuntNow()
        {
            ((ScenPart_PursuingMechanoids)ScenPart_OrbitalHunters.Current)?.Notify_QuestCompleted();
        }

        private static void Set(Pawn pawn, float ticks)
        {
            ScenPart_OrbitalHunters.Current?.DebugSetTicksToLock(pawn, ticks);
        }
    }
}
