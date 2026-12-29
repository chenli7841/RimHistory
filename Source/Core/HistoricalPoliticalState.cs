using System.Collections.Generic;
using System.Linq;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core
{
    /// <summary>A named historical person used by narrative records without requiring a map pawn.</summary>
    public sealed class HistoricalNarrativePersonDef : Def
    {
        public string uniqueId;
        public string nationId;
        public string factionDefName;
        public List<string> aliases = new List<string>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(uniqueId)) yield return "uniqueId is required.";
            if (string.IsNullOrWhiteSpace(nationId)) yield return "nationId is required.";
            if (string.IsNullOrWhiteSpace(label)) yield return "label is required.";
            if (DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading.Count(item =>
                item != null && item.uniqueId == uniqueId) > 1)
                yield return "uniqueId must be globally unique.";
        }
    }

    public sealed class HistoricalWorldStateChange
    {
        public string changeId;
        public string type;
        public string claimId;
        public string personId;
        public string nationId;
        public string titleId;
        public string politicalStateId;
        public string politicalStateType;
        public List<string> personIds = new List<string>();
    }

    public sealed class HistoricalPoliticalStateRecord : IExposable
    {
        public string stateId;
        public string stateType;
        public string nationId;
        public string startEventId;
        public string endEventId;
        public long startTick;
        public long endTick = -1;
        public bool active;
        public List<string> personIds = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref stateId, "stateId");
            Scribe_Values.Look(ref stateType, "stateType");
            Scribe_Values.Look(ref nationId, "nationId");
            Scribe_Values.Look(ref startEventId, "startEventId");
            Scribe_Values.Look(ref endEventId, "endEventId");
            Scribe_Values.Look(ref startTick, "startTick", 0L);
            Scribe_Values.Look(ref endTick, "endTick", -1L);
            Scribe_Values.Look(ref active, "active", false);
            Scribe_Collections.Look(ref personIds, "personIds", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                personIds = (personIds ?? new List<string>()).Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct().ToList();
        }
    }

    public sealed class HistoricalTitleClaimRecord : IExposable
    {
        public string claimId;
        public string personId;
        public string nationId;
        public string titleId;
        public string startEventId;
        public string endEventId;
        public long startTick;
        public long endTick = -1;
        public bool active;

        public void ExposeData()
        {
            Scribe_Values.Look(ref claimId, "claimId");
            Scribe_Values.Look(ref personId, "personId");
            Scribe_Values.Look(ref nationId, "nationId");
            Scribe_Values.Look(ref titleId, "titleId");
            Scribe_Values.Look(ref startEventId, "startEventId");
            Scribe_Values.Look(ref endEventId, "endEventId");
            Scribe_Values.Look(ref startTick, "startTick", 0L);
            Scribe_Values.Look(ref endTick, "endTick", -1L);
            Scribe_Values.Look(ref active, "active", false);
        }
    }

    /// <summary>Persisted, lightweight claims and disputed-succession states. It never edits RimWorld diplomacy.</summary>
    public sealed class HistoricalPoliticalStateWorldComponent : WorldComponent
    {
        private List<HistoricalPoliticalStateRecord> states = new List<HistoricalPoliticalStateRecord>();
        private List<HistoricalTitleClaimRecord> claims = new List<HistoricalTitleClaimRecord>();

        public HistoricalPoliticalStateWorldComponent(World world) : base(world) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref states, "historicalPoliticalStates", LookMode.Deep);
            Scribe_Collections.Look(ref claims, "historicalTitleClaims", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                states = (states ?? new List<HistoricalPoliticalStateRecord>())
                    .Where(item => item != null && !string.IsNullOrWhiteSpace(item.stateId)).ToList();
                claims = (claims ?? new List<HistoricalTitleClaimRecord>())
                    .Where(item => item != null && !string.IsNullOrWhiteSpace(item.claimId)).ToList();
            }
        }

        public IEnumerable<HistoricalPoliticalStateRecord> ActiveStates(string nationId = null) =>
            (states ?? new List<HistoricalPoliticalStateRecord>()).Where(item => item.active
                && (string.IsNullOrWhiteSpace(nationId) || item.nationId == nationId)).ToList();

        public IEnumerable<HistoricalTitleClaimRecord> ActiveClaims(string nationId = null) =>
            (claims ?? new List<HistoricalTitleClaimRecord>()).Where(item => item.active
                && (string.IsNullOrWhiteSpace(nationId) || item.nationId == nationId)).ToList();

        /// <summary>Returns only persisted claims and political-state transitions attributed to this event.</summary>
        public List<string> DescribeChangesForEvent(string eventId)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(eventId)) return result;
            foreach (HistoricalTitleClaimRecord claim in (claims ?? new List<HistoricalTitleClaimRecord>())
                .Where(item => item != null && (item.startEventId == eventId || item.endEventId == eventId)))
            {
                HistoricalNarrativePersonDef person = DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.uniqueId == claim.personId);
                string personName = person?.label ?? claim.personId ?? "人物身份未记录";
                string action = claim.startEventId == eventId ? "新增王位主张" : "结束王位主张";
                string title = claim.titleId == "ZhouTianzi" ? "周天子之位" : claim.titleId ?? "王位";
                result.Add(action + "：" + personName + "（" + title + "）");
            }
            foreach (HistoricalPoliticalStateRecord state in (states ?? new List<HistoricalPoliticalStateRecord>())
                .Where(item => item != null && (item.startEventId == eventId || item.endEventId == eventId)))
            {
                string action = state.startEventId == eventId ? "形成政治状态" : "结束政治状态";
                string label = state.stateType == "DisputedSuccession" ? "王位继承争议" : state.stateId;
                string people = (state.personIds ?? new List<string>()).Select(id =>
                    DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading.FirstOrDefault(person => person.uniqueId == id)?.label ?? id)
                    .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToList() is List<string> names && names.Count > 0
                        ? "：" + string.Join("、", names) : string.Empty;
                result.Add(action + "：" + label + people);
            }
            return result.Distinct().ToList();
        }

        internal bool Apply(HistoricalEventInstance instance, HistoricalWorldStateChange change,
            out string error)
        {
            error = null;
            if (instance == null || change == null || string.IsNullOrWhiteSpace(change.changeId))
            { error = "change definition or stable changeId is missing."; return false; }
            if (change.type == "AddTitleClaim")
            {
                HistoricalNarrativePersonDef person = DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.uniqueId == change.personId);
                if (person == null || string.IsNullOrWhiteSpace(change.nationId)
                    || string.IsNullOrWhiteSpace(change.titleId) || string.IsNullOrWhiteSpace(change.claimId))
                { error = "AddTitleClaim requires a known personId, nationId, titleId, and claimId."; return false; }
                HistoricalTitleClaimRecord record = claims.FirstOrDefault(item => item.claimId == change.claimId);
                if (record == null)
                {
                    record = new HistoricalTitleClaimRecord
                    {
                        claimId = change.claimId,
                        personId = change.personId,
                        nationId = change.nationId,
                        titleId = change.titleId,
                        startEventId = instance.eventId,
                        startTick = instance.scheduledTick,
                        active = true
                    };
                    claims.Add(record);
                }
                else if (record.personId != change.personId || record.nationId != change.nationId
                    || record.titleId != change.titleId)
                { error = "claimId is already used by a different title claim."; return false; }
                else if (record.endTick < 0) record.active = true;
                return true;
            }
            if (change.type == "SetPoliticalState")
            {
                if (string.IsNullOrWhiteSpace(change.politicalStateId)
                    || string.IsNullOrWhiteSpace(change.politicalStateType)
                    || string.IsNullOrWhiteSpace(change.nationId)
                    || change.personIds == null || change.personIds.Count == 0
                    || change.personIds.Any(id => !DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading
                        .Any(person => person.uniqueId == id)))
                { error = "SetPoliticalState requires a stateId, state type, nationId, and known person IDs."; return false; }
                HistoricalPoliticalStateRecord record = states.FirstOrDefault(item => item.stateId == change.politicalStateId);
                if (record == null)
                {
                    record = new HistoricalPoliticalStateRecord
                    {
                        stateId = change.politicalStateId,
                        stateType = change.politicalStateType,
                        nationId = change.nationId,
                        startEventId = instance.eventId,
                        startTick = instance.scheduledTick,
                        active = true
                    };
                    states.Add(record);
                }
                else if (record.nationId != change.nationId || record.stateType != change.politicalStateType)
                { error = "stateId is already used by a different political state."; return false; }
                else if (record.endTick < 0) record.active = true;
                record.personIds = (record.personIds ?? new List<string>()).Concat(change.personIds)
                    .Distinct().ToList();
                return true;
            }
            if (change.type == "EndPoliticalState")
            {
                HistoricalPoliticalStateRecord record = states.FirstOrDefault(item => item.stateId == change.politicalStateId);
                if (record == null) { error = "EndPoliticalState references an unknown stateId."; return false; }
                if (record.active)
                {
                    record.active = false;
                    record.endEventId = instance.eventId;
                    record.endTick = instance.scheduledTick;
                }
                return true;
            }
            if (change.type == "EndTitleClaim")
            {
                HistoricalTitleClaimRecord record = claims.FirstOrDefault(item => item.claimId == change.claimId);
                if (record == null) { error = "EndTitleClaim references an unknown claimId."; return false; }
                if (record.active)
                {
                    record.active = false;
                    record.endEventId = instance.eventId;
                    record.endTick = instance.scheduledTick;
                }
                return true;
            }
            error = "Unsupported world state change type '" + change.type + "'.";
            return false;
        }

        public string DescribeNation(string nationId)
        {
            List<HistoricalTitleClaimRecord> activeClaims = ActiveClaims(nationId).ToList();
            List<HistoricalPoliticalStateRecord> activeStates = ActiveStates(nationId).ToList();
            if (activeClaims.Count == 0 && activeStates.Count == 0) return string.Empty;
            string title = activeStates.Any(item => item.stateType == "DisputedSuccession")
                ? "政治状态：二王并立" : "政治状态：王位继承记录";
            List<string> people = activeClaims.Select(claim =>
            {
                HistoricalNarrativePersonDef person = DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.uniqueId == claim.personId);
                return person?.label ?? claim.personId;
            }).Distinct().ToList();
            return title + (people.Count > 0 ? "\n王位主张者：" + string.Join("、", people) : string.Empty);
        }
    }
}
