using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalDialogueDef : Def
    {
        public string contentType = "HistoricalNarration";
        public string sourceNote;
        public List<HistoricalDialogueLine> lines = new List<HistoricalDialogueLine>();
        public bool autoAdvance = true;
        public bool allowSkip = true;
        public bool showPortrait = true;
        public bool showHeader = true;
        public bool showSpeechBubble;
        public string playbackMode;
        public bool pauseGame = true;
        public bool allowPreviousPage = true;
        public bool allowPlaybackModeSwitch = true;
        public bool allowReadingSpeedChange = true;
        public bool restorePreviousTimeSpeed = true;
        public bool refocusCameraWhenReviewing;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (lines == null || lines.Count == 0) yield return "HistoricalDialogueDef must contain at least one line.";
            foreach (HistoricalDialogueLine line in lines ?? new List<HistoricalDialogueLine>())
            {
                if (line == null) { yield return "Dialogue lines cannot be null."; continue; }
                if (string.IsNullOrWhiteSpace(line.lineId)) yield return "Every dialogue line requires lineId.";
                if (string.IsNullOrWhiteSpace(line.text) && string.IsNullOrWhiteSpace(line.textKey))
                    yield return "Every dialogue line requires text or textKey.";
            }
            if (lines != null && lines.Where(line => line != null && !string.IsNullOrWhiteSpace(line.lineId))
                .GroupBy(line => line.lineId).Any(group => group.Count() > 1))
                yield return "lineId values must be unique within a dialogue definition.";
        }
    }

    public sealed class HistoricalDialogueLine
    {
        public string lineId;
        public string speakerActorId;
        public string representedCharacterId;
        public string representedActorId;
        public string portraitVariant;
        public string portraitPath;
        public string speakerNameOverride;
        public string speakerTitle;
        public string speakerFactionLabel;
        public string representationNote;
        public bool showRepresentationNote;
        public string text;
        public string textKey;
        public string bubbleText;
        public int durationTicks;
        public bool showPortrait = true;
        public bool showSpeechBubble;
        public bool requireSpeaker;
    }
}
