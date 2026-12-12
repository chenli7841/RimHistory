using System;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public sealed class SettlementDistributionPreview
    {
        public TileHabitabilityResult Habitability;
        public float ElapsedYears;
        public float Probability;
        public float Threshold;
        public bool WouldHaveSettlement;
        public string SettlementDefName;
        public string PersistentSettlementDefName;
        public SettlementGenerationDecision PersistentDecision;
        public SettlementFoundingTimeResult FoundingTime;
    }

    public static class SettlementTypeSelector
    {
        public static CivilianSettlementDef Select(SettlementHabitatDef habitat, World world, int tileId,
            int distributionVersion = 1)
        {
            if (habitat == null || world == null || tileId < 0) return null;
            CivilianSettlementDef small = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Small");
            CivilianSettlementDef normal = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal");
            CivilianSettlementDef large = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Large");
            CivilianSettlementDef[] defs = { small, normal, large };
            float total = defs.Where(def => def != null).Sum(def => habitat.WeightFor(def.defName));
            if (total <= 0f)
            {
                SettlementLog.Error("No usable settlement size weights for habitat '" + habitat.defName + "'.");
                return null;
            }
            uint seed = unchecked((uint)SettlementSeedUtility.CreateSeed(world, tileId,
                SettlementSeedUtility.SettlementTypeSalt, distributionVersion));
            double draw = seed / 4294967296.0 * total;
            foreach (CivilianSettlementDef def in defs)
            {
                if (def == null) continue;
                draw -= habitat.WeightFor(def.defName);
                if (draw < 0d) return def;
            }
            return defs.LastOrDefault(def => def != null && habitat.WeightFor(def.defName) > 0f);
        }
    }

    public static class SettlementDistributionService
    {
        public const int CurrentDistributionVersion = 1;
        public const int CurrentLayoutGenerationVersion = 1;

        public static SettlementDistributionPreview Preview(int tileId, float elapsedYears)
        {
            TileHabitabilityResult result = TileHabitabilityService.EvaluateHabitability(tileId);
            float probability = SettlementProbabilityService.GetSettlementProbability(result, elapsedYears);
            float threshold = SettlementProbabilityService.GetSettlementThreshold(tileId);
            bool wouldExist = result.IsEligible && probability > threshold;
            SettlementHabitatDef habitat = TileHabitatClassifier.Get(result.HabitatDefName);
            CivilianSettlementDef type = wouldExist
                ? SettlementTypeSelector.Select(habitat, Find.World, tileId, CurrentDistributionVersion) : null;
            WorldComponent_DynamicPopulation registry = Find.World?.GetComponent<WorldComponent_DynamicPopulation>();
            CivilianSettlementState saved = registry?.GetByTile(tileId);
            return new SettlementDistributionPreview
            {
                Habitability = result,
                ElapsedYears = elapsedYears,
                Probability = probability,
                Threshold = threshold,
                WouldHaveSettlement = wouldExist,
                SettlementDefName = type?.defName,
                PersistentSettlementDefName = saved?.SettlementDefName,
                PersistentDecision = registry?.GetDecision(tileId) ?? SettlementGenerationDecision.Undetermined,
                FoundingTime = SettlementFoundingTimeService.Calculate(tileId, result)
            };
        }

        public static SettlementGenerationDecision GetPersistentDecision(int tileId) =>
            Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetDecision(tileId)
                ?? SettlementGenerationDecision.Undetermined;

        public static bool TryCreateGenerationRequest(Map map, out SettlementGenerationRequest request) =>
            map != null && !map.IsPocketMap && map.Tile.Valid
                ? TryCreateGenerationRequest(Find.World, (int)map.Tile, map.Parent is Site,
                    HistoricalWorldIntegration.ElapsedTicks / (float)HistoricalCalendar.TicksPerYear, out request)
                : Empty(out request);

        /// <summary>
        /// Commits a tile only when called from an explicit first-map-generation flow. This method
        /// records the decision but does not alter map terrain or create any settlement content.
        /// </summary>
        public static bool TryCreateGenerationRequest(World world, int tileId, bool specialMap,
            float elapsedYears, out SettlementGenerationRequest request)
        {
            request = null;
            if (world?.grid?.Surface == null || tileId < 0 || tileId >= world.grid.TilesCount) return false;
            if (specialMap || HistoricalEventIntegration.IsReservedHistoricalTile(tileId)) return false;
            WorldComponent_DynamicPopulation registry = world.GetComponent<WorldComponent_DynamicPopulation>();
            CivilianSettlementState saved = registry?.GetByTile(tileId);
            if (saved != null)
            {
                if (saved.GenerationDecision != SettlementGenerationDecision.HasSettlement) return false;
                request = ToRequest(saved);
                return request != null;
            }
            if (!SettlementEligibilityService.IsEligibleForSettlement(world, tileId, specialMap,
                out string exclusionReason))
            {
                SettlementLog.Debug("Tile " + tileId + " not eligible: " + exclusionReason);
                registry?.RecordNoSettlement(tileId);
                return false;
            }

            TileHabitabilityResult habitability = TileHabitabilityService.EvaluateHabitability(world, tileId);
            if (!habitability.IsEligible)
            {
                registry?.RecordNoSettlement(tileId);
                SettlementLog.Debug("Tile " + tileId + " committed NoSettlement: "
                    + (habitability.ExclusionReason ?? "excluded by configuration") + ".");
                return false;
            }
            float probability = SettlementProbabilityService.GetSettlementProbability(habitability, elapsedYears);
            float threshold = SettlementProbabilityService.GetSettlementThreshold(tileId, world,
                CurrentDistributionVersion);
            if (probability <= threshold)
            {
                registry?.RecordNoSettlement(tileId);
                SettlementLog.Debug("Tile " + tileId + " committed NoSettlement at map generation. Probability="
                    + probability.ToString("0.000") + "; threshold=" + threshold.ToString("0.000") + ".");
                return false;
            }

            SettlementHabitatDef habitat = TileHabitatClassifier.Get(habitability.HabitatDefName);
            CivilianSettlementDef settlementDef = SettlementTypeSelector.Select(habitat, world, tileId,
                CurrentDistributionVersion);
            if (settlementDef == null) return false;
            SettlementFoundingTimeResult founding = SettlementFoundingTimeService.Calculate(tileId, habitability);
            bool existedAtStart = founding.Kind == SettlementFoundingTimeKind.AlreadyEligibleAtGameStart;
            float foundingYears = founding.Kind == SettlementFoundingTimeKind.EligibleAtFutureTime
                ? founding.ElapsedYears : 0f;
            float areaRatio = UnityEngine.Mathf.Clamp01(settlementDef.targetAreaRatio
                * (RimHistoryMod.CurrentSettings?.SettlementAreaMultiplier ?? 1f));
            areaRatio = Math.Min(0.95f, areaRatio);
            uint residentSeed = unchecked((uint)SettlementSeedUtility.CreateSeed(world, tileId,
                SettlementSeedUtility.ResidentSalt, CurrentDistributionVersion));
            int residentRange = settlementDef.residentCountRange.max - settlementDef.residentCountRange.min + 1;
            int residentCount = settlementDef.residentCountRange.min
                + (int)(residentSeed / 4294967296.0 * residentRange);
            int layoutSeed = SettlementSeedUtility.CreateSeed(world, tileId,
                SettlementSeedUtility.LayoutSalt, CurrentLayoutGenerationVersion);
            string settlementId = SettlementSeedUtility.CreateSettlementId(world, tileId,
                CurrentLayoutGenerationVersion);
            CivilianSettlementState state = new CivilianSettlementState
            {
                SettlementId = settlementId,
                TileId = tileId,
                SettlementDefName = settlementDef.defName,
                GenerationSeed = layoutSeed,
                GenerationVersion = CurrentLayoutGenerationVersion,
                DistributionVersion = CurrentDistributionVersion,
                LifecycleState = SettlementLifecycleState.Eligible,
                GenerationDecision = SettlementGenerationDecision.HasSettlement,
                FoundedYear = existedAtStart ? -1 : founding.HistoricalYearBce ?? HistoricalCalendar.YearBceAt(
                    (long)(elapsedYears * HistoricalCalendar.TicksPerYear)),
                ResidentCount = residentCount,
                HabitatDefName = habitability.HabitatDefName,
                HabitabilityScore = habitability.HabitabilityScore,
                SettlementThreshold = threshold,
                TargetAreaRatio = areaRatio,
                ExistedBeforeGameStart = existedAtStart,
                ElapsedYearsAtFounding = foundingYears
            };
            if (registry == null || !registry.Register(state)) return false;
            request = ToRequest(state, areaRatio);
            SettlementLog.Debug("Tile " + tileId + " committed HasSettlement. SettlementId=" + settlementId
                + "; Habitat=" + state.HabitatDefName + "; Type=" + state.SettlementDefName + ".");
            return request != null;
        }

        private static SettlementGenerationRequest ToRequest(CivilianSettlementState state, float? targetAreaRatio = null)
        {
            if (state == null || !state.HasSettlement) return null;
            CivilianSettlementDef def = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail(state.SettlementDefName);
            if (def == null)
            {
                SettlementLog.Error("Cannot reconstruct generation request; missing settlement Def '"
                    + (state.SettlementDefName ?? "<null>") + "' on Tile " + state.TileId + ".");
                return null;
            }
            return new SettlementGenerationRequest
            {
                TileId = state.TileId,
                SettlementId = state.SettlementId,
                HabitatDefName = state.HabitatDefName,
                SettlementDefName = state.SettlementDefName,
                GenerationSeed = state.GenerationSeed,
                GenerationVersion = state.GenerationVersion,
                DistributionVersion = state.DistributionVersion,
                HabitabilityScore = state.HabitabilityScore,
                TargetAreaRatio = targetAreaRatio ?? (state.TargetAreaRatio > 0f ? state.TargetAreaRatio : def.targetAreaRatio
                    * (RimHistoryMod.CurrentSettings?.SettlementAreaMultiplier ?? 1f)),
                TargetResidentCount = state.ResidentCount,
                SettlementThreshold = state.SettlementThreshold,
                ExistedBeforeGameStart = state.ExistedBeforeGameStart,
                FoundedYear = state.FoundedYear >= 0 ? state.FoundedYear : (int?)null
            };
        }

        private static bool Empty(out SettlementGenerationRequest request)
        {
            request = null;
            return false;
        }
    }
}
