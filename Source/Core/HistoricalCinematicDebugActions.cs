using System.Linq;
using LudeonTK;
using Verse;
using Verse.Sound;

namespace RimHistory.Core
{
    public static class HistoricalCinematicDebugActions
    {
        [DebugAction("HCE", "Preview Lishan historical dialogue")]
        public static void PreviewLishanDialogue()
        {
            PreviewDialogue("HCE_Lishan_PreBattleDialogue", "dialogue");
        }

        [DebugAction("HCE", "Preview Lishan Prologue")]
        public static void PreviewLishanPrologue() => PreviewSection("prologue-wide-shot", "西周的黄昏",
            "HCE_Lishan_PrologueNarration", "prologue");

        [DebugAction("HCE", "Preview Lishan Army Entrance")]
        public static void PreviewLishanArmyEntrance() => PreviewSection("army-arrival-wide-shot", "大军抵达",
            "HCE_Lishan_ArmyArrivalNarration", "army entrance");

        [DebugAction("HCE", "Preview Lishan Battle Start")]
        public static void PreviewLishanBattleStart() => PreviewSection("battlefield-wide-before-battle", "战争前夕",
            "HCE_Lishan_BattleDeclaration", "battle start");

        [DebugAction("HCE", "Preview Lishan Epilogue")]
        public static void PreviewLishanEpilogue() => PreviewSection("epilogue-battlefield-shot", "西周覆灭",
            "HCE_Lishan_EpilogueNarration", "epilogue");

        private static void PreviewSection(string stageId, string title, string dialogueDefName, string label)
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager == null) return;
            if (!manager.TryStartCinematicPresentationPreview("HCE_Lishan_PreBattle", stageId,
                    title, out string presentationError)
                && stageId != "epilogue-battlefield-shot")
                Log.Warning("[RimHistory] Could not preview Lishan " + label + " camera: " + presentationError);
            if (stageId == "epilogue-battlefield-shot"
                && !manager.TryStartCinematicPresentationPreview("HCE_Lishan_Epilogue", stageId,
                    title, out presentationError))
                Log.Warning("[RimHistory] Could not preview Lishan " + label + " camera: " + presentationError);
            PreviewDialogue(dialogueDefName, label);
        }

        private static void PreviewDialogue(string defName, string label)
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartDialoguePreview(defName, out string error))
                Log.Warning("[RimHistory] Could not preview Lishan " + label + ": " + error);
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

        [DebugAction("HCE", "Preview cinematic title and camera")]
        public static void PreviewCinematicPresentation()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartPresentationPreview(out string error))
                Log.Warning("[RimHistory] Presentation preview failed: " + error);
        }

        [DebugAction("HCE", "Preview camera focus on selected pawn")]
        public static void PreviewCameraFocus()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (manager != null && !manager.TryStartCameraPreview(pawn, "Close", false, out string error))
                Log.Warning("[RimHistory] Camera focus preview failed: " + error);
        }

        [DebugAction("HCE", "Preview camera follow selected pawn")]
        public static void PreviewCameraFollow()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (manager != null && !manager.TryStartCameraPreview(pawn, "Medium", true, out string error))
                Log.Warning("[RimHistory] Camera follow preview failed: " + error);
        }

        [DebugAction("HCE", "Preview camera zoom Close")]
        public static void PreviewCameraZoomClose() => PreviewZoom("Close");
        [DebugAction("HCE", "Preview camera zoom Medium")]
        public static void PreviewCameraZoomMedium() => PreviewZoom("Medium");
        [DebugAction("HCE", "Preview camera zoom Wide")]
        public static void PreviewCameraZoomWide() => PreviewZoom("Wide");
        [DebugAction("HCE", "Preview camera zoom Overview")]
        public static void PreviewCameraZoomOverview() => PreviewZoom("Overview");

        private static void PreviewZoom(string preset)
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartZoomPreview(preset, out string error))
                Log.Warning("[RimHistory] Camera zoom preview failed: " + error);
        }

        [DebugAction("HCE", "Play historical test sound")]
        public static void PlayHistoricalTestSound()
        {
            SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail("MechanoidsWakeUp");
            if (sound == null) { Log.Warning("[RimHistory] Vanilla test SoundDef MechanoidsWakeUp was not found."); return; }
            SoundStarter.PlayOneShotOnCamera(sound, Find.CurrentMap);
        }

        [DebugAction("HCE", "Play historical test music")]
        public static void PlayHistoricalTestMusic()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartMusicPreview(out string error))
                Log.Warning("[RimHistory] Music preview failed: " + error);
        }

        [DebugAction("HCE", "Stop all historical presentation")]
        public static void StopAllHistoricalPresentation() => HistoricalCinematicManager.Current?.ResetPresentation();

        [DebugAction("HCE", "Toggle cinematic letterbox")]
        public static void ToggleCinematicLetterbox() => HistoricalCinematicManager.Current?.TogglePresentationLetterbox();

        [DebugAction("HCE", "Reset cinematic presentation")]
        public static void ResetCinematicPresentation() => HistoricalCinematicManager.Current?.ResetPresentation();
    }
}
