using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    internal static class EnduringKnowledgeUtility
    {
        private const float SkillDecayFactor = 0.25f;

        public static bool AppliesTo(Pawn pawn)
        {
            if (pawn == null || !pawn.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsEnduringKnowledgeTile((int)pawn.Tile) == true;
        }

        public static float DecayFactor => SkillDecayFactor;
    }

    /// <summary>Reduces negative skill XP changes to one quarter on marked tiles.</summary>
    [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Learn))]
    internal static class EnduringKnowledgeSkillDecayPatch
    {
        private static void Prefix(SkillRecord __instance, ref float xp, Pawn ___pawn)
        {
            if (xp < 0f && EnduringKnowledgeUtility.AppliesTo(___pawn))
                xp *= EnduringKnowledgeUtility.DecayFactor;
        }
    }
}
