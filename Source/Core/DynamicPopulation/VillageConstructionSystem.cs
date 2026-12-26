using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageConstructionStatus { Building, ReadyPending, ArrivalPending, Arriving, Active, ConfigurationError }

    /// <summary>Exported tile-editor geometry plus the small amount of runtime state needed to resume arrival.</summary>
    public sealed class VillageConstructionProject : IExposable
    {
        public string VillageId;
        public string DisplayName;
        public bool Enabled = true;
        public int TemplateWidth;
        public int TemplateHeight;
        public int SchemaVersion = 1;
        public List<int> ConstructionCells = new List<int>();
        public List<int> PublicSpaceCells = new List<int>();
        public List<int> ReservedCells = new List<int>();
        public int EntranceCell = -1;
        public int ArrivalHintCell = -1;
        public int RequiredHomes = 6;
        public int RequiredBeds = 20;
        public int MinRoomArea = 12;
        public int BedsPerHome = 4;
        public int Population = 20;
        public int StableTicksRequired = 600;
        public VillageConstructionStatus Status = VillageConstructionStatus.Building;
        public int StableTicks;
        public int ResidentsCreated;
        public int ResidentsArrived;
        public int ArrivalTargetPopulation;
        public bool DiscoveredNoticeSent;
        public bool ReadyNoticeSent;
        public bool ArrivedNoticeSent;
        public int LastHousingShortageNoticeTick = -999999;
        public int CachedHomeCount;
        public int CachedBedCount;
        public List<int> CachedBedCellIndices = new List<int>();
        public bool CachedReachability;
        public bool CachedPublicSpaceClear;
        public bool CachedReservedSpaceClear;
        public int LastCheckTick = -1;
        public string ConfigError;
        public bool HasExportError;
        public List<string> FailureReasons = new List<string>();

        public void UpdateStaticConfigurationFrom(VillageConstructionProject source)
        {
            if (source == null) return;
            DisplayName = source.DisplayName;
            Enabled = source.Enabled;
            TemplateWidth = source.TemplateWidth;
            TemplateHeight = source.TemplateHeight;
            SchemaVersion = source.SchemaVersion;
            ConstructionCells = new List<int>(source.ConstructionCells ?? new List<int>());
            PublicSpaceCells = new List<int>(source.PublicSpaceCells ?? new List<int>());
            ReservedCells = new List<int>(source.ReservedCells ?? new List<int>());
            EntranceCell = source.EntranceCell;
            ArrivalHintCell = source.ArrivalHintCell;
            RequiredHomes = source.RequiredHomes;
            RequiredBeds = source.RequiredBeds;
            MinRoomArea = source.MinRoomArea;
            BedsPerHome = source.BedsPerHome;
            Population = source.Population;
            StableTicksRequired = source.StableTicksRequired;
            ConfigError = source.ConfigError;
            HasExportError = source.HasExportError;
            if (!HasExportError && Status == VillageConstructionStatus.ConfigurationError)
                Status = VillageConstructionStatus.Building;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref DisplayName, "displayName");
            Scribe_Values.Look(ref Enabled, "enabled", true);
            Scribe_Values.Look(ref TemplateWidth, "templateWidth", 0);
            Scribe_Values.Look(ref TemplateHeight, "templateHeight", 0);
            Scribe_Values.Look(ref SchemaVersion, "schemaVersion", 1);
            Scribe_Collections.Look(ref ConstructionCells, "constructionCells", LookMode.Value);
            Scribe_Collections.Look(ref PublicSpaceCells, "publicSpaceCells", LookMode.Value);
            Scribe_Collections.Look(ref ReservedCells, "reservedCells", LookMode.Value);
            Scribe_Values.Look(ref EntranceCell, "entranceCell", -1);
            Scribe_Values.Look(ref ArrivalHintCell, "arrivalHintCell", -1);
            Scribe_Values.Look(ref RequiredHomes, "requiredHomes", 6);
            Scribe_Values.Look(ref RequiredBeds, "requiredBeds", 20);
            Scribe_Values.Look(ref MinRoomArea, "minRoomArea", 12);
            Scribe_Values.Look(ref BedsPerHome, "bedsPerHome", 4);
            Scribe_Values.Look(ref Population, "population", 20);
            Scribe_Values.Look(ref StableTicksRequired, "stableTicksRequired", 600);
            Scribe_Values.Look(ref Status, "status", VillageConstructionStatus.Building);
            Scribe_Values.Look(ref StableTicks, "stableTicks", 0);
            Scribe_Values.Look(ref ResidentsCreated, "residentsCreated", 0);
            Scribe_Values.Look(ref ResidentsArrived, "residentsArrived", 0);
            Scribe_Values.Look(ref ArrivalTargetPopulation, "arrivalTargetPopulation", 0);
            Scribe_Values.Look(ref DiscoveredNoticeSent, "discoveredNoticeSent", false);
            Scribe_Values.Look(ref ReadyNoticeSent, "readyNoticeSent", false);
            Scribe_Values.Look(ref ArrivedNoticeSent, "arrivedNoticeSent", false);
            Scribe_Values.Look(ref LastHousingShortageNoticeTick, "lastHousingShortageNoticeTick", -999999);
            Scribe_Values.Look(ref CachedHomeCount, "cachedHomeCount", 0);
            Scribe_Values.Look(ref CachedBedCount, "cachedBedCount", 0);
            Scribe_Collections.Look(ref CachedBedCellIndices, "cachedBedCellIndices", LookMode.Value);
            Scribe_Values.Look(ref CachedReachability, "cachedReachability", false);
            Scribe_Values.Look(ref CachedPublicSpaceClear, "cachedPublicSpaceClear", false);
            Scribe_Values.Look(ref CachedReservedSpaceClear, "cachedReservedSpaceClear", false);
            Scribe_Values.Look(ref LastCheckTick, "lastCheckTick", -1);
            Scribe_Values.Look(ref ConfigError, "configError");
            Scribe_Values.Look(ref HasExportError, "hasExportError", false);
            Scribe_Collections.Look(ref FailureReasons, "failureReasons", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ConstructionCells = ConstructionCells ?? new List<int>();
                PublicSpaceCells = PublicSpaceCells ?? new List<int>();
                ReservedCells = ReservedCells ?? new List<int>();
                FailureReasons = FailureReasons ?? new List<string>();
                CachedBedCellIndices = CachedBedCellIndices ?? new List<int>();
            }
        }

        public bool Validate()
        {
            if (HasExportError)
            {
                ConfigError = string.IsNullOrEmpty(ConfigError) ? "村庄导出区域数据无效" : ConfigError;
                Status = VillageConstructionStatus.ConfigurationError;
                return false;
            }
            ConfigError = null;
            long cellCount = (long)TemplateWidth * TemplateHeight;
            if (SchemaVersion != 1) ConfigError = "不支持的村庄配置版本 " + SchemaVersion;
            else if (string.IsNullOrWhiteSpace(VillageId)) ConfigError = "村庄 ID 为空";
            else if (TemplateWidth <= 0 || TemplateHeight <= 0 || cellCount > 1000000) ConfigError = "模板地图尺寸无效";
            else if (ConstructionCells == null || ConstructionCells.Count == 0) ConfigError = "建设范围为空";
            else if (ConstructionCells.Any(i => i < 0 || i >= cellCount)) ConfigError = "建设范围坐标超出模板地图";
            else if (EntranceCell < 0 || !ConstructionCells.Contains(EntranceCell)) ConfigError = "入口必须位于建设范围内";
            else if ((PublicSpaceCells ?? new List<int>()).Any(i => i < 0 || i >= cellCount || !ConstructionCells.Contains(i))) ConfigError = "公共空地必须位于建设范围内";
            else if ((ReservedCells ?? new List<int>()).Any(i => i < 0 || i >= cellCount)) ConfigError = "剧情保留区坐标超出模板地图";
            else if (RequiredHomes < 1 || RequiredBeds < 1 || Population < 1 || MinRoomArea < 1
                || BedsPerHome < 1 || StableTicksRequired < 1 || RequiredBeds < Population) ConfigError = "住宅、床位、人口或稳定时间参数无效";
            if (ConfigError != null) Status = VillageConstructionStatus.ConfigurationError;
            return ConfigError == null;
        }

        public List<IntVec3> MapCells(Map map, List<int> source)
        {
            var output = new List<IntVec3>();
            if (map == null || source == null || TemplateWidth <= 0 || TemplateHeight <= 0) return output;
            var unique = new HashSet<int>();
            foreach (int index in source)
            {
                if (index < 0 || index >= TemplateWidth * TemplateHeight || !unique.Add(index)) continue;
                int sx = index % TemplateWidth, sz = index / TemplateWidth;
                int x0 = sx * map.Size.x / TemplateWidth;
                int x1 = Math.Max(x0, ((sx + 1) * map.Size.x - 1) / TemplateWidth);
                int mapTemplateZ = TemplateHeight - 1 - sz;
                int z0 = mapTemplateZ * map.Size.z / TemplateHeight;
                int z1 = Math.Max(z0, ((mapTemplateZ + 1) * map.Size.z - 1) / TemplateHeight);
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++) output.Add(new IntVec3(x, 0, z));
            }
            return output;
        }

        public IntVec3 MapCell(Map map, int index)
        {
            if (map == null || index < 0 || TemplateWidth <= 0 || TemplateHeight <= 0) return IntVec3.Invalid;
            int x = index % TemplateWidth, z = index / TemplateWidth;
            return new IntVec3(Mathf.Clamp((int)((x + 0.5f) * map.Size.x / TemplateWidth), 0, map.Size.x - 1), 0,
                Mathf.Clamp((int)((TemplateHeight - z - 0.5f) * map.Size.z / TemplateHeight), 0, map.Size.z - 1));
        }
    }

    public static class VillageConstructionService
    {
        public const int ScanInterval = 250;
        private static readonly Color ConstructionColor = new Color(0.95f, 0.72f, 0.2f, 0.9f);
        private static readonly Color PublicColor = new Color(0.25f, 0.85f, 0.45f, 0.9f);
        private static readonly Color ReservedColor = new Color(0.35f, 0.65f, 1f, 0.9f);

        public static bool Register(World world, int tileId, VillageConstructionProject project)
        {
            if (world == null || project == null || tileId < 0 || !project.Validate()) return false;
            WorldComponent_DynamicPopulation registry = world.GetComponent<WorldComponent_DynamicPopulation>();
            if (registry == null) return false;
            CivilianSettlementState state = registry.GetByTile(tileId);
            if (state == null)
            {
                var normal = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal")
                    ?? DefDatabase<CivilianSettlementDef>.AllDefsListForReading.FirstOrDefault();
                if (normal == null) { project.ConfigError = "找不到可复用的村庄类型定义"; return false; }
                state = new CivilianSettlementState
                {
                    SettlementId = project.VillageId,
                    TileId = tileId,
                    SettlementDefName = normal.defName,
                    GenerationVersion = 1,
                    GenerationDecision = SettlementGenerationDecision.HasSettlement,
                    LifecycleState = SettlementLifecycleState.Reserved,
                    ResidentCount = project.Population,
                    ResidentGenerationVersion = 1,
                    VillageProject = project
                };
                return registry.RegisterVillageProject(state);
            }
            if (state.VillageProject != null && !string.Equals(state.VillageProject.VillageId, project.VillageId, StringComparison.Ordinal))
            { project.ConfigError = "此 tile 已有另一个村庄项目"; return false; }
            if (state.VillageProject != null)
            {
                state.VillageProject.UpdateStaticConfigurationFrom(project);
                return true;
            }
            if (state.VillageProject == null && state.GenerationDecision != SettlementGenerationDecision.NoSettlement)
            { project.ConfigError = "此 tile 已有另一个聚落，不能安全覆盖其居民与地图记录"; return false; }
            if (state.VillageProject == null)
            {
                CivilianSettlementDef normal = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal");
                if (normal == null) { project.ConfigError = "找不到可复用的村庄类型定义"; return false; }
                return registry.RegisterVillageProject(new CivilianSettlementState
                {
                    SettlementId = project.VillageId, TileId = tileId, SettlementDefName = normal.defName,
                    GenerationVersion = 1, GenerationDecision = SettlementGenerationDecision.HasSettlement,
                    LifecycleState = SettlementLifecycleState.Reserved, ResidentCount = project.Population,
                    ResidentGenerationVersion = 1, VillageProject = project
                });
            }
            state.VillageProject = project;
            state.SettlementId = project.VillageId;
            state.ResidentCount = project.Population;
            state.ResidentGenerationVersion = 1;
            if (state.GenerationDecision == SettlementGenerationDecision.NoSettlement)
            {
                state.GenerationDecision = SettlementGenerationDecision.HasSettlement;
                state.GenerationVersion = Math.Max(1, state.GenerationVersion);
                state.LifecycleState = SettlementLifecycleState.Reserved;
                state.SettlementDefName = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal")?.defName;
            }
            if (string.IsNullOrEmpty(state.SettlementDefName))
                state.SettlementDefName = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal")?.defName;
            state.GenerationDecision = SettlementGenerationDecision.HasSettlement;
            state.LifecycleState = SettlementLifecycleState.Reserved;
            return true;
        }

        public static VillageConstructionProject GetProject(Map map) => map?.Tile.Valid == true
            ? Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)map.Tile)?.VillageProject : null;

        public static void Scan(Map map, bool force = false)
        {
            VillageConstructionProject project = GetProject(map);
            if (project == null || !project.Enabled || !project.Validate()) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (!force && now - project.LastCheckTick < ScanInterval) return;
            int delta = project.LastCheckTick < 0 ? 0 : Math.Min(ScanInterval * 4, now - project.LastCheckTick);
            project.LastCheckTick = now;
            Evaluate(map, project, delta);
            AssignBeds(map, project);
            if (project.Status == VillageConstructionStatus.ArrivalPending || project.Status == VillageConstructionStatus.Arriving)
                TryAdvanceArrival(map, project);
        }

        public static void Evaluate(Map map, VillageConstructionProject project, int elapsedTicks)
        {
            var zone = new HashSet<IntVec3>(project.MapCells(map, project.ConstructionCells));
            var publicCells = new HashSet<IntVec3>(project.MapCells(map, project.PublicSpaceCells));
            var reservedCells = new HashSet<IntVec3>(project.MapCells(map, project.ReservedCells));
            var reasons = new List<string>();
            bool publicClear = IsClear(map, publicCells), reservedClear = IsClear(map, reservedCells);
            if (!publicClear) reasons.Add("公共空地被阻挡");
            if (!reservedClear) reasons.Add("剧情保留区被占用");

            IntVec3 entrance = project.MapCell(map, project.EntranceCell);
            bool entranceValid = entrance.InBounds(map) && entrance.Standable(map);
            Room entranceRoom = entranceValid ? RegionAndRoomQuery.RoomAt(entrance, map, RegionType.Set_Passable) : null;
            if (entranceRoom?.PsychologicallyOutdoors == false) entranceValid = false;
            if (!entranceValid) reasons.Add("村庄入口不可站立");
            var bedRooms = new Dictionary<Room, List<Building_Bed>>();
            var roomReasons = new List<string>();
            foreach (Room room in zone.Select(c => RegionAndRoomQuery.RoomAt(c, map, RegionType.Set_Passable))
                .Where(r => r != null).Distinct())
            {
                if (room == null || room.PsychologicallyOutdoors || room.CellCount <= 0) continue;
                List<IntVec3> cells = room.Cells.ToList();
                if (cells.Any(c => !zone.Contains(c))) { roomReasons.Add("房间超出建设范围"); continue; }
                if (cells.Count < project.MinRoomArea) { roomReasons.Add("房间面积不足"); continue; }
                if (cells.Any(c => !map.roofGrid.Roofed(c))) { roomReasons.Add("屋顶不完整"); continue; }
                if (cells.Any(c => publicCells.Contains(c) || reservedCells.Contains(c)))
                { roomReasons.Add("住宅占用公共空地或剧情保留区"); continue; }
                List<Building_Bed> beds = cells.SelectMany(c => map.thingGrid.ThingsListAtFast(c))
                    .OfType<Building_Bed>().Where(b => IsSupportedBed(b, project.VillageId)).Distinct().ToList();
                if (beds.Count == 0) { roomReasons.Add("缺少有效床位"); continue; }
                bool hasOutsideDoor = HasExternalDoor(room, map, entranceValid ? entrance : IntVec3.Invalid);
                if (!hasOutsideDoor) { roomReasons.Add("缺少合格对外门"); continue; }
                bool reachable = entranceValid && beds.All(b => map.reachability.CanReach(entrance,
                    b.InteractionCell, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)));
                if (!reachable) { roomReasons.Add("无法从入口到达住宅"); continue; }
                bedRooms[room] = beds;
            }
            int homes = bedRooms.Count;
            int bedsCount = bedRooms.Values.Sum(list => Math.Min(project.BedsPerHome, list.Count));
            if (homes < project.RequiredHomes)
            {
                string reason = roomReasons.FirstOrDefault() ?? "合格住宅数量不足";
                reasons.Add(reason + "（住宅 " + homes + "/" + project.RequiredHomes + "）");
            }
            if (bedsCount < project.RequiredBeds)
                reasons.Add("有效床位不足（" + bedsCount + "/" + project.RequiredBeds + "）");
            project.CachedHomeCount = homes;
            project.CachedBedCount = bedsCount;
            project.CachedBedCellIndices = bedRooms.Values.SelectMany(list => list)
                .Select(b => map.cellIndices.CellToIndex(b.Position)).Distinct().ToList();
            project.CachedReachability = entranceValid && homes > 0;
            project.CachedPublicSpaceClear = publicClear;
            project.CachedReservedSpaceClear = reservedClear;
            project.FailureReasons = reasons.Distinct().ToList();
            bool ready = homes >= project.RequiredHomes && bedsCount >= project.RequiredBeds && entranceValid && publicClear && reservedClear;
            if (project.Status == VillageConstructionStatus.Arriving || project.Status == VillageConstructionStatus.Active)
            {
                if (!ready && (Find.TickManager?.TicksGame ?? 0) - project.LastHousingShortageNoticeTick > 60000)
                {
                    project.LastHousingShortageNoticeTick = Find.TickManager?.TicksGame ?? 0;
                    Messages.Message(project.DisplayName + "住房不足，居民仍保留在村中。", MessageTypeDefOf.NeutralEvent, false);
                }
                return;
            }
            if (!ready)
            {
                project.StableTicks = 0;
                project.Status = VillageConstructionStatus.Building;
                return;
            }
            project.Status = VillageConstructionStatus.ReadyPending;
            project.StableTicks = Math.Min(project.StableTicksRequired, project.StableTicks + Math.Max(0, elapsedTicks));
            if (project.StableTicks < project.StableTicksRequired) return;
            project.Status = project.ResidentsCreated == 0 ? VillageConstructionStatus.ArrivalPending : VillageConstructionStatus.Arriving;
            if (project.ArrivalTargetPopulation <= 0)
                project.ArrivalTargetPopulation = Math.Max(project.Population, project.ResidentsCreated);
            if (!project.ReadyNoticeSent)
            {
                project.ReadyNoticeSent = true;
                Messages.Message(project.DisplayName + "住房已经准备妥当，居民正在返回。", MessageTypeDefOf.PositiveEvent, false);
            }
        }

        private static bool IsSupportedBed(Building_Bed bed, string villageId)
        {
            if (bed == null || bed.Destroyed || !bed.Spawned || bed.def.defName != "Bed"
                || bed.Medical || bed.ForPrisoners || bed.ForSlaves || bed.SleepingSlotsCount != 1
                || bed.HitPoints < bed.MaxHitPoints) return false;
            Pawn occupant = bed.GetCurOccupant(0);
            if (occupant != null && (!CivilianResidentIdentity.TryGetResidentSettlementId(occupant, out string occupantVillage)
                || !string.Equals(occupantVillage, villageId, StringComparison.Ordinal))) return false;
            if (bed.OwnersForReading?.Any(owner => owner?.Faction?.IsPlayer == true) == true) return false;
            return true;
        }

        private static bool HasExternalDoor(Room room, Map map, IntVec3 entrance)
        {
            foreach (IntVec3 cell in room.Cells)
            foreach (IntVec3 adjacent in GenAdj.CardinalDirections.Select(direction => cell + direction))
            {
                if (!adjacent.InBounds(map) || room.Cells.Contains(adjacent)) continue;
                Building_Door door = adjacent.GetEdifice(map) as Building_Door;
                if (door == null || door.IsForbidden(Faction.OfPlayer)) continue;
                bool connectsRoom = GenAdj.CardinalDirections.Any(direction =>
                {
                    IntVec3 side = door.Position + direction;
                    return side.InBounds(map) && RegionAndRoomQuery.RoomAt(side, map, RegionType.Set_Passable) == room;
                });
                if (!connectsRoom) continue;
                foreach (IntVec3 direction in GenAdj.CardinalDirections)
                {
                    IntVec3 side = door.Position + direction;
                    if (!side.InBounds(map) || side == door.Position) continue;
                    Room sideRoom = RegionAndRoomQuery.RoomAt(side, map, RegionType.Set_Passable);
                    if (sideRoom == room || !side.Standable(map) || sideRoom?.PsychologicallyOutdoors == false) continue;
                    if (!entrance.IsValid || map.reachability.CanReach(entrance, side, PathEndMode.OnCell,
                        TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))) return true;
                }
            }
            return false;
        }

        private static bool IsClear(Map map, HashSet<IntVec3> cells)
        {
            foreach (IntVec3 cell in cells)
            foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
            {
                if (thing is Blueprint || thing is Frame) return false;
                ThingDef def = thing.def;
                if (def == null) continue;
                if (def.passability == Traversability.Impassable) return false;
            }
            return true;
        }

        private static void AssignBeds(Map map, VillageConstructionProject project)
        {
            CivilianSettlementState state = GetProjectState(map);
            if (state == null) return;
            var zone = new HashSet<IntVec3>(project.MapCells(map, project.ConstructionCells));
            var validBeds = (project.CachedBedCellIndices ?? new List<int>()).Select(index => index >= 0
                    && index < map.cellIndices.NumGridCells ? map.cellIndices.IndexToCell(index).GetEdifice(map) as Building_Bed : null)
                .Where(b => b != null && IsSupportedBed(b, project.VillageId) && zone.Contains(b.Position)).ToList();
            state.Facilities = state.Facilities ?? new List<SettlementFacilityRecord>();
            Dictionary<string, SettlementFacilityRecord> prior = state.Facilities
                .Where(f => f?.FacilityType == SettlementFacilityType.Bed && !string.IsNullOrEmpty(f.FacilityId))
                .GroupBy(f => f.FacilityId).ToDictionary(g => g.Key, g => g.First());
            state.Facilities.RemoveAll(f => f?.FacilityType == SettlementFacilityType.Bed);
            foreach (Building_Bed bed in validBeds)
                state.Facilities.Add(new SettlementFacilityRecord
                {
                    FacilityId = project.VillageId + "_bed_" + map.cellIndices.CellToIndex(bed.Position),
                    SettlementId = state.SettlementId, FacilityType = SettlementFacilityType.Bed,
                    CellIndex = map.cellIndices.CellToIndex(bed.Position),
                    InteractionCellIndex = map.cellIndices.CellToIndex(bed.InteractionCell),
                    Capacity = 1, ThingDefName = bed.def.defName
                });
            HashSet<string> used = new HashSet<string>();
            foreach (CivilianResidentRecord resident in state.Residents.Where(r => r != null && !r.Dead && !r.Departed))
            {
                bool kept = resident.BedFacilityId != null && prior.TryGetValue(resident.BedFacilityId, out SettlementFacilityRecord old)
                    && state.Facilities.Any(f => f.FacilityId == old.FacilityId) && used.Add(old.FacilityId);
                if (kept) continue;
                resident.BedFacilityId = state.Facilities.Select(f => f.FacilityId).FirstOrDefault(id => id != null && used.Add(id));
            }
        }

        private static void TryAdvanceArrival(Map map, VillageConstructionProject project)
        {
            CivilianSettlementState state = GetProjectState(map);
            if (state == null) return;
            Faction faction = CivilianFactionService.GetCivilianFaction();
            CivilianDemographyDef demography = DefDatabase<CivilianDemographyDef>.GetNamedSilentFail("HRW_DefaultCivilianDemography");
            if (faction == null || demography?.Usable != true) return;
            var cells = project.MapCells(map, project.ConstructionCells);
            IntVec3 entry = project.MapCell(map, project.EntranceCell);
            if (!entry.InBounds(map)) return;
            IntVec3 hint = project.MapCell(map, project.ArrivalHintCell);
            var perimeter = new List<IntVec3>();
            for (int x = 0; x < map.Size.x; x++)
            {
                perimeter.Add(new IntVec3(x, 0, 0));
                if (map.Size.z > 1) perimeter.Add(new IntVec3(x, 0, map.Size.z - 1));
            }
            for (int z = 1; z < map.Size.z - 1; z++)
            {
                perimeter.Add(new IntVec3(0, 0, z));
                if (map.Size.x > 1) perimeter.Add(new IntVec3(map.Size.x - 1, 0, z));
            }
            var fireCells = map.listerThings.ThingsOfDef(ThingDefOf.Fire).Select(f => f.Position).ToList();
            var edgeCells = perimeter.Where(c => c.Standable(map) && c.GetFirstPawn(map) == null && c.GetEdifice(map) == null
                && !fireCells.Any(f => f.DistanceToSquared(c) < 100)
                && map.reachability.CanReach(entry, c, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))
                && !map.mapPawns.AllPawnsSpawned.Any(p => p.Faction?.HostileTo(faction) == true && p.Position.DistanceToSquared(c) < 400))
                .OrderBy(c => hint.IsValid ? c.DistanceToSquared(hint) : c.DistanceToSquared(entry)).ToList();
            if (edgeCells.Count == 0)
            {
                project.Status = VillageConstructionStatus.ArrivalPending;
                project.FailureReasons = new List<string> { "找不到安全且可通行的地图边缘抵达点，系统会稍后重试" };
                return;
            }
            project.Status = VillageConstructionStatus.Arriving;
            if (project.ArrivalTargetPopulation <= 0)
                project.ArrivalTargetPopulation = Math.Max(project.Population, project.ResidentsCreated);
            int target = Math.Max(project.ArrivalTargetPopulation, project.ResidentsCreated);
            int savedResidents = state.Residents.Count(r => r != null
                && r.ResidentId != null && r.ResidentId.StartsWith(project.VillageId + "_resident_", StringComparison.Ordinal));
            project.ResidentsCreated = Math.Max(project.ResidentsCreated, savedResidents);
            int attempts = 0;
            while (project.ResidentsCreated < target && attempts++ < 2 && edgeCells.Count > 0)
            {
                int n = project.ResidentsCreated;
                int seed = SettlementSeedUtility.CreateSeed(Find.World, state.TileId, "VCS:" + project.VillageId + ":" + n, 1);
                Rand.PushState(seed);
                Pawn pawn = null;
                try
                {
                    int age = Rand.RangeInclusive(18, 45);
                    Gender gender = Rand.Bool ? Gender.Male : Gender.Female;
                    pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(demography.pawnKind, faction,
                        PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                        canGeneratePawnRelations: false, allowAddictions: false, allowPregnant: false,
                        forceNoIdeo: true, forceNoBackstory: true, forceNoGear: true, dontGiveWeapon: true,
                        fixedBiologicalAge: age, fixedChronologicalAge: age, fixedGender: gender));
                    if (pawn == null) break;
                    string name = demography.surnames[Rand.Range(0, demography.surnames.Count)]
                        + demography.givenNames[Rand.Range(0, demography.givenNames.Count)];
                    pawn.Name = new NameSingle(name, false);
                    ThingDef clothing = pawn.DevelopmentalStage == DevelopmentalStage.Child ? demography.childApparel : demography.adultApparel;
                    if (clothing != null && pawn.apparel != null && ApparelUtility.HasPartsToWear(pawn, clothing))
                        pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(clothing,
                            clothing.MadeFromStuff ? GenStuff.DefaultStuffFor(clothing) : null), false);
                    string roleName = DefDatabase<CivilianResidentRoleDef>.AllDefsListForReading
                        .FirstOrDefault(r => r.activityProfile == "Civilian")?.defName;
                    var record = new CivilianResidentRecord
                    {
                        SettlementId = state.SettlementId, ResidentId = project.VillageId + "_resident_" + n,
                        Name = name, BiologicalAge = age, AppearanceSeed = seed, Gender = gender,
                        PawnKindDefName = demography.pawnKind.defName, RoleDefName = roleName,
                        SpawnCellIndex = map.cellIndices.CellToIndex(edgeCells[0]), ArrivalInProgress = true
                    };
                    CivilianResidentIdentity.Register(pawn, record);
                    GenSpawn.Spawn(pawn, edgeCells[0], map);
                    if (!pawn.Spawned) break;
                    state.Residents.Add(record);
                    project.ResidentsCreated++;
                    Job gotoEntry = JobMaker.MakeJob(JobDefOf.Goto, entry);
                    pawn.jobs.StartJob(gotoEntry, JobCondition.InterruptForced, null, false, true);
                    edgeCells.RemoveAt(0);
                }
                catch (Exception ex) { Log.Warning("[RimHistory][VCS] Resident arrival paused for " + project.VillageId + ": " + ex.Message); break; }
                finally
                {
                    Rand.PopState();
                    if (pawn != null && !pawn.Spawned && !pawn.Destroyed && Find.WorldPawns?.Contains(pawn) != true)
                        pawn.Destroy(DestroyMode.Vanish);
                }
            }
            project.ResidentsArrived = CivilianResidentGenerator.GetSpawnedResidents(map, project.VillageId)
                .Count(p => !p.Downed && SettlementRegionService.IsProtectedCell(map, p.Position));
            if (project.ResidentsCreated >= target && project.ResidentsArrived >= target)
            {
                project.Status = VillageConstructionStatus.Active;
                if (!project.ArrivedNoticeSent)
                {
                    project.ArrivedNoticeSent = true;
                    Messages.Message(project.DisplayName + "的居民已抵达。", MessageTypeDefOf.PositiveEvent, false);
                }
            }
        }

        private static CivilianSettlementState GetProjectState(Map map) => map?.Tile.Valid == true
            ? Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)map.Tile) : null;

        public static void DrawOverlay(Map map, VillageConstructionProject project)
        {
            if (map == null || project == null || !VillageOverlayVisible) return;
            GenDraw.DrawFieldEdges(project.MapCells(map, project.ConstructionCells), ConstructionColor, null, null, 1);
            if (project.PublicSpaceCells.Count > 0) GenDraw.DrawFieldEdges(project.MapCells(map, project.PublicSpaceCells), PublicColor, null, null, 1);
            if (project.ReservedCells.Count > 0) GenDraw.DrawFieldEdges(project.MapCells(map, project.ReservedCells), ReservedColor, null, null, 1);
            IntVec3 entrance = project.MapCell(map, project.EntranceCell);
            if (entrance.InBounds(map)) GenDraw.DrawTargetHighlight(entrance);
        }

        public static bool VillageOverlayVisible = true;
        public static void ForceCheck(Map map) => Scan(map, true);
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.TryAssignPawn))]
    internal static class VillageBedAssignmentPatch
    {
        private static bool Prefix(CompAssignableToPawn __instance, Pawn pawn)
        {
            Building_Bed bed = __instance?.parent as Building_Bed;
            if (bed == null || pawn?.Faction?.IsPlayer != true || bed.Map == null) return true;
            CivilianSettlementState state = VillageConstructionServiceState(bed.Map);
            if (state?.VillageProject == null) return true;
            bool villageBed = state.Facilities?.Any(f => f?.FacilityType == SettlementFacilityType.Bed
                && f.CellIndex == bed.Map.cellIndices.CellToIndex(bed.Position)) == true;
            if (!villageBed) return true;
            Messages.Message("这张床由村庄居民使用。", MessageTypeDefOf.RejectInput, false);
            return false;
        }

        private static CivilianSettlementState VillageConstructionServiceState(Map map) => map.Tile.Valid
            ? Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)map.Tile) : null;
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.ForceAddPawn))]
    internal static class VillageBedForcedAssignmentPatch
    {
        private static bool Prefix(CompAssignableToPawn __instance, Pawn pawn)
        {
            Building_Bed bed = __instance?.parent as Building_Bed;
            if (bed == null || pawn?.Faction?.IsPlayer != true || bed.Map == null || !bed.Map.Tile.Valid) return true;
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)bed.Map.Tile);
            bool villageBed = state?.VillageProject != null && state.Facilities?.Any(f => f?.FacilityType == SettlementFacilityType.Bed
                && f.CellIndex == bed.Map.cellIndices.CellToIndex(bed.Position)) == true;
            if (!villageBed) return true;
            Messages.Message("这张床由村庄居民使用。", MessageTypeDefOf.RejectInput, false);
            return false;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetInspectString))]
    internal static class VillageBedInspectStringPatch
    {
        private static void Postfix(Thing __instance, ref string __result)
        {
            if (!(__instance is Building_Bed bed) || bed.Map == null || !bed.Map.Tile.Valid) return;
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)bed.Map.Tile);
            if (state?.VillageProject == null || state.Facilities?.Any(f => f?.FacilityType == SettlementFacilityType.Bed
                && f.CellIndex == bed.Map.cellIndices.CellToIndex(bed.Position)) != true) return;
            __result = (string.IsNullOrEmpty(__result) ? string.Empty : __result + "\n") + "村庄居民使用的床位";
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill), new Type[] { typeof(DamageInfo?), typeof(Hediff) })]
    internal static class VillageResidentDeathPreventionPatch
    {
        private static bool Prefix(Pawn __instance) => !CivilianResidentIdentity.IsSettlementResident(__instance);
    }

    [HarmonyPatch(typeof(MapParent), nameof(MapParent.ShouldRemoveMapNow))]
    internal static class VillageMapRetentionPatch
    {
        private static void Postfix(MapParent __instance, ref bool __result)
        {
            if (__instance?.HasMap != true || !__instance.Tile.Valid) return;
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)__instance.Tile);
            if (state?.VillageProject?.Enabled == true) __result = false;
        }
    }

}
