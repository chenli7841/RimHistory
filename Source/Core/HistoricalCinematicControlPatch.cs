using HarmonyLib;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    /// <summary>Prevents autonomous job selection only for actors registered to a live HCE instance.</summary>
    [HarmonyPatch(typeof(Pawn_JobTracker), "TryFindAndStartJob")]
    internal static class HistoricalCinematicJobSelectionPatch
    {
        private static bool Prefix(Pawn ___pawn) => !HistoricalCinematicManager.IsControlled(___pawn);
    }
}
