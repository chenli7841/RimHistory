using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    internal static class PsychicSanctuaryUtility
    {
        public static bool Protects(Pawn pawn)
        {
            if (pawn == null || !pawn.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsPsychicSanctuaryTile((int)pawn.Tile) == true;
        }
    }

    /// <summary>Suppresses negative psychic-drone stages while leaving the positive soothe stage intact.</summary>
    [HarmonyPatch(typeof(ThoughtWorker_PsychicDrone), "CurrentStateInternal")]
    internal static class PsychicSanctuaryPsychicDronePatch
    {
        private static void Postfix(Pawn p, ref ThoughtState __result)
        {
            if (PsychicSanctuaryUtility.Protects(p) && __result.Active && __result.StageIndex > 0)
                __result = ThoughtState.Inactive;
        }
    }

    /// <summary>The Anomaly hate chant is also a negative psychic drone and is neutralized in the sanctuary.</summary>
    [HarmonyPatch(typeof(ThoughtWorker_HateChantDrone), "CurrentStateInternal")]
    internal static class PsychicSanctuaryHateChantPatch
    {
        private static void Postfix(Pawn p, ref ThoughtState __result)
        {
            if (PsychicSanctuaryUtility.Protects(p))
                __result = ThoughtState.Inactive;
        }
    }
}
