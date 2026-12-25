using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public enum HistoricalCinematicState
    {
        Pending,
        Initializing,
        Running,
        Completed,
        Aborted,
        Failed
    }

    public sealed class HistoricalCinematicActor : IExposable
    {
        public string actorId;
        public string groupId;
        public Pawn pawn;
        public IntVec3 homeCell = IntVec3.Invalid;
        public IntVec3 targetCell = IntVec3.Invalid;
        public bool controlled = true;
        public bool holding;

        public void ExposeData()
        {
            Scribe_Values.Look(ref actorId, "actorId");
            Scribe_Values.Look(ref groupId, "groupId");
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref homeCell, "homeCell");
            Scribe_Values.Look(ref targetCell, "targetCell");
            Scribe_Values.Look(ref controlled, "controlled", true);
            Scribe_Values.Look(ref holding, "holding", false);
        }
    }

    public sealed class HistoricalCinematicInstance : IExposable
    {
        public string eventId;
        public string cinematicDefName;
        public int targetTileId = -1;
        public Map map;
        public HistoricalCinematicState state = HistoricalCinematicState.Pending;
        public int currentStageIndex;
        public string currentStageId;
        public bool stageEntered;
        public int stageElapsedTicks;
        public int lastGameTick = -1;
        public int lastStageCheckTick = -1;
        public bool isPreview;
        public bool isDialoguePreview;
        public bool isPresentationPreview;
        public List<HistoricalCinematicActor> actors = new List<HistoricalCinematicActor>();
        public List<Pawn> previewPawns = new List<Pawn>();
        public List<Faction> previewFactions = new List<Faction>();
        public HistoricalDialoguePlayback dialoguePlayback;
        public HistoricalCinematicPresentationState presentation = new HistoricalCinematicPresentationState();

        public void ExposeData()
        {
            Scribe_Values.Look(ref eventId, "eventId");
            Scribe_Values.Look(ref cinematicDefName, "cinematicDefName");
            Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref state, "state", HistoricalCinematicState.Pending);
            Scribe_Values.Look(ref currentStageIndex, "currentStageIndex", 0);
            Scribe_Values.Look(ref currentStageId, "currentStageId");
            Scribe_Values.Look(ref stageEntered, "stageEntered", false);
            Scribe_Values.Look(ref stageElapsedTicks, "stageElapsedTicks", 0);
            Scribe_Values.Look(ref lastGameTick, "lastGameTick", -1);
            Scribe_Values.Look(ref lastStageCheckTick, "lastStageCheckTick", -1);
            Scribe_Values.Look(ref isPreview, "isPreview", false);
            Scribe_Values.Look(ref isDialoguePreview, "isDialoguePreview", false);
            Scribe_Values.Look(ref isPresentationPreview, "isPresentationPreview", false);
            Scribe_Collections.Look(ref actors, "actors", LookMode.Deep);
            Scribe_Collections.Look(ref previewPawns, "previewPawns", LookMode.Reference);
            Scribe_Collections.Look(ref previewFactions, "previewFactions", LookMode.Reference);
            Scribe_Deep.Look(ref dialoguePlayback, "dialoguePlayback");
            Scribe_Deep.Look(ref presentation, "presentation");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                actors = actors ?? new List<HistoricalCinematicActor>();
                actors.RemoveAll(actor => actor == null || string.IsNullOrWhiteSpace(actor.actorId));
                previewPawns = previewPawns ?? new List<Pawn>();
                previewFactions = previewFactions ?? new List<Faction>();
                presentation = presentation ?? new HistoricalCinematicPresentationState();
                previewPawns.RemoveAll(pawn => pawn == null);
                previewFactions.RemoveAll(faction => faction == null);
            }
        }
    }

    /// <summary>Persisted HCE runtime. Only actors registered to an active instance are controlled.</summary>
    public sealed class HistoricalCinematicManager : GameComponent
    {
        private const int UpdateInterval = 30;
        private List<HistoricalCinematicInstance> instances = new List<HistoricalCinematicInstance>();
        private HistoricalDialogueWindow dialogueWindow;
        private bool speechBubblesEnabled = true;
        public static HistoricalCinematicManager Current => Verse.Current.Game?.GetComponent<HistoricalCinematicManager>();

        public HistoricalCinematicManager(Game game) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref instances, "historicalCinematicInstances", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                dialogueWindow = null;
                instances = instances ?? new List<HistoricalCinematicInstance>();
                instances.RemoveAll(instance => instance == null || string.IsNullOrWhiteSpace(instance.eventId));
                foreach (HistoricalCinematicInstance instance in instances)
                {
                    HistoricalCinematicDef def = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(instance.cinematicDefName);
                    if (def?.stages == null || string.IsNullOrWhiteSpace(instance.currentStageId)) continue;
                    int stableIndex = def.stages.FindIndex(stage => stage?.stageId == instance.currentStageId);
                    if (stableIndex >= 0) instance.currentStageIndex = stableIndex;
                    else if (instance.state == HistoricalCinematicState.Running)
                    {
                        instance.stageEntered = false;
                        instance.stageElapsedTicks = 0;
                    }
                }
                foreach (HistoricalCinematicInstance instance in instances.Where(item => item.state == HistoricalCinematicState.Running
                    && string.IsNullOrWhiteSpace(item.currentStageId) && item.dialoguePlayback == null))
                {
                    HistoricalCinematicDef def = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(instance.cinematicDefName);
                    if (def?.stages != null && instance.currentStageIndex >= 0 && instance.currentStageIndex < def.stages.Count
                        && (def.stages[instance.currentStageIndex]?.type == "Dialogue"
                            || def.stages[instance.currentStageIndex]?.type == "ShowNarration"))
                    {
                        instance.stageEntered = false;
                        instance.stageElapsedTicks = 0;
                    }
                }
            }
        }

        public bool TryStartForEvent(HistoricalEventInstance historicalEvent, HistoricalEventDef eventDef)
        {
            HistoricalCinematicDef cinematic = DefDatabase<HistoricalCinematicDef>.AllDefsListForReading
                .FirstOrDefault(def => def.eventId == eventDef?.defName);
            if (historicalEvent == null || cinematic == null) return false;
            instances = instances ?? new List<HistoricalCinematicInstance>();
            HistoricalCinematicInstance existing = instances.FirstOrDefault(item => item.eventId == eventDef.defName);
            if (existing != null) return existing.state == HistoricalCinematicState.Running;

            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == historicalEvent.targetTileId);
            if (map == null) return false;

            HistoricalCinematicInstance instance = new HistoricalCinematicInstance
            {
                eventId = eventDef.defName,
                cinematicDefName = cinematic.defName,
                targetTileId = historicalEvent.targetTileId,
                map = map,
                state = HistoricalCinematicState.Initializing,
                lastGameTick = Find.TickManager?.TicksGame ?? 0,
                presentation = new HistoricalCinematicPresentationState
                {
                    autoCameraEnabled = RimHistoryMod.CurrentSettings?.EnableCinematicCamera != false
                }
            };
            RegisterActors(instance, historicalEvent, eventDef);
            if (instance.actors.Count == 0)
            {
                Log.Error("[RimHistory] HCE '" + cinematic.defName + "' found no historical actors. The original battle flow will continue.");
                return false;
            }
            instances.Add(instance);
            instance.state = HistoricalCinematicState.Running;
            Log.Message("[RimHistory] Started HCE '" + cinematic.defName + "' for event '" + eventDef.defName
                + "' with " + instance.actors.Count + " registered actor(s).");
            return true;
        }

        public bool TryStartPreview(string cinematicDefName, Map map, out string error)
        {
            error = null;
            HistoricalCinematicDef cinematic = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(cinematicDefName);
            HistoricalEventDef eventDef = cinematic == null ? null
                : DefDatabase<HistoricalEventDef>.GetNamedSilentFail(cinematic.eventId);
            if (cinematic == null || eventDef == null || map == null || map.Disposed)
            { error = "cinematic, event, or preview map is unavailable."; return false; }
            if (Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>() == null)
            { error = "the selected map has no historical template data."; return false; }
            if (instances?.Any(instance => instance.state == HistoricalCinematicState.Running && instance.map == map) == true)
            { error = "another HCE instance is already active on the selected map."; return false; }

            HistoricalCinematicInstance preview = new HistoricalCinematicInstance
            {
                eventId = "preview:" + cinematic.defName + ":" + (Find.TickManager?.TicksGame ?? 0),
                cinematicDefName = cinematic.defName,
                targetTileId = map.Tile.Valid ? (int)map.Tile : -1,
                map = map,
                state = HistoricalCinematicState.Initializing,
                isPreview = true,
                lastGameTick = Find.TickManager?.TicksGame ?? 0
            };
            HistoricalEventInstance previewEvent = new HistoricalEventInstance
            {
                eventId = preview.eventId,
                targetTileId = preview.targetTileId,
                armies = new List<HistoricalArmyRuntime>(),
                historicalCharacters = new List<HistoricalCharacterRuntime>()
            };
            try
            {
                foreach (HistoricalArmyDef armyDef in eventDef.armies ?? new List<HistoricalArmyDef>())
                {
                    EasternZhouBattleMarker marker = Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                        .GetRequiredMarker(map, armyDef.spawnZoneMarkerId, "ArmySpawnZone", "Zone");
                    List<IntVec3> cells = Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                        .GetZoneCells(map, armyDef.spawnZoneMarkerId)
                        .Where(cell => IsPreviewCellUsable(map, cell)).ToList();
                    if (marker == null || cells.Count < armyDef.ConfiguredPawnCount)
                        throw new InvalidOperationException("spawn area '" + armyDef.spawnZoneMarkerId
                            + "' is missing or has too few usable cells.");
                    Faction faction = armyDef.useExistingWorldFaction
                        ? Find.World.factionManager.AllFactionsListForReading.FirstOrDefault(item => item?.def == armyDef.factionDef)
                        : FactionGenerator.NewGeneratedFactionWithRelations(map.Tile.Layer,
                            armyDef.factionDef, new List<FactionRelation>(), true);
                    if (faction == null) throw new InvalidOperationException("could not create preview faction for " + armyDef.defName + ".");
                    if (!armyDef.useExistingWorldFaction) preview.previewFactions.Add(faction);
                    HistoricalArmyRuntime runtime = new HistoricalArmyRuntime
                    {
                        armyId = armyDef.armyId,
                        faction = faction,
                        exitZoneMarkerId = armyDef.exitZoneMarkerId,
                        members = new List<Pawn>()
                    };
                    Pawn commander = null;
                    foreach (HistoricalArmyPawnGroup group in armyDef.pawnGroups ?? new List<HistoricalArmyPawnGroup>())
                    for (int i = 0; i < group.count; i++)
                    {
                        IntVec3 cell = TakeRandomCell(cells);
                        Pawn pawn = HistoricalArmyGenerator.GeneratePawn(group.pawnKindDef, faction, map,
                            null, null, null, group.equipment);
                        GenSpawn.Spawn(pawn, cell, map, WipeMode.Vanish);
                        preview.previewPawns.Add(pawn);
                        runtime.members.Add(pawn);
                        if (group.roleId == "Commander") commander = pawn;
                    }
                    if (commander != null) faction.leader = commander;
                    previewEvent.armies.Add(runtime);
                }

                foreach (HistoricalCharacterDef character in eventDef.historicalCharacters ?? new List<HistoricalCharacterDef>())
                {
                    HistoricalArmyRuntime army = previewEvent.armies.First(item => item.armyId == character.armyId);
                    EasternZhouBattleMarker marker = Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                        .GetRequiredMarker(map, character.spawnMarkerId, "HistoricalCharacterSpawn", "Point");
                    if (marker == null || !Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                        .TryGetPointCell(map, marker.Id, out IntVec3 cell))
                        throw new InvalidOperationException("historical character marker '" + character.spawnMarkerId + "' is invalid.");
                    if (!IsPreviewCellUsable(map, cell))
                        cell = map.AllCells.Where(candidate => candidate.DistanceToSquared(cell) <= 144
                                && IsPreviewCellUsable(map, candidate))
                            .OrderBy(candidate => candidate.DistanceToSquared(cell))
                            .DefaultIfEmpty(IntVec3.Invalid).First();
                    if (!cell.IsValid) throw new InvalidOperationException("no safe preview cell for " + character.uniqueId + ".");
                    Pawn pawn = HistoricalArmyGenerator.GeneratePawn(character.pawnKindDef, army.faction, map,
                        character.biologicalAge, character.gender, character.fullName, character.equipment);
                    GenSpawn.Spawn(pawn, cell, map, WipeMode.Vanish);
                    preview.previewPawns.Add(pawn);
                    army.members.Add(pawn);
                    previewEvent.historicalCharacters.Add(new HistoricalCharacterRuntime
                    {
                        uniqueId = character.uniqueId,
                        pawn = pawn
                    });
                    if (!string.IsNullOrEmpty(character.cinematicActorId)) army.faction.leader = pawn;
                }
                RegisterActors(preview, previewEvent, eventDef);
                if (preview.actors.Count == 0) throw new InvalidOperationException("no preview actors could be registered.");
                instances = instances ?? new List<HistoricalCinematicInstance>();
                instances.Add(preview);
                preview.state = HistoricalCinematicState.Running;
                Log.Message("[RimHistory] Started isolated HCE preview '" + cinematic.defName + "' with "
                    + preview.previewPawns.Count + " temporary pawn(s).");
                return true;
            }
            catch (Exception exception)
            {
                CleanupPreview(preview);
                error = exception.GetBaseException().Message;
                return false;
            }
        }

        public bool TryStartDialoguePreview(string dialogueDefName, out string error)
        {
            error = null;
            HistoricalDialogueDef def = DefDatabase<HistoricalDialogueDef>.GetNamedSilentFail(dialogueDefName);
            if (def == null || def.lines == null || def.lines.Count == 0)
            { error = "dialogue definition is unavailable or empty."; return false; }
            if (ActiveDialogueInstance != null)
            { error = "another dialogue is already active."; return false; }
            HistoricalCinematicInstance preview = new HistoricalCinematicInstance
            {
                eventId = "dialogue-preview:" + def.defName + ":" + (Find.TickManager?.TicksGame ?? 0),
                map = Find.CurrentMap,
                targetTileId = Find.CurrentMap?.Tile.Valid == true ? (int)Find.CurrentMap.Tile : -1,
                state = HistoricalCinematicState.Running,
                presentation = new HistoricalCinematicPresentationState
                {
                    autoCameraEnabled = RimHistoryMod.CurrentSettings?.EnableCinematicCamera != false
                },
                isDialoguePreview = true,
                dialoguePlayback = HistoricalDialoguePlayback.FromDef(def)
            };
            preview.dialoguePlayback.ignoreMissingSpeakers = true;
            instances = instances ?? new List<HistoricalCinematicInstance>();
            instances.Add(preview);
            HistoricalDialogueController.NotifyStarted(preview.eventId, preview.dialoguePlayback);
            return true;
        }

        public void ToggleSpeechBubbles() => speechBubblesEnabled = !speechBubblesEnabled;

        public bool TryStartPresentationPreview(out string error)
        {
            error = null;
            Map map = Find.CurrentMap;
            if (map == null) { error = "open a local map first."; return false; }
            if (ActiveInstances.Any(item => item.isPresentationPreview))
            { error = "a presentation preview is already active."; return false; }
            HistoricalCinematicInstance preview = new HistoricalCinematicInstance
            {
                eventId = "presentation-preview:" + (Find.TickManager?.TicksGame ?? 0),
                map = map,
                targetTileId = map.Tile.Valid ? (int)map.Tile : -1,
                state = HistoricalCinematicState.Running,
                isPresentationPreview = true,
                presentation = new HistoricalCinematicPresentationState
                {
                    autoCameraEnabled = RimHistoryMod.CurrentSettings?.EnableCinematicCamera != false,
                    letterboxEnabled = RimHistoryMod.CurrentSettings?.EnableCinematicLetterbox == true
                }
            };
            instances = instances ?? new List<HistoricalCinematicInstance>();
            instances.Add(preview);
            HistoricalCinematicPresentation.ShowTitle(preview, new HistoricalCinematicStage
            {
                title = "历史演出预览",
                subtitle = "镜头、标题与画面覆盖层",
                dateText = "公元前771年",
                locationText = "骊山",
                durationSeconds = 6f,
                fadeInSeconds = 0.8f,
                fadeOutSeconds = 0.8f,
                letterboxEnabled = true
            });
            IntVec3 center = new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
            HistoricalCinematicPresentation.StartCameraTransition(preview, center, 36f, 1.2f);
            if (RimHistoryMod.CurrentSettings?.EnableCinematicSoundEffects != false)
                HistoricalCinematicPresentation.PlaySound(preview,
                    new HistoricalCinematicStage { soundDef = "MechanoidsWakeUp", playMode = "Camera" },
                    RimHistoryMod.CurrentSettings?.CinematicSoundVolume ?? 1f);
            return true;
        }

        public void ResetPresentation()
        {
            foreach (HistoricalCinematicInstance instance in (instances ?? new List<HistoricalCinematicInstance>())
                .Where(item => item.state == HistoricalCinematicState.Running).ToList())
            {
                HistoricalCinematicPresentation.Cleanup(instance);
                instance.presentation.titleElapsed = instance.presentation.titleDuration;
                if (instance.isPresentationPreview) instance.state = HistoricalCinematicState.Completed;
            }
        }

        public bool TryStartMusicPreview(out string error)
        {
            error = null;
            Map map = Find.CurrentMap;
            SongDef song = DefDatabase<SongDef>.GetNamedSilentFail("EntrySong");
            if (map == null || song == null) { error = map == null ? "open a local map first." : "vanilla SongDef EntrySong was not found."; return false; }
            HistoricalCinematicInstance preview = new HistoricalCinematicInstance
            {
                eventId = "music-preview:" + (Find.TickManager?.TicksGame ?? 0),
                map = map,
                targetTileId = map.Tile.Valid ? (int)map.Tile : -1,
                state = HistoricalCinematicState.Running,
                isPresentationPreview = true,
                presentation = new HistoricalCinematicPresentationState
                {
                    autoCameraEnabled = false,
                    title = "背景音乐预览",
                    subtitle = "使用原版 EntrySong 测试音乐控制",
                    titleDuration = 25f,
                    titleFadeIn = 1f,
                    titleFadeOut = 1f
                }
            };
            instances = instances ?? new List<HistoricalCinematicInstance>();
            instances.Add(preview);
            HistoricalCinematicPresentation.StartMusic(preview, new HistoricalCinematicStage
            {
                musicId = song.defName,
                loop = true,
                fadeInSeconds = 2f,
                volumeMultiplier = 0.7f
            }, RimHistoryMod.CurrentSettings?.CinematicMusicVolume ?? 0.7f);
            return true;
        }

        public bool TryStartCameraPreview(Pawn pawn, string zoomPreset, bool follow, out string error)
        {
            error = null;
            Map map = Find.CurrentMap;
            if (map == null || pawn == null || !pawn.Spawned || pawn.Map != map)
            { error = "select a spawned pawn on the current map."; return false; }
            HistoricalCinematicInstance preview = NewPresentationPreview(map, "camera-preview:" + (Find.TickManager?.TicksGame ?? 0));
            preview.presentation.title = follow ? "镜头跟随预览" : "镜头聚焦预览";
            preview.presentation.subtitle = pawn.LabelShortCap;
            preview.presentation.titleDuration = 20f;
            preview.presentation.titleFadeIn = 0.5f;
            preview.presentation.titleFadeOut = 0.5f;
            preview.actors.Add(new HistoricalCinematicActor { actorId = "DebugTarget", pawn = pawn, controlled = false });
            instances = instances ?? new List<HistoricalCinematicInstance>();
            instances.Add(preview);
            HistoricalCinematicPresentation.StartCameraTransition(preview, pawn.Position,
                HistoricalCinematicPresentation.ZoomSize(zoomPreset), 1f, "DebugTarget", follow);
            return true;
        }

        public bool TryStartZoomPreview(string zoomPreset, out string error)
        {
            error = null;
            Map map = Find.CurrentMap;
            if (map == null) { error = "open a local map first."; return false; }
            HistoricalCinematicInstance preview = NewPresentationPreview(map, "zoom-preview:" + (Find.TickManager?.TicksGame ?? 0));
            preview.presentation.title = "镜头缩放预览";
            preview.presentation.subtitle = zoomPreset;
            preview.presentation.titleDuration = 12f;
            instances = instances ?? new List<HistoricalCinematicInstance>();
            instances.Add(preview);
            HistoricalCinematicPresentation.StartZoomTransition(preview,
                HistoricalCinematicPresentation.ZoomSize(zoomPreset), 1f);
            return true;
        }

        private static HistoricalCinematicInstance NewPresentationPreview(Map map, string id) => new HistoricalCinematicInstance
        {
            eventId = id,
            map = map,
            targetTileId = map.Tile.Valid ? (int)map.Tile : -1,
            state = HistoricalCinematicState.Running,
            isPresentationPreview = true,
            presentation = new HistoricalCinematicPresentationState
            {
                autoCameraEnabled = RimHistoryMod.CurrentSettings?.EnableCinematicCamera != false
            }
        };

        public void TogglePresentationLetterbox()
        {
            HistoricalCinematicInstance instance = ActiveInstances.FirstOrDefault(item => item.map == Find.CurrentMap);
            if (instance != null) instance.presentation.letterboxEnabled = !instance.presentation.letterboxEnabled;
        }

        public bool IsRunning(string eventId) => instances?.Any(instance => instance.eventId == eventId
            && instance.state == HistoricalCinematicState.Running) == true;

        internal IEnumerable<HistoricalCinematicInstance> ActiveInstances =>
            (instances ?? new List<HistoricalCinematicInstance>())
                .Where(instance => instance.state == HistoricalCinematicState.Running);

        internal void CompleteCurrentStage(HistoricalCinematicInstance instance)
        {
            if (instance == null || instance.state != HistoricalCinematicState.Running) return;
            HistoricalCinematicDef def = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(instance.cinematicDefName);
            if (def?.stages == null || instance.currentStageIndex < 0 || instance.currentStageIndex >= def.stages.Count) return;
            HistoricalCinematicStage stage = def.stages[instance.currentStageIndex];
            if (stage.type == "Dialogue" || stage.type == "ShowNarration") instance.dialoguePlayback?.Skip();
            IEnumerable<HistoricalCinematicActor> affected = stage.type == "MoveGroupsToAreas"
                ? (stage.orders ?? new List<HistoricalCinematicMoveOrder>())
                    .SelectMany(order => ActorsInGroup(instance, order?.groupId))
                : ActorsForStage(instance, stage);
            HoldActors(instance, affected);
            Advance(instance, def);
        }

        internal void ReleaseAllActors(HistoricalCinematicInstance instance)
        {
            if (instance == null || instance.state != HistoricalCinematicState.Running) return;
            Release(instance);
            HistoricalCinematicPresentation.Cleanup(instance);
            instance.state = HistoricalCinematicState.Aborted;
            Log.Warning("[RimHistory] HCE actors released by Dev Mode for event '" + instance.eventId + "'.");
        }

        public static bool IsControlled(Pawn pawn) => pawn != null && Current?.instances?.Any(instance =>
            instance.state == HistoricalCinematicState.Running
            && instance.actors?.Any(actor => actor.controlled && actor.pawn == pawn) == true) == true;

        public void AbortForEvent(string eventId, string reason)
        {
            HistoricalCinematicInstance instance = instances?.FirstOrDefault(item => item.eventId == eventId
                && item.state == HistoricalCinematicState.Running);
            if (instance == null) return;
            Release(instance);
            HistoricalCinematicPresentation.Cleanup(instance);
            instance.state = HistoricalCinematicState.Aborted;
            Log.Warning("[RimHistory] HCE for '" + eventId + "' was aborted: " + reason);
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            if (Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            foreach (HistoricalCinematicInstance instance in (instances ?? new List<HistoricalCinematicInstance>())
                .Where(item => item.state == HistoricalCinematicState.Running).ToList())
            {
                if (instance.isDialoguePreview || instance.isPresentationPreview) continue;
                if (instance.map == null || instance.map.Disposed || !instance.map.Tile.Valid)
                {
                    AbortForEvent(instance.eventId, "the cinematic map is no longer available");
                    continue;
                }
                int delta = instance.lastGameTick < 0 ? 1 : Math.Max(0, now - instance.lastGameTick);
                instance.lastGameTick = now;
                if (delta == 0 || now - instance.lastStageCheckTick < UpdateInterval) continue;
                instance.lastStageCheckTick = now;
                instance.stageElapsedTicks += Math.Max(UpdateInterval, delta);
                try { TickInstance(instance); }
                catch (Exception exception)
                {
                    Fail(instance, exception.GetBaseException().Message);
                }
            }
        }

        public override void GameComponentUpdate()
        {
            base.GameComponentUpdate();
            bool gamePaused = Find.TickManager?.Paused == true;
            float frameSeconds = Time.unscaledDeltaTime;
            foreach (HistoricalCinematicInstance instance in (instances ?? new List<HistoricalCinematicInstance>())
                .Where(item => item.state == HistoricalCinematicState.Running && item.dialoguePlayback != null
                    && !item.dialoguePlayback.dialogueCompleted).ToList())
            {
                if (!instance.dialoguePlayback.ignoreMissingSpeakers) SkipMissingRequiredSpeakers(instance);
                if (!gamePaused) instance.dialoguePlayback?.Update(frameSeconds);
                if (instance.isDialoguePreview && instance.dialoguePlayback?.dialogueCompleted == true)
                    instance.state = HistoricalCinematicState.Completed;
            }
            foreach (HistoricalCinematicInstance instance in (instances ?? new List<HistoricalCinematicInstance>())
                .Where(item => item.state == HistoricalCinematicState.Running).ToList())
            {
                HistoricalCinematicPresentation.Update(instance, frameSeconds, gamePaused);
                if (instance.isPreview && instance.presentation.titleDuration > 0f
                    && HistoricalCinematicPresentation.TitleComplete(instance))
                    instance.presentation.title = null;
                if (instance.isPresentationPreview && HistoricalCinematicPresentation.TitleComplete(instance))
                    instance.presentation.title = null;
                if (instance.isPresentationPreview && HistoricalCinematicPresentation.TitleComplete(instance)
                    && string.IsNullOrEmpty(instance.presentation.title))
                {
                    HistoricalCinematicPresentation.Cleanup(instance);
                    instance.state = HistoricalCinematicState.Completed;
                }
            }
            EnsureDialogueWindow();
        }

        public HistoricalCinematicInstance ActiveDialogueInstance => (instances ?? new List<HistoricalCinematicInstance>())
            .Where(instance => instance.state == HistoricalCinematicState.Running
                && instance.dialoguePlayback != null && !instance.dialoguePlayback.dialogueCompleted)
            .OrderByDescending(instance => instance.map == Find.CurrentMap).FirstOrDefault();

        internal Pawn GetActorPawn(HistoricalCinematicInstance instance, string actorId)
        {
            HistoricalCinematicActor actor = instance?.actors?.FirstOrDefault(item => item.actorId == actorId);
            Pawn pawn = actor?.pawn;
            return pawn != null && !pawn.Dead && !pawn.Destroyed && !pawn.Downed
                && pawn.Spawned && pawn.Map == instance.map ? pawn : null;
        }

        internal HistoricalCinematicActor GetActor(HistoricalCinematicInstance instance, string actorId) =>
            instance?.actors?.FirstOrDefault(item => item.actorId == actorId);

        internal void DialogueWindowClosed(HistoricalDialogueWindow window)
        {
            if (dialogueWindow == window) dialogueWindow = null;
        }

        private void EnsureDialogueWindow()
        {
            HistoricalCinematicInstance active = ActiveDialogueInstance;
            bool shouldShow = active?.dialoguePlayback.showPanel == true && active.map == Find.CurrentMap;
            if (!shouldShow)
            {
                if (dialogueWindow != null) dialogueWindow.Close(false);
                return;
            }
            if (dialogueWindow == null)
            {
                dialogueWindow = new HistoricalDialogueWindow(active.eventId);
                Find.WindowStack.Add(dialogueWindow);
            }
            else if (dialogueWindow.EventId != active.eventId)
            {
                dialogueWindow.Close(false);
                dialogueWindow = new HistoricalDialogueWindow(active.eventId);
                Find.WindowStack.Add(dialogueWindow);
            }
        }

        private void SkipMissingRequiredSpeakers(HistoricalCinematicInstance instance)
        {
            HistoricalDialoguePlayback playback = instance.dialoguePlayback;
            for (int i = 0; i < 10 && playback != null && !playback.dialogueCompleted; i++)
            {
                HistoricalDialogueLine line = playback.CurrentLine;
                if (line == null || !line.requireSpeaker || GetActorPawn(instance, line.speakerActorId) != null) return;
                Log.Warning("[RimHistory] Skipping dialogue line '" + line.lineId + "' because required speaker '"
                    + line.speakerActorId + "' is missing.");
                playback.SkipCurrentLine();
            }
        }

        private static void StartDialogue(HistoricalCinematicInstance instance, HistoricalDialoguePlayback playback)
        {
            playback.ownerEventId = instance.eventId;
            instance.dialoguePlayback = playback;
            if (playback.LineCount <= 0)
            {
                playback.dialogueCompleted = true;
                playback.state = HistoricalDialoguePlaybackState.Completed;
                Log.Warning("[RimHistory] Empty dialogue was skipped for event '" + instance.eventId + "'.");
                return;
            }
            HistoricalDialogueController.NotifyStarted(instance.eventId, playback);
        }

        private void TickInstance(HistoricalCinematicInstance instance)
        {
            HistoricalCinematicDef def = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(instance.cinematicDefName);
            if (def?.stages == null || instance.currentStageIndex < 0 || instance.currentStageIndex >= def.stages.Count)
            {
                Fail(instance, "cinematic definition or stage index is invalid");
                return;
            }
            HistoricalCinematicStage stage = def.stages[instance.currentStageIndex];
            if (stage == null) { Fail(instance, "current stage is null"); return; }
            instance.currentStageId = stage.stageId;
            if (!instance.stageEntered)
            {
                instance.stageEntered = true;
                if (!EnterStage(instance, stage)) return;
            }
            else if (stage.type == "MoveToCell" || stage.type == "ReturnActorsToGroups"
                || stage.type == "MoveGroupsToAreas")
                EnsureMovementJobs(instance, stage);
            if (StageComplete(instance, stage)) Advance(instance, def);
            else if (stage.timeoutTicks > 0 && instance.stageElapsedTicks >= stage.timeoutTicks)
            {
                HoldActors(instance, ActorsForStage(instance, stage));
                Log.Warning("[RimHistory] HCE stage '" + stage.type + "' timed out for event '" + instance.eventId + "'. Continuing.");
                Advance(instance, def);
            }
        }

        private bool EnterStage(HistoricalCinematicInstance instance, HistoricalCinematicStage stage)
        {
            switch (stage.type)
            {
                case "RegisterActors":
                    return true;
                case "MoveGroupsToAreas":
                    foreach (HistoricalCinematicMoveOrder order in stage.orders ?? new List<HistoricalCinematicMoveOrder>())
                        MoveActorsToArea(instance, ActorsInGroup(instance, order?.groupId), order);
                    return true;
                case "FaceDirection":
                    Rot4 rotation = ParseDirection(stage.direction);
                    foreach (HistoricalCinematicActor actor in ActorsForStage(instance, stage))
                        if (CanAct(actor, instance.map)) { Hold(actor); actor.pawn.Rotation = rotation; }
                    return true;
                case "Wait":
                    HoldActors(instance, ActorsForStage(instance, stage));
                    return true;
                case "HoldPosition":
                    HoldActors(instance, ActorsForStage(instance, stage));
                    return true;
                case "MoveToCell":
                    HistoricalCinematicActor selected = Actor(instance, stage.actorId);
                    if (selected == null || !TryResolveCell(instance, stage, out IntVec3 destination))
                    { Log.Warning("[RimHistory] HCE could not resolve MoveToCell target for actor '" + stage.actorId + "'."); return true; }
                    SetDestination(selected, destination, instance.map);
                    return true;
                case "FaceActor":
                    HistoricalCinematicActor faceActor = Actor(instance, stage.actorId);
                    HistoricalCinematicActor target = Actor(instance, stage.targetActorId);
                    if (faceActor != null && target != null && CanAct(faceActor, instance.map) && CanAct(target, instance.map))
                    {
                        Hold(faceActor);
                        faceActor.pawn.Rotation = Facing(faceActor.pawn.Position, target.pawn.Position);
                    }
                    return true;
                case "Dialogue":
                    HistoricalDialogueDef dialogue = DefDatabase<HistoricalDialogueDef>.GetNamedSilentFail(stage.dialogueDef);
                    if (dialogue == null)
                    {
                        Log.Error("[RimHistory] HCE dialogue definition '" + stage.dialogueDef + "' was not found.");
                        StartDialogue(instance, HistoricalDialoguePlayback.Narration("", "", 0));
                        return true;
                    }
                    StartDialogue(instance, HistoricalDialoguePlayback.FromDef(dialogue));
                    return true;
                case "ShowNarration":
                    string narration = !string.IsNullOrWhiteSpace(stage.textKey)
                        ? stage.textKey.Translate().ToString() : stage.text;
                    StartDialogue(instance, HistoricalDialoguePlayback.Narration(stage.title, narration, stage.durationTicks));
                    return true;
                case "ShowSpeechBubble":
                    string bubbleText = !string.IsNullOrWhiteSpace(stage.speechBubbleText)
                        ? stage.speechBubbleText
                        : !string.IsNullOrWhiteSpace(stage.textKey) ? stage.textKey.Translate().ToString() : stage.text;
                    ShowSpeechBubbleForActor(instance, stage.actorId, bubbleText,
                        stage.durationTicks);
                    return true;
                case "CameraFocus":
                case "CameraPan":
                case "CameraZoom":
                case "CameraFollow":
                case "CameraFrameGroup":
                    if (stage.type == "CameraZoom")
                    {
                        if (RimHistoryMod.CurrentSettings?.EnableCinematicCamera != false)
                            HistoricalCinematicPresentation.StartZoomTransition(instance,
                                HistoricalCinematicPresentation.ZoomSize(stage.zoomPreset), stage.transitionSeconds);
                        return true;
                    }
                    if (RimHistoryMod.CurrentSettings?.EnableCinematicCamera != false
                        && HistoricalCinematicPresentation.ResolveStageTarget(instance, stage, out IntVec3 cameraCell,
                        out string cameraActorId))
                    {
                        bool follow = stage.type == "CameraFollow";
                        HistoricalCinematicPresentation.StartCameraTransition(instance, cameraCell,
                            stage.type == "CameraFrameGroup"
                                ? HistoricalCinematicPresentation.FrameGroupZoom(instance, stage)
                                : HistoricalCinematicPresentation.ZoomSize(stage.zoomPreset), stage.transitionSeconds,
                            follow ? cameraActorId : null, follow);
                    }
                    else Log.Warning("[RimHistory] HCE skipped camera stage '" + stage.stageId + "' because its target was unavailable.");
                    return true;
                case "CameraRelease":
                    HistoricalCinematicPresentation.ReleaseCamera(instance);
                    return true;
                case "ShowTitle":
                    if (RimHistoryMod.CurrentSettings?.EnableCinematicTitles != false)
                        HistoricalCinematicPresentation.ShowTitle(instance, stage);
                    else { instance.presentation.titleDuration = stage.durationSeconds; instance.presentation.titleElapsed = stage.durationSeconds; }
                    return true;
                case "FadeOut":
                    if (RimHistoryMod.CurrentSettings?.EnableCinematicFades != false)
                        HistoricalCinematicPresentation.StartFade(instance, stage.targetOpacity <= 0f ? 1f : stage.targetOpacity,
                            stage.durationSeconds);
                    else
                    {
                        float targetOpacity = stage.targetOpacity <= 0f ? 1f : stage.targetOpacity;
                        instance.presentation.fadeOpacity = instance.presentation.fadeTargetOpacity = Mathf.Clamp01(targetOpacity);
                    }
                    return true;
                case "FadeIn":
                    if (RimHistoryMod.CurrentSettings?.EnableCinematicFades != false)
                        HistoricalCinematicPresentation.StartFade(instance, 0f, stage.durationSeconds);
                    else instance.presentation.fadeOpacity = instance.presentation.fadeTargetOpacity = 0f;
                    return true;
                case "SetLetterbox":
                    instance.presentation.letterboxEnabled = stage.letterboxEnabled
                        && RimHistoryMod.CurrentSettings?.EnableCinematicLetterbox != false;
                    return true;
                case "PlaySound":
                    bool soundStarted = RimHistoryMod.CurrentSettings?.EnableCinematicSoundEffects != false
                        && HistoricalCinematicPresentation.PlaySound(instance, stage,
                            RimHistoryMod.CurrentSettings?.CinematicSoundVolume ?? 1f);
                    instance.presentation.presentationWaitElapsed = 0f;
                    instance.presentation.presentationWaitDuration = soundStarted && stage.waitForCompletion
                        ? Mathf.Max(0f, stage.durationSeconds) : 0f;
                    return true;
                case "PlayMusic":
                    if (RimHistoryMod.CurrentSettings?.EnableCinematicMusic != false)
                    {
                        HistoricalCinematicPresentation.StartMusic(instance, stage,
                            RimHistoryMod.CurrentSettings?.CinematicMusicVolume ?? 0.7f);
                    }
                    return true;
                case "StopMusic":
                    HistoricalCinematicPresentation.StopMusic(instance, stage.fadeOutSeconds);
                    return true;
                case "ReturnActorsToGroups":
                    foreach (HistoricalCinematicActor returning in ActorsForStage(instance, stage))
                        if (returning.homeCell.IsValid) SetDestination(returning, returning.homeCell, instance.map);
                    return true;
                case "ReleaseAI":
                    Release(instance);
                    HistoricalCinematicPresentation.Cleanup(instance);
                    instance.state = HistoricalCinematicState.Completed;
                    Log.Message("[RimHistory] HCE for event '" + instance.eventId + "' completed and released its actors.");
                    return true;
                default:
                    Fail(instance, "unsupported stage type '" + stage.type + "'");
                    return false;
            }
        }

        private bool StageComplete(HistoricalCinematicInstance instance, HistoricalCinematicStage stage)
        {
            if (stage.type == "Wait") return instance.stageElapsedTicks >= Math.Max(0, stage.durationTicks);
            if (stage.type == "Dialogue" || stage.type == "ShowNarration")
                return instance.dialoguePlayback?.dialogueCompleted == true;
            if (stage.type == "ShowSpeechBubble") return instance.stageElapsedTicks >= Math.Max(0, stage.durationTicks);
            if (stage.type == "CameraFocus" || stage.type == "CameraPan" || stage.type == "CameraZoom"
                || stage.type == "CameraFrameGroup")
                return !stage.waitForCompletion || HistoricalCinematicPresentation.CameraTransitionComplete(instance);
            if (stage.type == "ShowTitle") return HistoricalCinematicPresentation.TitleComplete(instance);
            if (stage.type == "FadeOut" || stage.type == "FadeIn") return HistoricalCinematicPresentation.FadeComplete(instance);
            if (stage.type == "PlaySound") return !stage.waitForCompletion
                || instance.presentation.presentationWaitElapsed >= instance.presentation.presentationWaitDuration;
            if (stage.type == "ReleaseAI") return true;
            if (stage.type != "MoveGroupsToAreas" && stage.type != "MoveToCell" && stage.type != "ReturnActorsToGroups")
                return true;
            IEnumerable<HistoricalCinematicActor> movingActors = stage.type == "MoveGroupsToAreas"
                ? (stage.orders ?? new List<HistoricalCinematicMoveOrder>())
                    .SelectMany(order => ActorsInGroup(instance, order?.groupId))
                : ActorsForStage(instance, stage);
            return movingActors.Where(actor => CanAct(actor, instance.map))
                .All(actor => actor.targetCell.IsValid && actor.pawn.Position == actor.targetCell
                    && (actor.pawn.pather == null || !actor.pawn.pather.Moving));
        }

        private void Advance(HistoricalCinematicInstance instance, HistoricalCinematicDef def)
        {
            if (instance.state != HistoricalCinematicState.Running) return;
            instance.currentStageIndex++;
            instance.currentStageId = null;
            instance.stageEntered = false;
            instance.stageElapsedTicks = 0;
            if (instance.currentStageIndex >= def.stages.Count)
            {
                Release(instance);
                HistoricalCinematicPresentation.Cleanup(instance);
                instance.state = HistoricalCinematicState.Completed;
            }
        }

        private static IEnumerable<HistoricalCinematicActor> ActorsForStage(HistoricalCinematicInstance instance,
            HistoricalCinematicStage stage)
        {
            if (stage == null) return Enumerable.Empty<HistoricalCinematicActor>();
            if (!string.IsNullOrEmpty(stage.actorId)) return instance.actors.Where(actor => actor.actorId == stage.actorId);
            if (!string.IsNullOrEmpty(stage.groupId)) return instance.actors.Where(actor => actor.groupId == stage.groupId);
            if (stage.actorIds != null && stage.actorIds.Count > 0)
                return instance.actors.Where(actor => stage.actorIds.Contains(actor.actorId));
            return stage.type == "ReleaseAI" || stage.type == "Wait" ? instance.actors : Enumerable.Empty<HistoricalCinematicActor>();
        }

        private static IEnumerable<HistoricalCinematicActor> ActorsInGroup(HistoricalCinematicInstance instance, string groupId) =>
            instance.actors.Where(actor => actor.groupId == groupId);

        private static void EnsureMovementJobs(HistoricalCinematicInstance instance, HistoricalCinematicStage stage)
        {
            IEnumerable<HistoricalCinematicActor> actors = stage.type == "MoveGroupsToAreas"
                ? (stage.orders ?? new List<HistoricalCinematicMoveOrder>())
                    .SelectMany(order => ActorsInGroup(instance, order?.groupId))
                : ActorsForStage(instance, stage);
            foreach (HistoricalCinematicActor actor in actors.Where(actor => CanAct(actor, instance.map)
                && actor.targetCell.IsValid && actor.pawn.Position != actor.targetCell
                && actor.pawn.jobs?.curJob?.def != JobDefOf.Goto))
                SetDestination(actor, actor.targetCell, instance.map);
        }

        private static HistoricalCinematicActor Actor(HistoricalCinematicInstance instance, string actorId) =>
            instance.actors.FirstOrDefault(actor => actor.actorId == actorId);

        private static bool CanAct(HistoricalCinematicActor actor, Map map) => actor?.pawn != null
            && !actor.pawn.Dead && !actor.pawn.Destroyed && !actor.pawn.Downed && actor.pawn.Spawned
            && actor.pawn.Map == map;

        private static void MoveActorsToArea(HistoricalCinematicInstance instance,
            IEnumerable<HistoricalCinematicActor> actors, HistoricalCinematicMoveOrder order)
        {
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (templates == null || order == null) return;
            List<IntVec3> cells;
            if (!string.IsNullOrWhiteSpace(order.areaMarkerId))
                cells = templates.GetZoneCells(instance.map, order.areaMarkerId);
            else if (order.minX >= 0 && order.maxX >= order.minX && order.minZ >= 0 && order.maxZ >= order.minZ
                && templates.TryMapTemplateCell(instance.map, new IntVec3(order.minX, 0, order.minZ), out IntVec3 min)
                && templates.TryMapTemplateCell(instance.map, new IntVec3(order.maxX, 0, order.maxZ), out IntVec3 max))
                cells = instance.map.AllCells.Where(cell => cell.x >= min.x && cell.x <= max.x
                    && cell.z >= min.z && cell.z <= max.z).ToList();
            else
            {
                Log.Warning("[RimHistory] HCE move order for group '" + order.groupId + "' has no valid area.");
                return;
            }
            cells = cells.Where(cell => cell.InBounds(instance.map) && cell.Standable(instance.map)
                && cell.GetEdifice(instance.map) == null).ToList();
            if (cells.Count == 0)
            {
                Log.Warning("[RimHistory] HCE area for group '" + order.groupId + "' has no usable cells.");
                return;
            }
            HashSet<IntVec3> assigned = new HashSet<IntVec3>();
            foreach (HistoricalCinematicActor actor in actors.Where(actor => CanAct(actor, instance.map)))
            {
                List<IntVec3> candidates = cells.Where(cell => !assigned.Contains(cell)
                    && instance.map.reachability.CanReach(actor.pawn.Position, cell, PathEndMode.OnCell,
                        TraverseParms.For(actor.pawn, Danger.Deadly))).ToList();
                if (candidates.Count == 0) candidates = cells.Where(cell => !assigned.Contains(cell)).ToList();
                if (candidates.Count == 0) candidates = cells;
                IntVec3 target = candidates.RandomElement();
                assigned.Add(target);
                SetDestination(actor, target, instance.map);
            }
        }

        private static void SetDestination(HistoricalCinematicActor actor, IntVec3 target, Map map)
        {
            if (!CanAct(actor, map) || !target.InBounds(map) || !target.Standable(map)) return;
            actor.targetCell = target;
            actor.holding = false;
            if (actor.pawn.Position == target) { Hold(actor); return; }
            actor.pawn.jobs?.StopAll(false, true);
            actor.pawn.pather?.StopDead();
            actor.pawn.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, target), JobTag.Misc);
        }

        private static void HoldActors(HistoricalCinematicInstance instance, IEnumerable<HistoricalCinematicActor> actors)
        {
            foreach (HistoricalCinematicActor actor in actors.Where(actor => CanAct(actor, instance.map))) Hold(actor);
        }

        private static void Hold(HistoricalCinematicActor actor)
        {
            actor.pawn.jobs?.StopAll(false, true);
            actor.pawn.pather?.StopDead();
            actor.holding = true;
        }

        private static bool TryResolveCell(HistoricalCinematicInstance instance, HistoricalCinematicStage stage,
            out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (stage.targetX < 0 || stage.targetZ < 0) return false;
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (templates == null || !templates.TryMapTemplateCell(instance.map,
                new IntVec3(stage.targetX, 0, stage.targetZ), out IntVec3 center)) return false;
            cell = instance.map.AllCells.Where(candidate => candidate.DistanceToSquared(center) <= 144
                    && candidate.Standable(instance.map) && candidate.GetEdifice(instance.map) == null)
                .OrderBy(candidate => candidate.DistanceToSquared(center))
                .DefaultIfEmpty(IntVec3.Invalid).First();
            return cell.IsValid;
        }

        private static Rot4 ParseDirection(string direction) => direction == "North" ? Rot4.North
            : direction == "South" ? Rot4.South : direction == "West" ? Rot4.West : Rot4.East;

        private static Rot4 Facing(IntVec3 from, IntVec3 to)
        {
            int dx = to.x - from.x;
            int dz = to.z - from.z;
            return Math.Abs(dx) > Math.Abs(dz) ? (dx >= 0 ? Rot4.East : Rot4.West)
                : (dz >= 0 ? Rot4.North : Rot4.South);
        }

        private void Fail(HistoricalCinematicInstance instance, string reason)
        {
            Release(instance);
            HistoricalCinematicPresentation.Cleanup(instance);
            instance.state = HistoricalCinematicState.Failed;
            Log.Error("[RimHistory] HCE for event '" + instance.eventId + "' failed: " + reason
                + ". The original battle flow will continue.");
        }

        private static void Release(HistoricalCinematicInstance instance)
        {
            if (instance.dialoguePlayback != null && !instance.dialoguePlayback.dialogueCompleted)
            {
                instance.dialoguePlayback.dialogueCompleted = true;
                instance.dialoguePlayback.state = HistoricalDialoguePlaybackState.Aborted;
                HistoricalDialogueController.NotifyAborted(instance.eventId);
            }
            foreach (HistoricalCinematicActor actor in instance.actors ?? new List<HistoricalCinematicActor>())
            {
                if (actor == null) continue;
                if (actor.pawn != null && !actor.pawn.Destroyed && actor.pawn.jobs?.curJob?.def == JobDefOf.Goto)
                {
                    actor.pawn.jobs.StopAll(false, true);
                    actor.pawn.pather?.StopDead();
                }
                actor.controlled = false;
            }
            if (instance.isPreview) CleanupPreview(instance);
        }

        private static bool IsPreviewCellUsable(Map map, IntVec3 cell) => cell.InBounds(map)
            && cell.Standable(map) && cell.GetEdifice(map) == null
            && !map.thingGrid.ThingsListAt(cell).Any(thing => thing is Pawn
                || thing.def.passability == Traversability.Impassable);

        private static IntVec3 TakeRandomCell(List<IntVec3> cells)
        {
            int index = Rand.Range(0, cells.Count);
            IntVec3 cell = cells[index];
            cells.RemoveAt(index);
            return cell;
        }

        private static void CleanupPreview(HistoricalCinematicInstance instance)
        {
            foreach (Pawn pawn in instance.previewPawns ?? new List<Pawn>())
                if (pawn != null && !pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
            instance.previewPawns?.Clear();
            instance.previewFactions?.Clear();
            instance.actors?.Clear();
        }

        public void ShowSpeechBubbleForCurrentLine(HistoricalDialogueLine line)
        {
            if (!speechBubblesEnabled) return;
            HistoricalCinematicInstance instance = ActiveDialogueInstance;
            if (instance == null) return;
            HistoricalCinematicDef cinematic = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(instance.cinematicDefName);
            HistoricalCinematicStage currentStage = cinematic?.stages != null && instance.currentStageIndex >= 0
                && instance.currentStageIndex < cinematic.stages.Count ? cinematic.stages[instance.currentStageIndex] : null;
            if (currentStage?.autoFocusSpeaker == true && RimHistoryMod.CurrentSettings?.AutoFocusDialogueSpeaker != false
                && !string.IsNullOrWhiteSpace(line?.speakerActorId)
                && instance.presentation.autoCameraEnabled
                && instance.presentation.lastDialogueSpeakerId != line.speakerActorId)
            {
                HistoricalCinematicActor speaker = instance.actors?.FirstOrDefault(actor => actor.actorId == line.speakerActorId);
                if (speaker?.pawn != null && speaker.pawn.Spawned && speaker.pawn.Map == instance.map)
                    HistoricalCinematicPresentation.StartCameraTransition(instance, speaker.pawn.Position,
                        HistoricalCinematicPresentation.ZoomSize(currentStage.speakerZoomPreset),
                        currentStage.cameraTransitionSeconds, speaker.actorId);
                instance.presentation.lastDialogueSpeakerId = line.speakerActorId;
            }
            HistoricalDialogueDef def = instance.dialoguePlayback.Definition;
            string text = instance.dialoguePlayback.CurrentText;
            string bubble = HistoricalDialogueController.BubbleText(def, line, text);
            if (!string.IsNullOrWhiteSpace(bubble)
                && GetActorPawn(instance, line.speakerActorId) != null)
                ShowSpeechBubbleForActor(instance, line.speakerActorId, bubble, line.durationTicks);
        }

        private void ShowSpeechBubbleForActor(HistoricalCinematicInstance instance, string actorId,
            string text, int durationTicks)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Pawn pawn = GetActorPawn(instance, actorId);
            if (pawn == null)
            {
                Log.Warning("[RimHistory] Cannot show a historical speech bubble because actor '" + actorId + "' is unavailable.");
                return;
            }
            MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, text, 1f);
        }

        private static void RegisterActors(HistoricalCinematicInstance cinematic,
            HistoricalEventInstance historicalEvent, HistoricalEventDef eventDef)
        {
            foreach (HistoricalArmyRuntime army in historicalEvent.armies ?? new List<HistoricalArmyRuntime>())
            {
                HistoricalArmyDef armyDef = eventDef.armies?.FirstOrDefault(def => def.armyId == army.armyId);
                foreach (Pawn pawn in army.members ?? new List<Pawn>())
                {
                    if (pawn == null || cinematic.actors.Any(actor => actor.pawn == pawn)) continue;
                    string actorId = pawn == army.faction?.leader && !string.IsNullOrEmpty(armyDef?.cinematicLeaderActorId)
                        ? armyDef.cinematicLeaderActorId : army.armyId + "_" + pawn.thingIDNumber;
                    HistoricalCharacterDef characterDef = eventDef.historicalCharacters?.FirstOrDefault(def =>
                        historicalEvent.historicalCharacters?.Any(record => record.uniqueId == def.uniqueId && record.pawn == pawn) == true);
                    if (!string.IsNullOrEmpty(characterDef?.cinematicActorId)) actorId = characterDef.cinematicActorId;
                    cinematic.actors.Add(new HistoricalCinematicActor
                    {
                        actorId = actorId,
                        groupId = army.armyId,
                        pawn = pawn,
                        homeCell = pawn.Position,
                        targetCell = IntVec3.Invalid
                    });
                }
            }
        }
    }
}
