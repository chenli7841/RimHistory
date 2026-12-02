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
        private static bool applyingGoodwillCorrection;
        private static readonly HashSet<string> EnforcedRelationKeys = new HashSet<string>();

        public static bool IsPlayerHistoricalPair(Faction first, Faction second) =>
            first != null && second != null && first != second
            && ((first == Faction.OfPlayer && HistoricalPopulationController.IsHistoricalFactionDef(second.def))
                || (second == Faction.OfPlayer && HistoricalPopulationController.IsHistoricalFactionDef(first.def)));

        public static void Tick()
        {
            long now = Find.TickManager?.TicksAbs ?? -1;
            if (now < 0 || (lastEnforceTick >= 0 && now - lastEnforceTick < EnforceInterval)) return;
            lastEnforceTick = now;
            Faction player = Faction.OfPlayer;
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
                int goodwill = GetGoodwill(player, historical, relation);
                bool changed = goodwill != 0 || relation.kind != FactionRelationKind.Neutral;
                if (goodwill != 0) AdjustGoodwill(player, historical, -goodwill);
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

        private static int GetGoodwill(Faction player, Faction historical, FactionRelation relation)
        {
            MemberInfo member = FindGoodwillMember(relation.GetType());
            if (member is FieldInfo field && field.GetValue(relation) is int fieldValue) return fieldValue;
            if (member is PropertyInfo property && property.GetValue(relation, null) is int propertyValue)
                return propertyValue;
            MethodInfo getter = typeof(Faction).GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.Instance)
                .FirstOrDefault(method => method.Name == "GoodwillWith" && method.ReturnType == typeof(int)
                    && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(Faction)));
            if (getter != null)
            {
                object[] args = getter.GetParameters().Select(parameter =>
                    parameter.ParameterType == typeof(Faction) ? (object)historical
                    : parameter.HasDefaultValue ? parameter.DefaultValue
                    : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
                    .ToArray();
                return (int)getter.Invoke(player, args);
            }
            return 0;
        }

        private static void AdjustGoodwill(Faction player, Faction historical, int amount)
        {
            if (amount == 0) return;
            MethodInfo setter = typeof(Faction).GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.Instance)
                .FirstOrDefault(method => method.Name == "TryAffectGoodwillWith"
                    && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(Faction))
                    && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(int)));
            if (setter == null) return;
            object[] args = setter.GetParameters().Select(parameter =>
                parameter.ParameterType == typeof(Faction) ? (object)historical
                : parameter.ParameterType == typeof(int) ? amount
                : parameter.ParameterType == typeof(bool) ? (object)false
                : parameter.HasDefaultValue ? parameter.DefaultValue
                : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
                .ToArray();
            applyingGoodwillCorrection = true;
            try { setter.Invoke(player, args); }
            finally { applyingGoodwillCorrection = false; }
        }

        private static MemberInfo FindGoodwillMember(Type type)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField("goodwill", BindingFlags.Instance | BindingFlags.Public
                    | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null && field.FieldType == typeof(int)) return field;
                PropertyInfo property = current.GetProperty("goodwill", BindingFlags.Instance | BindingFlags.Public
                    | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property != null && property.PropertyType == typeof(int)) return property;
            }
            return null;
        }

        private static bool HasHistoricalPlayerPair(object instance, object[] args)
        {
            List<Faction> factions = new List<Faction>();
            if (instance is Faction faction) factions.Add(faction);
            factions.AddRange((args ?? Array.Empty<object>()).OfType<Faction>());
            return factions.Contains(Faction.OfPlayer)
                && factions.Any(other => other != Faction.OfPlayer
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
                {
                    int goodwill = GetGoodwill(__instance == Faction.OfPlayer ? __instance : other,
                        __instance == Faction.OfPlayer ? other : __instance, relation);
                    if (goodwill != 0)
                        AdjustGoodwill(__instance == Faction.OfPlayer ? __instance : other,
                            __instance == Faction.OfPlayer ? other : __instance, -goodwill);
                    relation.kind = FactionRelationKind.Neutral;
                }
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
                applyingGoodwillCorrection || !HasHistoricalPlayerPair(__instance, __args);

            private static void Postfix(Faction __instance, object[] __args)
            {
                Faction other = __args?.OfType<Faction>().FirstOrDefault();
                if (IsPlayerHistoricalPair(__instance, other)) ForceNeutral(Faction.OfPlayer, other);
                else if (IsPlayerHistoricalPair(other, __instance)) ForceNeutral(Faction.OfPlayer, __instance);
            }
        }

        [HarmonyPatch]
        private static class FactionTradePatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Faction)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "CanTradeWith" && !method.IsAbstract
                    && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(Faction)));

            private static bool Prefix(Faction __instance, object[] __args, ref bool __result)
            {
                Faction other = __args?.OfType<Faction>().FirstOrDefault();
                if (!IsPlayerHistoricalPair(__instance, other)) return true;
                __result = false;
                return false;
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
