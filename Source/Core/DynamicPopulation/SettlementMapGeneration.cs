using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public enum SettlementPlacementType { Corner, Edge, Interior, Elongated }
    public enum SettlementFacilityType
    {
        Bed, FarmingSpot, DiningSpot, CookingSpot, WellSpot, WorkshopSpot,
        SocialSpot, RecreationSpot, RestSpot, WanderSpot
    }

    public sealed class SettlementLayoutProfileDef : Def
    {
        public float farmlandRatio = 0.4f;
        public float residentialRatio = 0.2f;
        public float publicFacilityRatio = 0.1f;
        public float roadRatio = 0.15f;
        public float openSpaceRatio = 0.15f;
        public IntRange houseCount = new IntRange(4, 8);
        public int mainRoadWidth = 3;
        public int secondaryRoadWidth = 2;
        public int cornerWeight = 35;
        public int edgeWeight = 35;
        public int interiorWeight = 20;
        public int elongatedWeight = 10;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            float total = farmlandRatio + residentialRatio + publicFacilityRatio + roadRatio + openSpaceRatio;
            if (float.IsNaN(total) || float.IsInfinity(total) || Math.Abs(total - 1f) > 0.02f)
                yield return "Layout area ratios must sum to approximately 1.";
            if (houseCount.min < 1 || houseCount.max < houseCount.min) yield return "houseCount is invalid.";
        }
    }

    public sealed class SettlementFacilityRecord : IExposable
    {
        public string FacilityId;
        public string SettlementId;
        public SettlementFacilityType FacilityType;
        public int CellIndex;
        public int InteractionCellIndex;
        public int Capacity = 1;
        public string ThingDefName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref FacilityId, "facilityId");
            Scribe_Values.Look(ref SettlementId, "settlementId");
            Scribe_Values.Look(ref FacilityType, "facilityType", SettlementFacilityType.RestSpot);
            Scribe_Values.Look(ref CellIndex, "cellIndex", -1);
            Scribe_Values.Look(ref InteractionCellIndex, "interactionCellIndex", -1);
            Scribe_Values.Look(ref Capacity, "capacity", 1);
            Scribe_Values.Look(ref ThingDefName, "thingDefName");
        }
    }

    public sealed class SettlementPlacementCandidate
    {
        public CellRect Bounds;
        public SettlementPlacementType PlacementType;
        public float TerrainScore;
        public float WaterProximityScore;
        public float ConnectivityScore;
        public float LandingSpaceScore;
        public float PlacementFitScore;
        public float FinalScore;
        public bool IsValid;
        public string RejectionReason;
    }

    public sealed class SettlementLayoutPlan
    {
        public CellRect Bounds;
        public string LayoutProfileDefName;
        public int PlannedResidentCount;
        public SettlementArchitectureSelection Architecture;
        public SettlementRegionRecord Region;
        public string HousingTemplateDefName;
        public int RoadWidth;
        public List<CellRect> HouseBounds = new List<CellRect>();
        public List<IntVec3> FarmingPlotOrigins = new List<IntVec3>();
        public List<CellRect> FarmingPlotBounds = new List<CellRect>();
    }

    public sealed class SettlementGenerationResult
    {
        public bool Success;
        public string Reason;
        public CellRect Bounds;
        public SettlementPlacementType PlacementType;
        public int ActualArea;
        public int CandidateCount;
        public int ValidCandidateCount;
        public float MainComponentRetention;
        public int FacilityCount;
    }

    public static class SettlementFacilityRegistry
    {
        public static IReadOnlyList<SettlementFacilityRecord> GetFacilities(Map map,
            SettlementFacilityType? type = null)
        {
            CivilianSettlementState state = map?.GetComponent<MapComponent_ProtectedSettlement>()?.SettlementState;
            IEnumerable<SettlementFacilityRecord> records = state?.Facilities ?? Enumerable.Empty<SettlementFacilityRecord>();
            return records.Where(r => (!type.HasValue || r.FacilityType == type.Value)
                && (string.IsNullOrEmpty(r.ThingDefName) || (r.CellIndex >= 0
                    && r.CellIndex < map.cellIndices.NumGridCells
                    && map.thingGrid.ThingsListAtFast(map.cellIndices.IndexToCell(r.CellIndex))
                        .Any(t => t.def.defName == r.ThingDefName && t.Faction?.IsPlayer != true)))).ToList();
        }

        public static SettlementFacilityRecord TryGetFacility(Map map, string facilityId) =>
            GetFacilities(map).FirstOrDefault(r => string.Equals(r.FacilityId, facilityId, StringComparison.Ordinal));

        public static bool IsValidFacilityCell(Map map, IntVec3 cell) =>
            SettlementRegionService.TryGetProtectedArea(map, out ProtectedSettlementArea area) && area.Contains(cell);
    }

    public static class SettlementPlacementService
    {
        private const int CandidateSearchSalt = 0x2D4A19;
        private static readonly IntVec3[] Neighbors =
        {
            new IntVec3(1, 0, 0), new IntVec3(-1, 0, 0), new IntVec3(0, 0, 1), new IntVec3(0, 0, -1)
        };

        public static bool TryFindPlacement(Map map, SettlementGenerationRequest request,
            out SettlementPlacementCandidate selected, out SettlementGenerationResult result)
        {
            selected = null;
            result = new SettlementGenerationResult();
            if (map == null || request == null || map.Size.x < 72 || map.Size.z < 72)
            {
                result.Reason = "地图太小或没有聚落生成请求。";
                return false;
            }

            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetBySettlementId(request.SettlementId);
            CivilianSettlementDef requestedDef = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail(request.SettlementDefName);
            if (state == null || requestedDef == null)
            {
                result.Reason = "聚落记录或规模 Def 缺失。";
                return false;
            }

            List<CivilianSettlementDef> sizeOptions = GetSizeOptions(requestedDef,
                RimHistoryMod.CurrentSettings?.AllowSettlementSizeDowngrade ?? true);
            int maxCandidates = RimHistoryMod.CurrentSettings?.MaxPlacementCandidates ?? 64;
            System.Random random = new System.Random(unchecked(request.GenerationSeed ^ CandidateSearchSalt));
            int totalCandidates = 0;
            foreach (CivilianSettlementDef sizeDef in sizeOptions)
            {
                float targetRatio = Math.Min(0.9f, sizeDef.targetAreaRatio
                    * (RimHistoryMod.CurrentSettings?.SettlementAreaMultiplier ?? 1f));
                int targetArea = Math.Max(1, Mathf.RoundToInt(map.cellIndices.NumGridCells * targetRatio));
                SettlementPlacementCandidate best = null;
                int targetCandidates = Math.Max(1, maxCandidates / sizeOptions.Count);
                for (int i = 0; i < targetCandidates && totalCandidates < maxCandidates; i++)
                {
                    SettlementLayoutProfileDef profile = DefDatabase<SettlementLayoutProfileDef>.GetNamedSilentFail(sizeDef.layoutProfile);
                    SettlementPlacementCandidate candidate = BuildCandidate(map, targetArea, sizeDef, profile, random);
                    totalCandidates++;
                    result.CandidateCount++;
                    if (candidate == null) continue;
                    if (!ValidateTerrain(map, candidate, out string reason)) candidate.RejectionReason = reason;
                    else if (!ValidateConnectivity(map, candidate, out float retention))
                    {
                        candidate.RejectionReason = "候选区域会严重分割地图主要通行区。";
                        candidate.ConnectivityScore = retention;
                    }
                    else
                    {
                        candidate.IsValid = true;
                        candidate.ConnectivityScore = retention;
                        candidate.TerrainScore = (RimHistoryMod.CurrentSettings?.EnableTerrainAdaptivePlacement ?? true)
                            ? ScoreTerrain(map, candidate.Bounds) : 1f;
                        candidate.WaterProximityScore = ScoreWaterProximity(map, candidate.Bounds);
                        candidate.LandingSpaceScore = LandingSpaceExists(map, candidate.Bounds) ? 1f : 0f;
                        candidate.PlacementFitScore = ScorePlacementFit(map, candidate);
                        if (candidate.LandingSpaceScore <= 0f)
                            candidate.RejectionReason = "没有保留足够大的连续空地。";
                        else
                        {
                            candidate.FinalScore = candidate.TerrainScore * 0.30f
                                + candidate.ConnectivityScore * 0.25f + candidate.LandingSpaceScore * 0.20f
                                + candidate.WaterProximityScore * 0.15f + candidate.PlacementFitScore * 0.10f;
                            result.ValidCandidateCount++;
                            if (best == null || candidate.FinalScore > best.FinalScore) best = candidate;
                        }
                    }
                }
                if (best == null) continue;

                state.SettlementDefName = sizeDef.defName;
                state.TargetAreaRatio = targetRatio;
                state.ResidentCount = Math.Min(state.ResidentCount, sizeDef.residentCountRange.max);
                state.ResidentCount = Math.Max(sizeDef.residentCountRange.min, state.ResidentCount);
                request.SettlementDefName = sizeDef.defName;
                request.TargetAreaRatio = targetRatio;
                request.TargetResidentCount = state.ResidentCount;
                selected = best;
                result.Bounds = best.Bounds;
                result.PlacementType = best.PlacementType;
                result.ActualArea = best.Bounds.Area;
                result.MainComponentRetention = best.ConnectivityScore;
                return true;
            }
            result.Reason = "在候选上限内没有同时满足地形、连通性和降落空地要求的位置。";
            return false;
        }

        private static List<CivilianSettlementDef> GetSizeOptions(CivilianSettlementDef requested, bool allowDowngrade)
        {
            List<CivilianSettlementDef> result = new List<CivilianSettlementDef> { requested };
            if (!allowDowngrade) return result;
            string[] order = requested.defName == "HRW_Settlement_Large"
                ? new[] { "HRW_Settlement_Normal", "HRW_Settlement_Small" }
                : requested.defName == "HRW_Settlement_Normal"
                    ? new[] { "HRW_Settlement_Small" } : Array.Empty<string>();
            foreach (string name in order)
            {
                CivilianSettlementDef def = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail(name);
                if (def != null) result.Add(def);
            }
            return result;
        }

        private static SettlementPlacementCandidate BuildCandidate(Map map, int area,
            CivilianSettlementDef def, SettlementLayoutProfileDef profile, System.Random random)
        {
            float aspect = Mathf.Lerp(def.minAspectRatio, def.maxAspectRatio, (float)random.NextDouble());
            int width = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(area * aspect)), 36, map.Size.x - 8);
            int height = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(area / aspect)), 36, map.Size.z - 8);
            if (random.Next(2) == 0) { int swap = width; width = height; height = swap; }
            if (width >= map.Size.x - 6 || height >= map.Size.z - 6) return null;

            SettlementPlacementType type = PickPlacementType(def, profile, random);
            int corridor = RimHistoryMod.CurrentSettings?.MinimumPreferredCorridorWidth ?? 8;
            int margin = Math.Max(3, corridor);
            bool edgeAlongVerticalBorder = type == SettlementPlacementType.Edge && random.Next(2) == 0;
            if (type == SettlementPlacementType.Interior || type == SettlementPlacementType.Elongated)
            {
                width = Math.Min(width, map.Size.x - margin * 2);
                height = Math.Min(height, map.Size.z - margin * 2);
            }
            else if (type == SettlementPlacementType.Edge)
            {
                width = Math.Min(width, edgeAlongVerticalBorder ? map.Size.x - 1 : map.Size.x - margin * 2);
                height = Math.Min(height, edgeAlongVerticalBorder ? map.Size.z - margin * 2 : map.Size.z - 1);
            }
            if (width < 36 || height < 36) return null;
            if (type == SettlementPlacementType.Elongated
                && Math.Max(width, height) / (float)Math.Min(width, height) < 1.5f)
            {
                if (width > height) width = Math.Min(map.Size.x - margin * 2, width + 12);
                else height = Math.Min(map.Size.z - margin * 2, height + 12);
                if (Math.Max(width, height) / (float)Math.Min(width, height) < 1.3f
                    || width * height > area * 1.3f) return null;
            }
            int x, z;
            if (type == SettlementPlacementType.Corner)
            {
                x = random.Next(2) == 0 ? 0 : map.Size.x - width;
                z = random.Next(2) == 0 ? 0 : map.Size.z - height;
            }
            else if (type == SettlementPlacementType.Edge)
            {
                if (edgeAlongVerticalBorder)
                {
                    x = random.Next(2) == 0 ? 0 : map.Size.x - width;
                    z = random.Next(corridor, map.Size.z - height - corridor + 1);
                }
                else
                {
                    z = random.Next(2) == 0 ? 0 : map.Size.z - height;
                    x = random.Next(corridor, map.Size.x - width - corridor + 1);
                }
            }
            else
            {
                x = random.Next(margin, map.Size.x - width - margin + 1);
                z = random.Next(margin, map.Size.z - height - margin + 1);
            }
            return new SettlementPlacementCandidate
            {
                Bounds = new CellRect(x, z, width, height),
                PlacementType = type
            };
        }

        private static SettlementPlacementType PickPlacementType(CivilianSettlementDef def,
            SettlementLayoutProfileDef profile, System.Random random)
        {
            int corner = def.allowCornerPlacement ? Math.Max(0, profile?.cornerWeight ?? 35) : 0;
            int edge = def.allowEdgePlacement ? Math.Max(0, profile?.edgeWeight ?? 35) : 0;
            int interior = def.allowInteriorPlacement ? Math.Max(0, profile?.interiorWeight ?? 20) : 0;
            int elongated = Math.Max(0, profile?.elongatedWeight ?? 10);
            int total = corner + edge + interior + elongated;
            if (total <= 0) return def.allowInteriorPlacement
                ? SettlementPlacementType.Interior : def.allowEdgePlacement
                    ? SettlementPlacementType.Edge : SettlementPlacementType.Corner;
            int draw = random.Next(total);
            if (draw < corner) return SettlementPlacementType.Corner;
            draw -= corner;
            if (draw < edge) return SettlementPlacementType.Edge;
            draw -= edge;
            if (draw < interior) return SettlementPlacementType.Interior;
            return SettlementPlacementType.Elongated;
        }

        private static bool ValidateTerrain(Map map, SettlementPlacementCandidate candidate, out string reason)
        {
            reason = null;
            int bad = 0, naturalEdifice = 0, total = candidate.Bounds.Area;
            foreach (IntVec3 cell in candidate.Bounds.Cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
                if (terrain == null || terrain.IsWater) { bad++; continue; }
                if (!cell.Standable(map)) bad++;
                Thing edifice = map.edificeGrid[cell];
                if (edifice != null)
                {
                    if (edifice.def?.building?.isNaturalRock == true) naturalEdifice++;
                    else { reason = "候选区域与现有建筑重叠。"; return false; }
                }
                RoofDef roof = map.roofGrid.RoofAt(cell);
                if (roof != null && roof.isNatural) bad++;
            }
            float badRatio = bad / (float)total;
            float rockRatio = naturalEdifice / (float)total;
            if (badRatio > 0.05f) { reason = "不可开发地形超过5%。"; return false; }
            if (rockRatio > 0.15f) { reason = "天然岩石覆盖超过15%。"; return false; }
            return true;
        }

        private static float ScoreTerrain(Map map, CellRect rect)
        {
            int good = 0, all = 0;
            foreach (IntVec3 cell in rect.Cells)
            {
                all++;
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
                if (terrain != null && !terrain.IsWater && cell.Standable(map)
                    && map.edificeGrid[cell] == null) good++;
            }
            return all == 0 ? 0f : good / (float)all;
        }

        private static float ScoreWaterProximity(Map map, CellRect rect)
        {
            int water = 0, checkedCells = 0;
            const int radius = 8;
            for (int z = Math.Max(0, rect.minZ - radius); z <= Math.Min(map.Size.z - 1, rect.maxZ + radius); z++)
            for (int x = Math.Max(0, rect.minX - radius); x <= Math.Min(map.Size.x - 1, rect.maxX + radius); x++)
            {
                if (rect.Contains(new IntVec3(x, 0, z))) continue;
                if (Math.Min(Math.Min(Math.Abs(x - rect.minX), Math.Abs(x - rect.maxX)),
                    Math.Min(Math.Abs(z - rect.minZ), Math.Abs(z - rect.maxZ))) > radius) continue;
                checkedCells++;
                if (map.terrainGrid.TerrainAt(new IntVec3(x, 0, z))?.IsWater == true) water++;
            }
            return checkedCells == 0 ? 0f : Mathf.Clamp01(water / (checkedCells * 0.15f));
        }

        private static float ScorePlacementFit(Map map, SettlementPlacementCandidate candidate)
        {
            CellRect rect = candidate.Bounds;
            bool touchesBoundary = rect.minX == 0 || rect.minZ == 0
                || rect.maxX == map.Size.x - 1 || rect.maxZ == map.Size.z - 1;
            if (candidate.PlacementType == SettlementPlacementType.Corner)
                return (rect.minX == 0 || rect.maxX == map.Size.x - 1)
                    && (rect.minZ == 0 || rect.maxZ == map.Size.z - 1) ? 1f : 0f;
            if (candidate.PlacementType == SettlementPlacementType.Edge) return touchesBoundary ? 1f : 0f;
            if (candidate.PlacementType == SettlementPlacementType.Interior) return touchesBoundary ? 0f : 1f;
            return Math.Max(rect.Width, rect.Height) / (float)Math.Min(rect.Width, rect.Height) >= 1.3f ? 1f : 0.5f;
        }

        private static bool ValidateConnectivity(Map map, SettlementPlacementCandidate candidate, out float retention)
        {
            HashSet<int> baseline = FindLargestComponent(map, null);
            if (baseline.Count == 0) { retention = 0f; return false; }
            HashSet<int> after = FindLargestComponent(map, candidate.Bounds);
            int baselineOutside = baseline.Count(i => !candidate.Bounds.Contains(
                new IntVec3(i % map.Size.x, 0, i / map.Size.x)));
            retention = baselineOutside == 0 ? 0f : Math.Min(1f, after.Count / (float)baselineOutside);
            float required = RimHistoryMod.CurrentSettings?.MinimumMainComponentRetention ?? 0.8f;
            return after.Count > 0 && retention >= required;
        }

        private static HashSet<int> FindLargestComponent(Map map, CellRect? blocked)
        {
            HashSet<int> visited = new HashSet<int>();
            HashSet<int> largest = new HashSet<int>();
            for (int z = 1; z < map.Size.z - 1; z++)
            for (int x = 1; x < map.Size.x - 1; x++)
            {
                IntVec3 first = new IntVec3(x, 0, z);
                int firstIndex = map.cellIndices.CellToIndex(first);
                if (visited.Contains(firstIndex) || !Walkable(map, first, blocked)) continue;
                HashSet<int> component = new HashSet<int> { firstIndex };
                Queue<IntVec3> queue = new Queue<IntVec3>();
                queue.Enqueue(first);
                while (queue.Count > 0)
                {
                    IntVec3 cell = queue.Dequeue();
                    foreach (IntVec3 offset in Neighbors)
                    {
                        IntVec3 next = cell + offset;
                        if (!next.InBounds(map) || !Walkable(map, next, blocked)) continue;
                        int index = map.cellIndices.CellToIndex(next);
                        if (visited.Add(index)) { component.Add(index); queue.Enqueue(next); }
                    }
                }
                visited.Add(firstIndex);
                if (component.Count > largest.Count) largest = component;
            }
            return largest;
        }

        private static bool Walkable(Map map, IntVec3 cell, CellRect? blocked) =>
            (!blocked.HasValue || !blocked.Value.Contains(cell)) && cell.Standable(map)
            && map.terrainGrid.TerrainAt(cell)?.IsWater != true;

        private static bool LandingSpaceExists(Map map, CellRect village)
        {
            const int size = 25;
            for (int z = 2; z <= map.Size.z - size - 2; z += 5)
            for (int x = 2; x <= map.Size.x - size - 2; x += 5)
            {
                CellRect area = new CellRect(x, z, size, size);
                if (area.Overlaps(village)) continue;
                bool valid = true;
                foreach (IntVec3 cell in area.Cells)
                    if (!cell.Standable(map) || map.terrainGrid.TerrainAt(cell)?.IsWater == true
                        || map.edificeGrid[cell] != null) { valid = false; break; }
                if (valid) return true;
            }
            return false;
        }
    }

    public static class SettlementMapGenerator
    {
        private static readonly IntVec3[] FacilityNeighbors =
        {
            new IntVec3(1, 0, 0), new IntVec3(-1, 0, 0), new IntVec3(0, 0, 1), new IntVec3(0, 0, -1)
        };

        public static bool TryGenerateSettlement(Map map, SettlementGenerationRequest request,
            out SettlementGenerationResult result)
        {
            result = new SettlementGenerationResult();
            if (map == null || request == null) { result.Reason = "无效地图或生成请求。"; return false; }
            WorldComponent_DynamicPopulation registry = Find.World?.GetComponent<WorldComponent_DynamicPopulation>();
            CivilianSettlementState state = registry?.GetBySettlementId(request.SettlementId);
            MapComponent_ProtectedSettlement mapComponent = map.GetComponent<MapComponent_ProtectedSettlement>();
            if (state == null || mapComponent == null || state.LifecycleState != SettlementLifecycleState.Eligible)
            {
                result.Reason = "聚落记录未处于 Eligible 状态，或地图保护组件缺失。";
                return false;
            }
            string priorSettlementDefName = state.SettlementDefName;
            float priorTargetAreaRatio = state.TargetAreaRatio;
            int priorResidentCount = state.ResidentCount;
            SettlementRegionRecord priorRegion = state.Region;
            SettlementLifecycleState priorLifecycle = state.LifecycleState;
            List<SettlementFacilityRecord> priorFacilities = state.Facilities;
            string priorProfile = state.LayoutProfileDefName;
            string priorPlacement = state.PlacementType;
            int priorArea = state.ActualArea;
            int priorLayoutSeed = state.LayoutSeed;
            int priorLayoutVersion = state.LayoutGenerationVersion;
            int priorArchitectureVersion = state.ArchitectureGenerationVersion;
            int priorArchitectureSeed = state.ArchitectureSeed;
            string priorRegionProfile = state.RegionalProfileDefName;
            string priorLayoutStyle = state.LayoutStyleDefName;
            string priorMaterialProfile = state.MaterialProfileDefName;
            string priorHousingTemplate = state.HousingTemplateDefName;
            SettlementPerimeterStyle priorPerimeter = state.PerimeterStyle;
            string priorWallStuff = state.WallStuffDefName;
            string priorDoorStuff = state.DoorStuffDefName;

            if (!SettlementPlacementService.TryFindPlacement(map, request, out SettlementPlacementCandidate candidate, out result))
            {
                registry?.CommitNoPlacement(request.TileId, result.Reason);
                return false;
            }

            SettlementLayoutProfileDef profile = DefDatabase<SettlementLayoutProfileDef>.GetNamedSilentFail(
                DefDatabase<CivilianSettlementDef>.GetNamed(request.SettlementDefName).layoutProfile);
            if (profile == null)
            {
                RestoreRequestState(state, priorSettlementDefName, priorTargetAreaRatio, priorResidentCount);
                result.Reason = "找不到布局配置。"; return false;
            }
            SettlementArchitectureSelection architecture = SettlementArchitectureSelector.Select(map, request,
                new SettlementGenerationDecisionContext { Candidate = candidate });
            if (architecture == null)
            {
                RestoreRequestState(state, priorSettlementDefName, priorTargetAreaRatio, priorResidentCount);
                result.Reason = "找不到可用的地域布局、材料或住宅模板。";
                return false;
            }
            SettlementRegionRecord region = architecture.PlannedRegion;
            if (region == null || !region.IsValidForMap(map.Size.x, map.Size.z))
            {
                RestoreRequestState(state, priorSettlementDefName, priorTargetAreaRatio, priorResidentCount);
                result.Reason = "地域布局产生了无效的聚落范围。";
                return false;
            }
            if (!TryCreateLayoutPlan(map, request, candidate, profile, architecture, region, out SettlementLayoutPlan plan))
            {
                RestoreRequestState(state, priorSettlementDefName, priorTargetAreaRatio, priorResidentCount);
                result.Reason = "无法在候选区域内预先布置住宅和床位。";
                return false;
            }
            TerrainDef[,] oldTerrain = new TerrainDef[region.Width, region.Height];
            RoofDef[,] oldRoof = new RoofDef[region.Width, region.Height];
            List<Thing> spawned = new List<Thing>();
            state.Region = region;
            state.LifecycleState = SettlementLifecycleState.Reserved;
            state.LayoutProfileDefName = profile.defName;
            state.PlacementType = candidate.PlacementType.ToString();
            state.ActualArea = region.CellCount;
            state.LayoutSeed = request.GenerationSeed;
            state.LayoutGenerationVersion = request.GenerationVersion;
            state.ArchitectureGenerationVersion = 1;
            state.ArchitectureSeed = architecture.Seed;
            state.RegionalProfileDefName = architecture.RegionProfile?.defName ?? "HRW_Region_Generic";
            state.LayoutStyleDefName = architecture.LayoutStyle.defName;
            state.MaterialProfileDefName = architecture.MaterialProfile.defName;
            state.HousingTemplateDefName = architecture.HousingTemplate?.defName;
            state.PerimeterStyle = architecture.PerimeterStyle;
            state.WallStuffDefName = architecture.WallStuffDefName;
            state.DoorStuffDefName = architecture.DoorStuffDefName;
            if (!mapComponent.RegisterRegion(state))
            {
                state.Region = priorRegion; state.LifecycleState = priorLifecycle;
                RestoreRequestState(state, priorSettlementDefName, priorTargetAreaRatio, priorResidentCount);
                state.Facilities = priorFacilities;
                state.LayoutProfileDefName = priorProfile; state.PlacementType = priorPlacement;
                state.ActualArea = priorArea; state.LayoutSeed = priorLayoutSeed;
                state.LayoutGenerationVersion = priorLayoutVersion;
                state.ArchitectureGenerationVersion = priorArchitectureVersion;
                state.ArchitectureSeed = priorArchitectureSeed;
                state.RegionalProfileDefName = priorRegionProfile;
                state.LayoutStyleDefName = priorLayoutStyle;
                state.MaterialProfileDefName = priorMaterialProfile;
                state.HousingTemplateDefName = priorHousingTemplate;
                state.PerimeterStyle = priorPerimeter;
                state.WallStuffDefName = priorWallStuff;
                state.DoorStuffDefName = priorDoorStuff;
                mapComponent.ClearRegion(); result.Reason = "未能注册聚落保护区域。"; return false;
            }

            try
            {
                using (SettlementGenerationAuthorization.Begin(map, request.SettlementId))
                {
                    for (int dx = 0; dx < region.Width; dx++)
                    for (int dz = 0; dz < region.Height; dz++)
                    {
                        IntVec3 cell = new IntVec3(region.MinX + dx, 0, region.MinZ + dz);
                        if (!SettlementAccessPolicy.CanGenerateSettlementContent(map, cell, request.SettlementId))
                            throw new InvalidOperationException("区域授权不包含单元格 " + cell + ".");
                        oldTerrain[dx, dz] = map.terrainGrid.TerrainAt(cell);
                        oldRoof[dx, dz] = map.roofGrid.RoofAt(cell);
                    }
                    if (!GenerateLayout(map, request, plan, spawned, state.Facilities))
                        throw new InvalidOperationException("无法完整布置围墙、住宅或设施。");
                    if (!SettlementLifecycleService.TryMarkGenerated(state))
                        throw new InvalidOperationException("无法提交 Generated 生命周期状态。");
                    SettlementPersistenceService.RecordOriginalLayout(map, state, spawned, oldTerrain, oldRoof);
                }
                result.Success = true;
                result.FacilityCount = state.Facilities.Count;
                return true;
            }
            catch (Exception exception)
            {
                foreach (Thing thing in spawned.Where(t => t != null && !t.Destroyed).ToList()) thing.Destroy(DestroyMode.Vanish);
                for (int dx = 0; dx < region.Width; dx++)
                for (int dz = 0; dz < region.Height; dz++)
                {
                    IntVec3 cell = new IntVec3(region.MinX + dx, 0, region.MinZ + dz);
                    if (oldTerrain[dx, dz] != null) map.terrainGrid.SetTerrain(cell, oldTerrain[dx, dz]);
                    map.roofGrid.SetRoof(cell, oldRoof[dx, dz]);
                }
                state.Region = priorRegion; state.LifecycleState = priorLifecycle;
                RestoreRequestState(state, priorSettlementDefName, priorTargetAreaRatio, priorResidentCount);
                state.LayoutProfileDefName = priorProfile; state.PlacementType = priorPlacement; state.ActualArea = priorArea;
                state.LayoutSeed = priorLayoutSeed; state.LayoutGenerationVersion = priorLayoutVersion;
                state.ArchitectureGenerationVersion = priorArchitectureVersion;
                state.ArchitectureSeed = priorArchitectureSeed;
                state.RegionalProfileDefName = priorRegionProfile;
                state.LayoutStyleDefName = priorLayoutStyle;
                state.MaterialProfileDefName = priorMaterialProfile;
                state.HousingTemplateDefName = priorHousingTemplate;
                state.PerimeterStyle = priorPerimeter;
                state.WallStuffDefName = priorWallStuff;
                state.DoorStuffDefName = priorDoorStuff;
                state.Facilities = priorFacilities ?? new List<SettlementFacilityRecord>();
                mapComponent.ClearRegion();
                result.Reason = exception.Message;
                Log.Error("[RimHistory][DPS] Settlement generation rolled back on Tile " + request.TileId + ": " + exception);
                return false;
            }
        }

        private static void RestoreRequestState(CivilianSettlementState state, string defName, float areaRatio, int residents)
        {
            state.SettlementDefName = defName;
            state.TargetAreaRatio = areaRatio;
            state.ResidentCount = residents;
        }

        /// <summary>Map objects are restored by RimWorld's map serializer; this verifies and rebuilds the authoritative area cache.</summary>
        public static bool TryRestoreSettlementLayout(Map map, CivilianSettlementState state)
        {
            if (map == null || state == null || state.LifecycleState != SettlementLifecycleState.Generated
                || state.Region == null || !state.Region.IsValidForMap(map.Size.x, map.Size.z)
                || !map.Tile.Valid || (int)map.Tile != state.TileId) return false;
            MapComponent_ProtectedSettlement component = map.GetComponent<MapComponent_ProtectedSettlement>();
            return component != null && component.RegisterRegion(state);
        }

        public static bool TryCreateLayoutPlan(Map map, SettlementGenerationRequest request,
            SettlementPlacementCandidate candidate, SettlementLayoutProfileDef profile,
            SettlementArchitectureSelection architecture, SettlementRegionRecord region, out SettlementLayoutPlan plan)
        {
            plan = null;
            if (map == null || request == null || candidate == null || profile == null
                || architecture?.LayoutStyle == null || architecture.HousingTemplate == null || region == null) return false;
            int residents = Math.Max(1, request.TargetResidentCount);
            int range = Math.Max(1, profile.houseCount.max - profile.houseCount.min + 1);
            int neededHouses = Mathf.CeilToInt(residents / (float)architecture.HousingTemplate.beds);
            int houseCount = Mathf.Clamp(Math.Max(profile.houseCount.min, neededHouses)
                + (int)(unchecked((uint)architecture.Seed) % (uint)range), 1, 20);
            int houseWidth = architecture.HousingTemplate.width;
            int houseHeight = architecture.HousingTemplate.height;
            int spacing = Math.Max(5, architecture.LayoutStyle.houseSpacing);
            int mainRoadWidth = architecture.LayoutStyle.mainRoadWidth.min
                + (int)(unchecked((uint)architecture.Seed) % (uint)(architecture.LayoutStyle.mainRoadWidth.max
                    - architecture.LayoutStyle.mainRoadWidth.min + 1));
            SettlementLayoutPlan proposed = new SettlementLayoutPlan
            {
                Bounds = candidate.Bounds,
                LayoutProfileDefName = profile.defName,
                PlannedResidentCount = residents,
                Architecture = architecture,
                Region = region,
                HousingTemplateDefName = architecture.HousingTemplate.defName,
                RoadWidth = mainRoadWidth
            };
            HashSet<IntVec3> roadCells = new HashSet<IntVec3>();
            AddRoadCells(candidate.Bounds, architecture, mainRoadWidth, roadCells);
            int rowStep = houseHeight + spacing;
            int columnStep = houseWidth + spacing;
            int rowIndex = 0;
            for (int z = candidate.Bounds.minZ + 6; z + houseHeight < candidate.Bounds.maxZ - 5
                && proposed.HouseBounds.Count < houseCount; z += rowStep, rowIndex++)
            for (int x = candidate.Bounds.minX + 6 + ((architecture.LayoutStyle.disperseHomes && rowIndex % 2 == 1) ? spacing / 2 : 0);
                x + houseWidth < candidate.Bounds.maxX - 5 && proposed.HouseBounds.Count < houseCount; x += columnStep)
            {
                CellRect house = new CellRect(x, z, houseWidth, houseHeight);
                if (!CanFitHouse(map, house, architecture.LayoutStyle, region)
                    || house.Cells.Any(roadCells.Contains)) continue;
                if (proposed.HouseBounds.Any(existing => existing.Overlaps(house))) continue;
                proposed.HouseBounds.Add(house);
            }
            if (proposed.HouseBounds.Count == 0) return false;
            int fieldCount = Math.Max(1, Mathf.CeilToInt(residents / 3f * architecture.LayoutStyle.fieldCountMultiplier));
            System.Random fieldRandom = new System.Random(architecture.Seed ^ 0x63A31D);
            for (int i = 0; i < fieldCount && proposed.FarmingPlotBounds.Count < fieldCount; i++)
            {
                CellRect field = FindFieldBounds(map, candidate.Bounds, architecture, region, i, fieldRandom);
                if (field.IsEmpty || proposed.HouseBounds.Any(h => h.Overlaps(field))
                    || proposed.FarmingPlotBounds.Any(existing => existing.Overlaps(field))) continue;
                proposed.FarmingPlotBounds.Add(field);
                proposed.FarmingPlotOrigins.Add(field.Min);
            }
            plan = proposed;
            return true;
        }

        private static bool CanFitHouse(Map map, CellRect house, SettlementLayoutStyleDef style, SettlementRegionRecord region)
        {
            int waterClearance = Math.Max(0, style.minimumWaterDistance);
            foreach (IntVec3 cell in house.Cells)
            {
                if (!cell.InBounds(map) || !CellInRegion(region, map.Size.x, cell) || !cell.Standable(map) || map.terrainGrid.TerrainAt(cell)?.IsWater == true
                    || map.edificeGrid[cell] != null) return false;
                if (style.preserveTrees && map.thingGrid.ThingsListAtFast(cell)
                    .OfType<Plant>().Any(p => p.def.plant?.IsTree == true)) return false;
            }
            if (waterClearance > 0)
            {
                for (int z = Math.Max(0, house.minZ - waterClearance); z <= Math.Min(map.Size.z - 1, house.maxZ + waterClearance); z++)
                for (int x = Math.Max(0, house.minX - waterClearance); x <= Math.Min(map.Size.x - 1, house.maxX + waterClearance); x++)
                {
                    IntVec3 cell = new IntVec3(x, 0, z);
                    int dx = x < house.minX ? house.minX - x : x > house.maxX ? x - house.maxX : 0;
                    int dz = z < house.minZ ? house.minZ - z : z > house.maxZ ? z - house.maxZ : 0;
                    if (dx + dz < waterClearance && map.terrainGrid.TerrainAt(cell)?.IsWater == true) return false;
                }
            }
            return true;
        }

        private static void AddRoadCells(CellRect bounds, SettlementArchitectureSelection architecture,
            int roadWidth, HashSet<IntVec3> roadCells)
        {
            SettlementLayoutKind kind = architecture.LayoutStyle.layoutKind;
            int centerX = bounds.minX + bounds.Width / 2;
            int centerZ = bounds.minZ + bounds.Height / 2;
            if (kind == SettlementLayoutKind.Riverside)
            {
                if (architecture.RiverAlongX)
                {
                    for (int x = bounds.minX + 1; x < bounds.maxX; x++)
                    for (int z = Math.Max(bounds.minZ, centerZ - roadWidth / 2); z <= Math.Min(bounds.maxZ, centerZ + roadWidth / 2); z++)
                        roadCells.Add(new IntVec3(x, 0, z));
                }
                else AddVerticalRoad(bounds, centerX, roadWidth, roadCells);
                return;
            }
            if (kind == SettlementLayoutKind.Valley || kind == SettlementLayoutKind.Woodland)
            {
                int amplitude = kind == SettlementLayoutKind.Valley ? Math.Max(2, bounds.Width / 12) : Math.Max(1, bounds.Width / 20);
                for (int z = bounds.minZ; z <= bounds.maxZ; z++)
                {
                    int x = Mathf.Clamp(centerX + Mathf.RoundToInt(Mathf.Sin((z - bounds.minZ) * 0.12f) * amplitude), bounds.minX + 1, bounds.maxX - 1);
                    for (int offset = 0; offset < roadWidth; offset++)
                        roadCells.Add(new IntVec3(Mathf.Clamp(x + offset - roadWidth / 2, bounds.minX + 1, bounds.maxX - 1), 0, z));
                }
                return;
            }
            AddVerticalRoad(bounds, centerX, roadWidth, roadCells);
            if (kind == SettlementLayoutKind.Plain || kind == SettlementLayoutKind.Oasis)
            {
                int secondaryWidth = Math.Max(1, architecture.LayoutStyle.secondaryRoadWidth.min);
                for (int x = bounds.minX; x <= bounds.maxX; x++)
                for (int z = Math.Max(bounds.minZ + 1, centerZ - secondaryWidth / 2);
                    z <= Math.Min(bounds.maxZ - 1, centerZ + secondaryWidth / 2); z++)
                    roadCells.Add(new IntVec3(x, 0, z));
            }
            else if (kind == SettlementLayoutKind.Pastoral)
            {
                for (int z = centerZ; z <= Math.Min(bounds.maxZ, centerZ + bounds.Height / 4); z++)
                    roadCells.Add(new IntVec3(centerX, 0, z));
            }
        }

        private static void AddVerticalRoad(CellRect bounds, int centerX, int width, HashSet<IntVec3> cells)
        {
            for (int x = Math.Max(bounds.minX + 1, centerX - width / 2); x <= Math.Min(bounds.maxX - 1, centerX + width / 2); x++)
            for (int z = bounds.minZ; z <= bounds.maxZ; z++) cells.Add(new IntVec3(x, 0, z));
        }

        private static bool CellInRegion(SettlementRegionRecord region, int mapWidth, IntVec3 cell)
        {
            if (region == null || cell.x < region.MinX || cell.x >= region.MinX + region.Width
                || cell.z < region.MinZ || cell.z >= region.MinZ + region.Height) return false;
            return region.Shape == SettlementRegionShape.Rectangle
                || (region.CustomCellIndices?.Contains(cell.z * mapWidth + cell.x) == true);
        }

        private static CellRect FindFieldBounds(Map map, CellRect bounds, SettlementArchitectureSelection architecture,
            SettlementRegionRecord region, int index, System.Random random)
        {
            int width = architecture.LayoutStyle.fieldWidth;
            int height = architecture.LayoutStyle.fieldHeight;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                int x, z;
                switch (architecture.LayoutStyle.layoutKind)
                {
                    case SettlementLayoutKind.Riverside:
                        x = architecture.RiverAlongX ? bounds.minX + 5 + (index * (width + 2)) % Math.Max(1, bounds.Width - width - 10)
                            : bounds.minX + bounds.Width / 2 + bounds.Width / 5;
                        z = architecture.RiverAlongX ? bounds.minZ + bounds.Height / 2 + bounds.Height / 5
                            : bounds.minZ + 5 + (index * (height + 2)) % Math.Max(1, bounds.Height - height - 10);
                        break;
                    case SettlementLayoutKind.Valley:
                        x = bounds.minX + (bounds.Width - width) / 2 + random.Next(-Math.Max(1, bounds.Width / 8), Math.Max(2, bounds.Width / 8));
                        z = bounds.minZ + 4 + (index % 2) * Math.Max(1, bounds.Height / 5);
                        break;
                    case SettlementLayoutKind.Woodland:
                        x = bounds.minX + 3 + random.Next(Math.Max(1, bounds.Width - width - 6));
                        z = bounds.minZ + 3 + random.Next(Math.Max(1, bounds.Height - height - 6));
                        break;
                    case SettlementLayoutKind.Pastoral:
                        x = bounds.minX + 4 + index * (width + 5);
                        z = bounds.minZ + bounds.Height / 2;
                        break;
                    case SettlementLayoutKind.Oasis:
                        x = architecture.RiverAlongX ? bounds.minX + bounds.Width / 2 : bounds.minX + 5 + index * (width + 2);
                        z = architecture.RiverAlongX ? bounds.minZ + 5 + index * (height + 2) : bounds.minZ + bounds.Height / 2;
                        break;
                    default:
                        x = bounds.minX + bounds.Width / 2 + 5 + index * (width + 2);
                        z = bounds.minZ + 4 + (index % 2) * Math.Max(1, bounds.Height / 3);
                        break;
                }
                x = Mathf.Clamp(x, bounds.minX + 2, bounds.maxX - width - 1);
                z = Mathf.Clamp(z, bounds.minZ + 2, bounds.maxZ - height - 1);
                CellRect field = new CellRect(x, z, width, height);
                if (field.Cells.Any(c => !CellInRegion(region, map.Size.x, c) || !c.Standable(map) || map.terrainGrid.TerrainAt(c)?.IsWater == true
                    || map.edificeGrid[c] != null || (architecture.LayoutStyle.preserveTrees
                        && map.thingGrid.ThingsListAtFast(c).OfType<Plant>().Any(p => p.def.plant?.IsTree == true)))) continue;
                return field;
            }
            return CellRect.Empty;
        }

        private static bool GenerateLayout(Map map, SettlementGenerationRequest request, SettlementLayoutPlan plan,
            List<Thing> spawned, List<SettlementFacilityRecord> facilities)
        {
            CellRect bounds = plan.Bounds;
            SettlementArchitectureSelection architecture = plan.Architecture;
            SettlementLayoutStyleDef style = architecture.LayoutStyle;
            SettlementBuildingTemplateDef template = architecture.HousingTemplate;
            ThingDef wallDef = DefDatabase<ThingDef>.GetNamedSilentFail(template.wallThingDefName);
            ThingDef doorDef = DefDatabase<ThingDef>.GetNamedSilentFail(template.doorThingDefName);
            if (wallDef == null || doorDef == null) return false;
            HashSet<IntVec3> used = new HashSet<IntVec3>();
            if (!GeneratePerimeter(map, bounds, plan.Region, architecture, wallDef, doorDef, spawned)) return false;

            TerrainDef road = DefDatabase<TerrainDef>.GetNamedSilentFail(architecture.MaterialProfile.roadTerrainDefName)
                ?? DefDatabase<TerrainDef>.GetNamedSilentFail("Gravel") ?? DefDatabase<TerrainDef>.GetNamedSilentFail("Soil");
            TerrainDef fieldSoil = DefDatabase<TerrainDef>.GetNamedSilentFail(architecture.MaterialProfile.fieldTerrainDefName)
                ?? DefDatabase<TerrainDef>.GetNamedSilentFail("SoilRich") ?? DefDatabase<TerrainDef>.GetNamedSilentFail("Soil");
            HashSet<IntVec3> roadCells = new HashSet<IntVec3>();
            AddRoadCells(bounds, architecture, plan.RoadWidth, roadCells);
            foreach (IntVec3 roadCell in roadCells)
            {
                if (road == null || !CellInRegion(plan.Region, map.Size.x, roadCell)
                    || map.edificeGrid[roadCell] != null || HasTree(map, roadCell)) continue;
                map.terrainGrid.SetTerrain(roadCell, road);
                used.Add(roadCell);
            }
            List<Thing> beds = new List<Thing>();
            ThingDef bedDef = DefDatabase<ThingDef>.GetNamedSilentFail("Bed");
            int residentCount = plan.PlannedResidentCount;
            int placedHouses = 0;
            foreach (CellRect house in plan.HouseBounds)
            {
                if (house.Cells.Any(used.Contains)) continue;
                if (!BuildHouse(map, house, wallDef, doorDef, template, architecture, spawned, used, out IntVec3 inside)) continue;
                placedHouses++;
                if (bedDef != null)
                {
                    int bedsInHouse = 0;
                    for (int bz = house.minZ + 1; bz < house.maxZ && beds.Count < residentCount && bedsInHouse < template.beds; bz++)
                    for (int bx = house.minX + 1; bx < house.maxX && beds.Count < residentCount && bedsInHouse < template.beds; bx++)
                    {
                        IntVec3 bedCell = new IntVec3(bx, 0, bz);
                        if (!bedCell.Standable(map) || used.Contains(bedCell) || map.edificeGrid[bedCell] != null
                            || (template.courtyardWidth > 0 && template.courtyardHeight > 0
                                && IsInsideTemplateCourtyard(house, template, bedCell))) continue;
                        Thing bed = Spawn(bedDef, bedCell, map, spawned);
                        if (bed != null)
                        {
                            beds.Add(bed); used.Add(bedCell); bedsInHouse++;
                            AddFacility(facilities, request, SettlementFacilityType.Bed, map, bedCell, bedCell, 1, bedDef.defName);
                        }
                    }
                }
                foreach (IntVec3 houseCell in house.Cells) used.Add(houseCell);
            }
            if (placedHouses == 0) return false;

            // Soil-rich plots and activity records are decorative: no crops, harvest jobs, or resources are created.
            foreach (CellRect field in plan.FarmingPlotBounds)
            {
                if (field.Cells.All(c => bounds.Contains(c) && CellInRegion(plan.Region, map.Size.x, c)
                    && !used.Contains(c) && c.Standable(map)
                    && map.edificeGrid[c] == null && !HasTree(map, c)))
                {
                    if (fieldSoil != null)
                    {
                        foreach (IntVec3 fieldCell in field.Cells)
                        {
                            map.terrainGrid.SetTerrain(fieldCell, fieldSoil);
                            used.Add(fieldCell);
                        }
                    }
                    IntVec3 fieldCenter = field.CenterCell;
                    AddFacility(facilities, request, SettlementFacilityType.FarmingSpot, map, fieldCenter, fieldCenter, 1, null);
                }
            }

            AddPublicFurniture(map, request, bounds, used, spawned, facilities, architecture);
            return beds.Count >= residentCount && placedHouses > 0;
        }

        private static bool BuildHouse(Map map, CellRect house, ThingDef wall, ThingDef door,
            SettlementBuildingTemplateDef template, SettlementArchitectureSelection architecture,
            List<Thing> spawned, HashSet<IntVec3> used, out IntVec3 inside)
        {
            inside = IntVec3.Invalid;
            IntVec3 doorCell = new IntVec3(house.minX + house.Width / 2, 0, house.minZ);
            foreach (IntVec3 cell in house.Cells)
            {
                bool edge = cell.x == house.minX || cell.x == house.maxX || cell.z == house.minZ || cell.z == house.maxZ;
                if (cell == doorCell) continue;
                if (edge && map.edificeGrid[cell] != null) return false;
            }
            foreach (IntVec3 cell in house.Cells)
            {
                bool edge = cell.x == house.minX || cell.x == house.maxX || cell.z == house.minZ || cell.z == house.maxZ;
                if (!edge) continue;
                if (HasTree(map, cell)) return false;
                Thing placed = Spawn(cell == doorCell ? door : wall, cell, map, spawned,
                    cell == doorCell ? architecture.DoorStuffDefName : architecture.WallStuffDefName);
                if (placed == null) return false;
                used.Add(cell);
            }
            inside = new IntVec3(house.minX + 1, 0, house.minZ + 1);
            return true;
        }

        private static bool GeneratePerimeter(Map map, CellRect bounds, SettlementRegionRecord region,
            SettlementArchitectureSelection architecture,
            ThingDef wall, ThingDef door, List<Thing> spawned)
        {
            if (architecture.PerimeterStyle == SettlementPerimeterStyle.Open
                || architecture.PerimeterStyle == SettlementPerimeterStyle.ClusterEnclosure) return true;
            bool full = architecture.PerimeterStyle == SettlementPerimeterStyle.FullEnclosure;
            int gateX = bounds.minX + bounds.Width / 2;
            int gateZ = bounds.minZ + bounds.Height / 2;
            foreach (IntVec3 cell in bounds.Cells)
            {
                bool horizontalEdge = cell.z == bounds.minZ || cell.z == bounds.maxZ;
                bool verticalEdge = cell.x == bounds.minX || cell.x == bounds.maxX;
                if (!horizontalEdge && (!full || !verticalEdge)) continue;
                if (!CellInRegion(region, map.Size.x, cell)) continue;
                bool gate = horizontalEdge ? cell.x == gateX : cell.z == gateZ;
                if (gate) continue;
                if (HasTree(map, cell) || map.edificeGrid[cell] != null) continue;
                Thing placed = Spawn(wall, cell, map, spawned, architecture.WallStuffDefName);
                if (placed == null) return false;
            }
            foreach (IntVec3 gateCell in new[] { new IntVec3(gateX, 0, bounds.minZ), new IntVec3(gateX, 0, bounds.maxZ) })
            {
                if (CellInRegion(region, map.Size.x, gateCell) && map.edificeGrid[gateCell] == null && !HasTree(map, gateCell)
                    && Spawn(door, gateCell, map, spawned, architecture.DoorStuffDefName) == null) return false;
            }
            if (full)
            {
                foreach (IntVec3 gateCell in new[] { new IntVec3(bounds.minX, 0, gateZ), new IntVec3(bounds.maxX, 0, gateZ) })
                    if (CellInRegion(region, map.Size.x, gateCell) && map.edificeGrid[gateCell] == null && !HasTree(map, gateCell)
                        && Spawn(door, gateCell, map, spawned, architecture.DoorStuffDefName) == null) return false;
            }
            return true;
        }

        private static bool IsInsideTemplateCourtyard(CellRect house, SettlementBuildingTemplateDef template, IntVec3 cell)
        {
            if (template.courtyardWidth <= 0 || template.courtyardHeight <= 0) return false;
            int minX = house.minX + (house.Width - template.courtyardWidth) / 2;
            int minZ = house.minZ + (house.Height - template.courtyardHeight) / 2;
            return cell.x >= minX && cell.x < minX + template.courtyardWidth
                && cell.z >= minZ && cell.z < minZ + template.courtyardHeight;
        }

        private static bool HasTree(Map map, IntVec3 cell) => map.thingGrid.ThingsListAtFast(cell)
            .OfType<Plant>().Any(plant => plant.def.plant?.IsTree == true);

        private static void AddPublicFurniture(Map map, SettlementGenerationRequest request, CellRect bounds,
            HashSet<IntVec3> used, List<Thing> spawned, List<SettlementFacilityRecord> facilities,
            SettlementArchitectureSelection architecture)
        {
            Place("Table2x2c", SettlementFacilityType.DiningSpot, 1);
            PlaceWell();
            Place("Campfire", SettlementFacilityType.CookingSpot, 1);
            Place("CraftingSpot", SettlementFacilityType.WorkshopSpot, 1);
            PlaceActivity(SettlementFacilityType.SocialSpot);
            PlaceActivity(SettlementFacilityType.RecreationSpot);
            PlaceActivity(SettlementFacilityType.RestSpot);
            PlaceActivity(SettlementFacilityType.WanderSpot);

            void PlaceWell()
            {
                ThingDef wall = DefDatabase<ThingDef>.GetNamedSilentFail("Wall");
                if (wall == null) return;
                for (int z = bounds.minZ + 5; z < bounds.maxZ - 5; z += 5)
                for (int x = bounds.minX + 5; x < bounds.maxX - 5; x += 5)
                {
                    IntVec3 center = new IntVec3(x + 1, 0, z + 1);
                    CellRect footprint = new CellRect(x, z, 3, 3);
                    if (footprint.Cells.Any(c => used.Contains(c) || map.edificeGrid[c] != null
                        || !c.Standable(map) || HasTree(map, c)
                        || !SettlementRegionService.IsProtectedCell(map, c))) continue;
                    IntVec3[] stones = { new IntVec3(x, 0, z), new IntVec3(x + 2, 0, z),
                        new IntVec3(x, 0, z + 2), new IntVec3(x + 2, 0, z + 2) };
                    bool success = true;
                    foreach (IntVec3 stone in stones)
                        if (Spawn(wall, stone, map, spawned, architecture.WallStuffDefName) == null) { success = false; break; }
                    if (!success) continue;
                    foreach (IntVec3 cell in footprint.Cells) used.Add(cell);
                    AddFacility(facilities, request, SettlementFacilityType.WellSpot, map, center, center, 1, null);
                    return;
                }
            }

            void PlaceActivity(SettlementFacilityType type)
            {
                for (int z = bounds.minZ + 3; z < bounds.maxZ - 3; z += 4)
                for (int x = bounds.minX + 3; x < bounds.maxX - 3; x += 4)
                {
                    IntVec3 cell = new IntVec3(x, 0, z);
                    if (used.Contains(cell) || map.edificeGrid[cell] != null || !cell.Standable(map) || HasTree(map, cell)
                        || !SettlementRegionService.IsProtectedCell(map, cell)) continue;
                    used.Add(cell);
                    AddFacility(facilities, request, type, map, cell, cell, 1, null);
                    return;
                }
            }

            void Place(string defName, SettlementFacilityType type, int capacity)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (def == null) return;
                for (int z = bounds.minZ + 4; z < bounds.maxZ - 4; z += 5)
                for (int x = bounds.minX + 4; x < bounds.maxX - 4; x += 5)
                {
                    IntVec3 cell = new IntVec3(x, 0, z);
                    IntVec2 size = def.size;
                    CellRect footprint = new CellRect(x, z, Math.Max(1, size.x), Math.Max(1, size.z));
                    if (footprint.minX < bounds.minX || footprint.minZ < bounds.minZ
                        || footprint.maxX > bounds.maxX || footprint.maxZ > bounds.maxZ
                        || footprint.Cells.Any(c => used.Contains(c) || map.edificeGrid[c] != null
                            || !c.Standable(map) || HasTree(map, c)
                            || !SettlementRegionService.IsProtectedCell(map, c))) continue;
                    Thing thing = Spawn(def, cell, map, spawned);
                    if (thing == null) continue;
                    used.Add(cell);
                    AddFacility(facilities, request, type, map, cell, cell, capacity, def.defName);
                    return;
                }
            }
        }

        private static Thing Spawn(ThingDef def, IntVec3 cell, Map map, List<Thing> spawned, string stuffDefName = null)
        {
            if (def == null || !cell.InBounds(map)) return null;
            ThingDef stuff = null;
            if (def.MadeFromStuff)
                stuff = (!string.IsNullOrWhiteSpace(stuffDefName) ? DefDatabase<ThingDef>.GetNamedSilentFail(stuffDefName) : null)
                    ?? (def.defName == "Wall" ? DefDatabase<ThingDef>.GetNamedSilentFail("Granite") : GenStuff.DefaultStuffFor(def));
            Thing thing = ThingMaker.MakeThing(def, stuff);
            try
            {
                GenSpawn.Spawn(thing, cell, map, WipeMode.Vanish);
                if (thing.Spawned) { spawned.Add(thing); return thing; }
                if (!thing.Destroyed) thing.Destroy(DestroyMode.Vanish);
                return null;
            }
            catch
            {
                if (thing.Spawned && !spawned.Contains(thing)) spawned.Add(thing);
                else if (!thing.Spawned && !thing.Destroyed) thing.Destroy(DestroyMode.Vanish);
                throw;
            }
        }

        private static void AddFacility(List<SettlementFacilityRecord> facilities,
            SettlementGenerationRequest request, SettlementFacilityType type, Map map,
            IntVec3 cell, IntVec3 interaction, int capacity, string thingDef)
        {
            IntVec3 resolvedInteraction = interaction;
            if (!resolvedInteraction.InBounds(map) || !resolvedInteraction.Standable(map)
                || !SettlementRegionService.IsProtectedCell(map, resolvedInteraction))
            {
                foreach (IntVec3 offset in FacilityNeighbors)
                {
                    IntVec3 adjacent = cell + offset;
                    if (!adjacent.InBounds(map) || !adjacent.Standable(map)
                        || !SettlementRegionService.IsProtectedCell(map, adjacent)) continue;
                    resolvedInteraction = adjacent;
                    break;
                }
            }
            facilities.Add(new SettlementFacilityRecord
            {
                FacilityId = request.SettlementId + "_" + type + "_" + facilities.Count,
                SettlementId = request.SettlementId,
                FacilityType = type,
                CellIndex = map.cellIndices.CellToIndex(cell),
                InteractionCellIndex = map.cellIndices.CellToIndex(resolvedInteraction),
                Capacity = capacity,
                ThingDefName = thingDef
            });
        }
    }

    public sealed class GenStep_SettlementGeneration : GenStep
    {
        public override int SeedPart => 0x445053;

        public override void Generate(Map map, GenStepParams parms)
        {
            RimHistorySettings settings = RimHistoryMod.CurrentSettings;
            if (settings == null) return;
            if (map == null || map.IsPocketMap || !map.Tile.Valid || map.Parent is Site) return;
            if (HistoricalEventIntegration.IsReservedHistoricalTile((int)map.Tile)) return;
            WorldComponent_DynamicPopulation registry = Find.World?.GetComponent<WorldComponent_DynamicPopulation>();
            CivilianSettlementState existing = registry?.GetByTile((int)map.Tile);
            if (existing?.VillageProject != null)
            {
                // Explicit tile-editor villages own the footprint and population lifecycle.
                // Never run random settlement placement or the one-shot resident generator here.
                return;
            }
            if (existing != null && existing.LifecycleState == SettlementLifecycleState.Generated)
            {
                if (existing.RuntimeState == SettlementRuntimeState.Dormant)
                {
                    if (SettlementPersistenceService.TryRestore(map, existing))
                    {
                        SettlementPersistenceService.RestoreSnapshotResidents(map, existing);
                        return;
                    }
                    SettlementLog.Error("Existing settlement could not be safely restored; random generation was skipped. SettlementId="
                        + existing.SettlementId + "; Tile=" + existing.TileId + ".");
                    return;
                }
                map.GetComponent<MapComponent_ProtectedSettlement>()?.RegisterRegion(existing);
                return;
            }
            if (!settings.EnableSettlementMapGeneration && !settings.EnableSettlementGenerationPreview) return;
            if (!SettlementDistributionService.TryCreateGenerationRequest(map, out SettlementGenerationRequest request)) return;
            if (map.GetComponent<MapComponent_ProtectedSettlement>()?.HasProtectedSettlement == true) return;
            if (SettlementMapGenerator.TryGenerateSettlement(map, request, out SettlementGenerationResult result))
            {
                CivilianResidentGenerator.Generate(map);
                SettlementLog.Debug("Settlement map generated. Tile=" + request.TileId + "; id=" + request.SettlementId
                    + "; bounds=" + result.Bounds + "; area=" + result.ActualArea + "; placement=" + result.PlacementType
                    + "; retention=" + result.MainComponentRetention.ToString("0.00") + "; facilities=" + result.FacilityCount + ".");
            }
            else
                SettlementLog.Debug("Settlement map generation skipped on Tile " + request.TileId + ": " + result.Reason);
        }
    }
}
