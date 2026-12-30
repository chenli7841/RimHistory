using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalReportEvaluationState
    {
        NotAchieved, Bronze, Silver, Gold, NotEvaluated,
        Awarded, NotAwarded, AwaitingLaterCompletion
    }

    public sealed class HistoricalReportMetric : IExposable
    {
        public string label;
        public string value;

        public void ExposeData()
        {
            Scribe_Values.Look(ref label, "label");
            Scribe_Values.Look(ref value, "value");
        }
    }

    public sealed class HistoricalAchievementReportResult : IExposable
    {
        public string achievementId;
        public string label;
        public HistoricalReportEvaluationState state = HistoricalReportEvaluationState.NotEvaluated;
        public int evaluationVersion;
        public int evaluatedTick = -1;
        public string unavailableReason;
        public List<HistoricalReportMetric> metrics = new List<HistoricalReportMetric>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref achievementId, "achievementId");
            Scribe_Values.Look(ref label, "label");
            Scribe_Values.Look(ref state, "state", HistoricalReportEvaluationState.NotEvaluated);
            Scribe_Values.Look(ref evaluationVersion, "evaluationVersion", 0);
            Scribe_Values.Look(ref evaluatedTick, "evaluatedTick", -1);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
            Scribe_Collections.Look(ref metrics, "metrics", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                metrics = (metrics ?? new List<HistoricalReportMetric>()).Where(item => item != null).ToList();
        }
    }

    /// <summary>Map-independent, immutable summary of a completed historical event.</summary>
    public sealed class HistoricalEventFinalReport : IExposable
    {
        public int reportVersion = 1;
        public string eventInstanceId;
        public string eventDefName;
        public string eventTitle;
        public string eventDescription;
        public string historicalLocation;
        public int targetTileId = -1;
        public long occurrenceTick;
        public bool historicalOutcomeOccurred;
        public string sceneResult;
        public HistoricalWitnessStatus witnessResult = HistoricalWitnessStatus.Pending;
        public long finalizedTick = -1;
        public string finalizationReason;
        public bool notificationSent;
        public bool villageSnapshotAvailable;
        public string villageSubQuestStatus;
        public long villageSubQuestCompletedTick = -1;
        public int plannedResidents;
        public int actualResidents;
        public int validHomes;
        public int validSleepFacilities;
        public List<string> witnessNames = new List<string>();
        public List<HistoricalTimelineEntry> timelineEntries = new List<HistoricalTimelineEntry>();
        public List<HistoricalReportMetric> villageMetrics = new List<HistoricalReportMetric>();
        public List<HistoricalAchievementReportResult> achievements = new List<HistoricalAchievementReportResult>();
        public List<HistoricalDialogueRecord> dialogueRecords = new List<HistoricalDialogueRecord>();

        public int GoldCount => achievements?.Count(item => item?.state == HistoricalReportEvaluationState.Gold) ?? 0;
        public int SilverCount => achievements?.Count(item => item?.state == HistoricalReportEvaluationState.Silver) ?? 0;
        public int BronzeCount => achievements?.Count(item => item?.state == HistoricalReportEvaluationState.Bronze) ?? 0;
        public int NotAchievedCount => achievements?.Count(item => item?.state == HistoricalReportEvaluationState.NotAchieved) ?? 0;
        public int NotEvaluatedCount => achievements?.Count(item => item?.state == HistoricalReportEvaluationState.NotEvaluated) ?? 0;

        public void ExposeData()
        {
            Scribe_Values.Look(ref reportVersion, "reportVersion", 1);
            Scribe_Values.Look(ref eventInstanceId, "eventInstanceId");
            Scribe_Values.Look(ref eventDefName, "eventDefName");
            Scribe_Values.Look(ref eventTitle, "eventTitle");
            Scribe_Values.Look(ref eventDescription, "eventDescription");
            Scribe_Values.Look(ref historicalLocation, "historicalLocation");
            Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_Values.Look(ref occurrenceTick, "occurrenceTick", 0L);
            Scribe_Values.Look(ref historicalOutcomeOccurred, "historicalOutcomeOccurred", false);
            Scribe_Values.Look(ref sceneResult, "sceneResult");
            Scribe_Values.Look(ref witnessResult, "witnessResult", HistoricalWitnessStatus.Pending);
            Scribe_Values.Look(ref finalizedTick, "finalizedTick", -1L);
            Scribe_Values.Look(ref finalizationReason, "finalizationReason");
            Scribe_Values.Look(ref notificationSent, "notificationSent", false);
            Scribe_Values.Look(ref villageSnapshotAvailable, "villageSnapshotAvailable", false);
            Scribe_Values.Look(ref villageSubQuestStatus, "villageSubQuestStatus");
            Scribe_Values.Look(ref villageSubQuestCompletedTick, "villageSubQuestCompletedTick", -1L);
            Scribe_Values.Look(ref plannedResidents, "plannedResidents", 0);
            Scribe_Values.Look(ref actualResidents, "actualResidents", 0);
            Scribe_Values.Look(ref validHomes, "validHomes", 0);
            Scribe_Values.Look(ref validSleepFacilities, "validSleepFacilities", 0);
            Scribe_Collections.Look(ref witnessNames, "witnessNames", LookMode.Value);
            Scribe_Collections.Look(ref timelineEntries, "timelineEntries", LookMode.Deep);
            Scribe_Collections.Look(ref villageMetrics, "villageMetrics", LookMode.Deep);
            Scribe_Collections.Look(ref achievements, "achievements", LookMode.Deep);
            Scribe_Collections.Look(ref dialogueRecords, "dialogueRecords", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                witnessNames = witnessNames ?? new List<string>();
                timelineEntries = (timelineEntries ?? new List<HistoricalTimelineEntry>()).Where(item => item != null)
                    .OrderBy(item => item.sequence).ToList();
                villageMetrics = (villageMetrics ?? new List<HistoricalReportMetric>()).Where(item => item != null).ToList();
                achievements = (achievements ?? new List<HistoricalAchievementReportResult>()).Where(item => item != null).ToList();
                dialogueRecords = (dialogueRecords ?? new List<HistoricalDialogueRecord>()).Where(item => item != null)
                    .OrderBy(item => item.sequence).ToList();
            }
        }
    }

    public static class HistoricalEventFinalizationService
    {
        public static HistoricalEventFinalReport GetHistoricalEventFinalReport(string eventInstanceId) =>
            HistoricalEventManager.Current?.AllInstances?.Select(item => item?.finalReport)
                .FirstOrDefault(report => report != null && report.eventInstanceId == eventInstanceId);

        public static IEnumerable<HistoricalEventFinalReport> GetCompletedHistoricalEventReports() =>
            HistoricalEventManager.Current?.AllInstances?.Select(item => item?.finalReport)
                .Where(report => report != null).OrderBy(report => report.occurrenceTick).ToList()
            ?? Enumerable.Empty<HistoricalEventFinalReport>();

        internal static HistoricalEventFinalReport Finalize(HistoricalEventInstance instance,
            HistoricalEventDef definition, long now, HistoricalWitnessStatus witness, bool captureVillageSnapshot = true)
        {
            if (instance == null || definition == null) return null;
            if (instance.finalReport != null) return instance.finalReport;

            bool isAccessionScene = !string.IsNullOrWhiteSpace(definition.milestoneSceneDefName);
            HistoricalEventFinalReport report = new HistoricalEventFinalReport
            {
                eventInstanceId = (instance.eventId ?? definition.defName) + "@" + instance.scheduledTick,
                eventDefName = definition.defName,
                eventTitle = definition.label,
                eventDescription = definition.description,
                historicalLocation = HistoricalEventManager.Current?.GetLocationLabel(instance) ?? definition.locationId,
                targetTileId = instance.targetTileId,
                occurrenceTick = instance.scheduledTick,
                historicalOutcomeOccurred = instance.historicalGoalAchieved || instance.resultApplied,
                witnessResult = witness,
                finalizedTick = now,
                finalizationReason = instance.accessionScene?.sceneDegraded == true
                    ? "现场剧情异常结束" : instance.accessionScene?.started == true ? "现场剧情完成" : "历史时间到达，现场未演出",
                sceneResult = instance.accessionScene?.started == true
                    ? instance.accessionScene.sceneDegraded ? "现场剧情异常结束" : "现场剧情已结束"
                    : "现场剧情未生成"
            };
            report.witnessNames = (instance.historicalWitnesses ?? new List<Pawn>())
                .Where(pawn => pawn != null).Select(pawn => pawn.LabelShortCap.ToString()).Distinct().ToList();
            List<HistoricalTimelineEntry> timelineSource = instance.timelineEntries?.Count > 0
                ? instance.timelineEntries : instance.accessionScene?.timeline;
            report.timelineEntries = (timelineSource ?? new List<HistoricalTimelineEntry>())
                .Where(entry => entry != null).Select(entry => new HistoricalTimelineEntry
                {
                    entryId = entry.entryId,
                    title = entry.title,
                    sequence = entry.sequence,
                    occurredTick = entry.occurredTick,
                    phase = entry.phase
                }).OrderBy(entry => entry.sequence).ToList();

            if (isAccessionScene)
            {
                if (captureVillageSnapshot) CaptureVillageSnapshot(report, instance);
                CaptureAccessionAchievements(report, instance);
            }
            instance.finalReport = report;
            HistoricalAccessionDialogueService.CaptureFinalReportRecords(instance, report);
            return report;
        }

        private static void CaptureVillageSnapshot(HistoricalEventFinalReport report, HistoricalEventInstance instance)
        {
            DynamicPopulation.WorldComponent_DynamicPopulation registry = Find.World?.GetComponent<DynamicPopulation.WorldComponent_DynamicPopulation>();
            DynamicPopulation.CivilianSettlementState settlement = registry?.GetByTile(instance.targetTileId);
            DynamicPopulation.VillageConstructionProject project = settlement?.VillageProject;
            DynamicPopulation.VillageHousingSubQuestRuntime task = project?.HousingSubQuest;
            if (project == null || task == null || !task.Activated) return;
            report.villageSnapshotAvailable = true;
            report.plannedResidents = task?.TargetPopulation ?? project?.Population ?? 0;
            report.actualResidents = task?.HousedVillagerCount ?? project?.CachedAssignedResidentCount ?? project?.ResidentsArrived ?? 0;
            report.validHomes = task?.ValidHouseCount ?? project?.CachedHomeCount ?? 0;
            report.validSleepFacilities = task?.TotalValidSleepingSlots ?? project?.CachedBedCount ?? 0;
            report.villageSubQuestStatus = task == null ? project?.Status.ToString() : task.Status.ToString();
            report.villageSubQuestCompletedTick = task?.CompletedTick ?? -1;
            report.villageMetrics.Add(Metric("计划入住村民", report.plannedResidents.ToString()));
            report.villageMetrics.Add(Metric("实际入住村民", report.actualResidents.ToString()));
            report.villageMetrics.Add(Metric("有效住宅", report.validHomes + "座"));
            report.villageMetrics.Add(Metric("有效睡眠设施", report.validSleepFacilities + "处"));
            report.villageMetrics.Add(Metric("子任务状态", VillageStatusLabel(task?.Status)));
        }

        private static void CaptureAccessionAchievements(HistoricalEventFinalReport report, HistoricalEventInstance instance)
        {
            HistoricalCeremonyPreparationSnapshot prep = instance.preparationAchievements?.snapshot;
            HistoricalCeremonyPreparationRuntime prepRuntime = instance.preparationAchievements;
            HistoricalCeremonyPreparationResult prepResult = prep?.result
                ?? (prepRuntime?.lifecycle == HistoricalPreparationLifecycle.Finalized ? prepRuntime.current : null);
            int prepVersion = prep?.evaluationVersion ?? (prepResult == null ? 0 : 1);
            int prepTick = prep?.capturedTick ?? prepRuntime?.finalizedTick ?? -1;
            AddPreparationResult(report, "ZW_Accession_Floor", "礼乐未绝", prepResult, prepResult?.FloorTier ?? HistoricalAchievementTier.NotEvaluated, prepVersion, prepTick,
                Metric("人工地板", prepResult == null ? "原始评价数据未保存" : prepResult.ArtificialFloorCellCount + " / " + prepResult.EligibleFloorCellCount + "格"),
                Metric("覆盖率", prepResult == null ? "原始评价数据未保存" : (prepResult.ArtificialFloorCoverage * 100f).ToString("0.0") + "%"));
            AddPreparationResult(report, "ZW_Accession_Cleanliness", "一尘不染", prepResult, prepResult?.CleanlinessTier ?? HistoricalAchievementTier.NotEvaluated, prepVersion, prepTick,
                Metric("洁净地格", prepResult == null ? "原始评价数据未保存" : prepResult.CleanCellCount + " / " + prepResult.EvaluatedCellCount + "格"),
                Metric("污物 / 血迹 / 暴露尸体", prepResult == null ? "原始评价数据未保存" : prepResult.FilthThingCount + " / " + prepResult.BloodFilthCount + " / " + prepResult.CorpseCount));
            AddPreparationResult(report, "ZW_Accession_Lighting", "礼火长明", prepResult, prepResult?.LightingTier ?? HistoricalAchievementTier.NotEvaluated, prepVersion, prepTick,
                Metric("有效古代照明", prepResult == null ? "原始评价数据未保存" : prepResult.ActiveLightingBuildingCount + " / " + prepResult.TotalEligibleLightingBuildings + "座"));

            HistoricalCeremonySeatingSnapshot seating = instance.accessionScene?.seating?.snapshot;
            AddSnapshotResult(report, "ZW_Accession_Seating", "宾至如归", seating?.evaluationAvailable == true,
                seating?.tier ?? HistoricalAchievementTier.NotEvaluated, seating?.evaluationVersion ?? 0,
                seating?.capturedTick ?? -1, seating?.unavailableReason,
                Metric("正式观礼人数", seating == null ? "原始评价数据未保存" : seating.eligibleAudienceCount.ToString()),
                Metric("有效座位", seating == null ? "原始评价数据未保存" : seating.validSeatCount.ToString()),
                Metric("实际就座", seating == null ? "原始评价数据未保存" : seating.actualSeatedPawnCount + " / " + seating.eligibleAudienceCount + "人"),
                Metric("未就座", seating == null ? "原始评价数据未保存" : seating.unassignedAudienceCount + seating.assignedButNotSeatedCount + "人"),
                Metric("就座比例", seating == null ? "原始评价数据未保存" : (seating.actualSeatingRatio * 100f).ToString("0.0") + "%"));

            HistoricalBanquetSnapshot banquet = HistoricalBanquetService.SnapshotFor(instance);
            AddSnapshotResult(report, "ZW_Accession_Banquet", "礼宴嘉宾", banquet?.evaluationAvailable == true,
                banquet?.tier ?? HistoricalBanquetAchievementTier.NotEvaluated, banquet?.evaluationVersion ?? 0,
                banquet?.capturedTick ?? -1, banquet?.unavailableReason,
                Metric("宴席参与者", banquet == null ? "原始评价数据未保存" : banquet.eligibleParticipantCount.ToString()),
                Metric("实际享用宴席", banquet == null ? "原始评价数据未保存" : banquet.servedParticipants + "人"),
                Metric("初始精致 / 奢侈食物", banquet == null ? "原始评价数据未保存" : banquet.initialFineMeals + " / " + banquet.initialLavishMeals + "份"),
                Metric("实际消耗精致 / 奢侈食物", banquet == null ? "原始评价数据未保存" : banquet.fineMealsConsumed + " / " + banquet.lavishMealsConsumed + "份"),
                Metric("剩余精致 / 奢侈食物", banquet == null ? "原始评价数据未保存" : banquet.remainingFineMeals + " / " + banquet.remainingLavishMeals + "份"),
                Metric("宴席 / 奢侈供应率", banquet == null ? "原始评价数据未保存" : (banquet.mealServiceRatio * 100f).ToString("0.0") + "% / " + (banquet.lavishMealServiceRatio * 100f).ToString("0.0") + "%"));

            List<HistoricalBuildingPlanInstance> fullHallPlans = WorldComponent_HistoricalBuildingPlans.Current?.instances
                ?.Where(plan => plan != null && plan.planDefName == "HBP_ZW_009_FullAccessionHall"
                    && plan.targetTileId == instance.targetTileId
                    && (plan.sourceHistoricalEventId == instance.eventId || plan.sourceHistoricalEventId == "HE_ZhengWuGongAccession"))
                .OrderByDescending(plan => plan.createdTick).ToList() ?? new List<HistoricalBuildingPlanInstance>();
            HistoricalBuildingPlanInstance completedHall = fullHallPlans.FirstOrDefault(plan => plan.hasEverCompleted
                || HistoricalBuildingPlanService.IsCurrentlyComplete(plan.instanceId));
            report.achievements.Add(new HistoricalAchievementReportResult
            {
                achievementId = "ZW_Accession_BuildingPlan",
                label = "礼院落成",
                state = completedHall != null ? HistoricalReportEvaluationState.Awarded : HistoricalReportEvaluationState.NotAwarded,
                evaluationVersion = 1,
                evaluatedTick = completedHall?.completedTick ?? Find.TickManager?.TicksGame ?? -1,
                metrics = new List<HistoricalReportMetric>
                {
                    Metric("完整即位礼院蓝图", fullHallPlans.Count == 0 ? "未放置" : completedHall != null ? "已完工" : "已放置，尚未全部建成"),
                    Metric("完工时间", completedHall == null ? "未完工" : completedHall.completedTick.ToString(CultureInfo.InvariantCulture))
                }
            });
        }

        private static void AddPreparationResult(HistoricalEventFinalReport report, string id, string label,
            HistoricalCeremonyPreparationResult result, HistoricalAchievementTier tier, int version, int tick,
            params HistoricalReportMetric[] metrics)
        {
            AddSnapshotResult(report, id, label, result?.EvaluationAvailable == true,
                tier, version, tick,
                result == null ? "正式评价快照未保存" : "评价数据不可用", metrics);
        }

        private static void AddSnapshotResult(HistoricalEventFinalReport report, string id, string label,
            bool available, HistoricalAchievementTier tier, int version, int tick, string reason,
            params HistoricalReportMetric[] metrics)
        {
            report.achievements.Add(new HistoricalAchievementReportResult
            {
                achievementId = id,
                label = label,
                state = !available ? HistoricalReportEvaluationState.NotEvaluated : ConvertTier(tier),
                evaluationVersion = version,
                evaluatedTick = tick,
                unavailableReason = available ? null : reason ?? "评价数据不可用",
                metrics = (metrics ?? Array.Empty<HistoricalReportMetric>()).Where(item => item != null).ToList()
            });
        }

        private static void AddSnapshotResult(HistoricalEventFinalReport report, string id, string label,
            bool available, HistoricalBanquetAchievementTier tier, int version, int tick, string reason,
            params HistoricalReportMetric[] metrics)
        {
            report.achievements.Add(new HistoricalAchievementReportResult
            {
                achievementId = id,
                label = label,
                state = !available ? HistoricalReportEvaluationState.NotEvaluated : ConvertTier(tier),
                evaluationVersion = version,
                evaluatedTick = tick,
                unavailableReason = available ? null : reason ?? "评价数据不可用",
                metrics = (metrics ?? Array.Empty<HistoricalReportMetric>()).Where(item => item != null).ToList()
            });
        }

        private static HistoricalReportEvaluationState ConvertTier(HistoricalAchievementTier tier) =>
            tier == HistoricalAchievementTier.Gold ? HistoricalReportEvaluationState.Gold
            : tier == HistoricalAchievementTier.Silver ? HistoricalReportEvaluationState.Silver
            : tier == HistoricalAchievementTier.Bronze ? HistoricalReportEvaluationState.Bronze
            : tier == HistoricalAchievementTier.NotAchieved ? HistoricalReportEvaluationState.NotAchieved
            : HistoricalReportEvaluationState.NotEvaluated;

        private static HistoricalReportEvaluationState ConvertTier(HistoricalBanquetAchievementTier tier) =>
            tier == HistoricalBanquetAchievementTier.Gold ? HistoricalReportEvaluationState.Gold
            : tier == HistoricalBanquetAchievementTier.Silver ? HistoricalReportEvaluationState.Silver
            : tier == HistoricalBanquetAchievementTier.Bronze ? HistoricalReportEvaluationState.Bronze
            : tier == HistoricalBanquetAchievementTier.NotAchieved ? HistoricalReportEvaluationState.NotAchieved
            : HistoricalReportEvaluationState.NotEvaluated;

        private static HistoricalReportMetric Metric(string label, string value) =>
            new HistoricalReportMetric { label = label, value = value ?? "原始评价数据未保存" };

        private static string VillageStatusLabel(DynamicPopulation.VillageHousingSubQuestStatus? status) =>
            status == DynamicPopulation.VillageHousingSubQuestStatus.Completed ? "已完成"
            : status == DynamicPopulation.VillageHousingSubQuestStatus.ClosedIncomplete ? "已结束：部分完成"
            : status == DynamicPopulation.VillageHousingSubQuestStatus.ReceivingVillagers ? "村民正在入住"
            : status == DynamicPopulation.VillageHousingSubQuestStatus.Preparing ? "筹备中"
            : status.HasValue ? status.Value.ToString() : "尚未激活";

        public static string BuildNotificationText(HistoricalEventFinalReport report)
        {
            if (report == null) return "历史事件已经发生，最终记录已保存。";
            string witness = report.witnessResult == HistoricalWitnessStatus.Witnessed ? "你的殖民者亲眼见证了这场历史事件。"
                : report.witnessResult == HistoricalWitnessStatus.PartiallyWitnessed ? "玩家曾参与现场演出，但未能见证事件结束。"
                : "你的殖民地未现场见证此次事件。";
            string achievements = report.achievements.Count == 0 ? string.Empty
                : "\n\n仪式成就：金级 " + report.GoldCount + "项，银级 " + report.SilverCount
                    + "项，铜级 " + report.BronzeCount + "项，未达成 " + report.NotAchievedCount
                    + "项，无法评价 " + report.NotEvaluatedCount + "项。";
            return report.eventTitle + "已经发生。\n" + witness + achievements
                + "\n\n详细结果已保存在历史任务记录中，可从已完成事件打开历史报告。";
        }
    }

    public sealed class Window_HistoricalEventFinalReport : Window
    {
        private readonly HistoricalEventFinalReport report;
        private Vector2 scroll;

        public Window_HistoricalEventFinalReport(HistoricalEventFinalReport report)
        {
            this.report = report;
            doCloseX = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
            forcePause = false;
        }

        public override Vector2 InitialSize => new Vector2(760f, 680f);

        public override void DoWindowContents(Rect inRect)
        {
            if (report == null) { Widgets.Label(inRect, "历史报告不可用。\n旧存档没有保存足够的结算资料。"); return; }
            float width = inRect.width - 18f;
            float y = 0f;
            float height = 500f + report.achievements.Count * 180f + report.villageMetrics.Count * 28f;
            Rect view = new Rect(0f, 0f, width, height);
            Widgets.BeginScrollView(new Rect(0f, 0f, inRect.width, inRect.height - 42f), ref scroll, view);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 36f), report.eventTitle ?? report.eventDefName);
            y += 40f;
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, y, width, 28f), "历史日期：" + HistoricalCalendar.FormatDateTime(report.occurrenceTick)
                + "　地点：" + (report.historicalLocation ?? "未知")); y += 32f;
            if (!string.IsNullOrWhiteSpace(report.eventDescription))
            {
                float descriptionHeight = Mathf.Max(38f, Text.CalcHeight(report.eventDescription, width));
                Widgets.Label(new Rect(0f, y, width, descriptionHeight), report.eventDescription);
                y += descriptionHeight + 6f;
            }
            Widgets.Label(new Rect(0f, y, width, 52f), report.historicalOutcomeOccurred
                ? "历史事件：已发生\n历史见证：" + WitnessLabel(report.witnessResult)
                : "历史事件结果尚未记录。\n历史见证：" + WitnessLabel(report.witnessResult)); y += 58f;
            if (report.witnessNames.Count > 0)
            { Widgets.Label(new Rect(0f, y, width, 30f), "亲历者：" + string.Join("、", report.witnessNames)); y += 34f; }
            Widgets.Label(new Rect(0f, y, width, 30f), "村庄建设 · " + (report.villageSnapshotAvailable ? report.villageSubQuestStatus : "无法评价")); y += 32f;
            if (report.villageSnapshotAvailable)
            {
                Widgets.Label(new Rect(0f, y, width, 28f), "庆典结束时：" + report.actualResidents + " / " + report.plannedResidents
                    + "人入住，有效住宅 " + report.validHomes + "座，有效睡眠设施 " + report.validSleepFacilities + "处。"); y += 32f;
                if (report.villageSubQuestCompletedTick >= 0)
                { Widgets.Label(new Rect(0f, y, width, 28f), "子任务完成时间：" + HistoricalCalendar.FormatDateTime(report.villageSubQuestCompletedTick)); y += 32f; }
            }
            HistoricalEventManager manager = HistoricalEventManager.Current;
            HistoricalEventInstance instance = manager?.GetEvent(report.eventDefName);
            if (report.targetTileId >= 0 && manager != null
                && manager.TryGetTargetTile(instance, out PlanetTile reportTile))
            {
                if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "在世界地图上查看历史地点"))
                    CameraJumper.TryJump(reportTile, CameraJumper.MovementMode.Pan);
                y += 34f;
            }
            Widgets.Label(new Rect(0f, y, width, 30f), "仪式成就　金 " + report.GoldCount + " · 银 " + report.SilverCount
                + " · 铜 " + report.BronzeCount + " · 未达成 " + report.NotAchievedCount + " · 无法评价 " + report.NotEvaluatedCount);
            y += 34f;
            foreach (HistoricalAchievementReportResult achievement in report.achievements)
            {
                Widgets.DrawBox(new Rect(0f, y, width, 2f)); y += 6f;
                Widgets.Label(new Rect(0f, y, width, 28f), (achievement.label ?? achievement.achievementId) + "：" + TierLabel(achievement.state)); y += 30f;
                foreach (HistoricalReportMetric metric in achievement.metrics ?? new List<HistoricalReportMetric>())
                { Widgets.Label(new Rect(8f, y, width - 8f, 26f), metric.label + "：" + metric.value); y += 27f; }
                if (!string.IsNullOrWhiteSpace(achievement.unavailableReason))
                { Widgets.Label(new Rect(8f, y, width - 8f, 42f), "无法评价：" + achievement.unavailableReason); y += 44f; }
            }
            if (report.dialogueRecords.Count > 0)
            {
                Widgets.DrawBox(new Rect(0f, y, width, 2f)); y += 8f;
                Widgets.Label(new Rect(0f, y, width, 30f), "历史现场对白回顾"); y += 32f;
                foreach (HistoricalDialogueRecord dialogue in report.dialogueRecords.OrderBy(item => item.sequence))
                {
                    string speaker = dialogue.speakerDisplayName.NullOrEmpty() ? "旁白" : dialogue.speakerDisplayName;
                    string text = "【" + (dialogue.scenePhase < 0 ? "现场反馈" : ScenePhaseLabel(dialogue.scenePhase)) + "】\n"
                        + speaker + "：" + dialogue.text
                        + (dialogue.wasDisplayedOnMap ? string.Empty : "（触发但未显示气泡）");
                    float lineHeight = Mathf.Max(42f, Text.CalcHeight(text, width - 8f));
                    Widgets.Label(new Rect(8f, y, width - 8f, lineHeight), text);
                    y += lineHeight + 5f;
                }
                Widgets.Label(new Rect(0f, y, width, 48f), "以上对白为依据历史背景创作的情境演绎，并非史书记载的原文。"); y += 50f;
            }
            else if (report.eventDefName == HistoricalAccessionDialogueService.EventId)
            {
                Widgets.DrawBox(new Rect(0f, y, width, 2f)); y += 8f;
                Widgets.Label(new Rect(0f, y, width, 30f), "历史现场对白回顾"); y += 32f;
                string dialogueNote = report.sceneResult == "现场剧情未生成"
                    ? "本次历史现场未生成，没有现场对白记录。"
                    : "此事件完成于对白记录功能加入之前，原始现场对白未保存。";
                float noteHeight = Mathf.Max(30f, Text.CalcHeight(dialogueNote, width));
                Widgets.Label(new Rect(0f, y, width, noteHeight), dialogueNote); y += noteHeight + 6f;
            }
            string ending = report.villageSnapshotAvailable && report.actualResidents > 0
                ? report.actualResidents >= report.plannedResidents && report.plannedResidents > 0
                    ? "历史依照它原有的轨迹向前推进。在这段动荡的岁月中，一些普通百姓因为你的到来，拥有了更加安稳的生活。"
                    : "你为当地村民提供了部分住所。对这些已经入住的百姓而言，一段新的生活已经开始。"
                : report.achievements.Any(item => item.state == HistoricalReportEvaluationState.Gold
                    || item.state == HistoricalReportEvaluationState.Silver || item.state == HistoricalReportEvaluationState.Bronze)
                    ? "你为郑国臣民预备的设施与食物，成为了这场即位庆典的一部分。"
                    : report.witnessResult == HistoricalWitnessStatus.Witnessed
                        ? "你的殖民者见证了郑国历史中新篇章的开启。历史仍将继续向前。"
                        : "郑国臣民拥立公子掘突继承君位，是为郑武公。历史仍将继续向前。";
            Widgets.Label(new Rect(0f, y, width, 60f), ending);
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private static string TierLabel(HistoricalReportEvaluationState state) => state == HistoricalReportEvaluationState.Gold ? "金级"
            : state == HistoricalReportEvaluationState.Silver ? "银级"
            : state == HistoricalReportEvaluationState.Bronze ? "铜级"
            : state == HistoricalReportEvaluationState.NotAchieved ? "未达成" : "无法评价";

        private static string WitnessLabel(HistoricalWitnessStatus status) => status == HistoricalWitnessStatus.Witnessed ? "已见证"
            : status == HistoricalWitnessStatus.PartiallyWitnessed ? "部分见证"
            : status == HistoricalWitnessStatus.Missed ? "未现场见证" : status.ToString();

        private static string ScenePhaseLabel(int phase) => phase == 0 ? "臣属集结"
            : phase == 1 ? "王室之难后的郑国" : phase == 2 ? "公子入场"
            : phase == 3 ? "正式即位" : phase == 4 ? "郑国的将来"
            : phase == 5 ? "庆典结束" : phase == 6 ? "即位宴席" : "历史现场";
    }
}
