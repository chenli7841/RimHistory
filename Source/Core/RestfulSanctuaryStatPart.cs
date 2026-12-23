using RimWorld;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    [StaticConstructorOnStartup]
    internal static class RestfulSanctuaryStatPartInstaller
    {
        static RestfulSanctuaryStatPartInstaller()
        {
            StatDef restRate = DefDatabase<StatDef>.GetNamedSilentFail("RestRateMultiplier");
            if (restRate == null)
            {
                Log.Warning("[RimHistory] RestRateMultiplier stat was unavailable; RestfulSanctuary is disabled.");
                return;
            }
            if (restRate.parts == null) restRate.parts = new System.Collections.Generic.List<StatPart>();
            if (restRate.parts.Any(part => part is StatPart_RestfulSanctuary)) return;
            restRate.parts.Add(new StatPart_RestfulSanctuary());
            Log.Message("[RimHistory] Added Restful Sanctuary to the RestRateMultiplier stat.");
        }
    }

    public sealed class StatPart_RestfulSanctuary : StatPart
    {
        private const float RestRateBonus = 0.5f;

        public override void TransformValue(StatRequest request, ref float value)
        {
            Pawn pawn = request.Pawn;
            if (pawn?.IsColonist != true || !pawn.Tile.Valid || Find.World == null) return;
            if (Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                    ?.IsRestfulSanctuaryTile((int)pawn.Tile) == true)
                value += RestRateBonus;
        }

        public override string ExplanationPart(StatRequest request)
        {
            Pawn pawn = request.Pawn;
            if (pawn?.IsColonist != true || !pawn.Tile.Valid || Find.World == null) return null;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsRestfulSanctuaryTile((int)pawn.Tile) == true
                ? "+50% 安眠之地"
                : null;
        }
    }
}
