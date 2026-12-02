using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Uses the editable reign table and omits generated faction group names in the faction window.</summary>
    [HarmonyPatch(typeof(MainTabWindow_Factions), "DoWindowContents")]
    internal static class EasternZhouHistoricalRulerPatch
    {
        private const string TargetScenario = "先秦";
        private const string TimelineFileName = "EasternZhouRulerTimeline.xml";
        private static readonly HashSet<string> EasternZhouFactionDefs = new HashSet<string>
        {
            "Faction_Royal", "Faction_Zheng", "Faction_Qin", "Faction_Chu",
            "Faction_Jin", "Faction_Qi", "Faction_Lu", "Faction_Wei", "Faction_Locals", "Faction_CivilOutlanderUnion"
        };

        private static readonly Dictionary<string, List<RulerRecord>> RulersByFaction =
            new Dictionary<string, List<RulerRecord>>();
        private static DateTime lastWriteTimeUtc;
        private static bool hasLoadedTimeline;
        private static bool warnedMissingTimeline;
        private static int lastAppliedYearBce = int.MinValue;

        private static void Prefix()
        {
            ApplyForCurrentYear(true);
        }

        internal static void ApplyForCurrentYearIfNeeded()
        {
            if (Find.Scenario == null || Find.Scenario.name != TargetScenario)
            {
                lastAppliedYearBce = int.MinValue;
                return;
            }
            int currentYearBce = HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0);
            if (currentYearBce != lastAppliedYearBce)
                ApplyForCurrentYear(false);
        }

        internal static void RefreshCurrentHistoricalRulers() => ApplyForCurrentYear(true);

        private static void ApplyForCurrentYear(bool force)
        {
            if (Find.Scenario == null || Find.Scenario.name != TargetScenario
                || Find.World?.factionManager == null) return;

            int currentYearBce = HistoricalCalendar.YearBceAt(Find.TickManager?.TicksAbs ?? 0);
            if (!force && currentYearBce == lastAppliedYearBce) return;

            LoadTimelineIfChanged();
            foreach (Faction faction in Find.World.factionManager.AllFactionsListForReading)
            {
                if (faction?.def == null || !EasternZhouFactionDefs.Contains(faction.def.defName)) continue;

                // These freeform names are procedurally generated and aren't part of the historical faction identity.
                faction.Name = string.Empty;

                if (faction.leader == null) continue;
                RulersByFaction.TryGetValue(faction.def.defName, out List<RulerRecord> rulers);
                RulerRecord currentRuler = rulers?.Find(ruler => ruler.IsActiveIn(currentYearBce));
                HistoricalCharacterDef deceasedRuler = currentRuler == null ? null
                    : DefDatabase<HistoricalCharacterDef>.AllDefsListForReading.FirstOrDefault(character =>
                        character.factionDef == faction.def && character.fullName == currentRuler.Name
                        && HistoricalEventManager.Current?.IsHistoricalCharacterDead(character.uniqueId) == true);
                if (deceasedRuler != null)
                    currentRuler = rulers.Where(ruler => ruler.AccessionYearBce < currentRuler.AccessionYearBce)
                        .OrderByDescending(ruler => ruler.AccessionYearBce).FirstOrDefault();
                string historicalName = currentRuler?.Name ?? string.Empty;
                if (faction.leader.Name?.ToStringFull != historicalName)
                    faction.leader.Name = new NameSingle(historicalName, false);
            }
            lastAppliedYearBce = currentYearBce;
        }

        private static void LoadTimelineIfChanged()
        {
            string root = RimHistory.RimHistoryMod.ModRootDirectory;
            if (string.IsNullOrEmpty(root)) return;
            string path = Path.Combine(root, "About", TimelineFileName);
            if (!File.Exists(path))
            {
                if (!warnedMissingTimeline)
                {
                    Log.Warning("[RimHistory] Historical ruler template not found at " + path + ".");
                    warnedMissingTimeline = true;
                }
                return;
            }

            DateTime writeTime = File.GetLastWriteTimeUtc(path);
            if (hasLoadedTimeline && writeTime == lastWriteTimeUtc) return;

            try
            {
                XmlDocument document = new XmlDocument { XmlResolver = null };
                document.Load(path);
                Dictionary<string, List<RulerRecord>> parsed = new Dictionary<string, List<RulerRecord>>();
                XmlNodeList factionNodes = document.DocumentElement?.SelectNodes("Faction");
                foreach (XmlNode node in factionNodes ?? new XmlDocument().ChildNodes)
                {
                    XmlElement factionElement = node as XmlElement;
                    string factionDefName = factionElement?.GetAttribute("defName");
                    if (string.IsNullOrWhiteSpace(factionDefName)
                        || !EasternZhouFactionDefs.Contains(factionDefName)) continue;

                    List<RulerRecord> factionRulers = new List<RulerRecord>();
                    foreach (XmlNode rulerNode in factionElement.SelectNodes("Ruler"))
                    {
                        XmlElement rulerElement = rulerNode as XmlElement;
                        string name = rulerElement?.GetAttribute("name")?.Trim();
                        if (string.IsNullOrWhiteSpace(name)
                            || !int.TryParse(rulerElement.GetAttribute("accessionYearBCE"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out int accessionYearBce)
                            || !int.TryParse(rulerElement.GetAttribute("abdicationYearBCE"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out int abdicationYearBce)
                            || abdicationYearBce > accessionYearBce) continue;

                        factionRulers.Add(new RulerRecord(name, accessionYearBce, abdicationYearBce));
                    }
                    parsed[factionDefName] = factionRulers;
                }

                RulersByFaction.Clear();
                foreach (KeyValuePair<string, List<RulerRecord>> entry in parsed)
                    RulersByFaction.Add(entry.Key, entry.Value);
                lastWriteTimeUtc = writeTime;
                hasLoadedTimeline = true;
                Log.Message("[RimHistory] Loaded historical ruler timeline for "
                    + RulersByFaction.Count + " Eastern Zhou faction(s).");
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not read historical ruler timeline: "
                    + exception.GetBaseException().Message);
            }
        }

        private sealed class RulerRecord
        {
            public readonly string Name;
            public readonly int AccessionYearBce;
            public readonly int AbdicationYearBce;

            public RulerRecord(string name, int accessionYearBce, int abdicationYearBce)
            {
                Name = name;
                AccessionYearBce = accessionYearBce;
                AbdicationYearBce = abdicationYearBce;
            }

            public bool IsActiveIn(int yearBce) =>
                yearBce <= AccessionYearBce && yearBce >= AbdicationYearBce;
        }
    }

    [HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
    internal static class EasternZhouHistoricalRulerYearPatch
    {
        private static void Postfix() =>
            EasternZhouHistoricalRulerPatch.ApplyForCurrentYearIfNeeded();
    }
}
