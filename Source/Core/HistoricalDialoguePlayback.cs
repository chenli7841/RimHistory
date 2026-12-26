using RimWorld;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalDialoguePlaybackState
    {
        Inactive,
        RevealingText,
        WaitingForAdvance,
        Paused,
        Completed,
        Aborted
    }

    public enum HistoricalDialoguePlaybackMode
    {
        ManualReading,
        AutoReading,
        ContinuousPlayback
    }

    public sealed class HistoricalDialogueRuntimeText : IExposable
    {
        public string lineId;
        public string text;
        public void ExposeData()
        {
            Scribe_Values.Look(ref lineId, "lineId");
            Scribe_Values.Look(ref text, "text");
        }
    }

    public sealed class HistoricalDialoguePlayback : IExposable
    {
        public string dialogueDefName;
        public List<HistoricalDialogueRuntimeText> runtimeLineTextOverrides = new List<HistoricalDialogueRuntimeText>();
        public string inlineText;
        public string inlineTitle;
        public string ownerEventId;
        public int inlineDurationTicks;
        public string currentLineId;
        public int currentLineIndex;
        public int revealedCharacterCount;
        public float elapsedPlaybackTime;
        public float remainingHoldTime;
        public HistoricalDialoguePlaybackState state = HistoricalDialoguePlaybackState.Inactive;
        public HistoricalDialoguePlaybackState stateBeforePause = HistoricalDialoguePlaybackState.RevealingText;
        public bool autoAdvance = true;
        public bool dialoguePaused;
        public bool dialogueCompleted;
        public bool dialogueSkipped;
        public bool showPanel = true;
        public bool allowSkip = true;
        public bool ignoreMissingSpeakers;
        public string playbackMode = "";
        public float readingSpeedMultiplier = 1f;
        public int highestReachedLineIndex = -1;
        public string highestReachedLineId;
        public int highestCompletedLineIndex = -1;
        public bool autoAdvancePaused;
        public bool blockingDialogue = true;
        public bool allowPreviousPage = true;
        public bool allowPlaybackModeSwitch = true;
        public bool allowReadingSpeedChange = true;
        public bool restorePreviousTimeSpeed = true;
        public bool refocusCameraWhenReviewing;
        public bool pauseRequested;
        public bool pauseOwnedByDialogue;
        public bool pauseContextActive;
        public bool wasPausedBeforeDialogue;
        public bool playerRequestedPause;
        public bool pauseRestorePending;
        public bool pauseSuspendedForMap;
        public TimeSpeed previousTimeSpeed = TimeSpeed.Normal;

        public HistoricalDialogueDef Definition => DefDatabase<HistoricalDialogueDef>.GetNamedSilentFail(dialogueDefName);
        public int LineCount => Definition?.lines?.Count ?? (!string.IsNullOrWhiteSpace(inlineText) ? 1 : 0);
        public HistoricalDialogueLine CurrentLine => Definition?.lines != null && currentLineIndex >= 0
            && currentLineIndex < Definition.lines.Count ? Definition.lines[currentLineIndex]
            : !string.IsNullOrWhiteSpace(inlineText) && currentLineIndex == 0
                ? new HistoricalDialogueLine { lineId = "inline", text = inlineText, durationTicks = inlineDurationTicks, showPortrait = false }
                : null;
        public string CurrentText
        {
            get
            {
                HistoricalDialogueLine line = CurrentLine;
                if (line == null) return string.Empty;
                if (!string.IsNullOrWhiteSpace(line.textKey))
                {
                    string translated = line.textKey.Translate().ToString();
                    if (!string.Equals(translated, line.textKey, StringComparison.Ordinal)) return translated;
                }
                return NormalizeText(runtimeLineTextOverrides?.FirstOrDefault(item => item?.lineId == line.lineId)?.text ?? line.text);
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref dialogueDefName, "dialogueDefName");
            Scribe_Collections.Look(ref runtimeLineTextOverrides, "runtimeLineTextOverrides", LookMode.Deep);
            Scribe_Values.Look(ref inlineText, "inlineText");
            Scribe_Values.Look(ref inlineTitle, "inlineTitle");
            Scribe_Values.Look(ref ownerEventId, "ownerEventId");
            Scribe_Values.Look(ref inlineDurationTicks, "inlineDurationTicks", 0);
            Scribe_Values.Look(ref currentLineId, "currentLineId");
            Scribe_Values.Look(ref currentLineIndex, "currentLineIndex", 0);
            Scribe_Values.Look(ref revealedCharacterCount, "revealedCharacterCount", 0);
            Scribe_Values.Look(ref elapsedPlaybackTime, "elapsedPlaybackTime", 0f);
            Scribe_Values.Look(ref remainingHoldTime, "remainingHoldTime", 0f);
            Scribe_Values.Look(ref state, "playbackState", HistoricalDialoguePlaybackState.Inactive);
            Scribe_Values.Look(ref stateBeforePause, "stateBeforePause", HistoricalDialoguePlaybackState.RevealingText);
            Scribe_Values.Look(ref autoAdvance, "autoAdvance", true);
            Scribe_Values.Look(ref dialoguePaused, "dialoguePaused", false);
            Scribe_Values.Look(ref dialogueCompleted, "dialogueCompleted", false);
            Scribe_Values.Look(ref dialogueSkipped, "dialogueSkipped", false);
            Scribe_Values.Look(ref showPanel, "showPanel", true);
            Scribe_Values.Look(ref allowSkip, "allowSkip", true);
            Scribe_Values.Look(ref ignoreMissingSpeakers, "ignoreMissingSpeakers", false);
            Scribe_Values.Look(ref playbackMode, "playbackMode");
            Scribe_Values.Look(ref readingSpeedMultiplier, "readingSpeedMultiplier", 1f);
            Scribe_Values.Look(ref highestReachedLineIndex, "highestReachedLineIndex", -1);
            Scribe_Values.Look(ref highestReachedLineId, "highestReachedLineId");
            Scribe_Values.Look(ref highestCompletedLineIndex, "highestCompletedLineIndex", -1);
            Scribe_Values.Look(ref autoAdvancePaused, "autoAdvancePaused", false);
            Scribe_Values.Look(ref blockingDialogue, "blockingDialogue", true);
            Scribe_Values.Look(ref allowPreviousPage, "allowPreviousPage", true);
            Scribe_Values.Look(ref allowPlaybackModeSwitch, "allowPlaybackModeSwitch", true);
            Scribe_Values.Look(ref allowReadingSpeedChange, "allowReadingSpeedChange", true);
            Scribe_Values.Look(ref restorePreviousTimeSpeed, "restorePreviousTimeSpeed", true);
            Scribe_Values.Look(ref refocusCameraWhenReviewing, "refocusCameraWhenReviewing", false);
            Scribe_Values.Look(ref pauseRequested, "pauseRequested", false);
            Scribe_Values.Look(ref pauseOwnedByDialogue, "pauseOwnedByDialogue", false);
            Scribe_Values.Look(ref pauseContextActive, "pauseContextActive", false);
            Scribe_Values.Look(ref wasPausedBeforeDialogue, "wasPausedBeforeDialogue", false);
            Scribe_Values.Look(ref playerRequestedPause, "playerRequestedPause", false);
            Scribe_Values.Look(ref pauseSuspendedForMap, "pauseSuspendedForMap", false);
            Scribe_Values.Look(ref previousTimeSpeed, "previousTimeSpeed", TimeSpeed.Normal);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (dialogueDefName != null && Definition == null)
                {
                    state = HistoricalDialoguePlaybackState.Completed;
                    dialogueCompleted = true;
                }
                runtimeLineTextOverrides = runtimeLineTextOverrides?.Where(item => item != null && !item.lineId.NullOrEmpty()).ToList()
                    ?? new List<HistoricalDialogueRuntimeText>();
                if (Definition?.lines != null && !string.IsNullOrWhiteSpace(currentLineId))
                {
                    int lineById = Definition.lines.FindIndex(line => line?.lineId == currentLineId);
                    if (lineById >= 0) currentLineIndex = lineById;
                    else if (currentLineIndex < 0 || currentLineIndex >= Definition.lines.Count)
                    {
                        dialogueCompleted = true;
                        state = HistoricalDialoguePlaybackState.Completed;
                    }
                }
                currentLineIndex = Math.Max(0, Math.Min(currentLineIndex, Math.Max(0, LineCount - 1)));
                currentLineId = CurrentLine?.lineId;
                revealedCharacterCount = Math.Max(0, Math.Min(revealedCharacterCount, VisibleCharacterCount(CurrentText)));
                readingSpeedMultiplier = NormalizeReadingSpeed(readingSpeedMultiplier);
                if (string.IsNullOrWhiteSpace(playbackMode))
                    playbackMode = autoAdvance ? nameof(HistoricalDialoguePlaybackMode.ContinuousPlayback)
                        : nameof(HistoricalDialoguePlaybackMode.ManualReading);
                if (highestReachedLineIndex < 0) highestReachedLineIndex = currentLineIndex;
                highestReachedLineIndex = Math.Max(currentLineIndex,
                    Math.Min(highestReachedLineIndex, Math.Max(0, LineCount - 1)));
                highestCompletedLineIndex = Math.Max(-1,
                    Math.Min(highestCompletedLineIndex, Math.Max(-1, LineCount - 1)));
                if (highestCompletedLineIndex < 0 && currentLineIndex > 0)
                    highestCompletedLineIndex = currentLineIndex - 1;
                highestReachedLineId = Definition?.lines?.ElementAtOrDefault(highestReachedLineIndex)?.lineId
                    ?? (highestReachedLineIndex == 0 && LineCount == 1 ? "inline" : highestReachedLineId);
                pauseRestorePending = pauseContextActive && pauseRequested && !dialogueCompleted;
                pauseContextActive = false;
                pauseOwnedByDialogue = false;
            }
        }

        public static HistoricalDialoguePlayback FromDef(HistoricalDialogueDef def) => new HistoricalDialoguePlayback
        {
            dialogueDefName = def.defName,
            autoAdvance = def.autoAdvance,
            playbackMode = def.playbackMode,
            allowSkip = def.allowSkip,
            state = HistoricalDialoguePlaybackState.RevealingText,
            currentLineId = def.lines?.FirstOrDefault()?.lineId,
            highestReachedLineIndex = 0,
            highestReachedLineId = def.lines?.FirstOrDefault()?.lineId,
            allowPreviousPage = def.allowPreviousPage,
            allowPlaybackModeSwitch = def.allowPlaybackModeSwitch,
            allowReadingSpeedChange = def.allowReadingSpeedChange,
            restorePreviousTimeSpeed = def.restorePreviousTimeSpeed,
            refocusCameraWhenReviewing = def.refocusCameraWhenReviewing
        };

        public static HistoricalDialoguePlayback Narration(string title, string text, int durationTicks) =>
            new HistoricalDialoguePlayback
            {
                inlineTitle = title,
                inlineText = text,
                inlineDurationTicks = durationTicks,
                autoAdvance = true,
                allowSkip = true,
                playbackMode = nameof(HistoricalDialoguePlaybackMode.ContinuousPlayback),
                blockingDialogue = false,
                allowPlaybackModeSwitch = false,
                allowReadingSpeedChange = false,
                state = HistoricalDialoguePlaybackState.RevealingText,
                remainingHoldTime = durationTicks > 0 ? durationTicks / 60f : 0f,
                currentLineId = "inline"
            };

        public void Update(float unscaledSeconds)
        {
            if (dialogueCompleted || dialoguePaused || unscaledSeconds <= 0f) return;
            HistoricalDialogueLine line = CurrentLine;
            if (line == null) { Complete(false); return; }
            string text = CurrentText;
            int visible = VisibleCharacterCount(text);
            if (state == HistoricalDialoguePlaybackState.RevealingText)
            {
                elapsedPlaybackTime += unscaledSeconds;
                revealedCharacterCount = Math.Min(visible, (int)(elapsedPlaybackTime * 15f));
                if (revealedCharacterCount >= visible)
                {
                    revealedCharacterCount = visible;
                    state = HistoricalDialoguePlaybackState.WaitingForAdvance;
                    remainingHoldTime = BaseReadingDuration(line, visible) / NormalizeReadingSpeed(readingSpeedMultiplier);
                    if (autoAdvance && !autoAdvancePaused && remainingHoldTime <= 0f) AdvanceLine();
                }
            }
            else if (state == HistoricalDialoguePlaybackState.WaitingForAdvance && autoAdvance
                && !autoAdvancePaused && PlaybackMode != HistoricalDialoguePlaybackMode.ManualReading)
            {
                remainingHoldTime = Mathf.Max(0f, remainingHoldTime - unscaledSeconds);
                if (remainingHoldTime <= 0f) AdvanceLine();
            }
        }

        public bool RevealOrAdvance()
        {
            if (dialogueCompleted) return false;
            if (state == HistoricalDialoguePlaybackState.RevealingText
                || (state == HistoricalDialoguePlaybackState.Paused
                    && stateBeforePause == HistoricalDialoguePlaybackState.RevealingText))
            {
                revealedCharacterCount = VisibleCharacterCount(CurrentText);
                stateBeforePause = HistoricalDialoguePlaybackState.WaitingForAdvance;
                if (!dialoguePaused) state = HistoricalDialoguePlaybackState.WaitingForAdvance;
                remainingHoldTime = PlaybackMode == HistoricalDialoguePlaybackMode.ManualReading ? 0f
                    : BaseReadingDuration(CurrentLine, revealedCharacterCount) / NormalizeReadingSpeed(readingSpeedMultiplier);
                return true;
            }
            AdvanceLine();
            return true;
        }

        public void TogglePause()
        {
            if (dialogueCompleted) return;
            if (!dialoguePaused)
            {
                stateBeforePause = state;
                dialoguePaused = true;
                state = HistoricalDialoguePlaybackState.Paused;
            }
            else
            {
                dialoguePaused = false;
                state = stateBeforePause;
            }
        }

        public HistoricalDialoguePlaybackMode PlaybackMode => Enum.TryParse(playbackMode, out HistoricalDialoguePlaybackMode mode)
            ? mode : HistoricalDialoguePlaybackMode.ManualReading;

        public void SetPlaybackMode(HistoricalDialoguePlaybackMode mode)
        {
            playbackMode = mode.ToString();
            autoAdvance = mode != HistoricalDialoguePlaybackMode.ManualReading;
            if (mode == HistoricalDialoguePlaybackMode.ManualReading) autoAdvancePaused = false;
        }

        public void SetReadingSpeed(float multiplier)
        {
            float oldSpeed = NormalizeReadingSpeed(readingSpeedMultiplier);
            float newSpeed = NormalizeReadingSpeed(multiplier);
            if (state == HistoricalDialoguePlaybackState.WaitingForAdvance && oldSpeed > 0f)
                remainingHoldTime *= oldSpeed / newSpeed;
            readingSpeedMultiplier = newSpeed;
        }

        public void ToggleAutoAdvance() => SetPlaybackMode(PlaybackMode == HistoricalDialoguePlaybackMode.ManualReading
            ? HistoricalDialoguePlaybackMode.AutoReading : HistoricalDialoguePlaybackMode.ManualReading);

        public bool PreviousLine()
        {
            if (dialogueCompleted || !allowPreviousPage || currentLineIndex <= 0) return false;
            currentLineIndex--;
            currentLineId = CurrentLine?.lineId;
            revealedCharacterCount = VisibleCharacterCount(CurrentText);
            elapsedPlaybackTime = revealedCharacterCount / 15f;
            state = dialoguePaused ? HistoricalDialoguePlaybackState.Paused : HistoricalDialoguePlaybackState.WaitingForAdvance;
            stateBeforePause = HistoricalDialoguePlaybackState.WaitingForAdvance;
            remainingHoldTime = BaseReadingDuration(CurrentLine, revealedCharacterCount)
                / NormalizeReadingSpeed(readingSpeedMultiplier);
            return true;
        }

        public void ToggleAutoAdvancePaused()
        {
            if (PlaybackMode != HistoricalDialoguePlaybackMode.ManualReading)
                autoAdvancePaused = !autoAdvancePaused;
        }

        public void Skip() => Complete(true);

        public void SkipCurrentLine()
        {
            if (!dialogueCompleted) AdvanceLine();
        }

        private void AdvanceLine()
        {
            if (currentLineIndex > highestCompletedLineIndex)
            {
                highestCompletedLineIndex = currentLineIndex;
                HistoricalDialogueController.NotifyLineCompleted(ownerEventId, currentLineId);
            }
            currentLineIndex++;
            elapsedPlaybackTime = 0f;
            remainingHoldTime = 0f;
            revealedCharacterCount = 0;
            if (currentLineIndex >= LineCount) { Complete(false); return; }
            currentLineId = CurrentLine?.lineId;
            if (currentLineIndex > highestReachedLineIndex)
            {
                highestReachedLineIndex = currentLineIndex;
                highestReachedLineId = currentLineId;
                state = dialoguePaused ? HistoricalDialoguePlaybackState.Paused
                    : HistoricalDialoguePlaybackState.RevealingText;
                stateBeforePause = HistoricalDialoguePlaybackState.RevealingText;
                HistoricalDialogueController.NotifyLineStarted(CurrentLine);
            }
            else
            {
                revealedCharacterCount = VisibleCharacterCount(CurrentText);
                elapsedPlaybackTime = revealedCharacterCount / 15f;
                remainingHoldTime = BaseReadingDuration(CurrentLine, revealedCharacterCount)
                    / NormalizeReadingSpeed(readingSpeedMultiplier);
                state = dialoguePaused ? HistoricalDialoguePlaybackState.Paused
                    : HistoricalDialoguePlaybackState.WaitingForAdvance;
                stateBeforePause = HistoricalDialoguePlaybackState.WaitingForAdvance;
            }
        }

        private void Complete(bool skipped)
        {
            dialogueCompleted = true;
            dialogueSkipped = skipped;
            state = skipped ? HistoricalDialoguePlaybackState.Aborted : HistoricalDialoguePlaybackState.Completed;
            dialoguePaused = false;
            HistoricalDialogueController.NotifyCompleted(ownerEventId, skipped);
        }

        public string RevealedText()
        {
            string text = CurrentText;
            int[] starts = StringInfo.ParseCombiningCharacters(text);
            int count = Math.Min(revealedCharacterCount, starts.Length);
            if (count >= starts.Length) return text;
            return count == 0 ? string.Empty : text.Substring(0, starts[count]);
        }

        public static int VisibleCharacterCount(string text) => string.IsNullOrEmpty(text)
            ? 0 : StringInfo.ParseCombiningCharacters(text).Length;

        private static string NormalizeText(string text) => string.IsNullOrWhiteSpace(text)
            ? string.Empty : string.Join(" ", text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        public static float NormalizeReadingSpeed(float speed) => new[] { 0.5f, 0.75f, 1f, 1.5f, 2f }
            .OrderBy(candidate => Mathf.Abs(candidate - speed)).First();

        private static float BaseReadingDuration(HistoricalDialogueLine line, int visible) =>
            line?.durationTicks > 0 ? line.durationTicks / 60f : Mathf.Clamp(visible * 8f / 60f, 2f, 10f);
    }

    public static class HistoricalDialogueController
    {
        public static event Action<string, string> DialogueStarted;
        public static event Action<string, string> DialogueLineStarted;
        public static event Action<string, string> DialogueLineCompleted;
        public static event Action<string> DialogueCompleted;
        public static event Action<string> DialogueSkipped;
        public static event Action<string> DialogueAborted;

        public static void NotifyStarted(string eventId, HistoricalDialoguePlayback playback)
        {
            DialogueStarted?.Invoke(eventId, playback.dialogueDefName);
            NotifyLineStarted(playback.CurrentLine);
        }

        public static void NotifyLineStarted(HistoricalDialogueLine line)
        {
            HistoricalCinematicManager.Current?.ShowSpeechBubbleForCurrentLine(line);
            DialogueLineStarted?.Invoke(line?.speakerActorId, line?.lineId);
        }

        public static void NotifyLineCompleted(string eventId, string lineId) =>
            DialogueLineCompleted?.Invoke(eventId, lineId);

        public static void NotifyCompleted(string eventId, bool skipped)
        {
            if (skipped) DialogueSkipped?.Invoke(eventId);
            else DialogueCompleted?.Invoke(eventId);
        }

        public static void NotifyAborted(string eventId) => DialogueAborted?.Invoke(eventId);

        public static string ContentLabel(string type) => type == "HistoricalRecord" ? "历史记载"
            : type == "DramaticReconstruction" ? "文学演绎" : "历史叙述";

        public static string BubbleText(HistoricalDialogueDef def, HistoricalDialogueLine line, string text)
        {
            if (line == null || string.IsNullOrWhiteSpace(line.speakerActorId)
                || !(line.showSpeechBubble || def?.showSpeechBubble == true)) return null;
            string bubble = string.IsNullOrWhiteSpace(line.bubbleText) ? text : line.bubbleText;
            bubble = bubble?.Trim();
            return !string.IsNullOrWhiteSpace(bubble) && HistoricalDialoguePlayback.VisibleCharacterCount(bubble) <= 20
                ? bubble : null;
        }
    }
}
