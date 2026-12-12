using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public sealed class SettlementDistributionParametersDef : Def
    {
        public float baseHabitability = 40f;
        public float minimumHabitabilityMultiplier = 0.5f;
        public float maximumHabitabilityMultiplier = 1.25f;
        public float maximumWaterModifier = 30f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (float.IsNaN(baseHabitability) || float.IsInfinity(baseHabitability)
                || baseHabitability < 0f || baseHabitability > 100f)
                yield return "baseHabitability must be in 0..100.";
            if (minimumHabitabilityMultiplier < 0f || minimumHabitabilityMultiplier > maximumHabitabilityMultiplier)
                yield return "Habitability multiplier bounds are invalid.";
            if (float.IsNaN(minimumHabitabilityMultiplier) || float.IsInfinity(minimumHabitabilityMultiplier)
                || float.IsNaN(maximumHabitabilityMultiplier) || float.IsInfinity(maximumHabitabilityMultiplier))
                yield return "Habitability multiplier bounds must be finite.";
            if (float.IsNaN(maximumWaterModifier) || float.IsInfinity(maximumWaterModifier)
                || maximumWaterModifier < 0f) yield return "maximumWaterModifier must be non-negative.";
        }
    }

    public sealed class SettlementHabitatDef : Def
    {
        public float referenceHabitability = 50f;
        public SimpleCurve settlementProbabilityCurve = new SimpleCurve();
        public float maximumProbability = 0.95f;
        public float smallSettlementWeight;
        public float normalSettlementWeight;
        public float largeSettlementWeight;
        public int classifierPriority;
        public List<string> matchBiomeDefNames = new List<string>();
        public List<string> matchHilliness = new List<string>();
        public List<string> matchFeatureDefNames = new List<string>();
        public List<string> matchLandmarkDefNames = new List<string>();
        public List<string> matchMutatorDefNames = new List<string>();
        public string riverRequirement = "Any";
        public string coastalRequirement = "Any";
        public string lakeRequirement = "Any";
        public string waterCoveredRequirement = "Any";
        public bool fallback;

        public float WeightFor(string settlementDefName)
        {
            if (settlementDefName == "HRW_Settlement_Small") return smallSettlementWeight;
            if (settlementDefName == "HRW_Settlement_Normal") return normalSettlementWeight;
            if (settlementDefName == "HRW_Settlement_Large") return largeSettlementWeight;
            return 0f;
        }

        public bool Matches(SettlementTileGeography geography)
        {
            if (geography == null || fallback) return false;
            if (matchBiomeDefNames != null && matchBiomeDefNames.Count > 0
                && !matchBiomeDefNames.Contains(geography.BiomeDefName, StringComparer.Ordinal)) return false;
            if (matchHilliness != null && matchHilliness.Count > 0
                && !matchHilliness.Contains(geography.Hilliness.ToString(), StringComparer.Ordinal)) return false;
            if (matchFeatureDefNames != null && matchFeatureDefNames.Count > 0
                && !matchFeatureDefNames.Contains(geography.FeatureDefName, StringComparer.Ordinal)) return false;
            if (matchLandmarkDefNames != null && matchLandmarkDefNames.Count > 0
                && !matchLandmarkDefNames.Contains(geography.LandmarkDefName, StringComparer.Ordinal)) return false;
            if (matchMutatorDefNames != null && matchMutatorDefNames.Count > 0
                && !matchMutatorDefNames.Any(name => geography.MutatorDefNames?.Contains(name, StringComparer.Ordinal) == true))
                return false;
            if (!MatchesRequirement(riverRequirement, geography.HasRiver == true)
                || !MatchesRequirement(coastalRequirement, geography.IsCoastal)
                || !MatchesRequirement(lakeRequirement, geography.IsLake == true)
                || !MatchesRequirement(waterCoveredRequirement, geography.IsWaterCovered)) return false;
            return true;
        }

        private static bool MatchesRequirement(string requirement, bool value) =>
            string.Equals(requirement, "Any", StringComparison.OrdinalIgnoreCase)
            || string.Equals(requirement, "Required", StringComparison.OrdinalIgnoreCase) && value
            || string.Equals(requirement, "Forbidden", StringComparison.OrdinalIgnoreCase) && !value;

        public float BaseProbability(float elapsedYears)
        {
            if (settlementProbabilityCurve == null || settlementProbabilityCurve.PointsCount == 0) return 0f;
            List<CurvePoint> points = settlementProbabilityCurve.Points;
            if (elapsedYears <= points[0].x) return Mathf.Clamp01(points[0].y);
            for (int i = 1; i < points.Count; i++)
            {
                CurvePoint previous = points[i - 1];
                CurvePoint next = points[i];
                if (elapsedYears > next.x) continue;
                float span = next.x - previous.x;
                if (span <= 0f) return Mathf.Clamp01(next.y);
                float fraction = (elapsedYears - previous.x) / span;
                return Mathf.Clamp01(Mathf.Lerp(previous.y, next.y, fraction));
            }
            return Mathf.Clamp01(points[points.Count - 1].y);
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (float.IsNaN(referenceHabitability) || float.IsInfinity(referenceHabitability)
                || referenceHabitability < 0f || referenceHabitability > 100f)
                yield return "referenceHabitability must be between 0 and 100.";
            if (float.IsNaN(maximumProbability) || float.IsInfinity(maximumProbability)
                || maximumProbability < 0f || maximumProbability > 1f)
                yield return "maximumProbability must be between 0 and 1.";
            if (float.IsNaN(smallSettlementWeight) || float.IsInfinity(smallSettlementWeight)
                || float.IsNaN(normalSettlementWeight) || float.IsInfinity(normalSettlementWeight)
                || float.IsNaN(largeSettlementWeight) || float.IsInfinity(largeSettlementWeight)
                || smallSettlementWeight < 0f || normalSettlementWeight < 0f || largeSettlementWeight < 0f
                || smallSettlementWeight + normalSettlementWeight + largeSettlementWeight <= 0f)
                yield return "Settlement type weights must be non-negative and at least one must be positive.";
            if (smallSettlementWeight > 0f
                && DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Small") == null)
                yield return "A positive small settlement weight requires HRW_Settlement_Small.";
            if (normalSettlementWeight > 0f
                && DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal") == null)
                yield return "A positive normal settlement weight requires HRW_Settlement_Normal.";
            if (largeSettlementWeight > 0f
                && DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Large") == null)
                yield return "A positive large settlement weight requires HRW_Settlement_Large.";
            foreach (string biomeName in matchBiomeDefNames ?? new List<string>())
                if (DefDatabase<BiomeDef>.GetNamedSilentFail(biomeName) == null)
                    yield return "Unknown match biome DefName '" + biomeName + "'.";
            foreach (string hillinessName in matchHilliness ?? new List<string>())
                if (!Enum.TryParse(hillinessName, out Hilliness parsedHilliness)
                    || !Enum.IsDefined(typeof(Hilliness), parsedHilliness))
                    yield return "Unknown hilliness value '" + hillinessName + "'.";
            foreach (string featureName in matchFeatureDefNames ?? new List<string>())
                if (DefDatabase<FeatureDef>.GetNamedSilentFail(featureName) == null)
                    yield return "Unknown match FeatureDef '" + featureName + "'.";
            foreach (string landmarkName in matchLandmarkDefNames ?? new List<string>())
                if (DefDatabase<LandmarkDef>.GetNamedSilentFail(landmarkName) == null)
                    yield return "Unknown match LandmarkDef '" + landmarkName + "'.";
            foreach (string mutatorName in matchMutatorDefNames ?? new List<string>())
                if (DefDatabase<TileMutatorDef>.GetNamedSilentFail(mutatorName) == null)
                    yield return "Unknown match TileMutatorDef '" + mutatorName + "'.";
            if (fallback) yield break;
            if (settlementProbabilityCurve == null || settlementProbabilityCurve.PointsCount == 0)
            {
                yield return "settlementProbabilityCurve must contain at least one point.";
                yield break;
            }
            float previousX = -1f;
            float previousY = -1f;
            foreach (CurvePoint point in settlementProbabilityCurve.Points)
            {
                if (float.IsNaN(point.x) || float.IsInfinity(point.x) || point.x < 0f || point.x <= previousX)
                    yield return "Probability curve time points must be non-negative and strictly increasing.";
                if (float.IsNaN(point.y) || float.IsInfinity(point.y) || point.y < 0f || point.y > 1f
                    || point.y < previousY)
                    yield return "Probability curve values must be in 0..1 and monotonic non-decreasing.";
                previousX = point.x;
                previousY = point.y;
            }
            if (!ValidRequirement(riverRequirement) || !ValidRequirement(coastalRequirement)
                || !ValidRequirement(lakeRequirement)
                || !ValidRequirement(waterCoveredRequirement))
                yield return "Geography requirements must be Any, Required, or Forbidden.";
        }

        private static bool ValidRequirement(string value) => value == "Any" || value == "Required" || value == "Forbidden";
    }

    public sealed class SettlementHabitabilityModifierDef : Def
    {
        public string modifierKind;
        public string targetDefName;
        public float modifier;
        public bool excludesSettlement;
        public string stackingGroup;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(targetDefName))
            {
                yield return "targetDefName is required.";
                yield break;
            }
            if (float.IsNaN(modifier) || float.IsInfinity(modifier)) yield return "modifier must be a finite value.";
            bool valid = modifierKind == "Biome" && DefDatabase<BiomeDef>.GetNamedSilentFail(targetDefName) != null
                || modifierKind == "Hilliness" && Enum.TryParse(targetDefName, out Hilliness hilliness)
                    && Enum.IsDefined(typeof(Hilliness), hilliness)
                || modifierKind == "River" && DefDatabase<RiverDef>.GetNamedSilentFail(targetDefName) != null
                || modifierKind == "Feature" && DefDatabase<FeatureDef>.GetNamedSilentFail(targetDefName) != null
                || modifierKind == "Landmark" && DefDatabase<LandmarkDef>.GetNamedSilentFail(targetDefName) != null
                || modifierKind == "Mutator" && DefDatabase<TileMutatorDef>.GetNamedSilentFail(targetDefName) != null
                || modifierKind == "Coast" && targetDefName == "Coastal";
            if (!valid) yield return "modifierKind/targetDefName does not identify a supported RimWorld geography entry.";
            if (excludesSettlement && modifierKind != "Biome")
                yield return "Only biome rules may exclude settlement generation.";
        }
    }

    public sealed class SettlementRegionalModifierDef : Def
    {
        public string regionId;
        public float habitabilityOffset;
        public float probabilityMultiplier = 1f;
        public string habitatOverride;
        public bool excludeSettlementGeneration;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(regionId)) yield return "regionId is required.";
            if (float.IsNaN(probabilityMultiplier) || float.IsInfinity(probabilityMultiplier)
                || probabilityMultiplier < 0f) yield return "probabilityMultiplier must be non-negative.";
            if (float.IsNaN(habitabilityOffset) || float.IsInfinity(habitabilityOffset))
                yield return "habitabilityOffset must be finite.";
            if (!string.IsNullOrWhiteSpace(habitatOverride)
                && DefDatabase<SettlementHabitatDef>.GetNamedSilentFail(habitatOverride) == null)
                yield return "habitatOverride does not reference a SettlementHabitatDef.";
        }
    }

    public sealed class TileHabitabilityResult
    {
        public int TileId;
        public bool IsEligible;
        public float HabitabilityScore;
        public string HabitatDefName;
        public float BaseScore;
        public float BiomeModifier;
        public float HillinessModifier;
        public float WaterModifier;
        public float FeatureModifier;
        public float LandmarkModifier;
        public float MutatorModifier;
        public float RegionalModifier;
        public float RegionalProbabilityMultiplier = 1f;
        public bool RegionalExclusion;
        public string ExclusionReason;
        public SettlementTileGeography Geography;
    }

    public enum SettlementFoundingTimeKind
    {
        Excluded,
        AlreadyEligibleAtGameStart,
        EligibleAtFutureTime,
        NeverEligibleUnderCurrentConfiguration
    }

    public sealed class SettlementFoundingTimeResult
    {
        public SettlementFoundingTimeKind Kind;
        public float ElapsedYears;
        public int? HistoricalYearBce;
    }

    public sealed class SettlementGenerationRequest
    {
        public int TileId;
        public string SettlementId;
        public string HabitatDefName;
        public string SettlementDefName;
        public int GenerationSeed;
        public int GenerationVersion;
        public int DistributionVersion;
        public float HabitabilityScore;
        public float TargetAreaRatio;
        public int TargetResidentCount;
        public float SettlementThreshold;
        public bool ExistedBeforeGameStart;
        public int? FoundedYear;
    }
}
