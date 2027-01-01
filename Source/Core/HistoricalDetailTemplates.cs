using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LudeonTK;
using Verse;
using RimHistory.Core.DynamicPopulation;

namespace RimHistory.Core
{
    public enum HistoricalDetailDataStatus { Available, NotYetAvailable, NotApplicable, Unavailable }
    public enum HistoricalDetailTargetType { HistoricalEvent, HistoricalSubQuest }

    public sealed class HistoricalDetailKeyValueItem
    {
        public string label;
        public string value;
        public string optionalTooltip;
    }

    public sealed class HistoricalDetailActionConfig
    {
        public string actionId;
        public string planDefName;
        public string markerId;
        public List<string> markerIds = new List<string>();
        public string label;
        public string disabledReason;
    }

    public sealed class HistoricalDetailSectionConfig
    {
        public string sectionId;
        public string sectionType;
        public string titleKey;
        public bool showHeader = true;
        public bool collapsible;
        public bool defaultExpanded = true;
        public string visibilityMode = "Always";
        public string layoutRole;
        public bool expandWhenFollowUpAvailable;
        public string navigationSectionId;
        public string textKey;
        public string dataSourceKey;
        public string groupId;
        public string actionKey;
        public List<HistoricalDetailKeyValueItem> keyValues = new List<HistoricalDetailKeyValueItem>();
        public List<HistoricalDetailActionConfig> actions = new List<HistoricalDetailActionConfig>();
    }

    public sealed class HistoricalDetailTemplateDef : Def
    {
        public string templateId;
        public bool useLegacyFallback = true;
        public List<HistoricalDetailSectionConfig> sections = new List<HistoricalDetailSectionConfig>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (templateId.NullOrEmpty()) yield return "templateId is required.";
            if (sections == null || sections.Count == 0) yield return "At least one detail section is required.";
            foreach (HistoricalDetailSectionConfig section in sections ?? new List<HistoricalDetailSectionConfig>())
            {
                if (section == null) { yield return "A detail section entry is null."; continue; }
                if (section.sectionId.NullOrEmpty()) yield return "Every detail section requires sectionId.";
                if (section.sectionType.NullOrEmpty()) yield return "Every detail section requires sectionType.";
            }
            foreach (string duplicate in (sections ?? new List<HistoricalDetailSectionConfig>())
                .Where(section => section != null && !section.sectionId.NullOrEmpty())
                .GroupBy(section => section.sectionId).Where(group => group.Count() > 1).Select(group => group.Key))
                yield return "Duplicate sectionId '" + duplicate + "'.";
        }
    }

    /// <summary>Read-only snapshot used by all renderers during one UI layout pass.</summary>
    public sealed class HistoricalDetailContext
    {
        private static readonly Dictionary<int, HistoricalDetailMapCacheEntry> MapLookupCache = new Dictionary<int, HistoricalDetailMapCacheEntry>();
        private readonly Dictionary<string, List<HistoricalDetailKeyValueItem>> keyValueSnapshots =
            new Dictionary<string, List<HistoricalDetailKeyValueItem>>();
        private readonly Dictionary<string, HistoricalDetailProviderResult> dataSnapshots =
            new Dictionary<string, HistoricalDetailProviderResult>();
        public string DetailTargetId { get; private set; }
        public HistoricalDetailTargetType DetailTargetType { get; private set; }
        public string HistoricalEventDefId { get; private set; }
        public string HistoricalEventInstanceId { get; private set; }
        public HistoricalEventDef HistoricalEventDef { get; private set; }
        public HistoricalEventInstance HistoricalEventInstance { get; private set; }
        public HistoricalEventInstance ParentHistoricalEvent { get; private set; }
        public object SelectedSubQuest { get; private set; }
        public Map CurrentMap { get; private set; }
        public Map HistoricalMap { get; private set; }
        public PlanetTile HistoricalTile { get; private set; }
        public bool IsNarrativeOnly { get; private set; }
        public bool IsOnSiteEvent => !IsNarrativeOnly;
        public bool HasHistoricalMap => HistoricalMap != null && !HistoricalMap.Disposed;
        public bool HasEventOccurred => HistoricalEventInstance != null
            && HistoricalEventInstance.state != HistoricalEventState.Scheduled;
        public bool IsEventCompleted => HistoricalEventInstance?.state == HistoricalEventState.Completed;
        public bool HasSubQuests { get; private set; }
        public long CurrentGameTick { get; private set; }
        public HistoricalDetailLifecycleSnapshot Lifecycle { get; internal set; }
        public bool UseLifecyclePreviewOverride { get; internal set; }
        public Action<string> NavigateToSection { get; internal set; }
        public Func<string, bool> CanNavigateToSection { get; internal set; }
        public HistoricalDetailDataStatus DataStatus { get; private set; }
        public Action<string> OpenSubQuestAction { get; private set; }
        public Action ReturnToParentAction { get; private set; }
        public HistoricalDetailContext WithNavigation(Action<string> openSubQuest, Action returnToParent)
        {
            OpenSubQuestAction = openSubQuest;
            ReturnToParentAction = returnToParent;
            return this;
        }
        public bool TryGetData(string dataSourceKey, out HistoricalDetailDataStatus status, out object value)
        {
            if (dataSourceKey != null && dataSnapshots.TryGetValue(dataSourceKey, out HistoricalDetailProviderResult cached))
            {
                status = cached.Status;
                value = cached.Value;
                return cached.Found;
            }
            bool found = HistoricalDetailDataRegistry.TryGet(dataSourceKey, this, out status, out value);
            if (dataSourceKey != null) dataSnapshots[dataSourceKey] = new HistoricalDetailProviderResult(found, status, value);
            return found;
        }

        internal IReadOnlyList<HistoricalDetailKeyValueItem> KeyValuesFor(HistoricalDetailSectionConfig config)
        {
            if (config == null) return new List<HistoricalDetailKeyValueItem>();
            if (!keyValueSnapshots.TryGetValue(config.sectionId ?? string.Empty, out List<HistoricalDetailKeyValueItem> values))
            {
                values = HistoricalDetailSectionRegistry.ResolveKeyValues(this, config).ToList();
                keyValueSnapshots[config.sectionId ?? string.Empty] = values;
            }
            return values;
        }

        private HistoricalDetailContext() { }

        public static HistoricalDetailContext ForEvent(HistoricalEventInstance instance, object selectedSubQuest = null,
            string subQuestStableId = null)
        {
            HistoricalEventDef def = instance?.Definition;
            bool isSubQuest = selectedSubQuest != null;
            string instanceKey = instance == null ? "missing" : instance.eventId + "@" + instance.scheduledTick;
            return new HistoricalDetailContext
            {
                DetailTargetId = isSubQuest ? instanceKey + "/" + (subQuestStableId ?? selectedSubQuest.GetType().Name) : instanceKey,
                DetailTargetType = isSubQuest ? HistoricalDetailTargetType.HistoricalSubQuest : HistoricalDetailTargetType.HistoricalEvent,
                HistoricalEventDefId = def?.defName,
                HistoricalEventInstanceId = instanceKey,
                HistoricalEventDef = def,
                HistoricalEventInstance = instance,
                ParentHistoricalEvent = isSubQuest ? instance : null,
                SelectedSubQuest = selectedSubQuest,
                CurrentMap = Find.CurrentMap,
                HistoricalMap = ResolveHistoricalMap(instance),
                HistoricalTile = ResolveTile(instance),
                IsNarrativeOnly = def?.IsNarrativePresentation == true,
                HasSubQuests = instance?.humanitarianRelief != null || instance?.historicalBurial != null
                    || HistoricalCeremonialBurialService.TasksFor(instance).Any()
                    || VillageHousingSubQuestService.ConfigurationFor(instance) != null,
                CurrentGameTick = Find.TickManager?.TicksAbs ?? 0,
                DataStatus = instance == null || def == null ? HistoricalDetailDataStatus.Unavailable
                    : HistoricalDetailDataStatus.Available
            };
        }

        private static PlanetTile ResolveTile(HistoricalEventInstance instance)
        {
            if (instance == null || Find.World?.grid == null) return PlanetTile.Invalid;
            return instance.targetTileId >= 0 && instance.targetTileId < Find.World.grid.TilesCount
                ? new PlanetTile(instance.targetTileId) : PlanetTile.Invalid;
        }

        private static Map ResolveHistoricalMap(HistoricalEventInstance instance)
        {
            int tileId = instance?.targetTileId ?? -1;
            if (tileId < 0) return null;
            Map current = Find.CurrentMap;
            if (current != null && !current.Disposed && !current.IsPocketMap && current.Tile.Valid && (int)current.Tile == tileId)
                return current;
            long now = Find.TickManager?.TicksGame ?? 0;
            if (MapLookupCache.TryGetValue(tileId, out HistoricalDetailMapCacheEntry cached)
                && ReferenceEquals(cached.World, Find.World) && now >= cached.RefreshedTick && now - cached.RefreshedTick < 60
                && (cached.Map == null || !cached.Map.Disposed)) return cached.Map;
            Map found = Find.Maps?.FirstOrDefault(map => map != null && !map.Disposed && !map.IsPocketMap
                && map.Tile.Valid && (int)map.Tile == tileId);
            MapLookupCache[tileId] = new HistoricalDetailMapCacheEntry(found, now, Find.World);
            return found;
        }

        private sealed class HistoricalDetailMapCacheEntry
        {
            public readonly Map Map;
            public readonly long RefreshedTick;
            public readonly World World;
            public HistoricalDetailMapCacheEntry(Map map, long refreshedTick, World world)
            { Map = map; RefreshedTick = refreshedTick; World = world; }
        }
    }

    public interface IHistoricalDetailDataProvider
    {
        bool TryGet(string dataSourceKey, HistoricalDetailContext context, out HistoricalDetailDataStatus status, out object value);
    }

    internal sealed class HistoricalDetailProviderResult
    {
        public bool Found;
        public HistoricalDetailDataStatus Status;
        public object Value;
        public HistoricalDetailProviderResult(bool found, HistoricalDetailDataStatus status, object value)
        { Found = found; Status = status; Value = value; }
    }

    public enum HistoricalEventDisplayPhase { Upcoming, Preparing, Imminent, InProgress, PostEventActivities, AwaitingReport, Completed, Unknown }

    public sealed class HistoricalEventOverviewData
    {
        public string EventTitle;
        public string HistoricalDateText;
        public string HistoricalDateNote;
        public string LocationText;
        public string LocationDescription;
        public string CountdownText;
        public string PhaseText;
        public string WitnessStatusText;
        public string ParticipationTypeText;
        public string ParticipationHintText;
        public string OptionalParticipationText;
        public string WorldStateChangeText;
        public bool ShowCountdown;
        public bool ShowLocation;
        public bool ShowWitnessStatus;
        public bool ShowParticipationType;
        public bool ShowWorldMapAction;
        public bool IsImminent;
        public bool IsInProgress;
        public bool IsCompleted;
        public HistoricalEventDisplayPhase DisplayPhase;
        public HistoricalDetailDataStatus DataAvailability;
        public string RawEventState;
        public string RawWitnessState;
        public string RawExecutionMode;
        public long ScheduledOccurrenceTick;
        public long ActualOccurrenceTick;
        public long CurrentGameTick;
    }

    public static class HistoricalDetailDataRegistry
    {
        private static readonly List<IHistoricalDetailDataProvider> Providers = new List<IHistoricalDetailDataProvider>();
        private static bool initialized;
        public static void Register(IHistoricalDetailDataProvider provider)
        {
            if (provider != null && !Providers.Contains(provider)) Providers.Add(provider);
        }
        public static bool TryGet(string key, HistoricalDetailContext context, out HistoricalDetailDataStatus status, out object value)
        {
            EnsureInitialized();
            foreach (IHistoricalDetailDataProvider provider in Providers)
                if (provider.TryGet(key, context, out status, out value)) return true;
            status = HistoricalDetailDataStatus.NotApplicable;
            value = null;
            return false;
        }
        private static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            Register(new EventOverviewDataProvider());
            Register(new HistoricalGuideDataProvider());
        }
        private sealed class EventOverviewDataProvider : IHistoricalDetailDataProvider
        {
            public bool TryGet(string key, HistoricalDetailContext context, out HistoricalDetailDataStatus status, out object value)
            {
                status = HistoricalDetailDataStatus.NotApplicable;
                value = null;
                if (key != "event_overview") return false;
                HistoricalEventInstance instance = context?.HistoricalEventInstance;
                if (instance == null || context.HistoricalEventDef == null)
                {
                    status = HistoricalDetailDataStatus.Unavailable;
                    return true;
                }
                value = HistoricalEventOverviewDataProvider.Build(context);
                status = HistoricalDetailDataStatus.Available;
                return true;
            }
        }
    }

    public static class HistoricalEventOverviewDataProvider
    {
        public static HistoricalEventOverviewData Build(HistoricalDetailContext context)
        {
            HistoricalEventInstance instance = context?.HistoricalEventInstance;
            HistoricalEventDef def = context?.HistoricalEventDef;
            if (instance == null || def == null) return null;
            HistoricalEventManager manager = HistoricalEventManager.Current;
            long now = Find.TickManager?.TicksAbs ?? context.CurrentGameTick;
            long dateTick = instance.state != HistoricalEventState.Scheduled && instance.actualStartTick >= 0
                ? instance.actualStartTick : instance.scheduledTick;
            HistoricalDetailLifecycleSnapshot lifecycle = context.Lifecycle ?? HistoricalDetailLifecycleResolver.Resolve(context);
            HistoricalEventDisplayPhase phase = MapPhase(lifecycle.Phase);
            bool narrative = def.IsNarrativePresentation;
            string location = ResolveLocation(instance, def, manager);
            bool showLocation = !location.NullOrEmpty();
            bool isScheduled = instance.state == HistoricalEventState.Scheduled;
            long remaining = isScheduled ? Math.Max(0L, instance.scheduledTick - now) : 0L;
            bool imminent = isScheduled && remaining <= Math.Max(0, def.detailImminentThresholdTicks);
            string countdown = null;
            if (isScheduled)
            {
                if (imminent)
                    countdown = !def.detailPhaseImminent.NullOrEmpty() ? def.detailPhaseImminent
                        : narrative ? "历史事件即将发生" : "事件即将开始";
                else
                {
                    string remainingText = FormatRemainingTime(remaining);
                    string prefix = def.detailCountdownPrefix;
                    if (!prefix.NullOrEmpty() && prefix.Contains("{0}")) countdown = string.Format(prefix, remainingText);
                    else countdown = (prefix.NullOrEmpty()
                        ? narrative ? "距离该历史事件发生还有{0}" : "距离事件发生还有{0}"
                        : prefix) .Replace("{0}", remainingText);
                }
            }
            string phaseText = ResolvePhaseText(phase, def, narrative, instance);
            string witnessText = ResolveWitnessText(instance, narrative);
            bool hasWorldChanges = def.worldStateChanges?.Any(change => change != null) == true;
            string worldChangeText = !def.detailWorldStateChangeNote.NullOrEmpty() ? def.detailWorldStateChangeNote
                : hasWorldChanges ? "此事件也会带来历史世界的变化。" : null;
            string participationType = !def.detailEventTypeLabel.NullOrEmpty() ? def.detailEventTypeLabel
                : narrative ? "历史叙事事件" : "现场见证事件";
            string participationHint = !def.detailParticipationHint.NullOrEmpty() ? def.detailParticipationHint
                : narrative
                    ? instance.state == HistoricalEventState.Completed
                        ? (def.detailNarrativeCompletedText.NullOrEmpty() ? "此历史事件已经发生，你可以在历史任务中回顾相关记录。" : def.detailNarrativeCompletedText)
                        : (def.detailNarrativeUpcomingText.NullOrEmpty() ? "此事件将随历史时间自动发生，无需派遣殖民者前往现场，也无需进行筹备。" : def.detailNarrativeUpcomingText)
                    : "你可以前往事件地点，亲眼见证这一历史时刻。";
            string optionalParticipation = def.detailOptionalParticipationText;
            return new HistoricalEventOverviewData
            {
                EventTitle = def.label,
                HistoricalDateText = dateTick >= 0 ? HistoricalCalendar.FormatDateTime(dateTick) : "暂无记录",
                HistoricalDateNote = def.detailHistoricalDateNote,
                LocationText = location,
                LocationDescription = def.detailHistoricalLocationNote,
                CountdownText = countdown,
                PhaseText = phaseText,
                WitnessStatusText = witnessText,
                ParticipationTypeText = participationType,
                ParticipationHintText = participationHint,
                OptionalParticipationText = optionalParticipation,
                WorldStateChangeText = worldChangeText,
                ShowCountdown = !countdown.NullOrEmpty(),
                ShowLocation = showLocation,
                ShowWitnessStatus = !narrative && instance.witnessStatus != HistoricalWitnessStatus.NotApplicable,
                ShowParticipationType = !participationType.NullOrEmpty(),
                ShowWorldMapAction = context.HistoricalTile.Valid,
                IsImminent = imminent,
                IsInProgress = instance.state == HistoricalEventState.Active || instance.state == HistoricalEventState.Resolving,
                IsCompleted = instance.state == HistoricalEventState.Completed,
                DisplayPhase = phase,
                DataAvailability = showLocation || !def.locationId.NullOrEmpty() || !def.locationLabel.NullOrEmpty()
                    ? HistoricalDetailDataStatus.Available : HistoricalDetailDataStatus.NotYetAvailable,
                RawEventState = instance.state.ToString(),
                RawWitnessState = instance.witnessStatus.ToString(),
                RawExecutionMode = instance.executionMode.ToString(),
                ScheduledOccurrenceTick = instance.scheduledTick,
                ActualOccurrenceTick = instance.actualStartTick,
                CurrentGameTick = now
            };
        }

        private static HistoricalEventDisplayPhase MapPhase(HistoricalDetailLifecyclePhase phase)
        {
            switch (phase)
            {
                case HistoricalDetailLifecyclePhase.Upcoming: return HistoricalEventDisplayPhase.Upcoming;
                case HistoricalDetailLifecyclePhase.Preparation: return HistoricalEventDisplayPhase.Preparing;
                case HistoricalDetailLifecyclePhase.Imminent: return HistoricalEventDisplayPhase.Imminent;
                case HistoricalDetailLifecyclePhase.InProgress: return HistoricalEventDisplayPhase.InProgress;
                case HistoricalDetailLifecyclePhase.PostEventActivities: return HistoricalEventDisplayPhase.PostEventActivities;
                case HistoricalDetailLifecyclePhase.AwaitingReport: return HistoricalEventDisplayPhase.AwaitingReport;
                case HistoricalDetailLifecyclePhase.Completed: return HistoricalEventDisplayPhase.Completed;
                default: return HistoricalEventDisplayPhase.Unknown;
            }
        }

        private static string ResolvePhaseText(HistoricalEventDisplayPhase phase, HistoricalEventDef def,
            bool narrative, HistoricalEventInstance instance)
        {
            if (narrative)
                return instance.state == HistoricalEventState.Completed ? "已发生"
                    : instance.state == HistoricalEventState.Scheduled ? "等待发生" : "正在发生";
            switch (phase)
            {
                case HistoricalEventDisplayPhase.Upcoming: return "尚未开始";
                case HistoricalEventDisplayPhase.Preparing: return def.detailPhasePreparing.NullOrEmpty() ? "筹备期间" : def.detailPhasePreparing;
                case HistoricalEventDisplayPhase.Imminent: return def.detailPhaseImminent.NullOrEmpty() ? "即将开始" : def.detailPhaseImminent;
                case HistoricalEventDisplayPhase.InProgress: return def.detailPhaseInProgress.NullOrEmpty() ? "历史事件正在进行" : def.detailPhaseInProgress;
                case HistoricalEventDisplayPhase.PostEventActivities: return def.detailPhasePostEvent.NullOrEmpty() ? "后续活动进行中" : def.detailPhasePostEvent;
                case HistoricalEventDisplayPhase.AwaitingReport: return "等待历史报告结算";
                case HistoricalEventDisplayPhase.Completed: return def.detailPhaseCompleted.NullOrEmpty() ? "历史事件已结束" : def.detailPhaseCompleted;
                default: return "暂无状态记录";
            }
        }

        private static string ResolveWitnessText(HistoricalEventInstance instance, bool narrative)
        {
            if (narrative || instance.witnessStatus == HistoricalWitnessStatus.NotApplicable) return null;
            if (instance.witnessStatus == HistoricalWitnessStatus.Witnessed) return "已成功见证";
            if (instance.state == HistoricalEventState.Scheduled) return "尚未见证";
            if (instance.witnessStatus == HistoricalWitnessStatus.Missed) return "未能亲历";
            if (instance.witnessStatus == HistoricalWitnessStatus.PartiallyWitnessed) return "未能完整见证";
            if (instance.state == HistoricalEventState.Completed) return "暂无见证记录";
            return "等待见证结果";
        }

        private static string ResolveLocation(HistoricalEventInstance instance, HistoricalEventDef def, HistoricalEventManager manager)
        {
            string location = def.locationLabel;
            if (location.NullOrEmpty()) location = manager?.GetLocationLabel(instance);
            if (location.NullOrEmpty() || location == def.locationId && location.StartsWith("HR_", StringComparison.Ordinal))
                return string.Empty;
            return location;
        }

        private static string FormatRemainingTime(long ticks)
        {
            if (ticks >= HistoricalCalendar.TicksPerDay)
                return "" + (int)Math.Ceiling(ticks / (double)HistoricalCalendar.TicksPerDay) + "天";
            if (ticks >= HistoricalCalendar.TicksPerHour)
                return "" + (int)Math.Ceiling(ticks / (double)HistoricalCalendar.TicksPerHour) + "小时";
            return "" + Math.Max(1, (int)Math.Ceiling(ticks / (double)(HistoricalCalendar.TicksPerHour / 60))) + "分钟";
        }
    }

    public sealed class HistoricalDetailAction
    {
        public string ActionId;
        public string Label;
        public bool IsVisible = true;
        public bool IsEnabled = true;
        public string DisabledReason;
        public string Tooltip;
        public Action Execute;
    }

    public interface IHistoricalDetailSectionRenderer
    {
        string SectionType { get; }
        bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config);
        float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config);
        void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config);
    }

    public static class HistoricalDetailSectionRegistry
    {
        private static readonly Dictionary<string, IHistoricalDetailSectionRenderer> Renderers =
            new Dictionary<string, IHistoricalDetailSectionRenderer>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Diagnostics = new HashSet<string>();
        private static bool initialized;

        public static IReadOnlyCollection<string> RegisteredTypes
        {
            get { EnsureInitialized(); return Renderers.Keys.ToList().AsReadOnly(); }
        }

        public static void Register(IHistoricalDetailSectionRenderer renderer)
        {
            if (renderer == null || renderer.SectionType.NullOrEmpty()) return;
            if (Renderers.ContainsKey(renderer.SectionType))
            {
                LogOnce("duplicate:" + renderer.SectionType, "[RimHistory] Duplicate historical detail section renderer: " + renderer.SectionType);
                return;
            }
            Renderers.Add(renderer.SectionType, renderer);
        }

        public static IHistoricalDetailSectionRenderer Get(string sectionType)
        {
            EnsureInitialized();
            return sectionType != null && Renderers.TryGetValue(sectionType, out IHistoricalDetailSectionRenderer renderer) ? renderer : null;
        }

        internal static void LogOnce(string key, string message)
        {
            if (Diagnostics.Add(key)) Log.Warning(message);
        }

        private static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            Register(new StaticTextRenderer());
            Register(new KeyValueRenderer());
            Register(new ActionButtonsRenderer());
            Register(new EventOverviewRenderer());
            Register(new HistoricalBackgroundRenderer());
            Register(new HistoricalOutcomeRenderer());
            Register(new HistoricalWorldStateChangesRenderer());
            Register(new HistoricalChapterProgressRenderer());
            Register(new HistoricalSourceNotesRenderer());
            Register(new ParticipationGuideRenderer());
            Register(new TravelPreparationRenderer());
            Register(new OnSiteActivityGuideRenderer());
            Register(new SubQuestSummaryRenderer());
            Register(new SubQuestOverviewRenderer());
            Register(new SubQuestDataRenderer("SubQuestBackground"));
            Register(new SubQuestDataRenderer("SubQuestCompletionGuide"));
            Register(new SubQuestDataRenderer("SubQuestRequirements"));
            Register(new SubQuestDataRenderer("SubQuestProgress"));
            Register(new SubQuestDataRenderer("SubQuestDiagnostics"));
            Register(new SubQuestDataRenderer("SubQuestResult"));
            Register(new OnSitePreparationSectionRenderer());
            Register(new VillageFoodSupplySectionRenderer());
            Register(new AchievementSummarySectionRenderer());
            Register(new HistoricalReportSectionRenderer());
            Register(new HistoricalDialogueLogSectionRenderer());
            Register(new HistoricalDetailLifecycleSummaryRenderer());
        }

        private sealed class StaticTextRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "StaticText";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => !Resolve(config.textKey).NullOrEmpty();
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Mathf.Max(24f, Text.CalcHeight(Resolve(config.textKey), Mathf.Max(1f, width)));
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Widgets.Label(rect, Resolve(config.textKey));
        }

        private sealed class EventOverviewRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "EventOverview";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                context.TryGetData(config.dataSourceKey.NullOrEmpty() ? "event_overview" : config.dataSourceKey,
                    out HistoricalDetailDataStatus status, out object value)
                && status == HistoricalDetailDataStatus.Available && value is HistoricalEventOverviewData;

            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                if (!TryGet(context, config, out HistoricalEventOverviewData data)) return 0f;
                float height = 0f;
                if (!data.CountdownText.NullOrEmpty()) height += Text.CalcHeight(data.CountdownText, width) + 4f;
                height += RowHeight(width, data.HistoricalDateText);
                if (!data.WorldStateChangeText.NullOrEmpty()) height += Text.CalcHeight(data.WorldStateChangeText, width) + 2f;
                if (data.ShowWorldMapAction) height += 34f;
                return Mathf.Max(24f, height);
            }

            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                if (!TryGet(context, config, out HistoricalEventOverviewData data)) return;
                float y = rect.y;
                if (!data.CountdownText.NullOrEmpty())
                {
                    Color oldColor = GUI.color;
                    GUI.color = data.IsCompleted ? new Color(0.72f, 0.72f, 0.72f)
                        : data.IsImminent ? new Color(1f, 0.72f, 0.36f)
                        : data.IsInProgress ? new Color(0.45f, 0.82f, 0.63f)
                        : new Color(0.95f, 0.82f, 0.48f);
                    float countdownHeight = Text.CalcHeight(data.CountdownText, rect.width);
                    Widgets.Label(new Rect(rect.x, y, rect.width, countdownHeight), data.CountdownText);
                    GUI.color = oldColor;
                    y += countdownHeight + 4f;
                }
                DrawRow(rect, ref y, "历史日期", data.HistoricalDateText);
                if (!data.WorldStateChangeText.NullOrEmpty()) DrawParagraph(rect, ref y, data.WorldStateChangeText);
                if (data.ShowWorldMapAction && Widgets.ButtonText(new Rect(rect.x, y, rect.width, 30f), "在世界地图上查看"))
                    CameraJumper.TryJump(context.HistoricalTile, CameraJumper.MovementMode.Pan);
            }

            private static bool TryGet(HistoricalDetailContext context, HistoricalDetailSectionConfig config,
                out HistoricalEventOverviewData data)
            {
                data = null;
                return context.TryGetData(config.dataSourceKey.NullOrEmpty() ? "event_overview" : config.dataSourceKey,
                    out HistoricalDetailDataStatus status, out object value)
                    && status == HistoricalDetailDataStatus.Available && (data = value as HistoricalEventOverviewData) != null;
            }
            private static float RowHeight(float width, string value) => Mathf.Max(24f, Text.CalcHeight(value ?? "", width)) + 1f;
            private static void DrawRow(Rect rect, ref float y, string label, string value)
            {
                float labelWidth = Mathf.Clamp(rect.width * 0.31f, 72f, Mathf.Max(72f, rect.width * 0.42f));
                float valueWidth = Mathf.Max(1f, rect.width - labelWidth - 8f);
                float height = Mathf.Max(24f, Text.CalcHeight(label, labelWidth), Text.CalcHeight(value ?? "", valueWidth)) + 1f;
                Widgets.Label(new Rect(rect.x, y, labelWidth, height), label);
                Widgets.Label(new Rect(rect.x + labelWidth + 8f, y, valueWidth, height), value ?? "暂无记录");
                y += height;
            }
            private static void DrawParagraph(Rect rect, ref float y, string text)
            {
                float height = Mathf.Max(22f, Text.CalcHeight(text, rect.width));
                Widgets.Label(new Rect(rect.x, y, rect.width, height), text);
                y += height + 2f;
            }
        }

        private sealed class HistoricalOutcomeRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "HistoricalOutcome";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                context?.IsEventCompleted == true && !context.HistoricalEventDef?.outcomeDescription.NullOrEmpty() == true;
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Mathf.Max(22f, Text.CalcHeight(context.HistoricalEventDef.outcomeDescription, width));
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Widgets.Label(rect, context.HistoricalEventDef.outcomeDescription);
        }

        private sealed class HistoricalWorldStateChangesRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "HistoricalWorldStateChanges";
            private static List<string> Changes(HistoricalDetailContext context) =>
                Find.World?.GetComponent<HistoricalPoliticalStateWorldComponent>()?.DescribeChangesForEvent(
                    context?.HistoricalEventInstance?.eventId) ?? new List<string>();
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                context?.IsEventCompleted == true && Changes(context).Count > 0;
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                25f + Changes(context).Sum(item => Mathf.Max(22f, Text.CalcHeight(item, width)) + 3f);
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                List<string> changes = Changes(context);
                if (changes.Count == 0) return;
                float y = rect.y;
                Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "本事件记录的世界变化");
                y += 25f;
                foreach (string change in changes)
                {
                    float height = Mathf.Max(22f, Text.CalcHeight(change, rect.width));
                    Widgets.Label(new Rect(rect.x, y, rect.width, height), change);
                    y += height + 3f;
                }
            }
        }

        private sealed class HistoricalChapterProgressRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "HistoricalChapterProgress";
            private static List<HistoricalCinematicInstance> Cinematics(HistoricalDetailContext context) =>
                HistoricalCinematicManager.Current?.InstancesForEvent(context?.HistoricalEventInstance?.eventId)
                    .OrderBy(item => item.eventId.EndsWith(":epilogue", StringComparison.Ordinal) ? 1 : 0).ToList()
                    ?? new List<HistoricalCinematicInstance>();
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                context?.HistoricalEventDef?.defName == "HE_LishanBattle";
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Mathf.Max(48f, 31f + 2 * 46f);
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                List<HistoricalCinematicInstance> instances = Cinematics(context);
                HistoricalEventInstance historicalEvent = context.HistoricalEventInstance;
                float y = rect.y;
                string[] ids = { historicalEvent.eventId, historicalEvent.eventId + ":epilogue" };
                string[] labels = { "战前交涉演出", "历史落幕演出" };
                for (int i = 0; i < ids.Length; i++)
                {
                    HistoricalCinematicInstance cinematic = instances.FirstOrDefault(item => item.eventId == ids[i]);
                    HistoricalCinematicDef definition = cinematic == null ? DefDatabase<HistoricalCinematicDef>.AllDefsListForReading
                        .FirstOrDefault(item => item.eventId == historicalEvent.eventId && item.phase == (i == 0 ? "PreBattle" : "Epilogue"))
                        : DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(cinematic.cinematicDefName);
                    string status;
                    if (cinematic == null)
                        status = historicalEvent.state == HistoricalEventState.Scheduled ? "尚未开始"
                            : historicalEvent.state == HistoricalEventState.Completed ? "暂无保存的演出记录" : "尚无演出记录";
                    else if (cinematic.state == HistoricalCinematicState.Completed) status = "已结束";
                    else if (cinematic.state == HistoricalCinematicState.Aborted || cinematic.state == HistoricalCinematicState.Failed) status = "演出未完成";
                    else
                    {
                        int total = definition?.stages?.Count ?? 0;
                        status = total > 0 ? "进行中（第 " + Math.Min(total, Math.Max(1, cinematic.currentStageIndex + 1) ) + " / " + total + " 段）" : "进行中";
                    }
                    Widgets.Label(new Rect(rect.x, y, rect.width, 24f), labels[i] + "：" + status);
                    y += 25f;
                }
                HistoricalBattlePhase? phase = historicalEvent.battlePhase?.phase;
                string battleStatus = phase.HasValue ? phase.Value switch
                {
                    HistoricalBattlePhase.NotStarted => historicalEvent.state == HistoricalEventState.Scheduled ? "尚未开始" : "等待战斗阶段",
                    HistoricalBattlePhase.MainBattle => "交战中",
                    HistoricalBattlePhase.RoyalArmyWeakening => "王室军队受挫",
                    HistoricalBattlePhase.BodyguardsEngaged => "护卫投入战斗",
                    HistoricalBattlePhase.CommanderExposed => "关键人物暴露",
                    HistoricalBattlePhase.BattleFinished => "战斗已结束",
                    HistoricalBattlePhase.Aborted => "战斗中止",
                    _ => "暂无阶段记录"
                } : historicalEvent.state == HistoricalEventState.Completed ? "已结束"
                    : historicalEvent.state == HistoricalEventState.Scheduled ? "尚未开始" : "暂无阶段记录";
                Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "战斗阶段：" + battleStatus);
            }
        }

        private sealed class HistoricalBackgroundRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "HistoricalBackground";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => Parts(context).Count > 0;
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Parts(context).Sum(part => Mathf.Max(22f, Text.CalcHeight(part, width)) + 6f);
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                float y = rect.y;
                foreach (string part in Parts(context))
                {
                    float height = Mathf.Max(22f, Text.CalcHeight(part, rect.width));
                    Widgets.Label(new Rect(rect.x, y, rect.width, height), part);
                    y += height + 6f;
                }
            }
            private static List<string> Parts(HistoricalDetailContext context)
            {
                HistoricalEventDef def = context?.HistoricalEventDef;
                List<string> parts = new List<string>();
                string summary = def?.detailBackgroundSummary;
                string background = context?.IsEventCompleted == true && !string.IsNullOrWhiteSpace(def?.detailBackgroundCompletedText)
                    ? def.detailBackgroundCompletedText : def?.detailBackgroundText;
                if (summary.NullOrEmpty() && background.NullOrEmpty()) background = def?.description;
                if (!summary.NullOrEmpty()) parts.Add(summary.Trim());
                if (!background.NullOrEmpty() && background.Trim() != summary?.Trim())
                    parts.AddRange(background.Replace("\r", string.Empty).Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries).Select(item => item.Trim()));
                if (!string.IsNullOrWhiteSpace(def?.detailHistoricalSignificance)) parts.Add("历史意义：" + def.detailHistoricalSignificance.Trim());
                return parts.Where(part => !part.NullOrEmpty()).ToList();
            }
        }

        private sealed class VillageFoodSupplySectionRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "VillageFoodSupply";

            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                context?.HistoricalEventInstance != null
                && VillageHousingSubQuestService.ConfigurationFor(context.HistoricalEventInstance) != null
                && VillageFoodSupplyService.ConfigurationFor(VillageHousingSubQuestService.ConfigurationFor(
                    context.HistoricalEventInstance)?.villageId) != null;

            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Mathf.Max(24f, Text.CalcHeight(Content(context), width));

            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Widgets.Label(rect, Content(context));

            private static string Content(HistoricalDetailContext context)
            {
                HistoricalVillageHousingSubQuestDef housing = VillageHousingSubQuestService.ConfigurationFor(
                    context?.HistoricalEventInstance);
                VillageFoodSupplyDef food = VillageFoodSupplyService.ConfigurationFor(housing?.villageId);
                if (food == null) return "尚未配置村民日常食物供应规则。";
                if (!context.HasHistoricalMap)
                    return "抵达郑邑并生成局部地图后，可将符合供应规则的食物放入指定区域。村民会按饥饿程度取食；额外供食为自愿帮助，不影响入住或子任务完成，他们也能依靠自备干粮生活。";
                return VillageFoodSupplyService.Describe(context.HistoricalMap, housing.villageId);
            }
        }

        private sealed class HistoricalSourceNotesRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "HistoricalSourceNotes";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => Parts(context).Count > 0;
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                Parts(context).Sum(part => Mathf.Max(22f, Text.CalcHeight(part, width)) + 5f);
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                float y = rect.y;
                foreach (string part in Parts(context))
                {
                    float height = Mathf.Max(22f, Text.CalcHeight(part, rect.width));
                    Widgets.Label(new Rect(rect.x, y, rect.width, height), part);
                    y += height + 5f;
                }
            }
            private static List<string> Parts(HistoricalDetailContext context)
            {
                HistoricalEventDef def = context?.HistoricalEventDef;
                List<string> parts = new List<string>();
                foreach (HistoricalSourceEntry entry in def?.detailHistoricalSources ?? new List<HistoricalSourceEntry>())
                {
                    if (entry == null) continue;
                    string source = (entry.sourceTitle ?? string.Empty).Trim();
                    if (!entry.sourceSection.NullOrEmpty()) source += "·" + entry.sourceSection.Trim();
                    if (!entry.description.NullOrEmpty()) source += "\n" + entry.description.Trim();
                    if (!source.NullOrEmpty()) parts.Add(source);
                }
                if (!string.IsNullOrWhiteSpace(def?.detailDramatizationNotes)) parts.Add("演绎说明\n" + def.detailDramatizationNotes.Trim());
                if (!string.IsNullOrWhiteSpace(def?.detailHistoricalDateNote)) parts.Add("日期说明\n" + def.detailHistoricalDateNote.Trim());
                if (!string.IsNullOrWhiteSpace(def?.detailHistoricalLocationNote)) parts.Add("地点说明\n" + def.detailHistoricalLocationNote.Trim());
                return parts;
            }
        }

        private sealed class KeyValueRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "KeyValue";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                context.KeyValuesFor(config).Any(item => item != null);
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                float total = 0f;
                foreach (HistoricalDetailKeyValueItem item in context.KeyValuesFor(config))
                    if (item != null) total += RowHeight(width, item);
                return total;
            }
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                float y = rect.y;
                foreach (HistoricalDetailKeyValueItem item in context.KeyValuesFor(config))
                {
                    if (item == null) continue;
                    float height = RowHeight(rect.width, item);
                    float labelWidth = Mathf.Clamp(rect.width * 0.32f, 70f, Mathf.Max(70f, rect.width * 0.45f));
                    Widgets.Label(new Rect(rect.x, y, labelWidth, height), Resolve(item.label));
                    Widgets.Label(new Rect(rect.x + labelWidth + 6f, y, Mathf.Max(1f, rect.width - labelWidth - 6f), height), Resolve(item.value));
                    if (!item.optionalTooltip.NullOrEmpty()) TooltipHandler.TipRegion(new Rect(rect.x, y, rect.width, height), Resolve(item.optionalTooltip));
                    y += height;
                }
            }
            private static float RowHeight(float width, HistoricalDetailKeyValueItem item)
            {
                float labelWidth = Mathf.Clamp(width * 0.32f, 70f, Mathf.Max(70f, width * 0.45f));
                float valueWidth = Mathf.Max(1f, width - labelWidth - 6f);
                float labelHeight = Text.CalcHeight(Resolve(item.label), labelWidth);
                float valueHeight = Text.CalcHeight(Resolve(item.value), valueWidth);
                return Mathf.Max(24f, labelHeight, valueHeight) + 2f;
            }
        }

        internal static IEnumerable<HistoricalDetailKeyValueItem> ResolveKeyValues(HistoricalDetailContext context,
            HistoricalDetailSectionConfig config)
        {
            if (config.dataSourceKey.NullOrEmpty()) return config.keyValues ?? new List<HistoricalDetailKeyValueItem>();
            if (context.TryGetData(config.dataSourceKey, out HistoricalDetailDataStatus status, out object value)
                && status == HistoricalDetailDataStatus.Available && value is IEnumerable<HistoricalDetailKeyValueItem> items)
                return items;
            return config.keyValues ?? new List<HistoricalDetailKeyValueItem>();
        }

        private sealed class ActionButtonsRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "ActionButtons";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                (config.actions ?? new List<HistoricalDetailActionConfig>()).Any(action => action != null && !action.actionId.NullOrEmpty());
            public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                (config.actions ?? new List<HistoricalDetailActionConfig>()).Count(action => action != null
                    && ResolveAction(action, context)?.IsVisible == true) * 34f;
            public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
            {
                float y = rect.y;
                foreach (HistoricalDetailActionConfig action in config.actions ?? new List<HistoricalDetailActionConfig>())
                {
                    if (action == null) continue;
                    HistoricalDetailAction resolved = ResolveAction(action, context);
                    if (resolved == null || !resolved.IsVisible) continue;
                    Rect button = new Rect(rect.x, y, rect.width, 30f);
                    bool oldEnabled = GUI.enabled;
                    GUI.enabled = oldEnabled && resolved.IsEnabled;
                    bool clicked = Widgets.ButtonText(button, resolved.Label);
                    GUI.enabled = oldEnabled;
                    if (!resolved.IsEnabled && !resolved.DisabledReason.NullOrEmpty())
                        TooltipHandler.TipRegion(button, resolved.DisabledReason);
                    else if (!resolved.Tooltip.NullOrEmpty()) TooltipHandler.TipRegion(button, resolved.Tooltip);
                    if (clicked && resolved.IsEnabled) resolved.Execute?.Invoke();
                    y += 34f;
                }
            }
            private static HistoricalDetailAction ResolveAction(HistoricalDetailActionConfig config, HistoricalDetailContext context)
            {
                string id = config.actionId;
                if (id == "private_conversation")
                {
                    bool isAccession = context.HistoricalEventInstance?.eventId == HistoricalPrivateConversationService.EventId;
                    bool hasMap = context.HistoricalMap != null && !context.HistoricalMap.Disposed;
                    return new HistoricalDetailAction
                    {
                        ActionId = id,
                        Label = Resolve(HistoricalPrivateConversationService.ButtonLabel(context.HistoricalEventInstance)),
                        IsVisible = isAccession,
                        IsEnabled = isAccession && hasMap,
                        DisabledReason = isAccession && hasMap ? null : Resolve("抵达郑邑并载入地图后，可安排符合条件的私人对白。"),
                        Tooltip = HistoricalPrivateConversationService.Describe(context.HistoricalEventInstance),
                        Execute = isAccession && hasMap ? (Action)(() =>
                        {
                            Find.MainTabsRoot?.EscapeCurrentTab(false);
                            HistoricalPrivateConversationService.ShowMenu(context.HistoricalEventInstance, context.HistoricalMap);
                        }) : null
                    };
                }
                if (id == "world_map")
                {
                    bool valid = context.HistoricalTile.Valid;
                    return new HistoricalDetailAction { ActionId = id, Label = Resolve(config.label.NullOrEmpty() ? "在世界地图上查看" : config.label),
                        IsEnabled = valid, DisabledReason = valid ? null : Resolve(config.disabledReason.NullOrEmpty() ? "没有可定位的历史地点。" : config.disabledReason),
                        Execute = valid ? (Action)(() => CameraJumper.TryJump(context.HistoricalTile, CameraJumper.MovementMode.Pan)) : null };
                }
                if (id == "return_parent")
                {
                    bool valid = context.ReturnToParentAction != null;
                    return new HistoricalDetailAction { ActionId = id,
                        Label = Resolve(config.label.NullOrEmpty() ? "返回主任务" : config.label),
                        IsEnabled = valid,
                        DisabledReason = valid ? null : Resolve(config.disabledReason.NullOrEmpty() ? "当前没有可返回的主任务。" : config.disabledReason),
                        Execute = context.ReturnToParentAction };
                }
                if (id == "housing_zone")
                {
                    VillageConstructionProject project = VillageHousingSubQuestService.ProjectFor(context.HistoricalEventInstance);
                    bool isHousing = context.SelectedSubQuest is VillageHousingSubQuestRuntime
                        || context.SelectedSubQuest is HistoricalVillageHousingSubQuestDef;
                    Map housingMap = context.HistoricalMap ?? Find.Maps?.FirstOrDefault(candidate => candidate != null
                        && !candidate.Disposed && context.HistoricalTile.Valid && candidate.Tile == context.HistoricalTile);
                    bool valid = housingMap != null && project != null
                        && project.MapCells(housingMap, project.ConstructionCells).Count > 0;
                    return new HistoricalDetailAction { ActionId = id,
                        Label = Resolve(config.label.NullOrEmpty() ? "定位住宅建设区" : config.label),
                        IsVisible = isHousing,
                        IsEnabled = valid,
                        DisabledReason = valid ? null : Resolve(config.disabledReason.NullOrEmpty() ? "抵达郑邑并生成局部地图后即可定位住宅建设区。" : config.disabledReason),
                        Execute = valid ? (Action)(() =>
                        {
                            VillageConstructionService.VillageOverlayVisible = true;
                            HistoricalZoneOverlayMapComponent overlay = housingMap.GetComponent<HistoricalZoneOverlayMapComponent>();
                            bool focused = overlay?.FocusMarkers(new[] { "zw_village_housing_area" }) == true;
                            List<IntVec3> markerCells = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                                ?.GetZoneCells(housingMap, "zw_village_housing_area");
                            if (focused && markerCells != null && markerCells.Count > 0)
                            {
                                IntVec3 center = markerCells[markerCells.Count / 2];
                                if (Find.CurrentMap == housingMap) Find.CameraDriver.JumpToCurrentMapLoc(center);
                                else CameraJumper.TryJump(new GlobalTargetInfo(center, housingMap), CameraJumper.MovementMode.Pan);
                            }
                            else CameraJumper.TryJump(context.HistoricalTile, CameraJumper.MovementMode.Pan);
                        }) : null };
                }
                if (id == "locate_missing_blueprint")
                {
                    VillageConstructionProject project = VillageHousingSubQuestService.ProjectFor(context.HistoricalEventInstance);
                    HistoricalBuildingPlanInstance instance = project?.BlueprintInstanceId.NullOrEmpty() == false
                        ? HistoricalBuildingPlanService.Get(project.BlueprintInstanceId) : null;
                    Map map = context.HistoricalMap ?? Find.Maps?.FirstOrDefault(candidate => candidate != null
                        && !candidate.Disposed && context.HistoricalTile.Valid && candidate.Tile == context.HistoricalTile);
                    bool isHousing = context.SelectedSubQuest is VillageHousingSubQuestRuntime
                        || context.SelectedSubQuest is HistoricalVillageHousingSubQuestDef;
                    bool valid = isHousing && instance != null && map != null
                        && instance.mapUniqueId == map.uniqueID && !instance.currentlyMeetsRequirements;
                    return new HistoricalDetailAction { ActionId = id,
                        Label = Resolve(config.label.NullOrEmpty() ? "定位首个缺失蓝图项目" : config.label),
                        IsVisible = isHousing,
                        IsEnabled = valid,
                        DisabledReason = valid ? null : Resolve(config.disabledReason.NullOrEmpty()
                            ? "放置暖居合院并生成地图后，才可定位缺失项目。" : config.disabledReason),
                        Tooltip = "跳转到当前检查结果中的首个缺失位置。",
                        Execute = valid ? (Action)(() =>
                        {
                            // The quest tab is an opaque main-tab window. Close it before
                            // moving the camera so the target cell is visible immediately.
                            Find.MainTabsRoot?.EscapeCurrentTab(false);
                            if (!HistoricalBuildingPlanService.LocateFirstMissingEntry(instance.instanceId))
                                Messages.Message("当前没有可定位的缺失蓝图项目。", MessageTypeDefOf.NeutralEvent, false);
                        }) : null };
                }
                if (id == "historical_zone")
                {
                    List<string> markerIds = (config.markerIds ?? new List<string>()).Where(marker => !marker.NullOrEmpty()).ToList();
                    if (!config.markerId.NullOrEmpty() && !markerIds.Contains(config.markerId)) markerIds.Insert(0, config.markerId);
                    HistoricalZoneOverlayMapComponent overlay = context.HistoricalMap?.GetComponent<HistoricalZoneOverlayMapComponent>();
                    bool valid = context.HasHistoricalMap && overlay != null && markerIds.Count > 0;
                    return new HistoricalDetailAction { ActionId = id,
                        Label = Resolve(config.label.NullOrEmpty() ? "显示相关历史区域" : config.label),
                        IsEnabled = valid,
                        DisabledReason = valid ? null : Resolve(config.disabledReason.NullOrEmpty() ? "抵达并载入对应地图后即可查看历史区域。" : config.disabledReason),
                        Execute = valid ? (Action)(() => overlay.FocusMarkers(markerIds)) : null };
                }
                if (id == "building_plan")
                {
                    HistoricalBuildingPlanDef planDef = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(config.planDefName);
                    Map map = context.HistoricalMap ?? Find.Maps?.FirstOrDefault(candidate => candidate != null
                        && !candidate.Disposed && context.HistoricalTile.Valid && candidate.Tile == context.HistoricalTile);
                    string reason = planDef == null ? "蓝图配置不可用。"
                        : map == null ? "目标地图尚未生成。可以查看任务介绍，抵达郑邑后再放置施工蓝图。"
                        : null;
                    string planTooltip = planDef == null ? null : Resolve(planDef.description) + "\n尺寸：" + planDef.width + "×" + planDef.height
                        + "；建筑条目：" + (planDef.entries?.Count(entry => entry?.thingDef != null) ?? 0)
                        + "；地板条目：" + (planDef.entries?.Count(entry => entry?.terrainDef != null) ?? 0)
                        + "。点击后直接进入地图放置，按 R 旋转方向，按 T 循环切换整份蓝图使用的人工地板；确认位置后生成原版施工蓝图。材料由原版施工规则处理，不会自动扣除或生成材料。";
                    return new HistoricalDetailAction
                    {
                        ActionId = id, Label = Resolve(config.label.NullOrEmpty() ? planDef?.label ?? "放置历史建筑蓝图" : config.label),
                        IsEnabled = reason == null, DisabledReason = reason,
                        Tooltip = reason.NullOrEmpty() ? planTooltip : reason + (planTooltip.NullOrEmpty() ? string.Empty : "\n\n" + planTooltip),
                        Execute = reason == null ? (Action)(() =>
                        {
                            Log.Message("[RimHistory] Building-plan button clicked: " + planDef.defName
                                + ", map=" + map.uniqueID + ", currentMap=" + Find.CurrentMap?.uniqueID);
                            if (Find.CurrentMap != map)
                            {
                                CameraJumper.TryJump(new GlobalTargetInfo(map.Center, map), CameraJumper.MovementMode.Pan);
                                if (Find.CurrentMap != map)
                                {
                                    Messages.Message("已定位到郑邑地图，请等地图切换完成后再次点击蓝图按钮。", MessageTypeDefOf.NeutralEvent, false);
                                    return;
                                }
                            }
                            HistoricalBuildingPlanInstance plan = HistoricalBuildingPlanService.CreatePlan(planDef, map,
                                context.SelectedSubQuest == null ? null : context.DetailTargetId, context.HistoricalEventDefId);
                            if (plan == null)
                            {
                                Log.Error("[RimHistory] Could not create the selected building-plan instance.");
                                Messages.Message("蓝图实例创建失败，请查看开发者日志。", MessageTypeDefOf.RejectInput, false);
                                return;
                            }
                            if (!HistoricalBuildingPlanService.BeginPlacement(plan.instanceId))
                            {
                                HistoricalBuildingPlanService.CancelPlan(plan.instanceId);
                                Log.Error("[RimHistory] Building-plan targeting could not begin. map=" + map.uniqueID
                                    + ", currentMap=" + Find.CurrentMap?.uniqueID);
                                Messages.Message("无法进入蓝图放置模式。请确认当前已打开郑邑局部地图。", MessageTypeDefOf.RejectInput, false);
                            }
                        }) : null
                    };
                }
                LogOnce("action:" + id, "[RimHistory] Unknown historical detail action '" + id + "'.");
                return null;
            }
        }

        internal static string Resolve(string value)
        {
            if (value.NullOrEmpty()) return string.Empty;
            string translated = value.Translate().ToString();
            return translated == value || translated.NullOrEmpty() ? value : translated;
        }
    }

    public sealed class HistoricalDetailUIState
    {
        public readonly Dictionary<string, bool> Expanded = new Dictionary<string, bool>();
        public readonly HashSet<string> ManualOverrides = new HashSet<string>();
        public readonly Dictionary<string, string> AppliedLayoutSignatures = new Dictionary<string, string>();
        public Vector2 Scroll;
        public string CurrentTargetId;
        public string CurrentTemplateId;
        internal string PendingNavigationSectionId;
        internal HistoricalDetailLifecycleSnapshot CachedLifecycle;
        internal string CachedLifecycleTargetId;
        internal long LastLifecycleRefreshTick = long.MinValue;
        internal int LastLifecycleMapId = int.MinValue;
    }

    public static class HistoricalDetailTemplateRenderer
    {
        private const float SectionSpacing = 10f;
        private const float HeaderHeight = 30f;
        private const float HeaderPadding = 2f;
        private const float ContentPadding = 3f;

        public static bool TryDraw(Rect rect, HistoricalDetailContext context, string templateId, HistoricalDetailUIState state)
        {
            HistoricalDetailTemplateDef template = DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(templateId);
            if (!ValidateTemplate(template, out string reason))
            {
                HistoricalDetailSectionRegistry.LogOnce("template:" + templateId,
                    "[RimHistory] Invalid historical detail template '" + templateId + "': " + reason);
                return false;
            }
            if (context == null) return false;
            if (state.CurrentTargetId != context.DetailTargetId || state.CurrentTemplateId != templateId)
            {
                state.CurrentTargetId = context.DetailTargetId;
                state.CurrentTemplateId = templateId;
                state.Scroll = Vector2.zero;
            }

            long lifecycleTick = Find.TickManager?.TicksGame ?? context.CurrentGameTick;
            int currentMapId = context.CurrentMap?.uniqueID ?? -1;
            if (!context.UseLifecyclePreviewOverride && (state.CachedLifecycle == null || state.CachedLifecycleTargetId != context.DetailTargetId
                || lifecycleTick - state.LastLifecycleRefreshTick >= 60L || state.LastLifecycleMapId != currentMapId))
            {
                state.CachedLifecycle = HistoricalDetailLifecycleResolver.Resolve(context);
                state.CachedLifecycleTargetId = context.DetailTargetId;
                state.LastLifecycleRefreshTick = lifecycleTick;
                state.LastLifecycleMapId = currentMapId;
            }
            if (!context.UseLifecyclePreviewOverride) context.Lifecycle = state.CachedLifecycle;
            context.NavigateToSection = sectionId => RequestSectionNavigation(state, sectionId);
            ApplyRecommendedLayout(context, template, state);
            context.CanNavigateToSection = sectionId =>
            {
                HistoricalDetailSectionConfig candidate = template.sections?.FirstOrDefault(section => section?.sectionId == sectionId);
                IHistoricalDetailSectionRenderer candidateRenderer = candidate == null ? null : HistoricalDetailSectionRegistry.Get(candidate.sectionType);
                return candidate != null && Visible(candidate.visibilityMode, context)
                    && HistoricalDetailLayoutPolicy.IsVisible(candidate, context)
                    && candidateRenderer != null && candidateRenderer.CanRender(context, candidate);
            };
            if (!state.PendingNavigationSectionId.NullOrEmpty())
            {
                HistoricalDetailSectionConfig targetConfig = template.sections?.FirstOrDefault(section => section?.sectionId == state.PendingNavigationSectionId);
                if (targetConfig != null)
                {
                    string targetKey = StateKey(context, template, targetConfig);
                    if (!state.ManualOverrides.Contains(targetKey)) state.Expanded[targetKey] = true;
                }
            }

            List<SectionLayout> layouts;
            try { layouts = BuildLayouts(rect.width - 18f, context, template, state); }
            catch (Exception exception)
            {
                HistoricalDetailSectionRegistry.LogOnce("layout-error:" + templateId,
                    "[RimHistory] HED layout failed for '" + templateId + "': " + exception);
                return false;
            }
            if (layouts.Count == 0) return false;
            if (!state.PendingNavigationSectionId.NullOrEmpty())
            {
                SectionLayout target = layouts.FirstOrDefault(layout => layout.Config.sectionId == state.PendingNavigationSectionId);
                if (target != null)
                {
                    float yBeforeTarget = 42f;
                    foreach (SectionLayout layout in layouts)
                    {
                        if (layout == target) break;
                        yBeforeTarget += layout.Height + SectionSpacing;
                    }
                    state.Scroll.y = Mathf.Clamp(yBeforeTarget, 0f, Mathf.Max(0f, layouts.Sum(layout => layout.Height)
                        + Mathf.Max(0, layouts.Count - 1) * SectionSpacing - rect.height));
                }
                state.PendingNavigationSectionId = null;
            }
            float totalHeight = 42f + layouts.Sum(layout => layout.Height) + Mathf.Max(0, layouts.Count - 1) * SectionSpacing;
            float contentWidth = Mathf.Max(1f, rect.width - 18f);
            Rect view = new Rect(0f, 0f, contentWidth, Mathf.Max(rect.height, totalHeight));
            GameFont previousFont = Text.Font;
            TextAnchor previousAnchor = Text.Anchor;
            Color previousColor = GUI.color;
            bool previousEnabled = GUI.enabled;
            Widgets.BeginScrollView(rect, ref state.Scroll, view);
            float y = 0f;
            try
            {
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(0f, y, Mathf.Max(1f, contentWidth - 148f), 36f), context.HistoricalEventDef?.label ?? context.DetailTargetId);
                if (Widgets.ButtonText(new Rect(Mathf.Max(0f, contentWidth - 142f), y + 2f, 140f, 28f), "恢复推荐布局"))
                    RestoreRecommendedLayout(context, template, state);
                Text.Font = GameFont.Small;
                y += 42f;
                for (int sectionIndex = 0; sectionIndex < layouts.Count; sectionIndex++)
                {
                    SectionLayout layout = layouts[sectionIndex];
                    try
                    {
                        HistoricalDetailSectionConfig config = layout.Config;
                        bool expanded = IsExpanded(context, template, config, state);
                        if (config.showHeader)
                        {
                            Rect header = new Rect(0f, y, contentWidth, HeaderHeight);
                            if (config.collapsible)
                            {
                                string arrow = expanded ? "▼ " : "▶ ";
                                if (Widgets.ButtonText(header, arrow + HistoricalDetailSectionRegistry.Resolve(config.titleKey)))
                                {
                                    state.Expanded[StateKey(context, template, config)] = !expanded;
                                    state.ManualOverrides.Add(StateKey(context, template, config));
                                    expanded = !expanded;
                                }
                            }
                            else
                            {
                                Text.Font = GameFont.Small;
                                Text.Anchor = TextAnchor.MiddleLeft;
                                Widgets.Label(header.ContractedBy(HeaderPadding), HistoricalDetailSectionRegistry.Resolve(config.titleKey));
                                Text.Anchor = TextAnchor.UpperLeft;
                            }
                            y += HeaderHeight;
                        }
                        if (expanded && layout.ContentHeight > 0f)
                        {
                            Rect body = new Rect(ContentPadding, y, contentWidth - ContentPadding * 2f, layout.ContentHeight);
                            layout.Renderer.DrawContent(body, context, config);
                            y += layout.ContentHeight;
                        }
                    }
                    catch (Exception exception)
                    {
                        HistoricalDetailSectionRegistry.LogOnce("draw-error:" + templateId + ":" + layout.Config.sectionId,
                            "[RimHistory] HED section '" + layout.Config.sectionId + "' failed: " + exception);
                        y += Mathf.Max(0f, layout.Height - (layout.Config.showHeader ? HeaderHeight : 0f));
                    }
                    if (sectionIndex + 1 < layouts.Count) y += SectionSpacing;
                }
            }
            finally
            {
                Widgets.EndScrollView();
                Text.Anchor = previousAnchor;
                Text.Font = previousFont;
                GUI.color = previousColor;
                GUI.enabled = previousEnabled;
            }
            LogLayoutOnce(template, context, contentWidth, layouts, totalHeight);
            return true;
        }

        public static bool ValidateTemplate(HistoricalDetailTemplateDef template, out string reason)
        {
            reason = null;
            if (template == null) { reason = "definition is missing"; return false; }
            if (template.sections == null || template.sections.Count == 0) { reason = "no sections configured"; return false; }
            foreach (HistoricalDetailSectionConfig config in template.sections)
            {
                if (config == null || config.sectionId.NullOrEmpty()) { reason = "sectionId is missing"; return false; }
                if (!config.showHeader && config.collapsible) { reason = "section '" + config.sectionId + "' is collapsible but has no header"; return false; }
                if (HistoricalDetailSectionRegistry.Get(config.sectionType) == null)
                {
                    HistoricalDetailSectionRegistry.LogOnce("unknown-section:" + config.sectionType,
                        "[RimHistory] Unknown historical detail section type '" + config.sectionType + "' will be skipped.");
                    continue;
                }
                if (!(new[] { "Always", "OnSiteEventOnly", "NarrativeEventOnly", "HistoricalMapAvailable",
                    "HasSubQuests", "DataAvailable", "EventCompleted" }).Contains(config.visibilityMode ?? "Always"))
                {
                    reason = "unknown visibility mode '" + config.visibilityMode + "'";
                    return false;
                }
                if (config.sectionType == "StaticText" && config.textKey.NullOrEmpty())
                {
                    reason = "StaticText section '" + config.sectionId + "' has no textKey";
                    return false;
                }
                if (config.sectionType == "ActionButtons" && !(config.actions?.Any(action => action != null) == true))
                {
                    reason = "ActionButtons section '" + config.sectionId + "' has no actions";
                    return false;
                }
                if (config.sectionType == "ActionButtons")
                {
                    HistoricalDetailActionConfig invalidAction = config.actions?.FirstOrDefault(action => action != null
                        && action.actionId != "world_map" && action.actionId != "return_parent"
                        && action.actionId != "housing_zone" && action.actionId != "historical_zone"
                        && action.actionId != "building_plan" && action.actionId != "locate_missing_blueprint"
                        && action.actionId != "private_conversation");
                    if (invalidAction != null)
                    {
                        reason = "unknown actionId '" + invalidAction.actionId + "'";
                        return false;
                    }
                    HistoricalDetailActionConfig missingPlan = config.actions?.FirstOrDefault(action => action?.actionId == "building_plan"
                        && DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(action.planDefName) == null);
                    if (missingPlan != null)
                    {
                        reason = "building plan action references unknown planDefName '" + missingPlan.planDefName + "'";
                        return false;
                    }
                }
            }
            return true;
        }

        private static List<SectionLayout> BuildLayouts(float width, HistoricalDetailContext context,
            HistoricalDetailTemplateDef template, HistoricalDetailUIState state)
        {
            List<SectionLayout> result = new List<SectionLayout>();
            foreach (HistoricalDetailSectionConfig config in template.sections)
            {
                if (!Visible(config.visibilityMode, context) || !HistoricalDetailLayoutPolicy.IsVisible(config, context)) continue;
                IHistoricalDetailSectionRenderer renderer = HistoricalDetailSectionRegistry.Get(config.sectionType);
                if (renderer == null)
                {
                    HistoricalDetailSectionRegistry.LogOnce("unknown-section:" + config.sectionType,
                        "[RimHistory] Skipping unknown historical detail section type '" + config.sectionType + "'.");
                    continue;
                }
                try
                {
                    if (!renderer.CanRender(context, config)) continue;
                    bool expanded = IsExpanded(context, template, config, state);
                    float bodyHeight = expanded ? renderer.GetContentHeight(Mathf.Max(1f, width - ContentPadding * 2f), context, config) : 0f;
                    float height = (config.showHeader ? HeaderHeight : 0f) + bodyHeight;
                    result.Add(new SectionLayout { Config = config, Renderer = renderer, Height = height, ContentHeight = bodyHeight });
                }
                catch (Exception exception)
                {
                    HistoricalDetailSectionRegistry.LogOnce("layout-section-error:" + template.templateId + ":" + config.sectionId,
                        "[RimHistory] Skipping HED section '" + config.sectionId + "' after a layout error: " + exception);
                }
            }
            return result;
        }

        private static bool Visible(string mode, HistoricalDetailContext context)
        {
            switch (mode ?? "Always")
            {
                case "Always": return true;
                case "OnSiteEventOnly": return context.IsOnSiteEvent;
                case "NarrativeEventOnly": return context.IsNarrativeOnly;
                case "HistoricalMapAvailable": return context.HasHistoricalMap;
                case "HasSubQuests": return context.HasSubQuests;
                case "EventCompleted": return context.IsEventCompleted;
                case "DataAvailable": return context.DataStatus == HistoricalDetailDataStatus.Available;
                default:
                    HistoricalDetailSectionRegistry.LogOnce("visibility:" + mode,
                        "[RimHistory] Unknown historical detail visibility mode '" + mode + "'.");
                    return false;
            }
        }

        private static bool IsExpanded(HistoricalDetailContext context, HistoricalDetailTemplateDef template,
            HistoricalDetailSectionConfig config, HistoricalDetailUIState state)
        {
            // Non-collapsible sections are always displayed. Older UI state may still
            // contain a collapsed value from when this section was collapsible.
            if (config == null || !config.collapsible) return true;
            string key = StateKey(context, template, config);
            if (!state.Expanded.TryGetValue(key, out bool expanded))
            {
                expanded = config.defaultExpanded;
                state.Expanded[key] = expanded;
            }
            return expanded;
        }

        public static void RestoreRecommendedLayout(HistoricalDetailContext context, HistoricalDetailTemplateDef template,
            HistoricalDetailUIState state)
        {
            if (context == null || template == null || state == null) return;
            foreach (HistoricalDetailSectionConfig config in template.sections ?? new List<HistoricalDetailSectionConfig>())
            {
                string key = StateKey(context, template, config);
                state.ManualOverrides.Remove(key);
                state.Expanded[key] = HistoricalDetailLayoutPolicy.RecommendedExpanded(config, context);
            }
            state.AppliedLayoutSignatures[context.DetailTargetId + "|" + template.templateId] =
                HistoricalDetailLayoutPolicy.Signature(context);
        }

        private static void ApplyRecommendedLayout(HistoricalDetailContext context, HistoricalDetailTemplateDef template,
            HistoricalDetailUIState state)
        {
            string targetKey = context.DetailTargetId + "|" + template.templateId;
            string signature = HistoricalDetailLayoutPolicy.Signature(context);
            if (state.AppliedLayoutSignatures.TryGetValue(targetKey, out string previous) && previous == signature) return;
            foreach (HistoricalDetailSectionConfig config in template.sections ?? new List<HistoricalDetailSectionConfig>())
            {
                string key = StateKey(context, template, config);
                if (state.ManualOverrides.Contains(key)) continue;
                state.Expanded[key] = HistoricalDetailLayoutPolicy.RecommendedExpanded(config, context);
            }
            state.AppliedLayoutSignatures[targetKey] = signature;
        }

        private static void RequestSectionNavigation(HistoricalDetailUIState state, string sectionId)
        {
            if (state != null && !sectionId.NullOrEmpty()) state.PendingNavigationSectionId = sectionId;
        }

        private static string StateKey(HistoricalDetailContext context, HistoricalDetailTemplateDef template,
            HistoricalDetailSectionConfig config) => context.DetailTargetId + "|" + template.templateId + "|" + config.sectionId;

        private static void LogLayoutOnce(HistoricalDetailTemplateDef template, HistoricalDetailContext context,
            float width, List<SectionLayout> layouts, float totalHeight)
        {
            HistoricalDetailSectionRegistry.LogOnce("layout:" + template.templateId + ":" + context.DetailTargetId,
                "[RimHistory] HED layout template=" + template.templateId + ", target=" + context.DetailTargetId
                + ", width=" + width.ToString("0") + ", totalHeight=" + totalHeight.ToString("0")
                + ", visible=" + layouts.Count + ", expanded=" + layouts.Count(layout => layout.Height > HeaderHeight));
        }

        private sealed class SectionLayout
        {
            public HistoricalDetailSectionConfig Config;
            public IHistoricalDetailSectionRenderer Renderer;
            public float Height;
            public float ContentHeight;
        }
    }

    public sealed class HistoricalDetailTemplatePreviewWindow : Window
    {
        private readonly HistoricalEventInstance instance;
        private readonly string templateId;
        private readonly HistoricalDetailUIState state = new HistoricalDetailUIState();
        private readonly HistoricalDetailLifecycleSnapshot lifecycleOverride;

        public HistoricalDetailTemplatePreviewWindow(HistoricalEventInstance instance, string templateId,
            HistoricalDetailLifecycleSnapshot lifecycleOverride = null)
        {
            this.instance = instance;
            this.templateId = templateId;
            this.lifecycleOverride = lifecycleOverride;
            draggable = true;
            resizeable = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            forcePause = false;
            windowRect = new Rect(180f, 100f, 850f, 650f);
        }

        public override Vector2 InitialSize => new Vector2(850f, 650f);

        public override void DoWindowContents(Rect inRect)
        {
            Widgets.Label(new Rect(0f, 0f, inRect.width, 26f), "HED Debug 预览 · " + (instance?.Definition?.label ?? "无事件"));
            Rect detail = new Rect(0f, 30f, inRect.width, Mathf.Max(100f, inRect.height - 32f));
            HistoricalDetailContext context = HistoricalDetailContext.ForEvent(instance);
            if (lifecycleOverride != null)
            {
                context.Lifecycle = lifecycleOverride;
                context.UseLifecyclePreviewOverride = true;
            }
            HistoricalDetailTemplateRenderer.TryDraw(detail, context, templateId, state);
        }
    }

    public static class HistoricalDetailTemplateDebugActions
    {
        public const string TestTemplateId = "HED_TestTemplate";

        [DebugAction("RimHistory", "Validate historical detail templates")]
        public static void ValidateTemplates()
        {
            int valid = 0;
            int invalid = 0;
            foreach (HistoricalDetailTemplateDef template in DefDatabase<HistoricalDetailTemplateDef>.AllDefsListForReading)
            {
                if (HistoricalDetailTemplateRenderer.ValidateTemplate(template, out string reason)) valid++;
                else { invalid++; Log.Warning("[RimHistory] Invalid HED template '" + template.defName + "': " + reason); }
            }
            Log.Message("[RimHistory] HED templates validated. valid=" + valid + ", invalid=" + invalid);
        }

        [DebugAction("RimHistory", "Validate all historical detail bindings")]
        public static void ValidateAllHistoricalDetailBindings()
        {
            int checkedBindings = 0;
            int invalid = 0;
            Action<string, string> validate = (owner, templateId) =>
            {
                if (templateId.NullOrEmpty()) return;
                checkedBindings++;
                HistoricalDetailTemplateDef template = DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(templateId);
                if (!HistoricalDetailTemplateRenderer.ValidateTemplate(template, out string reason))
                {
                    invalid++;
                    Log.Warning("[RimHistory][HED] Invalid detail binding " + owner + " -> " + templateId + ": " + reason);
                }
            };
            foreach (HistoricalEventDef def in DefDatabase<HistoricalEventDef>.AllDefsListForReading)
            {
                validate("event " + def.defName, def.detailTemplateId);
                validate("relief " + def.defName, def.humanitarianReliefDef?.detailTemplateId);
                validate("burial " + def.defName, def.humanitarianBurialDef?.detailTemplateId);
            }
            foreach (HistoricalCeremonialBurialDef def in DefDatabase<HistoricalCeremonialBurialDef>.AllDefsListForReading)
                validate("person task " + def.defName, def.detailTemplateId);
            foreach (HistoricalVillageHousingSubQuestDef def in DefDatabase<HistoricalVillageHousingSubQuestDef>.AllDefsListForReading)
                validate("village task " + def.defName, def.detailTemplateId);
            Log.Message("[RimHistory][HED] Detail bindings validated. checked=" + checkedBindings + ", invalid=" + invalid);
        }

        [DebugAction("RimHistory", "Validate Zheng accession HED bindings")]
        public static void ValidateZhengAccessionBindings()
        {
            const string eventId = "HE_ZhengWuGongAccession";
            HistoricalEventDef eventDef = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(eventId);
            HistoricalDetailTemplateDef template = eventDef?.detailTemplateId.NullOrEmpty() == false
                ? DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(eventDef.detailTemplateId) : null;
            HistoricalVillageHousingSubQuestDef housing = DefDatabase<HistoricalVillageHousingSubQuestDef>.GetNamedSilentFail(
                "ZW_Accession_VillageHousing");
            HistoricalDetailTemplateDef housingTemplate = housing?.detailTemplateId.NullOrEmpty() == false
                ? DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(housing.detailTemplateId) : null;
            HistoricalPreparationDisplayDef preparation = DefDatabase<HistoricalPreparationDisplayDef>.AllDefsListForReading
                .FirstOrDefault(def => def?.eventId == eventId);
            HistoricalAchievementPresentationDef achievements = DefDatabase<HistoricalAchievementPresentationDef>.AllDefsListForReading
                .FirstOrDefault(def => def?.eventId == eventId);
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?
                .FirstOrDefault(item => item?.eventId == eventId);
            HistoricalDetailContext context = HistoricalDetailContext.ForEvent(instance);
            HistoricalAccessionSceneDef scene = eventDef?.milestoneSceneDefName.NullOrEmpty() == false
                ? DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(eventDef.milestoneSceneDefName) : null;
            bool mainValid = HistoricalDetailTemplateRenderer.ValidateTemplate(template, out string mainError);
            bool housingValid = HistoricalDetailTemplateRenderer.ValidateTemplate(housingTemplate, out string housingError);
            string markers = scene == null ? "scene=missing" : string.Join(", ", new[]
            {
                scene.eventAreaMarkerId, scene.observationAreaMarkerId, scene.mainPositionMarkerId,
                scene.hostPositionMarkerId, scene.officialPositionsMarkerId, scene.guardPositionsMarkerId,
                scene.crowdAreaMarkerId, scene.entrancePositionMarkerId, scene.exitPositionMarkerId,
                scene.assemblyPositionMarkerId, "zw_accession_seating_area", "zw_accession_feast_area",
                "zw_accession_feast_food_area", "zw_village_food_supply_area"
            }.Where(id => !id.NullOrEmpty()).Distinct());
            Log.Message("[RimHistory][HED-009] event=" + (eventDef?.defName ?? "missing")
                + ", mainTemplate=" + (template?.templateId ?? "missing") + ", mainValid=" + mainValid
                + (mainValid ? string.Empty : ", mainError=" + mainError)
                + ", housing=" + (housing?.defName ?? "missing") + ", target=" + (housing?.targetPopulation.ToString() ?? "n/a")
                + ", roomArea=" + (housing?.minimumRoomArea.ToString() ?? "n/a")
                + ", housingTemplate=" + (housingTemplate?.templateId ?? "missing") + ", housingValid=" + housingValid
                + (housingValid ? string.Empty : ", housingError=" + housingError)
                + ", witnessRadius=" + (scene?.witnessRadius.ToString() ?? "n/a")
                + ", guide=" + (DefDatabase<HistoricalEventGuideDef>.AllDefsListForReading.Any(def => def?.eventId == eventId))
                + ", preparationGroups=" + (preparation == null ? "missing" : string.Join(",", preparation.groups.Where(group => group != null).Select(group => group.id)))
                + ", achievements=" + (achievements?.achievements?.Count.ToString() ?? "missing")
                + ", mapLoaded=" + context.HasHistoricalMap + ", markers=" + markers);
        }

        [DebugAction("RimHistory", "Print registered historical detail sections")]
        public static void PrintRegisteredSections() =>
            Log.Message("[RimHistory] Registered HED section types: " + string.Join(", ", HistoricalDetailSectionRegistry.RegisteredTypes));

        [DebugAction("RimHistory", "Print HED sample event context")]
        public static void PrintSelectedContext()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault();
            HistoricalDetailContext context = HistoricalDetailContext.ForEvent(instance);
            Log.Message("[RimHistory] HED context target=" + context.DetailTargetId + ", targetType=" + context.DetailTargetType
                + ", def=" + context.HistoricalEventDefId + ", instance=" + context.HistoricalEventInstanceId
                + ", tile=" + (context.HistoricalTile.Valid ? context.HistoricalTile.ToString() : "none")
                + ", map=" + context.HasHistoricalMap + ", narrative=" + context.IsNarrativeOnly
                + ", occurred=" + context.HasEventOccurred + ", completed=" + context.IsEventCompleted
                + ", subquests=" + context.HasSubQuests);
        }

        [DebugAction("RimHistory", "Print HED test template layout")]
        public static void PrintTestLayout()
        {
            HistoricalDetailTemplateDef template = DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(TestTemplateId);
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?
                .FirstOrDefault(item => item?.eventId == "HE_ZhengWuGongAccession");
            HistoricalDetailContext context = HistoricalDetailContext.ForEvent(instance);
            if (!HistoricalDetailTemplateRenderer.ValidateTemplate(template, out string reason))
            {
                Log.Warning("[RimHistory] HED layout unavailable: " + reason);
                return;
            }
            Log.Message("[RimHistory] HED layout template=" + template.templateId + ", target=" + context.DetailTargetId
                + ", sectionCount=" + template.sections.Count + ", legacyFallback=" + template.useLegacyFallback
                + ", sections=" + string.Join(" | ", template.sections.Select(section => section.sectionId + ":"
                    + section.sectionType + ", visible=" + (section.visibilityMode ?? "Always")
                    + ", defaultExpanded=" + section.defaultExpanded)));
        }

        [DebugAction("RimHistory", "Preview HED narrative event template")]
        public static void PreviewNarrativeTemplate()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?
                .FirstOrDefault(item => item?.eventId == "HE_ZhouPingWangProclaimed");
            if (instance == null)
            {
                Log.Warning("[RimHistory] HED narrative preview needs the Zhou Ping Wang proclamation event in the current scenario.");
                return;
            }
            Find.WindowStack.Add(new HistoricalDetailTemplatePreviewWindow(instance, "HED_NarrativeTestTemplate"));
        }

        [DebugAction("RimHistory", "Print historical event overview data")]
        public static void PrintOverviewData()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault();
            HistoricalDetailContext context = HistoricalDetailContext.ForEvent(instance);
            HistoricalEventOverviewData data = HistoricalEventOverviewDataProvider.Build(context);
            if (data == null) { Log.Warning("[RimHistory] Overview data is unavailable for the sample event."); return; }
            Log.Message("[RimHistory] HED overview def=" + context.HistoricalEventDefId
                + ", instance=" + context.HistoricalEventInstanceId
                + ", rawState=" + data.RawEventState + ", rawWitness=" + data.RawWitnessState
                + ", rawExecution=" + data.RawExecutionMode + ", displayPhase=" + data.DisplayPhase
                + ", phaseText=" + data.PhaseText + ", witnessText=" + (data.WitnessStatusText ?? "hidden")
                + ", scheduledTick=" + data.ScheduledOccurrenceTick + ", actualStartTick=" + data.ActualOccurrenceTick
                + ", currentTick=" + data.CurrentGameTick + ", countdown=" + (data.CountdownText ?? "hidden")
                + ", location=" + (data.LocationText ?? "hidden") + ", participation=" + data.ParticipationTypeText
                + ", map=" + context.HasHistoricalMap + ", worldTileValid=" + context.HistoricalTile.Valid
                + ", worldMapAction=" + data.ShowWorldMapAction + ", availability=" + data.DataAvailability);
        }

        [DebugAction("RimHistory", "Print historical detail lifecycle and participation")]
        public static void PrintLifecycle()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault();
            HistoricalDetailContext context = HistoricalDetailContext.ForEvent(instance);
            HistoricalDetailLifecycleSnapshot data = HistoricalDetailLifecycleResolver.Resolve(context);
            Log.Message("[RimHistory] HED lifecycle target=" + context.DetailTargetId + ", phase=" + data.Phase
                + ", participation=" + data.Participation + ", followUp=" + data.FollowUp
                + ", remainingTicks=" + data.RemainingGameTicks + ", scenePhase=" + data.ScenePhase
                + ", readinessAvailable=" + data.ReadinessAvailable + ", readiness='" + data.Readiness
                + "', historicalMapAvailable=" + context.HasHistoricalMap + ", playerOnMap="
                + (data.Participation == HistoricalDetailParticipationState.OnSite));
        }

        [DebugAction("RimHistory", "Print historical detail layout recommendations")]
        public static void PrintLayoutRecommendations()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault();
            HistoricalDetailContext context = HistoricalDetailContext.ForEvent(instance);
            context.Lifecycle = HistoricalDetailLifecycleResolver.Resolve(context);
            HistoricalDetailTemplateDef template = DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(TestTemplateId);
            if (template == null) { Log.Warning("[RimHistory] HED test template is unavailable."); return; }
            List<string> visible = new List<string>();
            List<string> expanded = new List<string>();
            foreach (HistoricalDetailSectionConfig section in template.sections ?? new List<HistoricalDetailSectionConfig>())
            {
                if (!HistoricalDetailLayoutPolicy.IsVisible(section, context)) continue;
                IHistoricalDetailSectionRenderer renderer = HistoricalDetailSectionRegistry.Get(section.sectionType);
                if (renderer == null || !renderer.CanRender(context, section)) continue;
                visible.Add(section.sectionId);
                if (HistoricalDetailLayoutPolicy.RecommendedExpanded(section, context)) expanded.Add(section.sectionId);
            }
            Log.Message("[RimHistory] HED layout target=" + context.DetailTargetId + ", phase=" + context.Lifecycle.Phase
                + ", visible=" + string.Join(",", visible) + ", recommendedExpanded=" + string.Join(",", expanded));
        }

        [DebugAction("RimHistory", "Preview HED test template")]
        public static void PreviewTestTemplate()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?
                .FirstOrDefault(item => item?.eventId == "HE_ZhengWuGongAccession");
            if (instance == null)
            {
                Log.Warning("[RimHistory] HED preview needs the Zheng Wugong accession event to exist in the current scenario.");
                return;
            }
            Find.WindowStack.Add(new HistoricalDetailTemplatePreviewWindow(instance, TestTemplateId));
        }

        [DebugAction("RimHistory", "Preview HED imminent layout")]
        public static void PreviewImminentLayout()
        {
            PreviewLifecycle(new HistoricalDetailLifecycleSnapshot
            {
                Phase = HistoricalDetailLifecyclePhase.Imminent,
                Participation = HistoricalDetailParticipationState.OnSite,
                FollowUp = HistoricalDetailFollowUpState.Available,
                RemainingGameTicks = 3L * HistoricalCalendar.TicksPerHour,
                Summary = "历史事件即将开始。请确认见证条件和最后的现场准备。",
                Readiness = "Debug 预览数据：目标地图上已有符合事件规则的玩家殖民者。"
            });
        }

        [DebugAction("RimHistory", "Preview HED completed layout")]
        public static void PreviewCompletedLayout()
        {
            PreviewLifecycle(new HistoricalDetailLifecycleSnapshot
            {
                Phase = HistoricalDetailLifecyclePhase.Completed,
                Participation = HistoricalDetailParticipationState.PreviouslyVisited,
                FollowUp = HistoricalDetailFollowUpState.Available,
                Summary = "历史事件已经结束，仍有可继续完成的后续事项。",
                Readiness = "Debug 预览数据：玩家已离开历史现场。"
            });
        }

        private static void PreviewLifecycle(HistoricalDetailLifecycleSnapshot snapshot)
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault();
            if (instance == null)
            {
                Log.Warning("[RimHistory] HED phase preview needs a historical event in the current scenario.");
                return;
            }
            Find.WindowStack.Add(new HistoricalDetailTemplatePreviewWindow(instance, TestTemplateId, snapshot));
        }
    }
}
