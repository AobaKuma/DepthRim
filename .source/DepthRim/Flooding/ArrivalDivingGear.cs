using HarmonyLib;
using RimWorld;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 事件與任務送來的人（訪客、旅人、流浪者、步行襲擊者……）生成在水下時自帶潛水裝備，否則走進地圖就溺死。
    /// <para>掛在 <see cref="Pawn.SpawnSetup"/>：所有到達方式最後都經過這裡，不用逐一補事件。</para>
    /// <para>玩家陣營的人只在事件／任務到達的當下（<see cref="arrivalDepth"/>）才給，
    /// 否則殖民者每次從載具、傳送門或背負中放下都會憑空得到裝備。</para>
    /// </summary>
    public static class ArrivalDivingGear
    {
        /// <summary>目前巢狀執行中的事件／任務到達數。</summary>
        private static int arrivalDepth;

        /// <summary>目前巢狀執行中的任務送人（<see cref="QuestPart_PawnsArrive"/>）數。</summary>
        private static int questArrivalDepth;

        /// <summary>正在執行任務的「送人到地圖」。</summary>
        public static bool QuestArrival => questArrivalDepth > 0;

        public static void BeginQuestArrival()
        {
            questArrivalDepth++;
            BeginArrival();
        }

        public static void EndQuestArrival()
        {
            questArrivalDepth--;
            EndArrival();
        }

        public static void BeginArrival()
        {
            arrivalDepth++;
        }

        public static void EndArrival()
        {
            arrivalDepth--;
        }

        public static void Notify_Spawned(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Dead || !pawn.RaceProps.Humanlike || pawn.IsMutant
                || Current.ProgramState != ProgramState.Playing || MapGenerator.mapBeingGenerated != null)
            {
                return;
            }
            if (pawn.Faction != null && pawn.Faction.IsPlayer)
            {
                if (arrivalDepth <= 0)
                {
                    return;
                }
            }
            // 倒地的人、囚犯與奴隸：是被背著放下來的，不是剛到達
            else if (pawn.Downed || pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony)
            {
                return;
            }
            MapComponent_Flooding flooding = pawn.Map.Flooding();
            if (flooding == null || !FloodingPawnEffects.IsSubmerged(pawn, flooding.LevelAt(pawn.Position))
                || FloodingPawnEffects.CanBreatheUnderwater(pawn))
            {
                return;
            }
            // 其他陣營視為已適應水壓；加入玩家的人從 0 開始適應，深海以下要重型潛水服
            bool heavy = pawn.Faction != null && pawn.Faction.IsPlayer && flooding.DepthTier >= DepthTier.Deep;
            BoardingUtility.GiveDivingGear(pawn, heavy);
        }

        /// <summary>非敵對的外來陣營成員（訪客與他們帶的動物）；賣給玩家、被俘或翻臉後就不算。</summary>
        public static bool IsPeacefulVisitor(Pawn pawn)
        {
            return pawn.Faction != null && !pawn.Faction.IsPlayer && !pawn.HostileTo(Faction.OfPlayer)
                && !pawn.IsPrisonerOfColony && !pawn.IsSlaveOfColony;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    public static class Patch_Pawn_SpawnSetup_DivingGear
    {
        public static void Postfix(Pawn __instance, bool respawningAfterLoad)
        {
            if (!respawningAfterLoad)
            {
                ArrivalDivingGear.Notify_Spawned(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute))]
    public static class Patch_IncidentWorker_TryExecute_Arrival
    {
        public static void Prefix(out bool __state)
        {
            ArrivalDivingGear.BeginArrival();
            __state = true;
        }

        public static void Finalizer(bool __state)
        {
            // 其他 Prefix 擋下事件時，這裡的 Prefix 可能沒跑
            if (__state)
            {
                ArrivalDivingGear.EndArrival();
            }
        }
    }

    [HarmonyPatch(typeof(QuestPart_PawnsArrive), nameof(QuestPart_PawnsArrive.Notify_QuestSignalReceived))]
    public static class Patch_QuestPart_PawnsArrive_Arrival
    {
        public static void Prefix(out bool __state)
        {
            ArrivalDivingGear.BeginQuestArrival();
            __state = true;
        }

        public static void Finalizer(bool __state)
        {
            if (__state)
            {
                ArrivalDivingGear.EndQuestArrival();
            }
        }
    }
}
