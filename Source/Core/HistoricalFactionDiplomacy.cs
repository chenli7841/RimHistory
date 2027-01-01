using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Locks ordinary player diplomacy with historical factions without touching historical-vs-historical relations.</summary>
    internal static class HistoricalFactionDiplomacy
    {
        private const long EnforceInterval = 60;
        private static long lastEnforceTick = -1;
        private static readonly HashSet<string> EnforcedRelationKeys = new HashSet<string>();

        private static Faction PlayerFaction() => Faction.OfPlayer
            ?? Find.World?.factionManager?.AllFactionsListForReading?
                .FirstOrDefault(faction => faction?.def?.defName == "PlayerColony");

        public static bool IsPlayerHistoricalPair(Faction first, Faction second)
        {
            Faction player = PlayerFaction();
            return player != null && first != null && second != null && first != second
                && ((first == player && HistoricalPopulationController.IsHistoricalFactionDef(second.def))
                    || (second == player && HistoricalPopulationController.IsHistoricalFactionDef(first.def)));
        }

        public static void Tick()
        {
            long now = Find.TickManager?.TicksAbs ?? -1;
            if (now < 0 || (lastEnforceTick >= 0 && now - lastEnforceTick < EnforceInterval)) return;
            lastEnforceTick = now;
            EnforceAllPlayerRelations();
        }

        /// <summary>Applies the peaceful player-to-historical-faction baseline immediately before a historical scene.</summary>
        public static void EnforceNow()
        {
            lastEnforceTick = Find.TickManager?.TicksAbs ?? lastEnforceTick;
            EnforceAllPlayerRelations();
        }

        private static void EnforceAllPlayerRelations()
        {
            Faction player = PlayerFaction();
            IEnumerable<Faction> factions = Find.FactionManager?.AllFactionsListForReading;
            if (player == null || factions == null) return;
            foreach (Faction faction in factions)
                if (IsPlayerHistoricalPair(player, faction)) ForceNeutral(player, faction);
        }

        private static void ForceNeutral(Faction player, Faction historical)
        {
            try
            {
                FactionRelation relation = player.RelationWith(historical, false);
                if (relation == null) return;
                bool changed = relation.kind != FactionRelationKind.Neutral;
                relation.kind = FactionRelationKind.Neutral;
                if (changed)
                {
                    string key = player.GetUniqueLoadID() + ":" + historical.GetUniqueLoadID();
                    if (EnforcedRelationKeys.Add(key))
                        Log.Message("[RimHistory] Locked player diplomacy with historical faction '"
                            + historical.def.defName + "' to neutral.");
                }
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not enforce neutral relations with historical faction '"
                    + historical?.def?.defName + "': " + exception.Message);
            }
        }

        private static bool HasHistoricalPlayerPair(object instance, object[] args)
        {
            List<Faction> factions = new List<Faction>();
            if (instance is Faction faction) factions.Add(faction);
            factions.AddRange((args ?? Array.Empty<object>()).OfType<Faction>());
            Faction player = PlayerFaction();
            return player != null && factions.Contains(player)
                && factions.Any(other => other != player
                    && HistoricalPopulationController.IsHistoricalFactionDef(other.def));
        }

        private static Faction IncidentFaction(object parms)
        {
            if (parms == null) return null;
            Type type = parms.GetType();
            return AccessTools.Field(type, "faction")?.GetValue(parms) as Faction
                ?? AccessTools.Property(type, "faction")?.GetValue(parms, null) as Faction;
        }

        [HarmonyPatch]
        private static class FactionRelationQueryPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Faction)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "RelationWith" && !method.IsAbstract
                    && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(Faction)));

            private static void Postfix(Faction __instance, object[] __args, object __result)
            {
                Faction other = __args?.OfType<Faction>().FirstOrDefault();
                if (__result is FactionRelation relation && IsPlayerHistoricalPair(__instance, other))
                    relation.kind = FactionRelationKind.Neutral;
            }
        }

        [HarmonyPatch(typeof(GenHostility), "HostileTo", new[] { typeof(Thing), typeof(Faction) })]
        private static class HistoricalThingHostilityQueryPatch
        {
            private static bool Prefix(Thing t, Faction fac, ref bool __result)
            {
                if (t == null || !IsPlayerHistoricalPair(t.Faction, fac)) return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(GenHostility), "HostileTo", new[] { typeof(Thing), typeof(Thing) })]
        private static class HistoricalThingPairHostilityQueryPatch
        {
            private static bool Prefix(Thing a, Thing b, ref bool __result)
            {
                if (a == null || b == null || !IsPlayerHistoricalPair(a.Faction, b.Faction)) return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch]
        private static class HistoricalPlayerGoodwillPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Faction)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "GoodwillWith" && method.ReturnType == typeof(int)
                    && !method.IsAbstract
                    && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(Faction)));

            private static void Postfix(Faction __instance, object[] __args, ref int __result)
            {
                Faction other = __args?.OfType<Faction>().FirstOrDefault();
                if (IsPlayerHistoricalPair(__instance, other)) __result = 0;
            }
        }

        [HarmonyPatch]
        private static class FactionRelationMutationPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Faction)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => !method.IsAbstract
                    && (method.Name == "TryAffectGoodwillWith" || method.Name == "TrySetRelationKind"
                        || method.Name == "TryMakePeace" || method.Name == "TryMakeHostile"
                        || method.Name == "SetRelation")
                    && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(Faction)));

            private static bool Prefix(Faction __instance, object[] __args) =>
                !HasHistoricalPlayerPair(__instance, __args);

            private static void Postfix(Faction __instance, object[] __args)
            {
                Faction other = __args?.OfType<Faction>().FirstOrDefault();
                Faction player = PlayerFaction();
                if (IsPlayerHistoricalPair(__instance, other)) ForceNeutral(player, other);
                else if (IsPlayerHistoricalPair(other, __instance)) ForceNeutral(player, __instance);
            }
        }

        [HarmonyPatch]
        private static class HistoricalFactionIncidentPatch
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                Type baseType = AccessTools.TypeByName("RimWorld.IncidentWorker");
                if (baseType == null) yield break;
                foreach (Type type in baseType.Assembly.GetTypes())
                {
                    if (type.IsAbstract || !baseType.IsAssignableFrom(type)) continue;
                    foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                        | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                        if (method.Name == "TryExecute" && !method.IsAbstract
                            && method.GetParameters().Length == 1
                            && method.GetParameters()[0].ParameterType.Name == "IncidentParms")
                            yield return method;
                }
            }

            private static bool Prefix(object[] __args, ref bool __result)
            {
                Faction faction = IncidentFaction(__args?.FirstOrDefault());
                if (faction == null || !HistoricalPopulationController.IsHistoricalFactionDef(faction.def))
                    return true;
                __result = false;
                return false;
            }
        }
    }
}
