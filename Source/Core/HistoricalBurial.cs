using HarmonyLib;
using LudeonTK;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalBurialTaskState { Pending, Initializing, Active, Completed, Closed, Aborted }
    public enum HistoricalBurialStatus { AwaitingBurial, BeingTransported, StoredTemporarily, Buried, Destroyed, Unavailable, UnresolvedAtClosure }

    public sealed class HistoricalBurialDef : Def
    {
        public bool enabled = true;
        public bool allowVanillaGraves = true;
        public bool allowVanillaSarcophagi = true;
        public bool includeReliefPatientDeaths = true;
        public bool excludeSpecialBurialCharacters = true;
        public bool retainBattlefieldMap = true;
        public bool allowCrossMapBurial;
        public int reputationPerBurial = 2;
        public int crossSideBurialBonus = 20;
        public int completeBattleBurialBonus = 50;
        public int minimumBurialsForCompleteBattleBonus = 10;
        public bool enableBurialAchievements = true;
        public bool enableBurialMoodRewards = true;
        public bool showStartLetter = true;
        public bool showCompletionLetter = true;
        public string taskLabel = "逝者的安息";
        public string detailTemplateId;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (reputationPerBurial < 0 || crossSideBurialBonus < 0 || completeBattleBurialBonus < 0)
                yield return "Burial reputation values cannot be negative.";
            if (minimumBurialsForCompleteBattleBonus < 1)
                yield return "minimumBurialsForCompleteBattleBonus must be positive.";
        }
    }

    public sealed class HistoricalBurialRecord : IExposable
    {
        public string historicalParticipantId;
        public string historicalEventId;
        public string battleInstanceId;
        public string burialTaskId;
        public string originalHistoricalStateId;
        public string originalBattleSideId;
        public string roleDisplayNameSnapshot;
        public string historicalCharacterId;
        public string burialRank;
        public string burialProfileId;
        public int deathTick = -1;
        public int firstBurialTick = -1;
        public HistoricalBurialStatus currentPhysicalStatus = HistoricalBurialStatus.AwaitingBurial;
        public HistoricalBurialStatus finalStatus;
        public bool eligibleForBurialContribution;
        public bool playerResponsibleForDeath;
        public bool isSpecialHistoricalPerson;
        public bool hasCompletedBurial;
        public bool hasGrantedBurialContribution;
        public string firstBurialContributorId;
        public string firstBurialContributorName;
        public string burialContainerDefName;
        public string burialContainerPersistentId;
        public string corpseThingId;
        public string firstBurialType;

        public void ExposeData()
        {
            Scribe_Values.Look(ref historicalParticipantId, "historicalParticipantId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref burialTaskId, "burialTaskId");
            Scribe_Values.Look(ref originalHistoricalStateId, "originalHistoricalStateId");
            Scribe_Values.Look(ref originalBattleSideId, "originalBattleSideId");
            Scribe_Values.Look(ref roleDisplayNameSnapshot, "roleDisplayNameSnapshot");
            Scribe_Values.Look(ref historicalCharacterId, "historicalCharacterId");
            Scribe_Values.Look(ref burialRank, "burialRank");
            Scribe_Values.Look(ref burialProfileId, "burialProfileId");
            Scribe_Values.Look(ref deathTick, "deathTick", -1);
            Scribe_Values.Look(ref firstBurialTick, "firstBurialTick", -1);
            Scribe_Values.Look(ref currentPhysicalStatus, "currentPhysicalStatus", HistoricalBurialStatus.AwaitingBurial);
            Scribe_Values.Look(ref finalStatus, "finalStatus", HistoricalBurialStatus.AwaitingBurial);
            Scribe_Values.Look(ref eligibleForBurialContribution, "eligibleForBurialContribution", false);
            Scribe_Values.Look(ref playerResponsibleForDeath, "playerResponsibleForDeath", false);
            Scribe_Values.Look(ref isSpecialHistoricalPerson, "isSpecialHistoricalPerson", false);
            Scribe_Values.Look(ref hasCompletedBurial, "hasCompletedBurial", false);
            Scribe_Values.Look(ref hasGrantedBurialContribution, "hasGrantedBurialContribution", false);
            Scribe_Values.Look(ref firstBurialContributorId, "firstBurialContributorId");
            Scribe_Values.Look(ref firstBurialContributorName, "firstBurialContributorName");
            Scribe_Values.Look(ref burialContainerDefName, "burialContainerDefName");
            Scribe_Values.Look(ref burialContainerPersistentId, "burialContainerPersistentId");
            Scribe_Values.Look(ref corpseThingId, "corpseThingId");
            Scribe_Values.Look(ref firstBurialType, "firstBurialType");
        }
    }

    public sealed class HistoricalBurialContributorSummary : IExposable
    {
        public string colonistPersistentId;
        public string nameSnapshot;
        public int burialCount;
        public void ExposeData()
        {
            Scribe_Values.Look(ref colonistPersistentId, "colonistPersistentId");
            Scribe_Values.Look(ref nameSnapshot, "nameSnapshot");
            Scribe_Values.Look(ref burialCount, "burialCount", 0);
        }
    }

    public sealed class HistoricalBurialFactionSummary : IExposable
    {
        public string historicalStateId;
        public string battleSideId;
        public int registered;
        public int buried;
        public void ExposeData()
        {
            Scribe_Values.Look(ref historicalStateId, "historicalStateId");
            Scribe_Values.Look(ref battleSideId, "battleSideId");
            Scribe_Values.Look(ref registered, "registered", 0);
            Scribe_Values.Look(ref buried, "buried", 0);
        }
    }

    public sealed class HistoricalBurialReport : IExposable
    {
        public string burialTaskId;
        public string historicalEventId;
        public string battleInstanceId;
        public int historicalYear;
        public int startTick = -1;
        public int endTick = -1;
        public int initialEligibleCorpses;
        public int additionalEligibleCorpses;
        public int totalEligibleCorpses;
        public int successfullyBuried;
        public int destroyedWithoutBurial;
        public int unavailableWithoutBurial;
        public int unresolvedAtClosure;
        public int graveBurials;
        public int sarcophagusBurials;
        public bool allEligibleDeadBuried;
        public bool crossSideBurialCompleted;
        public int reputationAwarded;
        public HistoricalBurialTaskState finalState;
        public List<HistoricalBurialFactionSummary> factionSummaries = new List<HistoricalBurialFactionSummary>();
        public List<HistoricalBurialContributorSummary> contributorSummaries = new List<HistoricalBurialContributorSummary>();
        public List<string> achievementDefNames = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref burialTaskId, "burialTaskId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0);
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref endTick, "endTick", -1);
            Scribe_Values.Look(ref initialEligibleCorpses, "initialEligibleCorpses", 0);
            Scribe_Values.Look(ref additionalEligibleCorpses, "additionalEligibleCorpses", 0);
            Scribe_Values.Look(ref totalEligibleCorpses, "totalEligibleCorpses", 0);
            Scribe_Values.Look(ref successfullyBuried, "successfullyBuried", 0);
            Scribe_Values.Look(ref destroyedWithoutBurial, "destroyedWithoutBurial", 0);
            Scribe_Values.Look(ref unavailableWithoutBurial, "unavailableWithoutBurial", 0);
            Scribe_Values.Look(ref unresolvedAtClosure, "unresolvedAtClosure", 0);
            Scribe_Values.Look(ref graveBurials, "graveBurials", 0);
            Scribe_Values.Look(ref sarcophagusBurials, "sarcophagusBurials", 0);
            Scribe_Values.Look(ref allEligibleDeadBuried, "allEligibleDeadBuried", false);
            Scribe_Values.Look(ref crossSideBurialCompleted, "crossSideBurialCompleted", false);
            Scribe_Values.Look(ref reputationAwarded, "reputationAwarded", 0);
            Scribe_Values.Look(ref finalState, "finalState", HistoricalBurialTaskState.Completed);
            Scribe_Collections.Look(ref factionSummaries, "factionSummaries", LookMode.Deep);
            Scribe_Collections.Look(ref contributorSummaries, "contributorSummaries", LookMode.Deep);
            Scribe_Collections.Look(ref achievementDefNames, "achievementDefNames", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                factionSummaries = factionSummaries ?? new List<HistoricalBurialFactionSummary>();
                contributorSummaries = contributorSummaries ?? new List<HistoricalBurialContributorSummary>();
                achievementDefNames = achievementDefNames ?? new List<string>();
            }
        }
    }

    public sealed class HistoricalBurialTask : IExposable
    {
        public string burialTaskId;
        public string historicalEventId;
        public string battleInstanceId;
        public string linkedReliefInstanceId;
        public HistoricalBurialTaskState state = HistoricalBurialTaskState.Pending;
        public int startTick = -1;
        public int endTick = -1;
        public int initialEligibleCorpses;
        public int additionalEligibleCorpses;
        public bool crossSideBonusGranted;
        public bool completeBattleBonusGranted;
        public bool startLetterSent;
        public bool completionLetterSent;
        public bool reportFinalized;
        public bool allEligibleDeadBuried;
        public bool attributionReconciled;
        public List<HistoricalBurialRecord> burialRecords = new List<HistoricalBurialRecord>();
        public List<HistoricalBurialContributorSummary> contributors = new List<HistoricalBurialContributorSummary>();
        public HistoricalBurialReport report;

        public void ExposeData()
        {
            Scribe_Values.Look(ref burialTaskId, "burialTaskId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref linkedReliefInstanceId, "linkedReliefInstanceId");
            Scribe_Values.Look(ref state, "state", HistoricalBurialTaskState.Pending);
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref endTick, "endTick", -1);
            Scribe_Values.Look(ref initialEligibleCorpses, "initialEligibleCorpses", 0);
            Scribe_Values.Look(ref additionalEligibleCorpses, "additionalEligibleCorpses", 0);
            Scribe_Values.Look(ref crossSideBonusGranted, "crossSideBonusGranted", false);
            Scribe_Values.Look(ref completeBattleBonusGranted, "completeBattleBonusGranted", false);
            Scribe_Values.Look(ref startLetterSent, "startLetterSent", false);
            Scribe_Values.Look(ref completionLetterSent, "completionLetterSent", false);
            Scribe_Values.Look(ref reportFinalized, "reportFinalized", false);
            Scribe_Values.Look(ref allEligibleDeadBuried, "allEligibleDeadBuried", false);
            Scribe_Values.Look(ref attributionReconciled, "attributionReconciled", false);
            Scribe_Collections.Look(ref burialRecords, "burialRecords", LookMode.Deep);
            Scribe_Collections.Look(ref contributors, "contributors", LookMode.Deep);
            Scribe_Deep.Look(ref report, "report");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                burialRecords = burialRecords ?? new List<HistoricalBurialRecord>();
                burialRecords.RemoveAll(record => record == null || record.historicalParticipantId.NullOrEmpty());
                burialRecords = burialRecords.GroupBy(record => record.historicalParticipantId).Select(group => group.First()).ToList();
                contributors = contributors ?? new List<HistoricalBurialContributorSummary>();
            }
        }
    }

    public static class HistoricalBurialUtility
    {
        private const int TickInterval = 600;
        private static int lastTick = -1;

        public static void StartAfterBattle(HistoricalEventInstance instance, HistoricalEventDef eventDef, long now)
        {
            HistoricalBurialDef def = eventDef?.humanitarianBurialDef;
            if (!Enabled(def) || instance == null || instance.executionMode != HistoricalExecutionMode.LiveSimulation
                || instance.historicalBurial != null) return;
            if (MapFor(instance.targetTileId, false) == null && !(instance.historicalBattleParticipants?.Any(participant => participant?.pawn?.Corpse != null) ?? false)) return;
            HistoricalBurialTask task = new HistoricalBurialTask
            {
                burialTaskId = (instance.eventId ?? "HistoricalEvent") + ":Burial:" + instance.targetTileId,
                historicalEventId = instance.eventId,
                battleInstanceId = (instance.eventId ?? "HistoricalEvent") + ":" + instance.targetTileId,
                linkedReliefInstanceId = instance.humanitarianRelief?.reliefId,
                startTick = (int)now,
                state = HistoricalBurialTaskState.Initializing
            };
            instance.historicalBurial = task;
            foreach (HistoricalBattleParticipantRecord participant in instance.historicalBattleParticipants
                ?? new List<HistoricalBattleParticipantRecord>())
                TryRegisterParticipant(instance, task, participant, def, true);
            bool reliefCanAdd = instance.humanitarianRelief?.state == HistoricalReliefState.Active;
            task.initialEligibleCorpses = EligibleRecords(task).Count;
            if (task.initialEligibleCorpses == 0 && !reliefCanAdd)
            {
                instance.historicalBurial = null;
                return;
            }
            task.state = HistoricalBurialTaskState.Active;
            EvaluateCrossSideBonus(instance, task, def);
            EvaluateTaskAchievements(instance, task, def, false);
            ApplyBestMood(instance, task, false, def);
            if (task.initialEligibleCorpses > 0 && def.showStartLetter
                && RimHistory.RimHistoryMod.CurrentSettings?.ShowBurialStartLetter != false) SendStartLetter(instance, task, def);
            Log.Message("[RimHistory] Historical burial task initialized for " + instance.eventId + ": corpses="
                + task.burialRecords.Count + " reliefCanAdd=" + reliefCanAdd + ".");
        }

        public static void Tick(HistoricalEventManager manager, long now)
        {
            if (manager == null || now - lastTick < TickInterval) return;
            lastTick = (int)now;
            foreach (HistoricalEventInstance instance in manager.AllInstances)
            {
                if (instance != null && instance.state == HistoricalEventState.Completed
                    && instance.executionMode == HistoricalExecutionMode.LiveSimulation
                    && instance.historicalBurial == null
                    && instance.humanitarianRelief?.state == HistoricalReliefState.Active)
                    StartAfterBattle(instance, instance.Definition, instance.actualEndTick >= 0 ? instance.actualEndTick : now);
                HistoricalBurialTask task = instance?.historicalBurial;
                if (task == null) continue;
                HistoricalBurialDef def = instance.Definition?.humanitarianBurialDef;
                if (task.state != HistoricalBurialTaskState.Active)
                {
                    if (!task.attributionReconciled)
                    {
                        ReconcileKnownBurialContributors(instance, task, def);
                        task.attributionReconciled = true;
                    }
                    continue;
                }
                if (!Enabled(def)) { Close(instance, "功能已关闭", false); continue; }
                bool changed = false;
                bool newlyObservedBurials = false;
                foreach (HistoricalBattleParticipantRecord participant in instance.historicalBattleParticipants
                    ?? new List<HistoricalBattleParticipantRecord>())
                    changed |= TryRegisterParticipant(instance, task, participant, def, false);
                foreach (HistoricalBurialRecord record in task.burialRecords)
                {
                    bool wasBuried = record.hasCompletedBurial;
                    UpdatePhysicalStatus(instance, task, record);
                    newlyObservedBurials |= !wasBuried && record.hasCompletedBurial;
                }
                ReconcileKnownBurialContributors(instance, task, def);
                if (newlyObservedBurials)
                {
                    Log.Message("[RimHistory] Reconciled " + task.burialRecords.Count(record => record.hasCompletedBurial)
                        + " completed burials from grave contents for " + instance.eventId + ".");
                    EvaluateCrossSideBonus(instance, task, def);
                    EvaluateTaskAchievements(instance, task, def, false);
                    ApplyBestMood(instance, task, false, def);
                }
                if (changed && EligibleRecords(task).Count > 0 && !task.startLetterSent && def.showStartLetter
                    && RimHistory.RimHistoryMod.CurrentSettings?.ShowBurialStartLetter != false)
                    SendStartLetter(instance, task, def);

                bool reliefCanAdd = instance.humanitarianRelief?.state == HistoricalReliefState.Active;
                List<HistoricalBurialRecord> eligibleRecords = EligibleRecords(task);
                bool allTerminal = eligibleRecords.All(record => record.hasCompletedBurial
                    || record.currentPhysicalStatus == HistoricalBurialStatus.Destroyed
                    || record.currentPhysicalStatus == HistoricalBurialStatus.Unavailable);
                if (!reliefCanAdd && eligibleRecords.Count == 0)
                {
                    instance.historicalBurial = null;
                    continue;
                }
                if (!reliefCanAdd && eligibleRecords.Count > 0 && allTerminal)
                    Finalize(instance, task, HistoricalBurialTaskState.Completed, (int)now, def);
            }
        }

        public static void NotifyBurialCompleted(Building_CorpseCasket container, Pawn hauler, Thing thing)
        {
            if (!(thing is Corpse corpse) || container == null || container.Corpse != corpse
                || hauler?.Faction?.IsPlayer != true || !hauler.IsColonist) return;
            HistoricalEventInstance instance = FindInstance(corpse.InnerPawn);
            HistoricalBattleParticipantRecord participant = HistoricalReliefUtility.ParticipantFor(corpse.InnerPawn);
            HistoricalRemainsTracker.NotifyContainerFilled(container, hauler, corpse);
            if (!(container is Building_Grave)) return;
            HistoricalCeremonialBurialService.NotifyBasicBurial(instance, participant, corpse, hauler, container);
            HistoricalBurialDef def = instance?.Definition?.humanitarianBurialDef;
            bool sarcophagus = container is Building_Sarcophagus;
            if (!Enabled(def) || instance == null || participant == null
                || !def.allowCrossMapBurial && (container.Map == null || !container.Map.Tile.Valid || (int)container.Map.Tile != instance.targetTileId)
                || sarcophagus && !def.allowVanillaSarcophagi || !sarcophagus && !def.allowVanillaGraves) return;
            participant.burialCorpseObserved = true;
            participant.burialCorpseThingId = corpse.GetUniqueLoadID();
            participant.hasCompletedBurial = true;
            if (!participant.playerResponsibleForDeath)
            {
                participant.firstBurialContributorId = hauler.GetUniqueLoadID();
                participant.firstBurialContributorName = PawnName(hauler);
                participant.firstBurialTick = Find.TickManager?.TicksAbs ?? -1;
                participant.firstBurialType = sarcophagus ? "Sarcophagus" : "Grave";
                participant.burialContainerDefName = container.def?.defName;
                participant.burialContainerPersistentId = container.GetUniqueLoadID();
            }
            HistoricalBurialTask task = instance.historicalBurial;
            if (task == null || task.state != HistoricalBurialTaskState.Active) return;
            TryRegisterParticipant(instance, task, participant, def, false, corpse);
            HistoricalBurialRecord record = task.burialRecords.FirstOrDefault(item => item.historicalParticipantId == participant.pawn.GetUniqueLoadID());
            if (record == null) return;
            record.currentPhysicalStatus = HistoricalBurialStatus.Buried;
            record.hasCompletedBurial = true;
            if (record.firstBurialTick < 0)
            {
                record.firstBurialTick = participant.firstBurialTick;
                record.firstBurialContributorId = participant.firstBurialContributorId;
                record.firstBurialContributorName = participant.firstBurialContributorName;
                record.firstBurialType = participant.firstBurialType;
                record.burialContainerDefName = container.def?.defName;
                record.burialContainerPersistentId = container.GetUniqueLoadID();
            }
            if (!record.eligibleForBurialContribution) return;
            if (!record.hasGrantedBurialContribution)
            {
                record.hasGrantedBurialContribution = true;
                AddContributor(task, hauler);
                WorldComponent_HumanitarianLegacy.Current?.RegisterHistoricalBurial(instance, task, record,
                    HumanitarianContributionType.HistoricalSoldierBuried, def.reputationPerBurial);
            }
            EvaluateCrossSideBonus(instance, task, def);
            EvaluateTaskAchievements(instance, task, def, false);
            ApplyBestMood(instance, task, false, def);
        }

        public static void NotifyCorpseDestroyed(Corpse corpse)
        {
            Pawn pawn = corpse?.InnerPawn;
            HistoricalBattleParticipantRecord participant = HistoricalReliefUtility.ParticipantFor(pawn);
            if (participant == null) return;
            participant.burialCorpseObserved = true;
            participant.burialCorpseDestroyed = true;
            participant.burialCorpseThingId = corpse?.GetUniqueLoadID();
            HistoricalEventInstance instance = FindInstance(pawn);
            HistoricalBurialTask task = instance?.historicalBurial;
            HistoricalBurialRecord record = task?.burialRecords?.FirstOrDefault(item => item.historicalParticipantId == pawn.GetUniqueLoadID());
            if (record != null)
                record.currentPhysicalStatus = HistoricalBurialStatus.Destroyed;
        }

        public static void Close(HistoricalEventInstance instance, string reason = null, bool showLetter = true)
        {
            HistoricalBurialTask task = instance?.historicalBurial;
            if (task == null || task.state != HistoricalBurialTaskState.Active) return;
            HistoricalBurialDef def = instance.Definition?.humanitarianBurialDef;
            Finalize(instance, task, HistoricalBurialTaskState.Closed, Find.TickManager?.TicksAbs ?? -1, def, showLetter);
        }

        public static void CloseAll(string reason)
        {
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current?.AllInstances
                ?? new List<HistoricalEventInstance>())
                if (instance?.historicalBurial?.state == HistoricalBurialTaskState.Active)
                    Close(instance, reason, false);
        }

        public static bool ShouldRetainMap(int tileId) => HistoricalEventManager.Current?.AllInstances.Any(instance =>
            instance?.targetTileId == tileId && instance.historicalBurial?.state == HistoricalBurialTaskState.Active
                && instance.Definition?.humanitarianBurialDef?.retainBattlefieldMap == true) == true
            || HistoricalRemainsTracker.ShouldRetainEventMap(tileId);

        public static void ValidateAll(bool repair)
        {
            int tasks = 0, duplicate = 0, inconsistent = 0, invalidEntities = 0;
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current?.AllInstances ?? new List<HistoricalEventInstance>())
            {
                HistoricalBurialTask task = instance?.historicalBurial;
                if (task == null) continue;
                tasks++;
                duplicate += task.burialRecords.GroupBy(record => record.historicalParticipantId).Count(group => group.Count() > 1);
                inconsistent += task.burialRecords.Count(record => record.hasGrantedBurialContribution && !record.hasCompletedBurial);
                invalidEntities += task.burialRecords.Count(record => record.historicalParticipantId.NullOrEmpty());
                if (repair && task.state == HistoricalBurialTaskState.Active)
                    foreach (HistoricalBurialRecord record in task.burialRecords) UpdatePhysicalStatus(instance, task, record);
            }
            Log.Message("[RimHistory] Burial validation tasks=" + tasks + " duplicateParticipants=" + duplicate
                + " inconsistentBurialFlags=" + inconsistent + " invalidIdentity=" + invalidEntities
                + (repair ? " repairedStatus=true" : " readOnly=true") + ".");
        }

        public static string Inspect(Corpse corpse)
        {
            Pawn pawn = corpse?.InnerPawn;
            HistoricalEventInstance instance = FindInstance(pawn);
            HistoricalBattleParticipantRecord participant = HistoricalReliefUtility.ParticipantFor(pawn);
            HistoricalBurialRecord record = instance?.historicalBurial?.burialRecords?.FirstOrDefault(item =>
                item.historicalParticipantId == pawn?.GetUniqueLoadID());
            return "participante=" + (pawn?.GetUniqueLoadID() ?? "未知") + " event=" + (participant?.historicalEventId ?? instance?.eventId ?? "未知")
                + " state=" + participant?.originalHistoricalStateId + " side=" + participant?.originalBattleSideId
                + " current=" + record?.currentPhysicalStatus + " eligible=" + record?.eligibleForBurialContribution
                + " special=" + record?.isSpecialHistoricalPerson + " complete=" + record?.hasCompletedBurial
                + " contribution=" + record?.hasGrantedBurialContribution + " playerResponsible=" + participant?.playerResponsibleForDeath
                + " container=" + record?.burialContainerDefName + " firstBurialBy=" + record?.firstBurialContributorName;
        }

        private static bool TryRegisterParticipant(HistoricalEventInstance instance, HistoricalBurialTask task,
            HistoricalBattleParticipantRecord participant, HistoricalBurialDef def, bool initial, Corpse corpseOverride = null)
        {
            Pawn pawn = participant?.pawn;
            if (participant == null || pawn == null || !participant.hasDied && !pawn.Dead && !participant.burialCorpseObserved) return false;
            Corpse corpse = corpseOverride ?? pawn.Corpse;
            bool observedCorpse = corpse != null || participant.burialCorpseObserved;
            if (!observedCorpse) return false;
            bool special = participant.importantHistoricalPerson || participant.eligibleForCeremonialBurial;
            HistoricalReliefPatientRecord patient = instance.humanitarianRelief?.patients?.FirstOrDefault(item => item?.pawn == pawn);
            bool patientDeathAllowed = patient == null || def.includeReliefPatientDeaths;
            bool eligible = pawn.RaceProps?.Humanlike == true && !pawn.IsColonist && !pawn.IsSlave && !pawn.IsPrisonerOfColony
                && !participant.playerResponsibleForDeath && patientDeathAllowed
                && !(special && def.excludeSpecialBurialCharacters);
            string participantId = pawn.GetUniqueLoadID();
            HistoricalBurialRecord record = task.burialRecords.FirstOrDefault(item => item.historicalParticipantId == participantId);
            if (record == null)
            {
                record = new HistoricalBurialRecord
                {
                    historicalParticipantId = participantId,
                    historicalEventId = instance.eventId,
                    battleInstanceId = task.battleInstanceId,
                    burialTaskId = task.burialTaskId,
                    originalHistoricalStateId = participant.originalHistoricalStateId,
                    originalBattleSideId = participant.originalBattleSideId,
                    roleDisplayNameSnapshot = participant.historicalDisplayName.NullOrEmpty() ? pawn.LabelShortCap : participant.historicalDisplayName,
                    historicalCharacterId = participant.historicalCharacterId,
                    burialRank = participant.burialRank,
                    burialProfileId = participant.burialProfileId,
                    deathTick = participant.deathTick,
                    eligibleForBurialContribution = eligible,
                    playerResponsibleForDeath = participant.playerResponsibleForDeath,
                    isSpecialHistoricalPerson = special,
                    corpseThingId = corpse?.GetUniqueLoadID() ?? participant.burialCorpseThingId,
                    currentPhysicalStatus = participant.burialCorpseDestroyed && corpse == null
                        ? HistoricalBurialStatus.Destroyed : participant.hasCompletedBurial
                            ? HistoricalBurialStatus.Buried : HistoricalBurialStatus.AwaitingBurial,
                    finalStatus = participant.hasCompletedBurial ? HistoricalBurialStatus.Buried : HistoricalBurialStatus.AwaitingBurial,
                    hasCompletedBurial = participant.hasCompletedBurial,
                    firstBurialTick = participant.firstBurialTick,
                    firstBurialContributorId = participant.firstBurialContributorId,
                    firstBurialContributorName = participant.firstBurialContributorName,
                    firstBurialType = participant.firstBurialType,
                    burialContainerDefName = participant.burialContainerDefName,
                    burialContainerPersistentId = participant.burialContainerPersistentId
                };
                task.burialRecords.Add(record);
                if (!initial && eligible) task.additionalEligibleCorpses++;
                if (participant.hasCompletedBurial && eligible && !participant.firstBurialContributorId.NullOrEmpty()
                    && !record.hasGrantedBurialContribution)
                {
                    record.hasGrantedBurialContribution = true;
                    HistoricalBurialContributorSummary contributor = task.contributors.FirstOrDefault(item => item.colonistPersistentId == participant.firstBurialContributorId);
                    if (contributor == null && !participant.firstBurialContributorId.NullOrEmpty())
                        task.contributors.Add(new HistoricalBurialContributorSummary { colonistPersistentId = participant.firstBurialContributorId,
                            nameSnapshot = participant.firstBurialContributorName, burialCount = 1 });
                    else if (contributor != null) contributor.burialCount++;
                    WorldComponent_HumanitarianLegacy.Current?.RegisterHistoricalBurial(instance, task, record,
                        HumanitarianContributionType.HistoricalSoldierBuried, def.reputationPerBurial);
                }
                return true;
            }
            if (corpse != null) record.corpseThingId = corpse.GetUniqueLoadID();
            if (participant.burialCorpseDestroyed && !record.hasCompletedBurial) record.currentPhysicalStatus = HistoricalBurialStatus.Destroyed;
            return false;
        }

        private static void UpdatePhysicalStatus(HistoricalEventInstance instance, HistoricalBurialTask task, HistoricalBurialRecord record)
        {
            if (record == null) return;
            HistoricalBattleParticipantRecord participant = instance.historicalBattleParticipants?.FirstOrDefault(item =>
                item?.pawn?.GetUniqueLoadID() == record.historicalParticipantId);
            Corpse corpse = participant?.pawn?.Corpse;
            Building_CorpseCasket burialContainer = FindBurialContainer(instance, corpse, record.corpseThingId);
            if (burialContainer is Building_Grave grave)
            {
                corpse = corpse ?? grave.Corpse;
                record.corpseThingId = corpse?.GetUniqueLoadID() ?? record.corpseThingId;
                record.currentPhysicalStatus = HistoricalBurialStatus.Buried;
                if (!record.hasCompletedBurial)
                {
                    // A saved or reloaded grave may not have fired the hauling notification.
                    // The grave's stored corpse ID restores burial status even when Pawn.Corpse is null.
                    record.hasCompletedBurial = true;
                    record.finalStatus = HistoricalBurialStatus.Buried;
                    record.firstBurialType = grave is Building_Sarcophagus ? "Sarcophagus" : "Grave";
                    record.burialContainerDefName = grave.def?.defName;
                    record.burialContainerPersistentId = grave.GetUniqueLoadID();
                    record.firstBurialTick = Find.TickManager?.TicksAbs ?? -1;
                    if (participant != null)
                    {
                        participant.burialCorpseObserved = true;
                        participant.burialCorpseThingId = record.corpseThingId;
                        participant.hasCompletedBurial = true;
                        participant.firstBurialType = record.firstBurialType;
                        participant.burialContainerDefName = record.burialContainerDefName;
                        participant.burialContainerPersistentId = record.burialContainerPersistentId;
                        participant.firstBurialTick = record.firstBurialTick;
                    }
                }
                return;
            }
            if (corpse == null)
            {
                if (participant?.burialCorpseDestroyed == true)
                    record.currentPhysicalStatus = HistoricalBurialStatus.Destroyed;
                else if (participant?.burialCorpseObserved == true && !record.hasCompletedBurial)
                    record.currentPhysicalStatus = HistoricalBurialStatus.Unavailable;
                return;
            }
            if (corpse.Destroyed)
            {
                record.currentPhysicalStatus = HistoricalBurialStatus.Destroyed;
                return;
            }
            if (corpse.ParentHolder is Building_CorpseCasket container)
            {
                record.currentPhysicalStatus = container is Building_Grave ? HistoricalBurialStatus.Buried
                    : HistoricalBurialStatus.StoredTemporarily;
                if (container is Building_Grave && !record.hasCompletedBurial)
                {
                    // Preserve the observed burial fact, but never infer the contributor from a container alone.
                    record.currentPhysicalStatus = HistoricalBurialStatus.Buried;
                    record.hasCompletedBurial = true;
                    record.finalStatus = HistoricalBurialStatus.Buried;
                }
                return;
            }
            if (corpse.ParentHolder is Pawn_CarryTracker) record.currentPhysicalStatus = HistoricalBurialStatus.BeingTransported;
            else if (corpse.ParentHolder != null) record.currentPhysicalStatus = HistoricalBurialStatus.StoredTemporarily;
            else if (corpse.Map != null && corpse.Map.Tile.Valid && (int)corpse.Map.Tile == instance.targetTileId)
                record.currentPhysicalStatus = HistoricalBurialStatus.AwaitingBurial;
            else if (corpse.Map != null || corpse.Spawned) record.currentPhysicalStatus = HistoricalBurialStatus.Unavailable;
        }

        private static Building_CorpseCasket FindBurialContainer(HistoricalEventInstance instance, Corpse corpse, string corpseThingId)
        {
            if (instance == null || corpse == null && corpseThingId.NullOrEmpty()) return null;
            Map map = MapFor(instance.targetTileId, false);
            return map?.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial)
                .OfType<Building_CorpseCasket>().FirstOrDefault(container => container?.Corpse != null
                    && (container.Corpse == corpse || !corpseThingId.NullOrEmpty()
                        && container.Corpse.GetUniqueLoadID() == corpseThingId));
        }

        private static void EvaluateCrossSideBonus(HistoricalEventInstance instance, HistoricalBurialTask task, HistoricalBurialDef def)
        {
            List<string> sides = task.burialRecords.Where(record => record.hasCompletedBurial && record.eligibleForBurialContribution)
                .Select(record => record.originalBattleSideId).Where(id => !id.NullOrEmpty()).Distinct().ToList();
            if (sides.Count < 2 || task.crossSideBonusGranted) return;
            task.crossSideBonusGranted = true;
            WorldComponent_HumanitarianLegacy.Current?.RegisterBurialBonus(instance, task,
                HumanitarianContributionType.CrossFactionBurial, def.crossSideBurialBonus, "CrossSideBurial");
            EvaluateTaskAchievements(instance, task, def, false);
        }

        private static void Finalize(HistoricalEventInstance instance, HistoricalBurialTask task,
            HistoricalBurialTaskState finalState, int now, HistoricalBurialDef def, bool showLetter = true)
        {
            if (task == null || task.reportFinalized) return;
            def = def ?? new HistoricalBurialDef();
            foreach (HistoricalBurialRecord record in task.burialRecords)
                if (!record.hasCompletedBurial && record.currentPhysicalStatus != HistoricalBurialStatus.Destroyed
                    && record.currentPhysicalStatus != HistoricalBurialStatus.Unavailable)
                    record.finalStatus = HistoricalBurialStatus.UnresolvedAtClosure;
                else if (record.hasCompletedBurial) record.finalStatus = HistoricalBurialStatus.Buried;
                else record.finalStatus = record.currentPhysicalStatus;
            task.state = finalState;
            task.endTick = now;
            List<HistoricalBurialRecord> eligibleRecords = EligibleRecords(task);
            task.allEligibleDeadBuried = eligibleRecords.Count > 0 && eligibleRecords.All(record => record.hasCompletedBurial);
            HistoricalBurialReport report = BuildReport(instance, task, finalState, now);
            if (task.allEligibleDeadBuried && eligibleRecords.Count >= def.minimumBurialsForCompleteBattleBonus
                && !task.completeBattleBonusGranted)
            {
                task.completeBattleBonusGranted = true;
                WorldComponent_HumanitarianLegacy.Current?.RegisterBurialBonus(instance, task,
                    HumanitarianContributionType.BattlefieldBurialCompleted, def.completeBattleBurialBonus, "CompleteBurial");
                report.reputationAwarded = WorldComponent_HumanitarianLegacy.Current?.Contributions
                    .Where(item => item.sourceReportId == task.burialTaskId).Sum(item => item.reputationAwarded) ?? 0;
            }
            if (task.allEligibleDeadBuried) ApplyBestMood(instance, task, true, def);
            EvaluateTaskAchievements(instance, task, def, true);
            report.achievementDefNames = TaskAchievementIds(task, def, finalState);
            task.report = report;
            WorldComponent_HumanitarianLegacy.Current?.ProcessBurialReport(instance, task, report);
            task.reportFinalized = true;
            if (instance.finalReport != null && instance.finalReport.finalizedTick >= 0
                && now > instance.finalReport.finalizedTick)
                HistoricalReportUpdateService.Record(instance, "battle-burial-finalized:" + task.burialTaskId,
                    "historical_burial", "战后安葬任务完成",
                    "登记遗体 " + report.totalEligibleCorpses + " 具，正式安葬 " + report.successfullyBuried + " 具。", now);
            if (showLetter && def.showCompletionLetter && RimHistory.RimHistoryMod.CurrentSettings?.ShowBurialCompletionLetter != false
                && !task.completionLetterSent)
                SendCompletionLetter(instance, task, report);
            task.completionLetterSent = true;
        }

        private static HistoricalBurialReport BuildReport(HistoricalEventInstance instance, HistoricalBurialTask task,
            HistoricalBurialTaskState finalState, int now)
        {
            HistoricalBurialReport report = new HistoricalBurialReport
            {
                burialTaskId = task.burialTaskId,
                historicalEventId = instance.eventId,
                battleInstanceId = task.battleInstanceId,
                historicalYear = HistoricalCalendar.YearBceAt(instance.scheduledTick),
                startTick = task.startTick,
                endTick = now,
                initialEligibleCorpses = task.initialEligibleCorpses,
                additionalEligibleCorpses = task.additionalEligibleCorpses,
                totalEligibleCorpses = EligibleRecords(task).Count,
                successfullyBuried = EligibleRecords(task).Count(record => record.hasCompletedBurial),
                destroyedWithoutBurial = EligibleRecords(task).Count(record => !record.hasCompletedBurial
                    && record.currentPhysicalStatus == HistoricalBurialStatus.Destroyed),
                unavailableWithoutBurial = EligibleRecords(task).Count(record => !record.hasCompletedBurial
                    && record.currentPhysicalStatus == HistoricalBurialStatus.Unavailable),
                unresolvedAtClosure = EligibleRecords(task).Count(record => !record.hasCompletedBurial
                    && record.finalStatus == HistoricalBurialStatus.UnresolvedAtClosure),
                graveBurials = EligibleRecords(task).Count(record => record.hasCompletedBurial && record.firstBurialType == "Grave"),
                sarcophagusBurials = EligibleRecords(task).Count(record => record.hasCompletedBurial && record.firstBurialType == "Sarcophagus"),
                allEligibleDeadBuried = task.allEligibleDeadBuried,
                crossSideBurialCompleted = task.crossSideBonusGranted,
                reputationAwarded = WorldComponent_HumanitarianLegacy.Current?.Contributions
                    .Where(item => item.sourceReportId == task.burialTaskId).Sum(item => item.reputationAwarded) ?? 0,
                finalState = finalState
            };
            report.factionSummaries = EligibleRecords(task).GroupBy(record => (record.originalHistoricalStateId ?? "未知") + "|" + (record.originalBattleSideId ?? "未知"))
                .Select(group => new HistoricalBurialFactionSummary
                {
                    historicalStateId = group.First().originalHistoricalStateId,
                    battleSideId = group.First().originalBattleSideId,
                    registered = group.Count(),
                    buried = group.Count(record => record.hasCompletedBurial)
                }).ToList();
            report.contributorSummaries = task.contributors.Select(item => new HistoricalBurialContributorSummary
            { colonistPersistentId = item.colonistPersistentId, nameSnapshot = item.nameSnapshot, burialCount = item.burialCount }).ToList();
            return report;
        }

        private static void EvaluateTaskAchievements(HistoricalEventInstance instance, HistoricalBurialTask task,
            HistoricalBurialDef def, bool final)
        {
            if (!def.enableBurialAchievements || RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialAchievements == false) return;
            List<HistoricalBurialRecord> eligible = EligibleRecords(task);
            int buried = eligible.Count(record => record.hasCompletedBurial);
            if (buried > 0) UnlockAchievement(instance, task, "HRS_Burial_First");
            if (buried >= 10) UnlockAchievement(instance, task, "HRS_Burial_LastDignity");
            List<string> buriedSides = eligible.Where(record => record.hasCompletedBurial).Select(record => record.originalBattleSideId)
                .Where(id => !id.NullOrEmpty()).Distinct().ToList();
            if (buriedSides.Count >= 2) UnlockAchievement(instance, task, "HRS_Burial_NoSides");
            if (buried >= 30) UnlockAchievement(instance, task, "HRS_Burial_UnknownHeroes");
            if (final && task.allEligibleDeadBuried) UnlockAchievement(instance, task, "HRS_Burial_CalmBattlefield");
            int successfulRescues = SuccessfulRescueCount(instance);
            if (successfulRescues > 0 && buried > 0)
                UnlockAchievement(instance, task, "HRS_Burial_LifeAndDead");
            if (RescuedBattleSideCount(instance) >= 2 && buriedSides.Count >= 2)
                UnlockAchievement(instance, task, "HRS_Burial_MercyAcrossSides");
        }

        private static List<string> TaskAchievementIds(HistoricalBurialTask task, HistoricalBurialDef def, HistoricalBurialTaskState finalState)
        {
            List<string> ids = new List<string>();
            if (!def.enableBurialAchievements || RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialAchievements == false) return ids;
            List<HistoricalBurialRecord> eligible = EligibleRecords(task);
            int buried = eligible.Count(record => record.hasCompletedBurial);
            if (buried > 0) ids.Add("HRS_Burial_First");
            if (buried >= 10) ids.Add("HRS_Burial_LastDignity");
            if (eligible.Where(record => record.hasCompletedBurial).Select(record => record.originalBattleSideId)
                .Where(id => !id.NullOrEmpty()).Distinct().Count() >= 2) ids.Add("HRS_Burial_NoSides");
            if (buried >= 30) ids.Add("HRS_Burial_UnknownHeroes");
            if (finalState == HistoricalBurialTaskState.Completed && task.allEligibleDeadBuried)
                ids.Add("HRS_Burial_CalmBattlefield");
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetEvent(task.historicalEventId);
            if (SuccessfulRescueCount(instance) > 0 && buried > 0) ids.Add("HRS_Burial_LifeAndDead");
            if (RescuedBattleSideCount(instance) >= 2 && eligible.Where(record => record.hasCompletedBurial)
                .Select(record => record.originalBattleSideId).Where(id => !id.NullOrEmpty()).Distinct().Count() >= 2)
                ids.Add("HRS_Burial_MercyAcrossSides");
            return ids;
        }

        private static int SuccessfulRescueCount(HistoricalEventInstance instance) =>
            instance?.humanitarianRelief?.patients?.Count(patient => patient?.state == HistoricalReliefPatientState.Evacuated
                && patient.receivedPlayerTreatment) ?? instance?.humanitarianRelief?.report?.successfullyEvacuatedPatients ?? 0;

        private static int RescuedBattleSideCount(HistoricalEventInstance instance) =>
            (instance?.humanitarianRelief?.patients ?? new List<HistoricalReliefPatientRecord>())
                .Where(patient => patient?.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment)
                .Select(patient => patient.originalBattleSideId).Where(id => !id.NullOrEmpty()).Distinct().Count();

        private static List<HistoricalBurialRecord> EligibleRecords(HistoricalBurialTask task) =>
            (task?.burialRecords ?? new List<HistoricalBurialRecord>()).Where(record => record.eligibleForBurialContribution).ToList();

        private static void UnlockAchievement(HistoricalEventInstance instance, HistoricalBurialTask task, string defName)
        {
            HumanitarianAchievementDef def = DefDatabase<HumanitarianAchievementDef>.GetNamedSilentFail(defName);
            if (def == null) return;
            WorldComponent_HumanitarianLegacy.Current?.UnlockBurialAchievement(def, task, instance);
        }

        private static void ApplyBestMood(HistoricalEventInstance instance, HistoricalBurialTask task, bool final, HistoricalBurialDef def)
        {
            if (!def.enableBurialMoodRewards || RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialMoodRewards == false) return;
            int buried = task.burialRecords.Count(record => record.hasCompletedBurial);
            bool cross = task.burialRecords.Where(record => record.hasCompletedBurial).Select(record => record.originalBattleSideId)
                .Where(id => !id.NullOrEmpty()).Distinct().Count() >= 2;
            int rank = buried >= 10 ? 2 : 1;
            if (cross) rank = 3;
            if (final && task.allEligibleDeadBuried && task.burialRecords.Count > 0) rank = 4;
            HistoricalReliefReport relief = instance.humanitarianRelief?.report;
            if (final && relief?.finalState != HistoricalReliefState.Active && relief?.successfullyEvacuatedPatients >= 10 && buried >= 10)
                rank = 5;
            foreach (HistoricalBurialContributorSummary contributor in task.contributors)
            {
                Pawn pawn = FindPawn(contributor.colonistPersistentId);
                ApplyThought(task.burialTaskId, pawn, rank);
            }
            if (rank == 5)
            {
                foreach (HistoricalReliefPatientRecord patient in instance.humanitarianRelief?.patients ?? new List<HistoricalReliefPatientRecord>())
                    foreach (HistoricalReliefDoctorTreatmentRecord doctor in (patient?.doctorTreatmentRecords ?? new List<HistoricalReliefDoctorTreatmentRecord>())
                        .Where(record => record?.effectiveTreatments > 0))
                        ApplyThought(task.burialTaskId, doctor?.doctor, rank);
            }
        }

        private static void ApplyThought(string taskId, Pawn pawn, int rank)
        {
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (legacy == null || pawn == null || pawn.Dead || pawn.Destroyed || pawn.Faction?.IsPlayer != true
                || pawn.needs?.mood?.thoughts?.memories == null) return;
            string id = pawn.GetUniqueLoadID();
            string key = "BurialThought:" + taskId + ":" + id + ":" + rank;
            if (legacy.HasBurialMood(taskId, id, rank)) return;
            string defName = rank switch
            {
                5 => "HRS_Burial_LifeAndDeathMood",
                4 => "HRS_Burial_BattlefieldCalmMood",
                3 => "HRS_Burial_NoSidesMood",
                2 => "HRS_Burial_RespectTheDeadMood",
                _ => "HRS_Burial_RestInPeaceMood"
            };
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(defName);
            if (def == null) { Log.Error("[RimHistory] Missing burial ThoughtDef " + defName + "."); return; }
            List<Thought_Memory> existing = pawn.needs.mood.thoughts.memories.Memories
                .Where(memory => HistoricalGratitudeService.IsHumanitarianThought(memory?.def?.defName)).ToList();
            int existingRank = existing.Select(memory => HistoricalGratitudeService.HumanitarianThoughtRank(memory.def.defName)).DefaultIfEmpty(0).Max();
            if (existingRank <= rank)
            {
                foreach (Thought_Memory memory in existing) pawn.needs.mood.thoughts.memories.RemoveMemory(memory);
                Thought_Memory thought = ThoughtMaker.MakeThought(def) as Thought_Memory;
                if (thought != null) pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
            }
            legacy.MarkBurialMood(taskId, id, rank);
        }

        private static void SendStartLetter(HistoricalEventInstance instance, HistoricalBurialTask task, HistoricalBurialDef def)
        {
            if (task.startLetterSent) return;
            task.startLetterSent = true;
            string eventName = instance.Definition?.label ?? instance.eventId;
            string body = eventName + "已经结束。战场上留下了" + EligibleRecords(task).Count
                + "具符合安葬条件的历史士兵遗体。你的殖民者可以选择安葬他们。普通坟墓或石棺都足以给予逝者最后的安息。";
            ChoiceLetter letter = LetterMaker.MakeLetter(def.taskLabel ?? "逝者的安息", body,
                LetterDefOf.NeutralEvent, (Faction)null, (Quest)null);
            if (letter != null) Find.LetterStack?.ReceiveLetter(letter);
        }

        private static void SendCompletionLetter(HistoricalEventInstance instance, HistoricalBurialTask task, HistoricalBurialReport report)
        {
            task.completionLetterSent = true;
            bool complete = report.allEligibleDeadBuried && report.finalState == HistoricalBurialTaskState.Completed;
            string title = complete ? "战场归于宁静" : "战后安葬记录";
            string eventName = instance.Definition?.label ?? instance.eventId;
            string body = eventName + "的战后安葬活动已经结束。共登记" + report.totalEligibleCorpses + "具历史士兵遗体，其中"
                + report.successfullyBuried + "具完成正式安葬。";
            if (report.destroyedWithoutBurial + report.unavailableWithoutBurial + report.unresolvedAtClosure > 0)
                body += "另有" + (report.destroyedWithoutBurial + report.unavailableWithoutBurial + report.unresolvedAtClosure)
                    + "具遗体未能完成正式安葬。";
            body += "已经完成的安葬贡献将永久保存在殖民地的历史档案中。";
            ChoiceLetter letter = LetterMaker.MakeLetter(title, body, LetterDefOf.NeutralEvent, (Faction)null, (Quest)null);
            if (letter != null) Find.LetterStack?.ReceiveLetter(letter);
        }

        private static HistoricalEventInstance FindInstance(Pawn pawn) => pawn == null ? null
            : HistoricalEventManager.Current?.AllInstances.FirstOrDefault(instance =>
                instance?.historicalBattleParticipants?.Any(participant => participant?.pawn == pawn) == true);

        private static Pawn FindPawn(string id) => Find.WorldPawns?.AllPawnsAliveOrDead?.FirstOrDefault(pawn => pawn?.GetUniqueLoadID() == id)
            ?? Find.Maps?.SelectMany(map => map.mapPawns?.AllPawnsSpawned ?? new List<Pawn>()).FirstOrDefault(pawn => pawn?.GetUniqueLoadID() == id);

        private static Map MapFor(int tile, bool currentFallback) => Find.Maps?.FirstOrDefault(map => map?.Tile.Valid == true && (int)map.Tile == tile)
            ?? (currentFallback ? Find.CurrentMap : null);

        private static bool Enabled(HistoricalBurialDef def) => def?.enabled == true
            && RimHistory.RimHistoryMod.CurrentSettings?.EnableHistoricalBurial != false;

        private static void AddContributor(HistoricalBurialTask task, Pawn pawn)
        {
            if (task == null || pawn == null) return;
            AddContributor(task, pawn.GetUniqueLoadID(), PawnName(pawn));
        }

        private static void AddContributor(HistoricalBurialTask task, string id, string name)
        {
            if (task == null || id.NullOrEmpty()) return;
            HistoricalBurialContributorSummary contributor = task.contributors.FirstOrDefault(item => item.colonistPersistentId == id);
            if (contributor == null)
                task.contributors.Add(new HistoricalBurialContributorSummary { colonistPersistentId = id, nameSnapshot = name.NullOrEmpty() ? id : name, burialCount = 1 });
            else contributor.burialCount++;
        }

        private static void ReconcileKnownBurialContributors(HistoricalEventInstance instance, HistoricalBurialTask task, HistoricalBurialDef def)
        {
            if (instance == null || task == null) return;
            foreach (HistoricalBurialRecord record in task.burialRecords.Where(item => item != null && item.hasCompletedBurial))
            {
                HistoricalBattleParticipantRecord participant = instance.historicalBattleParticipants?.FirstOrDefault(item =>
                    item?.pawn?.GetUniqueLoadID() == record.historicalParticipantId);
                if (record.firstBurialContributorId.NullOrEmpty() && participant != null
                    && !participant.firstBurialContributorId.NullOrEmpty())
                {
                    record.firstBurialContributorId = participant.firstBurialContributorId;
                    record.firstBurialContributorName = participant.firstBurialContributorName;
                    if (record.firstBurialTick < 0) record.firstBurialTick = participant.firstBurialTick;
                    if (record.firstBurialType.NullOrEmpty()) record.firstBurialType = participant.firstBurialType;
                    if (record.burialContainerDefName.NullOrEmpty()) record.burialContainerDefName = participant.burialContainerDefName;
                    if (record.burialContainerPersistentId.NullOrEmpty()) record.burialContainerPersistentId = participant.burialContainerPersistentId;
                }
                if (!record.eligibleForBurialContribution || record.firstBurialContributorId.NullOrEmpty()) continue;
                if (!record.hasGrantedBurialContribution)
                {
                    record.hasGrantedBurialContribution = true;
                    AddContributor(task, record.firstBurialContributorId, record.firstBurialContributorName);
                    WorldComponent_HumanitarianLegacy.Current?.RegisterHistoricalBurial(instance, task, record,
                        HumanitarianContributionType.HistoricalSoldierBuried, def?.reputationPerBurial ?? 0);
                }
            }

            task.contributors = task.burialRecords
                .Where(record => record?.hasGrantedBurialContribution == true && !record.firstBurialContributorId.NullOrEmpty())
                .GroupBy(record => record.firstBurialContributorId)
                .Select(group => new HistoricalBurialContributorSummary
                {
                    colonistPersistentId = group.Key,
                    nameSnapshot = group.Select(record => record.firstBurialContributorName).FirstOrDefault(name => !name.NullOrEmpty()) ?? group.Key,
                    burialCount = group.Count()
                }).ToList();
            if (task.report != null)
                task.report.contributorSummaries = task.contributors.Select(item => new HistoricalBurialContributorSummary
                {
                    colonistPersistentId = item.colonistPersistentId,
                    nameSnapshot = item.nameSnapshot,
                    burialCount = item.burialCount
                }).ToList();
        }

        private static string PawnName(Pawn pawn) => pawn?.Name?.ToStringShort ?? pawn?.LabelShortCap ?? "殖民者";
    }

    [HarmonyPatch(typeof(Building_Grave), "Notify_HauledTo", new[] { typeof(Pawn), typeof(Thing), typeof(int) })]
    internal static class HistoricalBurialGraveCompletedPatch
    {
        private static void Postfix(Building_Grave __instance, Pawn hauler, Thing thing) =>
            HistoricalBurialUtility.NotifyBurialCompleted(__instance, hauler, thing);
    }

    [HarmonyPatch(typeof(Building_Sarcophagus), "Notify_HauledTo", new[] { typeof(Pawn), typeof(Thing), typeof(int) })]
    internal static class HistoricalBurialSarcophagusCompletedPatch
    {
        private static void Postfix(Building_Sarcophagus __instance, Pawn hauler, Thing thing) =>
            HistoricalBurialUtility.NotifyBurialCompleted(__instance, hauler, thing);
    }

    [HarmonyPatch(typeof(Corpse), "Destroy", new[] { typeof(DestroyMode) })]
    internal static class HistoricalBurialCorpseDestroyedPatch
    {
        private static void Postfix(Corpse __instance) => HistoricalBurialUtility.NotifyCorpseDestroyed(__instance);
    }

    internal static class HistoricalBurialDebugActions
    {
        [DebugAction("HRS", "Inspect selected historical corpse burial")]
        public static void InspectSelectedCorpse()
        {
            Corpse corpse = Find.Selector?.SelectedObjects?.OfType<Corpse>().FirstOrDefault();
            Log.Message("[RimHistory] " + HistoricalBurialUtility.Inspect(corpse));
        }
        [DebugAction("HRS", "Validate historical burial tasks")]
        public static void ValidateTasks() => HistoricalBurialUtility.ValidateAll(false);
        [DebugAction("HRS", "Repair historical burial task status")]
        public static void RepairTasks() => HistoricalBurialUtility.ValidateAll(true);
        [DebugAction("HRS", "Preview historical burial task (no save or rewards)")]
        public static void PreviewTask() => Find.WindowStack.Add(new Dialog_HistoricalBurialPreview());
    }

    internal sealed class Dialog_HistoricalBurialPreview : Window
    {
        public Dialog_HistoricalBurialPreview()
        {
            doCloseButton = true;
            absorbInputAroundWindow = true;
        }
        public override Vector2 InitialSize => new Vector2(620f, 440f);
        public override void DoWindowContents(Rect inRect)
        {
            Widgets.Label(new Rect(8f, 4f, inRect.width - 16f, 32f), "战后安葬任务预览（纯模拟，不写入存档或发放贡献）");
            string[] rows =
            {
                "周王室士兵 · 第一交战方 · 待安葬",
                "诸侯联军士兵 · 第二交战方 · 搬运中",
                "历史士兵 · 第一交战方 · 临时存放",
                "历史士兵 · 第二交战方 · 已安葬 · 贡献者：殖民者甲",
                "历史士兵 · 第一交战方 · 已销毁",
                "历史伤员 · 第二交战方 · 救援期间新增遗体"
            };
            float y = 42f;
            foreach (string row in rows)
            {
                Widgets.DrawMenuSection(new Rect(8f, y, inRect.width - 16f, 40f));
                Widgets.Label(new Rect(18f, y + 8f, inRect.width - 36f, 24f), row);
                y += 46f;
            }
            Widgets.Label(new Rect(8f, y + 4f, inRect.width - 16f, 42f),
                "预览中可检查安葬状态、双方统计、贡献者和最终报告布局。关闭窗口不会改动真实任务。");
        }
    }
}
