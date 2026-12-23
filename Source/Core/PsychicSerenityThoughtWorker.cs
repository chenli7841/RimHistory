using RimWorld;
using Verse;

namespace RimHistory.Core
{
    public sealed class ThoughtWorker_PsychicSerenity : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (pawn?.IsColonist != true || !pawn.Tile.Valid || Find.World == null)
                return ThoughtState.Inactive;

            EasternZhouLocalTerrainLayoutWorldComponent component =
                Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            return component?.IsPsychicSerenityTile((int)pawn.Tile) == true
                ? ThoughtState.ActiveDefault
                : ThoughtState.Inactive;
        }
    }
}
