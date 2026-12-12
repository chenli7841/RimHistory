using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public enum SettlementPerimeterStyle { FullEnclosure, PartialEnclosure, ClusterEnclosure, Open }
    public enum SettlementLayoutKind { Plain, Riverside, Valley, Woodland, Pastoral, Oasis }

    public sealed class SettlementStyleWeight
    {
        public string styleDefName;
        public int weight;
    }

    public sealed class SettlementTileArchitectureOverride : IExposable
    {
        public int TileId = -1;
        public string ProfileDefName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref TileId, "tileId", -1);
            Scribe_Values.Look(ref ProfileDefName, "profileDefName");
        }
    }

    public sealed class SettlementPerimeterWeight
    {
        public SettlementPerimeterStyle style;
        public int weight;
    }

    public sealed class SettlementTemplateWeight
    {
        public string templateDefName;
        public int weight;
    }

    public sealed class RegionalSettlementProfileDef : Def
    {
        public string regionId;
        public int priority;
        public List<int> tileIds = new List<int>();
        public List<string> featureDefNames = new List<string>();
        public List<string> biomeDefNames = new List<string>();
        public List<string> riverDefNames = new List<string>();
        public List<SettlementStyleWeight> layoutWeights = new List<SettlementStyleWeight>();
        public List<SettlementPerimeterWeight> perimeterWeights = new List<SettlementPerimeterWeight>();
        public string materialProfileDefName;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(regionId) && tileIds.Count == 0
                && featureDefNames.Count == 0 && biomeDefNames.Count == 0 && riverDefNames.Count == 0
                && defName != "HRW_Region_Generic") yield return "Profile needs a region, tile, feature, biome or river match.";
            if (layoutWeights == null || !layoutWeights.Any(w => w != null && w.weight > 0
                && DefDatabase<SettlementLayoutStyleDef>.GetNamedSilentFail(w.styleDefName) != null))
                yield return "Profile must contain at least one valid positive layout style weight.";
            if (!string.IsNullOrWhiteSpace(materialProfileDefName)
                && DefDatabase<SettlementMaterialProfileDef>.GetNamedSilentFail(materialProfileDefName) == null)
                yield return "materialProfileDefName does not reference a SettlementMaterialProfileDef.";
            if (perimeterWeights != null && perimeterWeights.Any(w => w == null || w.weight < 0))
                yield return "Perimeter weights must be non-negative.";
        }
    }

    public sealed class SettlementLayoutStyleDef : Def
    {
        public SettlementLayoutKind layoutKind;
        public float residentialAreaRatio = 0.20f;
        public float farmlandAreaRatio = 0.40f;
        public float publicAreaRatio = 0.10f;
        public float roadAreaRatio = 0.15f;
        public float openAreaRatio = 0.15f;
        public IntRange mainRoadWidth = new IntRange(2, 3);
        public IntRange secondaryRoadWidth = new IntRange(1, 2);
        public int houseSpacing = 12;
        public int fieldWidth = 5;
        public int fieldHeight = 5;
        public int fieldCountMultiplier = 1;
        public int minimumWaterDistance = 0;
        public bool requiresRiver;
        public bool requiresWater;
        public bool allowIrregularRegion;
        public bool disperseHomes;
        public bool preserveTrees = true;
        public SettlementPerimeterStyle defaultPerimeter = SettlementPerimeterStyle.FullEnclosure;
        public List<SettlementTemplateWeight> housingTemplates = new List<SettlementTemplateWeight>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            float sum = residentialAreaRatio + farmlandAreaRatio + publicAreaRatio + roadAreaRatio + openAreaRatio;
            if (float.IsNaN(sum) || float.IsInfinity(sum) || Mathf.Abs(sum - 1f) > 0.03f)
                yield return "Area ratios must sum to approximately 1.";
            if (mainRoadWidth.min < 1 || mainRoadWidth.max < mainRoadWidth.min
                || secondaryRoadWidth.min < 1 || secondaryRoadWidth.max < secondaryRoadWidth.min)
                yield return "Road width ranges must be valid and positive.";
            if (houseSpacing < 1 || fieldWidth < 1 || fieldHeight < 1 || fieldCountMultiplier < 0)
                yield return "Spacing, field dimensions and count multiplier are invalid.";
            if (housingTemplates == null || !housingTemplates.Any(t => t != null && t.weight > 0
                && DefDatabase<SettlementBuildingTemplateDef>.GetNamedSilentFail(t.templateDefName) != null))
                yield return "Style needs at least one valid housing template.";
        }
    }

    public sealed class SettlementMaterialProfileDef : Def
    {
        public List<string> wallStuffDefNames = new List<string>();
        public string doorStuffDefName = "WoodLog";
        public string roadTerrainDefName = "Gravel";
        public string fieldTerrainDefName = "SoilRich";

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (wallStuffDefNames == null || wallStuffDefNames.Count == 0)
                yield return "At least one wall material is required.";
            else foreach (string name in wallStuffDefNames)
                if (DefDatabase<ThingDef>.GetNamedSilentFail(name) == null)
                    yield return "Unknown wall material Def '" + name + "'.";
            if (!string.IsNullOrWhiteSpace(doorStuffDefName)
                && DefDatabase<ThingDef>.GetNamedSilentFail(doorStuffDefName) == null)
                yield return "Unknown door material Def '" + doorStuffDefName + "'.";
        }
    }

    public sealed class SettlementBuildingTemplateDef : Def
    {
        public string templateKind = "Housing";
        public int width = 7;
        public int height = 6;
        public int beds = 2;
        public int courtyardWidth;
        public int courtyardHeight;
        public string wallThingDefName = "Wall";
        public string doorThingDefName = "Door";

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (width < 5 || height < 5 || beds < 1) yield return "Housing dimensions must be at least 5x5 and beds positive.";
            if (courtyardWidth < 0 || courtyardHeight < 0
                || courtyardWidth >= width - 2 || courtyardHeight >= height - 2)
                yield return "Courtyard dimensions do not fit inside the template.";
            if (DefDatabase<ThingDef>.GetNamedSilentFail(wallThingDefName) == null
                || DefDatabase<ThingDef>.GetNamedSilentFail(doorThingDefName) == null)
                yield return "Template wall or door Def is missing.";
        }
    }

    public sealed class SettlementArchitectureSelection
    {
        public RegionalSettlementProfileDef RegionProfile;
        public SettlementLayoutStyleDef LayoutStyle;
        public SettlementMaterialProfileDef MaterialProfile;
        public SettlementBuildingTemplateDef HousingTemplate;
        public SettlementPerimeterStyle PerimeterStyle;
        public string WallStuffDefName;
        public string DoorStuffDefName;
        public int Seed;
        public bool RiverAlongX;
        public SettlementRegionRecord PlannedRegion;
    }

    public static class SettlementArchitectureSelector
    {
        public static SettlementArchitectureSelection Select(Map map, SettlementGenerationRequest request,
            SettlementGenerationDecisionContext context)
        {
            if (map == null || request == null || context?.Candidate == null) return null;
            World world = Find.World;
            int tileId = request.TileId;
            SettlementTileGeography geography = HistoricalWorldIntegration.TryGetTileGeography(world, tileId,
                out SettlementTileGeography found) ? found : null;
            int seed = SettlementSeedUtility.CreateSeed(world, tileId, "DPS_LAYOUT_STYLE", request.GenerationVersion);
            RegionalSettlementProfileDef region = ResolveProfile(tileId, geography);
            int localWater = CountNearbyWater(map, context.Candidate.Bounds, 7, out bool riverAlongX);
            bool localTreeCover = CountTrees(map, context.Candidate.Bounds) > context.Candidate.Bounds.Area * 0.025f;
            bool worldWater = geography?.HasRiver == true || geography?.IsLake == true || geography?.IsCoastal == true;
            SettlementLayoutStyleDef style = SelectStyle(region, geography, seed, localWater > 0, worldWater, localTreeCover);
            if (style == null) style = DefDatabase<SettlementLayoutStyleDef>.GetNamedSilentFail("HRW_LayoutStyle_Plain");
            SettlementMaterialProfileDef material = RimHistoryMod.CurrentSettings?.EnableRegionalMaterialPreferences == false
                ? DefDatabase<SettlementMaterialProfileDef>.GetNamedSilentFail("HRW_MaterialProfile_EarthAndWood")
                : DefDatabase<SettlementMaterialProfileDef>.GetNamedSilentFail(region?.materialProfileDefName)
                    ?? DefDatabase<SettlementMaterialProfileDef>.GetNamedSilentFail("HRW_MaterialProfile_EarthAndWood");
            if (style == null || material == null) return null;

            string wallStuff = ChooseMaterial(material, seed);
            string doorStuff = DefDatabase<ThingDef>.GetNamedSilentFail(material.doorStuffDefName) != null
                ? material.doorStuffDefName : "WoodLog";
            SettlementBuildingTemplateDef template = ChooseTemplate(style, seed);
            SettlementPerimeterStyle perimeter = ChoosePerimeter(region, style.defaultPerimeter, seed);
            if (RimHistoryMod.CurrentSettings?.ForceFullSettlementEnclosure == true)
                perimeter = SettlementPerimeterStyle.FullEnclosure;
            SettlementRegionRecord plannedRegion = BuildRegion(map, context.Candidate.Bounds, style, seed, perimeter);
            return new SettlementArchitectureSelection
            {
                RegionProfile = region,
                LayoutStyle = style,
                MaterialProfile = material,
                HousingTemplate = template,
                PerimeterStyle = perimeter,
                WallStuffDefName = wallStuff,
                DoorStuffDefName = doorStuff,
                Seed = seed,
                RiverAlongX = riverAlongX,
                PlannedRegion = plannedRegion
            };
        }

        private static SettlementRegionRecord BuildRegion(Map map, CellRect bounds,
            SettlementLayoutStyleDef style, int seed, SettlementPerimeterStyle perimeter)
        {
            SettlementRegionRecord region = new SettlementRegionRecord
            {
                MapWidth = map.Size.x, MapHeight = map.Size.z,
                MinX = bounds.minX, MinZ = bounds.minZ, Width = bounds.Width, Height = bounds.Height,
                Shape = SettlementRegionShape.Rectangle
            };
            if (RimHistoryMod.CurrentSettings?.EnableIrregularSettlementRegions != true
                || !style.allowIrregularRegion || perimeter == SettlementPerimeterStyle.FullEnclosure) return region;

            int[] cornerCuts =
            {
                2 + (int)(unchecked((uint)seed) & 3),
                2 + (int)((unchecked((uint)seed) >> 3) & 3),
                2 + (int)((unchecked((uint)seed) >> 6) & 3),
                2 + (int)((unchecked((uint)seed) >> 9) & 3)
            };
            List<int> cells = new List<int>();
            foreach (IntVec3 cell in bounds.Cells)
            {
                int dxLeft = cell.x - bounds.minX, dxRight = bounds.maxX - cell.x;
                int dzBottom = cell.z - bounds.minZ, dzTop = bounds.maxZ - cell.z;
                bool cut = dxLeft + dzBottom < cornerCuts[0] || dxRight + dzBottom < cornerCuts[1]
                    || dxLeft + dzTop < cornerCuts[2] || dxRight + dzTop < cornerCuts[3];
                if (!cut) cells.Add(map.cellIndices.CellToIndex(cell));
            }
            if (cells.Count < bounds.Area * 0.85f) return region;
            region.Shape = SettlementRegionShape.CustomMask;
            region.CustomCellIndices = cells;
            return region;
        }

        private static RegionalSettlementProfileDef ResolveProfile(int tileId, SettlementTileGeography geography)
        {
            if (RimHistoryMod.CurrentSettings?.EnableRegionalSettlementArchitecture == false)
                return DefDatabase<RegionalSettlementProfileDef>.GetNamedSilentFail("HRW_Region_Generic");
            WorldComponent_DynamicPopulation registry = Find.World?.GetComponent<WorldComponent_DynamicPopulation>();
            string explicitProfile = registry?.GetTileArchitectureOverride(tileId);
            RegionalSettlementProfileDef explicitDef = DefDatabase<RegionalSettlementProfileDef>.GetNamedSilentFail(explicitProfile);
            if (explicitDef != null) return explicitDef;

            RegionalSettlementProfileDef tileMatch = Match(p => p.tileIds?.Contains(tileId) == true);
            if (tileMatch != null) return tileMatch;

            if (!string.IsNullOrWhiteSpace(geography?.HistoricalRegionId))
            {
                RegionalSettlementProfileDef historical = DefDatabase<RegionalSettlementProfileDef>.AllDefsListForReading
                    .Where(p => string.Equals(p.regionId, geography.HistoricalRegionId, StringComparison.Ordinal))
                    .OrderByDescending(p => p.priority).ThenBy(p => p.defName, StringComparer.Ordinal).FirstOrDefault();
                if (historical != null) return historical;
            }
            RegionalSettlementProfileDef feature = Match(p => geography != null
                && p.featureDefNames.Contains(geography.FeatureDefName, StringComparer.Ordinal));
            if (feature != null) return feature;
            RegionalSettlementProfileDef biome = Match(p => geography != null
                && p.biomeDefNames.Contains(geography.BiomeDefName, StringComparer.Ordinal));
            if (biome != null) return biome;
            RegionalSettlementProfileDef river = Match(p => geography?.RiverDefNames != null
                && p.riverDefNames.Any(name => geography.RiverDefNames.Contains(name)));
            return river ?? DefDatabase<RegionalSettlementProfileDef>.GetNamedSilentFail("HRW_Region_Generic");

            RegionalSettlementProfileDef Match(Func<RegionalSettlementProfileDef, bool> predicate) =>
                DefDatabase<RegionalSettlementProfileDef>.AllDefsListForReading
                    .Where(p => p.defName != "HRW_Region_Generic" && predicate(p))
                    .OrderByDescending(p => p.priority).ThenBy(p => p.defName, StringComparer.Ordinal).FirstOrDefault();
        }

        private static SettlementLayoutStyleDef SelectStyle(RegionalSettlementProfileDef profile,
            SettlementTileGeography geography, int seed, bool localWater, bool worldWater, bool treeCover)
        {
            if (RimHistoryMod.CurrentSettings?.EnableTerrainAdaptiveLayouts == false)
                return DefDatabase<SettlementLayoutStyleDef>.GetNamedSilentFail("HRW_LayoutStyle_Plain");
            List<SettlementStyleWeight> weights = profile?.layoutWeights?.Where(w => w != null && w.weight > 0).ToList()
                ?? new List<SettlementStyleWeight>();
            if (profile?.defName == "HRW_Region_Generic" || weights.Count == 0)
                weights = NaturalWeights(geography, localWater, worldWater, treeCover);
            weights = weights.Where(entry =>
            {
                SettlementLayoutStyleDef def = DefDatabase<SettlementLayoutStyleDef>.GetNamedSilentFail(entry.styleDefName);
                return def != null && (!def.requiresRiver || (geography?.HasRiver == true && localWater))
                    && (!def.requiresWater || (worldWater && localWater));
            }).ToList();
            if (weights.Count == 0)
                return DefDatabase<SettlementLayoutStyleDef>.GetNamedSilentFail("HRW_LayoutStyle_Plain");
            return WeightedPick(weights, seed, w => w.weight,
                w => DefDatabase<SettlementLayoutStyleDef>.GetNamedSilentFail(w.styleDefName));
        }

        private static List<SettlementStyleWeight> NaturalWeights(SettlementTileGeography geography,
            bool localWater, bool worldWater, bool treeCover)
        {
            string biome = geography?.BiomeDefName ?? string.Empty;
            if (worldWater && localWater && (biome.Contains("Desert") || biome.Contains("Arid")))
                return Weights(("HRW_LayoutStyle_Oasis", 50), ("HRW_LayoutStyle_Pastoral", 30), ("HRW_LayoutStyle_Plain", 20));
            if (geography?.HasRiver == true && localWater)
                return Weights(("HRW_LayoutStyle_Riverside", 55), ("HRW_LayoutStyle_Plain", 30), ("HRW_LayoutStyle_Valley", 15));
            if (geography?.Hilliness == Hilliness.Mountainous || geography?.Hilliness == Hilliness.LargeHills)
                return Weights(("HRW_LayoutStyle_Valley", 55), ("HRW_LayoutStyle_Woodland", treeCover ? 35 : 20),
                    ("HRW_LayoutStyle_Pastoral", 10));
            if (treeCover || biome.Contains("Forest") || biome.Contains("Jungle"))
                return Weights(("HRW_LayoutStyle_Woodland", 60), ("HRW_LayoutStyle_Plain", 30), ("HRW_LayoutStyle_Valley", 10));
            return Weights(("HRW_LayoutStyle_Plain", 80), ("HRW_LayoutStyle_Pastoral", 15), ("HRW_LayoutStyle_Valley", 5));
        }

        private static List<SettlementStyleWeight> Weights(params (string name, int weight)[] values) =>
            values.Where(v => v.weight > 0).Select(v => new SettlementStyleWeight { styleDefName = v.name, weight = v.weight }).ToList();

        private static TResult WeightedPick<T, TResult>(List<T> entries, int seed, Func<T, int> weight,
            Func<T, TResult> resolve) where TResult : class
        {
            int total = entries.Sum(weight);
            if (total <= 0) return null;
            int draw = (int)(unchecked((uint)seed) % (uint)total);
            foreach (T item in entries)
            {
                draw -= weight(item);
                if (draw < 0) return resolve(item);
            }
            return resolve(entries[entries.Count - 1]);
        }

        private static SettlementBuildingTemplateDef ChooseTemplate(SettlementLayoutStyleDef style, int seed) =>
            WeightedPick(style.housingTemplates.Where(t => t != null && t.weight > 0
                    && (RimHistoryMod.CurrentSettings?.EnableSettlementCourtyards != false
                        || DefDatabase<SettlementBuildingTemplateDef>.GetNamedSilentFail(t.templateDefName)?.courtyardWidth <= 0))
                    .ToList(),
                SettlementSeedUtility.CreateSeed(unchecked((uint)seed).ToString(), 0, "DPS_BUILDING_TEMPLATE"),
                t => t.weight, t => DefDatabase<SettlementBuildingTemplateDef>.GetNamedSilentFail(t.templateDefName));

        private static string ChooseMaterial(SettlementMaterialProfileDef profile, int seed)
        {
            List<string> valid = profile.wallStuffDefNames.Where(n => DefDatabase<ThingDef>.GetNamedSilentFail(n) != null).ToList();
            if (valid.Count == 0) return DefDatabase<ThingDef>.GetNamedSilentFail("Granite")?.defName
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("WoodLog")?.defName;
            uint materialSeed = unchecked((uint)SettlementSeedUtility.CreateSeed(unchecked((uint)seed).ToString(), 0, "DPS_MATERIAL_STYLE"));
            return valid[(int)(materialSeed % (uint)valid.Count)];
        }

        private static SettlementPerimeterStyle ChoosePerimeter(RegionalSettlementProfileDef profile,
            SettlementPerimeterStyle fallback, int seed)
        {
            List<SettlementPerimeterWeight> weights = profile?.perimeterWeights?.Where(w => w != null && w.weight > 0).ToList();
            if (weights == null || weights.Count == 0) return fallback;
            int total = weights.Sum(w => w.weight);
            int draw = (int)(unchecked((uint)SettlementSeedUtility.CreateSeed(unchecked((uint)seed).ToString(),
                0, "DPS_PERIMETER_STYLE")) % (uint)total);
            foreach (SettlementPerimeterWeight item in weights)
            {
                draw -= item.weight;
                if (draw < 0) return item.style;
            }
            return fallback;
        }

        private static int CountNearbyWater(Map map, CellRect rect, int radius, out bool riverAlongX)
        {
            int west = 0, east = 0, north = 0, south = 0;
            for (int z = Math.Max(0, rect.minZ - radius); z <= Math.Min(map.Size.z - 1, rect.maxZ + radius); z++)
            for (int x = Math.Max(0, rect.minX - radius); x <= Math.Min(map.Size.x - 1, rect.maxX + radius); x++)
            {
                IntVec3 cell = new IntVec3(x, 0, z);
                if (rect.Contains(cell) || map.terrainGrid.TerrainAt(cell)?.IsWater != true) continue;
                if (x < rect.minX) west++; else if (x > rect.maxX) east++;
                else if (z < rect.minZ) south++; else if (z > rect.maxZ) north++;
            }
            riverAlongX = west + east >= north + south;
            return west + east + north + south;
        }

        private static int CountTrees(Map map, CellRect rect)
        {
            int count = 0;
            foreach (IntVec3 cell in rect.Cells)
                if (map.thingGrid.ThingsListAtFast(cell).OfType<Plant>().Any(p => p.def.plant?.IsTree == true)) count++;
            return count;
        }
    }

    public sealed class SettlementGenerationDecisionContext
    {
        public SettlementPlacementCandidate Candidate;
    }
}
