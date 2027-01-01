using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimHistory.Core.DynamicPopulation;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalPlanMaterialMode { Default, Fixed, Allowed, PlayerChoice }
    public enum HistoricalBuildingPlanState { Available, Placed, UnderConstruction, Completed, Cancelled, Unavailable }

    public sealed class HistoricalBuildingPlanEntry
    {
        public string entryId;
        public IntVec2 position;
        public ThingDef thingDef;
        public TerrainDef terrainDef;
        public Rot4 rotation = Rot4.North;
        public HistoricalPlanMaterialMode materialMode = HistoricalPlanMaterialMode.Default;
        public ThingDef requiredStuff;
        public List<ThingDef> allowedStuff = new List<ThingDef>();
        public bool hasMinimumQuality;
        public QualityCategory minimumQuality;
        public bool required = true;
        public string roleTag;
    }

    public sealed class HistoricalBuildingPlanSymbol
    {
        public string symbol;
        public ThingDef thingDef;
        public string thingDefName;
        public string fallbackThingDefName;
        public TerrainDef terrainDef;
        public Rot4 rotation = Rot4.North;
        public HistoricalPlanMaterialMode materialMode = HistoricalPlanMaterialMode.Default;
        public ThingDef requiredStuff;
        public List<ThingDef> allowedStuff = new List<ThingDef>();
        public bool hasMinimumQuality;
        public QualityCategory minimumQuality;
        public bool required = true;
        public string roleTag;
    }

    public sealed class HistoricalBuildingPlanPlacement
    {
        public string symbol;
        public int x;
        public int z;
        public int rotation;
    }

    public sealed class HistoricalBuildingPlanTerrainPatch
    {
        public TerrainDef terrainDef;
        public int minX;
        public int minZ;
        public int maxX;
        public int maxZ;
    }

    public sealed class HistoricalBuildingPlanThingPatch
    {
        public ThingDef thingDef;
        public int minX;
        public int minZ;
        public int maxX;
        public int maxZ;
        public HistoricalPlanMaterialMode materialMode = HistoricalPlanMaterialMode.Default;
        public ThingDef requiredStuff;
        public int rotation;
    }

    public sealed class HistoricalBuildingPlanRoofPatch
    {
        public int minX;
        public int minZ;
        public int maxX;
        public int maxZ;
    }

    public sealed class HistoricalBuildingPlanComponent
    {
        public HistoricalBuildingPlanDef planDef;
        public int originX;
        public int originZ;
        public int rotation;
        public bool mirrorX;
    }

    public sealed class HistoricalBuildingPlanDef : Def
    {
        public int width;
        public int height;
        public bool allowRotation = true;
        public bool allowExistingBuildings = true;
        public bool allowPartialBlueprintPlacement = true;
        public bool requirePlayerOwnership = true;
        // Village metadata is opt-in. A normal HBP remains a normal construction plan.
        public bool isVillageBlueprint;
        public string villageId;
        public string historicalSiteId;
        public string villageSlotId;
        public int blueprintVersion = 1;
        public int targetPopulation;
        public string activityAreaMarkerId;
        public List<HistoricalVillageBlueprintArea> villageFunctionalAreas = new List<HistoricalVillageBlueprintArea>();
        public string requiredMarkerId;
        public string advisoryMarkerId;
        public List<HistoricalBuildingPlanEntry> entries = new List<HistoricalBuildingPlanEntry>();
        public List<string> buildingLayout = new List<string>();
        public List<string> terrainLayout = new List<string>();
        public List<HistoricalBuildingPlanSymbol> symbols = new List<HistoricalBuildingPlanSymbol>();
        public List<HistoricalBuildingPlanPlacement> placements = new List<HistoricalBuildingPlanPlacement>();
        public List<HistoricalBuildingPlanTerrainPatch> terrainPatches = new List<HistoricalBuildingPlanTerrainPatch>();
        public List<HistoricalBuildingPlanThingPatch> thingPatches = new List<HistoricalBuildingPlanThingPatch>();
        public List<HistoricalBuildingPlanRoofPatch> roofPatches = new List<HistoricalBuildingPlanRoofPatch>();
        public List<HistoricalBuildingPlanComponent> components = new List<HistoricalBuildingPlanComponent>();
        private bool characterLayoutsBuilt;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (width <= 0 || height <= 0) yield return "Historical building plan dimensions must be positive.";
            if (isVillageBlueprint)
            {
                if (villageId.NullOrEmpty()) yield return "Village HBP is missing villageId.";
                if (historicalSiteId.NullOrEmpty()) yield return "Village HBP is missing historicalSiteId.";
                if (villageSlotId.NullOrEmpty()) yield return "Village HBP is missing villageSlotId.";
                if (blueprintVersion < 1 || targetPopulation < 1) yield return "Village HBP version and targetPopulation must be positive.";
                if (villageFunctionalAreas == null || villageFunctionalAreas.Count == 0)
                    yield return "Village HBP is missing fixed functional areas.";
                foreach (HistoricalVillageBlueprintArea area in villageFunctionalAreas ?? new List<HistoricalVillageBlueprintArea>())
                    if (area == null || area.areaId.NullOrEmpty() || area.areaType.NullOrEmpty()
                        || (area.localCells?.Any(cell => cell.x < 0 || cell.z < 0 || cell.x >= width || cell.z >= height) == true)
                        || (area.localRectangles?.Any(rect => rect == null || rect.minX < 0 || rect.minZ < 0 || rect.maxX < rect.minX
                            || rect.maxZ < rect.minZ || rect.maxX >= width || rect.maxZ >= height) == true)
                        || ((area.localCells == null || area.localCells.Count == 0)
                            && (area.localRectangles == null || area.localRectangles.Count == 0)
                            && (area.minX < 0 || area.minZ < 0 || area.maxX < area.minX || area.maxZ < area.minZ
                                || area.maxX >= width || area.maxZ >= height)))
                        yield return "Village HBP contains an invalid functional area.";
                if ((villageFunctionalAreas ?? new List<HistoricalVillageBlueprintArea>()).Where(area => area != null)
                    .GroupBy(area => area.areaId, StringComparer.Ordinal).Any(group => group.Count() > 1))
                    yield return "Village HBP functional area IDs must be unique.";
            }
            if ((entries == null || entries.Count == 0) && !(components?.Any(item => item?.planDef != null) == true)
                && !(placements?.Count > 0) && !(terrainPatches?.Count > 0) && !(thingPatches?.Count > 0))
                yield return "Historical building plan has no explicit entries or character layout.";
            if (entries == null) yield break;
            foreach (HistoricalBuildingPlanEntry entry in entries)
            {
                if (entry == null) { yield return "Historical building plan contains a null entry."; continue; }
                if (entry.entryId.NullOrEmpty()) yield return "Historical building plan entry is missing entryId.";
                if ((entry.thingDef == null) == (entry.terrainDef == null))
                    yield return "Entry " + entry.entryId + " must define exactly one thingDef or terrainDef.";
                if (entry.position.x < 0 || entry.position.x >= width || entry.position.z < 0 || entry.position.z >= height)
                    yield return "Entry " + entry.entryId + " is outside the declared layout bounds.";
                if (entry.materialMode == HistoricalPlanMaterialMode.Fixed && entry.thingDef != null && entry.requiredStuff == null)
                    yield return "Fixed material entry " + entry.entryId + " must define requiredStuff.";
                if (entry.hasMinimumQuality && entry.thingDef != null
                    && !entry.thingDef.comps.Any(comp => comp.compClass == typeof(CompQuality)))
                    yield return "Entry " + entry.entryId + " has a quality requirement but its ThingDef has no CompQuality.";
                if (entry.materialMode == HistoricalPlanMaterialMode.Allowed && entry.allowedStuff != null)
                    foreach (ThingDef stuff in entry.allowedStuff.Where(stuff => stuff != null))
                        if (!stuff.IsStuff) yield return "Entry " + entry.entryId + " contains non-stuff material " + stuff.defName + ".";
                if (entry.requiredStuff != null && !entry.requiredStuff.IsStuff)
                    yield return "Entry " + entry.entryId + " requiredStuff is not a stuff Def.";
            }
            if (entries.Where(entry => entry != null).GroupBy(entry => entry.entryId).Any(group => group.Count() > 1))
                yield return "Historical building plan entryId values must be unique.";
            foreach (IGrouping<string, HistoricalBuildingPlanEntry> group in entries.Where(entry => entry != null && !entry.roleTag.NullOrEmpty())
                .GroupBy(entry => entry.roleTag))
                if (group.Count() > 1) yield return "Role tag " + group.Key + " is shared by multiple entries. Role lookups may return multiple buildings.";
            foreach (List<string> rows in new[] { buildingLayout, terrainLayout })
            {
                if (rows == null || rows.Count == 0) continue;
                if (rows.Count != height) yield return "Character layout row count does not match declared height.";
                foreach (string row in rows.Where(row => row != null))
                    if (row.Length != width) yield return "Character layout row length does not match declared width.";
            }
            if (symbols != null && symbols.Where(symbol => symbol != null).GroupBy(symbol => symbol.symbol).Any(group => group.Count() > 1))
                yield return "Historical building plan symbol values must be unique.";
            foreach (HistoricalBuildingPlanPlacement placement in placements ?? new List<HistoricalBuildingPlanPlacement>())
                if (placement == null || placement.symbol.NullOrEmpty() || placement.x < 0 || placement.x >= width
                    || placement.z < 0 || placement.z >= height || placement.rotation < 0 || placement.rotation > 3)
                    yield return "A symbolic placement is invalid or outside the declared plan bounds.";
            foreach (HistoricalBuildingPlanTerrainPatch patch in terrainPatches ?? new List<HistoricalBuildingPlanTerrainPatch>())
                if (patch == null || patch.terrainDef == null || patch.minX < 0 || patch.minZ < 0 || patch.maxX >= width
                    || patch.maxZ >= height || patch.minX > patch.maxX || patch.minZ > patch.maxZ)
                    yield return "A terrain patch is invalid or outside the declared plan bounds.";
            foreach (HistoricalBuildingPlanThingPatch patch in thingPatches ?? new List<HistoricalBuildingPlanThingPatch>())
                if (patch == null || patch.thingDef == null || patch.minX < 0 || patch.minZ < 0 || patch.maxX >= width
                    || patch.maxZ >= height || patch.minX > patch.maxX || patch.minZ > patch.maxZ || patch.rotation < 0 || patch.rotation > 3)
                    yield return "A building patch is invalid or outside the declared plan bounds.";
            foreach (HistoricalBuildingPlanRoofPatch patch in roofPatches ?? new List<HistoricalBuildingPlanRoofPatch>())
                if (patch == null || patch.minX < 0 || patch.minZ < 0 || patch.maxX >= width
                    || patch.maxZ >= height || patch.minX > patch.maxX || patch.minZ > patch.maxZ)
                    yield return "A roof patch is invalid or outside the declared plan bounds.";
            foreach (HistoricalBuildingPlanComponent component in components ?? new List<HistoricalBuildingPlanComponent>())
                if (component?.planDef == null || component.rotation < 0 || component.rotation > 3)
                    yield return "A plan component is missing a valid planDef or rotation.";
        }

        public override void PostLoad()
        {
            base.PostLoad();
            entries = entries ?? new List<HistoricalBuildingPlanEntry>();
            symbols = symbols ?? new List<HistoricalBuildingPlanSymbol>();
            placements = placements ?? new List<HistoricalBuildingPlanPlacement>();
            terrainPatches = terrainPatches ?? new List<HistoricalBuildingPlanTerrainPatch>();
            thingPatches = thingPatches ?? new List<HistoricalBuildingPlanThingPatch>();
            roofPatches = roofPatches ?? new List<HistoricalBuildingPlanRoofPatch>();
            components = components ?? new List<HistoricalBuildingPlanComponent>();
            villageFunctionalAreas = villageFunctionalAreas ?? new List<HistoricalVillageBlueprintArea>();
        }

        public override void ResolveReferences()
        {
            base.ResolveReferences();
            BuildCharacterLayouts();
        }

        private void BuildCharacterLayouts()
        {
            if (characterLayoutsBuilt) return;
            characterLayoutsBuilt = true;
            Dictionary<string, HistoricalBuildingPlanSymbol> bySymbol = symbols.Where(item => item != null && !item.symbol.NullOrEmpty())
                .GroupBy(item => item.symbol).ToDictionary(group => group.Key, group => group.First());
            AddLayout(buildingLayout, false, bySymbol);
            AddLayout(terrainLayout, true, bySymbol);
            foreach (HistoricalBuildingPlanPlacement placement in placements ?? new List<HistoricalBuildingPlanPlacement>())
            {
                if (placement == null || !bySymbol.TryGetValue(placement.symbol, out HistoricalBuildingPlanSymbol definition))
                {
                    Log.Error("[RimHistory] Unknown placement symbol '" + placement?.symbol + "' in " + defName + ".");
                    continue;
                }
                AddSymbolEntry(definition, new IntVec2(placement.x, placement.z), "placement_" + entries.Count, placement.rotation);
            }
            foreach (HistoricalBuildingPlanTerrainPatch patch in terrainPatches ?? new List<HistoricalBuildingPlanTerrainPatch>())
                for (int z = patch.minZ; z <= patch.maxZ; z++)
                    for (int x = patch.minX; x <= patch.maxX; x++)
                        entries.Add(new HistoricalBuildingPlanEntry
                        {
                            entryId = "terrainPatch_" + x + "_" + z, position = new IntVec2(x, z), terrainDef = patch.terrainDef
                        });
            int patchIndex = 0;
            foreach (HistoricalBuildingPlanThingPatch patch in thingPatches ?? new List<HistoricalBuildingPlanThingPatch>())
            {
                for (int z = patch.minZ; z <= patch.maxZ; z++)
                    for (int x = patch.minX; x <= patch.maxX; x++)
                    {
                        Rot4 patchRotation = RotationFor(patch.rotation);
                        entries.Add(new HistoricalBuildingPlanEntry
                        {
                            entryId = "thingPatch_" + patchIndex + "_" + x + "_" + z,
                            position = new IntVec2(x, z), thingDef = patch.thingDef, rotation = patchRotation,
                            materialMode = patch.materialMode, requiredStuff = patch.requiredStuff
                        });
                    }
                patchIndex++;
            }
            int componentIndex = 0;
            foreach (HistoricalBuildingPlanComponent component in components ?? new List<HistoricalBuildingPlanComponent>())
            {
                if (component?.planDef == null) continue;
                component.planDef.BuildCharacterLayouts();
                int sourceWidth = component.planDef.width;
                int sourceHeight = component.planDef.height;
                foreach (HistoricalBuildingPlanEntry child in component.planDef.entries)
                {
                    int childWidth = sourceWidth;
                    int childHeight = sourceHeight;
                    int x = component.mirrorX ? sourceWidth - 1 - child.position.x : child.position.x;
                    int z = child.position.z;
                    for (int turn = 0; turn < component.rotation; turn++)
                    {
                        int nextX = childHeight - 1 - z;
                        z = x;
                        x = nextX;
                        int oldWidth = childWidth; childWidth = childHeight; childHeight = oldWidth;
                    }
                    var position = new IntVec2(component.originX + x, component.originZ + z);
                    int combinedRotation = (child.rotation.AsInt + component.rotation) % 4;
                    entries.Add(new HistoricalBuildingPlanEntry
                    {
                        entryId = "component_" + componentIndex + "_" + child.entryId,
                        position = position, thingDef = child.thingDef, terrainDef = child.terrainDef,
                        rotation = RotationFor(combinedRotation), materialMode = child.materialMode,
                        requiredStuff = child.requiredStuff, allowedStuff = child.allowedStuff,
                        hasMinimumQuality = child.hasMinimumQuality, minimumQuality = child.minimumQuality,
                        required = child.required, roleTag = child.roleTag.NullOrEmpty() ? null : "component_" + componentIndex + "_" + child.roleTag
                    });
                }
                componentIndex++;
            }
            entries = entries.GroupBy(entry => entry.terrainDef != null
                    ? "T:" + entry.position.x + "," + entry.position.z + ":" + entry.terrainDef.defName
                    : "B:" + entry.position.x + "," + entry.position.z + ":" + entry.thingDef?.defName + ":" + entry.rotation.AsInt)
                .Select(group => group.First()).ToList();
        }

        private void AddLayout(List<string> rows, bool terrain, Dictionary<string, HistoricalBuildingPlanSymbol> bySymbol)
        {
            if (rows == null || rows.Count == 0) return;
            for (int z = 0; z < rows.Count; z++)
            {
                string row = rows[z] ?? string.Empty;
                for (int x = 0; x < row.Length; x++)
                {
                    string symbol = row[x].ToString();
                    if (symbol == "." || symbol == " ") continue;
                    if (!bySymbol.TryGetValue(symbol, out HistoricalBuildingPlanSymbol definition))
                    {
                        Log.Error("[RimHistory] Unknown " + (terrain ? "terrain" : "building") + " layout symbol '" + symbol + "' in " + defName + ".");
                        continue;
                    }
                    if (terrain != (definition.terrainDef != null))
                    {
                        Log.Error("[RimHistory] Layout symbol '" + symbol + "' has the wrong entry type in " + defName + ".");
                        continue;
                    }
                    AddSymbolEntry(definition, new IntVec2(x, z), (terrain ? "terrain" : "building") + "_" + x + "_" + z, 0);
                }
            }
        }

        private void AddSymbolEntry(HistoricalBuildingPlanSymbol definition, IntVec2 position, string entryId, int rotationOverride)
        {
            bool terrain = definition.terrainDef != null;
            ThingDef resolvedThing = definition.thingDef
                ?? (definition.thingDefName.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(definition.thingDefName))
                ?? (definition.fallbackThingDefName.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(definition.fallbackThingDefName));
            if (!terrain && resolvedThing == null)
            {
                Log.Error("[RimHistory] Blueprint symbol '" + definition.symbol + "' has no available ThingDef in " + defName + ".");
                return;
            }
            entries.Add(new HistoricalBuildingPlanEntry
            {
                entryId = entryId, position = position, thingDef = terrain ? null : resolvedThing,
                terrainDef = terrain ? definition.terrainDef : null,
                rotation = RotationFor((definition.rotation.AsInt + rotationOverride) % 4),
                materialMode = definition.materialMode, requiredStuff = definition.requiredStuff,
                allowedStuff = definition.allowedStuff ?? new List<ThingDef>(), hasMinimumQuality = definition.hasMinimumQuality,
                minimumQuality = definition.minimumQuality, required = definition.required, roleTag = definition.roleTag
            });
        }

        private static Rot4 RotationFor(int turns)
        {
            Rot4 rotation = Rot4.North;
            for (int i = 0; i < turns; i++) rotation.Rotate(RotationDirection.Clockwise);
            return rotation;
        }
    }

    /// <summary>Local-coordinate area metadata owned by a registered village HBP.</summary>
    public sealed class HistoricalVillageBlueprintArea
    {
        public string areaId;
        public string areaType;
        public int minX;
        public int minZ;
        public int maxX;
        public int maxZ;
        public List<IntVec2> localCells = new List<IntVec2>();
        public List<HistoricalVillageBlueprintAreaRect> localRectangles = new List<HistoricalVillageBlueprintAreaRect>();
    }

    public sealed class HistoricalVillageBlueprintAreaRect
    {
        public int minX;
        public int minZ;
        public int maxX;
        public int maxZ;
    }

    public sealed class HistoricalBuildingPlanEntrySnapshot : IExposable
    {
        public string entryId;
        public int x;
        public int z;
        public string thingDefName;
        public string terrainDefName;
        public int rotation;
        public HistoricalPlanMaterialMode materialMode;
        public string requiredStuffName;
        public List<string> allowedStuffNames = new List<string>();
        public bool hasMinimumQuality;
        public QualityCategory minimumQuality;
        public bool required = true;
        public string roleTag;

        public void ExposeData()
        {
            Scribe_Values.Look(ref entryId, "entryId"); Scribe_Values.Look(ref x, "x"); Scribe_Values.Look(ref z, "z");
            Scribe_Values.Look(ref thingDefName, "thingDefName"); Scribe_Values.Look(ref terrainDefName, "terrainDefName");
            Scribe_Values.Look(ref rotation, "rotation"); Scribe_Values.Look(ref materialMode, "materialMode", HistoricalPlanMaterialMode.Default);
            Scribe_Values.Look(ref requiredStuffName, "requiredStuffName");
            Scribe_Collections.Look(ref allowedStuffNames, "allowedStuffNames", LookMode.Value);
            Scribe_Values.Look(ref hasMinimumQuality, "hasMinimumQuality"); Scribe_Values.Look(ref minimumQuality, "minimumQuality");
            Scribe_Values.Look(ref required, "required", true); Scribe_Values.Look(ref roleTag, "roleTag");
            if (Scribe.mode == LoadSaveMode.PostLoadInit) allowedStuffNames = allowedStuffNames ?? new List<string>();
        }
    }

    public sealed class HistoricalBuildingPlanInstance : IExposable
    {
        public string instanceId;
        public string planDefName;
        public string sourceHistoricalEventId;
        public string sourceTaskId;
        public int mapUniqueId = -1;
        public int targetTileId = -1;
        public IntVec3 anchorCell = IntVec3.Invalid;
        public Rot4 rotation = Rot4.North;
        public HistoricalBuildingPlanState state;
        public int createdTick = -1;
        public int completedTick = -1;
        public bool hasEverCompleted;
        public bool currentlyMeetsRequirements;
        public int lastVillageIntegrityCheckTick = -1;
        public bool villageRoofPlanCleanupComplete;
        public bool completionEventSent;
        public bool debugInstance;
        public bool requirePlayerOwnership = true;
        public string planVersion;
        public string markerThingId;
        public List<HistoricalBuildingPlanEntrySnapshot> layout = new List<HistoricalBuildingPlanEntrySnapshot>();
        public List<IntVec3> requiredRoofCells = new List<IntVec3>();
        public List<IntVec3> pendingRoofCells = new List<IntVec3>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref instanceId, "instanceId"); Scribe_Values.Look(ref planDefName, "planDefName");
            Scribe_Values.Look(ref sourceHistoricalEventId, "sourceHistoricalEventId"); Scribe_Values.Look(ref sourceTaskId, "sourceTaskId");
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1); Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_Values.Look(ref anchorCell, "anchorCell", IntVec3.Invalid); Scribe_Values.Look(ref rotation, "rotation", Rot4.North);
            Scribe_Values.Look(ref state, "state", HistoricalBuildingPlanState.Available); Scribe_Values.Look(ref createdTick, "createdTick", -1);
            Scribe_Values.Look(ref completedTick, "completedTick", -1); Scribe_Values.Look(ref hasEverCompleted, "hasEverCompleted");
            Scribe_Values.Look(ref currentlyMeetsRequirements, "currentlyMeetsRequirements");
            Scribe_Values.Look(ref lastVillageIntegrityCheckTick, "lastVillageIntegrityCheckTick", -1);
            Scribe_Values.Look(ref villageRoofPlanCleanupComplete, "villageRoofPlanCleanupComplete", false);
            Scribe_Values.Look(ref completionEventSent, "completionEventSent"); Scribe_Values.Look(ref debugInstance, "debugInstance");
            Scribe_Values.Look(ref requirePlayerOwnership, "requirePlayerOwnership", true);
            Scribe_Values.Look(ref planVersion, "planVersion"); Scribe_Values.Look(ref markerThingId, "markerThingId");
            Scribe_Collections.Look(ref layout, "layout", LookMode.Deep);
            Scribe_Collections.Look(ref requiredRoofCells, "requiredRoofCells", LookMode.Value);
            Scribe_Collections.Look(ref pendingRoofCells, "pendingRoofCells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                layout = layout ?? new List<HistoricalBuildingPlanEntrySnapshot>();
                requiredRoofCells = requiredRoofCells ?? new List<IntVec3>();
                pendingRoofCells = pendingRoofCells ?? new List<IntVec3>();
            }
        }
    }

    public sealed class HistoricalBuildingPlanProgress
    {
        public int requiredTotal;
        public int requiredComplete;
        public int optionalTotal;
        public int optionalComplete;
        public bool currentlyComplete;
        public List<string> missingEntries = new List<string>();
        public List<string> optionalEntriesMissing = new List<string>();
    }

    public sealed class WorldComponent_HistoricalBuildingPlans : WorldComponent
    {
        public List<HistoricalBuildingPlanInstance> instances = new List<HistoricalBuildingPlanInstance>();
        private int lastPlanCheckTick;
        public static WorldComponent_HistoricalBuildingPlans Current => Find.World?.GetComponent<WorldComponent_HistoricalBuildingPlans>();

        public WorldComponent_HistoricalBuildingPlans(World world) : base(world) { }
        public override void ExposeData()
        {
            base.ExposeData(); Scribe_Collections.Look(ref instances, "historicalBuildingPlanInstances", LookMode.Deep);
            Scribe_Values.Look(ref lastPlanCheckTick, "lastPlanCheckTick");
            if (Scribe.mode == LoadSaveMode.PostLoadInit) instances = instances ?? new List<HistoricalBuildingPlanInstance>();
        }
        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            if (Find.TickManager == null || Find.TickManager.TicksGame - lastPlanCheckTick < 600) return;
            lastPlanCheckTick = Find.TickManager.TicksGame;
            HistoricalBuildingPlanService.Tick(this);
        }
    }

    public static class HistoricalBuildingPlanService
    {
        private static Map placementPreviewMap;
        private static HistoricalBuildingPlanInstance placementPreviewInstance;
        private static HistoricalBuildingPlanDef placementPreviewPlan;
        private static Rot4 placementPreviewRotation = Rot4.North;
        private static List<IntVec3> placementPreviewCells = new List<IntVec3>();
        private static List<IntVec3> placementPreviewStructureCells = new List<IntVec3>();
        private static IntVec3 placementPreviewCenter = IntVec3.Invalid;
        private static Rot4 placementPreviewBuiltRotation = Rot4.Invalid;
        private static bool placementPreviewReported;
        private static Mesh placementPreviewFootprintMesh;
        private static Mesh placementPreviewStructureMesh;
        private static readonly string[] FloorCycleDefNames =
        {
            "MetalTile",
            "TileSandstone",
            "TileSlate",
            "TileLimestone",
            "TileMarble",
            "TileGranite",
            "WoodPlankFloor"
        };

        public static event Action<HistoricalBuildingPlanInstance> OnHistoricalBuildingPlanCompleted;
        public static event Action<HistoricalBuildingPlanInstance, bool> OnHistoricalBuildingPlanIntegrityChanged;

        private static void BeginPlacementPreview(Map map, HistoricalBuildingPlanInstance instance,
            HistoricalBuildingPlanDef plan, Rot4 rotation)
        {
            placementPreviewMap = map;
            placementPreviewInstance = instance;
            placementPreviewPlan = plan;
            placementPreviewRotation = rotation;
            placementPreviewCenter = IntVec3.Invalid;
            placementPreviewBuiltRotation = Rot4.Invalid;
            placementPreviewReported = false;
            placementPreviewCells.Clear();
            placementPreviewStructureCells.Clear();
            DestroyPlacementPreviewMeshes();
        }

        private static void UpdatePlacementPreviewRotation(Rot4 rotation)
        {
            placementPreviewRotation = rotation;
            placementPreviewCenter = IntVec3.Invalid;
        }

        private static void ClearPlacementPreview()
        {
            placementPreviewMap = null;
            placementPreviewInstance = null;
            placementPreviewPlan = null;
            placementPreviewCenter = IntVec3.Invalid;
            placementPreviewBuiltRotation = Rot4.Invalid;
            placementPreviewReported = false;
            placementPreviewCells.Clear();
            placementPreviewStructureCells.Clear();
            DestroyPlacementPreviewMeshes();
        }

        private static void DestroyPlacementPreviewMeshes()
        {
            if (placementPreviewFootprintMesh != null) UnityEngine.Object.Destroy(placementPreviewFootprintMesh);
            if (placementPreviewStructureMesh != null) UnityEngine.Object.Destroy(placementPreviewStructureMesh);
            placementPreviewFootprintMesh = null;
            placementPreviewStructureMesh = null;
        }

        public static void DrawPlacementPreviewOutline(Map map)
        {
            if (placementPreviewMap == null || placementPreviewMap != map) return;
            if (Find.Targeter?.IsTargeting != true)
            {
                ClearPlacementPreview();
                return;
            }
            if (placementPreviewInstance == null || placementPreviewPlan == null) return;
            IntVec3 center = UI.MouseCell();
            if (!center.InBounds(map)) return;
            if (center != placementPreviewCenter || placementPreviewRotation != placementPreviewBuiltRotation)
            {
                placementPreviewCells.Clear();
                placementPreviewStructureCells.Clear();
                for (int z = 0; z < placementPreviewPlan.height; z++)
                    for (int x = 0; x < placementPreviewPlan.width; x++)
                    {
                        int localX = x - (placementPreviewPlan.width - 1) / 2;
                        int localZ = z - (placementPreviewPlan.height - 1) / 2;
                        IntVec3 cell = center + RotateOffset(localX, localZ, placementPreviewRotation);
                        if (cell.InBounds(map)) placementPreviewCells.Add(cell);
                    }
                foreach (HistoricalBuildingPlanEntrySnapshot entry in placementPreviewInstance.layout
                    .Where(item => item != null && !item.thingDefName.NullOrEmpty()))
                {
                    ThingDef thingDef = DefDatabase<ThingDef>.GetNamedSilentFail(entry.thingDefName);
                    if (thingDef == null) continue;
                    IntVec3 entryCenter = center + RotateOffset(entry.x, entry.z, placementPreviewRotation);
                    Rot4 entryRotation = RotateEntry(entry.rotation, placementPreviewRotation);
                    IntVec2 size = entryRotation.IsHorizontal
                        ? new IntVec2(thingDef.size.z, thingDef.size.x) : thingDef.size;
                    IntVec3 min = entryCenter - new IntVec3(size.x / 2, 0, size.z / 2);
                    for (int dx = 0; dx < size.x; dx++)
                        for (int dz = 0; dz < size.z; dz++)
                        {
                            IntVec3 cell = min + new IntVec3(dx, 0, dz);
                            if (cell.InBounds(map)) placementPreviewStructureCells.Add(cell);
                        }
                }
                placementPreviewCenter = center;
                placementPreviewBuiltRotation = placementPreviewRotation;
                DestroyPlacementPreviewMeshes();
                placementPreviewFootprintMesh = BuildPlacementPreviewBorderMesh(placementPreviewCells,
                    new Color32(255, 225, 0, 255), 0.13f);
                placementPreviewStructureMesh = BuildPlacementPreviewBorderMesh(placementPreviewStructureCells,
                    new Color32(0, 255, 244, 255), 0.11f);
                if (!placementPreviewReported)
                {
                    placementPreviewReported = true;
                    Log.Message("[RimHistory][BlueprintPreview] plan=" + placementPreviewInstance.planDefName
                        + ", map=" + map.uniqueID + ", center=" + center + ", rotation=" + placementPreviewRotation
                        + ", footprintCells=" + placementPreviewCells.Count
                        + ", structureCells=" + placementPreviewStructureCells.Count);
                }
            }
            Material material = WorldMaterials.VertexColorTransparent;
            if (placementPreviewFootprintMesh != null)
                Graphics.DrawMesh(placementPreviewFootprintMesh, Matrix4x4.identity, material, 0);
            if (placementPreviewStructureMesh != null)
                Graphics.DrawMesh(placementPreviewStructureMesh, Matrix4x4.identity, material, 0);
        }

        private static Mesh BuildPlacementPreviewBorderMesh(List<IntVec3> cells, Color32 color, float width)
        {
            if (cells == null || cells.Count == 0) return null;
            HashSet<IntVec3> set = new HashSet<IntVec3>(cells);
            List<Vector3> vertices = new List<Vector3>(cells.Count * 8);
            List<Color32> colors = new List<Color32>(cells.Count * 8);
            List<int> triangles = new List<int>(cells.Count * 12);
            float y = AltitudeLayer.MetaOverlays.AltitudeFor() + 0.08f;
            foreach (IntVec3 cell in set)
            {
                float left = cell.x;
                float right = cell.x + 1f;
                float bottom = cell.z;
                float top = cell.z + 1f;
                if (!set.Contains(new IntVec3(cell.x - 1, 0, cell.z)))
                    AddPlacementPreviewQuad(vertices, colors, triangles,
                        new Vector3(left, y, bottom), new Vector3(left, y, top),
                        new Vector3(left + width, y, top), new Vector3(left + width, y, bottom), color);
                if (!set.Contains(new IntVec3(cell.x + 1, 0, cell.z)))
                    AddPlacementPreviewQuad(vertices, colors, triangles,
                        new Vector3(right - width, y, bottom), new Vector3(right - width, y, top),
                        new Vector3(right, y, top), new Vector3(right, y, bottom), color);
                if (!set.Contains(new IntVec3(cell.x, 0, cell.z - 1)))
                    AddPlacementPreviewQuad(vertices, colors, triangles,
                        new Vector3(left, y, bottom), new Vector3(left, y, bottom + width),
                        new Vector3(right, y, bottom + width), new Vector3(right, y, bottom), color);
                if (!set.Contains(new IntVec3(cell.x, 0, cell.z + 1)))
                    AddPlacementPreviewQuad(vertices, colors, triangles,
                        new Vector3(left, y, top - width), new Vector3(left, y, top),
                        new Vector3(right, y, top), new Vector3(right, y, top - width), color);
            }
            if (vertices.Count == 0) return null;
            Mesh mesh = new Mesh { name = "RimHistory Blueprint placement outline" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static void AddPlacementPreviewQuad(List<Vector3> vertices, List<Color32> colors,
            List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            int index = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
            triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
            triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 3);
        }

        public static HistoricalBuildingPlanInstance CreatePlan(HistoricalBuildingPlanDef def, Map map, string sourceTaskId = null,
            string sourceHistoricalEventId = null, bool debugInstance = false)
        {
            string error = null;
            if (def == null || map == null || !ValidateDef(def, out error))
            {
                if (!error.NullOrEmpty()) Log.Error("[RimHistory] Cannot create building plan: " + error);
                return null;
            }
            WorldComponent_HistoricalBuildingPlans component = WorldComponent_HistoricalBuildingPlans.Current;
            if (component == null) return null;
            HistoricalBuildingPlanInstance instance = new HistoricalBuildingPlanInstance
            {
                instanceId = Guid.NewGuid().ToString("N"), planDefName = def.defName,
                sourceTaskId = sourceTaskId, sourceHistoricalEventId = sourceHistoricalEventId,
                mapUniqueId = map.uniqueID, targetTileId = map.Tile.Valid ? (int)map.Tile : -1,
                state = HistoricalBuildingPlanState.Available, createdTick = Find.TickManager?.TicksGame ?? -1,
                layout = def.entries.Select(entry => ToSnapshot(entry, def.width, def.height)).ToList(), debugInstance = debugInstance,
                requirePlayerOwnership = def.requirePlayerOwnership,
                planVersion = VersionFor(def.entries)
            };
            component.instances.Add(instance);
            return instance;
        }

        public static HistoricalBuildingPlanInstance CreatePlan(string planDefName, Map map, string sourceTaskId = null,
            string sourceHistoricalEventId = null, bool debugInstance = false) => CreatePlan(
                DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(planDefName), map, sourceTaskId, sourceHistoricalEventId, debugInstance);

        public static bool BeginPlacement(string instanceId)
        {
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            Map map = MapFor(instance);
            if (instance == null)
            {
                Log.Error("[RimHistory] Cannot begin building-plan placement: instance was not found. id=" + instanceId);
                Messages.Message("蓝图实例未找到，无法开始放置。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            if (map == null)
            {
                Log.Error("[RimHistory] Cannot begin building-plan placement: target map was not found. instance="
                    + instance.instanceId + ", mapUniqueId=" + instance.mapUniqueId);
                Messages.Message("郑邑地图已不可用，无法开始放置蓝图。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            if (instance.state == HistoricalBuildingPlanState.Cancelled || instance.state == HistoricalBuildingPlanState.Completed)
            {
                Log.Error("[RimHistory] Cannot begin building-plan placement from state " + instance.state + ". instance=" + instance.instanceId);
                Messages.Message("这份蓝图已取消或完成，无法再次放置。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return BeginPlacementAtRotation(instance, map, Rot4.North);
        }

        private static bool BeginPlacementAtRotation(HistoricalBuildingPlanInstance instance, Map map, Rot4 initialRotation)
        {
            if (map == null || Find.CurrentMap != map)
            {
                Log.Error("[RimHistory] Cannot begin building-plan placement: target map is not current. target="
                    + map?.uniqueID + ", current=" + Find.CurrentMap?.uniqueID);
                Messages.Message("请先切换到郑邑地图，再开始放置蓝图。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            HistoricalBuildingPlanDef placementPlan = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
            HashSet<int> requiredMarkerCells = null;
            if (placementPlan != null && !placementPlan.requiredMarkerId.NullOrEmpty())
            {
                EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, placementPlan.requiredMarkerId);
                if (marker?.Shape != "Zone")
                {
                    Messages.Message("暖居合院无法放置：地图缺少有效的住宅建设区域 Marker（" + placementPlan.requiredMarkerId + "）。",
                        MessageTypeDefOf.RejectInput, false);
                    return false;
                }
                requiredMarkerCells = new HashSet<int>(layouts.GetZoneCells(map, placementPlan.requiredMarkerId)
                    .Where(cell => cell.InBounds(map)).Select(cell => map.cellIndices.CellToIndex(cell)));
                if (requiredMarkerCells.Count == 0)
                {
                    Messages.Message("暖居合院无法放置：住宅建设区域 Marker 当前没有可用格子。", MessageTypeDefOf.RejectInput, false);
                    return false;
                }
            }
            Rot4 rotation = initialRotation;
            bool rotateKeyHeld = false;
            bool terrainKeyHeld = false;
            string terrainOverrideName = null;
            Sketch preview = BuildSketch(instance, rotation);
            if (preview == null || preview.Empty)
            {
                Log.Error("[RimHistory] Cannot begin building-plan placement: blueprint sketch is empty or invalid. plan="
                    + instance.planDefName + ", entries=" + instance.layout?.Count);
                Messages.Message("蓝图内容未能生成，请查看开发者日志中的具体条目错误。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            // Main-tab windows remain drawn above the map while targeting. Close only
            // the Quests tab that launched this action so its opaque detail pane cannot
            // cover the blueprint ghost or intercept the map click.
            // Escape the currently open main tab instead of comparing OpenTab by Def
            // reference. The quest UI can be hosted by a compatibility tab wrapper, so
            // that comparison is not reliable even though the quest pane is visible.
            Find.MainTabsRoot?.EscapeCurrentTab(false);
            HistoricalZoneOverlayMapComponent zoneOverlay = map.GetComponent<HistoricalZoneOverlayMapComponent>();
            if (zoneOverlay != null && placementPlan != null)
                zoneOverlay.FocusMarkersUntilTargetingEnds(new[] { placementPlan.requiredMarkerId, placementPlan.advisoryMarkerId });
            TargetingParameters targeting = TargetingParameters.ForCell();
            BeginPlacementPreview(map, instance, placementPlan, rotation);
            Find.Targeter.BeginTargeting(targeting,
                target => Place(instance, map, target.Cell, rotation, terrainOverrideName, requiredMarkerCells),
                null,
                target => target.IsValid && PlacementValid(instance, map, target.Cell, rotation, terrainOverrideName, requiredMarkerCells),
                null, null, null, true,
                target =>
                {
                    if (Event.current.type == EventType.KeyUp && Event.current.keyCode == KeyCode.R)
                    {
                        rotateKeyHeld = false;
                        Event.current.Use();
                    }
                    else if (Event.current.type == EventType.KeyUp && Event.current.keyCode == KeyCode.T)
                    {
                        terrainKeyHeld = false;
                        Event.current.Use();
                    }
                    else if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.R)
                    {
                        if (!rotateKeyHeld)
                        {
                            rotateKeyHeld = true;
                            HistoricalBuildingPlanDef def = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
                            if (def?.allowRotation != false)
                            {
                                rotation.Rotate(RotationDirection.Clockwise);
                                preview = BuildSketch(instance, rotation, terrainOverrideName);
                                UpdatePlacementPreviewRotation(rotation);
                                Messages.Message("蓝图朝向：" + RotationLabel(rotation) + "（松开 R 后可再次旋转）", MessageTypeDefOf.NeutralEvent, false);
                            }
                        }
                        Event.current.Use();
                    }
                    else if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.T)
                    {
                        if (!terrainKeyHeld)
                        {
                            terrainKeyHeld = true;
                            string reference = terrainOverrideName ?? instance.layout
                                .FirstOrDefault(entry => !entry.terrainDefName.NullOrEmpty())?.terrainDefName;
                            TerrainDef nextTerrain = NextBuildableFloor(reference);
                            if (nextTerrain == null)
                                Messages.Message("没有找到可用的人工地板。", MessageTypeDefOf.RejectInput, false);
                            else
                            {
                                terrainOverrideName = nextTerrain.defName;
                                preview = BuildSketch(instance, rotation, terrainOverrideName);
                                Messages.Message("整份蓝图的地砖已切换为「" + nextTerrain.LabelCap
                                    + "」。松开 T 后可再次切换。", MessageTypeDefOf.NeutralEvent, false);
                            }
                        }
                        Event.current.Use();
                    }
                    if (target.IsValid && target.Cell.InBounds(map) && Find.CurrentMap == map)
                        preview?.DrawGhost(target.Cell, Sketch.SpawnPosType.OccupiedCenter, false, null, null);
                }, null);
            if (Find.Targeter?.IsTargeting == true)
                Messages.Message("请在地图上选择蓝图位置；按 R 旋转，按 T 循环切换钢质地砖、砂岩、板岩、石灰岩、大理石、花岗岩地砖和木地板，按 Esc 取消。",
                    MessageTypeDefOf.NeutralEvent, false);
            else
            {
                ClearPlacementPreview();
                Log.Error("[RimHistory] Building-plan Targeter.BeginTargeting returned without an active targeter. plan="
                    + instance.planDefName + ", map=" + map.uniqueID + ", targeter=" + (Find.Targeter == null ? "null" : Find.Targeter.GetType().FullName));
                Messages.Message("游戏没有启动地图瞄准模式。蓝图内容已准备好，请查看开发者日志。", MessageTypeDefOf.RejectInput, false);
            }
            return Find.Targeter?.IsTargeting == true;
        }

        private static bool Place(HistoricalBuildingPlanInstance instance, Map map, IntVec3 center, Rot4 rotation,
            string terrainOverrideName, HashSet<int> requiredMarkerCells = null)
        {
            if (!PlacementValid(instance, map, center, rotation, terrainOverrideName, requiredMarkerCells)) return false;
            HistoricalBuildingPlanDef plan = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
            if (plan?.isVillageBlueprint == true && !DynamicPopulation.HistoricalVillageBlueprintService.CanPlace(instance, plan, map))
                return false;
            Sketch sketch = BuildSketch(instance, rotation, terrainOverrideName);
            if (sketch == null || sketch.Empty) return false;
            sketch.Spawn(map, center, Faction.OfPlayer, Sketch.SpawnPosType.OccupiedCenter, Sketch.SpawnMode.Blueprint,
                false, false, false, null, false, false, null, null, null);
            ScheduleRoofPlans(instance, plan, map, center, rotation);
            WarnIfStorageOutsideAdvisoryMarker(instance, plan, map, center, rotation);
            if (!terrainOverrideName.NullOrEmpty())
                foreach (HistoricalBuildingPlanEntrySnapshot entry in instance.layout.Where(item => !item.terrainDefName.NullOrEmpty()))
                    entry.terrainDefName = terrainOverrideName;
            MonumentMarker previousMarker = MarkerFor(instance);
            if (previousMarker != null) previousMarker.Destroy(DestroyMode.Vanish);
            instance.anchorCell = center; instance.rotation = rotation; instance.mapUniqueId = map.uniqueID;
            instance.targetTileId = map.Tile.Valid ? (int)map.Tile : -1; instance.markerThingId = null;
            instance.state = HistoricalBuildingPlanState.UnderConstruction;
            if (plan?.isVillageBlueprint == true
                && !DynamicPopulation.HistoricalVillageBlueprintService.RegisterPlaced(instance, plan, map))
                Log.Error("[RimHistory][VCS] HBP placement succeeded but village registration failed. Plan=" + plan.defName
                    + ", instance=" + instance.instanceId + ", tile=" + map.Tile + ".");
            return true;
        }

        private static void WarnIfStorageOutsideAdvisoryMarker(HistoricalBuildingPlanInstance instance,
            HistoricalBuildingPlanDef plan, Map map, IntVec3 center, Rot4 rotation)
        {
            if (instance == null || plan == null || plan.advisoryMarkerId.NullOrEmpty() || map == null) return;
            List<HistoricalBuildingPlanEntrySnapshot> shelves = (instance.layout ?? new List<HistoricalBuildingPlanEntrySnapshot>())
                .Where(entry => entry?.thingDefName == "Shelf").ToList();
            if (shelves.Count == 0) return;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            HashSet<int> supplyCells = new HashSet<int>((layouts?.GetZoneCells(map, plan.advisoryMarkerId)
                ?? new List<IntVec3>()).Where(cell => cell.InBounds(map)).Select(cell => map.cellIndices.CellToIndex(cell)));
            bool allShelvesInArea = shelves.All(entry =>
            {
                IntVec3 position = center + RotateOffset(entry.x, entry.z, rotation);
                return position.InBounds(map) && supplyCells.Contains(map.cellIndices.CellToIndex(position));
            });
            if (!allShelvesInArea)
                Messages.Message("公共大厅货架尚未位于村民日常食物供应区。村民仍只会从有效供应区领取食物。",
                    MessageTypeDefOf.NeutralEvent, false);
        }

        private static void ScheduleRoofPlans(HistoricalBuildingPlanInstance instance, HistoricalBuildingPlanDef plan, Map map, IntVec3 center, Rot4 rotation)
        {
            if (plan?.isVillageBlueprint == true)
            {
                DisableVillageRoofPlanning(instance, map);
                return;
            }
            if (instance == null || plan?.roofPatches == null || map == null) return;
            instance.requiredRoofCells = new List<IntVec3>();
            instance.pendingRoofCells = new List<IntVec3>();
            foreach (HistoricalBuildingPlanRoofPatch patch in plan.roofPatches)
            {
                if (patch == null) continue;
                for (int z = patch.minZ; z <= patch.maxZ; z++)
                for (int x = patch.minX; x <= patch.maxX; x++)
                {
                    int dx = x - (plan.width - 1) / 2;
                    int dz = z - (plan.height - 1) / 2;
                    for (int turn = 0; turn < rotation.AsInt; turn++)
                    {
                        int oldDx = dx;
                        dx = dz;
                        dz = -oldDx;
                    }
                    IntVec3 cell = center + new IntVec3(dx, 0, dz);
                    if (cell.InBounds(map) && !instance.requiredRoofCells.Contains(cell))
                    {
                        instance.requiredRoofCells.Add(cell);
                        if (map.roofGrid.RoofAt(cell) == null) instance.pendingRoofCells.Add(cell);
                    }
                }
            }
            TryApplyPendingRoofPlans(instance, map);
        }

        private static void DisableVillageRoofPlanning(HistoricalBuildingPlanInstance instance, Map map)
        {
            if (instance == null || map == null) return;
            if (!instance.villageRoofPlanCleanupComplete)
            {
                Area_BuildRoof buildRoofArea = map.areaManager?.BuildRoof;
                if (buildRoofArea != null)
                {
                    foreach (IntVec3 cell in (instance.requiredRoofCells ?? new List<IntVec3>())
                        .Concat(instance.pendingRoofCells ?? new List<IntVec3>()).Distinct())
                        if (cell.InBounds(map) && map.roofGrid.RoofAt(cell) == null) buildRoofArea[cell] = false;
                }
                instance.villageRoofPlanCleanupComplete = true;
            }
            instance.requiredRoofCells?.Clear();
            instance.pendingRoofCells?.Clear();
        }

        private static void TryApplyPendingRoofPlans(HistoricalBuildingPlanInstance instance, Map map)
        {
            if (instance?.pendingRoofCells == null || instance.pendingRoofCells.Count == 0 || map == null) return;
            Area_BuildRoof buildRoofArea = map.areaManager?.BuildRoof;
            if (buildRoofArea == null) return;
            for (int i = instance.pendingRoofCells.Count - 1; i >= 0; i--)
            {
                IntVec3 cell = instance.pendingRoofCells[i];
                if (!cell.InBounds(map) || map.roofGrid.RoofAt(cell) != null)
                {
                    instance.pendingRoofCells.RemoveAt(i);
                    continue;
                }
                // Wait for the planned walls and columns to become real roof holders.
                // This preserves vanilla support range and avoids placing an unsupported
                // roof designation while the building is still only a set of blueprints.
                if (!RoofCollapseUtility.WithinRangeOfRoofHolder(cell, map)) continue;
                buildRoofArea[cell] = true;
                instance.pendingRoofCells.RemoveAt(i);
            }
        }

        private static Sketch BuildSketch(HistoricalBuildingPlanInstance instance, Rot4 rotation, string terrainOverrideName = null)
        {
            Sketch sketch = new Sketch();
            foreach (HistoricalBuildingPlanEntrySnapshot entry in instance?.layout ?? new List<HistoricalBuildingPlanEntrySnapshot>())
            {
                IntVec3 position = new IntVec3(entry.x, 0, entry.z);
                if (!entry.terrainDefName.NullOrEmpty())
                {
                    string terrainName = terrainOverrideName.NullOrEmpty() ? entry.terrainDefName : terrainOverrideName;
                    TerrainDef terrain = DefDatabase<TerrainDef>.GetNamedSilentFail(terrainName);
                    if (terrain == null)
                    {
                        Log.Error("[RimHistory] Blueprint entry references missing terrain '" + terrainName
                            + "' in " + instance.planDefName + ".");
                        return null;
                    }
                    if (!sketch.AddTerrain(terrain, position))
                    {
                        Log.Error("[RimHistory] Could not add terrain entry '" + entry.entryId + "' to blueprint sketch in "
                            + instance.planDefName + ".");
                        return null;
                    }
                    continue;
                }
                ThingDef thing = DefDatabase<ThingDef>.GetNamedSilentFail(entry.thingDefName);
                if (thing == null)
                {
                    Log.Error("[RimHistory] Blueprint entry references missing thing '" + entry.thingDefName
                        + "' in " + instance.planDefName + ".");
                    return null;
                }
                ThingDef stuff = entry.requiredStuffName.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(entry.requiredStuffName);
                Rot4 entryRot = Rot4.North;
            for (int i = 0; i < entry.rotation; i++) entryRot.Rotate(RotationDirection.Clockwise);
                if (!sketch.AddThing(thing, position, entryRot, stuff, 1, null, null, false, 0f))
                {
                    Log.Error("[RimHistory] Could not add thing entry '" + entry.entryId + "' (" + thing.defName
                        + ") at " + position + " to blueprint sketch in " + instance.planDefName + ".");
                    return null;
                }
            }
            if (rotation != Rot4.North) sketch.Rotate(rotation);
            return sketch;
        }

        private static bool PlacementValid(HistoricalBuildingPlanInstance instance, Map map, IntVec3 center, Rot4 rotation,
            string terrainOverrideName = null, HashSet<int> requiredMarkerCells = null)
        {
            if (instance == null || map == null || !center.InBounds(map)) return false;
            Sketch sketch = BuildSketch(instance, rotation, terrainOverrideName);
            if (sketch == null || sketch.Empty || sketch.AnyThingOutOfBounds(map, center, Sketch.SpawnPosType.OccupiedCenter)
                || sketch.IsSpawningBlocked(map, center, Faction.OfPlayer, Sketch.SpawnPosType.OccupiedCenter)) return false;
            HistoricalBuildingPlanDef def = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
            if (def != null && !def.requiredMarkerId.NullOrEmpty())
            {
                if (requiredMarkerCells == null) return false;
                for (int z = 0; z < def.height; z++)
                    for (int x = 0; x < def.width; x++)
                    {
                        int localX = x - (def.width - 1) / 2;
                        int localZ = z - (def.height - 1) / 2;
                        IntVec3 cell = center + RotateOffset(localX, localZ, rotation);
                        if (!cell.InBounds(map) || !requiredMarkerCells.Contains(map.cellIndices.CellToIndex(cell))) return false;
                    }
            }
            if (def?.allowExistingBuildings == false)
            {
                foreach (HistoricalBuildingPlanEntrySnapshot entry in instance.layout.Where(item => !item.thingDefName.NullOrEmpty()))
                {
                    IntVec3 cell = center + RotateOffset(entry.x, entry.z, rotation);
                    ThingDef thingDef = DefDatabase<ThingDef>.GetNamedSilentFail(entry.thingDefName);
                    if (thingDef == null) return false;
                    Rot4 entryRotation = RotateEntry(entry.rotation, rotation);
                    IntVec2 size = entryRotation.IsHorizontal ? new IntVec2(thingDef.size.z, thingDef.size.x) : thingDef.size;
                    IntVec3 min = cell - new IntVec3(size.x / 2, 0, size.z / 2);
                    for (int dx = 0; dx < size.x; dx++)
                        for (int dz = 0; dz < size.z; dz++)
                        {
                            IntVec3 occupied = min + new IntVec3(dx, 0, dz);
                            if (!occupied.InBounds(map) || map.edificeGrid[occupied] != null) return false;
                        }
                }
            }
            return true;
        }

        public static bool PlaceMissingBlueprints(string instanceId)
        {
            MonumentMarker marker = MarkerFor(Get(instanceId));
            if (marker != null) { Find.Selector.Select(marker); return true; }
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            Map map = MapFor(instance);
            if (instance == null || map == null) return false;
            foreach (HistoricalBuildingPlanEntrySnapshot entry in instance.layout.Where(item => !item.thingDefName.NullOrEmpty()))
            {
                IntVec3 cell = PositionFor(instance, entry);
                Thing blueprint = map.thingGrid.ThingsListAt(cell).FirstOrDefault(thing => thing is Blueprint
                    && thing.def?.entityDefToBuild?.defName == entry.thingDefName);
                if (blueprint != null) { Find.Selector.Select(blueprint); return true; }
            }
            return false;
        }

        public static bool IsCurrentlyComplete(string instanceId)
        {
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            return instance != null && RequiredEntriesComplete(instance) && QualityRequirementsMet(instance);
        }

        public static bool LocateFirstMissingEntry(string instanceId)
        {
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            Map map = MapFor(instance);
            if (instance == null || map == null) return false;
            HistoricalBuildingPlanProgress progress = GetProgress(instanceId);
            string missingId = progress.missingEntries.FirstOrDefault();
            HistoricalBuildingPlanEntrySnapshot entry = instance.layout?.FirstOrDefault(item => item?.entryId == missingId);
            if (entry == null) return false;
            IntVec3 cell = PositionFor(instance, entry);
            if (!cell.InBounds(map)) return false;
            if (Find.CurrentMap == map) Find.CameraDriver.JumpToCurrentMapLoc(cell);
            else CameraJumper.TryJump(new GlobalTargetInfo(cell, map), CameraJumper.MovementMode.Pan);
            Messages.Message("已定位到首个缺失的蓝图项目：" + entry.entryId + "（"
                + (!entry.thingDefName.NullOrEmpty() ? entry.thingDefName : entry.terrainDefName) + "）。",
                MessageTypeDefOf.NeutralEvent, false);
            return true;
        }

        public static HistoricalBuildingPlanProgress GetProgress(string instanceId)
        {
            HistoricalBuildingPlanProgress progress = new HistoricalBuildingPlanProgress();
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            if (instance == null) return progress;
            foreach (HistoricalBuildingPlanEntrySnapshot entry in instance.layout)
            {
                bool complete = EntryComplete(instance, entry);
                if (entry.required)
                {
                    progress.requiredTotal++;
                    if (complete) progress.requiredComplete++;
                    else progress.missingEntries.Add(entry.entryId);
                }
                else
                {
                    progress.optionalTotal++;
                    if (complete) progress.optionalComplete++;
                    else progress.optionalEntriesMissing.Add(entry.entryId);
                }
            }
            Map map = MapFor(instance);
            foreach (IntVec3 roofCell in instance.requiredRoofCells ?? new List<IntVec3>())
            {
                bool complete = map != null && roofCell.InBounds(map) && map.roofGrid.RoofAt(roofCell) != null;
                progress.requiredTotal++;
                if (complete) progress.requiredComplete++;
                else progress.missingEntries.Add("屋顶 " + roofCell);
            }
            progress.currentlyComplete = progress.requiredTotal > 0 && progress.requiredComplete == progress.requiredTotal;
            return progress;
        }

        public static bool HasEverCompleted(string instanceId) => Get(instanceId)?.hasEverCompleted == true;

        public static Thing FindBuildingByRole(string instanceId, string roleTag)
        {
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            Map map = MapFor(instance);
            if (instance == null || map == null || roleTag.NullOrEmpty()) return null;
            HistoricalBuildingPlanEntrySnapshot entry = instance.layout.FirstOrDefault(item => item.roleTag == roleTag && !item.thingDefName.NullOrEmpty());
            if (entry == null) return null;
            IntVec3 position = PositionFor(instance, entry);
            return map.thingGrid.ThingsListAt(position).FirstOrDefault(thing => thing.def?.defName == entry.thingDefName && thing is Building
                && (entry.requiredStuffName.NullOrEmpty() || thing.Stuff?.defName == entry.requiredStuffName));
        }

        public static void CancelPlan(string instanceId)
        {
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            if (instance == null || instance.state == HistoricalBuildingPlanState.Completed) return;
            MonumentMarker marker = MarkerFor(instance);
            if (marker != null) marker.Destroy(DestroyMode.Vanish);
            instance.state = HistoricalBuildingPlanState.Cancelled;
        }

        public static void Tick(WorldComponent_HistoricalBuildingPlans component)
        {
            foreach (HistoricalBuildingPlanInstance instance in component?.instances ?? new List<HistoricalBuildingPlanInstance>())
            {
                if (instance == null || instance.state == HistoricalBuildingPlanState.Available || instance.state == HistoricalBuildingPlanState.Cancelled
                    || instance.state == HistoricalBuildingPlanState.Unavailable) continue;
                Map map = MapFor(instance);
                if (map == null) continue;
                HistoricalBuildingPlanDef plan = instance.planDefName.NullOrEmpty()
                    ? null : DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
                if (plan?.isVillageBlueprint == true)
                {
                    DisableVillageRoofPlanning(instance, map);
                    int now = Find.TickManager?.TicksGame ?? 0;
                    // Village blueprints are deliberately checked less often than ordinary
                    // construction events, but a 2,500-tick cache made a completed hall
                    // appear unfinished for roughly 42 seconds. One check per 600-tick
                    // world-component pass keeps the status responsive without scanning
                    // the plan every frame.
                    if (instance.lastVillageIntegrityCheckTick >= 0 && now - instance.lastVillageIntegrityCheckTick < 600) continue;
                    instance.lastVillageIntegrityCheckTick = now;
                }
                TryApplyPendingRoofPlans(instance, map);
                MonumentMarker marker = MarkerFor(instance);
                if (marker == null && !instance.markerThingId.NullOrEmpty())
                {
                    instance.state = HistoricalBuildingPlanState.Unavailable;
                    continue;
                }
                long integrityStartedAt = VillagePerformanceDiagnostics.Begin();
                bool complete = RequiredEntriesComplete(instance) && QualityRequirementsMet(instance);
                VillagePerformanceDiagnostics.Report("HistoricalBuildingPlan.Integrity", map, integrityStartedAt,
                    "plan=" + instance.planDefName + ", entries=" + (instance.layout?.Count ?? 0));
                bool wasComplete = instance.currentlyMeetsRequirements;
                instance.currentlyMeetsRequirements = complete;
                if (wasComplete != complete) OnHistoricalBuildingPlanIntegrityChanged?.Invoke(instance, complete);
                if (complete)
                {
                    instance.state = HistoricalBuildingPlanState.Completed;
                    if (!instance.hasEverCompleted)
                    {
                        instance.hasEverCompleted = true;
                        instance.completedTick = Find.TickManager?.TicksGame ?? -1;
                        if (!instance.completionEventSent)
                        {
                            instance.completionEventSent = true;
                            OnHistoricalBuildingPlanCompleted?.Invoke(instance);
                        }
                    }
                }
                else instance.state = HistoricalBuildingPlanState.UnderConstruction;
                if (plan?.isVillageBlueprint == true)
                    HistoricalVillageBlueprintService.RefreshState(map, VillageConstructionService.GetProject(map));
            }
        }

        public static bool IsManagedMarker(MonumentMarker marker) => marker != null &&
            WorldComponent_HistoricalBuildingPlans.Current?.instances.Any(instance => instance?.mapUniqueId == marker.Map?.uniqueID
                && instance.markerThingId == marker.ThingID && instance.state != HistoricalBuildingPlanState.Cancelled) == true;

        public static HistoricalBuildingPlanInstance Get(string id) => WorldComponent_HistoricalBuildingPlans.Current?.instances
            .FirstOrDefault(instance => instance?.instanceId == id);

        public static MonumentMarker MarkerFor(HistoricalBuildingPlanInstance instance)
        {
            Map map = MapFor(instance);
            ThingDef markerDef = DefDatabase<ThingDef>.GetNamedSilentFail("MonumentMarker");
            if (markerDef == null || instance == null) return null;
            return map?.listerThings?.ThingsOfDef(markerDef)
                .OfType<MonumentMarker>().FirstOrDefault(marker => marker.ThingID == instance?.markerThingId);
        }

        private static Map MapFor(HistoricalBuildingPlanInstance instance) => instance == null ? null
            : Find.Maps?.FirstOrDefault(map => map != null && map.uniqueID == instance.mapUniqueId);

        private static bool QualityRequirementsMet(HistoricalBuildingPlanInstance instance)
        {
            Map map = MapFor(instance);
            if (map == null) return false;
            foreach (HistoricalBuildingPlanEntrySnapshot entry in instance.layout.Where(item => item.required && item.hasMinimumQuality
                && !item.thingDefName.NullOrEmpty()))
            {
                Thing building = map.thingGrid.ThingsListAt(PositionFor(instance, entry)).FirstOrDefault(thing => thing.def?.defName == entry.thingDefName
                    && thing is Building);
                CompQuality quality = building?.TryGetComp<CompQuality>();
                if (quality == null || quality.Quality < entry.minimumQuality) return false;
            }
            return true;
        }

        private static bool RequiredEntriesComplete(HistoricalBuildingPlanInstance instance)
        {
            Map map = MapFor(instance);
            if (map == null) return false;
            foreach (HistoricalBuildingPlanEntrySnapshot entry in instance.layout.Where(item => item.required))
            {
                IntVec3 cell = PositionFor(instance, entry);
                if (!cell.InBounds(map)) return false;
                if (!entry.terrainDefName.NullOrEmpty())
                {
                    if (map.terrainGrid.TerrainAt(cell)?.defName != entry.terrainDefName) return false;
                    continue;
                }
                if (!EntryComplete(instance, entry)) return false;
            }
            foreach (IntVec3 roofCell in instance.requiredRoofCells ?? new List<IntVec3>())
                if (!roofCell.InBounds(map) || map.roofGrid.RoofAt(roofCell) == null) return false;
            return true;
        }

        private static bool EntryComplete(HistoricalBuildingPlanInstance instance, HistoricalBuildingPlanEntrySnapshot entry)
        {
            Map map = MapFor(instance);
            if (map == null) return false;
            IntVec3 cell = PositionFor(instance, entry);
            if (!cell.InBounds(map)) return false;
            if (!entry.terrainDefName.NullOrEmpty()) return map.terrainGrid.TerrainAt(cell)?.defName == entry.terrainDefName;
            Thing building = map.thingGrid.ThingsListAt(cell).FirstOrDefault(thing => thing.def?.defName == entry.thingDefName && thing is Building);
            if (building == null) return false;
            if (!entry.requiredStuffName.NullOrEmpty() && building.Stuff?.defName != entry.requiredStuffName) return false;
            if (entry.materialMode == HistoricalPlanMaterialMode.Allowed && entry.allowedStuffNames.Count > 0
                && !entry.allowedStuffNames.Contains(building.Stuff?.defName)) return false;
            // Completion is based on the expected cell and thing type. Rotation is a
            // placement preference, and manually rebuilt structures may retain another
            // valid orientation without being functionally missing from the blueprint.
            if (instance.requirePlayerOwnership && building.Faction != Faction.OfPlayer) return false;
            if (entry.hasMinimumQuality)
            {
                CompQuality quality = building.TryGetComp<CompQuality>();
                if (quality == null || quality.Quality < entry.minimumQuality) return false;
            }
            return true;
        }

        private static IntVec3 PositionFor(HistoricalBuildingPlanInstance instance, HistoricalBuildingPlanEntrySnapshot entry)
        {
            return instance.anchorCell + RotateOffset(entry.x, entry.z, instance.rotation);
        }

        private static IntVec3 RotateOffset(int x, int z, Rot4 rotation)
        {
            IntVec3 offset = new IntVec3(x, 0, z);
            for (int i = 0; i < rotation.AsInt; i++) offset = new IntVec3(offset.z, 0, -offset.x);
            return offset;
        }

        /// <summary>Uses the exact centering and rotation convention used by placed HBP entries.</summary>
        public static IntVec3 TransformLocalCell(IntVec3 origin, int localX, int localZ,
            int width, int height, Rot4 rotation)
        {
            int x = localX - (width - 1) / 2;
            int z = localZ - (height - 1) / 2;
            return origin + RotateOffset(x, z, rotation);
        }

        private static Rot4 RotateEntry(int quarterTurns, Rot4 rotation)
        {
            Rot4 result = Rot4.North;
            for (int i = 0; i < (quarterTurns + rotation.AsInt) % 4; i++) result.Rotate(RotationDirection.Clockwise);
            return result;
        }

        private static HistoricalBuildingPlanEntrySnapshot ToSnapshot(HistoricalBuildingPlanEntry entry, int width, int height) => new HistoricalBuildingPlanEntrySnapshot
        {
            entryId = entry.entryId, x = entry.position.x - (width - 1) / 2, z = entry.position.z - (height - 1) / 2,
            thingDefName = entry.thingDef?.defName, terrainDefName = entry.terrainDef?.defName,
            rotation = entry.rotation.AsInt, materialMode = entry.materialMode, requiredStuffName = entry.requiredStuff?.defName,
            allowedStuffNames = (entry.allowedStuff ?? new List<ThingDef>()).Where(thing => thing != null).Select(thing => thing.defName).ToList(),
            hasMinimumQuality = entry.hasMinimumQuality, minimumQuality = entry.minimumQuality, required = entry.required, roleTag = entry.roleTag
        };

        private static string VersionFor(IEnumerable<HistoricalBuildingPlanEntry> entries) => string.Join(";", entries.Select(entry =>
            entry.entryId + ":" + entry.position + ":" + entry.thingDef?.defName + ":" + entry.terrainDef?.defName + ":" + entry.rotation.AsInt
            + ":" + entry.requiredStuff?.defName + ":" + entry.required + ":" + entry.roleTag));

        private static bool ValidateDef(HistoricalBuildingPlanDef def, out string error)
        {
            error = null;
            if (def.entries == null || def.entries.Count == 0) { error = "图纸没有建筑或地板条目。"; return false; }
            if (def.width <= 0 || def.height <= 0) { error = "图纸尺寸无效。"; return false; }
            if (def.entries.Any(entry => entry == null || (entry.thingDef == null) == (entry.terrainDef == null)
                || entry.position.x < 0 || entry.position.x >= def.width || entry.position.z < 0 || entry.position.z >= def.height))
            { error = "图纸含有无效建筑、地板或越界坐标。"; return false; }
            return true;
        }

        private static TerrainDef NextBuildableFloor(string currentDefName)
        {
            List<TerrainDef> floors = FloorCycleDefNames
                .Select(defName => DefDatabase<TerrainDef>.GetNamedSilentFail(defName))
                .Where(terrain => terrain != null && terrain.IsFloor && terrain.BuildableByPlayer)
                .ToList();
            if (floors.Count == 0) return null;
            int currentIndex = floors.FindIndex(terrain => terrain.defName == currentDefName);
            return floors[(currentIndex + 1 + floors.Count) % floors.Count];
        }

        private static string RotationLabel(Rot4 rotation) => rotation == Rot4.North ? "北" : rotation == Rot4.East ? "东"
            : rotation == Rot4.South ? "南" : "西";
    }

    [HarmonyPatch(typeof(MonumentMarker), "Tick")]
    internal static class HistoricalMonumentMarkerTickPatch
    {
        private static bool Prefix(MonumentMarker __instance) => !HistoricalBuildingPlanService.IsManagedMarker(__instance);
    }

    public static class HistoricalBuildingPlanDebugActions
    {
        [DebugAction("Historical Building Plans", "Create test plan")]
        public static void SpawnTestPlan()
        {
            Map map = Find.CurrentMap;
            List<HistoricalBuildingPlanDef> defs = DefDatabase<HistoricalBuildingPlanDef>.AllDefsListForReading
                .Where(def => def.defName.StartsWith("HistoricalBuildingPlan_Test", StringComparison.Ordinal)).ToList();
            if (map == null || defs.Count == 0) { Log.Warning("[RimHistory] No current map or test plans are loaded."); return; }
            Find.WindowStack.Add(new FloatMenu(defs.Select(def => new FloatMenuOption(def.label, () =>
            {
                HistoricalBuildingPlanInstance instance = HistoricalBuildingPlanService.CreatePlan(def, map, debugInstance: true);
                if (instance != null) HistoricalBuildingPlanService.BeginPlacement(instance.instanceId);
            })).ToList()));
        }

        [DebugAction("Historical Building Plans", "Validate plan definitions and instances")]
        public static void ValidatePlans()
        {
            foreach (HistoricalBuildingPlanDef def in DefDatabase<HistoricalBuildingPlanDef>.AllDefsListForReading)
                Log.Message("[RimHistory] Plan " + def.defName + " size=" + def.width + "x" + def.height + " entries=" + def.entries?.Count);
            foreach (HistoricalBuildingPlanInstance instance in WorldComponent_HistoricalBuildingPlans.Current?.instances
                ?? new List<HistoricalBuildingPlanInstance>())
                Log.Message("[RimHistory] Plan instance " + instance.instanceId + " def=" + instance.planDefName + " map=" + instance.mapUniqueId
                    + " marker=" + instance.markerThingId + " state=" + instance.state + " everCompleted=" + instance.hasEverCompleted);
        }

        [DebugAction("Historical Building Plans", "Inspect selected plan instance")]
        public static void InspectPlan()
        {
            List<HistoricalBuildingPlanInstance> instances = WorldComponent_HistoricalBuildingPlans.Current?.instances
                ?.Where(instance => instance != null && instance.state != HistoricalBuildingPlanState.Cancelled).ToList()
                ?? new List<HistoricalBuildingPlanInstance>();
            if (instances.Count == 0) { Log.Warning("[RimHistory] No historical building plan instances exist."); return; }
            Find.WindowStack.Add(new FloatMenu(instances.Select(instance => new FloatMenuOption(
                DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName)?.label ?? instance.planDefName,
                () => Inspect(instance))).ToList()));
        }

        private static void Inspect(HistoricalBuildingPlanInstance instance)
        {
            HistoricalBuildingPlanProgress progress = HistoricalBuildingPlanService.GetProgress(instance.instanceId);
            Log.Message("[RimHistory] Plan instance " + instance.instanceId + " def=" + instance.planDefName + " map=" + instance.mapUniqueId
                + " tile=" + instance.targetTileId + " anchor=" + instance.anchorCell + " rotation=" + instance.rotation
                + " marker=" + instance.markerThingId + " state=" + instance.state + " everCompleted=" + instance.hasEverCompleted
                + " currentComplete=" + progress.currentlyComplete + " required=" + progress.requiredComplete + "/" + progress.requiredTotal
                + " optional=" + progress.optionalComplete + "/" + progress.optionalTotal + " task=" + instance.sourceTaskId);
            foreach (string entryId in progress.missingEntries)
                Log.Message("[RimHistory] Missing required plan entry " + entryId + " in " + instance.instanceId + ".");
            foreach (string entryId in progress.optionalEntriesMissing)
                Log.Message("[RimHistory] Missing optional plan entry " + entryId + " in " + instance.instanceId + ".");
        }
    }
}
