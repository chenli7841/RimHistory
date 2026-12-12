using HarmonyLib;
using System.Collections;
using System.Reflection;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Overrides only the inherited starting-pawn count for the Eastern Zhou scenario.</summary>
    [HarmonyPatch]
    internal static class EasternZhouStartingPawnCountPatch
    {
        private const string ScenarioDefName = "Scenario_EasternZhou";

        private static bool Prepare()
        {
            MethodBase target = FindTargetMethod();
            if (target != null) return true;
            Log.Warning("[RimHistory] Could not patch ScenarioDef.ResolveReferences; Eastern Zhou starting pawn count remains unchanged.");
            return false;
        }

        private static MethodBase TargetMethod()
        {
            return FindTargetMethod();
        }

        private static MethodBase FindTargetMethod()
        {
            System.Type scenarioDefType = AccessTools.TypeByName("RimWorld.ScenarioDef");
            return scenarioDefType == null ? null : AccessTools.Method(scenarioDefType, "ResolveReferences");
        }

        private static void Postfix(object __instance)
        {
            if (!(__instance is Def scenarioDef) || scenarioDef.defName != ScenarioDefName) return;

            object scenario = AccessTools.Field(scenarioDef.GetType(), "scenario")?.GetValue(scenarioDef)
                ?? AccessTools.Property(scenarioDef.GetType(), "scenario")?.GetValue(scenarioDef, null);
            object partsValue = scenario == null ? null
                : AccessTools.Field(scenario.GetType(), "parts")?.GetValue(scenario)
                    ?? AccessTools.Property(scenario.GetType(), "parts")?.GetValue(scenario, null);
            if (!(partsValue is IEnumerable parts)) return;

            foreach (object part in parts)
            {
                if (part == null || part.GetType().Name != "ScenPart_ConfigPage_ConfigureStartingPawns") continue;
                FieldInfo countField = AccessTools.Field(part.GetType(), "pawnCount");
                if (countField != null && countField.FieldType == typeof(int))
                {
                    countField.SetValue(part, 4);
                    return;
                }
                PropertyInfo countProperty = AccessTools.Property(part.GetType(), "pawnCount");
                if (countProperty?.PropertyType == typeof(int) && countProperty.GetSetMethod(true) != null)
                {
                    countProperty.GetSetMethod(true).Invoke(part, new object[] { 4 });
                    return;
                }
                Log.Warning("[RimHistory] Could not set the starting pawn count for Scenario_EasternZhou: pawnCount member not found.");
                return;
            }
            Log.Warning("[RimHistory] Could not set the starting pawn count for Scenario_EasternZhou: starting pawn configuration part not found.");
        }
    }
}
