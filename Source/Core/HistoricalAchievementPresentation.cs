using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalAchievementPresentationType { Binary, Tiered, Composite }
    public enum HistoricalAchievementPresentationStatus
    {
        NotYetAvailable, Preparing, AwaitingActivity, Evaluating, EvaluationLocked,
        Awarded, NotAwarded, NotEvaluated, MissingRecord, AwaitingLaterCompletion
    }

    public sealed class HistoricalAchievementCompositeRequirementConfig
    {
        public string achievementId;
        public string label;
    }

    public sealed class HistoricalAchievementTierConfig
    {
        public string tierId;
        public string label;
        public string requirement;
        public int displayOrder;
    }

    public sealed class HistoricalAchievementPresentationEntryConfig
    {
        public string achievementId;
        public string title;
        public string shortDescription;
        public string historicalSignificance;
        public string conditionText;
        public string type = "Tiered";
        public string providerId;
        public string category;
        public string iconPath;
        public int displayOrder;
        public bool optional = true;
        public string relatedPreparationGroupId;
        public string relatedSubQuestId;
        public int compositeRequiredCount;
        public List<HistoricalAchievementTierConfig> tiers = new List<HistoricalAchievementTierConfig>();
        public List<HistoricalAchievementCompositeRequirementConfig> compositeRequirements =
            new List<HistoricalAchievementCompositeRequirementConfig>();
    }

    public sealed class HistoricalAchievementPresentationDef : Def
    {
        public string eventId;
        public bool showSummaryCounts = true;
        public bool showCompactTierTable;
        public bool summaryDefaultExpanded;
        public bool achievementDefaultExpanded;
        public string compactTableFootnote;
        public List<HistoricalAchievementPresentationEntryConfig> achievements =
            new List<HistoricalAchievementPresentationEntryConfig>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (eventId.NullOrEmpty()) yield return "eventId is required.";
            if (achievements == null || achievements.Count == 0) yield return "At least one achievement display entry is required.";
            foreach (HistoricalAchievementPresentationEntryConfig item in achievements ?? new List<HistoricalAchievementPresentationEntryConfig>())
            {
                if (item == null) { yield return "An achievement display entry is null."; continue; }
                if (item.achievementId.NullOrEmpty() || item.title.NullOrEmpty() || item.type.NullOrEmpty())
                    yield return "Every achievement display entry requires achievementId, title and type.";
                if (!new[] { "Binary", "Tiered", "Composite" }.Contains(item.type, StringComparer.OrdinalIgnoreCase))
                    yield return "Unknown achievement type '" + item.type + "'.";
            }
            foreach (string duplicate in (achievements ?? new List<HistoricalAchievementPresentationEntryConfig>())
                .Where(item => item != null && !item.achievementId.NullOrEmpty())
                .GroupBy(item => item.achievementId, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key))
                yield return "Duplicate achievementId '" + duplicate + "'.";
        }
    }

    public sealed class HistoricalAchievementTierDisplayData
    {
        public string TierId;
        public string DisplayName;
        public int DisplayOrder;
        public string RequirementText;
    }

    public sealed class HistoricalAchievementRequirementDisplayData
    {
        public string Label;
        public string Value;
        public bool IsSatisfied;
    }

    public sealed class HistoricalAchievementDisplayData
    {
        public string AchievementId;
        public string HistoricalEventInstanceId;
        public string Title;
        public string ShortDescription;
        public string ConditionText;
        public string HistoricalSignificance;
        public string IconPath;
        public string Category;
        public HistoricalAchievementPresentationType Type;
        public bool IsOptional;
        public int DisplayOrder;
        public HistoricalAchievementPresentationStatus Status;
        public HistoricalDetailDataStatus DataAvailability;
        public string CurrentText;
        public string EstimatedTierId;
        public string FinalTierId;
        public string EvaluationTimeText;
        public string EvaluationResultText;
        public string UnmetConditionText;
        public string NextTierReasonText;
        public int AwardedTick = -1;
        public int EvaluatedTick = -1;
        public string RelatedPreparationGroupId;
        public string RelatedSubQuestId;
        public int CompositeRequiredCount;
        public readonly List<HistoricalAchievementTierDisplayData> Tiers = new List<HistoricalAchievementTierDisplayData>();
        public readonly List<HistoricalAchievementRequirementDisplayData> CompositeRequirements =
            new List<HistoricalAchievementRequirementDisplayData>();
        public readonly List<HistoricalReportMetric> ResultMetrics = new List<HistoricalReportMetric>();
        public bool IsAwarded => Status == HistoricalAchievementPresentationStatus.Awarded;
    }

    public sealed class HistoricalAchievementSummaryDisplayData
    {
        public string EventInstanceId;
        public bool IsFinal;
        public readonly List<HistoricalAchievementDisplayData> Achievements = new List<HistoricalAchievementDisplayData>();
        public int AwardedCount => Achievements.Count(item => item.IsAwarded);
        public int BinaryCount => Achievements.Count(item => item.Type == HistoricalAchievementPresentationType.Binary);
        public int BinaryAwardedCount => Achievements.Count(item => item.Type == HistoricalAchievementPresentationType.Binary && item.IsAwarded);
        public int TieredCount => Achievements.Count(item => item.Type == HistoricalAchievementPresentationType.Tiered);
        public int TieredAwardedCount => Achievements.Count(item => item.Type == HistoricalAchievementPresentationType.Tiered && item.IsAwarded);
        public int GoldCount => Achievements.Count(item => item.Type == HistoricalAchievementPresentationType.Tiered
            && item.Status == HistoricalAchievementPresentationStatus.Awarded && item.FinalTierId == "Gold");
        public int SilverCount => Achievements.Count(item => item.Type == HistoricalAchievementPresentationType.Tiered
            && item.Status == HistoricalAchievementPresentationStatus.Awarded && item.FinalTierId == "Silver");
        public int BronzeCount => Achievements.Count(item => item.Type == HistoricalAchievementPresentationType.Tiered
            && item.Status == HistoricalAchievementPresentationStatus.Awarded && item.FinalTierId == "Bronze");
        public int NotAwardedCount => Achievements.Count(item => item.Status == HistoricalAchievementPresentationStatus.NotAwarded);
        public int NotEvaluatedCount => Achievements.Count(item => item.Status == HistoricalAchievementPresentationStatus.NotEvaluated);
        public int MissingRecordCount => Achievements.Count(item => item.Status == HistoricalAchievementPresentationStatus.MissingRecord);
        public int AwaitingLaterCount => Achievements.Count(item => item.Status == HistoricalAchievementPresentationStatus.AwaitingLaterCompletion);
    }

    /// <summary>Read-only adapter over current ceremony services and the persisted event final report.</summary>
    public static class HistoricalAchievementDisplayProvider
    {
        private sealed class PresentationCacheEntry
        {
            public int tickBucket;
            public HistoricalEventState state;
            public long finalizedTick;
            public HistoricalEventFinalReport report;
            public HistoricalAchievementSummaryDisplayData data;
        }

        private static readonly Dictionary<string, PresentationCacheEntry> PresentationCache =
            new Dictionary<string, PresentationCacheEntry>(StringComparer.Ordinal);
        private static Dictionary<string, HistoricalAchievementPresentationDef> ConfigurationsByEventId;

        public static HistoricalAchievementPresentationDef ConfigurationFor(HistoricalEventInstance instance)
        {
            if (instance == null) return null;
            if (ConfigurationsByEventId == null)
                ConfigurationsByEventId = DefDatabase<HistoricalAchievementPresentationDef>.AllDefsListForReading
                    .Where(def => def != null && !def.eventId.NullOrEmpty())
                    .GroupBy(def => def.eventId, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            return ConfigurationsByEventId.TryGetValue(instance.eventId ?? string.Empty,
                out HistoricalAchievementPresentationDef config) ? config : null;
        }

        public static HistoricalAchievementSummaryDisplayData Build(HistoricalEventInstance instance)
        {
            HistoricalAchievementPresentationDef config = ConfigurationFor(instance);
            if (config == null || instance == null) return null;
            string instanceId = (instance.eventId ?? instance.Definition?.defName ?? "unknown") + "@" + instance.scheduledTick;
            int currentTick = Find.TickManager?.TicksGame ?? -1;
            int tickBucket = currentTick < 0 ? -1 : currentTick / 60;
            HistoricalEventFinalReport currentReport = instance.finalReport;
            long finalizedTick = currentReport?.finalizedTick ?? -1L;
            if (PresentationCache.TryGetValue(instanceId, out PresentationCacheEntry cached)
                && cached.state == instance.state && cached.finalizedTick == finalizedTick
                && ReferenceEquals(cached.report, currentReport)
                && (instance.state == HistoricalEventState.Completed || cached.tickBucket == tickBucket))
                return cached.data;
            if (PresentationCache.Count > 24)
                foreach (string staleKey in PresentationCache.Keys.Take(PresentationCache.Count - 16).ToList()) PresentationCache.Remove(staleKey);

            HistoricalAchievementSummaryDisplayData built = BuildUncached(instance, instanceId, config);
            PresentationCache[instanceId] = new PresentationCacheEntry
            {
                tickBucket = tickBucket,
                state = instance.state,
                finalizedTick = finalizedTick,
                report = currentReport,
                data = built
            };
            return built;
        }

        private static HistoricalAchievementSummaryDisplayData BuildUncached(HistoricalEventInstance instance, string instanceId,
            HistoricalAchievementPresentationDef config)
        {
            HistoricalAchievementSummaryDisplayData result = new HistoricalAchievementSummaryDisplayData
            {
                EventInstanceId = instanceId,
                IsFinal = instance.state == HistoricalEventState.Completed
            };
            HistoricalEventFinalReport report = instance.finalReport;
            Dictionary<string, HistoricalAchievementReportResult> finalResults = (report?.achievements
                    ?? new List<HistoricalAchievementReportResult>())
                .Where(item => item != null && !item.achievementId.NullOrEmpty())
                .GroupBy(item => item.achievementId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            foreach (HistoricalAchievementPresentationEntryConfig entry in (config.achievements ?? new List<HistoricalAchievementPresentationEntryConfig>())
                .Where(item => item != null && !item.achievementId.NullOrEmpty())
                .GroupBy(item => item.achievementId, StringComparer.Ordinal).Select(group => group.First())
                .OrderBy(item => item.displayOrder))
            {
                HistoricalAchievementDisplayData item = BuildEntry(instance, instanceId, entry,
                    finalResults.TryGetValue(entry.achievementId, out HistoricalAchievementReportResult saved) ? saved : null);
                result.Achievements.Add(item);
            }
            return result;
        }

        private static HistoricalAchievementDisplayData BuildEntry(HistoricalEventInstance instance, string instanceId,
            HistoricalAchievementPresentationEntryConfig config, HistoricalAchievementReportResult saved)
        {
            HistoricalAchievementPresentationType type = ParseType(config.type);
            var item = new HistoricalAchievementDisplayData
            {
                AchievementId = config.achievementId,
                HistoricalEventInstanceId = instanceId,
                Title = config.title,
                ShortDescription = config.shortDescription,
                ConditionText = config.conditionText,
                HistoricalSignificance = config.historicalSignificance,
                IconPath = config.iconPath,
                Category = config.category,
                Type = type,
                IsOptional = config.optional,
                DisplayOrder = config.displayOrder,
                RelatedPreparationGroupId = config.relatedPreparationGroupId,
                RelatedSubQuestId = config.relatedSubQuestId,
                CompositeRequiredCount = config.compositeRequiredCount,
                EvaluationTimeText = EvaluationTime(config.providerId),
                DataAvailability = HistoricalDetailDataStatus.NotYetAvailable
            };

            PopulateTierDefinitions(item, instance, config.providerId);
            if (saved != null)
            {
                item.EvaluatedTick = saved.evaluatedTick;
                item.AwardedTick = saved.state == HistoricalReportEvaluationState.NotAchieved
                    || saved.state == HistoricalReportEvaluationState.NotAwarded
                    || saved.state == HistoricalReportEvaluationState.NotEvaluated
                    || saved.state == HistoricalReportEvaluationState.AwaitingLaterCompletion ? -1 : saved.evaluatedTick;
                item.ResultMetrics.AddRange((saved.metrics ?? new List<HistoricalReportMetric>()).Where(metric => metric != null));
                item.FinalTierId = TierId(saved.state);
                item.Status = SavedStatus(saved, type);
                item.DataAvailability = saved.state == HistoricalReportEvaluationState.NotEvaluated
                    && (saved.unavailableReason ?? string.Empty).IndexOf("未保存", StringComparison.Ordinal) >= 0
                        ? HistoricalDetailDataStatus.Unavailable : HistoricalDetailDataStatus.Available;
                item.EvaluationResultText = SavedResultText(saved, item);
                item.UnmetConditionText = SavedFailureText(saved, item, instance);
                item.NextTierReasonText = SavedNextTierText(saved, item, instance);
                if (type == HistoricalAchievementPresentationType.Composite)
                    PopulateCompositeRequirements(instance, config, saved, item);
                return item;
            }

            if (instance.state == HistoricalEventState.Completed)
            {
                PopulateLegacySnapshotFallback(instance, item, config.providerId);
                if (item.FinalTierId != null)
                {
                    item.Status = HistoricalAchievementPresentationStatus.MissingRecord;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.EvaluationResultText = "现场评价快照中保存了" + TierName(item.FinalTierId) + "结果，但完整事件成就记录缺失。";
                    item.UnmetConditionText = "完整历史评价记录未保存，无法核验当时的具体数值。";
                }
                else
                {
                    item.Status = HistoricalAchievementPresentationStatus.MissingRecord;
                    item.DataAvailability = HistoricalDetailDataStatus.Unavailable;
                    item.CurrentText = "暂无完整评价记录。";
                }
                return item;
            }

            PopulateCurrentEstimate(instance, item, config.providerId);
            if (type == HistoricalAchievementPresentationType.Composite)
                PopulateCompositeRequirements(instance, config, null, item);
            return item;
        }

        private static void PopulateCurrentEstimate(HistoricalEventInstance instance, HistoricalAchievementDisplayData item, string providerId)
        {
            HistoricalCeremonyPreparationRuntime preparation = instance.preparationAchievements;
            HistoricalCeremonyPreparationDef preparationDef = HistoricalCeremonyPreparationService.ConfigurationFor(instance);
            HistoricalCeremonyPreparationResult prep = HistoricalCeremonyPreparationService.ResultFor(instance);
            HistoricalCeremonySeatingRuntime seating = instance.accessionScene?.seating;
            HistoricalBanquetRuntime banquet = instance.accessionScene?.banquet;
            bool eventMapLoaded = Find.Maps?.Any(map => map != null && !map.Disposed && !map.IsPocketMap
                && map.Tile.Valid && (int)map.Tile == instance.targetTileId) == true;

            if (providerId == "zw_floor" || providerId == "zw_cleanliness" || providerId == "zw_lighting")
            {
                if (preparation?.snapshot != null)
                {
                    HistoricalCeremonyPreparationResult snapshot = preparation.snapshot.result;
                    item.EstimatedTierId = TierId(providerId == "zw_floor" ? snapshot?.FloorTier
                        : providerId == "zw_cleanliness" ? snapshot?.CleanlinessTier : snapshot?.LightingTier) ?? "NotAchieved";
                    item.Status = HistoricalAchievementPresentationStatus.EvaluationLocked;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.EvaluationResultText = "正式仪式开始时已锁定" + (item.EstimatedTierId == "NotAchieved" ? "未达到铜级" : TierName(item.EstimatedTierId)) + "结果，等待历史事件结算。此时尚未正式获得成就。";
                    AddPreparationMetrics(item, snapshot, providerId);
                    item.NextTierReasonText = SnapshotNextTierReason(snapshot, preparationDef, providerId, true);
                    return;
                }
                if (prep?.EvaluationAvailable == true)
                {
                    HistoricalAchievementTier tier = providerId == "zw_floor" ? prep.FloorTier
                        : providerId == "zw_cleanliness" ? prep.CleanlinessTier : prep.LightingTier;
                    item.EstimatedTierId = TierId(tier) ?? "NotAchieved";
                    item.Status = HistoricalAchievementPresentationStatus.Preparing;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.CurrentText = CurrentPreparationText(prep, providerId);
                    item.NextTierReasonText = SnapshotNextTierReason(prep, preparationDef, providerId, false);
                    AddPreparationMetrics(item, prep, providerId);
                    return;
                }
                if (preparation?.lifecycle == HistoricalPreparationLifecycle.Unavailable)
                {
                    item.Status = HistoricalAchievementPresentationStatus.NotEvaluated;
                    item.DataAvailability = HistoricalDetailDataStatus.Unavailable;
                    item.CurrentText = preparation.unavailableReason ?? "现场评价数据不可用。";
                    return;
                }
                item.Status = HistoricalAchievementPresentationStatus.NotYetAvailable;
                item.DataAvailability = HistoricalDetailDataStatus.NotYetAvailable;
                item.CurrentText = eventMapLoaded ? "等待现场评价系统首次记录。" : "抵达郑邑并载入历史地图后即可查看现场筹备评价。";
                return;
            }

            if (providerId == "zw_seating")
            {
                if (seating?.snapshot != null)
                {
                    item.EstimatedTierId = TierId(seating.snapshot.tier) ?? "NotAchieved";
                    item.Status = HistoricalAchievementPresentationStatus.EvaluationLocked;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.EvaluationResultText = "正式仪式期间的实际就座评价已锁定，等待历史事件结算。";
                    AddSeatingMetrics(item, seating.snapshot);
                }
                else if (seating?.audienceInitialized == true)
                {
                    item.Status = HistoricalAchievementPresentationStatus.Evaluating;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.CurrentText = "正式观礼名单 " + seating.eligibleAudience.Count + " 人；当前实际就座 "
                        + Math.Max(0, seating.currentActualSeatedCount) + " 人。最终评价尚未锁定。";
                }
                else if (seating?.lastPreviewTick >= 0)
                {
                    item.Status = HistoricalAchievementPresentationStatus.AwaitingActivity;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.CurrentText = "预计观礼人数 " + (seating.expectedAudienceCount < 0 ? "尚未确定" : seating.expectedAudienceCount + " 人")
                        + "；当前有效座位 " + seating.currentValidSeatCount + " 个。座位准备充足也需等待宾客实际就座评价。";
                }
                else
                {
                    item.Status = HistoricalAchievementPresentationStatus.NotYetAvailable;
                    item.DataAvailability = HistoricalDetailDataStatus.NotYetAvailable;
                    item.CurrentText = eventMapLoaded ? "等待座位系统统计现场。" : "载入郑邑地图后即可查看座位准备情况；成就最终依据实际就座评价。";
                }
                return;
            }

            if (providerId == "zw_banquet")
            {
                if (banquet?.snapshot != null)
                {
                    item.EstimatedTierId = TierId(banquet.snapshot.tier) ?? "NotAchieved";
                    item.Status = HistoricalAchievementPresentationStatus.EvaluationLocked;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.EvaluationResultText = "宴席实际进食评价已锁定，等待历史事件结算。";
                    AddBanquetMetrics(item, banquet.snapshot);
                }
                else if (banquet?.active == true)
                {
                    int served = banquet.records?.Select(record => record.pawnId).Distinct().Count() ?? 0;
                    item.Status = HistoricalAchievementPresentationStatus.Evaluating;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.CurrentText = "宴席正在进行，已有 " + served + " / " + banquet.participants.Count + " 名宾客实际进食。最终评价尚未确定。";
                }
                else if (banquet?.lastInventoryScanTick >= 0)
                {
                    item.Status = HistoricalAchievementPresentationStatus.AwaitingActivity;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.CurrentText = "当前库存：精致食物 " + banquet.preparedFineMeals + " 份，奢侈食物 "
                        + banquet.preparedLavishMeals + " 份。库存不等于宾客实际进食，等待宴席评价。";
                }
                else
                {
                    item.Status = HistoricalAchievementPresentationStatus.NotYetAvailable;
                    item.DataAvailability = HistoricalDetailDataStatus.NotYetAvailable;
                    item.CurrentText = eventMapLoaded ? "等待宴席区域及库存统计。" : "载入郑邑地图后可查看宴席准备情况；最终评价依据宾客实际进食。";
                }
                return;
            }

            if (providerId == "zw_building_plan")
            {
                List<HistoricalBuildingPlanInstance> plans = WorldComponent_HistoricalBuildingPlans.Current?.instances
                    ?.Where(plan => plan != null && plan.planDefName == "HBP_ZW_009_FullAccessionHall"
                        && plan.targetTileId == instance.targetTileId
                        && (plan.sourceHistoricalEventId == instance.eventId || plan.sourceHistoricalEventId == "HE_ZhengWuGongAccession"))
                    .OrderByDescending(plan => plan.createdTick).ToList() ?? new List<HistoricalBuildingPlanInstance>();
                HistoricalBuildingPlanInstance completed = plans.FirstOrDefault(plan => plan.hasEverCompleted
                    || HistoricalBuildingPlanService.IsCurrentlyComplete(plan.instanceId));
                if (completed != null)
                {
                    item.Status = HistoricalAchievementPresentationStatus.Awarded;
                    item.DataAvailability = HistoricalDetailDataStatus.Available;
                    item.AwardedTick = completed.completedTick;
                    item.EvaluationResultText = "完整即位礼院的全部必需施工条目已完成。";
                    item.ResultMetrics.Add(new HistoricalReportMetric { label = "蓝图", value = "完整即位礼院" });
                    item.ResultMetrics.Add(new HistoricalReportMetric { label = "完工时间", value = completed.completedTick.ToString(CultureInfo.InvariantCulture) });
                    return;
                }
                HistoricalBuildingPlanInstance planInstance = plans.FirstOrDefault();
                item.DataAvailability = HistoricalDetailDataStatus.Available;
                if (planInstance == null)
                {
                    item.Status = HistoricalAchievementPresentationStatus.AwaitingActivity;
                    item.CurrentText = "尚未放置完整即位礼院蓝图。放置后会自动追踪必需建筑与地砖的施工进度。";
                }
                else if (planInstance.state == HistoricalBuildingPlanState.Available)
                {
                    item.Status = HistoricalAchievementPresentationStatus.AwaitingActivity;
                    item.CurrentText = "蓝图已准备，等待在地图上选定位置。";
                }
                else
                {
                    HistoricalBuildingPlanProgress progress = HistoricalBuildingPlanService.GetProgress(planInstance.instanceId);
                    item.Status = HistoricalAchievementPresentationStatus.Evaluating;
                    item.CurrentText = "完整即位礼院施工中：必需条目 " + progress.requiredComplete + " / "
                        + progress.requiredTotal + " 已完成。";
                }
                return;
            }

            item.Status = HistoricalAchievementPresentationStatus.NotYetAvailable;
            item.DataAvailability = HistoricalDetailDataStatus.NotYetAvailable;
            item.CurrentText = "此成就尚无可用的现场评价数据。";
        }

        private static void PopulateLegacySnapshotFallback(HistoricalEventInstance instance,
            HistoricalAchievementDisplayData item, string providerId)
        {
            HistoricalCeremonyPreparationSnapshot preparation = instance.preparationAchievements?.snapshot;
            HistoricalCeremonyPreparationResult prep = preparation?.result;
            HistoricalCeremonySeatingSnapshot seating = instance.accessionScene?.seating?.snapshot;
            HistoricalBanquetSnapshot banquet = instance.accessionScene?.banquet?.snapshot;
            HistoricalAchievementTier? prepTier = providerId == "zw_floor" ? prep?.FloorTier
                : providerId == "zw_cleanliness" ? prep?.CleanlinessTier
                : providerId == "zw_lighting" ? prep?.LightingTier : null;
            if (prepTier.HasValue && prep?.EvaluationAvailable == true)
            {
                item.FinalTierId = TierId(prepTier);
                AddPreparationMetrics(item, prep, providerId);
                return;
            }
            if (providerId == "zw_seating" && seating?.evaluationAvailable == true)
            {
                item.FinalTierId = TierId(seating.tier);
                AddSeatingMetrics(item, seating);
                return;
            }
            if (providerId == "zw_banquet" && banquet?.evaluationAvailable == true)
            {
                item.FinalTierId = TierId(banquet.tier);
                AddBanquetMetrics(item, banquet);
            }
        }

        private static void PopulateTierDefinitions(HistoricalAchievementDisplayData item, HistoricalEventInstance instance, string providerId)
        {
            if (item.Type != HistoricalAchievementPresentationType.Tiered) return;
            if (item != null)
            {
                HistoricalAchievementPresentationDef configuration = ConfigurationFor(instance);
                HistoricalAchievementPresentationEntryConfig entry = configuration?.achievements?.FirstOrDefault(candidate =>
                    candidate != null && candidate.achievementId == item.AchievementId);
                if (entry?.tiers != null && entry.tiers.Count > 0)
                {
                    item.Tiers.AddRange(entry.tiers.Where(tier => tier != null)
                        .OrderBy(tier => tier.displayOrder)
                        .Select(tier => new HistoricalAchievementTierDisplayData
                        {
                            TierId = tier.tierId,
                            DisplayName = tier.label.NullOrEmpty() ? tier.tierId : tier.label,
                            DisplayOrder = tier.displayOrder,
                            RequirementText = tier.requirement ?? string.Empty
                        }));
                    return;
                }
            }
            var requirements = new List<HistoricalAchievementTierDisplayData>();
            HistoricalCeremonyPreparationDef prep = HistoricalCeremonyPreparationService.ConfigurationFor(instance);
            HistoricalCeremonySeatingDef seating = HistoricalCeremonySeatingService.ConfigurationFor(instance);
            if (providerId == "zw_floor" && prep != null)
            {
                requirements.Add(Tier("Bronze", 0, "人工地板覆盖率达到 " + Percent(prep.floorBronzeThreshold)));
                requirements.Add(Tier("Silver", 1, "人工地板覆盖率达到 " + Percent(prep.floorSilverThreshold)));
                requirements.Add(Tier("Gold", 2, "人工地板覆盖率达到 " + Percent(prep.floorGoldThreshold)));
            }
            else if (providerId == "zw_cleanliness" && prep != null)
            {
                string blocker = prep.requireNoCorpses ? "，且没有暴露遗体" : string.Empty;
                requirements.Add(Tier("Bronze", 0, "洁净地格比例达到 " + Percent(prep.cleanBronzeThreshold) + blocker));
                requirements.Add(Tier("Silver", 1, "洁净地格比例达到 " + Percent(prep.cleanSilverThreshold) + blocker));
                requirements.Add(Tier("Gold", 2, "洁净地格比例达到 " + Percent(prep.cleanGoldThreshold)
                    + blocker + (prep.goldRequiresNoFilth ? "，且没有污物对象" : string.Empty)));
            }
            else if (providerId == "zw_lighting" && prep != null)
            {
                requirements.Add(Tier("Bronze", 0, "有效古代照明设施至少 " + prep.lightsBronzeCount + " 座"));
                requirements.Add(Tier("Silver", 1, "有效古代照明设施至少 " + prep.lightsSilverCount + " 座"));
                requirements.Add(Tier("Gold", 2, "有效古代照明设施至少 " + prep.lightsGoldCount + " 座"));
            }
            else if (providerId == "zw_seating" && seating != null)
            {
                requirements.Add(Tier("Bronze", 0, "实际就座比例至少 " + Percent(seating.bronzeThreshold)));
                requirements.Add(Tier("Silver", 1, "实际就座比例至少 " + Percent(seating.silverThreshold)));
                requirements.Add(Tier("Gold", 2, "实际就座比例至少 " + Percent(seating.goldThreshold)));
            }
            else if (providerId == "zw_banquet")
            {
                requirements.Add(Tier("Bronze", 0, "至少 " + Percent(HistoricalBanquetService.BronzeMealServiceRatio) + " 符合资格宾客实际享用有效宴席食物"));
                requirements.Add(Tier("Silver", 1, "全部符合资格宾客实际享用有效宴席食物（" + Percent(HistoricalBanquetService.SilverMealServiceRatio) + "）"));
                requirements.Add(Tier("Gold", 2, "全部符合资格宾客实际享用奢侈食物（" + Percent(HistoricalBanquetService.GoldLavishMealServiceRatio) + "）"));
            }
            item.Tiers.AddRange(requirements);
        }

        private static HistoricalAchievementTierDisplayData Tier(string id, int order, string requirement) =>
            new HistoricalAchievementTierDisplayData { TierId = id, DisplayName = TierName(id), DisplayOrder = order, RequirementText = requirement };

        private static string CurrentPreparationText(HistoricalCeremonyPreparationResult result, string providerId) => providerId switch
        {
            "zw_floor" => "人工地板覆盖率 " + result.ArtificialFloorCellCount + " / " + result.EligibleFloorCellCount + " 格（" + Percent(result.ArtificialFloorCoverage) + "）。",
            "zw_cleanliness" => "洁净地格比例 " + result.CleanCellCount + " / " + result.EvaluatedCellCount + " 格（" + Percent(result.CleanCellRatio)
                + "）；暴露遗体 " + result.CorpseCount + " 具。",
            _ => "当前有效古代照明设施 " + result.ActiveLightingBuildingCount + " 座。"
        };

        private static void AddPreparationMetrics(HistoricalAchievementDisplayData item, HistoricalCeremonyPreparationResult result, string providerId)
        {
            if (result == null) return;
            if (providerId == "zw_floor")
            {
                item.ResultMetrics.Add(Metric("人工地板", result.ArtificialFloorCellCount + " / " + result.EligibleFloorCellCount + " 格"));
                item.ResultMetrics.Add(Metric("覆盖率", Percent(result.ArtificialFloorCoverage)));
            }
            else if (providerId == "zw_cleanliness")
            {
                item.ResultMetrics.Add(Metric("洁净地格比例", result.CleanCellCount + " / " + result.EvaluatedCellCount + " 格（" + Percent(result.CleanCellRatio) + "）"));
                item.ResultMetrics.Add(Metric("存在污物地格", Math.Max(0, result.EvaluatedCellCount - result.CleanCellCount) + " 格"));
                item.ResultMetrics.Add(Metric("污物对象 / 血迹 / 暴露遗体", result.FilthThingCount + " / " + result.BloodFilthCount + " / " + result.CorpseCount));
            }
            else if (providerId == "zw_lighting")
            {
                item.ResultMetrics.Add(Metric("有效古代照明", result.ActiveLightingBuildingCount + " / " + result.TotalEligibleLightingBuildings + " 座"));
                item.ResultMetrics.Add(Metric("已识别但无效", result.InactiveLightingBuildingCount + " 座"));
            }
        }

        private static void AddSeatingMetrics(HistoricalAchievementDisplayData item, HistoricalCeremonySeatingSnapshot result)
        {
            if (result == null) return;
            item.ResultMetrics.Add(Metric("符合资格宾客", result.eligibleAudienceCount + " 人"));
            item.ResultMetrics.Add(Metric("有效座位", result.validSeatCount + " 个"));
            item.ResultMetrics.Add(Metric("实际就座", result.actualSeatedPawnCount + " / " + result.eligibleAudienceCount + " 人"));
            item.ResultMetrics.Add(Metric("实际就座比例", Percent(result.actualSeatingRatio)));
            item.ResultMetrics.Add(Metric("未成功就座", (result.unassignedAudienceCount + result.assignedButNotSeatedCount) + " 人"));
        }

        private static void AddBanquetMetrics(HistoricalAchievementDisplayData item, HistoricalBanquetSnapshot result)
        {
            if (result == null) return;
            item.ResultMetrics.Add(Metric("符合资格宾客", result.eligibleParticipantCount + " 人"));
            item.ResultMetrics.Add(Metric("实际享用宴席", result.servedParticipants + " 人"));
            item.ResultMetrics.Add(Metric("实际消耗精致食物", result.fineMealsConsumed + " 份"));
            item.ResultMetrics.Add(Metric("实际消耗奢侈食物", result.lavishMealsConsumed + " 份"));
            item.ResultMetrics.Add(Metric("宴席供应率", Percent(result.mealServiceRatio)));
            item.ResultMetrics.Add(Metric("奢侈食物供应率", Percent(result.lavishMealServiceRatio)));
        }

        private static string SavedResultText(HistoricalAchievementReportResult saved, HistoricalAchievementDisplayData item)
        {
            if (saved.state == HistoricalReportEvaluationState.NotEvaluated)
                return saved.unavailableReason.NullOrEmpty() ? "本次未进行评价。" : "本次未进行评价：" + saved.unavailableReason;
            if (saved.state == HistoricalReportEvaluationState.NotAchieved || saved.state == HistoricalReportEvaluationState.NotAwarded)
                return "正式评价已经结束，未获得该成就。";
            if (saved.state == HistoricalReportEvaluationState.AwaitingLaterCompletion)
                return "本项成就仍可通过后续行动完成。";
            if (saved.state == HistoricalReportEvaluationState.Awarded)
                return "正式评价结果：已获得。";
            return "正式评价结果：已获得" + TierName(item.FinalTierId) + "。";
        }

        private static HistoricalAchievementPresentationStatus SavedStatus(HistoricalAchievementReportResult saved,
            HistoricalAchievementPresentationType type)
        {
            if (saved.state == HistoricalReportEvaluationState.NotEvaluated)
                return (saved.unavailableReason ?? string.Empty).IndexOf("未保存", StringComparison.Ordinal) >= 0
                    ? HistoricalAchievementPresentationStatus.MissingRecord : HistoricalAchievementPresentationStatus.NotEvaluated;
            if (saved.state == HistoricalReportEvaluationState.AwaitingLaterCompletion)
                return HistoricalAchievementPresentationStatus.AwaitingLaterCompletion;
            if (saved.state == HistoricalReportEvaluationState.NotAchieved || saved.state == HistoricalReportEvaluationState.NotAwarded)
                return HistoricalAchievementPresentationStatus.NotAwarded;
            return HistoricalAchievementPresentationStatus.Awarded;
        }

        private static string SavedFailureText(HistoricalAchievementReportResult saved, HistoricalAchievementDisplayData item,
            HistoricalEventInstance instance)
        {
            if (saved.state != HistoricalReportEvaluationState.NotAchieved && saved.state != HistoricalReportEvaluationState.NotAwarded) return null;
            if (saved.metrics == null || saved.metrics.Count == 0) return "未获得该成就，暂无详细评价记录。";
            if (item.Type == HistoricalAchievementPresentationType.Binary || item.Type == HistoricalAchievementPresentationType.Composite)
                return saved.unavailableReason ?? "记录的目标条件未满足。";
            return FailureReason(instance, item, saved.metrics);
        }

        private static string SavedNextTierText(HistoricalAchievementReportResult saved, HistoricalAchievementDisplayData item,
            HistoricalEventInstance instance)
        {
            if (saved.state != HistoricalReportEvaluationState.Bronze && saved.state != HistoricalReportEvaluationState.Silver) return null;
            return FailureReason(instance, item, saved.metrics);
        }

        private static string FailureReason(HistoricalEventInstance instance, HistoricalAchievementDisplayData item,
            List<HistoricalReportMetric> metrics)
        {
            HistoricalCeremonyPreparationDef prep = HistoricalCeremonyPreparationService.ConfigurationFor(instance);
            HistoricalCeremonySeatingDef seating = HistoricalCeremonySeatingService.ConfigurationFor(instance);
            string floorPair = SavedMetric(metrics, "人工地板");
            string cleanPair = SavedMetric(metrics, "洁净地格");
            string lightPair = SavedMetric(metrics, "有效古代照明");
            string seatedPair = SavedMetric(metrics, "实际就座");
            if (item.AchievementId == "ZW_Accession_Floor" && prep != null)
            {
                if (!TryPair(floorPair, out float completed, out float total)) return "正式评价时的详细数值未保存。";
                float next = item.FinalTierId == "Bronze" ? prep.floorSilverThreshold
                    : item.FinalTierId == "Silver" ? prep.floorGoldThreshold : prep.floorBronzeThreshold;
                int missing = Math.Max(0, Mathf.CeilToInt(total * next) - Mathf.RoundToInt(completed));
                return "正式评价时人工地板覆盖率为 " + SavedMetric(metrics, "覆盖率") + "；距"
                    + (item.FinalTierId == "Bronze" ? "银" : item.FinalTierId == "Silver" ? "金" : "铜")
                    + "级目标还差 " + missing + " 格。";
            }
            if (item.AchievementId == "ZW_Accession_Cleanliness" && prep != null)
            {
                if (!TryPair(cleanPair, out float cleanCells, out float evaluatedCells)) return "未获得该成就，暂无详细评价记录。";
                string contamination = SavedMetric(metrics, "污物 / 血迹 / 暴露尸体");
                TryTriple(contamination, out _, out _, out float corpses);
                float filth = 0f;
                TryTriple(contamination, out filth, out _, out _);
                if (prep.requireNoCorpses && corpses > 0f)
                    return "正式评价时场地内仍有 " + Mathf.RoundToInt(corpses) + " 具暴露遗体。";
                if (prep.goldRequiresNoFilth && filth > 0f && item.FinalTierId == "Silver")
                    return "正式评价时仍有 " + Mathf.RoundToInt(filth) + " 个污物对象，未满足金级的无污物条件。";
                float next = item.FinalTierId == "Bronze" ? prep.cleanSilverThreshold
                    : item.FinalTierId == "Silver" ? prep.cleanGoldThreshold : prep.cleanBronzeThreshold;
                int missing = Math.Max(0, Mathf.CeilToInt(evaluatedCells * next) - Mathf.RoundToInt(cleanCells));
                return "正式评价时洁净地格比例为 " + Percent(evaluatedCells <= 0f ? 0f : cleanCells / evaluatedCells)
                    + "；还差 " + missing + " 格达到更高等级阈值。";
            }
            if (item.AchievementId == "ZW_Accession_Lighting" && prep != null)
            {
                if (!TryPair(lightPair, out float active, out _)) return "正式评价时的详细数值未保存。";
                int next = item.FinalTierId == "Bronze" ? prep.lightsSilverCount
                    : item.FinalTierId == "Silver" ? prep.lightsGoldCount : prep.lightsBronzeCount;
                return "正式评价时有 " + Mathf.RoundToInt(active) + " 座有效照明设施；距下一等级目标还差 "
                    + Math.Max(0, next - Mathf.RoundToInt(active)) + " 座。";
            }
            if (item.AchievementId == "ZW_Accession_Seating" && seating != null)
            {
                if (!TryPair(seatedPair, out float actual, out float eligible)) return "正式评价时的详细数值未保存。";
                float next = item.FinalTierId == "Bronze" ? seating.silverThreshold
                    : item.FinalTierId == "Silver" ? seating.goldThreshold : seating.bronzeThreshold;
                int needed = Mathf.Max(0, Mathf.CeilToInt(eligible * next) - Mathf.RoundToInt(actual));
                return "正式评价时 " + Mathf.RoundToInt(actual) + " / " + Mathf.RoundToInt(eligible)
                    + " 名宾客成功就座；距下一等级目标还差 " + needed + " 人。";
            }
            if (item.AchievementId == "ZW_Accession_Banquet")
            {
                if (!TryFloat(SavedMetric(metrics, "宴席参与者"), out float eligible)
                    || !TryFloat(SavedMetric(metrics, "实际享用宴席"), out float served)) return "正式评价时的详细数值未保存。";
                if (item.FinalTierId == "Silver")
                {
                    TryPair(SavedMetric(metrics, "实际消耗精致 / 奢侈食物"), out _, out float lavish);
                    return "正式评价时 " + Mathf.RoundToInt(lavish) + " / " + Mathf.RoundToInt(eligible)
                        + " 名宾客享用奢侈食物，未达到金级的全员奢侈宴席要求。";
                }
                int target = item.FinalTierId == "Bronze" ? Mathf.RoundToInt(eligible)
                    : Mathf.CeilToInt(eligible * HistoricalBanquetService.BronzeMealServiceRatio);
                return "正式评价时 " + Mathf.RoundToInt(served) + " / " + Mathf.RoundToInt(eligible)
                    + " 名宾客实际进食；距 " + (item.FinalTierId == "Bronze" ? "银级" : "铜级") + " 要求还差 "
                    + Math.Max(0, target - Mathf.RoundToInt(served)) + " 人。";
            }
            return "正式评价记录未保存具体未达成原因。";
        }

        private static string SavedMetric(List<HistoricalReportMetric> metrics, string label) =>
            metrics?.FirstOrDefault(metric => metric != null && metric.label == label)?.value;

        private static bool TryPair(string value, out float first, out float second)
        {
            first = second = 0f;
            if (value.NullOrEmpty()) return false;
            string[] parts = value.Split('/');
            return parts.Length >= 2 && TryFloat(parts[0], out first) && TryFloat(parts[1], out second);
        }

        private static bool TryTriple(string value, out float first, out float second, out float third)
        {
            first = second = third = 0f;
            if (value.NullOrEmpty()) return false;
            string[] parts = value.Split('/');
            return parts.Length >= 3 && TryFloat(parts[0], out first) && TryFloat(parts[1], out second) && TryFloat(parts[2], out third);
        }

        private static bool TryFloat(string value, out float result)
        {
            string number = new string((value ?? string.Empty).TrimStart().TakeWhile(character => char.IsDigit(character) || character == '.' || character == '-').ToArray());
            return float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
        }

        private static void PopulateCompositeRequirements(HistoricalEventInstance instance,
            HistoricalAchievementPresentationEntryConfig config, HistoricalAchievementReportResult saved,
            HistoricalAchievementDisplayData item)
        {
            Dictionary<string, HistoricalAchievementReportResult> reportResults = (instance.finalReport?.achievements
                    ?? new List<HistoricalAchievementReportResult>())
                .Where(result => result != null && !result.achievementId.NullOrEmpty())
                .GroupBy(result => result.achievementId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            foreach (HistoricalAchievementCompositeRequirementConfig condition in config.compositeRequirements ?? new List<HistoricalAchievementCompositeRequirementConfig>())
            {
                if (condition == null || condition.achievementId.NullOrEmpty()) continue;
                reportResults.TryGetValue(condition.achievementId, out HistoricalAchievementReportResult requirement);
                bool satisfied = requirement != null
                    && requirement.state != HistoricalReportEvaluationState.NotAchieved
                    && requirement.state != HistoricalReportEvaluationState.NotAwarded
                    && requirement.state != HistoricalReportEvaluationState.AwaitingLaterCompletion
                    && requirement.state != HistoricalReportEvaluationState.NotEvaluated;
                string value = requirement == null ? "暂无记录" : satisfied ? "已满足" : "未满足";
                if (requirement == null && instance.state != HistoricalEventState.Completed)
                {
                    HistoricalAchievementPresentationDef presentation = ConfigurationFor(instance);
                    HistoricalAchievementPresentationEntryConfig requiredEntry = presentation?.achievements?.FirstOrDefault(candidate =>
                        candidate != null && candidate.achievementId == condition.achievementId);
                    if (requiredEntry != null && !string.Equals(requiredEntry.type, "Composite", StringComparison.OrdinalIgnoreCase))
                    {
                        HistoricalAchievementDisplayData current = BuildEntry(instance,
                            (instance.eventId ?? "unknown") + "@" + instance.scheduledTick, requiredEntry, null);
                        value = current.EstimatedTierId != null && current.EstimatedTierId != "NotAchieved"
                            ? "当前预计 " + TierName(current.EstimatedTierId) + "，尚未正式获得"
                            : current.Status == HistoricalAchievementPresentationStatus.NotYetAvailable ? "等待评价" : "尚未获得";
                    }
                }
                else if (requirement == null && instance.state == HistoricalEventState.Completed)
                    value = "最终记录缺失";
                item.CompositeRequirements.Add(new HistoricalAchievementRequirementDisplayData
                {
                    Label = condition.label ?? requirement?.label ?? condition.achievementId,
                    Value = value,
                    IsSatisfied = satisfied
                });
            }
        }

        private static string SnapshotNextTierReason(HistoricalCeremonyPreparationResult result,
            HistoricalCeremonyPreparationDef definition, string providerId, bool locked)
        {
            if (result == null || definition == null) return null;
            string prefix = locked ? "正式评价时" : "当前";
            if (result.FloorTier == HistoricalAchievementTier.Gold && providerId == "zw_floor"
                || result.CleanlinessTier == HistoricalAchievementTier.Gold && providerId == "zw_cleanliness"
                || result.LightingTier == HistoricalAchievementTier.Gold && providerId == "zw_lighting") return null;
            if (providerId == "zw_floor")
            {
                float threshold = result.FloorTier == HistoricalAchievementTier.NotAchieved ? definition.floorBronzeThreshold
                    : result.FloorTier == HistoricalAchievementTier.Bronze ? definition.floorSilverThreshold
                    : result.FloorTier == HistoricalAchievementTier.Silver ? definition.floorGoldThreshold : 1f;
                int remaining = Math.Max(0, Mathf.CeilToInt(result.EligibleFloorCellCount * threshold) - result.ArtificialFloorCellCount);
                return remaining == 0 ? "已满足人工地板最高等级目标。" : prefix + "距离下一等级还差 " + remaining + " 格人工地板。";
            }
            if (providerId == "zw_cleanliness")
            {
                if (definition.requireNoCorpses && result.CorpseCount > 0) return prefix + "仍有 " + result.CorpseCount + " 具暴露遗体，清洁成就条件未满足。";
                if (definition.goldRequiresNoFilth && result.FilthThingCount > 0 && result.CleanlinessTier == HistoricalAchievementTier.Silver)
                    return prefix + "仍有 " + result.FilthThingCount + " 个污物对象，尚未满足金级无污物条件。";
                float threshold = result.CleanlinessTier == HistoricalAchievementTier.NotAchieved ? definition.cleanBronzeThreshold
                    : result.CleanlinessTier == HistoricalAchievementTier.Bronze ? definition.cleanSilverThreshold
                    : result.CleanlinessTier == HistoricalAchievementTier.Silver ? definition.cleanGoldThreshold : 1f;
                int remaining = Math.Max(0, Mathf.CeilToInt(result.EvaluatedCellCount * threshold) - result.CleanCellCount);
                return remaining == 0 ? "已满足洁净地格比例最高阈值。" : prefix + "距离下一等级还差 " + remaining + " 格洁净地格。";
            }
            int target = result.LightingTier == HistoricalAchievementTier.NotAchieved ? definition.lightsBronzeCount
                : result.LightingTier == HistoricalAchievementTier.Bronze ? definition.lightsSilverCount : definition.lightsGoldCount;
            int gap = Math.Max(0, target - result.ActiveLightingBuildingCount);
            return gap == 0 ? "已满足有效古代照明设施最高等级目标。" : prefix + "距离下一等级还差 " + gap + " 座有效照明设施。";
        }

        private static HistoricalAchievementPresentationType ParseType(string value) =>
            Enum.TryParse(value, true, out HistoricalAchievementPresentationType type) ? type : HistoricalAchievementPresentationType.Tiered;

        private static string EvaluationTime(string providerId) => providerId switch
        {
            "zw_floor" or "zw_cleanliness" or "zw_lighting" => "正式即位仪式开始时锁定场地评价。",
            "zw_seating" => "正式仪式期间锁定实际就座评价。",
            "zw_banquet" => "宴席结束时依据实际进食记录评价。",
            _ => "以关联评价系统记录的时间为准。"
        };

        private static string TierId(HistoricalAchievementTier? tier) => tier switch
        {
            HistoricalAchievementTier.Bronze => "Bronze", HistoricalAchievementTier.Silver => "Silver",
            HistoricalAchievementTier.Gold => "Gold", _ => null
        };
        private static string TierId(HistoricalBanquetAchievementTier tier) => tier switch
        {
            HistoricalBanquetAchievementTier.Bronze => "Bronze", HistoricalBanquetAchievementTier.Silver => "Silver",
            HistoricalBanquetAchievementTier.Gold => "Gold", _ => null
        };
        private static string TierId(HistoricalReportEvaluationState state) => state switch
        {
            HistoricalReportEvaluationState.Bronze => "Bronze", HistoricalReportEvaluationState.Silver => "Silver",
            HistoricalReportEvaluationState.Gold => "Gold", _ => null
        };
        private static string TierName(string id) => id == "Bronze" ? "铜级" : id == "Silver" ? "银级" : id == "Gold" ? "金级" : "未获得";
        private static string Percent(float value) => (value * 100f).ToString("0.#") + "%";
        private static HistoricalReportMetric Metric(string label, string value) => new HistoricalReportMetric { label = label, value = value };
    }

    public static class HistoricalAchievementSummaryRenderer
    {
        private static readonly HashSet<string> CollapsedAchievements = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> CollapsedSummaries = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> ExpandedAchievements = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> ExpandedSummaries = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> CompactTablesExpanded = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Texture2D> AchievementIcons = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        public static float GetContentHeight(float width, HistoricalEventInstance instance)
        {
            HistoricalAchievementPresentationDef config = HistoricalAchievementDisplayProvider.ConfigurationFor(instance);
            HistoricalAchievementSummaryDisplayData data = HistoricalAchievementDisplayProvider.Build(instance);
            if (config == null || data?.Achievements.Count == 0) return 0f;
            string key = data.EventInstanceId;
            float height = 30f;
            if (!IsExpanded(key, config.summaryDefaultExpanded, ExpandedSummaries, CollapsedSummaries)) return height + 2f;
            string notice = "历史成就记录你对本次历史事件的参与和贡献。完成成就不会改变历史结果，也不会由详情页发放或升级。";
            height += Mathf.Max(28f, Text.CalcHeight(notice, width)) + 4f;
            if (data.IsFinal && config.showSummaryCounts) height += 28f;
            foreach (HistoricalAchievementDisplayData item in data.Achievements)
            {
                height += 30f;
                string achievementKey = data.EventInstanceId + "/" + item.AchievementId;
                if (!IsExpanded(achievementKey, config.achievementDefaultExpanded, ExpandedAchievements, CollapsedAchievements)) continue;
                if (!item.ShortDescription.NullOrEmpty()) height += MeasureText(width, item.ShortDescription, 8f);
                if (!item.HistoricalSignificance.NullOrEmpty()) height += MeasureText(width, item.HistoricalSignificance, 8f);
                if (item.Type == HistoricalAchievementPresentationType.Tiered)
                {
                    height += MeasureText(width, "获得条件", 8f);
                    foreach (HistoricalAchievementTierDisplayData tier in item.Tiers)
                        height += MeasureText(width, tier.DisplayName + "：" + tier.RequirementText, 20f);
                }
                else if (item.Type == HistoricalAchievementPresentationType.Binary)
                    height += MeasureText(width, "获得条件：" + (item.ConditionText.NullOrEmpty() ? "完成关联评价器记录的目标。" : item.ConditionText), 8f);
                else
                {
                    height += MeasureText(width, "综合条件", 8f);
                    if (item.CompositeRequirements.Count > 0 && item.CompositeRequiredCount > 0)
                        height += MeasureText(width, "至少满足 " + item.CompositeRequiredCount + " 项。", 8f);
                    foreach (HistoricalAchievementRequirementDisplayData condition in item.CompositeRequirements)
                        height += MeasureText(width, (condition.IsSatisfied ? "已满足 · " : "未满足 · ") + condition.Label + "：" + condition.Value, 20f);
                }
                height += MeasureText(width, item.CurrentText ?? StatusText(item), 8f);
                if (item.EstimatedTierId != null)
                    height += MeasureText(width, "当前预计" + (item.EstimatedTierId == "NotAchieved" ? "尚未达到铜级" : "达到" + TierName(item.EstimatedTierId)) + "要求。该等级仍可能变化，尚未获得。", 8f);
                if (item.FinalTierId != null) height += MeasureText(width, "正式评价等级：" + TierName(item.FinalTierId) + "。", 8f);
                if (!item.EvaluationResultText.NullOrEmpty()) height += MeasureText(width, item.EvaluationResultText, 8f);
                foreach (HistoricalReportMetric metric in item.ResultMetrics)
                    height += MeasureText(width, metric.label + "：" + metric.value, 20f);
                if (!item.UnmetConditionText.NullOrEmpty()) height += MeasureText(width, "未满足原因：" + item.UnmetConditionText, 8f);
                if (!item.NextTierReasonText.NullOrEmpty() && (item.FinalTierId != null || item.EstimatedTierId != null))
                    height += MeasureText(width, "未达到更高等级：" + item.NextTierReasonText, 8f);
                if (!item.EvaluationTimeText.NullOrEmpty()) height += MeasureText(width, "评价时间：" + item.EvaluationTimeText, 8f);
                if (item.EvaluatedTick >= 0) height += MeasureText(width, "正式评价时间：" + HistoricalCalendar.FormatDateTime(item.EvaluatedTick), 8f);
                if (item.Type == HistoricalAchievementPresentationType.Tiered && !item.IsAwarded && item.RelatedPreparationGroupId != null)
                    height += 29f;
                height += 3f;
            }
            if (config.showCompactTierTable && data.Achievements.Any(item => item.Type == HistoricalAchievementPresentationType.Tiered))
            {
                height += 30f;
                if (CompactTablesExpanded.Contains(key))
                {
                    List<HistoricalAchievementDisplayData> tiered = data.Achievements.Where(item => item.Type == HistoricalAchievementPresentationType.Tiered).ToList();
                    string header = "成就　　" + string.Join("　", tiered.SelectMany(item => item.Tiers.OrderBy(tier => tier.DisplayOrder).Select(tier => tier.DisplayName)).Distinct());
                    height += MeasureText(width, header, 8f);
                    foreach (HistoricalAchievementDisplayData item in tiered)
                        height += MeasureText(width, item.Title + "　" + string.Join("　", item.Tiers.OrderBy(tier => tier.DisplayOrder).Select(tier => tier.RequirementText)), 8f);
                    if (!config.compactTableFootnote.NullOrEmpty()) height += MeasureText(width, config.compactTableFootnote, 8f);
                }
            }
            return height + 4f;
        }

        public static float Draw(float width, float y, HistoricalEventInstance instance)
        {
            HistoricalAchievementPresentationDef config = HistoricalAchievementDisplayProvider.ConfigurationFor(instance);
            HistoricalAchievementSummaryDisplayData data = HistoricalAchievementDisplayProvider.Build(instance);
            if (config == null || data?.Achievements.Count == 0) return y;
            string key = data.EventInstanceId;
            bool expanded = IsExpanded(key, config.summaryDefaultExpanded, ExpandedSummaries, CollapsedSummaries);
            string awarded = data.IsFinal ? " · 已获得 " + data.AwardedCount + " / " + data.Achievements.Count : " · 共 " + data.Achievements.Count + " 项可选成就";
            if (Widgets.ButtonText(new Rect(0f, y, width, 28f), (expanded ? "▼ " : "▶ ") + "历史成就" + awarded))
            {
                SetExpanded(key, expanded, ExpandedSummaries, CollapsedSummaries);
                expanded = !expanded;
            }
            y += 30f;
            if (!expanded) return y + 2f;

            string notice = "历史成就记录你对本次历史事件的参与和贡献。完成成就不会改变历史结果，也不会由详情页发放或升级。";
            float noticeHeight = Mathf.Max(28f, Text.CalcHeight(notice, width));
            Widgets.Label(new Rect(0f, y, width, noticeHeight), notice); y += noticeHeight + 4f;
            if (data.IsFinal && config.showSummaryCounts)
            {
                string totals = "已获得 " + data.AwardedCount + " / " + data.Achievements.Count + " 项";
                if (data.TieredCount > 0) totals += "；分级成就 金 " + data.GoldCount + " · 银 " + data.SilverCount + " · 铜 " + data.BronzeCount;
                if (data.NotAwardedCount > 0) totals += "；未获得 " + data.NotAwardedCount + " 项";
                if (data.NotEvaluatedCount > 0) totals += "；未进行评价 " + data.NotEvaluatedCount + " 项";
                if (data.MissingRecordCount > 0) totals += "；记录不完整 " + data.MissingRecordCount + " 项";
                Widgets.Label(new Rect(0f, y, width, 26f), totals); y += 28f;
            }
            foreach (HistoricalAchievementDisplayData item in data.Achievements)
                y = DrawItem(width, y, item, instance, config.achievementDefaultExpanded);
            if (config.showCompactTierTable && data.Achievements.Any(item => item.Type == HistoricalAchievementPresentationType.Tiered))
                y = DrawCompactTable(width, y, data, config.compactTableFootnote);
            return y + 4f;
        }

        private static float DrawItem(float width, float y, HistoricalAchievementDisplayData item, HistoricalEventInstance instance,
            bool defaultExpanded)
        {
            string key = item.HistoricalEventInstanceId + "/" + item.AchievementId;
            bool expanded = IsExpanded(key, defaultExpanded, ExpandedAchievements, CollapsedAchievements);
            Texture2D icon = GetIcon(item.IconPath);
            Color old = GUI.color;
            GUI.color = StatusColor(item);
            if (icon != null) Widgets.DrawTextureFitted(new Rect(4f, y + 2f, 22f, 22f), icon, 1f);
            else Widgets.Label(new Rect(4f, y, 22f, 28f), "✦");
            string summary = "     " + item.Title + "　" + StatusText(item);
            if (Widgets.ButtonText(new Rect(0f, y, width, 28f), (expanded ? "▼ " : "▶ ") + summary))
            {
                SetExpanded(key, expanded, ExpandedAchievements, CollapsedAchievements);
                expanded = !expanded;
            }
            GUI.color = old;
            y += 30f;
            if (!expanded) return y;
            if (!item.ShortDescription.NullOrEmpty()) y = DrawText(width, y, item.ShortDescription, 8f);
            if (!item.HistoricalSignificance.NullOrEmpty()) y = DrawText(width, y, item.HistoricalSignificance, 8f);
            if (item.Type == HistoricalAchievementPresentationType.Tiered)
            {
                y = DrawText(width, y, "获得条件", 8f);
                foreach (HistoricalAchievementTierDisplayData tier in item.Tiers.OrderBy(value => value.DisplayOrder))
                    y = DrawText(width, y, tier.DisplayName + "：" + tier.RequirementText, 20f);
            }
            else if (item.Type == HistoricalAchievementPresentationType.Binary)
                y = DrawText(width, y, "获得条件：" + (item.ConditionText.NullOrEmpty() ? "完成关联评价器记录的目标。" : item.ConditionText), 8f);
            else
            {
                y = DrawText(width, y, "综合条件", 8f);
                if (item.CompositeRequirements.Count > 0 && item.CompositeRequiredCount > 0)
                    y = DrawText(width, y, "至少满足 " + item.CompositeRequiredCount + " 项。", 8f);
                foreach (HistoricalAchievementRequirementDisplayData condition in item.CompositeRequirements)
                    y = DrawText(width, y, (condition.IsSatisfied ? "已满足 · " : "未满足 · ") + condition.Label + "：" + condition.Value, 20f);
            }
            y = DrawText(width, y, item.CurrentText ?? StatusText(item), 8f);
            if (item.EstimatedTierId != null)
                y = DrawText(width, y, "当前预计" + (item.EstimatedTierId == "NotAchieved" ? "尚未达到铜级" : "达到" + TierName(item.EstimatedTierId)) + "要求。该等级仍可能变化，尚未获得。", 8f);
            if (item.FinalTierId != null)
                y = DrawText(width, y, "正式评价等级：" + TierName(item.FinalTierId) + "。", 8f);
            if (!item.EvaluationResultText.NullOrEmpty()) y = DrawText(width, y, item.EvaluationResultText, 8f);
            if (item.ResultMetrics.Count > 0)
            {
                foreach (HistoricalReportMetric metric in item.ResultMetrics)
                    y = DrawText(width, y, metric.label + "：" + metric.value, 20f);
            }
            if (!item.UnmetConditionText.NullOrEmpty()) y = DrawText(width, y, "未满足原因：" + item.UnmetConditionText, 8f);
            if (!item.NextTierReasonText.NullOrEmpty() && (item.FinalTierId != null || item.EstimatedTierId != null))
                y = DrawText(width, y, "未达到更高等级：" + item.NextTierReasonText, 8f);
            if (!item.EvaluationTimeText.NullOrEmpty()) y = DrawText(width, y, "评价时间：" + item.EvaluationTimeText, 8f);
            if (item.EvaluatedTick >= 0) y = DrawText(width, y, "正式评价时间：" + HistoricalCalendar.FormatDateTime(item.EvaluatedTick), 8f);
            bool showPreparationLink = item.Type == HistoricalAchievementPresentationType.Tiered
                && !item.IsAwarded && item.RelatedPreparationGroupId != null;
            if (showPreparationLink)
            {
                if (Widgets.ButtonText(new Rect(8f, y, width - 8f, 27f), "查看相关现场筹备"))
                    HistoricalOnSitePreparationRenderer.ExpandGroup(instance, item.RelatedPreparationGroupId);
                y += 29f;
            }
            return y + 3f;
        }

        private static Texture2D GetIcon(string path)
        {
            if (path.NullOrEmpty()) return null;
            if (AchievementIcons.TryGetValue(path, out Texture2D cached)) return cached;
            Texture2D icon = ContentFinder<Texture2D>.Get(path, false);
            AchievementIcons[path] = icon;
            return icon;
        }

        private static bool IsExpanded(string key, bool defaultExpanded, HashSet<string> expanded, HashSet<string> collapsed) =>
            expanded.Contains(key) || !collapsed.Contains(key) && defaultExpanded;

        private static void SetExpanded(string key, bool currentlyExpanded, HashSet<string> expanded, HashSet<string> collapsed)
        {
            if (currentlyExpanded)
            {
                expanded.Remove(key);
                collapsed.Add(key);
            }
            else
            {
                collapsed.Remove(key);
                expanded.Add(key);
            }
        }

        private static float DrawCompactTable(float width, float y, HistoricalAchievementSummaryDisplayData data, string footnote)
        {
            string key = data.EventInstanceId;
            bool expanded = CompactTablesExpanded.Contains(key);
            if (Widgets.ButtonText(new Rect(0f, y, width, 28f), (expanded ? "收起" : "查看") + "全部等级要求"))
            {
                if (expanded) CompactTablesExpanded.Remove(key); else CompactTablesExpanded.Add(key);
                expanded = !expanded;
            }
            y += 30f;
            if (!expanded) return y;
            List<HistoricalAchievementDisplayData> tiered = data.Achievements.Where(item => item.Type == HistoricalAchievementPresentationType.Tiered).ToList();
            string header = "成就　　" + string.Join("　", tiered.SelectMany(item => item.Tiers.OrderBy(tier => tier.DisplayOrder)
                .Select(tier => tier.DisplayName)).Distinct());
            y = DrawText(width, y, header, 8f);
            foreach (HistoricalAchievementDisplayData item in tiered)
            {
                string row = item.Title + "　" + string.Join("　", item.Tiers.OrderBy(tier => tier.DisplayOrder).Select(tier => tier.RequirementText));
                y = DrawText(width, y, row, 8f);
            }
            if (!footnote.NullOrEmpty()) y = DrawText(width, y, footnote, 8f);
            return y;
        }

        private static float DrawText(float width, float y, string text, float indent)
        {
            if (text.NullOrEmpty()) return y;
            float height = MeasureText(width, text, indent) - 3f;
            Widgets.Label(new Rect(indent, y, width - indent, height), text);
            return y + height + 3f;
        }

        private static float MeasureText(float width, string text, float indent) =>
            text.NullOrEmpty() ? 0f : Mathf.Max(22f, Text.CalcHeight(text, width - indent)) + 3f;

        private static Color StatusColor(HistoricalAchievementDisplayData item)
        {
            if (item.FinalTierId == "Gold" || item.EstimatedTierId == "Gold") return new Color(0.94f, 0.78f, 0.38f);
            if (item.FinalTierId == "Silver" || item.EstimatedTierId == "Silver") return new Color(0.78f, 0.82f, 0.87f);
            if (item.FinalTierId == "Bronze" || item.EstimatedTierId == "Bronze") return new Color(0.78f, 0.56f, 0.37f);
            if (item.Status == HistoricalAchievementPresentationStatus.NotAwarded) return new Color(0.75f, 0.75f, 0.75f);
            return Color.white;
        }

        private static string TierName(string id) => id == "Bronze" ? "铜级" : id == "Silver" ? "银级" : id == "Gold" ? "金级" : "未获得";

        private static string StatusText(HistoricalAchievementDisplayData item) => item.Status switch
        {
            HistoricalAchievementPresentationStatus.Preparing => item.EstimatedTierId == "NotAchieved" ? "尚未达到铜级" : "当前预计" + TierName(item.EstimatedTierId) + "要求",
            HistoricalAchievementPresentationStatus.AwaitingActivity => "等待实际活动评价",
            HistoricalAchievementPresentationStatus.Evaluating => "正在评价",
            HistoricalAchievementPresentationStatus.EvaluationLocked => item.EstimatedTierId == null ? "评价已锁定，等待结算"
                : "评价已锁定 · " + (item.EstimatedTierId == "NotAchieved" ? "尚未达到铜级" : TierName(item.EstimatedTierId)),
            HistoricalAchievementPresentationStatus.Awarded => item.Type == HistoricalAchievementPresentationType.Tiered ? "已获得" + TierName(item.FinalTierId) : "已获得",
            HistoricalAchievementPresentationStatus.NotAwarded => "未获得",
            HistoricalAchievementPresentationStatus.NotEvaluated => "本次未进行评价",
            HistoricalAchievementPresentationStatus.MissingRecord => item.FinalTierId == null ? "暂无完整评价记录" : "快照记录" + TierName(item.FinalTierId),
            HistoricalAchievementPresentationStatus.AwaitingLaterCompletion => "仍可通过后续行动获得",
            _ => "现场数据尚不可用"
        };
    }

    internal sealed class AchievementSummarySectionRenderer : IHistoricalDetailSectionRenderer
    {
        public string SectionType => "AchievementSummary";
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalAchievementDisplayProvider.ConfigurationFor(context?.HistoricalEventInstance) != null;
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalAchievementSummaryRenderer.GetContentHeight(width, context?.HistoricalEventInstance);
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalAchievementSummaryRenderer.Draw(rect.width, rect.y, context?.HistoricalEventInstance);
    }
}
