using System.Linq;
using LudeonTK;
using Verse;

namespace RimHistory.Core
{
    public static class HistoricalCinematicDebugActions
    {
        [DebugAction("HCE", "Preview Lishan historical dialogue")]
        public static void PreviewLishanDialogue()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartDialoguePreview("HCE_Lishan_PreBattleDialogue", out string error))
                Log.Warning("[RimHistory] Could not preview dialogue: " + error);
        }

        [DebugAction("HCE", "Inspect dialogue state")]
        public static void InspectDialogueState()
        {
            HistoricalCinematicInstance instance = HistoricalCinematicManager.Current?.ActiveDialogueInstance;
            HistoricalDialoguePlayback playback = instance?.dialoguePlayback;
            if (playback == null) { Log.Message("[RimHistory] No active dialogue."); return; }
            Log.Message("[RimHistory] Dialogue=" + playback.dialogueDefName + " line="
                + (playback.currentLineIndex + 1) + "/" + playback.LineCount + " speaker="
                + playback.CurrentLine?.speakerActorId + " state=" + playback.state + " auto="
                + playback.autoAdvance + " paused=" + playback.dialoguePaused + " remaining="
                + playback.remainingHoldTime.ToString("0.0") + "s.");
        }

        [DebugAction("HCE", "Advance dialogue line")]
        public static void AdvanceDialogueLine() =>
            HistoricalCinematicManager.Current?.ActiveDialogueInstance?.dialoguePlayback?.RevealOrAdvance();

        [DebugAction("HCE", "Toggle dialogue speech bubbles")]
        public static void ToggleDialogueSpeechBubbles() => HistoricalCinematicManager.Current?.ToggleSpeechBubbles();

        [DebugAction("HCE", "Start Lishan cinematic preview")]
        public static void StartLishanPreview()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            Map map = Find.CurrentMap;
            if (manager == null || map == null)
            {
                Log.Warning("[RimHistory] Open a map with Lishan historical markers before starting the HCE preview.");
                return;
            }
            if (!manager.TryStartPreview("HCE_Lishan_PreBattle", map, out string error))
                Log.Warning("[RimHistory] Could not start HCE preview: " + error);
        }

        [DebugAction("HCE", "Inspect active cinematic")]
        public static void InspectActiveCinematic()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            HistoricalCinematicInstance instance = manager?.ActiveInstances.FirstOrDefault();
            if (instance == null)
            {
                Log.Message("[RimHistory] No active HCE instance.");
                return;
            }
            HistoricalCinematicDef def = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(instance.cinematicDefName);
            string stage = def?.stages != null && instance.currentStageIndex >= 0
                && instance.currentStageIndex < def.stages.Count ? def.stages[instance.currentStageIndex].type : "Complete";
            Log.Message("[RimHistory] HCE " + instance.cinematicDefName + " event=" + instance.eventId
                + " state=" + instance.state + " stage=" + stage + " elapsed=" + instance.stageElapsedTicks
                + " actors=" + instance.actors.Count + " held=" + instance.actors.Count(actor => actor.holding)
                + " moving=" + instance.actors.Count(actor => actor.pawn?.pather?.Moving == true) + ".");
        }

        [DebugAction("HCE", "Complete current cinematic stage")]
        public static void CompleteCurrentStage()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            HistoricalCinematicInstance instance = manager?.ActiveInstances.FirstOrDefault();
            if (instance != null) manager.CompleteCurrentStage(instance);
        }

        [DebugAction("HCE", "Release all cinematic actors")]
        public static void ReleaseAllActors()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            foreach (HistoricalCinematicInstance instance in manager?.ActiveInstances.ToList()
                ?? Enumerable.Empty<HistoricalCinematicInstance>())
                manager.ReleaseAllActors(instance);
        }

        [DebugAction("HCE", "Abort active cinematic")]
        public static void AbortActiveCinematic()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            HistoricalCinematicInstance instance = manager?.ActiveInstances.FirstOrDefault();
            if (instance != null) manager.AbortForEvent(instance.eventId, "aborted from Dev Mode");
        }
    }
}
