using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalDetailLifecyclePhase
    {
        Upcoming, Preparation, Imminent, InProgress, PostEventActivities, AwaitingReport, Completed, Unknown
    }

    public enum HistoricalDetailParticipationState { NotApplicable, NotArrived, Travelling, OnSite, PreviouslyVisited, Unknown }
    public enum HistoricalDetailFollowUpState { None, Available, Completed, ClosedIncomplete, Unknown }

    public sealed class HistoricalDetailLifecycleSnapshot
    {
        public HistoricalDetailLifecyclePhase Phase;
        public HistoricalDetailParticipationState Participation;
        public HistoricalDetailFollowUpState FollowUp;
        public long RemainingGameTicks;
        public int ScenePhase = -1;
        public string ScenePhaseText;
        public string Summary;
        public string Readiness;
        public bool ReadinessAvailable;
        public bool HasFinalizedPreparation;
        public bool HasFinalizedBanquet;
        public bool HasReport;
        public string Signature => Phase + "|" + Participation + "|" + FollowUp;
    }

    public static class HistoricalDetailLifecycleResolver
    {
        public static HistoricalDetailLifecycleSnapshot Resolve(HistoricalDetailContext context)
        {
            HistoricalEventInstance instance = context?.HistoricalEventInstance;
            HistoricalEventDef def = context?.HistoricalEventDef;
            var result = new HistoricalDetailLifecycleSnapshot
            {
                Phase = HistoricalDetailLifecyclePhase.Unknown,
                Participation = HistoricalDetailParticipationState.Unknown,
                FollowUp = HistoricalDetailFollowUpState.Unknown
            };
            if (instance == null || def == null) return result;

            result.HasReport = instance.finalReport != null;
            result.HasFinalizedPreparation = instance.preparationAchievements?.finalizedTick >= 0;
            result.HasFinalizedBanquet = instance.accessionScene?.banquet?.snapshot != null;
            result.FollowUp = ResolveFollowUp(instance);
            result.Participation = ResolveParticipation(context);
            long now = Find.TickManager?.TicksAbs ?? context.CurrentGameTick;
            result.RemainingGameTicks = instance.state == HistoricalEventState.Scheduled
                ? Math.Max(0L, instance.scheduledTick - now) : 0L;

            if (instance.state == HistoricalEventState.Completed)
                result.Phase = HistoricalDetailLifecyclePhase.Completed;
            else if (instance.state == HistoricalEventState.Resolving && instance.historicalGoalAchieved && !result.HasReport)
                result.Phase = HistoricalDetailLifecyclePhase.AwaitingReport;
            else if (instance.state == HistoricalEventState.Active || instance.state == HistoricalEventState.Resolving)
            {
                if (IsPostEventActivity(instance)) result.Phase = HistoricalDetailLifecyclePhase.PostEventActivities;
                else result.Phase = HistoricalDetailLifecyclePhase.InProgress;
                ResolveScenePhase(instance, result);
            }
            else if (instance.state == HistoricalEventState.Scheduled)
            {
                long imminentThreshold = def.detailImminentThresholdTicks > 0
                    ? def.detailImminentThresholdTicks : 3L * HistoricalCalendar.TicksPerHour;
                if (result.RemainingGameTicks <= imminentThreshold)
                    result.Phase = HistoricalDetailLifecyclePhase.Imminent;
                else if (HasPreparationActivity(instance, context))
                    result.Phase = HistoricalDetailLifecyclePhase.Preparation;
                else result.Phase = HistoricalDetailLifecyclePhase.Upcoming;
            }

            result.Readiness = ResolveReadiness(context, result, out bool readinessAvailable);
            result.ReadinessAvailable = readinessAvailable;
            result.Summary = ResolveSummary(context, result);
            if (result.HasFinalizedPreparation) result.Summary += " 现场筹备评价已锁定。";
            if (result.HasFinalizedBanquet) result.Summary += " 宴席评价已记录。";
            return result;
        }

        private static HistoricalDetailParticipationState ResolveParticipation(HistoricalDetailContext context)
        {
            if (context.IsNarrativeOnly) return HistoricalDetailParticipationState.NotApplicable;
            HistoricalEventInstance instance = context.HistoricalEventInstance;
            if (context.CurrentMap != null && !context.CurrentMap.Disposed && context.CurrentMap.Tile.Valid
                && (int)context.CurrentMap.Tile == instance.targetTileId)
            {
                bool hasLivingColonist = HistoricalEventManager.Current?.HasLivingPlayerColonistOnTile(instance.targetTileId) == true;
                return hasLivingColonist ? HistoricalDetailParticipationState.OnSite : HistoricalDetailParticipationState.NotArrived;
            }

            bool hasMovingPlayerCaravan = false;
            foreach (Caravan caravan in Find.WorldObjects?.Caravans ?? Enumerable.Empty<Caravan>())
            {
                if (caravan?.Faction != Faction.OfPlayer || caravan.pather == null || !caravan.pather.Moving
                    || caravan.PawnsListForReading?.Any(IsLiving) != true) continue;
                hasMovingPlayerCaravan = true;
                if (caravan.pather.Destination.Valid && (int)caravan.pather.Destination == instance.targetTileId)
                    return HistoricalDetailParticipationState.Travelling;
            }
            if (instance.firstHandRecordUnlocked || instance.historicalWitnesses?.Any(pawn => pawn != null) == true)
                return HistoricalDetailParticipationState.PreviouslyVisited;
            if (hasMovingPlayerCaravan) return HistoricalDetailParticipationState.Unknown;
            return HistoricalDetailParticipationState.NotArrived;
        }

        private static bool IsLiving(Pawn pawn) => pawn != null && !pawn.Dead && pawn.Faction == Faction.OfPlayer;

        private static HistoricalDetailFollowUpState ResolveFollowUp(HistoricalEventInstance instance)
        {
            List<HistoricalSubQuestDisplayData> tasks;
            try { tasks = HistoricalSubQuestDisplayDataProvider.ForEvent(instance).Where(item => item != null).ToList(); }
            catch { return HistoricalDetailFollowUpState.Unknown; }
            if (tasks.Count == 0) return HistoricalDetailFollowUpState.None;
            if (tasks.All(item => item.completed)) return HistoricalDetailFollowUpState.Completed;
            bool hasOpenTask = tasks.Any(item => !item.completed && !item.closed && item.progressAvailable);
            if (hasOpenTask) return HistoricalDetailFollowUpState.Available;
            if (tasks.All(item => item.completed || item.closed)) return HistoricalDetailFollowUpState.ClosedIncomplete;
            return HistoricalDetailFollowUpState.None;
        }

        private static bool HasPreparationActivity(HistoricalEventInstance instance, HistoricalDetailContext context)
        {
            if (context.HasHistoricalMap || context.ParticipationIsOnSite()) return true;
            if (!context.IsNarrativeOnly && (HistoricalCeremonyPreparationService.ConfigurationFor(instance) != null
                || !(context.HistoricalEventDef?.milestoneSceneDefName).NullOrEmpty())) return true;
            if (instance.preparationAchievements?.finalizedTick >= 0) return true;
            if (instance.accessionScene?.started == true || instance.combatantsGenerated) return true;
            try
            {
                return HistoricalSubQuestDisplayDataProvider.ForEvent(instance)
                    .Any(item => item != null && item.progressAvailable && !item.completed && !item.closed);
            }
            catch { return false; }
        }

        private static bool IsPostEventActivity(HistoricalEventInstance instance)
        {
            HistoricalAccessionSceneRuntime scene = instance.accessionScene;
            if (scene?.started == true && (scene.phase == 6 || scene.phase == 5) && !scene.resultApplied) return true;
            if (scene?.banquet?.active == true && !scene.banquet.finished) return true;
            if (instance.historicalGoalAchieved && !instance.IsTerminal) return true;
            return false;
        }

        private static void ResolveScenePhase(HistoricalEventInstance instance, HistoricalDetailLifecycleSnapshot result)
        {
            HistoricalAccessionSceneRuntime scene = instance.accessionScene;
            if (scene?.started != true) return;
            result.ScenePhase = scene.phase;
            result.ScenePhaseText = HistoricalEventTimelineService.PhaseTitle(scene.phase);
        }

        private static string ResolveReadiness(HistoricalDetailContext context, HistoricalDetailLifecycleSnapshot snapshot,
            out bool available)
        {
            available = false;
            if (context.IsNarrativeOnly) return "本事件采用叙事方式记录，不要求玩家在场。";
            if (snapshot.Participation == HistoricalDetailParticipationState.OnSite)
            {
                Map map = context.CurrentMap;
                HistoricalAccessionSceneDef scene = DefDatabase<HistoricalAccessionSceneDef>.AllDefsListForReading
                    .FirstOrDefault(item => item?.eventId == context.HistoricalEventDefId);
                if (scene != null)
                {
                    HistoricalAccessionSceneController.GetWitnessReadiness(map, scene, out int eligible, out bool markersAvailable);
                    available = markersAvailable;
                    return markersAvailable
                        ? eligible > 0 ? "当前有 " + eligible + " 名殖民者位于仪式见证区域或中心位置附近。正式见证仍以事件开始时的实际判定为准。"
                            : "当前没有殖民者位于仪式见证区域或中心位置附近。正式见证仍以事件开始时的实际判定为准。"
                        : "当前地图尚未提供可读取的见证区域数据。正式见证仍以事件开始时的实际判定为准。";
                }
                available = true;
                bool qualifies = HistoricalEventManager.Current?.HasLivingPlayerColonistOnTile(context.HistoricalEventInstance.targetTileId) == true;
                return qualifies ? "当前目标 Tile 上有符合事件规则的玩家殖民者，包含已降落载具及容器内人员。正式见证仍以事件开始时的实际判定为准。"
                    : "当前目标地图上没有符合事件规则的玩家殖民者。正式见证仍以事件开始时的实际判定为准。";
            }
            if (snapshot.Participation == HistoricalDetailParticipationState.Travelling)
                return "玩家远行队正在前往事件地点，抵达后仍需满足事件实际见证条件。";
            if (snapshot.Participation == HistoricalDetailParticipationState.PreviouslyVisited)
                return "已有可靠的历史见证记录，但当前殖民者不在现场。";
            if (snapshot.Participation == HistoricalDetailParticipationState.NotArrived)
                return "当前没有符合条件的殖民者在事件地点；你仍可提前查看准备事项。";
            return "当前参与状态无法可靠确认。请以事件开始时的正式见证判定为准。";
        }

        private static string ResolveSummary(HistoricalDetailContext context, HistoricalDetailLifecycleSnapshot snapshot)
        {
            if (context.IsNarrativeOnly)
                return context.IsEventCompleted ? "本次历史叙事已记录完成。" : "本事件按历史时间自动记录，无需现场见证或筹备。";
            switch (snapshot.Phase)
            {
                case HistoricalDetailLifecyclePhase.Upcoming:
                    return "可以先查看历史背景与参与准备。";
                case HistoricalDetailLifecyclePhase.Preparation:
                    return snapshot.Participation == HistoricalDetailParticipationState.OnSite
                        ? "殖民者目前在历史现场，可查看已有筹备进度。" : "可查看出发准备；地图存在并不代表殖民者当前在场。";
                case HistoricalDetailLifecyclePhase.Imminent:
                    return snapshot.Participation == HistoricalDetailParticipationState.OnSite
                        ? "请确认殖民者已抵达见证位置，并完成最后的现场准备。"
                        : "事件即将开始，请确认殖民者能及时抵达见证位置。";
                case HistoricalDetailLifecyclePhase.InProgress:
                    return !snapshot.ScenePhaseText.NullOrEmpty() ? "当前剧情阶段为“" + snapshot.ScenePhaseText + "”，可查看剧情记录与见证状态。" : "历史现场演绎正在进行，可查看当前剧情记录与见证状态。";
                case HistoricalDetailLifecyclePhase.PostEventActivities:
                    return !snapshot.ScenePhaseText.NullOrEmpty() ? "主要仪式已经完成，当前后续活动为“" + snapshot.ScenePhaseText + "”。" : "主要历史结果已经发生，相关现场活动仍在进行。";
                case HistoricalDetailLifecyclePhase.AwaitingReport:
                    return "历史目标已经达成，可查看已保存的现场记录。";
                case HistoricalDetailLifecyclePhase.Completed:
                    return snapshot.FollowUp == HistoricalDetailFollowUpState.Available
                        ? "历史事件已经结束，仍有可继续完成的后续事项。" : "历史事件已经结束。历史报告和记录保留在下方。";
                default: return "事件详情可用，部分实时状态暂时无法确认。";
            }
        }

    }

    internal static class HistoricalDetailContextLifecycleExtensions
    {
        public static bool ParticipationIsOnSite(this HistoricalDetailContext context) =>
            context?.CurrentMap != null && context.CurrentMap.Tile.Valid
            && (int)context.CurrentMap.Tile == context.HistoricalEventInstance?.targetTileId;
    }

    public static class HistoricalDetailLayoutPolicy
    {
        public static bool IsVisible(HistoricalDetailSectionConfig config, HistoricalDetailContext context)
        {
            string role = Role(config);
            HistoricalDetailLifecycleSnapshot state = context.Lifecycle;
            if (state == null) return true;
            if (context.IsNarrativeOnly && (role == "TravelPreparation" || role == "SitePreparation" || role == "LiveProgress" || role == "WitnessReadiness")) return false;
            if (role == "CurrentScene")
                return state.Phase == HistoricalDetailLifecyclePhase.InProgress
                    || state.Phase == HistoricalDetailLifecyclePhase.PostEventActivities
                    || state.Phase == HistoricalDetailLifecyclePhase.Completed;
            if (role == "HistoricalReport") return context.HasEventOccurred;
            if (role == "DialogueLog") return context.HistoricalEventInstance?.dialogueState?.records?.Count > 0
                || context.HistoricalEventInstance?.finalReport?.dialogueRecords?.Count > 0;
            return true;
        }

        public static bool RecommendedExpanded(HistoricalDetailSectionConfig config, HistoricalDetailContext context)
        {
            if (config == null || context?.Lifecycle == null) return config?.defaultExpanded == true;
            HistoricalDetailLifecycleSnapshot state = context.Lifecycle;
            string role = Role(config);
            if (config.expandWhenFollowUpAvailable && state.FollowUp == HistoricalDetailFollowUpState.Available) return true;
            switch (role)
            {
                case "Overview": case "CurrentPhase": return true;
                case "Background": case "HistoricalNotes": return state.Phase == HistoricalDetailLifecyclePhase.Upcoming;
                case "ParticipationGuide": return state.Phase == HistoricalDetailLifecyclePhase.Upcoming
                    || state.Phase == HistoricalDetailLifecyclePhase.Imminent;
                case "TravelPreparation": return state.Phase == HistoricalDetailLifecyclePhase.Upcoming;
                case "SubQuestSummary": case "FollowUpTasks":
                    return state.FollowUp == HistoricalDetailFollowUpState.Available
                        || state.Phase == HistoricalDetailLifecyclePhase.Preparation && state.Participation == HistoricalDetailParticipationState.OnSite;
                case "SitePreparation": case "LiveProgress":
                    return state.Phase == HistoricalDetailLifecyclePhase.Preparation && state.Participation == HistoricalDetailParticipationState.OnSite
                        || state.Phase == HistoricalDetailLifecyclePhase.Imminent && state.Participation == HistoricalDetailParticipationState.OnSite;
                case "WitnessReadiness": return state.Phase == HistoricalDetailLifecyclePhase.Imminent;
                case "CurrentScene": case "DialogueLog":
                    return state.Phase == HistoricalDetailLifecyclePhase.InProgress;
                case "AchievementSummary": case "HistoricalReport":
                    return state.Phase == HistoricalDetailLifecyclePhase.Completed;
                default: return config.defaultExpanded;
            }
        }

        public static string Signature(HistoricalDetailContext context) => context?.Lifecycle?.Signature ?? "unknown";

        private static string Role(HistoricalDetailSectionConfig config)
        {
            if (!config.layoutRole.NullOrEmpty()) return config.layoutRole;
            switch (config.sectionType)
            {
                case "EventOverview": return "Overview";
                case "HistoricalBackground": return "Background";
                case "ParticipationGuide": return "ParticipationGuide";
                case "TravelPreparation": return "TravelPreparation";
                case "SubQuestSummary": return "SubQuestSummary";
                case "OnSitePreparation": return "SitePreparation";
                case "AchievementSummary": return "AchievementSummary";
                case "HistoricalReport": return "HistoricalReport";
                case "DialogueLog": return "DialogueLog";
                case "HistoricalSourceNotes": return "HistoricalNotes";
                case "OnSiteActivityGuide": return "LiveProgress";
                case "HistoricalDetailLifecycleSummary": return "CurrentPhase";
                default: return string.Empty;
            }
        }
    }

    public sealed class HistoricalDetailLifecycleSummaryRenderer : IHistoricalDetailSectionRenderer
    {
        public string SectionType => "HistoricalDetailLifecycleSummary";
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => context?.Lifecycle != null;
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            HistoricalDetailLifecycleSnapshot data = context?.Lifecycle;
            if (data == null) return 0f;
            float height = Text.CalcHeight(data.Summary ?? "", width) + 4f;
            if (context.Lifecycle.Participation != HistoricalDetailParticipationState.NotApplicable)
                height += Text.CalcHeight(data.Readiness ?? "", width) + 4f;
            if (data.Phase == HistoricalDetailLifecyclePhase.Imminent && !config.navigationSectionId.NullOrEmpty()
                && context.CanNavigateToSection?.Invoke(config.navigationSectionId) == true) height += 30f;
            if (data.FollowUp == HistoricalDetailFollowUpState.Available) height += 22f;
            return height;
        }
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            HistoricalDetailLifecycleSnapshot data = context?.Lifecycle;
            if (data == null) return;
            Color old = GUI.color;
            GUI.color = data.Phase == HistoricalDetailLifecyclePhase.Completed ? new Color(0.55f, 0.82f, 0.58f)
                : data.Phase == HistoricalDetailLifecyclePhase.Imminent ? new Color(1f, 0.76f, 0.4f)
                : data.Phase == HistoricalDetailLifecyclePhase.InProgress || data.Phase == HistoricalDetailLifecyclePhase.PostEventActivities
                    ? new Color(0.48f, 0.8f, 0.72f) : Color.white;
            float y = rect.y;
            float summaryHeight = Text.CalcHeight(data.Summary ?? "", rect.width);
            Widgets.Label(new Rect(rect.x, y, rect.width, summaryHeight), data.Summary ?? "");
            GUI.color = old;
            y += summaryHeight + 4f;
            if (data.Participation != HistoricalDetailParticipationState.NotApplicable)
            {
                float readinessHeight = Text.CalcHeight(data.Readiness ?? "", rect.width);
                Widgets.Label(new Rect(rect.x, y, rect.width, readinessHeight), data.Readiness ?? "");
                y += readinessHeight + 4f;
            }
            if (data.Phase == HistoricalDetailLifecyclePhase.Imminent && context.NavigateToSection != null
                && !config.navigationSectionId.NullOrEmpty()
                && context.CanNavigateToSection?.Invoke(config.navigationSectionId) == true
                && Widgets.ButtonText(new Rect(rect.x, y, Mathf.Min(220f, rect.width), 26f), "查看现场筹备"))
                context.NavigateToSection(config.navigationSectionId);
            if (data.FollowUp == HistoricalDetailFollowUpState.Available)
                Widgets.Label(new Rect(rect.x, y, rect.width, 22f), "仍有后续事项可以继续完成。");
        }
    }
}
