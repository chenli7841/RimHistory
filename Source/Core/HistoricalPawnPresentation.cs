using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalPawnLabelMode
    {
        ShowAll,
        ImportantOnly,
        HideAll
    }

    /// <summary>Small, participant-record-backed rules for military names and map labels.</summary>
    public static class HistoricalPawnPresentationUtility
    {
        internal static Pawn MapLabelPawn;

        public static void MigrateLegacyParticipantNames(IEnumerable<HistoricalEventInstance> instances)
        {
            foreach (HistoricalEventInstance instance in instances ?? Enumerable.Empty<HistoricalEventInstance>())
            {
                HistoricalEventDef eventDef = instance?.Definition;
                if (instance == null || eventDef?.armies == null) continue;
                foreach (HistoricalArmyRuntime runtime in instance.armies ?? new List<HistoricalArmyRuntime>())
                {
                    HistoricalArmyDef armyDef = eventDef.armies.FirstOrDefault(def => def?.armyId == runtime?.armyId);
                    if (runtime == null || armyDef == null) continue;
                    HashSet<Pawn> characterPawns = new HashSet<Pawn>((instance.historicalCharacters
                        ?? new List<HistoricalCharacterRuntime>()).Where(character => character?.pawn != null)
                        .Select(character => character.pawn));
                    HashSet<Pawn> assigned = new HashSet<Pawn>();

                    foreach (HistoricalArmyPawnGroup group in armyDef.pawnGroups ?? new List<HistoricalArmyPawnGroup>())
                    {
                        if (group?.pawnKindDef == null || group.displayName.NullOrEmpty() || group.count <= 0) continue;
                        IEnumerable<Pawn> candidates = runtime.members ?? new List<Pawn>();
                        if (!string.IsNullOrWhiteSpace(group.battleGroupId)
                            && group.battleGroupId == armyDef.reserveBattleGroupId)
                            candidates = runtime.reserveMembers ?? new List<Pawn>();
                        else if (!string.IsNullOrWhiteSpace(group.battleGroupId)
                            && group.battleGroupId == armyDef.secondaryReserveBattleGroupId)
                            candidates = runtime.secondaryReserveMembers ?? new List<Pawn>();
                        else
                            candidates = candidates.Where(pawn => !(runtime.reserveMembers?.Contains(pawn) ?? false)
                                && !(runtime.secondaryReserveMembers?.Contains(pawn) ?? false));

                        foreach (Pawn pawn in candidates.Where(pawn => pawn != null && !characterPawns.Contains(pawn)
                                && !assigned.Contains(pawn) && pawn.kindDef == group.pawnKindDef)
                            .Take(group.count))
                        {
                            ApplyLegacyName(instance, pawn, group.displayName, "Default");
                            assigned.Add(pawn);
                        }
                    }

                    foreach (HistoricalReinforcementGroup group in armyDef.reinforcementPawnGroups
                        ?? new List<HistoricalReinforcementGroup>())
                    {
                        if (group?.pawnKindDef == null || group.displayName.NullOrEmpty()) continue;
                        foreach (Pawn pawn in (runtime.members ?? new List<Pawn>()).Where(pawn => pawn != null
                                && !characterPawns.Contains(pawn) && !assigned.Contains(pawn)
                                && pawn.kindDef == group.pawnKindDef)
                            .ToList())
                        {
                            ApplyLegacyName(instance, pawn, group.displayName, "Default");
                            assigned.Add(pawn);
                        }
                    }
                }

                foreach (HistoricalCharacterRuntime character in instance.historicalCharacters
                    ?? new List<HistoricalCharacterRuntime>())
                {
                    HistoricalCharacterDef def = eventDef.historicalCharacters?.FirstOrDefault(item =>
                        item?.uniqueId == character?.uniqueId);
                    if (character?.pawn == null || def == null) continue;
                    ApplyLegacyName(instance, character.pawn,
                        def.displayName.NullOrEmpty() ? def.fullName : def.displayName,
                        def.labelPolicy.NullOrEmpty() ? (def.isImportantHistoricalPerson ? "Important" : "Default") : def.labelPolicy,
                        def.labelRank, def.hasLabelColor ? (Color?)def.labelColor : null);
                }
            }
        }

        private static void ApplyLegacyName(HistoricalEventInstance instance, Pawn pawn, string displayName,
            string policy, string rank = null, Color? color = null)
        {
            HistoricalBattleParticipantRecord record = instance?.historicalBattleParticipants?
                .FirstOrDefault(item => item?.pawn == pawn);
            if (record == null || displayName.NullOrEmpty()) return;
            pawn.Name = new NameSingle(displayName, false);
            record.historicalDisplayName = displayName;
            record.historicalLabelPolicy = policy;
            record.historicalLabelRank = rank;
            if (color.HasValue)
            {
                record.historicalLabelColor = color.Value;
                record.hasHistoricalLabelColor = true;
            }
        }

        public static bool ShouldDrawMapLabel(Pawn pawn)
        {
            if (!HistoricalReliefUtility.TryGetCachedParticipant(pawn, out HistoricalBattleParticipantRecord record))
                return true;

            string policy = record.historicalLabelPolicy;
            if (policy == "Hidden") return false;
            if (policy == "CinematicOnly")
                return HistoricalCinematicManager.IsPawnInActiveDialogue(pawn);

            HistoricalPawnLabelMode mode = RimHistory.RimHistoryMod.CurrentSettings?.HistoricalPawnLabelMode
                ?? HistoricalPawnLabelMode.ImportantOnly;
            if (mode == HistoricalPawnLabelMode.HideAll) return false;
            if (mode == HistoricalPawnLabelMode.ShowAll) return true;
            if (record.importantHistoricalPerson || policy == "Important") return true;

            RimHistorySettings settings = RimHistory.RimHistoryMod.CurrentSettings;
            return settings?.ShowSelectedHistoricalPawnLabel != false
                && pawn != null && Find.Selector != null
                && Find.Selector.SelectedObjectsListForReading != null
                && Find.Selector.SelectedObjectsListForReading.Count == 1
                && Find.Selector.SelectedObjectsListForReading[0] == pawn;
        }
    }

    /// <summary>Filters only the dedicated pawn-label call, leaving status overlays untouched.</summary>
    [HarmonyPatch]
    internal static class HistoricalPawnMapNameLabelPatch
    {
        private static System.Reflection.MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(GenMapUI)).First(method =>
                method.Name == "DrawPawnLabel" && method.GetParameters().Length == 8
                && method.GetParameters()[1].ParameterType == typeof(Vector2));

        private static bool Prefix(Pawn __0, out Pawn __state)
        {
            __state = HistoricalPawnPresentationUtility.MapLabelPawn;
            if (!HistoricalPawnPresentationUtility.ShouldDrawMapLabel(__0)) return false;
            HistoricalPawnPresentationUtility.MapLabelPawn = __0;
            return true;
        }

        private static void Postfix(Pawn __state) => HistoricalPawnPresentationUtility.MapLabelPawn = __state;
    }

    [HarmonyPatch(typeof(PawnNameColorUtility), nameof(PawnNameColorUtility.PawnNameColorOf))]
    internal static class HistoricalPawnMapNameColorPatch
    {
        private static void Postfix(Pawn pawn, ref Color __result)
        {
            if (pawn == null || HistoricalPawnPresentationUtility.MapLabelPawn != pawn
                || RimHistory.RimHistoryMod.CurrentSettings?.UseHistoricalRankLabelColor != true) return;
            if (HistoricalReliefUtility.TryGetCachedParticipant(pawn, out HistoricalBattleParticipantRecord record)
                && (record.importantHistoricalPerson || record.historicalLabelPolicy == "Important")
                && record.hasHistoricalLabelColor)
                __result = record.historicalLabelColor;
        }
    }
}
