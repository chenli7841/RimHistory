using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalPreparationProgressType { Count, Percentage, Tier, Boolean, Statistic }
    public enum HistoricalPreparationDataAvailability
    {
        NotYetAvailable, Live, LastRecorded, FinalSnapshot, MissingRecord, NotApplicable
    }
    public enum HistoricalPreparationEvaluationState
    {
        Preparing, AwaitingEvaluation, Evaluating, EvaluationLocked, Finalized, NotEvaluated
    }

    public sealed class HistoricalPreparationProgressEntryConfig
    {
        public string id;
        public string label;
        public string metricId;
        public string unit;
        public bool showThresholds = true;
    }

    public sealed class HistoricalPreparationGroupConfig
    {
        public string id;
        public string title;
        public string description;
        public int displayOrder;
        public List<HistoricalPreparationProgressEntryConfig> entries = new List<HistoricalPreparationProgressEntryConfig>();
    }

    public sealed class HistoricalPreparationDisplayDef : Def
    {
        public string eventId;
        public List<HistoricalPreparationGroupConfig> groups = new List<HistoricalPreparationGroupConfig>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (eventId.NullOrEmpty()) yield return "eventId is required.";
            if (groups == null || groups.Count == 0) yield return "At least one preparation group is required.";
            foreach (HistoricalPreparationGroupConfig group in groups ?? new List<HistoricalPreparationGroupConfig>())
            {
                if (group == null) { yield return "A preparation group is null."; continue; }
                if (group.id.NullOrEmpty() || group.title.NullOrEmpty()) yield return "Every preparation group requires id and title.";
                foreach (HistoricalPreparationProgressEntryConfig entry in group.entries ?? new List<HistoricalPreparationProgressEntryConfig>())
                    if (entry == null || entry.id.NullOrEmpty() || entry.metricId.NullOrEmpty() || entry.label.NullOrEmpty())
                        yield return "Every progress entry requires id, metricId and label.";
            }
        }
    }

    public sealed class HistoricalPreparationProgressData
    {
        public string Id;
        public string Label;
        public string CurrentText;
        public string TargetText;
        public string RemainingText;
        public string DiagnosticText;
        public float Progress;
        public bool HasNumericProgress;
        public HistoricalPreparationProgressType Type;
        public HistoricalPreparationDataAvailability Availability;
        public HistoricalPreparationEvaluationState EvaluationState;
        public int LastUpdatedTick = -1;
    }

    public sealed class HistoricalPreparationGroupData
    {
        public string Id;
        public string Title;
        public string Description;
        public string DeadlineText;
        public List<HistoricalPreparationProgressData> Entries = new List<HistoricalPreparationProgressData>();
    }

    /// <summary>Builds display data exclusively from existing periodic caches and saved evaluation snapshots.</summary>
    public static class HistoricalOnSitePreparationDataProvider
    {
        public static HistoricalPreparationDisplayDef ConfigurationFor(HistoricalEventInstance instance) =>
            instance == null ? null : DefDatabase<HistoricalPreparationDisplayDef>.AllDefsListForReading
                .FirstOrDefault(def => def != null && def.eventId == instance.eventId);

        public static List<HistoricalPreparationGroupData> Build(HistoricalEventInstance instance)
        {
            HistoricalPreparationDisplayDef config = ConfigurationFor(instance);
            if (instance == null || config == null) return new List<HistoricalPreparationGroupData>();
            HistoricalCeremonyPreparationRuntime ground = instance.preparationAchievements;
            HistoricalCeremonyPreparationDef groundDef = HistoricalCeremonyPreparationService.ConfigurationFor(instance);
            HistoricalCeremonyPreparationResult groundResult = HistoricalCeremonyPreparationService.ResultFor(instance);
            HistoricalCeremonySeatingRuntime seating = instance.accessionScene?.seating;
            HistoricalBanquetRuntime banquet = instance.accessionScene?.banquet;
            int now = Find.TickManager?.TicksGame ?? 0;
            var result = new List<HistoricalPreparationGroupData>();
            foreach (HistoricalPreparationGroupConfig group in (config.groups ?? new List<HistoricalPreparationGroupConfig>())
                .Where(item => item != null).OrderBy(item => item.displayOrder))
            {
                var data = new HistoricalPreparationGroupData { Id = group.id, Title = group.title, Description = group.description };
                foreach (HistoricalPreparationProgressEntryConfig entry in group.entries ?? new List<HistoricalPreparationProgressEntryConfig>())
                {
                    if (entry == null) continue;
                    HistoricalPreparationProgressData progress = BuildEntry(entry, instance, ground, groundDef,
                        groundResult, seating, banquet, now);
                    if (progress != null && progress.Availability != HistoricalPreparationDataAvailability.NotApplicable)
                        data.Entries.Add(progress);
                }
                if (data.Entries.Count == 0) continue;
                data.DeadlineText = group.id switch
                {
                    "CeremonyGround" => "只追踪完整即位礼院蓝图是否建成；不检查建筑朝向。",
                    "CeremonySeating" => "座位筹备截止：正式仪式开始；实际就座情况在仪式期间记录。",
                    "AccessionBanquet" when banquet?.active == true => "宴席阶段截止：约 "
                        + (Math.Max(0, banquet.deadlineTick - now) / 2500f).ToString("0.0") + " 游戏小时后。",
                    "AccessionBanquet" => "食物库存为当前记录；宾客实际进食只在宴席阶段统计。",
                    _ => string.Empty
                };
                result.Add(data);
            }
            return result;
        }

        private static HistoricalPreparationProgressData BuildEntry(HistoricalPreparationProgressEntryConfig entry,
            HistoricalEventInstance instance, HistoricalCeremonyPreparationRuntime ground,
            HistoricalCeremonyPreparationDef groundDef, HistoricalCeremonyPreparationResult groundResult,
            HistoricalCeremonySeatingRuntime seating, HistoricalBanquetRuntime banquet, int now)
        {
            switch (entry.metricId)
            {
                case "accession_blueprint":
                    List<HistoricalBuildingPlanInstance> accessionPlans = WorldComponent_HistoricalBuildingPlans.Current?.instances
                        ?.Where(plan => plan != null && plan.planDefName == "HBP_ZW_009_FullAccessionHall"
                            && plan.targetTileId == instance.targetTileId
                            && (plan.sourceHistoricalEventId == instance.eventId
                                || plan.sourceHistoricalEventId == "HE_ZhengWuGongAccession"))
                        .OrderByDescending(plan => plan.createdTick).ToList()
                        ?? new List<HistoricalBuildingPlanInstance>();
                    HistoricalBuildingPlanInstance completedPlan = accessionPlans.FirstOrDefault(plan =>
                        plan.hasEverCompleted || plan.currentlyMeetsRequirements
                        || plan.state == HistoricalBuildingPlanState.Completed
                        || HistoricalBuildingPlanService.IsCurrentlyComplete(plan.instanceId));
                    if (completedPlan != null)
                        return Simple(entry, "已建成", HistoricalPreparationDataAvailability.Live,
                            HistoricalPreparationEvaluationState.Finalized,
                            completedPlan.completedTick >= 0 ? completedPlan.completedTick : now);
                    HistoricalBuildingPlanInstance currentPlan = accessionPlans.FirstOrDefault(plan =>
                        plan.state != HistoricalBuildingPlanState.Cancelled
                            && plan.state != HistoricalBuildingPlanState.Unavailable);
                    if (currentPlan == null)
                        return Simple(entry, "尚未放置完整即位礼院蓝图", HistoricalPreparationDataAvailability.Live,
                            HistoricalPreparationEvaluationState.Preparing, now);
                    if (currentPlan.state == HistoricalBuildingPlanState.Available)
                        return Simple(entry, "蓝图已准备，等待在地图上放置", HistoricalPreparationDataAvailability.Live,
                            HistoricalPreparationEvaluationState.Preparing, now);
                    HistoricalBuildingPlanProgress blueprintProgress = HistoricalBuildingPlanService.GetProgress(currentPlan.instanceId);
                    return Simple(entry, "建造中：必需项目 " + blueprintProgress.requiredComplete + " / "
                        + blueprintProgress.requiredTotal + " 已完成", HistoricalPreparationDataAvailability.Live,
                        HistoricalPreparationEvaluationState.Preparing, now);
                case "floor_coverage":
                    if (groundResult?.EvaluationAvailable != true) return MissingOrWaiting(entry, ground, instance,
                        "尚无场地统计记录", groundDef == null ? null : "铜 " + Percent(groundDef.floorBronzeThreshold)
                            + " · 银 " + Percent(groundDef.floorSilverThreshold) + " · 金 " + Percent(groundDef.floorGoldThreshold));
                    return Ratio(entry, groundResult.ArtificialFloorCellCount, groundResult.EligibleFloorCellCount,
                        groundResult.ArtificialFloorCoverage, new[] { groundDef.floorBronzeThreshold, groundDef.floorSilverThreshold, groundDef.floorGoldThreshold },
                        ground?.snapshot != null, instance.state == HistoricalEventState.Completed, ground?.lastEvaluationTick ?? -1);
                case "cleanliness":
                    if (groundResult?.EvaluationAvailable != true) return MissingOrWaiting(entry, ground, instance,
                        "尚无场地统计记录", groundDef == null ? null : "铜 " + Percent(groundDef.cleanBronzeThreshold)
                            + " · 银 " + Percent(groundDef.cleanSilverThreshold) + " · 金 " + Percent(groundDef.cleanGoldThreshold));
                    HistoricalPreparationProgressData clean = Ratio(entry, groundResult.CleanCellCount, groundResult.EvaluatedCellCount,
                        groundResult.CleanCellRatio, new[] { groundDef.cleanBronzeThreshold, groundDef.cleanSilverThreshold, groundDef.cleanGoldThreshold },
                        ground?.snapshot != null, instance.state == HistoricalEventState.Completed, ground?.lastEvaluationTick ?? -1,
                        "存在污物的地格 " + Math.Max(0, groundResult.EvaluatedCellCount - groundResult.CleanCellCount)
                            + "；污物对象 " + groundResult.FilthThingCount + "；暴露遗体 " + groundResult.CorpseCount
                            + (groundDef.requireNoCorpses ? "（评价要求无暴露遗体）" : ""));
                    if (groundDef.requireNoCorpses && groundResult.CorpseCount > 0
                        && clean.RemainingText == "已达到最高进度目标")
                        clean.RemainingText = "洁净比例已到金级阈值，但暴露遗体条件尚未满足";
                    if (groundDef.goldRequiresNoFilth && groundResult.FilthThingCount > 0
                        && clean.RemainingText == "已达到最高进度目标")
                        clean.RemainingText = "洁净比例已到金级阈值，但仍有污物对象";
                    return clean;
                case "active_lights":
                    if (groundResult?.EvaluationAvailable != true) return MissingOrWaiting(entry, ground, instance,
                        "尚无照明统计记录", groundDef == null ? null : "铜 " + groundDef.lightsBronzeCount + " · 银 "
                            + groundDef.lightsSilverCount + " · 金 " + groundDef.lightsGoldCount + " 座");
                    return Count(entry, groundResult.ActiveLightingBuildingCount, groundDef.lightsGoldCount,
                        new[] { groundDef.lightsBronzeCount, groundDef.lightsSilverCount, groundDef.lightsGoldCount },
                        ground?.snapshot != null, instance.state == HistoricalEventState.Completed, ground?.lastEvaluationTick ?? -1, "座",
                        "评价区域内识别 " + groundResult.TotalEligibleLightingBuildings + " 座，当前有效 "
                            + groundResult.ActiveLightingBuildingCount + " 座，无效 " + groundResult.InactiveLightingBuildingCount + " 座。");
                case "dirty_cells":
                    if (groundResult?.EvaluationAvailable != true) return MissingOrWaiting(entry, ground, instance, "尚无场地统计记录");
                    return Simple(entry, Math.Max(0, groundResult.EvaluatedCellCount - groundResult.CleanCellCount) + " 格不洁；污物对象 "
                        + groundResult.FilthThingCount + "；血迹 " + groundResult.BloodFilthCount + "；暴露遗体 " + groundResult.CorpseCount,
                        ground?.snapshot != null ? HistoricalPreparationDataAvailability.FinalSnapshot
                            : instance.state == HistoricalEventState.Completed ? HistoricalPreparationDataAvailability.LastRecorded
                                : HistoricalPreparationDataAvailability.Live,
                        ground?.snapshot != null && instance.state == HistoricalEventState.Completed
                            ? HistoricalPreparationEvaluationState.Finalized : ground?.snapshot != null
                                ? HistoricalPreparationEvaluationState.EvaluationLocked : HistoricalPreparationEvaluationState.Preparing,
                        ground?.lastEvaluationTick ?? -1);
                case "expected_audience":
                    if (seating != null && !seating.unavailableReason.NullOrEmpty()) return Unavailable(entry, seating.unavailableReason);
                    if (seating?.lastPreviewTick < 0 || seating == null) return Waiting(entry, "载入郑邑地图后由座位系统统计", -1);
                    int expected = seating.expectedAudienceCount;
                    return new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label,
                        CurrentText = expected < 0 ? "正式名单尚未确定" : expected + " 人", Availability = instance.state == HistoricalEventState.Completed
                            ? HistoricalPreparationDataAvailability.LastRecorded : HistoricalPreparationDataAvailability.Live,
                        EvaluationState = instance.state == HistoricalEventState.Completed ? HistoricalPreparationEvaluationState.NotEvaluated
                            : seating.snapshotCaptured ? HistoricalPreparationEvaluationState.EvaluationLocked : HistoricalPreparationEvaluationState.Preparing,
                        LastUpdatedTick = seating.lastPreviewTick };
                case "available_seats":
                    if (seating != null && !seating.unavailableReason.NullOrEmpty()) return Unavailable(entry, seating.unavailableReason);
                    if (seating?.lastPreviewTick < 0 || seating == null) return Waiting(entry, "载入郑邑地图后由座位系统统计", -1);
                    expected = seating.expectedAudienceCount;
                    return Count(entry, seating.currentValidSeatCount, Math.Max(0, expected),
                        Thresholds(HistoricalCeremonySeatingService.ConfigurationFor(instance), expected), seating.snapshotCaptured,
                        instance.state == HistoricalEventState.Completed,
                        seating.lastPreviewTick, "座", seating.unavailableReason);
                case "actual_seated":
                    if (seating?.snapshot != null)
                        return Simple(entry, seating.snapshot.actualSeatedPawnCount + " / " + seating.snapshot.eligibleAudienceCount + " 人",
                            HistoricalPreparationDataAvailability.FinalSnapshot, instance.state == HistoricalEventState.Completed
                                ? HistoricalPreparationEvaluationState.Finalized : HistoricalPreparationEvaluationState.EvaluationLocked,
                            seating.snapshot.capturedTick);
                    if (seating?.audienceInitialized != true)
                        return Waiting(entry, "正式仪式开始后统计实际就座人数", seating?.lastPreviewTick ?? -1);
                    if (seating.currentActualSeatedCount < 0)
                        return Waiting(entry, "等待座位系统首次记录实际就座状态", seating.lastPreviewTick);
                    int seated = Math.Max(0, seating.currentActualSeatedCount);
                    return Simple(entry, seated + " / " + seating.eligibleAudience.Count + " 人",
                        instance.state == HistoricalEventState.Completed ? HistoricalPreparationDataAvailability.LastRecorded
                            : HistoricalPreparationDataAvailability.Live,
                        instance.state == HistoricalEventState.Completed ? HistoricalPreparationEvaluationState.NotEvaluated
                            : HistoricalPreparationEvaluationState.Evaluating, seating.lastPreviewTick);
                case "fine_meals":
                    if (banquet?.snapshot == null && banquet != null && !banquet.unavailableReason.NullOrEmpty())
                        return Unavailable(entry, banquet.unavailableReason);
                    if (banquet == null || banquet.lastInventoryScanTick < 0) return Waiting(entry, "宴席食物区载入后统计库存", -1);
                    return Count(entry, banquet.preparedFineMeals, Math.Max(0, banquet.expectedParticipantCount), null,
                        banquet.snapshot != null, instance.state == HistoricalEventState.Completed, banquet.lastInventoryScanTick, "份", banquet.unavailableReason);
                case "lavish_meals":
                    if (banquet?.snapshot == null && banquet != null && !banquet.unavailableReason.NullOrEmpty())
                        return Unavailable(entry, banquet.unavailableReason);
                    if (banquet == null || banquet.lastInventoryScanTick < 0) return Waiting(entry, "宴席食物区载入后统计库存", -1);
                    return Count(entry, banquet.preparedLavishMeals, Math.Max(0, banquet.expectedParticipantCount), null,
                        banquet.snapshot != null, instance.state == HistoricalEventState.Completed, banquet.lastInventoryScanTick, "份", banquet.unavailableReason);
                case "meals_consumed":
                    if (banquet?.snapshot != null)
                        return Simple(entry, banquet.snapshot.servedParticipants + " / " + banquet.snapshot.eligibleParticipantCount + " 人实际进食",
                            HistoricalPreparationDataAvailability.FinalSnapshot, instance.state == HistoricalEventState.Completed
                                ? HistoricalPreparationEvaluationState.Finalized : HistoricalPreparationEvaluationState.EvaluationLocked,
                            banquet.snapshot.capturedTick);
                    if (banquet?.startAttempted != true) return Waiting(entry, "宴席开始后记录宾客实际进食", banquet?.lastInventoryScanTick ?? -1);
                    int served = banquet.records?.Select(record => record.pawnId).Distinct().Count() ?? 0;
                    int participants = banquet.participants?.Count ?? Math.Max(0, banquet.expectedParticipantCount);
                    return Simple(entry, served + " / " + participants + " 人实际进食",
                        instance.state == HistoricalEventState.Completed ? HistoricalPreparationDataAvailability.LastRecorded
                            : HistoricalPreparationDataAvailability.Live,
                        instance.state == HistoricalEventState.Completed ? HistoricalPreparationEvaluationState.NotEvaluated
                            : HistoricalPreparationEvaluationState.Evaluating, banquet.lastInventoryScanTick);
                case "fine_consumed":
                case "lavish_consumed":
                    if (banquet?.snapshot != null)
                    {
                        int finalCount = entry.metricId == "fine_consumed" ? banquet.snapshot.fineMealsConsumed : banquet.snapshot.lavishMealsConsumed;
                        return Simple(entry, finalCount + " 份已实际消耗",
                            HistoricalPreparationDataAvailability.FinalSnapshot, instance.state == HistoricalEventState.Completed
                                ? HistoricalPreparationEvaluationState.Finalized : HistoricalPreparationEvaluationState.EvaluationLocked,
                            banquet.snapshot.capturedTick);
                    }
                    if (banquet?.startAttempted != true) return Waiting(entry, "宴席开始后记录实际食物消耗", banquet?.lastInventoryScanTick ?? -1);
                    int consumed = banquet.records?.Count(record => record.tier == (entry.metricId == "fine_consumed"
                        ? HistoricalBanquetMealTier.Fine : HistoricalBanquetMealTier.Lavish)) ?? 0;
                    return Simple(entry, consumed + " 份已实际消耗",
                        instance.state == HistoricalEventState.Completed ? HistoricalPreparationDataAvailability.LastRecorded
                            : HistoricalPreparationDataAvailability.Live,
                        instance.state == HistoricalEventState.Completed ? HistoricalPreparationEvaluationState.NotEvaluated
                            : HistoricalPreparationEvaluationState.Evaluating, banquet.lastInventoryScanTick);
                case "presentation_summary":
                    HistoricalCeremonyPresentationReport presentation = HistoricalPreparationPresentationService.Current(instance);
                    return Simple(entry, HistoricalPreparationPresentationService.Describe(instance),
                        presentation == null ? HistoricalPreparationDataAvailability.MissingRecord
                            : instance.state == HistoricalEventState.Completed ? HistoricalPreparationDataAvailability.LastRecorded
                                : HistoricalPreparationDataAvailability.Live,
                        instance.state == HistoricalEventState.Completed ? HistoricalPreparationEvaluationState.Finalized
                            : HistoricalPreparationEvaluationState.Evaluating,
                        presentation?.lastUpdatedTick ?? -1);
                default:
                    return new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label,
                        CurrentText = "此记录不适用于当前事件", Availability = HistoricalPreparationDataAvailability.NotApplicable,
                        EvaluationState = HistoricalPreparationEvaluationState.NotEvaluated };
            }
        }

        private static int[] Thresholds(HistoricalCeremonySeatingDef def, int expected) => def == null || expected <= 0
            ? null : new[] { Mathf.CeilToInt(expected * def.bronzeThreshold), Mathf.CeilToInt(expected * def.silverThreshold), Mathf.CeilToInt(expected * def.goldThreshold) };

        private static HistoricalPreparationProgressData Ratio(HistoricalPreparationProgressEntryConfig entry, int current,
            int total, float ratio, float[] thresholds, bool snapshot, bool finalized, int tick, string diagnostic = null)
        {
            var data = new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label, Type = HistoricalPreparationProgressType.Percentage,
                CurrentText = total > 0 ? current + " / " + total + " 格（" + (ratio * 100f).ToString("0.0") + "%）" : "无法评价",
                Progress = Mathf.Clamp01(ratio), HasNumericProgress = total > 0, Availability = snapshot ? HistoricalPreparationDataAvailability.FinalSnapshot
                    : finalized ? HistoricalPreparationDataAvailability.LastRecorded : HistoricalPreparationDataAvailability.Live,
                EvaluationState = snapshot ? finalized ? HistoricalPreparationEvaluationState.Finalized : HistoricalPreparationEvaluationState.EvaluationLocked
                    : finalized ? HistoricalPreparationEvaluationState.NotEvaluated : HistoricalPreparationEvaluationState.Preparing,
                LastUpdatedTick = tick, DiagnosticText = diagnostic };
            data.TargetText = thresholds == null ? null : "铜 " + Percent(thresholds[0]) + " · 银 "
                + Percent(thresholds[1]) + " · 金 " + Percent(thresholds[2]);
            data.RemainingText = RemainingRatio(current, total, thresholds);
            return data;
        }

        private static HistoricalPreparationProgressData Count(HistoricalPreparationProgressEntryConfig entry, int current,
            int target, int[] thresholds, bool snapshot, bool finalized, int tick, string unit, string diagnostic = null)
        {
            var data = new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label, Type = thresholds == null
                    ? HistoricalPreparationProgressType.Count : HistoricalPreparationProgressType.Tier,
                CurrentText = target > 0 ? current + " / " + target + " " + unit : current + " " + unit,
                Progress = target <= 0 ? 0f : Mathf.Clamp01(current / (float)target), HasNumericProgress = target > 0,
                Availability = snapshot ? HistoricalPreparationDataAvailability.FinalSnapshot
                    : finalized ? HistoricalPreparationDataAvailability.LastRecorded : HistoricalPreparationDataAvailability.Live,
                EvaluationState = snapshot ? finalized ? HistoricalPreparationEvaluationState.Finalized : HistoricalPreparationEvaluationState.EvaluationLocked
                    : finalized ? HistoricalPreparationEvaluationState.NotEvaluated : HistoricalPreparationEvaluationState.Preparing,
                LastUpdatedTick = tick, DiagnosticText = diagnostic };
            if (thresholds != null) data.RemainingText = RemainingCount(current, thresholds, unit);
            if (thresholds != null) data.TargetText = "铜 " + thresholds[0] + unit + " · 银 " + thresholds[1] + unit + " · 金 " + thresholds[2] + unit;
            return data;
        }

        private static string RemainingRatio(int current, int total, float[] thresholds)
        {
            if (total <= 0 || thresholds == null) return "";
            foreach (float threshold in thresholds)
            {
                int target = Mathf.CeilToInt(total * threshold);
                if (current < target) return "距下一档还差 " + (target - current) + " 格";
            }
            return "已达到最高进度目标";
        }

        private static string RemainingCount(int current, int[] thresholds, string unit)
        {
            foreach (int target in thresholds ?? Array.Empty<int>())
                if (current < target) return "距下一档还差 " + (target - current) + unit;
            return thresholds == null || thresholds.Length == 0 ? "" : "已达到最高进度目标";
        }

        private static HistoricalPreparationProgressData MissingOrWaiting(HistoricalPreparationProgressEntryConfig entry,
            HistoricalCeremonyPreparationRuntime runtime, HistoricalEventInstance instance, string wait, string target = null)
        {
            if (instance.state == HistoricalEventState.Completed)
                return new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label, CurrentText = "缺少历史记录，无法追溯",
                    Availability = HistoricalPreparationDataAvailability.MissingRecord, EvaluationState = HistoricalPreparationEvaluationState.NotEvaluated,
                    TargetText = target, DiagnosticText = "没有保存正式评价快照，不根据当前地图反推历史结果。" };
            if (runtime?.lifecycle == HistoricalPreparationLifecycle.Unavailable)
                return new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label, CurrentText = "无法评价",
                    Availability = HistoricalPreparationDataAvailability.MissingRecord, EvaluationState = HistoricalPreparationEvaluationState.NotEvaluated,
                    TargetText = target, DiagnosticText = runtime.unavailableReason };
            HistoricalPreparationProgressData pending = Waiting(entry, wait, runtime?.lastEvaluationTick ?? -1);
            pending.TargetText = target;
            return pending;
        }

        private static HistoricalPreparationProgressData Unavailable(HistoricalPreparationProgressEntryConfig entry, string reason) =>
            new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label, CurrentText = "无法评价",
                Availability = HistoricalPreparationDataAvailability.MissingRecord, EvaluationState = HistoricalPreparationEvaluationState.NotEvaluated,
                DiagnosticText = reason };

        private static string Percent(float value) => (value * 100f).ToString("0.#") + "%";

        private static HistoricalPreparationProgressData Waiting(HistoricalPreparationProgressEntryConfig entry, string text, int tick) =>
            new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label, CurrentText = text,
                Availability = HistoricalPreparationDataAvailability.NotYetAvailable,
                EvaluationState = HistoricalPreparationEvaluationState.AwaitingEvaluation, LastUpdatedTick = tick };

        private static HistoricalPreparationProgressData Simple(HistoricalPreparationProgressEntryConfig entry, string text,
            HistoricalPreparationDataAvailability availability, HistoricalPreparationEvaluationState state, int tick) =>
            new HistoricalPreparationProgressData { Id = entry.id, Label = entry.label, CurrentText = text,
                Availability = availability, EvaluationState = state, LastUpdatedTick = tick };
    }

    public static class HistoricalOnSitePreparationRenderer
    {
        private static readonly HashSet<string> CollapsedGroups = new HashSet<string>(StringComparer.Ordinal);
        private static string pendingScrollInstanceKey;
        private static string pendingScrollGroupId;

        public static void ExpandGroup(HistoricalEventInstance instance, string groupId)
        {
            if (instance == null || groupId.NullOrEmpty()) return;
            CollapsedGroups.Remove(GroupKey(instance, groupId));
            pendingScrollInstanceKey = instance.eventId + "@" + instance.scheduledTick;
            pendingScrollGroupId = groupId;
        }

        public static bool TryConsumeScrollTarget(HistoricalEventInstance instance, float width, out float targetOffset)
        {
            targetOffset = 0f;
            string instanceKey = instance == null ? null : instance.eventId + "@" + instance.scheduledTick;
            if (pendingScrollGroupId.NullOrEmpty()) return false;
            if (pendingScrollInstanceKey != instanceKey)
            {
                pendingScrollInstanceKey = null;
                pendingScrollGroupId = null;
                return false;
            }
            string groupId = pendingScrollGroupId;
            pendingScrollGroupId = null;
            pendingScrollInstanceKey = null;
            List<HistoricalPreparationGroupData> groups = HistoricalOnSitePreparationDataProvider.Build(instance);
            targetOffset = 38f;
            foreach (HistoricalPreparationGroupData group in groups)
            {
                if (group.Id == groupId) return true;
                targetOffset += 25f;
                if (CollapsedGroups.Contains(GroupKey(instance, group.Id))) continue;
                if (!group.Description.NullOrEmpty()) targetOffset += Mathf.Max(24f, Text.CalcHeight(group.Description, width)) + 2f;
                foreach (HistoricalPreparationProgressData item in group.Entries)
                {
                    string line = item.Label + "：" + item.CurrentText + "（" + AvailabilityLabel(item.Availability)
                        + " · " + EvaluationLabel(item.EvaluationState) + "）";
                    targetOffset += Mathf.Max(24f, Text.CalcHeight(line, width));
                    if (!item.DiagnosticText.NullOrEmpty()) targetOffset += Mathf.Max(22f, Text.CalcHeight(item.DiagnosticText, width - 16f)) + 2f;
                    if (!item.TargetText.NullOrEmpty()) targetOffset += 23f;
                    if (!item.RemainingText.NullOrEmpty()) targetOffset += 23f;
                    if (item.HasNumericProgress) targetOffset += 10f;
                }
                if (!group.DeadlineText.NullOrEmpty()) targetOffset += 25f;
                if (HasCachedMapAction(instance, group.Id)) targetOffset += 34f;
                targetOffset += 4f;
            }
            return false;
        }

        public static float GetContentHeight(float width, HistoricalEventInstance instance, bool showTitle = false, string groupId = null)
        {
            List<HistoricalPreparationGroupData> groups = HistoricalOnSitePreparationDataProvider.Build(instance)
                .Where(group => groupId.NullOrEmpty() || group.Id == groupId).ToList();
            if (groups.Count == 0) return 0f;
            float height = (showTitle ? 30f : 0f) + (groupId.NullOrEmpty() ? 38f : 0f);
            foreach (HistoricalPreparationGroupData group in groups)
            {
                height += 29f;
                if (CollapsedGroups.Contains(GroupKey(instance, group.Id))) continue;
                if (!group.Description.NullOrEmpty()) height += Mathf.Max(24f, Text.CalcHeight(group.Description, width)) + 2f;
                foreach (HistoricalPreparationProgressData item in group.Entries)
                {
                    string line = item.Label + "：" + item.CurrentText + "（" + AvailabilityLabel(item.Availability)
                        + " · " + EvaluationLabel(item.EvaluationState) + "）";
                    height += Mathf.Max(24f, Text.CalcHeight(line, width));
                    if (!item.DiagnosticText.NullOrEmpty()) height += Mathf.Max(22f, Text.CalcHeight(item.DiagnosticText, width - 16f)) + 2f;
                    if (!item.TargetText.NullOrEmpty()) height += 23f;
                    if (!item.RemainingText.NullOrEmpty()) height += 23f;
                    if (item.HasNumericProgress) height += 10f;
                }
                if (!group.DeadlineText.NullOrEmpty()) height += 25f;
                if (HasCachedMapAction(instance, group.Id)) height += 34f;
                height += 4f;
            }
            return height + 4f;
        }

        public static float Draw(float width, float y, HistoricalEventInstance instance, bool showTitle = true, string groupId = null)
        {
            List<HistoricalPreparationGroupData> groups = HistoricalOnSitePreparationDataProvider.Build(instance)
                .Where(group => groupId.NullOrEmpty() || group.Id == groupId).ToList();
            if (groups.Count == 0) return y;
            if (showTitle)
            {
                Widgets.Label(new Rect(0f, y, width, 30f), "现场筹备与实时进度");
                y += 30f;
            }
            if (groupId.NullOrEmpty())
            {
                Widgets.Label(new Rect(0f, y, width, 34f), "以下内容反馈可选的现场准备情况，不会阻止历史事件按时发生。实际座位与食物消费会与准备数量分开记录。");
                y += 38f;
            }
            foreach (HistoricalPreparationGroupData group in groups)
            {
                string groupKey = GroupKey(instance, group.Id);
                bool expanded = !CollapsedGroups.Contains(groupKey);
                string arrow = expanded ? "▼ " : "▶ ";
                if (Widgets.ButtonText(new Rect(0f, y, width, 25f), arrow + group.Title))
                {
                    if (expanded) CollapsedGroups.Add(groupKey);
                    else CollapsedGroups.Remove(groupKey);
                    expanded = !expanded;
                }
                y += 25f;
                if (!expanded) continue;
                if (!group.Description.NullOrEmpty())
                {
                    float h = Mathf.Max(24f, Text.CalcHeight(group.Description, width));
                    Widgets.Label(new Rect(0f, y, width, h), group.Description); y += h + 2f;
                }
                foreach (HistoricalPreparationProgressData item in group.Entries)
                {
                    string status = AvailabilityLabel(item.Availability);
                    string line = item.Label + "：" + item.CurrentText + "（" + status + " · "
                        + EvaluationLabel(item.EvaluationState) + "）";
                    float h = Mathf.Max(24f, Text.CalcHeight(line, width));
                    Rect row = new Rect(0f, y, width, h);
                    Widgets.Label(row, line);
                    if (!item.DiagnosticText.NullOrEmpty()) TooltipHandler.TipRegion(row, item.DiagnosticText);
                    y += h;
                    if (!item.DiagnosticText.NullOrEmpty())
                    {
                        float diagnosticHeight = Mathf.Max(22f, Text.CalcHeight(item.DiagnosticText, width - 16f));
                        Widgets.Label(new Rect(16f, y, width - 16f, diagnosticHeight), item.DiagnosticText);
                        y += diagnosticHeight + 2f;
                    }
                    if (!item.TargetText.NullOrEmpty())
                    {
                        Widgets.Label(new Rect(16f, y, width - 16f, 23f), "评价目标：" + item.TargetText);
                        y += 23f;
                    }
                    if (!item.RemainingText.NullOrEmpty())
                    {
                        Widgets.Label(new Rect(16f, y, width - 16f, 23f), item.RemainingText);
                        y += 23f;
                    }
                    if (item.HasNumericProgress)
                    {
                        Rect bar = new Rect(16f, y, width - 16f, 6f);
                        Widgets.FillableBar(bar, item.Progress);
                        y += 10f;
                    }
                }
                if (!group.DeadlineText.NullOrEmpty()) { Widgets.Label(new Rect(0f, y, width, 23f), group.DeadlineText); y += 25f; }
                if (DrawMapAction(width, y, instance, group.Id)) y += 34f;
                y += 4f;
            }
            return y + 4f;
        }

        private static string GroupKey(HistoricalEventInstance instance, string groupId) =>
            (instance?.eventId ?? "") + "@" + (instance?.scheduledTick ?? 0) + "/" + groupId;

        private static bool HasCachedMapAction(HistoricalEventInstance instance, string groupId)
        {
            if (instance == null) return false;
            switch (groupId)
            {
                case "CeremonyGround": return instance.preparationAchievements?.evaluationAreaCells?.Count > 0;
                case "CeremonySeating": return instance.accessionScene?.seating?.audienceAreaCells?.Count > 0;
                case "AccessionBanquet": return instance.accessionScene?.banquet?.diningCells?.Count > 0;
                default: return false;
            }
        }

        private static bool DrawMapAction(float width, float y, HistoricalEventInstance instance, string groupId)
        {
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.Disposed && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (map == null) return false;
            List<IntVec3> cells = groupId switch
            {
                "CeremonyGround" => instance.preparationAchievements?.evaluationAreaCells,
                "CeremonySeating" => instance.accessionScene?.seating?.audienceAreaCells,
                "AccessionBanquet" => instance.accessionScene?.banquet?.diningCells,
                _ => null
            };
            if (cells == null || cells.Count == 0) return false;
            bool drew = false;
            string label = groupId switch
            {
                "CeremonyGround" => "定位仪式场地",
                "CeremonySeating" => "定位观礼区域",
                "AccessionBanquet" => "定位宴席区域",
                _ => "定位区域"
            };
            if (groupId == "AccessionBanquet")
            {
                List<IntVec3> foodCells = instance.accessionScene?.banquet?.foodCells;
                float gap = 6f;
                float buttonWidth = (width - gap) / 2f;
                drew |= DrawAreaButton(new Rect(0f, y, buttonWidth, 28f), "定位宴席区域", map, cells);
                if (foodCells != null && foodCells.Count > 0)
                    drew |= DrawAreaButton(new Rect(buttonWidth + gap, y, buttonWidth, 28f), "定位食物供应区", map, foodCells);
                return drew;
            }
            return DrawAreaButton(new Rect(0f, y, width, 28f), label, map, cells, groupId == "CeremonyGround" ? instance : null);
        }

        private static bool DrawAreaButton(Rect rect, string label, Map map, List<IntVec3> cells,
            HistoricalEventInstance preparationInstance = null)
        {
            if (!Widgets.ButtonText(rect, label)) return true;
            if (preparationInstance != null) HistoricalCeremonyPreparationService.ShowEvaluationArea(map, preparationInstance);
            else HistoricalBanquetService.ShowArea(map, cells);
            IntVec3 center = cells[cells.Count / 2];
            if (Find.CurrentMap == map) Find.CameraDriver.JumpToCurrentMapLoc(center);
            else CameraJumper.TryJump(new GlobalTargetInfo(center, map), CameraJumper.MovementMode.Pan);
            return true;
        }

        private static string AvailabilityLabel(HistoricalPreparationDataAvailability availability) => availability switch
        {
            HistoricalPreparationDataAvailability.Live => "实时统计",
            HistoricalPreparationDataAvailability.LastRecorded => "最近一次记录",
            HistoricalPreparationDataAvailability.FinalSnapshot => "最终快照",
            HistoricalPreparationDataAvailability.MissingRecord => "缺少记录",
            HistoricalPreparationDataAvailability.NotApplicable => "不适用",
            _ => "数据尚不可用"
        };

        private static string EvaluationLabel(HistoricalPreparationEvaluationState state) => state switch
        {
            HistoricalPreparationEvaluationState.Preparing => "筹备中",
            HistoricalPreparationEvaluationState.AwaitingEvaluation => "等待统计",
            HistoricalPreparationEvaluationState.Evaluating => "评价进行中",
            HistoricalPreparationEvaluationState.EvaluationLocked => "评价已锁定",
            HistoricalPreparationEvaluationState.Finalized => "最终结果",
            _ => "未评价"
        };
    }

    internal sealed class OnSitePreparationSectionRenderer : IHistoricalDetailSectionRenderer
    {
        public string SectionType => "OnSitePreparation";
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalOnSitePreparationDataProvider.Build(context?.HistoricalEventInstance)
                .Any(group => config.groupId.NullOrEmpty() || group.Id == config.groupId);
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalOnSitePreparationRenderer.GetContentHeight(width, context?.HistoricalEventInstance, false, config.groupId);
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalOnSitePreparationRenderer.Draw(rect.width, rect.y, context?.HistoricalEventInstance, false, config.groupId);
    }
}
