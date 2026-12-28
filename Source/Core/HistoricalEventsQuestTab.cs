using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using RimHistory.Core.DynamicPopulation;

namespace RimHistory.Core
{
    internal sealed class HistoricalEventsQuestTabState
    {
        public bool MainlineSelected;
        public string SelectedEventId;
        public bool SelectedRelief;
        public bool SelectedBurial;
        public string SelectedCeremonialTaskId;
        public bool SelectedVillageHousing;
        public bool AccessionDialogueRecordsExpanded;
        public HistoricalDetailUIState DetailTemplateState = new HistoricalDetailUIState();
        public Game DetailStateGame;
        public Vector2 ListScroll;
        public Vector2 DetailScroll;
        public HistoricalReliefViewSnapshot ReliefSnapshot;
        public string ReliefSnapshotId;
        public int ReliefSnapshotTick = -1;
        public Vector2 ReliefPatientScroll;
        public string ReliefPatientFilter = string.Empty;
        public int ReliefStatusFilter;
        public int ReliefFactionFilter;
        public int ReliefTreatmentFilter = -1;
        public int BurialStatusFilter;
        public int BurialSideFilter;
        public readonly HashSet<TabRecord> WrappedTabs = new HashSet<TabRecord>();
        public TabRecord MainlineTab;
    }

    internal sealed class HistoricalQuestEntry
    {
        public HistoricalEventInstance Instance;
        public bool Relief;
        public bool Burial;
        public HistoricalCeremonialBurialTask CeremonialBurial;
        public bool VillageHousing;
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
            if (HistoricalGuideNavigation.TryConsumeSubQuest(out string subQuestEventId, out string subQuestId))
            {
                state.MainlineSelected = true;
                state.SelectedEventId = subQuestEventId;
                state.SelectedRelief = false;
                state.SelectedBurial = false;
                state.SelectedCeremonialTaskId = null;
                state.SelectedVillageHousing = DefDatabase<HistoricalVillageHousingSubQuestDef>.GetNamedSilentFail(subQuestId) != null;
            }
            if (state.MainlineSelected) DrawMainline(rect, state);
        }

        private static void DrawMainline(Rect inRect, HistoricalEventsQuestTabState state)
        {
            if (state.DetailStateGame != Current.Game)
            {
                state.DetailStateGame = Current.Game;
                state.DetailTemplateState = new HistoricalDetailUIState();
            }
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
            Rect archiveButton = new Rect(listRect.x + 8f, listRect.yMax - 38f,
                listRect.width - 16f, 30f);
            Rect eventList = new Rect(listRect.x, listRect.y, listRect.width,
                Mathf.Max(0f, listRect.height - 42f));
            DrawEventList(eventList.ContractedBy(8f), events, state);
            if (Widgets.ButtonText(archiveButton, "人道主义档案"))
                Find.WindowStack.Add(new Dialog_HumanitarianArchive());
            DrawEventDetails(detailRect.ContractedBy(10f), events, manager, state);
        }

        private static void DrawEventList(Rect rect, List<HistoricalEventInstance> events,
            HistoricalEventsQuestTabState state)
        {
            Rect listRect = rect;

            List<HistoricalQuestEntry> entries = new List<HistoricalQuestEntry>();
            foreach (HistoricalEventInstance instance in events)
            {
                entries.Add(new HistoricalQuestEntry { Instance = instance });
                if (instance?.humanitarianRelief != null
                    && instance.humanitarianRelief.initialEligiblePatients > 0)
                    entries.Add(new HistoricalQuestEntry { Instance = instance, Relief = true });
                if (instance?.historicalBurial != null)
                    entries.Add(new HistoricalQuestEntry { Instance = instance, Burial = true });
                foreach (HistoricalCeremonialBurialTask ceremonial in HistoricalCeremonialBurialService.TasksFor(instance))
                    if (ceremonial != null)
                        entries.Add(new HistoricalQuestEntry { Instance = instance, CeremonialBurial = ceremonial });
                if (VillageHousingSubQuestService.ConfigurationFor(instance) != null)
                    entries.Add(new HistoricalQuestEntry { Instance = instance, VillageHousing = true });
            }
            if (entries.All(entry => entry.Instance?.eventId != state.SelectedEventId
                || entry.Relief != state.SelectedRelief || entry.Burial != state.SelectedBurial
                || (entry.CeremonialBurial?.taskId ?? null) != state.SelectedCeremonialTaskId
                || entry.VillageHousing != state.SelectedVillageHousing))
            {
                state.SelectedEventId = entries.FirstOrDefault()?.Instance?.eventId;
                state.SelectedRelief = false;
                state.SelectedBurial = entries.FirstOrDefault()?.Burial ?? false;
                state.SelectedCeremonialTaskId = entries.FirstOrDefault()?.CeremonialBurial?.taskId;
                state.SelectedVillageHousing = false;
            }

            float rowHeight = 30f;
            Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, entries.Count * rowHeight);
            Widgets.BeginScrollView(listRect, ref state.ListScroll, viewRect);
            for (int i = 0; i < entries.Count; i++)
            {
                HistoricalQuestEntry entry = entries[i];
                HistoricalEventInstance instance = entry.Instance;
                HistoricalEventDef def = instance.Definition;
                if (def == null) continue;
                Rect row = new Rect(0f, i * rowHeight, viewRect.width, rowHeight - 2f);
                bool selected = instance.eventId == state.SelectedEventId && entry.Relief == state.SelectedRelief && entry.Burial == state.SelectedBurial
                    && entry.CeremonialBurial?.taskId == state.SelectedCeremonialTaskId
                    && entry.VillageHousing == state.SelectedVillageHousing;
                Widgets.DrawBoxSolid(row, EntryColor(entry));
                if (selected) Widgets.DrawBox(row, 1);
                else Widgets.DrawHighlightIfMouseover(row);
                if (Widgets.ButtonInvisible(row))
                {
                    state.SelectedEventId = instance.eventId;
                    state.SelectedRelief = entry.Relief;
                    state.SelectedBurial = entry.Burial;
                    state.SelectedCeremonialTaskId = entry.CeremonialBurial?.taskId;
                    state.SelectedVillageHousing = entry.VillageHousing;
                }

                Text.Font = GameFont.Small;
                string title = entry.CeremonialBurial != null
                    ? DefDatabase<HistoricalCeremonialBurialDef>.GetNamedSilentFail(entry.CeremonialBurial.defName)?.taskTitle ?? entry.CeremonialBurial.characterNameSnapshot + "的礼葬"
                    : entry.Burial ? instance.Definition?.humanitarianBurialDef?.taskLabel ?? "逝者的安息"
                    : entry.Relief ? instance.Definition?.humanitarianReliefDef?.taskLabel ?? "战火之后的仁慈"
                    : entry.VillageHousing ? "安居之所" : def.label;
                if (entry.VillageHousing)
                {
                    VillageHousingSubQuestRuntime housing = VillageHousingSubQuestService.ProjectFor(instance)?.HousingSubQuest;
                    title += housing?.Completed == true ? "：已完成"
                        : housing?.Status == VillageHousingSubQuestStatus.ClosedIncomplete ? "：已结束"
                        : housing == null ? (instance.state == HistoricalEventState.Completed ? "：未激活" : "：可选")
                        : "：" + housing.HousedVillagerCount + " / " + housing.TargetPopulation + "人已入住";
                }
                bool child = entry.Relief || entry.Burial || entry.CeremonialBurial != null || entry.VillageHousing;
                Widgets.Label(new Rect(row.x + (child ? 18f : 6f), row.y + 2f,
                    row.width - (child ? 24f : 12f), 24f), title);
            }
            Widgets.EndScrollView();
            if (entries.Count == 0)
            {
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(listRect.x + 8f, listRect.y + 8f, listRect.width - 16f, 40f),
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
            if (!state.SelectedCeremonialTaskId.NullOrEmpty())
            {
                HistoricalCeremonialBurialTask ceremonial = instance.ceremonialBurials?.FirstOrDefault(task => task?.taskId == state.SelectedCeremonialTaskId);
                string templateId = DefDatabase<HistoricalCeremonialBurialDef>.GetNamedSilentFail(ceremonial?.defName)?.detailTemplateId;
                if (templateId.NullOrEmpty()) templateId = "HED_HistoricalSubQuestDefault";
                if (ceremonial != null && TryDrawSubQuestTemplate(rect, instance, ceremonial, ceremonial.taskId, templateId, state)) return;
                if (ceremonial != null) { DrawCeremonialBurialDetails(rect, instance, ceremonial, state); return; }
            }
            if (state.SelectedVillageHousing)
            {
                string templateId = VillageHousingSubQuestService.ConfigurationFor(instance)?.detailTemplateId;
                object housingTask = (object)VillageHousingSubQuestService.ProjectFor(instance)?.HousingSubQuest
                    ?? VillageHousingSubQuestService.ConfigurationFor(instance);
                if (TryDrawSubQuestTemplate(rect, instance, housingTask,
                    "village_housing", templateId, state)) return;
                DrawVillageHousingDetails(rect, instance, state);
                return;
            }
            if (state.SelectedBurial && instance.historicalBurial != null)
            {
                if (TryDrawSubQuestTemplate(rect, instance, instance.historicalBurial,
                    "historical_burial", def.humanitarianBurialDef?.detailTemplateId, state)) return;
                DrawBurialDetails(rect, instance, state);
                return;
            }
            if (state.SelectedRelief && instance.humanitarianRelief != null)
            {
                if (TryDrawSubQuestTemplate(rect, instance, instance.humanitarianRelief,
                    "humanitarian_relief", def.humanitarianReliefDef?.detailTemplateId, state)) return;
                DrawReliefDetails(rect, instance, manager, state);
                return;
            }

            // Templates are opt-in per event. Events without a valid template keep
            // their established detail renderer and all of its existing controls.
            if (TryDrawTemplate(rect, HistoricalDetailContext.ForEvent(instance)
                .WithNavigation(stableId => OpenSubQuest(instance, stableId, state), null), def.detailTemplateId, state))
                return;

            float width = rect.width - 18f;
            float y = 0f;
            int dialogueCount = instance.eventId == HistoricalAccessionDialogueService.EventId
                ? instance.dialogueState?.records?.Count ?? 0 : 0;
            float subQuestSummaryHeight = HistoricalSubQuestDisplayRenderer.GetSummaryHeight(width,
                HistoricalSubQuestDisplayDataProvider.ForEvent(instance));
            float achievementSummaryHeight = HistoricalAchievementSummaryRenderer.GetContentHeight(width, instance);
            float contentHeight = 1400f + (state.AccessionDialogueRecordsExpanded ? dialogueCount * 58f : 0f)
                + subQuestSummaryHeight + achievementSummaryHeight;
            Rect viewRect = new Rect(0f, 0f, width, Mathf.Max(rect.height, contentHeight));
            Widgets.BeginScrollView(rect, ref state.DetailScroll, viewRect);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 34f), def.label);
            y += 38f;

            Text.Font = GameFont.Small;
            string description = def.IsNarrativePresentation && !string.IsNullOrWhiteSpace(def.notificationText)
                ? def.notificationText : def.description ?? string.Empty;
            float descriptionHeight = Mathf.Max(30f, Text.CalcHeight(description, width));
            Widgets.Label(new Rect(0f, y, width, descriptionHeight), description);
            y += descriptionHeight + 8f;
            if (def.IsNarrativePresentation && !string.IsNullOrWhiteSpace(def.outcomeDescription))
            {
                string outcome = "历史意义：" + def.outcomeDescription;
                float outcomeHeight = Mathf.Max(30f, Text.CalcHeight(outcome, width));
                Widgets.Label(new Rect(0f, y, width, outcomeHeight), outcome);
                y += outcomeHeight + 8f;
            }

            string location = manager?.GetLocationLabel(instance) ?? def.locationId;
            DetailLine(rect, width, ref y, "历史日期", HistoricalCalendar.FormatDateTime(instance.scheduledTick));
            DetailLine(rect, width, ref y, "地点", location);
            if (instance.state == HistoricalEventState.Scheduled && manager != null)
                DetailLine(rect, width, ref y, "剩余时间", Countdown(manager.TicksUntil(instance)));
            DetailLine(rect, width, ref y, "事件状态", def.IsNarrativePresentation
                ? NarrativeStatusLabel(instance) : StatusLabel(instance));
            if (def.IsNarrativePresentation)
            {
                string note = "此事件按历史时间自动记载，不要求玩家前往现场，也不构成现场见证。";
                float noteHeight = Mathf.Max(30f, Text.CalcHeight(note, width));
                Widgets.Label(new Rect(0f, y, width, noteHeight), note);
                y += noteHeight + 8f;
                HistoricalPoliticalStateWorldComponent political = Find.World?.GetComponent<HistoricalPoliticalStateWorldComponent>();
                string politicalSummary = political?.DescribeNation("Zhou");
                if (!string.IsNullOrWhiteSpace(politicalSummary))
                {
                    float summaryHeight = Mathf.Max(30f, Text.CalcHeight(politicalSummary, width));
                    Widgets.Label(new Rect(0f, y, width, summaryHeight), politicalSummary);
                    y += summaryHeight + 8f;
                }
            }
            else
            {
                DetailLine(rect, width, ref y, "见证状态", WitnessLabel(instance.witnessStatus));
                DetailLine(rect, width, ref y, "执行模式", ExecutionLabel(instance.executionMode));
            }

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
            else if (!string.IsNullOrWhiteSpace(def.milestoneSceneDefName))
            {
                string note = "你可以提前前往郑邑，为村民安居和即位仪式作准备。亲历资格在拥立发生时判定：届时至少一名未倒地的殖民者须位于观礼区内，或在仪式中心35格范围内。";
                float noteHeight = Mathf.Max(30f, Text.CalcHeight(note, width));
                Widgets.Label(new Rect(0f, y, width, noteHeight), note);
                y += noteHeight + 8f;
            }

            float preparationTop = y;
            if (HistoricalOnSitePreparationRenderer.TryConsumeScrollTarget(instance, width, out float preparationOffset))
                state.DetailScroll = new Vector2(state.DetailScroll.x, Mathf.Max(0f, preparationTop + preparationOffset - 24f));
            y = HistoricalOnSitePreparationRenderer.Draw(width, y, instance);
            y += 6f;
            y = HistoricalAchievementSummaryRenderer.Draw(width, y, instance);

            if (subQuestSummaryHeight > 0f)
            {
                y += 6f;
                HistoricalSubQuestDisplayRenderer.DrawSummary(new Rect(0f, y, width, subQuestSummaryHeight), instance,
                    stableId => OpenSubQuest(instance, stableId, state));
                y += subQuestSummaryHeight + 8f;
            }

            if (!def.IsNarrativePresentation && manager != null && manager.TryGetTargetTile(instance, out PlanetTile tile))
            {
                if (Widgets.ButtonText(new Rect(0f, y, width, 32f), "在世界地图上查看"))
                    CameraJumper.TryJump(tile, CameraJumper.MovementMode.Pan);
                y += 40f;
            }

            List<HistoricalMemorialLandmarkRecord> memorials = HistoricalMemorialLandmarkService.AllLandmarks
                .Where(record => record.relatedHistoricalEventIds.Contains(instance.eventId)).ToList();
            if (memorials.Count > 0)
            {
                Widgets.Label(new Rect(0f, y, width, 28f), "玩家留下的历史纪念"); y += 28f;
                foreach (HistoricalMemorialLandmarkRecord memorial in memorials)
                {
                    Widgets.Label(new Rect(0f, y, width * 0.55f, 30f), memorial.landmarkName + " · Tile " + memorial.worldTileId);
                    if (Widgets.ButtonText(new Rect(width * 0.57f, y, width * 0.42f, 28f), "查看陵寝档案"))
                        Find.WindowStack.Add(new Dialog_MessageBox(HistoricalMemorialLandmarkService.Describe(memorial.landmarkId)));
                    y += 32f;
                }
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
                y += 38f;
                if (instance.finalReport != null)
                {
                    HistoricalEventFinalReport report = instance.finalReport;
                    Widgets.Label(new Rect(0f, y, width, 30f), "庆典结果：金级 " + report.GoldCount
                        + " · 银级 " + report.SilverCount + " · 铜级 " + report.BronzeCount
                        + " · 未达成 " + report.NotAchievedCount + " · 无法评价 " + report.NotEvaluatedCount);
                    y += 32f;
                    if (Widgets.ButtonText(new Rect(0f, y, width, 32f), "查看历史报告"))
                        Find.WindowStack.Add(new Window_HistoricalEventFinalReport(report));
                    y += 38f;
                }
                if (instance.firstHandRecordUnlocked)
                {
                    Widgets.Label(new Rect(0f, y, width, 36f), "第一手历史记录：已解锁");
                    y += 38f;
                    string witnesses = (instance.historicalWitnesses ?? new List<Pawn>())
                        .Where(pawn => pawn != null)
                        .Select(pawn => pawn.LabelShortCap)
                        .Distinct().ToList().Count > 0
                            ? string.Join("、", (instance.historicalWitnesses ?? new List<Pawn>())
                                .Where(pawn => pawn != null).Select(pawn => pawn.LabelShortCap).Distinct())
                            : string.Empty;
                    if (!string.IsNullOrWhiteSpace(witnesses))
                        Widgets.Label(new Rect(0f, y, width, 48f), "亲历者：" + witnesses);
                }
            }

            if (instance.eventId == HistoricalAccessionDialogueService.EventId)
            {
                Widgets.DrawBox(new Rect(0f, y, width, 2f)); y += 8f;
                int count = instance.dialogueState?.records?.Count ?? 0;
                string label = (state.AccessionDialogueRecordsExpanded ? "收起" : "展开")
                    + "历史剧情记录（" + count + "）";
                if (Widgets.ButtonText(new Rect(0f, y, width, 30f), label))
                    state.AccessionDialogueRecordsExpanded = !state.AccessionDialogueRecordsExpanded;
                y += 34f;
                if (state.AccessionDialogueRecordsExpanded)
                {
                    Widgets.Label(new Rect(0f, y, width, 44f), count == 0
                        ? instance.state == HistoricalEventState.Completed
                            ? "此事件完成于现场对白记录功能加入之前，原始现场对白未保存；或本次现场未生成。"
                            : "尚无已记录的现场对白。未来对白不会提前显示。"
                        : "以下对白为依据历史背景创作的情境演绎，并非史书记载原文。已触发但关闭显示的对白会标记为未显示。");
                    y += 48f;
                    foreach (HistoricalDialogueRecord record in (instance.dialogueState?.records ?? new List<HistoricalDialogueRecord>())
                        .OrderBy(item => item.sequence))
                    {
                        string speaker = record.speakerDisplayName.NullOrEmpty() ? "未能确定发言者" : record.speakerDisplayName;
                        string phaseLabel = record.scenePhase < 0 ? "现场反馈" : record.scenePhase == 0 ? "臣属集结"
                            : record.scenePhase == 1 ? "王室之难后的郑国" : record.scenePhase == 2 ? "公子入场"
                            : record.scenePhase == 3 ? "正式即位" : record.scenePhase == 4 ? "郑国的将来"
                            : record.scenePhase == 5 ? "庆典结束" : record.scenePhase == 6 ? "即位宴席" : "现场记录";
                        string body = "【" + phaseLabel + "】 " + speaker + "：" + record.text
                            + (record.wasDisplayedOnMap ? string.Empty : "（已记录，未显示气泡：" + (record.notDisplayedReason ?? "未知") + "）");
                        float bodyHeight = Mathf.Max(28f, Text.CalcHeight(body, width - 8f));
                        Widgets.Label(new Rect(8f, y, width - 8f, bodyHeight), body);
                        y += bodyHeight + 4f;
                    }
                }
            }

            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private static bool TryDrawSubQuestTemplate(Rect rect, HistoricalEventInstance instance,
            object selectedSubQuest, string stableId, string templateId, HistoricalEventsQuestTabState state)
        {
            return !templateId.NullOrEmpty() && selectedSubQuest != null
                && TryDrawTemplate(rect, HistoricalDetailContext.ForEvent(instance, selectedSubQuest, stableId)
                    .WithNavigation(null, () => ReturnToParent(instance, state)), templateId, state);
        }

        private static void OpenSubQuest(HistoricalEventInstance instance, string stableId, HistoricalEventsQuestTabState state)
        {
            if (instance == null || state == null || stableId.NullOrEmpty()) return;
            state.SelectedEventId = instance.eventId;
            state.SelectedRelief = stableId == "humanitarian_relief";
            state.SelectedBurial = stableId == "historical_burial";
            state.SelectedVillageHousing = stableId == "village_housing";
            state.SelectedCeremonialTaskId = stableId.StartsWith("ceremonial:", StringComparison.Ordinal)
                ? stableId.Substring("ceremonial:".Length) : null;
            state.DetailScroll = Vector2.zero;
        }

        private static void ReturnToParent(HistoricalEventInstance instance, HistoricalEventsQuestTabState state)
        {
            if (instance == null || state == null) return;
            state.SelectedEventId = instance.eventId;
            state.SelectedRelief = false;
            state.SelectedBurial = false;
            state.SelectedCeremonialTaskId = null;
            state.SelectedVillageHousing = false;
            state.DetailScroll = Vector2.zero;
        }

        private static void DrawParentReturnButton(float width, ref float y, HistoricalEventInstance instance,
            HistoricalEventsQuestTabState state)
        {
            if (Widgets.ButtonText(new Rect(0f, y, width, 28f), "返回主任务")) ReturnToParent(instance, state);
            y += 32f;
        }

        private static bool TryDrawTemplate(Rect rect, HistoricalDetailContext context, string templateId,
            HistoricalEventsQuestTabState state)
        {
            if (templateId.NullOrEmpty()) return false;
            HistoricalDetailTemplateDef template = DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(templateId);
            bool rendered = HistoricalDetailTemplateRenderer.TryDraw(rect, context, templateId, state.DetailTemplateState);
            if (!rendered && template != null && !template.useLegacyFallback)
            {
                Widgets.Label(rect, "此历史事件详情模板暂时无法显示。");
                return true;
            }
            return rendered;
        }

        private static float DrawCeremonyPreparationDetails(float width, float y, HistoricalEventInstance instance)
        {
            HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements;
            HistoricalCeremonyPreparationDef definition = HistoricalCeremonyPreparationService.ConfigurationFor(instance);
            HistoricalCeremonyPreparationResult result = HistoricalCeremonyPreparationService.ResultFor(instance);
            Widgets.Label(new Rect(0f, y, width, 30f), "即位仪式筹备");
            y += 30f;
            float lifecycleHeight = Mathf.Max(25f, Text.CalcHeight(HistoricalCeremonyPreparationService.LifecycleLabel(runtime), width));
            Widgets.Label(new Rect(0f, y, width, lifecycleHeight), HistoricalCeremonyPreparationService.LifecycleLabel(runtime));
            y += lifecycleHeight + 4f;
            if (runtime?.lifecycle == HistoricalPreparationLifecycle.Unavailable)
            {
                if (!runtime.unavailableReason.NullOrEmpty())
                {
                    float reasonHeight = Mathf.Max(24f, Text.CalcHeight(runtime.unavailableReason, width));
                    Widgets.Label(new Rect(0f, y, width, reasonHeight), runtime.unavailableReason);
                    y += reasonHeight + 4f;
                }
                return y + 4f;
            }
            if (runtime?.lifecycle == HistoricalPreparationLifecycle.Inactive || result == null
                || !result.EvaluationAvailable)
            {
                string preparationGuide = "评价会在正式仪式开始时锁定。\n"
                    + "礼乐未绝：人工地板覆盖率达50% / 80% / 100%，依次获得铜 / 银 / 金级。\n"
                    + "一尘不染：洁净地格达90% / 98% / 100%；场地不得有暴露遗体。\n"
                    + "礼火长明：场地内正常燃烧的火把或火盆达4 / 8 / 12座。";
                float guideHeight = Mathf.Max(60f, Text.CalcHeight(preparationGuide, width));
                Widgets.Label(new Rect(0f, y, width, guideHeight), preparationGuide);
                y += guideHeight + 4f;
            }
            else
            {
                string preparationResultLabel = runtime.lifecycle == HistoricalPreparationLifecycle.Preparing
                    ? "当前预计评价" : runtime.lifecycle == HistoricalPreparationLifecycle.Finalized ? "最终评价" : "锁定评价";
                DrawPreparationAchievement(width, ref y, "礼乐未绝", preparationResultLabel,
                    "人工地板：" + result.ArtificialFloorCellCount + " / " + result.EligibleFloorCellCount + "格 · "
                        + (result.ArtificialFloorCoverage * 100f).ToString("0.0") + "% · "
                        + RemainingRatioText(result.ArtificialFloorCellCount, result.EligibleFloorCellCount,
                            definition.floorBronzeThreshold, definition.floorSilverThreshold, definition.floorGoldThreshold, "块地板"),
                    HistoricalCeremonyPreparationService.TierLabel(result.FloorTier), result.ArtificialFloorCoverage,
                    "铜级 ≥50%　银级 ≥80%　金级 =100%\n地板以实际 TerrainDef.IsFloor 且非自然地形判定。建筑、家具及墙壁不会减少评价分母。");
                DrawPreparationAchievement(width, ref y, "一尘不染", preparationResultLabel,
                    "洁净地格：" + result.CleanCellCount + " / " + result.EvaluatedCellCount + "格 · "
                        + (result.CleanCellRatio * 100f).ToString("0.0") + "%；污物 " + result.FilthThingCount
                        + " 处；血迹 " + result.BloodFilthCount + " 处；暴露尸体 " + result.CorpseCount + "；"
                        + (result.CorpseCount > 0 ? "需清除尸体" : RemainingRatioText(result.CleanCellCount,
                            result.EvaluatedCellCount, definition.cleanBronzeThreshold, definition.cleanSilverThreshold,
                            definition.cleanGoldThreshold, "格"))
                        + (result.FilthThingCount > 0 && result.CleanCellRatio >= definition.cleanGoldThreshold
                            ? "；金级还需清除全部污物" : string.Empty),
                    HistoricalCeremonyPreparationService.TierLabel(result.CleanlinessTier), result.CleanCellRatio,
                    "铜级 ≥90%　银级 ≥98%　金级 100% 且无污物；默认各级都要求没有暴露尸体。已安葬在墓穴或石棺中的遗体不属于地面尸体。");
                string lightsByDef = result.ActiveCountByThingDef.Count == 0 ? "无"
                    : string.Join("、", result.ActiveCountByThingDef.Select(item =>
                        (DefDatabase<ThingDef>.GetNamedSilentFail(item.ThingDefName)?.LabelCap.ToString() ?? item.ThingDefName)
                        + " " + item.Count));
                DrawPreparationAchievement(width, ref y, "礼火长明", preparationResultLabel,
                    "正常燃烧：" + result.ActiveLightingBuildingCount + " / " + result.TotalEligibleLightingBuildings
                        + "座；火把 / 火盆明细：" + lightsByDef + "；"
                        + RemainingCountText(result.ActiveLightingBuildingCount, definition.lightsBronzeCount,
                            definition.lightsSilverCount, definition.lightsGoldCount),
                    HistoricalCeremonyPreparationService.TierLabel(result.LightingTier),
                    definition.lightsGoldCount <= 0 ? 0f : Mathf.Min(1f, (float)result.ActiveLightingBuildingCount / definition.lightsGoldCount),
                    "铜级 ≥" + definition.lightsBronzeCount + "座　银级 ≥" + definition.lightsSilverCount
                        + "座　金级 ≥" + definition.lightsGoldCount + "座。仅统计场地内白名单建筑且当前有光、未关闭并有燃料的设施。");
            }

            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (map != null && runtime?.evaluationAreaCells?.Count > 0)
            {
                if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "定位并标出即位仪式场地"))
                {
                    IntVec3 center = runtime.evaluationAreaCells[runtime.evaluationAreaCells.Count / 2];
                    HistoricalCeremonyPreparationService.ShowEvaluationArea(map, instance);
                    if (Find.CurrentMap == map) Find.CameraDriver.JumpToCurrentMapLoc(center);
                    else CameraJumper.TryJump(new GlobalTargetInfo(center, map), CameraJumper.MovementMode.Pan);
                }
                y += 34f;
            }
            else
            {
                Widgets.Label(new Rect(0f, y, width, 26f), "载入郑邑地图后，可查看并标记仪式场地。");
                y += 28f;
            }
            return y + 4f;
        }

        private static float DrawCeremonySeatingDetails(float width, float y, HistoricalEventInstance instance)
        {
            HistoricalCeremonySeatingRuntime runtime = instance.accessionScene?.seating;
            HistoricalCeremonySeatingSnapshot snapshot = runtime?.snapshot;
            Widgets.Label(new Rect(0f, y, width, 30f), "观礼座位");
            y += 30f;
            string status;
            if (snapshot?.evaluationAvailable == true || runtime?.finalized == true)
            {
                status = HistoricalCeremonySeatingService.CompletionSummary(runtime);
            }
            else if (runtime?.audienceInitialized == true)
            {
                int seated = runtime.assignments.Count(item => HistoricalCeremonySeatingService.IsActuallySeated(
                    item, Find.Maps?.FirstOrDefault(map => map != null && !map.Disposed
                        && map.uniqueID == runtime.mapUniqueId)));
                int assigned = runtime.assignments.Count(item => item.everAssigned);
                status = "正式观礼名单：" + runtime.eligibleAudience.Count + "人；已获座位：" + assigned
                    + "人；当前实际就座：" + seated + "人；未获座位："
                    + Math.Max(0, runtime.eligibleAudience.Count - assigned) + "人。\n正式仪式开始后锁定评价。";
            }
            else
            {
                status = HistoricalCeremonySeatingService.PreviewText(instance);
            }
            float statusHeight = Mathf.Max(38f, Text.CalcHeight(status, width));
            Widgets.Label(new Rect(0f, y, width, statusHeight), status);
            y += statusHeight + 6f;

            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && !candidate.Disposed && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (map != null && runtime?.audienceAreaCells?.Count > 0)
            {
                if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "定位观礼区域"))
                {
                    IntVec3 center = runtime.audienceAreaCells[runtime.audienceAreaCells.Count / 2];
                    HistoricalCeremonySeatingService.ShowAudienceArea(map, instance);
                    if (Find.CurrentMap == map) Find.CameraDriver.JumpToCurrentMapLoc(center);
                    else CameraJumper.TryJump(new GlobalTargetInfo(center, map), CameraJumper.MovementMode.Pan);
                }
                y += 34f;
            }
            return y + 4f;
        }

        private static float DrawBanquetDetails(float width, float y, HistoricalEventInstance instance)
        {
            HistoricalBanquetRuntime runtime = instance.accessionScene?.banquet;
            HistoricalBanquetSnapshot snapshot = runtime?.snapshot;
            Widgets.Label(new Rect(0f, y, width, 30f), "即位宴席");
            y += 30f;
            string status = HistoricalBanquetService.PreviewText(instance);
            float statusHeight = Mathf.Max(40f, Text.CalcHeight(status, width));
            Widgets.Label(new Rect(0f, y, width, statusHeight), status);
            y += statusHeight + 6f;
            if (snapshot != null)
            {
                Widgets.Label(new Rect(0f, y, width, 24f), "评价：" + HistoricalBanquetService.TierLabel(snapshot.tier)
                    + "　精致 " + snapshot.fineMealsConsumed + " 份　奢侈 " + snapshot.lavishMealsConsumed + " 份");
                y += 28f;
            }
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && !candidate.Disposed && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (map != null)
            {
                Rect buttons = new Rect(0f, y, width, 30f);
                float gap = 6f;
                float buttonWidth = (width - gap) / 2f;
                if (Widgets.ButtonText(new Rect(buttons.x, buttons.y, buttonWidth, buttons.height), "定位宴席区域"))
                {
                    List<IntVec3> cells = runtime?.diningCells;
                    if (cells == null || cells.Count == 0)
                        cells = HistoricalBanquetService.PreviewDiningCells(instance, map);
                    HistoricalBanquetService.ShowArea(map, cells);
                    if (cells.Count > 0)
                    {
                        IntVec3 center = cells[cells.Count / 2];
                        if (Find.CurrentMap == map) Find.CameraDriver.JumpToCurrentMapLoc(center);
                        else CameraJumper.TryJump(new GlobalTargetInfo(center, map), CameraJumper.MovementMode.Pan);
                    }
                }
                if (Widgets.ButtonText(new Rect(buttons.x + buttonWidth + gap, buttons.y, buttonWidth, buttons.height), "定位宴席食物区"))
                {
                    List<IntVec3> cells = runtime?.foodCells;
                    if (cells == null || cells.Count == 0)
                        cells = HistoricalBanquetService.PreviewFoodCells(instance, map);
                    HistoricalBanquetService.ShowArea(map, cells);
                    if (cells.Count > 0)
                    {
                        IntVec3 center = cells[cells.Count / 2];
                        if (Find.CurrentMap == map) Find.CameraDriver.JumpToCurrentMapLoc(center);
                        else CameraJumper.TryJump(new GlobalTargetInfo(center, map), CameraJumper.MovementMode.Pan);
                    }
                }
                y += 34f;
            }
            else
            {
                Widgets.Label(new Rect(0f, y, width, 25f), "载入郑邑地图后，可定位宴席和食物供应区域。");
                y += 28f;
            }
            return y + 4f;
        }

        private static string RemainingRatioText(int current, int total, float bronze, float silver, float gold, string unit)
        {
            if (total <= 0) return "无可评价地格";
            float target = current / (float)total < bronze ? bronze
                : current / (float)total < silver ? silver
                : current / (float)total < gold ? gold : 1f;
            int remaining = Math.Max(0, (int)Math.Ceiling(target * total - current - 0.00001f));
            return remaining == 0 ? "已达金级" : "距下一等级还需 " + remaining + unit;
        }

        private static string RemainingCountText(int current, int bronze, int silver, int gold)
        {
            int target = current < bronze ? bronze : current < silver ? silver : current < gold ? gold : current;
            return target <= current ? "已达金级" : "距下一等级还需 " + (target - current) + "座";
        }

        private static void DrawPreparationAchievement(float width, ref float y, string title, string tierHeading,
            string metrics, string tier, float progress, string tooltip)
        {
            Rect heading = new Rect(0f, y, width, 25f);
            Widgets.Label(heading, title + "　" + tierHeading + "：" + tier);
            TooltipHandler.TipRegion(heading, tooltip + "\n最终评价以正式即位开始时的场地状态为准。");
            y += 24f;
            float metricHeight = Mathf.Max(24f, Text.CalcHeight(metrics, width));
            Widgets.Label(new Rect(0f, y, width, metricHeight), metrics);
            y += metricHeight + 2f;
            Rect bar = new Rect(0f, y, width, 7f);
            Widgets.DrawBoxSolid(bar, new Color(0.12f, 0.13f, 0.14f, 1f));
            Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(progress), bar.height),
                new Color(0.71f, 0.54f, 0.25f, 1f));
            y += 12f;
            y += 5f;
        }

        private static void DrawCeremonialBurialDetails(Rect rect, HistoricalEventInstance instance, HistoricalCeremonialBurialTask task,
            HistoricalEventsQuestTabState state)
        {
            HistoricalCeremonialBurialDef def = DefDatabase<HistoricalCeremonialBurialDef>.GetNamedSilentFail(task.defName);
            HistoricalCeremonialBurialProfileDef profile = def?.profile;
            float width = rect.width - 18f;
            float y = 0f;
            Widgets.BeginScrollView(rect, ref state.DetailScroll,
                new Rect(0f, 0f, width, Mathf.Max(rect.height, 640f)));
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 34f), def?.taskTitle ?? task.characterNameSnapshot + "的礼葬"); y += 38f;
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, y, width, Mathf.Max(48f, Text.CalcHeight(def?.taskDescription ?? string.Empty, width))), def?.taskDescription ?? string.Empty);
            y += Mathf.Max(48f, Text.CalcHeight(def?.taskDescription ?? string.Empty, width)) + 8f;
            Widgets.Label(new Rect(0f, y, width, 28f), "历史人物：" + task.characterNameSnapshot); y += 30f;
            Widgets.Label(new Rect(0f, y, width, 28f), "历史事件：" + task.eventLabelSnapshot + "　历史年份：公元前" + task.historicalYear + "年"); y += 30f;
            HistoricalRemainsRecord remains = WorldComponent_HistoricalRemainsRegistry.Current?
                .ForInstance(instance, task.historicalCharacterId);
            string remainsSummary = remains != null
                ? HistoricalRemainsTracker.StateLabel(remains.trackingState)
                : task.targetCorpse == null || task.targetCorpse.Destroyed ? "遗体状态待确认" : task.targetCorpse.ParentHolder is Building_CorpseCasket ? "已安葬或暂存" : "真实遗体仍然存在";
            Widgets.Label(new Rect(0f, y, width, 28f), "遗体状态：" + remainsSummary); y += 30f;
            if (remains != null)
            {
                string remainsStatus = HistoricalRemainsTracker.Describe(remains);
                float statusHeight = Mathf.Max(28f, Text.CalcHeight(remainsStatus, width));
                Widgets.Label(new Rect(0f, y, width, statusHeight), remainsStatus);
                y += statusHeight + 4f;
            }
            Widgets.Label(new Rect(0f, y, width, 28f), "礼葬状态：" + HistoricalCeremonialBurialService.StateLabel(task.state)); y += 30f;
            if (!task.unavailableReason.NullOrEmpty()) { Widgets.Label(new Rect(0f, y, width, 42f), task.unavailableReason); y += 44f; }
            Widgets.Label(new Rect(0f, y, width, 28f), "礼葬等级：" + HistoricalCeremonialBurialService.RankLabel(profile?.burialRank)
                + "　累计声望目标：" + (def?.TotalReward ?? 0)); y += 30f;
            HistoricalBuildingPlanInstance plan = task.planInstanceId.NullOrEmpty() ? null : HistoricalBuildingPlanService.Get(task.planInstanceId);
            if (plan != null)
            {
                HistoricalBuildingPlanProgress progress = HistoricalBuildingPlanService.GetProgress(task.planInstanceId);
                Widgets.Label(new Rect(0f, y, width, 28f), "陵寝图纸：" + (DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(plan.planDefName)?.label ?? plan.planDefName)
                    + "　建筑进度：" + progress.requiredComplete + " / " + progress.requiredTotal); y += 30f;
                Building_Sarcophagus casket = HistoricalCeremonialBurialService.MainSarcophagus(task);
                Widgets.Label(new Rect(0f, y, width, 28f), "主石棺：" + (casket == null ? "尚未建成" : casket.TryGetComp<CompQuality>()?.Quality + "　" + (casket.HasCorpse ? "已占用" : "空置"))); y += 32f;
            }
            else
            {
                Widgets.Label(new Rect(0f, y, width, 28f), "接受后，历史战场地图会由此任务单独保留。图纸需要在该地图可用时放置。"); y += 32f;
            }

            if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "在世界地图上查看战场"))
                CameraJumper.TryJump(new PlanetTile(task.tileId), CameraJumper.MovementMode.Pan);
            y += 34f;

            if (task.state == HistoricalCeremonialBurialState.Available && Widgets.ButtonText(new Rect(0f, y, width, 32f), "接受礼葬任务"))
                HistoricalCeremonialBurialService.Accept(task.taskId);
            y += 36f;
            if (task.state is HistoricalCeremonialBurialState.AwaitingPlanPlacement or HistoricalCeremonialBurialState.UnderConstruction)
            {
                if (Widgets.ButtonText(new Rect(0f, y, width * 0.49f, 30f), "放置 / 更换陵寝图纸")) HistoricalCeremonialBurialService.BeginPlanPlacement(task.taskId);
                if (Widgets.ButtonText(new Rect(width * 0.51f, y, width * 0.49f, 30f), "补充缺失蓝图")) HistoricalCeremonialBurialService.PlaceMissingBlueprints(task.taskId);
                y += 34f;
                if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "定位遗体"))
                {
                    Thing target = task.targetCorpse?.Spawned == true ? task.targetCorpse : task.targetCorpse?.ParentHolder as Thing;
                    if (target?.Spawned == true) CameraJumper.TryJumpAndSelect(new GlobalTargetInfo(target), CameraJumper.MovementMode.Pan);
                }
                y += 34f;
            }
            if (plan != null && Widgets.ButtonText(new Rect(0f, y, width, 30f), "定位陵寝"))
            {
                MonumentMarker marker = HistoricalBuildingPlanService.MarkerFor(plan);
                if (marker?.Spawned == true) CameraJumper.TryJumpAndSelect(new GlobalTargetInfo(marker), CameraJumper.MovementMode.Pan);
            }
            y += 34f;
            if (task.state is HistoricalCeremonialBurialState.Available or HistoricalCeremonialBurialState.AwaitingPlanPlacement or HistoricalCeremonialBurialState.UnderConstruction
                or HistoricalCeremonialBurialState.AwaitingBurial)
            {
                if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "关闭礼葬任务"))
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("关闭不会拆除建筑、销毁遗体或扣除声望。该任务将不再保留战场地图。是否关闭？", () => HistoricalCeremonialBurialService.Close(task.taskId)));
            }
            if (task.state == HistoricalCeremonialBurialState.Closed && Widgets.ButtonText(new Rect(0f, y, width, 30f), "重新开启礼葬任务"))
                HistoricalCeremonialBurialService.Reopen(task.taskId);
            if (task.state == HistoricalCeremonialBurialState.Completed)
            {
                y += 34f;
                Widgets.Label(new Rect(0f, y, width, 28f), "纪念仪式"); y += 30f;
                foreach (HistoricalMemorialCeremonyDef ceremonyDef in DefDatabase<HistoricalMemorialCeremonyDef>.AllDefsListForReading
                    .Where(item => item.historicalCharacterIds.Contains(task.historicalCharacterId)))
                {
                    HistoricalMemorialCeremonyRecord ceremonyRecord = HistoricalMemorialCeremonyService.Records
                        .FirstOrDefault(record => record.ceremonyDefName == ceremonyDef.defName && record.isFirstCompletion);
                    HistoricalMemorialCeremonyInstance activeCeremony = HistoricalMemorialCeremonyService.ActiveFor(ceremonyDef.defName);
                    string ceremonyStatus = activeCeremony != null ? HistoricalMemorialCeremonyService.StateLabel(activeCeremony.state)
                        : ceremonyRecord != null ? "已举行 · 主持人 " + ceremonyRecord.speakerNameSnapshot + " · 参与 " + ceremonyRecord.participantNameSnapshots.Count + " 人"
                        : "尚未举行";
                    Widgets.Label(new Rect(0f, y, width, 28f), ceremonyDef.ceremonyTitle + "：" + ceremonyStatus); y += 30f;
                    if (ceremonyRecord != null)
                    {
                        if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "查看仪式记录与悼词"))
                        {
                            string text = "历史纪念悼词 · 游戏原创\n\n主持人：" + ceremonyRecord.speakerNameSnapshot
                                + "\n参与者：" + string.Join("、", ceremonyRecord.participantNameSnapshots)
                                + "\n历史人物死亡年份：" + string.Join("、", ceremonyRecord.historicalDeathYears.Select(year => year > 0 ? "公元前" + year + "年" : "未知年份"))
                                + "\n举行时间：" + HistoricalCalendar.FormatDateTime(ceremonyRecord.ceremonyGameTick)
                                + (ceremonyRecord.sourceNoteSnapshot.NullOrEmpty() ? string.Empty : "\n来源说明：" + ceremonyRecord.sourceNoteSnapshot)
                                + "\n\n" + ceremonyRecord.eulogyTextSnapshot;
                            Find.WindowStack.Add(new Dialog_MessageBox(text));
                        }
                        y += 34f;
                    }
                    if (activeCeremony != null)
                    {
                        if (activeCeremony.state == HistoricalMemorialCeremonyState.Ready)
                        {
                            if (Widgets.ButtonText(new Rect(0f, y, width * 0.49f, 30f), "以已到场人员开始"))
                                HistoricalMemorialCeremonyService.StartWithArrived(activeCeremony);
                            if (Widgets.ButtonText(new Rect(width * 0.51f, y, width * 0.49f, 30f), "继续等待"))
                                HistoricalMemorialCeremonyService.ContinueWaiting(activeCeremony);
                            y += 34f;
                        }
                        if (Widgets.ButtonText(new Rect(0f, y, width, 30f), "取消当前仪式"))
                            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("取消后会释放仪式参与者，不会产生完成记录。是否取消？",
                                () => HistoricalMemorialCeremonyService.Cancel(activeCeremony)));
                        y += 34f;
                    }
                    else if ((ceremonyRecord == null || ceremonyDef.allowRepeatMemorial)
                        && Widgets.ButtonText(new Rect(0f, y, width, 30f), ceremonyRecord == null ? "举行纪念仪式" : "再次举行纪念仪式"))
                        HistoricalMemorialCeremonyService.StartSetup(ceremonyDef);
                    if (ceremonyRecord == null || ceremonyDef.allowRepeatMemorial) y += 34f;
                }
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

        private static Color EntryColor(HistoricalQuestEntry entry)
        {
            if (entry?.VillageHousing == true)
            {
                VillageHousingSubQuestRuntime housing = VillageHousingSubQuestService.ProjectFor(entry.Instance)?.HousingSubQuest;
                if (housing?.Completed == true || housing?.Status == VillageHousingSubQuestStatus.Completed)
                    return new Color(0.10f, 0.34f, 0.11f, 1f);
                if (housing?.Status == VillageHousingSubQuestStatus.ClosedIncomplete)
                    return new Color(0.56f, 0.40f, 0.16f, 1f);
                if (housing == null && entry.Instance?.state == HistoricalEventState.Completed)
                    return new Color(0.56f, 0.40f, 0.16f, 1f);
                return new Color(0.37f, 0.17f, 0.17f, 1f);
            }
            if (entry?.CeremonialBurial != null)
            {
                switch (entry.CeremonialBurial.state)
                {
                    case HistoricalCeremonialBurialState.Completed:
                        return new Color(0.10f, 0.34f, 0.11f, 1f);
                    case HistoricalCeremonialBurialState.Closed:
                    case HistoricalCeremonialBurialState.Unavailable:
                        return new Color(0.56f, 0.40f, 0.16f, 1f);
                    default:
                        return new Color(0.37f, 0.17f, 0.17f, 1f);
                }
            }
            if (entry?.Burial == true && entry.Instance?.historicalBurial != null)
            {
                switch (entry.Instance.historicalBurial.state)
                {
                    case HistoricalBurialTaskState.Completed:
                        return new Color(0.10f, 0.34f, 0.11f, 1f);
                    case HistoricalBurialTaskState.Closed:
                    case HistoricalBurialTaskState.Aborted:
                        return new Color(0.56f, 0.40f, 0.16f, 1f);
                    default:
                        return new Color(0.37f, 0.17f, 0.17f, 1f);
                }
            }
            if (entry?.Relief == true && entry.Instance?.humanitarianRelief != null)
            {
                switch (entry.Instance.humanitarianRelief.state)
                {
                    case HistoricalReliefState.Completed:
                        return new Color(0.10f, 0.34f, 0.11f, 1f);
                    case HistoricalReliefState.Closed:
                    case HistoricalReliefState.Aborted:
                        return new Color(0.56f, 0.40f, 0.16f, 1f);
                    default:
                        return new Color(0.37f, 0.17f, 0.17f, 1f);
                }
            }

            HistoricalEventInstance instance = entry?.Instance;
            if (instance?.state == HistoricalEventState.Completed)
                return new Color(0.10f, 0.34f, 0.11f, 1f);
            if (instance != null && instance.state == HistoricalEventState.Scheduled
                && Find.TickManager != null && Find.TickManager.TicksGame > instance.scheduledTick)
                return new Color(0.56f, 0.40f, 0.16f, 1f);
            return new Color(0.37f, 0.17f, 0.17f, 1f);
        }

        private static string ReliefEntryStatus(HistoricalEventInstance instance)
        {
            switch (instance?.humanitarianRelief?.state)
            {
                case HistoricalReliefState.Active: return "救援进行中";
                case HistoricalReliefState.Completed: return "救援已完成";
                case HistoricalReliefState.Closed: return "救援已结束";
                case HistoricalReliefState.Aborted: return "救援已中止";
                default: return "救援记录";
            }
        }

        private static string BurialEntryStatus(HistoricalEventInstance instance) => instance?.historicalBurial?.state switch
        {
            HistoricalBurialTaskState.Active => "安葬进行中",
            HistoricalBurialTaskState.Completed => "安葬已完成",
            HistoricalBurialTaskState.Closed => "安葬已结束",
            HistoricalBurialTaskState.Aborted => "安葬已中止",
            _ => "安葬记录"
        };

        private static void DrawVillageHousingDetails(Rect rect, HistoricalEventInstance instance,
            HistoricalEventsQuestTabState state)
        {
            HistoricalVillageHousingSubQuestDef definition = VillageHousingSubQuestService.ConfigurationFor(instance);
            if (definition == null)
            {
                Widgets.Label(rect, "村庄建设子任务配置不可用。");
                return;
            }
            float width = rect.width - 18f;
            float y = 0f;
            Rect view = new Rect(0f, 0f, width, Mathf.Max(rect.height, 620f));
            Widgets.BeginScrollView(rect, ref state.DetailScroll, view);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 36f), definition.LabelCap.ToString());
            y += 42f;
            Text.Font = GameFont.Small;
            string description = definition.description ?? string.Empty;
            float descriptionHeight = Mathf.Max(28f, Text.CalcHeight(description, width));
            Widgets.Label(new Rect(0f, y, width, descriptionHeight), description);
            y += descriptionHeight + 10f;
            string status = VillageHousingSubQuestService.Describe(instance);
            float statusHeight = Mathf.Max(180f, Text.CalcHeight(status, width));
            Widgets.Label(new Rect(0f, y, width, statusHeight), status);
            y += statusHeight + 8f;
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonText(new Rect(0f, y, width, 32f), "定位住宅建设区"))
            {
                HistoricalEventManager manager = HistoricalEventManager.Current;
                if (manager != null && manager.TryGetTargetTile(instance, out PlanetTile tile))
                {
                    VillageConstructionService.VillageOverlayVisible = true;
                    CameraJumper.TryJump(tile, CameraJumper.MovementMode.Pan);
                }
            }
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawBurialDetails(Rect rect, HistoricalEventInstance instance, HistoricalEventsQuestTabState state)
        {
            HistoricalBurialTask task = instance.historicalBurial;
            HistoricalBurialReport report = task.report;
            float width = rect.width - 18f;
            float y = 0f;
            List<HistoricalBurialRecord> eligibleRecords = task.burialRecords.Where(record => record.eligibleForBurialContribution).ToList();
            Rect view = new Rect(0f, 0f, width, Mathf.Max(rect.height, 500f + eligibleRecords.Count * 36f));
            Widgets.BeginScrollView(rect, ref state.DetailScroll, view);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 34f), instance.Definition?.label + " · " + (instance.Definition?.humanitarianBurialDef?.taskLabel ?? "逝者的安息"));
            y += 38f;
            Text.Font = GameFont.Small;
            DrawParentReturnButton(width, ref y, instance, state);
            Widgets.Label(new Rect(0f, y, width, 28f), "历史日期：" + HistoricalCalendar.FormatDateTime(instance.scheduledTick)); y += 30f;
            Widgets.Label(new Rect(0f, y, width, 28f), "任务状态：" + BurialEntryStatus(instance)); y += 30f;
            float sharedProgressHeight = HistoricalSubQuestDisplayRenderer.DrawCompactProgress(new Rect(0f, y, width, 100f), instance, "historical_burial");
            y += sharedProgressHeight + 4f;
            Widgets.Label(new Rect(0f, y, width, 28f), "待安葬：" + eligibleRecords.Count(record => !record.hasCompletedBurial && record.currentPhysicalStatus == HistoricalBurialStatus.AwaitingBurial)
                + "　搬运中：" + eligibleRecords.Count(record => record.currentPhysicalStatus == HistoricalBurialStatus.BeingTransported)
                + "　临时存放：" + eligibleRecords.Count(record => record.currentPhysicalStatus == HistoricalBurialStatus.StoredTemporarily)); y += 30f;
            Widgets.Label(new Rect(0f, y, width, 28f), "已销毁：" + eligibleRecords.Count(record => !record.hasCompletedBurial && record.currentPhysicalStatus == HistoricalBurialStatus.Destroyed)
                + "　坟墓：" + (report?.graveBurials ?? eligibleRecords.Count(record => record.firstBurialType == "Grave"))
                + "　石棺：" + (report?.sarcophagusBurials ?? eligibleRecords.Count(record => record.firstBurialType == "Sarcophagus"))); y += 34f;
            foreach (var side in eligibleRecords.GroupBy(record => record.originalBattleSideId.NullOrEmpty() ? "交战方未知" : record.originalBattleSideId))
            {
                Widgets.Label(new Rect(0f, y, width, 25f), side.Key + "：已安葬 " + side.Count(record => record.hasCompletedBurial)
                    + " / 登记 " + side.Count());
                y += 25f;
            }
            Map battleMap = Find.Maps?.FirstOrDefault(map => map?.Tile.Valid == true && (int)map.Tile == instance.targetTileId);
            if (battleMap != null)
            {
                List<Building_Grave> graves = battleMap.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial).OfType<Building_Grave>().ToList();
                int freeSarcophagi = graves.OfType<Building_Sarcophagus>().Count(grave => !grave.HasCorpse);
                int freeGraves = graves.Count(grave => !grave.HasCorpse) - freeSarcophagi;
                Widgets.Label(new Rect(0f, y, width, 26f), "当前地图墓葬容器：坟墓 " + freeGraves + " / " + (graves.Count - graves.OfType<Building_Sarcophagus>().Count())
                    + "　石棺 " + freeSarcophagi + " / " + graves.OfType<Building_Sarcophagus>().Count()); y += 28f;
            }
            int buriedWithKnownContributor = eligibleRecords.Count(record => record.hasCompletedBurial
                && !record.firstBurialContributorId.NullOrEmpty());
            int buriedWithoutKnownContributor = eligibleRecords.Count(record => record.hasCompletedBurial)
                - buriedWithKnownContributor;
            Widgets.Label(new Rect(0f, y, width, 28f), "已记录贡献者："
                + (task.contributors.Count == 0 ? "暂无" : string.Join("、", task.contributors.Select(item => item.nameSnapshot + "（" + item.burialCount + "）")))
                + "　执行者未记录：" + buriedWithoutKnownContributor);
            y += 34f;
            string[] statusLabels = { "全部状态", "待安葬", "搬运中", "临时存放", "已安葬", "已销毁", "无法处理" };
            if (Widgets.ButtonText(new Rect(0f, y, width * 0.49f, 28f), statusLabels[Mathf.Clamp(state.BurialStatusFilter, 0, statusLabels.Length - 1)] + "（筛选）"))
                state.BurialStatusFilter = (state.BurialStatusFilter + 1) % statusLabels.Length;
            List<string> sides = eligibleRecords.Select(record => record.originalBattleSideId).Where(id => !id.NullOrEmpty()).Distinct().ToList();
            if (Widgets.ButtonText(new Rect(width * 0.51f, y, width * 0.49f, 28f), state.BurialSideFilter > 0 && state.BurialSideFilter <= sides.Count
                ? sides[state.BurialSideFilter - 1] + "（筛选）" : "全部交战方（筛选）"))
                state.BurialSideFilter = (state.BurialSideFilter + 1) % (sides.Count + 1);
            y += 34f;
            Widgets.Label(new Rect(0f, y, width, 28f), "遗体记录"); y += 28f;
            IEnumerable<HistoricalBurialRecord> records = eligibleRecords;
            if (state.BurialStatusFilter > 0)
            {
                HistoricalBurialStatus status = state.BurialStatusFilter switch
                {
                    1 => HistoricalBurialStatus.AwaitingBurial, 2 => HistoricalBurialStatus.BeingTransported,
                    3 => HistoricalBurialStatus.StoredTemporarily, 4 => HistoricalBurialStatus.Buried,
                    5 => HistoricalBurialStatus.Destroyed, _ => HistoricalBurialStatus.Unavailable
                };
                records = records.Where(record => record.currentPhysicalStatus == status);
            }
            if (state.BurialSideFilter > 0 && state.BurialSideFilter <= sides.Count)
                records = records.Where(record => record.originalBattleSideId == sides[state.BurialSideFilter - 1]);
            foreach (HistoricalBurialRecord record in records)
            {
                string line = (record.roleDisplayNameSnapshot ?? "历史士兵") + " · " + (record.originalHistoricalStateId ?? "未知国家")
                    + " · " + (record.originalBattleSideId ?? "交战方未知") + " · " + BurialStatusLabel(record.currentPhysicalStatus)
                    + (record.hasCompletedBurial ? " · 安葬者：" + (record.firstBurialContributorName ?? "未知") : string.Empty);
                Widgets.Label(new Rect(0f, y, width - 78f, 30f), line);
                HistoricalBattleParticipantRecord participant = instance.historicalBattleParticipants?.FirstOrDefault(item => item?.pawn?.GetUniqueLoadID() == record.historicalParticipantId);
                Thing target = participant?.pawn?.Corpse;
                if (target?.Spawned != true) target = target?.ParentHolder as Thing;
                if (target?.Spawned == true && target.Map != null
                    && Widgets.ButtonText(new Rect(width - 72f, y, 68f, 26f), "定位"))
                    CameraJumper.TryJumpAndSelect(new GlobalTargetInfo(target), CameraJumper.MovementMode.Pan);
                y += 32f;
            }
            y += 12f;
            if (task.state == HistoricalBurialTaskState.Active && Widgets.ButtonText(new Rect(0f, y, width, 34f), "结束安葬任务"))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("结束后将保留已经完成的安葬贡献，并把未完成遗体记为未处理。任务关闭后，救援期间新死亡的伤员不会重新开启此任务。是否继续？",
                    () => HistoricalBurialUtility.Close(instance), destructive: true));
            }
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private static string BurialStatusLabel(HistoricalBurialStatus status) => status switch
        {
            HistoricalBurialStatus.AwaitingBurial => "待安葬",
            HistoricalBurialStatus.BeingTransported => "搬运中",
            HistoricalBurialStatus.StoredTemporarily => "临时存放",
            HistoricalBurialStatus.Buried => "已安葬",
            HistoricalBurialStatus.Destroyed => "已销毁",
            HistoricalBurialStatus.Unavailable => "无法处理",
            _ => "未处理"
        };

        private static void DrawReliefDetails(Rect rect, HistoricalEventInstance instance,
            HistoricalEventManager manager, HistoricalEventsQuestTabState state)
        {
            HistoricalReliefInstance relief = instance.humanitarianRelief;
            HistoricalReliefDef def = instance.Definition?.humanitarianReliefDef;
            int now = Find.TickManager?.TicksAbs ?? 0;
            if (state.ReliefSnapshot == null || state.ReliefSnapshotId != relief.reliefId
                || now - state.ReliefSnapshotTick >= 120)
            {
                state.ReliefSnapshot = HistoricalReliefUtility.BuildSnapshot(instance);
                state.ReliefSnapshotId = relief.reliefId;
                state.ReliefSnapshotTick = now;
            }
            HistoricalReliefViewSnapshot snapshot = state.ReliefSnapshot;
            float width = rect.width - 20f;
            float y = 0f;
            float listHeight = Mathf.Clamp(rect.height * 0.40f, 180f, 350f);
            int factionRows = (relief.patients ?? new List<HistoricalReliefPatientRecord>())
                .Select(patient => patient?.originalFaction?.Name ?? "未知阵营").Distinct().Count();
            int doctorRows = relief.report?.doctors?.Count ?? BuildDoctorReports(relief).Count;
            float estimatedContentHeight = (relief.report != null ? 560f : 980f)
                + Mathf.Max(40f, Text.CalcHeight(def?.taskDescription ?? string.Empty, width))
                + (def?.showFactionBreakdown == false ? 0f : factionRows * 23f)
                + (def?.showDoctorContributions == false ? 0f : doctorRows * 23f);
            Rect viewRect = new Rect(0f, 0f, width, Mathf.Max(rect.height, estimatedContentHeight));
            Widgets.BeginScrollView(rect, ref state.DetailScroll, viewRect);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 36f), def?.taskLabel ?? "战火之后的仁慈");
            y += 38f;
            Text.Font = GameFont.Small;
            DrawParentReturnButton(width, ref y, instance, state);
            Widgets.Label(new Rect(0f, y, width, 24f), (instance.Definition?.label ?? "历史事件")
                + " · " + HistoricalCalendar.FormatDateTime(instance.scheduledTick));
            y += 25f;
            Widgets.Label(new Rect(0f, y, width, 24f), "地点：" + (manager?.GetLocationLabel(instance) ?? "未知"));
            y += 25f;
            Widgets.Label(new Rect(0f, y, width, 24f), "救援状态：" + ReliefEntryStatus(instance));
            y += 25f;
            if (relief.startTick >= 0)
            {
                int duration = Math.Max(0, (relief.endTick >= 0 ? relief.endTick : now) - relief.startTick);
                Widgets.Label(new Rect(0f, y, width, 24f), "已持续：" + (duration / 60000) + "天 " + ((duration % 60000) / 2500) + "小时");
                y += 25f;
            }
            string description = def?.taskDescription ?? string.Empty;
            float descHeight = Mathf.Max(40f, Text.CalcHeight(description, width));
            Widgets.Label(new Rect(0f, y, width, descHeight), description);
            y += descHeight + 8f;
            float sharedProgressHeight = HistoricalSubQuestDisplayRenderer.DrawCompactProgress(new Rect(0f, y, width, 100f), instance, "humanitarian_relief");
            y += sharedProgressHeight + 4f;

            if (relief.report != null)
            {
                DrawReliefReport(rect, width, ref y, relief.report);
                Widgets.EndScrollView();
                Text.Font = GameFont.Small;
                return;
            }

            int initial = Math.Max(0, snapshot?.initialPatientCount ?? 0);
            int treated = relief.patients?.Count(patient => patient?.receivedPlayerTreatment == true) ?? 0;
            Widgets.Label(new Rect(0f, y, width, 24f), "登记伤员：" + initial + "　急需救治："
                + ((snapshot?.criticalPatientCount ?? 0) + (snapshot?.urgentPatientCount ?? 0))
                + "　获救撤离：" + relief.patientsSuccessfullyEvacuated);
            y += 25f;
            Widgets.Label(new Rect(0f, y, width, 24f), "已接受治疗：" + treated + "　待处理："
                + (snapshot?.unresolvedPatientCount ?? 0) + "　死亡：" + (snapshot?.deceasedPatientCount ?? 0));
            y += 27f;
            DrawProgressBar(new Rect(0f, y, width, 18f), snapshot);
            y += 27f;

            if (def?.showFactionBreakdown != false)
            {
                Widgets.Label(new Rect(0f, y, width, 24f), "各方伤员");
                y += 24f;
                foreach (IGrouping<Faction, HistoricalReliefPatientRecord> group in (relief.patients
                    ?? new List<HistoricalReliefPatientRecord>()).GroupBy(patient => patient?.originalFaction))
                {
                    if (group.Key == null) continue;
                    int factionTreated = group.Count(patient => patient?.receivedPlayerTreatment == true);
                    int factionEvacuated = group.Count(patient => patient?.state == HistoricalReliefPatientState.Evacuated
                        && patient.receivedPlayerTreatment);
                    int factionDead = group.Count(patient => patient?.state == HistoricalReliefPatientState.Deceased);
                    int factionAwaiting = group.Count(patient => patient?.state == HistoricalReliefPatientState.AwaitingRescue
                        || patient?.state == HistoricalReliefPatientState.BeingRescued);
                    int factionRecovering = group.Count(patient => patient?.state == HistoricalReliefPatientState.Recovering);
                    int factionNatural = group.Count(patient => patient?.state == HistoricalReliefPatientState.Evacuated
                        && !patient.receivedPlayerTreatment);
                    int factionUnresolved = group.Count(patient => patient != null
                        && patient.state != HistoricalReliefPatientState.Evacuated
                        && patient.state != HistoricalReliefPatientState.Deceased
                        && patient.state != HistoricalReliefPatientState.Withdrawn);
                    Widgets.Label(new Rect(4f, y, width - 4f, 23f), group.Key.Name + "　登记 " + group.Count()
                        + "　治疗 " + factionTreated + "　待救 " + factionAwaiting + "　康复 " + factionRecovering
                        + "　获救撤离 " + factionEvacuated + "　自行撤离 " + factionNatural + "　死亡 " + factionDead
                        + "　未完成 " + factionUnresolved);
                    y += 23f;
                }
            }

            if (def?.showMedicalResources != false)
            {
                Widgets.Label(new Rect(0f, y, width, 24f), "医疗资源");
                y += 24f;
                if (snapshot?.mapAvailable != true)
                {
                    Widgets.Label(new Rect(4f, y, width - 4f, 23f), "战场地图当前不可用，无法读取现场医疗资源。");
                    y += 25f;
                }
                else
                {
                Widgets.Label(new Rect(4f, y, width - 4f, 23f), "可工作医生：" + (snapshot?.availableDoctors ?? 0)
                    + " / 医疗工作已启用：" + (snapshot?.doctorsWithWorkEnabled ?? 0)
                    + " / 正在治疗：" + (snapshot?.doctorsTreating ?? 0));
                y += 23f;
                Widgets.Label(new Rect(4f, y, width - 4f, 23f), "医疗床位：" + (snapshot?.medicalBeds ?? 0)
                    + "　已占用：" + (snapshot?.occupiedMedicalBeds ?? 0)
                    + "　空闲：" + (snapshot?.freeMedicalBeds ?? 0));
                y += 23f;
                string medicines = snapshot?.medicineCounts?.Count > 0
                    ? string.Join("，", snapshot.medicineCounts.Select(pair => pair.Key + " " + pair.Value)) : "未发现玩家医药库存";
                float medicineHeight = Mathf.Max(22f, Text.CalcHeight("医药：" + medicines, width - 4f));
                Widgets.Label(new Rect(4f, y, width - 4f, medicineHeight), "医药：" + medicines);
                y += medicineHeight + 4f;
                }
            }

            if (def?.showDoctorContributions != false)
            {
                List<HistoricalReliefDoctorReport> doctorReports = BuildDoctorReports(relief);
                if (doctorReports.Count > 0)
                {
                    Widgets.Label(new Rect(0f, y, width, 24f), "医疗人员贡献");
                    y += 24f;
                    foreach (HistoricalReliefDoctorReport doctor in doctorReports)
                    {
                        Widgets.Label(new Rect(4f, y, width - 4f, 23f), doctor.doctor?.LabelShort + "　医疗技能 "
                            + (doctor.doctor?.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 0)
                            + "　治疗伤员 " + doctor.differentPatients + "　有效治疗 " + doctor.effectiveTreatments);
                        y += 23f;
                    }
                }
            }

            Widgets.Label(new Rect(0f, y, width, 26f), "伤员列表");
            y += 27f;
            state.ReliefPatientFilter = Widgets.TextField(new Rect(0f, y, width, 28f), state.ReliefPatientFilter ?? string.Empty);
            y += 34f;
            List<string> factionNames = (relief.patients ?? new List<HistoricalReliefPatientRecord>())
                .Select(patient => patient?.originalFaction?.Name ?? "未知阵营").Distinct().OrderBy(name => name).ToList();
            string[] statusOptions = { "全部状态", "急需救治", "等待救援", "正在搬运", "接受治疗", "康复中", "准备撤离", "已获救撤离", "已死亡" };
            string[] factionOptions = new[] { "全部阵营" }.Concat(factionNames).ToArray();
            state.ReliefStatusFilter = Mathf.Clamp(state.ReliefStatusFilter, 0, statusOptions.Length - 1);
            state.ReliefFactionFilter = Mathf.Clamp(state.ReliefFactionFilter, 0, factionOptions.Length - 1);
            float filterGap = 6f;
            float statusWidth = Mathf.Min(142f, width * 0.34f);
            float factionWidth = Mathf.Min(148f, width * 0.34f);
            if (Widgets.ButtonText(new Rect(0f, y, statusWidth, 28f), statusOptions[state.ReliefStatusFilter]))
                state.ReliefStatusFilter = (state.ReliefStatusFilter + 1) % statusOptions.Length;
            if (Widgets.ButtonText(new Rect(statusWidth + filterGap, y, factionWidth, 28f), factionOptions[state.ReliefFactionFilter]))
                state.ReliefFactionFilter = (state.ReliefFactionFilter + 1) % factionOptions.Length;
            float treatmentWidth = Mathf.Min(150f, Mathf.Max(80f, width - statusWidth - factionWidth - filterGap * 2f));
            string treatmentLabel = state.ReliefTreatmentFilter < 0 ? "治疗：全部" : state.ReliefTreatmentFilter == 0
                ? "尚未治疗" : "已接受治疗";
            if (Widgets.ButtonText(new Rect(width - treatmentWidth, y, treatmentWidth, 28f), treatmentLabel))
                state.ReliefTreatmentFilter = (state.ReliefTreatmentFilter + 2) % 3 - 1;
            y += 34f;
            Rect patientListRect = new Rect(0f, y, width, listHeight);
            List<HistoricalReliefPatientView> patients = (snapshot?.patients ?? new List<HistoricalReliefPatientView>())
                .Where(patient => MatchesPatientFilter(patient, state.ReliefPatientFilter, statusOptions[state.ReliefStatusFilter],
                    state.ReliefFactionFilter == 0 ? null : factionOptions[state.ReliefFactionFilter], state.ReliefTreatmentFilter)).ToList();
            float rowHeight = 58f;
            Rect patientViewRect = new Rect(0f, 0f, Mathf.Max(1f, width - 16f), patients.Count * rowHeight);
            Widgets.BeginScrollView(patientListRect, ref state.ReliefPatientScroll, patientViewRect);
            int firstRow = Mathf.Clamp(Mathf.FloorToInt(state.ReliefPatientScroll.y / rowHeight), 0, Math.Max(0, patients.Count - 1));
            int visibleRows = Mathf.CeilToInt(listHeight / rowHeight) + 1;
            for (int i = firstRow; i < Mathf.Min(patients.Count, firstRow + visibleRows); i++)
            {
                HistoricalReliefPatientView patientView = patients[i];
                HistoricalReliefPatientRecord patient = patientView.record;
                Rect row = new Rect(0f, i * rowHeight, patientViewRect.width, rowHeight - 2f);
                Widgets.DrawLightHighlight(row);
                string name = patient?.pawn?.LabelShort ?? "历史伤员（身份记录保留）";
                if (patient?.pawn != null)
                    Widgets.ThingIcon(new Rect(row.x + 2f, row.y + 7f, 36f, 36f), patient.pawn,
                        1f, Rot4.South, false, 1f, false);
                Widgets.Label(new Rect(row.x + 42f, row.y + 2f, row.width - 122f, 22f), name + " · "
                    + (patient?.originalFaction?.Name ?? "未知阵营"));
                Widgets.Label(new Rect(row.x + 42f, row.y + 24f, row.width - 122f, 30f),
                    UrgencyLabel(patientView.urgency) + " · " + patientView.status + " · " + patientView.injurySummary);
                Pawn pawn = patient?.pawn;
                Thing locationTarget = pawn;
                if (pawn?.Spawned != true && pawn?.ParentHolder is Pawn_CarryTracker carryTracker)
                    locationTarget = carryTracker.ParentHolder as Thing;
                if (locationTarget?.Spawned == true && locationTarget.Map != null
                    && Widgets.ButtonText(new Rect(row.xMax - 74f, row.y + 12f, 68f, 28f), "定位"))
                    CameraJumper.TryJumpAndSelect(new GlobalTargetInfo(locationTarget), CameraJumper.MovementMode.Pan);
            }
            Widgets.EndScrollView();
            y += listHeight + 8f;
            if (relief.state == HistoricalReliefState.Active
                && Widgets.ButtonText(new Rect(0f, y, width, 34f), "结束本次救援"))
            {
                string message = "当前仍有 " + (snapshot?.unresolvedPatientCount ?? 0)
                    + " 名伤员尚未完成救援。\n\n结束本次救援不会影响历史事件的既定结果，但将停止记录新的救援贡献。\n\n是否结束本次救援？";
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(message,
                    () => HistoricalReliefUtility.Close(instance), destructive: true));
            }
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private static bool MatchesPatientFilter(HistoricalReliefPatientView patient, string filter, string statusFilter,
            string factionFilter, int treatmentFilter)
        {
            if (patient?.record == null) return false;
            bool critical = patient.urgency == HistoricalReliefUrgency.Critical || patient.urgency == HistoricalReliefUrgency.Urgent;
            bool statusMatches = statusFilter == "全部状态"
                || statusFilter == "急需救治" && critical
                || statusFilter == "等待救援" && patient.record.state == HistoricalReliefPatientState.AwaitingRescue
                || statusFilter == "正在搬运" && patient.status == "正在搬运"
                || statusFilter == "接受治疗" && patient.record.state == HistoricalReliefPatientState.ReceivingTreatment
                || statusFilter == "康复中" && patient.record.state == HistoricalReliefPatientState.Recovering
                || statusFilter == "准备撤离" && (patient.record.state == HistoricalReliefPatientState.ReadyToDepart
                    || patient.record.state == HistoricalReliefPatientState.Departing)
                || statusFilter == "已获救撤离" && patient.record.state == HistoricalReliefPatientState.Evacuated
                || statusFilter == "已死亡" && patient.record.state == HistoricalReliefPatientState.Deceased;
            if (!statusMatches || (factionFilter != null && (patient.record.originalFaction?.Name ?? "未知阵营") != factionFilter)
                || (treatmentFilter == 0 && patient.record.receivedPlayerTreatment)
                || (treatmentFilter == 1 && !patient.record.receivedPlayerTreatment)) return false;
            if (filter.NullOrEmpty()) return true;
            string haystack = (patient.record?.pawn?.LabelShort ?? "") + " "
                + (patient.record?.originalFaction?.Name ?? "") + " " + patient.status + " " + patient.injurySummary;
            return haystack.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private static string UrgencyLabel(HistoricalReliefUrgency urgency)
        {
            switch (urgency)
            {
                case HistoricalReliefUrgency.Critical: return "急需救治";
                case HistoricalReliefUrgency.Urgent: return "需要尽快治疗";
                case HistoricalReliefUrgency.Stable: return "稳定";
                case HistoricalReliefUrgency.Recovering: return "康复中";
                case HistoricalReliefUrgency.ReadyToDepart: return "准备撤离";
                default: return "已结束";
            }
        }

        private static void DrawProgressBar(Rect rect, HistoricalReliefViewSnapshot snapshot)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.13f, 0.14f, 0.15f));
            if (snapshot == null || snapshot.initialPatientCount <= 0) return;
            int critical = snapshot.patients.Count(patient => (patient.urgency == HistoricalReliefUrgency.Critical
                || patient.urgency == HistoricalReliefUrgency.Urgent)
                && patient.record?.state != HistoricalReliefPatientState.ReceivingTreatment
                && patient.record?.state != HistoricalReliefPatientState.ReadyToDepart
                && patient.record?.state != HistoricalReliefPatientState.Departing
                && patient.record?.state != HistoricalReliefPatientState.Evacuated
                && patient.record?.state != HistoricalReliefPatientState.Deceased
                && patient.record?.state != HistoricalReliefPatientState.Withdrawn);
            int[] segments = { snapshot.evacuatedPatientCount, snapshot.departingPatientCount,
                snapshot.treatingPatientCount, critical,
                Math.Max(0, snapshot.initialPatientCount - snapshot.evacuatedPatientCount
                    - snapshot.departingPatientCount - snapshot.treatingPatientCount - critical) };
            Color[] colors = { new Color(0.28f, 0.62f, 0.39f), new Color(0.37f, 0.65f, 0.75f),
                new Color(0.83f, 0.67f, 0.26f), new Color(0.75f, 0.28f, 0.25f),
                new Color(0.40f, 0.41f, 0.43f) };
            float x = rect.x;
            for (int i = 0; i < segments.Length; i++)
            {
                float segmentWidth = i == segments.Length - 1
                    ? Mathf.Max(0f, rect.xMax - x)
                    : rect.width * segments[i] / snapshot.initialPatientCount;
                if (segmentWidth <= 0f) continue;
                Widgets.DrawBoxSolid(new Rect(x, rect.y, segmentWidth, rect.height), colors[i]);
                x += segmentWidth;
            }
        }

        private static List<HistoricalReliefDoctorReport> BuildDoctorReports(HistoricalReliefInstance relief)
        {
            Dictionary<Pawn, HistoricalReliefDoctorReport> reports = new Dictionary<Pawn, HistoricalReliefDoctorReport>();
            foreach (HistoricalReliefPatientRecord patient in relief?.patients ?? new List<HistoricalReliefPatientRecord>())
            foreach (HistoricalReliefDoctorTreatmentRecord contribution in patient?.doctorTreatmentRecords
                ?? new List<HistoricalReliefDoctorTreatmentRecord>())
            {
                Pawn doctor = contribution?.doctor;
                if (doctor == null) continue;
                if (!reports.TryGetValue(doctor, out HistoricalReliefDoctorReport report))
                    reports[doctor] = report = new HistoricalReliefDoctorReport { doctor = doctor };
                report.differentPatients++;
                report.effectiveTreatments += contribution.effectiveTreatments;
                if (patient.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment)
                    report.treatedPatientsEvacuated++;
            }
            return reports.Values.OrderByDescending(report => report.differentPatients).ToList();
        }

        private static void DrawReliefReport(Rect rect, float width, ref float y, HistoricalReliefReport report)
        {
            Widgets.Label(new Rect(0f, y, width, 28f), "救援成果报告 · " + ReliefEntryStatusFromReport(report.finalState));
            y += 34f;
            Widgets.Label(new Rect(0f, y, width, 24f), "所属历史事件：" + (report.eventLabel ?? report.historicalEventId)); y += 25f;
            Widgets.Label(new Rect(0f, y, width, 24f), "地点：" + (report.locationLabel ?? "未知")); y += 25f;
            Widgets.Label(new Rect(0f, y, width, 24f), "登记伤员：" + report.initialPatients
                + "　接受玩家治疗：" + report.treatedPatients); y += 25f;
            Widgets.Label(new Rect(0f, y, width, 24f), "获救并撤离：" + report.successfullyEvacuatedPatients
                + "　自行康复撤离：" + report.naturallyEvacuatedPatients); y += 25f;
            Widgets.Label(new Rect(0f, y, width, 24f), "死亡：" + report.deceasedPatients
                + "　退出救援：" + report.withdrawnPatients + "　结束时未完成：" + report.unresolvedPatients); y += 30f;
            Widgets.Label(new Rect(0f, y, width, 24f), "参与救援殖民者：" + report.participatingColonists
                + "　记录消耗医药：" + report.medicineConsumed); y += 27f;
            string narrative = report.successfullyEvacuatedPatients > 0
                ? "这场战争的历史结果已经无法改变。但有 " + report.successfullyEvacuatedPatients
                    + " 名伤员接受了你们的医疗援助，并最终得以离开战场。"
                : report.treatedPatients > 0 ? "虽然本次救援未能使伤员在结算前成功撤离，但你们仍曾为伤者提供医疗援助。"
                    : "本次战后救援已经结束。历史将继续向前。";
            Widgets.Label(new Rect(0f, y, width, Mathf.Max(50f, Text.CalcHeight(narrative, width))), narrative);
            y += Mathf.Max(56f, Text.CalcHeight(narrative, width) + 6f);
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            List<HumanitarianContributionRecord> contributionRecords = legacy?.Contributions
                .Where(record => record.sourceReportId == report.reliefInstanceId).ToList()
                ?? new List<HumanitarianContributionRecord>();
            if (legacy == null || !StatisticsProcessed(report, legacy))
            {
                Widgets.Label(new Rect(0f, y, width, 24f), "人道主义贡献：结算处理中。");
                y += 27f;
            }
            else
            {
                int reputation = contributionRecords.Sum(record => Math.Max(0, record.reputationAwarded));
                int crossFactionReward = contributionRecords.FirstOrDefault(record =>
                    record.contributionType == HumanitarianContributionType.CrossFactionMedicalRelief)?.reputationAwarded ?? 0;
                Widgets.Label(new Rect(0f, y, width, 24f), "本次人道主义贡献：成功救援声望 "
                    + (contributionRecords.FirstOrDefault(record => record.contributionType ==
                        HumanitarianContributionType.HistoricalPatientEvacuated)?.reputationAwarded ?? 0)
                    + " · 跨阵营奖励 " + crossFactionReward + " · 合计 " + reputation);
                y += 24f;
                Widgets.Label(new Rect(0f, y, width, 24f), "结算后累计声望：" + legacy.Statistics.totalReputation
                    + " · 当前荣誉：" + (legacy.CurrentRank?.title ?? "尚无荣誉称号"));
                y += 24f;
                List<string> unlocked = legacy.AchievementUnlocks.Where(item => item.sourceReportId == report.reliefInstanceId)
                    .Select(item => DefDatabase<HumanitarianAchievementDef>.GetNamedSilentFail(item.achievementDefName)?.label
                        ?? item.achievementDefName).ToList();
                Widgets.Label(new Rect(0f, y, width, 24f), unlocked.Count > 0
                    ? "本次解锁成就：" + string.Join("、", unlocked) : "本次没有新解锁成就。");
                y += 27f;
            }
            foreach (HistoricalReliefFactionReport faction in report.factions ?? new List<HistoricalReliefFactionReport>())
            {
                Widgets.Label(new Rect(0f, y, width, 23f), (faction.factionLabel ?? "未知阵营") + "　登记 "
                    + faction.registered + "　治疗 " + faction.treated + "　获救 " + faction.evacuatedAfterTreatment
                    + "　自行撤离 " + faction.naturallyEvacuated + "　死亡 " + faction.deceased
                    + "　退出 " + faction.withdrawn + "　未完成 " + faction.unresolved);
                y += 23f;
            }
            Widgets.Label(new Rect(0f, y, width, 28f), "救援持续：" + Math.Max(0, report.endTick - report.startTick) / 60000
                + "天 " + (Math.Max(0, report.endTick - report.startTick) % 60000) / 2500 + "小时");
            y += 30f;
            foreach (HistoricalReliefDoctorReport doctor in report.doctors ?? new List<HistoricalReliefDoctorReport>())
            {
                Widgets.Label(new Rect(0f, y, width, 23f), (doctor.doctorNameSnapshot
                    ?? doctor.doctor?.LabelShort ?? "殖民者") + "　治疗 "
                    + doctor.differentPatients + " 人　有效治疗 " + doctor.effectiveTreatments + " 次　参与获救撤离 "
                    + doctor.treatedPatientsEvacuated + " 人");
                y += 23f;
            }
        }

        private static bool StatisticsProcessed(HistoricalReliefReport report, WorldComponent_HumanitarianLegacy legacy) =>
            legacy.Statistics.processedReliefReportIds.Contains(report.reliefInstanceId);

        private static string ReliefEntryStatusFromReport(HistoricalReliefState state) =>
            state == HistoricalReliefState.Completed ? "救援已完成" : state == HistoricalReliefState.Aborted ? "救援已中止" : "救援已结束";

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

        private static string NarrativeStatusLabel(HistoricalEventInstance instance)
        {
            if (instance == null) return "未知";
            if (instance.state == HistoricalEventState.Scheduled) return "尚未发生";
            if (instance.state == HistoricalEventState.Completed) return "已发生";
            if (instance.state == HistoricalEventState.Resolving) return "正在记录";
            return "正在记录";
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
