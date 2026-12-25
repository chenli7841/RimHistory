using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimHistory.Core
{
    /// <summary>Saveable intent for audiovisual presentation. Unity and audio runtime objects are never serialized.</summary>
    public sealed class HistoricalCinematicPresentationState : IExposable
    {
        public bool autoCameraEnabled = true;
        public bool autoCameraManuallyDisabled;
        public bool cameraTransitioning;
        public bool cameraFollowing;
        public string cameraActorId;
        public string lastDialogueSpeakerId;
        public Vector3 cameraStartPosition;
        public Vector3 cameraTargetPosition;
        public float cameraStartSize;
        public float cameraTargetSize;
        public float cameraElapsed;
        public float cameraDuration;
        public string title;
        public string subtitle;
        public string dateText;
        public string locationText;
        public float titleElapsed;
        public float titleDuration;
        public float titleFadeIn;
        public float titleFadeOut;
        public float fadeOpacity;
        public float fadeStartOpacity;
        public float fadeTargetOpacity;
        public float fadeElapsed;
        public float fadeDuration;
        public bool letterboxEnabled;
        public float presentationWaitElapsed;
        public float presentationWaitDuration;
        public string activeMusicId;
        public string previousMusicId;
        public float musicVolumeMultiplier = 1f;
        public float originalMusicVolume = 1f;
        public bool originalMusicVolumeCaptured;
        public bool musicLoop = true;
        public bool musicFadeActive;
        public bool musicStopAfterFade;
        public float musicFadeElapsed;
        public float musicFadeDuration;
        public float musicFadeFrom;
        public float musicFadeTo = 1f;
        public bool audioDisabledForInstance;
        public bool musicRestored;

        public void ExposeData()
        {
            Scribe_Values.Look(ref autoCameraEnabled, "autoCameraEnabled", true);
            Scribe_Values.Look(ref autoCameraManuallyDisabled, "autoCameraManuallyDisabled", false);
            Scribe_Values.Look(ref cameraTransitioning, "cameraTransitioning", false);
            Scribe_Values.Look(ref cameraFollowing, "cameraFollowing", false);
            Scribe_Values.Look(ref cameraActorId, "cameraActorId");
            Scribe_Values.Look(ref lastDialogueSpeakerId, "lastDialogueSpeakerId");
            Scribe_Values.Look(ref cameraStartPosition, "cameraStartPosition");
            Scribe_Values.Look(ref cameraTargetPosition, "cameraTargetPosition");
            Scribe_Values.Look(ref cameraStartSize, "cameraStartSize", 0f);
            Scribe_Values.Look(ref cameraTargetSize, "cameraTargetSize", 0f);
            Scribe_Values.Look(ref cameraElapsed, "cameraElapsed", 0f);
            Scribe_Values.Look(ref cameraDuration, "cameraDuration", 0f);
            Scribe_Values.Look(ref title, "title");
            Scribe_Values.Look(ref subtitle, "subtitle");
            Scribe_Values.Look(ref dateText, "dateText");
            Scribe_Values.Look(ref locationText, "locationText");
            Scribe_Values.Look(ref titleElapsed, "titleElapsed", 0f);
            Scribe_Values.Look(ref titleDuration, "titleDuration", 0f);
            Scribe_Values.Look(ref titleFadeIn, "titleFadeIn", 0f);
            Scribe_Values.Look(ref titleFadeOut, "titleFadeOut", 0f);
            Scribe_Values.Look(ref fadeOpacity, "fadeOpacity", 0f);
            Scribe_Values.Look(ref fadeStartOpacity, "fadeStartOpacity", 0f);
            Scribe_Values.Look(ref fadeTargetOpacity, "fadeTargetOpacity", 0f);
            Scribe_Values.Look(ref fadeElapsed, "fadeElapsed", 0f);
            Scribe_Values.Look(ref fadeDuration, "fadeDuration", 0f);
            Scribe_Values.Look(ref letterboxEnabled, "letterboxEnabled", false);
            Scribe_Values.Look(ref presentationWaitElapsed, "presentationWaitElapsed", 0f);
            Scribe_Values.Look(ref presentationWaitDuration, "presentationWaitDuration", 0f);
            Scribe_Values.Look(ref activeMusicId, "activeMusicId");
            Scribe_Values.Look(ref previousMusicId, "previousMusicId");
            Scribe_Values.Look(ref musicVolumeMultiplier, "musicVolumeMultiplier", 1f);
            Scribe_Values.Look(ref originalMusicVolume, "originalMusicVolume", 1f);
            Scribe_Values.Look(ref originalMusicVolumeCaptured, "originalMusicVolumeCaptured", false);
            Scribe_Values.Look(ref musicLoop, "musicLoop", true);
            Scribe_Values.Look(ref musicFadeActive, "musicFadeActive", false);
            Scribe_Values.Look(ref musicStopAfterFade, "musicStopAfterFade", false);
            Scribe_Values.Look(ref musicFadeElapsed, "musicFadeElapsed", 0f);
            Scribe_Values.Look(ref musicFadeDuration, "musicFadeDuration", 0f);
            Scribe_Values.Look(ref musicFadeFrom, "musicFadeFrom", 0f);
            Scribe_Values.Look(ref musicFadeTo, "musicFadeTo", 1f);
            Scribe_Values.Look(ref audioDisabledForInstance, "audioDisabledForInstance", false);
            Scribe_Values.Look(ref musicRestored, "musicRestored", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                fadeOpacity = Mathf.Clamp01(fadeOpacity);
                fadeTargetOpacity = Mathf.Clamp01(fadeTargetOpacity);
                musicVolumeMultiplier = Mathf.Clamp(musicVolumeMultiplier, 0f, 1f);
            }
        }
    }

    /// <summary>Local, optional presentation layer. A failed visual/audio instruction never blocks HCE.</summary>
    public static class HistoricalCinematicPresentation
    {
        private static readonly HashSet<string> warned = new HashSet<string>();
        private static readonly FieldInfo musicAudioSourceField = typeof(MusicManagerPlay).GetField("audioSource",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo soundInfoVolumeField = typeof(SoundInfo).GetField("volumeFactor",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo soundInfoCameraField = typeof(SoundInfo).GetField("forcedPlayOnCamera",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public static void Update(HistoricalCinematicInstance instance, float deltaSeconds, bool paused)
        {
            if (instance?.presentation == null) return;
            HistoricalCinematicPresentationState state = instance.presentation;
            if (instance.map != Find.CurrentMap)
            {
                state.title = null;
                state.titleElapsed = state.titleDuration;
                state.fadeOpacity = state.fadeTargetOpacity = 0f;
                state.fadeDuration = 0f;
                state.letterboxEnabled = false;
                state.cameraTransitioning = state.cameraFollowing = false;
                state.cameraActorId = null;
                if (!string.IsNullOrEmpty(state.activeMusicId)) RestoreMusic(state, 0f);
                return;
            }
            if (paused || deltaSeconds <= 0f) return;
            if (RimHistoryMod.CurrentSettings?.EnableCinematicCamera == false)
                SetAutoCamera(instance, false);
            if (RimHistoryMod.CurrentSettings?.EnableCinematicMusic == false
                && !string.IsNullOrEmpty(state.activeMusicId)) RestoreMusic(state, 0f);
            state.titleElapsed += deltaSeconds;
            if (state.presentationWaitDuration > 0f) state.presentationWaitElapsed += deltaSeconds;
            if (state.musicFadeActive)
            {
                state.musicFadeElapsed += deltaSeconds;
                float musicT = state.musicFadeDuration <= 0f ? 1f : Mathf.Clamp01(state.musicFadeElapsed / state.musicFadeDuration);
                state.musicVolumeMultiplier = Mathf.Lerp(state.musicFadeFrom, state.musicFadeTo, Mathf.SmoothStep(0f, 1f, musicT));
                if (musicT >= 1f)
                {
                    state.musicFadeActive = false;
                    if (state.musicStopAfterFade) RestoreMusic(state, 0f);
                }
            }
            if (state.fadeDuration > 0f && state.fadeOpacity != state.fadeTargetOpacity)
            {
                state.fadeElapsed += deltaSeconds;
                float t = Mathf.Clamp01(state.fadeElapsed / state.fadeDuration);
                state.fadeOpacity = Mathf.Lerp(state.fadeStartOpacity, state.fadeTargetOpacity, Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f) state.fadeOpacity = state.fadeTargetOpacity;
            }
            UpdateCamera(instance, deltaSeconds);
            ApplyMusicVolume(state);
        }

        public static bool StartCameraTransition(HistoricalCinematicInstance instance, IntVec3 cell,
            float targetSize, float duration, string actorId = null, bool follow = false)
        {
            if (instance?.presentation == null || !instance.presentation.autoCameraEnabled
                || instance.map != Find.CurrentMap || !cell.IsValid || !cell.InBounds(instance.map)) return false;
            CameraDriver camera = Find.CameraDriver;
            if (camera == null) return false;
            HistoricalCinematicPresentationState state = instance.presentation;
            Vector3 cameraPosition = camera.MyCamera != null ? camera.MyCamera.transform.position : Vector3.zero;
            state.cameraStartPosition = cameraPosition;
            state.cameraTargetPosition = new Vector3(cell.x + 0.5f, cameraPosition.y, cell.z + 0.5f);
            state.cameraStartSize = camera.RootSize;
            state.cameraTargetSize = Mathf.Clamp(targetSize, 6f, 80f);
            state.cameraElapsed = 0f;
            state.cameraDuration = Mathf.Max(0f, duration);
            state.cameraActorId = actorId;
            state.cameraFollowing = follow;
            state.cameraTransitioning = state.cameraDuration > 0f;
            if (!state.cameraTransitioning)
            {
                camera.SetRootPosAndSize(state.cameraTargetPosition, state.cameraTargetSize);
                state.cameraStartPosition = state.cameraTargetPosition;
                state.cameraStartSize = state.cameraTargetSize;
            }
            return true;
        }

        public static bool StartZoomTransition(HistoricalCinematicInstance instance, float targetSize, float duration)
        {
            if (instance?.presentation == null || !instance.presentation.autoCameraEnabled || instance.map != Find.CurrentMap)
                return false;
            CameraDriver camera = Find.CameraDriver;
            if (camera == null) return false;
            HistoricalCinematicPresentationState state = instance.presentation;
            Vector3 position = camera.MyCamera != null ? camera.MyCamera.transform.position : Vector3.zero;
            state.cameraStartPosition = position;
            state.cameraTargetPosition = position;
            state.cameraStartSize = camera.RootSize;
            state.cameraTargetSize = Mathf.Clamp(targetSize, 6f, 80f);
            state.cameraElapsed = 0f;
            state.cameraDuration = Mathf.Max(0f, duration);
            state.cameraActorId = null;
            state.cameraFollowing = false;
            state.cameraTransitioning = state.cameraDuration > 0f;
            if (!state.cameraTransitioning) camera.SetRootPosAndSize(position, state.cameraTargetSize);
            return true;
        }

        public static bool CameraTransitionComplete(HistoricalCinematicInstance instance) =>
            instance?.presentation == null || !instance.presentation.cameraTransitioning;

        public static void ReleaseCamera(HistoricalCinematicInstance instance)
        {
            if (instance?.presentation == null) return;
            instance.presentation.cameraTransitioning = false;
            instance.presentation.cameraFollowing = false;
            instance.presentation.cameraActorId = null;
            instance.presentation.autoCameraEnabled = false;
        }

        public static void SetAutoCamera(HistoricalCinematicInstance instance, bool enabled)
        {
            if (instance?.presentation == null) return;
            if (enabled && RimHistoryMod.CurrentSettings?.EnableCinematicCamera == false) return;
            instance.presentation.autoCameraEnabled = enabled;
            instance.presentation.autoCameraManuallyDisabled = !enabled;
            if (!enabled)
            {
                instance.presentation.cameraTransitioning = false;
                instance.presentation.cameraFollowing = false;
            }
            else if (!string.IsNullOrEmpty(instance.presentation.cameraActorId))
            {
                HistoricalCinematicActor actor = instance.actors?.FirstOrDefault(item => item.actorId == instance.presentation.cameraActorId);
                if (actor?.pawn != null && actor.pawn.Spawned && actor.pawn.Map == instance.map)
                    StartCameraTransition(instance, actor.pawn.Position, instance.presentation.cameraTargetSize, 0.8f,
                        actor.actorId, instance.presentation.cameraFollowing);
            }
            else if (instance.presentation.cameraTargetPosition != Vector3.zero && instance.map == Find.CurrentMap)
            {
                IntVec3 cell = new IntVec3(Mathf.RoundToInt(instance.presentation.cameraTargetPosition.x - 0.5f), 0,
                    Mathf.RoundToInt(instance.presentation.cameraTargetPosition.z - 0.5f));
                StartCameraTransition(instance, cell, instance.presentation.cameraTargetSize, 0.8f);
            }
        }

        public static bool ResolveStageTarget(HistoricalCinematicInstance instance, HistoricalCinematicStage stage,
            out IntVec3 cell, out string actorId)
        {
            cell = IntVec3.Invalid;
            actorId = stage?.actorId ?? stage?.targetActorId;
            if (instance == null || stage == null) return false;
            string requestedActorId = actorId;
            if (!string.IsNullOrWhiteSpace(requestedActorId))
            {
                HistoricalCinematicActor actor = instance.actors?.FirstOrDefault(item => item.actorId == requestedActorId);
                if (actor?.pawn != null && actor.pawn.Spawned && !actor.pawn.Dead && actor.pawn.Map == instance.map)
                { cell = actor.pawn.Position; return true; }
            }
            List<HistoricalCinematicActor> group = (stage.groupIds ?? new List<string>())
                .SelectMany(id => instance.actors?.Where(actor => actor.groupId == id) ?? Enumerable.Empty<HistoricalCinematicActor>())
                .Concat((stage.actorIds ?? new List<string>())
                    .SelectMany(id => instance.actors?.Where(actor => actor.actorId == id) ?? Enumerable.Empty<HistoricalCinematicActor>()))
                .Where(actor => actor.pawn != null && actor.pawn.Spawned && actor.pawn.Map == instance.map && !actor.pawn.Dead).ToList();
            if (group.Count == 0 && !string.IsNullOrWhiteSpace(stage.groupId))
                group = instance.actors?.Where(actor => actor.groupId == stage.groupId && actor.pawn?.Spawned == true
                    && actor.pawn.Map == instance.map && !actor.pawn.Dead).ToList() ?? new List<HistoricalCinematicActor>();
            if (group.Count > 0)
            {
                cell = new IntVec3(Mathf.RoundToInt((float)group.Average(actor => actor.pawn.Position.x)), 0,
                    Mathf.RoundToInt((float)group.Average(actor => actor.pawn.Position.z)));
                return true;
            }
            if (stage.markerIds != null && stage.markerIds.Count > 0)
            {
                EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                    .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                List<IntVec3> markerCells = stage.markerIds.SelectMany(id => templates?.GetZoneCells(instance.map, id)
                    ?? new List<IntVec3>()).ToList();
                if (markerCells.Count > 0)
                {
                    cell = new IntVec3(Mathf.RoundToInt((float)markerCells.Average(value => value.x)), 0,
                        Mathf.RoundToInt((float)markerCells.Average(value => value.z)));
                    return true;
                }
            }
            if (stage.targetX >= 0 && stage.targetZ >= 0)
            {
                EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                if (templates != null && templates.TryMapTemplateCell(instance.map, new IntVec3(stage.targetX, 0, stage.targetZ), out cell)) return true;
            }
            if (!string.IsNullOrWhiteSpace(stage.targetMarker))
            {
                EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                EasternZhouBattleMarker marker = templates?.GetMarkerById(instance.map, stage.targetMarker);
                if (marker?.Shape == "Point" && templates.TryGetPointCell(instance.map, stage.targetMarker, out cell))
                    return true;
                List<IntVec3> cells = templates?.GetZoneCells(instance.map, stage.targetMarker);
                if (cells != null && cells.Count > 0)
                {
                    cell = new IntVec3(Mathf.RoundToInt((float)cells.Average(value => value.x)), 0,
                        Mathf.RoundToInt((float)cells.Average(value => value.z)));
                    return true;
                }
            }
            return false;
        }

        public static float ZoomSize(string preset) => preset == "Close" ? 8f : preset == "Medium" ? 16f
            : preset == "Wide" ? 30f : preset == "Overview" ? 48f : 16f;

        public static float FrameGroupZoom(HistoricalCinematicInstance instance, HistoricalCinematicStage stage)
        {
            float baseSize = ZoomSize(stage.zoomPreset);
            List<Pawn> pawns = (stage.groupIds ?? new List<string>())
                .SelectMany(id => instance.actors?.Where(actor => actor.groupId == id) ?? Enumerable.Empty<HistoricalCinematicActor>())
                .Concat((stage.actorIds ?? new List<string>())
                    .SelectMany(id => instance.actors?.Where(actor => actor.actorId == id) ?? Enumerable.Empty<HistoricalCinematicActor>()))
                .Concat(instance.actors?.Where(actor => actor.groupId == stage.groupId) ?? Enumerable.Empty<HistoricalCinematicActor>())
                .Select(actor => actor.pawn).Where(pawn => pawn != null && pawn.Spawned && pawn.Map == instance.map && !pawn.Dead)
                .Distinct().ToList();
            List<IntVec3> positions = pawns.Select(pawn => pawn.Position).ToList();
            if (stage.markerIds != null && stage.markerIds.Count > 0)
            {
                EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                    .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                positions.AddRange(stage.markerIds.SelectMany(id => templates?.GetZoneCells(instance.map, id)
                    ?? new List<IntVec3>()));
            }
            if (positions.Count < 2) return baseSize;
            int width = positions.Max(cell => cell.x) - positions.Min(cell => cell.x);
            int height = positions.Max(cell => cell.z) - positions.Min(cell => cell.z);
            return Mathf.Clamp(Mathf.Max(baseSize, Mathf.Max(width, height) + 2f * Mathf.Max(0, stage.paddingCells)), 6f, 80f);
        }

        public static void ShowTitle(HistoricalCinematicInstance instance, HistoricalCinematicStage stage)
        {
            HistoricalCinematicPresentationState state = instance.presentation;
            state.title = stage.title;
            state.subtitle = stage.subtitle;
            state.dateText = stage.dateText;
            if (string.IsNullOrWhiteSpace(state.dateText))
            {
                HistoricalEventDef eventDef = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(instance.eventId);
                if (eventDef != null)
                    state.dateText = HistoricalCalendar.FormatDateTime(HistoricalCalendar.TicksAt(eventDef.historicalYear,
                        eventDef.dayOfYear, eventDef.hourOfDay));
            }
            state.locationText = stage.locationText;
            state.titleElapsed = 0f;
            state.titleDuration = Mathf.Max(0.1f, stage.durationSeconds);
            state.titleFadeIn = Mathf.Max(0f, stage.fadeInSeconds);
            state.titleFadeOut = Mathf.Max(0f, stage.fadeOutSeconds);
            if (stage.letterboxEnabled) state.letterboxEnabled = true;
        }

        public static void StartFade(HistoricalCinematicInstance instance, float target, float duration)
        {
            HistoricalCinematicPresentationState state = instance.presentation;
            state.fadeStartOpacity = state.fadeOpacity;
            state.fadeTargetOpacity = Mathf.Clamp01(target);
            state.fadeDuration = Mathf.Max(0f, duration);
            state.fadeElapsed = 0f;
            if (state.fadeDuration <= 0f) state.fadeOpacity = state.fadeTargetOpacity;
        }

        public static bool FadeComplete(HistoricalCinematicInstance instance) => instance?.presentation == null
            || instance.presentation.fadeOpacity == instance.presentation.fadeTargetOpacity;

        public static bool TitleComplete(HistoricalCinematicInstance instance) => instance?.presentation == null
            || instance.presentation.titleElapsed >= instance.presentation.titleDuration;

        public static bool PlaySound(HistoricalCinematicInstance instance, HistoricalCinematicStage stage,
            float settingsVolumeMultiplier = 1f)
        {
            if (string.IsNullOrWhiteSpace(stage.soundDef)) return false;
            SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail(stage.soundDef);
            if (sound == null) { WarnOnce("sound:" + stage.soundDef, "SoundDef '" + stage.soundDef + "' is missing. Skipping it."); return false; }
            try
            {
                if (stage.playMode == "Camera")
                    SoundStarter.PlayOneShot(sound, CameraSoundInfo(Mathf.Clamp(stage.volumeMultiplier * settingsVolumeMultiplier, 0f, 1f)));
                else
                {
                    IntVec3 cell;
                    bool resolved;
                    if (stage.playMode == "ActorPosition")
                    {
                        HistoricalCinematicActor actor = instance.actors?.FirstOrDefault(item => item.actorId == stage.actorId);
                        resolved = actor?.pawn != null && actor.pawn.Spawned && actor.pawn.Map == instance.map;
                        cell = resolved ? actor.pawn.Position : IntVec3.Invalid;
                    }
                    else resolved = ResolveStageTarget(instance, stage, out cell, out _);
                    if (resolved) SoundStarter.PlayOneShot(sound, SpatialSoundInfo(new TargetInfo(cell, instance.map),
                        Mathf.Clamp(stage.volumeMultiplier * settingsVolumeMultiplier, 0f, 1f)));
                    else { WarnOnce("soundtarget:" + stage.stageId, "Could not resolve the spatial sound target for stage '" + stage.stageId + "'."); return false; }
                }
                return true;
            }
            catch (Exception exception) { WarnOnce("soundplay:" + stage.soundDef, "Sound playback failed for '" + stage.soundDef + "': " + exception.GetBaseException().Message); return false; }
        }

        public static void StartMusic(HistoricalCinematicInstance instance, HistoricalCinematicStage stage,
            float settingsVolumeMultiplier = 1f)
        {
            HistoricalCinematicPresentationState state = instance.presentation;
            SongDef song = DefDatabase<SongDef>.GetNamedSilentFail(stage.musicId);
            if (song == null) { WarnOnce("song:" + stage.musicId, "SongDef '" + stage.musicId + "' is missing. Skipping it."); return; }
            MusicManagerPlay music = Find.MusicManagerPlay;
            if (music == null) return;
            if (string.IsNullOrEmpty(state.activeMusicId))
            {
                state.previousMusicId = music.CurrentSong?.defName;
                if (musicAudioSourceField?.GetValue(music) is AudioSource source)
                {
                    state.originalMusicVolume = source.volume;
                    state.originalMusicVolumeCaptured = true;
                }
            }
            state.activeMusicId = song.defName;
            float desiredVolume = Mathf.Clamp(stage.volumeMultiplier * settingsVolumeMultiplier, 0f, 1f);
            state.musicLoop = stage.loop;
            state.musicFadeFrom = 0f;
            state.musicFadeTo = desiredVolume;
            state.musicFadeElapsed = 0f;
            state.musicFadeDuration = Mathf.Max(0f, stage.fadeInSeconds);
            state.musicFadeActive = state.musicFadeDuration > 0f;
            state.musicStopAfterFade = false;
            state.musicVolumeMultiplier = state.musicFadeActive ? 0f : desiredVolume;
            state.musicRestored = false;
            music.ForcePlaySong(song, true);
            ApplyMusicVolume(state);
        }

        public static void StopMusic(HistoricalCinematicInstance instance, float fadeSeconds)
        {
            if (instance?.presentation == null) return;
            HistoricalCinematicPresentationState state = instance.presentation;
            if (string.IsNullOrEmpty(state.activeMusicId)) return;
            if (fadeSeconds <= 0f) { RestoreMusic(state, 0f); return; }
            state.musicFadeFrom = state.musicVolumeMultiplier;
            state.musicFadeTo = 0f;
            state.musicFadeElapsed = 0f;
            state.musicFadeDuration = fadeSeconds;
            state.musicFadeActive = true;
            state.musicStopAfterFade = true;
        }

        public static void Cleanup(HistoricalCinematicInstance instance)
        {
            if (instance?.presentation == null) return;
            HistoricalCinematicPresentationState state = instance.presentation;
            state.cameraTransitioning = false;
            state.cameraFollowing = false;
            state.cameraActorId = null;
            state.title = null;
            state.subtitle = null;
            state.dateText = null;
            state.locationText = null;
            state.fadeOpacity = 0f;
            state.fadeTargetOpacity = 0f;
            state.fadeDuration = 0f;
            state.letterboxEnabled = false;
            state.musicFadeActive = false;
            RestoreMusic(state, 1.5f);
        }

        public static void DrawOverlay(HistoricalCinematicInstance instance)
        {
            if (instance?.presentation == null || instance.map != Find.CurrentMap) return;
            HistoricalCinematicPresentationState state = instance.presentation;
            if (state.letterboxEnabled)
            {
                float bar = Mathf.Clamp(UI.screenHeight * 0.06f, 24f, 72f);
                Widgets.DrawBoxSolid(new Rect(0f, 0f, UI.screenWidth, bar), Color.black);
                Widgets.DrawBoxSolid(new Rect(0f, UI.screenHeight - bar, UI.screenWidth, bar), Color.black);
            }
            if (!string.IsNullOrEmpty(state.title)) DrawTitle(state);
            if (state.fadeOpacity > 0.001f)
            {
                Color old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(state.fadeOpacity));
                GUI.DrawTexture(new Rect(0f, 0f, UI.screenWidth, UI.screenHeight), BaseContent.WhiteTex);
                GUI.color = old;
            }
            Rect controls = new Rect(UI.screenWidth - 432f, 12f, 420f, 34f);
            Widgets.DrawWindowBackground(controls);
            string label = state.autoCameraEnabled ? "自动镜头：开启" : "自动镜头：关闭";
            Rect cameraButton = new Rect(controls.x + 3f, controls.y + 3f, 238f, controls.height - 6f);
            Rect skipButton = new Rect(cameraButton.xMax + 4f, controls.y + 3f,
                controls.width - cameraButton.width - 10f, controls.height - 6f);
            if (Widgets.ButtonText(cameraButton, label)) SetAutoCamera(instance, !state.autoCameraEnabled);
            if (Widgets.ButtonText(skipButton, "跳过演出"))
                HistoricalCinematicManager.Current?.Skip(instance);
        }

        private static void DrawTitle(HistoricalCinematicPresentationState state)
        {
            float fadeIn = state.titleFadeIn <= 0f ? 1f : Mathf.Clamp01(state.titleElapsed / state.titleFadeIn);
            float remaining = Mathf.Max(0f, state.titleDuration - state.titleElapsed);
            float fadeOut = state.titleFadeOut <= 0f ? 1f : Mathf.Clamp01(remaining / state.titleFadeOut);
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(0.42f * fadeIn * fadeOut));
            Widgets.DrawBoxSolid(new Rect(UI.screenWidth * 0.2f, UI.screenHeight * 0.25f,
                UI.screenWidth * 0.6f, UI.screenHeight * 0.5f), GUI.color);
            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Text.Anchor = TextAnchor.MiddleCenter;
            string[] lines = { state.dateText, state.title, state.subtitle, state.locationText };
            float centerY = UI.screenHeight * 0.5f;
            float[] offsets = { -94f, -42f, 18f, 70f };
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                Text.Font = i == 1 ? GameFont.Medium : i == 2 ? GameFont.Small : GameFont.Tiny;
                GUI.color = new Color(i == 1 ? 0.95f : 0.88f, i == 1 ? 0.84f : 0.81f,
                    i == 1 ? 0.62f : 0.70f, Mathf.Clamp01(fadeIn * fadeOut));
                Widgets.Label(new Rect(0f, centerY + offsets[i], UI.screenWidth, 46f), lines[i]);
            }
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            GUI.color = old;
        }

        private static void UpdateCamera(HistoricalCinematicInstance instance, float deltaSeconds)
        {
            HistoricalCinematicPresentationState state = instance.presentation;
            if (!state.autoCameraEnabled) return;
            CameraDriver camera = Find.CameraDriver;
            if (camera == null) return;
            if (state.cameraFollowing && !string.IsNullOrEmpty(state.cameraActorId))
            {
                HistoricalCinematicActor actor = instance.actors?.FirstOrDefault(item => item.actorId == state.cameraActorId);
                if (actor?.pawn == null || actor.pawn.Dead || !actor.pawn.Spawned || actor.pawn.Map != instance.map)
                { state.cameraFollowing = false; state.cameraActorId = null; }
                else
                {
                    Vector3 currentCameraPosition = camera.MyCamera != null ? camera.MyCamera.transform.position : Vector3.zero;
                    Vector3 destination = new Vector3(actor.pawn.Position.x + 0.5f, currentCameraPosition.y,
                        actor.pawn.Position.z + 0.5f);
                    Vector3 smooth = Vector3.Lerp(currentCameraPosition, destination, Mathf.Clamp01(deltaSeconds * 4f));
                    camera.SetRootPosAndSize(smooth, camera.RootSize);
                }
            }
            if (state.cameraTransitioning)
            {
                state.cameraElapsed += deltaSeconds;
                float t = state.cameraDuration <= 0f ? 1f : Mathf.Clamp01(state.cameraElapsed / state.cameraDuration);
                float eased = Mathf.SmoothStep(0f, 1f, t);
                camera.SetRootPosAndSize(Vector3.Lerp(state.cameraStartPosition, state.cameraTargetPosition, eased),
                    Mathf.Lerp(state.cameraStartSize, state.cameraTargetSize, eased));
                if (t >= 1f) state.cameraTransitioning = false;
            }
        }

        private static void ApplyMusicVolume(HistoricalCinematicPresentationState state)
        {
            if (state == null || string.IsNullOrEmpty(state.activeMusicId) || musicAudioSourceField == null) return;
            MusicManagerPlay music = Find.MusicManagerPlay;
            if (music != null && musicAudioSourceField.GetValue(music) is AudioSource source)
            {
                source.volume = Mathf.Clamp01(state.originalMusicVolume * state.musicVolumeMultiplier);
                source.loop = state.musicLoop;
            }
        }

        private static void RestoreMusic(HistoricalCinematicPresentationState state, float fadeSeconds)
        {
            if (state == null || state.musicRestored || string.IsNullOrEmpty(state.activeMusicId)) return;
            MusicManagerPlay music = Find.MusicManagerPlay;
            SongDef previous = DefDatabase<SongDef>.GetNamedSilentFail(state.previousMusicId);
            if (music != null)
            {
                if (previous != null) music.ForcePlaySong(previous, true);
                else music.Stop();
                if (musicAudioSourceField?.GetValue(music) is AudioSource source && state.originalMusicVolumeCaptured)
                    source.volume = state.originalMusicVolume;
                if (musicAudioSourceField?.GetValue(music) is AudioSource loopSource)
                    loopSource.loop = false;
            }
            state.musicFadeActive = false;
            state.activeMusicId = null;
            state.previousMusicId = null;
            state.musicRestored = true;
        }

        private static void WarnOnce(string key, string message)
        {
            if (warned.Add(key)) Log.Warning("[RimHistory] " + message);
        }

        private static SoundInfo CameraSoundInfo(float volume)
        {
            object boxed = new SoundInfo();
            soundInfoCameraField?.SetValue(boxed, true);
            soundInfoVolumeField?.SetValue(boxed, volume);
            typeof(SoundInfo).GetProperty("IsOnCamera", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?.GetSetMethod(true)?.Invoke(boxed, new object[] { true });
            return (SoundInfo)boxed;
        }

        private static SoundInfo SpatialSoundInfo(TargetInfo maker, float volume)
        {
            object boxed = new SoundInfo();
            PropertyInfo makerProperty = typeof(SoundInfo).GetProperty("Maker", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            makerProperty?.GetSetMethod(true)?.Invoke(boxed, new object[] { maker });
            PropertyInfo cameraProperty = typeof(SoundInfo).GetProperty("IsOnCamera", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            cameraProperty?.GetSetMethod(true)?.Invoke(boxed, new object[] { false });
            soundInfoVolumeField?.SetValue(boxed, volume);
            return (SoundInfo)boxed;
        }
    }
}
