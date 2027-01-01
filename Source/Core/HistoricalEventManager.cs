using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalEventInstance : IExposable
    {
        public string eventId;
        public long scheduledTick;
        // Set only for an intentional save-specific schedule override. Normally the
        // date is owned by the event Def and migrated from XML when the save loads.
        public bool useSavedSchedule;
        public long actualStartTick = -1;
        public long actualEndTick = -1;
        public HistoricalEventState state = HistoricalEventState.Scheduled;
        public HistoricalWitnessStatus witnessStatus = HistoricalWitnessStatus.Pending;
        public HistoricalExecutionMode executionMode = HistoricalExecutionMode.None;
        public List<int> sentReminderDays = new List<int>();
        public bool witnessEligibilityEvaluated;
        public bool playerQualifiedAtStart;
        public bool historicalGoalAchieved;
        public bool resultApplied;
        public bool resultNotificationSent;
        public bool firstHandRecordUnlocked;
        public HistoricalEventFinalReport finalReport;
        public HistoricalAccessionDialogueState dialogueState = new HistoricalAccessionDialogueState();
        public List<HistoricalReportUpdateEntry> reportUpdates = new List<HistoricalReportUpdateEntry>();
        public List<HistoricalTimelineEntry> timelineEntries = new List<HistoricalTimelineEntry>();
        public List<Pawn> historicalWitnesses = new List<Pawn>();
        public HistoricalAccessionSceneRuntime accessionScene = new HistoricalAccessionSceneRuntime();
        public HistoricalCeremonyInstance ceremony;
        public List<string> appliedWorldStateChangeIds = new List<string>();
        public List<string> loggedWorldStateChangeErrorIds = new List<string>();
        public bool survivorsOrderedToExit;
        public bool playerUnitsTransferred;
        public bool observationRestrictionActive;
        public bool observationGateClosed;
        public bool combatantsGenerated;
        public bool battlePhasesEligible;
        public HistoricalBattlePhaseRuntime battlePhase = new HistoricalBattlePhaseRuntime();
        public long lastBattleControllerTick = -1;
        public int targetTileId = -1;
        public List<Faction> historicalArmyFactions = new List<Faction>();
        public List<Pawn> historicalArmyPawns = new List<Pawn>();
        public List<HistoricalBattleParticipantRecord> historicalBattleParticipants = new List<HistoricalBattleParticipantRecord>();
        public HistoricalReliefInstance humanitarianRelief;
        public HistoricalBurialTask historicalBurial;
        public List<HistoricalCeremonialBurialTask> ceremonialBurials = new List<HistoricalCeremonialBurialTask>();
        public HistoricalCeremonyPreparationRuntime preparationAchievements = new HistoricalCeremonyPreparationRuntime();
        public List<string> historicalExecutionTargetsStarted = new List<string>();
        public List<Pawn> initialNeedProtectionAppliedPawns = new List<Pawn>();
        public List<HistoricalArmyRuntime> armies = new List<HistoricalArmyRuntime>();
        public List<HistoricalCharacterRuntime> historicalCharacters = new List<HistoricalCharacterRuntime>();
        public List<HistoricalCharacterOutcome> historicalCharacterOutcomes = new List<HistoricalCharacterOutcome>();
        public HistoricalBattleReport battleReport = new HistoricalBattleReport();

        public HistoricalEventDef Definition => DefDatabase<HistoricalEventDef>.GetNamedSilentFail(eventId);
        public bool IsTerminal => state == HistoricalEventState.Completed;

        public void ExposeData()
        {
            Scribe_Values.Look(ref eventId, "eventId");
            Scribe_Values.Look(ref scheduledTick, "scheduledTick");
            Scribe_Values.Look(ref useSavedSchedule, "useSavedSchedule", false);
            Scribe_Values.Look(ref actualStartTick, "actualStartTick", -1L);
            Scribe_Values.Look(ref actualEndTick, "actualEndTick", -1L);
            Scribe_Values.Look(ref state, "state", HistoricalEventState.Scheduled);
            Scribe_Values.Look(ref witnessStatus, "witnessStatus", HistoricalWitnessStatus.Pending);
            Scribe_Values.Look(ref executionMode, "executionMode", HistoricalExecutionMode.None);
            Scribe_Collections.Look(ref sentReminderDays, "sentReminderDays", LookMode.Value);
            Scribe_Values.Look(ref witnessEligibilityEvaluated, "witnessEligibilityEvaluated", false);
            Scribe_Values.Look(ref playerQualifiedAtStart, "playerQualifiedAtStart", false);
            Scribe_Values.Look(ref historicalGoalAchieved, "historicalGoalAchieved", false);
            Scribe_Values.Look(ref resultApplied, "resultApplied", false);
            Scribe_Values.Look(ref resultNotificationSent, "resultNotificationSent", false);
            Scribe_Values.Look(ref firstHandRecordUnlocked, "firstHandRecordUnlocked", false);
            Scribe_Deep.Look(ref finalReport, "finalReport");
            Scribe_Deep.Look(ref dialogueState, "historicalDialogueState");
            Scribe_Collections.Look(ref reportUpdates, "historicalReportUpdates", LookMode.Deep);
            Scribe_Collections.Look(ref timelineEntries, "historicalTimelineEntries", LookMode.Deep);
            Scribe_Collections.Look(ref historicalWitnesses, "historicalWitnesses", LookMode.Reference);
            Scribe_Deep.Look(ref accessionScene, "accessionScene");
            Scribe_Deep.Look(ref ceremony, "historicalCeremony");
            Scribe_Collections.Look(ref appliedWorldStateChangeIds, "appliedWorldStateChangeIds", LookMode.Value);
            Scribe_Collections.Look(ref loggedWorldStateChangeErrorIds, "loggedWorldStateChangeErrorIds", LookMode.Value);
            Scribe_Values.Look(ref survivorsOrderedToExit, "survivorsOrderedToExit", false);
            Scribe_Values.Look(ref playerUnitsTransferred, "playerUnitsTransferred", false);
            Scribe_Values.Look(ref observationRestrictionActive, "observationRestrictionActive", false);
            Scribe_Values.Look(ref observationGateClosed, "observationGateClosed", false);
            Scribe_Values.Look(ref combatantsGenerated, "combatantsGenerated", false);
            Scribe_Values.Look(ref battlePhasesEligible, "battlePhasesEligible", false);
            Scribe_Deep.Look(ref battlePhase, "battlePhase");
            Scribe_Values.Look(ref lastBattleControllerTick, "lastBattleControllerTick", -1L);
            Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_Collections.Look(ref historicalArmyFactions, "historicalArmyFactions", LookMode.Reference);
            Scribe_Collections.Look(ref historicalArmyPawns, "historicalArmyPawns", LookMode.Reference);
            Scribe_Collections.Look(ref historicalBattleParticipants, "historicalBattleParticipants", LookMode.Deep);
            Scribe_Deep.Look(ref humanitarianRelief, "humanitarianRelief");
            Scribe_Deep.Look(ref historicalBurial, "historicalBurial");
            Scribe_Collections.Look(ref ceremonialBurials, "historicalCeremonialBurials", LookMode.Deep);
            Scribe_Deep.Look(ref preparationAchievements, "preparationAchievements");
            Scribe_Collections.Look(ref historicalExecutionTargetsStarted, "historicalExecutionTargetsStarted", LookMode.Value);
            Scribe_Collections.Look(ref initialNeedProtectionAppliedPawns, "initialNeedProtectionAppliedPawns", LookMode.Reference);
            Scribe_Collections.Look(ref armies, "historicalArmies", LookMode.Deep);
            Scribe_Collections.Look(ref historicalCharacters, "historicalCharacters", LookMode.Deep);
            Scribe_Collections.Look(ref historicalCharacterOutcomes, "historicalCharacterOutcomes", LookMode.Deep);
            Scribe_Deep.Look(ref battleReport, "battleReport");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                sentReminderDays = sentReminderDays ?? new List<int>();
                historicalArmyFactions = historicalArmyFactions ?? new List<Faction>();
                historicalArmyPawns = historicalArmyPawns ?? new List<Pawn>();
                historicalBattleParticipants = historicalBattleParticipants ?? new List<HistoricalBattleParticipantRecord>();
                historicalWitnesses = historicalWitnesses ?? new List<Pawn>();
                historicalWitnesses.RemoveAll(pawn => pawn == null);
                accessionScene = accessionScene ?? new HistoricalAccessionSceneRuntime();
                ceremony = ceremony ?? new HistoricalCeremonyInstance();
                dialogueState = dialogueState ?? new HistoricalAccessionDialogueState();
                reportUpdates = (reportUpdates ?? new List<HistoricalReportUpdateEntry>()).Where(item => item != null)
                    .OrderBy(item => item.recordedTick).ToList();
                timelineEntries = (timelineEntries ?? new List<HistoricalTimelineEntry>()).Where(item => item != null)
                    .OrderBy(item => item.sequence).ToList();
                appliedWorldStateChangeIds = appliedWorldStateChangeIds ?? new List<string>();
                loggedWorldStateChangeErrorIds = loggedWorldStateChangeErrorIds ?? new List<string>();
                historicalBattleParticipants.RemoveAll(record => record == null || record.pawn == null);
                ceremonialBurials = ceremonialBurials ?? new List<HistoricalCeremonialBurialTask>();
                preparationAchievements = preparationAchievements ?? new HistoricalCeremonyPreparationRuntime();
                ceremonialBurials.RemoveAll(task => task == null || task.taskId.NullOrEmpty());
                historicalExecutionTargetsStarted = historicalExecutionTargetsStarted ?? new List<string>();
                initialNeedProtectionAppliedPawns = initialNeedProtectionAppliedPawns ?? new List<Pawn>();
                historicalArmyFactions.RemoveAll(faction => faction == null);
                historicalArmyPawns.RemoveAll(pawn => pawn == null);
                historicalExecutionTargetsStarted.RemoveAll(string.IsNullOrWhiteSpace);
                initialNeedProtectionAppliedPawns.RemoveAll(pawn => pawn == null);
                armies = armies ?? new List<HistoricalArmyRuntime>();
                armies.RemoveAll(army => army == null || string.IsNullOrWhiteSpace(army.armyId));
                historicalCharacters = historicalCharacters ?? new List<HistoricalCharacterRuntime>();
                historicalCharacters.RemoveAll(character => character == null
                    || string.IsNullOrWhiteSpace(character.uniqueId));
                historicalCharacterOutcomes = historicalCharacterOutcomes ?? new List<HistoricalCharacterOutcome>();
                historicalCharacterOutcomes.RemoveAll(outcome => outcome == null
                    || string.IsNullOrWhiteSpace(outcome.uniqueId));
                battleReport = battleReport ?? new HistoricalBattleReport();
                battlePhase = battlePhase ?? new HistoricalBattlePhaseRuntime();
            }
        }
    }

    public sealed class HistoricalArmyRuntime : IExposable
    {
        public string armyId;
        public string exitZoneMarkerId;
        public Faction faction;
        public int reinforcementsSpawned;
        public long lastReinforcementTick = -1;
        public long lastReinforcementAttemptTick = -1;
        public bool reinforcementMarkerWarningLogged;
        public List<Pawn> members = new List<Pawn>();
        public List<Pawn> reserveMembers = new List<Pawn>();
        public List<Pawn> secondaryReserveMembers = new List<Pawn>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref armyId, "armyId");
            Scribe_Values.Look(ref exitZoneMarkerId, "exitZoneMarkerId");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref reinforcementsSpawned, "reinforcementsSpawned", 0);
            Scribe_Values.Look(ref lastReinforcementTick, "lastReinforcementTick", -1L);
            Scribe_Values.Look(ref lastReinforcementAttemptTick, "lastReinforcementAttemptTick", -1L);
            Scribe_Values.Look(ref reinforcementMarkerWarningLogged, "reinforcementMarkerWarningLogged", false);
            Scribe_Collections.Look(ref members, "members", LookMode.Reference);
            Scribe_Collections.Look(ref reserveMembers, "reserveMembers", LookMode.Reference);
            Scribe_Collections.Look(ref secondaryReserveMembers, "secondaryReserveMembers", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                members = members ?? new List<Pawn>();
                reserveMembers = reserveMembers ?? new List<Pawn>();
                secondaryReserveMembers = secondaryReserveMembers ?? new List<Pawn>();
                members.RemoveAll(pawn => pawn == null);
                reserveMembers.RemoveAll(pawn => pawn == null);
                secondaryReserveMembers.RemoveAll(pawn => pawn == null);
            }
        }
    }

    public enum HistoricalBattlePhase
    {
        NotStarted,
        MainBattle,
        RoyalArmyWeakening,
        BodyguardsEngaged,
        CommanderExposed,
        BattleFinished,
        Aborted
    }

    public sealed class HistoricalBattlePhaseRuntime : IExposable
    {
        public HistoricalBattlePhase phase = HistoricalBattlePhase.NotStarted;
        public long combatStartTick = -1;
        public long lastCheckTick = -1;
        public int initialMainCount;
        public int initialRoyalCount;
        public bool weakeningNarrationPlayed;
        public bool bodyguardsNarrationPlayed;
        public bool commanderNarrationPlayed;
        public bool deathNarrationPlayed;
        public bool zhengReserveReleased;

        public void ExposeData()
        {
            Scribe_Values.Look(ref phase, "phase", HistoricalBattlePhase.NotStarted);
            Scribe_Values.Look(ref combatStartTick, "combatStartTick", -1L);
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick", -1L);
            Scribe_Values.Look(ref initialMainCount, "initialMainCount", 0);
            Scribe_Values.Look(ref initialRoyalCount, "initialRoyalCount", 0);
            Scribe_Values.Look(ref weakeningNarrationPlayed, "weakeningNarrationPlayed", false);
            Scribe_Values.Look(ref bodyguardsNarrationPlayed, "bodyguardsNarrationPlayed", false);
            Scribe_Values.Look(ref commanderNarrationPlayed, "commanderNarrationPlayed", false);
            Scribe_Values.Look(ref deathNarrationPlayed, "deathNarrationPlayed", false);
            Scribe_Values.Look(ref zhengReserveReleased, "zhengReserveReleased", false);
        }
    }

    public sealed class HistoricalCharacterRuntime : IExposable
    {
        public string uniqueId;
        public Pawn pawn;

        public void ExposeData()
        {
            Scribe_Values.Look(ref uniqueId, "uniqueId");
            Scribe_References.Look(ref pawn, "pawn");
        }
    }

    public sealed class HistoricalCharacterOutcome : IExposable
    {
        public string uniqueId;
        public bool dead;
        public bool pawnActuallyDied;
        public long resolvedTick = -1;
        public string deathCause;

        public void ExposeData()
        {
            Scribe_Values.Look(ref uniqueId, "uniqueId");
            Scribe_Values.Look(ref dead, "dead", false);
            Scribe_Values.Look(ref pawnActuallyDied, "pawnActuallyDied", false);
            Scribe_Values.Look(ref resolvedTick, "resolvedTick", -1L);
            Scribe_Values.Look(ref deathCause, "deathCause");
        }
    }

    public sealed class HistoricalBattleReport : IExposable
    {
        public bool hasLiveBattleData;
        public string historicalTargetDeathCause;
        public List<HistoricalArmyBattleReport> armies = new List<HistoricalArmyBattleReport>();
        public List<string> thirdPartyFactions = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref hasLiveBattleData, "hasLiveBattleData", false);
            Scribe_Values.Look(ref historicalTargetDeathCause, "historicalTargetDeathCause");
            Scribe_Collections.Look(ref armies, "armies", LookMode.Deep);
            Scribe_Collections.Look(ref thirdPartyFactions, "thirdPartyFactions", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                armies = armies ?? new List<HistoricalArmyBattleReport>();
                armies.RemoveAll(report => report == null || string.IsNullOrWhiteSpace(report.armyId));
                thirdPartyFactions = thirdPartyFactions ?? new List<string>();
            }
        }
    }

    public sealed class HistoricalArmyBattleReport : IExposable
    {
        public string armyId;
        public int casualties;
        public int reinforcements;

        public void ExposeData()
        {
            Scribe_Values.Look(ref armyId, "armyId");
            Scribe_Values.Look(ref casualties, "casualties", 0);
            Scribe_Values.Look(ref reinforcements, "reinforcements", 0);
        }
    }

    public sealed class HistoricalPopulationRecord : IExposable
    {
        public Pawn pawn;
        public Faction originalFaction;
        public long prisonerSinceTick = -1;
        public long lastDepartureOrderTick = -1;
        public string exitZoneMarkerId;
        public bool departurePending;
        public bool leavingBattleMap;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref originalFaction, "originalFaction");
            Scribe_Values.Look(ref prisonerSinceTick, "prisonerSinceTick", -1L);
            Scribe_Values.Look(ref lastDepartureOrderTick, "lastDepartureOrderTick", -1L);
            Scribe_Values.Look(ref exitZoneMarkerId, "exitZoneMarkerId");
            Scribe_Values.Look(ref departurePending, "departurePending", false);
            Scribe_Values.Look(ref leavingBattleMap, "leavingBattleMap", false);
        }
    }

    /// <summary>World-independent scheduler and persisted state for configured historical events.</summary>
    public sealed class HistoricalEventManager : GameComponent
    {
        private List<HistoricalEventInstance> instances = new List<HistoricalEventInstance>();
        private List<HistoricalPopulationRecord> historicalPopulation = new List<HistoricalPopulationRecord>();
        private readonly List<HistoricalEventInstance> eventScratch = new List<HistoricalEventInstance>();
        private bool restoreObservationStatePending;

        /// <summary>Raised when a qualified player should enter the live event simulation.</summary>
        public event Action<HistoricalEventInstance, HistoricalEventDef> LiveSimulationRequested;

        /// <summary>Raised once when an event's configured historical result is applied abstractly.</summary>
        public event Action<HistoricalEventInstance, HistoricalEventDef> AbstractOutcomeResolved;

        /// <summary>Raised after all configured historical armies and characters have spawned successfully.</summary>
        public event Action<HistoricalEventInstance, HistoricalEventDef> CombatantsGenerated;

        public HistoricalEventManager(Game game) { }

        public static HistoricalEventManager Current => Verse.Current.Game?.GetComponent<HistoricalEventManager>();
        internal List<HistoricalPopulationRecord> HistoricalPopulationRecords =>
            historicalPopulation ?? (historicalPopulation = new List<HistoricalPopulationRecord>());

        public override void StartedNewGame()
        {
            EnsureEventInstances();
            HistoricalEnvironmentalProtectionUtility.RebuildCache(this);
            HistoricalReliefUtility.RebuildCaches(this);
        }

        public override void LoadedGame()
        {
            EnsureEventInstances();
            RestoreCompletedMilestoneReports();
            HistoricalEnvironmentalProtectionUtility.RebuildCache(this);
            HistoricalReliefUtility.RebuildCaches(this);
            restoreObservationStatePending = true;
        }

        public override void FinalizeInit()
        {
            EnsureEventInstances();
            RestoreCompletedMilestoneReports();
            restoreObservationStatePending = true;
        }

        private void RestoreCompletedMilestoneReports()
        {
            foreach (HistoricalEventInstance instance in instances.Where(item => item != null
                && item.state == HistoricalEventState.Completed && item.finalReport == null).ToList())
            {
                HistoricalEventDef definition = instance.Definition;
                if (definition == null || string.IsNullOrWhiteSpace(definition.milestoneSceneDefName)) continue;
                HistoricalEventFinalReport report = HistoricalEventFinalizationService.Finalize(instance, definition,
                    instance.actualEndTick >= 0 ? instance.actualEndTick : Find.TickManager?.TicksAbs ?? 0,
                    instance.witnessStatus, captureVillageSnapshot: false);
                if (report == null) continue;
                report.finalizationReason = "旧存档兼容迁移：仅使用存档中已有的历史结果和评价快照。";
                report.notificationSent = instance.resultNotificationSent;
                Log.Message("[RimHistory] Restored final report for completed milestone " + definition.defName
                    + " from persisted data; no map evaluation was performed.");
            }

            foreach (HistoricalEventInstance instance in instances.Where(item => item?.finalReport != null
                && !item.finalReport.notificationSent && !item.resultNotificationSent).ToList())
            {
                SendLetter(instance.Definition?.label + "：庆典结束",
                    HistoricalEventFinalizationService.BuildNotificationText(instance.finalReport), "NeutralEvent");
                instance.finalReport.notificationSent = true;
                instance.resultNotificationSent = true;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref instances, "historicalEventInstances", LookMode.Deep);
            Scribe_Collections.Look(ref historicalPopulation, "historicalPopulation", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                instances = instances ?? new List<HistoricalEventInstance>();
                instances.RemoveAll(item => item == null || string.IsNullOrWhiteSpace(item.eventId));
                historicalPopulation = historicalPopulation ?? new List<HistoricalPopulationRecord>();
                historicalPopulation.RemoveAll(record => record == null || record.pawn == null);
                HistoricalPawnPresentationUtility.MigrateLegacyParticipantNames(instances);
            }
        }

        public override void GameComponentTick()
        {
            if (Find.Scenario == null || Find.World == null || Find.TickManager == null) return;
            EnsureEventInstances();
            if (restoreObservationStatePending)
            {
                restoreObservationStatePending = false;
                EasternZhouHistoricalRulerPatch.RefreshCurrentHistoricalRulers();
                foreach (HistoricalEventInstance active in instances.Where(item =>
                    item.state == HistoricalEventState.Active
                    && item.executionMode == HistoricalExecutionMode.LiveSimulation
                    && item.observationRestrictionActive).ToList())
                    HistoricalObservationController.Restore(active, active.Definition);
            }
            long now = Find.TickManager.TicksAbs;
            HistoricalFactionDiplomacy.Tick();
            HistoricalPopulationController.Tick(this, now);
            HistoricalReliefUtility.Tick(this, now);
            HistoricalBurialUtility.Tick(this, now);
            HistoricalCeremonySeatingService.TickPreview(this);
            HistoricalBanquetService.TickPreview(this);
            HistoricalAccessionDialogueService.EnsureFoodListener();
            eventScratch.Clear();
            eventScratch.AddRange(instances.OrderBy(item => item.scheduledTick)
                .ThenBy(item => item.Definition?.eventOrder ?? 0)
                .ThenBy(item => item.eventId, StringComparer.Ordinal));
            foreach (HistoricalEventInstance completedAccession in eventScratch.Where(item => item != null && item.eventId == HistoricalAccessionDialogueService.EventId
                && item.state == HistoricalEventState.Completed && item.dialogueState?.pending?.Count > 0))
            {
                Map settlementMap = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.Disposed
                    && candidate.Tile.Valid && (int)candidate.Tile == completedAccession.targetTileId);
                if (settlementMap != null) HistoricalAccessionDialogueService.TickCompletedFeedback(completedAccession, settlementMap);
            }
            foreach (HistoricalEventInstance instance in eventScratch)
            {
                HistoricalEventDef def = instance.Definition;
                if (def == null || def.scenarioName != Find.Scenario.name || instance.IsTerminal) continue;

                if (instance.state == HistoricalEventState.Scheduled)
                {
                    if (!string.IsNullOrWhiteSpace(def.milestoneSceneDefName))
                        HistoricalAccessionSceneController.TickPreparation(instance, def, now);
                    SendDueReminders(instance, def, now);
                    if (now >= instance.scheduledTick) StartEvent(instance, def, now);
                }
                else if (instance.state == HistoricalEventState.Active)
                {
                    if (def.IsNarrativePresentation)
                    {
                        TryCompleteNarrativeEvent(instance, def, now);
                        continue;
                    }
                    if (!string.IsNullOrWhiteSpace(def.milestoneSceneDefName))
                    {
                        HistoricalAccessionSceneController.Tick(this, instance, def, now);
                        continue;
                    }
                    if (instance.executionMode == HistoricalExecutionMode.LiveSimulation
                        && instance.combatantsGenerated
                        && HistoricalBattleController.HistoricalGoalAchieved(instance, def))
                    {
                        MarkHistoricalGoalAchieved(instance.eventId);
                        continue;
                    }
                    if (instance.historicalGoalAchieved)
                        CompleteLiveEvent(instance, def, now, true);
                    else if (!HasLivingPlayerColonistOnTile(instance.targetTileId))
                        BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.PartiallyWitnessed);
                    else if (instance.executionMode == HistoricalExecutionMode.LiveSimulation
                        && !instance.combatantsGenerated)
                        EnsureCombatants(instance, def, now);
                    if (instance.state == HistoricalEventState.Active
                        && instance.executionMode == HistoricalExecutionMode.LiveSimulation
                        && instance.combatantsGenerated)
                    {
                        if (HistoricalCinematicManager.Current?.IsRunning(instance.eventId) != true)
                        {
                            HistoricalBattlePhaseController.Tick(instance, def, now);
                            HistoricalBattleController.Tick(instance, def, now);
                        }
                    }
                }
                else if (instance.state == HistoricalEventState.Resolving)
                {
                    FinishAbstractResolution(instance, def, now);
                }
            }
        }

        public IEnumerable<HistoricalEventInstance> EventsForCurrentScenario
        {
            get
            {
                EnsureEventInstances();
                string scenarioName = Find.Scenario?.name;
                return instances.Where(item => item.Definition != null
                        && item.Definition.scenarioName == scenarioName)
                    .OrderBy(item => item.scheduledTick).ToList();
            }
        }

        internal IEnumerable<HistoricalEventInstance> AllInstances => instances?.AsEnumerable()
            ?? Enumerable.Empty<HistoricalEventInstance>();

        public IEnumerable<HistoricalEventInstance> GetUpcomingEvents(int count = 5) =>
            EventsForCurrentScenario.Where(item => item.state == HistoricalEventState.Scheduled)
                .Take(Math.Max(0, count)).ToList();

        public IEnumerable<HistoricalEventInstance> GetRecentEvents(int count = 10) =>
            EventsForCurrentScenario.Where(item => item.state == HistoricalEventState.Completed)
                .OrderByDescending(item => item.actualEndTick).Take(Math.Max(0, count)).ToList();

        public HistoricalEventInstance GetEvent(string eventId) =>
            instances.FirstOrDefault(item => item.eventId == eventId);

        internal bool DebugStartMilestoneOnCurrentMap(string eventId)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            HistoricalEventDef def = instance?.Definition;
            if (instance == null || def == null || def.eventType != "HistoricalMilestone"
                || instance.state != HistoricalEventState.Scheduled || Find.CurrentMap?.Tile.Valid != true
                || (int)Find.CurrentMap.Tile != instance.targetTileId) return false;
            long now = Find.TickManager?.TicksAbs ?? instance.scheduledTick;
            instance.scheduledTick = now;
            StartEvent(instance, def, now);
            return instance.state == HistoricalEventState.Active || instance.state == HistoricalEventState.Completed;
        }

        public HistoricalEventInstance GetLiveEventForTile(int tileId) =>
            instances.FirstOrDefault(item => item != null && item.targetTileId == tileId
                && item.state == HistoricalEventState.Active
                && item.executionMode == HistoricalExecutionMode.LiveSimulation
                && item.observationRestrictionActive);

        /// <summary>Registers a dedicated historical army faction for scoped combat rules and target selection.</summary>
        public bool RegisterHistoricalArmyFaction(string eventId, Faction faction)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || faction == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalArmyFactions = instance.historicalArmyFactions ?? new List<Faction>();
            if (!instance.historicalArmyFactions.Contains(faction)) instance.historicalArmyFactions.Add(faction);
            return true;
        }

        /// <summary>Registers an individual historical combatant when it does not use a dedicated faction.</summary>
        public bool RegisterHistoricalArmyPawn(string eventId, Pawn pawn)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || pawn == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalArmyPawns = instance.historicalArmyPawns ?? new List<Pawn>();
            if (!instance.historicalArmyPawns.Contains(pawn)) instance.historicalArmyPawns.Add(pawn);
            HistoricalReliefUtility.RegisterParticipant(instance, pawn);
            HistoricalEnvironmentalProtectionUtility.RegisterPawn(instance, pawn);
            return true;
        }

        public bool IsHistoricalMilitaryPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null || pawn.Map.IsPocketMap || !pawn.Map.Tile.Valid) return false;
            HistoricalEventInstance instance = GetLiveEventForTile((int)pawn.Map.Tile);
            return instance != null && (instance.historicalArmyPawns?.Contains(pawn) == true
                || (pawn.Faction != null && instance.historicalArmyFactions?.Contains(pawn.Faction) == true));
        }

        public bool CanHistoricalArmyTarget(Thing target, Faction attackingFaction) =>
            HistoricalBattleCombatRules.CanTargetPlayerBuilding(target, attackingFaction);

        public IEnumerable<Pawn> GetArmyMembers(string eventId, string armyId) =>
            GetEvent(eventId)?.armies?.FirstOrDefault(army => army.armyId == armyId)?.members
                ?.Where(pawn => pawn != null).ToList() ?? new List<Pawn>();

        public IEnumerable<HistoricalArmyRuntime> GetArmies(string eventId) =>
            GetEvent(eventId)?.armies?.Where(army => army != null).ToList()
                ?? new List<HistoricalArmyRuntime>();

        public IEnumerable<Pawn> GetLivingArmyMembers(string eventId, string armyId) =>
            GetArmyMembers(eventId, armyId).Where(pawn => !pawn.Dead && !pawn.Destroyed).ToList();

        public IEnumerable<Pawn> GetActiveArmyCombatants(string eventId, string armyId) =>
            GetArmyMembers(eventId, armyId).Where(pawn => !pawn.Dead && !pawn.Destroyed
                && !pawn.Downed && pawn.Spawned
                && pawn.Map != null && pawn.Map.Tile.Valid
                && (int)pawn.Map.Tile == GetEvent(eventId)?.targetTileId).ToList();

        public bool TryGetHistoricalCharacter(string uniqueId, out Pawn pawn)
        {
            HistoricalCharacterRuntime record = instances.SelectMany(instance =>
                    instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>())
                .FirstOrDefault(character => character != null && character.uniqueId == uniqueId);
            pawn = record?.pawn;
            return pawn != null;
        }

        public bool IsHistoricalCharacterDead(string uniqueId) => instances.Any(instance =>
            instance?.historicalCharacterOutcomes?.Any(outcome => outcome?.uniqueId == uniqueId
                && outcome.dead) == true);

        public bool TryGetHistoricalCharacterOutcome(string uniqueId,
            out HistoricalCharacterOutcome outcome)
        {
            outcome = instances.SelectMany(instance => instance?.historicalCharacterOutcomes
                    ?? new List<HistoricalCharacterOutcome>())
                .FirstOrDefault(item => item != null && item.uniqueId == uniqueId);
            return outcome != null;
        }

        public bool HasGeneratedHistoricalCharacter(string uniqueId) => instances.Any(instance =>
            instance?.historicalCharacters?.Any(character => character?.uniqueId == uniqueId) == true);

        public void RegisterHistoricalPopulationPawn(Pawn pawn)
        {
            if (pawn == null) return;
            historicalPopulation = historicalPopulation ?? new List<HistoricalPopulationRecord>();
            if (historicalPopulation.Any(record => record?.pawn == pawn)) return;
            historicalPopulation.Add(new HistoricalPopulationRecord
            {
                pawn = pawn,
                originalFaction = pawn.Faction
            });
        }

        public bool IsHistoricalPopulationPawn(Pawn pawn)
        {
            if (pawn == null) return false;
            if (historicalPopulation?.Any(record => record?.pawn == pawn) == true) return true;
            if (HistoricalPopulationController.IsHistoricalFactionDef(pawn.Faction?.def)
                || instances.Any(instance => instance?.historicalCharacters?.Any(character =>
                    character?.pawn == pawn) == true))
            {
                RegisterHistoricalPopulationPawn(pawn);
                return true;
            }
            return false;
        }

        public HistoricalPopulationRecord PopulationRecordFor(Pawn pawn)
        {
            if (!IsHistoricalPopulationPawn(pawn)) return null;
            return historicalPopulation?.FirstOrDefault(record => record?.pawn == pawn);
        }

        public void MarkHistoricalBattleforceForDeparture(HistoricalEventInstance instance)
        {
            if (instance == null) return;
            foreach (HistoricalArmyRuntime army in instance.armies ?? new List<HistoricalArmyRuntime>())
            {
                if (army == null) continue;
                foreach (Pawn pawn in army.members ?? new List<Pawn>())
                {
                    if (pawn == null) continue;
                    if (HistoricalReliefUtility.IsPatient(instance, pawn)) continue;
                    RegisterHistoricalPopulationPawn(pawn);
                    HistoricalPopulationRecord record = historicalPopulation
                        .FirstOrDefault(item => item?.pawn == pawn);
                    if (record == null) continue;
                    record.departurePending = true;
                    record.exitZoneMarkerId = army.exitZoneMarkerId;
                    record.leavingBattleMap = true;
                }
            }
        }

        public List<IntVec3> GetArmyExitCells(string eventId, string armyId, Map map)
        {
            string markerId = GetEvent(eventId)?.armies?
                .FirstOrDefault(army => army.armyId == armyId)?.exitZoneMarkerId;
            return Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.GetZoneCells(map, markerId) ?? new List<IntVec3>();
        }

        public long TicksUntil(HistoricalEventInstance instance) =>
            Math.Max(0L, (instance?.scheduledTick ?? 0L) - (Find.TickManager?.TicksAbs ?? 0));

        public string GetLocationLabel(HistoricalEventInstance instance)
        {
            if (!string.IsNullOrWhiteSpace(instance?.Definition?.locationLabel))
                return instance.Definition.locationLabel;
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            EasternZhouMapLocation location = settings?.locations?.FirstOrDefault(item =>
                item != null && item.defName == instance?.Definition?.locationId);
            return location == null ? instance?.Definition?.locationId ?? string.Empty : location.label;
        }

        public bool HasLivingPlayerColonistOnTile(int tileId)
        {
            if (tileId < 0 || Find.Maps == null) return false;
            foreach (Map map in Find.Maps)
            {
                if (map == null || map.IsPocketMap || !map.Tile.Valid || (int)map.Tile != tileId) continue;
                if (map.mapPawns?.AllPawnsSpawned?.Any(IsLivingPlayerColonist) == true) return true;
                if (HasLivingPlayerColonistInLandedShuttle(map)) return true;

                HashSet<IThingHolder> visitedHolders = new HashSet<IThingHolder>();
                HashSet<Pawn> visitedPawns = new HashSet<Pawn>();
                foreach (Thing thing in map.listerThings?.AllThings ?? new List<Thing>())
                {
                    if (thing is Pawn pawn && IsLivingPlayerColonist(pawn)) return true;
                    if (thing is IThingHolder holder
                        && HolderContainsPlayerColonist(holder, visitedHolders, visitedPawns)) return true;
                }
            }
            return false;
        }

        private static bool HasLivingPlayerColonistInLandedShuttle(Map map)
        {
            foreach (Thing thing in map?.listerThings?.AllThings ?? new List<Thing>())
            {
                CompShuttle shuttle = thing?.TryGetComp<CompShuttle>();
                if (shuttle == null || !shuttle.IsPlayerShuttle || shuttle.parent == null || !shuttle.parent.Spawned
                    || shuttle.parent.Map != map) continue;
                IEnumerable<Pawn> containedPawns = shuttle.GetType()
                    .GetProperty("ContainedPawns")?.GetValue(shuttle, null) as IEnumerable<Pawn>;
                if (containedPawns?.Any(IsLivingPlayerColonist) == true) return true;
            }
            return false;
        }

        /// <summary>Entry-point policy for future caravan, shuttle, and map-entry patches.</summary>
        public bool CanEnterTile(int tileId, out string denialKey)
        {
            denialKey = null;
            long now = Find.TickManager?.TicksAbs ?? 0;
            foreach (HistoricalEventInstance instance in instances)
            {
                if (instance.targetTileId != tileId || instance.state != HistoricalEventState.Active) continue;
                if (instance.executionMode != HistoricalExecutionMode.LiveSimulation) continue;

                if (!instance.playerQualifiedAtStart || instance.witnessStatus == HistoricalWitnessStatus.Missed
                    || instance.witnessStatus == HistoricalWitnessStatus.PartiallyWitnessed)
                {
                    denialKey = "该历史事件已开始，当前不能进入目标地图。";
                    return false;
                }
                if (!HasLivingPlayerColonistOnTile(tileId))
                {
                    HistoricalEventDef def = instance.Definition;
                    BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.PartiallyWitnessed);
                    denialKey = "该历史事件已开始，当前不能进入目标地图。";
                    return false;
                }
            }
            return true;
        }

        /// <summary>Battle-module callback: record completion after the historical objective is achieved.</summary>
        public bool MarkHistoricalGoalAchieved(string eventId)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalGoalAchieved = true;
            CompleteLiveEvent(instance, instance.Definition, Find.TickManager?.TicksAbs ?? 0, true);
            return true;
        }

        /// <summary>Battle-module callback for a live simulation that ends without its historical objective.</summary>
        public bool CompleteLiveSimulation(string eventId, bool historicalGoalAchieved)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalGoalAchieved = historicalGoalAchieved;
            if (historicalGoalAchieved)
                CompleteLiveEvent(instance, instance.Definition, Find.TickManager?.TicksAbs ?? 0, true);
            else
                BeginAbstractResolution(instance, instance.Definition, Find.TickManager?.TicksAbs ?? 0,
                    HistoricalWitnessStatus.PartiallyWitnessed);
            return true;
        }

        public bool TryGetTargetTile(HistoricalEventInstance instance, out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            if (instance == null || instance.targetTileId < 0 || Find.WorldGrid?.Surface == null) return false;
            tile = new PlanetTile(instance.targetTileId, Find.WorldGrid.Surface);
            return tile.Valid;
        }

        private void EnsureEventInstances()
        {
            string scenarioName = Find.Scenario?.name;
            if (string.IsNullOrEmpty(scenarioName)) return;
            instances = instances ?? new List<HistoricalEventInstance>();
            foreach (HistoricalEventInstance saved in instances)
            {
                HistoricalEventDef savedDef = saved.Definition;
                // Scheduled historical dates are configuration-owned. Migrate an
                // upcoming event in an existing save when its Def date changes,
                // while leaving events already in progress or completed untouched.
                if (saved.state == HistoricalEventState.Scheduled && !saved.useSavedSchedule && savedDef != null
                    && savedDef.scenarioName == scenarioName)
                {
                    long configuredTick = HistoricalCalendar.TicksAt(savedDef.historicalYear,
                        savedDef.dayOfYear, savedDef.hourOfDay);
                    if (saved.scheduledTick != configuredTick)
                        saved.scheduledTick = configuredTick;
                }
                if (saved.targetTileId >= 0) continue;
                if (savedDef != null && savedDef.scenarioName == scenarioName)
                    saved.targetTileId = ResolveTargetTile(savedDef);
            }
            foreach (HistoricalEventDef def in DefDatabase<HistoricalEventDef>.AllDefsListForReading)
            {
                if (def == null || def.scenarioName != scenarioName
                    || instances.Any(item => item.eventId == def.defName)) continue;

                int targetTileId = ResolveTargetTile(def);
                instances.Add(new HistoricalEventInstance
                {
                    eventId = def.defName,
                    scheduledTick = HistoricalCalendar.TicksAt(def.historicalYear, def.dayOfYear, def.hourOfDay),
                    targetTileId = targetTileId
                });
                if (targetTileId < 0 && !def.IsNarrativePresentation)
                    Log.Warning("[RimHistory] Historical event " + def.defName
                        + " has no resolvable map tile for location " + def.locationId + ".");
            }
        }

        private static int ResolveTargetTile(HistoricalEventDef def)
        {
            if (def?.IsNarrativePresentation == true) return -1;
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            EasternZhouMapLocation location = settings?.locations?.FirstOrDefault(item =>
                item != null && item.defName == def.locationId);
            return EasternZhouMapLocationPlacer.FindTileForLocation(Find.World, settings, location);
        }

        private void SendDueReminders(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            foreach (int days in (def.reminderDays ?? new List<int>()).Distinct().OrderByDescending(value => value))
            {
                if (instance.sentReminderDays.Contains(days)) continue;
                long reminderTick = instance.scheduledTick - (long)days * HistoricalCalendar.TicksPerDay;
                if (now < reminderTick || now >= instance.scheduledTick) continue;
                SendLetter("历史事件将至：" + def.label,
                    def.label + "将于" + HistoricalCalendar.FormatDateTime(instance.scheduledTick)
                        + "在" + GetLocationLabel(instance) + "发生。",
                    "NeutralEvent");
                instance.sentReminderDays.Add(days);
            }
        }

        private void StartEvent(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            if (instance.state != HistoricalEventState.Scheduled) return;
            instance.state = HistoricalEventState.Active;
            instance.actualStartTick = now;
            HistoricalEventTimelineService.RecordEventStart(instance, def, now);

            if (def.IsNarrativePresentation)
            {
                instance.witnessEligibilityEvaluated = true;
                instance.playerQualifiedAtStart = false;
                instance.witnessStatus = HistoricalWitnessStatus.NotApplicable;
                instance.executionMode = HistoricalExecutionMode.AbstractResolution;
                TryCompleteNarrativeEvent(instance, def, now);
                return;
            }

            if (def.eventType == "HistoricalMilestone")
            {
                if (!string.IsNullOrWhiteSpace(def.milestoneSceneDefName)
                    && HistoricalAccessionSceneController.TryBegin(this, instance, def, now))
                    return;
                if (!string.IsNullOrWhiteSpace(def.milestoneSceneDefName))
                {
                    CompleteMilestone(instance, def, now, HistoricalWitnessStatus.Missed);
                    return;
                }
                // Non-combat milestones follow their own configured date and never depend on
                // whether a preceding battle was witnessed or completed by the player.
                instance.witnessEligibilityEvaluated = true;
                instance.playerQualifiedAtStart = false;
                instance.witnessStatus = HistoricalWitnessStatus.NotApplicable;
                instance.executionMode = HistoricalExecutionMode.AbstractResolution;
                instance.state = HistoricalEventState.Resolving;
                FinishAbstractResolution(instance, def, now);
                return;
            }

            instance.witnessEligibilityEvaluated = true;
            instance.playerQualifiedAtStart = HasLivingPlayerColonistOnTile(instance.targetTileId);
            if (instance.playerQualifiedAtStart)
            {
                instance.witnessStatus = HistoricalWitnessStatus.Pending;
                instance.executionMode = HistoricalExecutionMode.LiveSimulation;
                if (!HistoricalObservationController.TryBegin(instance, def))
                {
                    instance.witnessStatus = HistoricalWitnessStatus.Missed;
                    BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.Missed);
                    return;
                }
                if (!EnsureCombatants(instance, def, now)) return;
                Log.Message("[RimHistory] Historical event " + def.defName
                    + " started in live mode; player colonists are present on Tile " + instance.targetTileId + ".");
                return;
            }

            instance.witnessStatus = HistoricalWitnessStatus.Missed;
            BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.Missed);
        }

        private void TryCompleteNarrativeEvent(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            if (instance == null || def == null || instance.state != HistoricalEventState.Active) return;
            instance.witnessStatus = HistoricalWitnessStatus.NotApplicable;
            instance.executionMode = HistoricalExecutionMode.AbstractResolution;
            HistoricalPoliticalStateWorldComponent political = Find.World?.GetComponent<HistoricalPoliticalStateWorldComponent>();
            if ((def.worldStateChanges?.Count ?? 0) > 0 && political == null)
            {
                LogNarrativeChangeFailure(instance, "world-state-manager", "the political state component is unavailable");
                return;
            }

            bool expiredByTimeline = def.skipWorldStateChangesAfterBceYear > 0
                && HistoricalCalendar.YearBceAt(now) < def.skipWorldStateChangesAfterBceYear;
            foreach (HistoricalWorldStateChange change in (def.worldStateChanges ?? new List<HistoricalWorldStateChange>())
                .OrderBy(item => item.changeId, StringComparer.Ordinal))
            {
                if (change == null || instance.appliedWorldStateChangeIds.Contains(change.changeId)) continue;
                if (expiredByTimeline)
                {
                    instance.appliedWorldStateChangeIds.Add(change.changeId);
                    if (!instance.loggedWorldStateChangeErrorIds.Contains("expired-dual-kings"))
                    {
                        instance.loggedWorldStateChangeErrorIds.Add("expired-dual-kings");
                        Log.Warning("[RimHistory] Skipped world-state changes for "
                            + def.defName + " because the save is beyond its configured historical cutoff. The historical event will still be archived.");
                    }
                    continue;
                }
                if (!political.Apply(instance, change, out string error))
                {
                    LogNarrativeChangeFailure(instance, change.changeId, error);
                    return;
                }
                instance.appliedWorldStateChangeIds.Add(change.changeId);
            }

            instance.state = HistoricalEventState.Resolving;
            FinishAbstractResolution(instance, def, now);
        }

        private static void LogNarrativeChangeFailure(HistoricalEventInstance instance, string changeId, string error)
        {
            instance.loggedWorldStateChangeErrorIds = instance.loggedWorldStateChangeErrorIds ?? new List<string>();
            if (instance.loggedWorldStateChangeErrorIds.Contains(changeId)) return;
            instance.loggedWorldStateChangeErrorIds.Add(changeId);
            Log.Error("[RimHistory] Narrative event '" + instance.eventId + "' could not apply world-state change '"
                + changeId + "'. It remains pending for retry. " + error);
        }

        internal void CompleteMilestone(HistoricalEventInstance instance, HistoricalEventDef def,
            long now, HistoricalWitnessStatus witnessStatus)
        {
            if (instance == null || def == null || instance.state == HistoricalEventState.Completed) return;
            instance.state = HistoricalEventState.Resolving;
            instance.executionMode = witnessStatus == HistoricalWitnessStatus.Missed
                ? HistoricalExecutionMode.AbstractResolution : HistoricalExecutionMode.LiveSimulation;
            instance.witnessStatus = witnessStatus;
            instance.historicalGoalAchieved = true;
            if (!instance.resultApplied)
            {
                instance.resultApplied = true;
                EasternZhouHistoricalRulerPatch.RefreshCurrentHistoricalRulers();
            }
            instance.state = HistoricalEventState.Completed;
            instance.actualEndTick = now;
            HistoricalEventTimelineService.RecordEventCompletion(instance, def, now);
            bool sceneWasRun = instance.accessionScene?.started == true;
            string seatingSummary = sceneWasRun ? HistoricalCeremonySeatingService.Finalize(instance) : string.Empty;
            string banquetSummary = sceneWasRun ? HistoricalBanquetService.Finalize(instance) : string.Empty;
            HistoricalEventFinalReport finalReport = HistoricalEventFinalizationService.Finalize(instance, def, now, witnessStatus);
            if (!instance.resultNotificationSent)
            {
                bool accessionReport = finalReport != null && !string.IsNullOrWhiteSpace(def.milestoneSceneDefName);
                string text = accessionReport
                    ? HistoricalEventFinalizationService.BuildNotificationText(finalReport)
                    : def.label + "已发生。\n历史时间："
                        + HistoricalCalendar.FormatDateTime(instance.scheduledTick)
                        + "\n地点：" + GetLocationLabel(instance)
                        + "\n见证状态：" + WitnessLabel(witnessStatus)
                        + (seatingSummary ?? string.Empty)
                        + (banquetSummary ?? string.Empty);
                SendLetter(accessionReport ? def.label + "：庆典结束" : "历史事件结算：" + def.label, text, "NeutralEvent");
                instance.resultNotificationSent = true;
                if (finalReport != null) finalReport.notificationSent = true;
            }
            Log.Message("[RimHistory] Milestone " + def.defName + " completed; witness=" + witnessStatus + ".");
        }

        private bool EnsureCombatants(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            if (instance.combatantsGenerated) return true;
            if (!HistoricalArmyGenerator.TryGenerate(instance, def, out string generationError))
            {
                Log.Error("[RimHistory] Could not generate combatants for event '" + def.defName
                    + "': " + generationError);
                HistoricalObservationController.End(instance);
                BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.Missed);
                return false;
            }
            HistoricalCinematicManager.Current?.TryStartForEvent(instance, def);
            CombatantsGenerated?.Invoke(instance, def);
            LiveSimulationRequested?.Invoke(instance, def);
            return true;
        }

        private void BeginAbstractResolution(HistoricalEventInstance instance, HistoricalEventDef def,
            long now, HistoricalWitnessStatus witnessStatus)
        {
            if (instance == null || instance.state == HistoricalEventState.Completed) return;
            HistoricalCinematicManager.Current?.AbortForEvent(instance.eventId,
                "the historical event switched to abstract resolution");
            CaptureBattleReport(instance, def);
            HistoricalBattleController.Stop(instance, cancelJobs: def.humanitarianReliefDef?.enabled == true);
            MarkHistoricalBattleforceForDeparture(instance);
            instance.state = HistoricalEventState.Resolving;
            instance.executionMode = HistoricalExecutionMode.AbstractResolution;
            instance.witnessStatus = witnessStatus;
            FinishAbstractResolution(instance, def, now);
        }

        private void FinishAbstractResolution(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            if (instance == null || def == null || instance.state != HistoricalEventState.Resolving) return;
            HistoricalObservationController.End(instance);
            if (!instance.resultApplied)
            {
                if (!ApplyHistoricalResults(instance, def, now, true)) return;
                instance.resultApplied = true;
                try { AbstractOutcomeResolved?.Invoke(instance, def); }
                catch (Exception exception)
                {
                    Log.Error("[RimHistory] An abstract outcome listener failed for '" + def.defName
                        + "': " + exception.GetBaseException().Message);
                }
            }
            if (!instance.resultNotificationSent)
            {
                SendLetter("历史事件结算：" + def.label, BuildSettlementReport(instance, def), "NeutralEvent");
                instance.resultNotificationSent = true;
            }
            instance.state = HistoricalEventState.Completed;
            instance.actualEndTick = now;
            HistoricalEventTimelineService.RecordEventCompletion(instance, def, now);
            HistoricalEnvironmentalProtectionUtility.RefreshEvent(instance);
            Log.Message("[RimHistory] Historical event " + def.defName + " resolved abstractly.");
        }

        private void CompleteLiveEvent(HistoricalEventInstance instance, HistoricalEventDef def,
            long now, bool historicalGoalAchieved)
        {
            if (instance == null || def == null || instance.state != HistoricalEventState.Active) return;
            HistoricalCinematicManager.Current?.AbortForEvent(instance.eventId,
                "the historical event completed before the cinematic finished");
            CaptureBattleReport(instance, def);
            if (!instance.resultApplied && !ApplyHistoricalResults(instance, def, now, false)) return;
            instance.resultApplied = true;
            HistoricalBattleController.Stop(instance, cancelJobs: true);
            HistoricalReliefUtility.StartAfterBattle(instance, def, now);
            HistoricalBurialUtility.StartAfterBattle(instance, def, now);
            HistoricalBattleController.OrderSurvivorsToExit(instance);
            HistoricalObservationController.End(instance);
            instance.state = HistoricalEventState.Resolving;
            instance.witnessStatus = historicalGoalAchieved
                ? HistoricalWitnessStatus.Witnessed
                : HistoricalWitnessStatus.PartiallyWitnessed;
            instance.executionMode = HistoricalExecutionMode.LiveSimulation;
            instance.historicalGoalAchieved = historicalGoalAchieved;
            instance.state = HistoricalEventState.Completed;
            instance.actualEndTick = now;
            HistoricalEventTimelineService.RecordEventCompletion(instance, def, now);
            HistoricalEnvironmentalProtectionUtility.RefreshEvent(instance);
            if (!instance.resultNotificationSent)
            {
                SendLetter("历史事件结算：" + def.label, BuildSettlementReport(instance, def), "NeutralEvent");
                instance.resultNotificationSent = true;
            }
            Log.Message("[RimHistory] Historical event " + def.defName + " completed in live mode; goal="
                + historicalGoalAchieved + ".");
            if (historicalGoalAchieved && instance.witnessStatus == HistoricalWitnessStatus.Witnessed)
                HistoricalCinematicManager.Current?.TryStartEpilogueForEvent(instance, def);
        }

        private bool ApplyHistoricalResults(HistoricalEventInstance instance, HistoricalEventDef def,
            long now, bool abstractResolution)
        {
            instance.historicalCharacterOutcomes = instance.historicalCharacterOutcomes
                ?? new List<HistoricalCharacterOutcome>();
            foreach (HistoricalVictoryCondition condition in def.victoryConditions
                ?? new List<HistoricalVictoryCondition>())
            {
                if (condition == null || condition.type != "HistoricalCharacterDeath")
                {
                    Log.Error("[RimHistory] Cannot apply unsupported result in event '" + def.defName + "'.");
                    return false;
                }
                HistoricalCharacterOutcome outcome = instance.historicalCharacterOutcomes
                    .FirstOrDefault(item => item?.uniqueId == condition.historicalCharacterId);
                if (outcome?.dead == true) continue;
                if (!DefDatabase<HistoricalCharacterDef>.AllDefsListForReading.Any(character =>
                    character.uniqueId == condition.historicalCharacterId && character.eventId == def.defName))
                {
                    Log.Error("[RimHistory] Historical result target '" + condition.historicalCharacterId
                        + "' is not configured for event '" + def.defName + "'.");
                    return false;
                }

                Pawn pawn = null;
                TryGetHistoricalCharacter(condition.historicalCharacterId, out pawn);
                if (!abstractResolution && pawn != null && !pawn.Dead)
                {
                    Log.Error("[RimHistory] Refusing to record live result for '" + condition.historicalCharacterId
                        + "': the historical target is not dead.");
                    return false;
                }
                if (abstractResolution && pawn != null && !pawn.Dead && !pawn.Destroyed)
                {
                    // The battle controller has stopped; remove the surviving live-event pawn while
                    // recording the fixed historical outcome, without inventing a combat death.
                    pawn.Destroy(DestroyMode.Vanish);
                }
                if (outcome == null)
                {
                    outcome = new HistoricalCharacterOutcome { uniqueId = condition.historicalCharacterId };
                    instance.historicalCharacterOutcomes.Add(outcome);
                }
                outcome.dead = true;
                outcome.pawnActuallyDied = TryGetHistoricalCharacter(condition.historicalCharacterId, out Pawn resolvedPawn)
                    && resolvedPawn != null && resolvedPawn.Dead;
                outcome.resolvedTick = now;
                if (string.IsNullOrWhiteSpace(outcome.deathCause))
                    outcome.deathCause = instance.battleReport?.historicalTargetDeathCause;
            }
            foreach (HistoricalCharacterDef character in DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                .Where(item => item != null && item.eventId == def.defName && item.historicalDeathYear != 0))
            {
                HistoricalCharacterOutcome outcome = instance.historicalCharacterOutcomes
                    .FirstOrDefault(item => item?.uniqueId == character.uniqueId);
                if (outcome == null)
                {
                    outcome = new HistoricalCharacterOutcome { uniqueId = character.uniqueId };
                    instance.historicalCharacterOutcomes.Add(outcome);
                }
                outcome.dead = true;
                outcome.pawnActuallyDied = TryGetHistoricalCharacter(character.uniqueId, out Pawn person)
                    && person != null && person.Dead;
                if (outcome.resolvedTick < 0) outcome.resolvedTick = now;
            }
            EasternZhouHistoricalRulerPatch.RefreshCurrentHistoricalRulers();
            return true;
        }

        private static void CaptureBattleReport(HistoricalEventInstance instance, HistoricalEventDef def)
        {
            if (instance == null || def == null || !instance.combatantsGenerated) return;
            HistoricalBattleReport report = instance.battleReport ?? (instance.battleReport = new HistoricalBattleReport());
            report.hasLiveBattleData = true;
            report.armies = new List<HistoricalArmyBattleReport>();
            foreach (HistoricalArmyRuntime army in instance.armies ?? new List<HistoricalArmyRuntime>())
            {
                if (army == null) continue;
                HashSet<Pawn> historicalCharacters = new HashSet<Pawn>((instance.historicalCharacters
                    ?? new List<HistoricalCharacterRuntime>()).Where(character => character?.pawn != null)
                    .Select(character => character.pawn));
                report.armies.Add(new HistoricalArmyBattleReport
                {
                    armyId = army.armyId,
                    casualties = (army.members ?? new List<Pawn>()).Count(pawn => pawn != null
                        && !historicalCharacters.Contains(pawn) && pawn.Dead),
                    reinforcements = army.reinforcementsSpawned
                });
            }
        }

        private string BuildSettlementReport(HistoricalEventInstance instance, HistoricalEventDef def)
        {
            if (def?.IsNarrativePresentation == true)
            {
                string narrative = string.IsNullOrWhiteSpace(def.notificationText)
                    ? (def.description ?? string.Empty) : def.notificationText;
                string reportText = def.label + "\n历史时间："
                    + HistoricalCalendar.FormatDateTime(instance.scheduledTick)
                    + "\n地点：" + GetLocationLabel(instance)
                    + "\n\n" + narrative;
                if (!string.IsNullOrWhiteSpace(def.outcomeDescription))
                    reportText += "\n\n历史意义：" + def.outcomeDescription;
                reportText += "\n\n档案类型：历史记载（不代表玩家现场见证）。";
                return reportText;
            }
            string report = def.label + "已结束。\n历史时间："
                + HistoricalCalendar.FormatDateTime(instance.scheduledTick)
                + "\n地点：" + GetLocationLabel(instance)
                + "\n既定历史结果：" + def.outcomeDescription
                + "\n见证状态：" + WitnessLabel(instance.witnessStatus);
            HistoricalBattleReport battle = instance.battleReport;
            if (battle?.hasLiveBattleData != true) return report;
            report += "\n\n" + GetBattleRecordText(instance);
            return report;
        }

        public string GetBattleRecordText(HistoricalEventInstance instance)
        {
            HistoricalBattleReport battle = instance?.battleReport;
            if (battle?.hasLiveBattleData != true) return string.Empty;
            HistoricalEventDef def = instance.Definition;
            string report = "现场战斗记录";
            foreach (HistoricalArmyBattleReport army in battle.armies ?? new List<HistoricalArmyBattleReport>())
            {
                HistoricalArmyDef armyDef = def?.armies?.FirstOrDefault(item => item?.armyId == army.armyId);
                report += "\n" + (armyDef?.label ?? army.armyId) + "：阵亡 " + army.casualties
                    + " 人，增援 " + army.reinforcements + " 人";
            }
            if (battle.thirdPartyFactions?.Count > 0)
                report += "\n记录到参战的第三方势力：" + string.Join("、", battle.thirdPartyFactions);
            if (!string.IsNullOrWhiteSpace(battle.historicalTargetDeathCause))
                report += "\n历史目标死亡原因：" + battle.historicalTargetDeathCause;
            return report;
        }

        private static string WitnessLabel(HistoricalWitnessStatus status)
        {
            switch (status)
            {
                case HistoricalWitnessStatus.Pending: return "尚未判定";
                case HistoricalWitnessStatus.Witnessed: return "完整见证";
                case HistoricalWitnessStatus.PartiallyWitnessed: return "部分见证";
                case HistoricalWitnessStatus.Missed: return "错过";
                case HistoricalWitnessStatus.NotApplicable: return "不适用";
                default: return status.ToString();
            }
        }

        private static void SendLetter(string label, string text, string letterDefName)
        {
            LetterDef letterDef = DefDatabase<LetterDef>.GetNamedSilentFail(letterDefName);
            if (letterDef == null)
            {
                Messages.Message(text, MessageTypeDefOf.NeutralEvent);
                return;
            }
            Find.LetterStack?.ReceiveLetter(label, text, letterDef, (LookTargets)null);
        }

        private static bool IsLivingPlayerColonist(Pawn pawn) => pawn != null && !pawn.Dead
            && pawn.Faction == Faction.OfPlayer && pawn.IsColonist;

        private static bool HolderContainsPlayerColonist(IThingHolder holder,
            HashSet<IThingHolder> visitedHolders, HashSet<Pawn> visitedPawns)
        {
            if (holder == null || !visitedHolders.Add(holder)) return false;
            ThingOwner heldThings = holder.GetDirectlyHeldThings();
            if (heldThings != null)
            {
                foreach (Thing thing in heldThings)
                {
                    if (thing is Pawn pawn)
                    {
                        if (visitedPawns.Add(pawn) && IsLivingPlayerColonist(pawn)) return true;
                    }
                    if (thing is IThingHolder child
                        && HolderContainsPlayerColonist(child, visitedHolders, visitedPawns)) return true;
                }
            }
            List<IThingHolder> childHolders = new List<IThingHolder>();
            holder.GetChildHolders(childHolders);
            foreach (IThingHolder child in childHolders)
                if (HolderContainsPlayerColonist(child, visitedHolders, visitedPawns)) return true;
            return false;
        }
    }
}
