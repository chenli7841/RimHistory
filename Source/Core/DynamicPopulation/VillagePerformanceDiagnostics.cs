using System;
using System.Collections.Generic;
using System.Diagnostics;
using RimWorld;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    internal static class VillagePerformanceDiagnostics
    {
        private const double SlowOperationMilliseconds = 100.0;
        private const int WarningCooldownTicks = 2500;
        private static readonly Dictionary<string, int> nextWarningTick = new Dictionary<string, int>();

        public static long Begin() => Stopwatch.GetTimestamp();

        public static void Report(string operation, Map map, long startedAt, string details = null)
        {
            double elapsedMilliseconds = (Stopwatch.GetTimestamp() - startedAt) * 1000.0 / Stopwatch.Frequency;
            if (elapsedMilliseconds < SlowOperationMilliseconds) return;

            int now = Find.TickManager?.TicksGame ?? 0;
            string key = operation + ":" + (map?.uniqueID ?? -1);
            if (nextWarningTick.TryGetValue(key, out int nextTick) && now < nextTick) return;
            nextWarningTick[key] = now + WarningCooldownTicks;
            Log.Warning("[RimHistory][Perf] " + operation + " took " + elapsedMilliseconds.ToString("F1")
                + " ms on tile " + (map?.Tile.ToString() ?? "<no map>")
                + (details.NullOrEmpty() ? "." : ", " + details + "."));
        }
    }
}
