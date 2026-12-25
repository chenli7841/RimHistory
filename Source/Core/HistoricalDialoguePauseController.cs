using HarmonyLib;
using RimWorld;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Owns only the pause requested by the active blocking dialogue.</summary>
    internal static class HistoricalDialoguePauseController
    {
        private static bool internalSpeedChange;
        private static float lastBlockedMessageTime = -10f;

        public static bool IsHeld(HistoricalDialoguePlayback playback) => playback != null
            && playback.pauseContextActive
            && (playback.pauseOwnedByDialogue || playback.wasPausedBeforeDialogue
                || Find.TickManager?.ForcePaused == true);

        public static void EmergencyRelease(HistoricalDialoguePlayback playback)
        {
            if (playback == null) return;
            playback.blockingDialogue = false;
            playback.SetPlaybackMode(HistoricalDialoguePlaybackMode.ContinuousPlayback);
            Release(playback);
        }

        public static void Sync(HistoricalCinematicInstance instance, HistoricalDialoguePlayback playback)
        {
            if (playback == null || playback.dialogueCompleted) return;
            bool wantsPause = playback.blockingDialogue
                && playback.PlaybackMode != HistoricalDialoguePlaybackMode.ContinuousPlayback;
            if (!wantsPause)
            {
                Release(playback);
                return;
            }
            playback.pauseRequested = true;
            TickManager manager = Find.TickManager;
            if (manager == null) return;
            if (instance?.map == null || instance.map.Disposed || instance.map != Find.CurrentMap)
            {
                if (playback.pauseContextActive) ReleaseForMapSwitch(playback);
                playback.pauseSuspendedForMap = true;
                return;
            }
            if (playback.pauseContextActive) return;

            if (playback.pauseRestorePending)
            {
                playback.pauseContextActive = true;
                playback.pauseOwnedByDialogue = !playback.wasPausedBeforeDialogue && !manager.ForcePaused;
                if (playback.pauseOwnedByDialogue && !manager.Paused) SetSpeed(manager, TimeSpeed.Paused);
                playback.pauseRestorePending = false;
                playback.pauseSuspendedForMap = false;
                return;
            }

            playback.previousTimeSpeed = manager.CurTimeSpeed;
            playback.wasPausedBeforeDialogue = manager.Paused || manager.ForcePaused;
            playback.pauseContextActive = true;
            playback.pauseOwnedByDialogue = !playback.wasPausedBeforeDialogue;
            playback.playerRequestedPause = false;
            playback.pauseSuspendedForMap = false;
            if (playback.pauseOwnedByDialogue) SetSpeed(manager, TimeSpeed.Paused);
        }

        public static void Release(HistoricalDialoguePlayback playback)
        {
            if (playback == null) return;
            if (!playback.pauseContextActive)
            {
                playback.pauseRequested = false;
                playback.pauseOwnedByDialogue = false;
                return;
            }
            TickManager manager = Find.TickManager;
            bool shouldRestore = playback.pauseOwnedByDialogue && manager != null && !manager.ForcePaused;
            TimeSpeed restore = playback.playerRequestedPause || playback.wasPausedBeforeDialogue
                ? TimeSpeed.Paused
                : playback.restorePreviousTimeSpeed ? playback.previousTimeSpeed : TimeSpeed.Normal;
            playback.pauseContextActive = false;
            playback.pauseOwnedByDialogue = false;
            playback.pauseRequested = false;
            playback.pauseRestorePending = false;
            playback.pauseSuspendedForMap = false;
            if (shouldRestore) SetSpeed(manager, restore);
        }

        private static void ReleaseForMapSwitch(HistoricalDialoguePlayback playback)
        {
            TickManager manager = Find.TickManager;
            bool shouldRestore = playback.pauseOwnedByDialogue && manager != null && !manager.ForcePaused;
            TimeSpeed restore = playback.playerRequestedPause || playback.wasPausedBeforeDialogue
                ? TimeSpeed.Paused
                : playback.restorePreviousTimeSpeed ? playback.previousTimeSpeed : TimeSpeed.Normal;
            playback.pauseContextActive = false;
            playback.pauseOwnedByDialogue = false;
            playback.pauseRequested = true;
            playback.pauseRestorePending = false;
            if (shouldRestore) SetSpeed(manager, restore);
        }

        public static bool BlockSpeedChange(TimeSpeed requested)
        {
            if (internalSpeedChange) return false;
            HistoricalDialoguePlayback playback = HistoricalCinematicManager.Current?.ActiveInstances
                .Where(instance => instance.map == Find.CurrentMap && instance.dialoguePlayback != null)
                .Select(instance => instance.dialoguePlayback)
                .FirstOrDefault(item => item.pauseOwnedByDialogue && item.pauseContextActive);
            if (playback == null) return false;
            if (requested == TimeSpeed.Paused)
            {
                playback.playerRequestedPause = true;
                return false;
            }
            ShowBlockedMessage();
            return true;
        }

        private static void SetSpeed(TickManager manager, TimeSpeed speed)
        {
            if (manager == null) return;
            internalSpeedChange = true;
            try { manager.CurTimeSpeed = speed; }
            finally { internalSpeedChange = false; }
        }

        private static void ShowBlockedMessage()
        {
            if (Time.realtimeSinceStartup - lastBlockedMessageTime < 1.5f) return;
            lastBlockedMessageTime = Time.realtimeSinceStartup;
            Messages.Message("当前正在阅读历史对话。切换至连续演出模式即可恢复游戏。",
                MessageTypeDefOf.NeutralEvent, false);
        }
    }

    [HarmonyPatch(typeof(TickManager), "TogglePaused")]
    internal static class HistoricalDialoguePauseTogglePatch
    {
        private static bool Prefix()
        {
            if (HistoricalDialoguePauseController.BlockSpeedChange(TimeSpeed.Normal)) return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(TickManager), "set_CurTimeSpeed")]
    internal static class HistoricalDialogueTimeSpeedPatch
    {
        private static bool Prefix(TimeSpeed value) =>
            !HistoricalDialoguePauseController.BlockSpeedChange(value);
    }
}
