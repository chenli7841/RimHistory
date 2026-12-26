using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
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

    public sealed class HistoricalBuildingPlanDef : Def
    {
        public int width;
        public int height;
        public bool allowRotation = true;
        public bool allowExistingBuildings = true;
        public bool allowPartialBlueprintPlacement = true;
        public bool requirePlayerOwnership = true;
        public List<HistoricalBuildingPlanEntry> entries = new List<HistoricalBuildingPlanEntry>();
        public List<string> buildingLayout = new List<string>();
        public List<string> terrainLayout = new List<string>();
        public List<HistoricalBuildingPlanSymbol> symbols = new List<HistoricalBuildingPlanSymbol>();
        private bool characterLayoutsBuilt;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (width <= 0 || height <= 0) yield return "Historical building plan dimensions must be positive.";
            if (entries == null || entries.Count == 0)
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
        }

        public override void PostLoad()
        {
            base.PostLoad();
            entries = entries ?? new List<HistoricalBuildingPlanEntry>();
            symbols = symbols ?? new List<HistoricalBuildingPlanSymbol>();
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
                    entries.Add(new HistoricalBuildingPlanEntry
                    {
                        entryId = (terrain ? "terrain" : "building") + "_" + x + "_" + z,
                        position = new IntVec2(x, z), thingDef = terrain ? null : definition.thingDef,
                        terrainDef = terrain ? definition.terrainDef : null, rotation = definition.rotation,
                        materialMode = definition.materialMode, requiredStuff = definition.requiredStuff,
                        allowedStuff = definition.allowedStuff ?? new List<ThingDef>(), hasMinimumQuality = definition.hasMinimumQuality,
                        minimumQuality = definition.minimumQuality, required = definition.required, roleTag = definition.roleTag
                    });
                }
            }
        }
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
        public bool completionEventSent;
        public bool debugInstance;
        public bool requirePlayerOwnership = true;
        public string planVersion;
        public string markerThingId;
        public List<HistoricalBuildingPlanEntrySnapshot> layout = new List<HistoricalBuildingPlanEntrySnapshot>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref instanceId, "instanceId"); Scribe_Values.Look(ref planDefName, "planDefName");
            Scribe_Values.Look(ref sourceHistoricalEventId, "sourceHistoricalEventId"); Scribe_Values.Look(ref sourceTaskId, "sourceTaskId");
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1); Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_Values.Look(ref anchorCell, "anchorCell", IntVec3.Invalid); Scribe_Values.Look(ref rotation, "rotation", Rot4.North);
            Scribe_Values.Look(ref state, "state", HistoricalBuildingPlanState.Available); Scribe_Values.Look(ref createdTick, "createdTick", -1);
            Scribe_Values.Look(ref completedTick, "completedTick", -1); Scribe_Values.Look(ref hasEverCompleted, "hasEverCompleted");
            Scribe_Values.Look(ref currentlyMeetsRequirements, "currentlyMeetsRequirements");
            Scribe_Values.Look(ref completionEventSent, "completionEventSent"); Scribe_Values.Look(ref debugInstance, "debugInstance");
            Scribe_Values.Look(ref requirePlayerOwnership, "requirePlayerOwnership", true);
            Scribe_Values.Look(ref planVersion, "planVersion"); Scribe_Values.Look(ref markerThingId, "markerThingId");
            Scribe_Collections.Look(ref layout, "layout", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) layout = layout ?? new List<HistoricalBuildingPlanEntrySnapshot>();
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
        public static event Action<HistoricalBuildingPlanInstance> OnHistoricalBuildingPlanCompleted;
        public static event Action<HistoricalBuildingPlanInstance, bool> OnHistoricalBuildingPlanIntegrityChanged;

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
            if (instance == null || map == null || instance.state == HistoricalBuildingPlanState.Cancelled
                || instance.state == HistoricalBuildingPlanState.Completed) return false;
            HistoricalBuildingPlanDef def = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
            List<Rot4> rotations = def?.allowRotation == false
                ? new List<Rot4> { Rot4.North } : new List<Rot4> { Rot4.North, Rot4.East, Rot4.South, Rot4.West };
            Find.WindowStack.Add(new FloatMenu(rotations.Select(rotation => new FloatMenuOption("朝向：" + RotationLabel(rotation),
                () => BeginPlacementAtRotation(instance, map, rotation))).ToList()));
            return true;
        }

        private static void BeginPlacementAtRotation(HistoricalBuildingPlanInstance instance, Map map, Rot4 rotation)
        {
            MonumentMarker preview = MakeMarker(instance, rotation);
            if (preview == null) return;
            TargetingParameters targeting = TargetingParameters.ForCell();
            Find.Targeter.BeginTargeting(targeting,
                target => Place(instance, map, target.Cell, rotation),
                target => { if (target.IsValid && target.Cell.InBounds(map)) preview.DrawGhost(target.Cell, false, Rot4.North); },
                target => target.IsValid && PlacementValid(instance, map, target.Cell, rotation),
                null, null, null, true,
                target => { if (target.IsValid && target.Cell.InBounds(map)) preview.DrawGhost(target.Cell, false, Rot4.North); }, null);
        }

        private static bool Place(HistoricalBuildingPlanInstance instance, Map map, IntVec3 center, Rot4 rotation)
        {
            if (!PlacementValid(instance, map, center, rotation)) return false;
            MonumentMarker previousMarker = MarkerFor(instance);
            MonumentMarker marker = MakeMarker(instance, rotation);
            if (marker == null) return false;
            GenSpawn.Spawn(marker, center, map, Rot4.North, WipeMode.Vanish);
            if (previousMarker != null && previousMarker != marker) previousMarker.Destroy(DestroyMode.Vanish);
            instance.anchorCell = center; instance.rotation = rotation; instance.mapUniqueId = map.uniqueID;
            instance.targetTileId = map.Tile.Valid ? (int)map.Tile : -1; instance.markerThingId = marker.ThingID;
            instance.state = HistoricalBuildingPlanState.Placed;
            return true;
        }

        private static MonumentMarker MakeMarker(HistoricalBuildingPlanInstance instance, Rot4 rotation)
        {
            ThingDef markerDef = DefDatabase<ThingDef>.GetNamedSilentFail("MonumentMarker");
            if (markerDef == null) { Log.Error("[RimHistory] Royalty MonumentMarker is unavailable. Historical building plans require Royalty."); return null; }
            Sketch sketch = BuildSketch(instance, rotation);
            if (sketch == null || sketch.Empty) return null;
            MonumentMarker marker = ThingMaker.MakeThing(markerDef) as MonumentMarker;
            if (marker == null) return null;
            marker.sketch = sketch;
            return marker;
        }

        private static Sketch BuildSketch(HistoricalBuildingPlanInstance instance, Rot4 rotation)
        {
            Sketch sketch = new Sketch();
            foreach (HistoricalBuildingPlanEntrySnapshot entry in instance?.layout ?? new List<HistoricalBuildingPlanEntrySnapshot>())
            {
                IntVec3 position = new IntVec3(entry.x, 0, entry.z);
                if (!entry.terrainDefName.NullOrEmpty())
                {
                    TerrainDef terrain = DefDatabase<TerrainDef>.GetNamedSilentFail(entry.terrainDefName);
                    if (terrain == null || !sketch.AddTerrain(terrain, position)) return null;
                    continue;
                }
                ThingDef thing = DefDatabase<ThingDef>.GetNamedSilentFail(entry.thingDefName);
                if (thing == null) return null;
                ThingDef stuff = entry.requiredStuffName.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(entry.requiredStuffName);
                Rot4 entryRot = Rot4.North;
            for (int i = 0; i < entry.rotation; i++) entryRot.Rotate(RotationDirection.Clockwise);
                if (!sketch.AddThing(thing, position, entryRot, stuff, 1, null, null, false, 0f)) return null;
            }
            if (rotation != Rot4.North) sketch.Rotate(rotation);
            return sketch;
        }

        private static bool PlacementValid(HistoricalBuildingPlanInstance instance, Map map, IntVec3 center, Rot4 rotation)
        {
            if (instance == null || map == null || !center.InBounds(map)) return false;
            Sketch sketch = BuildSketch(instance, rotation);
            if (sketch == null || sketch.Empty || sketch.AnyThingOutOfBounds(map, center, Sketch.SpawnPosType.OccupiedCenter)) return false;
            HistoricalBuildingPlanDef def = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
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
            if (marker == null) return false;
            Find.Selector.Select(marker);
            return true;
        }

        public static bool IsCurrentlyComplete(string instanceId)
        {
            HistoricalBuildingPlanInstance instance = Get(instanceId);
            return instance != null && RequiredEntriesComplete(instance) && QualityRequirementsMet(instance);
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
                MonumentMarker marker = MarkerFor(instance);
                if (marker == null)
                {
                    instance.state = HistoricalBuildingPlanState.Unavailable;
                    continue;
                }
                bool complete = RequiredEntriesComplete(instance) && QualityRequirementsMet(instance);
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
            Rot4 expectedRotation = RotateEntry(entry.rotation, instance.rotation);
            if (building.Rotation != expectedRotation) return false;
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
