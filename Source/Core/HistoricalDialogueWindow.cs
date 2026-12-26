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
        private const float PanelHeight = 266f;
        private readonly string eventId;
        private bool minimized;
        private Vector2 bodyScrollPosition;
        private string lastBodyLineId;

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
                if (playback.Definition?.showHeader != false)
                    Widgets.Label(new Rect(12f, 4f, panel.width - 164f, 28f), Header(playback));
                if (Widgets.ButtonText(new Rect(panel.width - 146f, 2f, 92f, 30f), "展开")) minimized = false;
                if (playback.allowSkip && Widgets.ButtonText(new Rect(panel.width - 50f, 2f, 44f, 30f), "跳过")) playback.Skip();
                return;
            }

            HistoricalDialogueDef def = playback.Definition;
            HistoricalDialogueLine line = playback.CurrentLine;
            Pawn speaker = line == null ? null
                : HistoricalCinematicManager.Current?.GetActorPawn(instance, line.speakerActorId);
            HistoricalDialoguePresentation presentation = HistoricalPortraitResolver.Resolve(instance, line, speaker);
            bool showPortrait = presentation.portraitTexture != null
                && def?.showPortrait != false && line?.showPortrait != false;
            bool showHeader = def?.showHeader != false;
            float left = 14f;
            float contentX = showPortrait ? 132f : 14f;
            if (showPortrait)
            {
                Rect portraitRect = new Rect(left, 30f, 140f, 150f);
                GUI.DrawTexture(portraitRect, presentation.portraitTexture, ScaleMode.ScaleToFit);
            }

            string contentType = HistoricalDialogueController.ContentLabel(def?.contentType);
            string header = !string.IsNullOrWhiteSpace(def?.label) ? def.label : playback.inlineTitle;
            if (showHeader)
            {
                GUI.color = new Color(0.88f, 0.76f, 0.48f);
                Widgets.Label(new Rect(contentX, 6f, panel.width - contentX - 14f, 24f),
                    HeaderWithContentType(header, contentType));
                GUI.color = Color.white;
            }

            float textTop = showHeader ? 33f : 8f;
            string speakerName = presentation.displayName;
            string factionName = presentation.factionLabel;
            string speakerTitle = presentation.displayTitle;
            if (presentation.isRepresentativeDialogue && !string.IsNullOrWhiteSpace(speakerTitle))
                speakerName += "（" + speakerTitle + "）";
            if (!string.IsNullOrWhiteSpace(speakerName))
            {
                GUI.color = new Color(0.93f, 0.78f, 0.46f);
                Widgets.Label(new Rect(contentX, textTop, panel.width - contentX - 16f, 25f), speakerName);
                GUI.color = Color.white;
                textTop += 24f;
            }
            string role = presentation.isRepresentativeDialogue ? string.Empty
                : string.Join(" · ", new[] { speakerTitle, factionName }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
            if (!string.IsNullOrWhiteSpace(role))
            {
                Widgets.Label(new Rect(contentX, textTop, panel.width - contentX - 16f, 22f), role);
                textTop += 22f;
            }
            if (line?.showRepresentationNote == true && !string.IsNullOrWhiteSpace(presentation.representationNote))
            {
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(contentX, textTop, panel.width - contentX - 16f, 21f), presentation.representationNote);
                Text.Font = GameFont.Small;
                textTop += 19f;
            }
            if (!string.IsNullOrWhiteSpace(def?.sourceNote))
            {
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(contentX, textTop, panel.width - contentX - 16f, 21f), def.sourceNote);
                Text.Font = GameFont.Small;
                textTop += 19f;
            }

            Rect body = new Rect(contentX, textTop, panel.width - contentX - 16f,
                Mathf.Max(32f, panel.height - textTop - 88f));
            if (lastBodyLineId != line?.lineId)
            {
                lastBodyLineId = line?.lineId;
                bodyScrollPosition = Vector2.zero;
            }
            float bodyContentHeight = Mathf.Max(body.height, Text.CalcHeight(playback.RevealedText(), body.width - 20f));
            Widgets.BeginScrollView(body, ref bodyScrollPosition,
                new Rect(0f, 0f, body.width - 20f, bodyContentHeight), true);
            Widgets.Label(new Rect(0f, 0f, body.width - 24f, bodyContentHeight), playback.RevealedText());
            Widgets.EndScrollView();

            if (playback.blockingDialogue)
            {
            float pageY = panel.height - 64f;
            float settingsY = panel.height - 32f;
            if (playback.allowPreviousPage && Widgets.ButtonText(new Rect(14f, pageY, 84f, 27f),
                "◂ 上一页", true, playback.currentLineIndex > 0)
                && playback.currentLineIndex > 0)
            {
                if (playback.PreviousLine())
                    HistoricalCinematicManager.Current?.RefocusDialogueSpeaker(instance, playback);
            }
            Widgets.Label(new Rect(106f, pageY + 3f, 80f, 24f), (playback.currentLineIndex + 1) + " / " + playback.LineCount);
            if (Widgets.ButtonText(new Rect(190f, pageY, 84f, 27f), "下一页 ▸")) playback.RevealOrAdvance();
            float rightX = panel.width - 14f;
            bool endManualDialogue = playback.PlaybackMode == HistoricalDialoguePlaybackMode.ManualReading
                && playback.currentLineIndex >= playback.LineCount - 1
                && playback.revealedCharacterCount >= HistoricalDialoguePlayback.VisibleCharacterCount(playback.CurrentText);
            if (Widgets.ButtonText(new Rect(rightX - 114f, pageY, 114f, 27f),
                endManualDialogue ? "结束对话" : "继续演出 ▸"))
                playback.RevealOrAdvance();
            rightX -= 122f;
            if (playback.allowSkip && Widgets.ButtonText(new Rect(rightX - 66f, pageY, 66f, 27f), "跳过")) playback.Skip();

            if (playback.allowPlaybackModeSwitch && Widgets.ButtonText(new Rect(14f, settingsY, 142f, 27f),
                "模式：" + ModeLabel(playback.PlaybackMode) + " ▾"))
            {
                HistoricalDialoguePlaybackMode next = (HistoricalDialoguePlaybackMode)(((int)playback.PlaybackMode + 1) % 3);
                HistoricalCinematicManager.Current?.ChangeDialoguePlaybackMode(instance, playback, next);
            }
            if (playback.PlaybackMode != HistoricalDialoguePlaybackMode.ManualReading
                && Widgets.ButtonText(new Rect(164f, settingsY, 128f, 27f),
                    playback.autoAdvancePaused ? "自动翻页：暂停" : "自动翻页：开启"))
                playback.ToggleAutoAdvancePaused();
            if (playback.allowReadingSpeedChange)
            {
                float speedX = playback.PlaybackMode == HistoricalDialoguePlaybackMode.ManualReading ? 164f : 300f;
                if (Widgets.ButtonText(new Rect(speedX, settingsY, 100f, 27f), "速度 "
                    + playback.readingSpeedMultiplier.ToString("0.##") + "×"))
                {
                    float[] speeds = { 0.5f, 0.75f, 1f, 1.5f, 2f };
                    int current = Array.FindIndex(speeds, speed => Mathf.Abs(speed - playback.readingSpeedMultiplier) < 0.01f);
                    HistoricalCinematicManager.Current?.ChangeDialogueReadingSpeed(speeds[(current + 1) % speeds.Length]);
                }
            }
            float pauseX = panel.width - 112f;
            if (Widgets.ButtonText(new Rect(pauseX, settingsY, 98f, 27f), playback.dialoguePaused ? "继续阅读" : "暂停阅读"))
                playback.TogglePause();
            }
            if (Widgets.ButtonText(new Rect(panel.width - 28f, 4f, 22f, 22f), "—")) minimized = true;
        }

        private static string HeaderWithContentType(string header, string contentType)
        {
            if (string.IsNullOrWhiteSpace(header)) return contentType;
            return string.IsNullOrWhiteSpace(contentType)
                || header.IndexOf(contentType, StringComparison.OrdinalIgnoreCase) >= 0
                ? header : header + " · " + contentType;
        }

        private static string Header(HistoricalDialoguePlayback playback) =>
            playback.Definition?.label ?? playback.inlineTitle ?? "历史旁白";

        private static string ModeLabel(HistoricalDialoguePlaybackMode mode) => mode switch
        {
            HistoricalDialoguePlaybackMode.AutoReading => "自动阅读",
            HistoricalDialoguePlaybackMode.ContinuousPlayback => "连续演出",
            _ => "手动阅读"
        };
    }
}
