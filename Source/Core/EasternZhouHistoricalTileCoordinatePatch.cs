using HarmonyLib;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Adds the inverse-projected historical coordinate to the selected world tile description.</summary>
    [HarmonyPatch(typeof(WorldInspectPane), "get_TileInspectString")]
    internal static class EasternZhouHistoricalTileCoordinatePatch
    {
        private static void Postfix(ref string __result)
        {
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            if (settings == null || Find.World?.grid?.Surface == null || Find.WorldSelector == null) return;

            int tileId = (int)Find.WorldSelector.SelectedTile;
            if (tileId < 0 || tileId >= Find.World.grid.TilesCount) return;

            EasternZhouMapLocation pass = EasternZhouPassTileRenderer.GetPassAtTile(tileId);
            if (pass != null)
            {
                Tile selectedTile = Find.World.grid.Surface.Tiles[tileId];
                string biome = selectedTile?.PrimaryBiome?.LabelCap ?? "地标";
                __result = biome + "\n" + (__result ?? string.Empty);
            }

            try
            {
                Vector2 gameCoordinate = Find.World.grid.Surface.LongLatOf(tileId);
                var historical = new AzimuthalEquidistantProjection(settings.centerLatitude, settings.centerLongitude)
                    .ToHistoricalCoordinate(gameCoordinate.y, gameCoordinate.x, settings.scaleFactor);
                string latitudeDirection = historical.historicalLatitude >= 0d ? "N" : "S";
                string longitudeDirection = historical.historicalLongitude >= 0d ? "E" : "W";
                __result = (__result ?? string.Empty) + "\n历史坐标（比例 "
                    + settings.scaleFactor.ToString("0.##", CultureInfo.InvariantCulture) + "×）："
                    + System.Math.Abs(historical.historicalLatitude).ToString("0.00000", CultureInfo.InvariantCulture)
                    + "°" + latitudeDirection + " "
                    + System.Math.Abs(historical.historicalLongitude).ToString("0.00000", CultureInfo.InvariantCulture)
                    + "°" + longitudeDirection;
            }
            catch (System.Exception exception)
            {
                Log.Warning("[RimHistory] Could not calculate the selected tile's historical coordinate: " + exception.Message);
            }

            var riverNames = Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.GetRiverDisplayNames(tileId);
            if (riverNames != null && riverNames.Count > 0)
                __result = (__result ?? string.Empty) + "\n河流：" + string.Join("、", riverNames);

            var roadNames = Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.GetRoadDisplayNames(tileId);
            if (roadNames != null && roadNames.Count > 0)
                __result = (__result ?? string.Empty) + "\n道路：" + string.Join("、", roadNames);

            var worldComponent = Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<string> specialElements = new List<string>();
            if (worldComponent?.IsPsychicSerenityTile(tileId) == true) specialElements.Add("心灵抚慰");
            if (worldComponent?.IsRestfulSanctuaryTile(tileId) == true) specialElements.Add("安眠之地");
            if (worldComponent?.IsWildlifeSanctuaryTile(tileId) == true) specialElements.Add("动物圣地");
            if (worldComponent?.IsMineralizedForestTile(tileId) == true) specialElements.Add("矿化森林");
            if (worldComponent?.IsRareFaunaHabitatTile(tileId) == true) specialElements.Add("珍兽栖息地");
            if (worldComponent?.IsPerpetualShieldTile(tileId) == true) specialElements.Add("永久护盾");
            if (worldComponent?.IsEternalTornadoTile(tileId) == true) specialElements.Add("永恒龙卷风");
            if (worldComponent?.IsMeteorConvergenceTile(tileId) == true) specialElements.Add("陨石汇聚");
            if (worldComponent?.IsPsychicSanctuaryTile(tileId) == true) specialElements.Add("心灵庇护");
            if (worldComponent?.IsAbnormalLunarEclipseTile(tileId) == true) specialElements.Add("异常月食");
            if (worldComponent?.IsEnlightenedLandTile(tileId) == true) specialElements.Add("启慧之地");
            if (worldComponent?.IsPeriodicWildlifeRageTile(tileId) == true) specialElements.Add("周期狂暴");
            if (worldComponent?.IsLandOfDevotionTile(tileId) == true) specialElements.Add("长情之地");
            if (worldComponent?.IsEnduringKnowledgeTile(tileId) == true) specialElements.Add("智识长存");
            if (worldComponent?.IsWindDriedLandTile(tileId) == true) specialElements.Add("风干之地");
            if (worldComponent?.IsExplosiveLandTile(tileId) == true) specialElements.Add("爆裂之地");
            if (worldComponent?.IsChargeResonanceTile(tileId) == true) specialElements.Add("电荷共振之地");
            if (worldComponent?.IsBeastResponseTile(tileId) == true) specialElements.Add("万兽响应之地");
            if (worldComponent?.IsPlagueLandTile(tileId) == true) specialElements.Add("疫变之地");
            if (worldComponent?.IsMechRelicTile(tileId) == true) specialElements.Add("机械遗存之地");
            if (specialElements.Count > 0)
                __result = (__result ?? string.Empty) + "\n特殊地图元素：" + string.Join("、", specialElements);
        }
    }

    [HarmonyPatch(typeof(WorldInspectPane), nameof(WorldInspectPane.GetLabel))]
    internal static class EasternZhouPassTileInspectTitlePatch
    {
        private static void Postfix(WorldInspectPane __instance, ref string __result)
        {
            if (__instance == null || Find.WorldSelector == null) return;
            int tileId = (int)Find.WorldSelector.SelectedTile;
            EasternZhouMapLocation pass = EasternZhouPassTileRenderer.GetPassAtTile(tileId);
            if (pass != null && !string.IsNullOrWhiteSpace(pass.label))
                __result = pass.label;
        }
    }
}
