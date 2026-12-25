using HarmonyLib;
using RimWorld;
using System.Linq;

namespace RimHistory.Core
{
    /// <summary>Draws overlays in the regular map GUI pass, so the overlay itself does not create a modal window.</summary>
    [HarmonyPatch(typeof(MapInterface), "MapInterfaceOnGUI_BeforeMainTabs")]
    internal static class HistoricalCinematicPresentationOverlayPatch
    {
        private static void Postfix()
        {
            HistoricalCinematicInstance instance = HistoricalCinematicManager.Current?.ActiveInstances
                .FirstOrDefault(item => item.map == Verse.Find.CurrentMap);
            if (instance != null) HistoricalCinematicPresentation.DrawOverlay(instance);
        }
    }
}
