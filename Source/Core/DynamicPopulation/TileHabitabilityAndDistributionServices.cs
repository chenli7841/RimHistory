using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public static class SettlementEligibilityService
    {
        public static bool IsEligibleForSettlement(int tileId, out string exclusionReason) =>
            IsEligibleForSettlement(Find.World, tileId, false, out exclusionReason);

        public static bool IsEligibleForSettlement(World world, int tileId, bool specialMap,
            out string exclusionReason)
        {
            if (!IsEligibleForSettlementBase(world, tileId, specialMap, out exclusionReason)) return false;
            if (HistoricalWorldIntegration.TryGetTileGeography(world, tileId, out SettlementTileGeography geography))
            {
                SettlementRegionalModifierDef regional = TileHabitabilityService.GetRegionalModifier(geography.HistoricalRegionId);
                if (regional?.excludeSettlementGeneration == true)
                    return Excluded("Historical region '" + regional.regionId + "' excludes settlements.", out exclusionReason);
            }
            return true;
        }

        internal static bool IsEligibleForSettlementBase(World world, int tileId, bool specialMap,
            out string exclusionReason)
        {
            exclusionReason = null;
            if (world?.grid?.Surface == null || tileId < 0 || tileId >= world.grid.TilesCount)
                return Excluded("Tile is unavailable.", out exclusionReason);
            Tile tile = world.grid.Surface.Tiles[tileId];
            if (tile == null || tile.PrimaryBiome == null)
                return Excluded("Tile has no usable biome.", out exclusionReason);
            if (specialMap) return Excluded("Special task map.", out exclusionReason);
            if (tile.WaterCovered) return Excluded("Tile is completely covered by water.", out exclusionReason);
            if (tile.hilliness == Hilliness.Impassable) return Excluded("Impassable hilliness.", out exclusionReason);
            if (DefDatabase<SettlementHabitabilityModifierDef>.AllDefsListForReading.Any(rule =>
                rule != null && rule.excludesSettlement && rule.modifierKind == "Biome"
                && string.Equals(rule.targetDefName, tile.PrimaryBiome.defName, StringComparison.Ordinal)))
                return Excluded("Biome is configured to exclude settlements.", out exclusionReason);
            if (!HistoricalEventIntegration.CanGenerateCivilianSettlement(tileId))
                return Excluded("Tile is reserved for a historical event or settlements are disabled.", out exclusionReason);

            if (world.worldObjects?.AllWorldObjects != null)
            {
                foreach (WorldObject worldObject in world.worldObjects.AllWorldObjects)
                {
                    if (worldObject == null || !worldObject.Tile.Valid || (int)worldObject.Tile != tileId) continue;
                    if (worldObject is Settlement && worldObject.Faction != null && !worldObject.Faction.IsPlayer)
                        return Excluded("Tile contains an existing faction settlement.", out exclusionReason);
                    if (IsHistoricalCityMarker(worldObject))
                        return Excluded("Tile contains a configured historical city or town.", out exclusionReason);
                }
            }
            return true;
        }

        public static bool IsEligibleForSettlement(Map map, out string exclusionReason) =>
            map != null && !map.IsPocketMap && map.Tile.Valid
                ? IsEligibleForSettlement(Find.World, (int)map.Tile, map.Parent is Site, out exclusionReason)
                : Excluded("Map is not a regular world-tile map.", out exclusionReason);

        private static bool IsHistoricalCityMarker(WorldObject worldObject)
        {
            if (!(worldObject is EasternZhouMapMarker)) return false;
            string defName = worldObject.def?.defName ?? string.Empty;
            return defName == "HR_MapMarker_City" || defName == "HR_MapMarker_Town"
                || defName.StartsWith("HR_HistoricalLandmark_", StringComparison.Ordinal);
        }

        private static bool Excluded(string reason, out string exclusionReason)
        {
            exclusionReason = reason;
            return false;
        }
    }

    public static class TileHabitabilityService
    {
        public const float BaseHabitability = 40f;
        private static readonly HashSet<string> loggedUnknownBiomes = new HashSet<string>(StringComparer.Ordinal);

        public static TileHabitabilityResult EvaluateHabitability(int tileId) =>
            EvaluateHabitability(Find.World, tileId);

        public static TileHabitabilityResult EvaluateHabitability(World world, int tileId)
        {
            SettlementDistributionParametersDef parameters = SettlementDistributionConfig.Parameters;
            TileHabitabilityResult result = new TileHabitabilityResult { TileId = tileId, BaseScore = BaseHabitability };
            if (parameters != null) result.BaseScore = parameters.baseHabitability;
            if (!HistoricalWorldIntegration.TryGetTileGeography(world, tileId, out SettlementTileGeography geography))
            {
                result.ExclusionReason = "Tile geography is unavailable.";
                return result;
            }
            result.Geography = geography;
            result.IsEligible = SettlementEligibilityService.IsEligibleForSettlementBase(world, tileId,
                false, out string exclusionReason);
            result.ExclusionReason = exclusionReason;

            List<SettlementHabitabilityModifierDef> rules = DefDatabase<SettlementHabitabilityModifierDef>
                .AllDefsListForReading;
            result.BiomeModifier = SumCategory(rules, "Biome", geography.BiomeDefName);
            result.HillinessModifier = SumCategory(rules, "Hilliness", geography.Hilliness.ToString());
            result.WaterModifier = EvaluateWaterModifier(rules, geography);
            result.FeatureModifier = SumGroupedCategory(rules, "Feature", geography.FeatureDefName);
            result.LandmarkModifier = SumGroupedCategory(rules, "Landmark", geography.LandmarkDefName);
            result.MutatorModifier = SumGroupedMutators(rules, geography.MutatorDefNames);

            SettlementRegionalModifierDef regional = GetRegionalModifier(geography.HistoricalRegionId);
            if (regional != null)
            {
                result.RegionalModifier = regional.habitabilityOffset;
                result.RegionalProbabilityMultiplier = regional.probabilityMultiplier;
                result.RegionalExclusion = regional.excludeSettlementGeneration;
                if (regional.excludeSettlementGeneration)
                {
                    result.IsEligible = false;
                    result.ExclusionReason = "Historical region '" + regional.regionId + "' excludes settlements.";
                }
            }

            result.HabitatDefName = TileHabitatClassifier.Classify(geography, regional);
            SettlementHabitatDef habitat = TileHabitatClassifier.Get(result.HabitatDefName);
            if (parameters != null) result.WaterModifier = Math.Min(result.WaterModifier, parameters.maximumWaterModifier);

            float score = result.BaseScore + result.BiomeModifier + result.HillinessModifier
                + result.WaterModifier + result.FeatureModifier + result.LandmarkModifier
                + result.MutatorModifier + result.RegionalModifier;
            result.HabitabilityScore = UnityEngine.Mathf.Clamp(score, 0f, 100f);
            if (!string.IsNullOrEmpty(geography.BiomeDefName)
                && !rules.Any(rule => rule != null && rule.modifierKind == "Biome"
                    && rule.targetDefName == geography.BiomeDefName)
                && loggedUnknownBiomes.Add(geography.BiomeDefName))
                SettlementLog.Debug("No biome habitability modifier configured for '" + geography.BiomeDefName + "'.");
            return result;
        }

        public static void ClearRuntimeCaches() => loggedUnknownBiomes.Clear();

        private static float SumCategory(List<SettlementHabitabilityModifierDef> rules, string kind, string target) =>
            rules.Where(rule => rule != null && !rule.excludesSettlement && rule.modifierKind == kind
                && string.Equals(rule.targetDefName, target, StringComparison.Ordinal))
                .Sum(rule => rule.modifier);

        private static float EvaluateWaterModifier(List<SettlementHabitabilityModifierDef> rules,
            SettlementTileGeography geography)
        {
            float best = 0f;
            if (geography.HasRiver == true)
                foreach (string riverDefName in geography.RiverDefNames ?? Array.Empty<string>())
                    best = Math.Max(best, MatchingValue(rules, "River", riverDefName));
            if (geography.IsCoastal) best = Math.Max(best, MatchingValue(rules, "Coast", "Coastal"));
            return best;
        }

        private static float MatchingValue(List<SettlementHabitabilityModifierDef> rules, string kind, string target) =>
            rules.Where(rule => rule != null && !rule.excludesSettlement && rule.modifierKind == kind
                && string.Equals(rule.targetDefName, target, StringComparison.Ordinal))
                .Select(rule => rule.modifier).DefaultIfEmpty(0f).Max();

        private static float SumGroupedCategory(List<SettlementHabitabilityModifierDef> rules, string kind, string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return 0f;
            return rules.Where(rule => rule != null && !rule.excludesSettlement && rule.modifierKind == kind
                    && string.Equals(rule.targetDefName, target, StringComparison.Ordinal))
                .GroupBy(rule => string.IsNullOrWhiteSpace(rule.stackingGroup) ? rule.defName : rule.stackingGroup,
                    StringComparer.Ordinal)
                .Sum(group => group.Max(rule => rule.modifier));
        }

        private static float SumGroupedMutators(List<SettlementHabitabilityModifierDef> rules,
            IReadOnlyList<string> mutators)
        {
            if (mutators == null || mutators.Count == 0) return 0f;
            return mutators.SelectMany(name => rules.Where(rule => rule != null && !rule.excludesSettlement
                    && rule.modifierKind == "Mutator" && rule.targetDefName == name))
                .GroupBy(rule => string.IsNullOrWhiteSpace(rule.stackingGroup) ? rule.defName : rule.stackingGroup,
                    StringComparer.Ordinal)
                .Sum(group => group.Max(rule => rule.modifier));
        }

        internal static SettlementRegionalModifierDef GetRegionalModifier(string regionId)
        {
            if (string.IsNullOrWhiteSpace(regionId)
                || RimHistoryMod.CurrentSettings?.EnableRegionalSettlementModifiers == false) return null;
            return DefDatabase<SettlementRegionalModifierDef>.AllDefsListForReading
                .Where(def => def != null && string.Equals(def.regionId, regionId, StringComparison.Ordinal))
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
        }
    }

    public static class TileHabitatClassifier
    {
        private const string DefaultHabitat = "HRW_Habitat_HarshWilderness";

        public static string Classify(SettlementTileGeography geography,
            SettlementRegionalModifierDef regionalModifier = null)
        {
            if (!string.IsNullOrWhiteSpace(regionalModifier?.habitatOverride)
                && DefDatabase<SettlementHabitatDef>.GetNamedSilentFail(regionalModifier.habitatOverride) != null)
                return regionalModifier.habitatOverride;
            SettlementHabitatDef selected = DefDatabase<SettlementHabitatDef>.AllDefsListForReading
                .Where(def => def != null && !def.fallback && def.Matches(geography))
                .OrderByDescending(def => def.classifierPriority)
                .ThenBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (selected != null) return selected.defName;

            if (geography?.HasRiver == true) return "HRW_Habitat_Riverside";
            if (geography?.IsLake == true) return "HRW_Habitat_Lakeside";
            if (geography?.Hilliness == Hilliness.Mountainous) return "HRW_Habitat_DeepMountainForest";
            return DefaultHabitat;
        }

        public static SettlementHabitatDef Get(string habitatDefName) =>
            DefDatabase<SettlementHabitatDef>.GetNamedSilentFail(habitatDefName);
    }

    public static class SettlementProbabilityService
    {
        public static float GetSettlementThreshold(int tileId, World world = null, int distributionVersion = 1)
        {
            world = world ?? Find.World;
            uint value = unchecked((uint)SettlementSeedUtility.CreateSeed(world, tileId,
                SettlementSeedUtility.ExistenceSalt, distributionVersion));
            return (float)Math.Min(value / 4294967296.0, 0.9999999403953552);
        }

        public static float GetSettlementProbability(int tileId, float elapsedYears) =>
            GetSettlementProbability(TileHabitabilityService.EvaluateHabitability(tileId), elapsedYears);

        public static float GetSettlementProbability(TileHabitabilityResult result, float elapsedYears)
        {
            if (result == null || !result.IsEligible || result.RegionalExclusion) return 0f;
            SettlementHabitatDef habitat = TileHabitatClassifier.Get(result.HabitatDefName);
            if (habitat == null) return 0f;
            float timeMultiplier = RimHistoryMod.CurrentSettings?.SettlementDistributionTimeMultiplier ?? 1f;
            float effectiveYears = Math.Max(0f, elapsedYears) * Math.Max(0f, timeMultiplier);
            float habitatProbability = habitat.BaseProbability(effectiveYears);
            float habitabilityMultiplier = SettlementDistributionConfig.HabitabilityMultiplier(
                result.HabitabilityScore, habitat.referenceHabitability);
            float globalMultiplier = RimHistoryMod.CurrentSettings?.SettlementProbabilityMultiplier ?? 1f;
            return UnityEngine.Mathf.Clamp(habitatProbability * habitabilityMultiplier
                * result.RegionalProbabilityMultiplier * Math.Max(0f, globalMultiplier),
                0f, habitat.maximumProbability);
        }

        public static bool WouldHaveSettlement(int tileId, float elapsedYears)
        {
            TileHabitabilityResult result = TileHabitabilityService.EvaluateHabitability(tileId);
            return result.IsEligible && GetSettlementProbability(result, elapsedYears)
                > GetSettlementThreshold(tileId);
        }
    }

    public static class SettlementFoundingTimeService
    {
        public static SettlementFoundingTimeResult Calculate(int tileId, TileHabitabilityResult evaluated = null)
        {
            TileHabitabilityResult result = evaluated ?? TileHabitabilityService.EvaluateHabitability(tileId);
            SettlementFoundingTimeResult answer = new SettlementFoundingTimeResult();
            if (result == null || !result.IsEligible || result.RegionalExclusion)
            {
                answer.Kind = SettlementFoundingTimeKind.Excluded;
                return answer;
            }
            SettlementHabitatDef habitat = TileHabitatClassifier.Get(result.HabitatDefName);
            if (habitat?.settlementProbabilityCurve == null || habitat.settlementProbabilityCurve.PointsCount == 0)
            {
                answer.Kind = SettlementFoundingTimeKind.NeverEligibleUnderCurrentConfiguration;
                return answer;
            }

            float threshold = SettlementProbabilityService.GetSettlementThreshold(tileId);
            float timeMultiplier = RimHistoryMod.CurrentSettings?.SettlementDistributionTimeMultiplier ?? 1f;
            if (timeMultiplier <= 0f)
            {
                answer.Kind = CurrentProbability(result, habitat, 0f) > threshold
                    ? SettlementFoundingTimeKind.AlreadyEligibleAtGameStart
                    : SettlementFoundingTimeKind.NeverEligibleUnderCurrentConfiguration;
                return answer;
            }

            List<CurvePoint> points = habitat.settlementProbabilityCurve.Points;
            if (CurrentProbability(result, habitat, 0f) > threshold)
            {
                answer.Kind = SettlementFoundingTimeKind.AlreadyEligibleAtGameStart;
                return answer;
            }
            for (int i = 1; i < points.Count; i++)
            {
                CurvePoint left = points[i - 1];
                CurvePoint right = points[i];
                float leftProbability = CurrentProbability(result, habitat, left.x);
                float rightProbability = CurrentProbability(result, habitat, right.x);
                if (threshold < rightProbability && rightProbability > leftProbability)
                {
                    float fraction = UnityEngine.Mathf.Clamp01((threshold - leftProbability)
                        / (rightProbability - leftProbability));
                    answer.Kind = SettlementFoundingTimeKind.EligibleAtFutureTime;
                    answer.ElapsedYears = UnityEngine.Mathf.Lerp(left.x, right.x, fraction) / timeMultiplier;
                    answer.HistoricalYearBce = YearAt(answer.ElapsedYears);
                    return answer;
                }
            }
            answer.Kind = SettlementFoundingTimeKind.NeverEligibleUnderCurrentConfiguration;
            return answer;
        }

        private static float CurrentProbability(TileHabitabilityResult result, SettlementHabitatDef habitat,
            float distributionYears)
        {
            float habitabilityMultiplier = SettlementDistributionConfig.HabitabilityMultiplier(
                result.HabitabilityScore, habitat.referenceHabitability);
            float global = RimHistoryMod.CurrentSettings?.SettlementProbabilityMultiplier ?? 1f;
            return UnityEngine.Mathf.Clamp(habitat.BaseProbability(distributionYears) * habitabilityMultiplier
                * result.RegionalProbabilityMultiplier * Math.Max(0f, global), 0f, habitat.maximumProbability);
        }

        private static int YearAt(float elapsedYears)
        {
            long ticks = (long)Math.Round(elapsedYears * HistoricalCalendar.TicksPerYear);
            return HistoricalCalendar.YearBceAt(ticks);
        }
    }

    internal static class SettlementDistributionConfig
    {
        public static SettlementDistributionParametersDef Parameters =>
            DefDatabase<SettlementDistributionParametersDef>.GetNamedSilentFail("HRW_SettlementDistributionParameters");

        public static float HabitabilityMultiplier(float score, float reference)
        {
            SettlementDistributionParametersDef parameters = Parameters;
            float minimum = parameters?.minimumHabitabilityMultiplier ?? 0.5f;
            float maximum = parameters?.maximumHabitabilityMultiplier ?? 1.25f;
            return UnityEngine.Mathf.Clamp(1f + (score - reference) * 0.01f, minimum, maximum);
        }
    }
}
