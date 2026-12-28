using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public enum HistoricalReliefState { Pending, Initializing, Active, Completed, Closed, Aborted }
    public enum HistoricalReliefPatientState
    {
        AwaitingRescue, BeingRescued, ReceivingTreatment, Recovering,
        ReadyToDepart, Departing, Evacuated, Deceased, Withdrawn
    }

    public sealed class HistoricalReliefDef : Def
    {
        public bool enabled = true;
        public bool includeDownedSoldiers = true;
        public bool includeSeriouslyInjuredSoldiers = true;
        public bool allowRescue = true;
        public bool allowMedicalTreatment = true;
        public bool allowFeeding = true;
        public bool preventCombatReentry = true;
        public bool preventRecruitment = true;
        public bool suppressHistoricalCorpseThoughts = true;
        public bool suppressHistoricalStrangerDeathThoughts = true;
        public bool retainBattlefieldMap = true;
        public bool preserveEnvironmentalProtection = true;
        public bool freezeFoodNeed;
        public bool freezeRestNeed;
        public int stableBeforeDepartureTicks = 2500;
        public string taskLabel = "战火之后的仁慈";
        public string taskDescription = "战争已经结束，但战场上仍有许多尚未死亡的伤员。\n他们来自不同的国家，曾经彼此为敌，如今却同样需要医治。\n你无法改变这场战争的结果，但仍然可以帮助那些活下来的人。";
        public string detailTemplateId;
        public float criticalBleedRate = 0.25f;
        public float urgentBleedRate = 0.08f;
        public bool showMedicalResources = true;
        public bool showFactionBreakdown = true;
        public bool showDoctorContributions = true;
        public bool showCriticalPatientAlert = true;
        public bool showReliefCompletionLetter = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (stableBeforeDepartureTicks < 0)
                yield return "stableBeforeDepartureTicks cannot be negative.";
        }
    }

    public sealed class HistoricalBattleParticipantRecord : IExposable
    {
        public Pawn pawn;
        public Faction originalFaction;
        public bool eligibleForRelief = true;
        public bool eligibleForCorpseThoughtProtection = true;
        public bool eligibleForStrangerDeathThoughtProtection = true;
        public bool playerResponsibleForDeath;
        public bool hasDied;
        public int deathTick = -1;
        public bool allowRemainsRecovery;
        public string historicalCharacterId;
        public string historicalEventId;
        public string originalHistoricalStateId;
        public string originalBattleSideId;
        public bool importantHistoricalPerson;
        public bool eligibleForCeremonialBurial;
        public string burialRank;
        public string burialProfileId;
        public bool actualDeathNoticeSent;
        public string historicalDisplayName;
        public string historicalLabelPolicy;
        public string historicalLabelRank;
        public UnityEngine.Color historicalLabelColor = UnityEngine.Color.white;
        public bool hasHistoricalLabelColor;
        public bool burialCorpseObserved;
        public bool burialCorpseDestroyed;
        public string burialCorpseThingId;
        public bool hasCompletedBurial;
        public int firstBurialTick = -1;
        public string firstBurialContributorId;
        public string firstBurialContributorName;
        public string firstBurialType;
        public string burialContainerDefName;
        public string burialContainerPersistentId;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref originalFaction, "originalFaction");
            Scribe_Values.Look(ref eligibleForRelief, "eligibleForRelief", true);
            Scribe_Values.Look(ref eligibleForCorpseThoughtProtection, "eligibleForCorpseThoughtProtection", true);
            Scribe_Values.Look(ref eligibleForStrangerDeathThoughtProtection, "eligibleForStrangerDeathThoughtProtection", true);
            Scribe_Values.Look(ref playerResponsibleForDeath, "playerResponsibleForDeath", false);
            Scribe_Values.Look(ref hasDied, "hasDied", false);
            Scribe_Values.Look(ref deathTick, "deathTick", -1);
            Scribe_Values.Look(ref allowRemainsRecovery, "allowRemainsRecovery", false);
            Scribe_Values.Look(ref historicalCharacterId, "historicalCharacterId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref originalHistoricalStateId, "originalHistoricalStateId");
            Scribe_Values.Look(ref originalBattleSideId, "originalBattleSideId");
            Scribe_Values.Look(ref importantHistoricalPerson, "importantHistoricalPerson", false);
            Scribe_Values.Look(ref eligibleForCeremonialBurial, "eligibleForCeremonialBurial", false);
            Scribe_Values.Look(ref burialRank, "burialRank");
            Scribe_Values.Look(ref burialProfileId, "burialProfileId");
            Scribe_Values.Look(ref actualDeathNoticeSent, "actualDeathNoticeSent", false);
            Scribe_Values.Look(ref historicalDisplayName, "historicalDisplayName");
            Scribe_Values.Look(ref historicalLabelPolicy, "historicalLabelPolicy");
            Scribe_Values.Look(ref historicalLabelRank, "historicalLabelRank");
            Scribe_Values.Look(ref historicalLabelColor, "historicalLabelColor", UnityEngine.Color.white);
            Scribe_Values.Look(ref hasHistoricalLabelColor, "hasHistoricalLabelColor", false);
            Scribe_Values.Look(ref burialCorpseObserved, "burialCorpseObserved", false);
            Scribe_Values.Look(ref burialCorpseDestroyed, "burialCorpseDestroyed", false);
            Scribe_Values.Look(ref burialCorpseThingId, "burialCorpseThingId");
            Scribe_Values.Look(ref hasCompletedBurial, "hasCompletedBurial", false);
            Scribe_Values.Look(ref firstBurialTick, "firstBurialTick", -1);
            Scribe_Values.Look(ref firstBurialContributorId, "firstBurialContributorId");
            Scribe_Values.Look(ref firstBurialContributorName, "firstBurialContributorName");
            Scribe_Values.Look(ref firstBurialType, "firstBurialType");
            Scribe_Values.Look(ref burialContainerDefName, "burialContainerDefName");
            Scribe_Values.Look(ref burialContainerPersistentId, "burialContainerPersistentId");
        }
    }

    public sealed class HistoricalBurialIdentity
    {
        public string historicalCharacterId;
        public string historicalEventId;
        public string originalHistoricalStateId;
        public bool isImportantHistoricalPerson;
        public bool eligibleForCeremonialBurial;
        public string burialRank;
        public string burialProfileId;
        public bool pawnActuallyDied;
    }

    public sealed class HistoricalReliefPatientRecord : IExposable
    {
        public Pawn pawn;
        public Faction originalFaction;
        public string patientPersistentId;
        public string historicalStateId;
        public string originalBattleSideId;
        public string militaryRoleNameSnapshot;
        public string personalNameSnapshot;
        public float biologicalAgeSnapshot;
        public bool hasBiologicalAgeSnapshot;
        public bool gratitudeEligibilityProcessed;
        public bool gratitudeSelected;
        public bool gratitudeSkippedByLimit;
        public bool gratitudeSkippedByInterval;
        public bool gratitudeStoryCreated;
        public bool gratitudeLetterAttempted;
        public bool gratitudeLetterSent;
        public string gratitudeStoryId;
        public HistoricalReliefPatientState state = HistoricalReliefPatientState.AwaitingRescue;
        public bool receivedPlayerTreatment;
        public Pawn firstTreatmentDoctor;
        public List<Pawn> treatmentDoctors = new List<Pawn>();
        public List<HistoricalReliefDoctorTreatmentRecord> doctorTreatmentRecords = new List<HistoricalReliefDoctorTreatmentRecord>();
        public int effectiveTreatmentCount;
        public int firstTreatmentTick = -1;
        public int lastTreatmentTick = -1;
        public bool successfullyEvacuated;
        public int stableSinceTick = -1;
        public int lastDepartureAttemptTick = -1;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref originalFaction, "originalFaction");
            Scribe_Values.Look(ref patientPersistentId, "patientPersistentId");
            Scribe_Values.Look(ref historicalStateId, "historicalStateId");
            Scribe_Values.Look(ref originalBattleSideId, "originalBattleSideId");
            Scribe_Values.Look(ref militaryRoleNameSnapshot, "militaryRoleNameSnapshot");
            Scribe_Values.Look(ref personalNameSnapshot, "personalNameSnapshot");
            Scribe_Values.Look(ref biologicalAgeSnapshot, "biologicalAgeSnapshot", 0f);
            Scribe_Values.Look(ref hasBiologicalAgeSnapshot, "hasBiologicalAgeSnapshot", false);
            Scribe_Values.Look(ref gratitudeEligibilityProcessed, "gratitudeEligibilityProcessed", false);
            Scribe_Values.Look(ref gratitudeSelected, "gratitudeSelected", false);
            Scribe_Values.Look(ref gratitudeSkippedByLimit, "gratitudeSkippedByLimit", false);
            Scribe_Values.Look(ref gratitudeSkippedByInterval, "gratitudeSkippedByInterval", false);
            Scribe_Values.Look(ref gratitudeStoryCreated, "gratitudeStoryCreated", false);
            Scribe_Values.Look(ref gratitudeLetterAttempted, "gratitudeLetterAttempted", false);
            Scribe_Values.Look(ref gratitudeLetterSent, "gratitudeLetterSent", false);
            Scribe_Values.Look(ref gratitudeStoryId, "gratitudeStoryId");
            Scribe_Values.Look(ref state, "state", HistoricalReliefPatientState.AwaitingRescue);
            Scribe_Values.Look(ref receivedPlayerTreatment, "receivedPlayerTreatment", false);
            Scribe_References.Look(ref firstTreatmentDoctor, "firstTreatmentDoctor");
            Scribe_Collections.Look(ref treatmentDoctors, "treatmentDoctors", LookMode.Reference);
            Scribe_Collections.Look(ref doctorTreatmentRecords, "doctorTreatmentRecords", LookMode.Deep);
            Scribe_Values.Look(ref effectiveTreatmentCount, "effectiveTreatmentCount", 0);
            Scribe_Values.Look(ref firstTreatmentTick, "firstTreatmentTick", -1);
            Scribe_Values.Look(ref lastTreatmentTick, "lastTreatmentTick", -1);
            Scribe_Values.Look(ref successfullyEvacuated, "successfullyEvacuated", false);
            Scribe_Values.Look(ref stableSinceTick, "stableSinceTick", -1);
            Scribe_Values.Look(ref lastDepartureAttemptTick, "lastDepartureAttemptTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                treatmentDoctors = treatmentDoctors ?? new List<Pawn>();
                doctorTreatmentRecords = doctorTreatmentRecords ?? new List<HistoricalReliefDoctorTreatmentRecord>();
            }
        }
    }

    public sealed class HistoricalReliefDoctorTreatmentRecord : IExposable
    {
        public Pawn doctor;
        public string doctorPersistentId;
        public string doctorNameSnapshot;
        public int effectiveTreatments;
        public void ExposeData()
        {
            Scribe_References.Look(ref doctor, "doctor");
            Scribe_Values.Look(ref doctorPersistentId, "doctorPersistentId");
            Scribe_Values.Look(ref doctorNameSnapshot, "doctorNameSnapshot");
            Scribe_Values.Look(ref effectiveTreatments, "effectiveTreatments", 0);
        }
    }

    public sealed class HistoricalReliefInstance : IExposable
    {
        public string reliefId;
        public string eventId;
        public int targetTileId = -1;
        public HistoricalReliefState state = HistoricalReliefState.Pending;
        public int startTick = -1;
        public int endTick = -1;
        public bool startNoticeSent;
        public bool completionNoticeSent;
        public bool criticalNoticeSent;
        public bool firstEvacuationNoticeSent;
        public int initialEligiblePatients;
        public int patientsTendedByPlayer;
        public int patientsSuccessfullyEvacuated;
        public int patientsDeceased;
        public int patientsWithdrawn;
        public int medicineConsumed;
        public int gratitudeLettersSent;
        public int lastGratitudeLetterTick = -1;
        public HistoricalReliefReport report;
        public List<HistoricalReliefPatientRecord> patients = new List<HistoricalReliefPatientRecord>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref reliefId, "reliefId");
            Scribe_Values.Look(ref eventId, "eventId");
            Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_Values.Look(ref state, "state", HistoricalReliefState.Pending);
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref endTick, "endTick", -1);
            Scribe_Values.Look(ref startNoticeSent, "startNoticeSent", false);
            Scribe_Values.Look(ref completionNoticeSent, "completionNoticeSent", false);
            Scribe_Values.Look(ref criticalNoticeSent, "criticalNoticeSent", false);
            Scribe_Values.Look(ref firstEvacuationNoticeSent, "firstEvacuationNoticeSent", false);
            Scribe_Values.Look(ref initialEligiblePatients, "initialEligiblePatients", 0);
            Scribe_Values.Look(ref patientsTendedByPlayer, "patientsTendedByPlayer", 0);
            Scribe_Values.Look(ref patientsSuccessfullyEvacuated, "patientsSuccessfullyEvacuated", 0);
            Scribe_Values.Look(ref patientsDeceased, "patientsDeceased", 0);
            Scribe_Values.Look(ref patientsWithdrawn, "patientsWithdrawn", 0);
            Scribe_Values.Look(ref medicineConsumed, "medicineConsumed", 0);
            Scribe_Values.Look(ref gratitudeLettersSent, "gratitudeLettersSent", 0);
            Scribe_Values.Look(ref lastGratitudeLetterTick, "lastGratitudeLetterTick", -1);
            Scribe_Deep.Look(ref report, "report");
            Scribe_Collections.Look(ref patients, "patients", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                patients = patients ?? new List<HistoricalReliefPatientRecord>();
                patients.RemoveAll(record => record == null || record.pawn == null);
            }
        }
    }

    public sealed class HistoricalReliefReport : IExposable
    {
        public int version = 1;
        public string reliefInstanceId;
        public string historicalEventId;
        public string eventLabel;
        public string historicalDate;
        public string locationLabel;
        public HistoricalReliefState finalState;
        public int startTick = -1;
        public int endTick = -1;
        public int initialPatients;
        public int treatedPatients;
        public int successfullyEvacuatedPatients;
        public int naturallyEvacuatedPatients;
        public int deceasedPatients;
        public int withdrawnPatients;
        public int unresolvedPatients;
        public int participatingColonists;
        public int medicineConsumed;
        public List<HistoricalReliefFactionReport> factions = new List<HistoricalReliefFactionReport>();
        public List<HistoricalReliefDoctorReport> doctors = new List<HistoricalReliefDoctorReport>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref version, "version", 1);
            Scribe_Values.Look(ref reliefInstanceId, "reliefInstanceId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref eventLabel, "eventLabel");
            Scribe_Values.Look(ref historicalDate, "historicalDate");
            Scribe_Values.Look(ref locationLabel, "locationLabel");
            Scribe_Values.Look(ref finalState, "finalState", HistoricalReliefState.Pending);
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref endTick, "endTick", -1);
            Scribe_Values.Look(ref initialPatients, "initialPatients", 0);
            Scribe_Values.Look(ref treatedPatients, "treatedPatients", 0);
            Scribe_Values.Look(ref successfullyEvacuatedPatients, "successfullyEvacuatedPatients", 0);
            Scribe_Values.Look(ref naturallyEvacuatedPatients, "naturallyEvacuatedPatients", 0);
            Scribe_Values.Look(ref deceasedPatients, "deceasedPatients", 0);
            Scribe_Values.Look(ref withdrawnPatients, "withdrawnPatients", 0);
            Scribe_Values.Look(ref unresolvedPatients, "unresolvedPatients", 0);
            Scribe_Values.Look(ref participatingColonists, "participatingColonists", 0);
            Scribe_Values.Look(ref medicineConsumed, "medicineConsumed", 0);
            Scribe_Collections.Look(ref factions, "factions", LookMode.Deep);
            Scribe_Collections.Look(ref doctors, "doctors", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                factions = factions ?? new List<HistoricalReliefFactionReport>();
                doctors = doctors ?? new List<HistoricalReliefDoctorReport>();
            }
        }
    }

    public sealed class HistoricalReliefFactionReport : IExposable
    {
        public Faction originalFaction;
        public string factionLabel;
        public int registered;
        public int treated;
        public int evacuatedAfterTreatment;
        public int naturallyEvacuated;
        public int deceased;
        public int withdrawn;
        public int unresolved;
        public void ExposeData()
        {
            Scribe_References.Look(ref originalFaction, "originalFaction");
            Scribe_Values.Look(ref factionLabel, "factionLabel");
            Scribe_Values.Look(ref registered, "registered", 0);
            Scribe_Values.Look(ref treated, "treated", 0);
            Scribe_Values.Look(ref evacuatedAfterTreatment, "evacuatedAfterTreatment", 0);
            Scribe_Values.Look(ref naturallyEvacuated, "naturallyEvacuated", 0);
            Scribe_Values.Look(ref deceased, "deceased", 0);
            Scribe_Values.Look(ref withdrawn, "withdrawn", 0);
            Scribe_Values.Look(ref unresolved, "unresolved", 0);
        }
    }

    public sealed class HistoricalReliefDoctorReport : IExposable
    {
        public Pawn doctor;
        public string doctorNameSnapshot;
        public int effectiveTreatments;
        public int differentPatients;
        public int treatedPatientsEvacuated;
        public void ExposeData()
        {
            Scribe_References.Look(ref doctor, "doctor");
            Scribe_Values.Look(ref doctorNameSnapshot, "doctorNameSnapshot");
            Scribe_Values.Look(ref effectiveTreatments, "effectiveTreatments", 0);
            Scribe_Values.Look(ref differentPatients, "differentPatients", 0);
            Scribe_Values.Look(ref treatedPatientsEvacuated, "treatedPatientsEvacuated", 0);
        }
    }

    public enum HistoricalReliefUrgency { Critical, Urgent, Stable, Recovering, ReadyToDepart, Terminal }

    public sealed class HistoricalReliefPatientView
    {
        public HistoricalReliefPatientRecord record;
        public HistoricalReliefUrgency urgency;
        public string status;
        public float bleedRate;
        public string injurySummary;
    }

    public sealed class HistoricalReliefViewSnapshot
    {
        public int generatedAtTick;
        public bool mapAvailable;
        public int initialPatientCount;
        public int criticalPatientCount;
        public int urgentPatientCount;
        public int awaitingPatientCount;
        public int beingRescuedPatientCount;
        public int treatingPatientCount;
        public int recoveringPatientCount;
        public int departingPatientCount;
        public int evacuatedPatientCount;
        public int deceasedPatientCount;
        public int withdrawnPatientCount;
        public int unresolvedPatientCount;
        public int doctorsWithWorkEnabled;
        public int availableDoctors;
        public int doctorsTreating;
        public int medicalBeds;
        public int occupiedMedicalBeds;
        public int freeMedicalBeds;
        public Dictionary<string, int> medicineCounts = new Dictionary<string, int>();
        public List<HistoricalReliefPatientView> patients = new List<HistoricalReliefPatientView>();
    }

    /// <summary>Persistent HRS records are attached to the existing event instance and roster.</summary>
    public static class HistoricalReliefUtility
    {
        public static event System.Action<HistoricalReliefReport> ReportFinalized;
        private const int UpdateIntervalTicks = 120;
        private static readonly Dictionary<Pawn, HistoricalBattleParticipantRecord> participantCache =
            new Dictionary<Pawn, HistoricalBattleParticipantRecord>();
        private static readonly Dictionary<Pawn, HistoricalReliefPatientRecord> patientCache =
            new Dictionary<Pawn, HistoricalReliefPatientRecord>();
        private static readonly Dictionary<Pawn, HistoricalReliefInstance> reliefCache =
            new Dictionary<Pawn, HistoricalReliefInstance>();
        private static int lastTick = -1;

        public static void RegisterParticipant(HistoricalEventInstance instance, Pawn pawn,
            string originalHistoricalStateId = null, string originalBattleSideId = null)
        {
            if (instance == null || pawn == null) return;
            instance.historicalBattleParticipants = instance.historicalBattleParticipants
                ?? new List<HistoricalBattleParticipantRecord>();
            HistoricalBattleParticipantRecord record = instance.historicalBattleParticipants
                .FirstOrDefault(item => item?.pawn == pawn);
            if (record == null)
            {
                record = new HistoricalBattleParticipantRecord { pawn = pawn, originalFaction = pawn.Faction };
                instance.historicalBattleParticipants.Add(record);
            }
            HistoricalArmyRuntime runtimeArmy = instance.armies?.FirstOrDefault(army => army != null
                && (army.members?.Contains(pawn) == true || army.reserveMembers?.Contains(pawn) == true
                    || army.secondaryReserveMembers?.Contains(pawn) == true));
            if (runtimeArmy != null && !runtimeArmy.armyId.NullOrEmpty())
                record.originalBattleSideId = instance.eventId + ":" + runtimeArmy.armyId;
            if (!originalBattleSideId.NullOrEmpty()) record.originalBattleSideId = originalBattleSideId;
            HistoricalArmyDef armyDef = runtimeArmy == null ? null
                : DefDatabase<HistoricalArmyDef>.AllDefsListForReading.FirstOrDefault(def =>
                    def.eventId == instance.eventId && def.armyId == runtimeArmy.armyId);
            if (record.originalHistoricalStateId.NullOrEmpty() && armyDef != null
                && !armyDef.originalHistoricalStateId.NullOrEmpty())
                record.originalHistoricalStateId = armyDef.originalHistoricalStateId;
            if (!originalHistoricalStateId.NullOrEmpty()) record.originalHistoricalStateId = originalHistoricalStateId;
            HistoricalCharacterRuntime character = instance.historicalCharacters?
                .FirstOrDefault(item => item?.pawn == pawn);
            HistoricalCharacterDef characterDef = character == null ? null
                : DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.uniqueId == character.uniqueId);
            if (characterDef?.eligibleForHumanitarianRelief == false)
                record.eligibleForRelief = false;
            if (characterDef != null)
            {
                record.historicalCharacterId = characterDef.uniqueId;
                record.allowRemainsRecovery = characterDef.allowRemainsRecovery;
                record.historicalEventId = instance.eventId;
                record.originalHistoricalStateId = characterDef.originalHistoricalStateId;
                record.importantHistoricalPerson = characterDef.isImportantHistoricalPerson;
                record.eligibleForCeremonialBurial = characterDef.eligibleForCeremonialBurial;
                record.burialRank = characterDef.burialRank;
                record.burialProfileId = characterDef.burialProfileId;
                record.historicalDisplayName = characterDef.displayName.NullOrEmpty()
                    ? characterDef.fullName : characterDef.displayName;
                record.historicalLabelPolicy = characterDef.labelPolicy.NullOrEmpty()
                    ? (characterDef.isImportantHistoricalPerson ? "Important" : "Default") : characterDef.labelPolicy;
                record.historicalLabelRank = characterDef.labelRank;
                record.historicalLabelColor = characterDef.labelColor;
                record.hasHistoricalLabelColor = characterDef.hasLabelColor;
            }
            else if (record.historicalDisplayName.NullOrEmpty() && pawn.Name != null)
            {
                record.historicalDisplayName = pawn.Name.ToStringShort;
                if (record.historicalLabelPolicy.NullOrEmpty()) record.historicalLabelPolicy = "Default";
            }
            HistoricalReliefDef reliefDef = instance.Definition?.humanitarianReliefDef;
            if (reliefDef != null)
            {
                record.eligibleForCorpseThoughtProtection = reliefDef.suppressHistoricalCorpseThoughts;
                record.eligibleForStrangerDeathThoughtProtection = reliefDef.suppressHistoricalStrangerDeathThoughts;
            }
            participantCache[pawn] = record;
        }

        public static void SetPresentation(HistoricalEventInstance instance, Pawn pawn, string displayName,
            string policy, string rank = null, UnityEngine.Color? color = null)
        {
            if (instance == null || pawn == null) return;
            RegisterParticipant(instance, pawn);
            HistoricalBattleParticipantRecord record = ParticipantFor(pawn);
            if (record == null) return;
            if (!displayName.NullOrEmpty()) record.historicalDisplayName = displayName;
            if (!policy.NullOrEmpty()) record.historicalLabelPolicy = policy;
            if (!rank.NullOrEmpty()) record.historicalLabelRank = rank;
            if (color.HasValue)
            {
                record.historicalLabelColor = color.Value;
                record.hasHistoricalLabelColor = true;
            }
        }

        public static bool TryGetHistoricalBurialIdentity(Corpse corpse, out HistoricalBurialIdentity identity)
        {
            identity = null;
            Pawn pawn = corpse?.InnerPawn;
            HistoricalBattleParticipantRecord record = ParticipantFor(pawn);
            if (record == null || string.IsNullOrWhiteSpace(record.historicalCharacterId)
                || !record.importantHistoricalPerson) return false;
            identity = new HistoricalBurialIdentity
            {
                historicalCharacterId = record.historicalCharacterId,
                historicalEventId = record.historicalEventId,
                originalHistoricalStateId = record.originalHistoricalStateId,
                isImportantHistoricalPerson = record.importantHistoricalPerson,
                eligibleForCeremonialBurial = record.eligibleForCeremonialBurial,
                burialRank = record.burialRank,
                burialProfileId = record.burialProfileId,
                pawnActuallyDied = record.hasDied
            };
            return true;
        }

        public static HistoricalBattleParticipantRecord ParticipantFor(Pawn pawn)
        {
            if (pawn == null) return null;
            if (participantCache.TryGetValue(pawn, out HistoricalBattleParticipantRecord cached)) return cached;
            HistoricalBattleParticipantRecord record = HistoricalEventManager.Current?.AllInstances
                .SelectMany(instance => instance?.historicalBattleParticipants
                    ?? new List<HistoricalBattleParticipantRecord>())
                .FirstOrDefault(item => item?.pawn == pawn);
            if (record != null) participantCache[pawn] = record;
            return record;
        }

        public static bool TryGetCachedParticipant(Pawn pawn, out HistoricalBattleParticipantRecord record)
        {
            record = null;
            return pawn != null && participantCache.TryGetValue(pawn, out record);
        }

        public static bool HasCorpseThoughtExemption(Pawn pawn, bool strangerDeath = false)
        {
            HistoricalBattleParticipantRecord record = ParticipantFor(pawn);
            return record != null && (strangerDeath
                ? record.eligibleForStrangerDeathThoughtProtection : record.eligibleForCorpseThoughtProtection)
                && record.hasDied && !record.playerResponsibleForDeath;
        }

        public static bool IsPatient(HistoricalEventInstance instance, Pawn pawn) =>
            instance?.humanitarianRelief?.state == HistoricalReliefState.Active
            && instance.humanitarianRelief.patients?.Any(record => record?.pawn == pawn
                && !IsTerminal(record.state)) == true;

        public static bool IsPatient(Pawn pawn)
        {
            if (pawn == null) return false;
            if (patientCache.TryGetValue(pawn, out HistoricalReliefPatientRecord record)
                && record != null && !IsTerminal(record.state)) return true;
            FindRelief(pawn);
            return patientCache.TryGetValue(pawn, out record) && record != null && !IsTerminal(record.state);
        }

        public static bool IsActivePatient(Pawn pawn) => IsPatient(pawn)
            && (FindRelief(pawn)?.state == HistoricalReliefState.Active
                || FindRelief(pawn)?.state == HistoricalReliefState.Closed
                || FindRelief(pawn)?.state == HistoricalReliefState.Aborted);

        public static bool TryGetActiveDef(Pawn pawn, out HistoricalReliefDef def)
        {
            def = null;
            HistoricalReliefInstance relief = FindRelief(pawn);
            if (relief?.state != HistoricalReliefState.Active) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetEvent(relief.eventId);
            def = instance?.Definition?.humanitarianReliefDef;
            return def?.enabled == true;
        }

        public static bool ShouldPreserveEnvironmentalProtection(Pawn pawn) =>
            !TryGetActiveDef(pawn, out HistoricalReliefDef def) || def.preserveEnvironmentalProtection;

        public static bool ShouldRetainMap(int tileId) => HistoricalMemorialCeremonyService.ShouldRetainMap(tileId)
            || HistoricalCeremonialBurialService.ShouldRetainMap(tileId)
            || HistoricalBurialUtility.ShouldRetainMap(tileId)
            || HistoricalEventManager.Current?.AllInstances.Any(instance =>
        {
            HistoricalReliefInstance relief = instance?.humanitarianRelief;
            return instance?.targetTileId == tileId && relief?.state == HistoricalReliefState.Active
                && instance.Definition?.humanitarianReliefDef?.retainBattlefieldMap == true
                && relief.patients?.Any(patient => patient?.pawn?.Spawned == true
                    && patient.pawn.Map?.Tile.Valid == true && (int)patient.pawn.Map.Tile == tileId
                    && !IsTerminal(patient.state)) == true;
        }) == true;

        public static void StartAfterBattle(HistoricalEventInstance instance, HistoricalEventDef eventDef, long now)
        {
            HistoricalReliefDef def = eventDef?.humanitarianReliefDef;
            if (instance == null || def?.enabled != true || instance.humanitarianRelief?.state == HistoricalReliefState.Active)
                return;
            instance.humanitarianRelief = new HistoricalReliefInstance
            {
                reliefId = eventDef.defName + ":" + instance.targetTileId,
                eventId = eventDef.defName,
                targetTileId = instance.targetTileId,
                state = HistoricalReliefState.Initializing,
                startTick = (int)now
            };
            HistoricalReliefInstance relief = instance.humanitarianRelief;
            foreach (HistoricalBattleParticipantRecord participant in instance.historicalBattleParticipants
                ?? new List<HistoricalBattleParticipantRecord>())
            {
                Pawn pawn = participant?.pawn;
                if (!IsEligiblePatient(instance, participant, pawn, def)) continue;
                HistoricalReliefPatientRecord patient = new HistoricalReliefPatientRecord
                {
                    pawn = pawn,
                    originalFaction = participant.originalFaction,
                    patientPersistentId = pawn.GetUniqueLoadID(),
                    historicalStateId = participant.originalHistoricalStateId,
                    originalBattleSideId = participant.originalBattleSideId,
                    militaryRoleNameSnapshot = participant.historicalDisplayName.NullOrEmpty()
                        ? pawn.LabelShortCap : participant.historicalDisplayName,
                    biologicalAgeSnapshot = pawn.ageTracker?.AgeBiologicalYearsFloat ?? 0f,
                    hasBiologicalAgeSnapshot = pawn.ageTracker != null,
                    state = HistoricalReliefPatientState.AwaitingRescue
                };
                relief.patients.Add(patient);
                patientCache[pawn] = patient;
                reliefCache[pawn] = relief;
                pawn.jobs?.StopAll(false, true);
                pawn.pather?.StopDead();
            }
            relief.initialEligiblePatients = relief.patients.Count;
            relief.state = relief.patients.Count == 0
                ? HistoricalReliefState.Completed : HistoricalReliefState.Active;
            relief.endTick = relief.state == HistoricalReliefState.Completed ? (int)now : -1;
            if (relief.state == HistoricalReliefState.Completed) FinalizeReport(instance, relief);
            if (!relief.startNoticeSent && relief.patients.Count > 0)
            {
                Messages.Message("骊山之战已经结束。战场仍有 " + relief.patients.Count
                    + " 名历史伤员，玩家殖民者可以开展救援。", MessageTypeDefOf.NeutralEvent, false);
                relief.startNoticeSent = true;
            }
            Log.Message("[RimHistory] HRS initialized for " + eventDef.defName
                + " with " + relief.patients.Count + " eligible patient(s).");
        }

        public static void Tick(HistoricalEventManager manager, long now)
        {
            if (manager == null || now - lastTick < UpdateIntervalTicks) return;
            lastTick = (int)now;
            foreach (HistoricalEventInstance instance in manager.AllInstances)
            {
                HistoricalReliefInstance relief = instance?.humanitarianRelief;
                if (relief?.state != HistoricalReliefState.Active) continue;
                bool mapAvailable = Find.Maps?.Any(map => map?.Tile.Valid == true
                    && (int)map.Tile == relief.targetTileId) == true;
                if (!mapAvailable)
                {
                    relief.state = HistoricalReliefState.Aborted;
                    relief.endTick = (int)now;
                    FinalizeReport(instance, relief);
                    continue;
                }
                HistoricalReliefDef def = instance.Definition?.humanitarianReliefDef;
                foreach (HistoricalReliefPatientRecord patient in relief.patients.ToList())
                    UpdatePatient(instance, relief, patient, def, (int)now);
                if (relief.patients.All(patient => IsTerminal(patient.state)))
                {
                    relief.state = HistoricalReliefState.Completed;
                    relief.endTick = (int)now;
                    FinalizeReport(instance, relief);
                }
                HistoricalReliefDef config = instance.Definition?.humanitarianReliefDef;
                if (config?.showCriticalPatientAlert == true && !relief.criticalNoticeSent)
                {
                    HistoricalReliefViewSnapshot snapshot = BuildSnapshot(instance);
                    int urgent = (snapshot?.criticalPatientCount ?? 0) + (snapshot?.urgentPatientCount ?? 0);
                    if (urgent > 0)
                    {
                        Messages.Message("历史伤员需要紧急救治：当前有 " + urgent
                            + " 名伤员存在较高失血风险。", MessageTypeDefOf.NeutralEvent, false);
                        relief.criticalNoticeSent = true;
                    }
                }
            }
        }

        private static void UpdatePatient(HistoricalEventInstance instance, HistoricalReliefInstance relief,
            HistoricalReliefPatientRecord patient, HistoricalReliefDef def, int now)
        {
            Pawn pawn = patient?.pawn;
            if (pawn == null || pawn.Destroyed || pawn.Dead)
            {
                SetState(relief, patient, HistoricalReliefPatientState.Deceased);
                return;
            }
            if (pawn.Faction?.IsPlayer == true || pawn.IsSlave || pawn.IsPrisonerOfColony)
            {
                SetState(relief, patient, HistoricalReliefPatientState.Withdrawn);
                return;
            }
            if (!pawn.Spawned || pawn.Map == null || !pawn.Map.Tile.Valid || (int)pawn.Map.Tile != instance.targetTileId)
            {
                if (patient.state == HistoricalReliefPatientState.Departing)
                {
                    if (patient.receivedPlayerTreatment && !patient.successfullyEvacuated)
                    {
                        patient.successfullyEvacuated = true;
                        relief.patientsSuccessfullyEvacuated++;
                        HistoricalGratitudeService.OnPatientSuccessfullyEvacuated(instance, relief, patient);
                        if (!relief.firstEvacuationNoticeSent)
                        {
                            Messages.Message("第一名接受你方医疗援助的历史伤员已经成功撤离战场。",
                                MessageTypeDefOf.NeutralEvent, false);
                            relief.firstEvacuationNoticeSent = true;
                        }
                    }
                    SetState(relief, patient, HistoricalReliefPatientState.Evacuated);
                    if (patient.receivedPlayerTreatment)
                        HistoricalMedicalCareerService.RegisterSuccessfulRescue(instance, relief, patient);
                }
                return;
            }
            if (pawn.Downed || pawn.health?.hediffSet?.BleedRateTotal > 0.1f)
            {
                patient.stableSinceTick = -1;
                if (patient.state == HistoricalReliefPatientState.Departing)
                {
                    pawn.jobs?.StopAll(false, true);
                    SetState(relief, patient, HistoricalReliefPatientState.AwaitingRescue);
                }
                return;
            }
            if (patient.stableSinceTick < 0) patient.stableSinceTick = now;
            if (now - patient.stableSinceTick < (def?.stableBeforeDepartureTicks ?? 2500)) return;
            if (patient.state != HistoricalReliefPatientState.Departing)
            {
                patient.state = HistoricalReliefPatientState.ReadyToDepart;
                TryOrderDeparture(pawn, patient, now);
            }
        }

        private static void TryOrderDeparture(Pawn pawn, HistoricalReliefPatientRecord patient, int now)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map == null || now - patient.lastDepartureAttemptTick < 600) return;
            patient.lastDepartureAttemptTick = now;
            Map map = pawn.Map;
            if (!CellFinder.TryFindRandomPawnExitCell(pawn, out IntVec3 exit)
                || !map.reachability.CanReach(pawn.Position, exit, PathEndMode.OnCell,
                    TraverseParms.For(pawn, Danger.Some))) return;
            pawn.jobs?.StopAll(false, true);
            Job departureJob = JobMaker.MakeJob(JobDefOf.Goto, exit);
            departureJob.exitMapOnArrival = true;
            pawn.jobs?.TryTakeOrderedJob(departureJob, JobTag.Misc);
            patient.state = HistoricalReliefPatientState.Departing;
        }

        private static bool IsEligiblePatient(HistoricalEventInstance instance,
            HistoricalBattleParticipantRecord participant, Pawn pawn, HistoricalReliefDef def)
        {
            if (participant == null || !participant.eligibleForRelief || pawn == null || pawn.Dead || pawn.Destroyed
                || !pawn.Spawned || pawn.Map == null || !pawn.Map.Tile.Valid || (int)pawn.Map.Tile != instance.targetTileId
                || !pawn.RaceProps.Humanlike || pawn.IsColonist || pawn.IsSlave || pawn.IsPrisonerOfColony
                || pawn.Faction?.IsPlayer == true) return false;
            HistoricalCharacterRuntime character = instance.historicalCharacters?
                .FirstOrDefault(item => item?.pawn == pawn);
            if (character != null)
            {
                HistoricalCharacterDef characterDef = DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.uniqueId == character.uniqueId);
                if (characterDef?.eligibleForHumanitarianRelief == false) return false;
            }
            bool downed = def.includeDownedSoldiers && pawn.Downed;
            bool injured = def.includeSeriouslyInjuredSoldiers
                && pawn.health?.hediffSet?.hediffs?.Any(hediff => hediff is Hediff_Injury && hediff.Severity > 0.01f) == true;
            return downed || injured;
        }

        public static bool CanPlayerRescue(Pawn pawn, bool medicalTreatment = false)
        {
            if (!IsPatient(pawn)) return false;
            HistoricalReliefInstance relief = FindRelief(pawn);
            HistoricalEventInstance instance = relief?.state == HistoricalReliefState.Active
                ? HistoricalEventManager.Current?.GetEvent(relief.eventId) : null;
            HistoricalReliefDef def = instance?.Definition?.humanitarianReliefDef;
            return medicalTreatment ? def?.allowMedicalTreatment == true : def?.allowRescue == true;
        }

        public static bool CanPlayerFeed(Pawn pawn)
        {
            if (!IsPatient(pawn)) return false;
            HistoricalReliefInstance relief = FindRelief(pawn);
            HistoricalEventInstance instance = relief?.state == HistoricalReliefState.Active
                ? HistoricalEventManager.Current?.GetEvent(relief.eventId) : null;
            return instance?.Definition?.humanitarianReliefDef?.allowFeeding == true;
        }

        public static void RecordPlayerTreatment(Pawn patient, Pawn doctor)
        {
            if (patient == null || doctor?.Faction?.IsPlayer != true) return;
            HistoricalReliefPatientRecord record = FindPatientRecord(patient);
            if (record == null) return;
            record.state = HistoricalReliefPatientState.ReceivingTreatment;
            HistoricalReliefInstance relief = FindRelief(patient);
            int now = Find.TickManager?.TicksAbs ?? -1;
            record.effectiveTreatmentCount++;
            record.lastTreatmentTick = now;
            if (record.firstTreatmentDoctor == null)
            {
                record.firstTreatmentDoctor = doctor;
                record.firstTreatmentTick = now;
            }
            record.treatmentDoctors = record.treatmentDoctors ?? new List<Pawn>();
            if (!record.treatmentDoctors.Contains(doctor)) record.treatmentDoctors.Add(doctor);
            record.doctorTreatmentRecords = record.doctorTreatmentRecords ?? new List<HistoricalReliefDoctorTreatmentRecord>();
            HistoricalReliefDoctorTreatmentRecord doctorRecord = record.doctorTreatmentRecords
                .FirstOrDefault(item => item?.doctor == doctor);
            if (doctorRecord == null)
            {
                doctorRecord = new HistoricalReliefDoctorTreatmentRecord
                {
                    doctor = doctor,
                    doctorPersistentId = doctor.GetUniqueLoadID(),
                    doctorNameSnapshot = doctor.Name?.ToStringShort ?? doctor.LabelShortCap
                };
                record.doctorTreatmentRecords.Add(doctorRecord);
            }
            doctorRecord.effectiveTreatments++;
            if (relief != null)
            {
                HistoricalEventInstance instance = HistoricalEventManager.Current?.GetEvent(relief.eventId);
                HistoricalMedicalCareerService.RegisterEffectiveTreatment(instance, relief, record, doctorRecord);
            }
            if (!record.receivedPlayerTreatment)
            {
                record.receivedPlayerTreatment = true;
                if (relief != null) relief.patientsTendedByPlayer++;
            }
            record.stableSinceTick = -1;
        }

        public static void RecordPlayerDamage(Thing victim, DamageInfo damageInfo)
        {
            if (!(victim is Pawn pawn) || damageInfo.Instigator?.Faction?.IsPlayer != true) return;
            HistoricalBattleParticipantRecord record = ParticipantFor(pawn);
            if (record != null) record.playerResponsibleForDeath = true;
        }

        public static HistoricalReliefInstance ReliefForPatient(Pawn pawn) => FindRelief(pawn);

        public static void RecordDeath(Pawn pawn)
        {
            HistoricalBattleParticipantRecord record = ParticipantFor(pawn);
            if (record == null) return;
            record.hasDied = true;
            record.deathTick = Find.TickManager?.TicksAbs ?? -1;
        }

        public static void NotifyHistoricalCharacterActualDeath(Pawn pawn)
        {
            HistoricalBattleParticipantRecord record = ParticipantFor(pawn);
            if (pawn == null || !pawn.Dead || record == null || record.actualDeathNoticeSent
                || record.historicalCharacterId != "historical.zheng.huan") return;
            record.actualDeathNoticeSent = true;
            Messages.Message("郑桓公遇难：郑国的开国之君、周王室司徒郑桓公已经在战场上死亡。",
                MessageTypeDefOf.NeutralEvent, false);
        }

        public static bool ShouldSuppressMemory(Thought_Memory thought, Pawn otherPawn)
        {
            string thoughtName = thought?.def?.defName;
            bool corpseObservation = thoughtName == "ObservedLayingCorpse"
                || thoughtName == "ObservedLayingRottingCorpse";
            bool ordinaryDeathWitness = thoughtName == "WitnessedDeathNonAlly";
            if (!corpseObservation && !ordinaryDeathWitness) return false;
            Pawn sourcePawn = otherPawn ?? thought.otherPawn;
            return sourcePawn != null && HasCorpseThoughtExemption(sourcePawn, ordinaryDeathWitness);
        }

        private static HistoricalReliefPatientRecord FindPatientRecord(Pawn pawn)
        {
            if (pawn == null) return null;
            if (patientCache.TryGetValue(pawn, out HistoricalReliefPatientRecord cached)) return cached;
            FindRelief(pawn);
            return patientCache.TryGetValue(pawn, out cached) ? cached : null;
        }

        private static HistoricalReliefInstance FindRelief(Pawn pawn)
        {
            if (pawn == null) return null;
            if (reliefCache.TryGetValue(pawn, out HistoricalReliefInstance cached)) return cached;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                .FirstOrDefault(item => item?.humanitarianRelief?.patients?.Any(patient => patient?.pawn == pawn) == true);
            HistoricalReliefInstance relief = instance?.humanitarianRelief;
            HistoricalReliefPatientRecord patient = relief?.patients?.FirstOrDefault(item => item?.pawn == pawn);
            if (patient != null)
            {
                patientCache[pawn] = patient;
                reliefCache[pawn] = relief;
            }
            return relief;
        }

        private static void SetState(HistoricalReliefInstance relief, HistoricalReliefPatientRecord patient,
            HistoricalReliefPatientState state)
        {
            if (patient == null || IsTerminal(patient.state)) return;
            if (state == HistoricalReliefPatientState.Deceased) relief.patientsDeceased++;
            if (state == HistoricalReliefPatientState.Withdrawn) relief.patientsWithdrawn++;
            patient.state = state;
        }

        private static bool IsTerminal(HistoricalReliefPatientState state) =>
            state == HistoricalReliefPatientState.Evacuated || state == HistoricalReliefPatientState.Deceased
            || state == HistoricalReliefPatientState.Withdrawn;

        public static void RebuildCaches(HistoricalEventManager manager)
        {
            participantCache.Clear();
            patientCache.Clear();
            reliefCache.Clear();
            foreach (HistoricalEventInstance instance in manager?.AllInstances ?? new List<HistoricalEventInstance>())
            {
                foreach (HistoricalBattleParticipantRecord record in instance.historicalBattleParticipants
                    ?? new List<HistoricalBattleParticipantRecord>())
                    if (record?.pawn != null) participantCache[record.pawn] = record;
                foreach (HistoricalReliefPatientRecord record in instance.humanitarianRelief?.patients
                    ?? new List<HistoricalReliefPatientRecord>())
                    if (record?.pawn != null)
                    {
                        patientCache[record.pawn] = record;
                        reliefCache[record.pawn] = instance.humanitarianRelief;
                    }
            }
        }

        public static void Close(HistoricalEventInstance instance)
        {
            if (instance?.humanitarianRelief?.state != HistoricalReliefState.Active) return;
            HistoricalReliefInstance relief = instance.humanitarianRelief;
            int now = Find.TickManager?.TicksAbs ?? 0;
            relief.state = HistoricalReliefState.Closed;
            relief.endTick = now;
            foreach (HistoricalReliefPatientRecord patient in relief.patients ?? new List<HistoricalReliefPatientRecord>())
            {
                Pawn pawn = patient?.pawn;
                if (patient == null || IsTerminal(patient.state) || pawn == null || pawn.Dead || pawn.Destroyed || pawn.Downed)
                    continue;
                patient.stableSinceTick = patient.stableSinceTick < 0 ? now : patient.stableSinceTick;
                TryOrderDeparture(pawn, patient, now);
            }
            FinalizeReport(instance, relief);
        }

        public static HistoricalReliefReport FinalizeReport(HistoricalEventInstance instance,
            HistoricalReliefInstance relief)
        {
            if (instance == null || relief == null) return null;
            if (relief.report != null)
            {
                HistoricalMedicalCareerService.FinalizeReliefReport(instance, relief, relief.report);
                WorldComponent_HumanitarianLegacy.Current?.ProcessReliefReport(instance, relief, relief.report);
                HistoricalGratitudeService.SettleReliefThoughts(instance, relief, relief.report);
                return relief.report;
            }
            HistoricalReliefReport report = new HistoricalReliefReport
            {
                reliefInstanceId = relief.reliefId,
                historicalEventId = relief.eventId,
                eventLabel = instance.Definition?.label,
                historicalDate = HistoricalCalendar.FormatDateTime(instance.scheduledTick),
                locationLabel = HistoricalEventManager.Current?.GetLocationLabel(instance),
                finalState = relief.state,
                startTick = relief.startTick,
                endTick = relief.endTick,
                initialPatients = relief.patients?.Count ?? 0
            };
            Dictionary<string, HistoricalReliefFactionReport> factions = new Dictionary<string, HistoricalReliefFactionReport>();
            Dictionary<Pawn, HistoricalReliefDoctorReport> doctors = new Dictionary<Pawn, HistoricalReliefDoctorReport>();
            foreach (HistoricalReliefPatientRecord patient in relief.patients ?? new List<HistoricalReliefPatientRecord>())
            {
                if (patient == null) continue;
                if (patient.receivedPlayerTreatment) report.treatedPatients++;
                if (patient.state == HistoricalReliefPatientState.Evacuated)
                {
                    if (patient.receivedPlayerTreatment) report.successfullyEvacuatedPatients++;
                    else report.naturallyEvacuatedPatients++;
                }
                else if (patient.state == HistoricalReliefPatientState.Deceased) report.deceasedPatients++;
                else if (patient.state == HistoricalReliefPatientState.Withdrawn) report.withdrawnPatients++;
                else if (relief.state == HistoricalReliefState.Closed || relief.state == HistoricalReliefState.Aborted)
                    report.unresolvedPatients++;
                Faction faction = patient.originalFaction;
                string factionKey = faction?.def?.defName ?? "UnknownFaction";
                if (!factions.TryGetValue(factionKey, out HistoricalReliefFactionReport factionReport))
                {
                    factionReport = new HistoricalReliefFactionReport
                    {
                        originalFaction = faction,
                        factionLabel = faction?.Name ?? "未知阵营"
                    };
                    factions[factionKey] = factionReport;
                }
                factionReport.registered++;
                if (patient.receivedPlayerTreatment) factionReport.treated++;
                if (patient.state == HistoricalReliefPatientState.Evacuated)
                {
                    if (patient.receivedPlayerTreatment) factionReport.evacuatedAfterTreatment++;
                    else factionReport.naturallyEvacuated++;
                }
                if (patient.state == HistoricalReliefPatientState.Deceased) factionReport.deceased++;
                if (patient.state == HistoricalReliefPatientState.Withdrawn) factionReport.withdrawn++;
                if (!IsTerminal(patient.state)) factionReport.unresolved++;
                foreach (HistoricalReliefDoctorTreatmentRecord contribution in patient.doctorTreatmentRecords
                    ?? new List<HistoricalReliefDoctorTreatmentRecord>())
                {
                    Pawn doctor = contribution?.doctor;
                    if (doctor == null) continue;
                    if (!doctors.TryGetValue(doctor, out HistoricalReliefDoctorReport doctorReport))
                        doctors[doctor] = doctorReport = new HistoricalReliefDoctorReport { doctor = doctor };
                    doctorReport.differentPatients++;
                    doctorReport.effectiveTreatments += contribution.effectiveTreatments;
                    if (patient.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment)
                        doctorReport.treatedPatientsEvacuated++;
                }
            }
            report.factions = factions.Values.ToList();
            report.doctors = doctors.Values.ToList();
            foreach (HistoricalReliefDoctorReport doctor in report.doctors)
                if (doctor != null && doctor.doctorNameSnapshot.NullOrEmpty())
                    doctor.doctorNameSnapshot = doctor.doctor?.Name?.ToStringShort ?? doctor.doctor?.LabelShort ?? "殖民者";
            report.participatingColonists = report.doctors.Count;
            report.medicineConsumed = relief.medicineConsumed;
            relief.report = report;
            HistoricalMedicalCareerService.FinalizeReliefReport(instance, relief, report);
            WorldComponent_HumanitarianLegacy.Current?.ProcessReliefReport(instance, relief, report);
            HistoricalGratitudeService.SettleReliefThoughts(instance, relief, report);
            if (!relief.completionNoticeSent)
            {
                if (report.initialPatients == 0)
                {
                    relief.completionNoticeSent = true;
                    return report;
                }
                string ending = report.finalState == HistoricalReliefState.Aborted
                    ? "救援因战场地图已不可用而终止。" : "救援已结束。";
                string summary = ending + "登记伤员 " + report.initialPatients + " 人，获救并撤离 "
                    + report.successfullyEvacuatedPatients + " 人，自行康复撤离 " + report.naturallyEvacuatedPatients
                    + " 人，死亡 " + report.deceasedPatients + " 人，结束时未完成 " + report.unresolvedPatients + " 人。";
                HistoricalReliefDef config = instance.Definition?.humanitarianReliefDef;
                if (config?.showReliefCompletionLetter == true)
                {
                    ChoiceLetter letter = LetterMaker.MakeLetter(config.taskLabel ?? "战火之后的仁慈", summary,
                        LetterDefOf.NeutralEvent, (Faction)null, (Quest)null);
                    Find.LetterStack?.ReceiveLetter(letter);
                }
                else Messages.Message(summary, MessageTypeDefOf.NeutralEvent, false);
                relief.completionNoticeSent = true;
            }
            ReportFinalized?.Invoke(report);
            return report;
        }

        public static HistoricalReliefViewSnapshot BuildSnapshot(HistoricalEventInstance instance)
        {
            HistoricalReliefInstance relief = instance?.humanitarianRelief;
            if (relief == null) return null;
            HistoricalReliefDef def = instance.Definition?.humanitarianReliefDef;
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate?.Tile.Valid == true
                && (int)candidate.Tile == relief.targetTileId);
            HistoricalReliefViewSnapshot snapshot = new HistoricalReliefViewSnapshot
            {
                generatedAtTick = Find.TickManager?.TicksAbs ?? -1,
                mapAvailable = map != null,
                initialPatientCount = relief.initialEligiblePatients
            };
            foreach (HistoricalReliefPatientRecord record in relief.patients ?? new List<HistoricalReliefPatientRecord>())
            {
                HistoricalReliefPatientView patient = BuildPatientView(record, def);
                snapshot.patients.Add(patient);
                switch (patient.urgency)
                {
                    case HistoricalReliefUrgency.Critical: snapshot.criticalPatientCount++; break;
                    case HistoricalReliefUrgency.Urgent: snapshot.urgentPatientCount++; break;
                }
                if (record.state == HistoricalReliefPatientState.AwaitingRescue) snapshot.awaitingPatientCount++;
                if (patient.status == "正在搬运") snapshot.beingRescuedPatientCount++;
                if (record.state == HistoricalReliefPatientState.ReceivingTreatment) snapshot.treatingPatientCount++;
                if (record.state == HistoricalReliefPatientState.Recovering) snapshot.recoveringPatientCount++;
                if (record.state == HistoricalReliefPatientState.ReadyToDepart || record.state == HistoricalReliefPatientState.Departing)
                    snapshot.departingPatientCount++;
                if (record.state == HistoricalReliefPatientState.Evacuated) snapshot.evacuatedPatientCount++;
                if (record.state == HistoricalReliefPatientState.Deceased) snapshot.deceasedPatientCount++;
                if (record.state == HistoricalReliefPatientState.Withdrawn) snapshot.withdrawnPatientCount++;
                if (!IsTerminal(record.state)) snapshot.unresolvedPatientCount++;
            }
            snapshot.patients = snapshot.patients.OrderBy(patient => patient.urgency)
                .ThenByDescending(patient => patient.bleedRate)
                .ThenBy(patient => patient.record?.pawn?.thingIDNumber ?? int.MaxValue).ToList();
            if (map == null) return snapshot;
            List<Pawn> doctors = map.mapPawns?.FreeColonistsSpawned?.ToList() ?? new List<Pawn>();
            foreach (Pawn doctor in doctors)
            {
                bool enabled = doctor.workSettings?.WorkIsActive(WorkTypeDefOf.Doctor) == true;
                if (enabled) snapshot.doctorsWithWorkEnabled++;
                if (enabled && !doctor.Downed && !doctor.InMentalState && !doctor.Dead && !doctor.Destroyed)
                    snapshot.availableDoctors++;
                if (doctor.CurJob?.def?.defName == "TendPatient") snapshot.doctorsTreating++;
            }
            List<Building_Bed> beds = map.listerBuildings?.allBuildingsColonist?.OfType<Building_Bed>()
                .Where(bed => bed != null && bed.Medical).ToList() ?? new List<Building_Bed>();
            snapshot.medicalBeds = beds.Count;
            snapshot.occupiedMedicalBeds = beds.Count(bed => bed.CurOccupants?.Any() == true);
            snapshot.freeMedicalBeds = snapshot.medicalBeds - snapshot.occupiedMedicalBeds;
            foreach (Thing thing in map.listerThings?.AllThings ?? new List<Thing>())
            {
                if (thing?.def?.IsMedicine != true || (thing.Faction != null && thing.Faction.IsPlayer != true)) continue;
                string label = thing.LabelNoCount;
                snapshot.medicineCounts[label] = snapshot.medicineCounts.TryGetValue(label, out int count)
                    ? count + thing.stackCount : thing.stackCount;
            }
            return snapshot;
        }

        private static HistoricalReliefPatientView BuildPatientView(HistoricalReliefPatientRecord record,
            HistoricalReliefDef def)
        {
            Pawn pawn = record?.pawn;
            float bleedRate = pawn?.health?.hediffSet?.BleedRateTotal ?? 0f;
            bool terminal = record == null || IsTerminal(record.state) || pawn == null || pawn.Dead || pawn.Destroyed;
            HistoricalReliefUrgency urgency;
            if (terminal) urgency = HistoricalReliefUrgency.Terminal;
            else if (record.state == HistoricalReliefPatientState.ReadyToDepart || record.state == HistoricalReliefPatientState.Departing)
                urgency = HistoricalReliefUrgency.ReadyToDepart;
            else if (record.state == HistoricalReliefPatientState.Recovering) urgency = HistoricalReliefUrgency.Recovering;
            else if (bleedRate >= (def?.criticalBleedRate ?? 0.25f)) urgency = HistoricalReliefUrgency.Critical;
            else if (bleedRate >= (def?.urgentBleedRate ?? 0.08f)) urgency = HistoricalReliefUrgency.Urgent;
            else urgency = HistoricalReliefUrgency.Stable;
            string status = record?.state switch
            {
                HistoricalReliefPatientState.AwaitingRescue => "等待救援",
                HistoricalReliefPatientState.BeingRescued => "正在搬运",
                HistoricalReliefPatientState.ReceivingTreatment => "接受治疗",
                HistoricalReliefPatientState.Recovering => "康复中",
                HistoricalReliefPatientState.ReadyToDepart => "准备撤离",
                HistoricalReliefPatientState.Departing => "正在撤离",
                HistoricalReliefPatientState.Evacuated => record.receivedPlayerTreatment ? "获救撤离" : "自行康复撤离",
                HistoricalReliefPatientState.Deceased => "已死亡",
                HistoricalReliefPatientState.Withdrawn => "已退出救援",
                _ => "未知"
            };
            if (!terminal && pawn?.ParentHolder is Pawn_CarryTracker) status = "正在搬运";
            if (terminal && pawn?.Dead == true) status = "已死亡";
            string injurySummary = pawn == null ? "伤势未知"
                : (pawn.Downed ? "倒地" : string.Empty)
                    + (bleedRate > 0f ? (pawn.Downed ? " · " : string.Empty) + "失血 " + bleedRate.ToString("0.00") : string.Empty);
            if (injurySummary.NullOrEmpty()) injurySummary = "当前无明显失血";
            return new HistoricalReliefPatientView { record = record, urgency = urgency, status = status,
                bleedRate = bleedRate, injurySummary = injurySummary };
        }
    }

    [HarmonyPatch(typeof(WorkGiver_RescueDowned), "HasJobOnThing")]
    internal static class HistoricalReliefRescueWorkPatch
    {
        private static void Postfix(Pawn pawn, Thing t, ref bool __result)
        {
            Pawn patient = t as Pawn;
            if (__result || !HistoricalReliefUtility.CanPlayerRescue(patient)
                || pawn?.Faction?.IsPlayer != true || patient == null || !patient.Downed || !pawn.CanReserve(patient)) return;
            __result = true;
        }

        [HarmonyPatch(typeof(WorkGiver_Tend), "HasJobOnThing")]
        private static class HistoricalReliefTendWorkPatch
        {
            private static void Postfix(Pawn pawn, Thing t, ref bool __result)
            {
                Pawn patient = t as Pawn;
                if (__result || !HistoricalReliefUtility.CanPlayerRescue(patient, medicalTreatment: true)
                    || pawn?.Faction?.IsPlayer != true || patient == null
                    || patient.health?.hediffSet?.GetHediffsTendable()?.Any() != true || !pawn.CanReserve(patient)) return;
                __result = true;
            }
        }
    }

    [HarmonyPatch(typeof(WorkGiver_FeedPatient), "HasJobOnThing")]
    internal static class HistoricalReliefFeedWorkPatch
    {
        private static void Postfix(Pawn pawn, Thing t, ref bool __result)
        {
            Pawn patient = t as Pawn;
            if (__result || !HistoricalReliefUtility.CanPlayerFeed(patient)
                || pawn?.Faction?.IsPlayer != true || patient == null || !pawn.CanReserve(patient)) return;
            __result = true;
        }
    }

    [HarmonyPatch(typeof(GenHostility), "HostileTo", new[] { typeof(Thing), typeof(Thing) })]
    internal static class HistoricalReliefHostilityPatch
    {
        private static void Postfix(Thing a, Thing b, ref bool __result)
        {
            if (HistoricalReliefUtility.IsActivePatient(a as Pawn) || HistoricalReliefUtility.IsActivePatient(b as Pawn))
                __result = false;
        }
    }

    [HarmonyPatch(typeof(GenHostility), "HostileTo", new[] { typeof(Thing), typeof(Faction) })]
    internal static class HistoricalReliefFactionHostilityPatch
    {
        private static void Postfix(Thing t, Faction fac, ref bool __result)
        {
            if (HistoricalReliefUtility.IsActivePatient(t as Pawn)) __result = false;
        }
    }

    [HarmonyPatch]
    internal static class HistoricalReliefDeathIdentityPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => typeof(Pawn)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance)
            .Where(method => method.Name == "Kill");

        private static void Prefix(Pawn __instance) => HistoricalReliefUtility.RecordDeath(__instance);
        private static void Postfix(Pawn __instance)
        {
            HistoricalReliefUtility.NotifyHistoricalCharacterActualDeath(__instance);
            HistoricalRemainsTracker.NotifyHistoricalDeath(__instance);
        }
    }

    [HarmonyPatch(typeof(Thing), "TakeDamage", new[] { typeof(DamageInfo) })]
    internal static class HistoricalReliefPlayerDamagePatch
    {
        private static void Prefix(Thing __instance, DamageInfo dinfo) =>
            HistoricalReliefUtility.RecordPlayerDamage(__instance, dinfo);
    }

    [HarmonyPatch(typeof(TendUtility), "DoTend", new[] { typeof(Pawn), typeof(Pawn), typeof(Medicine) })]
    internal static class HistoricalReliefTendRecordPatch
    {
        private static void Prefix(Medicine medicine, out int __state) => __state = medicine?.stackCount ?? 0;

        private static void Postfix(Pawn doctor, Pawn patient, Medicine medicine, int __state)
        {
            HistoricalReliefUtility.RecordPlayerTreatment(patient, doctor);
            if (doctor?.Faction?.IsPlayer != true || __state <= 0) return;
            int remaining = medicine == null || medicine.Destroyed ? 0 : medicine.stackCount;
            HistoricalReliefInstance relief = HistoricalReliefUtility.ReliefForPatient(patient);
            if (relief != null) relief.medicineConsumed += System.Math.Max(0, __state - remaining);
        }
    }

    [HarmonyPatch(typeof(MemoryThoughtHandler), "TryGainMemory", new[] { typeof(Thought_Memory), typeof(Pawn) })]
    internal static class HistoricalReliefThoughtProtectionPatch
    {
        private static bool Prefix(Thought_Memory newThought, Pawn otherPawn) =>
            !HistoricalReliefUtility.ShouldSuppressMemory(newThought, otherPawn);
    }

    [HarmonyPatch(typeof(MapParent), "ShouldRemoveMapNow")]
    internal static class HistoricalReliefMapRetentionPatch
    {
        private static bool Prefix(MapParent __instance, ref bool alsoRemoveWorldObject, ref bool __result)
        {
            Map map = __instance?.Map;
            if (map?.Tile.Valid != true || !HistoricalReliefUtility.ShouldRetainMap((int)map.Tile)) return true;
            alsoRemoveWorldObject = false;
            __result = false;
            return false;
        }
    }

    internal static class HistoricalReliefDebugActions
    {
        [DebugAction("HRS", "Inspect historical relief")]
        public static void InspectHistoricalRelief()
        {
            int tileId = Find.CurrentMap?.Tile.Valid == true ? (int)Find.CurrentMap.Tile : -1;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                .FirstOrDefault(item => item?.targetTileId == tileId && item.humanitarianRelief != null);
            HistoricalReliefInstance relief = instance?.humanitarianRelief;
            if (relief == null) { Log.Message("[RimHistory] No HRS record for the current tile."); return; }
            Log.Message("[RimHistory] HRS event=" + relief.eventId + " id=" + relief.reliefId
                + " state=" + relief.state + " patients=" + relief.patients.Count
                + " tended=" + relief.patientsTendedByPlayer + " evacuated=" + relief.patientsSuccessfullyEvacuated
                + " deceased=" + relief.patientsDeceased + " withdrawn=" + relief.patientsWithdrawn
                + " mapRetained=" + HistoricalReliefUtility.ShouldRetainMap(tileId) + ".");
            HistoricalReliefViewSnapshot snapshot = HistoricalReliefUtility.BuildSnapshot(instance);
            if (snapshot != null)
                Log.Message("[RimHistory] HRS snapshot critical=" + snapshot.criticalPatientCount
                    + " urgent=" + snapshot.urgentPatientCount + " awaiting=" + snapshot.awaitingPatientCount
                    + " treating=" + snapshot.treatingPatientCount + " recovering=" + snapshot.recoveringPatientCount
                    + " departed=" + snapshot.departingPatientCount + " unresolved=" + snapshot.unresolvedPatientCount
                    + " mapAvailable=" + snapshot.mapAvailable + ".");
        }

        [DebugAction("HRS", "Close historical relief")]
        public static void CloseHistoricalRelief()
        {
            int tileId = Find.CurrentMap?.Tile.Valid == true ? (int)Find.CurrentMap.Tile : -1;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                .FirstOrDefault(item => item?.targetTileId == tileId && item.humanitarianRelief != null);
            HistoricalReliefUtility.Close(instance);
        }

        [DebugAction("HRS", "Validate historical relief reports")]
        public static void ValidateHistoricalReliefReports()
        {
            int checkedReports = 0;
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current?.AllInstances
                ?? new List<HistoricalEventInstance>())
            {
                HistoricalReliefReport report = instance?.humanitarianRelief?.report;
                if (report == null) continue;
                checkedReports++;
                int finalCount = report.successfullyEvacuatedPatients + report.naturallyEvacuatedPatients
                    + report.deceasedPatients + report.withdrawnPatients + report.unresolvedPatients;
                bool duplicatePatients = instance.humanitarianRelief.patients
                    .Where(patient => patient?.pawn != null).GroupBy(patient => patient.pawn).Any(group => group.Count() > 1);
                bool valid = finalCount == report.initialPatients && !duplicatePatients;
                Log.Message("[RimHistory] HRS report " + report.reliefInstanceId + " valid=" + valid
                    + " registered=" + report.initialPatients + " finalCategories=" + finalCount
                    + " duplicatePatients=" + duplicatePatients + ".");
            }
            if (checkedReports == 0) Log.Message("[RimHistory] No finalized HRS reports to validate.");
        }
    }
}
