using System;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public static class CivilianFactionService
    {
        public static Faction GetCivilianFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail("HRW_CivilianPopulation");
            FactionManager manager = Find.World?.factionManager;
            if (def == null || manager == null || !CivilianTargetingPolicy.Ready) return null;
            Faction faction = manager.FirstFactionOfDef(def);
            if (faction != null) return faction;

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
            return faction;
        }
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
