using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using RimHistory.Core;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum HistoricalFoodConsumptionContext { VillageDailyFood, HistoricalBanquet, HistoricalEventSpecialFood }

    /// <summary>Transient notification for future banquet and event systems.</summary>
    public sealed class HistoricalFoodConsumptionRecord
    {
        public int PawnId;
        public string ResidentId;
        public string VillageId;
        public string FoodDefName;
        public int ConsumedUnitCount;
        public float NutritionConsumed;
        public string SourceAreaId;
        public HistoricalFoodConsumptionContext ConsumptionContext;
        public string HistoricalEventInstanceId;
        public int ConsumedTick;
    }

    /// <summary>
    /// Village-scoped food authorization and cached candidate lookup. The vanilla Ingest job still
    /// owns reservation, carrying, table selection, nutrition and stack consumption.
    /// </summary>
    public static class VillageFoodSupplyService
    {
        public static event Action<HistoricalFoodConsumptionRecord> FoodConsumed;

        public static void PublishExternalConsumption(HistoricalFoodConsumptionRecord record)
        {
            if (record == null || record.ConsumedUnitCount <= 0) return;
            try { FoodConsumed?.Invoke(record); }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory][VillageFood] External food-consumption listener failed: "
                    + exception.GetBaseException().Message);
            }
        }
        private static HistoricalFoodConsumptionContext activeConsumptionContext = HistoricalFoodConsumptionContext.VillageDailyFood;
        private static string activeHistoricalEventInstanceId;

        /// <summary>Temporarily tags real ingestion for future banquet or event systems.</summary>
        public static IDisposable BeginConsumptionContext(HistoricalFoodConsumptionContext context, string eventInstanceId = null)
        {
            var scope = new ConsumptionContextScope(activeConsumptionContext, activeHistoricalEventInstanceId);
            activeConsumptionContext = context;
            activeHistoricalEventInstanceId = eventInstanceId;
            return scope;
        }

        private sealed class ConsumptionContextScope : IDisposable
        {
            private readonly HistoricalFoodConsumptionContext previousContext;
            private readonly string previousEventId;
            private bool disposed;

            public ConsumptionContextScope(HistoricalFoodConsumptionContext previousContext, string previousEventId)
            {
                this.previousContext = previousContext;
                this.previousEventId = previousEventId;
            }

            public void Dispose()
            {
                if (disposed) return;
                activeConsumptionContext = previousContext;
                activeHistoricalEventInstanceId = previousEventId;
                disposed = true;
            }
        }
        private sealed class VillageCache
        {
            public int RefreshAt;
            public bool Dirty = true;
            public readonly HashSet<string> AreaIds = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<int> CellIndices = new HashSet<int>();
            public readonly List<Thing> Candidates = new List<Thing>();
            public float AvailableNutrition;
            public int AvailableUnits;
            public int HungryResidents;
            public int EatingResidents;
        }

        private sealed class MapCache
        {
            public readonly Dictionary<string, VillageCache> Villages = new Dictionary<string, VillageCache>(StringComparer.Ordinal);
        }

        internal sealed class IngestState
        {
            public Pawn Eater;
            public CivilianResidentRecord Resident;
            public CivilianSettlementState Settlement;
            public string AreaId;
            public string FoodDefName;
            public int CountBefore;
        }

        private static readonly ConditionalWeakTable<Map, MapCache> caches = new ConditionalWeakTable<Map, MapCache>();

        public static VillageFoodSupplyDef ConfigurationFor(string villageId) =>
            string.IsNullOrWhiteSpace(villageId) ? null
                : DefDatabase<VillageFoodSupplyDef>.AllDefsListForReading
                    .FirstOrDefault(definition => definition != null && definition.villageId == villageId);

        public static List<IntVec3> GetSupplyCells(Map map, VillageFoodSupplyDef definition)
        {
            if (map == null || definition == null || map.Disposed) return new List<IntVec3>();
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (layouts == null) return new List<IntVec3>();
            var cells = new HashSet<IntVec3>();
            foreach (string markerId in definition.foodSupplyMarkerIds ?? new List<string>())
            {
                EasternZhouBattleMarker marker = layouts.GetMarkerById(map, markerId);
                if (marker == null || marker.Type != "VillageFoodSupplyArea" || marker.Shape != "Zone") continue;
                foreach (IntVec3 cell in layouts.GetZoneCells(map, markerId))
                    if (cell.InBounds(map)) cells.Add(cell);
            }
            return cells.OrderBy(cell => cell.z).ThenBy(cell => cell.x).ToList();
        }

        private static bool IsInsideConfiguredSupplyArea(Map map, Thing thing, VillageFoodSupplyDef definition)
        {
            if (map == null || thing == null || !thing.Spawned || thing.Map != map) return false;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            foreach (string markerId in definition.foodSupplyMarkerIds ?? new List<string>())
            {
                EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
                if (marker?.Type == "VillageFoodSupplyArea" && marker.Shape == "Zone"
                    && layouts.IsCellInMarkerZone(map, markerId, thing.Position)
                    && !HistoricalBanquetService.IsReservedBanquetFoodArea(map, thing.Position)) return true;
            }
            return false;
        }

        public static Job TryCreateIngestJob(Pawn pawn, CivilianResidentRecord resident)
        {
            VillageFoodSupplyDef definition = resident == null ? null : ConfigurationFor(resident.SettlementId);
            return TryCreateIngestJob(pawn, resident, definition?.foodSearchThresholdPercent ?? 30);
        }

        public static Job TryCreateIngestJob(Pawn pawn, CivilianResidentRecord resident, int thresholdPercent)
        {
            if (pawn?.Map == null || pawn.needs?.food == null || resident == null
                || HistoricalCinematicManager.IsControlled(pawn)) return null;
            VillageFoodSupplyDef definition = ConfigurationFor(resident.SettlementId);
            if (definition == null) return null;
            if (pawn.needs.food.CurLevelPercentage > Math.Max(0, Math.Min(100, thresholdPercent)) / 100f) return null;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now < resident.NextAllowedFoodSearchTick) return null;
            VillageCache cache = EnsureCache(pawn.Map, resident.SettlementId, definition, now);
            if (cache.AreaIds.Count == 0 || cache.Candidates.Count == 0)
            {
                SetFailedCooldown(resident, definition, now);
                return null;
            }

            Thing food = cache.Candidates
                .Where(item => IsAuthorizedNow(pawn.Map, item, definition, out _)
                    && IsAllowedFood(pawn, item, definition)
                    && (!definition.respectForbiddenFood || !IsForbiddenByPlayerOrPawn(item, pawn))
                    && pawn.CanReserveAndReach(item, PathEndMode.Touch, Danger.Some))
                .OrderByDescending(item => FoodRank(item))
                .ThenBy(item => item.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault();
            if (food == null)
            {
                SetFailedCooldown(resident, definition, now);
                return null;
            }

            if (!IsAuthorizedNow(pawn.Map, food, definition, out string areaId))
            {
                SetFailedCooldown(resident, definition, now);
                return null;
            }
            resident.AuthorizedFoodThingId = food.thingIDNumber;
            resident.AuthorizedFoodAreaId = areaId;
            resident.NextAllowedFoodSearchTick = 0;
            Job job = JobMaker.MakeJob(JobDefOf.Ingest, food);
            job.count = Math.Max(1, FoodUtility.WillIngestStackCountOf(pawn, food.def,
                FoodUtility.NutritionForEater(pawn, food)));
            job.playerForced = false;
            return job;
        }

        public static void ClearStaleClaim(Pawn pawn, CivilianResidentRecord resident)
        {
            if (resident == null || resident.AuthorizedFoodThingId < 0) return;
            if (pawn?.CurJob?.def == JobDefOf.Ingest) return;
            resident.AuthorizedFoodThingId = -1;
            resident.AuthorizedFoodAreaId = null;
        }

        public static void SuspendForHistoricalControl(Pawn pawn, CivilianResidentRecord resident)
        {
            if (pawn == null || resident == null || pawn.CurJob?.def != JobDefOf.Ingest
                || !HistoricalCinematicManager.IsControlled(pawn)) return;
            pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            resident.AuthorizedFoodThingId = -1;
            resident.AuthorizedFoodAreaId = null;
        }

        public static void ClearClaimForHistoricalBanquet(Pawn pawn)
        {
            if (pawn == null || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return;
            if (pawn.CurJob?.def == JobDefOf.Ingest) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            resident.AuthorizedFoodThingId = -1;
            resident.AuthorizedFoodAreaId = null;
            resident.NextAllowedFoodSearchTick = 0;
        }

        internal static bool IsAuthorizedIngest(Pawn pawn, Thing food, out IngestState state)
        {
            state = null;
            if (pawn?.Map == null || food == null || pawn.CurJob?.def != JobDefOf.Ingest
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                || resident.AuthorizedFoodThingId < 0) return false;
            VillageFoodSupplyDef definition = ConfigurationFor(resident.SettlementId);
            if (definition == null || HistoricalCinematicManager.IsControlled(pawn)
                || !IsAllowedFood(pawn, food, definition)) return false;
            if (food.Spawned)
            {
                if (food.Map != pawn.Map || !IsAuthorizedNow(pawn.Map, food, definition, out string currentArea)
                    || !string.Equals(currentArea, resident.AuthorizedFoodAreaId, StringComparison.Ordinal)
                    || definition.respectForbiddenFood && IsForbiddenByPlayerOrPawn(food, pawn)) return false;
            }
            else if (pawn.carryTracker?.CarriedThing != food && food.ParentHolder != pawn.carryTracker)
                return false;
            state = new IngestState
            {
                Eater = pawn,
                Resident = resident,
                Settlement = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                    ?.GetBySettlementId(resident.SettlementId),
                AreaId = resident.AuthorizedFoodAreaId,
                FoodDefName = food.def.defName,
                CountBefore = Math.Max(0, food.stackCount)
            };
            return state.Settlement != null;
        }

        internal static void RecordConsumption(IngestState state, Thing food, float nutritionConsumed)
        {
            if (state?.Settlement == null || nutritionConsumed <= 0f || food == null) return;
            if (ConfigurationFor(state.Resident.SettlementId)?.trackFoodConsumption != true) return;
            int countAfter = food.Destroyed ? 0 : Math.Max(0, food.stackCount);
            int consumedUnits = Math.Max(0, state.CountBefore - countAfter);
            if (consumedUnits <= 0) return;
            VillageMealService.OnRealFoodConsumed(state.Eater, state.Resident, state.FoodDefName,
                consumedUnits, nutritionConsumed);
            VillageFoodConsumptionStats stats = state.Settlement.FoodConsumption
                ?? (state.Settlement.FoodConsumption = new VillageFoodConsumptionStats());
            stats.TotalFoodConsumptionEvents++;
            stats.TotalNutritionConsumed += nutritionConsumed;
            stats.LastFoodConsumptionTick = Find.TickManager?.TicksGame ?? 0;
            state.Resident.LastFoodConsumptionTick = stats.LastFoodConsumptionTick;
            VillageFoodConsumedDefCount entry = stats.ConsumedFoodUnitsByDef
                .FirstOrDefault(item => item != null && item.DefName == state.FoodDefName);
            if (entry == null)
            {
                entry = new VillageFoodConsumedDefCount { DefName = state.FoodDefName };
                stats.ConsumedFoodUnitsByDef.Add(entry);
            }
            entry.Units += consumedUnits;
            if (!stats.UniqueVillagersFed.Contains(state.Resident.ResidentId))
                stats.UniqueVillagersFed.Add(state.Resident.ResidentId);
            try
            {
                FoodConsumed?.Invoke(new HistoricalFoodConsumptionRecord
                {
                    PawnId = state.Eater?.thingIDNumber ?? -1,
                    ResidentId = state.Resident.ResidentId,
                    VillageId = state.Resident.SettlementId,
                    FoodDefName = state.FoodDefName,
                    ConsumedUnitCount = consumedUnits,
                    NutritionConsumed = nutritionConsumed,
                    SourceAreaId = state.AreaId,
                    ConsumptionContext = activeConsumptionContext,
                    HistoricalEventInstanceId = activeHistoricalEventInstanceId,
                    ConsumedTick = stats.LastFoodConsumptionTick
                });
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory][VillageFood] Food-consumption listener failed: " + exception.GetBaseException().Message);
            }
            Map map = state.Eater?.Map;
            if (map != null && caches.GetOrCreateValue(map).Villages.TryGetValue(state.Resident.SettlementId, out VillageCache cache))
                cache.Dirty = true;
        }

        public static string Describe(Map map, string villageId)
        {
            VillageFoodSupplyDef definition = ConfigurationFor(villageId);
            if (map == null || definition == null)
                return "当前没有配置村民食物供应区。\n村民依靠自备干粮正常生活。\n\n"
                    + VillageFuelMaintenanceService.Describe(map, villageId) + "\n\n"
                    + VillageMaintenanceService.Describe(map, villageId) + "\n\n" + SocialIsolationNote;
            VillageCache cache = EnsureCache(map, villageId, definition, Find.TickManager?.TicksGame ?? 0);
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetBySettlementId(villageId);
            VillageFoodConsumptionStats stats = state?.FoodConsumption;
            if (cache.AreaIds.Count == 0)
                return "当前地图没有有效的村民食物供应区。\n无供应食物时，居民会使用不会生成物品的自备简餐。\n傍晚18:00—21:00安排集体用餐，夜间仅在饥饿较明显时进食。\n\n"
                    + VillageFuelMaintenanceService.Describe(map, villageId) + "\n\n"
                    + VillageMaintenanceService.Describe(map, villageId) + "\n\n" + SocialIsolationNote;
            return "当前可用食物单位：" + cache.AvailableUnits
                + "\n当前可用营养值：" + cache.AvailableNutrition.ToString("0.0")
                + "\n需要进食的村民：" + cache.HungryResidents
                + "\n正在进食的村民：" + cache.EatingResidents
                + "\n累计进食：" + (stats?.TotalFoodConsumptionEvents ?? 0L) + " 次 · 营养 "
                    + (stats?.TotalNutritionConsumed ?? 0f).ToString("0.0") + " · 村民 " + (stats?.UniqueVillagersFed?.Count ?? 0)
                + "\n累计消耗：" + (stats?.ConsumedFoodUnitsByDef == null || stats.ConsumedFoodUnitsByDef.Count == 0
                    ? "暂无记录"
                    : string.Join("、", stats.ConsumedFoodUnitsByDef.Where(item => item != null && item.Units > 0)
                        .OrderByDescending(item => item.Units).Take(3).Select(item =>
                            (DefDatabase<ThingDef>.GetNamedSilentFail(item.DefName)?.LabelCap.ToString() ?? item.DefName) + " " + item.Units)))
                + (cache.AvailableUnits == 0 ? "\n当前没有额外食物供应。居民可使用不会生成物品的自备简餐，傍晚安排集体用餐。" : string.Empty)
                + "\n\n" + VillageFuelMaintenanceService.Describe(map, villageId)
                + "\n\n" + VillageMaintenanceService.Describe(map, villageId)
                + "\n\n" + SocialIsolationNote;
        }

        private const string SocialIsolationNote = "当地居民会自行生活并使用村庄设施。殖民者可以改善他们的生活条件，但不参与居民的日常社交。";

        public static List<IntVec3> GetLocatedCells(Map map, string villageId)
        {
            VillageFoodSupplyDef definition = ConfigurationFor(villageId);
            if (map == null || definition == null) return new List<IntVec3>();
            VillageCache cache = EnsureCache(map, villageId, definition, Find.TickManager?.TicksGame ?? 0);
            return cache.CellIndices.Select(map.cellIndices.IndexToCell).ToList();
        }

        public static void DrawOverlay(Map map, string villageId)
        {
            if (map == null || VillageConstructionService.VillageOverlayVisible == false) return;
            List<IntVec3> cells = GetLocatedCells(map, villageId);
            if (cells.Count > 0) GenDraw.DrawFieldEdges(cells, new Color(0.24f, 0.76f, 0.75f, 0.82f), null, null, 1);
        }

        private static VillageCache EnsureCache(Map map, string villageId, VillageFoodSupplyDef definition, int now)
        {
            MapCache mapCache = caches.GetOrCreateValue(map);
            if (!mapCache.Villages.TryGetValue(villageId, out VillageCache villageCache))
                mapCache.Villages[villageId] = villageCache = new VillageCache();
            if (!villageCache.Dirty && now < villageCache.RefreshAt) return villageCache;
            villageCache.AreaIds.Clear();
            villageCache.CellIndices.Clear();
            villageCache.Candidates.Clear();
            villageCache.AvailableNutrition = 0f;
            villageCache.AvailableUnits = 0;
            List<IntVec3> cells = GetSupplyCells(map, definition);
            foreach (string markerId in definition.foodSupplyMarkerIds ?? new List<string>())
            {
                EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
                if (marker?.Type == "VillageFoodSupplyArea" && marker.Shape == "Zone") villageCache.AreaIds.Add(markerId);
            }
            foreach (IntVec3 cell in cells)
                villageCache.CellIndices.Add(map.cellIndices.CellToIndex(cell));
            // A low-frequency shared lister scan also finds vanilla shelf contents that are
            // not consistently exposed through each cell's ThingGrid collection.
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver))
            {
                if (thing == null || thing.Destroyed || !thing.Spawned || !IsPotentialFood(thing, definition)
                    || !IsInsideConfiguredSupplyArea(map, thing, definition)) continue;
                villageCache.Candidates.Add(thing);
            }
            List<Pawn> villagePawns = map.mapPawns.AllPawnsSpawned.Where(pawn =>
                CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                && resident.SettlementId == villageId).ToList();
            foreach (Thing thing in villageCache.Candidates.ToList())
            {
                if (definition.respectForbiddenFood && villagePawns.Count > 0
                    && !villagePawns.Any(pawn => IsAllowedFood(pawn, thing, definition)
                        && !IsForbiddenByPlayerOrPawn(thing, pawn)))
                {
                    villageCache.Candidates.Remove(thing);
                    continue;
                }
                float unitNutrition = thing.def.GetStatValueAbstract(StatDefOf.Nutrition);
                villageCache.AvailableNutrition += Math.Max(0f, unitNutrition) * Math.Max(0, thing.stackCount);
                villageCache.AvailableUnits += Math.Max(0, thing.stackCount);
            }
            villageCache.HungryResidents = villagePawns.Count(pawn =>
                pawn.needs?.food?.CurLevelPercentage <= definition.foodSearchThresholdPercent / 100f);
            villageCache.EatingResidents = villagePawns.Count(pawn => pawn.CurJob?.def == JobDefOf.Ingest);
            villageCache.RefreshAt = now + Math.Max(60, definition.cacheRefreshIntervalTicks);
            villageCache.Dirty = false;
            return villageCache;
        }

        private static bool IsPotentialFood(Thing thing, VillageFoodSupplyDef definition)
        {
            if (thing?.def?.IsNutritionGivingIngestible != true || thing.def.IsDrug
                || thing.def.ingestible == null || thing.stackCount <= 0) return false;
            if (thing.TryGetComp<CompRottable>()?.Stage != null && thing.TryGetComp<CompRottable>().Stage != RotStage.Fresh) return false;
            if ((definition.disallowedFoodDefs ?? new List<string>()).Contains(thing.def.defName)) return false;
            if (thing.def.thingCategories?.Any(category => (definition.disallowedFoodCategories ?? new List<string>()).Contains(category.defName)) == true)
                return false;
            if ((definition.allowedFoodDefs ?? new List<string>()).Contains(thing.def.defName)
                || thing.def.thingCategories?.Any(category => (definition.allowedFoodCategories ?? new List<string>()).Contains(category.defName)) == true)
                return true;
            if (thing is Corpse && !definition.allowCorpseFood) return false;
            if ((thing.def.ingestible.foodType & FoodTypeFlags.Liquor) != 0) return false;
            if (!definition.allowAnimalFeed && (thing.def.ingestible.foodType & FoodTypeFlags.Kibble) != 0) return false;
            if (thing.def.IsMeat && !definition.allowRawMeat) return false;
            if (!thing.def.IsMeat && (thing.def.ingestible.foodType & FoodTypeFlags.Plant) != 0
                && (thing.def.ingestible.foodType & FoodTypeFlags.Meal) == 0 && !definition.allowRawPlantFood) return false;
            return true;
        }

        private static bool IsAllowedFood(Pawn pawn, Thing food, VillageFoodSupplyDef definition)
        {
            if (!IsPotentialFood(food, definition)) return false;
            try { return FoodUtility.WillEat(pawn, food, pawn, false, false); }
            catch { return false; }
        }

        private static bool IsForbiddenByPlayerOrPawn(Thing food, Pawn pawn) =>
            food == null || food.IsForbidden(Faction.OfPlayer) || pawn != null && food.IsForbidden(pawn);

        private static int FoodRank(Thing food)
        {
            if (food?.def?.ingestible == null) return 0;
            // FoodPreferability is ordered from raw/simple through fine and lavish meals.
            // Using its actual enum value avoids label matching and keeps DLC food compatible.
            return (int)food.def.ingestible.preferability;
        }

        private static bool IsAuthorizedNow(Map map, Thing thing, VillageFoodSupplyDef definition, out string areaId)
        {
            areaId = null;
            if (map == null || thing == null || !thing.Spawned || thing.Map != map || definition == null) return false;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            foreach (string markerId in definition.foodSupplyMarkerIds ?? new List<string>())
            {
                EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
                if (marker?.Type == "VillageFoodSupplyArea" && marker.Shape == "Zone"
                    && layouts.IsCellInMarkerZone(map, markerId, thing.Position)
                    && !HistoricalBanquetService.IsReservedBanquetFoodArea(map, thing.Position))
                {
                    areaId = markerId;
                    return true;
                }
            }
            return false;
        }

        private static void SetFailedCooldown(CivilianResidentRecord resident, VillageFoodSupplyDef definition, int now)
        {
            uint seed = unchecked((uint)(resident.AppearanceSeed * 397 ^ now ^ (resident.ResidentId?.GetHashCode() ?? 0)));
            var random = new System.Random((int)seed);
            resident.NextAllowedFoodSearchTick = now + definition.failedSearchCooldownTicks
                + random.Next(0, Math.Max(1, definition.searchCooldownJitterTicks + 1));
        }

        internal static void RecordIngested(Pawn pawn, Thing food, float nutrition, int countBefore)
        {
            if (!IsAuthorizedIngest(pawn, food, out IngestState state)) return;
            state.CountBefore = countBefore;
            RecordConsumption(state, food, nutrition);
            MapCache mapCache = caches.GetOrCreateValue(pawn.Map);
            if (mapCache.Villages.TryGetValue(state.Resident.SettlementId, out VillageCache cache)) cache.Dirty = true;
        }

        internal static bool TryBeginIngest(Thing food, Pawn ingester, float nutritionWanted,
            out IngestState state, out int countBefore)
        {
            countBefore = food?.stackCount ?? 0;
            return IsAuthorizedIngest(ingester, food, out state);
        }

        internal static bool HasActiveFoodClaim(Pawn pawn) =>
            CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
            && resident.AuthorizedFoodThingId >= 0 && pawn?.CurJob?.def == JobDefOf.Ingest;

        internal static bool CanPickUpClaimedFood(Pawn pawn, Thing food)
        {
            if (!HasActiveFoodClaim(pawn) || food == null
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return true;
            if (food.thingIDNumber != resident.AuthorizedFoodThingId && pawn.CurJob.targetA.Thing != food) return false;
            VillageFoodSupplyDef definition = ConfigurationFor(resident.SettlementId);
            return definition != null && IsAllowedFood(pawn, food, definition)
                && IsAuthorizedNow(pawn.Map, food, definition, out string areaId)
                && string.Equals(areaId, resident.AuthorizedFoodAreaId, StringComparison.Ordinal)
                && (!definition.respectForbiddenFood || !IsForbiddenByPlayerOrPawn(food, pawn));
        }

        internal static void CompleteIngest(IngestState state, Thing food, float nutritionConsumed)
        {
            if (state == null) return;
            RecordConsumption(state, food, nutritionConsumed);
        }

        internal static void FailedAuthorizedIngest(Pawn ingester)
        {
            if (ingester != null && CivilianResidentIdentity.TryGetResidentRecord(ingester, out CivilianResidentRecord resident))
            {
                resident.AuthorizedFoodThingId = -1;
                resident.AuthorizedFoodAreaId = null;
            }
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.Ingested), new Type[] { typeof(Pawn), typeof(float) })]
    internal static class VillageFoodConsumptionPatch
    {
        private static bool Prefix(Thing __instance, Pawn ingester, float nutritionWanted,
            ref VillageFoodSupplyService.IngestState __state, ref float __result)
        {
            if (!VillageFoodSupplyService.HasActiveFoodClaim(ingester)) return true;
            if (!VillageFoodSupplyService.TryBeginIngest(__instance, ingester, nutritionWanted,
                out __state, out _))
            {
                VillageFoodSupplyService.FailedAuthorizedIngest(ingester);
                if (ingester?.jobs?.curJob != null) ingester.jobs.EndCurrentJob(JobCondition.InterruptForced);
                __result = 0f;
                return false;
            }
            return true;
        }

        private static void Postfix(Thing __instance, float __result, VillageFoodSupplyService.IngestState __state)
        {
            if (__state != null) VillageFoodSupplyService.CompleteIngest(__state, __instance, __result);
        }
    }

    [HarmonyPatch(typeof(Pawn_CarryTracker), nameof(Pawn_CarryTracker.TryStartCarry), new Type[] { typeof(Thing) })]
    internal static class VillageFoodPickupPatch
    {
        private static bool Prefix(Pawn ___pawn, Thing item, ref bool __result)
        {
            Pawn pawn = ___pawn;
            if (!VillageFoodSupplyService.HasActiveFoodClaim(pawn) || VillageFoodSupplyService.CanPickUpClaimedFood(pawn, item)) return true;
            VillageFoodSupplyService.FailedAuthorizedIngest(pawn);
            if (pawn.jobs?.curJob != null) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_CarryTracker), nameof(Pawn_CarryTracker.TryStartCarry),
        new Type[] { typeof(Thing), typeof(int), typeof(bool) })]
    internal static class VillageFoodStackPickupPatch
    {
        private static bool Prefix(Pawn ___pawn, Thing item, ref int __result)
        {
            Pawn pawn = ___pawn;
            if (!VillageFoodSupplyService.HasActiveFoodClaim(pawn) || VillageFoodSupplyService.CanPickUpClaimedFood(pawn, item)) return true;
            VillageFoodSupplyService.FailedAuthorizedIngest(pawn);
            if (pawn.jobs?.curJob != null) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            __result = 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(Toils_Ingest), "TryFindAdjacentIngestionPlaceSpot")]
    internal static class VillageFoodEatingLocationPatch
    {
        private static void Postfix(Pawn __2, ref IntVec3 __3, ref bool __result)
        {
            if (HistoricalBanquetService.TryGetDiningCell(__2, out IntVec3 banquetCell))
            {
                __3 = banquetCell;
                __result = true;
                return;
            }
            if (VillageMealService.IsActiveMealSession(__2)
                && VillageMealService.TryFindDiningCell(__2, out IntVec3 diningCell))
            {
                if (__2.Reserve(diningCell, __2.CurJob, 1, -1, null, false))
                {
                    __3 = diningCell;
                    __result = true;
                    return;
                }
            }
            if (!VillageFoodSupplyService.HasActiveFoodClaim(__2) || !__result) return;
            if (!__3.InBounds(__2.Map) || !CivilianResidentIdentity.IsInsideOwnSettlement(__2, __3))
            {
                __result = false;
                __3 = IntVec3.Invalid;
            }
        }
    }
}
