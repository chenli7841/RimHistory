using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    /// <summary>Persistent sparse registry. TileId is the current project's stable surface PlanetTile index.</summary>
    public sealed class WorldComponent_DynamicPopulation : WorldComponent
    {
        private List<CivilianSettlementState> settlements = new List<CivilianSettlementState>();
        private List<SettlementTileArchitectureOverride> architectureOverrides = new List<SettlementTileArchitectureOverride>();
        private readonly Dictionary<int, CivilianSettlementState> byTile = new Dictionary<int, CivilianSettlementState>();
        private readonly Dictionary<string, CivilianSettlementState> bySettlementId =
            new Dictionary<string, CivilianSettlementState>();

        public WorldComponent_DynamicPopulation(World world) : base(world) { }

        public IReadOnlyList<CivilianSettlementState> Settlements => settlements;

        public string GetTileArchitectureOverride(int tileId) => architectureOverrides?
            .FirstOrDefault(item => item != null && item.TileId == tileId)?.ProfileDefName;

        public bool SetTileArchitectureOverride(int tileId, string profileDefName)
        {
            if (tileId < 0 || DefDatabase<RegionalSettlementProfileDef>.GetNamedSilentFail(profileDefName) == null)
                return false;
            architectureOverrides = architectureOverrides ?? new List<SettlementTileArchitectureOverride>();
            SettlementTileArchitectureOverride existing = architectureOverrides.FirstOrDefault(item => item?.TileId == tileId);
            if (existing == null)
                architectureOverrides.Add(new SettlementTileArchitectureOverride { TileId = tileId, ProfileDefName = profileDefName });
            else existing.ProfileDefName = profileDefName;
            return true;
        }

        public CivilianSettlementState GetByTile(int tileId) =>
            byTile.TryGetValue(tileId, out CivilianSettlementState state) ? state : null;

        public CivilianSettlementState GetBySettlementId(string settlementId) =>
            !string.IsNullOrWhiteSpace(settlementId)
                && bySettlementId.TryGetValue(settlementId, out CivilianSettlementState state) ? state : null;

        /// <summary>Registers a tile-editor village project in the existing settlement registry.</summary>
        public bool RegisterVillageProject(CivilianSettlementState state)
        {
            if (state?.VillageProject == null || !IsValidSettlementRecord(state)) return false;
            if (bySettlementId.TryGetValue(state.SettlementId, out CivilianSettlementState sameId)
                && sameId.TileId != state.TileId)
            {
                SettlementLog.Error("Village ID is already registered on another tile. VillageId="
                    + state.SettlementId + "; requested Tile=" + state.TileId + "; existing Tile=" + sameId.TileId + ".");
                return false;
            }
            CivilianSettlementState existing = GetByTile(state.TileId);
            if (existing != null)
            {
                if (existing.GenerationDecision == SettlementGenerationDecision.NoSettlement
                    && existing.VillageProject == null)
                {
                    existing.SettlementId = state.SettlementId;
                    existing.SettlementDefName = state.SettlementDefName;
                    existing.GenerationVersion = Math.Max(1, state.GenerationVersion);
                    existing.GenerationDecision = SettlementGenerationDecision.HasSettlement;
                    existing.LifecycleState = SettlementLifecycleState.Reserved;
                    existing.RuntimeState = SettlementRuntimeState.NeverGenerated;
                    existing.ResidentCount = state.ResidentCount;
                    existing.ResidentGenerationVersion = 1;
                    existing.VillageProject = state.VillageProject;
                    if (!string.IsNullOrWhiteSpace(existing.SettlementId))
                        bySettlementId[existing.SettlementId] = existing;
                    return true;
                }
                if (existing.VillageProject != null
                    && string.Equals(existing.VillageProject.VillageId, state.VillageProject.VillageId,
                        System.StringComparison.Ordinal))
                {
                    existing.VillageProject.UpdateStaticConfigurationFrom(state.VillageProject);
                    return true;
                }
                SettlementLog.Error("Village project conflicts with an existing settlement record. Tile="
                    + state.TileId + "; VillageId=" + state.VillageProject.VillageId + ".");
                return false;
            }
            state.GenerationDecision = SettlementGenerationDecision.HasSettlement;
            state.LifecycleState = SettlementLifecycleState.Reserved;
            state.RuntimeState = SettlementRuntimeState.NeverGenerated;
            state.ResidentGenerationVersion = 1;
            settlements.Add(state);
            byTile.Add(state.TileId, state);
            bySettlementId.Add(state.SettlementId, state);
            return true;
        }

        public SettlementGenerationDecision GetDecision(int tileId) =>
            GetByTile(tileId)?.GenerationDecision ?? SettlementGenerationDecision.Undetermined;

        public bool Register(CivilianSettlementState state)
        {
            if (!IsValidSettlementRecord(state))
            {
                SettlementLog.Error("Refused invalid settlement record. SettlementId="
                    + (state?.SettlementId ?? "<null>") + "; Tile=" + (state?.TileId ?? -1) + ".");
                return false;
            }
            if (byTile.ContainsKey(state.TileId) || bySettlementId.ContainsKey(state.SettlementId))
            {
                SettlementLog.Error("Refused duplicate settlement registration. SettlementId="
                    + state.SettlementId + "; Tile=" + state.TileId + ".");
                return false;
            }
            state.GenerationDecision = SettlementGenerationDecision.HasSettlement;
            settlements.Add(state);
            byTile.Add(state.TileId, state);
            bySettlementId.Add(state.SettlementId, state);
            SettlementLog.Debug("Settlement registered. SettlementId=" + state.SettlementId
                + "; Tile=" + state.TileId + "; Lifecycle=" + state.LifecycleState
                + "; GenerationVersion=" + state.GenerationVersion + ".");
            return true;
        }

        public bool RecordNoSettlement(int tileId)
        {
            if (tileId < 0 || byTile.ContainsKey(tileId)) return false;
            CivilianSettlementState state = new CivilianSettlementState
            {
                TileId = tileId,
                LifecycleState = SettlementLifecycleState.Undetermined,
                GenerationDecision = SettlementGenerationDecision.NoSettlement
            };
            settlements.Add(state);
            byTile.Add(tileId, state);
            return true;
        }

        public bool CommitNoPlacement(int tileId, string reason)
        {
            CivilianSettlementState state = GetByTile(tileId);
            if (state == null || state.LifecycleState == SettlementLifecycleState.Generated
                || state.LifecycleState == SettlementLifecycleState.Reserved) return false;
            if (!string.IsNullOrWhiteSpace(state.SettlementId)) bySettlementId.Remove(state.SettlementId);
            state.SettlementId = null;
            state.SettlementDefName = null;
            state.GenerationDecision = SettlementGenerationDecision.NoSettlement;
            state.LifecycleState = SettlementLifecycleState.Undetermined;
            state.Region = null;
            state.Facilities = new List<SettlementFacilityRecord>();
            SettlementLog.Debug("Tile " + tileId + " committed NoSettlement after placement search: " + reason);
            return true;
        }

        public bool TryReplaceRegion(string settlementId, SettlementRegionRecord region)
        {
            CivilianSettlementState state = GetBySettlementId(settlementId);
            if (state == null || region == null) return false;
            state.Region = region;
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref settlements, "dpsSettlements", LookMode.Deep);
            Scribe_Collections.Look(ref architectureOverrides, "dpsArchitectureOverrides", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                settlements = settlements ?? new List<CivilianSettlementState>();
                architectureOverrides = architectureOverrides ?? new List<SettlementTileArchitectureOverride>();
                RebuildIndexes();
            }
        }

        private void RebuildIndexes()
        {
            byTile.Clear();
            bySettlementId.Clear();
            foreach (CivilianSettlementState state in settlements)
            {
                if (state == null || state.TileId < 0)
                {
                    SettlementLog.Error("Ignored a saved settlement record with no valid TileId.");
                    continue;
                }
                if (byTile.TryGetValue(state.TileId, out CivilianSettlementState existingTileRecord))
                {
                    // Preserve the region-bearing record so a duplicate no-settlement result
                    // cannot erase an existing protected area after loading a damaged save.
                    if (existingTileRecord.Region == null && state.Region != null)
                    {
                        if (existingTileRecord.HasSettlement
                            && !string.IsNullOrWhiteSpace(existingTileRecord.SettlementId))
                            bySettlementId.Remove(existingTileRecord.SettlementId);
                        byTile[state.TileId] = state;
                        if (state.HasSettlement && !string.IsNullOrWhiteSpace(state.SettlementId))
                            bySettlementId[state.SettlementId] = state;
                    }
                    SettlementLog.Error("Duplicate saved settlement TileId " + state.TileId
                        + "; kept the record with the most complete region data.");
                    continue;
                }
                byTile.Add(state.TileId, state);
                if (!state.HasSettlement) continue;
                if (string.IsNullOrWhiteSpace(state.SettlementId))
                {
                    SettlementLog.Error("Saved settlement on Tile " + state.TileId
                        + " has no SettlementId; its tile record was retained.");
                    continue;
                }
                if (!bySettlementId.ContainsKey(state.SettlementId))
                    bySettlementId.Add(state.SettlementId, state);
                else
                    SettlementLog.Error("Duplicate saved SettlementId '" + state.SettlementId + "'.");
                if (!string.IsNullOrWhiteSpace(state.SettlementDefName)
                    && DefDatabase<CivilianSettlementDef>.GetNamedSilentFail(state.SettlementDefName) == null)
                    SettlementLog.Error("SettlementDef '" + state.SettlementDefName + "' is missing; kept record "
                        + state.SettlementId + " to preserve its region data.");
            }
            SettlementLog.Debug("Settlement registry initialized. Records=" + settlements.Count
                + "; indexedTiles=" + byTile.Count + ".");
        }

        private static bool IsValidSettlementRecord(CivilianSettlementState state) =>
            state != null && state.TileId >= 0 && !string.IsNullOrWhiteSpace(state.SettlementId)
            && !string.IsNullOrWhiteSpace(state.SettlementDefName)
            && state.GenerationVersion > 0 && state.GenerationDecision != SettlementGenerationDecision.NoSettlement;
    }

    /// <summary>State transitions only; map creation and distribution are owned by later DPS stages.</summary>
    public static class SettlementLifecycleService
    {
        public static bool TryMarkEligible(CivilianSettlementState state)
        {
            if (state == null || state.GenerationDecision == SettlementGenerationDecision.NoSettlement
                || state.LifecycleState != SettlementLifecycleState.Undetermined) return false;
            state.GenerationDecision = SettlementGenerationDecision.HasSettlement;
            state.LifecycleState = SettlementLifecycleState.Eligible;
            return true;
        }

        public static bool TryReserve(CivilianSettlementState state, SettlementRegionRecord region)
        {
            if (state == null || region == null || state.LifecycleState != SettlementLifecycleState.Eligible)
                return false;
            state.Region = region;
            state.LifecycleState = SettlementLifecycleState.Reserved;
            return true;
        }

        public static bool TryMarkGenerated(CivilianSettlementState state)
        {
            if (state == null || state.LifecycleState != SettlementLifecycleState.Reserved
                || state.Region == null) return false;
            state.LifecycleState = SettlementLifecycleState.Generated;
            return true;
        }

        public static bool TryMarkNoSettlement(WorldComponent_DynamicPopulation registry, int tileId) =>
            registry != null && registry.RecordNoSettlement(tileId);
    }
}
