using LudeonTK;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public sealed class Dialog_HumanitarianArchive : Window
    {
        private int selectedPage;
        private Vector2 contentScroll;
        private string selectedReportId;
        private string reportSearch = string.Empty;
        private string stateFilter = string.Empty;
        private bool onlyCrossFaction;
        private bool onlySuccessful;
        private int reportSortMode;
        private readonly bool previewMode;

        public Dialog_HumanitarianArchive(bool previewMode = false)
        {
            this.previewMode = previewMode;
            doCloseButton = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
            forcePause = false;
        }

        public override Vector2 InitialSize => new Vector2(1080f, 760f);

        public override void DoWindowContents(Rect inRect)
        {
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            Widgets.DrawMenuSection(inRect);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(16f, 8f, inRect.width - 32f, 32f),
                previewMode ? "人道主义档案（模拟预览）" : "人道主义档案");
            Text.Font = GameFont.Small;
            Rect tabRect = new Rect(12f, 42f, inRect.width - 24f, 34f);
            string[] tabs = { "总览", "历史救援记录", "永久成就", "贡献流水" };
            float tabWidth = tabRect.width / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                Rect button = new Rect(tabRect.x + i * tabWidth + 2f, tabRect.y, tabWidth - 4f, tabRect.height);
                if (i == selectedPage) Widgets.DrawBoxSolid(button, new Color(0.36f, 0.30f, 0.20f, 1f));
                if (Widgets.ButtonText(button, tabs[i])) selectedPage = i;
            }
            Rect pageRect = new Rect(14f, 84f, inRect.width - 28f, inRect.height - 92f);
            if (previewMode)
            {
                DrawPreviewPage(pageRect);
                return;
            }
            if (legacy == null)
            {
                Widgets.Label(pageRect, "人道主义档案管理器尚未就绪。");
                return;
            }
            switch (selectedPage)
            {
                case 0: DrawOverview(pageRect, legacy); break;
                case 1: DrawReliefHistory(pageRect, legacy); break;
                case 2: DrawAchievements(pageRect, legacy); break;
                case 3: DrawContributionLedger(pageRect, legacy); break;
            }
        }

        private void DrawPreviewPage(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Text.Font = GameFont.Small;
            string[] overview =
            {
                "本窗口使用临时模拟数据，不会写入存档。",
                "当前荣誉：仁慈之心",
                "累计人道主义声望：320",
                "下一荣誉：生命的守护者　320 / 500　尚需 180",
                "累计成功救援人数：30",
                "累计实际救治人数：34",
                "参与救援的历史战役：1",
                "已救助的历史国家／政治实体：3",
                "跨阵营救援次数：1",
                "已解锁成就：6"
            };
            string[] reports =
            {
                "公元前771年 · 骊山之变 · 登记伤员 37 · 实际救治 34 · 成功救援 30 · 跨阵营 · 声望 +320",
                "点击记录后可查看完整救援报告。预览不会改变正式报告。"
            };
            string[] achievements =
            {
                "★ 初施援手　首次成功救援一名历史伤员。　1 / 1",
                "★ 救死扶伤　单场成功救援至少10人。　30 / 10",
                "★ 战地医院　单场成功救援至少30人。　30 / 30",
                "★ 不分敌我　单场成功救援双方伤员。　1 / 1",
                "十人之恩　累计成功救助10名历史伤员。　30 / 10"
            };
            string[] ledger =
            {
                "公元前771年 · 成功救援历史伤员 · 30 · 骊山之变 · 声望 +300",
                "公元前771年 · 跨交战方医疗救援 · 1 · 骊山之变 · 声望 +20"
            };
            string[] lines = selectedPage switch
            {
                0 => overview,
                1 => reports,
                2 => achievements,
                _ => ledger
            };
            float y = 14f;
            foreach (string line in lines)
            {
                float height = Mathf.Max(28f, Text.CalcHeight(line, rect.width - 28f));
                Widgets.Label(new Rect(14f, y, rect.width - 28f, height), line);
                y += height + 8f;
            }
            Text.Font = GameFont.Small;
        }

        private void DrawOverview(Rect rect, WorldComponent_HumanitarianLegacy legacy)
        {
            HumanitarianLifetimeStatistics stats = legacy.Statistics;
            HumanitarianReputationRankDef rank = legacy.CurrentRank;
            HumanitarianReputationRankDef next = legacy.NextRank;
            float width = rect.width - 24f;
            float y = 8f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(10f, y, width, 34f), rank?.title ?? "尚无荣誉称号");
            y += 38f;
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(10f, y, width, 26f), "累计人道主义声望：" + stats.totalReputation);
            y += 30f;
            if (next != null)
            {
                float progress = Mathf.Clamp01((float)stats.totalReputation / Math.Max(1, next.reputationRequired));
                Widgets.FillableBar(new Rect(10f, y, width - 10f, 22f), progress);
                Widgets.Label(new Rect(16f, y + 1f, width - 20f, 20f), "下一荣誉：" + next.title + "　"
                    + stats.totalReputation + " / " + next.reputationRequired + "　尚需 "
                    + Math.Max(0, next.reputationRequired - stats.totalReputation));
                y += 34f;
            }
            if (rank != null && !rank.description.NullOrEmpty())
            {
                float descriptionHeight = Mathf.Max(30f, Text.CalcHeight(rank.description, width));
                Widgets.Label(new Rect(10f, y, width, descriptionHeight), rank.description);
                y += descriptionHeight + 12f;
            }
            Widgets.DrawLineHorizontal(10f, y, width); y += 12f;
            DrawStatLine(rect, ref y, "累计成功救援人数", stats.totalPatientsSuccessfullyEvacuated);
            DrawStatLine(rect, ref y, "累计实际救治人数", stats.totalPatientsTreated);
            DrawStatLine(rect, ref y, "累计登记伤员", stats.totalPatientsRegistered);
            DrawStatLine(rect, ref y, "参与救援的历史战役", stats.successfulBattleIds.Count);
            DrawStatLine(rect, ref y, "成功救助的历史国家／政治实体", stats.historicalStateIds.Count);
            DrawStatLine(rect, ref y, "跨交战方救援次数", stats.totalCrossFactionReliefOperations);
            DrawStatLine(rect, ref y, "最早与最晚救援年份跨度", stats.hasSuccessfulReliefYear
                ? stats.earliestSuccessfulReliefYear + " 至 公元前" + stats.latestSuccessfulReliefYear + "年" : "暂无记录");
            DrawStatLine(rect, ref y, "已解锁成就", legacy.AchievementUnlocks.Count);
            DrawStatLine(rect, ref y, "消耗医疗物资", stats.totalMedicineConsumed);
        }

        private static void DrawStatLine(Rect rect, ref float y, string label, object value)
        {
            Widgets.Label(new Rect(18f, y, rect.width * 0.64f, 24f), label);
            Widgets.Label(new Rect(rect.width * 0.66f, y, rect.width * 0.30f, 24f), value?.ToString() ?? "—");
            y += 26f;
        }

        private void DrawReliefHistory(Rect rect, WorldComponent_HumanitarianLegacy legacy)
        {
            Rect controls = new Rect(8f, 4f, rect.width - 16f, 30f);
            reportSearch = Widgets.TextField(new Rect(controls.x, controls.y, controls.width * 0.34f, controls.height), reportSearch ?? string.Empty);
            Widgets.CheckboxLabeled(new Rect(controls.x + controls.width * 0.36f, controls.y,
                controls.width * 0.25f, controls.height), "仅跨阵营", ref onlyCrossFaction);
            Widgets.CheckboxLabeled(new Rect(controls.x + controls.width * 0.62f, controls.y,
                controls.width * 0.20f, controls.height), "仅有获救", ref onlySuccessful);
            if (Widgets.ButtonText(new Rect(controls.xMax - 132f, controls.y, 132f, controls.height),
                reportSortMode == 0 ? "按历史时间 ↑" : reportSortMode == 1 ? "按获救人数 ↓" : "按声望 ↓"))
                reportSortMode = (reportSortMode + 1) % 3;
            Rect stateRect = new Rect(controls.x, controls.yMax + 4f, controls.width * 0.46f, 28f);
            Widgets.Label(new Rect(stateRect.x, stateRect.y, 88f, stateRect.height), "历史国家 ID");
            stateFilter = Widgets.TextField(new Rect(stateRect.x + 90f, stateRect.y,
                stateRect.width - 90f, stateRect.height), stateFilter ?? string.Empty);

            List<HumanitarianReliefArchiveEntry> entries = legacy.ReliefEntries.ToList();
            if (!reportSearch.NullOrEmpty()) entries = entries.Where(entry =>
            {
                string text = (entry.Report.eventLabel ?? string.Empty) + " " + (entry.Report.locationLabel ?? string.Empty);
                return text.IndexOf(reportSearch, StringComparison.OrdinalIgnoreCase) >= 0;
            }).ToList();
            if (onlyCrossFaction) entries = entries.Where(entry => entry.CrossFaction).ToList();
            if (onlySuccessful) entries = entries.Where(entry => entry.Report.successfullyEvacuatedPatients > 0).ToList();
            if (!stateFilter.NullOrEmpty()) entries = entries.Where(entry => entry.Contributions
                .SelectMany(record => record.historicalStateIds ?? new List<string>())
                .Any(id => !id.NullOrEmpty() && id.IndexOf(stateFilter, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            entries = reportSortMode == 1
                ? entries.OrderByDescending(entry => entry.Report.successfullyEvacuatedPatients).ToList()
                : reportSortMode == 2 ? entries.OrderByDescending(entry => entry.Reputation).ToList()
                : entries.OrderBy(entry => entry.Instance.scheduledTick).ToList();

            float bodyY = 72f;
            float listWidth = rect.width * 0.46f;
            Rect listRect = new Rect(8f, bodyY, listWidth, rect.height - bodyY - 6f);
            Rect detailRect = new Rect(listRect.xMax + 12f, bodyY, rect.width - listWidth - 28f, listRect.height);
            Widgets.DrawMenuSection(listRect);
            Widgets.DrawMenuSection(detailRect);
            Rect listInner = listRect.ContractedBy(6f);
            Rect listView = new Rect(0f, 0f, listInner.width - 18f, entries.Count * 68f);
            Widgets.BeginScrollView(listInner, ref contentScroll, listView);
            for (int i = 0; i < entries.Count; i++)
            {
                HumanitarianReliefArchiveEntry entry = entries[i];
                Rect row = new Rect(0f, i * 68f, listView.width, 62f);
                bool selected = selectedReportId == entry.Report.reliefInstanceId;
                if (selected) Widgets.DrawBoxSolid(row, new Color(0.35f, 0.29f, 0.19f, 1f));
                string label = entry.Report.eventLabel ?? entry.Report.historicalEventId ?? "历史救援";
                Widgets.Label(new Rect(row.x + 5f, row.y + 4f, row.width - 10f, 24f), label);
                Widgets.Label(new Rect(row.x + 5f, row.y + 28f, row.width - 10f, 24f),
                    entry.Report.historicalDate + " · 获救 " + entry.Report.successfullyEvacuatedPatients
                    + " · 声望 +" + entry.Reputation + (entry.CrossFaction ? " · 跨阵营" : string.Empty));
                if (Widgets.ButtonInvisible(row)) selectedReportId = entry.Report.reliefInstanceId;
            }
            Widgets.EndScrollView();
            HumanitarianReliefArchiveEntry selectedEntry = entries.FirstOrDefault(entry => entry.Report.reliefInstanceId == selectedReportId);
            if (selectedEntry == null && entries.Count > 0) selectedEntry = entries[0];
            if (selectedEntry != null) DrawReportSummary(detailRect.ContractedBy(10f), selectedEntry);
            else Widgets.Label(detailRect, "暂无符合条件的历史救援记录。");
        }

        private static void DrawReportSummary(Rect rect, HumanitarianReliefArchiveEntry entry)
        {
            HistoricalReliefReport report = entry.Report;
            float y = 4f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, rect.width, 32f), report.eventLabel ?? report.historicalEventId ?? "历史救援");
            y += 38f;
            Text.Font = GameFont.Small;
            DrawDetail(rect, ref y, "历史日期", report.historicalDate);
            DrawDetail(rect, ref y, "地点", report.locationLabel);
            DrawDetail(rect, ref y, "初始登记伤员", report.initialPatients.ToString());
            DrawDetail(rect, ref y, "实际救治", report.treatedPatients.ToString());
            DrawDetail(rect, ref y, "成功救援", report.successfullyEvacuatedPatients.ToString());
            DrawDetail(rect, ref y, "跨阵营救援", entry.CrossFaction ? "是" : "否");
            DrawDetail(rect, ref y, "获得声望", "+" + entry.Reputation);
            DrawDetail(rect, ref y, "救援持续时间", Math.Max(0, report.endTick - report.startTick) / 60000 + "天 "
                + Math.Max(0, report.endTick - report.startTick) % 60000 / 2500 + "小时");
            DrawDetail(rect, ref y, "参与医生", report.participatingColonists.ToString());
            DrawDetail(rect, ref y, "报告状态", report.finalState.ToString());
            if (Widgets.ButtonText(new Rect(0f, rect.height - 38f, rect.width, 32f), "在救援档案中查看完整报告"))
                Find.WindowStack.Add(new Dialog_HumanitarianReportDetail(entry));
        }

        internal static void DrawDetail(Rect rect, ref float y, string label, string value)
        {
            Widgets.Label(new Rect(0f, y, 118f, 23f), label);
            Widgets.Label(new Rect(122f, y, Math.Max(40f, rect.width - 126f), 23f), value ?? "—");
            y += 25f;
        }

        private void DrawAchievements(Rect rect, WorldComponent_HumanitarianLegacy legacy)
        {
            List<HumanitarianAchievementDef> defs = DefDatabase<HumanitarianAchievementDef>.AllDefsListForReading
                .OrderBy(def => def.displayOrder).ToList();
            float rowHeight = 78f;
            Rect view = new Rect(0f, 0f, rect.width - 18f, defs.Count * rowHeight);
            Widgets.BeginScrollView(rect, ref contentScroll, view);
            for (int i = 0; i < defs.Count; i++)
            {
                HumanitarianAchievementDef def = defs[i];
                HumanitarianAchievementUnlockRecord unlocked = legacy.AchievementUnlocks
                    .FirstOrDefault(item => item.achievementDefName == def.defName);
                Rect row = new Rect(4f, i * rowHeight, view.width - 8f, rowHeight - 4f);
                Widgets.DrawBoxSolid(row, unlocked != null
                    ? new Color(0.29f, 0.24f, 0.15f, 0.9f) : new Color(0.12f, 0.13f, 0.14f, 0.8f));
                Widgets.Label(new Rect(row.x + 8f, row.y + 5f, row.width - 16f, 26f),
                    (unlocked != null ? "★ " : "") + def.label);
                string progress = Math.Min(legacy.ProgressFor(def), Math.Max(1, def.condition.requiredValue))
                    + " / " + Math.Max(1, def.condition.requiredValue);
                Widgets.Label(new Rect(row.x + 8f, row.y + 29f, row.width - 16f, 22f), def.description + "　" + progress);
                if (unlocked != null)
                    Widgets.Label(new Rect(row.x + 8f, row.y + 52f, row.width - 16f, 20f),
                        "解锁于公元前" + unlocked.historicalYear + "年 · " + unlocked.historicalEventId);
            }
            Widgets.EndScrollView();
        }

        private void DrawContributionLedger(Rect rect, WorldComponent_HumanitarianLegacy legacy)
        {
            List<HumanitarianContributionRecord> records = legacy.Contributions
                .OrderByDescending(record => record.historicalYear).ThenByDescending(record => record.recordedGameTick).ToList();
            float rowHeight = 62f;
            Rect view = new Rect(0f, 0f, rect.width - 18f, records.Count * rowHeight);
            Widgets.BeginScrollView(rect, ref contentScroll, view);
            for (int i = 0; i < records.Count; i++)
            {
                HumanitarianContributionRecord record = records[i];
                Rect row = new Rect(4f, i * rowHeight, view.width - 8f, rowHeight - 4f);
                Widgets.DrawBoxSolid(row, new Color(0.12f, 0.13f, 0.14f, 0.8f));
                string name = record.contributionType == HumanitarianContributionType.CrossFactionMedicalRelief
                    ? "跨交战方医疗救援" : "成功救援历史伤员";
                Widgets.Label(new Rect(row.x + 8f, row.y + 4f, row.width - 16f, 24f),
                    "公元前" + record.historicalYear + "年 · " + name + " · " + record.quantity);
                Widgets.Label(new Rect(row.x + 8f, row.y + 28f, row.width - 16f, 22f),
                    (record.historicalEventId ?? "历史战役") + " · 声望 +" + record.reputationAwarded);
            }
            Widgets.EndScrollView();
            if (records.Count == 0) Widgets.Label(new Rect(10f, 12f, rect.width - 20f, 24f), "尚无已结算贡献流水。");
        }
    }

    public sealed class Dialog_HumanitarianReportDetail : Window
    {
        private readonly HumanitarianReliefArchiveEntry entry;
        private Vector2 scroll;
        public Dialog_HumanitarianReportDetail(HumanitarianReliefArchiveEntry entry)
        {
            this.entry = entry;
            doCloseButton = true;
            closeOnClickedOutside = true;
        }
        public override Vector2 InitialSize => new Vector2(780f, 620f);
        public override void DoWindowContents(Rect inRect)
        {
            if (entry?.Report == null) { Widgets.Label(inRect, "原始救援报告不可用。"); return; }
            HistoricalReliefReport report = entry.Report;
            Rect content = inRect.ContractedBy(10f);
            float height = 360f + (report.factions?.Count ?? 0) * 24f + (report.doctors?.Count ?? 0) * 24f;
            Rect view = new Rect(0f, 0f, content.width - 18f, height);
            Widgets.BeginScrollView(content, ref scroll, view);
            float y = 0f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, view.width, 34f), "救援成果报告 · " + (report.eventLabel ?? report.historicalEventId)); y += 38f;
            Text.Font = GameFont.Small;
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "历史日期", report.historicalDate);
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "地点", report.locationLabel);
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "初始登记伤员", report.initialPatients.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "接受玩家治疗", report.treatedPatients.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "获救并撤离", report.successfullyEvacuatedPatients.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "自行康复撤离", report.naturallyEvacuatedPatients.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "死亡", report.deceasedPatients.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "退出救援", report.withdrawnPatients.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "未完成", report.unresolvedPatients.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "参与殖民者", report.participatingColonists.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "医疗资源消耗", report.medicineConsumed.ToString());
            Dialog_HumanitarianArchive.DrawDetail(view, ref y, "本次声望", "+" + entry.Reputation);
            foreach (HistoricalReliefFactionReport faction in report.factions ?? new List<HistoricalReliefFactionReport>())
                Dialog_HumanitarianArchive.DrawDetail(view, ref y, faction.factionLabel, "登记 " + faction.registered + " · 治疗 " + faction.treated
                    + " · 获救 " + faction.evacuatedAfterTreatment + " · 自行离开 " + faction.naturallyEvacuated
                    + " · 死亡 " + faction.deceased);
            foreach (HistoricalReliefDoctorReport doctor in report.doctors ?? new List<HistoricalReliefDoctorReport>())
                Dialog_HumanitarianArchive.DrawDetail(view, ref y, "救援参与者", (doctor.doctorNameSnapshot
                    ?? doctor.doctor?.LabelShort ?? "殖民者") + " · 治疗 "
                    + doctor.differentPatients + " 人 · 有效治疗 " + doctor.effectiveTreatments + " 次");
            Widgets.EndScrollView();
        }
    }

    internal static class HumanitarianLegacyDebugActions
    {
        [DebugAction("HRS", "Inspect humanitarian legacy")]
        public static void InspectLegacy()
        {
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (legacy == null) { Log.Message("[RimHistory] Humanitarian archive is unavailable."); return; }
            HumanitarianLifetimeStatistics stats = legacy.Statistics;
            Log.Message("[RimHistory] HRS legacy reputation=" + stats.totalReputation + " rank="
                + legacy.CurrentRank?.defName + " saved=" + stats.totalPatientsSuccessfullyEvacuated
                + " operations=" + stats.totalSuccessfulReliefOperations + " states=" + stats.historicalStateIds.Count
                + " sides=" + stats.battleSideIds.Count + " ledger=" + legacy.Contributions.Count
                + " achievements=" + legacy.AchievementUnlocks.Count + ".");
        }

        [DebugAction("HRS", "Validate humanitarian contributions")]
        public static void ValidateLegacy()
        {
            Log.Message(WorldComponent_HumanitarianLegacy.Current?.ValidateLedger() ?? "[RimHistory] Archive unavailable.");
        }

        [DebugAction("HRS", "Reconcile historical relief reports")]
        public static void ReconcileReports() => WorldComponent_HumanitarianLegacy.Current?.ReconcileHistoricalReliefReports(true);

        [DebugAction("HRS", "Rebuild humanitarian statistics")]
        public static void RebuildStatistics() => WorldComponent_HumanitarianLegacy.Current?.RebuildStatisticsFromRecords();

        [DebugAction("HRS", "Preview humanitarian archive")]
        public static void PreviewArchive() => Find.WindowStack.Add(new Dialog_HumanitarianArchive(true));
    }
}
