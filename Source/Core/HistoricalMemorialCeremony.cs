using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public enum HistoricalMemorialCeremonyType { IndividualBurial, CombinedMemorial }
    public enum HistoricalMemorialCeremonyState { Available, Gathering, Ready, PlayingEulogy, SilentTribute, Completed, Interrupted, Cancelled }

    public sealed class HistoricalMemorialCeremonyDef : Def
    {
        public HistoricalMemorialCeremonyType ceremonyType;
        public string ceremonyTitle;
        public string ceremonyDescription;
        public List<string> historicalCharacterIds = new List<string>();
        public string dialogueDefName;
        public int minimumParticipants = 1;
        public int recommendedParticipants = 3;
        public int gatheringTimeoutTicks = 5000;
        public int silenceDurationTicks = 180;
        public bool requireCompletedBurial = true;
        public bool allowCameraControl = true;
        public bool allowRepeatMemorial = true;
        public string achievementDefName;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (ceremonyTitle.NullOrEmpty()) yield return "ceremonyTitle is required.";
            if (historicalCharacterIds == null || historicalCharacterIds.Count == 0) yield return "At least one historical character is required.";
            if (dialogueDefName.NullOrEmpty() || DefDatabase<HistoricalDialogueDef>.GetNamedSilentFail(dialogueDefName) == null)
                yield return "A valid HistoricalDialogueDef is required.";
            if (minimumParticipants < 1) yield return "minimumParticipants must be at least one.";
        }
    }

    public sealed class HistoricalMemorialCeremonyInstance : IExposable
    {
        public string instanceId;
        public string ceremonyDefName;
        public string dialogueEventId;
        public string hostPawnId;
        public string hostNameSnapshot;
        public int mapUniqueId = -1;
        public int worldTileId = -1;
        public int startedTick = -1;
        public int elapsedTicks;
        public int silenceTicksLeft;
        public string eulogyTextSnapshot;
        public HistoricalMemorialCeremonyState state;
        public List<Pawn> selectedParticipants = new List<Pawn>();
        public List<string> selectedParticipantIds = new List<string>();
        public List<string> selectedParticipantNames = new List<string>();
        public List<string> arrivedParticipantIds = new List<string>();
        public List<string> arrivedParticipantNames = new List<string>();
        public List<string> eulogyParticipantIds = new List<string>();
        public List<string> eulogyParticipantNames = new List<string>();
        public List<IntVec3> assignedCells = new List<IntVec3>();
        public bool mapRetentionOwned;
        public bool firstCompletion;

        public void ExposeData()
        {
            Scribe_Values.Look(ref instanceId, "instanceId");
            Scribe_Values.Look(ref ceremonyDefName, "ceremonyDefName");
            Scribe_Values.Look(ref dialogueEventId, "dialogueEventId");
            Scribe_Values.Look(ref hostPawnId, "hostPawnId");
            Scribe_Values.Look(ref hostNameSnapshot, "hostNameSnapshot");
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1);
            Scribe_Values.Look(ref worldTileId, "worldTileId", -1);
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref elapsedTicks, "elapsedTicks", 0);
            Scribe_Values.Look(ref silenceTicksLeft, "silenceTicksLeft", 0);
            Scribe_Values.Look(ref eulogyTextSnapshot, "eulogyTextSnapshot");
            Scribe_Values.Look(ref state, "state", HistoricalMemorialCeremonyState.Available);
            Scribe_Collections.Look(ref selectedParticipants, "selectedParticipants", LookMode.Reference);
            Scribe_Collections.Look(ref selectedParticipantIds, "selectedParticipantIds", LookMode.Value);
            Scribe_Collections.Look(ref selectedParticipantNames, "selectedParticipantNames", LookMode.Value);
            Scribe_Collections.Look(ref arrivedParticipantIds, "arrivedParticipantIds", LookMode.Value);
            Scribe_Collections.Look(ref arrivedParticipantNames, "arrivedParticipantNames", LookMode.Value);
            Scribe_Collections.Look(ref eulogyParticipantIds, "eulogyParticipantIds", LookMode.Value);
            Scribe_Collections.Look(ref eulogyParticipantNames, "eulogyParticipantNames", LookMode.Value);
            Scribe_Collections.Look(ref assignedCells, "assignedCells", LookMode.Value);
            Scribe_Values.Look(ref mapRetentionOwned, "mapRetentionOwned", false);
            Scribe_Values.Look(ref firstCompletion, "firstCompletion", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                selectedParticipants = selectedParticipants?.Where(pawn => pawn != null).ToList() ?? new List<Pawn>();
                selectedParticipantIds = selectedParticipantIds ?? new List<string>();
                selectedParticipantNames = selectedParticipantNames ?? new List<string>();
                arrivedParticipantIds = arrivedParticipantIds ?? new List<string>();
                arrivedParticipantNames = arrivedParticipantNames ?? new List<string>();
                eulogyParticipantIds = eulogyParticipantIds ?? new List<string>();
                eulogyParticipantNames = eulogyParticipantNames ?? new List<string>();
                assignedCells = assignedCells ?? new List<IntVec3>();
            }
        }
    }

    public sealed class HistoricalMemorialCeremonyRecord : IExposable
    {
        public string recordId;
        public string ceremonyDefName;
        public string historicalEventId;
        public List<string> historicalCharacterIds = new List<string>();
        public List<string> burialRecordIds = new List<string>();
        public List<int> historicalDeathYears = new List<int>();
        public int historicalYear;
        public int ceremonyGameTick;
        public int worldTileId = -1;
        public string speakerPawnId;
        public string speakerNameSnapshot;
        public List<string> participantPawnIds = new List<string>();
        public List<string> participantNameSnapshots = new List<string>();
        public string eulogyTextSnapshot;
        public string sourceNoteSnapshot;
        public bool isFirstCompletion;
        public bool rewardsSettled;

        public void ExposeData()
        {
            Scribe_Values.Look(ref recordId, "recordId");
            Scribe_Values.Look(ref ceremonyDefName, "ceremonyDefName");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Collections.Look(ref historicalCharacterIds, "historicalCharacterIds", LookMode.Value);
            Scribe_Collections.Look(ref burialRecordIds, "burialRecordIds", LookMode.Value);
            Scribe_Collections.Look(ref historicalDeathYears, "historicalDeathYears", LookMode.Value);
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0);
            Scribe_Values.Look(ref ceremonyGameTick, "ceremonyGameTick", -1);
            Scribe_Values.Look(ref worldTileId, "worldTileId", -1);
            Scribe_Values.Look(ref speakerPawnId, "speakerPawnId");
            Scribe_Values.Look(ref speakerNameSnapshot, "speakerNameSnapshot");
            Scribe_Collections.Look(ref participantPawnIds, "participantPawnIds", LookMode.Value);
            Scribe_Collections.Look(ref participantNameSnapshots, "participantNameSnapshots", LookMode.Value);
            Scribe_Values.Look(ref eulogyTextSnapshot, "eulogyTextSnapshot");
            Scribe_Values.Look(ref sourceNoteSnapshot, "sourceNoteSnapshot");
            Scribe_Values.Look(ref isFirstCompletion, "isFirstCompletion", false);
            Scribe_Values.Look(ref rewardsSettled, "rewardsSettled", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                historicalCharacterIds = historicalCharacterIds ?? new List<string>();
                burialRecordIds = burialRecordIds ?? new List<string>();
                historicalDeathYears = historicalDeathYears ?? new List<int>();
                participantPawnIds = participantPawnIds ?? new List<string>();
                participantNameSnapshots = participantNameSnapshots ?? new List<string>();
            }
        }
    }

    public sealed class WorldComponent_HistoricalMemorialCeremonies : WorldComponent
    {
        public List<HistoricalMemorialCeremonyRecord> records = new List<HistoricalMemorialCeremonyRecord>();
        public static WorldComponent_HistoricalMemorialCeremonies Current => Find.World?.GetComponent<WorldComponent_HistoricalMemorialCeremonies>();
        public WorldComponent_HistoricalMemorialCeremonies(World world) : base(world) { }
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref records, "historicalMemorialCeremonyRecords", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                records = records?.Where(record => record != null && !record.recordId.NullOrEmpty()).ToList()
                    ?? new List<HistoricalMemorialCeremonyRecord>();
        }
    }

    public sealed class GameComponent_HistoricalMemorialCeremonies : GameComponent
    {
        public List<HistoricalMemorialCeremonyInstance> instances = new List<HistoricalMemorialCeremonyInstance>();
        private int lastCheckTick;
        public static GameComponent_HistoricalMemorialCeremonies Current => Verse.Current.Game?.GetComponent<GameComponent_HistoricalMemorialCeremonies>();
        public GameComponent_HistoricalMemorialCeremonies(Game game) { }
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref instances, "historicalMemorialCeremonyInstances", LookMode.Deep);
            Scribe_Values.Look(ref lastCheckTick, "historicalMemorialCeremonyLastCheck", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                instances = instances?.Where(item => item != null && !item.instanceId.NullOrEmpty()).ToList()
                    ?? new List<HistoricalMemorialCeremonyInstance>();
                foreach (HistoricalMemorialCeremonyInstance item in instances.Where(item => IsActive(item.state)).ToList())
                    if (ResolveMap(item) == null || ResolvePawn(item.hostPawnId, ResolveMap(item)) == null)
                        HistoricalMemorialCeremonyService.Interrupt(item, "读档后无法安全恢复主持人与仪式地图。");
            }
        }
        public override void GameComponentTick()
        {
            base.GameComponentTick();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now - lastCheckTick < 60) return;
            lastCheckTick = now;
            HistoricalMemorialCeremonyService.Tick();
        }
        internal static bool IsActive(HistoricalMemorialCeremonyState state) => state is HistoricalMemorialCeremonyState.Gathering
            or HistoricalMemorialCeremonyState.Ready or HistoricalMemorialCeremonyState.PlayingEulogy or HistoricalMemorialCeremonyState.SilentTribute;
        internal static Map ResolveMap(HistoricalMemorialCeremonyInstance instance) => Find.Maps?.FirstOrDefault(map => map != null
            && map.uniqueID == instance?.mapUniqueId && !map.Disposed);
        internal static Pawn ResolvePawn(string id, Map map) => map?.mapPawns?.AllPawns?.FirstOrDefault(pawn => pawn?.GetUniqueLoadID() == id);
    }

    public static class HistoricalMemorialCeremonyService
    {
        private const string ContributionLineId = "ContributionSummary";
        public static IReadOnlyList<HistoricalMemorialCeremonyRecord> Records =>
            WorldComponent_HistoricalMemorialCeremonies.Current?.records ?? new List<HistoricalMemorialCeremonyRecord>();

        public static bool ShouldRetainMap(int tileId) => GameComponent_HistoricalMemorialCeremonies.Current?.instances.Any(item =>
            item != null && item.worldTileId == tileId && item.mapRetentionOwned
            && GameComponent_HistoricalMemorialCeremonies.IsActive(item.state)) == true;

        public static bool HasPersonalCeremony(string historicalCharacterId) => Records.Any(record => record.isFirstCompletion
            && record.historicalCharacterIds.Contains(historicalCharacterId));

        public static bool IsAvailable(HistoricalMemorialCeremonyDef def, Map map, out string reason)
        {
            reason = null;
            if (def == null || map == null || map.Disposed || !map.Tile.Valid) { reason = "仪式地图不可用。"; return false; }
            if (def.requireCompletedBurial)
            {
                foreach (string characterId in def.historicalCharacterIds ?? new List<string>())
                    if (HistoricalCeremonialBurialService.RecordFor(characterId) == null)
                    { reason = "相关人物的正式礼葬尚未完成。"; return false; }
            }
            if (def.ceremonyType == HistoricalMemorialCeremonyType.IndividualBurial)
            {
                HistoricalCeremonialBurialRecord record = HistoricalCeremonialBurialService.RecordFor(def.historicalCharacterIds.FirstOrDefault());
                if (record == null) { reason = "尚无正式礼葬记录。"; return false; }
                HistoricalCeremonialBurialTask task = HistoricalCeremonialBurialService.FindTask(record.recordId);
                Building_Sarcophagus casket = HistoricalCeremonialBurialService.MainSarcophagus(task);
                if (casket == null || !casket.Spawned || casket.Map != map || task.targetCorpse == null || casket.Corpse != task.targetCorpse)
                { reason = "陵寝地图或主石棺中的真实遗体不可用。"; return false; }
            }
            else
            {
                bool validSite = (def.historicalCharacterIds ?? new List<string>()).Any(id =>
                {
                    HistoricalCeremonialBurialRecord record = HistoricalCeremonialBurialService.RecordFor(id);
                    HistoricalCeremonialBurialTask task = record == null ? null : HistoricalCeremonialBurialService.FindTask(record.recordId);
                    Building_Sarcophagus casket = HistoricalCeremonialBurialService.MainSarcophagus(task);
                    return casket != null && casket.Spawned && casket.Map == map && task?.targetCorpse != null
                        && !task.targetCorpse.Destroyed && casket.Corpse == task.targetCorpse;
                });
                if (!validSite) { reason = "当前地图没有任何一座相关陵寝可供纪念。"; return false; }
                if (def.historicalCharacterIds.Count(id => HasPersonalCeremony(id)) != def.historicalCharacterIds.Count)
                { reason = "相关人物的个人纪念仪式尚未全部完成。"; return false; }
            }
            if (HistoricalCinematicManager.HasActiveCinematicOnMap(map)
                || HistoricalCinematicManager.Current?.ActiveDialogueInstance != null)
            { reason = "当前存在其他历史演出。"; return false; }
            if (!FindCeremonyCells(map, FindBestCasket(def, map), 1).Any())
            { reason = "陵寝附近没有安全且可达的集合位置。"; return false; }
            if (GameComponent_HistoricalMemorialCeremonies.Current?.instances.Any(item => item != null
                && GameComponent_HistoricalMemorialCeremonies.IsActive(item.state)) == true)
            { reason = "另一场纪念仪式仍在进行。"; return false; }
            return true;
        }

        private static Building_Sarcophagus FindBestCasket(HistoricalMemorialCeremonyDef def, Map map) =>
            (def?.historicalCharacterIds ?? new List<string>()).Select(id => HistoricalCeremonialBurialService.RecordFor(id))
                .Where(record => record != null).Select(record => HistoricalCeremonialBurialService.FindTask(record.recordId))
                .Where(task => task?.targetCorpse != null && !task.targetCorpse.Destroyed)
                .Select(task => new { Task = task, Casket = HistoricalCeremonialBurialService.MainSarcophagus(task) })
                .Where(item => item.Casket?.Spawned == true && item.Casket.Map == map && item.Casket.Corpse == item.Task.targetCorpse)
                .Select(item => item.Casket).FirstOrDefault();

        public static void StartSetup(HistoricalMemorialCeremonyDef def)
        {
            Map map = Find.CurrentMap;
            if (!IsAvailable(def, map, out string reason)) { Messages.Message(reason ?? "无法开始仪式。", MessageTypeDefOf.RejectInput, false); return; }
            List<Pawn> eligible = EligibleParticipants(map).ToList();
            if (eligible.Count == 0) { Messages.Message("当前地图没有可以参加仪式的殖民者。", MessageTypeDefOf.RejectInput, false); return; }
            Find.WindowStack.Add(new Dialog_HistoricalMemorialCeremonySetup(def, map, eligible));
        }

        public static IEnumerable<Pawn> EligibleParticipants(Map map) => map?.mapPawns?.FreeColonists
            ?.Where(pawn => pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.MentalState == null
                && !pawn.InMentalState && !IsEmergencyJob(pawn)) ?? Enumerable.Empty<Pawn>();

        private static bool IsEmergencyJob(Pawn pawn)
        {
            string job = pawn?.CurJobDef?.defName;
            return job == "TendPatient" || job == "Rescue" || job == "CarryToBed" || job == "Firefighter"
                || job == "Flee" || job == "FleeAndCower";
        }

        public static bool Begin(HistoricalMemorialCeremonyDef def, Map map, Pawn host, List<Pawn> selected)
        {
            if (!IsAvailable(def, map, out string reason) || host == null || host.Map != map || !EligibleParticipants(map).Contains(host))
            { Messages.Message(reason ?? "主持人目前无法参加。", MessageTypeDefOf.RejectInput, false); return false; }
            selected = (selected ?? new List<Pawn>()).Where(pawn => EligibleParticipants(map).Contains(pawn)).Distinct().ToList();
            if (!selected.Contains(host)) selected.Insert(0, host);
            if (selected.Count < def.minimumParticipants) { Messages.Message("参加人数未达到最低要求。", MessageTypeDefOf.RejectInput, false); return false; }
            Building_Sarcophagus casket = FindBestCasket(def, map);
            List<IntVec3> cells = FindCeremonyCells(map, casket, selected.Count);
            if (cells.Count < selected.Count) { Messages.Message("陵寝附近没有足够的独立站位。", MessageTypeDefOf.RejectInput, false); return false; }
            for (int i = 0; i < selected.Count; i++)
                if (!map.reachability.CanReach(selected[i].Position, cells[i], PathEndMode.OnCell,
                    TraverseParms.For(selected[i], Danger.Deadly)))
                { Messages.Message(selected[i].LabelShortCap + "无法通过正常寻路到达集合位置。", MessageTypeDefOf.RejectInput, false); return false; }
            string uniqueSuffix = Guid.NewGuid().ToString("N");
            HistoricalMemorialCeremonyInstance instance = new HistoricalMemorialCeremonyInstance
            {
                instanceId = "MemorialCeremony:" + def.defName + ":" + uniqueSuffix,
                dialogueEventId = "MemorialDialogue:" + def.defName + ":" + uniqueSuffix,
                ceremonyDefName = def.defName, mapUniqueId = map.uniqueID, worldTileId = (int)map.Tile,
                startedTick = Find.TickManager?.TicksAbs ?? -1, state = HistoricalMemorialCeremonyState.Gathering,
                hostPawnId = host.GetUniqueLoadID(), hostNameSnapshot = host.LabelShortCap,
                selectedParticipants = selected, selectedParticipantIds = selected.Select(pawn => pawn.GetUniqueLoadID()).ToList(),
                selectedParticipantNames = selected.Select(pawn => pawn.LabelShortCap).ToList(), assignedCells = cells,
                mapRetentionOwned = true,
                firstCompletion = !Records.Any(record => record.ceremonyDefName == def.defName && record.isFirstCompletion)
            };
            GameComponent_HistoricalMemorialCeremonies component = GameComponent_HistoricalMemorialCeremonies.Current;
            component.instances.Add(instance);
            for (int i = 0; i < selected.Count; i++)
                if (selected[i].Position != cells[i]) selected[i].jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cells[i]), JobTag.Misc);
            return true;
        }

        private static List<IntVec3> FindCeremonyCells(Map map, Building_Sarcophagus casket, int count)
        {
            if (map == null || casket == null || !casket.Spawned) return new List<IntVec3>();
            IntVec3 center = casket.Position;
            IEnumerable<IntVec3> candidates = GenRadial.RadialCellsAround(center, 7f, true)
                .Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                    && !map.thingGrid.ThingsListAt(cell).Any(thing => thing is Pawn || thing.def?.defName == "Fire"));
            List<IntVec3> result = new List<IntVec3>();
            foreach (IntVec3 cell in candidates.OrderBy(cell => cell.DistanceToSquared(center)))
            {
                if (result.Any(other => other.DistanceToSquared(cell) <= 1)) continue;
                result.Add(cell);
                if (result.Count >= count) break;
            }
            return result;
        }

        public static void Tick()
        {
            GameComponent_HistoricalMemorialCeremonies component = GameComponent_HistoricalMemorialCeremonies.Current;
            if (component == null) return;
            foreach (HistoricalMemorialCeremonyInstance instance in component.instances.Where(item => item != null
                && GameComponent_HistoricalMemorialCeremonies.IsActive(item.state)).ToList()) Tick(instance);
        }

        private static void Tick(HistoricalMemorialCeremonyInstance instance)
        {
            Map map = GameComponent_HistoricalMemorialCeremonies.ResolveMap(instance);
            HistoricalMemorialCeremonyDef def = DefDatabase<HistoricalMemorialCeremonyDef>.GetNamedSilentFail(instance.ceremonyDefName);
            Pawn host = GameComponent_HistoricalMemorialCeremonies.ResolvePawn(instance.hostPawnId, map);
            if (map == null || def == null) { Interrupt(instance, "仪式地图或配置已不可用。"); return; }
            if (Find.CurrentMap != map) return;
            if (HistoricalCinematicManager.HasActiveCinematicOnMap(map))
            { Interrupt(instance, "正式历史演出需要使用场地，纪念仪式已安全中断。"); return; }
            if (host == null || !host.Spawned || host.Map != map || host.Downed || host.MentalState != null || host.InMentalState)
            { Interrupt(instance, "主持人无法继续参与仪式。"); return; }
            Building_Sarcophagus casket = FindBestCasket(def, map);
            bool trueCorpseStillPlaced = def.ceremonyType != HistoricalMemorialCeremonyType.IndividualBurial
                || HistoricalCeremonialBurialService.FindTask("CeremonialBurial:" + def.historicalCharacterIds.FirstOrDefault()) is HistoricalCeremonialBurialTask individualTask
                    && casket?.Corpse == individualTask.targetCorpse && individualTask.targetCorpse?.Destroyed == false;
            if (casket == null || !trueCorpseStillPlaced || IsDangerNear(map, instance.assignedCells))
            { Interrupt(instance, "仪式场地遇到危险或陵寝主石棺中的真实遗体已不可用。"); return; }
            List<Pawn> present = new List<Pawn>();
            for (int i = 0; i < instance.selectedParticipants.Count; i++)
            {
                Pawn pawn = instance.selectedParticipants[i];
                if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned || pawn.Map != map || pawn.Downed || pawn.MentalState != null
                    || pawn.InMentalState || pawn.Drafted || IsEmergencyJob(pawn)) continue;
                IntVec3 cell = i < instance.assignedCells.Count ? instance.assignedCells[i] : IntVec3.Invalid;
                if (pawn.Position == cell)
                {
                    if (!instance.arrivedParticipantIds.Contains(pawn.GetUniqueLoadID()))
                    {
                        instance.arrivedParticipantIds.Add(pawn.GetUniqueLoadID());
                        instance.arrivedParticipantNames.Add(pawn.LabelShortCap);
                        Job wait = JobMaker.MakeJob(JobDefOf.Wait);
                        wait.expiryInterval = 5000;
                        wait.checkOverrideOnExpire = false;
                        pawn.jobs?.TryTakeOrderedJob(wait, JobTag.Misc);
                    }
                    present.Add(pawn);
                }
            }
            if (instance.state == HistoricalMemorialCeremonyState.Gathering)
            {
                instance.elapsedTicks += 60;
                if (present.Contains(host) && present.Count >= def.minimumParticipants)
                {
                    if (present.Count == instance.selectedParticipants.Count) StartEulogy(instance, def, map, host, present);
                    else instance.state = HistoricalMemorialCeremonyState.Ready;
                    return;
                }
                if (instance.elapsedTicks >= def.gatheringTimeoutTicks)
                {
                    if (present.Contains(host) && present.Count >= def.minimumParticipants) instance.state = HistoricalMemorialCeremonyState.Ready;
                    else Interrupt(instance, "集合超时，主持人或最低参加人数未能到场。可重新发起仪式。");
                }
                return;
            }
            if (instance.state == HistoricalMemorialCeremonyState.Ready) return;
            if (present.Count < def.minimumParticipants || !present.Contains(host))
            { Interrupt(instance, "仪式期间主持人或最低参加人数离场。"); return; }
            if (instance.state == HistoricalMemorialCeremonyState.PlayingEulogy)
            {
                HistoricalCinematicState? hceState = HistoricalCinematicManager.Current?.BoundDialogueState(instance.dialogueEventId);
                if (hceState == HistoricalCinematicState.Aborted || hceState == null)
                { Interrupt(instance, "HCE 悼词演出已中断。"); return; }
                if (hceState == HistoricalCinematicState.Completed)
                {
                    instance.state = HistoricalMemorialCeremonyState.SilentTribute;
                    instance.silenceTicksLeft = Math.Max(0, def.silenceDurationTicks);
                    if (instance.silenceTicksLeft == 0) Complete(instance, def, host, present, map);
                }
            }
            else if (instance.state == HistoricalMemorialCeremonyState.SilentTribute)
            {
                instance.silenceTicksLeft -= 60;
                if (instance.silenceTicksLeft <= 0) Complete(instance, def, host, present, map);
            }
        }

        private static void StartEulogy(HistoricalMemorialCeremonyInstance instance, HistoricalMemorialCeremonyDef def, Map map,
            Pawn host, List<Pawn> present)
        {
            Dictionary<string, string> overrides = def.ceremonyType == HistoricalMemorialCeremonyType.CombinedMemorial
                ? new Dictionary<string, string> { [ContributionLineId] = ResolveContributionLine(instance.worldTileId) }
                : null;
            instance.eulogyTextSnapshot = BuildEulogyText(def.dialogueDefName, overrides);
            instance.eulogyParticipantIds = present.Select(pawn => pawn.GetUniqueLoadID()).ToList();
            instance.eulogyParticipantNames = present.Select(pawn => pawn.LabelShortCap).ToList();
            string error = null;
            if (HistoricalCinematicManager.Current == null || !HistoricalCinematicManager.Current.TryStartBoundDialogue(
                instance.dialogueEventId, map, def.dialogueDefName, host, present, def.allowCameraControl, out error, overrides))
            { Interrupt(instance, error ?? "无法启动悼词演出。"); return; }
            instance.state = HistoricalMemorialCeremonyState.PlayingEulogy;
        }

        private static bool IsDangerNear(Map map, IEnumerable<IntVec3> cells)
        {
            List<IntVec3> positions = cells?.Where(cell => cell.IsValid).ToList() ?? new List<IntVec3>();
            if (positions.Count == 0) return true;
            if (map.listerThings.AllThings.Any(thing => thing?.def?.defName == "Fire" && thing.Spawned
                && positions.Any(cell => cell.DistanceToSquared(thing.Position) <= 25))) return true;
            return map.mapPawns.AllPawnsSpawned.Any(pawn => pawn != null && !pawn.Dead && pawn.Spawned
                && GenHostility.HostileTo(pawn, Faction.OfPlayer) && positions.Any(cell => cell.DistanceToSquared(pawn.Position) <= 144));
        }

        private static string ResolveContributionLine(int tileId)
        {
            List<HumanitarianContributionRecord> contributions = (WorldComponent_HumanitarianLegacy.Current?.Contributions
                ?? Array.Empty<HumanitarianContributionRecord>()).Where(record => record.historicalEventId == "HE_LishanBattle"
                    || record.historicalBattleId == "HE_LishanBattle" || record.battleInstanceId?.StartsWith("HE_LishanBattle:", StringComparison.Ordinal) == true
                    ).ToList();
            bool medical = contributions.Any(record => record.contributionType == HumanitarianContributionType.HistoricalPatientEvacuated
                && record.quantity > 0);
            bool soldierBurial = contributions.Any(record => record.contributionType == HumanitarianContributionType.HistoricalSoldierBuried
                && record.quantity > 0);
            bool treatedButNotEvacuated = HistoricalEventManager.Current?.AllInstances.Where(instance => instance.eventId == "HE_LishanBattle")
                .Select(instance => instance.humanitarianRelief).Where(relief => relief != null)
                .SelectMany(relief => relief.patients ?? new List<HistoricalReliefPatientRecord>()).Any(patient => patient.receivedPlayerTreatment
                    && !patient.successfullyEvacuated) == true;
            if (medical && soldierBurial) return "我们曾医治伤者，也曾安葬逝者。";
            if (medical) return "在战火之后，我们曾尽力医治那些仍然活着的人。";
            if (treatedButNotEvacuated)
                return soldierBurial
                    ? "我们曾尽力医治伤者，然而并非所有生命都能得到挽救。我们也为未能归乡的人寻找了最后的归宿。"
                    : "我们曾尽力医治伤者，然而并非所有生命都能得到挽救。";
            if (soldierBurial) return "在战火之后，我们曾为那些未能归乡的人寻找最后的归宿。";
            return "今日，我们在此纪念那些已经逝去的人。";
        }

        public static string ResolveContributionPreview() => ResolveContributionLine(Find.CurrentMap?.Tile.Valid == true
            ? (int)Find.CurrentMap.Tile : -1);

        private static void Complete(HistoricalMemorialCeremonyInstance instance, HistoricalMemorialCeremonyDef def,
            Pawn host, List<Pawn> present, Map map)
        {
            if (instance.state == HistoricalMemorialCeremonyState.Completed) return;
            present = present.Where(pawn => instance.eulogyParticipantIds.Contains(pawn.GetUniqueLoadID())).ToList();
            if (!present.Contains(host)) { Interrupt(instance, "主持人未能留在仪式现场。"); return; }
            HistoricalMemorialCeremonyRecord first = Records.FirstOrDefault(record => record.ceremonyDefName == def.defName && record.isFirstCompletion);
            bool isFirst = first == null;
            if (isFirst)
            {
                string contribution = def.ceremonyType == HistoricalMemorialCeremonyType.CombinedMemorial
                    ? ResolveContributionLine(instance.worldTileId) : null;
                string textSnapshot = instance.eulogyTextSnapshot ?? BuildEulogyText(def.dialogueDefName,
                    contribution == null ? null : new Dictionary<string, string> { [ContributionLineId] = contribution });
                int historicalYear = HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0);
                List<HistoricalCeremonialBurialRecord> burials = def.historicalCharacterIds
                    .Select(HistoricalCeremonialBurialService.RecordFor).ToList();
                List<string> burialIds = burials.Select(record => record?.recordId)
                    .Where(id => !id.NullOrEmpty()).ToList();
                first = new HistoricalMemorialCeremonyRecord
                {
                    recordId = "HistoricalMemorial:" + def.defName, ceremonyDefName = def.defName,
                    historicalEventId = burials.Select(record => record?.historicalEventId).FirstOrDefault(id => !id.NullOrEmpty()) ?? "HE_LishanBattle",
                    historicalCharacterIds = new List<string>(def.historicalCharacterIds),
                    burialRecordIds = burialIds, historicalDeathYears = burials.Select(record => record?.historicalYear ?? 0).ToList(),
                    historicalYear = historicalYear, ceremonyGameTick = Find.TickManager?.TicksAbs ?? -1,
                    worldTileId = instance.worldTileId, speakerPawnId = host.GetUniqueLoadID(), speakerNameSnapshot = host.LabelShortCap,
                    participantPawnIds = present.Select(pawn => pawn.GetUniqueLoadID()).ToList(),
                    participantNameSnapshots = present.Select(pawn => pawn.LabelShortCap).ToList(),
                    eulogyTextSnapshot = textSnapshot,
                    sourceNoteSnapshot = DefDatabase<HistoricalDialogueDef>.GetNamedSilentFail(def.dialogueDefName)?.sourceNote,
                    isFirstCompletion = true, rewardsSettled = true
                };
                WorldComponent_HistoricalMemorialCeremonies.Current?.records.Add(first);
                HistoricalMemorialLandmarkService.RegisterCompletedCeremony(first);
                if (!def.achievementDefName.NullOrEmpty()) WorldComponent_HumanitarianLegacy.Current?.UnlockCeremonialAchievement(
                    def.achievementDefName, first.recordId, first.historicalEventId, historicalYear);
                if (def.ceremonyType == HistoricalMemorialCeremonyType.IndividualBurial)
                    WorldComponent_HumanitarianLegacy.Current?.UnlockCeremonialAchievement("HRS_Memorial_FirstPersonal",
                        "HistoricalMemorial:FirstPersonal", first.historicalEventId, historicalYear);
                UnlockCountAchievements();
                foreach (Pawn participant in present) GiveMemorialThought(participant);
                Messages.Message(def.ceremonyTitle + "纪念仪式已经结束。参与者将这段历史留在了殖民地的永久档案中。",
                    MessageTypeDefOf.PositiveEvent, false);
                if (def.ceremonyType == HistoricalMemorialCeremonyType.IndividualBurial)
                {
                    HistoricalCeremonialBurialRecord burial = def.historicalCharacterIds.Select(HistoricalCeremonialBurialService.RecordFor)
                        .FirstOrDefault(record => record != null);
                    if (burial != null) burial.ceremonyPerformed = true;
                }
            }
            else
            {
                List<HistoricalCeremonialBurialRecord> burials = def.historicalCharacterIds
                    .Select(HistoricalCeremonialBurialService.RecordFor).Where(record => record != null).ToList();
                HistoricalMemorialCeremonyRecord occurrence = new HistoricalMemorialCeremonyRecord
                {
                    recordId = "HistoricalMemorialOccurrence:" + instance.instanceId,
                    ceremonyDefName = def.defName,
                    historicalEventId = burials.Select(record => record.historicalEventId).FirstOrDefault(id => !id.NullOrEmpty()) ?? "HE_LishanBattle",
                    historicalCharacterIds = new List<string>(def.historicalCharacterIds),
                    burialRecordIds = burials.Select(record => record.recordId).Where(id => !id.NullOrEmpty()).ToList(),
                    historicalDeathYears = burials.Select(record => record.historicalYear).ToList(),
                    historicalYear = HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0),
                    ceremonyGameTick = Find.TickManager?.TicksAbs ?? -1,
                    worldTileId = instance.worldTileId,
                    speakerPawnId = host.GetUniqueLoadID(), speakerNameSnapshot = host.LabelShortCap,
                    participantPawnIds = present.Select(pawn => pawn.GetUniqueLoadID()).ToList(),
                    participantNameSnapshots = present.Select(pawn => pawn.LabelShortCap).ToList(),
                    eulogyTextSnapshot = instance.eulogyTextSnapshot ?? BuildEulogyText(def.dialogueDefName, null),
                    sourceNoteSnapshot = DefDatabase<HistoricalDialogueDef>.GetNamedSilentFail(def.dialogueDefName)?.sourceNote,
                    isFirstCompletion = false, rewardsSettled = true
                };
                WorldComponent_HistoricalMemorialCeremonies.Current?.records.Add(occurrence);
                HistoricalMemorialLandmarkService.RegisterCompletedCeremony(occurrence);
            }
            instance.firstCompletion = isFirst;
            instance.state = HistoricalMemorialCeremonyState.Completed;
            instance.mapRetentionOwned = false;
            ReleaseParticipants(instance, map);
        }

        private static void UnlockCountAchievements()
        {
            int distinct = Records.Where(record => record.isFirstCompletion && record.ceremonyDefName.StartsWith("HistoricalMemorialCeremony_", StringComparison.Ordinal)
                && record.ceremonyDefName.IndexOf("EndOfWesternZhou", StringComparison.Ordinal) < 0)
                .SelectMany(record => record.historicalCharacterIds).Distinct().Count();
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (distinct >= 10) legacy?.UnlockCeremonialAchievement("HRS_Memorial_10People", "MemorialCount:10", "HE_LishanBattle",
                HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0));
            if (distinct >= 30) legacy?.UnlockCeremonialAchievement("HRS_Memorial_30People", "MemorialCount:30", "HE_LishanBattle",
                HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0));
        }

        private static string BuildEulogyText(string dialogueDefName, IDictionary<string, string> overrides)
        {
            HistoricalDialogueDef dialogue = DefDatabase<HistoricalDialogueDef>.GetNamedSilentFail(dialogueDefName);
            return string.Join("\n\n", (dialogue?.lines ?? new List<HistoricalDialogueLine>()).Select(line =>
                overrides != null && overrides.TryGetValue(line.lineId, out string text) ? text : line.text));
        }

        private static void GiveMemorialThought(Pawn pawn)
        {
            ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamedSilentFail("HistoricalMemorial_RememberedByHistory");
            if (thought == null || pawn?.needs?.mood?.thoughts?.memories == null) return;
            if (pawn.needs.mood.thoughts.memories.Memories.Any(memory => memory?.def?.defName == thought.defName)) return;
            bool strongerCeremonialMemory = pawn.needs.mood.thoughts.memories.Memories.Any(memory => memory?.def?.defName == "HRS_Ceremonial_FeudalLordMood"
                || memory?.def?.defName == "HRS_Ceremonial_RoyalMood");
            if (strongerCeremonialMemory) return;
            foreach (Thought_Memory lower in pawn.needs.mood.thoughts.memories.Memories.Where(memory => memory?.def?.defName == "HRS_Ceremonial_CommanderMood").ToList())
                pawn.needs.mood.thoughts.memories.RemoveMemory(lower);
            pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
        }

        public static void Cancel(HistoricalMemorialCeremonyInstance instance) => Interrupt(instance, "玩家取消了纪念仪式。",
            HistoricalMemorialCeremonyState.Cancelled);

        public static bool StartWithArrived(HistoricalMemorialCeremonyInstance instance)
        {
            Map map = GameComponent_HistoricalMemorialCeremonies.ResolveMap(instance);
            HistoricalMemorialCeremonyDef def = DefDatabase<HistoricalMemorialCeremonyDef>.GetNamedSilentFail(instance?.ceremonyDefName);
            Pawn host = GameComponent_HistoricalMemorialCeremonies.ResolvePawn(instance?.hostPawnId, map);
            List<Pawn> arrived = (instance?.selectedParticipants ?? new List<Pawn>()).Where(pawn => pawn != null && pawn.Spawned
                && pawn.Map == map && instance.assignedCells.Contains(pawn.Position) && !pawn.Downed && pawn.MentalState == null).ToList();
            if (instance?.state != HistoricalMemorialCeremonyState.Ready || def == null || host == null || !arrived.Contains(host)
                || arrived.Count < def.minimumParticipants) return false;
            StartEulogy(instance, def, map, host, arrived);
            return instance.state == HistoricalMemorialCeremonyState.PlayingEulogy;
        }

        public static void ContinueWaiting(HistoricalMemorialCeremonyInstance instance)
        {
            if (instance?.state != HistoricalMemorialCeremonyState.Ready) return;
            instance.state = HistoricalMemorialCeremonyState.Gathering;
            instance.elapsedTicks = 0;
        }

        internal static void Interrupt(HistoricalMemorialCeremonyInstance instance, string reason,
            HistoricalMemorialCeremonyState terminalState = HistoricalMemorialCeremonyState.Interrupted)
        {
            if (instance == null || !GameComponent_HistoricalMemorialCeremonies.IsActive(instance.state)) return;
            HistoricalCinematicManager.Current?.AbortBoundDialogue(instance.dialogueEventId);
            Map map = GameComponent_HistoricalMemorialCeremonies.ResolveMap(instance);
            ReleaseParticipants(instance, map);
            instance.mapRetentionOwned = false;
            instance.state = terminalState;
            Messages.Message(reason, MessageTypeDefOf.CautionInput, false);
        }

        private static void ReleaseParticipants(HistoricalMemorialCeremonyInstance instance, Map map)
        {
            foreach (Pawn pawn in instance?.selectedParticipants ?? new List<Pawn>())
            {
                if (pawn == null || pawn.Destroyed || !pawn.Spawned || pawn.Map != map || pawn.jobs?.curJob == null) continue;
                Job job = pawn.jobs.curJob;
                int index = instance.selectedParticipants.IndexOf(pawn);
                IntVec3 cell = index >= 0 && index < instance.assignedCells.Count ? instance.assignedCells[index] : IntVec3.Invalid;
                if ((job.def == JobDefOf.Goto && job.targetA.IsValid && job.targetA.Cell == cell)
                    || (job.def == JobDefOf.Wait && cell.IsValid && pawn.Position == cell))
                {
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false, false);
                    pawn.pather?.StopDead();
                }
            }
        }

        public static HistoricalMemorialCeremonyInstance ActiveFor(string defName) =>
            GameComponent_HistoricalMemorialCeremonies.Current?.instances.FirstOrDefault(item => item.ceremonyDefName == defName
                && GameComponent_HistoricalMemorialCeremonies.IsActive(item.state));

        public static string StateLabel(HistoricalMemorialCeremonyState state) => state switch
        {
            HistoricalMemorialCeremonyState.Gathering => "殖民者集合中",
            HistoricalMemorialCeremonyState.PlayingEulogy => "正在宣读悼词",
            HistoricalMemorialCeremonyState.SilentTribute => "静默悼念",
            HistoricalMemorialCeremonyState.Ready => "可开始或继续等待",
            HistoricalMemorialCeremonyState.Completed => "已举行",
            HistoricalMemorialCeremonyState.Cancelled => "已取消",
            HistoricalMemorialCeremonyState.Interrupted => "已中断",
            _ => "尚未举行"
        };
    }

    public sealed class Dialog_HistoricalMemorialCeremonySetup : Window
    {
        private readonly HistoricalMemorialCeremonyDef def;
        private readonly Map map;
        private readonly List<Pawn> eligible;
        private readonly HashSet<Pawn> selected;
        private Pawn host;
        private Vector2 scroll;
        public override Vector2 InitialSize => new Vector2(560f, 620f);

        public Dialog_HistoricalMemorialCeremonySetup(HistoricalMemorialCeremonyDef def, Map map, List<Pawn> eligible)
        {
            this.def = def; this.map = map; this.eligible = eligible;
            selected = new HashSet<Pawn>(eligible);
            host = eligible.OrderByDescending(pawn => pawn.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0).FirstOrDefault();
            doCloseX = true; forcePause = false; absorbInputAroundWindow = true; closeOnClickedOutside = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 34f), def.ceremonyTitle);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, 38f, inRect.width, 44f), def.ceremonyDescription ?? "选择主持人和参加仪式的殖民者。");
            Widgets.Label(new Rect(0f, 84f, 82f, 30f), "主持人");
            if (Widgets.ButtonText(new Rect(86f, 82f, inRect.width - 86f, 32f), host?.LabelShortCap ?? "选择主持人"))
                Find.WindowStack.Add(new FloatMenu(eligible.Select(pawn => new FloatMenuOption(pawn.LabelShortCap, () =>
                { host = pawn; selected.Add(pawn); })).ToList()));
            Rect list = new Rect(0f, 122f, inRect.width, inRect.height - 182f);
            Rect view = new Rect(0f, 0f, list.width - 18f, eligible.Count * 34f);
            Widgets.BeginScrollView(list, ref scroll, view);
            for (int i = 0; i < eligible.Count; i++)
            {
                Pawn pawn = eligible[i]; bool value = selected.Contains(pawn);
                Widgets.CheckboxLabeled(new Rect(4f, i * 34f, view.width - 4f, 32f), pawn.LabelShortCap, ref value);
                if (value) selected.Add(pawn); else { selected.Remove(pawn); if (pawn == host) host = null; }
            }
            Widgets.EndScrollView();
            Widgets.Label(new Rect(0f, inRect.height - 54f, 240f, 30f), "已选 " + selected.Count + " 人，最低 " + def.minimumParticipants + " 人");
            if (Widgets.ButtonText(new Rect(inRect.width - 242f, inRect.height - 44f, 112f, 34f), "取消")) Close();
            if (Widgets.ButtonText(new Rect(inRect.width - 122f, inRect.height - 44f, 122f, 34f), "开始集合"))
            {
                if (HistoricalMemorialCeremonyService.Begin(def, map, host, selected.ToList())) Close();
            }
        }
    }

    public static class HistoricalMemorialCeremonyDebugActions
    {
        [DebugAction("HRS", "Preview King You memorial eulogy")]
        public static void PreviewKingYou() => Preview("HistoricalMemorialCeremony_KingYou", "HistoricalEulogy_KingYou");

        [DebugAction("HRS", "Preview Duke Huan memorial eulogy")]
        public static void PreviewDukeHuan() => Preview("HistoricalMemorialCeremony_DukeHuanOfZheng", "HistoricalEulogy_DukeHuanOfZheng");

        [DebugAction("HRS", "Preview Western Zhou memorial eulogy")]
        public static void PreviewWesternZhou()
        {
            string text = HistoricalMemorialCeremonyService.ResolveContributionPreview();
            Preview("HistoricalMemorialCeremony_EndOfWesternZhou", "HistoricalEulogy_EndOfWesternZhou",
                new Dictionary<string, string> { ["ContributionSummary"] = text });
        }

        private static void Preview(string ceremonyDefName, string dialogueDefName, IDictionary<string, string> overrides = null)
        {
            Map map = Find.CurrentMap;
            Pawn speaker = Find.Selector?.SelectedObjects?.OfType<Pawn>().FirstOrDefault(pawn => pawn != null
                && pawn.Faction == Faction.OfPlayer && pawn.Spawned && pawn.Map == map && !pawn.Dead);
            if (map == null || speaker == null)
            {
                Messages.Message("请先打开地图并选择一名在场的殖民者作为预览主持人。", MessageTypeDefOf.RejectInput, false);
                return;
            }
            string error = null;
            if (HistoricalCinematicManager.Current == null || !HistoricalCinematicManager.Current.TryStartBoundDialogue(
                "MemorialPreview:" + ceremonyDefName + ":" + (Find.TickManager?.TicksGame ?? 0), map, dialogueDefName,
                speaker, new[] { speaker }, false, out error, overrides))
                Messages.Message("悼词预览无法启动。" + (error.NullOrEmpty() ? string.Empty : " " + error), MessageTypeDefOf.RejectInput, false);
        }

        [DebugAction("HRS", "Inspect memorial ceremonies")]
        public static void Inspect()
        {
            foreach (HistoricalMemorialCeremonyInstance instance in GameComponent_HistoricalMemorialCeremonies.Current?.instances
                ?? new List<HistoricalMemorialCeremonyInstance>())
                Log.Message("[RimHistory] memorial id=" + instance.instanceId + " def=" + instance.ceremonyDefName + " state=" + instance.state
                    + " host=" + instance.hostNameSnapshot + " selected=" + instance.selectedParticipantIds.Count + " arrived=" + instance.arrivedParticipantIds.Count
                    + " eulogyParticipants=" + instance.eulogyParticipantIds.Count + " cells=" + string.Join(";", instance.assignedCells)
                    + " dialogue=" + (HistoricalCinematicManager.Current?.BoundDialogueState(instance.dialogueEventId)?.ToString() ?? "none")
                    + " tile=" + instance.worldTileId + " retained=" + instance.mapRetentionOwned + ".");
            foreach (HistoricalMemorialCeremonyRecord record in HistoricalMemorialCeremonyService.Records)
                Log.Message("[RimHistory] memorial record=" + record.recordId + " speaker=" + record.speakerNameSnapshot
                    + " participants=" + record.participantNameSnapshots.Count + " deaths=" + string.Join(",", record.historicalDeathYears)
                    + " tick=" + record.ceremonyGameTick + " sourceNote=" + record.sourceNoteSnapshot + ".");
        }

        [DebugAction("HRS", "Validate memorial ceremony definitions and records")]
        public static void Validate()
        {
            int errors = 0;
            foreach (HistoricalMemorialCeremonyDef def in DefDatabase<HistoricalMemorialCeremonyDef>.AllDefsListForReading)
            {
                foreach (string error in def.ConfigErrors()) { Log.Error("[RimHistory] Memorial ceremony " + def.defName + ": " + error); errors++; }
                foreach (string characterId in def.historicalCharacterIds ?? new List<string>())
                    if (!DefDatabase<HistoricalCharacterDef>.AllDefsListForReading.Any(character => character.uniqueId == characterId))
                    { Log.Error("[RimHistory] Memorial ceremony " + def.defName + " references unknown historical person " + characterId + "."); errors++; }
            }
            foreach (IGrouping<string, HistoricalMemorialCeremonyRecord> group in HistoricalMemorialCeremonyService.Records
                .Where(record => record.isFirstCompletion).GroupBy(record => record.ceremonyDefName).Where(group => group.Count() > 1))
            { Log.Error("[RimHistory] Duplicate first memorial records for " + group.Key + "."); errors++; }
            foreach (HistoricalMemorialCeremonyInstance instance in GameComponent_HistoricalMemorialCeremonies.Current?.instances
                ?? new List<HistoricalMemorialCeremonyInstance>())
            {
                if (DefDatabase<HistoricalMemorialCeremonyDef>.GetNamedSilentFail(instance.ceremonyDefName) == null)
                { Log.Error("[RimHistory] Memorial instance references missing ceremony Def " + instance.ceremonyDefName + "."); errors++; }
                if (GameComponent_HistoricalMemorialCeremonies.IsActive(instance.state) && instance.mapRetentionOwned
                    && GameComponent_HistoricalMemorialCeremonies.ResolveMap(instance) == null)
                { Log.Error("[RimHistory] Active memorial retains a missing map " + instance.instanceId + "."); errors++; }
            }
            Log.Message("[RimHistory] Memorial validation finished with " + errors + " error(s). No records were changed.");
        }
    }
}
