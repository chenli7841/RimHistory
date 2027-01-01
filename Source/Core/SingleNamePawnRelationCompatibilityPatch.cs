using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    /// <summary>
    /// Vanilla's parent-relation name resolver assumes the related pawn has a NameTriple.
    /// Historical rulers and other named story pawns can intentionally use NameSingle, so
    /// skip only surname propagation for those pawns and allow relation generation to finish.
    /// </summary>
    [HarmonyPatch]
    internal static class SingleNamePawnRelationCompatibilityPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(
            typeof(PawnRelationWorker_Parent),
            "ResolveMyName",
            new[] { typeof(PawnGenerationRequest).MakeByRefType(), typeof(Pawn) });

        private static bool Prefix(Pawn generatedChild)
        {
            return !(generatedChild?.Name is NameSingle);
        }
    }

    /// <summary>
    /// ResolveMyName only receives the newly generated child, while the incompatible
    /// single-name pawn can be the existing parent passed to CreateRelation. Skip that
    /// parent link before vanilla attempts to cast either pawn's name to NameTriple.
    /// </summary>
    [HarmonyPatch]
    internal static class SingleNameParentRelationCompatibilityPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(
            typeof(PawnRelationWorker_Parent),
            "CreateRelation",
            new[] { typeof(Pawn), typeof(Pawn), typeof(PawnGenerationRequest).MakeByRefType() });

        private static bool Prefix(Pawn __0, Pawn __1)
        {
            return !(__0?.Name is NameSingle || __1?.Name is NameSingle);
        }
    }
}
