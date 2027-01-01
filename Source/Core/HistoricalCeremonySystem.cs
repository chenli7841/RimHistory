using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalCeremonyState { NotStarted, Preparing, Running, Finalizing, Completed, CompletedWithFallback, Interrupted, Aborted }
    public enum HistoricalCeremonyPhaseType
    {
        Initialization, AdvancePartyArrival, GuestArrival, LocalResidentArrival, Assembly,
        FormalOpening, PrincipalArrival, Memorial, FormalDeclaration, Acclamation,
        FormalClosing, SocialReception, Banquet, PrivateAudience, GuestDeparture,
        GuardDeparture, Cleanup, Custom
    }
    public enum HistoricalCeremonyRoleType
    {
        Principal, CeremonyHost, SeniorOfficial, Official, RoyalClanMember, DiplomaticGuest,
        Guest, Guard, Attendant, LocalResident, SpecialGuest, Observer, Custom
    }
    public enum CeremonyParticipantSource { ExistingHistoricalCharacter, GeneratedCeremonyNpc, ExistingVillageResident, ExistingMapPawn, OptionalPlayerColonist }
    public enum CeremonyParticipantState
    {
        Registered, PendingGeneration, Generated, AwaitingArrival, Entering, Present, Preparing,
        Ready, Performing, TemporarilyUnavailable, Released, Departing, Departed, Missing, Cancelled
    }

    public sealed class HistoricalCeremonyPhaseSetting
    {
        public string phaseId;
        public string label;
        public HistoricalCeremonyPhaseType phaseType = HistoricalCeremonyPhaseType.Custom;
        public int offsetMinutes;
        public int durationTicks = 2500;
        public string dialogueGroupId;
        public List<string> activeRoleDefNames = new List<string>();
        public bool isFormalCeremonyPhase;
        public bool isHistoricalCommitPhase;
    }

    public sealed class HistoricalCeremonyDef : Def
    {
        public string eventId;
        public int formalStartHour = 14;
        public int maximumDurationTicks = 30000;
        public bool allowRegisteredVillageResidents = true;
        public bool allowCeremonyWithoutPreparation = true;
        public bool allowCeremonyWithoutPlayerWitness = true;
        public List<HistoricalCeremonyPhaseSetting> phases = new List<HistoricalCeremonyPhaseSetting>();
        public List<string> roleDefNames = new List<string>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            if (formalStartHour < 0 || formalStartHour > 23) yield return "formalStartHour must be between 0 and 23.";
            if (maximumDurationTicks < 1) yield return "maximumDurationTicks must be positive.";
            if (phases == null || phases.Count == 0) yield return "At least one ceremony phase is required.";
            else if (phases.Any(phase => phase == null || string.IsNullOrWhiteSpace(phase.phaseId)))
                yield return "Every ceremony phase requires a phaseId.";
            else if (phases.Select(phase => phase.phaseId).Distinct(StringComparer.Ordinal).Count() != phases.Count)
                yield return "Ceremony phaseId values must be unique.";
        }
    }

    public sealed class HistoricalCeremonyRoleDef : Def
    {
        public string ceremonyDefName;
        public HistoricalCeremonyRoleType roleType = HistoricalCeremonyRoleType.Custom;
        public CeremonyParticipantSource participantSource = CeremonyParticipantSource.GeneratedCeremonyNpc;
        public bool isPrincipal;
        public bool isRequired;
        public int defaultParticipantCount;
        public int minimumParticipantCount;
        public int maximumParticipantCount;
        public string pawnKindDefName;
        public string factionDefName;
        public string historicalCharacterId;
        public string villageId;
        public string arrivalPhaseId;
        public string departurePhaseId;
        public string markerId;
        public bool canLeaveBeforeCeremonyEnds;
        public bool canParticipateInBanquet;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(ceremonyDefName)) yield return "ceremonyDefName is required.";
            if (minimumParticipantCount < 0 || defaultParticipantCount < minimumParticipantCount
                || maximumParticipantCount < defaultParticipantCount)
                yield return "Participant count bounds must satisfy 0 <= minimum <= default <= maximum.";
            if (participantSource == CeremonyParticipantSource.GeneratedCeremonyNpc && string.IsNullOrWhiteSpace(pawnKindDefName))
                yield return "Generated ceremony roles require pawnKindDefName.";
            if (participantSource == CeremonyParticipantSource.ExistingHistoricalCharacter && string.IsNullOrWhiteSpace(historicalCharacterId))
                yield return "Existing historical-character roles require historicalCharacterId.";
        }
    }

    public sealed class HistoricalCeremonyPhaseRecord : IExposable
    {
        public string phaseId;
        public long scheduledStartTick = -1;
        public long actualStartTick = -1;
        public long actualEndTick = -1;
        public string completionReason;
        public bool wasSkipped;
        public bool wasTimedOut;
        public bool usedFallback;
        public int participantCountAtStart;
        public int participantCountAtEnd;
        public List<string> warningCodes = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref phaseId, "phaseId");
            Scribe_Values.Look(ref scheduledStartTick, "scheduledStartTick", -1L);
            Scribe_Values.Look(ref actualStartTick, "actualStartTick", -1L);
            Scribe_Values.Look(ref actualEndTick, "actualEndTick", -1L);
            Scribe_Values.Look(ref completionReason, "completionReason");
            Scribe_Values.Look(ref wasSkipped, "wasSkipped", false);
            Scribe_Values.Look(ref wasTimedOut, "wasTimedOut", false);
            Scribe_Values.Look(ref usedFallback, "usedFallback", false);
            Scribe_Values.Look(ref participantCountAtStart, "participantCountAtStart", 0);
            Scribe_Values.Look(ref participantCountAtEnd, "participantCountAtEnd", 0);
            Scribe_Collections.Look(ref warningCodes, "warningCodes", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) warningCodes = warningCodes ?? new List<string>();
        }
    }

    public sealed class HistoricalCeremonyParticipantRecord : IExposable
    {
        public string participantId;
        public string ceremonyInstanceId;
        public string roleDefName;
        public CeremonyParticipantSource source;
        public string historicalCharacterId;
        public string villageId;
        public string residentId;
        public string householdId;
        public Pawn pawn;
        public string pawnLoadId;
        public CeremonyParticipantState state;
        public string assignedPhaseId;
        public string assignedBehavior;
        public string assignedMarkerId;
        public IntVec3 assignedTargetCell = IntVec3.Invalid;
        public long registeredTick = -1;
        public long generatedTick = -1;
        public long arrivedTick = -1;
        public long readyTick = -1;
        public long departureAuthorizedTick = -1;
        public long departedTick = -1;
        public bool isRequired;
        public bool isTemporaryNpc;
        public bool isPersistentResident;
        public bool isHistoricalCharacter;
        public bool isAvailable = true;
        public string unavailableReason;

        public void ExposeData()
        {
            Scribe_Values.Look(ref participantId, "participantId");
            Scribe_Values.Look(ref ceremonyInstanceId, "ceremonyInstanceId");
            Scribe_Values.Look(ref roleDefName, "roleDefName");
            Scribe_Values.Look(ref source, "source", CeremonyParticipantSource.GeneratedCeremonyNpc);
            Scribe_Values.Look(ref historicalCharacterId, "historicalCharacterId");
            Scribe_Values.Look(ref villageId, "villageId");
            Scribe_Values.Look(ref residentId, "residentId");
            Scribe_Values.Look(ref householdId, "householdId");
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref pawnLoadId, "pawnLoadId");
            Scribe_Values.Look(ref state, "state", CeremonyParticipantState.Registered);
            Scribe_Values.Look(ref assignedPhaseId, "assignedPhaseId");
            Scribe_Values.Look(ref assignedBehavior, "assignedBehavior");
            Scribe_Values.Look(ref assignedMarkerId, "assignedMarkerId");
            Scribe_Values.Look(ref assignedTargetCell, "assignedTargetCell", IntVec3.Invalid);
            Scribe_Values.Look(ref registeredTick, "registeredTick", -1L);
            Scribe_Values.Look(ref generatedTick, "generatedTick", -1L);
            Scribe_Values.Look(ref arrivedTick, "arrivedTick", -1L);
            Scribe_Values.Look(ref readyTick, "readyTick", -1L);
            Scribe_Values.Look(ref departureAuthorizedTick, "departureAuthorizedTick", -1L);
            Scribe_Values.Look(ref departedTick, "departedTick", -1L);
            Scribe_Values.Look(ref isRequired, "isRequired", false);
            Scribe_Values.Look(ref isTemporaryNpc, "isTemporaryNpc", false);
            Scribe_Values.Look(ref isPersistentResident, "isPersistentResident", false);
            Scribe_Values.Look(ref isHistoricalCharacter, "isHistoricalCharacter", false);
            Scribe_Values.Look(ref isAvailable, "isAvailable", true);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
        }
    }

    public sealed class HistoricalCeremonyInstance : IExposable
    {
        public string ceremonyInstanceId;
        public string historicalEventInstanceId;
        public string ceremonyDefName;
        public int historicalSiteId = -1;
        public int mapUniqueId = -1;
        public HistoricalCeremonyState state;
        public string currentPhaseId;
        public int currentPhaseIndex;
        public long scheduledFormalStartTick = -1;
        public long actualCeremonyStartTick = -1;
        public long currentPhaseEnteredTick = -1;
        public long currentPhaseDeadlineTick = -1;
        public long actualFormalOpeningTick = -1;
        public long actualFormalClosingTick = -1;
        public long actualCeremonyCompletedTick = -1;
        public bool historicalOutcomeCommitted;
        public bool formalCeremonyCompleted;
        public bool banquetPhaseCompleted;
        public bool departureStarted;
        public bool cleanupCompleted;
        public int schemaVersion = 1;
        public List<HistoricalCeremonyParticipantRecord> participants = new List<HistoricalCeremonyParticipantRecord>();
        public List<HistoricalCeremonyPhaseRecord> completedPhases = new List<HistoricalCeremonyPhaseRecord>();
        public List<string> processedEventIds = new List<string>();
        public List<string> fallbackReasons = new List<string>();

        public int PlannedParticipantCount => participants?.Count ?? 0;
        public int ArrivedParticipantCount => participants?.Count(record => record?.state == CeremonyParticipantState.Present
            || record?.state == CeremonyParticipantState.Preparing || record?.state == CeremonyParticipantState.Ready
            || record?.state == CeremonyParticipantState.Performing) ?? 0;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ceremonyInstanceId, "ceremonyInstanceId");
            Scribe_Values.Look(ref historicalEventInstanceId, "historicalEventInstanceId");
            Scribe_Values.Look(ref ceremonyDefName, "ceremonyDefName");
            Scribe_Values.Look(ref historicalSiteId, "historicalSiteId", -1);
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1);
            Scribe_Values.Look(ref state, "state", HistoricalCeremonyState.NotStarted);
            Scribe_Values.Look(ref currentPhaseId, "currentPhaseId");
            Scribe_Values.Look(ref currentPhaseIndex, "currentPhaseIndex", 0);
            Scribe_Values.Look(ref scheduledFormalStartTick, "scheduledFormalStartTick", -1L);
            Scribe_Values.Look(ref actualCeremonyStartTick, "actualCeremonyStartTick", -1L);
            Scribe_Values.Look(ref currentPhaseEnteredTick, "currentPhaseEnteredTick", -1L);
            Scribe_Values.Look(ref currentPhaseDeadlineTick, "currentPhaseDeadlineTick", -1L);
            Scribe_Values.Look(ref actualFormalOpeningTick, "actualFormalOpeningTick", -1L);
            Scribe_Values.Look(ref actualFormalClosingTick, "actualFormalClosingTick", -1L);
            Scribe_Values.Look(ref actualCeremonyCompletedTick, "actualCeremonyCompletedTick", -1L);
            Scribe_Values.Look(ref historicalOutcomeCommitted, "historicalOutcomeCommitted", false);
            Scribe_Values.Look(ref formalCeremonyCompleted, "formalCeremonyCompleted", false);
            Scribe_Values.Look(ref banquetPhaseCompleted, "banquetPhaseCompleted", false);
            Scribe_Values.Look(ref departureStarted, "departureStarted", false);
            Scribe_Values.Look(ref cleanupCompleted, "cleanupCompleted", false);
            Scribe_Values.Look(ref schemaVersion, "schemaVersion", 1);
            Scribe_Collections.Look(ref participants, "participants", LookMode.Deep);
            Scribe_Collections.Look(ref completedPhases, "completedPhases", LookMode.Deep);
            Scribe_Collections.Look(ref processedEventIds, "processedEventIds", LookMode.Value);
            Scribe_Collections.Look(ref fallbackReasons, "fallbackReasons", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                participants = (participants ?? new List<HistoricalCeremonyParticipantRecord>())
                    .Where(record => record != null).ToList();
                completedPhases = (completedPhases ?? new List<HistoricalCeremonyPhaseRecord>())
                    .Where(record => record != null).ToList();
                processedEventIds = processedEventIds ?? new List<string>();
                fallbackReasons = fallbackReasons ?? new List<string>();
            }
        }
    }

    public static class HistoricalCeremonyRuntimeService
    {
        public static HistoricalCeremonyInstance EnsureInstance(HistoricalEventInstance historicalEvent,
            HistoricalCeremonyDef definition, Map map, long scheduledFormalStartTick)
        {
            if (historicalEvent == null || definition == null) return null;
            HistoricalCeremonyInstance instance = historicalEvent.ceremony ?? new HistoricalCeremonyInstance();
            historicalEvent.ceremony = instance;
            if (string.IsNullOrWhiteSpace(instance.ceremonyInstanceId))
                instance.ceremonyInstanceId = historicalEvent.eventId + ":" + definition.defName;
            instance.historicalEventInstanceId = historicalEvent.eventId;
            instance.ceremonyDefName = definition.defName;
            instance.historicalSiteId = historicalEvent.targetTileId;
            instance.mapUniqueId = map?.uniqueID ?? -1;
            if (instance.scheduledFormalStartTick < 0) instance.scheduledFormalStartTick = scheduledFormalStartTick;
            return instance;
        }

        public static void EnterPhase(HistoricalCeremonyInstance instance, HistoricalCeremonyDef definition,
            string phaseId, long now, int participantCount)
        {
            if (instance == null || definition == null || string.IsNullOrWhiteSpace(phaseId)
                || instance.currentPhaseId == phaseId) return;
            if (!string.IsNullOrWhiteSpace(instance.currentPhaseId))
            {
                HistoricalCeremonyPhaseRecord previous = instance.completedPhases.LastOrDefault();
                if (previous == null || previous.phaseId != instance.currentPhaseId)
                {
                    previous = new HistoricalCeremonyPhaseRecord
                    {
                        phaseId = instance.currentPhaseId,
                        actualStartTick = instance.currentPhaseEnteredTick,
                        actualEndTick = now,
                        participantCountAtEnd = participantCount,
                        completionReason = "Phase transition"
                    };
                    instance.completedPhases.Add(previous);
                }
            }
            HistoricalCeremonyPhaseSetting phase = definition.phases?.FirstOrDefault(item => item?.phaseId == phaseId);
            instance.currentPhaseId = phaseId;
            instance.currentPhaseEnteredTick = now;
            instance.currentPhaseDeadlineTick = phase == null || phase.durationTicks < 0
                ? -1 : now + phase.durationTicks;
            if (phase?.phaseType == HistoricalCeremonyPhaseType.FormalOpening) instance.actualFormalOpeningTick = now;
            if (phase?.phaseType == HistoricalCeremonyPhaseType.FormalClosing) instance.actualFormalClosingTick = now;
            if (instance.actualCeremonyStartTick < 0) instance.actualCeremonyStartTick = now;
            instance.state = phase?.phaseType == HistoricalCeremonyPhaseType.Cleanup
                ? HistoricalCeremonyState.Finalizing : HistoricalCeremonyState.Running;
        }
    }
}
