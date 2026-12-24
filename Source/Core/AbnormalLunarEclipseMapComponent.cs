using RimWorld;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Schedules harmless unnatural-darkness nights on marked tiles.</summary>
    public sealed class AbnormalLunarEclipseMapComponent : MapComponent
    {
        private const int TicksPerHour = 2500;
        private const int TicksPerDay = GenDate.TicksPerDay;
        private const int MorningHour = 6;
        private const int EventStartHour = 20;
        private const float DailyEventChance = 0.4f;

        private long nextMorningCheckTick;
        private long eventStartTick;
        private long eventEndTick;
        private bool announcedForTonight;
        private bool eventActive;

        public AbnormalLunarEclipseMapComponent(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            if (IsMarked() && nextMorningCheckTick <= 0)
                nextMorningCheckTick = FindMorningTick(Find.TickManager?.TicksAbs ?? 0);
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (!IsMarked() || Find.TickManager == null) return;

            long now = Find.TickManager.TicksAbs;
            if (eventActive && now >= eventEndTick)
            {
                eventActive = false;
                announcedForTonight = false;
                eventStartTick = 0;
                eventEndTick = 0;
                nextMorningCheckTick = now + TicksPerDay;
            }

            if (announcedForTonight && !eventActive && now >= eventStartTick)
                BeginDarkness(now);

            if (nextMorningCheckTick > 0 && now >= nextMorningCheckTick && !announcedForTonight)
            {
                nextMorningCheckTick = now + TicksPerDay;
                if (Rand.Chance(DailyEventChance))
                    AnnounceTonight(now);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nextMorningCheckTick, "abnormalLunarEclipseNextMorningCheckTick", 0L);
            Scribe_Values.Look(ref eventStartTick, "abnormalLunarEclipseEventStartTick", 0L);
            Scribe_Values.Look(ref eventEndTick, "abnormalLunarEclipseEventEndTick", 0L);
            Scribe_Values.Look(ref announcedForTonight, "abnormalLunarEclipseAnnouncedForTonight", false);
            Scribe_Values.Look(ref eventActive, "abnormalLunarEclipseEventActive", false);
        }

        private bool IsMarked()
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsAbnormalLunarEclipseTile((int)map.Tile) == true;
        }

        private void AnnounceTonight(long now)
        {
            announcedForTonight = true;
            eventStartTick = now + (EventStartHour - MorningHour) * TicksPerHour;
            eventEndTick = eventStartTick + (24 - EventStartHour + MorningHour) * TicksPerHour;
            Find.LetterStack?.ReceiveLetter("异常月食将至",
                "今晚入夜后，天空可能陷入异常黑暗。天亮时黑暗将自行消散，殖民者不会因此受伤。",
                LetterDefOf.NeutralEvent, (LookTargets)null);
            Log.Message("[RimHistory] Announced an abnormal lunar eclipse on Tile " + (int)map.Tile + ".");
        }

        private void BeginDarkness(long now)
        {
            GameConditionDef darknessDef = DefDatabase<GameConditionDef>.GetNamedSilentFail("UnnaturalDarkness");
            if (darknessDef == null)
            {
                Log.Warning("[RimHistory] Could not start the abnormal lunar eclipse on Tile " + (int)map.Tile
                    + " because the Anomaly UnnaturalDarkness condition is unavailable.");
                eventActive = true;
                eventEndTick = now + (24 - EventStartHour + MorningHour) * TicksPerHour;
                return;
            }

            int duration = (int)(eventEndTick - now);
            GameCondition condition = GameConditionMaker.MakeCondition(darknessDef, duration);
            map.gameConditionManager.RegisterCondition(condition);
            eventActive = true;
            Log.Message("[RimHistory] Began an abnormal lunar eclipse on Tile " + (int)map.Tile + ".");
        }

        private long FindMorningTick(long fromTick)
        {
            int dayTick = GenLocalDate.DayTick(map);
            int morningTick = MorningHour * TicksPerHour;
            int untilMorning = (morningTick - dayTick + TicksPerDay) % TicksPerDay;
            if (untilMorning == 0) untilMorning = TicksPerDay;
            return fromTick + untilMorning;
        }
    }
}
