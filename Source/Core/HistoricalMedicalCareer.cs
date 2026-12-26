using HarmonyLib;
using LudeonTK;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalMedicalCareerStatus { Active, Deceased, Departed, Unknown }

    public sealed class HistoricalMedicalHonorDef : Def
    {
        public int honorLevel;
        public int requiredSuccessfulRescues;
        public float tendSpeedFactor = 1f;
        public float tendQualityFactor = 1f;
        public float hediffSeverity;
        public string promotionLetterTitle;
        public string promotionLetterBody;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (honorLevel < 1 || honorLevel > 4) yield return "honorLevel must be between 1 and 4.";
            if (requiredSuccessfulRescues < 0) yield return "requiredSuccessfulRescues cannot be negative.";
            if (tendSpeedFactor < 1f || tendQualityFactor < 1f) yield return "Medical honor factors cannot be below 1.";
            if (hediffSeverity <= 0f) yield return "hediffSeverity must be greater than zero.";
            if (DefDatabase<HistoricalMedicalHonorDef>.AllDefsListForReading.Count(other => other != this
                && other.honorLevel == honorLevel) > 0) yield return "honorLevel must be unique.";
        }
    }

    public sealed class HistoricalMedicalCareerAchievementDef : Def
    {
        public string conditionType;
        public int requiredValue = 1;
        public int displayOrder;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (conditionType.NullOrEmpty()) yield return "conditionType is required.";
            if (requiredValue < 1) yield return "requiredValue must be greater than zero.";
        }
    }

    public sealed class HistoricalMedicalHonorPromotionRecord : IExposable
    {
        public string promotionId;
        public string colonistPersistentId;
        public int previousHonorLevel;
        public int newHonorLevel;
        public int successfulRescuesAtPromotion;
        public int promotionGameTick = -1;
        public int historicalYear;
        public string historicalEventId;
        public bool importedFromExistingHistory;
        public bool notificationSent;

        public void ExposeData()
        {
            Scribe_Values.Look(ref promotionId, "promotionId");
            Scribe_Values.Look(ref colonistPersistentId, "colonistPersistentId");
            Scribe_Values.Look(ref previousHonorLevel, "previousHonorLevel", 0);
            Scribe_Values.Look(ref newHonorLevel, "newHonorLevel", 0);
            Scribe_Values.Look(ref successfulRescuesAtPromotion, "successfulRescuesAtPromotion", 0);
            Scribe_Values.Look(ref promotionGameTick, "promotionGameTick", -1);
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0);
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref importedFromExistingHistory, "importedFromExistingHistory", false);
            Scribe_Values.Look(ref notificationSent, "notificationSent", false);
        }
    }

    public sealed class HistoricalMedicalBattleContribution : IExposable
    {
        public string colonistPersistentId;
        public string historicalEventId;
        public string battleInstanceId;
        public string reliefInstanceId;
        public int historicalYear;
        public int uniquePatientsTreated;
        public int successfulRescues;
        public int effectiveTends;
        public List<string> rescuedBattleSideIds = new List<string>();
        public List<string> rescuedHistoricalStateIds = new List<string>();
        public bool finalized;
        public bool historicalDataIncomplete;

        public void ExposeData()
        {
            Scribe_Values.Look(ref colonistPersistentId, "colonistPersistentId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref reliefInstanceId, "reliefInstanceId");
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0);
            Scribe_Values.Look(ref uniquePatientsTreated, "uniquePatientsTreated", 0);
            Scribe_Values.Look(ref successfulRescues, "successfulRescues", 0);
            Scribe_Values.Look(ref effectiveTends, "effectiveTends", 0);
            Scribe_Collections.Look(ref rescuedBattleSideIds, "rescuedBattleSideIds", LookMode.Value);
            Scribe_Collections.Look(ref rescuedHistoricalStateIds, "rescuedHistoricalStateIds", LookMode.Value);
            Scribe_Values.Look(ref finalized, "finalized", false);
            Scribe_Values.Look(ref historicalDataIncomplete, "historicalDataIncomplete", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                rescuedBattleSideIds = rescuedBattleSideIds ?? new List<string>();
                rescuedHistoricalStateIds = rescuedHistoricalStateIds ?? new List<string>();
            }
        }
    }

    public sealed class HistoricalMedicalCareerRecord : IExposable
    {
        public string colonistPersistentId;
        public string nameSnapshot;
        public int firstContributionTick = -1;
        public int lastContributionTick = -1;
        public int birthTick = -1;
        public int deathTick = -1;
        public int totalUniquePatientsTreated;
        public int totalSuccessfulRescues;
        public int totalEffectiveTends;
        public int currentHonorLevel;
        public int highestHonorLevel;
        public HistoricalMedicalCareerStatus status = HistoricalMedicalCareerStatus.Unknown;
        public bool historicalDataIncomplete;
        public List<string> treatedPatientKeys = new List<string>();
        public List<string> successfulPatientKeys = new List<string>();
        public List<string> processedTreatmentIds = new List<string>();
        public List<string> participatedBattleIds = new List<string>();
        public List<string> successfulBattleIds = new List<string>();
        public List<string> crossSideBattleIds = new List<string>();
        public List<string> rescuedHistoricalStateIds = new List<string>();
        public List<string> unlockedAchievementIds = new List<string>();
        public List<HistoricalMedicalBattleContribution> battleContributions = new List<HistoricalMedicalBattleContribution>();
        public List<HistoricalMedicalHonorPromotionRecord> promotionRecords = new List<HistoricalMedicalHonorPromotionRecord>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref colonistPersistentId, "colonistPersistentId");
            Scribe_Values.Look(ref nameSnapshot, "nameSnapshot");
            Scribe_Values.Look(ref firstContributionTick, "firstContributionTick", -1);
            Scribe_Values.Look(ref lastContributionTick, "lastContributionTick", -1);
            Scribe_Values.Look(ref birthTick, "birthTick", -1);
            Scribe_Values.Look(ref deathTick, "deathTick", -1);
            Scribe_Values.Look(ref totalUniquePatientsTreated, "totalUniquePatientsTreated", 0);
            Scribe_Values.Look(ref totalSuccessfulRescues, "totalSuccessfulRescues", 0);
            Scribe_Values.Look(ref totalEffectiveTends, "totalEffectiveTends", 0);
            Scribe_Values.Look(ref currentHonorLevel, "currentHonorLevel", 0);
            Scribe_Values.Look(ref highestHonorLevel, "highestHonorLevel", 0);
            Scribe_Values.Look(ref status, "status", HistoricalMedicalCareerStatus.Unknown);
            Scribe_Values.Look(ref historicalDataIncomplete, "historicalDataIncomplete", false);
            Scribe_Collections.Look(ref treatedPatientKeys, "treatedPatientKeys", LookMode.Value);
            Scribe_Collections.Look(ref successfulPatientKeys, "successfulPatientKeys", LookMode.Value);
            Scribe_Collections.Look(ref processedTreatmentIds, "processedTreatmentIds", LookMode.Value);
            Scribe_Collections.Look(ref participatedBattleIds, "participatedBattleIds", LookMode.Value);
            Scribe_Collections.Look(ref successfulBattleIds, "successfulBattleIds", LookMode.Value);
            Scribe_Collections.Look(ref crossSideBattleIds, "crossSideBattleIds", LookMode.Value);
            Scribe_Collections.Look(ref rescuedHistoricalStateIds, "rescuedHistoricalStateIds", LookMode.Value);
            Scribe_Collections.Look(ref unlockedAchievementIds, "unlockedAchievementIds", LookMode.Value);
            Scribe_Collections.Look(ref battleContributions, "battleContributions", LookMode.Deep);
            Scribe_Collections.Look(ref promotionRecords, "promotionRecords", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                treatedPatientKeys = treatedPatientKeys ?? new List<string>();
                successfulPatientKeys = successfulPatientKeys ?? new List<string>();
                processedTreatmentIds = processedTreatmentIds ?? new List<string>();
                participatedBattleIds = participatedBattleIds ?? new List<string>();
                successfulBattleIds = successfulBattleIds ?? new List<string>();
                crossSideBattleIds = crossSideBattleIds ?? new List<string>();
                rescuedHistoricalStateIds = rescuedHistoricalStateIds ?? new List<string>();
                unlockedAchievementIds = unlockedAchievementIds ?? new List<string>();
                battleContributions = battleContributions ?? new List<HistoricalMedicalBattleContribution>();
                promotionRecords = promotionRecords ?? new List<HistoricalMedicalHonorPromotionRecord>();
                treatedPatientKeys.RemoveAll(string.IsNullOrEmpty);
                successfulPatientKeys.RemoveAll(string.IsNullOrEmpty);
                processedTreatmentIds.RemoveAll(string.IsNullOrEmpty);
                battleContributions.RemoveAll(item => item == null || item.reliefInstanceId.NullOrEmpty());
            }
        }
    }

    public sealed class HistoricalMedicalPromotionNotice
    {
        public HistoricalMedicalCareerRecord career;
        public HistoricalMedicalHonorPromotionRecord promotion;
        public HistoricalMedicalHonorDef honor;
    }

    public static class HistoricalMedicalCareerService
    {
        public const int MigrationVersion = 1;
        public const string ExperienceHediffDefName = "HRS_HistoricalMedicalExperience";

        public static HistoricalMedicalCareerRecord GetOrCreate(Pawn pawn)
        {
            string id = pawn?.GetUniqueLoadID();
            if (id.NullOrEmpty()) return null;
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (legacy == null) return null;
            HistoricalMedicalCareerRecord record = legacy.GetMedicalCareer(id);
            if (record == null)
            {
                record = new HistoricalMedicalCareerRecord
                {
                    colonistPersistentId = id,
                    nameSnapshot = PawnName(pawn),
                    status = pawn.Dead ? HistoricalMedicalCareerStatus.Deceased : HistoricalMedicalCareerStatus.Active
                };
                legacy.AddMedicalCareer(record);
            }
            else
            {
                if (!PawnName(pawn).NullOrEmpty()) record.nameSnapshot = PawnName(pawn);
                record.status = pawn.Dead ? HistoricalMedicalCareerStatus.Deceased :
                    pawn.Faction?.IsPlayer == true ? HistoricalMedicalCareerStatus.Active : HistoricalMedicalCareerStatus.Departed;
            }
            return record;
        }

        public static HistoricalMedicalCareerRecord Get(string colonistId) =>
            WorldComponent_HumanitarianLegacy.Current?.GetMedicalCareer(colonistId);

        public static void RegisterEffectiveTreatment(HistoricalEventInstance instance,
            HistoricalReliefInstance relief, HistoricalReliefPatientRecord patient,
            HistoricalReliefDoctorTreatmentRecord doctorRecord)
        {
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalCareerArchive == false
                || instance == null || relief == null || patient == null || doctorRecord == null
                || doctorRecord.effectiveTreatments <= 0) return;
            string doctorId = doctorRecord.doctorPersistentId.NullOrEmpty()
                ? doctorRecord.doctor?.GetUniqueLoadID() : doctorRecord.doctorPersistentId;
            if (doctorId.NullOrEmpty()) return;
            HistoricalMedicalCareerRecord career = GetOrCreate(doctorRecord.doctor);
            if (career == null)
            {
                career = WorldComponent_HumanitarianLegacy.Current?.GetOrCreateMedicalCareer(doctorId,
                    doctorRecord.doctorNameSnapshot, HistoricalMedicalCareerStatus.Unknown);
            }
            if (career == null) return;
            if (career.nameSnapshot.NullOrEmpty()) career.nameSnapshot = doctorRecord.doctorNameSnapshot;
            int now = Find.TickManager?.TicksAbs ?? -1;
            string battleId = instance.eventId.NullOrEmpty() ? relief.eventId : instance.eventId;
            string patientId = patient.patientPersistentId.NullOrEmpty() ? patient.pawn?.GetUniqueLoadID() : patient.patientPersistentId;
            if (patientId.NullOrEmpty()) return;
            string patientKey = battleId + ":" + patientId;
            string operationId = relief.reliefId + ":" + doctorId + ":" + patientId + ":" + doctorRecord.effectiveTreatments;
            HistoricalMedicalBattleContribution battle = GetBattle(career, battleId, relief.reliefId,
                instance.eventId, HistoricalCalendar.YearBceAt(Math.Max(0, (long)now)));
            if (!career.participatedBattleIds.Contains(battleId)) career.participatedBattleIds.Add(battleId);
            if (!career.processedTreatmentIds.Contains(operationId))
            {
                career.processedTreatmentIds.Add(operationId);
                career.totalEffectiveTends++;
                battle.effectiveTends++;
            }
            if (!career.treatedPatientKeys.Contains(patientKey))
            {
                career.treatedPatientKeys.Add(patientKey);
                career.totalUniquePatientsTreated++;
                battle.uniquePatientsTreated++;
            }
            Touch(career, doctorRecord.doctor, now);
        }

        public static List<HistoricalMedicalPromotionNotice> RegisterSuccessfulRescue(
            HistoricalEventInstance instance, HistoricalReliefInstance relief, HistoricalReliefPatientRecord patient,
            bool importedFromHistory = false)
        {
            List<HistoricalMedicalPromotionNotice> promotions = new List<HistoricalMedicalPromotionNotice>();
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalCareerArchive == false
                || instance == null || relief == null || patient == null || patient.state != HistoricalReliefPatientState.Evacuated
                || !patient.receivedPlayerTreatment) return promotions;
            string battleId = instance.eventId.NullOrEmpty() ? relief.eventId : instance.eventId;
            string patientId = patient.patientPersistentId.NullOrEmpty() ? patient.pawn?.GetUniqueLoadID() : patient.patientPersistentId;
            if (patientId.NullOrEmpty()) return promotions;
            string patientKey = battleId + ":" + patientId;
            int now = Find.TickManager?.TicksAbs ?? -1;
            foreach (HistoricalReliefDoctorTreatmentRecord contribution in patient.doctorTreatmentRecords
                ?? new List<HistoricalReliefDoctorTreatmentRecord>())
            {
                if (contribution == null || contribution.effectiveTreatments <= 0) continue;
                string doctorId = contribution.doctorPersistentId.NullOrEmpty()
                    ? contribution.doctor?.GetUniqueLoadID() : contribution.doctorPersistentId;
                if (doctorId.NullOrEmpty()) continue;
                HistoricalMedicalCareerRecord career = contribution.doctor != null ? GetOrCreate(contribution.doctor)
                    : WorldComponent_HumanitarianLegacy.Current?.GetOrCreateMedicalCareer(doctorId,
                        contribution.doctorNameSnapshot, HistoricalMedicalCareerStatus.Unknown);
                if (career == null) continue;
                if (career.nameSnapshot.NullOrEmpty()) career.nameSnapshot = contribution.doctorNameSnapshot;
                HistoricalMedicalBattleContribution battle = GetBattle(career, battleId, relief.reliefId,
                    instance.eventId, HistoricalCalendar.YearBceAt(Math.Max(0, (long)now)));
                if (!career.participatedBattleIds.Contains(battleId)) career.participatedBattleIds.Add(battleId);
                if (career.successfulPatientKeys.Contains(patientKey)) continue;
                career.successfulPatientKeys.Add(patientKey);
                career.totalSuccessfulRescues++;
                battle.successfulRescues++;
                AddUnique(battle.rescuedBattleSideIds, patient.originalBattleSideId);
                AddUnique(battle.rescuedHistoricalStateIds, patient.historicalStateId);
                AddUnique(career.rescuedHistoricalStateIds, patient.historicalStateId);
                if (!career.successfulBattleIds.Contains(battleId)) career.successfulBattleIds.Add(battleId);
                if (battle.rescuedBattleSideIds.Where(id => !id.NullOrEmpty()).Distinct().Count() >= 2
                    && !career.crossSideBattleIds.Contains(battleId)) career.crossSideBattleIds.Add(battleId);
                Touch(career, contribution.doctor, now);
                HistoricalMedicalHonorPromotionRecord promotion = UpdateHonor(career, battleId, now, importedFromHistory);
                if (promotion != null && !importedFromHistory)
                    promotions.Add(new HistoricalMedicalPromotionNotice { career = career, promotion = promotion,
                        honor = HonorForLevel(promotion.newHonorLevel) });
                EvaluateAchievements(career);
                if (contribution.doctor != null) SynchronizeMedicalExperience(contribution.doctor);
            }
            if (promotions.Count > 0) SendPromotionBatch(promotions);
            return promotions;
        }

        public static void FinalizeReliefReport(HistoricalEventInstance instance, HistoricalReliefInstance relief,
            HistoricalReliefReport report)
        {
            if (instance == null || relief == null || report == null
                || RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalCareerArchive == false) return;
            foreach (HistoricalReliefPatientRecord patient in relief.patients ?? new List<HistoricalReliefPatientRecord>())
            {
                foreach (HistoricalReliefDoctorTreatmentRecord doctor in patient?.doctorTreatmentRecords
                    ?? new List<HistoricalReliefDoctorTreatmentRecord>())
                {
                    if (doctor?.effectiveTreatments > 0)
                        RegisterEffectiveTreatment(instance, relief, patient, doctor);
                }
                if (patient?.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment)
                    RegisterSuccessfulRescue(instance, relief, patient);
            }
            foreach (HistoricalMedicalCareerRecord career in WorldComponent_HumanitarianLegacy.Current?.MedicalCareers
                ?? Array.Empty<HistoricalMedicalCareerRecord>())
            {
                HistoricalMedicalBattleContribution battle = career.battleContributions
                    .FirstOrDefault(item => item.reliefInstanceId == relief.reliefId);
                if (battle != null) battle.finalized = true;
            }
        }

        public static void ImportExistingHistory(WorldComponent_HumanitarianLegacy legacy)
        {
            if (legacy == null || HistoricalEventManager.Current == null) return;
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current.AllInstances
                ?? new List<HistoricalEventInstance>())
            {
                HistoricalReliefInstance relief = instance?.humanitarianRelief;
                if (instance == null || relief == null) continue;
                foreach (HistoricalReliefPatientRecord patient in relief.patients ?? new List<HistoricalReliefPatientRecord>())
                {
                    if (patient == null) continue;
                    foreach (HistoricalReliefDoctorTreatmentRecord doctor in patient.doctorTreatmentRecords
                        ?? new List<HistoricalReliefDoctorTreatmentRecord>())
                    {
                        string doctorId = doctor?.doctorPersistentId.NullOrEmpty() == false
                            ? doctor.doctorPersistentId : doctor?.doctor?.GetUniqueLoadID();
                        if (doctorId.NullOrEmpty() || doctor.effectiveTreatments <= 0) continue;
                        HistoricalMedicalCareerRecord career = legacy.GetOrCreateMedicalCareer(doctorId,
                            doctor.doctorNameSnapshot ?? PawnName(doctor.doctor), doctor.doctor == null
                                ? HistoricalMedicalCareerStatus.Unknown : StatusOf(doctor.doctor));
                        string battleId = instance.eventId.NullOrEmpty() ? relief.eventId : instance.eventId;
                        string patientId = patient.patientPersistentId.NullOrEmpty()
                            ? patient.pawn?.GetUniqueLoadID() : patient.patientPersistentId;
                        if (patientId.NullOrEmpty()) continue;
                        HistoricalMedicalBattleContribution battle = GetBattle(career, battleId,
                            relief.reliefId, instance.eventId, HistoricalCalendar.YearBceAt(Math.Max(0, relief.startTick)));
                        if (!career.participatedBattleIds.Contains(battleId)) career.participatedBattleIds.Add(battleId);
                        string patientKey = battleId + ":" + patientId;
                        if (!career.treatedPatientKeys.Contains(patientKey))
                        {
                            career.treatedPatientKeys.Add(patientKey);
                            career.totalUniquePatientsTreated++;
                            battle.uniquePatientsTreated++;
                        }
                        for (int i = 1; i <= doctor.effectiveTreatments; i++)
                        {
                            string operationId = relief.reliefId + ":" + doctorId + ":" + patientId + ":" + i;
                            if (!career.processedTreatmentIds.Contains(operationId))
                            {
                                career.processedTreatmentIds.Add(operationId);
                                career.totalEffectiveTends++;
                                battle.effectiveTends++;
                            }
                        }
                        if (patient.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment)
                        {
                            if (!career.successfulPatientKeys.Contains(patientKey))
                            {
                                career.successfulPatientKeys.Add(patientKey);
                                career.totalSuccessfulRescues++;
                                battle.successfulRescues++;
                            }
                            AddUnique(battle.rescuedBattleSideIds, patient.originalBattleSideId);
                            AddUnique(battle.rescuedHistoricalStateIds, patient.historicalStateId);
                            AddUnique(career.rescuedHistoricalStateIds, patient.historicalStateId);
                            if (!career.successfulBattleIds.Contains(battleId)) career.successfulBattleIds.Add(battleId);
                            if (battle.rescuedBattleSideIds.Where(id => !id.NullOrEmpty()).Distinct().Count() >= 2
                                && !career.crossSideBattleIds.Contains(battleId)) career.crossSideBattleIds.Add(battleId);
                        }
                        career.historicalDataIncomplete = career.historicalDataIncomplete ||
                            (doctor.doctor == null && doctor.doctorNameSnapshot.NullOrEmpty());
                        Touch(career, doctor.doctor, Math.Max(0, relief.endTick >= 0 ? relief.endTick : relief.startTick));
                    }
                }
            }
            foreach (HistoricalMedicalCareerRecord career in legacy.MedicalCareers)
            {
                UpdateHonor(career, career.successfulBattleIds.LastOrDefault(), Find.TickManager?.TicksAbs ?? -1, true);
                EvaluateAchievements(career, false);
            }
            legacy.RebuildMedicalCareerIndex();
        }

        public static void ReconcileOnWorldLoad(WorldComponent_HumanitarianLegacy legacy)
        {
            if (legacy == null || RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalCareerArchive == false) return;
            foreach (HistoricalMedicalCareerRecord career in legacy.MedicalCareers)
            {
                if (career == null) continue;
                UpdateHonor(career, career.successfulBattleIds.LastOrDefault(), Find.TickManager?.TicksAbs ?? -1, true);
                EvaluateAchievements(career, false);
            }
            SynchronizeAllPresentPawns();
        }

        public static void SynchronizeMedicalExperience(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null) return;
            List<Hediff> existing = pawn.health.hediffSet.hediffs
                .Where(hediff => hediff?.def?.defName == ExperienceHediffDefName).ToList();
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalExperienceBonuses == false
                || pawn.Faction?.IsPlayer != true || pawn.Dead)
            {
                foreach (Hediff hediff in existing) pawn.health.RemoveHediff(hediff);
                return;
            }
            HistoricalMedicalCareerRecord career = Get(pawn.GetUniqueLoadID());
            HistoricalMedicalHonorDef honor = career == null ? null : HonorForLevel(career.currentHonorLevel);
            if (honor == null)
            {
                foreach (Hediff hediff in existing) pawn.health.RemoveHediff(hediff);
                return;
            }
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(ExperienceHediffDefName);
            if (def == null)
            {
                Log.Error("[RimHistory] Missing HediffDef " + ExperienceHediffDefName + ".");
                return;
            }
            Hediff experience = existing.FirstOrDefault();
            foreach (Hediff duplicate in existing.Skip(1).ToList()) pawn.health.RemoveHediff(duplicate);
            if (experience == null)
            {
                experience = HediffMaker.MakeHediff(def, pawn);
                pawn.health.AddHediff(experience);
            }
            experience.Severity = honor.hediffSeverity;
        }

        public static void SynchronizeAllPresentPawns()
        {
            if (Find.WorldPawns?.AllPawnsAliveOrDead == null) return;
            foreach (Pawn pawn in Find.WorldPawns.AllPawnsAliveOrDead.Where(pawn => pawn != null).ToList())
                if (Get(pawn.GetUniqueLoadID()) != null) SynchronizeMedicalExperience(pawn);
            foreach (Map map in Find.Maps ?? new List<Map>())
                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned.ToList())
                    if (Get(pawn.GetUniqueLoadID()) != null) SynchronizeMedicalExperience(pawn);
        }

        public static void ReevaluateAchievements()
        {
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (legacy == null || RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalCareerAchievements == false) return;
            foreach (HistoricalMedicalCareerRecord career in legacy.MedicalCareers)
                EvaluateAchievements(career, false);
        }

        public static void OnPawnDeath(Pawn pawn)
        {
            HistoricalMedicalCareerRecord career = Get(pawn?.GetUniqueLoadID());
            if (career == null || pawn?.Dead != true) return;
            career.nameSnapshot = PawnName(pawn);
            career.status = HistoricalMedicalCareerStatus.Deceased;
            career.deathTick = Find.TickManager?.TicksAbs ?? -1;
            SynchronizeMedicalExperience(pawn);
        }

        public static void OnPawnFactionChanged(Pawn pawn)
        {
            HistoricalMedicalCareerRecord career = Get(pawn?.GetUniqueLoadID());
            if (career == null || pawn == null) return;
            if (pawn.Dead) { OnPawnDeath(pawn); return; }
            career.status = pawn.Faction?.IsPlayer == true ? HistoricalMedicalCareerStatus.Active
                : HistoricalMedicalCareerStatus.Departed;
            if (pawn.Faction?.IsPlayer == true) SynchronizeMedicalExperience(pawn);
            else SynchronizeMedicalExperience(pawn);
        }

        public static void OnPawnSpawned(Pawn pawn)
        {
            if (pawn == null || Get(pawn.GetUniqueLoadID()) == null) return;
            OnPawnFactionChanged(pawn);
        }

        public static HistoricalMedicalHonorDef HonorForLevel(int level) => level <= 0 ? null
            : DefDatabase<HistoricalMedicalHonorDef>.AllDefsListForReading
                .Where(def => def.honorLevel <= level).OrderByDescending(def => def.honorLevel).FirstOrDefault();

        public static int LevelForSuccessfulRescues(int total) => DefDatabase<HistoricalMedicalHonorDef>.AllDefsListForReading
            .Where(def => total >= def.requiredSuccessfulRescues).Select(def => def.honorLevel).DefaultIfEmpty(0).Max();

        public static int ProgressTowardNext(HistoricalMedicalCareerRecord career, out HistoricalMedicalHonorDef next)
        {
            next = DefDatabase<HistoricalMedicalHonorDef>.AllDefsListForReading
                .Where(def => def.honorLevel > (career?.currentHonorLevel ?? 0))
                .OrderBy(def => def.honorLevel).FirstOrDefault();
            return next == null ? 0 : Math.Max(0, (next.requiredSuccessfulRescues - (career?.totalSuccessfulRescues ?? 0)));
        }

        public static List<HistoricalMedicalCareerAchievementDef> AchievementsFor(HistoricalMedicalCareerRecord career) =>
            DefDatabase<HistoricalMedicalCareerAchievementDef>.AllDefsListForReading
                .Where(def => career?.unlockedAchievementIds?.Contains(def.defName) == true)
                .OrderBy(def => def.displayOrder).ToList();

        public static void PreviewHonor(int level)
        {
            HistoricalMedicalHonorDef honor = HonorForLevel(level);
            if (honor == null) return;
            string title = honor.promotionLetterTitle ?? honor.label;
            string body = honor.promotionLetterBody ?? "预览：{name} 达到 {honor}。";
            body = body.Replace("{name}", "模拟医生").Replace("{honor}", honor.label)
                .Replace("{successfulRescues}", honor.requiredSuccessfulRescues.ToString())
                .Replace("{tendSpeedPercent}", ((honor.tendSpeedFactor - 1f) * 100f).ToString("0"))
                .Replace("{tendQualityPercent}", ((honor.tendQualityFactor - 1f) * 100f).ToString("0"));
            ChoiceLetter letter = LetterMaker.MakeLetter(title, body, LetterDefOf.PositiveEvent, (Faction)null, (Quest)null);
            if (letter != null) Find.LetterStack?.ReceiveLetter(letter);
        }

        public static string Validate(Pawn selectedPawn, bool repair)
        {
            HistoricalMedicalCareerRecord career = Get(selectedPawn?.GetUniqueLoadID());
            if (career == null) return "所选殖民者没有个人医疗档案。";
            int expected = Math.Max(career.currentHonorLevel, LevelForSuccessfulRescues(career.totalSuccessfulRescues));
            int actualHediffs = selectedPawn.health?.hediffSet?.hediffs
                .Count(hediff => hediff?.def?.defName == ExperienceHediffDefName) ?? 0;
            HistoricalMedicalHonorDef expectedHonor = HonorForLevel(expected);
            bool hediffMismatch = expectedHonor == null ? actualHediffs != 0
                : actualHediffs != 1 || Math.Abs(selectedPawn.health.hediffSet.hediffs
                    .FirstOrDefault(hediff => hediff?.def?.defName == ExperienceHediffDefName)?.Severity ?? 0f
                    - expectedHonor.hediffSeverity) > 0.01f;
            bool levelMismatch = career.currentHonorLevel < expected;
            string result = "医生=" + career.colonistPersistentId + " 状态=" + career.status
                + " 治疗人数=" + career.totalUniquePatientsTreated + " 成功救援=" + career.totalSuccessfulRescues
                + " 有效治疗=" + career.totalEffectiveTends + " 荣誉=" + career.currentHonorLevel
                + " 最高=" + career.highestHonorLevel + " Hediff数=" + actualHediffs
                + " 预期Stage=" + expected + " 数据不一致=" + (hediffMismatch || levelMismatch) + ".";
            if (repair)
            {
                if (levelMismatch) UpdateHonor(career, career.successfulBattleIds.LastOrDefault(),
                    Find.TickManager?.TicksAbs ?? -1, true);
                SynchronizeMedicalExperience(selectedPawn);
                result += " 已按现有档案修复Hediff。";
            }
            return result;
        }

        private static HistoricalMedicalHonorPromotionRecord UpdateHonor(HistoricalMedicalCareerRecord career,
            string eventId, int now, bool imported)
        {
            int thresholdLevel = LevelForSuccessfulRescues(career.totalSuccessfulRescues);
            int desired = Math.Max(career.currentHonorLevel, thresholdLevel);
            if (desired <= career.currentHonorLevel)
            {
                career.highestHonorLevel = Math.Max(career.highestHonorLevel, career.currentHonorLevel);
                return null;
            }
            int previous = career.currentHonorLevel;
            career.currentHonorLevel = desired;
            career.highestHonorLevel = Math.Max(career.highestHonorLevel, desired);
            HistoricalMedicalHonorPromotionRecord promotion = new HistoricalMedicalHonorPromotionRecord
            {
                promotionId = "MedicalHonor:" + career.colonistPersistentId + ":" + desired,
                colonistPersistentId = career.colonistPersistentId,
                previousHonorLevel = previous,
                newHonorLevel = desired,
                successfulRescuesAtPromotion = career.totalSuccessfulRescues,
                promotionGameTick = imported ? -1 : now,
                historicalYear = imported || now < 0 ? 0 : HistoricalCalendar.YearBceAt(now),
                historicalEventId = eventId,
                importedFromExistingHistory = imported,
                notificationSent = imported || RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalHonorLetters == false
            };
            if (!career.promotionRecords.Any(item => item.promotionId == promotion.promotionId))
                career.promotionRecords.Add(promotion);
            if (!imported) return promotion;
            return null;
        }

        private static void SendPromotionBatch(List<HistoricalMedicalPromotionNotice> promotions)
        {
            if (promotions == null || promotions.Count == 0
                || RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalHonorLetters == false) return;
            List<string> lines = new List<string>();
            foreach (HistoricalMedicalPromotionNotice notice in promotions)
            {
                if (notice?.career == null || notice.promotion == null || notice.honor == null) continue;
                string name = notice.career.nameSnapshot ?? "殖民者";
                string body = notice.honor.promotionLetterBody;
                if (body.NullOrEmpty())
                    body = "殖民者{name}已经累计参与{successfulRescues}名历史伤员的成功救援。\n\n获得个人荣誉：{honor}。\n医疗治疗速度提高{tendSpeedPercent}%，治疗质量提高{tendQualityPercent}%。";
                body = body.Replace("{name}", name).Replace("{honor}", notice.honor.label)
                    .Replace("{successfulRescues}", notice.promotion.successfulRescuesAtPromotion.ToString())
                    .Replace("{tendSpeedPercent}", ((notice.honor.tendSpeedFactor - 1f) * 100f).ToString("0"))
                    .Replace("{tendQualityPercent}", ((notice.honor.tendQualityFactor - 1f) * 100f).ToString("0"));
                lines.Add(body);
            }
            if (lines.Count == 0) return;
            ChoiceLetter letter = LetterMaker.MakeLetter(promotions.Count == 1
                    ? promotions[0].honor.label : "医疗荣誉晋升",
                string.Join("\n\n", lines), LetterDefOf.PositiveEvent, (Faction)null, (Quest)null);
            if (letter == null) return;
            Find.LetterStack?.ReceiveLetter(letter);
            foreach (HistoricalMedicalPromotionNotice notice in promotions)
                if (notice?.promotion != null) notice.promotion.notificationSent = true;
        }

        private static void EvaluateAchievements(HistoricalMedicalCareerRecord career, bool showNotification = true)
        {
            if (career == null || RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalCareerAchievements == false) return;
            List<string> unlocked = new List<string>();
            foreach (HistoricalMedicalCareerAchievementDef def in DefDatabase<HistoricalMedicalCareerAchievementDef>.AllDefsListForReading
                .Where(def => def != null && !career.unlockedAchievementIds.Contains(def.defName)).OrderBy(def => def.displayOrder))
            {
                int progress = def.conditionType switch
                {
                    "SuccessfulRescues" => career.totalSuccessfulRescues,
                    "CrossSideBattles" => career.crossSideBattleIds.Count,
                    "HistoricalStates" => career.rescuedHistoricalStateIds.Count,
                    "SuccessfulBattles" => career.successfulBattleIds.Count,
                    _ => 0
                };
                if (progress < def.requiredValue) continue;
                career.unlockedAchievementIds.Add(def.defName);
                unlocked.Add(def.label);
            }
            if (showNotification && unlocked.Count > 0 && RimHistory.RimHistoryMod.CurrentSettings?.ShowAchievementNotifications != false)
                Messages.Message((career.nameSnapshot ?? "一名医者") + "获得个人医疗成就：" + string.Join("、", unlocked) + "。",
                    MessageTypeDefOf.PositiveEvent, false);
        }

        private static HistoricalMedicalBattleContribution GetBattle(HistoricalMedicalCareerRecord career,
            string battleId, string reliefId, string eventId, int year)
        {
            HistoricalMedicalBattleContribution battle = career.battleContributions
                .FirstOrDefault(item => item.reliefInstanceId == reliefId
                    && item.colonistPersistentId == career.colonistPersistentId);
            if (battle != null) return battle;
            battle = new HistoricalMedicalBattleContribution
            {
                colonistPersistentId = career.colonistPersistentId,
                historicalEventId = eventId,
                battleInstanceId = reliefId,
                reliefInstanceId = reliefId,
                historicalYear = year
            };
            career.battleContributions.Add(battle);
            return battle;
        }

        private static void Touch(HistoricalMedicalCareerRecord career, Pawn pawn, int now)
        {
            if (career == null) return;
            if (career.firstContributionTick < 0 && now >= 0) career.firstContributionTick = now;
            if (now >= 0) career.lastContributionTick = now;
            if (!PawnName(pawn).NullOrEmpty()) career.nameSnapshot = PawnName(pawn);
            if (pawn != null) career.status = StatusOf(pawn);
        }

        private static HistoricalMedicalCareerStatus StatusOf(Pawn pawn) => pawn == null
            ? HistoricalMedicalCareerStatus.Unknown : pawn.Dead ? HistoricalMedicalCareerStatus.Deceased
            : pawn.Faction?.IsPlayer == true ? HistoricalMedicalCareerStatus.Active : HistoricalMedicalCareerStatus.Departed;

        private static string PawnName(Pawn pawn) => pawn?.Name?.ToStringShort ?? pawn?.LabelShortCap;

        private static void AddUnique(List<string> values, string value)
        {
            if (!value.NullOrEmpty() && !values.Contains(value)) values.Add(value);
        }
    }

    [HarmonyPatch]
    internal static class HistoricalMedicalCareerPawnDeathPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => typeof(Pawn).GetMethods(BindingFlags.Instance
            | BindingFlags.Public | BindingFlags.NonPublic).Where(method => method.Name == "Kill" && !method.IsAbstract);
        private static void Postfix(Pawn __instance) => HistoricalMedicalCareerService.OnPawnDeath(__instance);
    }

    [HarmonyPatch]
    internal static class HistoricalMedicalCareerPawnFactionPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => typeof(Pawn).GetMethods(BindingFlags.Instance
            | BindingFlags.Public | BindingFlags.NonPublic).Where(method => method.Name == "SetFaction" && !method.IsAbstract);
        private static void Postfix(Pawn __instance) => HistoricalMedicalCareerService.OnPawnFactionChanged(__instance);
    }

    [HarmonyPatch]
    internal static class HistoricalMedicalCareerPawnSpawnPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => typeof(Pawn).GetMethods(BindingFlags.Instance
            | BindingFlags.Public | BindingFlags.NonPublic).Where(method => method.Name == "SpawnSetup" && !method.IsAbstract);
        private static void Postfix(Pawn __instance) => HistoricalMedicalCareerService.OnPawnSpawned(__instance);
    }

    internal static class HistoricalMedicalCareerDebugActions
    {
        [DebugAction("HRS", "Inspect medical career for selected colonist")]
        public static void InspectCareer()
        {
            Pawn pawn = Find.Selector?.SelectedObjects?.OfType<Pawn>().FirstOrDefault();
            HistoricalMedicalCareerRecord career = HistoricalMedicalCareerService.Get(pawn?.GetUniqueLoadID());
            if (career == null) { Log.Message("[RimHistory] Selected pawn has no historical medical career record."); return; }
            string stats = pawn == null ? "unknown" : "tendSpeed=" + pawn.GetStatValue(StatDefOf.MedicalTendSpeed)
                + " tendQuality=" + pawn.GetStatValue(StatDefOf.MedicalTendQuality);
            Log.Message("[RimHistory] Medical career id=" + career.colonistPersistentId + " status=" + career.status
                + " treated=" + career.totalUniquePatientsTreated + " rescued=" + career.totalSuccessfulRescues
                + " tends=" + career.totalEffectiveTends + " battles=" + career.participatedBattleIds.Count
                + " successfulBattles=" + career.successfulBattleIds.Count + " states=" + career.rescuedHistoricalStateIds.Count
                + " honor=" + career.currentHonorLevel + " highest=" + career.highestHonorLevel
                + " achievements=" + string.Join(",", career.unlockedAchievementIds) + " hediff="
                + (pawn?.health?.hediffSet?.hediffs?.Count(hediff => hediff.def.defName == HistoricalMedicalCareerService.ExperienceHediffDefName) ?? 0)
                + " stats=" + stats + " inconsistent=" + (pawn != null && HistoricalMedicalCareerService.Validate(pawn, false).Contains("数据不一致=True")) + ".");
        }

        [DebugAction("HRS", "Preview medical honor: field medic")]
        public static void PreviewFieldMedic() => HistoricalMedicalCareerService.PreviewHonor(1);
        [DebugAction("HRS", "Preview medical honor: compassionate healer")]
        public static void PreviewCompassionateHealer() => HistoricalMedicalCareerService.PreviewHonor(2);
        [DebugAction("HRS", "Preview medical honor: healer in troubled times")]
        public static void PreviewHealerInTroubledTimes() => HistoricalMedicalCareerService.PreviewHonor(3);
        [DebugAction("HRS", "Preview medical honor: renowned physician")]
        public static void PreviewRenownedPhysician() => HistoricalMedicalCareerService.PreviewHonor(4);

        [DebugAction("HRS", "Validate medical experience for selected colonist")]
        public static void ValidateSelected()
        {
            Pawn pawn = Find.Selector?.SelectedObjects?.OfType<Pawn>().FirstOrDefault();
            Log.Message("[RimHistory] " + HistoricalMedicalCareerService.Validate(pawn, false));
        }

        [DebugAction("HRS", "Repair medical experience for selected colonist")]
        public static void RepairSelected()
        {
            Pawn pawn = Find.Selector?.SelectedObjects?.OfType<Pawn>().FirstOrDefault();
            Log.Message("[RimHistory] " + HistoricalMedicalCareerService.Validate(pawn, true));
        }
    }
}
