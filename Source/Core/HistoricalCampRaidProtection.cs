using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using Verse;

namespace RimHistory.Core
{
    /// <summary>
    /// Prevents mechanoid raids from interrupting a player camp established on
    /// the tile of an imminent historical event. Eligibility is inferred from
    /// the camp creation tick and the event's scheduled tick, so old saves work
    /// without adding serialized state.
    /// </summary>
    internal static class HistoricalCampRaidProtection
    {
        private const long PreparationWindowTicks = 15L * GenDate.TicksPerDay;
        private static readonly HashSet<string> loggedSuppressions = new HashSet<string>();

        public static bool ShouldSuppress(IncidentParms parms)
        {
            if (parms?.faction == null || parms.faction != Faction.OfMechanoids || parms.target == null)
                return false;

            Camp camp = parms.target as Camp;
            if (camp == null && parms.target is Map map)
                camp = map.Parent as Camp;
            if (camp == null || camp.Faction != Faction.OfPlayer || !camp.Tile.Valid)
                return false;

            HistoricalEventManager manager = HistoricalEventManager.Current;
            if (manager == null) return false;

            foreach (HistoricalEventInstance instance in manager.AllInstances)
            {
                if (instance == null || instance.targetTileId != (int)camp.Tile
                    || instance.state == HistoricalEventState.Completed)
                    continue;

                long leadTicks = instance.scheduledTick - camp.creationGameTicks;
                if (leadTicks < 0L || leadTicks > PreparationWindowTicks) continue;

                string key = camp.ID + ":" + instance.eventId + ":" + instance.scheduledTick;
                if (loggedSuppressions.Add(key))
                    Log.Message("[RimHistory] Suppressed a mechanoid attack against historical-preparation camp on Tile "
                        + camp.Tile + " for " + instance.eventId + ".");
                return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_RaidEnemy), "TryExecuteWorker")]
    internal static class HistoricalCampMechRaidPatch
    {
        private static bool Prefix(IncidentParms parms, ref bool __result)
        {
            if (!HistoricalCampRaidProtection.ShouldSuppress(parms)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_MechCluster), "TryExecuteWorker")]
    internal static class HistoricalCampMechClusterPatch
    {
        private static bool Prefix(IncidentParms parms, ref bool __result)
        {
            if (!HistoricalCampRaidProtection.ShouldSuppress(parms)) return true;
            __result = false;
            return false;
        }
    }
}
