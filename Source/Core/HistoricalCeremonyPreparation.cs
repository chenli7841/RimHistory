using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalPreparationLifecycle { Inactive, Preparing, SnapshotCaptured, Finalized, Unavailable }
    public enum HistoricalAchievementTier { NotEvaluated, NotAchieved, Bronze, Silver, Gold }

    public sealed class HistoricalCeremonyPreparationDef : Def
    {
        public string eventId;
        public string evaluationAreaMarkerId = "zw_accession_event_area";
        public int evaluationIntervalTicks = 600;
        public float floorBronzeThreshold = 0.50f;
        public float floorSilverThreshold = 0.80f;
        public float floorGoldThreshold = 1f;
        public float cleanBronzeThreshold = 0.90f;
        public float cleanSilverThreshold = 0.98f;
        public float cleanGoldThreshold = 1f;
        public bool requireNoCorpses = true;
        public bool goldRequiresNoFilth = true;
        public int lightsBronzeCount = 4;
        public int lightsSilverCount = 8;
        public int lightsGoldCount = 12;
        public List<string> allowedAncientLightingDefs = new List<string> { "TorchLamp", "Brazier" };

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            else if (!DefDatabase<HistoricalEventDef>.AllDefsListForReading.Any(item => item?.defName == eventId
                && item.milestoneSceneDefName == "HR_ZhengWuGongAccessionScene"))
                yield return "eventId must reference the Zheng accession milestone.";
            if (string.IsNullOrWhiteSpace(evaluationAreaMarkerId)) yield return "evaluationAreaMarkerId is required.";
            if (evaluationIntervalTicks < 60) yield return "evaluationIntervalTicks must be at least 60.";
            if (!ValidThresholds(floorBronzeThreshold, floorSilverThreshold, floorGoldThreshold)
                || !ValidThresholds(cleanBronzeThreshold, cleanSilverThreshold, cleanGoldThreshold))
                yield return "Floor and cleanliness thresholds must be ascending values from 0 to 1.";
            if (lightsBronzeCount < 0 || lightsSilverCount < lightsBronzeCount || lightsGoldCount < lightsSilverCount)
                yield return "Lighting count thresholds must be non-negative and ascending.";
        }

        private static bool ValidThresholds(float bronze, float silver, float gold) =>
            bronze >= 0f && bronze <= silver && silver <= gold && gold <= 1f;
    }

    public sealed class HistoricalCeremonyThingCount : IExposable
    {
        public string ThingDefName;
        public int Count;
        public void ExposeData()
        {
            Scribe_Values.Look(ref ThingDefName, "thingDefName");
            Scribe_Values.Look(ref Count, "count", 0);
        }
    }

    public sealed class HistoricalCeremonyPreparationResult : IExposable
    {
        public bool EvaluationAvailable;
        public int EligibleFloorCellCount;
        public int ArtificialFloorCellCount;
        public float ArtificialFloorCoverage;
        public HistoricalAchievementTier FloorTier = HistoricalAchievementTier.NotEvaluated;
        public int EvaluatedCellCount;
        public int CleanCellCount;
        public int DirtyCellCount;
        public float CleanCellRatio;
        public int FilthThingCount;
        public float TotalFilthThickness;
        public int BloodFilthCount;
        public int CorpseCount;
        public HistoricalAchievementTier CleanlinessTier = HistoricalAchievementTier.NotEvaluated;
        public int TotalEligibleLightingBuildings;
        public int ActiveLightingBuildingCount;
        public int InactiveLightingBuildingCount;
        public List<HistoricalCeremonyThingCount> ActiveCountByThingDef = new List<HistoricalCeremonyThingCount>();
        public HistoricalAchievementTier LightingTier = HistoricalAchievementTier.NotEvaluated;

        public void ExposeData()
        {
            Scribe_Values.Look(ref EvaluationAvailable, "evaluationAvailable", false);
            Scribe_Values.Look(ref EligibleFloorCellCount, "eligibleFloorCellCount", 0);
            Scribe_Values.Look(ref ArtificialFloorCellCount, "artificialFloorCellCount", 0);
            Scribe_Values.Look(ref ArtificialFloorCoverage, "artificialFloorCoverage", 0f);
            Scribe_Values.Look(ref FloorTier, "floorTier", HistoricalAchievementTier.NotEvaluated);
            Scribe_Values.Look(ref EvaluatedCellCount, "evaluatedCellCount", 0);
            Scribe_Values.Look(ref CleanCellCount, "cleanCellCount", 0);
            Scribe_Values.Look(ref DirtyCellCount, "dirtyCellCount", 0);
            Scribe_Values.Look(ref CleanCellRatio, "cleanCellRatio", 0f);
            Scribe_Values.Look(ref FilthThingCount, "filthThingCount", 0);
            Scribe_Values.Look(ref TotalFilthThickness, "totalFilthThickness", 0f);
            Scribe_Values.Look(ref BloodFilthCount, "bloodFilthCount", 0);
            Scribe_Values.Look(ref CorpseCount, "corpseCount", 0);
            Scribe_Values.Look(ref CleanlinessTier, "cleanlinessTier", HistoricalAchievementTier.NotEvaluated);
            Scribe_Values.Look(ref TotalEligibleLightingBuildings, "totalEligibleLightingBuildings", 0);
            Scribe_Values.Look(ref ActiveLightingBuildingCount, "activeLightingBuildingCount", 0);
            Scribe_Values.Look(ref InactiveLightingBuildingCount, "inactiveLightingBuildingCount", 0);
            Scribe_Collections.Look(ref ActiveCountByThingDef, "activeCountByThingDef", LookMode.Deep);
            Scribe_Values.Look(ref LightingTier, "lightingTier", HistoricalAchievementTier.NotEvaluated);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                ActiveCountByThingDef = ActiveCountByThingDef ?? new List<HistoricalCeremonyThingCount>();
        }

        public HistoricalCeremonyPreparationResult Copy() => new HistoricalCeremonyPreparationResult
        {
            EvaluationAvailable = EvaluationAvailable,
            EligibleFloorCellCount = EligibleFloorCellCount,
            ArtificialFloorCellCount = ArtificialFloorCellCount,
            ArtificialFloorCoverage = ArtificialFloorCoverage,
            FloorTier = FloorTier,
            EvaluatedCellCount = EvaluatedCellCount,
            CleanCellCount = CleanCellCount,
            DirtyCellCount = DirtyCellCount,
            CleanCellRatio = CleanCellRatio,
            FilthThingCount = FilthThingCount,
            TotalFilthThickness = TotalFilthThickness,
            BloodFilthCount = BloodFilthCount,
            CorpseCount = CorpseCount,
            CleanlinessTier = CleanlinessTier,
            TotalEligibleLightingBuildings = TotalEligibleLightingBuildings,
            ActiveLightingBuildingCount = ActiveLightingBuildingCount,
            InactiveLightingBuildingCount = InactiveLightingBuildingCount,
            ActiveCountByThingDef = (ActiveCountByThingDef ?? new List<HistoricalCeremonyThingCount>())
                .Where(item => item != null).Select(item => new HistoricalCeremonyThingCount
                    { ThingDefName = item.ThingDefName, Count = item.Count }).ToList(),
            LightingTier = LightingTier
        };
    }

    public sealed class HistoricalCeremonyPreparationSnapshot : IExposable
    {
        public string eventInstanceId;
        public string eventDefName;
        public int mapUniqueId = -1;
        public string evaluationAreaMarkerId;
        public int capturedTick = -1;
        public int evaluationVersion = 1;
        public HistoricalCeremonyPreparationResult result = new HistoricalCeremonyPreparationResult();

        public void ExposeData()
        {
            Scribe_Values.Look(ref eventInstanceId, "eventInstanceId");
            Scribe_Values.Look(ref eventDefName, "eventDefName");
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1);
            Scribe_Values.Look(ref evaluationAreaMarkerId, "evaluationAreaMarkerId");
            Scribe_Values.Look(ref capturedTick, "capturedTick", -1);
            Scribe_Values.Look(ref evaluationVersion, "evaluationVersion", 1);
            Scribe_Deep.Look(ref result, "result");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                result = result ?? new HistoricalCeremonyPreparationResult();
        }
    }

    public sealed class HistoricalCeremonyPreparationRuntime : IExposable
    {
        public HistoricalPreparationLifecycle lifecycle = HistoricalPreparationLifecycle.Inactive;
        public string evaluationAreaMarkerId;
        public int mapUniqueId = -1;
        public List<IntVec3> evaluationAreaCells = new List<IntVec3>();
        public HistoricalCeremonyPreparationResult current = new HistoricalCeremonyPreparationResult();
        public HistoricalCeremonyPreparationSnapshot snapshot;
        public int lastEvaluationTick = -1;
        public int finalizedTick = -1;
        public bool completionNotificationSent;
        public bool missingMarkerWarningLogged;
        public string unavailableReason;

        public void ExposeData()
        {
            Scribe_Values.Look(ref lifecycle, "lifecycle", HistoricalPreparationLifecycle.Inactive);
            Scribe_Values.Look(ref evaluationAreaMarkerId, "evaluationAreaMarkerId");
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1);
            Scribe_Collections.Look(ref evaluationAreaCells, "evaluationAreaCells", LookMode.Value);
            Scribe_Deep.Look(ref current, "current");
            Scribe_Deep.Look(ref snapshot, "snapshot");
            Scribe_Values.Look(ref lastEvaluationTick, "lastEvaluationTick", -1);
            Scribe_Values.Look(ref finalizedTick, "finalizedTick", -1);
            Scribe_Values.Look(ref completionNotificationSent, "completionNotificationSent", false);
            Scribe_Values.Look(ref missingMarkerWarningLogged, "missingMarkerWarningLogged", false);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                evaluationAreaCells = evaluationAreaCells ?? new List<IntVec3>();
                current = current ?? new HistoricalCeremonyPreparationResult();
            }
        }
    }

    public static class AreaFloorCoverageEvaluator
    {
        public static void Evaluate(Map map, IReadOnlyList<IntVec3> cells, HistoricalCeremonyPreparationResult result,
            HistoricalCeremonyPreparationDef definition)
        {
            result.EligibleFloorCellCount = 0;
            result.ArtificialFloorCellCount = 0;
            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = cell.GetTerrain(map);
                if (terrain == null) continue;
                result.EligibleFloorCellCount++;
                if (terrain.IsFloor && !terrain.natural) result.ArtificialFloorCellCount++;
            }
            result.ArtificialFloorCoverage = result.EligibleFloorCellCount == 0 ? 0f
                : (float)result.ArtificialFloorCellCount / result.EligibleFloorCellCount;
            result.FloorTier = result.EligibleFloorCellCount == 0 ? HistoricalAchievementTier.NotEvaluated
                : HistoricalCeremonyPreparationService.TierForRatio(result.ArtificialFloorCoverage,
                    definition.floorBronzeThreshold, definition.floorSilverThreshold, definition.floorGoldThreshold);
        }
    }

    public static class AreaCleanlinessEvaluator
    {
        private static readonly FieldInfo FilthThicknessField = typeof(Filth).GetField("thickness",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        public static void Evaluate(Map map, IReadOnlyList<IntVec3> cells, HistoricalCeremonyPreparationResult result,
            HistoricalCeremonyPreparationDef definition)
        {
            result.EvaluatedCellCount = cells.Count;
            result.CleanCellCount = 0;
            result.FilthThingCount = 0;
            result.TotalFilthThickness = 0f;
            result.BloodFilthCount = 0;
            result.CorpseCount = 0;
            foreach (IntVec3 cell in cells)
            {
                bool dirty = false;
                foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
                {
                    if (thing is Filth filth)
                    {
                        dirty = true;
                        result.FilthThingCount++;
                        result.TotalFilthThickness += FilthThicknessField?.GetValue(filth) is int thickness
                            ? thickness : 1f;
                        if (thing.def?.defName?.StartsWith("Filth_Blood", StringComparison.Ordinal) == true)
                            result.BloodFilthCount++;
                    }
                    else if (thing is Corpse)
                    {
                        dirty = true;
                        result.CorpseCount++;
                    }
                }
                if (!dirty) result.CleanCellCount++;
            }
            result.DirtyCellCount = Math.Max(0, result.EvaluatedCellCount - result.CleanCellCount);
            result.CleanCellRatio = result.EvaluatedCellCount == 0 ? 0f
                : (float)result.CleanCellCount / result.EvaluatedCellCount;
            if (result.EvaluatedCellCount == 0) result.CleanlinessTier = HistoricalAchievementTier.NotEvaluated;
            else if (definition.requireNoCorpses && result.CorpseCount > 0) result.CleanlinessTier = HistoricalAchievementTier.NotAchieved;
            else if (definition.goldRequiresNoFilth && result.FilthThingCount == 0
                && result.CleanCellRatio >= definition.cleanGoldThreshold) result.CleanlinessTier = HistoricalAchievementTier.Gold;
            else result.CleanlinessTier = HistoricalCeremonyPreparationService.TierForRatio(result.CleanCellRatio,
                definition.cleanBronzeThreshold, definition.cleanSilverThreshold,
                definition.goldRequiresNoFilth ? Math.Min(definition.cleanGoldThreshold, 0.999999f) : definition.cleanGoldThreshold);
        }
    }

    public static class AreaBuildingCountEvaluator
    {
        public static void Evaluate(Map map, IReadOnlyList<IntVec3> cells, HistoricalCeremonyPreparationResult result,
            HistoricalCeremonyPreparationDef definition)
        {
            var area = new HashSet<int>(cells.Select(map.cellIndices.CellToIndex));
            var lights = new Dictionary<string, HistoricalCeremonyThingCount>(StringComparer.Ordinal);
            var seen = new HashSet<int>();
            result.TotalEligibleLightingBuildings = 0;
            result.ActiveLightingBuildingCount = 0;
            foreach (IntVec3 cell in cells)
            foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
            {
                if (!(thing is Building building) || building.Destroyed || !seen.Add(building.thingIDNumber)
                    || !(definition.allowedAncientLightingDefs ?? new List<string>()).Contains(building.def.defName)) continue;
                if (!building.OccupiedRect().Cells.All(occupied => occupied.InBounds(map)
                    && area.Contains(map.cellIndices.CellToIndex(occupied)))) continue;
                result.TotalEligibleLightingBuildings++;
                if (!IsActive(building)) continue;
                result.ActiveLightingBuildingCount++;
                if (!lights.TryGetValue(building.def.defName, out HistoricalCeremonyThingCount count))
                    lights[building.def.defName] = count = new HistoricalCeremonyThingCount { ThingDefName = building.def.defName };
                count.Count++;
            }
            result.InactiveLightingBuildingCount = result.TotalEligibleLightingBuildings - result.ActiveLightingBuildingCount;
            result.ActiveCountByThingDef = lights.Values.OrderBy(item => item.ThingDefName, StringComparer.Ordinal).ToList();
            result.LightingTier = HistoricalCeremonyPreparationService.TierForCount(result.ActiveLightingBuildingCount,
                definition.lightsBronzeCount, definition.lightsSilverCount, definition.lightsGoldCount);
        }

        private static bool IsActive(Building building)
        {
            CompRefuelable fuel = building.TryGetComp<CompRefuelable>();
            if (fuel != null && !fuel.HasFuel) return false;
            CompFlickable flickable = building.TryGetComp<CompFlickable>();
            if (flickable != null && !flickable.SwitchIsOn) return false;
            CompPowerTrader power = building.TryGetComp<CompPowerTrader>();
            if (power != null && !power.PowerOn) return false;
            CompGlower glower = building.TryGetComp<CompGlower>();
            return glower != null && glower.Glows;
        }
    }

    public static class HistoricalCeremonyPreparationService
    {
        public const string EventId = "HE_ZhengWuGongAccession";
        private const int EvaluationVersion = 1;
        private static readonly HashSet<string> WarnedMissingLights = new HashSet<string>(StringComparer.Ordinal);
        private static int lastManagerScanTick = -1;

        public static HistoricalCeremonyPreparationDef ConfigurationFor(HistoricalEventInstance instance) =>
            instance == null ? null : DefDatabase<HistoricalCeremonyPreparationDef>.AllDefsListForReading
                .FirstOrDefault(definition => definition?.eventId == instance.eventId);

        public static void Tick(HistoricalEventManager manager)
        {
            if (manager == null) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (lastManagerScanTick >= 0 && now - lastManagerScanTick < 60) return;
            lastManagerScanTick = now;
            foreach (HistoricalEventInstance instance in manager.AllInstances.Where(item => item?.eventId == EventId))
            {
                HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements
                    ?? (instance.preparationAchievements = new HistoricalCeremonyPreparationRuntime());
                // Saves made before ceremony snapshots existed must not earn a result from a
                // scene that had already passed the formal accession point.
                if (runtime.snapshot == null && instance.accessionScene?.started == true
                    && instance.accessionScene.phase >= 3)
                {
                    SetUnavailable(instance, "旧存档中的正式即位仪式已经开始，无法追溯当时的场地状态。");
                    continue;
                }
                if (runtime.lifecycle == HistoricalPreparationLifecycle.SnapshotCaptured
                    || runtime.lifecycle == HistoricalPreparationLifecycle.Finalized
                    || runtime.lifecycle == HistoricalPreparationLifecycle.Unavailable) continue;
                if (instance.state == HistoricalEventState.Completed)
                {
                    SetUnavailable(instance, "此历史事件已完成，但存档中没有正式仪式评价快照。");
                    continue;
                }
                if (instance.state != HistoricalEventState.Scheduled && instance.state != HistoricalEventState.Active) continue;
                Map map = FindEventMap(instance);
                if (map == null || map.Disposed) continue;
                if (!InitializeArea(instance, map, out HistoricalCeremonyPreparationDef definition)) continue;
                if (runtime.lastEvaluationTick < 0 || now - runtime.lastEvaluationTick >= definition.evaluationIntervalTicks)
                    EvaluateNow(instance, map, definition);
            }
        }

        public static bool CaptureSnapshot(HistoricalEventInstance instance, Map map)
        {
            if (instance == null) return false;
            HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements
                ?? (instance.preparationAchievements = new HistoricalCeremonyPreparationRuntime());
            if (runtime.snapshot != null || runtime.lifecycle == HistoricalPreparationLifecycle.SnapshotCaptured
                || runtime.lifecycle == HistoricalPreparationLifecycle.Finalized) return runtime.snapshot != null;
            if (map == null || map.Disposed || !InitializeArea(instance, map, out HistoricalCeremonyPreparationDef definition))
            {
                if (runtime.lifecycle != HistoricalPreparationLifecycle.Unavailable)
                    SetUnavailable(instance, "正式仪式开始时，事件地图或仪式场地 Marker 不可用。");
                return false;
            }
            HistoricalCeremonyPreparationResult result = EvaluateMap(map, runtime.evaluationAreaCells, definition);
            runtime.current = result;
            runtime.lastEvaluationTick = Find.TickManager?.TicksGame ?? 0;
            runtime.snapshot = new HistoricalCeremonyPreparationSnapshot
            {
                eventInstanceId = instance.eventId,
                eventDefName = instance.eventId,
                mapUniqueId = map.uniqueID,
                evaluationAreaMarkerId = definition.evaluationAreaMarkerId,
                capturedTick = runtime.lastEvaluationTick,
                evaluationVersion = EvaluationVersion,
                result = result.Copy()
            };
            runtime.lifecycle = HistoricalPreparationLifecycle.SnapshotCaptured;
            runtime.unavailableReason = null;
            return true;
        }

        public static string Finalize(HistoricalEventInstance instance)
        {
            if (instance == null) return string.Empty;
            HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements
                ?? (instance.preparationAchievements = new HistoricalCeremonyPreparationRuntime());
            if (runtime.lifecycle != HistoricalPreparationLifecycle.Finalized)
            {
                bool passedFormalAccessionWithoutSnapshot = runtime.snapshot == null
                    && instance.accessionScene?.started == true && instance.accessionScene.phase >= 3;
                if (passedFormalAccessionWithoutSnapshot)
                    SetUnavailable(instance, "正式即位已经开始但没有保存评价快照，无法事后补算。");
                else if (runtime.snapshot == null && runtime.lifecycle != HistoricalPreparationLifecycle.Unavailable)
                    CaptureSnapshot(instance, FindEventMap(instance));
                if (runtime.snapshot != null)
                {
                    runtime.current = runtime.snapshot.result?.Copy() ?? new HistoricalCeremonyPreparationResult();
                    runtime.lifecycle = HistoricalPreparationLifecycle.Finalized;
                    runtime.finalizedTick = Find.TickManager?.TicksGame ?? 0;
                    runtime.unavailableReason = null;
                }
                else SetUnavailable(instance, runtime.unavailableReason ?? "正式仪式时没有可用的场地评价数据。");
            }
            if (runtime.completionNotificationSent) return string.Empty;
            runtime.completionNotificationSent = true;
            return BuildCompletionSummary(runtime);
        }

        public static HistoricalCeremonyPreparationResult ResultFor(HistoricalEventInstance instance)
        {
            HistoricalCeremonyPreparationRuntime runtime = instance?.preparationAchievements;
            if (runtime == null) return null;
            if (runtime.snapshot != null && runtime.lifecycle != HistoricalPreparationLifecycle.Preparing)
                return runtime.snapshot.result;
            return runtime.current;
        }

        public static string LifecycleLabel(HistoricalCeremonyPreparationRuntime runtime)
        {
            switch (runtime?.lifecycle ?? HistoricalPreparationLifecycle.Inactive)
            {
                case HistoricalPreparationLifecycle.Preparing: return "筹备中 · 以下为当前预计评价";
                case HistoricalPreparationLifecycle.SnapshotCaptured: return "评价已锁定，等待仪式结束";
                case HistoricalPreparationLifecycle.Finalized: return "最终历史评价";
                case HistoricalPreparationLifecycle.Unavailable: return "无法评价：" + (runtime.unavailableReason ?? "缺少正式评价数据");
                default: return "尚未进入筹备阶段；不会显示虚假的零进度。";
            }
        }

        public static void ShowEvaluationArea(Map map, HistoricalEventInstance instance)
        {
            if (map == null || instance?.preparationAchievements?.evaluationAreaCells == null) return;
            map.GetComponent<MapComponent_HistoricalCeremonyPreparationOverlay>()?.Show(instance.preparationAchievements.evaluationAreaCells);
        }

        public static string TierLabel(HistoricalAchievementTier tier)
        {
            switch (tier)
            {
                case HistoricalAchievementTier.NotAchieved: return "未达标";
                case HistoricalAchievementTier.Bronze: return "铜级";
                case HistoricalAchievementTier.Silver: return "银级";
                case HistoricalAchievementTier.Gold: return "金级";
                default: return "无法评价";
            }
        }

        public static HistoricalAchievementTier TierForRatio(float ratio, float bronze, float silver, float gold)
        {
            if (ratio >= gold) return HistoricalAchievementTier.Gold;
            if (ratio >= silver) return HistoricalAchievementTier.Silver;
            if (ratio >= bronze) return HistoricalAchievementTier.Bronze;
            return HistoricalAchievementTier.NotAchieved;
        }

        public static HistoricalAchievementTier TierForCount(int count, int bronze, int silver, int gold)
        {
            if (count >= gold) return HistoricalAchievementTier.Gold;
            if (count >= silver) return HistoricalAchievementTier.Silver;
            if (count >= bronze) return HistoricalAchievementTier.Bronze;
            return HistoricalAchievementTier.NotAchieved;
        }

        private static Map FindEventMap(HistoricalEventInstance instance) => Find.Maps?.FirstOrDefault(map => map != null
            && !map.IsPocketMap && !map.Disposed && map.Tile.Valid && (int)map.Tile == instance?.targetTileId);

        private static bool InitializeArea(HistoricalEventInstance instance, Map map,
            out HistoricalCeremonyPreparationDef definition)
        {
            definition = ConfigurationFor(instance);
            if (definition == null || map == null) return false;
            HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements;
            if (runtime.evaluationAreaCells.Count > 0 && runtime.mapUniqueId == map.uniqueID
                && runtime.evaluationAreaMarkerId == definition.evaluationAreaMarkerId) return true;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, definition.evaluationAreaMarkerId);
            List<IntVec3> markerCells = marker?.Shape == "Zone" ? layouts.GetZoneCells(map, definition.evaluationAreaMarkerId)
                : new List<IntVec3>();
            if (marker?.Shape != "Zone" || markerCells.Count == 0)
            {
                SetUnavailable(instance, "缺少有效 Zone Marker " + definition.evaluationAreaMarkerId + "。事件仍会正常继续。");
                if (!runtime.missingMarkerWarningLogged)
                {
                    runtime.missingMarkerWarningLogged = true;
                    Log.Warning("[RimHistory] Zheng accession preparation evaluation is unavailable because Marker '"
                        + definition.evaluationAreaMarkerId + "' is missing or is not a Zone on Tile " + instance.targetTileId + ".");
                }
                return false;
            }
            List<IntVec3> fixedCells = markerCells.Where(cell => cell.InBounds(map)
                && IsEligibleEvaluationCell(cell.GetTerrain(map))).Distinct().ToList();
            if (fixedCells.Count == 0)
            {
                SetUnavailable(instance, "仪式场地没有可评价的地格。");
                return false;
            }
            runtime.evaluationAreaCells = fixedCells;
            runtime.mapUniqueId = map.uniqueID;
            runtime.evaluationAreaMarkerId = definition.evaluationAreaMarkerId;
            runtime.lifecycle = HistoricalPreparationLifecycle.Preparing;
            runtime.lastEvaluationTick = -1;
            runtime.unavailableReason = null;
            if (definition.allowedAncientLightingDefs != null)
                foreach (string thingDefName in definition.allowedAncientLightingDefs)
                    if (DefDatabase<ThingDef>.GetNamedSilentFail(thingDefName) == null && WarnedMissingLights.Add(thingDefName))
                        Log.Warning("[RimHistory] Optional ceremonial light ThingDef '" + thingDefName + "' is unavailable; it will be ignored.");
            return true;
        }

        private static bool IsEligibleEvaluationCell(TerrainDef terrain)
        {
            if (terrain == null || terrain.IsWater || terrain.IsOcean || terrain.IsRiver || terrain.IsIce) return false;
            // Natural walkable ground (including natural stone floors) remains in the
            // denominator even after buildings are placed. Completed artificial floors
            // are included as well. Water, ice, and non-walkable permanent terrain are out.
            return terrain.IsFloor || (terrain.natural
                && terrain.affordances != null
                && terrain.affordances.Contains(TerrainAffordanceDefOf.Walkable));
        }

        private static void EvaluateNow(HistoricalEventInstance instance, Map map, HistoricalCeremonyPreparationDef definition)
        {
            HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements;
            runtime.current = EvaluateMap(map, runtime.evaluationAreaCells, definition);
            runtime.lastEvaluationTick = Find.TickManager?.TicksGame ?? 0;
        }

        private static HistoricalCeremonyPreparationResult EvaluateMap(Map map, IReadOnlyList<IntVec3> cells,
            HistoricalCeremonyPreparationDef definition)
        {
            var result = new HistoricalCeremonyPreparationResult { EvaluationAvailable = true };
            AreaFloorCoverageEvaluator.Evaluate(map, cells, result, definition);
            AreaCleanlinessEvaluator.Evaluate(map, cells, result, definition);
            AreaBuildingCountEvaluator.Evaluate(map, cells, result, definition);
            return result;
        }

        private static void SetUnavailable(HistoricalEventInstance instance, string reason)
        {
            HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements
                ?? (instance.preparationAchievements = new HistoricalCeremonyPreparationRuntime());
            if (runtime.snapshot != null || runtime.lifecycle == HistoricalPreparationLifecycle.Finalized) return;
            runtime.lifecycle = HistoricalPreparationLifecycle.Unavailable;
            runtime.unavailableReason = reason;
            runtime.current = new HistoricalCeremonyPreparationResult();
        }

        private static string BuildCompletionSummary(HistoricalCeremonyPreparationRuntime runtime)
        {
            if (runtime?.lifecycle != HistoricalPreparationLifecycle.Finalized || runtime.snapshot?.result == null)
                return "\n\n仪式筹备评价：无法评价。" + (runtime?.unavailableReason.NullOrEmpty() == false
                    ? "\n" + runtime.unavailableReason : string.Empty);
            HistoricalCeremonyPreparationResult result = runtime.snapshot.result;
            return "\n\n仪式筹备评价\n礼乐未绝：" + TierLabel(result.FloorTier)
                + "（人工地板 " + result.ArtificialFloorCellCount + "/" + result.EligibleFloorCellCount + "）"
                + "\n一尘不染：" + TierLabel(result.CleanlinessTier)
                + "（洁净地格 " + result.CleanCellCount + "/" + result.EvaluatedCellCount
                + "，污物 " + result.FilthThingCount + "，暴露尸体 " + result.CorpseCount + "）"
                + "\n礼火长明：" + TierLabel(result.LightingTier)
                + "（正常燃烧 " + result.ActiveLightingBuildingCount + "/" + result.TotalEligibleLightingBuildings + " 座）";
        }
    }

    public sealed class MapComponent_HistoricalCeremonyPreparationOverlay : MapComponent
    {
        private List<IntVec3> cells = new List<IntVec3>();
        private bool visible;
        public MapComponent_HistoricalCeremonyPreparationOverlay(Map map) : base(map) { }
        public void Show(IEnumerable<IntVec3> areaCells)
        {
            cells = (areaCells ?? Enumerable.Empty<IntVec3>()).Where(cell => cell.InBounds(map)).ToList();
            visible = cells.Count > 0;
        }
        public void Hide() => visible = false;
        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();
            if (visible && Find.CurrentMap == map && cells.Count > 0)
                GenDraw.DrawFieldEdges(cells, new Color(0.85f, 0.66f, 0.24f, 0.9f), null, null, 1);
        }
    }
}
