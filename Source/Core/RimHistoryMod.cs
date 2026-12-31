using HarmonyLib;
using UnityEngine;
using Verse;

namespace RimHistory
{
    public sealed class RimHistoryMod : Mod
    {
        private readonly RimHistorySettings settings;
        public static string ModRootDirectory { get; private set; }
        public static RimHistorySettings CurrentSettings { get; private set; }

        public RimHistoryMod(ModContentPack content) : base(content)
        {
            ModRootDirectory = content.RootDir;
            settings = GetSettings<RimHistorySettings>();
            CurrentSettings = settings;
            Harmony harmony = new Harmony("LiChen.RimHistory");
            harmony.PatchAllUncategorized(typeof(RimHistoryMod).Assembly);
            Core.DynamicPopulation.CivilianTargetingPolicy.Install(harmony);
            Core.DynamicPopulation.VillageSocialIsolationPatchInstaller.Install(harmony);
            Log.Message("[RimHistory] Mod initialized.");
        }

        public override string SettingsCategory()
        {
            return "RimWHistory";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            settings.DoWindowContents(inRect);
        }
    }
}
