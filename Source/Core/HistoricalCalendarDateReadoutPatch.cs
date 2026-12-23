using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Shows the active historical date in RimWorld's main date readout.</summary>
    [HarmonyPatch(typeof(GenDate), "DateReadoutStringAt", new[] { typeof(long), typeof(Vector2) })]
    internal static class HistoricalCalendarDateReadoutPatch
    {
        private const string TargetScenarioName = "先秦";

        private static void Postfix(long absTicks, ref string __result)
        {
            if (Find.Scenario == null || Find.Scenario.name != TargetScenarioName)
            {
                return;
            }

            __result = HistoricalCalendar.FormatDate(absTicks);
        }
    }

    [HarmonyPatch(typeof(Page_CreateWorldParams), "ResetFactionCounts")]
    internal static class EasternZhouFactionSelectionPatch
    {
        private static readonly HashSet<string> EasternZhouFactionDefs = new HashSet<string>
        {

            // 如果也要保留你自己的郑国派系，再加：
            "Faction_Royal",
            "Faction_Zheng",
            "Faction_Qin",
            "Faction_Chu",
            "Faction_Jin",
            "Faction_Qi",
            "Faction_Lu",
            "Faction_Wei",
            "Faction_Locals",
            "Faction_CivilOutlanderUnion"
        };

        private static readonly string[] AdditionalVanillaFactions =
        { "Pirate", "Insect", "Mechanoid", "Empire" };
        private static readonly HashSet<string> AdditionalVanillaFactionNames =
            new HashSet<string>(AdditionalVanillaFactions, System.StringComparer.Ordinal);

        private static void Postfix(ref List<FactionDef> ___factions)
        {
            if (___factions == null) return;
            if (Find.Scenario == null || Find.Scenario.name != "先秦")
            {
                ___factions.RemoveAll(faction => faction != null && EasternZhouFactionDefs.Contains(faction.defName));
            }
            else
            {
                ___factions.RemoveAll(faction => faction == null
                    || (!EasternZhouFactionDefs.Contains(faction.defName)
                        && !AdditionalVanillaFactionNames.Contains(faction.defName)));
                foreach (string defName in AdditionalVanillaFactions)
                {
                    FactionDef faction = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
                    if (faction != null && !___factions.Contains(faction)) ___factions.Add(faction);
                }
            }
        }
    }
}
