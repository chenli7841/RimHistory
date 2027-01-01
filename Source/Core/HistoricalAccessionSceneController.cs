using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public sealed class HistoricalAccessionSceneDef : Def
    {
        public string eventId;
        public string successorUniqueId = "historical.zheng.wu";
        public string pawnKindDefName = "Villager";
        public string guardPawnKindDefName = "Tribal_Warrior";
        public string factionDefName = "Faction_Zheng";
        public string eventAreaMarkerId = "zw_accession_event_area";
        public string mainPositionMarkerId = "zw_accession_main_position";
        public string hostPositionMarkerId = "zw_accession_host_position";
        public string officialPositionsMarkerId = "zw_accession_official_positions";
        public string guardPositionsMarkerId = "zw_accession_guard_positions";
        public string crowdAreaMarkerId = "zw_accession_crowd_area";
        public string observationAreaMarkerId = "zw_accession_observation_area";
        public string entrancePositionMarkerId = "zw_accession_entrance_position";
        public string exitPositionMarkerId = "zw_accession_exit_position";
        public string assemblyPositionMarkerId = "zw_accession_assembly_position";
        public string receptionAreaMarkerId = "zw_accession_reception_area";
        public string principalReceptionAreaMarkerId = "zw_accession_principal_reception_area";
        public string guardRestAreaMarkerId = "zw_accession_guard_rest_area";
        public int witnessRadius = 35;
        public int officialCount = 6;
        public int royalClanMemberCount = 8;
        public int guardCount = 12;
        public int crowdCount = 12;
        public int attendantCount = 4;
        public int gatheringTicks = 2400;
        public int narrationTicks = 900;
        public int entranceTicks = 2400;
        public int acclamationTicks = 1800;
        public int closingTicks = 2400;
        public int dispersalTicks = 2400;
        public int socialReceptionTicks = 5000;
        public int privateAudienceTicks = 3750;
        public int privateAudienceWithoutBanquetTicks = 7500;
        public int farewellTicks = 1250;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            else if (!DefDatabase<HistoricalEventDef>.AllDefsListForReading.Any(item => item.defName == eventId
                && item.eventType == "HistoricalMilestone" && item.milestoneSceneDefName == defName))
                yield return "eventId must reference a HistoricalMilestone that points to this scene def.";
            if (string.IsNullOrWhiteSpace(successorUniqueId)) yield return "successorUniqueId is required.";
            if (string.IsNullOrWhiteSpace(pawnKindDefName)) yield return "pawnKindDefName is required.";
            if (string.IsNullOrWhiteSpace(guardPawnKindDefName)) yield return "guardPawnKindDefName is required.";
            if (officialCount < 0 || royalClanMemberCount < 0 || guardCount < 0
                || crowdCount < 0 || attendantCount < 0) yield return "Participant counts cannot be negative.";
            if (witnessRadius < 0) yield return "witnessRadius cannot be negative.";
            if (gatheringTicks < 0 || narrationTicks < 0 || entranceTicks < 0
                || acclamationTicks < 0 || closingTicks < 0 || dispersalTicks < 0
                || socialReceptionTicks < 0 || privateAudienceTicks < 0 || privateAudienceWithoutBanquetTicks < 0 || farewellTicks < 0)
                yield return "Scene durations cannot be negative.";
        }
    }

    public sealed class HistoricalAccessionSceneRuntime : IExposable
    {
        public bool started;
        public bool resultApplied;
        public bool witnessChecked;
        public bool sceneDegraded;
        public int phase;
        public int phaseTicks;
        public int phaseDurationOverrideTicks = -1;
        public int departureGroupsDispatched;
        public int lastTick = -1;
        public List<HistoricalTimelineEntry> timeline = new List<HistoricalTimelineEntry>();
        public string degradationReason;
        public List<Pawn> temporaryActors = new List<Pawn>();
        public List<Pawn> witnesses = new List<Pawn>();
        public Pawn successor;
        public Pawn host;
        public List<Pawn> officials = new List<Pawn>();
        public List<Pawn> royalClanMembers = new List<Pawn>();
        public List<Pawn> guards = new List<Pawn>();
        public List<Pawn> crowd = new List<Pawn>();
        public List<Pawn> attendants = new List<Pawn>();
        public List<Pawn> residents = new List<Pawn>();
        public bool residentsCollected;
        public long nextGuestArrivalTick = -1;
        public long nextGuardArrivalTick = -1;
        public HistoricalCeremonySeatingRuntime seating;
        public HistoricalBanquetRuntime banquet;
        public HistoricalCeremonyLayoutContext layout;
        public HistoricalCeremonyPerformanceRuntime performance;
        public HistoricalCeremonyReceptionRuntime reception;
        public HistoricalPrivateConversationRuntime privateConversation;
        public HistoricalCeremonyPresentationReport presentationReport;

        public void ExposeData()
        {
            Scribe_Values.Look(ref started, "started", false);
            Scribe_Values.Look(ref resultApplied, "resultApplied", false);
            Scribe_Values.Look(ref witnessChecked, "witnessChecked", false);
            Scribe_Values.Look(ref sceneDegraded, "sceneDegraded", false);
            Scribe_Values.Look(ref phase, "phase", 0);
            Scribe_Values.Look(ref phaseTicks, "phaseTicks", 0);
            Scribe_Values.Look(ref phaseDurationOverrideTicks, "phaseDurationOverrideTicks", -1);
            Scribe_Values.Look(ref departureGroupsDispatched, "departureGroupsDispatched", 0);
            Scribe_Values.Look(ref lastTick, "lastTick", -1);
            Scribe_Collections.Look(ref timeline, "historicalTimeline", LookMode.Deep);
            Scribe_Values.Look(ref degradationReason, "degradationReason");
            Scribe_Collections.Look(ref temporaryActors, "temporaryActors", LookMode.Reference);
            Scribe_Collections.Look(ref witnesses, "witnesses", LookMode.Reference);
            Scribe_References.Look(ref successor, "successor");
            Scribe_References.Look(ref host, "host");
            Scribe_Collections.Look(ref officials, "officials", LookMode.Reference);
            Scribe_Collections.Look(ref royalClanMembers, "royalClanMembers", LookMode.Reference);
            Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
            Scribe_Collections.Look(ref crowd, "crowd", LookMode.Reference);
            Scribe_Collections.Look(ref attendants, "attendants", LookMode.Reference);
            Scribe_Collections.Look(ref residents, "ceremonyResidents", LookMode.Reference);
            Scribe_Values.Look(ref residentsCollected, "residentsCollected", false);
            Scribe_Values.Look(ref nextGuestArrivalTick, "nextGuestArrivalTick", -1L);
            Scribe_Values.Look(ref nextGuardArrivalTick, "nextGuardArrivalTick", -1L);
            Scribe_Deep.Look(ref seating, "seating");
            Scribe_Deep.Look(ref banquet, "banquet");
            Scribe_Deep.Look(ref layout, "ceremonyLayout");
            Scribe_Deep.Look(ref performance, "formalPerformance");
            Scribe_Deep.Look(ref reception, "ceremonyReception");
            Scribe_Deep.Look(ref privateConversation, "privateConversation");
            Scribe_Deep.Look(ref presentationReport, "presentationReport");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                temporaryActors = (temporaryActors ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                timeline = (timeline ?? new List<HistoricalTimelineEntry>()).Where(entry => entry != null)
                    .OrderBy(entry => entry.sequence).ToList();
                witnesses = (witnesses ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                officials = (officials ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
                royalClanMembers = (royalClanMembers ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
                guards = (guards ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
                crowd = (crowd ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
                attendants = (attendants ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
                residents = (residents ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
            }
        }
    }

    internal static class HistoricalAccessionSceneController
    {
        private const string EventId = "HE_ZhengWuGongAccession";

        public static void TickPreparation(HistoricalEventInstance instance, HistoricalEventDef eventDef, long now)
        {
            if (instance == null || eventDef?.defName != EventId || now >= instance.scheduledTick) return;
            long fourHours = 4L * GenDate.TicksPerHour;
            if (now < instance.scheduledTick - fourHours) return;
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (map == null || !map.mapPawns.FreeColonists.Any(IsLivingPlayerColonist)) return;
            HistoricalAccessionSceneDef scene = DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(eventDef.milestoneSceneDefName);
            Faction faction = Find.FactionManager?.AllFactionsListForReading
                .FirstOrDefault(item => item?.def?.defName == scene?.factionDefName);
            if (scene == null || faction == null) return;
            HistoricalAccessionSceneRuntime runtime = instance.accessionScene ?? new HistoricalAccessionSceneRuntime();
            instance.accessionScene = runtime;
            HistoricalFactionDiplomacy.EnforceNow();
            IntVec3 assembly = ResolveCell(Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>(),
                map, scene.assemblyPositionMarkerId, scene.eventAreaMarkerId);
            if (!assembly.IsValid) assembly = FindSafeCell(map, map.Center);
            if (!assembly.IsValid) return;

            if (now >= instance.scheduledTick - fourHours && runtime.guards.Count < scene.guardCount
                && (runtime.nextGuardArrivalTick < 0 || now >= runtime.nextGuardArrivalTick))
            {
                PawnKindDef guardKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(scene.guardPawnKindDefName)
                    ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Tribal_Warrior");
                if (guardKind != null)
                {
                    runtime.guards.AddRange(SpawnMany(guardKind, faction, map,
                        Math.Min(4, scene.guardCount - runtime.guards.Count), assembly, "郑国护卫", runtime));
                    HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.guards, map, scene, runtime,
                        "guards", scene.guardPositionsMarkerId, scene.eventAreaMarkerId, true, 2);
                    runtime.nextGuardArrivalTick = now + 180;
                    Log.Message("[RimHistory][HCS] Guard arrival on Tile " + instance.targetTileId
                        + "; batch=4, count=" + runtime.guards.Count + "/" + scene.guardCount + ".");
                }
            }
            if (now >= instance.scheduledTick - 3L * GenDate.TicksPerHour
                && (runtime.host == null || runtime.officials.Count < scene.officialCount
                    || runtime.royalClanMembers.Count < scene.royalClanMemberCount || runtime.crowd.Count < scene.crowdCount)
                && (runtime.nextGuestArrivalTick < 0 || now >= runtime.nextGuestArrivalTick))
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(scene.pawnKindDefName)
                    ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Villager");
                if (kind != null)
                {
                    if (runtime.host == null)
                    {
                        runtime.host = SpawnTemporary(kind, faction, map, assembly, "郑国臣属", runtime);
                        HistoricalCeremonySpatialAssignmentService.MoveGroup(new[] { runtime.host }, map, scene, runtime,
                            "host", scene.hostPositionMarkerId, scene.eventAreaMarkerId);
                    }
                    else if (runtime.officials.Count < scene.officialCount)
                    {
                        runtime.officials.AddRange(SpawnMany(kind, faction, map,
                            Math.Min(3, scene.officialCount - runtime.officials.Count), assembly, "郑国大臣", runtime));
                        HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.officials, map, scene, runtime,
                            "officials", scene.officialPositionsMarkerId, scene.eventAreaMarkerId);
                    }
                    else if (runtime.royalClanMembers.Count < scene.royalClanMemberCount)
                    {
                        runtime.royalClanMembers.AddRange(SpawnMany(kind, faction, map,
                            Math.Min(4, scene.royalClanMemberCount - runtime.royalClanMembers.Count), assembly, "郑国宗族", runtime));
                        HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.royalClanMembers, map, scene, runtime,
                            "royal-clan", scene.crowdAreaMarkerId, scene.eventAreaMarkerId);
                    }
                    else if (runtime.crowd.Count < scene.crowdCount)
                    {
                        runtime.crowd.AddRange(SpawnMany(kind, faction, map,
                            Math.Min(4, scene.crowdCount - runtime.crowd.Count), assembly, "郑国宾客", runtime));
                        HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.crowd, map, scene, runtime,
                            "guests", scene.crowdAreaMarkerId, scene.eventAreaMarkerId);
                    }
                    runtime.nextGuestArrivalTick = now + 180;
                    Log.Message("[RimHistory][HCS] Guest arrival on Tile " + instance.targetTileId
                        + "; count=" + (1 + runtime.officials.Count + runtime.royalClanMembers.Count + runtime.crowd.Count) + ".");
                }
            }
            if (now >= instance.scheduledTick - 90L * GenDate.TicksPerHour && !runtime.residentsCollected)
            {
                runtime.residentsCollected = true;
                runtime.residents = CivilianResidentGenerator.GetSpawnedResidents(map, "zhengyivillage")
                    .Where(pawn => pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed
                        && !HealthAIUtility.ShouldSeekMedicalRest(pawn)
                        && CivilianLife.DangerAt(map, pawn.Position) == CivilianDanger.Safe
                        && pawn.CanReach(assembly, PathEndMode.OnCell, Danger.Some)).ToList();
                HistoricalCeremonySpatialAssignmentService.Prepare(map, scene, runtime);
                HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.residents, map, scene, runtime,
                    "residents", scene.observationAreaMarkerId, scene.crowdAreaMarkerId);
                HistoricalCeremonyDef ceremonyDef = DefDatabase<HistoricalCeremonyDef>.AllDefsListForReading
                    .FirstOrDefault(definition => definition?.eventId == instance.eventId);
                if (ceremonyDef != null)
                {
                    HistoricalCeremonyInstance ceremony = HistoricalCeremonyRuntimeService.EnsureInstance(
                        instance, ceremonyDef, map, instance.scheduledTick);
                    ceremony.state = HistoricalCeremonyState.Preparing;
                    RegisterCeremonyParticipants(ceremony, runtime, Find.TickManager?.TicksAbs ?? (long)now);
                    HistoricalCeremonyRuntimeService.EnterPhase(ceremony, ceremonyDef,
                        "ZW_LocalResidentArrival", Find.TickManager?.TicksAbs ?? (long)now, runtime.residents.Count);
                }
                Log.Message("[RimHistory][HCS] Resident arrival group prepared on Tile " + instance.targetTileId
                    + "; eligible=" + runtime.residents.Count + ".");
            }
        }

        public static bool IsRegisteredParticipant(Pawn pawn)
        {
            if (pawn == null) return false;
            return HistoricalEventManager.Current?.AllInstances?.Any(instance => instance != null
                && instance.state != HistoricalEventState.Completed
                && instance.accessionScene != null
                && (ReferenceEquals(instance.accessionScene.successor, pawn)
                    || instance.accessionScene.temporaryActors?.Contains(pawn) == true
                    || instance.accessionScene.guards?.Contains(pawn) == true
                    || instance.ceremony?.participants?.Any(record => ReferenceEquals(record?.pawn, pawn)
                        && record.state != CeremonyParticipantState.Released
                        && record.state != CeremonyParticipantState.Departed
                        && record.state != CeremonyParticipantState.Cancelled) == true)) == true;
        }

        public static bool TryBegin(HistoricalEventManager manager, HistoricalEventInstance instance,
            HistoricalEventDef eventDef, long now)
        {
            HistoricalAccessionSceneDef scene = DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(
                eventDef?.milestoneSceneDefName);
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance?.targetTileId);
            if (scene == null || map == null || !map.mapPawns.FreeColonists.Any(IsLivingPlayerColonist)) return false;

            instance.executionMode = HistoricalExecutionMode.LiveSimulation;
            instance.witnessStatus = HistoricalWitnessStatus.Pending;
            instance.witnessEligibilityEvaluated = true;
            instance.playerQualifiedAtStart = true;
            instance.accessionScene = instance.accessionScene ?? new HistoricalAccessionSceneRuntime();
            HistoricalAccessionSceneRuntime runtime = instance.accessionScene;
            if (runtime.started) return true;
            runtime.started = true;
            runtime.lastTick = Find.TickManager?.TicksGame ?? 0;
            try
            {
                HistoricalFactionDiplomacy.EnforceNow();
                SpawnParticipants(manager, instance, scene, map, runtime);
                HistoricalCeremonyDef ceremonyDef = DefDatabase<HistoricalCeremonyDef>.AllDefsListForReading
                    .FirstOrDefault(definition => definition?.eventId == instance.eventId);
                if (ceremonyDef != null)
                {
                    HistoricalCeremonyInstance ceremony = HistoricalCeremonyRuntimeService.EnsureInstance(
                        instance, ceremonyDef, map, instance.scheduledTick);
                    ceremony.state = HistoricalCeremonyState.Running;
                    RegisterCeremonyParticipants(ceremony, runtime, Find.TickManager?.TicksAbs ?? runtime.lastTick);
                    HistoricalCeremonyRuntimeService.EnterPhase(ceremony, ceremonyDef,
                        "ZW_Assembly", runtime.lastTick, runtime.temporaryActors.Count + 1);
                }
                runtime.phase = 0;
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 0, runtime.lastTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
                SendNotice("郑国旧邑人群渐渐聚集，臣属与护卫各自就位。");
                Log.Message("[RimHistory] Began the Zheng accession scene on Tile " + instance.targetTileId
                    + "; temporary crowd=" + runtime.temporaryActors.Count + ".");
                return true;
            }
            catch (Exception exception)
            {
                runtime.sceneDegraded = true;
                runtime.degradationReason = exception.GetBaseException().Message;
                foreach (Pawn pawn in runtime.temporaryActors.Where(pawn => pawn != null && pawn.Spawned).ToList())
                    pawn.ExitMap(false, Rot4.Invalid);
                if (runtime.successor != null && runtime.successor.Spawned)
                    runtime.successor.ExitMap(false, Rot4.Invalid);
                Log.Warning("[RimHistory] Zheng accession scene setup failed and will resolve historically: "
                    + runtime.degradationReason);
                manager.CompleteMilestone(instance, eventDef, now, HistoricalWitnessStatus.Missed);
                return true;
            }
        }

        public static void Tick(HistoricalEventManager manager, HistoricalEventInstance instance,
            HistoricalEventDef eventDef, long now)
        {
            HistoricalAccessionSceneRuntime runtime = instance.accessionScene;
            HistoricalAccessionSceneDef scene = DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(
                eventDef.milestoneSceneDefName);
            if (runtime != null && !runtime.started)
            {
                if (TryBegin(manager, instance, eventDef, now)) return;
                manager.CompleteMilestone(instance, eventDef, now, HistoricalWitnessStatus.Missed);
                return;
            }
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (runtime == null || scene == null || map == null || map.Disposed)
            {
                if (runtime != null) runtime.sceneDegraded = true;
                manager.CompleteMilestone(instance, eventDef, now,
                    instance.firstHandRecordUnlocked ? HistoricalWitnessStatus.Witnessed
                        : runtime?.witnessChecked == true ? HistoricalWitnessStatus.PartiallyWitnessed
                        : HistoricalWitnessStatus.Missed);
                return;
            }

            int currentTick = Find.TickManager?.TicksGame ?? runtime.lastTick;
            int delta = runtime.lastTick < 0 ? 1 : Math.Max(0, currentTick - runtime.lastTick);
            runtime.lastTick = currentTick;
            runtime.phaseTicks += delta;
            HistoricalAccessionDialogueService.Tick(instance, scene, runtime, map);
            HistoricalCeremonyPerformanceService.Tick(instance, scene, runtime, map, currentTick);
            HistoricalCeremonyReceptionService.Tick(instance, scene, runtime, map, currentTick);
            HistoricalPrivateConversationService.Tick(instance, runtime, map, currentTick);
            HistoricalPreparationPresentationService.Tick(instance, runtime, map, currentTick);
            if (runtime.phase < 5 && (currentTick % 60) < Math.Max(1, delta))
                HistoricalCeremonySpatialAssignmentService.Maintain(runtime, map);

            if (runtime.phase == 2 && runtime.seating != null && !runtime.seating.audienceInitialized
                && !runtime.seating.snapshotCaptured)
                HistoricalCeremonySeatingService.InitializeAudienceAndAssign(instance, map, scene, runtime);
            if (runtime.phase < 3)
                HistoricalCeremonySeatingService.ReconcileBeforeFormalStart(instance, map, scene, runtime);

            if (runtime.phase == 0 && runtime.phaseTicks >= scene.gatheringTicks)
            {
                SendNotice("桓公死于王室之难，郑人聚于旧邑，商议承继之事。此为场景叙述，并非史书原文。");
                runtime.phase = 1; runtime.phaseTicks = 0;
                RecordCeremonyPhase(instance, "ZW_FormalOpening", currentTick, runtime);
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 1, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 1 && runtime.phaseTicks >= scene.narrationTicks)
            {
                MoveToMarker(runtime.successor, map, scene.entrancePositionMarkerId, scene.eventAreaMarkerId);
                HistoricalCeremonySeatingService.InitializeAudienceAndAssign(instance, map, scene, runtime);
                runtime.phase = 2; runtime.phaseTicks = 0;
                RecordCeremonyPhase(instance, "ZW_PrincipalArrival", currentTick, runtime);
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 2, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 2 && runtime.phaseTicks >= scene.entranceTicks)
            {
                MoveToMarker(runtime.successor, map, scene.mainPositionMarkerId, scene.eventAreaMarkerId);
                Face(runtime.host, runtime.successor);
                foreach (Pawn pawn in runtime.officials) Face(pawn, runtime.successor);
                runtime.phase = 3; runtime.phaseTicks = 0;
                RecordCeremonyPhase(instance, "ZW_FormalDeclaration", currentTick, runtime);
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 3, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 3)
            {
                int evaluationGraceTicks = HistoricalCeremonySeatingService.EvaluationGraceTicks(instance);
                if (!runtime.resultApplied && runtime.phaseTicks >= Math.Max(evaluationGraceTicks, 1500))
                {
                    HistoricalCeremonySeatingService.CaptureSnapshot(instance, map);
                    runtime.resultApplied = true;
                    RecordWitnesses(instance, scene, map, runtime);
                    SendNotice("郑人共立公子掘突为新君，后世称郑武公。历史结果按既定事件进程结算，现场礼仪演出仍继续进行。", critical: true);
                    instance.resultApplied = true;
                    instance.historicalGoalAchieved = true;
                    EasternZhouHistoricalRulerPatch.RefreshCurrentHistoricalRulers();
                }
                if (runtime.phaseTicks >= scene.acclamationTicks)
                { runtime.phase = 4; runtime.phaseTicks = 0; HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 4, currentTick); HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase); }
            }
            else if (runtime.phase == 4 && runtime.phaseTicks >= scene.closingTicks)
            {
                SendNotice("即位仪式结束，宾客仍可在礼院中交谈。宴席将在稍后开始。");
                HistoricalCeremonySeatingService.ReleaseAssignments(instance);
                HistoricalCeremonySpatialAssignmentService.Release(runtime);
                runtime.phase = 7;
                runtime.phaseTicks = 0;
                long plannedReceptionEnd = instance.scheduledTick + 4L * GenDate.TicksPerHour;
                runtime.phaseDurationOverrideTicks = Math.Max(0, Math.Min(scene.socialReceptionTicks,
                    (int)Math.Max(0, plannedReceptionEnd - currentTick)));
                HistoricalCeremonyReceptionService.Begin(instance, scene, runtime, map, currentTick);
                RecordCeremonyPhase(instance, "ZW_SocialReception", currentTick, runtime);
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 7, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 7 && runtime.phaseTicks >= Math.Max(0,
                runtime.phaseDurationOverrideTicks >= 0 ? runtime.phaseDurationOverrideTicks : scene.socialReceptionTicks))
            {
                HistoricalCeremonyReceptionService.End(instance, runtime, map, currentTick);
                SendNotice("即位宴席开始。");
                bool banquetStarted = HistoricalBanquetService.TryStart(instance, scene, runtime, map);
                if (banquetStarted) HistoricalAccessionDialogueService.OnBanquetStarted(instance);
                else Log.Message("[RimHistory][HCS] Accession banquet could not start; continuing to the private-audience phase.");
                runtime.phase = banquetStarted ? 6 : 8;
                runtime.phaseDurationOverrideTicks = banquetStarted ? scene.privateAudienceTicks
                    : Math.Max(0, scene.privateAudienceWithoutBanquetTicks - scene.farewellTicks);
                runtime.phaseTicks = 0;
                RecordCeremonyPhase(instance, banquetStarted ? "ZW_Banquet" : "ZW_PrivateAudience", currentTick, runtime);
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, runtime.phase, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
                if (!banquetStarted) HistoricalCeremonyReceptionService.BeginEvening(instance, scene, runtime, map, currentTick);
            }
            else if (runtime.phase == 6 && HistoricalBanquetService.Tick(instance, scene, runtime, map))
            {
                HistoricalAccessionDialogueService.OnBanquetCompleted(instance);
                SendNotice("即位宴席结束，夜间交流仍在继续。");
                runtime.phase = 8;
                runtime.phaseDurationOverrideTicks = scene.privateAudienceTicks;
                runtime.phaseTicks = 0;
                RecordCeremonyPhase(instance, "ZW_PrivateAudience", currentTick, runtime);
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 8, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
                HistoricalCeremonyReceptionService.BeginEvening(instance, scene, runtime, map, currentTick);
            }
            else if (runtime.phase == 8 && runtime.phaseTicks >= Math.Max(0,
                runtime.phaseDurationOverrideTicks >= 0 ? runtime.phaseDurationOverrideTicks : scene.privateAudienceTicks))
            {
                HistoricalCeremonyReceptionService.End(instance, runtime, map, currentTick);
                SendNotice("夜间交流结束，宾客开始告别。稍后将分批离场。");
                runtime.phase = 9;
                runtime.phaseTicks = 0;
                runtime.phaseDurationOverrideTicks = scene.farewellTicks;
                RecordCeremonyPhase(instance, "ZW_Farewell", currentTick, runtime);
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 9, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 9 && runtime.phaseTicks >= Math.Max(0,
                runtime.phaseDurationOverrideTicks >= 0 ? runtime.phaseDurationOverrideTicks : scene.farewellTicks))
            {
                RecordCeremonyPhase(instance, "ZW_GuestDeparture", currentTick, runtime);
                runtime.phaseDurationOverrideTicks = -1;
                BeginDispersal(instance, scene, runtime, map);
            }
            else if (runtime.phase == 5)
            {
                DispatchDepartureGroups(scene, runtime, map);
                if (runtime.phaseTicks < scene.dispersalTicks) return;
                foreach (Pawn pawn in runtime.temporaryActors.Concat(new[] { runtime.successor })
                    .Where(pawn => pawn != null && pawn.Spawned && pawn.Map == map).Distinct().ToList())
                    pawn.ExitMap(false, Rot4.Invalid);
                HistoricalCeremonyInstance ceremony = instance.ceremony;
                if (ceremony != null)
                {
                    HistoricalCeremonyDef ceremonyDef = DefDatabase<HistoricalCeremonyDef>.GetNamedSilentFail(ceremony.ceremonyDefName);
                    HistoricalCeremonyRuntimeService.EnterPhase(ceremony, ceremonyDef, "ZW_Cleanup", currentTick, 0);
                    ceremony.state = HistoricalCeremonyState.Completed;
                    ceremony.cleanupCompleted = true;
                    ceremony.actualCeremonyCompletedTick = currentTick;
                    ceremony.formalCeremonyCompleted = true;
                }
                HistoricalWitnessStatus witness = instance.firstHandRecordUnlocked
                    ? HistoricalWitnessStatus.Witnessed
                    : runtime.witnessChecked ? HistoricalWitnessStatus.PartiallyWitnessed
                    : HistoricalWitnessStatus.Missed;
                manager.CompleteMilestone(instance, eventDef, now, witness);
            }
        }

        private static void RecordCeremonyPhase(HistoricalEventInstance historicalEvent, string phaseId,
            long tick, HistoricalAccessionSceneRuntime runtime)
        {
            HistoricalCeremonyInstance ceremony = historicalEvent?.ceremony;
            HistoricalCeremonyDef definition = ceremony == null ? null
                : DefDatabase<HistoricalCeremonyDef>.GetNamedSilentFail(ceremony.ceremonyDefName);
            HistoricalCeremonyRuntimeService.EnterPhase(ceremony, definition, phaseId, tick,
                (runtime?.temporaryActors?.Count ?? 0) + (runtime?.successor == null ? 0 : 1));
            if (phaseId == "ZW_FormalClosing" && ceremony != null) ceremony.formalCeremonyCompleted = true;
            if (phaseId == "ZW_Banquet" && ceremony != null) ceremony.banquetPhaseCompleted = false;
            if (phaseId == "ZW_GuestDeparture" && ceremony != null) ceremony.departureStarted = true;
        }

        private static void RegisterCeremonyParticipants(HistoricalCeremonyInstance ceremony,
            HistoricalAccessionSceneRuntime runtime, long now)
        {
            if (ceremony == null || runtime == null) return;
            var rolePawns = new Dictionary<string, List<Pawn>>
            {
                ["HCS_ZW_Principal"] = runtime.successor == null ? new List<Pawn>() : new List<Pawn> { runtime.successor },
                ["HCS_ZW_Host"] = runtime.host == null ? new List<Pawn>() : new List<Pawn> { runtime.host },
                ["HCS_ZW_Officials"] = runtime.officials ?? new List<Pawn>(),
                ["HCS_ZW_RoyalClan"] = runtime.royalClanMembers ?? new List<Pawn>(),
                ["HCS_ZW_Guests"] = runtime.crowd ?? new List<Pawn>(),
                ["HCS_ZW_Guards"] = runtime.guards ?? new List<Pawn>(),
                ["HCS_ZW_Attendants"] = runtime.attendants ?? new List<Pawn>(),
                ["HCS_ZW_Residents"] = runtime.residents ?? new List<Pawn>()
            };
            foreach (KeyValuePair<string, List<Pawn>> role in rolePawns)
            foreach (Pawn pawn in role.Value.Where(item => item != null).Distinct())
            {
                string participantId = ceremony.ceremonyInstanceId + "/" + role.Key + "/" + pawn.GetUniqueLoadID();
                if (ceremony.participants.Any(record => record?.participantId == participantId)) continue;
                ceremony.participants.Add(new HistoricalCeremonyParticipantRecord
                {
                    participantId = participantId,
                    ceremonyInstanceId = ceremony.ceremonyInstanceId,
                    roleDefName = role.Key,
                    source = role.Key == "HCS_ZW_Principal"
                        ? CeremonyParticipantSource.ExistingHistoricalCharacter
                        : role.Key == "HCS_ZW_Residents" ? CeremonyParticipantSource.ExistingVillageResident
                        : CeremonyParticipantSource.GeneratedCeremonyNpc,
                    historicalCharacterId = role.Key == "HCS_ZW_Principal" ? "historical.zheng.wu" : null,
                    villageId = role.Key == "HCS_ZW_Residents" ? "zhengyivillage" : null,
                    pawn = pawn,
                    pawnLoadId = pawn.GetUniqueLoadID(),
                    state = pawn.Spawned ? CeremonyParticipantState.Present : CeremonyParticipantState.Generated,
                    registeredTick = now,
                    generatedTick = now,
                    arrivedTick = pawn.Spawned ? now : -1,
                    isRequired = role.Key == "HCS_ZW_Principal" || role.Key == "HCS_ZW_Host",
                    isTemporaryNpc = role.Key != "HCS_ZW_Principal" && role.Key != "HCS_ZW_Residents",
                    isPersistentResident = role.Key == "HCS_ZW_Residents",
                    isHistoricalCharacter = role.Key == "HCS_ZW_Principal"
                });
            }
        }

        private static void BeginDispersal(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map)
        {
            if (runtime.phase == 5) return;
            HistoricalCeremonySpatialAssignmentService.Release(runtime);
            HistoricalCeremonyReceptionService.End(instance, runtime, map, Find.TickManager?.TicksGame ?? runtime.lastTick);
            HistoricalBanquetService.ReleaseControls(instance);
            runtime.departureGroupsDispatched = 0;
            runtime.phase = 5;
            runtime.phaseTicks = 0;
            HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 5, Find.TickManager?.TicksGame ?? runtime.lastTick);
            HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
        }

        private static void DispatchDepartureGroups(HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map)
        {
            int total = Math.Max(1, scene.dispersalTicks);
            int due = Math.Min(4, 1 + runtime.phaseTicks * 4 / total);
            while (runtime.departureGroupsDispatched < due)
            {
                List<Pawn> group = runtime.departureGroupsDispatched switch
                {
                    0 => runtime.crowd.Concat(runtime.attendants).ToList(),
                    1 => runtime.royalClanMembers.Concat(runtime.guards.Where((pawn, index) => index % 2 == 0)).ToList(),
                    2 => runtime.officials.Concat(runtime.guards.Where((pawn, index) => index % 2 == 1)).Concat(new[] { runtime.host }).ToList(),
                    _ => new[] { runtime.successor }.ToList()
                };
                MoveManyToMarker(group, map, scene.exitPositionMarkerId, scene.eventAreaMarkerId);
                runtime.departureGroupsDispatched++;
            }
        }

        private static void SpawnParticipants(HistoricalEventManager manager, HistoricalEventInstance instance,
            HistoricalAccessionSceneDef scene, Map map, HistoricalAccessionSceneRuntime runtime)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(scene.pawnKindDefName)
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Villager");
            PawnKindDef guardKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(scene.guardPawnKindDefName)
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Tribal_Warrior");
            Faction faction = Find.FactionManager?.AllFactionsListForReading
                .FirstOrDefault(item => item?.def?.defName == scene.factionDefName);
            if (kind == null || guardKind == null || faction == null)
                throw new InvalidOperationException("A configured pawn kind or the Zheng faction is unavailable.");
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            IntVec3 assembly = ResolveCell(templates, map, scene.assemblyPositionMarkerId, scene.eventAreaMarkerId);
            if (!assembly.IsValid) assembly = FindSafeCell(map, map.Center);
            if (!assembly.IsValid) throw new InvalidOperationException("No safe cell is available for the accession scene.");

            bool hasExistingIdentity = manager.TryGetHistoricalCharacter(scene.successorUniqueId, out Pawn existing);
            if (!hasExistingIdentity && manager.HasGeneratedHistoricalCharacter(scene.successorUniqueId))
                throw new InvalidOperationException("The established successor identity exists but its pawn reference is unavailable; refusing to create a duplicate.");
            if (!hasExistingIdentity)
            {
                Pawn successor = GenerateParticipant(kind, faction, map, 26f, "姬掘突");
                IntVec3 start = ResolveCell(templates, map, scene.assemblyPositionMarkerId, scene.eventAreaMarkerId);
                GenSpawn.Spawn(successor, start.IsValid ? start : assembly, map);
                runtime.successor = successor;
                instance.historicalCharacters = instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>();
                instance.historicalCharacters.Add(new HistoricalCharacterRuntime
                    { uniqueId = scene.successorUniqueId, pawn = successor });
                faction.leader = successor;
            }
            else
            {
                if (existing == null || existing.Destroyed)
                    throw new InvalidOperationException("The existing successor pawn is unavailable; refusing to create a duplicate.");
                runtime.successor = existing;
                if (!existing.Spawned) GenSpawn.Spawn(existing, assembly, map);
                faction.leader = existing;
            }

            if (runtime.host == null) runtime.host = SpawnTemporary(kind, faction, map, assembly, "郑国臣属", runtime);
            if (runtime.officials.Count < scene.officialCount) runtime.officials.AddRange(SpawnMany(kind, faction, map,
                scene.officialCount - runtime.officials.Count, assembly, "郑国臣属", runtime));
            if (runtime.royalClanMembers.Count < scene.royalClanMemberCount) runtime.royalClanMembers.AddRange(SpawnMany(kind, faction, map,
                scene.royalClanMemberCount - runtime.royalClanMembers.Count, assembly, "郑国宗族", runtime));
            if (runtime.guards.Count < scene.guardCount) runtime.guards.AddRange(SpawnMany(guardKind, faction, map,
                scene.guardCount - runtime.guards.Count, assembly, "郑国护卫", runtime));
            if (runtime.crowd.Count < scene.crowdCount) runtime.crowd.AddRange(SpawnMany(kind, faction, map,
                scene.crowdCount - runtime.crowd.Count, assembly, "郑国宾客", runtime));
            if (runtime.attendants.Count == 0) runtime.attendants = SpawnMany(kind, faction, map, scene.attendantCount, assembly, "郑武公随从", runtime);
            runtime.temporaryActors = new[] { runtime.host }.Concat(runtime.officials)
                .Concat(runtime.royalClanMembers).Concat(runtime.guards).Concat(runtime.crowd)
                .Concat(runtime.attendants).Where(pawn => pawn != null).Distinct().ToList();
            HistoricalCeremonySpatialAssignmentService.Prepare(map, scene, runtime);
            HistoricalCeremonySpatialAssignmentService.MoveGroup(new[] { runtime.host }, map, scene, runtime,
                "host", scene.hostPositionMarkerId, scene.eventAreaMarkerId);
            HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.officials, map, scene, runtime,
                "officials", scene.officialPositionsMarkerId, scene.eventAreaMarkerId);
            HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.guards, map, scene, runtime,
                "guards", scene.guardPositionsMarkerId, scene.eventAreaMarkerId, true, 2);
            HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.royalClanMembers, map, scene, runtime,
                "royal-clan", scene.crowdAreaMarkerId, scene.eventAreaMarkerId);
            HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.crowd, map, scene, runtime,
                "guests", scene.crowdAreaMarkerId, scene.eventAreaMarkerId);
            HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.attendants, map, scene, runtime,
                "attendants", scene.assemblyPositionMarkerId, scene.eventAreaMarkerId);
            if (runtime.residents.Count > 0)
                HistoricalCeremonySpatialAssignmentService.MoveGroup(runtime.residents, map, scene, runtime,
                    "residents", scene.observationAreaMarkerId, scene.crowdAreaMarkerId);
        }

        private static List<Pawn> SpawnMany(PawnKindDef kind, Faction faction, Map map, int count,
            IntVec3 cell, string name, HistoricalAccessionSceneRuntime runtime)
        {
            List<Pawn> result = new List<Pawn>();
            for (int i = 0; i < count; i++) result.Add(SpawnTemporary(kind, faction, map, cell, name, runtime));
            return result;
        }

        private static Pawn SpawnTemporary(PawnKindDef kind, Faction faction, Map map, IntVec3 cell,
            string name, HistoricalAccessionSceneRuntime runtime)
        {
            Pawn pawn = GenerateParticipant(kind, faction, map, null, name);
            IntVec3 safe = FindSafeCell(map, cell);
            if (!safe.IsValid) throw new InvalidOperationException("No free spawn cell was found near the accession stage.");
            GenSpawn.Spawn(pawn, safe, map);
            runtime.temporaryActors.Add(pawn);
            return pawn;
        }

        private static Pawn GenerateParticipant(PawnKindDef kind, Faction faction, Map map,
            float? age, string name)
        {
            PawnGenerationRequest request = new PawnGenerationRequest(kind, faction,
                PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true,
                canGeneratePawnRelations: false,
                forceNoIdeo: true,
                fixedBiologicalAge: age,
                fixedChronologicalAge: age,
                fixedGender: Gender.Male);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            if (pawn == null) throw new InvalidOperationException("PawnGenerator returned no accession participant.");
            if (!string.IsNullOrWhiteSpace(name)) pawn.Name = new NameSingle(name, false);
            return pawn;
        }

        private static void MoveManyToMarker(IEnumerable<Pawn> pawns, Map map, string preferred, string fallback)
        {
            List<IntVec3> cells = ResolveCells(Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>(), map,
                preferred, fallback).Where(cell => cell.InBounds(map) && cell.Standable(map)).ToList();
            int index = 0;
            foreach (Pawn pawn in pawns ?? Enumerable.Empty<Pawn>())
                if (pawn != null && pawn.Spawned && cells.Count > 0)
                    Move(pawn, map, cells[index++ % cells.Count]);
        }

        private static void MoveToMarker(Pawn pawn, Map map, string preferred, string fallback)
        {
            if (pawn == null || !pawn.Spawned) return;
            IntVec3 destination = ResolveCell(Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>(), map,
                preferred, fallback);
            if (destination.IsValid) Move(pawn, map, destination);
        }

        private static void Move(Pawn pawn, Map map, IntVec3 cell)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map != map || !cell.InBounds(map) || !cell.Standable(map)) return;
            pawn.jobs?.StopAll(false, true);
            pawn.pather?.StopDead();
            pawn.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), JobTag.Misc);
        }

        private static void Face(Pawn actor, Pawn target)
        {
            if (actor == null || target == null || !actor.Spawned || !target.Spawned) return;
            actor.jobs?.StopAll(false, true);
            actor.pather?.StopDead();
            actor.Rotation = Rot4.FromAngleFlat((target.DrawPos - actor.DrawPos).AngleFlat());
        }

        private static void RecordWitnesses(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            Map map, HistoricalAccessionSceneRuntime runtime)
        {
            if (runtime.witnessChecked) return;
            runtime.witnessChecked = true;
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> area = ResolveCells(templates, map, scene.observationAreaMarkerId, scene.eventAreaMarkerId);
            IntVec3 center = ResolveCell(templates, map, scene.mainPositionMarkerId, scene.eventAreaMarkerId);
            int witnessRadiusSquared = Math.Max(0, scene.witnessRadius) * Math.Max(0, scene.witnessRadius);
            foreach (Pawn pawn in map.mapPawns.FreeColonists.Where(IsLivingPlayerColonist))
            {
                bool inArea = area.Count > 0 && area.Contains(pawn.Position);
                bool nearby = center.IsValid && pawn.Position.DistanceToSquared(center) <= witnessRadiusSquared;
                if (inArea || nearby) runtime.witnesses.Add(pawn);
            }
            if (runtime.witnesses.Count > 0)
            {
                instance.historicalWitnesses = runtime.witnesses.Distinct().ToList();
                instance.firstHandRecordUnlocked = true;
                instance.witnessStatus = HistoricalWitnessStatus.Witnessed;
            }
            else instance.witnessStatus = HistoricalWitnessStatus.PartiallyWitnessed;
        }

        public static void GetWitnessReadiness(Map map, HistoricalAccessionSceneDef scene,
            out int eligibleCount, out bool locationDataAvailable)
        {
            eligibleCount = 0;
            locationDataAvailable = false;
            if (map == null || map.Disposed || scene == null) return;
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> area = ResolveCells(templates, map, scene.observationAreaMarkerId, scene.eventAreaMarkerId);
            IntVec3 center = ResolveCell(templates, map, scene.mainPositionMarkerId, scene.eventAreaMarkerId);
            locationDataAvailable = area.Count > 0 || center.IsValid;
            if (!locationDataAvailable) return;
            int radiusSquared = Math.Max(0, scene.witnessRadius) * Math.Max(0, scene.witnessRadius);
            foreach (Pawn pawn in map.mapPawns.FreeColonists.Where(IsLivingPlayerColonist))
            {
                bool inArea = area.Count > 0 && area.Contains(pawn.Position);
                bool nearby = center.IsValid && pawn.Position.DistanceToSquared(center) <= radiusSquared;
                if (inArea || nearby) eligibleCount++;
            }
        }

        private static IntVec3 ResolveCell(EasternZhouLocalTerrainLayoutWorldComponent templates,
            Map map, string markerId, string fallbackMarkerId)
        {
            List<IntVec3> cells = ResolveCells(templates, map, markerId, fallbackMarkerId);
            return cells.Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null)
                .OrderBy(cell => cell.GetFirstThing<Pawn>(map) == null ? 0 : 1)
                .ThenBy(cell => cell.DistanceToSquared(map.Center)).FirstOrDefault();
        }

        private static List<IntVec3> ResolveCells(EasternZhouLocalTerrainLayoutWorldComponent templates,
            Map map, string markerId, string fallbackMarkerId)
        {
            if (templates != null && map != null && !string.IsNullOrWhiteSpace(markerId))
            {
                EasternZhouBattleMarker marker = templates.GetMarkerById(map, markerId);
                if (marker?.Shape == "Point" && templates.TryGetPointCell(map, markerId, out IntVec3 point))
                    return new List<IntVec3> { point };
                if (marker?.Shape == "Zone")
                {
                    List<IntVec3> cells = templates.GetZoneCells(map, markerId);
                    if (cells.Count > 0) return cells;
                }
            }
            if (templates != null && map != null && !string.IsNullOrWhiteSpace(fallbackMarkerId))
            {
                List<IntVec3> fallback = templates.GetZoneCells(map, fallbackMarkerId);
                if (fallback.Count > 0) return fallback;
            }
            return map?.AllCells.Where(cell => cell.InBounds(map) && cell.Standable(map)
                && cell.GetEdifice(map) == null).ToList() ?? new List<IntVec3>();
        }

        private static IntVec3 FindSafeCell(Map map, IntVec3 center) => map?.AllCells
            .Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                && cell.GetFirstThing<Pawn>(map) == null && cell.DistanceToSquared(center) <= 100)
            .OrderBy(cell => cell.DistanceToSquared(center)).FirstOrDefault() ?? IntVec3.Invalid;

        private static bool IsLivingPlayerColonist(Pawn pawn) => pawn != null && !pawn.Dead
            && !pawn.Destroyed && pawn.Faction == Faction.OfPlayer && pawn.IsColonist && pawn.Spawned;

        private static void SendNotice(string text, bool critical = false) =>
            Messages.Message(text, critical ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NeutralEvent, false);
    }
}
