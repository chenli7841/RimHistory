using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    /// <summary>Geometry checks for placement and resident activity targets.</summary>
    public static class SettlementAccessPolicy
    {
        public static bool CanExternalActorEnterCell(Map map, IntVec3 cell) =>
            SettlementRegionService.IsGameplayCell(map, cell);

        public static bool CanResidentEnterCell(Map map, string residentSettlementId, IntVec3 cell)
        {
            if (map == null || string.IsNullOrWhiteSpace(residentSettlementId)
                || cell.x < 0 || cell.z < 0 || cell.x >= map.Size.x || cell.z >= map.Size.z) return false;
            return SettlementRegionService.TryGetProtectedArea(map, out ProtectedSettlementArea area)
                && string.Equals(area.SettlementId, residentSettlementId, StringComparison.Ordinal)
                && area.Contains(cell);
        }

        public static bool CanActorOccupyCell(Map map, SettlementActorType actorType,
            string residentSettlementId, IntVec3 cell) => actorType == SettlementActorType.SettlementResident
                ? CanResidentEnterCell(map, residentSettlementId, cell)
                : CanExternalActorEnterCell(map, cell);

        public static bool CanPlaceExternalFootprint(Map map, CellRect footprint) =>
            SettlementRegionService.IsEntirelyGameplayArea(map, footprint);

        public static bool CanTargetExternalCell(Map map, IntVec3 cell) =>
            SettlementRegionService.IsGameplayCell(map, cell);

        public static bool CanSpawnExternalThing(Map map, CellRect occupiedRect) =>
            CanPlaceExternalFootprint(map, occupiedRect);

        /// <summary>Checks that a content generator has a live, map- and settlement-bound lease.</summary>
        public static bool CanGenerateSettlementContent(Map map, IntVec3 cell, string settlementId) =>
            SettlementGenerationAuthorization.IsAuthorized(map, settlementId)
            && SettlementRegionService.TryGetProtectedArea(map, out ProtectedSettlementArea area)
            && string.Equals(area.SettlementId, settlementId, StringComparison.Ordinal)
            && area.Contains(cell);

        public static bool CanGenerateSettlementContent(Map map, CellRect footprint, string settlementId) =>
            SettlementGenerationAuthorization.IsAuthorized(map, settlementId)
            && SettlementRegionService.TryGetProtectedArea(map, out ProtectedSettlementArea area)
            && string.Equals(area.SettlementId, settlementId, StringComparison.Ordinal)
            && area.ContainsAll(footprint);
    }

    /// <summary>
    /// Explicit short-lived authorization for future internal settlement generation. It grants no
    /// external access, is scoped to one Map and SettlementId, and is revoked on Dispose.
    /// </summary>
    public static class SettlementGenerationAuthorization
    {
        [ThreadStatic] private static List<AuthorizationEntry> active;

        public static IDisposable Begin(Map map, string settlementId)
        {
            if (map == null || string.IsNullOrWhiteSpace(settlementId))
                throw new ArgumentException("A map and settlement ID are required.");
            if (active == null) active = new List<AuthorizationEntry>();
            AuthorizationEntry entry = new AuthorizationEntry(map, settlementId);
            active.Add(entry);
            return new AuthorizationLease(active, entry);
        }

        internal static bool IsAuthorized(Map map, string settlementId)
        {
            if (active == null || map == null || string.IsNullOrWhiteSpace(settlementId)) return false;
            for (int i = active.Count - 1; i >= 0; i--)
                if (ReferenceEquals(active[i].Map, map)
                    && string.Equals(active[i].SettlementId, settlementId, StringComparison.Ordinal)) return true;
            return false;
        }

        private sealed class AuthorizationEntry
        {
            public readonly Map Map;
            public readonly string SettlementId;
            public AuthorizationEntry(Map map, string settlementId) { Map = map; SettlementId = settlementId; }
        }

        private sealed class AuthorizationLease : IDisposable
        {
            private readonly List<AuthorizationEntry> entries;
            private AuthorizationEntry entry;
            public AuthorizationLease(List<AuthorizationEntry> entries, AuthorizationEntry entry)
            {
                this.entries = entries;
                this.entry = entry;
            }
            public void Dispose()
            {
                if (entry == null) return;
                entries.Remove(entry);
                entry = null;
            }
        }
    }

    /// <summary>Runtime bridge from future resident Pawns to persisted resident records.</summary>
    public static class CivilianResidentIdentity
    {
        private static readonly ConditionalWeakTable<Pawn, ResidentIdentityBox> identities =
            new ConditionalWeakTable<Pawn, ResidentIdentityBox>();

        public static void Register(Pawn pawn, CivilianResidentRecord record)
        {
            if (pawn == null || record == null || string.IsNullOrWhiteSpace(record.SettlementId)) return;
            VillageLifestylePreferenceService.EnsurePreferences(record, pawn);
            identities.Remove(pawn);
            identities.Add(pawn, new ResidentIdentityBox(record));
        }

        public static void Unregister(Pawn pawn)
        {
            if (pawn != null) identities.Remove(pawn);
        }

        public static bool IsSettlementResident(Pawn pawn) => pawn != null && identities.TryGetValue(pawn, out _);
        public static bool IsCivilianResident(Pawn pawn) => IsSettlementResident(pawn);

        public static bool TryGetResidentSettlement(Pawn pawn, out CivilianSettlementState settlement)
        {
            settlement = null;
            if (!TryGetResidentSettlementId(pawn, out string id)) return false;
            CivilianSettlementState state = pawn.Map?.GetComponent<MapComponent_ProtectedSettlement>()?.SettlementState;
            if (!string.Equals(state?.SettlementId, id, StringComparison.Ordinal)) return false;
            settlement = state;
            return true;
        }

        public static bool IsInsideOwnSettlement(Pawn pawn, IntVec3 cell) =>
            TryGetResidentSettlementId(pawn, out string id)
            && SettlementAccessPolicy.CanResidentEnterCell(pawn.Map, id, cell);

        public static bool TryGetResidentRecord(Pawn pawn, out CivilianResidentRecord record)
        {
            if (pawn != null && identities.TryGetValue(pawn, out ResidentIdentityBox box))
            {
                record = box.Record;
                return record != null;
            }
            record = null;
            return false;
        }

        public static bool TryGetResidentSettlementId(Pawn pawn, out string settlementId)
        {
            if (TryGetResidentRecord(pawn, out CivilianResidentRecord record))
            {
                settlementId = record.SettlementId;
                return true;
            }
            settlementId = null;
            return false;
        }

        private sealed class ResidentIdentityBox
        {
            public readonly CivilianResidentRecord Record;
            public ResidentIdentityBox(CivilianResidentRecord record) { Record = record; }
        }
    }
}
