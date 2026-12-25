using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    internal sealed class HistoricalEventsQuestTabState
    {
        public bool MainlineSelected;
        public string Search = string.Empty;
        public string SelectedEventId;
        public Vector2 ListScroll;
        public Vector2 DetailScroll;
        public readonly HashSet<TabRecord> WrappedTabs = new HashSet<TabRecord>();
        public TabRecord MainlineTab;
    }

    /// <summary>Adds the historical mainline as a fourth native quest-window tab.</summary>
    [HarmonyPatch(typeof(MainTabWindow_Quests), "PreOpen")]
    internal static class HistoricalEventsQuestTabsPatch
    {
        private static readonly ConditionalWeakTable<MainTabWindow_Quests, HistoricalEventsQuestTabState> States =
            new ConditionalWeakTable<MainTabWindow_Quests, HistoricalEventsQuestTabState>();

        internal static HistoricalEventsQuestTabState StateFor(MainTabWindow_Quests window) =>
            States.GetValue(window, _ => new HistoricalEventsQuestTabState());

        private static void Postfix(MainTabWindow_Quests __instance, ref List<TabRecord> ___tabs)
        {
            if (___tabs == null) return;
            HistoricalEventsQuestTabState state = StateFor(__instance);
            if (state.MainlineTab != null) ___tabs.Remove(state.MainlineTab);

            foreach (TabRecord tab in ___tabs)
            {
                if (tab == null || !state.WrappedTabs.Add(tab)) continue;
                Action originalClick = tab.clickedAction;
                Func<bool> originalSelected = tab.selectedGetter;
                tab.clickedAction = () =>
                {
                    state.MainlineSelected = false;
                    originalClick?.Invoke();
                };
                tab.selectedGetter = () => !state.MainlineSelected
                    && (originalSelected != null ? originalSelected() : tab.selected);
            }

            state.MainlineTab = new TabRecord("主线",
                () => state.MainlineSelected = true, () => state.MainlineSelected);
            ___tabs.Add(state.MainlineTab);
        }
    }

    /// <summary>Draws the custom page after vanilla has rendered its tab bar.</summary>
    [HarmonyPatch(typeof(MainTabWindow_Quests), "DoWindowContents")]
    internal static class HistoricalEventsQuestTabContentsPatch
    {
        private static void Postfix(MainTabWindow_Quests __instance, Rect rect)
        {
            HistoricalEventsQuestTabState state = HistoricalEventsQuestTabsPatch.StateFor(__instance);
            if (state.MainlineSelected) DrawMainline(rect, state);
        }

        private static void DrawMainline(Rect inRect, HistoricalEventsQuestTabState state)
        {
            // Cover the vanilla quest controls first, including the lower-left button
            // area that sits outside the two custom panels. Keep the native tab strip
            // exposed and align the content panels directly below it.
            Rect content = new Rect(inRect.x - 2f, inRect.y + 34f,
                inRect.width + 4f, inRect.height - 30f);
            if (content.width < 240f || content.height < 120f) return;

            Rect cover = new Rect(inRect.x - 10f, content.y,
                inRect.width + 14f, content.height);
            Widgets.DrawBoxSolid(cover, new Color(0.08f, 0.09f, 0.10f, 1f));

            float leftWidth = Mathf.Clamp(content.width * 0.36f, 250f, content.width * 0.44f);
            Rect listRect = new Rect(content.x, content.y, leftWidth, content.height);
            Rect detailRect = new Rect(listRect.xMax + 24f, content.y,
                Mathf.Max(0f, content.xMax - listRect.xMax - 24f), content.height);
            Widgets.DrawMenuSection(listRect);
            Widgets.DrawMenuSection(detailRect);

            HistoricalEventManager manager = HistoricalEventManager.Current;
            List<HistoricalEventInstance> events = manager?.EventsForCurrentScenario?.ToList()
                ?? new List<HistoricalEventInstance>();
            DrawEventList(listRect.ContractedBy(8f), events, manager, state);
            DrawEventDetails(detailRect.ContractedBy(10f), events, manager, state);
        }

        private static void DrawEventList(Rect rect, List<HistoricalEventInstance> events,
            HistoricalEventManager manager, HistoricalEventsQuestTabState state)
        {
            Rect searchRect = new Rect(rect.x, rect.y, rect.width, 30f);
            state.Search = Widgets.TextField(searchRect, state.Search ?? string.Empty);
            Rect listRect = new Rect(rect.x, searchRect.yMax + 6f, rect.width,
                Mathf.Max(0f, rect.height - 36f));

            List<HistoricalEventInstance> filtered = events.Where(instance => MatchesSearch(instance, manager,
                state.Search)).ToList();
            if (filtered.All(instance => instance.eventId != state.SelectedEventId))
                state.SelectedEventId = filtered.FirstOrDefault()?.eventId;

            float rowHeight = 58f;
            Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, filtered.Count * rowHeight);
            Widgets.BeginScrollView(listRect, ref state.ListScroll, viewRect);
            for (int i = 0; i < filtered.Count; i++)
            {
                HistoricalEventInstance instance = filtered[i];
                HistoricalEventDef def = instance.Definition;
                if (def == null) continue;
                Rect row = new Rect(0f, i * rowHeight, viewRect.width, rowHeight - 2f);
                if (instance.eventId == state.SelectedEventId) Widgets.DrawOptionSelected(row);
                else Widgets.DrawHighlightIfMouseover(row);
                if (Widgets.ButtonInvisible(row)) state.SelectedEventId = instance.eventId;

                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(row.x + 6f, row.y + 4f, row.width - 12f, 24f), def.label);
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(row.x + 6f, row.y + 29f, row.width - 12f, 21f),
                    HistoricalCalendar.FormatDateTime(instance.scheduledTick));
            }
            Widgets.EndScrollView();
            if (filtered.Count == 0)
            {
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(listRect.x, listRect.y + 42f, listRect.width, 40f),
                    "没有找到匹配的历史事件。");
            }
            Text.Font = GameFont.Small;
        }

        private static void DrawEventDetails(Rect rect, List<HistoricalEventInstance> events,
            HistoricalEventManager manager, HistoricalEventsQuestTabState state)
        {
            HistoricalEventInstance instance = events.FirstOrDefault(item => item.eventId == state.SelectedEventId);
            HistoricalEventDef def = instance?.Definition;
            if (instance == null || def == null)
            {
                Widgets.Label(rect, "从左侧选择一项历史事件，查看详情。");
                return;
            }

            float width = rect.width - 18f;
            float y = 0f;
            Rect viewRect = new Rect(0f, 0f, width, Mathf.Max(rect.height, 1400f));
            Widgets.BeginScrollView(rect, ref state.DetailScroll, viewRect);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 34f), def.label);
            y += 38f;

            Text.Font = GameFont.Small;
            string description = def.description ?? string.Empty;
            float descriptionHeight = Mathf.Max(30f, Text.CalcHeight(description, width));
            Widgets.Label(new Rect(0f, y, width, descriptionHeight), description);
            y += descriptionHeight + 8f;

            string location = manager?.GetLocationLabel(instance) ?? def.locationId;
            DetailLine(rect, width, ref y, "历史日期", HistoricalCalendar.FormatDateTime(instance.scheduledTick));
            DetailLine(rect, width, ref y, "地点", location);
            if (instance.state == HistoricalEventState.Scheduled && manager != null)
                DetailLine(rect, width, ref y, "剩余时间", Countdown(manager.TicksUntil(instance)));
            DetailLine(rect, width, ref y, "事件状态", StatusLabel(instance));
            DetailLine(rect, width, ref y, "见证状态", WitnessLabel(instance.witnessStatus));
            DetailLine(rect, width, ref y, "执行模式", ExecutionLabel(instance.executionMode));

            if (def.eventType == "HistoricalBattle")
            {
                string eligibility = CurrentEligibilityText(instance, manager);
                float eligibilityHeight = Mathf.Max(30f, Text.CalcHeight(eligibility, width));
                Widgets.Label(new Rect(0f, y, width, eligibilityHeight),
                    "当前见证资格\n" + eligibility);
                y += eligibilityHeight + 8f;

                string witnessRequirement = "见证要求：事件开始时，目标 Tile 的局部地图内至少有一名活着的玩家殖民者。商队抵达但未进入地图、飞行中的逆重飞船不计入；已降落飞船及其他容器内的殖民者计入。不要求殖民者预先位于观察区。";
                float requirementHeight = Mathf.Max(42f, Text.CalcHeight(witnessRequirement, width));
                Widgets.Label(new Rect(0f, y, width, requirementHeight), witnessRequirement);
                y += requirementHeight + 8f;
            }

            if (manager != null && manager.TryGetTargetTile(instance, out PlanetTile tile))
            {
                if (Widgets.ButtonText(new Rect(0f, y, width, 32f), "在世界地图上查看"))
                    CameraJumper.TryJump(tile, CameraJumper.MovementMode.Pan);
                y += 40f;
            }

            if (instance.state == HistoricalEventState.Completed)
            {
                string outcome = def.outcomeDescription ?? string.Empty;
                float outcomeHeight = Mathf.Max(40f, Text.CalcHeight(outcome, width));
                Widgets.Label(new Rect(0f, y, width, outcomeHeight),
                    "既定历史结果\n" + outcome);
                y += outcomeHeight + 6f;
                string battleReport = manager?.GetBattleRecordText(instance);
                if (!battleReport.NullOrEmpty())
                {
                    float battleHeight = Mathf.Max(36f, Text.CalcHeight(battleReport, width));
                    Widgets.Label(new Rect(0f, y, width, battleHeight), battleReport);
                    y += battleHeight + 6f;
                }
                Widgets.Label(new Rect(0f, y, width, 36f),
                    "见证记录：" + WitnessLabel(instance.witnessStatus));
            }

            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private static void DetailLine(Rect parentRect, float width, ref float y, string label, string value)
        {
            float height = 25f;
            Widgets.Label(new Rect(0f, y, width, height), label + ": " + value);
            y += height + 2f;
        }

        private static string CurrentEligibilityText(HistoricalEventInstance instance,
            HistoricalEventManager manager)
        {
            if (instance.witnessEligibilityEvaluated)
                return instance.playerQualifiedAtStart ? "事件开始时已取得见证资格。"
                    : "事件开始时未取得见证资格。";
            bool present = manager != null && manager.HasLivingPlayerColonistOnTile(instance.targetTileId);
            return present ? "当前目标地图内有活着的殖民者；最终资格将在事件开始时判定。"
                : "当前目标地图内没有活着的殖民者；最终资格将在事件开始时判定。";
        }

        private static bool MatchesSearch(HistoricalEventInstance instance, HistoricalEventManager manager,
            string search)
        {
            if (search.NullOrEmpty()) return true;
            HistoricalEventDef def = instance.Definition;
            string haystack = (def?.label ?? string.Empty) + " " + instance.eventId + " "
                + (def?.description ?? string.Empty)
                + " " + (manager?.GetLocationLabel(instance) ?? string.Empty);
            return haystack.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private static string StatusLabel(HistoricalEventInstance instance)
        {
            if (instance.state == HistoricalEventState.Completed)
                return WitnessLabel(instance.witnessStatus);
            switch (instance.state)
            {
                case HistoricalEventState.Scheduled: return "等待发生";
                case HistoricalEventState.Active: return "进行中";
                case HistoricalEventState.Resolving: return "正在结算";
                case HistoricalEventState.Completed: return "已结束";
                default: return instance.state.ToString();
            }
        }

        private static string WitnessLabel(HistoricalWitnessStatus status)
        {
            switch (status)
            {
                case HistoricalWitnessStatus.Pending: return "尚未判定";
                case HistoricalWitnessStatus.Witnessed: return "完整见证";
                case HistoricalWitnessStatus.PartiallyWitnessed: return "部分见证";
                case HistoricalWitnessStatus.Missed: return "错过";
                case HistoricalWitnessStatus.NotApplicable: return "不适用";
                default: return status.ToString();
            }
        }

        private static string ExecutionLabel(HistoricalExecutionMode mode)
        {
            switch (mode)
            {
                case HistoricalExecutionMode.None: return "尚未执行";
                case HistoricalExecutionMode.LiveSimulation: return "现场演绎";
                case HistoricalExecutionMode.AbstractResolution: return "后台结算";
                default: return mode.ToString();
            }
        }

        private static string Countdown(long ticks)
        {
            int days = Mathf.CeilToInt(ticks / (float)HistoricalCalendar.TicksPerDay);
            return "还剩 " + days + " 天";
        }
    }

    /// <summary>Keep the native tabs interactive while hiding the vanilla quest list.</summary>
    [HarmonyPatch(typeof(MainTabWindow_Quests), "DoQuestsList")]
    internal static class HistoricalEventsQuestTabSuppressVanillaListPatch
    {
        private static bool Prefix(MainTabWindow_Quests __instance, Rect __0, List<TabRecord> ___tabs)
        {
            if (!HistoricalEventsQuestTabsPatch.StateFor(__instance).MainlineSelected) return true;

            // DoQuestsList normally draws the tabs above this section. Match its geometry
            // so switching back remains possible while the custom page is displayed.
            Rect tabArea = __0;
            tabArea.yMin += 32f;
            tabArea.yMax -= 28f;
            if (___tabs != null && ___tabs.Count > 0 && tabArea.height > 0f)
                TabDrawer.DrawTabs(tabArea, ___tabs, 200f);
            return false;
        }
    }

    /// <summary>Prevents the hidden vanilla quest details from drawing or handling input behind the mainline.</summary>
    [HarmonyPatch(typeof(MainTabWindow_Quests), "DoSelectedQuestInfo")]
    internal static class HistoricalEventsQuestTabSuppressVanillaDetailsPatch
    {
        private static bool Prefix(MainTabWindow_Quests __instance) =>
            !HistoricalEventsQuestTabsPatch.StateFor(__instance).MainlineSelected;
    }
}
