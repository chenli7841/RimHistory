using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimHistory.Core.DynamicPopulation;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalGuideEntry
    {
        public string id;
        public string category;
        public string title;
        public string text;
        public string requirementLevel;
        public string quantityProviderKey;
        public string markerId;
        public string markerActionLabel;
        public string areaActionKey;
        public string secondaryMarkerId;
        public string secondaryMarkerActionLabel;
        public string relatedSubQuestId;
        public string relatedSubQuestLabel;
        public string deadlineType;
        public string deadlineText;
    }

    public sealed class HistoricalEventGuideDef : Def
    {
        public string eventId;
        public string participationIntroduction;
        public string nonParticipationExplanation;
        public List<HistoricalGuideEntry> witnessRequirements = new List<HistoricalGuideEntry>();
        public List<HistoricalGuideEntry> optionalActivities = new List<HistoricalGuideEntry>();
        public List<HistoricalGuideEntry> travelPreparation = new List<HistoricalGuideEntry>();
        public List<HistoricalGuideEntry> onSiteActivities = new List<HistoricalGuideEntry>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (eventId.NullOrEmpty() || DefDatabase<HistoricalEventDef>.GetNamedSilentFail(eventId) == null)
                yield return "eventId must reference an existing HistoricalEventDef.";
            foreach (HistoricalGuideEntry entry in (witnessRequirements ?? new List<HistoricalGuideEntry>())
                .Concat(optionalActivities ?? new List<HistoricalGuideEntry>())
                .Concat(travelPreparation ?? new List<HistoricalGuideEntry>())
                .Concat(onSiteActivities ?? new List<HistoricalGuideEntry>()))
            {
                if (entry == null) { yield return "Guide entries cannot be null."; continue; }
                if (entry.title.NullOrEmpty()) yield return "Guide entries require a title.";
                if (entry.text.NullOrEmpty()) yield return "Guide entries require text.";
            }
        }
    }

    public sealed class HistoricalGuideSectionData
    {
        public string Introduction;
        public string ClosingNote;
        public List<HistoricalGuideEntry> Entries = new List<HistoricalGuideEntry>();
        public HistoricalDetailDataStatus Status;
    }

    internal sealed class HistoricalGuideDataProvider : IHistoricalDetailDataProvider
    {
        public bool TryGet(string key, HistoricalDetailContext context, out HistoricalDetailDataStatus status, out object value)
        {
            status = HistoricalDetailDataStatus.NotApplicable;
            value = null;
            if (key != "participation_guide" && key != "travel_preparation" && key != "onsite_activity_guide") return false;
            HistoricalEventDef eventDef = context?.HistoricalEventDef;
            if (eventDef == null) { status = HistoricalDetailDataStatus.Unavailable; return true; }
            if (eventDef.IsNarrativePresentation && key != "participation_guide")
            { status = HistoricalDetailDataStatus.NotApplicable; return true; }

            HistoricalEventGuideDef guide = DefDatabase<HistoricalEventGuideDef>.AllDefsListForReading
                .FirstOrDefault(def => def != null && def.eventId == eventDef.defName);
            if (guide == null) { status = HistoricalDetailDataStatus.NotApplicable; return true; }
            List<HistoricalGuideEntry> entries;
            string introduction;
            string closing = null;
            if (key == "participation_guide")
            {
                entries = (guide.witnessRequirements ?? new List<HistoricalGuideEntry>())
                    .Concat(guide.optionalActivities ?? new List<HistoricalGuideEntry>()).ToList();
                introduction = guide.participationIntroduction;
                closing = guide.nonParticipationExplanation;
            }
            else if (key == "travel_preparation")
            {
                entries = guide.travelPreparation ?? new List<HistoricalGuideEntry>();
                introduction = entries.Count > 0 ? "以下为出发规划建议。除历史见证条件外，物资与人员建议均不构成强制要求。" : null;
            }
            else
            {
                entries = guide.onSiteActivities ?? new List<HistoricalGuideEntry>();
                introduction = entries.Count > 0 ? "以下活动可按兴趣安排，列出的顺序仅供筹备参考。" : null;
            }
            entries = entries.Where(entry => entry != null && !entry.title.NullOrEmpty() && !entry.text.NullOrEmpty())
                .Select(entry => ResolveEntry(entry, context)).ToList();
            if (entries.Count == 0 && introduction.NullOrEmpty() && closing.NullOrEmpty())
            { status = HistoricalDetailDataStatus.NotApplicable; return true; }
            value = new HistoricalGuideSectionData
            {
                Introduction = introduction,
                ClosingNote = closing,
                Entries = entries,
                Status = HistoricalDetailDataStatus.Available
            };
            status = HistoricalDetailDataStatus.Available;
            return true;
        }

        private static HistoricalGuideEntry ResolveEntry(HistoricalGuideEntry source, HistoricalDetailContext context)
        {
            string quantity = ResolveQuantity(source.quantityProviderKey, context);
            string text = source.text;
            if (!quantity.NullOrEmpty()) text = text.Replace("{Quantity}", quantity);
            else text = text.Replace("{Quantity}", ResolveUnavailableQuantity(source.quantityProviderKey, context));
            return new HistoricalGuideEntry
            {
                id = source.id, category = source.category, title = source.title, text = text,
                requirementLevel = source.requirementLevel, quantityProviderKey = source.quantityProviderKey,
                markerId = source.markerId, markerActionLabel = source.markerActionLabel,
                areaActionKey = source.areaActionKey,
                secondaryMarkerId = source.secondaryMarkerId, secondaryMarkerActionLabel = source.secondaryMarkerActionLabel,
                relatedSubQuestId = source.relatedSubQuestId, relatedSubQuestLabel = source.relatedSubQuestLabel,
                deadlineType = source.deadlineType, deadlineText = ResolveDeadline(source, context)
            };
        }

        private static string ResolveDeadline(HistoricalGuideEntry entry, HistoricalDetailContext context)
        {
            HistoricalEventInstance instance = context?.HistoricalEventInstance;
            if (instance == null || entry.deadlineType.NullOrEmpty()) return entry.deadlineText;
            if (entry.deadlineType == "BeforeFormalEvent")
            {
                HistoricalCeremonyPreparationRuntime runtime = instance.preparationAchievements;
                return runtime?.lifecycle == HistoricalPreparationLifecycle.SnapshotCaptured
                    || runtime?.lifecycle == HistoricalPreparationLifecycle.Finalized
                    ? "筹备评价已经锁定，后续施工不会改变结果。"
                    : instance.state == HistoricalEventState.Completed ? "即位事件已经结束。"
                    : "正式即位仪式开始时锁定评价。";
            }
            if (entry.deadlineType == "BeforeWitnessEvaluation")
                return instance.accessionScene?.witnessChecked == true || instance.state == HistoricalEventState.Completed
                    ? "历史见证判定已经完成。"
                    : "在正式见证判定时满足条件。";
            if (entry.deadlineType == "SeatingEvaluation")
            {
                HistoricalCeremonySeatingRuntime runtime = instance.accessionScene?.seating;
                return runtime?.snapshotCaptured == true || runtime?.finalized == true || instance.state == HistoricalEventState.Completed
                    ? "座位评价已经锁定。" : "座位评价在仪式的座位安排阶段锁定。";
            }
            if (entry.deadlineType == "Banquet")
            {
                HistoricalBanquetRuntime runtime = instance.accessionScene?.banquet;
                return runtime?.finished == true ? "宴席已经结束。"
                    : runtime?.active == true ? "宴席进行期间，系统会按规则继续搜索食物。"
                    : instance.state == HistoricalEventState.Completed ? "宴席阶段已经结束。"
                    : "宴席开放时可将食物放入专用供应区。";
            }
            if (entry.deadlineType == "VillageHousing")
            {
                VillageHousingSubQuestRuntime runtime = VillageHousingSubQuestService.ProjectFor(instance)?.HousingSubQuest;
                if (runtime?.Completed == true) return "安居之所子任务已经完成。";
                if (runtime?.Status == VillageHousingSubQuestStatus.ClosedIncomplete) return "安居之所子任务已经关闭。";
                if (runtime?.Activated == true) return "子任务仍开放时可继续安置村民。";
                if (instance.state == HistoricalEventState.Completed)
                    return "主事件已结束；只有地图与安居之所子任务仍开放时才能继续。";
                return entry.deadlineText;
            }
            return entry.deadlineText;
        }

        private static string ResolveQuantity(string key, HistoricalDetailContext context)
        {
            if (key.NullOrEmpty()) return null;
            HistoricalEventInstance instance = context?.HistoricalEventInstance;
            if (key == "housing.targetPopulation" || key == "housing.sleepingSlots" || key == "housing.minimumRoomArea")
            {
                HistoricalVillageHousingSubQuestDef housing = DynamicPopulation.VillageHousingSubQuestService.ConfigurationFor(instance);
                if (housing == null) return null;
                if (key == "housing.targetPopulation") return housing.targetPopulation + "人";
                VillageConstructionProject project = DynamicPopulation.VillageHousingSubQuestService.ProjectFor(instance);
                HistoricalBuildingPlanInstance plan = project?.BlueprintInstanceId.NullOrEmpty() == false
                    ? HistoricalBuildingPlanService.Get(project.BlueprintInstanceId) : null;
                string built = plan?.currentlyMeetsRequirements == true ? "已建成" : "尚未建成";
                return "暖居合院" + built + "；目标为安置 " + housing.targetPopulation + " 名村民并提供至少 "
                    + housing.targetPopulation + " 个院内有效床位。床位不按房间面积或屋顶判定。"
                    + "单人床接纳单身居民，双人床和豪华双人床接纳夫妻；睡眠点、睡袋、医疗床、囚犯床及动物床不计入容量。";
            }
            if (key.StartsWith("ceremony.", StringComparison.Ordinal))
            {
                if (key != "ceremony.blueprint") return null;
                List<HistoricalBuildingPlanInstance> plans = WorldComponent_HistoricalBuildingPlans.Current?.instances
                    ?.Where(plan => plan != null && plan.planDefName == "HBP_ZW_009_FullAccessionHall"
                        && plan.targetTileId == instance?.targetTileId
                        && (plan.sourceHistoricalEventId == instance.eventId
                            || plan.sourceHistoricalEventId == "HE_ZhengWuGongAccession"))
                    .OrderByDescending(plan => plan.createdTick).ToList() ?? new List<HistoricalBuildingPlanInstance>();
                HistoricalBuildingPlanInstance complete = plans.FirstOrDefault(plan => plan.hasEverCompleted
                    || plan.currentlyMeetsRequirements || plan.state == HistoricalBuildingPlanState.Completed
                    || HistoricalBuildingPlanService.IsCurrentlyComplete(plan.instanceId));
                if (complete != null) return "完整即位礼院蓝图：已建成。判定只核对必需项目，不检查建筑朝向。";
                HistoricalBuildingPlanInstance active = plans.FirstOrDefault(plan => plan.state != HistoricalBuildingPlanState.Cancelled
                    && plan.state != HistoricalBuildingPlanState.Unavailable);
                if (active == null) return "完整即位礼院蓝图：尚未放置。判定只核对必需项目，不检查建筑朝向。";
                if (active.state == HistoricalBuildingPlanState.Available)
                    return "完整即位礼院蓝图：等待在地图上放置。判定只核对必需项目，不检查建筑朝向。";
                HistoricalBuildingPlanProgress progress = HistoricalBuildingPlanService.GetProgress(active.instanceId);
                return "完整即位礼院蓝图：必需项目 " + progress.requiredComplete + " / " + progress.requiredTotal
                    + " 已完成。判定只核对必需项目，不检查建筑朝向。";
            }
            if (key == "witness.requirement")
            {
                HistoricalAccessionSceneDef scene = SceneFor(context);
                if (scene == null) return null;
                return "正式判定时，至少一名存活且已生成在地图上的玩家殖民者，位于玩家观礼区域，或距仪式主位不超过 "
                    + Math.Max(0, scene.witnessRadius) + " 格。两种位置满足其一即可。";
            }
            if (key == "seating.expectedGuests")
            {
                HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
                return runtime != null && runtime.expectedAudienceCount >= 0
                    ? "预计需要座位的宾客人数：" + runtime.expectedAudienceCount + "人（名单已生成，人数仍可能随现场情况变化）" : null;
            }
            if (key == "banquet.expectedGuests")
            {
                HistoricalBanquetRuntime runtime = instance?.accessionScene?.banquet;
                return runtime != null && runtime.expectedParticipantCount > 0
                    ? "宴席宾客名单已生成，预计 " + runtime.expectedParticipantCount + " 人" : null;
            }
            if (key == "food.allowedTypes")
            {
                string villageId = DynamicPopulation.VillageHousingSubQuestService.ConfigurationFor(instance)?.villageId;
                DynamicPopulation.VillageFoodSupplyDef food = DefDatabase<DynamicPopulation.VillageFoodSupplyDef>.AllDefsListForReading
                    .FirstOrDefault(def => def != null && !villageId.NullOrEmpty() && def.villageId == villageId);
                if (food == null) return null;
                List<string> rules = new List<string>
                {
                    food.allowRawPlantFood ? "允许原始植物" : "不允许原始植物",
                    food.allowRawMeat ? "允许生肉" : "不允许生肉",
                    food.allowCorpseFood ? "允许尸体食物" : "不允许尸体食物",
                    food.allowAnimalFeed ? "允许动物饲料" : "不允许动物饲料"
                };
                if (food.allowedFoodDefs?.Count > 0)
                    rules.Add("额外允许：" + string.Join("、", food.allowedFoodDefs.Select(name =>
                        DefDatabase<ThingDef>.GetNamedSilentFail(name)?.LabelCap.ToString() ?? name)));
                if (food.allowedFoodCategories?.Count > 0) rules.Add("允许食物类别：" + string.Join("、", food.allowedFoodCategories));
                if (food.disallowedFoodDefs?.Count > 0)
                    rules.Add("明确排除：" + string.Join("、", food.disallowedFoodDefs.Select(name =>
                        DefDatabase<ThingDef>.GetNamedSilentFail(name)?.LabelCap.ToString() ?? name)));
                return "食物由村民供应规则筛选（" + string.Join("；", rules) + "）。";
            }
            return null;
        }

        private static string ResolveUnavailableQuantity(string key, HistoricalDetailContext context)
        {
            if (key == "seating.expectedGuests")
                return context?.HasHistoricalMap == true ? "实际观礼名单将在仪式筹备阶段生成后显示。"
                    : "实际观礼人数将在抵达并载入历史地图后确定。";
            if (key == "banquet.expectedGuests")
                return context?.HasHistoricalMap == true ? "宴席名单尚未生成；可按实际宾客人数与食用情况准备食物。"
                    : "宴席名单将在历史现场生成后确定；无需预设固定食物数量。";
            if (key == "food.allowedTypes") return "当前没有可读取的村民食物供应规则，请以现场已启用的供应设置为准。";
            return "具体数量将在抵达历史地点并载入地图后显示。";
        }

        private static HistoricalAccessionSceneDef SceneFor(HistoricalDetailContext context)
        {
            string sceneDefName = context?.HistoricalEventDef?.milestoneSceneDefName;
            return sceneDefName.NullOrEmpty() ? null
                : DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(sceneDefName);
        }

        private static string Percent(float value) => (value * 100f).ToString("0.#") + "%";
    }

    internal abstract class HistoricalGuideRendererBase : IHistoricalDetailSectionRenderer
    {
        public abstract string SectionType { get; }
        protected abstract string DataKey { get; }
        public bool CanRender(HistoricalDetailContext context, HistoricalDetailSectionConfig config) => TryGet(context, config, out _);
        public float GetContentHeight(float width, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            if (!TryGet(context, config, out HistoricalGuideSectionData data)) return 0f;
            float height = data.Introduction.NullOrEmpty() ? 0f : Text.CalcHeight(data.Introduction, width) + 7f;
            string previousCategory = null;
            foreach (HistoricalGuideEntry entry in data.Entries)
            {
                if (!entry.category.NullOrEmpty() && entry.category != previousCategory)
                    height += Text.CalcHeight(entry.category, width) + 5f;
                height += EntryHeight(width, entry);
                previousCategory = entry.category;
            }
            if (!data.ClosingNote.NullOrEmpty()) height += Text.CalcHeight(data.ClosingNote, width) + 7f;
            return Mathf.Max(24f, height);
        }
        public void DrawContent(Rect rect, HistoricalDetailContext context, HistoricalDetailSectionConfig config)
        {
            if (!TryGet(context, config, out HistoricalGuideSectionData data)) return;
            float y = rect.y;
            if (!data.Introduction.NullOrEmpty()) DrawText(rect, ref y, data.Introduction, true);
            string previousCategory = null;
            foreach (HistoricalGuideEntry entry in data.Entries)
            {
                if (!entry.category.NullOrEmpty() && entry.category != previousCategory)
                    DrawText(rect, ref y, entry.category, true);
                DrawEntry(rect, ref y, entry, context);
                previousCategory = entry.category;
            }
            if (!data.ClosingNote.NullOrEmpty()) DrawText(rect, ref y, data.ClosingNote, true);
        }
        protected virtual bool TryGet(HistoricalDetailContext context, HistoricalDetailSectionConfig config,
            out HistoricalGuideSectionData data)
        {
            data = null;
            string key = config?.dataSourceKey.NullOrEmpty() == false ? config.dataSourceKey : DataKey;
            return context?.TryGetData(key, out HistoricalDetailDataStatus status, out object value) == true
                && status == HistoricalDetailDataStatus.Available && (data = value as HistoricalGuideSectionData) != null;
        }
        protected virtual void DrawEntry(Rect rect, ref float y, HistoricalGuideEntry entry, HistoricalDetailContext context)
        {
            string prefix = entry.requirementLevel.NullOrEmpty() ? string.Empty : "【" + entry.requirementLevel + "】";
            DrawText(rect, ref y, prefix + entry.title, true);
            DrawText(rect, ref y, entry.text, false);
            if (!entry.deadlineText.NullOrEmpty()) DrawText(rect, ref y, "时间安排：" + entry.deadlineText, false);
            float buttonWidth = Math.Max(100f, (rect.width - 8f) / 2f);
            Map map = FindMap(context);
            bool primaryMarker = !entry.markerId.NullOrEmpty() || !entry.areaActionKey.NullOrEmpty();
            bool secondaryMarker = !entry.secondaryMarkerId.NullOrEmpty();
            if (primaryMarker || secondaryMarker)
            {
                bool previousEnabled = GUI.enabled;
                float gap = secondaryMarker ? 6f : 0f;
                float markerButtonWidth = secondaryMarker ? (rect.width - gap) / 2f : rect.width;
                if (primaryMarker)
                {
                    bool canLocate = TryResolveEntryArea(context, map, entry, out List<IntVec3> cells);
                    GUI.enabled = previousEnabled && canLocate;
                    string label = canLocate ? (entry.markerActionLabel.NullOrEmpty() ? "定位相关区域" : entry.markerActionLabel)
                        : "抵达并载入地图后可定位";
                    if (Widgets.ButtonText(new Rect(rect.x, y, markerButtonWidth, 27f), label) && canLocate)
                        JumpToArea(context, map, cells, entry.markerId);
                }
                if (secondaryMarker)
                {
                    bool canLocate = TryResolveMarkerCells(map, entry.secondaryMarkerId, out List<IntVec3> cells);
                    GUI.enabled = previousEnabled && canLocate;
                    string label = canLocate ? (entry.secondaryMarkerActionLabel.NullOrEmpty() ? "定位另一处区域" : entry.secondaryMarkerActionLabel)
                        : "抵达并载入地图后可定位";
                    float x = primaryMarker ? rect.x + markerButtonWidth + gap : rect.x;
                    if (Widgets.ButtonText(new Rect(x, y, markerButtonWidth, 27f), label) && canLocate)
                        JumpToArea(context, map, cells, entry.secondaryMarkerId);
                }
                GUI.enabled = previousEnabled;
                y += 31f;
            }
            if (!entry.relatedSubQuestId.NullOrEmpty())
            {
                if (Widgets.ButtonText(new Rect(rect.x, y, buttonWidth, 27f),
                    entry.relatedSubQuestLabel.NullOrEmpty() ? "查看关联子任务" : entry.relatedSubQuestLabel))
                    HistoricalGuideNavigation.RequestSubQuest(context.HistoricalEventDefId, entry.relatedSubQuestId);
                y += 31f;
            }
            y += 5f;
        }
        private static float EntryHeight(float width, HistoricalGuideEntry entry)
        {
            float height = Text.CalcHeight((entry.requirementLevel.NullOrEmpty() ? string.Empty : "【" + entry.requirementLevel + "】") + entry.title, width) + 3f;
            height += Text.CalcHeight(entry.text, width) + 4f;
            if (!entry.deadlineText.NullOrEmpty()) height += Text.CalcHeight("时间安排：" + entry.deadlineText, width) + 3f;
            if (!entry.markerId.NullOrEmpty() || !entry.areaActionKey.NullOrEmpty()
                || !entry.secondaryMarkerId.NullOrEmpty()) height += 31f;
            if (!entry.relatedSubQuestId.NullOrEmpty()) height += 31f;
            return height + 5f;
        }
        private static void DrawText(Rect rect, ref float y, string text, bool heading)
        {
            GameFont previous = Text.Font;
            if (heading) Text.Font = GameFont.Small;
            float height = Mathf.Max(22f, Text.CalcHeight(text, rect.width));
            Widgets.Label(new Rect(rect.x, y, rect.width, height), text);
            y += height + (heading ? 3f : 4f);
            Text.Font = previous;
        }
        private static Map FindMap(HistoricalDetailContext context) => context?.HistoricalMap != null && !context.HistoricalMap.Disposed
            ? context.HistoricalMap : Find.Maps?.FirstOrDefault(map => map != null && !map.Disposed && !map.IsPocketMap
                && map.Tile.Valid && context?.HistoricalTile.Valid == true && (int)map.Tile == (int)context.HistoricalTile);
        private static bool TryResolveMarkerCells(Map map, string markerId, out List<IntVec3> cells)
        {
            cells = new List<IntVec3>();
            if (map == null || map.Disposed || markerId.NullOrEmpty()) return false;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
            if (marker == null)
            {
                HistoricalDetailSectionRegistry.LogOnce("guide-marker:" + map.Tile + ":" + markerId,
                    "[RimHistory] Historical guide area marker '" + markerId + "' is unavailable on tile " + map.Tile + ".");
                return false;
            }
            if (marker.Shape == "Point")
            {
                if (layouts.TryGetPointCell(map, markerId, out IntVec3 point)) cells.Add(point);
            }
            else cells = layouts.GetZoneCells(map, markerId) ?? new List<IntVec3>();
            return cells.Count > 0;
        }
        private static bool TryResolveEntryArea(HistoricalDetailContext context, Map map,
            HistoricalGuideEntry entry, out List<IntVec3> cells)
        {
            cells = new List<IntVec3>();
            if (entry.areaActionKey == "village_housing")
            {
                VillageConstructionProject project = DynamicPopulation.VillageHousingSubQuestService.ProjectFor(
                    context?.HistoricalEventInstance);
                if (map == null || project == null) return false;
                cells = project.MapCells(map, project.ConstructionCells)?.Distinct().ToList() ?? new List<IntVec3>();
                return cells.Count > 0;
            }
            if (entry.areaActionKey == "witness_area")
            {
                string sceneDefName = context?.HistoricalEventDef?.milestoneSceneDefName;
                HistoricalAccessionSceneDef scene = sceneDefName.NullOrEmpty() ? null
                    : DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(sceneDefName);
                if (scene == null) return false;
                return TryResolveMarkerCells(map, scene.observationAreaMarkerId, out cells)
                    || TryResolveMarkerCells(map, scene.eventAreaMarkerId, out cells);
            }
            return TryResolveMarkerCells(map, entry.markerId, out cells);
        }
        private static void JumpToArea(HistoricalDetailContext context, Map map, List<IntVec3> cells, string markerId = null)
        {
            if (map == null || cells == null || cells.Count == 0) return;
            HistoricalZoneOverlayMapComponent zoneOverlay = map.GetComponent<HistoricalZoneOverlayMapComponent>();
            bool focusedByHzo = false;
            if (zoneOverlay != null)
            {
                if (!markerId.NullOrEmpty()) focusedByHzo = zoneOverlay.FocusMarkers(new[] { markerId });
                else focusedByHzo = zoneOverlay.FocusMatchingCells(cells);
            }
            if (!focusedByHzo) map.GetComponent<MapComponent_HistoricalCeremonyPreparationOverlay>()?.Show(cells);
            IntVec3 center = cells[cells.Count / 2];
            if (Find.CurrentMap == map) Find.CameraDriver.JumpToCurrentMapLoc(center);
            else CameraJumper.TryJump(new GlobalTargetInfo(center, map), CameraJumper.MovementMode.Pan);
        }
    }

    internal sealed class ParticipationGuideRenderer : HistoricalGuideRendererBase
    { public override string SectionType => "ParticipationGuide"; protected override string DataKey => "participation_guide"; }
    internal sealed class TravelPreparationRenderer : HistoricalGuideRendererBase
    { public override string SectionType => "TravelPreparation"; protected override string DataKey => "travel_preparation"; }
    internal sealed class OnSiteActivityGuideRenderer : HistoricalGuideRendererBase
    { public override string SectionType => "OnSiteActivityGuide"; protected override string DataKey => "onsite_activity_guide"; }

    internal static class HistoricalGuideNavigation
    {
        private static string pendingEventId;
        private static string pendingSubQuestId;
        public static void RequestSubQuest(string eventId, string subQuestId)
        { pendingEventId = eventId; pendingSubQuestId = subQuestId; }
        public static bool TryConsumeSubQuest(out string eventId, out string subQuestId)
        {
            eventId = pendingEventId;
            subQuestId = pendingSubQuestId;
            pendingEventId = null;
            pendingSubQuestId = null;
            return !eventId.NullOrEmpty() && !subQuestId.NullOrEmpty();
        }
    }

    internal static class HistoricalGuideDebugActions
    {
        [DebugAction("RimHistory", "Preview HED Zhou migration guide")]
        public static void PreviewZhouMigration()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.EventsForCurrentScenario?
                .FirstOrDefault(item => item?.eventId == "HE_ZhouPingWangMovesEast");
            if (instance == null)
            {
                Log.Warning("[RimHistory] HED migration preview needs the Zhou Ping Wang moves-east event in the current scenario.");
                return;
            }
            Find.WindowStack.Add(new HistoricalDetailTemplatePreviewWindow(instance, "HED_ZhouMigrationGuideTestTemplate"));
        }

        [DebugAction("RimHistory", "Validate historical guide rule bindings")]
        public static void ValidateRuleBindings()
        {
            foreach (HistoricalEventGuideDef guide in DefDatabase<HistoricalEventGuideDef>.AllDefsListForReading)
            {
                HistoricalEventDef eventDef = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(guide.eventId);
                bool housing = DynamicPopulation.VillageHousingSubQuestService.ConfigurationFor(
                    HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault(item => item?.eventId == guide.eventId)) != null;
                bool preparation = HistoricalCeremonyPreparationService.ConfigurationFor(
                    HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault(item => item?.eventId == guide.eventId)) != null;
                bool seating = HistoricalCeremonySeatingService.ConfigurationFor(
                    HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault(item => item?.eventId == guide.eventId)) != null;
                bool banquet = HistoricalBanquetService.ConfigurationFor(
                    HistoricalEventManager.Current?.EventsForCurrentScenario?.FirstOrDefault(item => item?.eventId == guide.eventId)) != null;
                IEnumerable<HistoricalGuideEntry> entries = (guide.witnessRequirements ?? new List<HistoricalGuideEntry>())
                    .Concat(guide.optionalActivities ?? new List<HistoricalGuideEntry>())
                    .Concat(guide.travelPreparation ?? new List<HistoricalGuideEntry>())
                    .Concat(guide.onSiteActivities ?? new List<HistoricalGuideEntry>());
                Log.Message("[RimHistory][HED Guide] " + guide.defName + " event=" + (eventDef?.defName ?? "missing")
                    + ", housingRule=" + housing + ", ceremonyRule=" + preparation + ", seatingRule=" + seating
                    + ", banquetRule=" + banquet + ", entries=" + string.Join(" | ", entries.Select(entry => entry.id
                        + "[" + (entry.quantityProviderKey ?? "static") + ";marker=" + (entry.markerId ?? "none")
                        + ";subQuest=" + (entry.relatedSubQuestId ?? "none") + ";deadline=" + (entry.deadlineText ?? "none") + "]")));
            }
        }
    }
}
