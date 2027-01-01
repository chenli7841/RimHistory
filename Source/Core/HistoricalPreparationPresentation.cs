using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using Verse;

namespace RimHistory.Core
{
    /// <summary>
    /// A persisted, read-only summary of facts owned by the existing preparation, seating,
    /// banquet, village and dialogue systems. It deliberately contains no combined quality score.
    /// </summary>
    public sealed class HistoricalCeremonyPresentationReport : IExposable
    {
        public int lastUpdatedTick = -1;
        public string snapshotId;
        public bool preparationSnapshotLocked;
        public float lockedFloorCoverage;
        public float liveFloorCoverage;
        public float lockedCleanCellRatio;
        public float liveCleanCellRatio;
        public int lockedActiveLightingCount;
        public int liveActiveLightingCount;
        public int processionalRouteCellCount;
        public float processionalRouteFloorCoverage;
        public int routeObstructedCellCount;
        public int illuminatedActivityCellCount;
        public int darkActivityCellCount;
        public int actualSeatedCount = -1;
        public int eligibleAudienceCount;
        public int actualDinerCount;
        public int actualFineMealsConsumed;
        public int actualLavishMealsConsumed;
        public int actualResidentCount;
        public int actualHousedResidentCount;
        public int actualResidentAttendeeCount;
        public int completedReceptionTopicCount;
        public int completedPrivateConversationCount;
        public int actualArtworkAppreciationCount;
        public List<int> appreciatedArtworkThingIds = new List<int>();
        public int completedFirelitConversationCount;
        public int recoveredHistoricalBodies;
        public int buriedHistoricalBodies;
        public int buriedEnemySoldiers;
        public bool artworkActivityRecorded;

        public void ExposeData()
        {
            Scribe_Values.Look(ref lastUpdatedTick, "lastUpdatedTick", -1);
            Scribe_Values.Look(ref snapshotId, "snapshotId");
            Scribe_Values.Look(ref preparationSnapshotLocked, "preparationSnapshotLocked", false);
            Scribe_Values.Look(ref lockedFloorCoverage, "lockedFloorCoverage", 0f);
            Scribe_Values.Look(ref liveFloorCoverage, "liveFloorCoverage", 0f);
            Scribe_Values.Look(ref lockedCleanCellRatio, "lockedCleanCellRatio", 0f);
            Scribe_Values.Look(ref liveCleanCellRatio, "liveCleanCellRatio", 0f);
            Scribe_Values.Look(ref lockedActiveLightingCount, "lockedActiveLightingCount", 0);
            Scribe_Values.Look(ref liveActiveLightingCount, "liveActiveLightingCount", 0);
            Scribe_Values.Look(ref processionalRouteCellCount, "processionalRouteCellCount", 0);
            Scribe_Values.Look(ref processionalRouteFloorCoverage, "processionalRouteFloorCoverage", 0f);
            Scribe_Values.Look(ref routeObstructedCellCount, "routeObstructedCellCount", 0);
            Scribe_Values.Look(ref illuminatedActivityCellCount, "illuminatedActivityCellCount", 0);
            Scribe_Values.Look(ref darkActivityCellCount, "darkActivityCellCount", 0);
            Scribe_Values.Look(ref actualSeatedCount, "actualSeatedCount", -1);
            Scribe_Values.Look(ref eligibleAudienceCount, "eligibleAudienceCount", 0);
            Scribe_Values.Look(ref actualDinerCount, "actualDinerCount", 0);
            Scribe_Values.Look(ref actualFineMealsConsumed, "actualFineMealsConsumed", 0);
            Scribe_Values.Look(ref actualLavishMealsConsumed, "actualLavishMealsConsumed", 0);
            Scribe_Values.Look(ref actualResidentCount, "actualResidentCount", 0);
            Scribe_Values.Look(ref actualHousedResidentCount, "actualHousedResidentCount", 0);
            Scribe_Values.Look(ref actualResidentAttendeeCount, "actualResidentAttendeeCount", 0);
            Scribe_Values.Look(ref completedReceptionTopicCount, "completedReceptionTopicCount", 0);
            Scribe_Values.Look(ref completedPrivateConversationCount, "completedPrivateConversationCount", 0);
            Scribe_Values.Look(ref actualArtworkAppreciationCount, "actualArtworkAppreciationCount", 0);
            Scribe_Collections.Look(ref appreciatedArtworkThingIds, "appreciatedArtworkThingIds", LookMode.Value);
            Scribe_Values.Look(ref completedFirelitConversationCount, "completedFirelitConversationCount", 0);
            Scribe_Values.Look(ref recoveredHistoricalBodies, "recoveredHistoricalBodies", 0);
            Scribe_Values.Look(ref buriedHistoricalBodies, "buriedHistoricalBodies", 0);
            Scribe_Values.Look(ref buriedEnemySoldiers, "buriedEnemySoldiers", 0);
            Scribe_Values.Look(ref artworkActivityRecorded, "artworkActivityRecorded", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                appreciatedArtworkThingIds = (appreciatedArtworkThingIds ?? new List<int>()).Distinct().ToList();
        }

        public HistoricalCeremonyPresentationReport Copy() => (HistoricalCeremonyPresentationReport)MemberwiseClone();
    }

    public static class HistoricalPreparationPresentationService
    {
        private const int RefreshIntervalTicks = 600;
        private const string EventId = "HE_ZhengWuGongAccession";

        public static void Tick(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime scene, Map map, int now)
        {
            if (instance?.eventId != EventId || scene == null || map == null || map.Disposed) return;
            HistoricalCeremonyPresentationReport report = scene.presentationReport;
            if (report != null && report.lastUpdatedTick >= 0 && now - report.lastUpdatedTick < RefreshIntervalTicks) return;
            report = Capture(instance, scene, map, now);
            scene.presentationReport = report;
        }

        public static HistoricalCeremonyPresentationReport Current(HistoricalEventInstance instance)
        {
            HistoricalCeremonyPresentationReport report = instance?.accessionScene?.presentationReport;
            if (report != null) return report;
            if (instance?.preparationAchievements == null) return null;
            HistoricalCeremonyPreparationResult result = HistoricalCeremonyPreparationService.ResultFor(instance);
            if (result?.EvaluationAvailable != true) return null;
            return FromPreparation(instance, result, Find.TickManager?.TicksGame ?? -1);
        }

        public static string Describe(HistoricalEventInstance instance)
        {
            HistoricalCeremonyPresentationReport report = Current(instance);
            if (report == null) return "现场表现摘要：尚无可读取的筹备或实际行为记录。旧存档不会补造过去的现场表现。";
            string floor = report.preparationSnapshotLocked
                ? "仪式前地板覆盖 " + Percent(report.lockedFloorCoverage) + "，当前 " + Percent(report.liveFloorCoverage)
                : "当前地板覆盖 " + Percent(report.liveFloorCoverage) + "，仪式前快照尚未锁定";
            string route = report.processionalRouteCellCount > 0
                ? "礼道铺装 " + Percent(report.processionalRouteFloorCoverage) + "，受阻地格 " + report.routeObstructedCellCount
                : "礼道沿用现有仪仗路线，未单独配置路线地标";
            string cleanliness = report.preparationSnapshotLocked
                ? "仪式前洁净率 " + Percent(report.lockedCleanCellRatio) + "，当前 " + Percent(report.liveCleanCellRatio)
                : "当前洁净率 " + Percent(report.liveCleanCellRatio);
            string seating = report.actualSeatedCount < 0 ? "实际就座尚未统计"
                : "实际就座 " + report.actualSeatedCount + " / " + report.eligibleAudienceCount + " 人";
            string dining = "实际进食 " + report.actualDinerCount + " 人（精致食物 " + report.actualFineMealsConsumed
                + " 份，奢侈食物 " + report.actualLavishMealsConsumed + " 份）";
            string residents = "实际村民 " + report.actualResidentCount + " 人，已入住 " + report.actualHousedResidentCount
                + " 人，实际参加观礼 " + report.actualResidentAttendeeCount + " 人";
            string light = "有效古代照明 " + report.liveActiveLightingCount + " 座；活动区亮格 "
                + report.illuminatedActivityCellCount + "，暗格 " + report.darkActivityCellCount;
            string artwork = report.artworkActivityRecorded ? "实际欣赏艺术品 " + report.actualArtworkAppreciationCount + " 件"
                : "尚无艺术品欣赏记录";
            string continuity = "历史连续性记录：收殓 " + report.recoveredHistoricalBodies + "，安葬 "
                + report.buriedHistoricalBodies + "，原敌方士兵安葬 " + report.buriedEnemySoldiers;
            return "现场筹备与实际表现\n" + floor + "\n" + route + "\n" + cleanliness + "\n" + light
                + "\n" + seating + "\n" + dining + "\n" + residents + "\n接待交流主题 "
                + report.completedReceptionTopicCount + " 项，私人对白 " + report.completedPrivateConversationCount + " 项。\n"
                + continuity + "\n" + artwork + "；火盆/营火旁交流 " + report.completedFirelitConversationCount + " 次。\n"
                + "这些数据来自现有子系统，彼此分开统计，不汇总为单一礼仪等级。";
        }

        public static string FinalSummary(HistoricalEventInstance instance)
        {
            HistoricalAccessionSceneRuntime scene = instance?.accessionScene;
            Map map = scene?.successor?.Map;
            if (instance?.eventId == EventId && scene != null && map != null && !map.Disposed)
            {
                scene.presentationReport = Capture(instance, scene, map, Find.TickManager?.TicksGame ?? -1);
            }
            HistoricalCeremonyPresentationReport report = Current(instance);
            return report == null ? "此版本未保存现场表现摘要。" : Describe(instance);
        }

        private static HistoricalCeremonyPresentationReport Capture(HistoricalEventInstance instance,
            HistoricalAccessionSceneRuntime scene, Map map, int now)
        {
            HistoricalCeremonyPreparationResult current = HistoricalCeremonyPreparationService.ResultFor(instance);
            HistoricalCeremonyPreparationResult locked = instance.preparationAchievements?.snapshot?.result;
            HistoricalCeremonyPresentationReport report = FromPreparation(instance, current, now);
            HistoricalCeremonyPresentationReport previous = scene.presentationReport;
            if (previous != null)
            {
                report.appreciatedArtworkThingIds = (previous.appreciatedArtworkThingIds ?? new List<int>()).Distinct().ToList();
                report.actualArtworkAppreciationCount = report.appreciatedArtworkThingIds.Count;
                report.artworkActivityRecorded = report.actualArtworkAppreciationCount > 0;
                report.completedFirelitConversationCount = previous.completedFirelitConversationCount;
            }
            report.preparationSnapshotLocked = locked?.EvaluationAvailable == true;
            if (report.preparationSnapshotLocked)
            {
                report.snapshotId = instance.preparationAchievements.snapshot.eventInstanceId + ":"
                    + instance.preparationAchievements.snapshot.capturedTick;
                report.lockedFloorCoverage = locked.ArtificialFloorCoverage;
                report.lockedCleanCellRatio = locked.CleanCellRatio;
                report.lockedActiveLightingCount = locked.ActiveLightingBuildingCount;
            }
            List<IntVec3> route = (scene.layout?.protectedRouteCells ?? new List<IntVec3>())
                .Where(cell => cell.InBounds(map)).Distinct().ToList();
            report.processionalRouteCellCount = route.Count;
            if (route.Count > 0)
            {
                int floored = route.Count(cell => IsArtificialFloor(map, cell));
                report.processionalRouteFloorCoverage = (float)floored / route.Count;
                report.routeObstructedCellCount = route.Count(cell => !cell.Standable(map));
            }
            List<IntVec3> activityCells = ResolveActivityCells(map, scene);
            if (map.glowGrid != null)
            {
                report.illuminatedActivityCellCount = activityCells.Count(cell => map.glowGrid.GroundGlowAt(cell) >= 0.3f);
                report.darkActivityCellCount = Math.Max(0, activityCells.Count - report.illuminatedActivityCellCount);
            }
            HistoricalCeremonySeatingRuntime seating = scene.seating;
            report.actualSeatedCount = seating?.snapshot?.evaluationAvailable == true ? seating.snapshot.actualSeatedPawnCount
                : seating?.currentActualSeatedCount ?? -1;
            report.eligibleAudienceCount = seating?.snapshot?.evaluationAvailable == true ? seating.snapshot.eligibleAudienceCount
                : seating?.eligibleAudience?.Count ?? 0;
            List<HistoricalBanquetMealRecord> meals = (scene.banquet?.records ?? new List<HistoricalBanquetMealRecord>())
                .Where(record => record != null && record.consumedCount > 0).ToList();
            report.actualDinerCount = meals.Select(record => record.pawnId).Distinct().Count();
            report.actualFineMealsConsumed = meals.Where(record => record.tier == HistoricalBanquetMealTier.Fine).Sum(record => record.consumedCount);
            report.actualLavishMealsConsumed = meals.Where(record => record.tier == HistoricalBanquetMealTier.Lavish).Sum(record => record.consumedCount);
            List<Pawn> residents = (scene.residents ?? new List<Pawn>()).Where(pawn => pawn != null && !pawn.Dead).Distinct().ToList();
            report.actualResidentCount = residents.Count;
            report.actualResidentAttendeeCount = residents.Count(pawn => pawn.Spawned && pawn.Map == map
                && scene.reception?.participants?.Contains(pawn) == true);
            DynamicPopulation.CivilianSettlementState settlement = Find.World?.GetComponent<DynamicPopulation.WorldComponent_DynamicPopulation>()
                ?.GetByTile(instance.targetTileId);
            report.actualHousedResidentCount = settlement?.VillageProject?.HousingSubQuest?.HousedVillagerCount
                ?? settlement?.VillageProject?.CachedAssignedResidentCount ?? settlement?.VillageProject?.ResidentsArrived ?? 0;
            report.completedReceptionTopicCount = scene.reception?.completedTopicIds?.Count ?? 0;
            report.completedPrivateConversationCount = scene.privateConversation?.completedTopicIds?.Count ?? 0;
            report.recoveredHistoricalBodies = instance.accessionScene?.performance?.selectedBranches?.Contains("HuanRecovered") == true
                || instance.accessionScene?.performance?.selectedBranches?.Contains("HuanBuried") == true ? 1 : 0;
            report.buriedHistoricalBodies = instance.accessionScene?.performance?.selectedBranches?.Contains("HuanBuried") == true ? 1 : 0;
            report.buriedEnemySoldiers = instance.historicalBurial?.burialRecords?.Count(record => record != null
                && record.hasCompletedBurial && !record.isSpecialHistoricalPerson
                && record.originalBattleSideId?.EndsWith(":lishan_quanrong", StringComparison.Ordinal) == true) ?? 0;
            report.artworkActivityRecorded = report.actualArtworkAppreciationCount > 0;
            return report;
        }

        public static void RecordArtworkAppreciation(HistoricalEventInstance instance, Thing artwork)
        {
            if (instance?.eventId != EventId || artwork == null || artwork.Destroyed || instance.accessionScene == null) return;
            HistoricalCeremonyPresentationReport report = instance.accessionScene.presentationReport
                ?? (instance.accessionScene.presentationReport = new HistoricalCeremonyPresentationReport());
            report.appreciatedArtworkThingIds = report.appreciatedArtworkThingIds ?? new List<int>();
            if (!report.appreciatedArtworkThingIds.Contains(artwork.thingIDNumber))
                report.appreciatedArtworkThingIds.Add(artwork.thingIDNumber);
            report.actualArtworkAppreciationCount = report.appreciatedArtworkThingIds.Count;
            report.artworkActivityRecorded = report.actualArtworkAppreciationCount > 0;
            report.lastUpdatedTick = Find.TickManager?.TicksGame ?? report.lastUpdatedTick;
        }

        public static void RecordFirelitConversation(HistoricalEventInstance instance)
        {
            if (instance?.eventId != EventId || instance.accessionScene == null) return;
            HistoricalCeremonyPresentationReport report = instance.accessionScene.presentationReport
                ?? (instance.accessionScene.presentationReport = new HistoricalCeremonyPresentationReport());
            report.completedFirelitConversationCount++;
            report.lastUpdatedTick = Find.TickManager?.TicksGame ?? report.lastUpdatedTick;
        }

        private static HistoricalCeremonyPresentationReport FromPreparation(HistoricalEventInstance instance,
            HistoricalCeremonyPreparationResult result, int now) => new HistoricalCeremonyPresentationReport
            {
                lastUpdatedTick = now,
                liveFloorCoverage = result?.ArtificialFloorCoverage ?? 0f,
                liveCleanCellRatio = result?.CleanCellRatio ?? 0f,
                liveActiveLightingCount = result?.ActiveLightingBuildingCount ?? 0,
                preparationSnapshotLocked = instance?.preparationAchievements?.snapshot?.result?.EvaluationAvailable == true
            };

        private static List<IntVec3> ResolveActivityCells(Map map, HistoricalAccessionSceneRuntime scene)
        {
            if (map == null || scene == null) return new List<IntVec3>();
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            string marker = DefDatabase<HistoricalAccessionSceneDef>.AllDefsListForReading
                .FirstOrDefault(def => def != null && def.eventId == EventId)?.receptionAreaMarkerId ?? "zw_accession_reception_area";
            List<IntVec3> cells = layouts?.GetZoneCells(map, marker)?.Where(cell => cell.InBounds(map) && cell.Standable(map)).Distinct().ToList()
                ?? new List<IntVec3>();
            if (cells.Count == 0)
                cells = (scene.reception?.groups ?? new List<HistoricalReceptionActivityGroup>())
                    .Where(group => group != null && group.started && !group.completed)
                    .SelectMany(group => group.targetCells ?? new List<IntVec3>()).Where(cell => cell.InBounds(map) && cell.Standable(map)).Distinct().ToList();
            return cells;
        }

        private static bool IsArtificialFloor(Map map, IntVec3 cell)
        {
            TerrainDef terrain = map?.terrainGrid?.TerrainAt(cell);
            TerrainDef underlying = map?.terrainGrid?.UnderTerrainAt(cell);
            return terrain?.IsFloor == true && (!terrain.natural || underlying != terrain);
        }

        private static string Percent(float value) => (Math.Max(0f, Math.Min(1f, value)) * 100f).ToString("0.0") + "%";
    }
}
