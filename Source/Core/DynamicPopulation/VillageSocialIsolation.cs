using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum HistoricalVillageAssistanceType
    {
        Construction, FurnitureProvision, RecreationFacilityProvision, DecorationProvision,
        FoodProvision, MedicalTreatment, Rescue, Cleaning, Repair, Refueling, Firefighting,
        EnvironmentalImprovement, SecurityImprovement, ScriptedHistoricalAssistance
    }

    /// <summary>Temporary, exact-pair authorization used only by explicit historical scene code.</summary>
    public sealed class HistoricalInteractionContext
    {
        public string EventInstanceId { get; internal set; }
        public string DialogueSequenceId { get; internal set; }
        public string CueId { get; internal set; }
        public string VillageId { get; internal set; }
        public string InitiatorLoadId { get; internal set; }
        public string RecipientLoadId { get; internal set; }
        public int ExpiresAtTick { get; internal set; }
        public bool AllowOrdinarySideEffects { get; internal set; }
        public bool IsExpired => Find.TickManager == null || Find.TickManager.TicksGame > ExpiresAtTick;
    }

    public sealed class VillageFacilityEventArgs : EventArgs
    {
        public string VillageId { get; internal set; }
        public int FacilityThingId { get; internal set; }
        public string FacilityDefName { get; internal set; }
        public string FunctionalAreaId { get; internal set; }
        public int Quality { get; internal set; }
        public string StuffDefName { get; internal set; }
        public bool IsOperational { get; internal set; }
        public bool IsNewlyRegistered { get; internal set; }
        public int EventTick { get; internal set; }
    }

    /// <summary>
    /// Central policy for the narrow relationship between registered village residents and
    /// player-controlled humanlikes. It intentionally does not change faction relations,
    /// physical access, ordinary visitors, or non-human player pawns.
    /// </summary>
    public static class HistoricalVillageSocialPolicyService
    {
        private static readonly HistoricalVillageSocialPolicyDef defaultPolicy = new HistoricalVillageSocialPolicyDef();
        private static readonly Dictionary<string, HistoricalInteractionContext> scriptedContexts =
            new Dictionary<string, HistoricalInteractionContext>(StringComparer.Ordinal);
        private static readonly ConditionalWeakTable<Map, HashSet<int>> facilitiesUsedByMap =
            new ConditionalWeakTable<Map, HashSet<int>>();

        public static bool IsRegisteredHistoricalVillager(Pawn pawn, out CivilianResidentRecord record)
        {
            record = null;
            return pawn?.RaceProps?.Humanlike == true
                && CivilianResidentIdentity.TryGetResidentRecord(pawn, out record)
                && !string.IsNullOrWhiteSpace(record?.ResidentId)
                && !string.IsNullOrWhiteSpace(record?.SettlementId);
        }

        public static bool IsPlayerControlledSocialPawn(Pawn pawn)
        {
            if (pawn?.RaceProps?.Humanlike != true || IsRegisteredHistoricalVillager(pawn, out _)) return false;
            return pawn.IsPlayerControlled || pawn.IsColonistPlayerControlled || pawn.IsPrisonerOfColony
                || pawn.IsSlaveOfColony || pawn.IsColonySubhumanPlayerControlled;
        }

        public static HistoricalVillageSocialPolicyDef PolicyFor(string villageId)
        {
            if (string.IsNullOrWhiteSpace(villageId)) return null;
            return ConfiguredPolicyFor(villageId) ?? defaultPolicy;
        }

        internal static HistoricalVillageSocialPolicyDef ConfiguredPolicyFor(string villageId) =>
            string.IsNullOrWhiteSpace(villageId) ? null : DefDatabase<HistoricalVillageSocialPolicyDef>.AllDefsListForReading
                .FirstOrDefault(def => def != null && string.Equals(def.villageId, villageId, StringComparison.Ordinal));

        public static bool AreSameVillageResidents(Pawn first, Pawn second)
        {
            return IsRegisteredHistoricalVillager(first, out CivilianResidentRecord a)
                && IsRegisteredHistoricalVillager(second, out CivilianResidentRecord b)
                && string.Equals(a.SettlementId, b.SettlementId, StringComparison.Ordinal);
        }

        public static bool CanInitiateOrdinarySocialInteraction(Pawn initiator, Pawn recipient, out string reason)
        {
            reason = "ordinary game rules";
            if (CanExecuteScriptedHistoricalInteraction(ContextFor(initiator, recipient)))
            {
                reason = "scoped historical interaction authorization";
                return true;
            }
            if (AreExistingSpouses(initiator, recipient))
            {
                reason = "pre-existing spouse relationship is preserved";
                return true;
            }
            bool firstResident = IsRegisteredHistoricalVillager(initiator, out CivilianResidentRecord a);
            bool secondResident = IsRegisteredHistoricalVillager(recipient, out CivilianResidentRecord b);
            if (!firstResident && !secondResident) return true;

            if (firstResident && secondResident)
            {
                HistoricalVillageSocialPolicyDef policy = PolicyFor(a.SettlementId);
                HistoricalVillageSocialPolicyDef otherPolicy = PolicyFor(b.SettlementId);
                if (string.Equals(a.SettlementId, b.SettlementId, StringComparison.Ordinal)
                    || policy?.enabled != true || otherPolicy?.enabled != true
                    || policy.allowCrossVillageSocialInteractions && otherPolicy.allowCrossVillageSocialInteractions) return true;
                reason = "cross-village ordinary social interaction is disabled";
                return false;
            }

            Pawn residentPawn = firstResident ? initiator : recipient;
            Pawn otherPawn = firstResident ? recipient : initiator;
            CivilianResidentRecord resident = firstResident ? a : b;
            HistoricalVillageSocialPolicyDef villagePolicy = PolicyFor(resident.SettlementId);
            if (villagePolicy?.enabled != true) return true;
            if (IsPlayerControlledSocialPawn(otherPawn))
            {
                if (!villagePolicy.isolateColonistSocialInteractions) return true;
                reason = "registered village residents and player-controlled humanlikes are socially isolated";
                return false;
            }

            if (HistoricalPopulationController.IsHistoricalFactionDef(otherPawn.Faction?.def)
                && !villagePolicy.allowOtherHistoricalPawnInteractions)
            {
                reason = "ordinary interaction with a non-resident historical pawn is disabled";
                return false;
            }

            return true; // Unrelated visitors continue through the vanilla system.
        }

        public static bool CanInitiateOrdinarySocialInteraction(Pawn initiator, Pawn recipient) =>
            CanInitiateOrdinarySocialInteraction(initiator, recipient, out _);

        public static bool CanReceiveOrdinarySocialInteraction(Pawn recipient, Pawn initiator) =>
            CanInitiateOrdinarySocialInteraction(initiator, recipient);

        public static bool CanGenerateOrdinarySocialMemory(Pawn subject, Pawn other)
        {
            if (AreExistingSpouses(subject, other)) return true;
            if (!CanInitiateOrdinarySocialInteraction(subject, other)) return false;
            if (!IsCrossGroupPair(subject, other, out HistoricalVillageSocialPolicyDef policy)) return true;
            return policy?.isolateColonistSocialMemories != true || HasScriptedSideEffectAuthorization(subject, other);
        }

        public static bool CanGenerateRelationship(Pawn first, Pawn second, PawnRelationDef relation)
        {
            if (relation == null || !IsRomanticRelation(relation)) return true;
            if (!CanInitiateOrdinarySocialInteraction(first, second)) return false;
            if (!IsCrossGroupPair(first, second, out HistoricalVillageSocialPolicyDef policy)) return true;
            return policy?.isolateColonistRelationshipGeneration != true
                || HasScriptedSideEffectAuthorization(first, second);
        }

        public static bool CanInviteToRecreation(Pawn initiator, Pawn recipient)
        {
            if (AreExistingSpouses(initiator, recipient)) return true;
            if (!CanInitiateOrdinarySocialInteraction(initiator, recipient)) return false;
            return !IsCrossGroupPair(initiator, recipient, out HistoricalVillageSocialPolicyDef policy)
                || policy?.enabled != true || !policy.isolateColonistRecreationInvitations;
        }

        public static bool CanParticipateInVillageGroupActivity(Pawn pawn, string villageId)
        {
            if (!IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record)) return false;
            HistoricalVillageSocialPolicyDef policy = PolicyFor(record.SettlementId);
            return policy?.enabled != true || !policy.isolateColonistGroupActivities
                || string.Equals(record.SettlementId, villageId, StringComparison.Ordinal);
        }

        public static bool CanReceivePlayerAssistance(Pawn villager, HistoricalVillageAssistanceType assistanceType)
        {
            if (!IsRegisteredHistoricalVillager(villager, out CivilianResidentRecord record)) return false;
            HistoricalVillageSocialPolicyDef policy = PolicyFor(record.SettlementId);
            if (policy?.enabled != true) return true;
            switch (assistanceType)
            {
                case HistoricalVillageAssistanceType.MedicalTreatment: return policy.allowPlayerMedicalAssistance;
                case HistoricalVillageAssistanceType.Rescue: return policy.allowPlayerRescue;
                case HistoricalVillageAssistanceType.FoodProvision: return policy.allowPlayerProvidedFood;
                case HistoricalVillageAssistanceType.FurnitureProvision:
                case HistoricalVillageAssistanceType.RecreationFacilityProvision:
                case HistoricalVillageAssistanceType.DecorationProvision:
                case HistoricalVillageAssistanceType.Construction:
                case HistoricalVillageAssistanceType.Cleaning:
                case HistoricalVillageAssistanceType.Repair:
                case HistoricalVillageAssistanceType.Refueling:
                case HistoricalVillageAssistanceType.Firefighting:
                case HistoricalVillageAssistanceType.EnvironmentalImprovement:
                case HistoricalVillageAssistanceType.SecurityImprovement:
                    return policy.allowPlayerFacilityUsage;
                case HistoricalVillageAssistanceType.ScriptedHistoricalAssistance:
                    return policy.allowScriptedHistoricalInteractions;
                default: return true;
            }
        }

        public static IDisposable BeginScriptedHistoricalInteraction(string eventInstanceId, string dialogueSequenceId,
            string cueId, Pawn initiator, Pawn recipient, int durationTicks, bool allowOrdinarySideEffects = false)
        {
            if (initiator == null || recipient == null || durationTicks < 1) return EmptyScope.Instance;
            var context = new HistoricalInteractionContext
            {
                EventInstanceId = eventInstanceId,
                DialogueSequenceId = dialogueSequenceId,
                CueId = cueId,
                VillageId = IsRegisteredHistoricalVillager(initiator, out CivilianResidentRecord initiatorResident)
                    ? initiatorResident.SettlementId
                    : IsRegisteredHistoricalVillager(recipient, out CivilianResidentRecord recipientResident)
                        ? recipientResident.SettlementId : null,
                InitiatorLoadId = initiator.GetUniqueLoadID(),
                RecipientLoadId = recipient.GetUniqueLoadID(),
                ExpiresAtTick = (Find.TickManager?.TicksGame ?? 0) + durationTicks,
                AllowOrdinarySideEffects = allowOrdinarySideEffects
            };
            string key = PairKey(context.InitiatorLoadId, context.RecipientLoadId);
            scriptedContexts[key] = context;
            return new ContextScope(key, context);
        }

        public static HistoricalInteractionContext ContextFor(Pawn initiator, Pawn recipient)
        {
            PruneContexts();
            if (initiator == null || recipient == null) return null;
            scriptedContexts.TryGetValue(PairKey(initiator.GetUniqueLoadID(), recipient.GetUniqueLoadID()), out HistoricalInteractionContext context);
            return context;
        }

        public static bool CanExecuteScriptedHistoricalInteraction(HistoricalInteractionContext context)
        {
            if (context == null || context.IsExpired || string.IsNullOrWhiteSpace(context.EventInstanceId)
                || string.IsNullOrWhiteSpace(context.DialogueSequenceId) || string.IsNullOrWhiteSpace(context.CueId)) return false;
            HistoricalVillageSocialPolicyDef policy = PolicyFor(context.VillageId);
            return policy?.enabled == true && policy.allowScriptedHistoricalInteractions;
        }

        public static void NotifyFacilityAvailable(string villageId, Thing facility, string functionalAreaId,
            bool isNewlyRegistered = false) => NotifyFacilityLifecycle(VillageFacilityLifecycle.Available,
                villageId, facility, functionalAreaId, isNewlyRegistered);

        public static void NotifyFacilityFirstUsed(string villageId, Thing facility, string functionalAreaId) =>
            NotifyFirstFacilityUse(villageId, facility, functionalAreaId);

        public static void NotifyFacilityBecameUnavailable(string villageId, Thing facility, string functionalAreaId) =>
            NotifyFacilityLifecycle(VillageFacilityLifecycle.BecameUnavailable, villageId, facility, functionalAreaId, false);

        public static void NotifyFacilityRestored(string villageId, Thing facility, string functionalAreaId) =>
            NotifyFacilityLifecycle(VillageFacilityLifecycle.Restored, villageId, facility, functionalAreaId, false);

        public static event EventHandler<VillageFacilityEventArgs> VillageFacilityAvailable;
        public static event EventHandler<VillageFacilityEventArgs> VillageFacilityFirstUsed;
        public static event EventHandler<VillageFacilityEventArgs> VillageFacilityBecameUnavailable;
        public static event EventHandler<VillageFacilityEventArgs> VillageFacilityRestored;

        private static void NotifyFacilityLifecycle(VillageFacilityLifecycle lifecycle, string villageId,
            Thing facility, string functionalAreaId, bool isNewlyRegistered)
        {
            if (string.IsNullOrWhiteSpace(villageId) || facility == null) return;
            var args = new VillageFacilityEventArgs
            {
                VillageId = villageId,
                FacilityThingId = facility.thingIDNumber,
                FacilityDefName = facility.def?.defName,
                FunctionalAreaId = functionalAreaId,
                Quality = facility.TryGetComp<CompQuality>() == null ? -1
                    : (int)facility.TryGetComp<CompQuality>().Quality,
                StuffDefName = facility.Stuff?.defName,
                IsOperational = IsOperational(facility),
                IsNewlyRegistered = isNewlyRegistered,
                EventTick = Find.TickManager?.TicksGame ?? 0
            };
            switch (lifecycle)
            {
                case VillageFacilityLifecycle.Available: VillageFacilityAvailable?.Invoke(null, args); break;
                case VillageFacilityLifecycle.FirstUsed: VillageFacilityFirstUsed?.Invoke(null, args); break;
                case VillageFacilityLifecycle.BecameUnavailable: VillageFacilityBecameUnavailable?.Invoke(null, args); break;
                case VillageFacilityLifecycle.Restored: VillageFacilityRestored?.Invoke(null, args); break;
            }
        }

        private static void NotifyFirstFacilityUse(string villageId, Thing facility, string functionalAreaId)
        {
            if (string.IsNullOrWhiteSpace(villageId) || facility == null) return;
            Map map = facility.Map;
            if (map == null) return;
            if (facilitiesUsedByMap.GetValue(map, _ => new HashSet<int>()).Add(facility.thingIDNumber))
                NotifyFacilityLifecycle(VillageFacilityLifecycle.FirstUsed, villageId, facility, functionalAreaId, false);
        }

        public static bool IsOperational(Thing thing)
        {
            if (thing?.Spawned != true || thing.Destroyed) return false;
            CompPowerTrader power = thing.TryGetComp<CompPowerTrader>();
            if (power != null && !power.PowerOn) return false;
            CompRefuelable fuel = thing.TryGetComp<CompRefuelable>();
            return fuel == null || fuel.HasFuel;
        }

        public static string FunctionalAreaIdFor(Thing facility)
        {
            Map map = facility?.Map;
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            foreach (VillageFunctionalAreaRecord area in project?.FunctionalAreas ?? new List<VillageFunctionalAreaRecord>())
                if (area != null && HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId).Contains(facility.Position))
                    return area.AreaId;
            return null;
        }

        private static bool IsCrossGroupPair(Pawn first, Pawn second, out HistoricalVillageSocialPolicyDef policy)
        {
            policy = null;
            bool firstResident = IsRegisteredHistoricalVillager(first, out CivilianResidentRecord a);
            bool secondResident = IsRegisteredHistoricalVillager(second, out CivilianResidentRecord b);
            if (firstResident && secondResident)
            {
                policy = PolicyFor(a.SettlementId);
                return !string.Equals(a.SettlementId, b.SettlementId, StringComparison.Ordinal);
            }
            if (firstResident && IsPlayerControlledSocialPawn(second))
            {
                policy = PolicyFor(a.SettlementId);
                return true;
            }
            if (secondResident && IsPlayerControlledSocialPawn(first))
            {
                policy = PolicyFor(b.SettlementId);
                return true;
            }
            return false;
        }

        private static bool HasScriptedSideEffectAuthorization(Pawn first, Pawn second) =>
            ContextFor(first, second)?.AllowOrdinarySideEffects == true;

        private static bool IsRomanticRelation(PawnRelationDef relation)
        {
            string name = relation.defName;
            return string.Equals(name, "Lover", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Fiance", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Spouse", StringComparison.OrdinalIgnoreCase);
        }

        private static bool AreExistingSpouses(Pawn first, Pawn second) =>
            HasExistingSpouseRelation(first, second) || HasExistingSpouseRelation(second, first);

        private static bool HasExistingSpouseRelation(Pawn first, Pawn second) => first?.relations?.DirectRelations
            ?.Any(relation => relation?.otherPawn == second && string.Equals(relation.def?.defName, "Spouse", StringComparison.OrdinalIgnoreCase)) == true;

        private static string PairKey(string first, string second) => first + "\u001f" + second;

        private static void PruneContexts()
        {
            if (scriptedContexts.Count == 0) return;
            foreach (string key in scriptedContexts.Where(pair => pair.Value == null || pair.Value.IsExpired)
                .Select(pair => pair.Key).ToArray()) scriptedContexts.Remove(key);
        }

        private enum VillageFacilityLifecycle { Available, FirstUsed, BecameUnavailable, Restored }

        private sealed class ContextScope : IDisposable
        {
            private readonly string key;
            private readonly HistoricalInteractionContext context;
            public ContextScope(string key, HistoricalInteractionContext context) { this.key = key; this.context = context; }
            public void Dispose()
            {
                if (scriptedContexts.TryGetValue(key, out HistoricalInteractionContext current) && current == context)
                    scriptedContexts.Remove(key);
            }
        }

        private sealed class EmptyScope : IDisposable
        {
            public static readonly EmptyScope Instance = new EmptyScope();
            public void Dispose() { }
        }
    }

    internal static class VillageSocialIsolationPatchInstaller
    {
        internal static void Install(Harmony harmony)
        {
            Type workerType = AccessTools.TypeByName("RimWorld.InteractionWorker");
            if (workerType != null)
            {
                var patched = new HashSet<MethodInfo>();
                MethodInfo baseWeight = AccessTools.Method(workerType, "RandomSelectionWeight", new[] { typeof(Pawn), typeof(Pawn) });
                if (baseWeight != null)
                {
                    harmony.Patch(baseWeight, prefix: new HarmonyMethod(typeof(InteractionCandidatePatch), nameof(InteractionCandidatePatch.Prefix)));
                    patched.Add(baseWeight);
                }
                foreach (InteractionDef def in DefDatabase<InteractionDef>.AllDefsListForReading)
                {
                    Type type = def?.Worker?.GetType();
                    if (type == null || !workerType.IsAssignableFrom(type)) continue;
                    MethodInfo method = AccessTools.Method(type, "RandomSelectionWeight", new[] { typeof(Pawn), typeof(Pawn) });
                    if (method != null && patched.Add(method))
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(InteractionCandidatePatch), nameof(InteractionCandidatePatch.Prefix)));
                }
            }

            Type gatheringType = AccessTools.TypeByName("RimWorld.LordJob_Joinable_Gathering");
            MethodInfo joinPriority = gatheringType == null ? null : AccessTools.Method(gatheringType, "VoluntaryJoinPriorityFor", new[] { typeof(Pawn) });
            if (joinPriority != null)
                harmony.Patch(joinPriority, prefix: new HarmonyMethod(typeof(GatheringJoinPatch), nameof(GatheringJoinPatch.Prefix)));
            Type gatheringUtility = AccessTools.TypeByName("RimWorld.GatheringsUtility");
            MethodInfo keepGathering = gatheringUtility == null ? null
                : AccessTools.Method(gatheringUtility, "ShouldPawnKeepGathering", new[] { typeof(Pawn), typeof(GatheringDef) });
            if (keepGathering != null)
                harmony.Patch(keepGathering, prefix: new HarmonyMethod(typeof(GatheringKeepPatch), nameof(GatheringKeepPatch.Prefix)));
        }

        private static class InteractionCandidatePatch
        {
            public static bool Prefix(Pawn __0, Pawn __1, ref float __result)
            {
                if (HistoricalVillageSocialPolicyService.CanInitiateOrdinarySocialInteraction(__0, __1)) return true;
                __result = 0f;
                return false;
            }
        }

        [HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith),
            new[] { typeof(Pawn), typeof(InteractionDef) })]
        private static class InteractionExecutionPatch
        {
            private static bool Prefix(Pawn_InteractionsTracker __instance, Pawn __0, InteractionDef __1, ref bool __result)
            {
                Pawn initiator = AccessTools.Field(typeof(Pawn_InteractionsTracker), "pawn")?.GetValue(__instance) as Pawn;
                if (initiator == null || HistoricalVillageSocialPolicyService.CanInitiateOrdinarySocialInteraction(initiator, __0)) return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.AddInteractionThought),
            new[] { typeof(Pawn), typeof(Pawn), typeof(ThoughtDef) })]
        private static class InteractionThoughtPatch
        {
            private static bool Prefix(Pawn pawn, Pawn otherPawn, ThoughtDef thoughtDef) =>
                thoughtDef?.IsSocial != true
                || HistoricalVillageSocialPolicyService.CanGenerateOrdinarySocialMemory(pawn, otherPawn);
        }

        [HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory),
            new[] { typeof(Thought_Memory), typeof(Pawn) })]
        private static class DirectSocialMemoryPatch
        {
            private static bool Prefix(MemoryThoughtHandler __instance, Thought_Memory __0, Pawn __1)
            {
                if (__0?.def?.IsSocial != true) return true;
                Pawn subject = AccessTools.Field(typeof(MemoryThoughtHandler), "pawn")?.GetValue(__instance) as Pawn;
                Pawn other = __1 ?? AccessTools.Field(typeof(Thought_Memory), "otherPawn")?.GetValue(__0) as Pawn;
                return subject == null || other == null
                    || HistoricalVillageSocialPolicyService.CanGenerateOrdinarySocialMemory(subject, other);
            }
        }

        [HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory),
            new[] { typeof(ThoughtDef), typeof(Pawn), typeof(Precept) })]
        private static class SocialThoughtDefPatch
        {
            private static bool Prefix(MemoryThoughtHandler __instance, ThoughtDef __0, Pawn __1)
            {
                if (__0?.IsSocial != true || __1 == null) return true;
                Pawn subject = AccessTools.Field(typeof(MemoryThoughtHandler), "pawn")?.GetValue(__instance) as Pawn;
                return subject == null || HistoricalVillageSocialPolicyService.CanGenerateOrdinarySocialMemory(subject, __1);
            }
        }

        [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.AddDirectRelation),
            new[] { typeof(PawnRelationDef), typeof(Pawn) })]
        private static class RelationshipCreationPatch
        {
            private static bool Prefix(Pawn_RelationsTracker __instance, PawnRelationDef __0, Pawn __1)
            {
                Pawn first = AccessTools.Field(typeof(Pawn_RelationsTracker), "pawn")?.GetValue(__instance) as Pawn;
                if (first == null || __0 == null || __1 == null) return true;
                bool alreadyExists = __instance.DirectRelations?.Any(relation => relation?.def == __0 && relation.otherPawn == __1) == true;
                return alreadyExists || HistoricalVillageSocialPolicyService.CanGenerateRelationship(first, __1, __0);
            }
        }

        private static class GatheringJoinPatch
        {
            public static bool Prefix(object __instance, Pawn __0, ref float __result)
            {
                Pawn organizer = AccessTools.Property(__instance.GetType(), "Organizer")?.GetValue(__instance, null) as Pawn
                    ?? AccessTools.Field(__instance.GetType(), "organizer")?.GetValue(__instance) as Pawn;
                if (organizer == null || HistoricalVillageSocialPolicyService.CanInitiateOrdinarySocialInteraction(organizer, __0)) return true;
                __result = 0f;
                return false;
            }
        }

        private static class GatheringKeepPatch
        {
            public static bool Prefix(Pawn __0, GatheringDef __1, ref bool __result)
            {
                object lord = AccessTools.Field(typeof(Pawn), "lord")?.GetValue(__0);
                object lordJob = lord == null ? null : AccessTools.Property(lord.GetType(), "LordJob")?.GetValue(lord, null);
                Pawn organizer = lordJob == null ? null
                    : AccessTools.Property(lordJob.GetType(), "Organizer")?.GetValue(lordJob, null) as Pawn;
                if (organizer == null || HistoricalVillageSocialPolicyService.CanInitiateOrdinarySocialInteraction(organizer, __0)) return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob),
            new[] { typeof(JobCondition), typeof(bool), typeof(bool) })]
        private static class FacilityFirstUsePatch
        {
            private static void Prefix(Pawn_JobTracker __instance, out Job __state)
            {
                __state = AccessTools.Field(typeof(Pawn_JobTracker), "curJob")?.GetValue(__instance) as Job;
            }

            private static void Postfix(Pawn_JobTracker __instance, JobCondition __0, Job __state)
            {
                if (__0 != JobCondition.Succeeded || __state?.targetA.Thing is not Building facility) return;
                string driverName = __state.def?.driverClass?.Name;
                if (driverName != "JobDriver_PlayGame" && driverName != "JobDriver_LayDown"
                    && driverName != "JobDriver_UseCommsConsole" && driverName != "JobDriver_ReadBook"
                    && driverName != "JobDriver_InteractBuilding" && driverName != "JobDriver_UseThing"
                    && driverName != "JobDriver_Spectate" && driverName != "JobDriver_ListenToMusic"
                    && driverName != "JobDriver_Meditate") return;
                Pawn pawn = AccessTools.Field(typeof(Pawn_JobTracker), "pawn")?.GetValue(__instance) as Pawn;
                if (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident)
                    || facility.Destroyed || !facility.Spawned) return;
                HistoricalVillageSocialPolicyService.NotifyFacilityFirstUsed(resident.SettlementId, facility,
                    HistoricalVillageSocialPolicyService.FunctionalAreaIdFor(facility));
            }
        }
    }

    [HarmonyPatch]
    internal static class VillageFacilitySpawnPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Thing), "SpawnSetup", new[] { typeof(Map), typeof(bool) });

        private static void Postfix(Thing __instance, Map map, bool respawningAfterLoad)
        {
            if (!(__instance is Building) || map == null || map.Disposed) return;
            MapComponent_ProtectedSettlement settlement = map.GetComponent<MapComponent_ProtectedSettlement>();
            string villageId = settlement?.SettlementState?.SettlementId;
            if (string.IsNullOrWhiteSpace(villageId) || settlement?.ProtectedArea?.Contains(__instance.Position) != true
                || HistoricalVillageSocialPolicyService.ConfiguredPolicyFor(villageId)?.enabled != true) return;
            if (respawningAfterLoad)
                HistoricalVillageSocialPolicyService.NotifyFacilityRestored(villageId, __instance,
                    HistoricalVillageSocialPolicyService.FunctionalAreaIdFor(__instance));
            else
                HistoricalVillageSocialPolicyService.NotifyFacilityAvailable(villageId, __instance,
                    HistoricalVillageSocialPolicyService.FunctionalAreaIdFor(__instance), true);
        }
    }

    [HarmonyPatch]
    internal static class VillageFacilityDespawnPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Thing), "DeSpawn", new[] { typeof(DestroyMode) });

        private static void Prefix(Thing __instance, out FacilityDespawnContext __state)
        {
            // Plant.DeSpawn is called for every harvested tree. The data below is only
            // needed for buildings, and FunctionalAreaIdFor walks the village's mapped
            // functional-area cells. Keep ordinary plant/wood harvesting out of that path.
            if (!(__instance is Building))
            {
                __state = null;
                return;
            }

            Map map = __instance?.Map;
            __state = new FacilityDespawnContext
            {
                Map = map,
                WasInVillage = map?.GetComponent<MapComponent_ProtectedSettlement>()?.ProtectedArea?.Contains(__instance.Position) == true,
                FunctionalAreaId = HistoricalVillageSocialPolicyService.FunctionalAreaIdFor(__instance)
            };
        }

        private static void Postfix(Thing __instance, FacilityDespawnContext __state)
        {
            if (!(__instance is Building) || __state?.Map == null || __state.Map.Disposed || !__state.WasInVillage) return;
            string villageId = __state.Map.GetComponent<MapComponent_ProtectedSettlement>()?.SettlementState?.SettlementId;
            if (!string.IsNullOrWhiteSpace(villageId) && HistoricalVillageSocialPolicyService.ConfiguredPolicyFor(villageId)?.enabled == true)
                HistoricalVillageSocialPolicyService.NotifyFacilityBecameUnavailable(villageId, __instance, __state.FunctionalAreaId);
        }

        private sealed class FacilityDespawnContext
        {
            public Map Map;
            public bool WasInVillage;
            public string FunctionalAreaId;
        }
    }

    public static class VillageSocialIsolationDebugActions
    {
        [DebugAction("VLS", "Inspect selected village social policy")]
        public static void InspectSelectedPawn()
        {
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (pawn == null) { Log.Message("[RimHistory][VLS] Select a pawn first."); return; }
            if (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record))
            {
                Log.Message("[RimHistory][VLS] " + pawn.LabelShort + " is not a registered village resident. Player-controlled humanlike="
                    + HistoricalVillageSocialPolicyService.IsPlayerControlledSocialPawn(pawn));
                return;
            }
            HistoricalVillageSocialPolicyDef policy = HistoricalVillageSocialPolicyService.PolicyFor(record.SettlementId);
            int sameVillage = pawn.Map?.mapPawns?.AllPawnsSpawned?.Count(other => other != pawn
                && HistoricalVillageSocialPolicyService.AreSameVillageResidents(pawn, other)) ?? 0;
            Log.Message("[RimHistory][VLS] pawn=" + pawn.LabelShort + " village=" + record.SettlementId
                + " resident=" + record.ResidentId + " policy=" + (policy?.defName ?? "<none>")
                + " enabled=" + (policy?.enabled ?? false) + " sameVillageCandidates=" + sameVillage
                + " playerControlled=" + HistoricalVillageSocialPolicyService.IsPlayerControlledSocialPawn(pawn));
        }

        [DebugAction("VLS", "Validate selected cross-group interaction", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void ValidateSelectedPair()
        {
            Pawn[] pawns = Find.Selector?.SelectedObjects?.OfType<Pawn>().Take(2).ToArray();
            if (pawns == null || pawns.Length < 2) { Log.Message("[RimHistory][VLS] Select two pawns."); return; }
            bool allowed = HistoricalVillageSocialPolicyService.CanInitiateOrdinarySocialInteraction(pawns[0], pawns[1], out string reason);
            Log.Message("[RimHistory][VLS] pair=" + pawns[0].LabelShort + " -> " + pawns[1].LabelShort
                + " allowed=" + allowed + " reason=" + reason
                + " pairContext=" + (HistoricalVillageSocialPolicyService.ContextFor(pawns[0], pawns[1])?.EventInstanceId ?? "<none>"));
        }

        [DebugAction("VLS", "Inspect selected historical interaction context", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectContext()
        {
            Pawn[] pawns = Find.Selector?.SelectedObjects?.OfType<Pawn>().Take(2).ToArray();
            if (pawns == null || pawns.Length < 2) { Log.Message("[RimHistory][VLS] Select the two scripted participants."); return; }
            HistoricalInteractionContext context = HistoricalVillageSocialPolicyService.ContextFor(pawns[0], pawns[1]);
            Log.Message(context == null
                ? "[RimHistory][VLS] No scoped scripted interaction for the selected pair."
                : "[RimHistory][VLS] event=" + context.EventInstanceId + " sequence=" + context.DialogueSequenceId
                    + " cue=" + context.CueId + " village=" + context.VillageId + " expires=" + context.ExpiresAtTick
                    + " expired=" + context.IsExpired + " ordinarySideEffects=" + context.AllowOrdinarySideEffects);
        }

        [DebugAction("VLS", "Validate selected map village social isolation", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void ValidateCurrentMap()
        {
            Map map = Find.CurrentMap;
            if (map == null) return;
            int violations = 0;
            foreach (Pawn resident in map.mapPawns.AllPawnsSpawned.Where(pawn => HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out _)))
            {
                Pawn other = resident.mindState?.duty?.focus.Thing as Pawn;
                if (other != null && !HistoricalVillageSocialPolicyService.CanInitiateOrdinarySocialInteraction(resident, other))
                {
                    violations++;
                    Log.Message("[RimHistory][VLS] current target violation " + resident.LabelShort + " -> " + other.LabelShort);
                }
            }
            Log.Message("[RimHistory][VLS] isolation validation complete. Potential current-duty violations=" + violations
                + " (no relationships or memories were changed).");
        }
    }
}
