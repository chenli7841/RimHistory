using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public enum HistoricalBanquetMealTier { Unsupported, Fine, Lavish, Simple }
    public enum HistoricalMealComposition { Unknown, Meat, Vegetarian, Mixed }
    public enum HistoricalBanquetParticipantState { NotStarted, MealReserved, Eating, Served, Unserved, Interrupted }
    public enum HistoricalBanquetAchievementTier { NotEvaluated, NotAchieved, Bronze, Silver, Gold }

    public sealed class HistoricalBanquetDef : Def
    {
        public string eventId;
        public string feastAreaMarkerId = "zw_accession_feast_area";
        public string foodAreaMarkerId = "zw_accession_feast_food_area";
        public bool allowEventAreaDiningFallback = true;
        public bool includeGuards;
        public int durationTicks = 7500;
        public int retryIntervalTicks = 120;
        public int inventoryRefreshIntervalTicks = 600;
        public int maximumSearchAttempts = 3;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            else if (!DefDatabase<HistoricalAccessionSceneDef>.AllDefsListForReading.Any(item => item != null && item.eventId == eventId))
                yield return "eventId must reference an accession scene.";
            if (string.IsNullOrWhiteSpace(feastAreaMarkerId)) yield return "feastAreaMarkerId is required.";
            if (string.IsNullOrWhiteSpace(foodAreaMarkerId)) yield return "foodAreaMarkerId is required.";
            if (durationTicks < 0 || retryIntervalTicks < 1 || inventoryRefreshIntervalTicks < 1 || maximumSearchAttempts < 1)
                yield return "Banquet durations and retry settings must be positive.";
        }
    }

    public sealed class HistoricalBanquetParticipant : IExposable
    {
        public Pawn pawn;
        public HistoricalBanquetParticipantState state;
        public Thing assignedFood;
        public IntVec3 diningCell = IntVec3.Invalid;
        public HistoricalBanquetMealTier assignedTier;
        public int searchAttempts;
        public int lastAttemptTick;
        public bool historyControlAdded;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref state, "state", HistoricalBanquetParticipantState.NotStarted);
            Scribe_References.Look(ref assignedFood, "assignedFood");
            Scribe_Values.Look(ref diningCell, "diningCell", IntVec3.Invalid);
            Scribe_Values.Look(ref assignedTier, "assignedTier", HistoricalBanquetMealTier.Unsupported);
            Scribe_Values.Look(ref searchAttempts, "searchAttempts", 0);
            Scribe_Values.Look(ref lastAttemptTick, "lastAttemptTick", 0);
            Scribe_Values.Look(ref historyControlAdded, "historyControlAdded", false);
        }
    }

    public sealed class HistoricalBanquetMealRecord : IExposable
    {
        public int pawnId;
        public string pawnName;
        public string foodDefName;
        public HistoricalBanquetMealTier tier;
        public int consumedCount;
        public int consumedTick;
        public HistoricalMealComposition composition;

        public void ExposeData()
        {
            Scribe_Values.Look(ref pawnId, "pawnId", -1);
            Scribe_Values.Look(ref pawnName, "pawnName");
            Scribe_Values.Look(ref foodDefName, "foodDefName");
            Scribe_Values.Look(ref tier, "tier", HistoricalBanquetMealTier.Unsupported);
            Scribe_Values.Look(ref consumedCount, "consumedCount", 0);
            Scribe_Values.Look(ref consumedTick, "consumedTick", 0);
            Scribe_Values.Look(ref composition, "composition", HistoricalMealComposition.Unknown);
        }
    }

    public sealed class HistoricalBanquetSnapshot : IExposable
    {
        public bool evaluationAvailable;
        public string unavailableReason;
        public int capturedTick = -1;
        public int eligibleParticipantCount;
        public int initialFineMeals;
        public int initialLavishMeals;
        public int initialSimpleMeals;
        public int fineMealsConsumed;
        public int lavishMealsConsumed;
        public int simpleMealsConsumed;
        public int servedParticipants;
        public int unservedParticipants;
        public int interruptedParticipants;
        public int remainingFineMeals;
        public int remainingLavishMeals;
        public int remainingSimpleMeals;
        public float mealServiceRatio;
        public float lavishMealServiceRatio;
        public HistoricalBanquetAchievementTier tier = HistoricalBanquetAchievementTier.NotEvaluated;
        public int evaluationVersion = 1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref evaluationAvailable, "evaluationAvailable", false);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
            Scribe_Values.Look(ref capturedTick, "capturedTick", -1);
            Scribe_Values.Look(ref eligibleParticipantCount, "eligibleParticipantCount", 0);
            Scribe_Values.Look(ref initialFineMeals, "initialFineMeals", 0);
            Scribe_Values.Look(ref initialLavishMeals, "initialLavishMeals", 0);
            Scribe_Values.Look(ref initialSimpleMeals, "initialSimpleMeals", 0);
            Scribe_Values.Look(ref fineMealsConsumed, "fineMealsConsumed", 0);
            Scribe_Values.Look(ref lavishMealsConsumed, "lavishMealsConsumed", 0);
            Scribe_Values.Look(ref simpleMealsConsumed, "simpleMealsConsumed", 0);
            Scribe_Values.Look(ref servedParticipants, "servedParticipants", 0);
            Scribe_Values.Look(ref unservedParticipants, "unservedParticipants", 0);
            Scribe_Values.Look(ref interruptedParticipants, "interruptedParticipants", 0);
            Scribe_Values.Look(ref remainingFineMeals, "remainingFineMeals", 0);
            Scribe_Values.Look(ref remainingLavishMeals, "remainingLavishMeals", 0);
            Scribe_Values.Look(ref remainingSimpleMeals, "remainingSimpleMeals", 0);
            Scribe_Values.Look(ref mealServiceRatio, "mealServiceRatio", 0f);
            Scribe_Values.Look(ref lavishMealServiceRatio, "lavishMealServiceRatio", 0f);
            Scribe_Values.Look(ref tier, "tier", HistoricalBanquetAchievementTier.NotEvaluated);
            Scribe_Values.Look(ref evaluationVersion, "evaluationVersion", 1);
        }
    }

    public sealed class HistoricalBanquetRuntime : IExposable
    {
        public bool startAttempted;
        public bool active;
        public bool finished;
        public bool warningLogged;
        public bool overlapWarningLogged;
        public int mapUniqueId = -1;
        public int startTick = -1;
        public int deadlineTick = -1;
        public int lastInventoryScanTick = -1;
        public int preparedFineMeals;
        public int preparedLavishMeals;
        public int preparedSimpleMeals;
        public int expectedParticipantCount;
        public int initialFineMeals;
        public int initialLavishMeals;
        public int initialSimpleMeals;
        public string unavailableReason;
        public List<IntVec3> diningCells = new List<IntVec3>();
        public List<IntVec3> foodCells = new List<IntVec3>();
        public List<HistoricalBanquetParticipant> participants = new List<HistoricalBanquetParticipant>();
        public List<HistoricalBanquetMealRecord> records = new List<HistoricalBanquetMealRecord>();
        public HistoricalBanquetSnapshot snapshot;

        public void ExposeData()
        {
            Scribe_Values.Look(ref startAttempted, "startAttempted", false);
            Scribe_Values.Look(ref active, "active", false);
            Scribe_Values.Look(ref finished, "finished", false);
            Scribe_Values.Look(ref warningLogged, "warningLogged", false);
            Scribe_Values.Look(ref overlapWarningLogged, "overlapWarningLogged", false);
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1);
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref deadlineTick, "deadlineTick", -1);
            Scribe_Values.Look(ref lastInventoryScanTick, "lastInventoryScanTick", -1);
            Scribe_Values.Look(ref preparedFineMeals, "preparedFineMeals", 0);
            Scribe_Values.Look(ref preparedLavishMeals, "preparedLavishMeals", 0);
            Scribe_Values.Look(ref preparedSimpleMeals, "preparedSimpleMeals", 0);
            Scribe_Values.Look(ref expectedParticipantCount, "expectedParticipantCount", 0);
            Scribe_Values.Look(ref initialFineMeals, "initialFineMeals", 0);
            Scribe_Values.Look(ref initialLavishMeals, "initialLavishMeals", 0);
            Scribe_Values.Look(ref initialSimpleMeals, "initialSimpleMeals", 0);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
            Scribe_Collections.Look(ref diningCells, "diningCells", LookMode.Value);
            Scribe_Collections.Look(ref foodCells, "foodCells", LookMode.Value);
            Scribe_Collections.Look(ref participants, "participants", LookMode.Deep);
            Scribe_Collections.Look(ref records, "records", LookMode.Deep);
            Scribe_Deep.Look(ref snapshot, "snapshot");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                diningCells = diningCells ?? new List<IntVec3>();
                foodCells = foodCells ?? new List<IntVec3>();
                participants = (participants ?? new List<HistoricalBanquetParticipant>()).Where(item => item?.pawn != null).ToList();
                records = records ?? new List<HistoricalBanquetMealRecord>();
            }
        }
    }

    internal sealed class HistoricalBanquetIngestState
    {
        public HistoricalEventInstance instance;
        public HistoricalBanquetParticipant participant;
        public int countBefore;
        public string foodDefName;
        public HistoricalBanquetMealTier tier;
    }

    internal static class HistoricalBanquetService
    {
        public const float BronzeMealServiceRatio = 0.5f;
        public const float SilverMealServiceRatio = 1f;
        public const float GoldLavishMealServiceRatio = 1f;
        private const string EventId = "HE_ZhengWuGongAccession";
        private static int lastPreviewPassTick = -1;
        private sealed class MealCache
        {
            public int refreshedAt = -1;
            public List<Thing> foods = new List<Thing>();
        }
        private static readonly Dictionary<int, MealCache> mealCaches = new Dictionary<int, MealCache>();

        public static HistoricalBanquetDef ConfigurationFor(HistoricalEventInstance instance) =>
            instance == null ? null : DefDatabase<HistoricalBanquetDef>.AllDefsListForReading
                .FirstOrDefault(def => def != null && def.eventId == instance.eventId);

        public static void TickPreview(HistoricalEventManager manager)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            if (lastPreviewPassTick >= 0 && now - lastPreviewPassTick < 60) return;
            lastPreviewPassTick = now;
            foreach (HistoricalEventInstance instance in manager?.AllInstances ?? Enumerable.Empty<HistoricalEventInstance>())
            {
                HistoricalBanquetDef def = ConfigurationFor(instance);
                if (def == null || instance.state == HistoricalEventState.Completed) continue;
                HistoricalBanquetRuntime runtime = GetRuntime(instance);
                if (runtime.finished || runtime.lastInventoryScanTick >= 0
                    && now - runtime.lastInventoryScanTick < def.inventoryRefreshIntervalTicks) continue;
                Map map = FindMap(instance.targetTileId);
                if (map == null) continue;
                runtime.expectedParticipantCount = ExpectedParticipantCount(instance, def, map);
                runtime.lastInventoryScanTick = now;
                if (!ReadAreas(map, instance, def, runtime, out _, out List<IntVec3> foodCells, out string areaError))
                {
                    runtime.unavailableReason = areaError;
                    continue;
                }
                runtime.unavailableReason = null;
                runtime.foodCells = foodCells;
                runtime.diningCells = runtime.diningCells ?? new List<IntVec3>();
                CountMeals(map, foodCells, out runtime.preparedFineMeals, out runtime.preparedLavishMeals, out runtime.preparedSimpleMeals);
            }
        }

        public static bool TryStart(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime sceneRuntime, Map map)
        {
            HistoricalBanquetDef def = ConfigurationFor(instance);
            HistoricalBanquetRuntime runtime = GetRuntime(instance);
            if (def == null || runtime.startAttempted) return runtime.active;
            runtime.startAttempted = true;
            runtime.mapUniqueId = map?.uniqueID ?? -1;
            runtime.startTick = Find.TickManager?.TicksGame ?? 0;
            runtime.deadlineTick = runtime.startTick + Math.Max(0, def.durationTicks);
            if (map == null || map.Disposed)
            {
                MarkUnavailable(runtime, "宴席地图未加载。");
                return false;
            }
            BuildParticipantList(map, scene, sceneRuntime, runtime, def);
            if (!ReadAreas(map, instance, def, runtime, out bool usedDiningFallback, out List<IntVec3> foodCells, out string error))
            {
                MarkUnavailable(runtime, error);
                return false;
            }
            runtime.foodCells = foodCells;
            CountMeals(map, foodCells, out runtime.initialFineMeals, out runtime.initialLavishMeals, out runtime.initialSimpleMeals);
            runtime.preparedFineMeals = runtime.initialFineMeals;
            runtime.preparedLavishMeals = runtime.initialLavishMeals;
            runtime.expectedParticipantCount = runtime.participants.Count;
            runtime.lastInventoryScanTick = runtime.startTick;
            if (usedDiningFallback && !runtime.warningLogged)
            {
                Log.Warning("[RimHistory] Zheng accession feast area Marker is missing; using configured event-area fallback.");
                runtime.warningLogged = true;
            }
            WarnAboutVillageFoodOverlap(map, runtime);
            if (runtime.participants.Count == 0 || runtime.initialFineMeals + runtime.initialLavishMeals + runtime.initialSimpleMeals == 0
                || def.durationTicks == 0)
            {
                Finish(instance, map, def, runtime);
                return false;
            }
            sceneRuntime.seating = sceneRuntime.seating ?? new HistoricalCeremonySeatingRuntime();
            sceneRuntime.seating.eligibleAudience = sceneRuntime.seating.eligibleAudience ?? new List<Pawn>();
            foreach (HistoricalBanquetParticipant participant in runtime.participants)
                if (!sceneRuntime.seating.eligibleAudience.Contains(participant.pawn))
                {
                    sceneRuntime.seating.eligibleAudience.Add(participant.pawn);
                    participant.historyControlAdded = true;
                }
            sceneRuntime.seating.audienceControlActive = true;
            foreach (HistoricalBanquetParticipant participant in runtime.participants)
                VillageFoodSupplyService.ClearClaimForHistoricalBanquet(participant.pawn);
            runtime.active = true;
            Messages.Message("即位宴席开始，郑武公与臣属将享用预备的精致或奢侈食物。", MessageTypeDefOf.PositiveEvent, false);
            return true;
        }

        public static bool Tick(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime sceneRuntime, Map map)
        {
            HistoricalBanquetRuntime runtime = GetRuntime(instance);
            HistoricalBanquetDef def = ConfigurationFor(instance);
            if (runtime.finished) return true;
            if (def == null || !runtime.active || map == null || map.Disposed || map.uniqueID != runtime.mapUniqueId)
            {
                if (runtime.startAttempted && !runtime.finished)
                    Finish(instance, map, def, runtime);
                return true;
            }
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now - runtime.lastInventoryScanTick >= def.inventoryRefreshIntervalTicks)
            {
                CountMeals(map, runtime.foodCells, out runtime.preparedFineMeals, out runtime.preparedLavishMeals, out runtime.preparedSimpleMeals);
                runtime.lastInventoryScanTick = now;
            }
            if (now % Math.Max(1, def.retryIntervalTicks) == 0) AssignJobs(instance, map, def, runtime);
            if (runtime.participants.All(item => IsTerminal(item.state)) || now >= runtime.deadlineTick)
            {
                Finish(instance, map, def, runtime);
                return true;
            }
            return false;
        }

        public static bool TryBeginIngest(Pawn pawn, Thing food, out HistoricalBanquetIngestState state)
        {
            state = null;
            if (pawn == null || food == null || pawn.CurJob?.def != JobDefOf.Ingest) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances?
                .FirstOrDefault(item => item?.eventId == EventId && item.state == HistoricalEventState.Active
                    && item.accessionScene?.banquet?.active == true && item.accessionScene.banquet.mapUniqueId == pawn.Map?.uniqueID);
            HistoricalBanquetParticipant participant = instance?.accessionScene?.banquet?.participants?
                .FirstOrDefault(item => item?.pawn == pawn && item.state == HistoricalBanquetParticipantState.MealReserved
                    && (item.assignedFood == food || pawn.CurJob.targetA.Thing == food
                        && item.assignedFood?.def == food.def));
            if (participant == null || food.def?.ingestible == null || MealTier(food) != participant.assignedTier
                || food.IsForbidden(Faction.OfPlayer) || food.IsForbidden(pawn)
                || !FoodUtility.WillEat(pawn, food, pawn, false, false)) return false;
            if (food.Spawned && !IsInFoodArea(pawn.Map, food.Position, instance.accessionScene.banquet.foodCells)) return false;
            if (!food.Spawned && pawn.carryTracker?.CarriedThing != food) return false;
            state = new HistoricalBanquetIngestState
            {
                instance = instance,
                participant = participant,
                countBefore = food.stackCount,
                foodDefName = food.def.defName,
                tier = participant.assignedTier
            };
            participant.state = HistoricalBanquetParticipantState.Eating;
            return true;
        }

        public static bool IsReservedBanquetFoodArea(Map map, IntVec3 cell)
        {
            if (map == null || !cell.InBounds(map)) return false;
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current?.AllInstances
                ?? Enumerable.Empty<HistoricalEventInstance>())
            {
                HistoricalBanquetDef def = ConfigurationFor(instance);
                if (def == null || instance.state == HistoricalEventState.Completed) continue;
                EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, def.foodAreaMarkerId);
                if (marker?.Shape == "Zone" && layouts.IsCellInMarkerZone(map, def.foodAreaMarkerId, cell)) return true;
            }
            return false;
        }

        public static HashSet<IntVec3> ReservedFoodAreaCells(Map map)
        {
            var cells = new HashSet<IntVec3>();
            if (map == null || map.Disposed) return cells;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current?.AllInstances
                ?? Enumerable.Empty<HistoricalEventInstance>())
            {
                HistoricalBanquetDef def = ConfigurationFor(instance);
                if (def == null || instance.state == HistoricalEventState.Completed || def.foodAreaMarkerId.NullOrEmpty()) continue;
                foreach (IntVec3 cell in layouts?.GetZoneCells(map, def.foodAreaMarkerId) ?? new List<IntVec3>())
                    if (cell.InBounds(map)) cells.Add(cell);
            }
            return cells;
        }

        public static void ReleaseControls(HistoricalEventInstance instance)
        {
            HistoricalBanquetRuntime runtime = instance?.accessionScene?.banquet;
            if (runtime == null) return;
            foreach (HistoricalBanquetParticipant participant in runtime.participants ?? new List<HistoricalBanquetParticipant>())
                if (participant?.historyControlAdded == true)
                    instance.accessionScene?.seating?.eligibleAudience?.Remove(participant.pawn);
            if (instance.accessionScene?.seating != null) instance.accessionScene.seating.audienceControlActive = false;
        }

        public static bool TryGetDiningCell(Pawn pawn, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (pawn == null) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances?
                .FirstOrDefault(item => item?.eventId == EventId && item.state == HistoricalEventState.Active
                    && item.accessionScene?.banquet?.active == true);
            HistoricalBanquetParticipant participant = instance?.accessionScene?.banquet?.participants?
                .FirstOrDefault(item => item?.pawn == pawn && (item.state == HistoricalBanquetParticipantState.MealReserved
                    || item.state == HistoricalBanquetParticipantState.Eating));
            if (participant == null || !participant.diningCell.IsValid || !participant.diningCell.InBounds(pawn.Map)) return false;
            cell = participant.diningCell;
            return true;
        }

        public static void CompleteIngest(HistoricalBanquetIngestState state, Thing food)
        {
            if (state?.instance == null || state.participant?.pawn == null || food == null) return;
            bool actuallyConsumed = food.Destroyed || food.stackCount < state.countBefore;
            if (!actuallyConsumed) return;
            HistoricalBanquetRuntime runtime = state.instance.accessionScene?.banquet;
            if (runtime == null || runtime.finished || runtime.records.Any(record => record?.pawnId == state.participant.pawn.thingIDNumber)) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            HistoricalMealComposition composition = MealComposition(food);
            runtime.records.Add(new HistoricalBanquetMealRecord
            {
                pawnId = state.participant.pawn.thingIDNumber,
                pawnName = state.participant.pawn.LabelShortCap,
                foodDefName = state.foodDefName,
                tier = state.tier,
                consumedCount = 1,
                consumedTick = now,
                composition = composition
            });
            state.participant.state = HistoricalBanquetParticipantState.Served;
            state.participant.assignedFood = null;
            VillageFoodSupplyService.PublishExternalConsumption(new HistoricalFoodConsumptionRecord
            {
                PawnId = state.participant.pawn.thingIDNumber,
                FoodDefName = state.foodDefName,
                ConsumedUnitCount = 1,
                ConsumptionContext = HistoricalFoodConsumptionContext.HistoricalBanquet,
                HistoricalEventInstanceId = state.instance.eventId,
                ConsumedTick = now
            });
            HistoricalAccessionDialogueService.OnBanquetMealConsumed(state.instance, state.participant.pawn, state.tier);
        }

        public static HistoricalBanquetSnapshot SnapshotFor(HistoricalEventInstance instance) => instance?.accessionScene?.banquet?.snapshot;

        public static string Finalize(HistoricalEventInstance instance)
        {
            HistoricalBanquetRuntime runtime = instance?.accessionScene?.banquet;
            HistoricalBanquetDef def = ConfigurationFor(instance);
            if (def == null) return string.Empty;
            if (runtime == null && instance?.accessionScene != null)
                runtime = instance.accessionScene.banquet = new HistoricalBanquetRuntime();
            if (runtime != null && runtime.snapshot == null)
            {
                Map map = FindMap(instance.targetTileId);
                if (runtime.active && map != null) Finish(instance, map, def, runtime);
                else MarkUnavailable(runtime, runtime.startAttempted
                    ? "宴席因地图卸载或场景中断而提前结束。" : "历史场景未进入宴席阶段，未举行即位宴席。");
            }
            HistoricalBanquetSnapshot snapshot = runtime?.snapshot;
            if (runtime == null || snapshot == null) return string.Empty;
            return "\n\n即位宴席 · 礼宴嘉宾：" + TierLabel(snapshot.tier)
                + "\n参与者 " + snapshot.eligibleParticipantCount + " 人；实际进食 " + snapshot.servedParticipants
                + " 人；未进食 " + snapshot.unservedParticipants + " 人；中断 " + snapshot.interruptedParticipants + " 人。"
                + "\n精致食物消耗 " + snapshot.fineMealsConsumed + " 份；奢侈食物消耗 " + snapshot.lavishMealsConsumed + " 份。"
                + "\n简单食物消耗 " + snapshot.simpleMealsConsumed + " 份；肉食 " + runtime.records.Count(record => record.composition == HistoricalMealComposition.Meat)
                + " 份、素食 " + runtime.records.Count(record => record.composition == HistoricalMealComposition.Vegetarian)
                + " 份、混合 " + runtime.records.Count(record => record.composition == HistoricalMealComposition.Mixed)
                + " 份、原料不明 " + runtime.records.Count(record => record.composition == HistoricalMealComposition.Unknown) + " 份。"
                + "\n宴席开始库存：精致 " + snapshot.initialFineMeals + " 份、奢侈 " + snapshot.initialLavishMeals
                + " 份、简单 " + snapshot.initialSimpleMeals + " 份；结束时剩余：精致 " + snapshot.remainingFineMeals
                + " 份、奢侈 " + snapshot.remainingLavishMeals + " 份、简单 " + snapshot.remainingSimpleMeals + " 份。"
                + (snapshot.evaluationAvailable ? "\n宴席供应率 " + (snapshot.mealServiceRatio * 100f).ToString("0")
                    + "%；奢侈食物供应率 " + (snapshot.lavishMealServiceRatio * 100f).ToString("0") + "%。"
                    : "\n无法评价：" + (snapshot.unavailableReason ?? "缺少有效参与者或必需区域。"))
                + "\n宴席流程属于游戏内演绎设计，不作为史料记载的即位细节。";
        }

        public static string PreviewText(HistoricalEventInstance instance)
        {
            HistoricalBanquetDef def = ConfigurationFor(instance);
            HistoricalBanquetRuntime runtime = instance?.accessionScene?.banquet;
            if (def == null) return "未配置即位宴席。";
            if (instance?.state == HistoricalEventState.Completed && runtime?.snapshot == null)
                return "本事件在宴席系统加入前已完成，无法追溯评价。";
            if (runtime?.startAttempted != true && instance?.state == HistoricalEventState.Scheduled)
                return "即位仪式结束后将举行宴席。届时会按实际到场人数安排席位，并依据宾客实际享用的食物进行评价。";
            if (runtime?.snapshot != null) return "最终评价：" + TierLabel(runtime.snapshot.tier) + "\n" + Finalize(instance).TrimStart();
            int expected = runtime?.participants?.Count > 0 ? runtime.participants.Count
                : runtime?.expectedParticipantCount > 0 ? runtime.expectedParticipantCount
                : ExpectedParticipantCount(instance, def, null);
            int fine = runtime?.preparedFineMeals ?? 0;
            int lavish = runtime?.preparedLavishMeals ?? 0;
            int simple = runtime?.preparedSimpleMeals ?? 0;
            HistoricalBanquetAchievementTier forecast = expected <= 0 ? HistoricalBanquetAchievementTier.NotEvaluated
                : lavish >= expected ? HistoricalBanquetAchievementTier.Gold
                : fine + lavish >= expected ? HistoricalBanquetAchievementTier.Silver
                : fine + lavish >= Mathf.CeilToInt(expected * 0.5f) ? HistoricalBanquetAchievementTier.Bronze
                : HistoricalBanquetAchievementTier.NotAchieved;
            if (runtime?.active == true)
            {
                int servedFine = runtime.records.Count(record => record.tier == HistoricalBanquetMealTier.Fine);
                int servedLavish = runtime.records.Count(record => record.tier == HistoricalBanquetMealTier.Lavish);
                int served = runtime.records.Select(record => record.pawnId).Distinct().Count();
                int eating = runtime.participants.Count(item => item.state == HistoricalBanquetParticipantState.Eating);
                int claiming = runtime.participants.Count(item => item.state == HistoricalBanquetParticipantState.MealReserved);
                int unserved = runtime.participants.Count(item => item.state == HistoricalBanquetParticipantState.Unserved
                    || item.state == HistoricalBanquetParticipantState.NotStarted);
                int remainingTicks = Math.Max(0, runtime.deadlineTick - (Find.TickManager?.TicksGame ?? runtime.startTick));
                return "宴席进行中 · 正式参与者 " + runtime.participants.Count + " 人。"
                    + "\n已享用精致食物 " + servedFine + " 人；奢侈食物 " + servedLavish + " 人；已完成 " + served + " 人。"
                    + "\n正在进食 " + eating + " 人；正在领取食物 " + claiming + " 人；尚未获得食物 " + unserved + " 人。"
                    + "\n当前宴席供应率 " + (runtime.participants.Count == 0 ? 0 : served * 100f / runtime.participants.Count).ToString("0")
                    + "%；剩余时间约 " + (remainingTicks / 2500f).ToString("0.0") + " 游戏小时。";
            }
            return (runtime?.startAttempted == true ? "宴席已结束" : "筹备阶段")
                + "\n预计参与者 " + expected + " 人；精致食物 " + fine + " 份；奢侈食物 " + lavish + " 份；简单食物 " + simple
                + " 份；按现有成就口径估算缺口 " + Math.Max(0, expected - fine - lavish) + " 份；库存可达评价：" + TierLabel(forecast) + "。";
        }

        public static string TierLabel(HistoricalBanquetAchievementTier tier) => tier switch
        {
            HistoricalBanquetAchievementTier.Gold => "金级",
            HistoricalBanquetAchievementTier.Silver => "银级",
            HistoricalBanquetAchievementTier.Bronze => "铜级",
            HistoricalBanquetAchievementTier.NotAchieved => "未达成",
            _ => "无法评价"
        };

        public static void ShowArea(Map map, List<IntVec3> cells)
        {
            if (map == null || cells == null || cells.Count == 0) return;
            map.GetComponent<MapComponent_HistoricalCeremonyPreparationOverlay>()?.Show(cells);
        }

        public static List<IntVec3> PreviewDiningCells(HistoricalEventInstance instance, Map map)
        {
            HistoricalBanquetDef def = ConfigurationFor(instance);
            if (def == null) return new List<IntVec3>();
            ReadAreas(map, instance, def, GetRuntime(instance), out _, out _, out _);
            return GetRuntime(instance).diningCells ?? new List<IntVec3>();
        }

        public static List<IntVec3> PreviewFoodCells(HistoricalEventInstance instance, Map map)
        {
            HistoricalBanquetDef def = ConfigurationFor(instance);
            if (def == null) return new List<IntVec3>();
            ReadAreas(map, instance, def, GetRuntime(instance), out _, out List<IntVec3> cells, out _);
            GetRuntime(instance).foodCells = cells;
            return cells;
        }

        private static void AssignJobs(HistoricalEventInstance instance, Map map, HistoricalBanquetDef def,
            HistoricalBanquetRuntime runtime)
        {
            List<Thing> foods = GetCachedMeals(map, runtime, Find.TickManager?.TicksGame ?? 0);
            Dictionary<int, int> assignedCounts = runtime.participants.Where(item => item.assignedFood != null
                    && !item.assignedFood.Destroyed)
                .GroupBy(item => item.assignedFood.thingIDNumber)
                .ToDictionary(group => group.Key, group => group.Count());
            foreach (HistoricalBanquetParticipant participant in runtime.participants.Where(item => item.state == HistoricalBanquetParticipantState.NotStarted)
                .OrderBy(item => item.pawn == null ? int.MaxValue : item.pawn.thingIDNumber))
            {
                Pawn pawn = participant.pawn;
                if (pawn == null || pawn.Dead || pawn.Downed || !pawn.Spawned || pawn.Map != map)
                { participant.state = HistoricalBanquetParticipantState.Interrupted; continue; }
                if (participant.searchAttempts >= def.maximumSearchAttempts)
                { participant.state = HistoricalBanquetParticipantState.Unserved; continue; }
                Thing food = foods.Where(item => (assignedCounts.TryGetValue(item.thingIDNumber, out int reservedCount) ? reservedCount : 0)
                        < item.stackCount
                        && !item.IsForbidden(Faction.OfPlayer) && !item.IsForbidden(pawn)
                        && FoodUtility.WillEat(pawn, item, pawn, false, false)
                        && pawn.CanReserveAndReach(item, PathEndMode.Touch, Danger.Some))
                    .OrderByDescending(item => MealTier(item) == HistoricalBanquetMealTier.Lavish ? 3
                        : MealTier(item) == HistoricalBanquetMealTier.Fine ? 2 : 1)
                    .ThenBy(item => item.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
                if (food == null)
                {
                    participant.searchAttempts++;
                    participant.lastAttemptTick = Find.TickManager?.TicksGame ?? 0;
                    if (participant.searchAttempts >= def.maximumSearchAttempts) participant.state = HistoricalBanquetParticipantState.Unserved;
                    continue;
                }
                Job job = JobMaker.MakeJob(JobDefOf.Ingest, food);
                job.count = 1;
                job.playerForced = true;
                participant.assignedFood = food;
                participant.assignedTier = MealTier(food);
                participant.diningCell = PickDiningCell(map, runtime, pawn);
                participant.state = HistoricalBanquetParticipantState.MealReserved;
                if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc))
                {
                    participant.lastAttemptTick = Find.TickManager?.TicksGame ?? 0;
                    assignedCounts[food.thingIDNumber] = (assignedCounts.TryGetValue(food.thingIDNumber, out int count) ? count : 0) + 1;
                }
                else
                {
                    participant.assignedFood = null;
                    participant.diningCell = IntVec3.Invalid;
                    participant.state = HistoricalBanquetParticipantState.NotStarted;
                    participant.searchAttempts++;
                    participant.lastAttemptTick = Find.TickManager?.TicksGame ?? 0;
                    if (participant.searchAttempts >= def.maximumSearchAttempts) participant.state = HistoricalBanquetParticipantState.Unserved;
                }
            }
            foreach (HistoricalBanquetParticipant participant in runtime.participants.Where(item => item.state == HistoricalBanquetParticipantState.MealReserved))
            {
                if (participant.pawn == null || participant.pawn.Dead || participant.pawn.Downed || participant.assignedFood == null)
                {
                    participant.state = HistoricalBanquetParticipantState.Interrupted;
                }
                else if (participant.assignedFood.Destroyed)
                {
                    participant.assignedFood = null;
                    participant.state = HistoricalBanquetParticipantState.Unserved;
                }
                else if (participant.pawn.CurJob?.def != JobDefOf.Ingest)
                {
                    participant.assignedFood = null;
                    participant.state = HistoricalBanquetParticipantState.NotStarted;
                    participant.searchAttempts++;
                }
            }
        }

        private static IntVec3 PickDiningCell(Map map, HistoricalBanquetRuntime runtime, Pawn pawn)
        {
            HashSet<IntVec3> occupiedByFeasters = new HashSet<IntVec3>(runtime.participants
                .Where(item => item.pawn != null && item.diningCell.IsValid).Select(item => item.diningCell));
            HashSet<IntVec3> food = new HashSet<IntVec3>(runtime.foodCells ?? new List<IntVec3>());
            List<IntVec3> candidates = (runtime.diningCells ?? new List<IntVec3>()).Where(cell => cell.InBounds(map) && cell.Standable(map)
                    && !food.Contains(cell) && !occupiedByFeasters.Contains(cell)
                    && (cell.GetEdifice(map) == null || cell.GetEdifice(map).def.building?.isSittable == true)
                    && (cell.GetFirstThing<Pawn>(map) == null || cell.GetFirstThing<Pawn>(map) == pawn))
                .OrderByDescending(cell => cell.GetEdifice(map)?.def.building?.isSittable == true)
                .ThenBy(cell => cell.DistanceToSquared(pawn.Position)).ToList();
            if (candidates.Count > 0) return candidates[0];
            IntVec3 fallback = (runtime.diningCells ?? new List<IntVec3>()).FirstOrDefault(cell => cell.InBounds(map)
                && cell.Standable(map) && !food.Contains(cell));
            return runtime.diningCells.Contains(fallback) && fallback.InBounds(map) && fallback.Standable(map)
                && !food.Contains(fallback) ? fallback : IntVec3.Invalid;
        }

        private static void Finish(HistoricalEventInstance instance, Map map, HistoricalBanquetDef def, HistoricalBanquetRuntime runtime)
        {
            if (runtime.finished) return;
            foreach (HistoricalBanquetParticipant participant in runtime.participants)
            {
                Pawn pawn = participant.pawn;
                if (participant.state == HistoricalBanquetParticipantState.MealReserved || participant.state == HistoricalBanquetParticipantState.Eating)
                {
                    if (pawn?.CurJob?.def == JobDefOf.Ingest && pawn.CurJob.targetA.Thing == participant.assignedFood)
                        pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                    if (pawn?.carryTracker?.CarriedThing == participant.assignedFood && map != null)
                    {
                        IntVec3 drop = FindDropCell(map, runtime.diningCells, pawn.Position);
                        if (drop.IsValid) pawn.carryTracker.TryDropCarriedThing(drop, ThingPlaceMode.Near, out _);
                    }
                    participant.state = participant.pawn?.Dead == true || participant.pawn?.Downed == true
                        ? HistoricalBanquetParticipantState.Interrupted : HistoricalBanquetParticipantState.Unserved;
                }
                if (participant.historyControlAdded)
                    instance.accessionScene?.seating?.eligibleAudience?.Remove(pawn);
                if (participant.state == HistoricalBanquetParticipantState.NotStarted)
                    participant.state = HistoricalBanquetParticipantState.Unserved;
            }
            HistoricalBanquetSnapshot snapshot = runtime.snapshot ?? (runtime.snapshot = new HistoricalBanquetSnapshot());
            snapshot.evaluationAvailable = runtime.unavailableReason == null && runtime.participants.Count > 0;
            snapshot.unavailableReason = runtime.unavailableReason;
            snapshot.capturedTick = Find.TickManager?.TicksGame ?? runtime.deadlineTick;
            snapshot.eligibleParticipantCount = runtime.participants.Count;
            snapshot.initialFineMeals = runtime.initialFineMeals;
            snapshot.initialLavishMeals = runtime.initialLavishMeals;
            snapshot.initialSimpleMeals = runtime.initialSimpleMeals;
            snapshot.fineMealsConsumed = runtime.records.Count(record => record.tier == HistoricalBanquetMealTier.Fine);
            snapshot.lavishMealsConsumed = runtime.records.Count(record => record.tier == HistoricalBanquetMealTier.Lavish);
            snapshot.simpleMealsConsumed = runtime.records.Count(record => record.tier == HistoricalBanquetMealTier.Simple);
            snapshot.servedParticipants = runtime.records.Select(record => record.pawnId).Distinct().Count();
            snapshot.unservedParticipants = runtime.participants.Count(item => item.state == HistoricalBanquetParticipantState.Unserved);
            snapshot.interruptedParticipants = runtime.participants.Count(item => item.state == HistoricalBanquetParticipantState.Interrupted);
            if (map != null && !map.Disposed) CountMeals(map, runtime.foodCells, out snapshot.remainingFineMeals,
                out snapshot.remainingLavishMeals, out snapshot.remainingSimpleMeals);
            if (snapshot.eligibleParticipantCount > 0)
            {
                snapshot.mealServiceRatio = snapshot.servedParticipants / (float)snapshot.eligibleParticipantCount;
                snapshot.lavishMealServiceRatio = snapshot.lavishMealsConsumed / (float)snapshot.eligibleParticipantCount;
            }
            snapshot.tier = !snapshot.evaluationAvailable ? HistoricalBanquetAchievementTier.NotEvaluated
                : snapshot.lavishMealServiceRatio >= GoldLavishMealServiceRatio ? HistoricalBanquetAchievementTier.Gold
                : snapshot.mealServiceRatio >= SilverMealServiceRatio ? HistoricalBanquetAchievementTier.Silver
                : snapshot.mealServiceRatio >= BronzeMealServiceRatio ? HistoricalBanquetAchievementTier.Bronze
                : HistoricalBanquetAchievementTier.NotAchieved;
            runtime.active = false;
            runtime.finished = true;
            ReleaseControls(instance);
            if (snapshot.evaluationAvailable)
                Messages.Message("即位宴席结束：" + TierLabel(snapshot.tier) + "，" + snapshot.servedParticipants + "/"
                    + snapshot.eligibleParticipantCount + " 名参与者实际进食。", MessageTypeDefOf.PositiveEvent, false);
        }

        private static void MarkUnavailable(HistoricalBanquetRuntime runtime, string reason)
        {
            runtime.unavailableReason = reason;
            runtime.finished = true;
            runtime.active = false;
            runtime.snapshot = new HistoricalBanquetSnapshot
            {
                evaluationAvailable = false,
                unavailableReason = reason,
                capturedTick = Find.TickManager?.TicksGame ?? -1,
                eligibleParticipantCount = runtime.participants?.Count ?? 0,
                initialFineMeals = runtime.initialFineMeals,
                initialLavishMeals = runtime.initialLavishMeals,
                initialSimpleMeals = runtime.initialSimpleMeals,
                fineMealsConsumed = runtime.records?.Count(record => record.tier == HistoricalBanquetMealTier.Fine) ?? 0,
                lavishMealsConsumed = runtime.records?.Count(record => record.tier == HistoricalBanquetMealTier.Lavish) ?? 0,
                simpleMealsConsumed = runtime.records?.Count(record => record.tier == HistoricalBanquetMealTier.Simple) ?? 0,
                servedParticipants = runtime.records?.Select(record => record.pawnId).Distinct().Count() ?? 0,
                unservedParticipants = runtime.participants?.Count(item => item.state == HistoricalBanquetParticipantState.Unserved
                    || item.state == HistoricalBanquetParticipantState.NotStarted) ?? 0,
                interruptedParticipants = runtime.participants?.Count(item => item.state == HistoricalBanquetParticipantState.Interrupted
                    || item.state == HistoricalBanquetParticipantState.MealReserved || item.state == HistoricalBanquetParticipantState.Eating) ?? 0,
                tier = HistoricalBanquetAchievementTier.NotEvaluated
            };
            ReleaseControls(HistoricalEventManager.Current?.AllInstances?.FirstOrDefault(item =>
                item?.accessionScene?.banquet == runtime));
            if (!runtime.warningLogged)
            {
                Log.Warning("[RimHistory] Zheng accession banquet was skipped: " + reason);
                runtime.warningLogged = true;
            }
        }

        private static bool ReadAreas(Map map, HistoricalEventInstance instance, HistoricalBanquetDef def,
            HistoricalBanquetRuntime runtime, out bool usedDiningFallback, out List<IntVec3> foodCells, out string error)
        {
            usedDiningFallback = false;
            error = null;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> dining = GetZoneCells(layouts, map, def.feastAreaMarkerId);
            if (dining.Count == 0 && def.allowEventAreaDiningFallback)
            {
                dining = GetZoneCells(layouts, map, DefDatabase<HistoricalAccessionSceneDef>.AllDefsListForReading
                    .FirstOrDefault(item => item?.eventId == instance.eventId)?.eventAreaMarkerId ?? "zw_accession_event_area");
                usedDiningFallback = dining.Count > 0;
            }
            foodCells = GetZoneCells(layouts, map, def.foodAreaMarkerId);
            if (foodCells.Count == 0)
            {
                error = "缺少宴席食物供应区域 Marker「" + def.foodAreaMarkerId + "」，未搜索地图其他区域。";
                runtime.diningCells = dining;
                return false;
            }
            if (dining.Count == 0)
            {
                error = "缺少宴席用餐区域 Marker，且事件区域回退不可用。";
                runtime.foodCells = foodCells;
                return false;
            }
            HashSet<IntVec3> foodSet = new HashSet<IntVec3>(foodCells);
            runtime.diningCells = dining.Where(cell => cell.InBounds(map) && cell.Standable(map)
                && (cell.GetEdifice(map) == null || cell.GetEdifice(map).def.building?.isSittable == true)
                && !foodSet.Contains(cell)).ToList();
            if (runtime.diningCells.Count == 0)
            {
                error = "宴席区域没有避开食物供应区的可用用餐地格。";
                return false;
            }
            return true;
        }

        private static List<IntVec3> GetZoneCells(EasternZhouLocalTerrainLayoutWorldComponent layouts, Map map, string markerId)
        {
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
            if (marker?.Shape != "Zone") return new List<IntVec3>();
            return layouts.GetZoneCells(map, markerId)?.Where(cell => cell.InBounds(map)).Distinct().ToList() ?? new List<IntVec3>();
        }

        private static void BuildParticipantList(Map map, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime sceneRuntime, HistoricalBanquetRuntime runtime, HistoricalBanquetDef def)
        {
            IEnumerable<Pawn> participants = new[] { sceneRuntime.successor, sceneRuntime.host }
                .Concat(sceneRuntime.officials ?? new List<Pawn>())
                .Concat(sceneRuntime.royalClanMembers ?? new List<Pawn>())
                .Concat(sceneRuntime.crowd ?? new List<Pawn>())
                .Concat(sceneRuntime.attendants ?? new List<Pawn>());
            if (def.includeGuards) participants = participants.Concat(sceneRuntime.guards ?? new List<Pawn>());
            HashSet<IntVec3> attendedArea = new HashSet<IntVec3>(GetZoneCells(
                Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>(), map, scene.crowdAreaMarkerId));
            foreach (Pawn resident in map.mapPawns.AllPawnsSpawned.Where(pawn => pawn != null
                && CivilianResidentIdentity.IsCivilianResident(pawn) && attendedArea.Contains(pawn.Position)))
                participants = participants.Append(resident);
            runtime.participants = participants.Where(pawn => pawn != null && !pawn.Dead && !pawn.Destroyed
                && pawn.Spawned && pawn.Map == map
                && (pawn.Faction?.def?.defName == scene.factionDefName || CivilianResidentIdentity.IsCivilianResident(pawn)))
                .Distinct().Select(pawn => new HistoricalBanquetParticipant { pawn = pawn }).ToList();
        }

        private static int ExpectedParticipantCount(HistoricalEventInstance instance, HistoricalBanquetDef def, Map map)
        {
            HistoricalAccessionSceneDef scene = DefDatabase<HistoricalAccessionSceneDef>.AllDefsListForReading
                .FirstOrDefault(item => item?.eventId == instance?.eventId);
            int expected = scene == null ? 0 : 2 + Math.Max(0, scene.officialCount) + Math.Max(0, scene.crowdCount)
                + Math.Max(0, scene.royalClanMemberCount) + Math.Max(0, scene.attendantCount)
                + (def.includeGuards ? Math.Max(0, scene.guardCount) : 0);
            if (map != null && scene != null)
            {
                HashSet<IntVec3> area = new HashSet<IntVec3>(GetZoneCells(
                    Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>(), map, scene.crowdAreaMarkerId));
                expected += map.mapPawns.AllPawnsSpawned.Count(pawn => pawn != null
                    && CivilianResidentIdentity.IsCivilianResident(pawn) && area.Contains(pawn.Position));
            }
            return expected;
        }

        private static List<Thing> FindMeals(Map map, List<IntVec3> cells)
        {
            if (map == null || map.Disposed || cells == null || cells.Count == 0) return new List<Thing>();
            HashSet<IntVec3> allowed = new HashSet<IntVec3>(cells);
            return map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver)
                .Where(thing => thing != null && !thing.Destroyed && thing.Spawned && thing.Map == map
                    && thing.def?.ingestible != null && thing.stackCount > 0 && IsInFoodArea(map, thing.Position, allowed)
                    && !thing.IsForbidden(Faction.OfPlayer)
                    && MealTier(thing) != HistoricalBanquetMealTier.Unsupported
                    && thing.TryGetComp<CompRottable>()?.Stage != RotStage.Dessicated
                    && thing.TryGetComp<CompRottable>()?.Stage != RotStage.Rotting)
                .GroupBy(thing => thing.thingIDNumber).Select(group => group.First()).ToList();
        }

        private static bool IsInFoodArea(Map map, IntVec3 cell, List<IntVec3> cells) =>
            cell.InBounds(map) && cells?.Contains(cell) == true;

        private static bool IsInFoodArea(Map map, IntVec3 cell, HashSet<IntVec3> cells) =>
            cell.InBounds(map) && cells?.Contains(cell) == true;

        private static void CountMeals(Map map, List<IntVec3> cells, out int fine, out int lavish, out int simple)
        {
            fine = 0;
            lavish = 0;
            simple = 0;
            List<Thing> foods = FindMeals(map, cells);
            if (map != null) mealCaches[map.uniqueID] = new MealCache
            {
                refreshedAt = Find.TickManager?.TicksGame ?? 0,
                foods = foods
            };
            foreach (Thing food in foods)
            {
                if (MealTier(food) == HistoricalBanquetMealTier.Fine) fine += Math.Max(0, food.stackCount);
                else if (MealTier(food) == HistoricalBanquetMealTier.Lavish) lavish += Math.Max(0, food.stackCount);
                else if (MealTier(food) == HistoricalBanquetMealTier.Simple) simple += Math.Max(0, food.stackCount);
            }
        }

        private static List<Thing> GetCachedMeals(Map map, HistoricalBanquetRuntime runtime, int now)
        {
            if (map == null) return new List<Thing>();
            if (!mealCaches.TryGetValue(map.uniqueID, out MealCache cache)
                || cache.refreshedAt < 0 || now - cache.refreshedAt >= 600)
            {
                cache = new MealCache { refreshedAt = now, foods = FindMeals(map, runtime.foodCells) };
                mealCaches[map.uniqueID] = cache;
            }
            cache.foods.RemoveAll(food => food == null || food.Destroyed || !food.Spawned || food.Map != map
                || food.stackCount <= 0 || !IsInFoodArea(map, food.Position, runtime.foodCells));
            return cache.foods;
        }

        private static void WarnAboutVillageFoodOverlap(Map map, HistoricalBanquetRuntime runtime)
        {
            if (runtime.overlapWarningLogged || runtime.foodCells.Count == 0) return;
            HashSet<IntVec3> feastCells = new HashSet<IntVec3>(runtime.foodCells);
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            foreach (VillageFoodSupplyDef village in DefDatabase<VillageFoodSupplyDef>.AllDefsListForReading)
                foreach (string markerId in village.foodSupplyMarkerIds ?? new List<string>())
                    if (GetZoneCells(layouts, map, markerId).Any(feastCells.Contains))
                    {
                        Log.Warning("[RimHistory] Zheng accession feast food Marker overlaps village food supply Marker '" + markerId
                            + "'. Village food AI will ignore the banquet area until the historical event ends.");
                        runtime.overlapWarningLogged = true;
                        return;
                    }
        }

        private static HistoricalBanquetMealTier MealTier(Thing food)
        {
            FoodPreferability preferability = food?.def?.ingestible?.preferability ?? FoodPreferability.Undefined;
            if (preferability == FoodPreferability.MealLavish) return HistoricalBanquetMealTier.Lavish;
            if (preferability == FoodPreferability.MealFine) return HistoricalBanquetMealTier.Fine;
            if (preferability == FoodPreferability.MealSimple) return HistoricalBanquetMealTier.Simple;
            return HistoricalBanquetMealTier.Unsupported;
        }

        private static HistoricalMealComposition MealComposition(Thing food)
        {
            List<ThingDef> ingredients = food?.TryGetComp<CompIngredients>()?.ingredients;
            if (ingredients == null || ingredients.Count == 0) return HistoricalMealComposition.Unknown;
            bool meat = ingredients.Any(def => def?.IsMeat == true);
            bool plant = ingredients.Any(def => def != null && !def.IsMeat
                && def.ingestible != null && (def.ingestible.foodType & FoodTypeFlags.Plant) != 0);
            return meat && plant ? HistoricalMealComposition.Mixed : meat ? HistoricalMealComposition.Meat
                : plant ? HistoricalMealComposition.Vegetarian : HistoricalMealComposition.Unknown;
        }

        private static IntVec3 FindDropCell(Map map, List<IntVec3> dining, IntVec3 near)
        {
            List<IntVec3> candidates = (dining ?? new List<IntVec3>()).Where(cell => cell.InBounds(map) && cell.Standable(map)
                    && cell.GetEdifice(map) == null)
                .OrderBy(cell => cell.DistanceToSquared(near)).ToList();
            return candidates.Count == 0 ? IntVec3.Invalid : candidates[0];
        }

        private static bool IsTerminal(HistoricalBanquetParticipantState state) =>
            state == HistoricalBanquetParticipantState.Served || state == HistoricalBanquetParticipantState.Unserved
            || state == HistoricalBanquetParticipantState.Interrupted;

        private static HistoricalBanquetRuntime GetRuntime(HistoricalEventInstance instance) =>
            instance.accessionScene.banquet ?? (instance.accessionScene.banquet = new HistoricalBanquetRuntime());

        private static Map FindMap(int tileId) => Find.Maps?.FirstOrDefault(map => map != null && !map.Disposed
            && !map.IsPocketMap && map.Tile.Valid && (int)map.Tile == tileId);
    }

    [HarmonyLib.HarmonyPatch(typeof(Thing), nameof(Thing.Ingested), new Type[] { typeof(Pawn), typeof(float) })]
    internal static class HistoricalBanquetIngestPatch
    {
        private static void Prefix(Thing __instance, Pawn ingester, ref HistoricalBanquetIngestState __state)
        {
            HistoricalBanquetService.TryBeginIngest(ingester, __instance, out __state);
        }

        private static void Postfix(Thing __instance, HistoricalBanquetIngestState __state)
        {
            if (__state != null) HistoricalBanquetService.CompleteIngest(__state, __instance);
        }
    }
}
