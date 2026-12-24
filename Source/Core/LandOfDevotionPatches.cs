using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    internal static class LandOfDevotionUtility
    {
        private const float CurrentPartnerOpinionBonus = 20f;
        private const float RomanceFactor = 0.1f;

        public static bool IsOnLandOfDevotion(Pawn pawn)
        {
            if (pawn == null || !pawn.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsLandOfDevotionTile((int)pawn.Tile) == true;
        }

        public static bool IsCurrentPartner(Pawn first, Pawn second)
        {
            if (first?.relations == null || second == null) return false;
            return first.relations.DirectRelationExists(PawnRelationDefOf.Lover, second)
                || first.relations.DirectRelationExists(PawnRelationDefOf.Fiance, second)
                || first.relations.DirectRelationExists(PawnRelationDefOf.Spouse, second);
        }

        public static bool HasCurrentPartner(Pawn pawn)
        {
            if (pawn?.relations == null) return false;
            return pawn.relations.DirectRelations.Exists(relation => relation != null
                && (relation.def == PawnRelationDefOf.Lover || relation.def == PawnRelationDefOf.Fiance
                    || relation.def == PawnRelationDefOf.Spouse));
        }

        public static bool PairIsAffected(Pawn first, Pawn second) =>
            (IsOnLandOfDevotion(first) || IsOnLandOfDevotion(second)) && first != second;

        public static float PartnerOpinionBonus => CurrentPartnerOpinionBonus;
        public static float ThirdPartyRomanceFactor => RomanceFactor;
    }

    /// <summary>Adds local opinion only to current romantic partners.</summary>
    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.OpinionOf))]
    internal static class LandOfDevotionPartnerOpinionPatch
    {
        private static void Postfix(Pawn ___pawn, Pawn other, ref int __result)
        {
            Pawn owner = ___pawn;
            if (LandOfDevotionUtility.PairIsAffected(owner, other)
                && LandOfDevotionUtility.IsCurrentPartner(owner, other))
                __result += (int)LandOfDevotionUtility.PartnerOpinionBonus;
        }
    }

    /// <summary>Reduces romance pursuit towards a third party while leaving single-single courtship unchanged.</summary>
    [HarmonyPatch(typeof(InteractionWorker_RomanceAttempt), nameof(InteractionWorker_RomanceAttempt.RandomSelectionWeight))]
    internal static class LandOfDevotionRomanceWeightPatch
    {
        private static void Postfix(Pawn initiator, Pawn recipient, ref float __result)
        {
            if (LandOfDevotionUtility.PairIsAffected(initiator, recipient)
                && !LandOfDevotionUtility.IsCurrentPartner(initiator, recipient)
                && (LandOfDevotionUtility.HasCurrentPartner(initiator)
                    || LandOfDevotionUtility.HasCurrentPartner(recipient)))
                __result *= LandOfDevotionUtility.ThirdPartyRomanceFactor;
        }
    }

    /// <summary>Reduces a partnered recipient's acceptance of romance attempts from third parties.</summary>
    [HarmonyPatch(typeof(InteractionWorker_RomanceAttempt), "SuccessChance")]
    internal static class LandOfDevotionRomanceAcceptancePatch
    {
        private static void Postfix(Pawn initiator, Pawn recipient, ref float __result)
        {
            if (LandOfDevotionUtility.PairIsAffected(initiator, recipient)
                && !LandOfDevotionUtility.IsCurrentPartner(initiator, recipient)
                && LandOfDevotionUtility.HasCurrentPartner(recipient))
                __result *= LandOfDevotionUtility.ThirdPartyRomanceFactor;
        }
    }

    /// <summary>Reduces breakup and divorce initiation between established partners on marked tiles.</summary>
    [HarmonyPatch(typeof(InteractionWorker_Breakup), nameof(InteractionWorker_Breakup.RandomSelectionWeight))]
    internal static class LandOfDevotionBreakupWeightPatch
    {
        private static void Postfix(Pawn initiator, Pawn recipient, ref float __result)
        {
            if (LandOfDevotionUtility.PairIsAffected(initiator, recipient)
                && LandOfDevotionUtility.IsCurrentPartner(initiator, recipient))
                __result *= LandOfDevotionUtility.ThirdPartyRomanceFactor;
        }
    }
}
