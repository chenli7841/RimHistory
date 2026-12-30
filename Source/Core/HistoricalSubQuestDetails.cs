using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using RimHistory.Core.DynamicPopulation;

namespace RimHistory.Core
{
    public sealed class HistoricalSubQuestProgressItem
    {
        public string label;
        public int value;
        public int target;
    }

    public sealed class HistoricalSubQuestDisplayData
    {
        public string stableId;
        public string title;
        public string shortDescription;
        public string background;
        public string completionGuide;
        public string status;
        public bool optional;
        public bool completed;
        public bool closed;
        public bool progressAvailable;
        public string availabilityNote;
        public string deadline;
        public string result;
        public readonly List<string> requirements = new List<string>();
        public readonly List<string> diagnostics = new List<string>();
        public readonly List<HistoricalSubQuestProgressItem> progress = new List<HistoricalSubQuestProgressItem>();
    }

    /// <summary>Read-only adapters over the existing optional task records.</summary>
    public static class HistoricalSubQuestDisplayDataProvider
    {
        public static List<HistoricalSubQuestDisplayData> ForEvent(HistoricalEventInstance instance)
        {
            List<HistoricalSubQuestDisplayData> result = new List<HistoricalSubQuestDisplayData>();
            if (instance == null) return result;
            HistoricalVillageHousingSubQuestDef housingDef = VillageHousingSubQuestService.ConfigurationFor(instance);
            if (housingDef != null)
                result.Add(ForHousing(instance, housingDef, VillageHousingSubQuestService.ProjectFor(instance)?.HousingSubQuest));
            if (instance.humanitarianRelief != null && instance.humanitarianRelief.initialEligiblePatients > 0)
                result.Add(ForRelief(instance));
            if (instance.historicalBurial != null)
                result.Add(ForBurial(instance));
            foreach (HistoricalCeremonialBurialTask task in HistoricalCeremonialBurialService.TasksFor(instance))
                if (task != null) result.Add(ForCeremonialBurial(task));
            return result;
        }

        public static HistoricalSubQuestDisplayData ForSelected(HistoricalDetailContext context)
        {
            HistoricalEventInstance parent = context?.ParentHistoricalEvent ?? context?.HistoricalEventInstance;
            object selected = context?.SelectedSubQuest;
            if (parent == null || selected == null) return null;
            if (selected is VillageHousingSubQuestRuntime housing)
                return ForHousing(parent, VillageHousingSubQuestService.ConfigurationFor(parent), housing);
            if (selected is HistoricalVillageHousingSubQuestDef housingDef)
                return ForHousing(parent, housingDef, VillageHousingSubQuestService.ProjectFor(parent)?.HousingSubQuest);
            if (selected is HistoricalReliefInstance) return ForRelief(parent);
            if (selected is HistoricalBurialTask) return ForBurial(parent);
            if (selected is HistoricalCeremonialBurialTask ceremonial) return ForCeremonialBurial(ceremonial);
            return null;
        }

        private static HistoricalSubQuestDisplayData ForHousing(HistoricalEventInstance instance,
            HistoricalVillageHousingSubQuestDef definition, VillageHousingSubQuestRuntime task)
        {
            if (definition == null) return null;
            bool available = task != null && task.Activated;
            bool completed = task?.Completed == true || task?.Status == VillageHousingSubQuestStatus.Completed;
            bool closed = task?.Status == VillageHousingSubQuestStatus.ClosedIncomplete;
            int target = Math.Max(1, task?.TargetPopulation > 0 ? task.TargetPopulation : definition.targetPopulation);
            var data = new HistoricalSubQuestDisplayData
            {
                stableId = "village_housing", title = "安居之所", optional = true,
                shortDescription = "为 " + target + " 名村民提供符合条件的住宅及睡眠位置。有效容量增加后，村民会分批抵达并入住。",
                background = "郑邑将有一批村民陆续迁入。你可以在指定住宅建设区内修建能够遮风避雨的住所，帮助他们在动荡时期安居。",
                completionGuide = "在指定住宅建设区域内修建符合条件的房屋，并提供足够的有效睡眠位置。无需一次建完，村民会按现有安置机制逐步抵达；全部目标村民入住后任务自动完成。",
                status = completed ? "已完成" : closed ? "已结束，未全部完成" : available
                    ? task.Status == VillageHousingSubQuestStatus.ReceivingVillagers ? "村民正在入住" : "筹备中"
                    : instance.state == HistoricalEventState.Completed ? "未激活" : "可选，尚未激活",
                completed = completed, closed = closed,
                progressAvailable = available,
                availabilityNote = available ? "当前显示任务系统最近一次记录的进度。" : "抵达郑邑并激活子任务后，现场进度才可读取。",
                deadline = definition.allowCompletionAfterParentEvent
                    ? "没有固定的历史日期截止时间。子任务可在即位事件结束后继续进行，直至现有村庄任务关闭。"
                    : "需要在郑武公即位事件结束前完成。",
                result = completed && task.FinalHousedVillagerCount >= 0 ? "任务完成时成功安置村民：" + task.FinalHousedVillagerCount + "人。"
                    : closed && task.FinalHousedVillagerCount >= 0 ? "任务结束时成功安置村民：" + task.FinalHousedVillagerCount + "人。"
                    : completed || closed ? "暂无完整历史人数记录。" : null
            };
            data.requirements.Add("计划安置村民：" + target + "人。");
            data.requirements.Add("住宅须位于指定建设区内，具备完整墙壁、可通行的门和完整屋顶；每间房屋至少有 " + definition.minimumRoomArea + " 格室内空间。");
            if (definition.requiredRoofCoverage > 0f)
                data.requirements.Add("屋顶覆盖率至少为 " + Mathf.RoundToInt(definition.requiredRoofCoverage * 100f) + "%。");
            data.requirements.Add("住宅内须有村民可用且能够抵达的睡眠位置；可用床铺或睡眠点。");
            data.requirements.Add(definition.requireArtificialFloor ? "住宅地面必须铺设人工地板。" : "住宅不要求铺设人工地板。");
            if (definition.requireTemperatureComfort) data.requirements.Add("住宅温度必须满足现有舒适范围要求。");
            data.requirements.Add("不要求固定住宅栋数；多名村民可以住在同一住宅，按有效睡眠位置计数。");
            data.requirements.Add(definition.allowDoubleBeds ? "允许双人床按实际睡眠位置数计入。" : "双人床最多按一个睡眠位置计入。");
            if (definition.allowSleepingSpots) data.requirements.Add("符合条件的睡眠点也可计入有效睡眠位置。");
            if (target == 16 && definition.allowDoubleBeds)
                data.requirements.Add("可选布局示例：4栋住宅、每栋4个睡眠位置；8栋、每栋2个；或16栋、每栋1个。也可采用其他布局，这些示例不是硬性要求。");
            if (DefDatabase<VillageFoodSupplyDef>.AllDefsListForReading.Any(item => item?.villageId == definition.villageId))
                data.requirements.Add("额外食物供应属于自愿帮助，不是完成安置的条件；村民也可依靠自备干粮生活。");
            if (!available) return data;

            data.progress.Add(new HistoricalSubQuestProgressItem { label = "已入住村民", value = task.HousedVillagerCount, target = target });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "有效睡眠位置", value = task.TotalValidSleepingSlots, target = target });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "有效住宅", value = task.ValidHouseCount, target = 0 });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "已抵达村民", value = task.ArrivedVillagerCount, target = target });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "尚未抵达村民", value = Math.Max(0, target - task.ArrivedVillagerCount), target = 0 });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "正在前往住宅", value = task.PendingArrivalCount, target = 0 });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "尚无有效住所", value = task.UnhousedVillagerCount, target = 0 });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "尚可分配睡眠位置", value = task.AvailableSleepingSlots, target = 0 });
            VillageConstructionProject project = VillageHousingSubQuestService.ProjectFor(instance);
            CivilianSettlementState settlement = project == null ? null
                : Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile(instance.targetTileId);
            List<CivilianResidentRecord> householdResidents = (settlement?.Residents ?? new List<CivilianResidentRecord>())
                .Where(record => record != null && record.SettlementId == project?.VillageId
                    && !record.Dead && !record.Departed).ToList();
            int singles = householdResidents.Count(record => record.HouseholdType == "Single");
            int couples = householdResidents.Where(record => record.HouseholdType == "MarriedCouple"
                    && !string.IsNullOrEmpty(record.HouseholdId))
                .Select(record => record.HouseholdId).Distinct(StringComparer.Ordinal).Count();
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "单身村民", value = singles, target = 0 });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "夫妻家庭", value = couples, target = 0 });
            data.diagnostics.AddRange(task.DiagnosticNotes ?? new List<string>());
            if (data.diagnostics.Count == 0 && task.ValidHouseCount <= 0)
                data.diagnostics.Add("目前没有记录到有效住宅。请检查住宅位置、封闭性、屋顶、室内面积和入口条件。");
            else if (data.diagnostics.Count == 0 && task.TotalValidSleepingSlots < target)
                data.diagnostics.Add("还需要 " + (target - task.TotalValidSleepingSlots) + " 个有效睡眠位置。");
            else if (data.diagnostics.Count == 0 && task.PendingArrivalCount > 0) data.diagnostics.Add("已有村民正在前往住宅，请等待他们完成入住。");
            else if (data.diagnostics.Count == 0 && task.HousedVillagerCount < target) data.diagnostics.Add("有效睡眠位置已足够，村民会按现有到达间隔陆续出现。");
            return data;
        }

        private static HistoricalSubQuestDisplayData ForRelief(HistoricalEventInstance instance)
        {
            HistoricalReliefInstance task = instance?.humanitarianRelief;
            if (task == null) return null;
            HistoricalReliefReport report = task.report;
            int target = report?.initialPatients ?? task.initialEligiblePatients;
            int treated = report?.treatedPatients ?? task.patientsTendedByPlayer;
            int evacuated = report?.successfullyEvacuatedPatients ?? task.patientsSuccessfullyEvacuated;
            bool done = task.state == HistoricalReliefState.Completed;
            bool closed = task.state == HistoricalReliefState.Closed || task.state == HistoricalReliefState.Aborted;
            var data = new HistoricalSubQuestDisplayData
            {
                stableId = "humanitarian_relief", title = instance.Definition?.humanitarianReliefDef?.taskLabel ?? "战火之后的仁慈",
                shortDescription = "救治战场幸存伤员，并帮助康复者安全离开。", optional = true,
                background = instance.Definition?.humanitarianReliefDef?.taskDescription ?? string.Empty,
                completionGuide = "救援符合条件的历史伤员，提供治疗，并在他们恢复后协助撤离。具体救援行为由现有医疗与撤离机制记录。",
                status = done ? "已完成" : closed ? "已结束" : task.state == HistoricalReliefState.Active ? "救援进行中" : "等待救援任务开始",
                completed = done, closed = closed, progressAvailable = report != null || task.state == HistoricalReliefState.Active,
                availabilityNote = report != null ? "显示已保存的救援结果。" : "显示救援任务当前记录；未记录的患者不会被推算。",
                deadline = "没有独立的固定日期截止时间；任务按现有伤员状态及战场地图开放状态结束。",
                result = report != null ? "成功撤离：" + report.successfullyEvacuatedPatients + "人；接受治疗：" + report.treatedPatients + "人。" : null
            };
            data.requirements.Add("救助符合历史救援任务条件的伤员，并遵循现有医疗及离场机制。");
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "成功撤离", value = evacuated, target = target });
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "接受治疗", value = treated, target = target });
            return data;
        }

        private static HistoricalSubQuestDisplayData ForBurial(HistoricalEventInstance instance)
        {
            HistoricalBurialTask task = instance?.historicalBurial;
            if (task == null) return null;
            HistoricalBurialReport report = task.report;
            int target = report?.totalEligibleCorpses ?? task.burialRecords?.Count(record => record?.eligibleForBurialContribution == true) ?? task.initialEligibleCorpses;
            int buried = report?.successfullyBuried ?? task.burialRecords?.Count(record => record?.eligibleForBurialContribution == true && record.hasCompletedBurial) ?? 0;
            bool done = task.state == HistoricalBurialTaskState.Completed;
            bool closed = task.state == HistoricalBurialTaskState.Closed || task.state == HistoricalBurialTaskState.Aborted;
            var data = new HistoricalSubQuestDisplayData
            {
                stableId = "historical_burial", title = instance.Definition?.humanitarianBurialDef?.taskLabel ?? "逝者的安息",
                shortDescription = "安葬符合任务条件的历史士兵遗体，保留逝者尊严。", optional = true,
                background = "战事结束后，战场上的遗体仍需要妥善安置。", completionGuide = "将符合安葬条件的遗体放入允许的坟墓或石棺。实际完成记录由安葬任务维护。",
                status = done ? "安葬已完成" : closed ? "安葬已结束" : task.state == HistoricalBurialTaskState.Active ? "安葬进行中" : "等待遗体登记",
                completed = done, closed = closed, progressAvailable = task.report != null || task.state == HistoricalBurialTaskState.Active || task.burialRecords?.Count > 0,
                availabilityNote = report != null ? "显示已保存的安葬结果。" : "显示当前已登记遗体的安葬记录。",
                deadline = "没有独立的固定日期截止时间；任务按现有安葬及战场地图开放状态结束。",
                result = report != null ? "登记遗体：" + report.totalEligibleCorpses + "具；已安葬：" + report.successfullyBuried + "具。" : null
            };
            data.requirements.Add("只统计现有安葬任务登记且符合贡献条件的历史遗体。");
            data.progress.Add(new HistoricalSubQuestProgressItem { label = "已安葬遗体", value = buried, target = target });
            if (report != null) data.progress.Add(new HistoricalSubQuestProgressItem { label = "未安葬遗体", value = report.destroyedWithoutBurial + report.unavailableWithoutBurial + report.unresolvedAtClosure, target = 0 });
            return data;
        }

        private static HistoricalSubQuestDisplayData ForCeremonialBurial(HistoricalCeremonialBurialTask task)
        {
            HistoricalCeremonialBurialDef def = DefDatabase<HistoricalCeremonialBurialDef>.GetNamedSilentFail(task.defName);
            bool done = task.state == HistoricalCeremonialBurialState.Completed || task.hasEverCompleted;
            bool closed = task.state == HistoricalCeremonialBurialState.Closed || task.state == HistoricalCeremonialBurialState.Unavailable;
            return new HistoricalSubQuestDisplayData
            {
                stableId = "ceremonial:" + task.taskId,
                title = def?.taskTitle ?? task.characterNameSnapshot + "的礼葬",
                shortDescription = def?.taskDescription ?? "为重要历史人物完成礼葬。", optional = true,
                completionGuide = "按照礼葬任务记录完成专属陵寝及安葬要求。",
                status = done ? "已完成" : closed ? "已结束" : task.state == HistoricalCeremonialBurialState.UnderConstruction ? "陵寝建设中" : "筹备中",
                completed = done, closed = closed, progressAvailable = true,
                availabilityNote = "状态来自现有礼葬任务记录。", deadline = "未配置独立截止日期；请以礼葬任务当前开放状态为准。",
                result = done ? "礼葬已完成。" : null,
                requirements = { "完成任务配置的专属陵寝及安葬要求。" },
                progress = { new HistoricalSubQuestProgressItem { label = "礼葬状态", value = done ? 1 : 0, target = 1 } }
            };
        }
    }

    public static class HistoricalSubQuestDisplayRenderer
    {
        public static float DrawCompactProgress(Rect rect, HistoricalEventInstance instance, string stableId)
        {
            HistoricalSubQuestDisplayData data = HistoricalSubQuestDisplayDataProvider.ForEvent(instance)
                .FirstOrDefault(item => item.stableId == stableId);
            if (data == null) return 0f;
            float y = rect.y;
            Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "子任务状态：" + data.status);
            y += 25f;
            if (!data.progressAvailable)
            {
                float height = Mathf.Max(22f, Text.CalcHeight(data.availabilityNote, rect.width));
                Widgets.Label(new Rect(rect.x, y, rect.width, height), data.availabilityNote);
                return y - rect.y + height + 4f;
            }
            foreach (HistoricalSubQuestProgressItem item in data.progress.Take(2))
            {
                Widgets.Label(new Rect(rect.x, y, rect.width * .7f, 24f), item.label);
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(rect.x + rect.width * .7f, y, rect.width * .3f, 24f),
                    item.target > 0 ? item.value + " / " + item.target : item.value.ToString());
                Text.Anchor = TextAnchor.UpperLeft;
                y += 25f;
                if (item.target > 0)
                {
                    Widgets.FillableBar(new Rect(rect.x, y, rect.width, 12f), Mathf.Clamp01(item.value / (float)item.target));
                    y += 16f;
                }
            }
            return y - rect.y;
        }

        public static float GetSummaryHeight(float width, IReadOnlyList<HistoricalSubQuestDisplayData> items, bool showTitle = true)
        {
            if (items == null || items.Count == 0) return 0f;
            float height = showTitle ? 30f : 0f;
            foreach (HistoricalSubQuestDisplayData item in items)
            {
                height += 24f;
                HistoricalSubQuestProgressItem primary = item.progress.FirstOrDefault(progress => progress.target > 0);
                string summary = item.shortDescription + (primary == null ? string.Empty : "\n" + primary.label + "：" + primary.value + " / " + primary.target);
                height += Mathf.Max(24f, Text.CalcHeight(summary, Mathf.Max(1f, width - 8f))) + 34f;
            }
            return height;
        }

        public static float DrawSummary(Rect rect, HistoricalEventInstance instance, Action<string> openSubQuest, bool showTitle = true)
        {
            List<HistoricalSubQuestDisplayData> items = HistoricalSubQuestDisplayDataProvider.ForEvent(instance);
            if (items.Count == 0) return 0f;
            float y = rect.y;
            Text.Font = GameFont.Small;
            if (showTitle)
            {
                Widgets.Label(new Rect(rect.x, y, rect.width, 28f), "相关子任务");
                y += 30f;
            }
            foreach (HistoricalSubQuestDisplayData item in items)
            {
                Widgets.Label(new Rect(rect.x, y, rect.width, 24f), item.title + " · " + item.status);
                y += 24f;
                string summary = item.shortDescription;
                HistoricalSubQuestProgressItem primary = item.progress.FirstOrDefault(progress => progress.target > 0);
                if (primary != null) summary += "\n" + primary.label + "：" + primary.value + " / " + primary.target;
                else if (!item.progressAvailable) summary += "\n现场进度尚不可用。";
                float height = Mathf.Max(24f, Text.CalcHeight(summary, rect.width - 8f));
                Widgets.Label(new Rect(rect.x + 8f, y, rect.width - 8f, height), summary);
                y += height + 2f;
                if (openSubQuest != null && Widgets.ButtonText(new Rect(rect.x + 8f, y, rect.width - 8f, 28f), "查看详情"))
                    openSubQuest(item.stableId);
                y += 32f;
            }
            return y - rect.y;
        }

        public static float GetDetailHeight(float width, HistoricalSubQuestDisplayData data, bool showReturn)
        {
            if (data == null) return 24f;
            float height = 34f + 25f * 3;
            height += Text.CalcHeight(data.background ?? string.Empty, width) + Text.CalcHeight(data.completionGuide ?? string.Empty, width);
            height += data.requirements.Sum(text => Text.CalcHeight(text, width) + 4f);
            height += data.progress.Sum(item => 34f + 12f);
            height += data.diagnostics.Sum(text => Text.CalcHeight(text, width) + 4f);
            height += 50f + Text.CalcHeight(data.deadline ?? string.Empty, width);
            if (!data.result.NullOrEmpty()) height += Text.CalcHeight(data.result, width) + 24f;
            if (showReturn) height += 38f;
            return Mathf.Max(180f, height + 16f);
        }

        public static float DrawDetails(Rect rect, HistoricalSubQuestDisplayData data, Action returnToParent)
        {
            if (data == null) { Widgets.Label(rect, "子任务展示数据暂不可用。"); return 24f; }
            float y = rect.y;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, y, rect.width, 34f), data.title); y += 38f;
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(rect.x, y, rect.width, 24f), data.status + (data.optional ? " · 可选子任务" : string.Empty)); y += 27f;
            DrawText(rect, ref y, data.shortDescription);
            if (!data.background.NullOrEmpty()) DrawText(rect, ref y, data.background);
            Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "如何完成"); y += 24f;
            DrawText(rect, ref y, data.completionGuide);
            Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "具体要求"); y += 24f;
            foreach (string requirement in data.requirements) DrawText(rect, ref y, "• " + requirement);
            Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "当前进度"); y += 25f;
            if (!data.progressAvailable)
                DrawText(rect, ref y, data.availabilityNote ?? "现场进度尚不可用。");
            else
            {
                if (!data.availabilityNote.NullOrEmpty()) DrawText(rect, ref y, data.availabilityNote);
                foreach (HistoricalSubQuestProgressItem item in data.progress)
                {
                    string value = item.target > 0 ? item.value + " / " + item.target : item.value.ToString();
                    Widgets.Label(new Rect(rect.x, y, rect.width * 0.68f, 24f), item.label);
                    Text.Anchor = TextAnchor.MiddleRight;
                    Widgets.Label(new Rect(rect.x + rect.width * 0.68f, y, rect.width * 0.32f, 24f), value);
                    Text.Anchor = TextAnchor.UpperLeft;
                    y += 24f;
                    if (item.target > 0)
                    {
                        Widgets.FillableBar(new Rect(rect.x, y, rect.width, 12f), Mathf.Clamp01(item.value / (float)item.target));
                        y += 17f;
                    }
                }
            }
            if (data.diagnostics.Count > 0)
            {
                Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "当前提示"); y += 24f;
                foreach (string diagnostic in data.diagnostics) DrawText(rect, ref y, diagnostic);
            }
            Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "截止时间与结果"); y += 24f;
            DrawText(rect, ref y, data.deadline);
            if (!data.result.NullOrEmpty()) DrawText(rect, ref y, data.result);
            if (returnToParent != null && Widgets.ButtonText(new Rect(rect.x, y + 4f, rect.width, 30f), "返回主任务"))
                returnToParent();
            return y - rect.y + 38f;
        }

        private static void DrawText(Rect rect, ref float y, string text)
        {
            if (text.NullOrEmpty()) return;
            float height = Mathf.Max(22f, Text.CalcHeight(text, rect.width));
            Widgets.Label(new Rect(rect.x, y, rect.width, height), text);
            y += height + 4f;
        }
    }

    internal sealed class SubQuestOverviewRenderer : IHistoricalDetailSectionRenderer
    {
        public string SectionType => "SubQuestOverview";
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => HistoricalSubQuestDisplayDataProvider.ForSelected(context) != null;
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            HistoricalSubQuestDisplayData data = HistoricalSubQuestDisplayDataProvider.ForSelected(context);
            if (data == null) return 0f;
            string parent = context.ParentHistoricalEvent?.Definition?.label;
            return Mathf.Max(24f, Text.CalcHeight((parent.NullOrEmpty() ? string.Empty : parent + " · ")
                + data.title + " · " + data.status, width)) + Mathf.Max(24f, Text.CalcHeight(data.shortDescription, width)) + 2f;
        }
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            HistoricalSubQuestDisplayData data = HistoricalSubQuestDisplayDataProvider.ForSelected(context);
            if (data == null) return;
            string parent = context.ParentHistoricalEvent?.Definition?.label;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 24f),
                (parent.NullOrEmpty() ? string.Empty : parent + " · ") + data.title + " · " + data.status);
            Widgets.Label(new Rect(rect.x, rect.y + 25f, rect.width, Mathf.Max(24f, Text.CalcHeight(data.shortDescription, rect.width))), data.shortDescription);
        }
    }

    internal sealed class SubQuestSummaryRenderer : IHistoricalDetailSectionRenderer
    {
        public string SectionType => "SubQuestSummary";
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => HistoricalSubQuestDisplayDataProvider.ForEvent(context?.HistoricalEventInstance).Count > 0;
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalSubQuestDisplayRenderer.GetSummaryHeight(width, HistoricalSubQuestDisplayDataProvider.ForEvent(context?.HistoricalEventInstance), false);
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config) =>
            HistoricalSubQuestDisplayRenderer.DrawSummary(rect, context?.HistoricalEventInstance, context?.OpenSubQuestAction, false);
    }

    internal sealed class SubQuestDataRenderer : IHistoricalDetailSectionRenderer
    {
        private readonly string sectionType;
        public SubQuestDataRenderer(string sectionType) { this.sectionType = sectionType; }
        public string SectionType => sectionType;
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => HasContent(context);
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            HistoricalSubQuestDisplayData data = HistoricalSubQuestDisplayDataProvider.ForSelected(context);
            if (data == null) return 0f;
            switch (sectionType)
            {
                case "SubQuestBackground": return Mathf.Max(24f, Text.CalcHeight(data.background, width)) + 4f;
                case "SubQuestCompletionGuide": return Mathf.Max(24f, Text.CalcHeight(data.completionGuide, width)) + 4f;
                case "SubQuestRequirements": return data.requirements.Sum(item => Mathf.Max(22f, Text.CalcHeight(item, width)) + 4f);
                case "SubQuestProgress": return data.progressAvailable ? data.progress.Sum(item => 30f + (item.target > 0 ? 15f : 0f)) : Mathf.Max(24f, Text.CalcHeight(data.availabilityNote, width));
                case "SubQuestDiagnostics": return data.diagnostics.Sum(item => Mathf.Max(22f, Text.CalcHeight(item, width)) + 4f);
                case "SubQuestResult": return Mathf.Max(24f, Text.CalcHeight(data.deadline + (data.result.NullOrEmpty() ? string.Empty : "\n" + data.result), width)) + 4f;
                default: return 0f;
            }
        }
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            HistoricalSubQuestDisplayData data = HistoricalSubQuestDisplayDataProvider.ForSelected(context);
            if (data == null) return;
            float y = rect.y;
            if (sectionType == "SubQuestBackground") DrawLine(rect, ref y, data.background);
            else if (sectionType == "SubQuestCompletionGuide") DrawLine(rect, ref y, data.completionGuide);
            else if (sectionType == "SubQuestRequirements") foreach (string item in data.requirements) DrawLine(rect, ref y, "• " + item);
            else if (sectionType == "SubQuestDiagnostics") foreach (string item in data.diagnostics) DrawLine(rect, ref y, item);
            else if (sectionType == "SubQuestResult") DrawLine(rect, ref y, data.deadline + (data.result.NullOrEmpty() ? string.Empty : "\n" + data.result));
            else if (sectionType == "SubQuestProgress")
            {
                if (!data.progressAvailable) DrawLine(rect, ref y, data.availabilityNote);
                else foreach (HistoricalSubQuestProgressItem item in data.progress)
                {
                    string count = item.target > 0 ? item.value + " / " + item.target : item.value.ToString();
                    Widgets.Label(new Rect(rect.x, y, rect.width * .7f, 24f), item.label);
                    Text.Anchor = TextAnchor.MiddleRight;
                    Widgets.Label(new Rect(rect.x + rect.width * .7f, y, rect.width * .3f, 24f), count);
                    Text.Anchor = TextAnchor.UpperLeft; y += 25f;
                    if (item.target > 0) { Widgets.FillableBar(new Rect(rect.x, y, rect.width, 12f), Mathf.Clamp01(item.value / (float)item.target)); y += 17f; }
                }
            }
        }
        private static void DrawLine(Rect rect, ref float y, string text)
        {
            if (text.NullOrEmpty()) return;
            float height = Mathf.Max(22f, Text.CalcHeight(text, rect.width));
            Widgets.Label(new Rect(rect.x, y, rect.width, height), text); y += height + 4f;
        }

        public bool HasContent(HistoricalDetailContext context)
        {
            HistoricalSubQuestDisplayData data = HistoricalSubQuestDisplayDataProvider.ForSelected(context);
            if (data == null) return false;
            switch (sectionType)
            {
                case "SubQuestBackground": return !data.background.NullOrEmpty();
                case "SubQuestCompletionGuide": return !data.completionGuide.NullOrEmpty();
                case "SubQuestRequirements": return data.requirements.Count > 0;
                case "SubQuestProgress": return data.progressAvailable || !data.availabilityNote.NullOrEmpty();
                case "SubQuestDiagnostics": return data.diagnostics.Count > 0;
                case "SubQuestResult": return !data.deadline.NullOrEmpty() || !data.result.NullOrEmpty();
                default: return false;
            }
        }
    }
}
