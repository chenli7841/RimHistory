using System.Runtime.CompilerServices;
using HarmonyLib;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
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
        private WeatherDef weatherBeforeEvent;
        private static readonly ConditionalWeakTable<Map, ActiveEclipseMarker> activeMaps =
            new ConditionalWeakTable<Map, ActiveEclipseMarker>();

        private sealed class ActiveEclipseMarker { }

        public AbnormalLunarEclipseMapComponent(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            SetActive(map, eventActive);
            if (IsMarked() && !eventActive) ClearStaleDarkness();
            if (IsMarked() && nextMorningCheckTick <= 0)
                nextMorningCheckTick = FindMorningTick(Find.TickManager?.TicksAbs ?? 0);
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (!IsMarked() || Find.TickManager == null) return;

            long now = Find.TickManager.TicksAbs;
            if (!eventActive) ClearStaleDarkness();
            if (eventActive && now >= eventEndTick)
            {
                EndDarkness(now);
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
            Scribe_Defs.Look(ref weatherBeforeEvent, "abnormalLunarEclipseWeatherBeforeEvent");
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
            GameConditionDef darknessDef = DefDatabase<GameConditionDef>.GetNamedSilentFail(
                "HR_AbnormalLunarEclipseDarkness");
            if (darknessDef == null)
            {
                Log.Warning("[RimHistory] Could not start the abnormal lunar eclipse on Tile " + (int)map.Tile
                    + " because GameConditionDef 'HR_AbnormalLunarEclipseDarkness' is unavailable.");
                eventActive = true;
                eventEndTick = now + (24 - EventStartHour + MorningHour) * TicksPerHour;
                return;
            }

            int duration = (int)(eventEndTick - now);
            weatherBeforeEvent = map.weatherManager?.CurWeatherPerceived;
            if (IsAbnormalLunarEclipseWeather(weatherBeforeEvent))
                weatherBeforeEvent = WeatherDefOf.Clear;
            GameCondition condition = GameConditionMaker.MakeCondition(darknessDef, duration);
            map.gameConditionManager.RegisterCondition(condition);
            if (darknessDef.weatherDef != null && map.weatherManager != null)
            {
                // Registering the condition normally selects its forced weather
                // on the next weather-manager update. Transition explicitly as
                // well so the visual darkness begins at the scheduled hour.
                map.weatherManager.TransitionTo(darknessDef.weatherDef);
                map.weatherManager.ResetSkyTargetLerpCache();
            }
            else
            {
                Log.Warning("[RimHistory] The abnormal lunar eclipse condition has no weather definition on Tile "
                    + (int)map.Tile + ".");
            }
            eventActive = true;
            SetActive(map, true);
            Log.Message("[RimHistory] Began an abnormal lunar eclipse on Tile " + (int)map.Tile
                + " with weather " + darknessDef.weatherDef?.defName + ".");
        }

        private void EndDarkness(long now)
        {
            GameConditionDef darknessDef = DefDatabase<GameConditionDef>.GetNamedSilentFail(
                "HR_AbnormalLunarEclipseDarkness");
            GameCondition activeCondition = darknessDef == null
                ? null : map.gameConditionManager?.GetActiveCondition(darknessDef);
            activeCondition?.End();

            WeatherDef restoreWeather = weatherBeforeEvent ?? WeatherDefOf.Clear;
            if (IsAbnormalLunarEclipseWeather(restoreWeather))
                restoreWeather = WeatherDefOf.Clear;
            if (map.weatherManager != null && restoreWeather != null)
            {
                map.weatherManager.TransitionTo(restoreWeather);
                map.weatherManager.ResetSkyTargetLerpCache();
            }

            eventActive = false;
            SetActive(map, false);
            announcedForTonight = false;
            eventStartTick = 0;
            eventEndTick = 0;
            weatherBeforeEvent = null;
            nextMorningCheckTick = now + TicksPerDay;
            Log.Message("[RimHistory] Ended the abnormal lunar eclipse on Tile "
                + (map.Tile.Valid ? (int)map.Tile : -1) + " and restored weather "
                + restoreWeather?.defName + ".");
        }

        private static bool IsAbnormalLunarEclipseWeather(WeatherDef weather) =>
            weather != null && weather.defName == "HR_AbnormalLunarEclipseWeather";

        internal static bool IsActiveOn(Map targetMap) =>
            targetMap != null && activeMaps.TryGetValue(targetMap, out _);

        private static void SetActive(Map targetMap, bool active)
        {
            if (targetMap == null) return;
            if (active)
            {
                if (!activeMaps.TryGetValue(targetMap, out _))
                    activeMaps.Add(targetMap, new ActiveEclipseMarker());
            }
            else activeMaps.Remove(targetMap);
        }

        private void ClearStaleDarkness()
        {
            bool changed = false;
            GameConditionDef darknessDef = DefDatabase<GameConditionDef>.GetNamedSilentFail(
                "HR_AbnormalLunarEclipseDarkness");
            GameCondition activeCondition = darknessDef == null
                ? null : map.gameConditionManager?.GetActiveCondition(darknessDef);
            if (activeCondition != null)
            {
                activeCondition.End();
                changed = true;
            }
            if (IsAbnormalLunarEclipseWeather(map.weatherManager?.CurWeatherPerceived))
            {
                map.weatherManager.TransitionTo(WeatherDefOf.Clear);
                changed = true;
            }
            if (changed)
            {
                SetActive(map, false);
                map.weatherManager?.ResetSkyTargetLerpCache();
                weatherBeforeEvent = null;
                Log.Warning("[RimHistory] Removed stale abnormal lunar eclipse condition/weather on Tile "
                    + (map.Tile.Valid ? (int)map.Tile : -1) + ".");
            }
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

    /// <summary>Boosts only local light contributions during an abnormal lunar eclipse.</summary>
    [HarmonyPatch]
    internal static class AbnormalLunarEclipseLocalLightPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return typeof(GlowGrid).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "GetAccumulatedGlowAt");
        }

        private static void Postfix(Map ___map, ref Color32 __result)
        {
            if (!AbnormalLunarEclipseMapComponent.IsActiveOn(___map)) return;
            RimHistorySettings settings = RimHistoryMod.CurrentSettings;
            if (settings == null) return;
            Color light = __result;
            if (light.maxColorComponent <= 0f) return;
            Color.RGBToHSV(light, out float hue, out float saturation, out float value);
            saturation = Mathf.Clamp01(saturation * settings.AbnormalEclipseLightSaturation);
            value = Mathf.Clamp01(value * settings.AbnormalEclipseLightBrightness);
            Color adjusted = Color.HSVToRGB(hue, saturation, value);
            adjusted.a = light.a;
            __result = adjusted;
        }
    }

    /// <summary>Lets eclipse shadows stay readable without brightening unlit terrain.</summary>
    [HarmonyPatch(typeof(SkyManager), "CurrentSkyTarget")]
    internal static class AbnormalLunarEclipseShadowPatch
    {
        private static void Postfix(Map ___map, ref SkyTarget __result)
        {
            if (!AbnormalLunarEclipseMapComponent.IsActiveOn(___map)) return;
            RimHistorySettings settings = RimHistoryMod.CurrentSettings;
            if (settings == null) return;
            SkyColorSet colors = __result.colors;
            Color shadow = colors.shadow;
            float alpha = shadow.a;
            shadow *= settings.AbnormalEclipseShadowBrightness;
            shadow.a = alpha;
            colors.shadow = shadow;
            __result.colors = colors;
        }
    }
}
