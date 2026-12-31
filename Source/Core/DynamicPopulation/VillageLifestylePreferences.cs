using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageLifestylePreferenceAssignmentSource
    {
        GeneratedOnArrival,
        MigratedLegacyResident,
        ExplicitDebugAssignment
    }

    public sealed class VillageLifestylePreferenceRecord : IExposable
    {
        public string PreferenceDefName;
        public int AssignedTick;
        public VillageLifestylePreferenceAssignmentSource AssignmentSource;

        public void ExposeData()
        {
            Scribe_Values.Look(ref PreferenceDefName, "preferenceDefName");
            Scribe_Values.Look(ref AssignedTick, "assignedTick", 0);
            Scribe_Values.Look(ref AssignmentSource, "assignmentSource", VillageLifestylePreferenceAssignmentSource.GeneratedOnArrival);
        }
    }

    public sealed class VillageLifestyleActivityModifier
    {
        public VillageFacilityActivityType activityType;
        public float multiplier = 1f;
    }

    public sealed class VillageLifestyleFacilityModifier
    {
        public string behaviorDefName;
        public float multiplier = 1f;
    }

    public sealed class VillageLifestyleDialogueModifier
    {
        public string contextTag;
        public float multiplier = 1f;
    }

    public sealed class VillageLifestylePreferenceDef : Def
    {
        public bool enabled = true;
        public float generationWeight = 1f;
        public List<string> requiredDlc = new List<string>();
        public List<string> incompatiblePreferences = new List<string>();
        public List<string> traitBiases = new List<string>();
        public List<string> traitAversionBiases = new List<string>();
        public List<string> skillBiases = new List<string>();
        public List<VillageLifestyleActivityModifier> activityWeightModifiers = new List<VillageLifestyleActivityModifier>();
        public List<VillageLifestyleFacilityModifier> facilityWeightModifiers = new List<VillageLifestyleFacilityModifier>();
        public List<VillageLifestyleDialogueModifier> dialogueWeightModifiers = new List<VillageLifestyleDialogueModifier>();

        public bool DlcAvailable => requiredDlc == null || requiredDlc.Count == 0
            || requiredDlc.All(id => LoadedModManager.RunningModsListForReading.Any(mod =>
                string.Equals(mod.PackageIdPlayerFacing, id, StringComparison.OrdinalIgnoreCase)));

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (generationWeight < 0f) yield return "generationWeight must be non-negative.";
            foreach (VillageLifestyleActivityModifier modifier in activityWeightModifiers ?? new List<VillageLifestyleActivityModifier>())
                if (modifier == null || modifier.multiplier < 0f || modifier.multiplier > 5f)
                    yield return "Lifestyle activity multipliers must be between zero and five.";
            foreach (VillageLifestyleFacilityModifier modifier in facilityWeightModifiers ?? new List<VillageLifestyleFacilityModifier>())
                if (modifier == null || modifier.behaviorDefName.NullOrEmpty() || modifier.multiplier < 0f || modifier.multiplier > 5f)
                    yield return "Lifestyle facility modifiers require a behavior and a multiplier from zero to five.";
            foreach (VillageLifestyleDialogueModifier modifier in dialogueWeightModifiers ?? new List<VillageLifestyleDialogueModifier>())
                if (modifier == null || modifier.contextTag.NullOrEmpty() || modifier.multiplier < 0f || modifier.multiplier > 5f)
                    yield return "Lifestyle dialogue modifiers require a context tag and a multiplier from zero to five.";
        }
    }

    public sealed class VillageLifestylePreferenceConfigDef : Def
    {
        public int generationVersion = 1;
        public int onePreferenceChancePercent = 40;
        public int minimumPreferences = 1;
        public int maximumPreferences = 2;
        public float minimumCombinedMultiplier = 0.25f;
        public float maximumCombinedMultiplier = 5f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (generationVersion < 1 || onePreferenceChancePercent < 0 || onePreferenceChancePercent > 100
                || minimumPreferences < 1 || maximumPreferences > 2 || maximumPreferences < minimumPreferences)
                yield return "Invalid VLS-010 preference generation configuration.";
            if (minimumCombinedMultiplier < 0.25f || maximumCombinedMultiplier > 5f
                || maximumCombinedMultiplier < minimumCombinedMultiplier)
                yield return "VLS-010 combined preference multipliers must stay within 0.25 to 5.";
        }
    }

    /// <summary>Stable, saved resident preferences. Weight changes are only applied after existing behavior legality checks.</summary>
    public static class VillageLifestylePreferenceService
    {
        public const int CurrentGenerationVersion = 1;
        private static readonly HashSet<string> warnedMissingDefs = new HashSet<string>(StringComparer.Ordinal);

        public static void EnsurePreferences(CivilianResidentRecord resident, Pawn pawn = null)
        {
            if (resident == null) return;
            resident.LifestylePreferences = resident.LifestylePreferences ?? new List<VillageLifestylePreferenceRecord>();
            VillageLifestylePreferenceConfigDef config = DefDatabase<VillageLifestylePreferenceConfigDef>.GetNamedSilentFail("HRW_VLS010_Preferences");
            int version = config?.generationVersion ?? CurrentGenerationVersion;
            if (resident.PreferenceGenerationVersion >= version && resident.LifestylePreferences.Count > 0) return;

            List<VillageLifestylePreferenceDef> available = DefDatabase<VillageLifestylePreferenceDef>.AllDefsListForReading
                .Where(def => def.enabled && def.DlcAvailable && def.generationWeight > 0f).ToList();
            if (available.Count == 0) return;

            var existingNames = new HashSet<string>(resident.LifestylePreferences.Where(item => item != null && !item.PreferenceDefName.NullOrEmpty())
                .Select(item => item.PreferenceDefName), StringComparer.Ordinal);
            foreach (string unknown in existingNames.Where(name => DefDatabase<VillageLifestylePreferenceDef>.GetNamedSilentFail(name) == null))
                if (warnedMissingDefs.Add(unknown)) Log.Warning("[RimHistory][VLS-010] Preserving unknown saved lifestyle preference " + unknown + ".");

            int seed = StableSeed(resident.SettlementId, resident.ResidentId, resident.AppearanceSeed, version);
            var random = new Random(seed);
            int minimum = config?.minimumPreferences ?? 1;
            int maximum = config?.maximumPreferences ?? 2;
            int desired = random.Next(100) < (config?.onePreferenceChancePercent ?? 40) ? minimum : maximum;
            if (existingNames.Count > desired) desired = Math.Min(maximum, existingNames.Count);
            while (existingNames.Count < desired)
            {
                List<VillageLifestylePreferenceDef> candidates = available.Where(def => !existingNames.Contains(def.defName)
                    && !def.incompatiblePreferences.Any(existingNames.Contains)).ToList();
                if (candidates.Count == 0) candidates = available.Where(def => !existingNames.Contains(def.defName)).ToList();
                VillageLifestylePreferenceDef selected = WeightedPick(candidates, random, pawn);
                if (selected == null) break;
                existingNames.Add(selected.defName);
                resident.LifestylePreferences.Add(new VillageLifestylePreferenceRecord
                {
                    PreferenceDefName = selected.defName,
                    AssignedTick = Find.TickManager?.TicksGame ?? 0,
                    AssignmentSource = resident.HasEverCompletedArrival
                        ? VillageLifestylePreferenceAssignmentSource.MigratedLegacyResident
                        : VillageLifestylePreferenceAssignmentSource.GeneratedOnArrival
                });
            }
            resident.PreferenceGenerationVersion = version;
        }

        public static float FacilityMultiplier(CivilianResidentRecord resident, VillageFacilityBehaviorDef behavior)
        {
            if (resident == null || behavior == null) return 1f;
            var modifiers = new List<float>();
            foreach (VillageLifestylePreferenceDef preference in GetPreferences(resident))
            {
                VillageLifestyleFacilityModifier facility = preference.facilityWeightModifiers?.FirstOrDefault(item =>
                    item != null && item.behaviorDefName == behavior.defName);
                VillageLifestyleActivityModifier activity = preference.activityWeightModifiers?.FirstOrDefault(item =>
                    item != null && item.activityType == behavior.activityType);
                float multiplier = facility?.multiplier ?? activity?.multiplier ?? 1f;
                if (Math.Abs(multiplier - 1f) > 0.001f) modifiers.Add(multiplier);
            }
            return Combine(modifiers);
        }

        public static float ActivityMultiplier(CivilianResidentRecord resident, VillageFacilityActivityType activity)
        {
            var modifiers = new List<float>();
            foreach (VillageLifestylePreferenceDef preference in GetPreferences(resident))
            {
                VillageLifestyleActivityModifier modifier = preference.activityWeightModifiers?.FirstOrDefault(item =>
                    item != null && item.activityType == activity);
                if (modifier != null && Math.Abs(modifier.multiplier - 1f) > 0.001f) modifiers.Add(modifier.multiplier);
            }
            return Combine(modifiers);
        }

        public static float DialogueMultiplier(CivilianResidentRecord resident, VillageDialogueTriggerEvent trigger)
        {
            if (resident == null || trigger == null) return 1f;
            var modifiers = new List<float>();
            HashSet<string> tags = new HashSet<string>(trigger.ContextTags ?? new List<string>(), StringComparer.Ordinal);
            foreach (VillageLifestylePreferenceDef preference in GetPreferences(resident))
                foreach (VillageLifestyleDialogueModifier modifier in preference.dialogueWeightModifiers ?? new List<VillageLifestyleDialogueModifier>())
                    if (modifier != null && tags.Contains(modifier.contextTag)) modifiers.Add(modifier.multiplier);
            return Combine(modifiers);
        }

        public static float HouseholdOpportunityMultiplier(Pawn pawn, CivilianResidentRecord resident,
            Thing facility, VillageFacilityBehaviorDef behavior)
        {
            if (pawn?.Map == null || resident == null || facility == null || behavior == null
                || behavior.maximumParticipants < 2) return 1f;
            Pawn spouse = CivilianResidentGenerator.GetSpawnedResidents(pawn.Map, resident.SettlementId).FirstOrDefault(candidate =>
                IsActualRegisteredSpouse(pawn, candidate, out _, out _)
                && candidate.CurJob != null
                && (candidate.CurJob.targetA.Thing == facility || candidate.CurJob.targetB.Thing == facility));
            if (spouse == null) return 1f;
            bool firstFamily = HasPreference(resident, "HRW_Lifestyle_FamilyOriented");
            bool secondFamily = HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(spouse, out CivilianResidentRecord spouseRecord)
                && HasPreference(spouseRecord, "HRW_Lifestyle_FamilyOriented");
            return firstFamily && secondFamily ? 1.8f : firstFamily || secondFamily ? 1.3f : 1f;
        }

        public static string Describe(CivilianResidentRecord resident)
        {
            EnsurePreferences(resident);
            List<string> labels = GetPreferences(resident).Select(def => def.LabelCap.ToString()).ToList();
            return labels.Count == 0 ? "生活偏好：尚未生成" : "生活偏好：" + string.Join("、", labels);
        }

        public static bool HasPreference(CivilianResidentRecord resident, string defName) =>
            resident?.LifestylePreferences?.Any(item => item != null && item.PreferenceDefName == defName) == true;

        public static bool HasDifferentActualSpousePreferences(Pawn initiator, VillageDialogueTriggerEvent trigger)
        {
            if (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(initiator, out CivilianResidentRecord first)) return false;
            foreach (string id in trigger?.ParticipantResidentIds ?? new List<string>())
            {
                Pawn other = CivilianResidentGenerator.GetSpawnedResidents(initiator.Map, first.SettlementId).FirstOrDefault(candidate =>
                    HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(candidate, out CivilianResidentRecord record)
                    && record.ResidentId == id);
                if (other == null || !IsActualRegisteredSpouse(initiator, other, out _, out CivilianResidentRecord second)) continue;
                EnsurePreferences(first, initiator);
                EnsurePreferences(second, other);
                if (first.LifestylePreferences.Where(item => item != null).Select(item => item.PreferenceDefName).OrderBy(name => name)
                    .SequenceEqual(second.LifestylePreferences.Where(item => item != null).Select(item => item.PreferenceDefName).OrderBy(name => name)) == false) return true;
            }
            return false;
        }

        public static bool IsActualRegisteredSpouse(Pawn first, Pawn second, out CivilianResidentRecord firstRecord,
            out CivilianResidentRecord secondRecord)
        {
            firstRecord = null;
            secondRecord = null;
            if (first == null || second == null || first == second || first.Dead || second.Dead
                || !first.Spawned || !second.Spawned
                || !HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(first, out firstRecord)
                || !HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(second, out secondRecord)
                || firstRecord.SettlementId != secondRecord.SettlementId
                || firstRecord.HouseholdId.NullOrEmpty() || firstRecord.HouseholdId != secondRecord.HouseholdId) return false;
            return first.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, second) == true
                && second.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, first) == true;
        }

        public static bool RecordHouseholdActivity(string villageId, string householdId, string activity, int tick)
        {
            if (villageId.NullOrEmpty() || householdId.NullOrEmpty()) return false;
            CivilianSettlementState settlement = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetBySettlementId(villageId);
            HistoricalVillageHouseholdRecord household = settlement?.Households?.FirstOrDefault(item => item != null
                && item.HouseholdId == householdId && item.VillageId == villageId);
            if (household == null) return false;
            switch (activity)
            {
                case "SharedMeal": household.SharedMealCount++; break;
                case "SharedWalk": household.SharedWalkCount++; break;
                case "SharedRest": household.SharedRestCount++; break;
                case "ReturningHomeTogether": household.ReturningHomeTogetherCount++; break;
                case "SpouseVisit": household.SpouseVisitCount++; break;
                case "SpouseCare": household.SpouseCareCount++; break;
                default: household.SharedRecreationCount++; break;
            }
            household.LastSharedActivityTick = tick;
            return true;
        }

        private static List<VillageLifestylePreferenceDef> GetPreferences(CivilianResidentRecord resident)
        {
            EnsurePreferences(resident);
            return (resident?.LifestylePreferences ?? new List<VillageLifestylePreferenceRecord>())
                .Where(item => item != null).Select(item => DefDatabase<VillageLifestylePreferenceDef>.GetNamedSilentFail(item.PreferenceDefName))
                .Where(def => def != null).ToList();
        }

        private static VillageLifestylePreferenceDef WeightedPick(List<VillageLifestylePreferenceDef> candidates, Random random,
            Pawn pawn)
        {
            if (candidates == null || candidates.Count == 0) return null;
            double total = candidates.Sum(def => (double)def.generationWeight * TraitSkillBias(def, pawn));
            if (total <= 0d) return candidates[0];
            double roll = random.NextDouble() * total;
            foreach (VillageLifestylePreferenceDef candidate in candidates)
            {
                roll -= candidate.generationWeight * TraitSkillBias(candidate, pawn);
                if (roll <= 0d) return candidate;
            }
            return candidates[candidates.Count - 1];
        }

        private static float TraitSkillBias(VillageLifestylePreferenceDef def, Pawn pawn)
        {
            if (pawn?.story == null) return 1f;
            float result = 1f;
            if (def.traitBiases != null && pawn.story.traits?.allTraits != null
                && pawn.story.traits.allTraits.Any(trait => trait?.def != null && def.traitBiases.Contains(trait.def.defName))) result *= 1.35f;
            if (def.traitAversionBiases != null && pawn.story.traits?.allTraits != null
                && pawn.story.traits.allTraits.Any(trait => trait?.def != null && def.traitAversionBiases.Contains(trait.def.defName))) result *= 0.8f;
            if (def.skillBiases != null && pawn.skills?.skills != null
                && pawn.skills.skills.Any(skill => skill?.def != null && def.skillBiases.Contains(skill.def.defName)
                    && (skill.Level >= 8 || skill.passion != Passion.None))) result *= 1.2f;
            return result;
        }

        private static float Combine(List<float> values)
        {
            if (values == null || values.Count == 0) return 1f;
            List<float> positive = values.Where(value => value > 1f).OrderByDescending(value => value).ToList();
            float result = 1f;
            if (positive.Count > 0) result += positive[0] - 1f;
            if (positive.Count > 1) result += (positive[1] - 1f) * 0.5f;
            foreach (float negative in values.Where(value => value < 1f)) result *= negative;
            VillageLifestylePreferenceConfigDef config = DefDatabase<VillageLifestylePreferenceConfigDef>.GetNamedSilentFail("HRW_VLS010_Preferences");
            return Math.Max(config?.minimumCombinedMultiplier ?? 0.25f,
                Math.Min(config?.maximumCombinedMultiplier ?? 5f, result));
        }

        private static int StableSeed(string villageId, string residentId, int appearanceSeed, int version)
        {
            unchecked
            {
                uint hash = 2166136261;
                string value = (villageId ?? string.Empty) + "|" + (residentId ?? string.Empty) + "|" + appearanceSeed + "|" + version;
                for (int i = 0; i < value.Length; i++) { hash ^= value[i]; hash *= 16777619; }
                return (int)hash;
            }
        }
    }
}
