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
        }
    }

    public sealed class HistoricalReliefPatientRecord : IExposable
    {
        public Pawn pawn;
        public Faction originalFaction;
        public HistoricalReliefPatientState state = HistoricalReliefPatientState.AwaitingRescue;
        public bool receivedPlayerTreatment;
        public Pawn firstTreatmentDoctor;
        public List<Pawn> treatmentDoctors = new List<Pawn>();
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
            Scribe_Values.Look(ref state, "state", HistoricalReliefPatientState.AwaitingRescue);
            Scribe_Values.Look(ref receivedPlayerTreatment, "receivedPlayerTreatment", false);
            Scribe_References.Look(ref firstTreatmentDoctor, "firstTreatmentDoctor");
            Scribe_Collections.Look(ref treatmentDoctors, "treatmentDoctors", LookMode.Reference);
            Scribe_Values.Look(ref effectiveTreatmentCount, "effectiveTreatmentCount", 0);
            Scribe_Values.Look(ref firstTreatmentTick, "firstTreatmentTick", -1);
            Scribe_Values.Look(ref lastTreatmentTick, "lastTreatmentTick", -1);
            Scribe_Values.Look(ref successfullyEvacuated, "successfullyEvacuated", false);
            Scribe_Values.Look(ref stableSinceTick, "stableSinceTick", -1);
            Scribe_Values.Look(ref lastDepartureAttemptTick, "lastDepartureAttemptTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                treatmentDoctors = treatmentDoctors ?? new List<Pawn>();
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
        public int initialEligiblePatients;
        public int patientsTendedByPlayer;
        public int patientsSuccessfullyEvacuated;
        public int patientsDeceased;
        public int patientsWithdrawn;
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
            Scribe_Values.Look(ref initialEligiblePatients, "initialEligiblePatients", 0);
            Scribe_Values.Look(ref patientsTendedByPlayer, "patientsTendedByPlayer", 0);
            Scribe_Values.Look(ref patientsSuccessfullyEvacuated, "patientsSuccessfullyEvacuated", 0);
            Scribe_Values.Look(ref patientsDeceased, "patientsDeceased", 0);
            Scribe_Values.Look(ref patientsWithdrawn, "patientsWithdrawn", 0);
            Scribe_Collections.Look(ref patients, "patients", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                patients = patients ?? new List<HistoricalReliefPatientRecord>();
                patients.RemoveAll(record => record == null || record.pawn == null);
            }
        }
    }

    /// <summary>Persistent HRS records are attached to the existing event instance and roster.</summary>
    public static class HistoricalReliefUtility
    {
        private const int UpdateIntervalTicks = 120;
        private static readonly Dictionary<Pawn, HistoricalBattleParticipantRecord> participantCache =
            new Dictionary<Pawn, HistoricalBattleParticipantRecord>();
        private static readonly Dictionary<Pawn, HistoricalReliefPatientRecord> patientCache =
            new Dictionary<Pawn, HistoricalReliefPatientRecord>();
        private static readonly Dictionary<Pawn, HistoricalReliefInstance> reliefCache =
            new Dictionary<Pawn, HistoricalReliefInstance>();
        private static int lastTick = -1;

        public static void RegisterParticipant(HistoricalEventInstance instance, Pawn pawn)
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
            HistoricalCharacterRuntime character = instance.historicalCharacters?
                .FirstOrDefault(item => item?.pawn == pawn);
            HistoricalCharacterDef characterDef = character == null ? null
                : DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.uniqueId == character.uniqueId);
            if (characterDef?.eligibleForHumanitarianRelief == false)
                record.eligibleForRelief = false;
            HistoricalReliefDef reliefDef = instance.Definition?.humanitarianReliefDef;
            if (reliefDef != null)
            {
                record.eligibleForCorpseThoughtProtection = reliefDef.suppressHistoricalCorpseThoughts;
                record.eligibleForStrangerDeathThoughtProtection = reliefDef.suppressHistoricalStrangerDeathThoughts;
            }
            participantCache[pawn] = record;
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

        public static bool ShouldRetainMap(int tileId) => HistoricalEventManager.Current?.AllInstances.Any(instance =>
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
                HistoricalReliefDef def = instance.Definition?.humanitarianReliefDef;
                foreach (HistoricalReliefPatientRecord patient in relief.patients.ToList())
                    UpdatePatient(instance, relief, patient, def, (int)now);
                if (relief.patients.All(patient => IsTerminal(patient.state)))
                {
                    relief.state = HistoricalReliefState.Completed;
                    relief.endTick = (int)now;
                    if (!relief.completionNoticeSent)
                    {
                        Messages.Message("骊山战后救援阶段已结束。成功撤离 "
                            + relief.patientsSuccessfullyEvacuated + " 人，死亡 "
                            + relief.patientsDeceased + " 人。", MessageTypeDefOf.NeutralEvent, false);
                        relief.completionNoticeSent = true;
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
                    }
                    SetState(relief, patient, HistoricalReliefPatientState.Evacuated);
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
            pawn.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, exit), JobTag.Misc);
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

        public static void RecordDeath(Pawn pawn)
        {
            HistoricalBattleParticipantRecord record = ParticipantFor(pawn);
            if (record == null) return;
            record.hasDied = true;
            record.deathTick = Find.TickManager?.TicksAbs ?? -1;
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
        private static void Postfix(Pawn doctor, Pawn patient) =>
            HistoricalReliefUtility.RecordPlayerTreatment(patient, doctor);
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
        }

        [DebugAction("HRS", "Close historical relief")]
        public static void CloseHistoricalRelief()
        {
            int tileId = Find.CurrentMap?.Tile.Valid == true ? (int)Find.CurrentMap.Tile : -1;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                .FirstOrDefault(item => item?.targetTileId == tileId && item.humanitarianRelief != null);
            HistoricalReliefUtility.Close(instance);
        }
    }
}
