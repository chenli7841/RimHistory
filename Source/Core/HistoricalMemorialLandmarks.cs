using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalMemorialPhysicalState { Unknown, Present, Damaged, Destroyed, MapUnavailable }
    public enum HistoricalMemorialContributorRole { Builder, BurialExecutor, CeremonySpeaker, CeremonyParticipant }

    public sealed class HistoricalMemorialLandmarkNamingDef : Def
    {
        public string historicalEventId;
        public string combinedLandmarkName;
        public List<string> preferredHistoricalCharacterIds = new List<string>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (historicalEventId.NullOrEmpty() || DefDatabase<HistoricalEventDef>.GetNamedSilentFail(historicalEventId) == null)
                yield return "historicalEventId must refer to an existing HistoricalEventDef.";
            if (combinedLandmarkName.NullOrEmpty()) yield return "combinedLandmarkName is required.";
        }
    }

    public sealed class HistoricalMemorialConstructionSnapshot : IExposable
    {
        public string burialRecordId;
        public string buildingPlanDefName;
        public string buildingPlanVersion;
        public int width;
        public int height;
        public string mainSarcophagusStuffDefName;
        public string mainSarcophagusQuality;
        public int completedRequiredBuildingCount;
        public int completedRequiredTerrainCount;
        public int capturedGameTick = -1;
        public bool builderRecordsAvailable;

        public void ExposeData()
        {
            Scribe_Values.Look(ref burialRecordId, "burialRecordId");
            Scribe_Values.Look(ref buildingPlanDefName, "buildingPlanDefName");
            Scribe_Values.Look(ref buildingPlanVersion, "buildingPlanVersion");
            Scribe_Values.Look(ref width, "width"); Scribe_Values.Look(ref height, "height");
            Scribe_Values.Look(ref mainSarcophagusStuffDefName, "mainSarcophagusStuffDefName");
            Scribe_Values.Look(ref mainSarcophagusQuality, "mainSarcophagusQuality");
            Scribe_Values.Look(ref completedRequiredBuildingCount, "completedRequiredBuildingCount");
            Scribe_Values.Look(ref completedRequiredTerrainCount, "completedRequiredTerrainCount");
            Scribe_Values.Look(ref capturedGameTick, "capturedGameTick", -1);
            Scribe_Values.Look(ref builderRecordsAvailable, "builderRecordsAvailable", false);
        }
    }

    public sealed class HistoricalMemorialContributorSnapshot : IExposable
    {
        public string colonistPersistentId;
        public string nameSnapshot;
        public HistoricalMemorialContributorRole role;
        public int contributionGameTick = -1;
        public int contributionHistoricalYear;
        public string sourceRecordId;
        public string statusSnapshot = "Unknown";

        public void ExposeData()
        {
            Scribe_Values.Look(ref colonistPersistentId, "colonistPersistentId");
            Scribe_Values.Look(ref nameSnapshot, "nameSnapshot");
            Scribe_Values.Look(ref role, "role");
            Scribe_Values.Look(ref contributionGameTick, "contributionGameTick", -1);
            Scribe_Values.Look(ref contributionHistoricalYear, "contributionHistoricalYear");
            Scribe_Values.Look(ref sourceRecordId, "sourceRecordId");
            Scribe_Values.Look(ref statusSnapshot, "statusSnapshot", "Unknown");
        }
    }

    public sealed class HistoricalMemorialLandmarkRecord : IExposable
    {
        public string landmarkId;
        public int worldTileId = -1;
        public string layerDefName;
        public string locationNameSnapshot;
        public string landmarkName;
        public int createdGameTick = -1;
        public int createdHistoricalYear;
        public int dataVersion = 1;
        public List<string> burialRecordIds = new List<string>();
        public List<string> relatedHistoricalEventIds = new List<string>();
        public List<HistoricalMemorialConstructionSnapshot> constructionSnapshots = new List<HistoricalMemorialConstructionSnapshot>();
        public List<HistoricalMemorialContributorSnapshot> contributors = new List<HistoricalMemorialContributorSnapshot>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref landmarkId, "landmarkId");
            Scribe_Values.Look(ref worldTileId, "worldTileId", -1);
            Scribe_Values.Look(ref layerDefName, "layerDefName");
            Scribe_Values.Look(ref locationNameSnapshot, "locationNameSnapshot");
            Scribe_Values.Look(ref landmarkName, "landmarkName");
            Scribe_Values.Look(ref createdGameTick, "createdGameTick", -1);
            Scribe_Values.Look(ref createdHistoricalYear, "createdHistoricalYear");
            Scribe_Values.Look(ref dataVersion, "dataVersion", 1);
            Scribe_Collections.Look(ref burialRecordIds, "burialRecordIds", LookMode.Value);
            Scribe_Collections.Look(ref relatedHistoricalEventIds, "relatedHistoricalEventIds", LookMode.Value);
            Scribe_Collections.Look(ref constructionSnapshots, "constructionSnapshots", LookMode.Deep);
            Scribe_Collections.Look(ref contributors, "contributors", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                burialRecordIds = burialRecordIds ?? new List<string>();
                relatedHistoricalEventIds = relatedHistoricalEventIds ?? new List<string>();
                constructionSnapshots = constructionSnapshots ?? new List<HistoricalMemorialConstructionSnapshot>();
                contributors = contributors ?? new List<HistoricalMemorialContributorSnapshot>();
            }
        }
    }

    public sealed class HistoricalMemorialLandmarkWorldObject : WorldObject
    {
        public string landmarkId;
        public override string Label => HistoricalMemorialLandmarkService.GetLandmarkById(landmarkId)?.landmarkName ?? base.Label;
        public override string LabelShort => Label;
        public override bool HasName => !landmarkId.NullOrEmpty() || base.HasName;

        public override string GetDescription() => HistoricalMemorialLandmarkService.Describe(landmarkId);
        public override string GetInspectString() => GetDescription();

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            HistoricalMemorialLandmarkRecord record = HistoricalMemorialLandmarkService.GetLandmarkById(landmarkId);
            if (record == null) yield break;
            yield return new Command_Action
            {
                defaultLabel = "查看陵寝档案",
                defaultDesc = "查看该 Tile 的永久历史纪念记录。",
                action = () => Find.WindowStack.Add(new Dialog_MessageBox(HistoricalMemorialLandmarkService.Describe(landmarkId)))
            };
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref landmarkId, "landmarkId");
        }
    }

    public sealed class Dialog_HistoricalMemorialLandmarkPreview : Window
    {
        private const string PreviewIconPath = "World/WorldObjects/Expanding/DestroyedSettlement";
        public Dialog_HistoricalMemorialLandmarkPreview()
        {
            doCloseButton = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
        }
        public override Vector2 InitialSize => new Vector2(440f, 300f);
        public override void DoWindowContents(Rect inRect)
        {
            Widgets.DrawMenuSection(inRect);
            Widgets.Label(new Rect(16f, 12f, inRect.width - 32f, 34f), "历史纪念地标预览（调试，不写入档案）");
            Texture2D icon = ContentFinder<Texture2D>.Get(PreviewIconPath, false);
            if (icon != null) Widgets.DrawTextureFitted(new Rect(inRect.width / 2f - 42f, 58f, 84f, 84f), icon, 1f);
            Widgets.Label(new Rect(18f, 155f, inRect.width - 36f, 90f),
                "骊山纪念陵园\nTile 预览 · 周幽王纪念陵、郑桓公纪念陵\n该预览仅展示共享世界图标与示例文本，不创建 WorldObject、礼葬记录或成就。");
        }
    }

    public sealed class WorldComponent_HistoricalMemorialLandmarks : WorldComponent
    {
        public List<HistoricalMemorialLandmarkRecord> records = new List<HistoricalMemorialLandmarkRecord>();
        private int migrationVersion;
        private int lastMaintenanceTick;
        private bool presentationDirty = true;
        public static WorldComponent_HistoricalMemorialLandmarks Current => Find.World?.GetComponent<WorldComponent_HistoricalMemorialLandmarks>();

        public WorldComponent_HistoricalMemorialLandmarks(World world) : base(world) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref records, "historicalMemorialLandmarkRecords", LookMode.Deep);
            Scribe_Values.Look(ref migrationVersion, "historicalMemorialLandmarkMigrationVersion", 0);
            Scribe_Values.Look(ref lastMaintenanceTick, "historicalMemorialLandmarkMaintenanceTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                records = records?.Where(record => record != null && !record.landmarkId.NullOrEmpty()).ToList()
                    ?? new List<HistoricalMemorialLandmarkRecord>();
                presentationDirty = true;
                HistoricalMemorialLandmarkService.Normalize(this);
            }
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now - lastMaintenanceTick < 600) return;
            lastMaintenanceTick = now;
            if (migrationVersion < 1)
            {
                HistoricalMemorialLandmarkService.MigrateCompletedBurials(this);
                migrationVersion = 1;
                presentationDirty = true;
            }
            if (presentationDirty || now % 6000 < 600)
            {
                HistoricalMemorialLandmarkService.ReconcileLandmarkPresentation(this);
                presentationDirty = false;
                HistoricalMemorialLandmarkService.EvaluateAchievements();
            }
        }

        public void MarkPresentationDirty() => presentationDirty = true;
    }

    public static class HistoricalMemorialLandmarkService
    {
        private const string WorldObjectDefName = "HR_HistoricalMemorialLandmark";
        private static bool migrating;
        public static IReadOnlyList<HistoricalMemorialLandmarkRecord> AllLandmarks =>
            WorldComponent_HistoricalMemorialLandmarks.Current?.records ?? new List<HistoricalMemorialLandmarkRecord>();

        public static HistoricalMemorialLandmarkRecord GetLandmarkById(string id) =>
            AllLandmarks.FirstOrDefault(record => record.landmarkId == id);

        public static HistoricalMemorialLandmarkRecord ForTile(int tileId, string layerDefName = null) =>
            AllLandmarks.FirstOrDefault(record => record.worldTileId == tileId
                && (layerDefName.NullOrEmpty() || record.layerDefName == layerDefName));

        public static void RegisterCompletedBurial(HistoricalCeremonialBurialRecord burial,
            HistoricalMemorialConstructionSnapshot construction = null, Pawn actualBurialExecutor = null)
        {
            if (burial == null || burial.worldTileId < 0 || burial.recordId.NullOrEmpty()
                || burial.historicalCharacterId.NullOrEmpty() || burial.historicalEventId.NullOrEmpty()
                || !burial.eligibleForReward || !burial.formalBurialCompleted || burial.debugBurial) return;
            WorldComponent_HistoricalMemorialLandmarks component = WorldComponent_HistoricalMemorialLandmarks.Current;
            if (component == null) return;
            if (Find.World?.grid == null || burial.worldTileId >= Find.World.grid.TilesCount)
            {
                Log.WarningOnce("[RimHistory] Completed burial " + burial.recordId
                    + " has no valid world Tile. Its burial record remains, but no landmark was moved or created.",
                    198721121 + Math.Max(0, burial.worldTileId));
                return;
            }
            string layer = "Surface";
            HistoricalMemorialLandmarkRecord record = ForTile(burial.worldTileId, layer);
            if (record == null)
            {
                record = new HistoricalMemorialLandmarkRecord
                {
                    landmarkId = StableId(burial.worldTileId, layer), worldTileId = burial.worldTileId,
                    layerDefName = layer, locationNameSnapshot = ResolveLocationName(burial.historicalEventId),
                    createdGameTick = burial.completedGameTick,
                    createdHistoricalYear = burial.burialHistoricalYear > 0 ? burial.burialHistoricalYear : HistoricalCalendar.YearBceAt(burial.completedGameTick)
                };
                component.records.Add(record);
            }
            if (!record.burialRecordIds.Contains(burial.recordId)) record.burialRecordIds.Add(burial.recordId);
            if (!burial.historicalEventId.NullOrEmpty() && !record.relatedHistoricalEventIds.Contains(burial.historicalEventId))
                record.relatedHistoricalEventIds.Add(burial.historicalEventId);
            if (construction != null && !record.constructionSnapshots.Any(item => item?.burialRecordId == construction.burialRecordId))
                record.constructionSnapshots.Add(construction);
            if (actualBurialExecutor != null)
                AddContributor(record, actualBurialExecutor.GetUniqueLoadID(), actualBurialExecutor.LabelShortCap,
                    HistoricalMemorialContributorRole.BurialExecutor, burial.completedGameTick,
                    burial.burialHistoricalYear, burial.recordId);
            else if (!burial.burialExecutorId.NullOrEmpty())
                AddContributor(record, burial.burialExecutorId, burial.burialExecutorNameSnapshot,
                    HistoricalMemorialContributorRole.BurialExecutor, burial.completedGameTick,
                    burial.burialHistoricalYear, burial.recordId);
            UpdateName(record);
            component.MarkPresentationDirty();
            EvaluateAchievements();
        }

        public static void RegisterCompletedCeremony(HistoricalMemorialCeremonyRecord ceremony)
        {
            if (ceremony == null) return;
            foreach (HistoricalMemorialLandmarkRecord landmark in AllLandmarks.Where(item => item.burialRecordIds
                .Any(id => (ceremony.burialRecordIds ?? new List<string>()).Contains(id))))
            {
                AddContributor(landmark, ceremony.speakerPawnId, ceremony.speakerNameSnapshot,
                    HistoricalMemorialContributorRole.CeremonySpeaker, ceremony.ceremonyGameTick, ceremony.historicalYear, ceremony.recordId);
                for (int i = 0; i < Math.Min(ceremony.participantPawnIds?.Count ?? 0, ceremony.participantNameSnapshots?.Count ?? 0); i++)
                    AddContributor(landmark, ceremony.participantPawnIds[i], ceremony.participantNameSnapshots[i],
                        HistoricalMemorialContributorRole.CeremonyParticipant, ceremony.ceremonyGameTick, ceremony.historicalYear, ceremony.recordId);
            }
        }

        public static List<string> GetBurialRecordIdsByColonist(string colonistPersistentId)
        {
            List<string> result = new List<string>();
            foreach (HistoricalMemorialContributorSnapshot contribution in AllLandmarks
                .SelectMany(record => record.contributors ?? new List<HistoricalMemorialContributorSnapshot>())
                .Where(item => item.colonistPersistentId == colonistPersistentId))
            {
                if (contribution.role == HistoricalMemorialContributorRole.BurialExecutor)
                    result.Add(contribution.sourceRecordId);
                else if (contribution.role is HistoricalMemorialContributorRole.CeremonySpeaker or HistoricalMemorialContributorRole.CeremonyParticipant)
                    result.AddRange(HistoricalMemorialCeremonyService.Records.FirstOrDefault(ceremony => ceremony.recordId == contribution.sourceRecordId)
                        ?.burialRecordIds ?? new List<string>());
            }
            return result.Where(id => !id.NullOrEmpty()).Distinct().ToList();
        }

        public static List<HistoricalMemorialContributorSnapshot> ContributionsByColonist(string colonistPersistentId) => AllLandmarks
            .SelectMany(record => record.contributors ?? new List<HistoricalMemorialContributorSnapshot>())
            .Where(contributor => contributor.colonistPersistentId == colonistPersistentId)
            .OrderBy(contributor => contributor.contributionGameTick).ToList();

        public static IEnumerable<HistoricalMemorialCeremonyRecord> CeremoniesFor(HistoricalMemorialLandmarkRecord landmark) =>
            (HistoricalMemorialCeremonyService.Records ?? Array.Empty<HistoricalMemorialCeremonyRecord>())
                .Where(ceremony => ceremony != null && (ceremony.burialRecordIds ?? new List<string>()).Any(id => landmark?.burialRecordIds.Contains(id) == true));

        public static HistoricalMemorialPhysicalState PhysicalState(HistoricalMemorialLandmarkRecord record)
        {
            if (record == null) return HistoricalMemorialPhysicalState.Unknown;
            Map map = Find.Maps?.FirstOrDefault(item => item != null && !item.Disposed && item.Tile.Valid
                && (int)item.Tile == record.worldTileId
                && (record.layerDefName.NullOrEmpty() || record.layerDefName == "Surface"));
            if (map == null) return HistoricalMemorialPhysicalState.MapUnavailable;
            List<HistoricalCeremonialBurialRecord> burials = BurialsFor(record).ToList();
            if (burials.Count == 0) return HistoricalMemorialPhysicalState.Unknown;
            bool allComplete = true;
            bool foundOriginalMapPlan = false;
            foreach (HistoricalCeremonialBurialRecord burial in burials)
            {
                HistoricalBuildingPlanInstance plan = HistoricalBuildingPlanService.Get(burial.buildingPlanInstanceId);
                if (plan == null) { allComplete = false; continue; }
                if (plan.mapUniqueId != map.uniqueID) continue;
                foundOriginalMapPlan = true;
                if (!HistoricalBuildingPlanService.IsCurrentlyComplete(plan.instanceId)) allComplete = false;
            }
            if (!foundOriginalMapPlan) return HistoricalMemorialPhysicalState.Unknown;
            return allComplete ? HistoricalMemorialPhysicalState.Present : HistoricalMemorialPhysicalState.Damaged;
        }

        public static IEnumerable<HistoricalCeremonialBurialRecord> BurialsFor(HistoricalMemorialLandmarkRecord landmark) =>
            (WorldComponent_HistoricalCeremonialBurials.Current?.records ?? new List<HistoricalCeremonialBurialRecord>())
                .Where(burial => burial != null && landmark?.burialRecordIds.Contains(burial.recordId) == true);

        public static string Describe(string landmarkId)
        {
            HistoricalMemorialLandmarkRecord landmark = GetLandmarkById(landmarkId);
            if (landmark == null) return "历史纪念地标记录不可用。";
            List<HistoricalCeremonialBurialRecord> burials = BurialsFor(landmark).ToList();
            int currentYear = HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0);
            int age = landmark.createdHistoricalYear > currentYear ? landmark.createdHistoricalYear - currentYear : 0;
            string ceremonyCount = CeremoniesFor(landmark).Count().ToString();
            string location = landmark.locationNameSnapshot.NullOrEmpty() ? "历史地点未知" : landmark.locationNameSnapshot;
            string ageLine = RimHistory.RimHistoryMod.CurrentSettings?.ShowMemorialLandmarkAge == false
                ? string.Empty : "\n距陵寝正式完成约" + age + "年";
            string text = landmark.landmarkName + "\n" + location + " · Tile " + landmark.worldTileId
                + "\n关联历史事件：" + (landmark.relatedHistoricalEventIds.Count == 0 ? "未记录"
                    : string.Join("、", landmark.relatedHistoricalEventIds.Select(EventLabel)))
                + "\n礼葬人物：" + burials.Count + "　纪念仪式：" + ceremonyCount
                + "\n正式礼葬年份：公元前" + landmark.createdHistoricalYear + "年" + ageLine
                + "\n实际地图状态：" + PhysicalStateLabel(PhysicalState(landmark));
            foreach (HistoricalCeremonialBurialRecord burial in burials)
            {
                HistoricalMemorialCeremonyRecord[] linked = CeremoniesFor(landmark)
                    .Where(ceremony => ceremony.burialRecordIds.Contains(burial.recordId)).ToArray();
                text += "\n\n" + burial.historicalCharacterNameSnapshot + "纪念陵"
                    + "\n历史身份：" + (burial.historicalTitleSnapshot.NullOrEmpty() ? "未记录" : burial.historicalTitleSnapshot)
                    + "　历史国家：" + HistoricalStateLabel(burial.historicalCountrySnapshot.NullOrEmpty()
                        ? burial.originalHistoricalStateId : burial.historicalCountrySnapshot)
                    + "　死亡年份：公元前" + (burial.historicalDeathYear > 0 ? burial.historicalDeathYear : burial.historicalYear) + "年"
                    + "\n礼葬完成：公元前" + (burial.burialHistoricalYear > 0 ? burial.burialHistoricalYear : landmark.createdHistoricalYear) + "年"
                    + "　等级：" + burial.burialRank
                    + "\n图纸：" + (burial.buildingPlanDefName.NullOrEmpty() ? "未知" : burial.buildingPlanDefName)
                    + "　石棺：" + (burial.mainSarcophagusStuff.NullOrEmpty() ? "材料未知" : burial.mainSarcophagusStuff)
                    + " / " + (burial.mainSarcophagusQuality.NullOrEmpty() ? "品质未知" : burial.mainSarcophagusQuality)
                    + "\n实际安葬者：" + (burial.burialExecutorNameSnapshot.NullOrEmpty() ? "历史记录未保存" : burial.burialExecutorNameSnapshot)
                    + "\n建造者：历史记录未保存";
                foreach (HistoricalMemorialCeremonyRecord ceremony in linked)
                    text += "\n纪念仪式：" + (DefDatabase<HistoricalMemorialCeremonyDef>.GetNamedSilentFail(ceremony.ceremonyDefName)?.ceremonyTitle ?? ceremony.ceremonyDefName)
                        + " · " + HistoricalCalendar.FormatDateTime(ceremony.ceremonyGameTick) + " · 主持人 " + ceremony.speakerNameSnapshot
                        + " · 参与者 " + string.Join("、", ceremony.participantNameSnapshots)
                        + "\n悼词：" + (ceremony.eulogyTextSnapshot ?? "未保存");
            }
            return text;
        }

        public static string PhysicalStateLabel(HistoricalMemorialPhysicalState state) => state switch
        {
            HistoricalMemorialPhysicalState.Present => "已确认存在",
            HistoricalMemorialPhysicalState.Damaged => "存在缺失或损坏",
            HistoricalMemorialPhysicalState.Destroyed => "已确认毁坏",
            HistoricalMemorialPhysicalState.MapUnavailable => "地图当前不可用，无法检查",
            _ => "未知"
        };

        public static string HistoricalStateLabel(string stateId)
        {
            if (stateId.NullOrEmpty()) return "未知";
            return DefDatabase<FactionDef>.GetNamedSilentFail(stateId)?.LabelCap ?? stateId;
        }

        public static string EventLabel(string eventId) =>
            DefDatabase<HistoricalEventDef>.GetNamedSilentFail(eventId)?.label ?? eventId ?? "未知历史事件";

        public static void MigrateCompletedBurials(WorldComponent_HistoricalMemorialLandmarks component)
        {
            migrating = true;
            try
            {
                foreach (HistoricalCeremonialBurialRecord burial in WorldComponent_HistoricalCeremonialBurials.Current?.records
                    ?? new List<HistoricalCeremonialBurialRecord>())
                {
                    HistoricalCeremonialBurialTask task = HistoricalCeremonialBurialService.FindTask(burial.recordId);
                    burial.debugBurial = task?.debugTask == true;
                    burial.formalBurialCompleted = true;
                    if (burial.burialHistoricalYear <= 0) burial.burialHistoricalYear = HistoricalCalendar.YearBceAt(burial.completedGameTick);
                    RegisterCompletedBurial(burial, SnapshotForCompletedBurial(burial));
                }
                foreach (HistoricalMemorialCeremonyRecord ceremony in HistoricalMemorialCeremonyService.Records)
                    RegisterCompletedCeremony(ceremony);
                EvaluateAchievements(true);
            }
            finally { migrating = false; }
            Log.Message("[RimHistory] Migrated completed ceremonial burials into permanent memorial landmark records.");
        }

        public static void ReconcileLandmarkPresentation(WorldComponent_HistoricalMemorialLandmarks component)
        {
            if (component == null || component.world?.worldObjects == null) return;
            bool show = RimHistory.RimHistoryMod.CurrentSettings?.ShowHistoricalMemorialLandmarks != false;
            foreach (HistoricalMemorialLandmarkRecord record in component.records)
            {
                NormalizeRecord(record);
                UpdateName(record);
                HistoricalMemorialLandmarkWorldObject[] existing = component.world.worldObjects.AllWorldObjects
                    .OfType<HistoricalMemorialLandmarkWorldObject>().Where(item => item.landmarkId == record.landmarkId).ToArray();
                foreach (HistoricalMemorialLandmarkWorldObject duplicate in existing.Skip(1)) duplicate.Destroy();
                if (!show || !ValidTile(component.world, record))
                {
                    foreach (HistoricalMemorialLandmarkWorldObject marker in existing) marker.Destroy();
                    continue;
                }
                HistoricalMemorialLandmarkWorldObject obj = existing.FirstOrDefault();
                if (obj == null)
                {
                    WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail(WorldObjectDefName);
                    if (def == null) { Log.ErrorOnce("[RimHistory] Missing WorldObjectDef " + WorldObjectDefName + ".", 198721120); continue; }
                    obj = (HistoricalMemorialLandmarkWorldObject)WorldObjectMaker.MakeWorldObject(def);
                    obj.landmarkId = record.landmarkId;
                    component.world.worldObjects.Add(obj);
                }
                obj.Tile = new PlanetTile(record.worldTileId, ResolveLayer(component.world, record.layerDefName));
            }
        }

        public static void Normalize(WorldComponent_HistoricalMemorialLandmarks component)
        {
            if (component == null) return;
            component.records = component.records.Where(record => record != null && !record.landmarkId.NullOrEmpty())
                .GroupBy(record => record.landmarkId).Select(group => Merge(group.ToList())).ToList();
            foreach (HistoricalMemorialLandmarkRecord record in component.records) NormalizeRecord(record);
            foreach (IGrouping<string, HistoricalMemorialLandmarkRecord> group in component.records
                .GroupBy(record => TileKey(record.worldTileId, record.layerDefName)).ToList())
                if (group.Count() > 1)
                {
                    HistoricalMemorialLandmarkRecord keeper = group.OrderBy(record => record.createdGameTick).First();
                    foreach (HistoricalMemorialLandmarkRecord duplicate in group.Where(record => record != keeper).ToArray())
                    {
                        keeper.burialRecordIds = keeper.burialRecordIds.Concat(duplicate.burialRecordIds).Distinct().ToList();
                        keeper.relatedHistoricalEventIds = keeper.relatedHistoricalEventIds.Concat(duplicate.relatedHistoricalEventIds).Distinct().ToList();
                        keeper.constructionSnapshots.AddRange(duplicate.constructionSnapshots);
                        keeper.contributors.AddRange(duplicate.contributors);
                        component.records.Remove(duplicate);
                    }
                    UpdateName(keeper);
                }
        }

        public static void EvaluateAchievements(bool silent = false)
        {
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableLongTermMemorialAchievements == false) return;
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (legacy == null) return;
            silent |= migrating;
            List<HistoricalCeremonialBurialRecord> burials = WorldComponent_HistoricalCeremonialBurials.Current?.records
                ?.Where(record => record != null && record.eligibleForReward && record.formalBurialCompleted).ToList()
                ?? new List<HistoricalCeremonialBurialRecord>();
            int nowYear = HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0);
            int[] years = burials.Select(record => record.burialHistoricalYear).Where(year => year > 0).ToArray();
            int countries = burials.Select(record => record.historicalCountrySnapshot.NullOrEmpty()
                ? record.originalHistoricalStateId : record.historicalCountrySnapshot).Where(id => !id.NullOrEmpty()).Distinct().Count();
            foreach (HumanitarianAchievementDef achievement in DefDatabase<HumanitarianAchievementDef>.AllDefsListForReading
                .Where(def => def.category == "HistoricalMemorial" && def.condition != null))
            {
                int required = Math.Max(1, achievement.condition.requiredValue);
                bool met = achievement.condition.type switch
                {
                    "HistoricalMemorialLandmark" => AllLandmarks.Count >= required,
                    "HistoricalMemorialCountries" => countries >= required,
                    "HistoricalMemorialAge" => burials.Any(record => record.burialHistoricalYear > 0
                        && record.burialHistoricalYear - nowYear >= required),
                    "HistoricalMemorialYearSpan" => years.Length >= 10 && years.Max() - years.Min() >= required,
                    _ => false
                };
                if (met) Unlock(legacy, achievement.defName, "historical-memorial:" + achievement.defName,
                    burials.Select(record => record.historicalEventId).FirstOrDefault(id => !id.NullOrEmpty()), silent);
            }
        }

        public static string InspectReport(HistoricalMemorialLandmarkRecord record)
        {
            if (record == null) return "无纪念地标记录。";
            return "地标ID：" + record.landmarkId + "\nTile：" + record.worldTileId + " / " + record.layerDefName
                + "\n名称：" + record.landmarkName + "\n礼葬记录：" + string.Join(",", record.burialRecordIds)
                + "\n历史事件：" + string.Join(",", record.relatedHistoricalEventIds)
                + "\n贡献者快照：" + (record.contributors?.Count ?? 0)
                + "\n显示对象：" + (Find.World?.worldObjects?.AllWorldObjects.OfType<HistoricalMemorialLandmarkWorldObject>().Any(item => item.landmarkId == record.landmarkId) == true)
                + "\n实际地图状态：" + PhysicalStateLabel(PhysicalState(record));
        }

        private static void Unlock(WorldComponent_HumanitarianLegacy legacy, string defName, string source, string eventId, bool silent) =>
            legacy.UnlockCeremonialAchievement(defName, source, eventId, HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0), silent);

        public static string ContributorCurrentStatus(string colonistPersistentId) =>
            WorldComponent_HumanitarianLegacy.Current?.GetMedicalCareer(colonistPersistentId)?.status.ToString() ?? "Unknown";

        public static HistoricalMemorialConstructionSnapshot SnapshotForCompletedBurial(HistoricalCeremonialBurialRecord burial)
        {
            HistoricalBuildingPlanDef def = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(burial?.buildingPlanDefName);
            HistoricalBuildingPlanInstance plan = HistoricalBuildingPlanService.Get(burial?.buildingPlanInstanceId);
            HistoricalBuildingPlanProgress progress = HistoricalBuildingPlanService.GetProgress(burial?.buildingPlanInstanceId);
            return burial == null ? null : new HistoricalMemorialConstructionSnapshot
            {
                burialRecordId = burial.recordId, buildingPlanDefName = burial.buildingPlanDefName,
                buildingPlanVersion = plan?.planVersion ?? string.Empty, width = def?.width ?? 0, height = def?.height ?? 0,
                mainSarcophagusStuffDefName = burial.mainSarcophagusStuffDefName ?? burial.mainSarcophagusStuff, mainSarcophagusQuality = burial.mainSarcophagusQuality,
                completedRequiredBuildingCount = plan?.layout?.Count(entry => entry.required && !entry.thingDefName.NullOrEmpty()) ?? 0,
                completedRequiredTerrainCount = plan?.layout?.Count(entry => entry.required && !entry.terrainDefName.NullOrEmpty()) ?? 0,
                capturedGameTick = burial.completedGameTick, builderRecordsAvailable = false
            };
        }

        private static void AddContributor(HistoricalMemorialLandmarkRecord landmark, string id, string name,
            HistoricalMemorialContributorRole role, int tick, int year, string sourceId)
        {
            if (landmark == null || id.NullOrEmpty()) return;
            if (landmark.contributors.Any(item => item.colonistPersistentId == id && item.role == role && item.sourceRecordId == sourceId)) return;
            landmark.contributors.Add(new HistoricalMemorialContributorSnapshot
            {
                colonistPersistentId = id, nameSnapshot = name, role = role, contributionGameTick = tick,
                contributionHistoricalYear = year, sourceRecordId = sourceId,
                statusSnapshot = WorldComponent_HumanitarianLegacy.Current?.GetMedicalCareer(id)?.status.ToString() ?? "Unknown"
            });
        }

        private static void UpdateName(HistoricalMemorialLandmarkRecord record)
        {
            List<HistoricalCeremonialBurialRecord> burials = BurialsFor(record).ToList();
            if (burials.Count == 0) return;
            HistoricalMemorialLandmarkNamingDef naming = DefDatabase<HistoricalMemorialLandmarkNamingDef>.AllDefsListForReading
                .FirstOrDefault(def => burials.Any(burial => burial.historicalEventId == def.historicalEventId)
                    && (def.preferredHistoricalCharacterIds == null || def.preferredHistoricalCharacterIds.Count == 0
                        || burials.Any(burial => def.preferredHistoricalCharacterIds.Contains(burial.historicalCharacterId))));
            if (burials.Count > 1 && naming != null && !naming.combinedLandmarkName.NullOrEmpty()) record.landmarkName = naming.combinedLandmarkName;
            else if (burials.Count > 1) record.landmarkName = (record.locationNameSnapshot.NullOrEmpty() ? "历史" : record.locationNameSnapshot) + "纪念陵园";
            else record.landmarkName = (burials[0].historicalCharacterNameSnapshot ?? "历史人物") + "纪念陵";
        }

        private static string ResolveLocationName(string eventId)
        {
            HistoricalEventDef def = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(eventId);
            if (def == null) return null;
            string configured = DefDatabase<EasternZhouWorldMapSettingsDef>.AllDefsListForReading
                .SelectMany(settings => settings.locations ?? new List<EasternZhouMapLocation>())
                .FirstOrDefault(location => location?.defName == def.locationId)?.label;
            return configured.NullOrEmpty() ? def.locationId : configured;
        }

        private static HistoricalMemorialLandmarkRecord Merge(List<HistoricalMemorialLandmarkRecord> group)
        {
            HistoricalMemorialLandmarkRecord keeper = group.OrderBy(record => record.createdGameTick).First();
            foreach (HistoricalMemorialLandmarkRecord extra in group.Where(record => record != keeper))
            {
                keeper.burialRecordIds = keeper.burialRecordIds.Concat(extra.burialRecordIds).Distinct().ToList();
                keeper.relatedHistoricalEventIds = keeper.relatedHistoricalEventIds.Concat(extra.relatedHistoricalEventIds).Distinct().ToList();
                keeper.constructionSnapshots.AddRange(extra.constructionSnapshots);
                keeper.contributors.AddRange(extra.contributors);
            }
            NormalizeRecord(keeper);
            return keeper;
        }

        private static void NormalizeRecord(HistoricalMemorialLandmarkRecord record)
        {
            record.burialRecordIds = (record.burialRecordIds ?? new List<string>()).Where(id => !id.NullOrEmpty()).Distinct().ToList();
            record.relatedHistoricalEventIds = (record.relatedHistoricalEventIds ?? new List<string>()).Where(id => !id.NullOrEmpty()).Distinct().ToList();
            record.contributors = (record.contributors ?? new List<HistoricalMemorialContributorSnapshot>()).Where(item => item != null && !item.colonistPersistentId.NullOrEmpty())
                .GroupBy(item => item.colonistPersistentId + ":" + item.role + ":" + item.sourceRecordId).Select(group => group.First()).ToList();
        }

        public static List<string> ValidateArchives()
        {
            List<string> issues = new List<string>();
            foreach (IGrouping<string, HistoricalMemorialLandmarkRecord> group in AllLandmarks.GroupBy(record => record.landmarkId))
                if (group.Count() > 1) issues.Add("重复地标身份 " + group.Key);
            foreach (IGrouping<string, HistoricalMemorialLandmarkRecord> group in AllLandmarks.GroupBy(record => TileKey(record.worldTileId, record.layerDefName)))
                if (group.Count() > 1) issues.Add("同一 Tile 有多个本系统地标 " + group.Key);
            foreach (HistoricalMemorialLandmarkRecord record in AllLandmarks)
            {
                if (!ValidTile(Find.World, record)) issues.Add("地标位置无效，档案仍保留 " + record.landmarkId);
                foreach (string id in record.burialRecordIds)
                    if (!BurialsFor(record).Any(burial => burial.recordId == id)) issues.Add("礼葬关联缺失 " + id);
                int markers = Find.World?.worldObjects?.AllWorldObjects.OfType<HistoricalMemorialLandmarkWorldObject>()
                    .Count(item => item.landmarkId == record.landmarkId) ?? 0;
                if (markers != 1 && RimHistory.RimHistoryMod.CurrentSettings?.ShowHistoricalMemorialLandmarks != false && ValidTile(Find.World, record))
                    issues.Add("地图显示对象缺失或重复 " + record.landmarkId);
                if (record.constructionSnapshots.Any(snapshot => snapshot?.builderRecordsAvailable == true)
                    && !record.contributors.Any(contributor => contributor.role == HistoricalMemorialContributorRole.Builder))
                    issues.Add("施工贡献快照不一致 " + record.landmarkId);
            }
            foreach (HistoricalMemorialCeremonyRecord ceremony in HistoricalMemorialCeremonyService.Records)
                foreach (string burialId in ceremony.burialRecordIds ?? new List<string>())
                    if (!(WorldComponent_HistoricalCeremonialBurials.Current?.records ?? new List<HistoricalCeremonialBurialRecord>())
                        .Any(burial => burial.recordId == burialId)) issues.Add("仪式关联的礼葬记录缺失 " + burialId);
            return issues;
        }

        [DebugAction("HRS", "Inspect memorial landmarks")]
        private static void InspectMemorialLandmarks()
        {
            foreach (HistoricalMemorialLandmarkRecord record in AllLandmarks) Log.Message("[RimHistory] " + InspectReport(record));
            if (AllLandmarks.Count == 0) Log.Message("[RimHistory] No memorial landmark records exist.");
        }

        [DebugAction("HRS", "Validate memorial archives")]
        private static void ValidateMemorialArchives()
        {
            List<string> issues = ValidateArchives();
            if (issues.Count == 0) Log.Message("[RimHistory] Memorial archive validation passed.");
            else foreach (string issue in issues) Log.Warning("[RimHistory] Memorial archive validation: " + issue);
        }

        [DebugAction("HRS", "Preview memorial landmark (no save)")]
        private static void PreviewMemorialLandmark() => Find.WindowStack.Add(new Dialog_HistoricalMemorialLandmarkPreview());

        private static string StableId(int tileId, string layer) => "HistoricalMemorialLandmark:" + (layer.NullOrEmpty() ? "Surface" : layer) + ":" + tileId;
        private static string TileKey(int tileId, string layer) => (layer ?? "Surface") + ":" + tileId;
        private static bool ValidTile(World world, HistoricalMemorialLandmarkRecord record) => world?.grid != null && record.worldTileId >= 0
            && record.worldTileId < world.grid.TilesCount && ResolveLayer(world, record.layerDefName) != null;
        private static PlanetLayer ResolveLayer(World world, string layerDefName) => world?.grid?.Surface;
    }
}
