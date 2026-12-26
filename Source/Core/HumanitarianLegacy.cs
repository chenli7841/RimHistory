using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public enum HumanitarianContributionType
    {
        HistoricalPatientEvacuated,
        CrossFactionMedicalRelief,
        HistoricalSoldierBuried,
        CrossFactionBurial,
        BattlefieldBurialCompleted,
        BattlefieldMemorialEstablished,
        HistoricalPersonBuried,
        CeremonialBurialCompleted,
        HistoricalMausoleumEstablished,
        CivilianFamineRelief,
        CivilianPlagueRelief
    }

    public sealed class HumanitarianContributionRuleDef : Def
    {
        public HumanitarianContributionType contributionType;
        public int reputationPerUnit;
    }

    public sealed class HumanitarianReputationRankDef : Def
    {
        public int reputationRequired;
        public string title;
        public int displayOrder;
    }

    public sealed class HumanitarianAchievementCondition
    {
        public string type;
        public int requiredValue;
    }

    public sealed class HumanitarianAchievementDef : Def
    {
        public string category = "MedicalRelief";
        public HumanitarianAchievementCondition condition = new HumanitarianAchievementCondition();
        public int displayOrder;
        public bool hiddenUntilUnlocked;
    }

    public sealed class HumanitarianContributionRecord : IExposable
    {
        public string contributionId;
        public string sourceReportId;
        public string historicalEventId;
        public string historicalBattleId;
        public string battleInstanceId;
        public string historicalCharacterId;
        public HumanitarianContributionType contributionType;
        public int historicalYear;
        public int recordedGameTick;
        public int quantity;
        public int reputationAwarded;
        public string descriptionKey;
        public int targetTileId = -1;
        public List<string> historicalStateIds = new List<string>();
        public List<string> battleSideIds = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref contributionId, "contributionId");
            Scribe_Values.Look(ref sourceReportId, "sourceReportId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref historicalBattleId, "historicalBattleId");
            Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref historicalCharacterId, "historicalCharacterId");
            Scribe_Values.Look(ref contributionType, "contributionType", HumanitarianContributionType.HistoricalPatientEvacuated);
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0);
            Scribe_Values.Look(ref recordedGameTick, "recordedGameTick", -1);
            Scribe_Values.Look(ref quantity, "quantity", 0);
            Scribe_Values.Look(ref reputationAwarded, "reputationAwarded", 0);
            Scribe_Values.Look(ref descriptionKey, "descriptionKey");
            Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_Collections.Look(ref historicalStateIds, "historicalStateIds", LookMode.Value);
            Scribe_Collections.Look(ref battleSideIds, "battleSideIds", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                historicalStateIds = historicalStateIds ?? new List<string>();
                battleSideIds = battleSideIds ?? new List<string>();
            }
        }
    }

    public sealed class HumanitarianAchievementUnlockRecord : IExposable
    {
        public string achievementDefName;
        public string sourceReportId;
        public string historicalEventId;
        public int historicalYear;
        public int unlockedGameTick;

        public void ExposeData()
        {
            Scribe_Values.Look(ref achievementDefName, "achievementDefName");
            Scribe_Values.Look(ref sourceReportId, "sourceReportId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0);
            Scribe_Values.Look(ref unlockedGameTick, "unlockedGameTick", -1);
        }
    }

    public sealed class HumanitarianLifetimeStatistics : IExposable
    {
        public long totalReputation;
        public int totalPatientsRegistered;
        public int totalPatientsTreated;
        public int totalPatientsSuccessfullyEvacuated;
        public int totalPatientsNaturallyEvacuated;
        public int totalPatientsDeceased;
        public int totalReliefOperations;
        public int totalSuccessfulReliefOperations;
        public int totalCrossFactionReliefOperations;
        public int totalMedicineConsumed;
        public int earliestSuccessfulReliefYear;
        public int latestSuccessfulReliefYear;
        public bool hasSuccessfulReliefYear;
        public int bestSingleBattleSuccessfulEvacuations;
        public bool hasBattleWithAllPatientsSaved;
        public List<string> successfulBattleIds = new List<string>();
        public List<string> historicalStateIds = new List<string>();
        public List<string> battleSideIds = new List<string>();
        public List<string> processedReliefReportIds = new List<string>();
        public int totalSoldiersBuried;
        public int earliestBurialYear;
        public int latestBurialYear;
        public bool hasBurialYear;
        public List<string> successfulBurialBattleIds = new List<string>();
        public List<string> burialHistoricalStateIds = new List<string>();
        public List<string> processedBurialReportIds = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref totalReputation, "totalReputation", 0L);
            Scribe_Values.Look(ref totalPatientsRegistered, "totalPatientsRegistered", 0);
            Scribe_Values.Look(ref totalPatientsTreated, "totalPatientsTreated", 0);
            Scribe_Values.Look(ref totalPatientsSuccessfullyEvacuated, "totalPatientsSuccessfullyEvacuated", 0);
            Scribe_Values.Look(ref totalPatientsNaturallyEvacuated, "totalPatientsNaturallyEvacuated", 0);
            Scribe_Values.Look(ref totalPatientsDeceased, "totalPatientsDeceased", 0);
            Scribe_Values.Look(ref totalReliefOperations, "totalReliefOperations", 0);
            Scribe_Values.Look(ref totalSuccessfulReliefOperations, "totalSuccessfulReliefOperations", 0);
            Scribe_Values.Look(ref totalCrossFactionReliefOperations, "totalCrossFactionReliefOperations", 0);
            Scribe_Values.Look(ref totalMedicineConsumed, "totalMedicineConsumed", 0);
            Scribe_Values.Look(ref earliestSuccessfulReliefYear, "earliestSuccessfulReliefYear", 0);
            Scribe_Values.Look(ref latestSuccessfulReliefYear, "latestSuccessfulReliefYear", 0);
            Scribe_Values.Look(ref hasSuccessfulReliefYear, "hasSuccessfulReliefYear", false);
            Scribe_Values.Look(ref bestSingleBattleSuccessfulEvacuations, "bestSingleBattleSuccessfulEvacuations", 0);
            Scribe_Values.Look(ref hasBattleWithAllPatientsSaved, "hasBattleWithAllPatientsSaved", false);
            Scribe_Collections.Look(ref successfulBattleIds, "successfulBattleIds", LookMode.Value);
            Scribe_Collections.Look(ref historicalStateIds, "historicalStateIds", LookMode.Value);
            Scribe_Collections.Look(ref battleSideIds, "battleSideIds", LookMode.Value);
            Scribe_Collections.Look(ref processedReliefReportIds, "processedReliefReportIds", LookMode.Value);
            Scribe_Values.Look(ref totalSoldiersBuried, "totalSoldiersBuried", 0);
            Scribe_Values.Look(ref earliestBurialYear, "earliestBurialYear", 0);
            Scribe_Values.Look(ref latestBurialYear, "latestBurialYear", 0);
            Scribe_Values.Look(ref hasBurialYear, "hasBurialYear", false);
            Scribe_Collections.Look(ref successfulBurialBattleIds, "successfulBurialBattleIds", LookMode.Value);
            Scribe_Collections.Look(ref burialHistoricalStateIds, "burialHistoricalStateIds", LookMode.Value);
            Scribe_Collections.Look(ref processedBurialReportIds, "processedBurialReportIds", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                successfulBattleIds = successfulBattleIds ?? new List<string>();
                historicalStateIds = historicalStateIds ?? new List<string>();
                battleSideIds = battleSideIds ?? new List<string>();
                processedReliefReportIds = processedReliefReportIds ?? new List<string>();
                successfulBurialBattleIds = successfulBurialBattleIds ?? new List<string>();
                burialHistoricalStateIds = burialHistoricalStateIds ?? new List<string>();
                processedBurialReportIds = processedBurialReportIds ?? new List<string>();
            }
        }
    }

    public interface IHumanitarianContributionService
    {
        bool TryRegisterContribution(HumanitarianContributionRecord record);
        long GetTotalReputation();
        HumanitarianLifetimeStatistics GetStatistics();
    }

    /// <summary>Save-wide humanitarian ledger. It owns only persistent snapshots and never retains maps or pawns.</summary>
    public sealed class WorldComponent_HumanitarianLegacy : WorldComponent, IHumanitarianContributionService
    {
        private HumanitarianLifetimeStatistics statistics = new HumanitarianLifetimeStatistics();
        private List<HumanitarianContributionRecord> contributions = new List<HumanitarianContributionRecord>();
        private List<HumanitarianAchievementUnlockRecord> achievementUnlocks = new List<HumanitarianAchievementUnlockRecord>();
        private List<HistoricalGratitudeStoryRecord> gratitudeStories = new List<HistoricalGratitudeStoryRecord>();
        private List<string> settledReliefThoughtKeys = new List<string>();
        private List<HistoricalMedicalCareerRecord> medicalCareers = new List<HistoricalMedicalCareerRecord>();
        [NonSerialized] private Dictionary<string, HistoricalMedicalCareerRecord> medicalCareerIndex;
        [NonSerialized] private bool medicalCareerStartupSyncComplete;
        private int medicalCareerMigrationVersion;
        private bool initialReportMigrationCompleted;

        public WorldComponent_HumanitarianLegacy(World world) : base(world) { }
        public static WorldComponent_HumanitarianLegacy Current => Find.World?.GetComponent<WorldComponent_HumanitarianLegacy>();
        public HumanitarianLifetimeStatistics Statistics => statistics ?? (statistics = new HumanitarianLifetimeStatistics());
        public IReadOnlyList<HumanitarianContributionRecord> Contributions => contributions ?? (contributions = new List<HumanitarianContributionRecord>());
        public IReadOnlyList<HumanitarianAchievementUnlockRecord> AchievementUnlocks => achievementUnlocks ?? (achievementUnlocks = new List<HumanitarianAchievementUnlockRecord>());
        public IReadOnlyList<HistoricalGratitudeStoryRecord> GratitudeStories => gratitudeStories ?? (gratitudeStories = new List<HistoricalGratitudeStoryRecord>());
        public IReadOnlyList<HistoricalMedicalCareerRecord> MedicalCareers => medicalCareers ?? (medicalCareers = new List<HistoricalMedicalCareerRecord>());
        public IReadOnlyList<HumanitarianReliefArchiveEntry> ReliefEntries => BuildReliefEntries();

        public HistoricalMedicalCareerRecord GetMedicalCareer(string colonistId)
        {
            if (colonistId.NullOrEmpty()) return null;
            EnsureMedicalCareerIndex().TryGetValue(colonistId, out HistoricalMedicalCareerRecord record);
            return record;
        }

        public HistoricalMedicalCareerRecord GetOrCreateMedicalCareer(string colonistId, string name,
            HistoricalMedicalCareerStatus status)
        {
            if (colonistId.NullOrEmpty()) return null;
            HistoricalMedicalCareerRecord record = GetMedicalCareer(colonistId);
            if (record == null)
            {
                record = new HistoricalMedicalCareerRecord { colonistPersistentId = colonistId, nameSnapshot = name, status = status };
                AddMedicalCareer(record);
            }
            else
            {
                if (!name.NullOrEmpty()) record.nameSnapshot = name;
                if (status != HistoricalMedicalCareerStatus.Unknown) record.status = status;
            }
            return record;
        }

        public void AddMedicalCareer(HistoricalMedicalCareerRecord record)
        {
            if (record == null || record.colonistPersistentId.NullOrEmpty()) return;
            medicalCareers = medicalCareers ?? new List<HistoricalMedicalCareerRecord>();
            if (medicalCareers.Any(item => item?.colonistPersistentId == record.colonistPersistentId)) return;
            medicalCareers.Add(record);
            EnsureMedicalCareerIndex()[record.colonistPersistentId] = record;
        }

        private Dictionary<string, HistoricalMedicalCareerRecord> EnsureMedicalCareerIndex()
        {
            if (medicalCareerIndex != null) return medicalCareerIndex;
            medicalCareerIndex = new Dictionary<string, HistoricalMedicalCareerRecord>();
            foreach (HistoricalMedicalCareerRecord record in medicalCareers ?? new List<HistoricalMedicalCareerRecord>())
                if (record != null && !record.colonistPersistentId.NullOrEmpty() && !medicalCareerIndex.ContainsKey(record.colonistPersistentId))
                    medicalCareerIndex.Add(record.colonistPersistentId, record);
            return medicalCareerIndex;
        }

        public void RebuildMedicalCareerIndex()
        {
            medicalCareers = (medicalCareers ?? new List<HistoricalMedicalCareerRecord>())
                .Where(record => record != null && !record.colonistPersistentId.NullOrEmpty())
                .GroupBy(record => record.colonistPersistentId).Select(group => group.First()).ToList();
            medicalCareerIndex = null;
            EnsureMedicalCareerIndex();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref statistics, "humanitarianLifetimeStatistics");
            Scribe_Collections.Look(ref contributions, "humanitarianContributionLedger", LookMode.Deep);
            Scribe_Collections.Look(ref achievementUnlocks, "humanitarianAchievementUnlocks", LookMode.Deep);
            Scribe_Collections.Look(ref gratitudeStories, "historicalGratitudeStories", LookMode.Deep);
            Scribe_Collections.Look(ref settledReliefThoughtKeys, "settledReliefThoughtKeys", LookMode.Value);
            Scribe_Collections.Look(ref medicalCareers, "historicalMedicalCareers", LookMode.Deep);
            Scribe_Values.Look(ref medicalCareerMigrationVersion, "historicalMedicalCareerMigrationVersion", 0);
            Scribe_Values.Look(ref initialReportMigrationCompleted, "humanitarianInitialReportMigrationCompleted", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                statistics = statistics ?? new HumanitarianLifetimeStatistics();
                contributions = contributions ?? new List<HumanitarianContributionRecord>();
                achievementUnlocks = achievementUnlocks ?? new List<HumanitarianAchievementUnlockRecord>();
                gratitudeStories = gratitudeStories ?? new List<HistoricalGratitudeStoryRecord>();
                gratitudeStories.RemoveAll(record => record == null || record.storyId.NullOrEmpty());
                settledReliefThoughtKeys = settledReliefThoughtKeys ?? new List<string>();
                medicalCareers = medicalCareers ?? new List<HistoricalMedicalCareerRecord>();
                RebuildMedicalCareerIndex();
                contributions.RemoveAll(record => record == null || record.contributionId.NullOrEmpty());
                achievementUnlocks.RemoveAll(record => record == null || record.achievementDefName.NullOrEmpty());
            }
        }

        public override void WorldComponentTick()
        {
            if (!medicalCareerStartupSyncComplete)
            {
                HistoricalMedicalCareerService.ReconcileOnWorldLoad(this);
                medicalCareerStartupSyncComplete = true;
            }
            if (!initialReportMigrationCompleted)
            {
                ReconcileHistoricalReliefReports(false);
                initialReportMigrationCompleted = true;
            }
            if (medicalCareerMigrationVersion < HistoricalMedicalCareerService.MigrationVersion
                && RimHistory.RimHistoryMod.CurrentSettings?.EnableMedicalCareerArchive != false
                && HistoricalEventManager.Current != null)
            {
                HistoricalMedicalCareerService.ImportExistingHistory(this);
                medicalCareerMigrationVersion = HistoricalMedicalCareerService.MigrationVersion;
                HistoricalMedicalCareerService.SynchronizeAllPresentPawns();
            }
        }

        public bool TryRegisterContribution(HumanitarianContributionRecord record)
        {
            if (record == null || record.contributionId.NullOrEmpty() || record.sourceReportId.NullOrEmpty()
                || record.quantity <= 0 || record.reputationAwarded < 0 || contributions.Any(item => item.contributionId == record.contributionId))
                return false;
            if (record.contributionType != HumanitarianContributionType.HistoricalPatientEvacuated
                && record.contributionType != HumanitarianContributionType.CrossFactionMedicalRelief) return false;
            HistoricalReliefReport source = FindReport(record.sourceReportId);
            if (source == null) return false;
            HistoricalEventInstance sourceInstance = HistoricalEventManager.Current?.AllInstances.FirstOrDefault(instance =>
                instance?.humanitarianRelief?.report?.reliefInstanceId == record.sourceReportId);
            List<string> sides = ResolveBattleSides(record.sourceReportId);
            List<HistoricalReliefPatientRecord> rescuedPatients = (sourceInstance?.humanitarianRelief?.patients
                ?? new List<HistoricalReliefPatientRecord>()).Where(patient =>
                    patient?.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment).ToList();
            List<string> expectedStates = rescuedPatients.Select(patient => StateIdFor(patient, sourceInstance))
                .Where(id => !id.NullOrEmpty()).Distinct().ToList();
            List<string> expectedSides = rescuedPatients.Select(patient => SideIdFor(patient, sourceInstance))
                .Where(id => !id.NullOrEmpty()).Distinct().ToList();
            string expectedId = record.contributionType == HumanitarianContributionType.HistoricalPatientEvacuated
                ? "MedicalRelief:" + record.sourceReportId + ":SuccessfulPatients"
                : "MedicalRelief:" + record.sourceReportId + ":CrossFactionBonus";
            HumanitarianContributionRuleDef rule = RuleFor(record.contributionType);
            int expectedQuantity = record.contributionType == HumanitarianContributionType.HistoricalPatientEvacuated
                ? source.successfullyEvacuatedPatients : 1;
            int expectedReward = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation == false
                ? 0 : Math.Max(0, rule?.reputationPerUnit ?? 0) * expectedQuantity;
            bool valid = record.contributionId == expectedId && record.historicalEventId == source.historicalEventId
                && record.quantity == expectedQuantity && record.reputationAwarded == expectedReward
                && sourceInstance != null && record.historicalBattleId == sourceInstance.eventId
                && record.battleInstanceId == sourceInstance.humanitarianRelief?.reliefId
                && record.targetTileId == sourceInstance.targetTileId
                && SameIdentitySet(record.historicalStateIds, expectedStates)
                && SameIdentitySet(record.battleSideIds, expectedSides)
                && (record.contributionType == HumanitarianContributionType.HistoricalPatientEvacuated
                    ? record.quantity > 0 : record.quantity == 1 && source.successfullyEvacuatedPatients > 0
                        && sourceInstance?.humanitarianRelief != null && sides.Count >= 2);
            if (!valid) return false;
            contributions.Add(record);
            statistics.totalReputation += record.reputationAwarded;
            return true;
        }

        public void RegisterHistoricalBurial(HistoricalEventInstance instance, HistoricalBurialTask task,
            HistoricalBurialRecord burial, HumanitarianContributionType type, int requestedReward)
        {
            if (instance == null || task == null || burial == null || !burial.eligibleForBurialContribution
                || burial.playerResponsibleForDeath || burial.historicalParticipantId.NullOrEmpty()) return;
            string id = "HistoricalBurial:" + task.burialTaskId + ":" + burial.historicalParticipantId + ":" + type;
            if (contributions.Any(item => item.contributionId == id)) return;
            bool reputationEnabled = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation != false
                && RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialReputation != false;
            int reward = reputationEnabled ? Math.Max(0, requestedReward) : 0;
            int year = HistoricalCalendar.YearBceAt(instance.scheduledTick);
            contributions.Add(new HumanitarianContributionRecord
            {
                contributionId = id, sourceReportId = task.burialTaskId, historicalEventId = instance.eventId,
                historicalBattleId = instance.eventId, battleInstanceId = task.battleInstanceId,
                contributionType = type, historicalYear = year, recordedGameTick = Find.TickManager?.TicksAbs ?? -1,
                quantity = 1, reputationAwarded = reward, targetTileId = instance.targetTileId,
                descriptionKey = type.ToString(), historicalStateIds = new List<string> { burial.originalHistoricalStateId },
                battleSideIds = new List<string> { burial.originalBattleSideId }
            });
            Statistics.totalReputation += reward;
            if (type == HumanitarianContributionType.HistoricalSoldierBuried)
            {
                Statistics.totalSoldiersBuried++;
                if (!burial.originalHistoricalStateId.NullOrEmpty() && !Statistics.burialHistoricalStateIds.Contains(burial.originalHistoricalStateId))
                    Statistics.burialHistoricalStateIds.Add(burial.originalHistoricalStateId);
                if (!Statistics.successfulBurialBattleIds.Contains(instance.eventId)) Statistics.successfulBurialBattleIds.Add(instance.eventId);
                if (!Statistics.hasBurialYear) { Statistics.earliestBurialYear = year; Statistics.latestBurialYear = year; Statistics.hasBurialYear = true; }
                else { Statistics.earliestBurialYear = Math.Max(Statistics.earliestBurialYear, year); Statistics.latestBurialYear = Math.Min(Statistics.latestBurialYear, year); }
                EvaluateBurialLifetimeAchievements(instance, task);
            }
        }

        public void RegisterBurialBonus(HistoricalEventInstance instance, HistoricalBurialTask task,
            HumanitarianContributionType type, int requestedReward, string suffix)
        {
            if (instance == null || task == null || suffix.NullOrEmpty()) return;
            string id = "HistoricalBurial:" + task.burialTaskId + ":Bonus:" + suffix;
            if (contributions.Any(item => item.contributionId == id)) return;
            bool reputationEnabled = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation != false
                && RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialReputation != false;
            int reward = reputationEnabled ? Math.Max(0, requestedReward) : 0;
            contributions.Add(new HumanitarianContributionRecord { contributionId = id, sourceReportId = task.burialTaskId,
                historicalEventId = instance.eventId, historicalBattleId = instance.eventId, battleInstanceId = task.battleInstanceId,
                contributionType = type, historicalYear = HistoricalCalendar.YearBceAt(instance.scheduledTick),
                recordedGameTick = Find.TickManager?.TicksAbs ?? -1, quantity = 1, reputationAwarded = reward,
                targetTileId = instance.targetTileId, descriptionKey = suffix });
            Statistics.totalReputation += reward;
        }

        public int RegisterHistoricalPersonBurial(HistoricalEventInstance instance, HistoricalBattleParticipantRecord participant,
            int requestedReward, string sourceId)
        {
            if (instance == null || participant == null || participant.historicalCharacterId.NullOrEmpty()
                || participant.playerResponsibleForDeath || sourceId.NullOrEmpty()) return 0;
            string id = "HistoricalPersonBurial:" + participant.historicalCharacterId;
            HumanitarianContributionRecord existing = contributions.FirstOrDefault(item => item.contributionId == id);
            if (existing != null) return existing.reputationAwarded;
            bool enabled = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation != false
                && RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialReputation != false;
            int reward = enabled ? Math.Max(0, requestedReward) : 0;
            contributions.Add(new HumanitarianContributionRecord
            {
                contributionId = id, sourceReportId = sourceId, historicalEventId = instance.eventId,
                historicalBattleId = instance.eventId, battleInstanceId = instance.eventId + ":" + instance.targetTileId,
                historicalCharacterId = participant.historicalCharacterId, contributionType = HumanitarianContributionType.HistoricalPersonBuried,
                historicalYear = HistoricalCalendar.YearBceAt(instance.scheduledTick), recordedGameTick = Find.TickManager?.TicksAbs ?? -1,
                quantity = 1, reputationAwarded = reward, targetTileId = instance.targetTileId,
                descriptionKey = "HistoricalPersonBuried", historicalStateIds = new List<string> { participant.originalHistoricalStateId }
            });
            Statistics.totalReputation += reward;
            return reward;
        }

        public int RegisterCeremonialBurial(HistoricalEventInstance instance, HistoricalCeremonialBurialTask task,
            HistoricalCeremonialBurialDef def, HistoricalBurialRank rank, int cumulativeTarget)
        {
            if (instance == null || task == null || def == null || task.historicalCharacterId.NullOrEmpty()
                || HistoricalReliefUtility.ParticipantFor(task.targetPawn)?.playerResponsibleForDeath == true) return 0;
            string id = "CeremonialBurial:" + task.historicalCharacterId;
            HumanitarianContributionRecord existing = contributions.FirstOrDefault(item => item.contributionId == id);
            if (existing != null) return existing.reputationAwarded;
            int previouslyAwarded = contributions.Where(item => item.historicalCharacterId == task.historicalCharacterId
                && (item.contributionType == HumanitarianContributionType.HistoricalPersonBuried
                    || item.contributionType == HumanitarianContributionType.CeremonialBurialCompleted)).Sum(item => item.reputationAwarded);
            bool enabled = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation != false
                && RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialReputation != false;
            int requested = Math.Max(0, cumulativeTarget - previouslyAwarded);
            int reward = enabled ? requested : 0;
            contributions.Add(new HumanitarianContributionRecord
            {
                contributionId = id, sourceReportId = task.taskId, historicalEventId = instance.eventId,
                historicalBattleId = instance.eventId, battleInstanceId = task.battleInstanceId,
                historicalCharacterId = task.historicalCharacterId, contributionType = HumanitarianContributionType.CeremonialBurialCompleted,
                historicalYear = task.historicalYear, recordedGameTick = Find.TickManager?.TicksAbs ?? -1,
                quantity = 1, reputationAwarded = reward, targetTileId = task.tileId,
                descriptionKey = def.defName + ":" + rank, historicalStateIds = new List<string> { task.originalHistoricalStateId }
            });
            Statistics.totalReputation += reward;
            return reward;
        }

        public int HistoricalPersonBurialReputation(string historicalCharacterId) => contributions
            .Where(item => item.historicalCharacterId == historicalCharacterId
                && (item.contributionType == HumanitarianContributionType.HistoricalPersonBuried
                    || item.contributionType == HumanitarianContributionType.CeremonialBurialCompleted))
            .Sum(item => item.reputationAwarded);

        public void RegisterCeremonialCombination(HistoricalEventInstance instance, string uniqueContributionId, int requestedReward)
        {
            if (instance == null || uniqueContributionId.NullOrEmpty() || contributions.Any(item => item.contributionId == uniqueContributionId)) return;
            bool enabled = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation != false
                && RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialReputation != false;
            int reward = enabled ? Math.Max(0, requestedReward) : 0;
            contributions.Add(new HumanitarianContributionRecord
            {
                contributionId = uniqueContributionId, sourceReportId = uniqueContributionId,
                historicalEventId = instance.eventId, historicalBattleId = instance.eventId,
                battleInstanceId = instance.eventId + ":" + instance.targetTileId,
                contributionType = HumanitarianContributionType.CeremonialBurialCompleted,
                historicalYear = HistoricalCalendar.YearBceAt(instance.scheduledTick),
                recordedGameTick = Find.TickManager?.TicksAbs ?? -1, quantity = 1,
                reputationAwarded = reward, targetTileId = instance.targetTileId, descriptionKey = uniqueContributionId
            });
            Statistics.totalReputation += reward;
        }

        public void UnlockCeremonialAchievement(string defName, string sourceId, string eventId, int year, bool silent = false)
        {
            HumanitarianAchievementDef def = DefDatabase<HumanitarianAchievementDef>.GetNamedSilentFail(defName);
            if (def == null || achievementUnlocks.Any(item => item.achievementDefName == defName)
                || RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianAchievements == false) return;
            achievementUnlocks.Add(new HumanitarianAchievementUnlockRecord { achievementDefName = defName,
                sourceReportId = sourceId, historicalEventId = eventId, historicalYear = year,
                unlockedGameTick = Find.TickManager?.TicksAbs ?? -1 });
            if (!silent && RimHistory.RimHistoryMod.CurrentSettings?.ShowAchievementNotifications != false)
                Messages.Message("解锁历史人道主义成就：" + def.label, MessageTypeDefOf.PositiveEvent, false);
        }

        public void ProcessBurialReport(HistoricalEventInstance instance, HistoricalBurialTask task, HistoricalBurialReport report)
        {
            if (instance == null || task == null || report == null || report.burialTaskId.NullOrEmpty()
                || Statistics.processedBurialReportIds.Contains(report.burialTaskId)) return;
            Statistics.processedBurialReportIds.Add(report.burialTaskId);
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianAchievements != false
                && RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialAchievements != false)
                EvaluateBurialLifetimeAchievements(instance, task);
        }

        public void UnlockBurialAchievement(HumanitarianAchievementDef def, HistoricalBurialTask task, HistoricalEventInstance instance)
        {
            if (def == null || task == null || instance == null
                || RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianAchievements == false
                || achievementUnlocks.Any(item => item.achievementDefName == def.defName)) return;
            achievementUnlocks.Add(new HumanitarianAchievementUnlockRecord { achievementDefName = def.defName,
                sourceReportId = task.burialTaskId, historicalEventId = instance.eventId,
                historicalYear = HistoricalCalendar.YearBceAt(instance.scheduledTick), unlockedGameTick = Find.TickManager?.TicksAbs ?? -1 });
            if (RimHistory.RimHistoryMod.CurrentSettings?.ShowAchievementNotifications != false)
                Messages.Message("解锁历史人道主义成就：" + def.label, MessageTypeDefOf.PositiveEvent, false);
        }

        public bool HasBurialMood(string taskId, string pawnId, int atLeastRank) =>
            settledReliefThoughtKeys.Any(key => key.StartsWith("BurialThought:" + taskId + ":" + pawnId + ":", StringComparison.Ordinal)
                && int.TryParse(key.Substring(key.LastIndexOf(':') + 1), out int rank) && rank >= atLeastRank);

        public void MarkBurialMood(string taskId, string pawnId, int rank)
        {
            if (taskId.NullOrEmpty() || pawnId.NullOrEmpty()) return;
            string key = "BurialThought:" + taskId + ":" + pawnId + ":" + rank;
            if (!settledReliefThoughtKeys.Contains(key)) settledReliefThoughtKeys.Add(key);
        }

        private void EvaluateBurialLifetimeAchievements(HistoricalEventInstance instance, HistoricalBurialTask task)
        {
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianAchievements == false
                || RimHistory.RimHistoryMod.CurrentSettings?.EnableBurialAchievements == false) return;
            foreach (HumanitarianAchievementDef achievement in DefDatabase<HumanitarianAchievementDef>.AllDefsListForReading
                .Where(def => def?.category == "HistoricalBurialLifetime" && def.condition != null))
                if (!achievementUnlocks.Any(item => item.achievementDefName == achievement.defName)
                    && ProgressFor(achievement) >= Math.Max(1, achievement.condition.requiredValue))
                    UnlockBurialAchievement(achievement, task, instance);
        }

        public long GetTotalReputation() => Statistics.totalReputation;
        public HumanitarianLifetimeStatistics GetStatistics() => Statistics;

        public HumanitarianReputationRankDef CurrentRank => DefDatabase<HumanitarianReputationRankDef>.AllDefsListForReading
            .Where(def => def != null && Statistics.totalReputation >= def.reputationRequired)
            .OrderByDescending(def => def.reputationRequired).FirstOrDefault();

        public HumanitarianReputationRankDef NextRank => DefDatabase<HumanitarianReputationRankDef>.AllDefsListForReading
            .Where(def => def != null && Statistics.totalReputation < def.reputationRequired)
            .OrderBy(def => def.reputationRequired).FirstOrDefault();

        public int ProgressFor(HumanitarianAchievementDef def)
        {
            if (def?.condition == null) return 0;
            if (achievementUnlocks.Any(record => record.achievementDefName == def.defName)) return Math.Max(1, def.condition.requiredValue);
            string type = def.condition.type;
            HumanitarianLifetimeStatistics stats = Statistics;
            switch (type)
            {
                case "TotalSoldiersBuried": return stats.totalSoldiersBuried;
                case "DistinctBurialHistoricalStates": return stats.burialHistoricalStateIds.Count;
                case "DistinctBurialBattles": return stats.successfulBurialBattleIds.Count;
                case "BurialHistoricalYearSpan": return stats.hasBurialYear ? Math.Abs(stats.latestBurialYear - stats.earliestBurialYear) : 0;
                case "TotalPatientsSaved": return stats.totalPatientsSuccessfullyEvacuated;
                case "PatientsSavedInSingleBattle": return stats.bestSingleBattleSuccessfulEvacuations;
                case "DistinctBattlesWithSuccessfulRelief": return stats.successfulBattleIds.Count;
                case "DistinctHistoricalStatesSaved": return stats.historicalStateIds.Count;
                case "DistinctBattleSidesSaved":
                case "AllBattleSidesSaved": return stats.battleSideIds.Count;
                case "CrossFactionReliefOperations": return stats.totalCrossFactionReliefOperations;
                case "AllRegisteredPatientsSaved": return stats.hasBattleWithAllPatientsSaved ? def.condition.requiredValue : 0;
                case "HistoricalYearSpan": return stats.hasSuccessfulReliefYear
                    ? Math.Abs(stats.latestSuccessfulReliefYear - stats.earliestSuccessfulReliefYear) : 0;
                case "HumanitarianReputationReached": return (int)Math.Min(int.MaxValue, stats.totalReputation);
                case "GratitudeLettersSent": return GratitudeStories.Count(story => story.letterSent);
                case "PersonalStoriesRecorded": return GratitudeStories.Count(story => !story.personalNameSnapshot.NullOrEmpty());
                case "GratitudeStatesSaved": return GratitudeStories.Where(story => !story.historicalStateId.NullOrEmpty())
                    .Select(story => story.historicalStateId).Distinct().Count();
                case "GratitudeStoriesRecorded": return GratitudeStories.Count;
                default: return 0;
            }
        }

        public IReadOnlyList<HumanitarianReliefArchiveEntry> BuildReliefEntries()
        {
            HistoricalEventManager eventManager = HistoricalEventManager.Current;
            if (eventManager == null) return Array.Empty<HumanitarianReliefArchiveEntry>();
            return eventManager.AllInstances.Where(instance => instance?.humanitarianRelief?.report != null)
                .Select(instance => new HumanitarianReliefArchiveEntry(instance, instance.humanitarianRelief.report,
                    Contributions.Where(record => record.sourceReportId == instance.humanitarianRelief.report.reliefInstanceId).ToList()))
                .OrderBy(entry => entry.Report.startTick < 0 ? long.MaxValue : entry.Instance.scheduledTick)
                .ToList();
        }

        public HumanitarianReliefArchiveEntry FindReliefEntry(string reportId) =>
            BuildReliefEntries().FirstOrDefault(entry => entry.Report?.reliefInstanceId == reportId);

        public void ReconcileHistoricalReliefReports(bool showNotifications)
        {
            HistoricalEventManager eventManager = HistoricalEventManager.Current;
            if (eventManager == null) return;
            foreach (HistoricalEventInstance instance in eventManager.AllInstances.ToList())
            {
                HistoricalReliefInstance relief = instance?.humanitarianRelief;
                if (relief?.report == null || relief.report.reliefInstanceId.NullOrEmpty()
                    || Statistics.processedReliefReportIds.Contains(relief.report.reliefInstanceId)) continue;
                ProcessReliefReport(instance, relief, relief.report, showNotifications);
            }
        }

        public void ProcessReliefReport(HistoricalEventInstance instance, HistoricalReliefInstance relief,
            HistoricalReliefReport report, bool showNotifications = true)
        {
            if (instance == null || relief == null || report == null || report.reliefInstanceId.NullOrEmpty()
                || Statistics.processedReliefReportIds.Contains(report.reliefInstanceId)) return;
            HumanitarianReputationRankDef previousRank = CurrentRank;
            int year = HistoricalCalendar.YearBceAt(instance.scheduledTick);
            List<HistoricalReliefPatientRecord> patients = relief.patients ?? new List<HistoricalReliefPatientRecord>();
            List<string> rescuedStates = patients.Where(patient => patient?.state == HistoricalReliefPatientState.Evacuated
                    && patient.receivedPlayerTreatment).Select(patient => StateIdFor(patient, instance))
                .Where(id => !id.NullOrEmpty()).Distinct().ToList();
            List<string> rescuedSides = patients.Where(patient => patient?.state == HistoricalReliefPatientState.Evacuated
                    && patient.receivedPlayerTreatment).Select(patient => SideIdFor(patient, instance))
                .Where(id => !id.NullOrEmpty()).Distinct().ToList();
            string battleId = instance.eventId;
            int recordedTick = Find.TickManager?.TicksAbs ?? 0;

            if (report.successfullyEvacuatedPatients > 0)
            {
                HumanitarianContributionRuleDef patientRule = RuleFor(HumanitarianContributionType.HistoricalPatientEvacuated);
                int reward = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation == false
                    ? 0 : Math.Max(0, patientRule?.reputationPerUnit ?? 0) * report.successfullyEvacuatedPatients;
                if (patientRule == null) Log.Error("[RimHistory] Missing humanitarian contribution rule for successfully evacuated patients.");
                TryRegisterContribution(new HumanitarianContributionRecord
                {
                    contributionId = "MedicalRelief:" + report.reliefInstanceId + ":SuccessfulPatients",
                    sourceReportId = report.reliefInstanceId,
                    historicalEventId = instance.eventId,
                    historicalBattleId = battleId,
                    battleInstanceId = relief.reliefId,
                    contributionType = HumanitarianContributionType.HistoricalPatientEvacuated,
                    historicalYear = year,
                    recordedGameTick = recordedTick,
                    quantity = report.successfullyEvacuatedPatients,
                    reputationAwarded = reward,
                    descriptionKey = "HRS_Contribution_SuccessfulPatients",
                    targetTileId = instance.targetTileId,
                    historicalStateIds = rescuedStates,
                    battleSideIds = rescuedSides
                });
            }
            if (rescuedSides.Count >= 2)
            {
                HumanitarianContributionRuleDef crossRule = RuleFor(HumanitarianContributionType.CrossFactionMedicalRelief);
                int reward = RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianReputation == false
                    ? 0 : Math.Max(0, crossRule?.reputationPerUnit ?? 0);
                if (crossRule == null) Log.Error("[RimHistory] Missing humanitarian contribution rule for cross-side relief.");
                TryRegisterContribution(new HumanitarianContributionRecord
                {
                    contributionId = "MedicalRelief:" + report.reliefInstanceId + ":CrossFactionBonus",
                    sourceReportId = report.reliefInstanceId,
                    historicalEventId = instance.eventId,
                    historicalBattleId = battleId,
                    battleInstanceId = relief.reliefId,
                    contributionType = HumanitarianContributionType.CrossFactionMedicalRelief,
                    historicalYear = year,
                    recordedGameTick = recordedTick,
                    quantity = 1,
                    reputationAwarded = reward,
                    descriptionKey = "HRS_Contribution_CrossFactionRelief",
                    targetTileId = instance.targetTileId,
                    historicalStateIds = rescuedStates,
                    battleSideIds = rescuedSides
                });
            }

            statistics.totalPatientsRegistered += Math.Max(0, report.initialPatients);
            statistics.totalPatientsTreated += Math.Max(0, report.treatedPatients);
            statistics.totalPatientsSuccessfullyEvacuated += Math.Max(0, report.successfullyEvacuatedPatients);
            statistics.totalPatientsNaturallyEvacuated += Math.Max(0, report.naturallyEvacuatedPatients);
            statistics.totalPatientsDeceased += Math.Max(0, report.deceasedPatients);
            statistics.totalReliefOperations++;
            statistics.totalMedicineConsumed += Math.Max(0, report.medicineConsumed);
            if (report.successfullyEvacuatedPatients > 0)
            {
                statistics.totalSuccessfulReliefOperations++;
                if (!statistics.successfulBattleIds.Contains(battleId)) statistics.successfulBattleIds.Add(battleId);
                statistics.bestSingleBattleSuccessfulEvacuations = Math.Max(statistics.bestSingleBattleSuccessfulEvacuations,
                    report.successfullyEvacuatedPatients);
                if (!statistics.hasSuccessfulReliefYear)
                {
                    statistics.earliestSuccessfulReliefYear = year;
                    statistics.latestSuccessfulReliefYear = year;
                    statistics.hasSuccessfulReliefYear = true;
                }
                else
                {
                    statistics.earliestSuccessfulReliefYear = Math.Max(statistics.earliestSuccessfulReliefYear, year);
                    statistics.latestSuccessfulReliefYear = Math.Min(statistics.latestSuccessfulReliefYear, year);
                }
                foreach (string id in rescuedStates)
                    if (!statistics.historicalStateIds.Contains(id)) statistics.historicalStateIds.Add(id);
                foreach (string id in rescuedSides)
                    if (!statistics.battleSideIds.Contains(id)) statistics.battleSideIds.Add(id);
                if (rescuedSides.Count >= 2) statistics.totalCrossFactionReliefOperations++;
                if (report.initialPatients >= 10 && report.successfullyEvacuatedPatients == report.initialPatients
                    && report.naturallyEvacuatedPatients == 0 && report.deceasedPatients == 0
                    && report.withdrawnPatients == 0 && report.unresolvedPatients == 0)
                    statistics.hasBattleWithAllPatientsSaved = true;
            }
            Statistics.processedReliefReportIds.Add(report.reliefInstanceId);
            List<HumanitarianAchievementUnlockRecord> unlocked = EvaluateAchievements(report, instance, year);
            if (showNotifications) SendSettlementNotifications(instance, report, previousRank, unlocked);
        }

        public void RebuildStatisticsFromRecords()
        {
            long reputationFromLedger = contributions.Sum(record => (long)Math.Max(0, record.reputationAwarded));
            HumanitarianLifetimeStatistics old = Statistics;
            var rebuilt = new HumanitarianLifetimeStatistics { totalReputation = reputationFromLedger };
            statistics = rebuilt;
            contributions.RemoveAll(record => record == null || record.sourceReportId.NullOrEmpty());
            if (HumanitarianEventManagerCurrent(out HistoricalEventManager manager))
            {
                foreach (HistoricalEventInstance instance in manager.AllInstances)
                {
                    HistoricalBurialTask burialTask = instance?.historicalBurial;
                    if (burialTask != null)
                    {
                        foreach (HistoricalBurialRecord burial in burialTask.burialRecords.Where(record => record.eligibleForBurialContribution
                            && record.hasGrantedBurialContribution))
                        {
                            rebuilt.totalSoldiersBuried++;
                            if (!burial.originalHistoricalStateId.NullOrEmpty() && !rebuilt.burialHistoricalStateIds.Contains(burial.originalHistoricalStateId))
                                rebuilt.burialHistoricalStateIds.Add(burial.originalHistoricalStateId);
                        }
                        if (burialTask.burialRecords.Any(record => record.eligibleForBurialContribution && record.hasGrantedBurialContribution))
                        {
                            rebuilt.successfulBurialBattleIds.Add(instance.eventId);
                            int burialYear = HistoricalCalendar.YearBceAt(instance.scheduledTick);
                            if (!rebuilt.hasBurialYear) { rebuilt.earliestBurialYear = burialYear; rebuilt.latestBurialYear = burialYear; rebuilt.hasBurialYear = true; }
                            else { rebuilt.earliestBurialYear = Math.Max(rebuilt.earliestBurialYear, burialYear); rebuilt.latestBurialYear = Math.Min(rebuilt.latestBurialYear, burialYear); }
                        }
                        if (burialTask.reportFinalized && !burialTask.burialTaskId.NullOrEmpty())
                            rebuilt.processedBurialReportIds.Add(burialTask.burialTaskId);
                    }
                    HistoricalReliefReport report = instance?.humanitarianRelief?.report;
                    if (report == null) continue;
                    HistoricalReliefInstance relief = instance.humanitarianRelief;
                    int year = HistoricalCalendar.YearBceAt(instance.scheduledTick);
                    List<HistoricalReliefPatientRecord> patients = relief.patients ?? new List<HistoricalReliefPatientRecord>();
                    List<string> states = patients.Where(patient => patient?.state == HistoricalReliefPatientState.Evacuated
                            && patient.receivedPlayerTreatment).Select(patient => StateIdFor(patient, instance))
                        .Where(id => !id.NullOrEmpty()).Distinct().ToList();
                    List<string> sides = patients.Where(patient => patient?.state == HistoricalReliefPatientState.Evacuated
                            && patient.receivedPlayerTreatment).Select(patient => SideIdFor(patient, instance))
                        .Where(id => !id.NullOrEmpty()).Distinct().ToList();
                    ApplyReportStatistics(instance.eventId, report, year, states, sides);
                    rebuilt.processedReliefReportIds.Add(report.reliefInstanceId);
                }
            }
            rebuilt.totalReputation = reputationFromLedger;
            Log.Message("[RimHistory] Humanitarian statistics rebuilt from " + rebuilt.processedReliefReportIds.Count
                + " report(s) and " + contributions.Count + " contribution record(s). Previous score " + old.totalReputation
                + ", ledger score " + reputationFromLedger + ".");
        }

        public bool AddGratitudeStory(HistoricalGratitudeStoryRecord story)
        {
            if (story == null || story.storyId.NullOrEmpty()
                || GratitudeStories.Any(existing => existing.storyId == story.storyId)) return false;
            gratitudeStories.Add(story);
            EvaluateGratitudeStoryAchievements(story);
            return true;
        }

        public bool HasSettledReliefThoughts(string reliefId) =>
            !reliefId.NullOrEmpty() && settledReliefThoughtKeys.Contains("ReliefThoughtReport:" + reliefId);

        public void MarkReliefThoughtsSettled(string reliefId)
        {
            string key = "ReliefThoughtReport:" + reliefId;
            if (!reliefId.NullOrEmpty() && !settledReliefThoughtKeys.Contains(key))
                settledReliefThoughtKeys.Add(key);
        }

        public bool HasSettledReliefThoughts(string reliefId, string colonistId) =>
            !reliefId.NullOrEmpty() && !colonistId.NullOrEmpty()
            && settledReliefThoughtKeys.Contains("ReliefThought:" + reliefId + ":" + colonistId);

        public void MarkReliefThoughtsSettled(string reliefId, string colonistId)
        {
            if (reliefId.NullOrEmpty() || colonistId.NullOrEmpty()) return;
            string key = "ReliefThought:" + reliefId + ":" + colonistId;
            if (!settledReliefThoughtKeys.Contains(key)) settledReliefThoughtKeys.Add(key);
        }

        public void EvaluateGratitudeStoryAchievements(HistoricalGratitudeStoryRecord sourceStory)
        {
            RimHistorySettings settings = RimHistory.RimHistoryMod.CurrentSettings;
            if (settings?.EnableHumanitarianAchievements == false || settings?.EnableGratitudeAchievements == false) return;
            List<HumanitarianAchievementUnlockRecord> newlyUnlocked = new List<HumanitarianAchievementUnlockRecord>();
            foreach (HumanitarianAchievementDef def in DefDatabase<HumanitarianAchievementDef>.AllDefsListForReading
                .Where(def => def?.condition != null).OrderBy(def => def.displayOrder))
            {
                if (achievementUnlocks.Any(record => record.achievementDefName == def.defName)
                    || ProgressFor(def) < Math.Max(1, def.condition.requiredValue)) continue;
                var unlock = new HumanitarianAchievementUnlockRecord
                {
                    achievementDefName = def.defName,
                    sourceReportId = sourceStory.reliefInstanceId,
                    historicalEventId = sourceStory.historicalEventId,
                    historicalYear = sourceStory.historicalYear,
                    unlockedGameTick = Find.TickManager?.TicksAbs ?? -1
                };
                achievementUnlocks.Add(unlock);
                newlyUnlocked.Add(unlock);
            }
            if (newlyUnlocked.Count > 0 && settings?.ShowAchievementNotifications != false)
                Messages.Message("获救者故事档案新增记录，并解锁成就 " + string.Join("、", newlyUnlocked.Select(record =>
                    DefDatabase<HumanitarianAchievementDef>.GetNamedSilentFail(record.achievementDefName)?.label
                        ?? record.achievementDefName)) + "。", MessageTypeDefOf.PositiveEvent, false);
        }

        public string ValidateLedger()
        {
            List<string> duplicateIds = contributions.GroupBy(record => record.contributionId)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToList();
            long calculatedReputation = contributions.Sum(record => (long)Math.Max(0, record.reputationAwarded));
            List<string> missingReports = contributions.Select(record => record.sourceReportId).Distinct()
                .Where(id => FindReport(id) == null && FindBurialTask(id) == null).ToList();
            return "声望存档值：" + Statistics.totalReputation + "\n流水合计：" + calculatedReputation
                + "\n已处理报告：" + Statistics.processedReliefReportIds.Count
                + "\n重复贡献键：" + duplicateIds.Count + "\n找不到来源报告：" + missingReports.Count;
        }

        private void ApplyReportStatistics(string battleId, HistoricalReliefReport report, int year,
            List<string> states, List<string> sides)
        {
            statistics.totalPatientsRegistered += Math.Max(0, report.initialPatients);
            statistics.totalPatientsTreated += Math.Max(0, report.treatedPatients);
            statistics.totalPatientsSuccessfullyEvacuated += Math.Max(0, report.successfullyEvacuatedPatients);
            statistics.totalPatientsNaturallyEvacuated += Math.Max(0, report.naturallyEvacuatedPatients);
            statistics.totalPatientsDeceased += Math.Max(0, report.deceasedPatients);
            statistics.totalReliefOperations++;
            statistics.totalMedicineConsumed += Math.Max(0, report.medicineConsumed);
            if (report.successfullyEvacuatedPatients <= 0) return;
            statistics.totalSuccessfulReliefOperations++;
            if (!statistics.successfulBattleIds.Contains(battleId)) statistics.successfulBattleIds.Add(battleId);
            statistics.bestSingleBattleSuccessfulEvacuations = Math.Max(statistics.bestSingleBattleSuccessfulEvacuations,
                report.successfullyEvacuatedPatients);
            if (!statistics.hasSuccessfulReliefYear)
            {
                statistics.earliestSuccessfulReliefYear = year;
                statistics.latestSuccessfulReliefYear = year;
                statistics.hasSuccessfulReliefYear = true;
            }
            else
            {
                statistics.earliestSuccessfulReliefYear = Math.Max(statistics.earliestSuccessfulReliefYear, year);
                statistics.latestSuccessfulReliefYear = Math.Min(statistics.latestSuccessfulReliefYear, year);
            }
            foreach (string id in states) if (!statistics.historicalStateIds.Contains(id)) statistics.historicalStateIds.Add(id);
            foreach (string id in sides)
                if (!statistics.battleSideIds.Contains(id)) statistics.battleSideIds.Add(id);
            if (sides.Count >= 2) statistics.totalCrossFactionReliefOperations++;
            if (report.initialPatients >= 10 && report.successfullyEvacuatedPatients == report.initialPatients
                && report.naturallyEvacuatedPatients == 0 && report.deceasedPatients == 0
                && report.withdrawnPatients == 0 && report.unresolvedPatients == 0)
                statistics.hasBattleWithAllPatientsSaved = true;
        }

        private List<HumanitarianAchievementUnlockRecord> EvaluateAchievements(HistoricalReliefReport report,
            HistoricalEventInstance instance, int year)
        {
            List<HumanitarianAchievementUnlockRecord> newlyUnlocked = new List<HumanitarianAchievementUnlockRecord>();
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableHumanitarianAchievements == false) return newlyUnlocked;
            foreach (HumanitarianAchievementDef def in DefDatabase<HumanitarianAchievementDef>.AllDefsListForReading
                .OrderBy(item => item.displayOrder))
            {
                if (def?.condition == null || achievementUnlocks.Any(item => item.achievementDefName == def.defName)) continue;
                int required = Math.Max(1, def.condition.requiredValue);
                if (ProgressFor(def) < required) continue;
                HumanitarianAchievementUnlockRecord unlocked = new HumanitarianAchievementUnlockRecord
                {
                    achievementDefName = def.defName,
                    sourceReportId = report.reliefInstanceId,
                    historicalEventId = instance.eventId,
                    historicalYear = year,
                    unlockedGameTick = Find.TickManager?.TicksAbs ?? -1
                };
                achievementUnlocks.Add(unlocked);
                newlyUnlocked.Add(unlocked);
            }
            return newlyUnlocked;
        }

        private void SendSettlementNotifications(HistoricalEventInstance instance, HistoricalReliefReport report,
            HumanitarianReputationRankDef previousRank, List<HumanitarianAchievementUnlockRecord> unlocked)
        {
            RimHistorySettings settings = RimHistory.RimHistoryMod.CurrentSettings;
            int gained = contributions.Where(record => record.sourceReportId == report.reliefInstanceId)
                .Sum(record => Math.Max(0, record.reputationAwarded));
            if (gained > 0 || (unlocked?.Count ?? 0) > 0)
            {
                string text = (instance.Definition?.label ?? report.eventLabel ?? "历史战役") + "救援结算完成。"
                    + (gained > 0 ? "获得人道主义声望 " + gained + "，当前累计 " + Statistics.totalReputation + "。" : string.Empty)
                    + ((unlocked?.Count ?? 0) > 0 ? "解锁成就 " + string.Join("、", unlocked.Select(item =>
                        DefDatabase<HumanitarianAchievementDef>.GetNamedSilentFail(item.achievementDefName)?.label ?? item.achievementDefName)) + "。" : string.Empty);
                if (settings?.ShowAchievementNotifications != false && (unlocked?.Count ?? 0) > 0)
                    Messages.Message(text, MessageTypeDefOf.PositiveEvent, false);
                else if (gained > 0) Messages.Message(text, MessageTypeDefOf.PositiveEvent, false);
            }
            HumanitarianReputationRankDef currentRank = CurrentRank;
            if (settings?.ShowReputationRankLetters != false && currentRank != null
                && previousRank?.defName != currentRank.defName)
            {
                ChoiceLetter letter = LetterMaker.MakeLetter("人道主义荣誉提升：" + currentRank.title,
                    currentRank.description + "\n\n殖民地累计人道主义声望已达到 " + Statistics.totalReputation + "。",
                    LetterDefOf.PositiveEvent, (Faction)null, (Quest)null);
                if (letter != null) Find.LetterStack?.ReceiveLetter(letter);
            }
            if (settings?.AutoOpenHumanitarianArchive == true && (unlocked?.Count ?? 0) > 0
                && !Find.WindowStack.Windows.Any(window => window is Dialog_HumanitarianArchive))
                Find.WindowStack.Add(new Dialog_HumanitarianArchive());
        }

        private HumanitarianContributionRuleDef RuleFor(HumanitarianContributionType type) =>
            DefDatabase<HumanitarianContributionRuleDef>.AllDefsListForReading.FirstOrDefault(def => def.contributionType == type);

        private HistoricalReliefReport FindReport(string reportId) =>
            HistoricalEventManager.Current?.AllInstances.Select(instance => instance?.humanitarianRelief?.report)
                .FirstOrDefault(report => report?.reliefInstanceId == reportId);

        private static HistoricalBurialTask FindBurialTask(string taskId) =>
            HistoricalEventManager.Current?.AllInstances.Select(instance => instance?.historicalBurial)
                .FirstOrDefault(task => task?.burialTaskId == taskId);

        private List<string> ResolveBattleSides(string reportId)
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                .FirstOrDefault(item => item?.humanitarianRelief?.report?.reliefInstanceId == reportId);
            HistoricalReliefInstance relief = instance?.humanitarianRelief;
            return (relief?.patients ?? new List<HistoricalReliefPatientRecord>())
                .Where(patient => patient?.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment)
                .Select(patient => SideIdFor(patient, instance)).Where(id => !id.NullOrEmpty()).Distinct().ToList();
        }

        private static string SideIdFor(HistoricalReliefPatientRecord patient, HistoricalEventInstance instance)
        {
            HistoricalBattleParticipantRecord participant = ParticipantFor(patient, instance);
            if (participant != null && !participant.originalBattleSideId.NullOrEmpty()) return participant.originalBattleSideId;
            HistoricalArmyRuntime runtime = RuntimeArmyFor(patient, instance);
            return runtime == null || runtime.armyId.NullOrEmpty() ? null : instance.eventId + ":" + runtime.armyId;
        }

        private static string StateIdFor(HistoricalReliefPatientRecord patient, HistoricalEventInstance instance)
        {
            HistoricalBattleParticipantRecord participant = ParticipantFor(patient, instance);
            if (participant != null && !participant.originalHistoricalStateId.NullOrEmpty()) return participant.originalHistoricalStateId;
            HistoricalArmyRuntime runtime = RuntimeArmyFor(patient, instance);
            HistoricalArmyDef army = runtime == null ? null : DefDatabase<HistoricalArmyDef>.AllDefsListForReading
                .FirstOrDefault(def => def.eventId == instance?.eventId && def.armyId == runtime.armyId);
            if (army == null || runtime == null) return null;
            HistoricalArmyPawnGroup group = (army.pawnGroups ?? new List<HistoricalArmyPawnGroup>())
                .FirstOrDefault(candidate => candidate != null && !candidate.originalHistoricalStateId.NullOrEmpty()
                    && ((!candidate.battleGroupId.NullOrEmpty() && candidate.battleGroupId == army.reserveBattleGroupId
                            && runtime.reserveMembers?.Contains(patient?.pawn) == true)
                        || (!candidate.battleGroupId.NullOrEmpty() && candidate.battleGroupId == army.secondaryReserveBattleGroupId
                            && runtime.secondaryReserveMembers?.Contains(patient?.pawn) == true)));
            return group?.originalHistoricalStateId ?? army.originalHistoricalStateId;
        }

        private static HistoricalBattleParticipantRecord ParticipantFor(HistoricalReliefPatientRecord patient,
            HistoricalEventInstance instance) => instance?.historicalBattleParticipants?
                .FirstOrDefault(record => record?.pawn == patient?.pawn);

        private static HistoricalArmyRuntime RuntimeArmyFor(HistoricalReliefPatientRecord patient,
            HistoricalEventInstance instance) => instance?.armies?.FirstOrDefault(army => army != null
                && (army.members?.Contains(patient?.pawn) == true || army.reserveMembers?.Contains(patient?.pawn) == true
                    || army.secondaryReserveMembers?.Contains(patient?.pawn) == true));

        private static bool SameIdentitySet(List<string> supplied, List<string> expected) =>
            (supplied ?? new List<string>()).Where(id => !id.NullOrEmpty()).Distinct().OrderBy(id => id)
                .SequenceEqual((expected ?? new List<string>()).Where(id => !id.NullOrEmpty()).Distinct().OrderBy(id => id));

        private static bool HumanitarianEventManagerCurrent(out HistoricalEventManager manager)
        {
            manager = HistoricalEventManager.Current;
            return manager != null;
        }
    }

    public sealed class HumanitarianReliefArchiveEntry
    {
        public readonly HistoricalEventInstance Instance;
        public readonly HistoricalReliefReport Report;
        public readonly List<HumanitarianContributionRecord> Contributions;
        public int Reputation => Contributions.Sum(record => record.reputationAwarded);
        public bool CrossFaction => Contributions.Any(record => record.contributionType == HumanitarianContributionType.CrossFactionMedicalRelief);

        public HumanitarianReliefArchiveEntry(HistoricalEventInstance instance, HistoricalReliefReport report,
            List<HumanitarianContributionRecord> contributions)
        {
            Instance = instance;
            Report = report;
            Contributions = contributions ?? new List<HumanitarianContributionRecord>();
        }
    }
}
