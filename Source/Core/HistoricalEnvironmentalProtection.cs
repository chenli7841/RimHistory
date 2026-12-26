using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalEnvironmentalProtectionDef : Def
    {
        public bool enabled = true;
        public float coldToleranceBonus = 60f;
        public bool immuneToHypothermia = true;
        public float heatToleranceBonus = 30f;
        public bool freezeFoodNeed = true;
        public bool freezeRestNeed = true;
        public bool freezeJoyNeed = true;
        public float minimumInitialFoodLevel = 0.8f;
        public float minimumInitialRestLevel = 0.8f;
        public float minimumInitialJoyLevel = 0.8f;
        public bool excludeFromRandomDiseaseIncidents = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (!IsFiniteNonNegative(coldToleranceBonus)) yield return "coldToleranceBonus must be a finite non-negative value.";
            if (!IsFiniteNonNegative(heatToleranceBonus)) yield return "heatToleranceBonus must be a finite non-negative value.";
            if (!IsNormalized(minimumInitialFoodLevel)) yield return "minimumInitialFoodLevel must be between 0 and 1.";
            if (!IsNormalized(minimumInitialRestLevel)) yield return "minimumInitialRestLevel must be between 0 and 1.";
            if (!IsNormalized(minimumInitialJoyLevel)) yield return "minimumInitialJoyLevel must be between 0 and 1.";
        }

        private static bool IsFiniteNonNegative(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        private static bool IsNormalized(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f && value <= 1f;
    }

    /// <summary>Fast runtime lookup backed by the persisted event actor rosters.</summary>
    internal static class HistoricalEnvironmentalProtectionUtility
    {
        private const string DefaultDefName = "HistoricalEnvironmentalProtection_Default";
        private static readonly HistoricalEnvironmentalProtectionDef FallbackDef =
            new HistoricalEnvironmentalProtectionDef();
        private static readonly Dictionary<Pawn, HistoricalEventInstance> EventByPawn =
            new Dictionary<Pawn, HistoricalEventInstance>();
        private static readonly Dictionary<Pawn, HistoricalEnvironmentalProtectionDef> DefByPawn =
            new Dictionary<Pawn, HistoricalEnvironmentalProtectionDef>();
        private static bool missingDefaultWarningLogged;

        public static void RebuildCache(HistoricalEventManager manager)
        {
            EventByPawn.Clear();
            DefByPawn.Clear();
            if (manager == null) return;
            foreach (HistoricalEventInstance instance in manager.AllInstances)
            {
                if (instance == null) continue;
                RefreshEvent(instance);
            }
        }

        public static void RegisterPawn(HistoricalEventInstance instance, Pawn pawn)
        {
            if (instance == null || pawn == null) return;
            HistoricalEnvironmentalProtectionDef def = ResolveDef(instance);
            if (def?.enabled != true || instance.state != HistoricalEventState.Active) return;

            EventByPawn[pawn] = instance;
            DefByPawn[pawn] = def;
            ApplyInitialNeedProtection(instance, pawn, def);
            RemoveHypothermia(pawn, def);
            ClearTemperatureStatCache(pawn);
        }

        public static void RefreshEvent(HistoricalEventInstance instance)
        {
            if (instance == null) return;
            HistoricalEnvironmentalProtectionDef def = ResolveDef(instance);
            HashSet<Pawn> registered = RegisteredPawns(instance);
            bool eventActive = instance.state == HistoricalEventState.Active
                || instance.state == HistoricalEventState.Resolving;
            foreach (Pawn pawn in registered)
            {
                if (pawn == null) continue;
                bool shouldRemain = def?.enabled == true && !pawn.Dead && !pawn.Destroyed
                    && (eventActive || (instance.state == HistoricalEventState.Completed
                        && pawn.Spawned && pawn.Map?.Tile.Valid == true
                        && (int)pawn.Map.Tile == instance.targetTileId));
                bool wasProtected = DefByPawn.ContainsKey(pawn);
                if (shouldRemain)
                {
                    EventByPawn[pawn] = instance;
                    DefByPawn[pawn] = def;
                    RemoveHypothermia(pawn, def);
                }
                else
                {
                    EventByPawn.Remove(pawn);
                    DefByPawn.Remove(pawn);
                }
                if (wasProtected != shouldRemain) ClearTemperatureStatCache(pawn);
            }
        }

        public static bool TryGetProtectionDef(Pawn pawn, out HistoricalEnvironmentalProtectionDef def)
        {
            def = null;
            if (pawn == null || pawn.Dead || pawn.Destroyed) return false;
            if (!DefByPawn.TryGetValue(pawn, out def) || def?.enabled != true) return false;
            if (!HistoricalReliefUtility.ShouldPreserveEnvironmentalProtection(pawn))
            {
                def = null;
                return false;
            }
            if (pawn.Faction?.IsPlayer == true)
            {
                UnregisterPawn(pawn);
                def = null;
                return false;
            }
            return true;
        }

        public static bool ShouldFreezeFood(Pawn pawn) =>
            HistoricalReliefUtility.TryGetActiveDef(pawn, out HistoricalReliefDef reliefDef)
                ? reliefDef.freezeFoodNeed
                : TryGetProtectionDef(pawn, out HistoricalEnvironmentalProtectionDef def) && def.freezeFoodNeed;
        public static bool ShouldFreezeRest(Pawn pawn) =>
            HistoricalReliefUtility.TryGetActiveDef(pawn, out HistoricalReliefDef reliefDef)
                ? reliefDef.freezeRestNeed
                : TryGetProtectionDef(pawn, out HistoricalEnvironmentalProtectionDef def) && def.freezeRestNeed;
        public static bool ShouldFreezeJoy(Pawn pawn) => TryGetProtectionDef(pawn, out HistoricalEnvironmentalProtectionDef def)
            && def.freezeJoyNeed;

        public static bool IsImmuneToHypothermia(Pawn pawn) => TryGetProtectionDef(pawn,
            out HistoricalEnvironmentalProtectionDef def) && def.immuneToHypothermia;

        private static void RemoveHypothermia(Pawn pawn, HistoricalEnvironmentalProtectionDef def)
        {
            if (pawn?.health?.hediffSet == null || def?.immuneToHypothermia != true) return;
            HediffDef hypothermia = DefDatabase<HediffDef>.GetNamedSilentFail("Hypothermia");
            if (hypothermia == null) return;
            foreach (Hediff existing in pawn.health.hediffSet.hediffs
                .Where(hediff => hediff?.def == hypothermia).ToList())
                pawn.health.RemoveHediff(existing);
        }

        public static void OnPawnDespawned(Pawn pawn)
        {
            if (pawn == null || !EventByPawn.TryGetValue(pawn, out HistoricalEventInstance instance)) return;
            if (instance?.state == HistoricalEventState.Completed) UnregisterPawn(pawn);
        }

        public static void UnregisterPawn(Pawn pawn)
        {
            if (pawn == null) return;
            bool removed = EventByPawn.Remove(pawn);
            removed |= DefByPawn.Remove(pawn);
            if (removed && !pawn.Destroyed) ClearTemperatureStatCache(pawn);
        }

        private static void ClearTemperatureStatCache(Pawn pawn)
        {
            if (pawn == null) return;
            StatDefOf.ComfyTemperatureMin?.Worker?.ClearCacheForThing(pawn);
            StatDefOf.ComfyTemperatureMax?.Worker?.ClearCacheForThing(pawn);
        }

        public static string Inspect(Pawn pawn)
        {
            if (pawn == null) return "Select a pawn first.";
            bool active = TryGetProtectionDef(pawn, out HistoricalEnvironmentalProtectionDef def);
            HistoricalEventInstance instance = active && EventByPawn.TryGetValue(pawn, out HistoricalEventInstance found)
                ? found : null;
            return "Pawn=" + pawn.LabelShort + " id=" + pawn.thingIDNumber
                + " event=" + (instance?.eventId ?? "none") + " actor="
                + (HistoricalCinematicManager.Current?.GetRegisteredActorId(pawn) ?? instance?.historicalCharacters?
                    .FirstOrDefault(character => character?.pawn == pawn)?.uniqueId ?? "none")
                + " active=" + active + " def=" + (def?.defName ?? "none")
                + " cold=" + (def?.coldToleranceBonus ?? 0f) + " heat=" + (def?.heatToleranceBonus ?? 0f)
                + " comfyMin=" + pawn.GetStatValue(StatDefOf.ComfyTemperatureMin)
                + " comfyMax=" + pawn.GetStatValue(StatDefOf.ComfyTemperatureMax)
                + " hypothermiaImmune=" + (active && def.immuneToHypothermia)
                + " hypothermiaPresent=" + (pawn.health?.hediffSet?.hediffs.Any(hediff =>
                    hediff?.def == DefDatabase<HediffDef>.GetNamedSilentFail("Hypothermia")) == true)
                + " food=" + (active && def.freezeFoodNeed && pawn.needs?.food != null)
                + " rest=" + (active && def.freezeRestNeed && pawn.needs?.rest != null)
                + " joy=" + (active && def.freezeJoyNeed && pawn.needs?.joy != null)
                + " randomDiseaseExcluded=" + (active && def.excludeFromRandomDiseaseIncidents);
        }

        private static void ApplyInitialNeedProtection(HistoricalEventInstance instance, Pawn pawn,
            HistoricalEnvironmentalProtectionDef def)
        {
            instance.initialNeedProtectionAppliedPawns = instance.initialNeedProtectionAppliedPawns ?? new List<Pawn>();
            if (instance.initialNeedProtectionAppliedPawns.Contains(pawn)) return;
            if (pawn.needs?.food != null)
                pawn.needs.food.CurLevelPercentage = Math.Max(pawn.needs.food.CurLevelPercentage, def.minimumInitialFoodLevel);
            if (pawn.needs?.rest != null)
                pawn.needs.rest.CurLevelPercentage = Math.Max(pawn.needs.rest.CurLevelPercentage, def.minimumInitialRestLevel);
            if (pawn.needs?.joy != null)
                pawn.needs.joy.CurLevelPercentage = Math.Max(pawn.needs.joy.CurLevelPercentage, def.minimumInitialJoyLevel);
            instance.initialNeedProtectionAppliedPawns.Add(pawn);
        }

        private static HistoricalEnvironmentalProtectionDef ResolveDef(HistoricalEventInstance instance)
        {
            HistoricalEventDef eventDef = instance?.Definition;
            HistoricalEnvironmentalProtectionDef configured = eventDef?.environmentalProtectionDef;
            configured = configured ?? DefDatabase<HistoricalEnvironmentalProtectionDef>.GetNamedSilentFail(DefaultDefName);
            if (configured == null)
            {
                if (!missingDefaultWarningLogged)
                {
                    Log.Warning("[RimHistory] Default historical environmental protection Def is missing. Built-in safe values are being used.");
                    missingDefaultWarningLogged = true;
                }
                configured = FallbackDef;
            }
            configured.coldToleranceBonus = SafeNonNegative(configured.coldToleranceBonus, 60f);
            configured.heatToleranceBonus = SafeNonNegative(configured.heatToleranceBonus, 30f);
            configured.minimumInitialFoodLevel = SafeNormalized(configured.minimumInitialFoodLevel, 0.8f);
            configured.minimumInitialRestLevel = SafeNormalized(configured.minimumInitialRestLevel, 0.8f);
            configured.minimumInitialJoyLevel = SafeNormalized(configured.minimumInitialJoyLevel, 0.8f);
            return configured;
        }

        private static float SafeNonNegative(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? fallback : value;
        private static float SafeNormalized(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(0f, Math.Min(1f, value));

        private static HashSet<Pawn> RegisteredPawns(HistoricalEventInstance instance)
        {
            HashSet<Pawn> pawns = new HashSet<Pawn>();
            foreach (Pawn pawn in HistoricalCinematicManager.Current?.GetRegisteredActorsForEvent(instance.eventId)
                ?? Enumerable.Empty<Pawn>())
                if (pawn != null) pawns.Add(pawn);
            foreach (Pawn pawn in instance.historicalArmyPawns ?? new List<Pawn>())
                if (pawn != null) pawns.Add(pawn);
            foreach (HistoricalArmyRuntime army in instance.armies ?? new List<HistoricalArmyRuntime>())
                foreach (Pawn pawn in army?.members ?? new List<Pawn>())
                    if (pawn != null) pawns.Add(pawn);
            foreach (HistoricalCharacterRuntime character in instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>())
                if (character?.pawn != null) pawns.Add(character.pawn);
            return pawns;
        }
    }

    [StaticConstructorOnStartup]
    internal static class HistoricalEnvironmentalProtectionStatPartInstaller
    {
        static HistoricalEnvironmentalProtectionStatPartInstaller()
        {
            AddPart("ComfyTemperatureMin", new StatPart_HistoricalColdTolerance());
            AddPart("ComfyTemperatureMax", new StatPart_HistoricalHeatTolerance());
        }

        private static void AddPart(string statName, StatPart part)
        {
            StatDef stat = DefDatabase<StatDef>.GetNamedSilentFail(statName);
            if (stat == null)
            {
                Log.Warning("[RimHistory] Historical environmental protection could not find stat " + statName + ".");
                return;
            }
            stat.parts = stat.parts ?? new List<StatPart>();
            if (!stat.parts.Any(existing => existing.GetType() == part.GetType())) stat.parts.Add(part);
        }
    }

    public sealed class StatPart_HistoricalColdTolerance : StatPart
    {
        public override void TransformValue(StatRequest request, ref float value)
        {
            if (HistoricalEnvironmentalProtectionUtility.TryGetProtectionDef(request.Pawn,
                out HistoricalEnvironmentalProtectionDef def)) value -= def.coldToleranceBonus;
        }
        public override string ExplanationPart(StatRequest request) =>
            HistoricalEnvironmentalProtectionUtility.TryGetProtectionDef(request.Pawn,
                out HistoricalEnvironmentalProtectionDef def) ? "历史角色环境保护：-" + def.coldToleranceBonus + "°C" : null;
    }

    public sealed class StatPart_HistoricalHeatTolerance : StatPart
    {
        public override void TransformValue(StatRequest request, ref float value)
        {
            if (HistoricalEnvironmentalProtectionUtility.TryGetProtectionDef(request.Pawn,
                out HistoricalEnvironmentalProtectionDef def)) value += def.heatToleranceBonus;
        }
        public override string ExplanationPart(StatRequest request) =>
            HistoricalEnvironmentalProtectionUtility.TryGetProtectionDef(request.Pawn,
                out HistoricalEnvironmentalProtectionDef def) ? "历史角色环境保护：+" + def.heatToleranceBonus + "°C" : null;
    }

    internal static class HistoricalNeedProtectionPatches
    {
        private static float Snapshot(Need need, Pawn pawn, bool enabled)
        {
            return enabled && need != null && HistoricalEnvironmentalProtectionUtility.TryGetProtectionDef(pawn,
                out HistoricalEnvironmentalProtectionDef def) ? need.CurLevel : float.NaN;
        }

        private static void RestoreNaturalFall(Need need, float before)
        {
            if (need != null && !float.IsNaN(before) && need.CurLevel < before) need.CurLevel = before;
        }

        [HarmonyPatch(typeof(Need_Food), "NeedInterval")]
        private static class FoodNeedPatch
        {
            private static void Prefix(Need_Food __instance, Pawn ___pawn, out float __state) =>
                __state = Snapshot(__instance, ___pawn, HistoricalEnvironmentalProtectionUtility.ShouldFreezeFood(___pawn));
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Need_Food __instance, float __state) => RestoreNaturalFall(__instance, __state);
        }

        [HarmonyPatch(typeof(Need_Rest), "NeedInterval")]
        private static class RestNeedPatch
        {
            private static void Prefix(Need_Rest __instance, Pawn ___pawn, out float __state) =>
                __state = Snapshot(__instance, ___pawn, HistoricalEnvironmentalProtectionUtility.ShouldFreezeRest(___pawn));
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Need_Rest __instance, float __state) => RestoreNaturalFall(__instance, __state);
        }

        [HarmonyPatch(typeof(Need_Joy), "NeedInterval")]
        private static class JoyNeedPatch
        {
            private static void Prefix(Need_Joy __instance, Pawn ___pawn, out float __state) =>
                __state = Snapshot(__instance, ___pawn, HistoricalEnvironmentalProtectionUtility.ShouldFreezeJoy(___pawn));
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Need_Joy __instance, float __state) => RestoreNaturalFall(__instance, __state);
        }

        [HarmonyPatch(typeof(IncidentWorker_DiseaseHuman), "PotentialVictimCandidates")]
        private static class RandomHumanDiseaseCandidatePatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref IEnumerable<Pawn> __result)
            {
                if (__result == null) return;
                __result = __result.Where(pawn =>
                    !HistoricalEnvironmentalProtectionUtility.TryGetProtectionDef(pawn,
                        out HistoricalEnvironmentalProtectionDef def) || !def.excludeFromRandomDiseaseIncidents);
            }
        }

        [HarmonyPatch(typeof(Thing), "DeSpawn")]
        private static class HistoricalPawnDespawnPatch
        {
            private static void Postfix(Thing __instance) =>
                HistoricalEnvironmentalProtectionUtility.OnPawnDespawned(__instance as Pawn);
        }

        [HarmonyPatch(typeof(HediffGiver_Hypothermia), "OnIntervalPassed")]
        private static class HistoricalHypothermiaGiverPatch
        {
            private static bool Prefix(Pawn pawn) =>
                !HistoricalEnvironmentalProtectionUtility.IsImmuneToHypothermia(pawn);
        }

        [HarmonyPatch(typeof(HediffSet), "AddDirect")]
        private static class HistoricalHypothermiaAddPatch
        {
            private static bool Prefix(HediffSet __instance, Hediff hediff)
            {
                if (hediff?.def?.defName != "Hypothermia") return true;
                return !HistoricalEnvironmentalProtectionUtility.IsImmuneToHypothermia(__instance?.pawn);
            }
        }
    }
}
