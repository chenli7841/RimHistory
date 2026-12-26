using LudeonTK;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalPersonalNamePoolDef : Def
    {
        public List<string> personalNames = new List<string>();
        public List<string> allowedHistoricalStateIds = new List<string>();
    }

    public sealed class HistoricalGratitudeTemplateDef : Def
    {
        public string letterTitle;
        public string letterBody;
        public float selectionWeight = 1f;
        public bool requiresPersonalName;
        public bool requiresHomeland;
        public bool requiresFamilyBackground;
        public bool requiresCrossFactionRelief;
        public int minimumAge;
        public int maximumAge = 200;
        public List<string> allowedHistoricalStateIds = new List<string>();
        public List<string> requiredStoryTypes = new List<string>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (letterTitle.NullOrEmpty()) yield return "letterTitle is required.";
            if (letterBody.NullOrEmpty()) yield return "letterBody is required.";
            if (selectionWeight < 0f) yield return "selectionWeight cannot be negative.";
            if (maximumAge < minimumAge) yield return "maximumAge must be greater than minimumAge.";
        }
    }

    public sealed class HistoricalGratitudeStoryRecord : IExposable
    {
        public string storyId;
        public string historicalEventId;
        public string historicalBattleId;
        public string battleInstanceId;
        public string reliefInstanceId;
        public string patientPersistentId;
        public string historicalStateId;
        public string originalBattleSideId;
        public int historicalYear;
        public int evacuationGameTick = -1;
        public string militaryRoleNameSnapshot;
        public string personalNameSnapshot;
        public string homelandDescription;
        public string occupationDescription;
        public string familyDescription;
        public string aspirationDescription;
        public string recipientPawnId;
        public string recipientNameSnapshot;
        public string templateDefName;
        public string resolvedLetterTitle;
        public string resolvedLetterBody;
        public bool letterAttempted;
        public bool letterSent;

        public void ExposeData()
        {
            Scribe_Values.Look(ref storyId, "storyId");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId");
            Scribe_Values.Look(ref historicalBattleId, "historicalBattleId");
            Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref reliefInstanceId, "reliefInstanceId");
            Scribe_Values.Look(ref patientPersistentId, "patientPersistentId");
            Scribe_Values.Look(ref historicalStateId, "historicalStateId");
            Scribe_Values.Look(ref originalBattleSideId, "originalBattleSideId");
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0);
            Scribe_Values.Look(ref evacuationGameTick, "evacuationGameTick", -1);
            Scribe_Values.Look(ref militaryRoleNameSnapshot, "militaryRoleNameSnapshot");
            Scribe_Values.Look(ref personalNameSnapshot, "personalNameSnapshot");
            Scribe_Values.Look(ref homelandDescription, "homelandDescription");
            Scribe_Values.Look(ref occupationDescription, "occupationDescription");
            Scribe_Values.Look(ref familyDescription, "familyDescription");
            Scribe_Values.Look(ref aspirationDescription, "aspirationDescription");
            Scribe_Values.Look(ref recipientPawnId, "recipientPawnId");
            Scribe_Values.Look(ref recipientNameSnapshot, "recipientNameSnapshot");
            Scribe_Values.Look(ref templateDefName, "templateDefName");
            Scribe_Values.Look(ref resolvedLetterTitle, "resolvedLetterTitle");
            Scribe_Values.Look(ref resolvedLetterBody, "resolvedLetterBody");
            Scribe_Values.Look(ref letterAttempted, "letterAttempted", false);
            Scribe_Values.Look(ref letterSent, "letterSent", false);
        }
    }

    internal static class HistoricalGratitudeService
    {
        private const int TicksPerHour = 2500;
        private static readonly string[] familyBackgrounds =
        {
            "家中有年迈父母", "家中有等待归来的妻子", "家中有年幼的孩子",
            "家中有兄弟姊妹", "离家已经很久", "希望回乡照料家人"
        };
        private static readonly string[] aspirations =
        {
            "返回故乡", "重新耕种", "照料年迈父母", "与家人团聚", "继续原本的手艺",
            "希望故乡免受战乱", "希望能够安稳度日", "希望不再经历战争"
        };
        private static readonly string[] occupations = { "耕种", "照料牲畜", "制作农具", "守卫村落" };

        public static void OnPatientSuccessfullyEvacuated(HistoricalEventInstance instance,
            HistoricalReliefInstance relief, HistoricalReliefPatientRecord patient)
        {
            if (instance == null || relief == null || patient == null || !patient.receivedPlayerTreatment
                || !patient.successfullyEvacuated || patient.gratitudeEligibilityProcessed) return;
            patient.gratitudeEligibilityProcessed = true;
            RimHistorySettings settings = RimHistory.RimHistoryMod.CurrentSettings;
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (settings == null || !settings.EnableGratitudeLetters || legacy == null) return;

            int frequency = Math.Max(0, Math.Min(2, settings.GratitudeFrequency));
            int maxPerBattle = frequency == 0 ? 1 : frequency == 2 ? 5 : 3;
            int intervalTicks = 6 * TicksPerHour;
            int now = Find.TickManager?.TicksAbs ?? 0;
            if (relief.gratitudeLettersSent >= maxPerBattle)
            {
                patient.gratitudeSkippedByLimit = true;
                return;
            }
            if (relief.lastGratitudeLetterTick >= 0 && now - relief.lastGratitudeLetterTick < intervalTicks)
            {
                patient.gratitudeSkippedByInterval = true;
                return;
            }

            bool guaranteedFirst = settings.GuaranteeFirstLifetimeGratitude
                && !legacy.GratitudeStories.Any(story => story.letterSent);
            double chance = frequency == 0 ? 0.05 : frequency == 2 ? 0.30 : 0.15;
            bool selected = guaranteedFirst || StableRandom(patient.patientPersistentId, relief.reliefId).NextDouble() < chance;
            patient.gratitudeSelected = selected;
            if (!selected) return;

            HistoricalGratitudeStoryRecord story = BuildStory(instance, relief, patient, legacy, settings);
            if (story == null || !legacy.AddGratitudeStory(story))
            {
                Log.Warning("[RimHistory] Could not create a unique gratitude story for "
                    + (patient.patientPersistentId ?? "unknown patient") + ".");
                return;
            }
            patient.gratitudeStoryCreated = true;
            patient.gratitudeStoryId = story.storyId;
            if (SendLetter(story))
            {
                story.letterAttempted = true;
                story.letterSent = true;
                patient.gratitudeLetterAttempted = true;
                patient.gratitudeLetterSent = true;
                relief.gratitudeLettersSent++;
                relief.lastGratitudeLetterTick = now;
            }
            else
            {
                story.letterAttempted = true;
                patient.gratitudeLetterAttempted = true;
                Log.Warning("[RimHistory] Gratitude story was archived, but its Letter could not be sent. " + story.storyId);
            }
            legacy.EvaluateGratitudeStoryAchievements(story);
        }

        public static void SettleReliefThoughts(HistoricalEventInstance instance, HistoricalReliefInstance relief,
            HistoricalReliefReport report)
        {
            WorldComponent_HumanitarianLegacy legacy = WorldComponent_HumanitarianLegacy.Current;
            if (instance == null || relief == null || report == null || legacy == null
                || legacy.HasSettledReliefThoughts(relief.reliefId)) return;
            if (RimHistory.RimHistoryMod.CurrentSettings?.EnableReliefThoughts == false)
            {
                legacy.MarkReliefThoughtsSettled(relief.reliefId);
                return;
            }

            foreach (HistoricalReliefDoctorReport doctorReport in report.doctors ?? new List<HistoricalReliefDoctorReport>())
            {
                Pawn doctor = doctorReport?.doctor;
                if (doctor == null || doctor.Destroyed || doctor.Dead || doctor.Faction?.IsPlayer != true) continue;
                string doctorId = doctor.GetUniqueLoadID();
                if (legacy.HasSettledReliefThoughts(relief.reliefId, doctorId)) continue;
                List<HistoricalReliefPatientRecord> treated = (relief.patients ?? new List<HistoricalReliefPatientRecord>())
                    .Where(patient => patient != null && patient.doctorTreatmentRecords?.Any(record =>
                        record?.doctor == doctor && record.effectiveTreatments > 0) == true).ToList();
                if (treated.Count == 0) continue;
                if (doctor.needs?.mood?.thoughts?.memories == null)
                {
                    legacy.MarkReliefThoughtsSettled(relief.reliefId, doctorId);
                    continue;
                }
                List<HistoricalReliefPatientRecord> saved = treated.Where(patient =>
                    patient.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment).ToList();
                int sideCount = saved.Select(patient => patient.originalBattleSideId)
                    .Where(side => !side.NullOrEmpty()).Distinct().Count();
                string thoughtDefName = null;
                if (report.successfullyEvacuatedPatients >= 30 && saved.Count >= 5)
                    thoughtDefName = "HRS_ReliefHopeInTroubledTimes";
                else if (sideCount >= 2)
                    thoughtDefName = "HRS_ReliefWithoutDistinction";
                else if (saved.Count > 0)
                    thoughtDefName = "HRS_ReliefLifeContinues";
                else
                    thoughtDefName = "HRS_ReliefDidMyBest";
                ApplyHighestReliefThought(doctor, thoughtDefName);
                legacy.MarkReliefThoughtsSettled(relief.reliefId, doctorId);
            }
            legacy.MarkReliefThoughtsSettled(relief.reliefId);
        }

        private static void ApplyHighestReliefThought(Pawn pawn, string newDefName)
        {
            int newRank = ThoughtRank(newDefName);
            MemoryThoughtHandler memories = pawn.needs.mood.thoughts.memories;
            List<Thought_Memory> existing = memories.Memories.Where(memory =>
                ThoughtRank(memory?.def?.defName) > 0).ToList();
            int currentRank = existing.Select(memory => ThoughtRank(memory.def.defName)).DefaultIfEmpty(0).Max();
            if (currentRank > newRank) return;
            foreach (Thought_Memory memory in existing) memories.RemoveMemory(memory);
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(newDefName);
            if (def == null)
            {
                Log.Error("[RimHistory] Missing historical relief ThoughtDef " + newDefName + ".");
                return;
            }
            Thought_Memory thought = ThoughtMaker.MakeThought(def) as Thought_Memory;
            if (thought != null) memories.TryGainMemory(thought);
        }

        private static int ThoughtRank(string defName) => defName switch
        {
            "HRS_ReliefDidMyBest" => 1,
            "HRS_ReliefLifeContinues" => 2,
            "HRS_ReliefWithoutDistinction" => 3,
            "HRS_ReliefHopeInTroubledTimes" => 4,
            "HRS_Burial_RestInPeaceMood" => 1,
            "HRS_Burial_RespectTheDeadMood" => 2,
            "HRS_Burial_NoSidesMood" => 3,
            "HRS_Burial_BattlefieldCalmMood" => 4,
            "HRS_Burial_LifeAndDeathMood" => 5,
            _ => 0
        };

        public static bool IsHumanitarianThought(string defName) => ThoughtRank(defName) > 0;
        public static int HumanitarianThoughtRank(string defName) => ThoughtRank(defName);

        private static HistoricalGratitudeStoryRecord BuildStory(HistoricalEventInstance instance,
            HistoricalReliefInstance relief, HistoricalReliefPatientRecord patient,
            WorldComponent_HumanitarianLegacy legacy, RimHistorySettings settings)
        {
            string stateId = patient.historicalStateId;
            int age = patient.hasBiologicalAgeSnapshot ? (int)patient.biologicalAgeSnapshot : 30;
            System.Random random = StableRandom(patient.patientPersistentId, "story");
            string personalName = settings.EnablePersonalIdentityReveal
                ? patient.personalNameSnapshot ?? PickPersonalName(stateId, random) : null;
            string homeland = HomelandFor(stateId, random);
            string occupation = occupations[random.Next(occupations.Length)];
            string family = age >= 25 ? familyBackgrounds[random.Next(familyBackgrounds.Length)] : "离家已经很久";
            string aspiration = aspirations[random.Next(aspirations.Length)];
            bool crossFaction = (relief.patients ?? new List<HistoricalReliefPatientRecord>())
                .Where(item => item?.state == HistoricalReliefPatientState.Evacuated && item.receivedPlayerTreatment)
                .Select(item => item.originalBattleSideId).Where(id => !id.NullOrEmpty()).Distinct().Count() >= 2;
            string doctorName = patient.doctorTreatmentRecords?.Where(record => record?.effectiveTreatments > 0)
                .OrderByDescending(record => record.effectiveTreatments).Select(record =>
                    record.doctorNameSnapshot ?? record.doctor?.Name?.ToStringShort ?? record.doctor?.LabelShortCap)
                .FirstOrDefault(name => !name.NullOrEmpty()) ?? "殖民者的医疗团队";
            string eventName = instance.Definition?.label ?? instance.eventId ?? "历史战役";
            string stateLabel = StateLabel(stateId);
            string role = patient.militaryRoleNameSnapshot.NullOrEmpty() ? "历史士兵" : patient.militaryRoleNameSnapshot;
            HashSet<string> storyTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (age >= 45) storyTypes.Add("VeteranSoldier");
            if (age < 30) storyTypes.Add("YoungConscript");
            if (family.Contains("年迈父母")) storyTypes.Add("ElderlyParents");
            if (family.Contains("妻子")) storyTypes.Add("WifeAtHome");
            if (family.Contains("孩子")) storyTypes.Add("YoungChildren");
            if (occupation == "耕种") storyTypes.Add("Farmer");
            if (occupation == "照料牲畜") storyTypes.Add("Herdsman");
            if (occupation == "制作农具") storyTypes.Add("Artisan");
            if (crossFaction) storyTypes.Add("CrossFactionRelief");

            List<HistoricalGratitudeTemplateDef> candidates = DefDatabase<HistoricalGratitudeTemplateDef>.AllDefsListForReading
                .Where(template => TemplateEligible(template, stateId, age, personalName, homeland, family,
                    crossFaction, storyTypes)).ToList();
            if (candidates.Count == 0)
                candidates = DefDatabase<HistoricalGratitudeTemplateDef>.AllDefsListForReading
                    .Where(template => template.defName == "HRS_Gratitude_Generic").ToList();
            HistoricalGratitudeTemplateDef chosen = WeightedTemplate(candidates, random);
            if (chosen == null) return null;
            string body = ResolveTokens(chosen.letterBody, eventName, instance, role, stateLabel,
                personalName, homeland, occupation, family, aspiration, doctorName);
            string title = ResolveTokens(chosen.letterTitle, eventName, instance, role, stateLabel,
                personalName, homeland, occupation, family, aspiration, doctorName);
            if (body.Contains("{") || body.Contains("}") || title.Contains("{") || title.Contains("}"))
            {
                HistoricalGratitudeTemplateDef fallback = DefDatabase<HistoricalGratitudeTemplateDef>.GetNamedSilentFail("HRS_Gratitude_Generic");
                if (fallback == null) return null;
                chosen = fallback;
                body = ResolveTokens(fallback.letterBody, eventName, instance, role, stateLabel,
                    null, homeland, occupation, family, aspiration, doctorName);
                title = fallback.letterTitle;
            }
            if (!body.Contains("成功离开战场") && !body.Contains("已经离开了战场")
                && !body.Contains("已经离开战场"))
                body += "\n\n我已经成功离开战场。";
            string patientId = patient.patientPersistentId.NullOrEmpty()
                ? patient.pawn?.GetUniqueLoadID() ?? "unknown" : patient.patientPersistentId;
            string storyId = "HistoricalGratitude:" + relief.reliefId + ":" + patientId;
            return new HistoricalGratitudeStoryRecord
            {
                storyId = storyId,
                historicalEventId = instance.eventId,
                historicalBattleId = instance.eventId,
                battleInstanceId = relief.reliefId,
                reliefInstanceId = relief.reliefId,
                patientPersistentId = patientId,
                historicalStateId = stateId,
                originalBattleSideId = patient.originalBattleSideId,
                historicalYear = HistoricalCalendar.YearBceAt(instance.scheduledTick),
                evacuationGameTick = Find.TickManager?.TicksAbs ?? -1,
                militaryRoleNameSnapshot = role,
                personalNameSnapshot = personalName,
                homelandDescription = homeland,
                occupationDescription = occupation,
                familyDescription = family,
                aspirationDescription = aspiration,
                recipientPawnId = patient.doctorTreatmentRecords?.Where(record => record?.effectiveTreatments > 0)
                    .OrderByDescending(record => record.effectiveTreatments)
                    .Select(record => record?.doctorPersistentId).FirstOrDefault(id => !id.NullOrEmpty()),
                recipientNameSnapshot = doctorName,
                templateDefName = chosen.defName,
                resolvedLetterTitle = title,
                resolvedLetterBody = body
            };
        }

        private static bool TemplateEligible(HistoricalGratitudeTemplateDef template, string stateId, int age,
            string personalName, string homeland, string family, bool crossFaction, HashSet<string> storyTypes)
        {
            if (template == null || age < template.minimumAge || age > template.maximumAge
                || (template.requiresPersonalName && personalName.NullOrEmpty())
                || (template.requiresHomeland && homeland.NullOrEmpty())
                || (template.requiresFamilyBackground && family.NullOrEmpty())
                || (template.requiresCrossFactionRelief && !crossFaction)) return false;
            if (template.allowedHistoricalStateIds?.Count > 0 && !template.allowedHistoricalStateIds.Contains(stateId)) return false;
            return (template.requiredStoryTypes ?? new List<string>()).All(storyTypes.Contains);
        }

        private static HistoricalGratitudeTemplateDef WeightedTemplate(List<HistoricalGratitudeTemplateDef> candidates,
            System.Random random)
        {
            if (candidates == null || candidates.Count == 0) return null;
            float total = candidates.Sum(template => Math.Max(0f, template.selectionWeight));
            if (total <= 0f) return candidates[0];
            double value = random.NextDouble() * total;
            foreach (HistoricalGratitudeTemplateDef template in candidates)
            {
                value -= Math.Max(0f, template.selectionWeight);
                if (value <= 0d) return template;
            }
            return candidates[candidates.Count - 1];
        }

        private static string PickPersonalName(string stateId, System.Random random)
        {
            List<HistoricalPersonalNamePoolDef> pools = DefDatabase<HistoricalPersonalNamePoolDef>.AllDefsListForReading
                .Where(pool => pool.personalNames?.Count > 0 && (pool.allowedHistoricalStateIds?.Count == 0
                    || pool.allowedHistoricalStateIds.Contains(stateId))).ToList();
            List<string> names = pools.SelectMany(pool => pool.personalNames ?? new List<string>())
                .Where(name => !name.NullOrEmpty()).Distinct().ToList();
            return names.Count == 0 ? null : names[random.Next(names.Count)];
        }

        private static string HomelandFor(string stateId, System.Random random)
        {
            if (stateId == "Quanrong") return random.Next(2) == 0 ? "边境聚落" : "故乡的牧地";
            string[] homes = stateId == "Zheng"
                ? new[] { "郑国河谷中的村庄", "郑国城邑附近的村落", "郑国平原上的农耕村落" }
                : stateId == "Shen" ? new[] { "申国山间聚落", "申国边境村落" }
                : stateId == "Zeng" ? new[] { "缯国山地村落", "缯国河谷村庄" }
                : new[] { "王畿附近的村落", "河谷中的村庄", "平原上的农耕村落", "城邑附近的居民点" };
            return homes[random.Next(homes.Length)];
        }

        private static string StateLabel(string stateId) => stateId switch
        {
            "Zhou" => "周王室",
            "Zheng" => "郑国",
            "Shen" => "申国",
            "Zeng" => "缯国",
            "Quanrong" => "犬戎",
            _ => "历史战事中的一方"
        };

        private static string ResolveTokens(string text, string eventName, HistoricalEventInstance instance,
            string role, string stateLabel, string personalName, string homeland, string occupation,
            string family, string aspiration, string doctorName)
        {
            string result = text ?? string.Empty;
            Dictionary<string, string> values = new Dictionary<string, string>
            {
                ["eventName"] = Safe(eventName, "历史战役"),
                ["historicalYear"] = "公元前" + HistoricalCalendar.YearBceAt(instance?.scheduledTick ?? 0) + "年",
                ["militaryRole"] = Safe(role, "历史士兵"),
                ["historicalState"] = Safe(stateLabel, "历史战事中的一方"),
                ["personalName"] = Safe(personalName, "这名士兵"),
                ["homeland"] = Safe(homeland, "故乡的村落"),
                ["occupation"] = Safe(occupation, "普通劳作者"),
                ["familyBackground"] = Safe(family, "家人"),
                ["aspiration"] = Safe(aspiration, "希望能够安稳度日"),
                ["doctorName"] = Safe(doctorName, "殖民者的医疗团队")
            };
            foreach (KeyValuePair<string, string> value in values)
                result = result.Replace("{" + value.Key + "}", value.Value);
            return result.Trim();
        }

        private static string Safe(string value, string fallback) => value.NullOrEmpty() ? fallback : value;

        private static bool SendLetter(HistoricalGratitudeStoryRecord story)
        {
            if (story == null || Find.LetterStack == null || story.resolvedLetterTitle.NullOrEmpty()
                || story.resolvedLetterBody.NullOrEmpty()) return false;
            ChoiceLetter letter = LetterMaker.MakeLetter(story.resolvedLetterTitle, story.resolvedLetterBody,
                LetterDefOf.PositiveEvent, (Faction)null, (Quest)null);
            if (letter == null) return false;
            Find.LetterStack.ReceiveLetter(letter);
            return true;
        }

        private static System.Random StableRandom(string first, string second)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char character in (first ?? string.Empty) + "|" + (second ?? string.Empty))
                {
                    hash ^= character;
                    hash *= 16777619;
                }
                return new System.Random((int)(hash & 0x7fffffff));
            }
        }

        public static void PreviewTemplate(string defName)
        {
            HistoricalGratitudeTemplateDef template = DefDatabase<HistoricalGratitudeTemplateDef>.GetNamedSilentFail(defName);
            if (template == null) { Log.Warning("[RimHistory] Gratitude template not found: " + defName); return; }
            HistoricalEventInstance mockInstance = new HistoricalEventInstance { eventId = "HE_LishanBattle", scheduledTick = 0 };
            string title = ResolveTokens(template.letterTitle, "骊山之变", mockInstance, "王室步卒", "周王室",
                "石", "王畿附近的村落", "耕种", "家中有年迈父母", "返回故乡", "医者");
            string body = ResolveTokens(template.letterBody, "骊山之变", mockInstance, "王室步卒", "周王室",
                "石", "王畿附近的村落", "耕种", "家中有年迈父母", "返回故乡", "医者");
            ChoiceLetter letter = LetterMaker.MakeLetter(title, body, LetterDefOf.PositiveEvent, (Faction)null, (Quest)null);
            if (letter != null) Find.LetterStack?.ReceiveLetter(letter);
        }
    }

    internal static class HistoricalReliefThoughtDebugActions
    {
        [DebugAction("HRS", "Inspect gratitude for selected patient")]
        public static void InspectSelectedPatient()
        {
            Pawn pawn = Find.Selector?.SelectedObjects?.OfType<Pawn>().FirstOrDefault();
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                .FirstOrDefault(item => item?.humanitarianRelief?.patients?.Any(patient => patient?.pawn == pawn) == true);
            HistoricalReliefPatientRecord patient = instance?.humanitarianRelief?.patients?.FirstOrDefault(item => item?.pawn == pawn);
            if (patient == null) { Log.Message("[RimHistory] Selected pawn is not an HRS patient."); return; }
            HistoricalReliefInstance relief = instance.humanitarianRelief;
            RimHistorySettings settings = RimHistory.RimHistoryMod.CurrentSettings;
            int frequency = Math.Max(0, Math.Min(2, settings?.GratitudeFrequency ?? 1));
            int maxPerBattle = frequency == 0 ? 1 : frequency == 2 ? 5 : 3;
            int remaining = Math.Max(0, maxPerBattle - (relief?.gratitudeLettersSent ?? 0));
            string templateName = WorldComponent_HumanitarianLegacy.Current?.GratitudeStories
                .FirstOrDefault(story => story.storyId == patient.gratitudeStoryId)?.templateDefName ?? "none";
            Log.Message("[RimHistory] Gratitude patient=" + patient.patientPersistentId + " event=" + instance.eventId
                + " state=" + patient.historicalStateId + " side=" + patient.originalBattleSideId
                + " evacuated=" + patient.successfullyEvacuated + " processed=" + patient.gratitudeEligibilityProcessed
                + " selected=" + patient.gratitudeSelected + " limit=" + patient.gratitudeSkippedByLimit
                + " interval=" + patient.gratitudeSkippedByInterval + " story=" + patient.gratitudeStoryId
                + " storyCreated=" + patient.gratitudeStoryCreated + " name=" + patient.personalNameSnapshot
                + " template=" + templateName
                + " sent=" + patient.gratitudeLetterSent + " battleLetters=" + remaining
                + " capSkipped=" + patient.gratitudeSkippedByLimit + " intervalSkipped="
                + patient.gratitudeSkippedByInterval + ".");
        }

        [DebugAction("HRS", "Preview gratitude letter: generic")]
        public static void PreviewGeneric() => HistoricalGratitudeService.PreviewTemplate("HRS_Gratitude_Generic");
        [DebugAction("HRS", "Preview gratitude letter: personal name")]
        public static void PreviewPersonalName() => HistoricalGratitudeService.PreviewTemplate("HRS_Gratitude_PersonalName");
        [DebugAction("HRS", "Preview gratitude letter: family")]
        public static void PreviewFamily() => HistoricalGratitudeService.PreviewTemplate("HRS_Gratitude_ElderlyParents");
        [DebugAction("HRS", "Preview gratitude letter: young soldier")]
        public static void PreviewYoung() => HistoricalGratitudeService.PreviewTemplate("HRS_Gratitude_YoungSoldier");
        [DebugAction("HRS", "Preview gratitude letter: veteran")]
        public static void PreviewVeteran() => HistoricalGratitudeService.PreviewTemplate("HRS_Gratitude_Veteran");
        [DebugAction("HRS", "Preview gratitude letter: cross-side relief")]
        public static void PreviewCrossSide() => HistoricalGratitudeService.PreviewTemplate("HRS_Gratitude_CrossFaction");
        [DebugAction("HRS", "Preview gratitude letter: ordinary life")]
        public static void PreviewOrdinaryLife() => HistoricalGratitudeService.PreviewTemplate("HRS_Gratitude_OrdinaryLife");

        [DebugAction("HRS", "Inspect relief thought settlement")]
        public static void InspectThoughtSettlement()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                .FirstOrDefault(item => item?.humanitarianRelief != null);
            HistoricalReliefInstance relief = instance?.humanitarianRelief;
            if (relief == null) { Log.Message("[RimHistory] No historical relief instance exists."); return; }
            Log.Message("[RimHistory] Relief thoughts event=" + instance.eventId + " report=" + relief.reliefId
                + " settled=" + (WorldComponent_HumanitarianLegacy.Current?.HasSettledReliefThoughts(relief.reliefId) ?? false)
                + " saved=" + (relief.report?.successfullyEvacuatedPatients ?? 0) + " treated=" + relief.patientsTendedByPlayer + ".");
            foreach (HistoricalReliefDoctorReport doctorReport in relief.report?.doctors ?? new List<HistoricalReliefDoctorReport>())
            {
                Pawn doctor = doctorReport?.doctor;
                if (doctor == null) continue;
                List<HistoricalReliefPatientRecord> contributions = (relief.patients ?? new List<HistoricalReliefPatientRecord>())
                    .Where(patient => patient?.doctorTreatmentRecords?.Any(record =>
                        record?.doctor == doctor && record.effectiveTreatments > 0) == true).ToList();
                List<HistoricalReliefPatientRecord> saved = contributions.Where(patient =>
                    patient.state == HistoricalReliefPatientState.Evacuated && patient.receivedPlayerTreatment).ToList();
                List<string> sides = saved.Select(patient => patient.originalBattleSideId)
                    .Where(side => !side.NullOrEmpty()).Distinct().ToList();
                string tier = relief.report.successfullyEvacuatedPatients >= 30 && saved.Count >= 5
                    ? "HRS_ReliefHopeInTroubledTimes" : sides.Count >= 2 ? "HRS_ReliefWithoutDistinction"
                    : saved.Count > 0 ? "HRS_ReliefLifeContinues" : "HRS_ReliefDidMyBest";
                List<string> currentThoughts = doctor.needs?.mood?.thoughts?.memories?.Memories
                    .Where(memory => memory?.def?.defName?.StartsWith("HRS_Relief", StringComparison.Ordinal) == true)
                    .Select(memory => memory.def.defName).Distinct().ToList() ?? new List<string>();
                string current = currentThoughts.Count > 0 ? string.Join(",", currentThoughts) : "none";
                Log.Message("[RimHistory] Relief mood colonist=" + doctor.GetUniqueLoadID() + " name="
                    + (doctor.Name?.ToStringShort ?? doctor.LabelShortCap) + " effectivePatients=" + contributions.Count
                    + " savedPatients=" + saved.Count + " battleSides=" + string.Join(",", sides)
                    + " selected=" + tier + " current=" + current + " settled="
                    + (WorldComponent_HumanitarianLegacy.Current?.HasSettledReliefThoughts(relief.reliefId,
                        doctor.GetUniqueLoadID()) ?? false) + ".");
            }
        }
    }
}
