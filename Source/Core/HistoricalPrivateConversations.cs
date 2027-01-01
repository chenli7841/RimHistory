using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public sealed class HistoricalPrivateConversationLineDef
    {
        public string speakerRole;
        public string text;
    }

    public sealed class HistoricalPrivateConversationDef : Def
    {
        public string eventId = "HE_ZhengWuGongAccession";
        public string topicId;
        public string conditionKey;
        public List<HistoricalPrivateConversationLineDef> lines = new List<HistoricalPrivateConversationLineDef>();
        public int lineIntervalTicks = 360;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (topicId.NullOrEmpty()) yield return "topicId is required.";
            if (conditionKey.NullOrEmpty()) yield return "conditionKey is required.";
            if (lines == null || lines.Count < 2) yield return "A private conversation requires at least two dialogue lines.";
            foreach (HistoricalPrivateConversationLineDef line in lines ?? new List<HistoricalPrivateConversationLineDef>())
                if (line == null || (line.speakerRole != "HistoricalCharacter" && line.speakerRole != "PrimaryColonist")
                    || line.text.NullOrEmpty()) yield return "Conversation lines require a supported speaker role and text.";
            if (lineIntervalTicks < 60) yield return "lineIntervalTicks must be at least 60.";
        }
    }

    public sealed class HistoricalPrivateConversationRuntime : IExposable
    {
        public string conversationInstanceId;
        public string activeDefName;
        public Pawn colonist;
        public string state = "Unavailable";
        public string contextSnapshot;
        public IntVec3 meetingCell = IntVec3.Invalid;
        public int currentLineIndex;
        public int nextLineTick = -1;
        public int offeredTick = -1;
        public int startedTick = -1;
        public int completedTick = -1;
        public string interruptionReason;
        public List<string> completedTopicIds = new List<string>();
        public List<string> transcript = new List<string>();
        public List<string> displayedLineIds = new List<string>();
        public List<HistoricalCharacterKnowledgeRecord> knowledge = new List<HistoricalCharacterKnowledgeRecord>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref conversationInstanceId, "conversationInstanceId");
            Scribe_Values.Look(ref activeDefName, "activeDefName");
            Scribe_References.Look(ref colonist, "colonist");
            Scribe_Values.Look(ref state, "state", "Unavailable");
            Scribe_Values.Look(ref contextSnapshot, "contextSnapshot");
            Scribe_Values.Look(ref meetingCell, "meetingCell", IntVec3.Invalid);
            Scribe_Values.Look(ref currentLineIndex, "currentLineIndex", 0);
            Scribe_Values.Look(ref nextLineTick, "nextLineTick", -1);
            Scribe_Values.Look(ref offeredTick, "offeredTick", -1);
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref completedTick, "completedTick", -1);
            Scribe_Values.Look(ref interruptionReason, "interruptionReason");
            Scribe_Collections.Look(ref completedTopicIds, "completedTopicIds", LookMode.Value);
            Scribe_Collections.Look(ref transcript, "transcript", LookMode.Value);
            Scribe_Collections.Look(ref displayedLineIds, "displayedLineIds", LookMode.Value);
            Scribe_Collections.Look(ref knowledge, "knowledge", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                completedTopicIds = completedTopicIds ?? new List<string>();
                transcript = transcript ?? new List<string>();
                displayedLineIds = displayedLineIds ?? new List<string>();
                knowledge = (knowledge ?? new List<HistoricalCharacterKnowledgeRecord>()).Where(item => item != null).ToList();
            }
        }
    }

    public sealed class HistoricalCharacterKnowledgeRecord : IExposable
    {
        public string historicalCharacterId;
        public string factId;
        public string knowledgeSource;
        public string conversationDefName;
        public int learnedTick = -1;
        public bool confirmed;
        public void ExposeData()
        {
            Scribe_Values.Look(ref historicalCharacterId, "historicalCharacterId");
            Scribe_Values.Look(ref factId, "factId");
            Scribe_Values.Look(ref knowledgeSource, "knowledgeSource");
            Scribe_Values.Look(ref conversationDefName, "conversationDefName");
            Scribe_Values.Look(ref learnedTick, "learnedTick", -1);
            Scribe_Values.Look(ref confirmed, "confirmed", false);
        }
    }

    public static class HistoricalPrivateConversationService
    {
        public const string EventId = "HE_ZhengWuGongAccession";
        private static int lastTick;

        public static void ShowMenu(HistoricalEventInstance instance, Map map)
        {
            if (instance?.eventId != EventId || map == null || map.Disposed) return;
            List<HistoricalPrivateConversationDef> available = Available(instance);
            if (available.Count == 0)
            {
                Messages.Message("当前没有满足条件的私人历史对白主题。", MessageTypeDefOf.NeutralEvent, false);
                return;
            }
            Find.WindowStack.Add(new FloatMenu(available.Select(def => new FloatMenuOption(def.label, () => ShowColonists(instance, map, def))).ToList()));
        }

        public static string Describe(HistoricalEventInstance instance)
        {
            if (instance?.eventId != EventId) return "此事件没有私人对白。";
            if (instance.accessionScene == null || instance.accessionScene.phase < 7 || instance.accessionScene.phase > 8)
                return "私人对白只在即位礼结束后的交流时段开放。未参加对白不会影响历史事件进程。";
            List<HistoricalPrivateConversationDef> available = Available(instance);
            HistoricalPrivateConversationRuntime runtime = instance.accessionScene.privateConversation;
            string status = runtime == null || runtime.state.NullOrEmpty() ? "尚未安排" : runtime.state;
            if (available.Count == 0)
            {
                string completed = runtime?.completedTopicIds?.Count > 0
                    ? "\n已完成主题：" + string.Join("、", runtime.completedTopicIds.Select(TopicLabel)) : string.Empty;
                string requirements = string.Join("\n", DefDatabase<HistoricalPrivateConversationDef>.AllDefsListForReading
                    .Where(def => def != null && def.eventId == instance.eventId
                        && (runtime?.completedTopicIds == null || !runtime.completedTopicIds.Contains(def.topicId)))
                    .GroupBy(def => def.topicId).Select(group => "· " + group.First().label + "：" + RequirementHint(group.First().conditionKey)));
                return "当前状态：" + status + completed + "\n暂时没有可安排的主题。\n" + requirements
                    + "\n对白只读取当前存档中已记录的实际经历。";
            }
            return "当前状态：" + status + "\n可安排主题\n" + string.Join("\n", available.Select(def => "· " + def.label))
                + "\n选择主题和殖民者后，双方会在地图上靠近交谈。对白以气泡播放并收录到历史剧情记录。";
        }

        public static string ButtonLabel(HistoricalEventInstance instance)
        {
            int count = Available(instance).Count;
            return count > 0 ? "安排私人历史对白（" + count + "项可选）" : "私人历史对白（暂无可选主题）";
        }

        private static string TopicLabel(string topicId) => DefDatabase<HistoricalPrivateConversationDef>.AllDefsListForReading
            .FirstOrDefault(def => def != null && def.topicId == topicId)?.label ?? topicId;

        private static string RequirementHint(string conditionKey)
        {
            switch (conditionKey)
            {
                case "HuanBuried": case "HuanStoneBuried": case "HuanRecovered": return "需要当前存档记录郑桓公遗骸的收殓或安葬经历";
                case "EnemyBurial": return "需要当前存档记录至少一名原骊山之变敌方士兵已完成安葬";
                case "VillagePartial": case "VillageFull": return "需要村民实际抵达并入住，建成蓝图本身不算入住";
                case "Responsibility": return "需要郑武公即位事件正式结算";
                case "MealMeat": case "MealVegetarian": case "MealUnknown": case "MealFine": return "需要郑武公实际吃下宴席食物";
                default: return "需要对应的实际事件记录";
            }
        }

        public static void Tick(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime scene, Map map, int now)
        {
            if (instance?.eventId != EventId || scene == null || map == null || map.Disposed) return;
            HistoricalPrivateConversationRuntime conversation = scene.privateConversation;
            if (conversation == null || conversation.state != "Preparing" && conversation.state != "Active") return;
            if (conversation.conversationInstanceId.NullOrEmpty()) conversation.conversationInstanceId = Guid.NewGuid().ToString("N");
            if (now == lastTick || now % 30 != 0) return;
            lastTick = now;
            HistoricalPrivateConversationDef def = DefDatabase<HistoricalPrivateConversationDef>.GetNamedSilentFail(conversation.activeDefName);
            Pawn historical = scene.successor;
            Pawn colonist = conversation.colonist;
            if (def == null || historical == null || historical.Dead || historical.Downed || !historical.Spawned
                || colonist == null || colonist.Dead || colonist.Downed || !colonist.Spawned || colonist.Map != map
                || scene.phase < 7 || scene.phase > 8
                || HealthAIUtility.ShouldSeekMedicalRest(colonist)
                || CivilianLife.DangerAt(map, historical.Position) != CivilianDanger.Safe
                || CivilianLife.DangerAt(map, colonist.Position) != CivilianDanger.Safe)
            {
                conversation.state = "Interrupted";
                conversation.interruptionReason = "参与者或历史场景已不可继续";
                conversation.transcript.Add("对白中断：参与者或历史场景已不可继续。");
                return;
            }
            if (!conversation.meetingCell.IsValid || !conversation.meetingCell.InBounds(map) || !conversation.meetingCell.Standable(map))
            {
                conversation.meetingCell = def.topicId == "OrdinaryHomes"
                    ? FindVillageMeetingCell(map, historical, colonist) : FindMeetingCell(map, historical, colonist);
                if (!conversation.meetingCell.IsValid)
                {
                    conversation.state = "Interrupted";
                    conversation.interruptionReason = "找不到安全且可达的会面地点";
                    conversation.transcript.Add("对白中断：找不到安全且可达的会面地点。");
                    return;
                }
            }
            if (colonist.CurJob?.playerForced == true
                && (colonist.CurJob.def != JobDefOf.Goto || colonist.CurJob.targetA.Cell != conversation.meetingCell))
            {
                conversation.state = "Interrupted";
                conversation.interruptionReason = "殖民者接受了玩家的其他直接指令";
                conversation.transcript.Add("对白中断：殖民者接受了玩家的其他直接指令。");
                return;
            }
            if (historical.Position.DistanceTo(conversation.meetingCell) > 1) TryMove(historical, conversation.meetingCell);
            if (colonist.Position.DistanceTo(conversation.meetingCell) > 1) TryMove(colonist, conversation.meetingCell);
            if (historical.Position.DistanceTo(colonist.Position) > 3) return;
            if (conversation.state == "Preparing")
            {
                conversation.state = "Active";
                conversation.startedTick = now;
                conversation.nextLineTick = now;
            }
            if (now < conversation.nextLineTick || conversation.currentLineIndex >= def.lines.Count) return;
            HistoricalPrivateConversationLineDef line = def.lines[conversation.currentLineIndex];
            Pawn speaker = line.speakerRole == "HistoricalCharacter" ? historical : colonist;
            bool displayed = HistoricalAccessionDialogueService.PlayPrivateConversationLine(instance, speaker,
                line.text, def.topicId, conversation.currentLineIndex, conversation.contextSnapshot);
            if (!displayed) return;
            string lineId = def.defName + ":" + conversation.currentLineIndex;
            if (!conversation.displayedLineIds.Contains(lineId)) conversation.displayedLineIds.Add(lineId);
            conversation.transcript.Add(speaker.LabelShortCap + "：" + line.text);
            conversation.currentLineIndex++;
            conversation.nextLineTick = now + def.lineIntervalTicks;
            if (conversation.currentLineIndex >= def.lines.Count)
            {
                conversation.state = "Completed";
                conversation.completedTick = now;
                if (!conversation.completedTopicIds.Contains(def.topicId)) conversation.completedTopicIds.Add(def.topicId);
                string factId = def.conditionKey switch
                {
                    "HuanBuried" => "HistoricalBodyBuried:historical.zheng.huan",
                    "HuanStoneBuried" => "HistoricalBodyEntombed:historical.zheng.huan",
                    "HuanRecovered" => "HistoricalBodyRecovered:historical.zheng.huan",
                    "EnemyBurial" => "EnemySoldierBuried",
                    "VillagePartial" => "HistoricalVillagePopulationReached:partial",
                    "VillageFull" => "HistoricalVillagePopulationReached:full",
                    _ => null
                };
                if (!factId.NullOrEmpty() && !conversation.knowledge.Any(item => item.factId == factId))
                    conversation.knowledge.Add(new HistoricalCharacterKnowledgeRecord
                    {
                        historicalCharacterId = "historical.zheng.wu", factId = factId,
                        knowledgeSource = def.conditionKey == "EnemyBurial" ? "ReportedByColonist" : "ScriptedHistoricalReport",
                        conversationDefName = def.defName, learnedTick = now, confirmed = true
                    });
                historical.jobs?.StopAll(false, true);
                colonist.jobs?.StopAll(false, true);
            }
        }

        private static List<HistoricalPrivateConversationDef> Available(HistoricalEventInstance instance)
        {
            HistoricalAccessionSceneRuntime scene = instance?.accessionScene;
            if (scene == null || !scene.started || scene.phase < 7 || scene.phase > 8 || scene.successor == null
                || scene.successor.Dead || !scene.successor.Spawned) return new List<HistoricalPrivateConversationDef>();
            HistoricalPrivateConversationRuntime runtime = scene.privateConversation ?? (scene.privateConversation = new HistoricalPrivateConversationRuntime());
            if (runtime.state == "Preparing" || runtime.state == "Active" || runtime.completedTopicIds.Count >= 3)
                return new List<HistoricalPrivateConversationDef>();
            return DefDatabase<HistoricalPrivateConversationDef>.AllDefsListForReading.Where(def => def != null && def.eventId == instance.eventId
                && !runtime.completedTopicIds.Contains(def.topicId) && Condition(instance, def.conditionKey)).ToList();
        }

        private static bool Condition(HistoricalEventInstance instance, string key)
        {
            HistoricalAccessionSceneRuntime scene = instance.accessionScene;
            List<string> branches = scene.performance?.selectedBranches ?? new List<string>();
            switch (key)
            {
                case "HuanBuried": return branches.Contains("HuanBuried") && !HasStoneSarcophagus();
                case "HuanStoneBuried": return branches.Contains("HuanBuried") && HasStoneSarcophagus();
                case "HuanRecovered": return branches.Contains("HuanRecovered");
                case "EnemyBurial": return instance.historicalBurial?.burialRecords?.Any(record => record != null
                    && record.hasCompletedBurial && !record.isSpecialHistoricalPerson
                    && record.originalBattleSideId?.EndsWith(":lishan_quanrong", StringComparison.Ordinal) == true) == true;
                case "VillagePartial": return CurrentSettledVillageCount(instance) is > 0 and < 16;
                case "VillageFull": return CurrentSettledVillageCount(instance) >= 16;
                case "Responsibility": return instance.resultApplied;
                case "MealMeat": return MatchesLatestMeal(instance, record => record.tier == HistoricalBanquetMealTier.Lavish && record.composition == HistoricalMealComposition.Meat);
                case "MealVegetarian": return MatchesLatestMeal(instance, record => record.tier == HistoricalBanquetMealTier.Lavish && record.composition == HistoricalMealComposition.Vegetarian);
                case "MealUnknown": return MatchesLatestMeal(instance, record => record.tier == HistoricalBanquetMealTier.Lavish
                    && (record.composition == HistoricalMealComposition.Mixed || record.composition == HistoricalMealComposition.Unknown));
                case "MealFine": return MatchesLatestMeal(instance, record => record.tier == HistoricalBanquetMealTier.Fine);
                default: return false;
            }
        }

        private static bool MatchesLatestMeal(HistoricalEventInstance instance, Func<HistoricalBanquetMealRecord, bool> predicate)
        {
            int successorId = instance?.accessionScene?.successor?.thingIDNumber ?? -1;
            HistoricalBanquetMealRecord latest = instance?.accessionScene?.banquet?.records?
                .Where(record => record != null && record.pawnId == successorId && record.consumedCount > 0)
                .OrderByDescending(record => record.consumedTick).FirstOrDefault();
            return latest != null && predicate(latest);
        }

        private static bool HasStoneSarcophagus()
        {
            HistoricalCeremonialBurialRecord record = HistoricalCeremonialBurialService.RecordFor("historical.zheng.huan");
            ThingDef stuff = record?.formalBurialCompleted == true && !record.mainSarcophagusStuffDefName.NullOrEmpty()
                ? DefDatabase<ThingDef>.GetNamedSilentFail(record.mainSarcophagusStuffDefName) : null;
            return stuff?.stuffProps?.categories?.Any(category => category?.defName == "Stony") == true;
        }

        private static int CurrentSettledVillageCount(HistoricalEventInstance instance)
        {
            Map map = instance?.accessionScene?.successor?.Map;
            if (map == null || map.Disposed) return 0;
            return (instance.accessionScene.residents ?? new List<Pawn>()).Concat(map.mapPawns.AllPawnsSpawned)
                .Where(pawn => pawn != null && pawn.Spawned && pawn.Map == map && !pawn.Dead
                    && CivilianResidentIdentity.IsCivilianResident(pawn)
                    && CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord record)
                    && record.HasEverCompletedArrival).Distinct().Count();
        }

        private static void ShowColonists(HistoricalEventInstance instance, Map map, HistoricalPrivateConversationDef def)
        {
            List<Pawn> colonists = map.mapPawns.FreeColonists.Where(pawn => pawn != null && !pawn.Dead && !pawn.Downed
                && pawn.Spawned && pawn.Map == map && !pawn.InMentalState && !HealthAIUtility.ShouldSeekMedicalRest(pawn)).ToList();
            if (colonists.Count == 0) { Messages.Message("当前没有能够参加交谈的殖民者。", MessageTypeDefOf.NeutralEvent, false); return; }
            Find.WindowStack.Add(new FloatMenu(colonists.Select(pawn => new FloatMenuOption(pawn.LabelShortCap,
                () => Start(instance, map, def, pawn))).ToList()));
        }

        private static void Start(HistoricalEventInstance instance, Map map, HistoricalPrivateConversationDef def, Pawn colonist)
        {
            if (!Available(instance).Contains(def) || colonist == null || colonist.Dead || colonist.Downed || !colonist.Spawned)
            { Messages.Message("私人对白条件已变化，无法开始。", MessageTypeDefOf.NeutralEvent, false); return; }
            HistoricalPrivateConversationRuntime runtime = instance.accessionScene.privateConversation
                ?? (instance.accessionScene.privateConversation = new HistoricalPrivateConversationRuntime());
            runtime.activeDefName = def.defName;
            runtime.conversationInstanceId = Guid.NewGuid().ToString("N");
            runtime.colonist = colonist;
            runtime.state = "Preparing";
            runtime.contextSnapshot = "条件=" + def.conditionKey + "; 当前存档事件=" + instance.eventId
                + "; 已实际选择殖民者=" + colonist.LabelShortCap;
            runtime.meetingCell = def.topicId == "OrdinaryHomes"
                ? FindVillageMeetingCell(map, instance.accessionScene.successor, colonist)
                : FindMeetingCell(map, instance.accessionScene.successor, colonist);
            runtime.currentLineIndex = 0;
            runtime.nextLineTick = -1;
            runtime.offeredTick = Find.TickManager?.TicksGame ?? 0;
            runtime.startedTick = -1;
            runtime.completedTick = -1;
            runtime.interruptionReason = null;
            runtime.transcript.Clear();
            runtime.displayedLineIds.Clear();
            if (!runtime.meetingCell.IsValid) { runtime.state = "Interrupted"; Messages.Message("找不到双方都能到达的会面位置。", MessageTypeDefOf.NeutralEvent, false); return; }
            Messages.Message("已安排“" + def.label + "”主题交谈。殖民者仍可被玩家征召或改派工作。", MessageTypeDefOf.PositiveEvent, false);
        }

        private static IntVec3 FindMeetingCell(Map map, Pawn first, Pawn second)
        {
            if (map == null || first == null || second == null || !first.Spawned || !second.Spawned) return IntVec3.Invalid;
            List<IntVec3> cells = GenRadial.RadialCellsAround(first.Position, 8f, true).Where(cell => cell.InBounds(map) && cell.Standable(map)
                && !cell.Fogged(map) && cell.GetDangerFor(first, map) == Danger.None
                && cell.GetDangerFor(second, map) == Danger.None
                && first.CanReach(cell, PathEndMode.OnCell, Danger.Some)
                && second.CanReach(cell, PathEndMode.OnCell, Danger.Some))
                .OrderBy(cell => cell.DistanceToSquared(first.Position) + cell.DistanceToSquared(second.Position)).ToList();
            return cells.Count == 0 ? IntVec3.Invalid : cells[0];
        }

        private static IntVec3 FindVillageMeetingCell(Map map, Pawn first, Pawn second)
        {
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> cells = layouts?.GetZoneCells(map, "zw_village_activity_area")?.Where(cell => cell.InBounds(map)
                && cell.Standable(map) && !cell.Fogged(map) && cell.GetDangerFor(first, map) == Danger.None
                && cell.GetDangerFor(second, map) == Danger.None && first.CanReach(cell, PathEndMode.OnCell, Danger.Some)
                && second.CanReach(cell, PathEndMode.OnCell, Danger.Some)).ToList() ?? new List<IntVec3>();
            return cells.OrderBy(cell => cell.DistanceToSquared(first.Position) + cell.DistanceToSquared(second.Position))
                .Select(cell => (IntVec3?)cell).FirstOrDefault() ?? IntVec3.Invalid;
        }

        private static void TryMove(Pawn pawn, IntVec3 cell)
        {
            if (pawn?.CurJob?.def == JobDefOf.Goto && pawn.CurJob.targetA.Cell == cell) return;
            if (pawn?.jobs?.curDriver != null && pawn.CurJob?.playerForced == true) return;
            pawn?.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), JobTag.Misc);
        }
    }
}
