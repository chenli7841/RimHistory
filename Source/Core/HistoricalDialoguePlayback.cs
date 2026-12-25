using RimWorld;
using System;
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

    public sealed class HistoricalDialoguePlayback : IExposable
    {
        public string dialogueDefName;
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
                return NormalizeText(line.text);
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref dialogueDefName, "dialogueDefName");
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
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (dialogueDefName != null && Definition == null)
                {
                    state = HistoricalDialoguePlaybackState.Completed;
                    dialogueCompleted = true;
                }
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
            }
        }

        public static HistoricalDialoguePlayback FromDef(HistoricalDialogueDef def) => new HistoricalDialoguePlayback
        {
            dialogueDefName = def.defName,
            autoAdvance = def.autoAdvance,
            allowSkip = def.allowSkip,
            state = HistoricalDialoguePlaybackState.RevealingText,
            currentLineId = def.lines?.FirstOrDefault()?.lineId
        };

        public static HistoricalDialoguePlayback Narration(string title, string text, int durationTicks) =>
            new HistoricalDialoguePlayback
            {
                inlineTitle = title,
                inlineText = text,
                inlineDurationTicks = durationTicks,
                autoAdvance = true,
                allowSkip = true,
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
                    remainingHoldTime = line.durationTicks > 0 ? line.durationTicks / 60f
                        : Mathf.Clamp(visible * 8f / 60f, 2f, 10f);
                    if (autoAdvance && remainingHoldTime <= 0f) NextLine();
                }
            }
            else if (state == HistoricalDialoguePlaybackState.WaitingForAdvance && autoAdvance)
            {
                remainingHoldTime = Mathf.Max(0f, remainingHoldTime - unscaledSeconds);
                if (remainingHoldTime <= 0f) NextLine();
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
                remainingHoldTime = 0f;
                return true;
            }
            NextLine();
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

        public void ToggleAutoAdvance() => autoAdvance = !autoAdvance;
        public void Skip() => Complete(true);
        public void SkipCurrentLine()
        {
            if (!dialogueCompleted) NextLine();
        }

        private void NextLine()
        {
            HistoricalDialogueController.NotifyLineCompleted(ownerEventId, currentLineId);
            currentLineIndex++;
            elapsedPlaybackTime = 0f;
            remainingHoldTime = 0f;
            revealedCharacterCount = 0;
            if (currentLineIndex >= LineCount) { Complete(false); return; }
            currentLineId = CurrentLine?.lineId;
            state = dialoguePaused ? HistoricalDialoguePlaybackState.Paused
                : HistoricalDialoguePlaybackState.RevealingText;
            stateBeforePause = HistoricalDialoguePlaybackState.RevealingText;
            HistoricalDialogueController.NotifyLineStarted(CurrentLine);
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
