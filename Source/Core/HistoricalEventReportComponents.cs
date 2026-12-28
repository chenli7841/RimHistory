using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalReportUpdateEntry : IExposable
    {
        public string updateId;
        public string relatedSubQuestId;
        public string title;
        public string description;
        public int recordedTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref updateId, "updateId");
            Scribe_Values.Look(ref relatedSubQuestId, "relatedSubQuestId");
            Scribe_Values.Look(ref title, "title");
            Scribe_Values.Look(ref description, "description");
            Scribe_Values.Look(ref recordedTick, "recordedTick", -1);
        }
    }

    public static class HistoricalReportUpdateService
    {
        public static void Record(HistoricalEventInstance instance, string updateId, string subQuestId,
            string title, string description, int tick)
        {
            if (instance?.finalReport == null || updateId.NullOrEmpty() || tick < 0) return;
            instance.reportUpdates = instance.reportUpdates ?? new List<HistoricalReportUpdateEntry>();
            if (instance.reportUpdates.Any(item => item != null && item.updateId == updateId)) return;
            instance.reportUpdates.Add(new HistoricalReportUpdateEntry
            {
                updateId = updateId,
                relatedSubQuestId = subQuestId,
                title = title,
                description = description,
                recordedTick = tick
            });
        }
    }

    /// <summary>A persisted record of a scene phase that actually began.</summary>
    public sealed class HistoricalTimelineEntry : IExposable
    {
        public string entryId;
        public string title;
        public int sequence;
        public int occurredTick = -1;
        public int phase = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref entryId, "entryId");
            Scribe_Values.Look(ref title, "title");
            Scribe_Values.Look(ref sequence, "sequence", 0);
            Scribe_Values.Look(ref occurredTick, "occurredTick", -1);
            Scribe_Values.Look(ref phase, "phase", -1);
        }
    }

    public static class HistoricalEventTimelineService
    {
        public static void RecordScenePhase(HistoricalEventInstance instance,
            HistoricalAccessionSceneRuntime runtime, int phase, int occurredTick)
        {
            if (instance == null || runtime == null || occurredTick < 0) return;
            runtime.timeline = runtime.timeline ?? new List<HistoricalTimelineEntry>();
            string id = "scene-phase-" + phase;
            if (runtime.timeline.Any(entry => entry != null && entry.entryId == id)) return;
            runtime.timeline.Add(new HistoricalTimelineEntry
            {
                entryId = id,
                title = PhaseTitle(phase),
                phase = phase,
                occurredTick = occurredTick,
                sequence = runtime.timeline.Count == 0 ? 0 : runtime.timeline.Max(entry => entry.sequence) + 1
            });
            AddInstanceEntry(instance, id, PhaseTitle(phase), phase, occurredTick);
        }

        public static void RecordBattlePhase(HistoricalEventInstance instance, HistoricalBattlePhase phase, long occurredTick)
        {
            if (instance == null || occurredTick < 0) return;
            string id = "battle-phase-" + phase;
            string title;
            switch (phase)
            {
                case HistoricalBattlePhase.MainBattle: title = "历史军队开始交战"; break;
                case HistoricalBattlePhase.RoyalArmyWeakening: title = "周王室军队逐渐受挫"; break;
                case HistoricalBattlePhase.BodyguardsEngaged: title = "王室近卫投入战斗"; break;
                case HistoricalBattlePhase.CommanderExposed: title = "历史指挥官进入可接战阶段"; break;
                case HistoricalBattlePhase.BattleFinished: title = "历史战斗阶段结束"; break;
                case HistoricalBattlePhase.Aborted: title = "历史战斗控制结束"; break;
                default: return;
            }
            AddInstanceEntry(instance, id, title, (int)phase, (int)occurredTick);
        }

        public static void RecordEventStart(HistoricalEventInstance instance, HistoricalEventDef definition, long tick)
        {
            if (definition == null) return;
            AddInstanceEntry(instance, "event-start", definition.label + "开始", -1, (int)tick);
        }

        public static void RecordEventCompletion(HistoricalEventInstance instance, HistoricalEventDef definition, long tick)
        {
            if (definition == null) return;
            AddInstanceEntry(instance, "event-completed", definition.label + "完成结算", -1, (int)tick);
        }

        private static void AddInstanceEntry(HistoricalEventInstance instance, string id, string title, int phase, int tick)
        {
            instance.timelineEntries = instance.timelineEntries ?? new List<HistoricalTimelineEntry>();
            if (instance.timelineEntries.Any(entry => entry != null && entry.entryId == id)) return;
            instance.timelineEntries.Add(new HistoricalTimelineEntry
            {
                entryId = id, title = title, phase = phase, occurredTick = tick,
                sequence = instance.timelineEntries.Count == 0 ? 0 : instance.timelineEntries.Max(entry => entry.sequence) + 1
            });
        }

        public static string PhaseTitle(int phase)
        {
            switch (phase)
            {
                case 0: return "臣属与郑人集结";
                case 1: return "王室之难后的郑国";
                case 2: return "公子掘突进入仪式场地";
                case 3: return "郑人拥立公子掘突";
                case 4: return "新君接受臣属";
                case 5: return "仪式结束，参与者离场";
                case 6: return "即位宴席举行";
                default: return "历史场景阶段";
            }
        }
    }

    public static class HistoricalEventReportComponentRenderer
    {
        public static bool HasData(HistoricalEventInstance instance)
        {
            return instance != null && (instance.state != HistoricalEventState.Scheduled
                || instance.finalReport != null || (instance.accessionScene?.timeline?.Count ?? 0) > 0);
        }

        public static float GetContentHeight(float width, HistoricalEventInstance instance)
        {
            if (!HasData(instance)) return 0f;
            float height = 0f;
            HistoricalEventDef def = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(instance.eventId);
            bool completed = instance.state == HistoricalEventState.Completed;
            if (completed && OutcomeOccurred(instance) && !string.IsNullOrWhiteSpace(def?.outcomeDescription))
                height += LineHeight("历史结果：" + def.outcomeDescription, width);
            height += 40f;
            List<HistoricalTimelineEntry> timeline = Timeline(instance);
            if (timeline.Count > 0)
            {
                height += 28f;
                foreach (HistoricalTimelineEntry entry in timeline)
                    height += LineHeight(DateText(entry.occurredTick) + "  " + entry.title, width);
            }
            string battleReport = HistoricalEventManager.Current?.GetBattleRecordText(instance);
            if (DefDatabase<HistoricalEventDef>.GetNamedSilentFail(instance.eventId)?.eventType == "HistoricalBattle"
                && !battleReport.NullOrEmpty()) height += LineHeight("战场记录：" + battleReport, width);
            HistoricalEventFinalReport report = instance.finalReport;
            if (completed && def?.IsNarrativePresentation != true)
            {
                height += 44f;
                if (report?.witnessNames?.Count > 0) height += LineHeight("见证殖民者：" + string.Join("、", report.witnessNames), width);
            }
            List<HistoricalSubQuestDisplayData> subquests = HistoricalSubQuestDisplayDataProvider.ForEvent(instance);
            foreach (HistoricalSubQuestDisplayData data in subquests.Where(item => item != null))
                height += LineHeight(data.title + "：" + data.status + (data.result.NullOrEmpty() ? string.Empty : "，" + data.result), width);
            if (instance.reportUpdates?.Count > 0)
            {
                height += 28f;
                foreach (HistoricalReportUpdateEntry update in instance.reportUpdates.Where(item => item != null))
                    height += LineHeight(DateText(update.recordedTick) + "  " + update.title + "：" + update.description, width);
            }
            return height;
        }

        public static float Draw(float width, float y, HistoricalEventInstance instance)
        {
            if (!HasData(instance)) return y;
            HistoricalEventDef def = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(instance.eventId);
            bool completed = instance.state == HistoricalEventState.Completed;
            if (completed && OutcomeOccurred(instance) && !string.IsNullOrWhiteSpace(def?.outcomeDescription))
                y = DrawLine(width, y, "历史结果：" + def.outcomeDescription);
            HistoricalEventFinalReport report = instance.finalReport;
            string status = completed ? "历史事件已完成" : "历史事件正在进行";
            if (report == null && completed) status = "历史事件已完成，部分旧存档记录不可用";
            else if (report != null) status += " · 最终记录已保存";
            y = DrawLine(width, y, "事件报告：" + status);

            List<HistoricalTimelineEntry> timeline = Timeline(instance);
            if (timeline.Count > 0)
            {
                Widgets.Label(new Rect(0f, y, width, 26f), "实际发生经过"); y += 28f;
                foreach (HistoricalTimelineEntry entry in timeline)
                    y = DrawLine(width, y, DateText(entry.occurredTick) + "  " + entry.title);
            }
            else if (instance.accessionScene?.started == true)
                y = DrawLine(width, y, "暂无可恢复的阶段时间记录。旧存档可能只保存了当前阶段。");
            string battleReport = HistoricalEventManager.Current?.GetBattleRecordText(instance);
            if (DefDatabase<HistoricalEventDef>.GetNamedSilentFail(instance.eventId)?.eventType == "HistoricalBattle"
                && !battleReport.NullOrEmpty())
                y = DrawLine(width, y, "战场记录：" + battleReport);

            if (completed && def?.IsNarrativePresentation != true)
            {
                y = DrawLine(width, y, "见证结果：" + WitnessLabel(report?.witnessResult ?? instance.witnessStatus));
                List<string> names = report?.witnessNames?.Where(name => !name.NullOrEmpty()).Distinct().ToList()
                    ?? new List<string>();
                if (names.Count > 0) y = DrawLine(width, y, "见证殖民者：" + string.Join("、", names));
                else if (instance.firstHandRecordUnlocked && report == null)
                    y = DrawLine(width, y, "第一手历史记录已解锁。旧存档没有保存具体见证者名单。");
                else if (report == null)
                    y = DrawLine(width, y, "暂无完整见证记录。");
            }

            List<HistoricalSubQuestDisplayData> subquests = HistoricalSubQuestDisplayDataProvider.ForEvent(instance);
            foreach (HistoricalSubQuestDisplayData data in subquests.Where(item => item != null))
            {
                string line = data.title + "：" + data.status;
                if (!data.result.NullOrEmpty()) line += "，" + data.result;
                y = DrawLine(width, y, line);
            }
            if (instance.reportUpdates?.Count > 0)
            {
                Widgets.Label(new Rect(0f, y, width, 26f), "后续纪事"); y += 28f;
                foreach (HistoricalReportUpdateEntry update in instance.reportUpdates.Where(item => item != null)
                    .OrderBy(item => item.recordedTick))
                    y = DrawLine(width, y, DateText(update.recordedTick) + "  " + update.title + "：" + update.description);
            }
            return y;
        }

        private static List<HistoricalTimelineEntry> Timeline(HistoricalEventInstance instance)
        {
            IEnumerable<HistoricalTimelineEntry> entries = instance?.finalReport?.timelineEntries;
            if (entries == null || !entries.Any()) entries = instance?.timelineEntries;
            if (entries == null || !entries.Any()) entries = instance?.accessionScene?.timeline;
            return (entries ?? Enumerable.Empty<HistoricalTimelineEntry>()).Where(entry => entry != null)
                .OrderBy(entry => entry.sequence).ToList();
        }

        private static string DateText(int tick) => tick < 0 ? "时间未记录" : HistoricalCalendar.FormatDateTime(tick);
        private static bool OutcomeOccurred(HistoricalEventInstance instance) => instance?.finalReport?.historicalOutcomeOccurred == true
            || instance?.historicalGoalAchieved == true || instance?.resultApplied == true;
        private static string WitnessLabel(HistoricalWitnessStatus status)
        {
            switch (status)
            {
                case HistoricalWitnessStatus.Witnessed: return "已亲历历史";
                case HistoricalWitnessStatus.PartiallyWitnessed: return "已亲历部分历史场景";
                case HistoricalWitnessStatus.Missed: return "本次历史事件未亲历";
                case HistoricalWitnessStatus.Pending: return "暂无完整见证记录";
                default: return "暂无完整见证记录";
            }
        }

        private static float DrawLine(float width, float y, string text)
        {
            float height = Mathf.Max(24f, Text.CalcHeight(text ?? string.Empty, width));
            Widgets.Label(new Rect(0f, y, width, height), text ?? string.Empty);
            return y + height + 4f;
        }

        private static float LineHeight(string text, float width) => Mathf.Max(24f, Text.CalcHeight(text ?? string.Empty, width)) + 4f;
    }

    public sealed class HistoricalDialogueLogSectionRenderer : IHistoricalDetailSectionRenderer
    {
        private static readonly Dictionary<string, string> Filters = new Dictionary<string, string>();
        private sealed class RecordCache
        {
            public int count;
            public int lastSequence;
            public int lastTick;
            public List<HistoricalDialogueRecord> records;
        }
        private static readonly Dictionary<string, RecordCache> RecordCaches = new Dictionary<string, RecordCache>();
        public string SectionType => "DialogueLog";
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            context?.HistoricalEventInstance != null;
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            List<HistoricalDialogueRecord> records = Records(context?.HistoricalEventInstance);
            string key = context?.HistoricalEventInstanceId ?? string.Empty;
            string filter = Filters.TryGetValue(key, out string saved) ? saved : "全部";
            records = Filter(records, filter);
            float height = 30f + 34f;
            int groupCount = records.Count == 0 ? 0 : 1 + records.Zip(records.Skip(1),
                (first, next) => first.scenePhase != next.scenePhase).Count(changed => changed);
            height += groupCount * 24f;
            height += records.Count == 0 ? 48f : records.Sum(record => Mathf.Max(28f,
                Text.CalcHeight(Format(record, context?.HistoricalEventInstance?.eventId), Mathf.Max(1f, width - 8f))) + 4f);
            return height;
        }
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            HistoricalEventInstance instance = context?.HistoricalEventInstance;
            string key = context?.HistoricalEventInstanceId ?? string.Empty;
            if (!Filters.TryGetValue(key, out string filter)) filter = "全部";
            string[] categories = { "全部", "剧情对白", "人物反馈", "旁白", "其他" };
            float buttonWidth = Mathf.Max(56f, (rect.width - 4f) / categories.Length);
            for (int i = 0; i < categories.Length; i++)
                if (Widgets.ButtonText(new Rect(rect.x + i * buttonWidth, rect.y, buttonWidth - 3f, 26f), categories[i]))
                { filter = categories[i]; Filters[key] = filter; }
            float y = rect.y + 30f;
            Widgets.Label(new Rect(rect.x, y, rect.width, 32f), "人物对白为游戏剧情演绎，并非史书记载原话。显示顺序依据实际记录。");
            y += 34f;
            List<HistoricalDialogueRecord> records = Filter(Records(instance), filter);
            if (records.Count == 0)
            {
                Widgets.Label(new Rect(rect.x, y, rect.width, 42f), instance?.state == HistoricalEventState.Completed
                    ? "暂无已保存的对白或人物反馈记录。" : "尚无已记录的现场对白或人物反馈。");
                return;
            }
            int lastPhase = int.MinValue;
            foreach (HistoricalDialogueRecord record in records)
            {
                if (record.scenePhase != lastPhase)
                {
                    string groupTitle = record.scenePhase < 0 ? "现场人物反馈与旁白"
                        : instance?.eventId == HistoricalAccessionDialogueService.EventId
                            ? HistoricalEventTimelineService.PhaseTitle(record.scenePhase)
                            : "第" + (record.scenePhase + 1) + "阶段";
                    Widgets.Label(new Rect(rect.x, y, rect.width, 22f), groupTitle);
                    y += 24f;
                    lastPhase = record.scenePhase;
                }
                string body = Format(record, instance?.eventId);
                float height = Mathf.Max(28f, Text.CalcHeight(body, rect.width - 8f));
                Widgets.Label(new Rect(rect.x + 4f, y, rect.width - 8f, height), body);
                y += height + 4f;
            }
        }

        private static List<HistoricalDialogueRecord> Records(HistoricalEventInstance instance)
        {
            List<HistoricalDialogueRecord> source = instance?.dialogueState?.records;
            if (source == null || source.Count == 0) source = instance?.finalReport?.dialogueRecords;
            source = source ?? new List<HistoricalDialogueRecord>();
            string key = instance?.eventId + "@" + instance?.scheduledTick;
            if (RecordCaches.TryGetValue(key, out RecordCache cached) && cached.count == source.Count
                && cached.lastSequence == (source.Count == 0 || source[source.Count - 1] == null ? -1 : source[source.Count - 1].sequence)
                && cached.lastTick == (source.Count == 0 || source[source.Count - 1] == null ? -1 : source[source.Count - 1].occurredTick))
                return cached.records;
            List<HistoricalDialogueRecord> sorted = source.Where(record => record != null)
                .OrderBy(record => record.occurredTick < 0 ? int.MaxValue : record.occurredTick)
                .ThenBy(record => record.sequence).ToList();
            RecordCaches[key] = new RecordCache
            {
                count = source.Count,
                lastSequence = source.Count == 0 || source[source.Count - 1] == null ? -1 : source[source.Count - 1].sequence,
                lastTick = source.Count == 0 || source[source.Count - 1] == null ? -1 : source[source.Count - 1].occurredTick,
                records = sorted
            };
            return sorted;
        }
        private static List<HistoricalDialogueRecord> Filter(List<HistoricalDialogueRecord> records, string filter)
        {
            if (filter == "全部") return records;
            return records.Where(record =>
            {
                string category = record.category ?? string.Empty;
                if (filter == "人物反馈") return category.IndexOf("feedback", StringComparison.OrdinalIgnoreCase) >= 0
                    || category.Equals("Dynamic", StringComparison.OrdinalIgnoreCase)
                    || category.Contains("反馈");
                if (filter == "旁白") return category.IndexOf("ambient", StringComparison.OrdinalIgnoreCase) >= 0
                    || category.Contains("旁白");
                if (filter == "剧情对白") return category.IndexOf("script", StringComparison.OrdinalIgnoreCase) >= 0
                    || category.Contains("剧情") || category.Contains("对话");
                return !category.Equals("Dynamic", StringComparison.OrdinalIgnoreCase)
                    && !category.Equals("Ambient", StringComparison.OrdinalIgnoreCase)
                    && !category.Equals("Scripted", StringComparison.OrdinalIgnoreCase)
                    && category.IndexOf("feedback", StringComparison.OrdinalIgnoreCase) < 0
                    && category.IndexOf("script", StringComparison.OrdinalIgnoreCase) < 0
                    && category.IndexOf("ambient", StringComparison.OrdinalIgnoreCase) < 0;
            }).ToList();
        }
        private static string Format(HistoricalDialogueRecord record, string eventId)
        {
            string speaker = record.speakerDisplayName.NullOrEmpty() ? "未能确定发言者" : record.speakerDisplayName;
            string date = record.occurredTick < 0 ? "时间未记录" : HistoricalCalendar.FormatDateTime(record.occurredTick);
            string visibility = record.wasDisplayedOnMap ? "" : "（记录已保存，地图上未显示气泡" +
                (record.notDisplayedReason.NullOrEmpty() ? "" : "：" + record.notDisplayedReason) + "）";
            return "【" + date + "】" + speaker + "：" + (record.text ?? string.Empty) + visibility;
        }
    }

    public sealed class HistoricalReportSectionRenderer : IHistoricalDetailSectionRenderer
    {
        public string SectionType => "HistoricalReport";
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalEventReportComponentRenderer.HasData(context?.HistoricalEventInstance);
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalEventReportComponentRenderer.GetContentHeight(width, context?.HistoricalEventInstance);
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalEventReportComponentRenderer.Draw(rect.width, rect.y, context?.HistoricalEventInstance);
    }
}
