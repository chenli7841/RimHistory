using LudeonTK;
using RimWorld;
using RimWorld.Planet;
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
        private string storySearch = string.Empty;
        private string storyStateFilter = string.Empty;
        private string storyDoctorFilter = string.Empty;
        private string selectedStoryId;
        private Vector2 storyDetailScroll;
        private string careerSearch = string.Empty;
        private string careerStatusFilter = string.Empty;
        private string selectedCareerId;
        private Vector2 careerDetailScroll;
        private string memorialSearch = string.Empty;
        private string selectedMemorialId;
        private Vector2 memorialDetailScroll;
        private string selectedBurialTaskId;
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
            string[] tabs = { "总览", "历史救援记录", "永久成就", "贡献流水", "获救者故事", "历代医者", "战后安葬", "重要人物礼葬", "纪念仪式", "历史纪念" };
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
                case 4: DrawGratitudeStories(pageRect, legacy); break;
                case 5: DrawMedicalCareers(pageRect, legacy); break;
                case 6: DrawBurialHistory(pageRect, legacy); break;
                case 7: DrawCeremonialBurials(pageRect); break;
                case 8: DrawMemorialCeremonies(pageRect); break;
                case 9: DrawHistoricalMemorials(pageRect); break;
            }
        }

        private void DrawHistoricalMemorials(Rect rect)
        {
            List<HistoricalMemorialLandmarkRecord> landmarks = HistoricalMemorialLandmarkService.AllLandmarks
                .Where(record => MatchesMemorialSearch(record, memorialSearch))
                .OrderByDescending(record => record.createdHistoricalYear).ToList();
            List<HistoricalCeremonialBurialRecord> burials = WorldComponent_HistoricalCeremonialBurials.Current?.records
                ?.Where(record => record.formalBurialCompleted && record.eligibleForReward).ToList()
                ?? new List<HistoricalCeremonialBurialRecord>();
            List<HistoricalMemorialCeremonyRecord> ceremonies = HistoricalMemorialCeremonyService.Records.ToList();
            int contributors = landmarks.SelectMany(record => record.contributors ?? new List<HistoricalMemorialContributorSnapshot>())
                .Select(item => item.colonistPersistentId).Distinct().Count();
            int personalCeremonyPeople = ceremonies.Where(record => record.isFirstCompletion)
                .SelectMany(record => record.historicalCharacterIds ?? new List<string>()).Distinct().Count();
            int combinedCeremonies = ceremonies.Count(record => record.isFirstCompletion
                && DefDatabase<HistoricalMemorialCeremonyDef>.GetNamedSilentFail(record.ceremonyDefName)?.ceremonyType
                    == HistoricalMemorialCeremonyType.CombinedMemorial);
            Rect summary = new Rect(rect.x + 4f, rect.y + 2f, rect.width - 8f, 54f);
            Widgets.DrawMenuSection(summary);
            Widgets.Label(summary.ContractedBy(8f), "正式礼葬 " + burials.Count + " 人　世界纪念地标 " + landmarks.Count
                + "　个人纪念人物 " + personalCeremonyPeople + "　联合仪式 " + combinedCeremonies + "　已确认贡献者 " + contributors);
            Rect searchRect = new Rect(rect.x + 4f, rect.y + 62f, rect.width - 8f, 30f);
            memorialSearch = Widgets.TextField(searchRect, memorialSearch ?? string.Empty);
            Rect left = new Rect(rect.x + 4f, rect.y + 98f, rect.width * 0.40f, rect.height - 102f);
            Rect right = new Rect(left.xMax + 8f, left.y, rect.width - (left.xMax - rect.x) - 4f, left.height);
            Widgets.DrawMenuSection(left); Widgets.DrawMenuSection(right);
            Rect listInner = left.ContractedBy(8f);
            Rect listView = new Rect(0f, 0f, listInner.width - 18f, Math.Max(listInner.height, landmarks.Count * 70f));
            Widgets.BeginScrollView(listInner, ref contentScroll, listView);
            for (int i = 0; i < landmarks.Count; i++)
            {
                HistoricalMemorialLandmarkRecord record = landmarks[i];
                Rect row = new Rect(0f, i * 70f, listView.width, 64f);
                if (record.landmarkId == selectedMemorialId) Widgets.DrawOptionSelected(row);
                Widgets.Label(new Rect(row.x + 6f, row.y + 4f, row.width - 12f, 26f), record.landmarkName ?? "历史纪念陵寝");
                Widgets.Label(new Rect(row.x + 6f, row.y + 30f, row.width - 12f, 28f),
                    (record.locationNameSnapshot ?? "地点未知") + " · " + HistoricalMemorialLandmarkService.BurialsFor(record).Count() + " 位历史人物");
                if (Widgets.ButtonInvisible(row)) selectedMemorialId = record.landmarkId;
            }
            Widgets.EndScrollView();
            HistoricalMemorialLandmarkRecord selected = landmarks.FirstOrDefault(item => item.landmarkId == selectedMemorialId)
                ?? landmarks.FirstOrDefault();
            if (selected == null)
            {
                Widgets.Label(right.ContractedBy(18f), "尚无正式特殊礼葬形成的纪念地标。普通安葬和未完成礼葬不会创建地标。");
                return;
            }
            selectedMemorialId = selected.landmarkId;
            Rect detailInner = right.ContractedBy(10f);
            List<HistoricalCeremonialBurialRecord> selectedBurials = HistoricalMemorialLandmarkService.BurialsFor(selected).ToList();
            List<HistoricalMemorialCeremonyRecord> selectedCeremonies = HistoricalMemorialLandmarkService.CeremoniesFor(selected).ToList();
            Rect detailView = new Rect(0f, 0f, detailInner.width - 18f,
                300f + selectedBurials.Count * 150f + selectedCeremonies.Count * 50f + selected.contributors.Count * 26f);
            Widgets.BeginScrollView(detailInner, ref memorialDetailScroll, detailView);
            float y = 0f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, detailView.width, 34f), selected.landmarkName); y += 38f;
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, y, detailView.width, 80f), (selected.locationNameSnapshot ?? "历史地点未知") + " · Tile " + selected.worldTileId
                + "\n关联事件：" + string.Join("、", selected.relatedHistoricalEventIds.Select(HistoricalMemorialLandmarkService.EventLabel))
                + "\n最早纪念工程：公元前" + selected.createdHistoricalYear + "年"
                + "　实际地图：" + HistoricalMemorialLandmarkService.PhysicalStateLabel(HistoricalMemorialLandmarkService.PhysicalState(selected))
                + "\n礼葬人物 " + selectedBurials.Count + "　纪念仪式 " + selectedCeremonies.Count); y += 84f;
            if (Find.World?.grid != null && selected.worldTileId >= 0 && selected.worldTileId < Find.World.grid.TilesCount
                && Find.Maps?.Any(map => map?.Tile.Valid == true && (int)map.Tile == selected.worldTileId) == true
                && Widgets.ButtonText(new Rect(0f, y, Math.Min(250f, detailView.width), 30f), "定位实际陵寝"))
                CameraJumper.TryJump(new PlanetTile(selected.worldTileId), CameraJumper.MovementMode.Pan);
            y += 38f;
            foreach (HistoricalCeremonialBurialRecord burial in selectedBurials)
            {
                Widgets.DrawLineHorizontal(0f, y, detailView.width); y += 8f;
                Widgets.Label(new Rect(0f, y, detailView.width, 25f), burial.historicalCharacterNameSnapshot + " · " + burial.burialRank); y += 27f;
                Widgets.Label(new Rect(0f, y, detailView.width, 94f),
                    "历史身份：" + (burial.historicalTitleSnapshot ?? "未记录")
                    + "　历史国家：" + HistoricalMemorialLandmarkService.HistoricalStateLabel(
                        burial.historicalCountrySnapshot ?? burial.originalHistoricalStateId)
                    + "　死亡年份：公元前" + (burial.historicalDeathYear > 0 ? burial.historicalDeathYear : burial.historicalYear) + "年"
                    + "\n礼葬完成：公元前" + (burial.burialHistoricalYear > 0 ? burial.burialHistoricalYear : selected.createdHistoricalYear) + "年"
                    + "　图纸：" + (burial.buildingPlanDefName ?? "未知")
                    + "\n主石棺：" + (burial.mainSarcophagusStuff ?? "材料未知") + " / " + (burial.mainSarcophagusQuality ?? "品质未知")
                    + "\n实际安葬者：" + (burial.burialExecutorNameSnapshot ?? "历史记录未保存")
                    + "\n建造者：历史记录未保存　声望：" + burial.reputationAwarded); y += 98f;
            }
            foreach (HistoricalMemorialCeremonyRecord ceremony in selectedCeremonies)
            {
                Widgets.Label(new Rect(0f, y, detailView.width - 150f, 44f), "仪式：" + (DefDatabase<HistoricalMemorialCeremonyDef>.GetNamedSilentFail(ceremony.ceremonyDefName)?.ceremonyTitle ?? ceremony.ceremonyDefName)
                    + " · " + HistoricalCalendar.FormatDateTime(ceremony.ceremonyGameTick) + " · 主持人 " + ceremony.speakerNameSnapshot);
                if (Widgets.ButtonText(new Rect(detailView.width - 140f, y + 4f, 136f, 28f), "查看完整悼词"))
                    Find.WindowStack.Add(new Dialog_MessageBox("主持人：" + ceremony.speakerNameSnapshot
                        + "\n参与者：" + string.Join("、", ceremony.participantNameSnapshots)
                        + "\n时间：" + HistoricalCalendar.FormatDateTime(ceremony.ceremonyGameTick)
                        + "\n\n" + (ceremony.eulogyTextSnapshot ?? "悼词记录未保存。")));
                y += 48f;
            }
            Widgets.Label(new Rect(0f, y, detailView.width, 24f), "已确认贡献者（建造者记录缺失时不会推测）"); y += 26f;
            foreach (HistoricalMemorialContributorSnapshot contributor in selected.contributors)
            {
                Widgets.Label(new Rect(0f, y, detailView.width, 23f), (contributor.nameSnapshot ?? contributor.colonistPersistentId) + " · " + ContributorRoleLabel(contributor.role)
                    + " · 公元前" + contributor.contributionHistoricalYear + "年 · 当前状态 "
                    + HistoricalMemorialLandmarkService.ContributorCurrentStatus(contributor.colonistPersistentId));
                y += 24f;
            }
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private static string ContributorRoleLabel(HistoricalMemorialContributorRole role) => role switch
        {
            HistoricalMemorialContributorRole.BurialExecutor => "实际安葬者",
            HistoricalMemorialContributorRole.CeremonySpeaker => "仪式主持人",
            HistoricalMemorialContributorRole.CeremonyParticipant => "仪式参与者",
            _ => "陵寝建造者"
        };

        private static bool MatchesMemorialSearch(HistoricalMemorialLandmarkRecord record, string search)
        {
            if (search.NullOrEmpty()) return true;
            if ((record.landmarkName ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                || (record.locationNameSnapshot ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return HistoricalMemorialLandmarkService.BurialsFor(record).Any(burial =>
                (burial.historicalCharacterNameSnapshot ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                || (burial.originalHistoricalStateId ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void DrawMemorialCeremonies(Rect rect)
        {
            List<HistoricalMemorialCeremonyRecord> records = HistoricalMemorialCeremonyService.Records
                .OrderByDescending(record => record.ceremonyGameTick).ToList();
            float cardHeight = 168f;
            Rect view = new Rect(0f, 0f, rect.width - 20f, Math.Max(rect.height, records.Count * cardHeight + 20f));
            Widgets.BeginScrollView(rect, ref contentScroll, view);
            if (records.Count == 0) Widgets.Label(new Rect(8f, 8f, view.width - 16f, 30f), "尚无正式纪念仪式记录。");
            for (int i = 0; i < records.Count; i++)
            {
                HistoricalMemorialCeremonyRecord record = records[i];
                Rect card = new Rect(6f, i * cardHeight, view.width - 12f, cardHeight - 8f);
                Widgets.DrawMenuSection(card);
                HistoricalMemorialCeremonyDef def = DefDatabase<HistoricalMemorialCeremonyDef>.GetNamedSilentFail(record.ceremonyDefName);
                Widgets.Label(new Rect(card.x + 10f, card.y + 8f, card.width - 150f, 26f), def?.ceremonyTitle ?? record.ceremonyDefName);
                if (Widgets.ButtonText(new Rect(card.xMax - 136f, card.y + 5f, 126f, 28f), "查看完整记录"))
                {
                    string deathYears = record.historicalDeathYears != null && record.historicalDeathYears.Count > 0
                        ? string.Join("、", record.historicalDeathYears.Select(year => year > 0 ? "公元前" + year + "年" : "未知年份")) : "未记录";
                    string fullText = "历史纪念悼词 · 游戏原创\n历史人物死亡年份：" + deathYears
                        + "\n仪式举行时间：" + HistoricalCalendar.FormatDateTime(record.ceremonyGameTick)
                        + "\n主持人：" + record.speakerNameSnapshot
                        + "\n参与者：" + string.Join("、", record.participantNameSnapshots)
                        + (record.sourceNoteSnapshot.NullOrEmpty() ? string.Empty : "\n\n来源说明：" + record.sourceNoteSnapshot)
                        + "\n\n" + record.eulogyTextSnapshot;
                    Find.WindowStack.Add(new Dialog_MessageBox(fullText));
                }
                Widgets.Label(new Rect(card.x + 10f, card.y + 34f, card.width - 20f, 48f),
                    "历史纪念悼词 · 游戏原创\n主持人：" + record.speakerNameSnapshot + "　参与人数：" + record.participantNameSnapshots.Count
                    + "　仪式时间：" + HistoricalCalendar.FormatDateTime(record.ceremonyGameTick)
                    + "　死亡年份：" + (record.historicalDeathYears?.FirstOrDefault() > 0 ? "公元前" + record.historicalDeathYears.First() + "年" : "未记录"));
                Rect textRect = new Rect(card.x + 10f, card.y + 84f, card.width - 20f, card.height - 92f);
                Widgets.Label(textRect, record.eulogyTextSnapshot ?? string.Empty);
            }
            Widgets.EndScrollView();
        }

        private void DrawCeremonialBurials(Rect rect)
        {
            List<HistoricalCeremonialBurialRecord> records = WorldComponent_HistoricalCeremonialBurials.Current?.records
                ?.OrderByDescending(record => record.completedGameTick).ToList() ?? new List<HistoricalCeremonialBurialRecord>();
            Rect view = new Rect(0f, 0f, rect.width - 20f, Math.Max(rect.height, records.Count * 100f + 30f));
            Widgets.BeginScrollView(rect, ref contentScroll, view);
            float y = 0f;
            if (records.Count == 0) Widgets.Label(new Rect(8f, 8f, view.width - 16f, 30f), "尚无已完成的重要历史人物礼葬记录。");
            foreach (HistoricalCeremonialBurialRecord record in records)
            {
                Rect card = new Rect(6f, y, view.width - 12f, 90f);
                Widgets.DrawMenuSection(card);
                Widgets.Label(new Rect(card.x + 10f, card.y + 6f, card.width - 20f, 26f), record.historicalCharacterNameSnapshot ?? record.historicalCharacterId);
                Widgets.Label(new Rect(card.x + 10f, card.y + 33f, card.width - 140f, 48f),
                    "历史年份：公元前" + record.historicalYear + "年　礼葬等级：" + record.burialRank
                    + "\n主石棺：" + record.mainSarcophagusQuality + "　材料：" + record.mainSarcophagusStuff
                    + "　累计礼葬声望：" + record.reputationAwarded);
                bool mapAvailable = record.worldTileId >= 0 && (Find.Maps?.Any(map => map?.Tile.Valid == true
                    && (int)map.Tile == record.worldTileId) == true);
                if (mapAvailable && Find.World?.grid != null
                    && record.worldTileId < Find.World.grid.TilesCount
                    && Widgets.ButtonText(new Rect(card.xMax - 122f, card.y + 28f, 112f, 30f), "定位陵寝"))
                    CameraJumper.TryJump(new PlanetTile(record.worldTileId), CameraJumper.MovementMode.Pan);
                y += 98f;
            }
            Widgets.EndScrollView();
        }

        private void DrawBurialHistory(Rect rect, WorldComponent_HumanitarianLegacy legacy)
        {
            List<HistoricalEventInstance> entries = (HistoricalEventManager.Current?.AllInstances ?? new List<HistoricalEventInstance>())
                .Where(instance => instance?.historicalBurial != null)
                .OrderByDescending(instance => instance.historicalBurial.startTick).ToList();
            float leftWidth = rect.width * 0.36f;
            Rect list = new Rect(rect.x, rect.y, leftWidth, rect.height);
            Rect detail = new Rect(list.xMax + 12f, rect.y, rect.width - leftWidth - 12f, rect.height);
            Widgets.DrawMenuSection(list);
            Widgets.DrawMenuSection(detail);
            Rect listInner = list.ContractedBy(8f);
            Rect listView = new Rect(0f, 0f, listInner.width - 18f, entries.Count * 58f);
            Widgets.BeginScrollView(listInner, ref contentScroll, listView);
            for (int i = 0; i < entries.Count; i++)
            {
                HistoricalEventInstance instance = entries[i];
                HistoricalBurialTask task = instance.historicalBurial;
                Rect row = new Rect(0f, i * 58f, listView.width, 54f);
                if (task.burialTaskId == selectedBurialTaskId) Widgets.DrawOptionSelected(row);
                Widgets.Label(new Rect(row.x + 6f, row.y + 3f, row.width - 12f, 24f), instance.Definition?.label ?? instance.eventId);
                int buried = task.burialRecords.Count(record => record.eligibleForBurialContribution && record.hasCompletedBurial);
                int total = task.burialRecords.Count(record => record.eligibleForBurialContribution);
                Widgets.Label(new Rect(row.x + 6f, row.y + 28f, row.width - 12f, 22f), buried + " / " + total + " 已安葬 · " + task.state);
                if (Widgets.ButtonInvisible(row)) selectedBurialTaskId = task.burialTaskId;
            }
            Widgets.EndScrollView();
            HistoricalEventInstance selected = entries.FirstOrDefault(instance => instance.historicalBurial?.burialTaskId == selectedBurialTaskId)
                ?? entries.FirstOrDefault();
            HistoricalBurialTask selectedTask = selected?.historicalBurial;
            if (selectedTask == null)
            {
                Widgets.Label(detail.ContractedBy(16f), "尚无历史战后安葬记录。");
                return;
            }
            selectedBurialTaskId = selectedTask.burialTaskId;
            Rect detailInner = detail.ContractedBy(12f);
            Rect detailView = new Rect(0f, 0f, detailInner.width - 18f, 520f + selectedTask.burialRecords.Count * 30f);
            Widgets.BeginScrollView(detailInner, ref careerDetailScroll, detailView);
            float y = 0f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, detailView.width, 34f), (selected.Definition?.label ?? selected.eventId) + " · 逝者的安息"); y += 38f;
            Text.Font = GameFont.Small;
            HistoricalBurialReport report = selectedTask.report;
            int burialReputation = legacy.Contributions.Where(item => item.sourceReportId == selectedTask.burialTaskId).Sum(item => item.reputationAwarded);
            Widgets.Label(new Rect(0f, y, detailView.width, 26f), "状态：" + selectedTask.state + "　日期：" + HistoricalCalendar.FormatDateTime(selected.scheduledTick)); y += 30f;
            Widgets.Label(new Rect(0f, y, detailView.width, 26f), "正式安葬：" + selectedTask.burialRecords.Count(record => record.eligibleForBurialContribution && record.hasCompletedBurial)
                + " / " + selectedTask.burialRecords.Count(record => record.eligibleForBurialContribution) + "　声望：" + burialReputation); y += 30f;
            Widgets.Label(new Rect(0f, y, detailView.width, 26f), "坟墓：" + (report?.graveBurials ?? 0) + "　石棺：" + (report?.sarcophagusBurials ?? 0)
                + "　不同交战方：" + selectedTask.burialRecords.Where(record => record.eligibleForBurialContribution && record.hasCompletedBurial)
                    .Select(record => record.originalBattleSideId).Where(id => !id.NullOrEmpty()).Distinct().Count()); y += 34f;
            foreach (HistoricalBurialContributorSummary contributor in selectedTask.contributors)
            {
                Widgets.Label(new Rect(0f, y, detailView.width, 24f), (contributor.nameSnapshot ?? "殖民者") + " · 安葬 " + contributor.burialCount + " 人"); y += 26f;
            }
            Widgets.Label(new Rect(0f, y, detailView.width, 26f), "遗体结算记录"); y += 28f;
            foreach (HistoricalBurialRecord record in selectedTask.burialRecords.Where(record => record.eligibleForBurialContribution))
            {
                Widgets.Label(new Rect(0f, y, detailView.width, 24f), (record.roleDisplayNameSnapshot ?? "历史士兵") + " · "
                    + (record.originalHistoricalStateId ?? "未知国家") + " · " + (record.originalBattleSideId ?? "交战方未知")
                    + " · " + record.currentPhysicalStatus + (record.hasCompletedBurial ? " · " + (record.firstBurialContributorName ?? "贡献者未知") : string.Empty));
                y += 26f;
            }
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private void DrawMedicalCareers(Rect rect, WorldComponent_HumanitarianLegacy legacy)
        {
            Rect controls = new Rect(8f, 4f, rect.width - 16f, 30f);
            careerSearch = Widgets.TextField(new Rect(controls.x, controls.y, controls.width * 0.66f, controls.height), careerSearch ?? string.Empty);
            string statusLabel = careerStatusFilter switch { "Active" => "在殖民地", "Deceased" => "已故", "Departed" => "已离开", "Unknown" => "未知", _ => "全部" };
            if (Widgets.ButtonText(new Rect(controls.x + controls.width * 0.68f, controls.y, controls.width * 0.32f, controls.height),
                "状态：" + statusLabel + "（切换）"))
                careerStatusFilter = careerStatusFilter switch { "" => "Active", "Active" => "Deceased", "Deceased" => "Departed", "Departed" => "Unknown", _ => "" };
            List<HistoricalMedicalCareerRecord> careers = legacy.MedicalCareers.OrderByDescending(record => record.lastContributionTick).ToList();
            if (!careerStatusFilter.NullOrEmpty()) careers = careers.Where(record => record.status.ToString() == careerStatusFilter).ToList();
            if (!careerSearch.NullOrEmpty()) careers = careers.Where(record =>
                ((record.nameSnapshot ?? "") + " " + record.colonistPersistentId).IndexOf(careerSearch, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            float bodyY = 42f;
            float listWidth = rect.width * 0.39f;
            Rect listRect = new Rect(8f, bodyY, listWidth, rect.height - bodyY - 6f);
            Rect detailRect = new Rect(listRect.xMax + 12f, bodyY, rect.width - listWidth - 28f, listRect.height);
            Widgets.DrawMenuSection(listRect);
            Widgets.DrawMenuSection(detailRect);
            Rect inner = listRect.ContractedBy(6f);
            Rect view = new Rect(0f, 0f, inner.width - 18f, careers.Count * 68f);
            Widgets.BeginScrollView(inner, ref contentScroll, view);
            for (int i = 0; i < careers.Count; i++)
            {
                HistoricalMedicalCareerRecord career = careers[i];
                Rect row = new Rect(0f, i * 68f, view.width, 64f);
                if (career.colonistPersistentId == selectedCareerId) Widgets.DrawBoxSolid(row, new Color(0.35f, 0.29f, 0.19f, 1f));
                Widgets.Label(new Rect(row.x + 6f, row.y + 3f, row.width - 12f, 24f), career.nameSnapshot ?? "未知医者");
                Widgets.Label(new Rect(row.x + 6f, row.y + 27f, row.width - 12f, 34f),
                    "成功救援 " + career.totalSuccessfulRescues + " · " + MedicalCareerStatusLabel(career.status)
                    + " · " + HistoricalMedicalCareerService.HonorForLevel(career.currentHonorLevel)?.label);
                if (Widgets.ButtonInvisible(row)) selectedCareerId = career.colonistPersistentId;
            }
            Widgets.EndScrollView();
            HistoricalMedicalCareerRecord selected = careers.FirstOrDefault(record => record.colonistPersistentId == selectedCareerId);
            if (selected == null && careers.Count > 0) selected = careers[0];
            if (selected == null) { Widgets.Label(detailRect.ContractedBy(12f), "尚无个人医疗贡献记录。只有实际完成有效治疗的殖民者会出现在此处。"); return; }
            Rect detail = detailRect.ContractedBy(8f);
            float battleHeight = (selected.battleContributions?.Count ?? 0) * 82f;
            float promotionHeight = (selected.promotionRecords?.Count ?? 0) * 48f;
            float achievementHeight = (HistoricalMedicalCareerService.AchievementsFor(selected)?.Count ?? 0) * 24f;
            float storyHeight = legacy.GratitudeStories.Count(story => story.recipientPawnId == selected.colonistPersistentId) * 28f;
            Rect detailView = new Rect(0f, 0f, detail.width - 18f,
                500f + battleHeight + promotionHeight + achievementHeight + storyHeight);
            Widgets.BeginScrollView(detail, ref careerDetailScroll, detailView);
            float y = 0f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, detailView.width, 32f), selected.nameSnapshot ?? "医者历史档案");
            y += 36f;
            Text.Font = GameFont.Small;
            DrawDetail(detailView, ref y, "身份状态", MedicalCareerStatusLabel(selected.status));
            DrawDetail(detailView, ref y, "首次有效治疗", selected.firstContributionTick >= 0 ? HistoricalCalendar.FormatDateTime(selected.firstContributionTick) : "日期未知");
            DrawDetail(detailView, ref y, "最近有效治疗", selected.lastContributionTick >= 0 ? HistoricalCalendar.FormatDateTime(selected.lastContributionTick) : "日期未知");
            DrawDetail(detailView, ref y, "累计治疗伤员", selected.totalUniquePatientsTreated.ToString());
            DrawDetail(detailView, ref y, "累计成功救援", selected.totalSuccessfulRescues.ToString());
            DrawDetail(detailView, ref y, "累计有效治疗操作", selected.totalEffectiveTends.ToString());
            DrawDetail(detailView, ref y, "参与战役", selected.participatedBattleIds.Count + " · 成功救援战役 " + selected.successfulBattleIds.Count);
            DrawDetail(detailView, ref y, "跨交战方救援", selected.crossSideBattleIds.Count + " 场");
            DrawDetail(detailView, ref y, "救助历史国家", selected.rescuedHistoricalStateIds.Count + " 个：" + string.Join("、", selected.rescuedHistoricalStateIds));
            HistoricalMedicalHonorDef next;
            int remaining = HistoricalMedicalCareerService.ProgressTowardNext(selected, out next);
            DrawDetail(detailView, ref y, "当前 / 最高荣誉", (HistoricalMedicalCareerService.HonorForLevel(selected.currentHonorLevel)?.label ?? "无")
                + " / " + (HistoricalMedicalCareerService.HonorForLevel(selected.highestHonorLevel)?.label ?? "无"));
            if (next != null) DrawDetail(detailView, ref y, "下一荣誉进度", selected.totalSuccessfulRescues + " / " + next.requiredSuccessfulRescues + " · 尚需 " + remaining + " 人");
            DrawSectionLabel(detailView, ref y, "个人成就");
            List<HistoricalMedicalCareerAchievementDef> achievements = HistoricalMedicalCareerService.AchievementsFor(selected);
            DrawDetail(detailView, ref y, "已解锁", achievements.Count == 0 ? "暂无" : string.Join("、", achievements.Select(def => def.label)));
            DrawSectionLabel(detailView, ref y, "荣誉晋升记录");
            foreach (HistoricalMedicalHonorPromotionRecord promotion in selected.promotionRecords ?? new List<HistoricalMedicalHonorPromotionRecord>())
                DrawDetail(detailView, ref y, HistoricalMedicalCareerService.HonorForLevel(promotion.newHonorLevel)?.label ?? "荣誉晋升",
                    promotion.importedFromExistingHistory ? "由旧存档记录迁入，原日期不可确认" : promotion.promotionGameTick >= 0
                        ? HistoricalCalendar.FormatDateTime(promotion.promotionGameTick) : "日期未知");
            DrawSectionLabel(detailView, ref y, "历史战役贡献");
            foreach (HistoricalMedicalBattleContribution battle in selected.battleContributions ?? new List<HistoricalMedicalBattleContribution>())
            {
                string label = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(battle.historicalEventId)?.label ?? battle.historicalEventId ?? "历史战役";
                DrawDetail(detailView, ref y, label, "公元前" + battle.historicalYear + "年 · 治疗 " + battle.uniquePatientsTreated
                    + " 人 / " + battle.effectiveTends + " 次 · 成功救援 " + battle.successfulRescues + " 人 · 交战方 "
                    + string.Join("、", battle.rescuedBattleSideIds) + (battle.historicalDataIncomplete ? " · 部分旧数据缺失" : ""));
            }
            DrawSectionLabel(detailView, ref y, "关联感恩故事");
            foreach (HistoricalGratitudeStoryRecord story in legacy.GratitudeStories.Where(story => story.recipientPawnId == selected.colonistPersistentId))
            {
                string storyTitle = story.resolvedLetterTitle ?? "获救者的感谢";
                if (Widgets.ButtonText(new Rect(0f, y, detailView.width - 8f, 26f), storyTitle + " · " + StoryEventLabel(story)))
                { selectedStoryId = story.storyId; selectedPage = 4; }
                y += 30f;
            }
            Widgets.EndScrollView();
        }

        private static void DrawSectionLabel(Rect rect, ref float y, string label)
        {
            y += 6f;
            Widgets.Label(new Rect(0f, y, rect.width, 24f), label);
            y += 25f;
        }

        private static string MedicalCareerStatusLabel(HistoricalMedicalCareerStatus status) => status switch
        {
            HistoricalMedicalCareerStatus.Active => "在殖民地",
            HistoricalMedicalCareerStatus.Deceased => "已故",
            HistoricalMedicalCareerStatus.Departed => "已离开",
            _ => "未知"
        };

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
            string[] stories =
            {
                "石 · 周王室 · 王室步卒 · 已寄出感恩信",
                "我在骊山之变中受伤时，最担心的是家中年迈父母。幸而你们救了我，我终于有机会回去照料他们。",
                "预览内容使用临时模拟数据，不会写入存档。"
            };
            string[] lines = selectedPage switch
            {
                0 => overview,
                1 => reports,
                2 => achievements,
                3 => ledger,
                _ => stories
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

        private void DrawGratitudeStories(Rect rect, WorldComponent_HumanitarianLegacy legacy)
        {
            Rect controls = new Rect(8f, 4f, rect.width - 16f, 30f);
            storySearch = Widgets.TextField(new Rect(controls.x, controls.y, controls.width * 0.34f,
                controls.height), storySearch ?? string.Empty);
            storyStateFilter = Widgets.TextField(new Rect(controls.x + controls.width * 0.36f,
                controls.y, controls.width * 0.22f, controls.height), storyStateFilter ?? string.Empty);
            storyDoctorFilter = Widgets.TextField(new Rect(controls.x + controls.width * 0.60f,
                controls.y, controls.width * 0.40f, controls.height), storyDoctorFilter ?? string.Empty);
            Widgets.Label(new Rect(controls.x, controls.yMax + 2f, controls.width * 0.34f, 20f), "搜索事件、姓名或故事");
            Widgets.Label(new Rect(controls.x + controls.width * 0.36f, controls.yMax + 2f,
                controls.width * 0.22f, 20f), "历史国家 ID");
            Widgets.Label(new Rect(controls.x + controls.width * 0.60f, controls.yMax + 2f,
                controls.width * 0.40f, 20f), "救治者姓名");

            List<HistoricalGratitudeStoryRecord> stories = legacy.GratitudeStories
                .OrderBy(story => story.historicalYear).ThenBy(story => story.evacuationGameTick).ToList();
            if (!storySearch.NullOrEmpty()) stories = stories.Where(story =>
            {
                string text = (story.resolvedLetterTitle ?? string.Empty) + " " + (story.resolvedLetterBody ?? string.Empty)
                    + " " + StoryEventLabel(story) + " " + (story.historicalEventId ?? string.Empty)
                    + " " + (story.personalNameSnapshot ?? string.Empty);
                return text.IndexOf(storySearch, StringComparison.OrdinalIgnoreCase) >= 0;
            }).ToList();
            if (!storyStateFilter.NullOrEmpty()) stories = stories.Where(story =>
                (story.historicalStateId ?? string.Empty).IndexOf(storyStateFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (!storyDoctorFilter.NullOrEmpty()) stories = stories.Where(story =>
                (story.recipientNameSnapshot ?? string.Empty).IndexOf(storyDoctorFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            float bodyY = 52f;
            float listWidth = rect.width * 0.43f;
            Rect listRect = new Rect(8f, bodyY, listWidth, rect.height - bodyY - 6f);
            Rect detailRect = new Rect(listRect.xMax + 12f, bodyY, rect.width - listWidth - 28f, listRect.height);
            Widgets.DrawMenuSection(listRect);
            Widgets.DrawMenuSection(detailRect);
            Rect inner = listRect.ContractedBy(6f);
            Rect view = new Rect(0f, 0f, inner.width - 18f, stories.Count * 62f);
            Widgets.BeginScrollView(inner, ref contentScroll, view);
            for (int i = 0; i < stories.Count; i++)
            {
                HistoricalGratitudeStoryRecord story = stories[i];
                Rect row = new Rect(0f, i * 62f, view.width, 58f);
                if (selectedStoryId == story.storyId) Widgets.DrawBoxSolid(row, new Color(0.35f, 0.29f, 0.19f, 1f));
                string name = story.personalNameSnapshot.NullOrEmpty() ? story.militaryRoleNameSnapshot : story.personalNameSnapshot;
                Widgets.Label(new Rect(row.x + 6f, row.y + 4f, row.width - 12f, 23f),
                    name.NullOrEmpty() ? "一名获救者" : name);
                Widgets.Label(new Rect(row.x + 6f, row.y + 28f, row.width - 12f, 22f),
                    StoryEventLabel(story) + " · " + StoryHistoricalStateLabel(story.historicalStateId)
                    + (story.letterSent ? " · 已寄出" : " · 未寄出"));
                if (Widgets.ButtonInvisible(row)) selectedStoryId = story.storyId;
            }
            Widgets.EndScrollView();
            HistoricalGratitudeStoryRecord selected = stories.FirstOrDefault(story => story.storyId == selectedStoryId);
            if (selected == null && stories.Count > 0) selected = stories[0];
            if (selected == null)
            {
                Widgets.Label(detailRect.ContractedBy(12f), "尚无获救者个人故事。成功救援并撤离的伤员可能寄来感恩信。");
                return;
            }
            Rect detail = detailRect.ContractedBy(8f);
            string bodyText = selected.resolvedLetterBody ?? "故事正文不可用。";
            float bodyHeight = Mathf.Max(90f, Text.CalcHeight(bodyText, detail.width - 12f));
            Rect detailView = new Rect(0f, 0f, detail.width - 18f, 390f + bodyHeight);
            Widgets.BeginScrollView(detail, ref storyDetailScroll, detailView);
            float y = 0f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, detailView.width, 34f), selected.resolvedLetterTitle ?? "获救者的感谢");
            y += 38f;
            Text.Font = GameFont.Small;
            DrawDetail(detailView, ref y, "历史事件", StoryEventLabel(selected));
            DrawDetail(detailView, ref y, "历史年份", "公元前" + selected.historicalYear + "年");
            DrawDetail(detailView, ref y, "实际撤离时间", selected.evacuationGameTick >= 0
                ? HistoricalCalendar.FormatDateTime(selected.evacuationGameTick) : "记录日期未知");
            DrawDetail(detailView, ref y, "最终撤离结果", "成功获救并离开战场");
            DrawDetail(detailView, ref y, "原所属历史国家", StoryHistoricalStateLabel(selected.historicalStateId)
                + "（" + (selected.historicalStateId ?? "未知") + "）");
            DrawDetail(detailView, ref y, "交战方", selected.originalBattleSideId);
            DrawDetail(detailView, ref y, "伤员身份", selected.militaryRoleNameSnapshot);
            DrawDetail(detailView, ref y, "故事姓名", selected.personalNameSnapshot ?? "未显示");
            DrawDetail(detailView, ref y, "故乡", selected.homelandDescription);
            DrawDetail(detailView, ref y, "战前生活", selected.occupationDescription);
            DrawDetail(detailView, ref y, "家庭情况", selected.familyDescription);
            DrawDetail(detailView, ref y, "战后愿望", selected.aspirationDescription);
            DrawDetail(detailView, ref y, "主要救治者", selected.recipientNameSnapshot);
            y += 6f;
            Rect storyText = new Rect(0f, y, detailView.width, bodyHeight);
            Widgets.Label(storyText, bodyText);
            Widgets.EndScrollView();
        }

        private static string StoryEventLabel(HistoricalGratitudeStoryRecord story)
        {
            string label = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(story?.historicalEventId)?.label;
            return label.NullOrEmpty() ? story?.historicalEventId ?? "历史战役" : label;
        }

        private static string StoryHistoricalStateLabel(string stateId) => stateId switch
        {
            "Zhou" => "周王室",
            "Zheng" => "郑国",
            "Shen" => "申国",
            "Zeng" => "缯国",
            "Quanrong" => "犬戎",
            _ => stateId.NullOrEmpty() ? "历史阵营未知" : stateId
        };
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
