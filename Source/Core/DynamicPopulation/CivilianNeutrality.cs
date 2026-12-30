using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public static class CivilianFactionService
    {
        private const string CivilianFactionDefName = "HRW_CivilianPopulation";

        public static Faction GetCivilianFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(CivilianFactionDefName);
            FactionManager manager = Find.World?.factionManager;
            if (def == null || manager == null || !CivilianTargetingPolicy.Ready) return null;
            Faction faction = manager.FirstFactionOfDef(def);
            if (faction != null)
            {
                EnsureRelationsWithCurrentFactions(faction, manager);
                return faction;
            }

            faction = new Faction
            {
                def = def,
                Name = def.fixedName,
                loadID = Find.UniqueIDsManager.GetNextFactionID(),
                hidden = true,
                allowGoodwillRewards = false,
                allowRoyalFavorRewards = false
            };
            manager.Add(faction);
            EnsureRelationsWithCurrentFactions(faction, manager);
            return faction;
        }

        internal static void EnsureRelationsWithCurrentFactions(Faction civilian, FactionManager manager)
        {
            if (civilian == null || manager?.AllFactionsListForReading == null) return;
            foreach (Faction other in manager.AllFactionsListForReading)
            {
                if (other == null || other == civilian) continue;
                // This API creates the relation records on both factions and leaves any
                // existing goodwill and relation kind untouched.
                civilian.TryMakeInitialRelationsWith(other);
            }
        }

        internal static void EnsureRelationWhenFactionAdded(FactionManager manager, Faction addedFaction)
        {
            if (manager == null || addedFaction == null) return;
            FactionDef civilianDef = DefDatabase<FactionDef>.GetNamedSilentFail(CivilianFactionDefName);
            Faction civilian = civilianDef == null ? null : manager.FirstFactionOfDef(civilianDef);
            if (civilian != null && addedFaction != civilian)
                civilian.TryMakeInitialRelationsWith(addedFaction);
        }
    }

    [HarmonyPatch(typeof(World), "FinalizeInit", new[] { typeof(bool) })]
    internal static class CivilianFactionWorldRelationsPatch
    {
        private static void Postfix(World __instance)
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail("HRW_CivilianPopulation");
            FactionManager manager = __instance?.factionManager;
            Faction civilian = def == null ? null : manager?.FirstFactionOfDef(def);
            if (civilian != null) CivilianFactionService.EnsureRelationsWithCurrentFactions(civilian, manager);
        }
    }

    [HarmonyPatch(typeof(FactionManager), nameof(FactionManager.Add), new[] { typeof(Faction) })]
    internal static class CivilianFactionAddedRelationPatch
    {
        private static void Postfix(FactionManager __instance, Faction __0) =>
            CivilianFactionService.EnsureRelationWhenFactionAdded(__instance, __0);
    }

    public static class CivilianTargetingPolicy
    {
        public static bool Ready { get; internal set; }
        public static bool IsCivilianTarget(Thing target) =>
            target is Pawn pawn && CivilianResidentIdentity.IsSettlementResident(pawn);
        public static bool CanDirectlyAttack(Thing attacker, Thing target) => !IsCivilianTarget(target);

        internal static void Install(Harmony harmony)
        {
            try
            {
                foreach (Type patch in new[] { typeof(AttackSearch), typeof(AttackCast), typeof(AttackValidation), typeof(Prey),
                    typeof(Manhunter), typeof(ManualAttack), typeof(TurretOrder), typeof(ResidentSave) })
                    harmony.CreateClassProcessor(patch).Patch();
                Ready = true;
            }
            catch (Exception ex)
            {
                Log.Error("[RimHistory][DPS] Civilian targeting/identity initialization failed. Resident generation is unavailable. " + ex);
            }
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.BestAttackTarget))]
        private static class AttackSearch
        {
            private static void Prefix(ref Predicate<Thing> validator)
            {
                Predicate<Thing> prior = validator;
                validator = target => !IsCivilianTarget(target) && (prior == null || prior(target));
            }
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo),
            typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
        private static class AttackCast
        {
            private static bool Prefix(Verb __instance, LocalTargetInfo __0) =>
                !IsCivilianTarget(__0.Thing) || __instance.verbProps?.violent != true;
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(Verb), nameof(Verb.ValidateTarget), new[] { typeof(LocalTargetInfo), typeof(bool) })]
        private static class AttackValidation
        {
            private static bool Postfix(bool __result, Verb __instance, LocalTargetInfo __0) =>
                __result && (__instance.verbProps?.violent != true || !IsCivilianTarget(__0.Thing));
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(FoodUtility), "IsAcceptablePreyFor")]
        private static class Prey
        {
            private static bool Prefix(Pawn __1, ref bool __result)
            {
                if (!IsCivilianTarget(__1)) return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(JobGiver_Manhunter), "FindPawnTarget")]
        private static class Manhunter
        {
            private static void Postfix(ref Pawn __result)
            {
                if (IsCivilianTarget(__result)) __result = null;
            }
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
        private static class ManualAttack
        {
            private static bool Prefix(Job __0) => __0 == null
                || (__0.def != JobDefOf.AttackMelee && __0.def != JobDefOf.AttackStatic)
                || !IsCivilianTarget(__0.targetA.Thing);
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(Building_TurretGun), nameof(Building_TurretGun.OrderAttack))]
        private static class TurretOrder
        {
            private static bool Prefix(LocalTargetInfo __0) => !IsCivilianTarget(__0.Thing);
        }

        [HarmonyPatchCategory("DpsCivilian")]
        [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
        private static class ResidentSave
        {
            private static void Postfix(Pawn __instance)
            {
                if (Scribe.mode != LoadSaveMode.Saving && Scribe.mode != LoadSaveMode.LoadingVars) return;
                CivilianResidentIdentity.TryGetResidentRecord(__instance, out CivilianResidentRecord record);
                Scribe_Deep.Look(ref record, "rimHistoryDpsResident");
                if (Scribe.mode == LoadSaveMode.LoadingVars && record != null)
                    CivilianResidentIdentity.Register(__instance, record);
            }
        }
    }
}
