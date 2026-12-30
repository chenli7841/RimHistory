using System.Collections.Generic;
using System.Linq;
using System;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Stores tile-local mountain masks imported while the world is generated.</summary>
    public sealed class EasternZhouLocalTerrainLayoutWorldComponent : WorldComponent
    {
        private List<EasternZhouLocalTerrainLayout> layouts = new List<EasternZhouLocalTerrainLayout>();
        private List<EasternZhouRiverTileName> riverTileNames = new List<EasternZhouRiverTileName>();
        private List<EasternZhouRiverTileName> roadTileNames = new List<EasternZhouRiverTileName>();
        private List<EasternZhouTileClimateOverride> climateOverrides = new List<EasternZhouTileClimateOverride>();
        private List<int> psychicSerenityTileIds = new List<int>();
        private List<int> restfulSanctuaryTileIds = new List<int>();
        private List<int> wildlifeSanctuaryTileIds = new List<int>();
        private List<int> mineralizedForestTileIds = new List<int>();
        private List<int> rareFaunaHabitatTileIds = new List<int>();
        private List<int> perpetualShieldTileIds = new List<int>();
        private List<int> eternalTornadoTileIds = new List<int>();
        private List<int> meteorConvergenceTileIds = new List<int>();
        private List<int> psychicSanctuaryTileIds = new List<int>();
        private List<int> abnormalLunarEclipseTileIds = new List<int>();
        private List<int> enlightenedLandTileIds = new List<int>();
        private List<int> periodicWildlifeRageTileIds = new List<int>();
        private List<int> landOfDevotionTileIds = new List<int>();
        private List<int> enduringKnowledgeTileIds = new List<int>();
        private List<int> windDriedLandTileIds = new List<int>();
        private List<int> explosiveLandTileIds = new List<int>();
        private List<int> chargeResonanceTileIds = new List<int>();
        private List<int> beastResponseTileIds = new List<int>();
        private List<int> plagueLandTileIds = new List<int>();
        private List<int> mechRelicTileIds = new List<int>();

        public EasternZhouLocalTerrainLayoutWorldComponent(World world) : base(world) { }

        public EasternZhouLocalTerrainLayout GetLayout(int tileId) =>
            layouts?.FirstOrDefault(layout => layout != null && layout.TileId == tileId && layout.IsValid);

        public List<string> GetRiverDisplayNames(int tileId) => (riverTileNames ?? new List<EasternZhouRiverTileName>())
            .Where(item => item != null && item.TileId == tileId && !string.IsNullOrWhiteSpace(item.DisplayName))
            .Select(item => item.DisplayName).Distinct(StringComparer.Ordinal).ToList();

        public void ClearRiverDisplayNames() => riverTileNames = new List<EasternZhouRiverTileName>();

        public List<string> GetRoadDisplayNames(int tileId) => (roadTileNames ?? new List<EasternZhouRiverTileName>())
            .Where(item => item != null && item.TileId == tileId && !string.IsNullOrWhiteSpace(item.DisplayName))
            .Select(item => item.DisplayName).Distinct(StringComparer.Ordinal).ToList();

        public void ClearRoadDisplayNames() => roadTileNames = new List<EasternZhouRiverTileName>();

        public EasternZhouTileClimateOverride GetClimateOverride(int tileId) =>
            climateOverrides?.FirstOrDefault(item => item != null && item.TileId == tileId);

        internal IEnumerable<EasternZhouTileClimateOverride> GetClimateOverrides() =>
            climateOverrides ?? new List<EasternZhouTileClimateOverride>();

        public bool IsPsychicSerenityTile(int tileId) =>
            tileId >= 0 && psychicSerenityTileIds?.Contains(tileId) == true;

        public void AddPsychicSerenityTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (psychicSerenityTileIds == null) psychicSerenityTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !psychicSerenityTileIds.Contains(tileId))
                    psychicSerenityTileIds.Add(tileId);
        }

        public bool IsRestfulSanctuaryTile(int tileId) =>
            tileId >= 0 && restfulSanctuaryTileIds?.Contains(tileId) == true;

        public void AddRestfulSanctuaryTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (restfulSanctuaryTileIds == null) restfulSanctuaryTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !restfulSanctuaryTileIds.Contains(tileId))
                    restfulSanctuaryTileIds.Add(tileId);
        }

        public bool IsWildlifeSanctuaryTile(int tileId) =>
            tileId >= 0 && wildlifeSanctuaryTileIds?.Contains(tileId) == true;

        public void AddWildlifeSanctuaryTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (wildlifeSanctuaryTileIds == null) wildlifeSanctuaryTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !wildlifeSanctuaryTileIds.Contains(tileId))
                    wildlifeSanctuaryTileIds.Add(tileId);
        }

        public bool IsMineralizedForestTile(int tileId) =>
            tileId >= 0 && mineralizedForestTileIds?.Contains(tileId) == true;

        public void AddMineralizedForestTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (mineralizedForestTileIds == null) mineralizedForestTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !mineralizedForestTileIds.Contains(tileId))
                    mineralizedForestTileIds.Add(tileId);
        }

        public bool IsRareFaunaHabitatTile(int tileId) =>
            tileId >= 0 && rareFaunaHabitatTileIds?.Contains(tileId) == true;

        public void AddRareFaunaHabitatTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (rareFaunaHabitatTileIds == null) rareFaunaHabitatTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !rareFaunaHabitatTileIds.Contains(tileId))
                    rareFaunaHabitatTileIds.Add(tileId);
        }

        public bool IsPerpetualShieldTile(int tileId) =>
            tileId >= 0 && perpetualShieldTileIds?.Contains(tileId) == true;

        public void AddPerpetualShieldTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (perpetualShieldTileIds == null) perpetualShieldTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !perpetualShieldTileIds.Contains(tileId))
                    perpetualShieldTileIds.Add(tileId);
        }

        public bool IsEternalTornadoTile(int tileId) =>
            tileId >= 0 && eternalTornadoTileIds?.Contains(tileId) == true;

        public void AddEternalTornadoTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (eternalTornadoTileIds == null) eternalTornadoTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !eternalTornadoTileIds.Contains(tileId))
                    eternalTornadoTileIds.Add(tileId);
        }

        public bool IsMeteorConvergenceTile(int tileId) =>
            tileId >= 0 && meteorConvergenceTileIds?.Contains(tileId) == true;

        public void AddMeteorConvergenceTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (meteorConvergenceTileIds == null) meteorConvergenceTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !meteorConvergenceTileIds.Contains(tileId))
                    meteorConvergenceTileIds.Add(tileId);
        }

        public bool IsPsychicSanctuaryTile(int tileId) =>
            tileId >= 0 && psychicSanctuaryTileIds?.Contains(tileId) == true;

        public void AddPsychicSanctuaryTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (psychicSanctuaryTileIds == null) psychicSanctuaryTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !psychicSanctuaryTileIds.Contains(tileId))
                    psychicSanctuaryTileIds.Add(tileId);
        }

        public bool IsAbnormalLunarEclipseTile(int tileId) =>
            tileId >= 0 && abnormalLunarEclipseTileIds?.Contains(tileId) == true;

        public void AddAbnormalLunarEclipseTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (abnormalLunarEclipseTileIds == null) abnormalLunarEclipseTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !abnormalLunarEclipseTileIds.Contains(tileId))
                    abnormalLunarEclipseTileIds.Add(tileId);
        }

        public bool IsEnlightenedLandTile(int tileId) =>
            tileId >= 0 && enlightenedLandTileIds?.Contains(tileId) == true;

        public void AddEnlightenedLandTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (enlightenedLandTileIds == null) enlightenedLandTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !enlightenedLandTileIds.Contains(tileId))
                    enlightenedLandTileIds.Add(tileId);
        }

        public bool IsPeriodicWildlifeRageTile(int tileId) =>
            tileId >= 0 && periodicWildlifeRageTileIds?.Contains(tileId) == true;

        public void AddPeriodicWildlifeRageTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (periodicWildlifeRageTileIds == null) periodicWildlifeRageTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !periodicWildlifeRageTileIds.Contains(tileId))
                    periodicWildlifeRageTileIds.Add(tileId);
        }

        public bool IsLandOfDevotionTile(int tileId) =>
            tileId >= 0 && landOfDevotionTileIds?.Contains(tileId) == true;

        public void AddLandOfDevotionTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (landOfDevotionTileIds == null) landOfDevotionTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !landOfDevotionTileIds.Contains(tileId))
                    landOfDevotionTileIds.Add(tileId);
        }

        public bool IsEnduringKnowledgeTile(int tileId) =>
            tileId >= 0 && enduringKnowledgeTileIds?.Contains(tileId) == true;

        public void AddEnduringKnowledgeTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (enduringKnowledgeTileIds == null) enduringKnowledgeTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !enduringKnowledgeTileIds.Contains(tileId))
                    enduringKnowledgeTileIds.Add(tileId);
        }

        public bool IsWindDriedLandTile(int tileId) =>
            tileId >= 0 && windDriedLandTileIds?.Contains(tileId) == true;

        public void AddWindDriedLandTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (windDriedLandTileIds == null) windDriedLandTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !windDriedLandTileIds.Contains(tileId))
                    windDriedLandTileIds.Add(tileId);
        }

        public bool IsExplosiveLandTile(int tileId) =>
            tileId >= 0 && explosiveLandTileIds?.Contains(tileId) == true;

        public void AddExplosiveLandTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (explosiveLandTileIds == null) explosiveLandTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !explosiveLandTileIds.Contains(tileId))
                    explosiveLandTileIds.Add(tileId);
        }

        public bool IsChargeResonanceTile(int tileId) =>
            tileId >= 0 && chargeResonanceTileIds?.Contains(tileId) == true;

        public void AddChargeResonanceTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (chargeResonanceTileIds == null) chargeResonanceTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !chargeResonanceTileIds.Contains(tileId))
                    chargeResonanceTileIds.Add(tileId);
        }

        public bool IsBeastResponseTile(int tileId) =>
            tileId >= 0 && beastResponseTileIds?.Contains(tileId) == true;

        public void AddBeastResponseTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (beastResponseTileIds == null) beastResponseTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !beastResponseTileIds.Contains(tileId))
                    beastResponseTileIds.Add(tileId);
        }

        public bool IsPlagueLandTile(int tileId) =>
            tileId >= 0 && plagueLandTileIds?.Contains(tileId) == true;

        public void AddPlagueLandTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (plagueLandTileIds == null) plagueLandTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !plagueLandTileIds.Contains(tileId))
                    plagueLandTileIds.Add(tileId);
        }

        public bool IsMechRelicTile(int tileId) =>
            tileId >= 0 && mechRelicTileIds?.Contains(tileId) == true;

        public void AddMechRelicTiles(IEnumerable<int> tileIds)
        {
            if (tileIds == null) return;
            if (mechRelicTileIds == null) mechRelicTileIds = new List<int>();
            foreach (int tileId in tileIds)
                if (tileId >= 0 && !mechRelicTileIds.Contains(tileId))
                    mechRelicTileIds.Add(tileId);
        }

        public void SetClimateOverride(int tileId, bool hasMinimumTemperature, float minimumTemperature,
            bool hasMaximumTemperature, float maximumTemperature)
        {
            if (tileId < 0) return;
            if (climateOverrides == null) climateOverrides = new List<EasternZhouTileClimateOverride>();
            EasternZhouTileClimateOverride value = GetClimateOverride(tileId);
            if (value == null)
            {
                value = new EasternZhouTileClimateOverride { TileId = tileId };
                climateOverrides.Add(value);
            }
            value.HasMinimumTemperature = hasMinimumTemperature;
            value.MinimumTemperature = minimumTemperature;
            value.HasMaximumTemperature = hasMaximumTemperature;
            value.MaximumTemperature = maximumTemperature;
        }

        public void AddRiverDisplayName(IEnumerable<int> tileIds, string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName) || tileIds == null) return;
            if (riverTileNames == null) riverTileNames = new List<EasternZhouRiverTileName>();
            foreach (int tileId in tileIds.Distinct())
            {
                if (tileId < 0 || riverTileNames.Any(item => item != null && item.TileId == tileId
                    && string.Equals(item.DisplayName, displayName, StringComparison.Ordinal))) continue;
                riverTileNames.Add(new EasternZhouRiverTileName { TileId = tileId, DisplayName = displayName });
            }
        }

        public void AddRoadDisplayName(IEnumerable<int> tileIds, string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName) || tileIds == null) return;
            if (roadTileNames == null) roadTileNames = new List<EasternZhouRiverTileName>();
            foreach (int tileId in tileIds.Distinct())
            {
                if (tileId < 0 || roadTileNames.Any(item => item != null && item.TileId == tileId
                    && string.Equals(item.DisplayName, displayName, StringComparison.Ordinal))) continue;
                roadTileNames.Add(new EasternZhouRiverTileName { TileId = tileId, DisplayName = displayName });
            }
        }

        public EasternZhouBattleMarker GetMarkerById(Map map, string markerId)
        {
            if (!TryGetLayout(map, out EasternZhouLocalTerrainLayout layout)
                || string.IsNullOrWhiteSpace(markerId)) return null;
            return layout.Markers?.FirstOrDefault(marker => marker != null && marker.Id == markerId);
        }

        public List<EasternZhouBattleMarker> GetMarkersByType(Map map, string markerType)
        {
            if (!TryGetLayout(map, out EasternZhouLocalTerrainLayout layout)
                || string.IsNullOrWhiteSpace(markerType)) return new List<EasternZhouBattleMarker>();
            return (layout.Markers ?? new List<EasternZhouBattleMarker>())
                .Where(marker => marker != null && marker.Type == markerType).ToList();
        }

        public bool TryGetPointCell(Map map, string markerId, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            EasternZhouBattleMarker marker = GetMarkerById(map, markerId);
            if (!TryGetLayout(map, out EasternZhouLocalTerrainLayout layout)
                || marker == null || marker.Shape != "Point" || marker.Cells == null
                || marker.Cells.Count != 1 || !map.Size.IsValid) return false;

            IntVec3 templateCell = marker.Cells[0];
            int xStart = FirstMappedCell(templateCell.x, map.Size.x, layout.GridWidth);
            int xEnd = FirstMappedCell(templateCell.x + 1, map.Size.x, layout.GridWidth);
            int zStart = FirstMappedCell(templateCell.z, map.Size.z, layout.GridHeight);
            int zEnd = FirstMappedCell(templateCell.z + 1, map.Size.z, layout.GridHeight);
            int x = xEnd > xStart ? xStart + (xEnd - xStart - 1) / 2
                : Mathf.Clamp((int)((templateCell.x + 0.5f) * map.Size.x / layout.GridWidth), 0, map.Size.x - 1);
            int z = zEnd > zStart ? zStart + (zEnd - zStart - 1) / 2
                : Mathf.Clamp((int)((templateCell.z + 0.5f) * map.Size.z / layout.GridHeight), 0, map.Size.z - 1);
            cell = new IntVec3(x, 0, z);
            return true;
        }

        /// <summary>Maps a cell in the authored template grid to the corresponding live-map cell.</summary>
        public bool TryMapTemplateCell(Map map, IntVec3 templateCell, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (!TryGetLayout(map, out EasternZhouLocalTerrainLayout layout)
                || !map.Size.IsValid || templateCell.x < 0 || templateCell.x >= layout.GridWidth
                || templateCell.z < 0 || templateCell.z >= layout.GridHeight) return false;
            int xStart = FirstMappedCell(templateCell.x, map.Size.x, layout.GridWidth);
            int xEnd = FirstMappedCell(templateCell.x + 1, map.Size.x, layout.GridWidth);
            int zStart = FirstMappedCell(templateCell.z, map.Size.z, layout.GridHeight);
            int zEnd = FirstMappedCell(templateCell.z + 1, map.Size.z, layout.GridHeight);
            int x = xEnd > xStart ? xStart + (xEnd - xStart - 1) / 2
                : Mathf.Clamp((int)((templateCell.x + 0.5f) * map.Size.x / layout.GridWidth), 0, map.Size.x - 1);
            int z = zEnd > zStart ? zStart + (zEnd - zStart - 1) / 2
                : Mathf.Clamp((int)((templateCell.z + 0.5f) * map.Size.z / layout.GridHeight), 0, map.Size.z - 1);
            cell = new IntVec3(x, 0, z);
            return true;
        }

        public List<IntVec3> GetZoneCells(Map map, string markerId)
        {
            EasternZhouBattleMarker marker = GetMarkerById(map, markerId);
            if (!TryGetLayout(map, out EasternZhouLocalTerrainLayout layout)
                || marker == null || marker.Shape != "Zone" || marker.Cells == null)
                return new List<IntVec3>();

            HashSet<IntVec3> cells = new HashSet<IntVec3>();
            foreach (IntVec3 templateCell in marker.Cells)
            {
                int xStart = FirstMappedCell(templateCell.x, map.Size.x, layout.GridWidth);
                int xEnd = FirstMappedCell(templateCell.x + 1, map.Size.x, layout.GridWidth);
                int zStart = FirstMappedCell(templateCell.z, map.Size.z, layout.GridHeight);
                int zEnd = FirstMappedCell(templateCell.z + 1, map.Size.z, layout.GridHeight);
                for (int x = xStart; x < xEnd; x++)
                for (int z = zStart; z < zEnd; z++)
                    cells.Add(new IntVec3(x, 0, z));
            }
            return cells.OrderBy(cell => cell.z).ThenBy(cell => cell.x).ToList();
        }

        public bool IsCellInMarkerZone(Map map, string markerId, IntVec3 cell)
        {
            EasternZhouBattleMarker marker = GetMarkerById(map, markerId);
            if (!TryGetLayout(map, out EasternZhouLocalTerrainLayout layout)
                || marker == null || marker.Shape != "Zone" || !cell.InBounds(map)) return false;
            int templateX = cell.x * layout.GridWidth / map.Size.x;
            int templateZ = cell.z * layout.GridHeight / map.Size.z;
            return marker.Cells?.Any(item => item.x == templateX && item.z == templateZ) == true;
        }

        public List<IntVec3> GetSteamGeyserCells(Map map)
        {
            if (!TryGetLayout(map, out EasternZhouLocalTerrainLayout layout)
                || layout.SteamGeyserCells == null || !map.Size.IsValid)
                return new List<IntVec3>();

            var result = new HashSet<IntVec3>();
            foreach (IntVec3 templateCell in layout.SteamGeyserCells)
            {
                if (templateCell.x < 0 || templateCell.x >= layout.GridWidth
                    || templateCell.z < 0 || templateCell.z >= layout.GridHeight) continue;
                int xStart = FirstMappedCell(templateCell.x, map.Size.x, layout.GridWidth);
                int xEnd = FirstMappedCell(templateCell.x + 1, map.Size.x, layout.GridWidth);
                int zStart = FirstMappedCell(templateCell.z, map.Size.z, layout.GridHeight);
                int zEnd = FirstMappedCell(templateCell.z + 1, map.Size.z, layout.GridHeight);
                int x = xEnd > xStart ? xStart + (xEnd - xStart - 1) / 2
                    : Mathf.Clamp((int)((templateCell.x + 0.5f) * map.Size.x / layout.GridWidth), 0, map.Size.x - 1);
                int z = zEnd > zStart ? zStart + (zEnd - zStart - 1) / 2
                    : Mathf.Clamp((int)((templateCell.z + 0.5f) * map.Size.z / layout.GridHeight), 0, map.Size.z - 1);
                result.Add(new IntVec3(x, 0, z));
            }
            return result.OrderBy(cell => cell.z).ThenBy(cell => cell.x).ToList();
        }

        /// <summary>Logs an error when an event asks for a marker that is missing or has the wrong type.</summary>
        public EasternZhouBattleMarker GetRequiredMarker(Map map, string markerId,
            string expectedType = null, string expectedShape = null)
        {
            EasternZhouBattleMarker marker = GetMarkerById(map, markerId);
            if (marker == null
                || (!string.IsNullOrEmpty(expectedType) && marker.Type != expectedType)
                || (!string.IsNullOrEmpty(expectedShape) && marker.Shape != expectedShape))
            {
                Log.Error("[RimHistory] Required battle marker '" + markerId + "'"
                    + (string.IsNullOrEmpty(expectedType) ? string.Empty : " of type '" + expectedType + "'")
                    + (string.IsNullOrEmpty(expectedShape) ? string.Empty : " with shape '" + expectedShape + "'")
                    + " is missing or invalid on Tile " + (map != null && map.Tile.Valid ? (int)map.Tile : -1) + ".");
                return null;
            }
            return marker;
        }

        public void SetLayout(int tileId, string cells, int gridWidth, int gridHeight,
            List<EasternZhouBattleMarker> markers = null, List<IntVec3> steamGeyserCells = null,
            string soilCells = null)
        {
            if (tileId < 0 || !EasternZhouLocalTerrainLayout.IsValidGrid(gridWidth, gridHeight)
                || (cells != null && !EasternZhouLocalTerrainLayout.IsValidData(cells, gridWidth, gridHeight))
                || (soilCells != null && !EasternZhouLocalTerrainLayout.IsValidSoilData(soilCells, gridWidth, gridHeight))) return;
            if (layouts == null) layouts = new List<EasternZhouLocalTerrainLayout>();
            layouts.RemoveAll(layout => layout == null || layout.TileId == tileId);
            string terrainCells = cells ?? new string('0', gridWidth * gridHeight);
            string terrainSoilCells = soilCells ?? new string('0', gridWidth * gridHeight);
            List<EasternZhouBattleMarker> validMarkers = (markers ?? new List<EasternZhouBattleMarker>())
                .Where(marker => marker != null && marker.IsValid(gridWidth, gridHeight)).ToList();
            List<IntVec3> validGeyserCells = (steamGeyserCells ?? new List<IntVec3>())
                .Where(cell => cell.x >= 0 && cell.x < gridWidth && cell.z >= 0 && cell.z < gridHeight)
                .Distinct().ToList();
            if (terrainCells.Any(cell => cell != '0') || terrainSoilCells.Any(cell => cell != '0')
                || validMarkers.Count > 0 || validGeyserCells.Count > 0)
                layouts.Add(new EasternZhouLocalTerrainLayout
                {
                    TileId = tileId,
                    GridWidth = gridWidth,
                    GridHeight = gridHeight,
                    Cells = terrainCells,
                    SoilCells = terrainSoilCells,
                    Markers = validMarkers,
                    SteamGeyserCells = validGeyserCells
                });
        }

        private bool TryGetLayout(Map map, out EasternZhouLocalTerrainLayout layout)
        {
            layout = null;
            if (map == null || map.IsPocketMap || !map.Tile.Valid) return false;
            layout = GetLayout((int)map.Tile);
            return layout != null;
        }

        private static int FirstMappedCell(int templateCoordinate, int mapDimension, int templateDimension) =>
            (templateCoordinate * mapDimension + templateDimension - 1) / templateDimension;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref layouts, "easternZhouLocalTerrainLayouts", LookMode.Deep);
            Scribe_Collections.Look(ref riverTileNames, "easternZhouRiverTileNames", LookMode.Deep);
            Scribe_Collections.Look(ref roadTileNames, "easternZhouRoadTileNames", LookMode.Deep);
            Scribe_Collections.Look(ref climateOverrides, "easternZhouTileClimateOverrides", LookMode.Deep);
            Scribe_Collections.Look(ref psychicSerenityTileIds, "easternZhouPsychicSerenityTileIds", LookMode.Value);
            Scribe_Collections.Look(ref restfulSanctuaryTileIds, "easternZhouRestfulSanctuaryTileIds", LookMode.Value);
            Scribe_Collections.Look(ref wildlifeSanctuaryTileIds, "easternZhouWildlifeSanctuaryTileIds", LookMode.Value);
            Scribe_Collections.Look(ref mineralizedForestTileIds, "easternZhouMineralizedForestTileIds", LookMode.Value);
            Scribe_Collections.Look(ref rareFaunaHabitatTileIds, "easternZhouRareFaunaHabitatTileIds", LookMode.Value);
            Scribe_Collections.Look(ref perpetualShieldTileIds, "easternZhouPerpetualShieldTileIds", LookMode.Value);
            Scribe_Collections.Look(ref eternalTornadoTileIds, "easternZhouEternalTornadoTileIds", LookMode.Value);
            Scribe_Collections.Look(ref meteorConvergenceTileIds, "easternZhouMeteorConvergenceTileIds", LookMode.Value);
            Scribe_Collections.Look(ref psychicSanctuaryTileIds, "easternZhouPsychicSanctuaryTileIds", LookMode.Value);
            Scribe_Collections.Look(ref abnormalLunarEclipseTileIds, "easternZhouAbnormalLunarEclipseTileIds", LookMode.Value);
            Scribe_Collections.Look(ref enlightenedLandTileIds, "easternZhouEnlightenedLandTileIds", LookMode.Value);
            Scribe_Collections.Look(ref periodicWildlifeRageTileIds, "easternZhouPeriodicWildlifeRageTileIds", LookMode.Value);
            Scribe_Collections.Look(ref landOfDevotionTileIds, "easternZhouLandOfDevotionTileIds", LookMode.Value);
            Scribe_Collections.Look(ref enduringKnowledgeTileIds, "easternZhouEnduringKnowledgeTileIds", LookMode.Value);
            Scribe_Collections.Look(ref windDriedLandTileIds, "easternZhouWindDriedLandTileIds", LookMode.Value);
            Scribe_Collections.Look(ref explosiveLandTileIds, "easternZhouExplosiveLandTileIds", LookMode.Value);
            Scribe_Collections.Look(ref chargeResonanceTileIds, "easternZhouChargeResonanceTileIds", LookMode.Value);
            Scribe_Collections.Look(ref beastResponseTileIds, "easternZhouBeastResponseTileIds", LookMode.Value);
            Scribe_Collections.Look(ref plagueLandTileIds, "easternZhouPlagueLandTileIds", LookMode.Value);
            Scribe_Collections.Look(ref mechRelicTileIds, "easternZhouMechRelicTileIds", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                layouts = layouts ?? new List<EasternZhouLocalTerrainLayout>();
                layouts.RemoveAll(layout => layout == null || layout.TileId < 0 || !layout.IsValid);
                riverTileNames = riverTileNames ?? new List<EasternZhouRiverTileName>();
                riverTileNames.RemoveAll(item => item == null || item.TileId < 0
                    || string.IsNullOrWhiteSpace(item.DisplayName));
                roadTileNames = roadTileNames ?? new List<EasternZhouRiverTileName>();
                roadTileNames.RemoveAll(item => item == null || item.TileId < 0
                    || string.IsNullOrWhiteSpace(item.DisplayName));
                climateOverrides = climateOverrides ?? new List<EasternZhouTileClimateOverride>();
                climateOverrides.RemoveAll(item => item == null || !item.IsValid);
                psychicSerenityTileIds = psychicSerenityTileIds ?? new List<int>();
                psychicSerenityTileIds = psychicSerenityTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                restfulSanctuaryTileIds = restfulSanctuaryTileIds ?? new List<int>();
                restfulSanctuaryTileIds = restfulSanctuaryTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                wildlifeSanctuaryTileIds = wildlifeSanctuaryTileIds ?? new List<int>();
                wildlifeSanctuaryTileIds = wildlifeSanctuaryTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                mineralizedForestTileIds = mineralizedForestTileIds ?? new List<int>();
                mineralizedForestTileIds = mineralizedForestTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                rareFaunaHabitatTileIds = rareFaunaHabitatTileIds ?? new List<int>();
                rareFaunaHabitatTileIds = rareFaunaHabitatTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                perpetualShieldTileIds = perpetualShieldTileIds ?? new List<int>();
                perpetualShieldTileIds = perpetualShieldTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                eternalTornadoTileIds = eternalTornadoTileIds ?? new List<int>();
                eternalTornadoTileIds = eternalTornadoTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                meteorConvergenceTileIds = meteorConvergenceTileIds ?? new List<int>();
                meteorConvergenceTileIds = meteorConvergenceTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                psychicSanctuaryTileIds = psychicSanctuaryTileIds ?? new List<int>();
                psychicSanctuaryTileIds = psychicSanctuaryTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                abnormalLunarEclipseTileIds = abnormalLunarEclipseTileIds ?? new List<int>();
                abnormalLunarEclipseTileIds = abnormalLunarEclipseTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                enlightenedLandTileIds = enlightenedLandTileIds ?? new List<int>();
                enlightenedLandTileIds = enlightenedLandTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                periodicWildlifeRageTileIds = periodicWildlifeRageTileIds ?? new List<int>();
                periodicWildlifeRageTileIds = periodicWildlifeRageTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                landOfDevotionTileIds = landOfDevotionTileIds ?? new List<int>();
                landOfDevotionTileIds = landOfDevotionTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                enduringKnowledgeTileIds = enduringKnowledgeTileIds ?? new List<int>();
                enduringKnowledgeTileIds = enduringKnowledgeTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                windDriedLandTileIds = windDriedLandTileIds ?? new List<int>();
                windDriedLandTileIds = windDriedLandTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                explosiveLandTileIds = explosiveLandTileIds ?? new List<int>();
                explosiveLandTileIds = explosiveLandTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                chargeResonanceTileIds = chargeResonanceTileIds ?? new List<int>();
                chargeResonanceTileIds = chargeResonanceTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                beastResponseTileIds = beastResponseTileIds ?? new List<int>();
                beastResponseTileIds = beastResponseTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                plagueLandTileIds = plagueLandTileIds ?? new List<int>();
                plagueLandTileIds = plagueLandTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                mechRelicTileIds = mechRelicTileIds ?? new List<int>();
                mechRelicTileIds = mechRelicTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
                mineralizedForestTileIds = mineralizedForestTileIds ?? new List<int>();
                mineralizedForestTileIds = mineralizedForestTileIds.Where(tileId => tileId >= 0)
                    .Distinct().ToList();
            }
        }
    }

    public sealed class EasternZhouTileClimateOverride : IExposable
    {
        public int TileId = -1;
        public bool HasMinimumTemperature;
        public float MinimumTemperature;
        public bool HasMaximumTemperature;
        public float MaximumTemperature;

        public bool IsValid => TileId >= 0
            && (!HasMinimumTemperature || (!float.IsNaN(MinimumTemperature) && !float.IsInfinity(MinimumTemperature)))
            && (!HasMaximumTemperature || (!float.IsNaN(MaximumTemperature) && !float.IsInfinity(MaximumTemperature)))
            && (!HasMinimumTemperature || !HasMaximumTemperature || MinimumTemperature <= MaximumTemperature);

        public void ExposeData()
        {
            Scribe_Values.Look(ref TileId, "tileId", -1);
            Scribe_Values.Look(ref HasMinimumTemperature, "hasMinimumTemperature", false);
            Scribe_Values.Look(ref MinimumTemperature, "minimumTemperature", 0f);
            Scribe_Values.Look(ref HasMaximumTemperature, "hasMaximumTemperature", false);
            Scribe_Values.Look(ref MaximumTemperature, "maximumTemperature", 0f);
        }
    }

    public sealed class EasternZhouRiverTileName : IExposable
    {
        public int TileId = -1;
        public string DisplayName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref TileId, "tileId", -1);
            Scribe_Values.Look(ref DisplayName, "displayName");
        }
    }

    public sealed class EasternZhouLocalTerrainLayout : IExposable
    {
        public const int CurrentGridWidth = 64;
        public const int CurrentGridHeight = 64;

        public int TileId = -1;
        public int GridWidth = CurrentGridWidth;
        public int GridHeight = CurrentGridHeight;
        public string Cells = new string('0', CurrentGridWidth * CurrentGridHeight);
        public string SoilCells = new string('0', CurrentGridWidth * CurrentGridHeight);
        public List<EasternZhouBattleMarker> Markers = new List<EasternZhouBattleMarker>();
        public List<IntVec3> SteamGeyserCells = new List<IntVec3>();

        public bool HasOverrides => IsValid && Cells.Any(cell => cell != '0');
        public bool HasSoilOverrides => IsValidSoilData(SoilCells, GridWidth, GridHeight)
            && SoilCells.Any(cell => cell != '0');

        public char GetCell(int x, int z) => Cells[z * GridWidth + x];
        public char GetSoilCell(int x, int z) => SoilCells[z * GridWidth + x];

        public static bool IsValidData(string cells, int width, int height) =>
            (width == 32 && height == 32 || width == CurrentGridWidth && height == CurrentGridHeight)
            && cells != null
            && cells.Length == width * height
            && cells.All(cell => cell == '0' || cell == '1' || cell == '2' || cell == '3' || cell == '4');

        public static bool IsValidSoilData(string cells, int width, int height) =>
            (width == 32 && height == 32 || width == CurrentGridWidth && height == CurrentGridHeight)
            && cells != null
            && cells.Length == width * height
            && cells.All(cell => cell == '0' || cell == '1' || cell == '2' || cell == '3');

        public bool IsValid => IsValidData(Cells, GridWidth, GridHeight);

        public void ExposeData()
        {
            Scribe_Values.Look(ref TileId, "tileId", -1);
            Scribe_Values.Look(ref GridWidth, "gridWidth", CurrentGridWidth);
            Scribe_Values.Look(ref GridHeight, "gridHeight", CurrentGridHeight);
            Scribe_Values.Look(ref Cells, "cells");
            Scribe_Values.Look(ref SoilCells, "soilCells");
            Scribe_Collections.Look(ref Markers, "battleMarkers", LookMode.Deep);
            Scribe_Collections.Look(ref SteamGeyserCells, "steamGeyserCells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // Older saves used 32×32 masks and did not serialize dimensions.
                if (Cells != null && Cells.Length == 32 * 32
                    && GridWidth == CurrentGridWidth && GridHeight == CurrentGridHeight)
                {
                    GridWidth = 32;
                    GridHeight = 32;
                }
                if (Cells == null) Cells = new string('0', GridWidth * GridHeight);
                if (!IsValidSoilData(SoilCells, GridWidth, GridHeight))
                    SoilCells = new string('0', GridWidth * GridHeight);
                Markers = Markers ?? new List<EasternZhouBattleMarker>();
                Markers.RemoveAll(marker => marker == null || !marker.IsValid(GridWidth, GridHeight));
                SteamGeyserCells = SteamGeyserCells ?? new List<IntVec3>();
                SteamGeyserCells = SteamGeyserCells.Where(cell => cell.x >= 0 && cell.x < GridWidth
                    && cell.z >= 0 && cell.z < GridHeight).Distinct().ToList();
            }
        }

        public static bool IsValidGrid(int width, int height) =>
            (width == 32 && height == 32 || width == CurrentGridWidth && height == CurrentGridHeight);
    }

    /// <summary>Marker authored in a tile-map template; Cells use template-grid coordinates.</summary>
    public sealed class EasternZhouBattleMarker : IExposable
    {
        public string Id;
        public string Type;
        public string Shape;
        public List<IntVec3> Cells = new List<IntVec3>();

        public bool IsValid(int gridWidth, int gridHeight) =>
            !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Type)
            && (Shape == "Point" || Shape == "Zone") && Cells != null && Cells.Count > 0
            && (Shape != "Point" || Cells.Count == 1)
            && Cells.All(cell => cell.x >= 0 && cell.x < gridWidth && cell.z >= 0 && cell.z < gridHeight)
            && Cells.Distinct().Count() == Cells.Count;

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id");
            Scribe_Values.Look(ref Type, "type");
            Scribe_Values.Look(ref Shape, "shape");
            Scribe_Collections.Look(ref Cells, "cells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                Cells = Cells ?? new List<IntVec3>();
        }
    }
}
