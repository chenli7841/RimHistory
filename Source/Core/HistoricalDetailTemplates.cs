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
        public string textKey;
        public string dataSourceKey;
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
        private readonly Dictionary<string, List<HistoricalDetailKeyValueItem>> keyValueSnapshots =
            new Dictionary<string, List<HistoricalDetailKeyValueItem>>();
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
        public int CurrentGameTick { get; private set; }
        public HistoricalDetailDataStatus DataStatus { get; private set; }
        public bool TryGetData(string dataSourceKey, out HistoricalDetailDataStatus status, out object value) =>
            HistoricalDetailDataRegistry.TryGet(dataSourceKey, this, out status, out value);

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
                HistoricalMap = Find.Maps?.FirstOrDefault(map => map != null && !map.Disposed && !map.IsPocketMap
                    && map.Tile.Valid && (int)map.Tile == instance?.targetTileId),
                HistoricalTile = ResolveTile(instance),
                IsNarrativeOnly = def?.IsNarrativePresentation == true,
                HasSubQuests = instance?.humanitarianRelief != null || instance?.historicalBurial != null
                    || HistoricalCeremonialBurialService.TasksFor(instance).Any()
                    || VillageHousingSubQuestService.ConfigurationFor(instance) != null,
                CurrentGameTick = Find.TickManager?.TicksGame ?? 0,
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
    }

    public interface IHistoricalDetailDataProvider
    {
        bool TryGet(string dataSourceKey, HistoricalDetailContext context, out HistoricalDetailDataStatus status, out object value);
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
                HistoricalEventManager manager = HistoricalEventManager.Current;
                List<HistoricalDetailKeyValueItem> items = new List<HistoricalDetailKeyValueItem>
                {
                    new HistoricalDetailKeyValueItem { label = "历史日期", value = HistoricalCalendar.FormatDateTime(instance.scheduledTick) },
                    new HistoricalDetailKeyValueItem { label = "事件地点", value = manager?.GetLocationLabel(instance) ?? context.HistoricalEventDef.locationLabel ?? context.HistoricalEventDef.locationId ?? "未知" }
                };
                if (instance.state == HistoricalEventState.Scheduled && manager != null)
                {
                    long ticks = Math.Max(0L, manager.TicksUntil(instance));
                    items.Add(new HistoricalDetailKeyValueItem { label = "剩余时间", value = "约 " + (int)Math.Ceiling(ticks / 60000d) + " 天" });
                }
                status = HistoricalDetailDataStatus.Available;
                value = items;
                return true;
            }
        }
    }

    public sealed class HistoricalDetailAction
    {
        public string ActionId;
        public string Label;
        public bool IsVisible = true;
        public bool IsEnabled = true;
        public string DisabledReason;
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

        private sealed class KeyValueRenderer : IHistoricalDetailSectionRenderer
        {
            public string SectionType => "KeyValue";
            public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
                config.keyValues?.Any(item => item != null) == true || config.dataSourceKey == "event_overview";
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
                (config.actions ?? new List<HistoricalDetailActionConfig>()).Count(action => action != null) * 34f;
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
                    if (clicked && resolved.IsEnabled) resolved.Execute?.Invoke();
                    y += 34f;
                }
            }
            private static HistoricalDetailAction ResolveAction(HistoricalDetailActionConfig config, HistoricalDetailContext context)
            {
                string id = config.actionId;
                if (id == "world_map")
                {
                    bool valid = context.HistoricalTile.Valid;
                    return new HistoricalDetailAction { ActionId = id, Label = Resolve(config.label.NullOrEmpty() ? "在世界地图上查看" : config.label),
                        IsEnabled = valid, DisabledReason = valid ? null : Resolve(config.disabledReason.NullOrEmpty() ? "没有可定位的历史地点。" : config.disabledReason),
                        Execute = valid ? (Action)(() => CameraJumper.TryJump(context.HistoricalTile, CameraJumper.MovementMode.Pan)) : null };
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
        public Vector2 Scroll;
        public string CurrentTargetId;
        public string CurrentTemplateId;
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

            List<SectionLayout> layouts;
            try { layouts = BuildLayouts(rect.width - 18f, context, template, state); }
            catch (Exception exception)
            {
                HistoricalDetailSectionRegistry.LogOnce("layout-error:" + templateId,
                    "[RimHistory] HED layout failed for '" + templateId + "': " + exception);
                return false;
            }
            if (layouts.Count == 0) return false;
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
                Widgets.Label(new Rect(0f, y, contentWidth, 36f), context.HistoricalEventDef?.label ?? context.DetailTargetId);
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
                    HistoricalDetailActionConfig invalidAction = config.actions?.FirstOrDefault(action => action != null && action.actionId != "world_map");
                    if (invalidAction != null)
                    {
                        reason = "unknown actionId '" + invalidAction.actionId + "'";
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
                if (!Visible(config.visibilityMode, context)) continue;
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
            string key = StateKey(context, template, config);
            if (!state.Expanded.TryGetValue(key, out bool expanded))
            {
                expanded = config.defaultExpanded;
                state.Expanded[key] = expanded;
            }
            return expanded;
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

        public HistoricalDetailTemplatePreviewWindow(HistoricalEventInstance instance, string templateId)
        {
            this.instance = instance;
            this.templateId = templateId;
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
            HistoricalDetailTemplateRenderer.TryDraw(detail, HistoricalDetailContext.ForEvent(instance), templateId, state);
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
    }
}
