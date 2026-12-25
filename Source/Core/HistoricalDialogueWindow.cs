using RimWorld;
using System;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>A small non-modal subtitle panel. It only covers its own on-screen rectangle.</summary>
    internal sealed class HistoricalDialogueWindow : Window
    {
        private const float PanelHeight = 220f;
        private readonly string eventId;
        private bool minimized;
        private Pawn cachedPawn;
        private Texture cachedPortrait;

        public string EventId => eventId;

        public HistoricalDialogueWindow(string eventId)
        {
            this.eventId = eventId;
            forcePause = false;
            absorbInputAroundWindow = false;
            doWindowBackground = false;
            doCloseX = false;
            closeOnClickedOutside = false;
            closeOnAccept = false;
            closeOnCancel = false;
            layer = WindowLayer.GameUI;
            float width = Mathf.Min(1000f, Mathf.Max(600f, UI.screenWidth * 0.76f));
            windowRect = new Rect((UI.screenWidth - width) / 2f,
                UI.screenHeight - PanelHeight - 66f, width, PanelHeight);
        }

        public override Vector2 InitialSize => windowRect.size;

        public override void PreClose()
        {
            base.PreClose();
            HistoricalCinematicManager.Current?.DialogueWindowClosed(this);
        }

        public override void DoWindowContents(Rect inRect)
        {
            HistoricalCinematicInstance instance = HistoricalCinematicManager.Current?
                .ActiveDialogueInstance;
            if (instance == null || instance.eventId != eventId || instance.map != Find.CurrentMap)
            {
                Close(false);
                return;
            }
            HistoricalDialoguePlayback playback = instance.dialoguePlayback;
            if (playback == null || playback.dialogueCompleted) { Close(false); return; }

            Rect panel = new Rect(0f, 0f, inRect.width, inRect.height);
            Widgets.DrawWindowBackground(panel);
            Widgets.DrawBox(panel);
            if (minimized)
            {
                Widgets.Label(new Rect(12f, 4f, panel.width - 164f, 28f), Header(playback));
                if (Widgets.ButtonText(new Rect(panel.width - 146f, 2f, 92f, 30f), "展开")) minimized = false;
                if (playback.allowSkip && Widgets.ButtonText(new Rect(panel.width - 50f, 2f, 44f, 30f), "跳过")) playback.Skip();
                return;
            }

            HistoricalDialogueDef def = playback.Definition;
            HistoricalDialogueLine line = playback.CurrentLine;
            Pawn speaker = line == null ? null
                : HistoricalCinematicManager.Current?.GetActorPawn(instance, line.speakerActorId);
            bool showPortrait = speaker != null && def?.showPortrait != false && line?.showPortrait != false;
            float left = 14f;
            float contentX = showPortrait ? 132f : 14f;
            if (showPortrait)
            {
                Rect portraitRect = new Rect(left, 32f, 106f, 124f);
                Texture portrait = PortraitFor(speaker);
                if (portrait != null) GUI.DrawTexture(portraitRect, portrait, ScaleMode.ScaleToFit);
            }

            string contentType = HistoricalDialogueController.ContentLabel(def?.contentType);
            string header = !string.IsNullOrWhiteSpace(def?.label) ? def.label : playback.inlineTitle;
            GUI.color = new Color(0.88f, 0.76f, 0.48f);
            Widgets.Label(new Rect(contentX, 6f, panel.width - contentX - 14f, 24f),
                string.IsNullOrWhiteSpace(header) ? contentType : header + " · " + contentType);
            GUI.color = Color.white;

            float textTop = 33f;
            string speakerName = line?.speakerNameOverride;
            string factionName = line?.speakerFactionLabel;
            string speakerTitle = line?.speakerTitle;
            if (speaker != null)
            {
                if (string.IsNullOrWhiteSpace(speakerName)) speakerName = speaker.LabelShortCap;
                if (string.IsNullOrWhiteSpace(factionName)) factionName = speaker.Faction?.Name;
            }
            if (!string.IsNullOrWhiteSpace(speakerName))
            {
                GUI.color = new Color(0.93f, 0.78f, 0.46f);
                Widgets.Label(new Rect(contentX, textTop, panel.width - contentX - 16f, 25f), speakerName);
                GUI.color = Color.white;
                textTop += 24f;
            }
            string role = string.Join(" · ", new[] { speakerTitle, factionName }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            if (!string.IsNullOrWhiteSpace(role))
            {
                Widgets.Label(new Rect(contentX, textTop, panel.width - contentX - 16f, 22f), role);
                textTop += 22f;
            }
            if (!string.IsNullOrWhiteSpace(def?.sourceNote))
            {
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(contentX, textTop, panel.width - contentX - 16f, 21f), def.sourceNote);
                Text.Font = GameFont.Small;
                textTop += 19f;
            }

            Rect body = new Rect(contentX, textTop, panel.width - contentX - 16f,
                Mathf.Max(32f, panel.height - textTop - 42f));
            GUI.BeginGroup(body);
            Widgets.Label(new Rect(0f, 0f, body.width, body.height), playback.RevealedText());
            GUI.EndGroup();

            float bottomY = panel.height - 34f;
            Widgets.Label(new Rect(14f, bottomY + 3f, 70f, 24f), (playback.currentLineIndex + 1) + " / " + playback.LineCount);
            float buttonX = 92f;
            if (Widgets.ButtonText(new Rect(buttonX, bottomY, 108f, 28f), playback.autoAdvance ? "自动播放：开" : "自动播放：关"))
                playback.ToggleAutoAdvance();
            buttonX += 116f;
            if (Widgets.ButtonText(new Rect(buttonX, bottomY, 74f, 28f), playback.dialoguePaused ? "继续播放" : "暂停"))
                playback.TogglePause();
            buttonX += 82f;
            if (playback.allowSkip && Widgets.ButtonText(new Rect(buttonX, bottomY, 60f, 28f), "跳过")) playback.Skip();
            if (Widgets.ButtonText(new Rect(panel.width - 112f, bottomY, 98f, 28f), "继续 ▸"))
                playback.RevealOrAdvance();
            if (Widgets.ButtonText(new Rect(panel.width - 28f, 4f, 22f, 22f), "—")) minimized = true;
        }

        private Texture PortraitFor(Pawn pawn)
        {
            if (pawn != cachedPawn)
            {
                cachedPawn = pawn;
                cachedPortrait = pawn == null ? null : PortraitsCache.Get(pawn, new Vector2(110f, 124f), Rot4.South);
            }
            return cachedPortrait;
        }

        private static string Header(HistoricalDialoguePlayback playback) =>
            playback.Definition?.label ?? playback.inlineTitle ?? "历史旁白";
    }
}
