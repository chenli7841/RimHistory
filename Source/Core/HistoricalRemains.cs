using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalRemainsMilestone : IExposable
    {
        public string key;
        public int tick = -1;
        public bool discoveryTime;

        public void ExposeData()
        {
            Scribe_Values.Look(ref key, "key");
            Scribe_Values.Look(ref tick, "tick", -1);
            Scribe_Values.Look(ref discoveryTime, "discoveryTime", false);
        }
    }

    public enum HistoricalRemainsState
    {
        AtEventSite,
        InPlayerTransfer,
        AtPlayerBase,
        Buried,
        Elsewhere,
        Unresolved,
        Destroyed
    }

    public sealed class HistoricalRemainsRecord : IExposable
    {
        public string identityKey;
        public string historicalPersonDefId;
        public string sourceEventId;
        public string sourceEventInstanceId;
        public string displayNameSnapshot;
        public Pawn pawnReference;
        public Corpse corpseReference;
        public string corpseLoadId;
        public HistoricalRemainsState trackingState = HistoricalRemainsState.Unresolved;
        public bool transferProtectionGranted;
        public int transferProtectionGrantedTick = -1;
        public int firstBaseArrivalTick = -1;
        public int baseArrivalDiscoveredTick = -1;
        public int firstBurialTick = -1;
        public int burialDiscoveredTick = -1;
        public Building_Sarcophagus currentSarcophagusReference;
        public Map currentBurialMapReference;
        public int currentBurialTile = -1;
        public int lastKnownTile = -1;
        public string lastKnownLocation;
        public int destroyedTick = -1;
        public string destructionReason;
        public bool cleanupDelayNotified;
        public bool cleanupWarningNotified;
        public int schemaVersion = 1;
        public List<HistoricalRemainsMilestone> milestones = new List<HistoricalRemainsMilestone>();
        public List<string> grantedRewardKeys = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref identityKey, "identityKey");
            Scribe_Values.Look(ref historicalPersonDefId, "historicalPersonDefId");
            Scribe_Values.Look(ref sourceEventId, "sourceEventId");
            Scribe_Values.Look(ref sourceEventInstanceId, "sourceEventInstanceId");
            Scribe_Values.Look(ref displayNameSnapshot, "displayNameSnapshot");
            Scribe_References.Look(ref pawnReference, "pawnReference");
            Scribe_References.Look(ref corpseReference, "corpseReference");
            Scribe_Values.Look(ref corpseLoadId, "corpseLoadId");
            Scribe_Values.Look(ref trackingState, "trackingState", HistoricalRemainsState.Unresolved);
            Scribe_Values.Look(ref transferProtectionGranted, "transferProtectionGranted", false);
            Scribe_Values.Look(ref transferProtectionGrantedTick, "transferProtectionGrantedTick", -1);
            Scribe_Values.Look(ref firstBaseArrivalTick, "firstBaseArrivalTick", -1);
            Scribe_Values.Look(ref baseArrivalDiscoveredTick, "baseArrivalDiscoveredTick", -1);
            Scribe_Values.Look(ref firstBurialTick, "firstBurialTick", -1);
            Scribe_Values.Look(ref burialDiscoveredTick, "burialDiscoveredTick", -1);
            Scribe_References.Look(ref currentSarcophagusReference, "currentSarcophagusReference");
            Scribe_References.Look(ref currentBurialMapReference, "currentBurialMapReference");
            Scribe_Values.Look(ref currentBurialTile, "currentBurialTile", -1);
            Scribe_Values.Look(ref lastKnownTile, "lastKnownTile", -1);
            Scribe_Values.Look(ref lastKnownLocation, "lastKnownLocation");
            Scribe_Values.Look(ref destroyedTick, "destroyedTick", -1);
            Scribe_Values.Look(ref destructionReason, "destructionReason");
            Scribe_Values.Look(ref cleanupDelayNotified, "cleanupDelayNotified", false);
            Scribe_Values.Look(ref cleanupWarningNotified, "cleanupWarningNotified", false);
            Scribe_Values.Look(ref schemaVersion, "schemaVersion", 1);
            Scribe_Collections.Look(ref milestones, "milestones", LookMode.Deep);
            Scribe_Collections.Look(ref grantedRewardKeys, "grantedRewardKeys", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                milestones = (milestones ?? new List<HistoricalRemainsMilestone>())
                    .Where(milestone => milestone != null && !milestone.key.NullOrEmpty())
                    .GroupBy(milestone => milestone.key).Select(group => group.First()).ToList();
                grantedRewardKeys = grantedRewardKeys ?? new List<string>();
                schemaVersion = Math.Max(1, schemaVersion);
            }
        }
    }

    public sealed class WorldComponent_HistoricalRemainsRegistry : WorldComponent
    {
        private const int ScanIntervalTicks = 300;
        public List<HistoricalRemainsRecord> records = new List<HistoricalRemainsRecord>();
        private int lastScanTick = -1;

        public static WorldComponent_HistoricalRemainsRegistry Current => Find.World?.GetComponent<WorldComponent_HistoricalRemainsRegistry>();

        public WorldComponent_HistoricalRemainsRegistry(World world) : base(world) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref records, "historicalRemainsRecords", LookMode.Deep);
            Scribe_Values.Look(ref lastScanTick, "historicalRemainsLastScanTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                records = (records ?? new List<HistoricalRemainsRecord>())
                    .Where(record => record != null && !record.identityKey.NullOrEmpty())
                    .GroupBy(record => record.identityKey).Select(group => group.First()).ToList();
            }
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager?.TicksAbs ?? 0;
            if (lastScanTick >= 0 && now - lastScanTick < ScanIntervalTicks) return;
            lastScanTick = now;
            HistoricalRemainsTracker.Tick(this, now);
        }

        public HistoricalRemainsRecord Get(string identityKey) => records.FirstOrDefault(record => record?.identityKey == identityKey);

        public HistoricalRemainsRecord ForInstance(HistoricalEventInstance instance, string historicalPersonDefId) => records.FirstOrDefault(record =>
            record?.sourceEventInstanceId == HistoricalRemainsTracker.InstanceKey(instance)
                && record.historicalPersonDefId == historicalPersonDefId);

        public bool TryGrantMilestone(string identityKey, string milestoneKey)
        {
            HistoricalRemainsRecord record = Get(identityKey);
            if (record == null || milestoneKey.NullOrEmpty() || record.milestones.Any(milestone => milestone?.key == milestoneKey)) return false;
            record.milestones.Add(new HistoricalRemainsMilestone { key = milestoneKey, tick = Find.TickManager?.TicksAbs ?? -1 });
            return true;
        }

        public bool TryGrantReward(string identityKey, string rewardKey)
        {
            HistoricalRemainsRecord record = Get(identityKey);
            if (record == null || rewardKey.NullOrEmpty() || record.grantedRewardKeys.Contains(rewardKey)) return false;
            record.grantedRewardKeys.Add(rewardKey);
            return true;
        }
    }

    public static class HistoricalRemainsTracker
    {
        private const string RecoveredMilestone = "RemainsRecovered";
        private const string BaseArrivalMilestone = "ArrivedAtPlayerBase";
        private const string FirstSarcophagusMilestone = "FirstSarcophagusBurial";

        public static void NotifyHistoricalDeath(Pawn pawn)
        {
            if (pawn == null || !pawn.Dead) return;
            HistoricalBattleParticipantRecord participant = HistoricalReliefUtility.ParticipantFor(pawn);
            if (participant == null) return;
            if (!participant.allowRemainsRecovery)
                participant.allowRemainsRecovery = DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                    .Any(item => item.uniqueId == participant.historicalCharacterId && item.allowRemainsRecovery);
            if (!participant.allowRemainsRecovery) return;
            HistoricalEventInstance instance = FindInstance(participant);
            Register(instance, participant, pawn.Corpse);
        }

        public static void NotifyPlayerStartedCarrying(Corpse corpse, Pawn carrier)
        {
            if (corpse == null || carrier?.Faction?.IsPlayer != true || !carrier.IsColonist) return;
            HistoricalRemainsRecord record = FindRecord(corpse);
            if (record == null) return;
            GrantTransferProtection(record);
            record.trackingState = HistoricalRemainsState.InPlayerTransfer;
            record.lastKnownLocation = "殖民者搬运中";
            record.lastKnownTile = carrier.Map?.Tile.Valid == true ? (int)carrier.Map.Tile : -1;
        }

        public static void NotifyContainerFilled(Building_CorpseCasket container, Pawn hauler, Thing thing)
        {
            if (!(thing is Corpse corpse) || container == null || container.Corpse != corpse
                || hauler?.Faction?.IsPlayer != true || !hauler.IsColonist) return;
            HistoricalRemainsRecord record = FindRecord(corpse);
            if (record == null) return;
            GrantTransferProtection(record);
            Refresh(record, Find.TickManager?.TicksAbs ?? 0, true, true);
        }

        public static bool ShouldPreserveThing(Thing thing)
        {
            if (thing == null || thing.Destroyed) return false;
            if (thing is Corpse corpse) return FindRecord(corpse)?.transferProtectionGranted == true;
            if (thing is Pawn pawn && pawn.Corpse != null)
                return FindRecord(pawn.Corpse)?.transferProtectionGranted == true;
            HashSet<IThingHolder> visited = new HashSet<IThingHolder>();
            Stack<IThingHolder> pending = new Stack<IThingHolder>();
            if (thing is IThingHolder root) pending.Push(root);
            while (pending.Count > 0)
            {
                IThingHolder holder = pending.Pop();
                if (holder == null || !visited.Add(holder)) continue;
                ThingOwner held = holder.GetDirectlyHeldThings();
                if (held != null)
                {
                    foreach (Thing child in held)
                    {
                        if (child is Corpse heldCorpse && FindRecord(heldCorpse)?.transferProtectionGranted == true) return true;
                        if (child is Pawn heldPawn && heldPawn.Corpse != null
                            && FindRecord(heldPawn.Corpse)?.transferProtectionGranted == true) return true;
                        if (child is IThingHolder childHolder && !visited.Contains(childHolder)) pending.Push(childHolder);
                    }
                }
                List<IThingHolder> children = new List<IThingHolder>();
                holder.GetChildHolders(children);
                foreach (IThingHolder child in children)
                    if (child != null && !visited.Contains(child)) pending.Push(child);
            }
            return false;
        }

        public static bool ShouldRetainEventMap(int tileId)
        {
            WorldComponent_HistoricalRemainsRegistry registry = WorldComponent_HistoricalRemainsRegistry.Current;
            if (registry == null) return false;
            bool retain = false;
            foreach (HistoricalRemainsRecord record in registry.records.Where(item => item != null))
            {
                if (FindSourceTile(record) != tileId) continue;
                Refresh(record, Find.TickManager?.TicksAbs ?? 0, false);
                Corpse corpse = ResolveCorpse(record);
                if (corpse == null || corpse.Destroyed || !IsHeldOnTile(corpse, tileId)) continue;
                if (!ShouldPreserveThing(corpse))
                {
                    if (!record.cleanupWarningNotified)
                    {
                        record.cleanupWarningNotified = true;
                        Messages.Message("历史人物遗体仍留在事件地图上，事件清理将按原规则处理。若要保留，请先由殖民者实际收殓并运离该地图。",
                            MessageTypeDefOf.NeutralEvent, false);
                    }
                    continue;
                }
                retain = true;
                if (!record.cleanupDelayNotified)
                {
                    record.cleanupDelayNotified = true;
                    Messages.Message("历史人物遗体仍依赖事件地图上的搬运者或运输容器，地图清理已延后。请先将遗体运离该地图。",
                        MessageTypeDefOf.NeutralEvent, false);
                    Log.Message("[RimHistory] Delayed event map removal on Tile " + tileId
                        + " because protected historical remains are still held on that map.");
                }
            }
            return retain;
        }

        public static string Describe(HistoricalRemainsRecord record)
        {
            if (record == null) return "遗体记录：尚未登记";
            string burial = record.firstBurialTick >= 0
                ? "首次石棺安葬：" + HistoricalCalendar.FormatDateTime(record.firstBurialTick)
                : record.burialDiscoveredTick >= 0
                    ? "石棺安葬已确认，发现时间：" + HistoricalCalendar.FormatDateTime(record.burialDiscoveredTick)
                    : "尚无石棺安葬记录";
            string arrival = record.firstBaseArrivalTick >= 0
                ? "首次抵达基地：" + HistoricalCalendar.FormatDateTime(record.firstBaseArrivalTick)
                : record.baseArrivalDiscoveredTick >= 0
                    ? "基地位置发现时间：" + HistoricalCalendar.FormatDateTime(record.baseArrivalDiscoveredTick)
                    : null;
            string tile = record.lastKnownTile >= 0 ? "　Tile " + record.lastKnownTile : string.Empty;
            return "遗体状态：" + StateLabel(record.trackingState)
                + "　事件清理保护：" + (record.transferProtectionGranted ? "已取得" : "未取得")
                + (!arrival.NullOrEmpty() ? "　" + arrival : string.Empty)
                + "　" + burial
                + (record.currentSarcophagusReference != null && !record.currentSarcophagusReference.Destroyed
                    ? "　当前石棺：" + record.currentSarcophagusReference.LabelCap : string.Empty)
                + (!record.lastKnownLocation.NullOrEmpty() ? "　位置：" + record.lastKnownLocation : string.Empty)
                + tile;
        }

        public static string StateLabel(HistoricalRemainsState state) => state switch
        {
            HistoricalRemainsState.AtEventSite => "事件现场",
            HistoricalRemainsState.InPlayerTransfer => "玩家运输中",
            HistoricalRemainsState.AtPlayerBase => "玩家基地",
            HistoricalRemainsState.Buried => "石棺安葬",
            HistoricalRemainsState.Elsewhere => "其他位置",
            HistoricalRemainsState.Destroyed => "遗体已毁失",
            _ => "位置待确认"
        };

        internal static void Tick(WorldComponent_HistoricalRemainsRegistry registry, int now)
        {
            HistoricalEventManager manager = HistoricalEventManager.Current;
            foreach (HistoricalEventInstance instance in manager?.AllInstances ?? new List<HistoricalEventInstance>())
            foreach (HistoricalBattleParticipantRecord participant in instance?.historicalBattleParticipants
                ?? new List<HistoricalBattleParticipantRecord>())
            {
                if (participant == null || participant.pawn?.Dead != true) continue;
                if (!participant.allowRemainsRecovery)
                {
                    HistoricalCharacterDef characterDef = DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                        .FirstOrDefault(item => item.uniqueId == participant.historicalCharacterId);
                    participant.allowRemainsRecovery = characterDef?.allowRemainsRecovery == true;
                }
                if (!participant.allowRemainsRecovery) continue;
                if (registry.ForInstance(instance, participant.historicalCharacterId) == null)
                    Register(instance, participant, participant.pawn.Corpse);
            }

            foreach (HistoricalRemainsRecord record in registry.records.ToList())
                Refresh(record, now, true);
        }

        private static HistoricalRemainsRecord Register(HistoricalEventInstance instance,
            HistoricalBattleParticipantRecord participant, Corpse corpse)
        {
            if (instance == null || participant?.allowRemainsRecovery != true || participant.historicalCharacterId.NullOrEmpty()) return null;
            WorldComponent_HistoricalRemainsRegistry registry = WorldComponent_HistoricalRemainsRegistry.Current;
            if (registry == null) return null;
            string instanceKey = InstanceKey(instance);
            string key = instanceKey + ":" + participant.historicalCharacterId;
            HistoricalRemainsRecord record = registry.Get(key);
            if (record == null)
            {
                record = new HistoricalRemainsRecord
                {
                    identityKey = key,
                    historicalPersonDefId = participant.historicalCharacterId,
                    sourceEventId = instance.eventId,
                    sourceEventInstanceId = instanceKey,
                    displayNameSnapshot = participant.historicalDisplayName.NullOrEmpty()
                        ? participant.pawn?.LabelShortCap : participant.historicalDisplayName,
                    pawnReference = participant.pawn,
                    corpseReference = corpse,
                    corpseLoadId = corpse?.GetUniqueLoadID(),
                    trackingState = HistoricalRemainsState.AtEventSite,
                    lastKnownTile = instance.targetTileId,
                    lastKnownLocation = "历史事件现场"
                };
                registry.records.Add(record);
                Log.Message("[RimHistory] Registered recoverable remains for " + record.displayNameSnapshot
                    + " (" + participant.historicalCharacterId + ") from " + instance.eventId + ".");
            }
            else if (record.corpseReference == null && corpse != null)
            {
                record.corpseReference = corpse;
                record.corpseLoadId = corpse.GetUniqueLoadID();
            }
            return record;
        }

        private static void Refresh(HistoricalRemainsRecord record, int now, bool notify, bool burialObservedNow = false)
        {
            if (record == null || record.trackingState == HistoricalRemainsState.Destroyed) return;
            Corpse corpse = ResolveCorpse(record);
            if (corpse == null)
            {
                if (record.corpseReference?.Destroyed == true || FindParticipant(record)?.burialCorpseDestroyed == true)
                {
                    MarkDestroyed(record, now, "遗体实体已明确销毁");
                    return;
                }
                record.trackingState = HistoricalRemainsState.Unresolved;
                return;
            }
            record.corpseReference = corpse;
            record.corpseLoadId = corpse.GetUniqueLoadID();
            if (corpse.Destroyed) { MarkDestroyed(record, now, "遗体已销毁"); return; }

            Building_Sarcophagus sarcophagus = FindSarcophagus(corpse);
            Map map = sarcophagus?.Map ?? corpse.MapHeld;
            if (sarcophagus != null && IsPlayerBase(record, map))
            {
                GrantTransferProtection(record);
                record.trackingState = HistoricalRemainsState.Buried;
                record.currentSarcophagusReference = sarcophagus;
                record.currentBurialMapReference = map;
                record.currentBurialTile = map.Tile.Valid ? (int)map.Tile : -1;
                record.lastKnownTile = record.currentBurialTile;
                record.lastKnownLocation = "玩家基地石棺";
                if (record.firstBurialTick < 0)
                {
                    if (burialObservedNow)
                    {
                        record.firstBurialTick = now;
                        AddMilestone(record, FirstSarcophagusMilestone, now, false);
                        if (notify) Notify("历史人物遗体已在玩家基地石棺中完成安葬：" + (record.displayNameSnapshot ?? "历史人物"));
                    }
                    else if (record.burialDiscoveredTick < 0)
                    {
                        record.burialDiscoveredTick = now;
                        AddMilestone(record, FirstSarcophagusMilestone, now, true);
                        if (notify) Notify("已确认历史人物遗体位于玩家基地石棺中。实际安葬日期未知，已记录系统发现时间：" + (record.displayNameSnapshot ?? "历史人物"));
                    }
                    RecordExistingBasicBurialReward(record);
                }
                return;
            }

            record.currentSarcophagusReference = null;
            record.currentBurialMapReference = null;
            record.currentBurialTile = -1;
            if (IsPlayerBase(record, map))
            {
                GrantTransferProtection(record);
                record.trackingState = HistoricalRemainsState.AtPlayerBase;
                record.lastKnownTile = map.Tile.Valid ? (int)map.Tile : -1;
                record.lastKnownLocation = "玩家基地地图";
                if (record.firstBaseArrivalTick < 0)
                {
                    if (record.baseArrivalDiscoveredTick < 0)
                    {
                        record.baseArrivalDiscoveredTick = now;
                        AddMilestone(record, BaseArrivalMilestone, now, true);
                        if (notify) Notify("已确认历史人物遗体位于玩家基地。实际抵达日期未知，已记录系统发现时间：" + (record.displayNameSnapshot ?? "历史人物"));
                    }
                }
                return;
            }

            if (TryFindPlayerTransport(corpse, out string transportDescription))
            {
                GrantTransferProtection(record);
                record.trackingState = HistoricalRemainsState.InPlayerTransfer;
                record.lastKnownLocation = transportDescription;
                Map heldMap = corpse.MapHeld;
                record.lastKnownTile = heldMap?.Tile.Valid == true ? (int)heldMap.Tile : -1;
                return;
            }

            Map eventMap = corpse.MapHeld;
            if (eventMap?.Tile.Valid == true)
            {
                record.lastKnownTile = (int)eventMap.Tile;
                record.trackingState = record.lastKnownTile == FindSourceTile(record)
                    ? HistoricalRemainsState.AtEventSite : HistoricalRemainsState.Elsewhere;
                record.lastKnownLocation = record.trackingState == HistoricalRemainsState.AtEventSite
                    ? "历史事件现场" : "地图 Tile " + record.lastKnownTile;
                return;
            }
            record.trackingState = HistoricalRemainsState.Unresolved;
        }

        private static void RecordExistingBasicBurialReward(HistoricalRemainsRecord record)
        {
            HistoricalBattleParticipantRecord participant = FindParticipant(record);
            HistoricalEventInstance instance = FindInstance(record);
            if (participant == null || instance == null) return;
            HistoricalCeremonialBurialDef def = DefDatabase<HistoricalCeremonialBurialDef>.AllDefsListForReading
                .FirstOrDefault(item => item.historicalCharacterId == record.historicalPersonDefId);
            if (def?.profile == null) return;
            HistoricalCeremonialBurialTask task = HistoricalCeremonialBurialService.FindTask("CeremonialBurial:" + record.historicalPersonDefId);
            string source = task?.taskId ?? "BasicBurial:" + record.historicalPersonDefId;
            WorldComponent_HumanitarianLegacy.Current?.RegisterHistoricalPersonBurial(instance, participant,
                def.profile.basicBurialReputation, source);
        }

        private static void MarkDestroyed(HistoricalRemainsRecord record, int now, string reason)
        {
            if (record == null || record.trackingState == HistoricalRemainsState.Destroyed) return;
            record.trackingState = HistoricalRemainsState.Destroyed;
            record.destroyedTick = now;
            record.destructionReason = reason;
            record.currentSarcophagusReference = null;
            record.currentBurialMapReference = null;
            record.currentBurialTile = -1;
            Notify("历史人物遗体已确认毁失：" + (record.displayNameSnapshot ?? "历史人物"));
        }

        private static void GrantTransferProtection(HistoricalRemainsRecord record)
        {
            if (record == null || record.transferProtectionGranted) return;
            record.transferProtectionGranted = true;
            record.transferProtectionGrantedTick = Find.TickManager?.TicksAbs ?? -1;
            AddMilestone(record, RecoveredMilestone, record.transferProtectionGrantedTick, false);
            Notify("历史人物遗体已由玩家收殓，现已受到事件清理保护：" + (record.displayNameSnapshot ?? "历史人物"));
        }

        private static void AddMilestone(HistoricalRemainsRecord record, string key, int tick, bool discoveryTime)
        {
            if (record == null || key.NullOrEmpty()) return;
            record.milestones = record.milestones ?? new List<HistoricalRemainsMilestone>();
            HistoricalRemainsMilestone existing = record.milestones.FirstOrDefault(milestone => milestone?.key == key);
            if (existing != null)
            {
                if (existing.discoveryTime && !discoveryTime)
                {
                    existing.tick = tick;
                    existing.discoveryTime = false;
                }
                return;
            }
            record.milestones.Add(new HistoricalRemainsMilestone { key = key, tick = tick, discoveryTime = discoveryTime });
        }

        private static Corpse ResolveCorpse(HistoricalRemainsRecord record)
        {
            if (record?.corpseReference != null && !record.corpseReference.Destroyed) return record.corpseReference;
            Corpse pawnCorpse = record?.pawnReference?.Corpse;
            if (pawnCorpse != null && !pawnCorpse.Destroyed) return pawnCorpse;
            if (record == null || record.corpseLoadId.NullOrEmpty()) return null;
            foreach (Map map in Find.Maps ?? new List<Map>())
            {
                Corpse found = map.listerThings.AllThings.OfType<Corpse>()
                    .FirstOrDefault(item => item.GetUniqueLoadID() == record.corpseLoadId);
                if (found != null) return found;
                foreach (Building_CorpseCasket casket in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial)
                    .OfType<Building_CorpseCasket>())
                    if (casket.Corpse?.GetUniqueLoadID() == record.corpseLoadId) return casket.Corpse;
            }
            return null;
        }

        private static Building_Sarcophagus FindSarcophagus(Corpse corpse)
        {
            if (corpse == null) return null;
            foreach (Map map in Find.Maps ?? new List<Map>())
            {
                Building_Sarcophagus sarcophagus = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial)
                    .OfType<Building_Sarcophagus>().FirstOrDefault(item => item.Corpse == corpse
                        || item.Corpse?.GetUniqueLoadID() == corpse.GetUniqueLoadID());
                if (sarcophagus != null) return sarcophagus;
            }
            return null;
        }

        private static bool TryFindPlayerTransport(Corpse corpse, out string description)
        {
            description = null;
            if (corpse == null) return false;
            HashSet<IThingHolder> visited = new HashSet<IThingHolder>();
            IThingHolder holder = corpse.ParentHolder;
            while (holder != null && visited.Add(holder))
            {
                if (holder is Pawn_CarryTracker carryTracker)
                {
                    Pawn carrier = carryTracker.ParentHolder as Pawn;
                    if (carrier?.Faction?.IsPlayer == true && carrier.IsColonist)
                    {
                        description = "殖民者搬运中";
                        return true;
                    }
                }
                if (holder is Caravan caravan && caravan.IsPlayerControlled)
                {
                    description = "玩家商队运输中";
                    return true;
                }
                if (holder is Thing heldThing && heldThing.Faction?.IsPlayer == true)
                {
                    description = "玩家控制的运输容器";
                    return true;
                }
                if (holder is WorldObject worldObject && worldObject.Faction?.IsPlayer == true)
                {
                    description = "玩家世界运输对象";
                    return true;
                }
                holder = holder.ParentHolder;
            }
            return false;
        }

        private static bool IsHeldOnTile(Corpse corpse, int tileId)
        {
            if (corpse == null || tileId < 0) return false;
            Map map = corpse.MapHeld;
            if (map?.Tile.Valid == true && (int)map.Tile == tileId) return true;
            HashSet<IThingHolder> visited = new HashSet<IThingHolder>();
            IThingHolder holder = corpse.ParentHolder;
            while (holder != null && visited.Add(holder))
            {
                if (holder is Map heldMap && heldMap.Tile.Valid && (int)heldMap.Tile == tileId) return true;
                if (holder is Thing heldThing && heldThing.MapHeld?.Tile.Valid == true && (int)heldThing.MapHeld.Tile == tileId) return true;
                if (holder is Pawn pawn && pawn.MapHeld?.Tile.Valid == true && (int)pawn.MapHeld.Tile == tileId) return true;
                holder = holder.ParentHolder;
            }
            return false;
        }

        private static int FindSourceTile(HistoricalRemainsRecord record) =>
            int.TryParse(record?.sourceEventInstanceId?.Split(':').ElementAtOrDefault(1), out int tile) ? tile : -1;

        private static bool IsPlayerBase(HistoricalRemainsRecord record, Map map) => map?.IsPlayerHome == true
            && map.Tile.Valid && (int)map.Tile != FindSourceTile(record);

        internal static string InstanceKey(HistoricalEventInstance instance) => instance == null ? null
            : (instance.eventId ?? "HistoricalEvent") + ":" + instance.targetTileId + ":" + instance.scheduledTick;

        private static HistoricalEventInstance FindInstance(HistoricalBattleParticipantRecord participant) =>
            HistoricalEventManager.Current?.AllInstances.FirstOrDefault(instance =>
                instance?.historicalBattleParticipants?.Contains(participant) == true);

        private static HistoricalEventInstance FindInstance(HistoricalRemainsRecord record) =>
            HistoricalEventManager.Current?.AllInstances.FirstOrDefault(instance =>
                InstanceKey(instance) == record?.sourceEventInstanceId);

        private static HistoricalBattleParticipantRecord FindParticipant(HistoricalRemainsRecord record) => FindInstance(record)?
            .historicalBattleParticipants?.FirstOrDefault(participant => participant?.historicalCharacterId == record.historicalPersonDefId
                && participant.pawn == record.pawnReference);

        private static HistoricalRemainsRecord FindRecord(Corpse corpse)
        {
            if (corpse == null) return null;
            WorldComponent_HistoricalRemainsRegistry registry = WorldComponent_HistoricalRemainsRegistry.Current;
            return registry?.records.FirstOrDefault(record => record?.corpseReference == corpse
                || !record?.corpseLoadId.NullOrEmpty() == true && record.corpseLoadId == corpse.GetUniqueLoadID());
        }

        private static void Notify(string text) => Messages.Message(text, MessageTypeDefOf.NeutralEvent, false);

        public static void NotifyCorpseDestroyed(Corpse corpse)
        {
            HistoricalRemainsRecord record = FindRecord(corpse);
            if (record != null && corpse?.Destroyed == true)
                MarkDestroyed(record, Find.TickManager?.TicksAbs ?? -1, "遗体实体已明确销毁");
        }
    }

    [HarmonyPatch]
    internal static class HistoricalRemainsCarryStartPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => typeof(Pawn_CarryTracker)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance).Where(method => method.Name == "TryStartCarry");

        private static void Postfix(Pawn_CarryTracker __instance, object[] __args)
        {
            Corpse corpse = __args?.FirstOrDefault() as Corpse;
            if (corpse != null && __instance?.CarriedThing == corpse)
                HistoricalRemainsTracker.NotifyPlayerStartedCarrying(corpse, __instance.ParentHolder as Pawn);
        }
    }

    [HarmonyPatch(typeof(Corpse), "Destroy", new[] { typeof(DestroyMode) })]
    internal static class HistoricalRemainsCorpseDestroyedPatch
    {
        private static void Postfix(Corpse __instance) => HistoricalRemainsTracker.NotifyCorpseDestroyed(__instance);
    }
}
