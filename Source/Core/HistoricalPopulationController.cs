using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    /// <summary>Persistent identity, recruitment safeguards, prisoner expiry, and return travel for historical Pawns.</summary>
    internal static class HistoricalPopulationController
    {
        private const string SettingsDefName = "HR_HistoricalPopulationSettings";
        private const long PopulationTickInterval = 60;
        private const string RecruitModeDefName = "AttemptRecruit";
        private const string EnslaveModeDefName = "Enslave";
        private static long lastTick = -1;

        public static bool IsHistoricalFactionDef(FactionDef factionDef)
        {
            if (factionDef == null) return false;
            if (DefDatabase<HistoricalArmyDef>.AllDefsListForReading.Any(army =>
                    army?.factionDef == factionDef)
                || DefDatabase<HistoricalCharacterDef>.AllDefsListForReading.Any(character =>
                    character?.factionDef == factionDef)) return true;
            return factionDef.modContentPack?.PackageId == "LiChen.RimHistory"
                && factionDef.defName.StartsWith("Faction_", StringComparison.Ordinal);
        }

        public static bool IsHistoricalPawn(Pawn pawn) =>
            pawn != null && (HistoricalEventManager.Current?.IsHistoricalPopulationPawn(pawn) == true
                || IsHistoricalFactionDef(pawn.Faction?.def));

        public static void Tick(HistoricalEventManager manager, long now)
        {
            if (now < lastTick) lastTick = -1;
            if (manager == null || now - lastTick < PopulationTickInterval) return;
            lastTick = now;

            foreach (Map map in Find.Maps ?? new List<Map>())
            {
                foreach (Pawn pawn in map?.mapPawns?.AllPawnsSpawned ?? new List<Pawn>())
                    if (IsHistoricalFactionDef(pawn?.Faction?.def)) manager.RegisterHistoricalPopulationPawn(pawn);
            }

            long maxPrisonTicks = (long)Math.Max(1,
                DefDatabase<HistoricalPopulationSettingsDef>.GetNamedSilentFail(SettingsDefName)?.maximumPrisonerDays
                    ?? 30) * GenDate.TicksPerDay;
            foreach (HistoricalPopulationRecord record in manager.HistoricalPopulationRecords.ToList())
            {
                Pawn pawn = record?.pawn;
                if (record == null || pawn == null || pawn.Dead || pawn.Destroyed) continue;

                // Repair a conversion performed outside the normal SetFaction entry point.
                if (pawn.Faction == Faction.OfPlayer && !pawn.IsPrisonerOfColony
                    && record.originalFaction != null && record.originalFaction != Faction.OfPlayer)
                    pawn.SetFaction(record.originalFaction, null);

                if (pawn.IsSlaveOfColony && pawn.guest != null)
                {
                    pawn.guest.SetGuestStatus(null, GuestStatus.Guest);
                    pawn.guest.Released = true;
                    if (record.originalFaction != null && pawn.Faction != record.originalFaction)
                        pawn.SetFaction(record.originalFaction, null);
                    record.departurePending = true;
                    record.exitZoneMarkerId = null;
                    record.leavingBattleMap = false;
                }

                if (pawn.IsPrisonerOfColony)
                {
                    if (record.prisonerSinceTick < 0) record.prisonerSinceTick = now;
                    if (now - record.prisonerSinceTick >= maxPrisonTicks)
                        ReleaseExpiredPrisoner(record, pawn, now);
                    continue;
                }
                record.prisonerSinceTick = -1;

                // HRS owns local patient stability and departure while relief is active.
                if (HistoricalReliefUtility.IsActivePatient(pawn)) continue;
                // HCS participants are held by the ceremony lifecycle before the historical event starts.
                if (HistoricalAccessionSceneController.IsRegisteredParticipant(pawn)) continue;

                if (!record.departurePending && pawn.Map != null && IsPlayerPresentOnMap(pawn.Map)
                    && !IsLiveHistoricalBattleMap(pawn.Map))
                {
                    record.departurePending = true;
                    record.exitZoneMarkerId = null;
                    record.leavingBattleMap = false;
                }
                if (!record.departurePending || pawn.Map == null || !pawn.Spawned || pawn.Downed
                    || pawn.CarriedBy != null || pawn.CurJobDef?.defName == "LayDown") continue;

                Map pawnMap = pawn.Map;
                if (record.leavingBattleMap && !string.IsNullOrWhiteSpace(record.exitZoneMarkerId))
                {
                    List<IntVec3> exitCells = Find.World?
                        .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                        ?.GetZoneCells(pawnMap, record.exitZoneMarkerId) ?? new List<IntVec3>();
                    if (exitCells.Count > 0 && !exitCells.Contains(pawn.Position))
                    {
                        IntVec3 exitCell = FindReachableCell(pawn, exitCells);
                        if (exitCell.IsValid) OrderMove(pawn, exitCell, now, record);
                        continue;
                    }
                    record.leavingBattleMap = false;
                    record.exitZoneMarkerId = null;
                }

                if (IsAtMapEdge(pawn))
                {
                    pawn.ExitMap(false, Rot4.Invalid);
                    record.departurePending = false;
                    record.lastDepartureOrderTick = now;
                    continue;
                }
                IntVec3 edgeCell = FindReachableCell(pawn, MapEdgeCells(pawnMap));
                if (edgeCell.IsValid) OrderMove(pawn, edgeCell, now, record);
            }
        }

        internal static List<HistoricalPopulationRecord> RecordsFor(HistoricalEventManager manager) =>
            manager?.HistoricalPopulationRecords ?? new List<HistoricalPopulationRecord>();

        private static bool IsLiveHistoricalBattleMap(Map map) => map != null && !map.IsPocketMap
            && map.Tile.Valid && HistoricalEventManager.Current?.GetLiveEventForTile((int)map.Tile) != null;

        private static bool IsPlayerPresentOnMap(Map map) => map?.mapPawns?.AllPawnsSpawned
            ?.Any(pawn => pawn.Faction == Faction.OfPlayer && pawn.IsColonist && !pawn.Dead) == true;

        private static void ReleaseExpiredPrisoner(HistoricalPopulationRecord record, Pawn pawn, long now)
        {
            if (pawn.guest == null) return;
            pawn.guest.SetGuestStatus(null, GuestStatus.Guest);
            pawn.guest.Released = true;
            if (record.originalFaction != null && pawn.Faction != record.originalFaction)
                pawn.SetFaction(record.originalFaction, null);
            record.prisonerSinceTick = -1;
            record.departurePending = true;
            record.exitZoneMarkerId = null;
            record.leavingBattleMap = false;
            Log.Message("[RimHistory] Released historical prisoner " + pawn.LabelShort
                + " after the configured "
                + (DefDatabase<HistoricalPopulationSettingsDef>.GetNamedSilentFail(SettingsDefName)
                    ?.maximumPrisonerDays ?? 30) + " game-day limit.");
        }

        private static IEnumerable<IntVec3> MapEdgeCells(Map map) => map.AllCells.Where(cell =>
            (cell.x == 0 || cell.z == 0 || cell.x == map.Size.x - 1 || cell.z == map.Size.z - 1)
            && cell.Standable(map));

        private static bool IsAtMapEdge(Pawn pawn) => pawn?.Map != null
            && (pawn.Position.x == 0 || pawn.Position.z == 0
                || pawn.Position.x == pawn.Map.Size.x - 1 || pawn.Position.z == pawn.Map.Size.z - 1);

        private static IntVec3 FindReachableCell(Pawn pawn, IEnumerable<IntVec3> candidates) =>
            candidates.Where(cell => cell.InBounds(pawn.Map) && cell.Standable(pawn.Map)
                    && pawn.Map.reachability.CanReach(pawn.Position, cell, PathEndMode.OnCell,
                        TraverseParms.For(pawn, Danger.Deadly)))
                .OrderBy(cell => cell.DistanceToSquared(pawn.Position))
                .DefaultIfEmpty(IntVec3.Invalid).First();

        private static void OrderMove(Pawn pawn, IntVec3 cell, long now, HistoricalPopulationRecord record)
        {
            if (pawn.CurJobDef?.defName == JobDefOf.Goto.defName) return;
            pawn.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), JobTag.Misc);
            record.lastDepartureOrderTick = now;
        }

        private static bool IsForbiddenInteraction(PrisonerInteractionModeDef mode) =>
            mode?.defName == RecruitModeDefName || mode?.defName == EnslaveModeDefName;

        [HarmonyPatch(typeof(Pawn), nameof(Pawn.SetFaction))]
        private static class HistoricalPawnFactionChangePatch
        {
            private static bool Prefix(Pawn __instance, object[] __args)
            {
                if (!IsHistoricalPawn(__instance)) return true;
                HistoricalEventManager.Current?.RegisterHistoricalPopulationPawn(__instance);
                Faction newFaction = __args?.OfType<Faction>().FirstOrDefault();
                // Prisoners remain in their historical faction; no conversion into player faction is allowed.
                return newFaction != Faction.OfPlayer;
            }

            private static void Postfix(Pawn __instance, object[] __args)
            {
                Faction newFaction = __args?.OfType<Faction>().FirstOrDefault();
                if (IsHistoricalFactionDef(newFaction?.def))
                    HistoricalEventManager.Current?.RegisterHistoricalPopulationPawn(__instance);
            }
        }

        [HarmonyPatch(typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.SetGuestStatus))]
        private static class HistoricalPawnEnslavementPatch
        {
            private static bool Prefix(object[] __args, Pawn ___pawn)
            {
                Faction faction = __args?.OfType<Faction>().FirstOrDefault();
                GuestStatus? guestStatus = null;
                foreach (object argument in __args ?? Array.Empty<object>())
                    if (argument is GuestStatus status) guestStatus = status;
                if (guestStatus == GuestStatus.Slave && faction == Faction.OfPlayer
                    && IsHistoricalPawn(___pawn)) return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.IsInteractionEnabled))]
        private static class HistoricalPawnPrisonerInteractionPatch
        {
            private static void Postfix(object[] __args, ref bool __result, Pawn ___pawn)
            {
                PrisonerInteractionModeDef mode = __args?.OfType<PrisonerInteractionModeDef>().FirstOrDefault();
                if (IsForbiddenInteraction(mode) && IsHistoricalPawn(___pawn)) __result = false;
            }
        }

        [HarmonyPatch]
        private static class HistoricalPawnRecruitmentWorkerPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(InteractionWorker_RecruitAttempt)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                .Where(method => method.Name == "DoRecruit");

            private static bool Prefix(object[] __args) =>
                !__args.OfType<Pawn>().Skip(1).Any(IsHistoricalPawn);
        }

        [HarmonyPatch(typeof(InteractionWorker_EnslaveAttempt), nameof(InteractionWorker_EnslaveAttempt.Interacted))]
        private static class HistoricalPawnEnslaveWorkerPatch
        {
            private static bool Prefix(object[] __args) =>
                !__args.OfType<Pawn>().Skip(1).Any(IsHistoricalPawn);
        }

        [HarmonyPatch(typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.Notify_PawnRecruited))]
        private static class HistoricalPawnRecruitedPatch
        {
            private static bool Prefix(Pawn ___pawn) => !IsHistoricalPawn(___pawn);
        }

        [HarmonyPatch]
        private static class HistoricalPawnTradePatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(TradeDeal)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "AddToTradeables"
                    && method.GetParameters().Length > 0
                    && typeof(Thing).IsAssignableFrom(method.GetParameters()[0].ParameterType));

            private static bool Prefix(object[] __args) =>
                !__args.OfType<Thing>().OfType<Pawn>().Any(IsHistoricalPawn);
        }

        [HarmonyPatch]
        private static class HistoricalPawnPrisonerTabOptionsPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(ITab_Pawn_Visitor)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "DrawExclusiveInteractionRow"
                    || method.Name == "DrawNonExclusiveInteractionRow");

            private static bool Prefix(ITab_Pawn_Visitor __instance, object[] __args)
            {
                PrisonerInteractionModeDef mode = __args?.OfType<PrisonerInteractionModeDef>().FirstOrDefault();
                Pawn selectedPawn = AccessTools.Property(typeof(ITab), "SelPawn")
                    ?.GetValue(__instance, null) as Pawn;
                return !IsHistoricalPawn(selectedPawn) || !IsForbiddenInteraction(mode);
            }
        }

        [HarmonyPatch]
        private static class HistoricalPawnRescueOptionPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() =>
                typeof(FloatMenuOptionProvider_RescuePawn)
                    .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .Where(method => method.Name == "GetSingleOptionFor"
                        && method.GetParameters().Length == 2
                        && method.GetParameters()[0].ParameterType == typeof(Pawn)
                        && method.GetParameters()[1].ParameterType == typeof(FloatMenuContext));

            private static void Postfix(object[] __args, ref FloatMenuOption __result)
            {
                Pawn target = __args?.OfType<Pawn>().FirstOrDefault();
                FloatMenuContext context = __args?.OfType<FloatMenuContext>().FirstOrDefault();
                Pawn rescuer = context?.FirstSelectedPawn;
                if (!IsHistoricalPawn(target) || target.Dead || !target.Downed || !target.Spawned
                    || rescuer == null || rescuer.Faction != Faction.OfPlayer || rescuer.Drafted
                    || rescuer.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation) != true
                    || !rescuer.CanReach(target, PathEndMode.OnCell, Danger.Deadly)) return;
                if (__result != null && !__result.Disabled) return;

                __result = new FloatMenuOption("救助 " + target.LabelShort,
                    () => rescuer.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Rescue, target), JobTag.Misc),
                    MenuOptionPriority.RescueOrCapture, null, target);
            }
        }
    }

    public sealed class HistoricalPopulationSettingsDef : Def
    {
        public int maximumPrisonerDays = 30;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (maximumPrisonerDays < 1) yield return "maximumPrisonerDays must be positive.";
        }
    }
}
