using UnityEngine;
using Verse;
using RimHistory.Core;

namespace RimHistory
{
    public sealed class RimHistorySettings : ModSettings
    {
        private Vector2 settingsScrollPosition;
        public bool EnableDebugLogging = false;
        public bool EnableDynamicPopulationSettlements = true;
        public float SettlementAreaMultiplier = 1f;
        public bool EnableDPSDebugLogging = false;
        public bool EnableDPSDebugOverlay = false;
        public float SettlementProbabilityMultiplier = 1f;
        public float SettlementDistributionTimeMultiplier = 1f;
        public bool EnableRegionalSettlementModifiers = true;
        public bool EnableSettlementDistributionOverlay = false;
        // Open settlement generation is opt-in.
        public bool EnableSettlementMapGeneration = false;
        public bool EnableCivilianDailyLife = true;
        public bool EnableVillageAmbientDialogue = true;
        public int VillageDialogueFrequency = 2;
        public bool EnableVillageMultiLineConversation = true;
        public bool EnableCivilianDangerResponse = true;
        public bool EnableCivilianSocialActivities = true;
        public bool EnableCivilianWeatherBehavior = true;
        public bool EnableCivilianOrdinaryDiseases = true;
        public float CivilianDiseaseFrequencyMultiplier = 1f;
        public bool EnableCivilianNeedSafety = true;
        public bool EnableCivilianBiologicalAging = false;
        public bool EnableCivilianClimateSafety = true;
        public bool EnableCivilianNaturalApparelWear = false;
        public bool EnableCivilianResidents = true;
        public bool EnableCivilianChildren = true;
        public bool EnableCivilianElders = true;
        public float CivilianPopulationMultiplier = 1f;
        public bool EnableSettlementGenerationPreview = false;
        public int MaxPlacementCandidates = 64;
        public bool AllowSettlementSizeDowngrade = true;
        public bool EnableTerrainAdaptivePlacement = true;
        public float MinimumMainComponentRetention = 0.80f;
        public int MinimumPreferredCorridorWidth = 8;
        public bool EnableOfflineSettlementRecovery = true;
        public bool EnableOfflineBuildingRepair = true;
        public float SettlementRecoverySpeedMultiplier = 1f;
        public bool EnableRegionalSettlementArchitecture = true;
        public bool EnableTerrainAdaptiveLayouts = true;
        public bool EnableRegionalMaterialPreferences = true;
        public bool EnableSettlementCourtyards = true;
        public bool EnableIrregularSettlementRegions = true;
        public bool ForceFullSettlementEnclosure = false;
        public bool EnableCinematicCamera = true;
        public bool AutoFocusDialogueSpeaker = true;
        public bool EnableCinematicTitles = true;
        public bool EnableCinematicFades = true;
        public bool EnableCinematicLetterbox = false;
        public bool EnableCinematicSoundEffects = true;
        public bool EnableCinematicMusic = true;
        public bool ShowFixedHistoricalDialogue = true;
        public bool ShowHistoricalAmbientDialogue = true;
        public bool ShowHistoricalDynamicDialogue = true;
        public float CinematicSoundVolume = 1f;
        public float CinematicMusicVolume = 0.7f;
        public string DefaultDialoguePlaybackMode = "ManualReading";
        public float DefaultDialogueReadingSpeed = 1f;
        public bool AllowDialoguePreviousPage = true;
        public bool RememberDialoguePlaybackMode = true;
        public bool RememberDialogueReadingSpeed = true;
        public bool RefocusCameraWhenReviewingDialogue = false;
        public HistoricalPawnLabelMode HistoricalPawnLabelMode = HistoricalPawnLabelMode.ImportantOnly;
        public bool ShowSelectedHistoricalPawnLabel = true;
        public bool UseHistoricalRankLabelColor = true;
        public bool EnableHumanitarianReputation = true;
        public bool EnableHumanitarianAchievements = true;
        public bool ShowAchievementNotifications = true;
        public bool ShowReputationRankLetters = true;
        public bool AutoOpenHumanitarianArchive = false;
        public bool EnableGratitudeLetters = true;
        public bool EnablePersonalIdentityReveal = true;
        public bool EnableReliefThoughts = true;
        public bool EnableGratitudeAchievements = true;
        public bool GuaranteeFirstLifetimeGratitude = true;
        public int GratitudeFrequency = 1;
        public bool EnableMedicalCareerArchive = true;
        public bool EnableMedicalExperienceBonuses = true;
        public bool EnableMedicalHonorLetters = true;
        public bool EnableMedicalCareerAchievements = true;
        public bool EnableHistoricalBurial = true;
        public bool EnableBurialReputation = true;
        public bool EnableBurialAchievements = true;
        public bool EnableBurialMoodRewards = true;
        public bool ShowBurialStartLetter = true;
        public bool ShowBurialCompletionLetter = true;
        public bool ShowHistoricalMemorialLandmarks = true;
        public bool ShowMemorialLandmarkAge = true;
        public bool EnableLongTermMemorialAchievements = true;
        public bool EnableHistoricalZoneOverlay = true;
        public bool ShowHistoricalZoneLabels = true;
        public bool ShowHistoricalZoneBorders = true;
        public float HistoricalZoneFillOpacityMultiplier = 1f;
        public float AbnormalEclipseLightBrightness = 1.5f;
        public float AbnormalEclipseLightSaturation = 1.4f;
        public float AbnormalEclipseShadowBrightness = 1.5f;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref EnableDebugLogging, "EnableDebugLogging", false);
            Scribe_Values.Look(ref EnableDynamicPopulationSettlements, "EnableDynamicPopulationSettlements", true);
            Scribe_Values.Look(ref SettlementAreaMultiplier, "SettlementAreaMultiplier", 1f);
            Scribe_Values.Look(ref EnableDPSDebugLogging, "EnableDPSDebugLogging", false);
            Scribe_Values.Look(ref EnableDPSDebugOverlay, "EnableDPSDebugOverlay", false);
            Scribe_Values.Look(ref SettlementProbabilityMultiplier, "SettlementProbabilityMultiplier", 1f);
            Scribe_Values.Look(ref SettlementDistributionTimeMultiplier, "SettlementDistributionTimeMultiplier", 1f);
            Scribe_Values.Look(ref EnableRegionalSettlementModifiers, "EnableRegionalSettlementModifiers", true);
            Scribe_Values.Look(ref EnableSettlementDistributionOverlay, "EnableSettlementDistributionOverlay", false);
            Scribe_Values.Look(ref EnableSettlementMapGeneration, "EnableSettlementMapGeneration", false);
            Scribe_Values.Look(ref EnableCivilianDailyLife, "EnableCivilianDailyLife", true);
            Scribe_Values.Look(ref EnableVillageAmbientDialogue, "EnableVillageAmbientDialogue", true);
            Scribe_Values.Look(ref VillageDialogueFrequency, "VillageDialogueFrequency", 2);
            Scribe_Values.Look(ref EnableVillageMultiLineConversation, "EnableVillageMultiLineConversation", true);
            Scribe_Values.Look(ref EnableCivilianDangerResponse, "EnableCivilianDangerResponse", true);
            Scribe_Values.Look(ref EnableCivilianSocialActivities, "EnableCivilianSocialActivities", true);
            Scribe_Values.Look(ref EnableCivilianWeatherBehavior, "EnableCivilianWeatherBehavior", true);
            Scribe_Values.Look(ref EnableCivilianOrdinaryDiseases, "EnableCivilianOrdinaryDiseases", true);
            Scribe_Values.Look(ref CivilianDiseaseFrequencyMultiplier, "CivilianDiseaseFrequencyMultiplier", 1f);
            Scribe_Values.Look(ref EnableCivilianNeedSafety, "EnableCivilianNeedSafety", true);
            Scribe_Values.Look(ref EnableCivilianBiologicalAging, "EnableCivilianBiologicalAging", false);
            Scribe_Values.Look(ref EnableCivilianClimateSafety, "EnableCivilianClimateSafety", true);
            Scribe_Values.Look(ref EnableCivilianNaturalApparelWear, "EnableCivilianNaturalApparelWear", false);
            Scribe_Values.Look(ref EnableCivilianResidents, "enableCivilianResidents", true);
            Scribe_Values.Look(ref EnableCivilianChildren, "enableCivilianChildren", true);
            Scribe_Values.Look(ref EnableCivilianElders, "enableCivilianElders", true);
            Scribe_Values.Look(ref CivilianPopulationMultiplier, "civilianPopulationMultiplier", 1f);
            Scribe_Values.Look(ref EnableSettlementGenerationPreview, "EnableSettlementGenerationPreview", false);
            Scribe_Values.Look(ref MaxPlacementCandidates, "MaxPlacementCandidates", 64);
            Scribe_Values.Look(ref AllowSettlementSizeDowngrade, "AllowSettlementSizeDowngrade", true);
            Scribe_Values.Look(ref EnableTerrainAdaptivePlacement, "EnableTerrainAdaptivePlacement", true);
            Scribe_Values.Look(ref MinimumMainComponentRetention, "MinimumMainComponentRetention", 0.80f);
            Scribe_Values.Look(ref MinimumPreferredCorridorWidth, "MinimumPreferredCorridorWidth", 8);
            Scribe_Values.Look(ref EnableOfflineSettlementRecovery, "EnableOfflineSettlementRecovery", true);
            Scribe_Values.Look(ref EnableOfflineBuildingRepair, "EnableOfflineBuildingRepair", true);
            Scribe_Values.Look(ref SettlementRecoverySpeedMultiplier, "SettlementRecoverySpeedMultiplier", 1f);
            Scribe_Values.Look(ref EnableRegionalSettlementArchitecture, "EnableRegionalSettlementArchitecture", true);
            Scribe_Values.Look(ref EnableTerrainAdaptiveLayouts, "EnableTerrainAdaptiveLayouts", true);
            Scribe_Values.Look(ref EnableRegionalMaterialPreferences, "EnableRegionalMaterialPreferences", true);
            Scribe_Values.Look(ref EnableSettlementCourtyards, "EnableSettlementCourtyards", true);
            Scribe_Values.Look(ref EnableIrregularSettlementRegions, "EnableIrregularSettlementRegions", true);
            Scribe_Values.Look(ref ForceFullSettlementEnclosure, "ForceFullSettlementEnclosure", false);
            Scribe_Values.Look(ref EnableCinematicCamera, "EnableCinematicCamera", true);
            Scribe_Values.Look(ref AutoFocusDialogueSpeaker, "AutoFocusDialogueSpeaker", true);
            Scribe_Values.Look(ref EnableCinematicTitles, "EnableCinematicTitles", true);
            Scribe_Values.Look(ref EnableCinematicFades, "EnableCinematicFades", true);
            Scribe_Values.Look(ref EnableCinematicLetterbox, "EnableCinematicLetterbox", false);
            Scribe_Values.Look(ref EnableCinematicSoundEffects, "EnableCinematicSoundEffects", true);
            Scribe_Values.Look(ref EnableCinematicMusic, "EnableCinematicMusic", true);
            Scribe_Values.Look(ref ShowFixedHistoricalDialogue, "ShowFixedHistoricalDialogue", true);
            Scribe_Values.Look(ref ShowHistoricalAmbientDialogue, "ShowHistoricalAmbientDialogue", true);
            Scribe_Values.Look(ref ShowHistoricalDynamicDialogue, "ShowHistoricalDynamicDialogue", true);
            Scribe_Values.Look(ref CinematicSoundVolume, "CinematicSoundVolume", 1f);
            Scribe_Values.Look(ref CinematicMusicVolume, "CinematicMusicVolume", 0.7f);
            Scribe_Values.Look(ref DefaultDialoguePlaybackMode, "DefaultDialoguePlaybackMode", "ManualReading");
            Scribe_Values.Look(ref DefaultDialogueReadingSpeed, "DefaultDialogueReadingSpeed", 1f);
            Scribe_Values.Look(ref AllowDialoguePreviousPage, "AllowDialoguePreviousPage", true);
            Scribe_Values.Look(ref RememberDialoguePlaybackMode, "RememberDialoguePlaybackMode", true);
            Scribe_Values.Look(ref RememberDialogueReadingSpeed, "RememberDialogueReadingSpeed", true);
            Scribe_Values.Look(ref RefocusCameraWhenReviewingDialogue, "RefocusCameraWhenReviewingDialogue", false);
            Scribe_Values.Look(ref HistoricalPawnLabelMode, "HistoricalPawnLabelMode", HistoricalPawnLabelMode.ImportantOnly);
            Scribe_Values.Look(ref ShowSelectedHistoricalPawnLabel, "ShowSelectedHistoricalPawnLabel", true);
            Scribe_Values.Look(ref UseHistoricalRankLabelColor, "UseHistoricalRankLabelColor", true);
            Scribe_Values.Look(ref EnableHumanitarianReputation, "EnableHumanitarianReputation", true);
            Scribe_Values.Look(ref EnableHumanitarianAchievements, "EnableHumanitarianAchievements", true);
            Scribe_Values.Look(ref ShowAchievementNotifications, "ShowAchievementNotifications", true);
            Scribe_Values.Look(ref ShowReputationRankLetters, "ShowReputationRankLetters", true);
            Scribe_Values.Look(ref AutoOpenHumanitarianArchive, "AutoOpenHumanitarianArchive", false);
            Scribe_Values.Look(ref EnableGratitudeLetters, "EnableGratitudeLetters", true);
            Scribe_Values.Look(ref EnablePersonalIdentityReveal, "EnablePersonalIdentityReveal", true);
            Scribe_Values.Look(ref EnableReliefThoughts, "EnableReliefThoughts", true);
            Scribe_Values.Look(ref EnableGratitudeAchievements, "EnableGratitudeAchievements", true);
            Scribe_Values.Look(ref GuaranteeFirstLifetimeGratitude, "GuaranteeFirstLifetimeGratitude", true);
            Scribe_Values.Look(ref GratitudeFrequency, "GratitudeFrequency", 1);
            Scribe_Values.Look(ref EnableMedicalCareerArchive, "EnableMedicalCareerArchive", true);
            Scribe_Values.Look(ref EnableMedicalExperienceBonuses, "EnableMedicalExperienceBonuses", true);
            Scribe_Values.Look(ref EnableMedicalHonorLetters, "EnableMedicalHonorLetters", true);
            Scribe_Values.Look(ref EnableMedicalCareerAchievements, "EnableMedicalCareerAchievements", true);
            Scribe_Values.Look(ref EnableHistoricalBurial, "EnableHistoricalBurial", true);
            Scribe_Values.Look(ref EnableBurialReputation, "EnableBurialReputation", true);
            Scribe_Values.Look(ref EnableBurialAchievements, "EnableBurialAchievements", true);
            Scribe_Values.Look(ref EnableBurialMoodRewards, "EnableBurialMoodRewards", true);
            Scribe_Values.Look(ref ShowBurialStartLetter, "ShowBurialStartLetter", true);
            Scribe_Values.Look(ref ShowBurialCompletionLetter, "ShowBurialCompletionLetter", true);
            Scribe_Values.Look(ref ShowHistoricalMemorialLandmarks, "ShowHistoricalMemorialLandmarks", true);
            Scribe_Values.Look(ref ShowMemorialLandmarkAge, "ShowMemorialLandmarkAge", true);
            Scribe_Values.Look(ref EnableLongTermMemorialAchievements, "EnableLongTermMemorialAchievements", true);
            Scribe_Values.Look(ref EnableHistoricalZoneOverlay, "EnableHistoricalZoneOverlay", true);
            Scribe_Values.Look(ref ShowHistoricalZoneLabels, "ShowHistoricalZoneLabels", true);
            Scribe_Values.Look(ref ShowHistoricalZoneBorders, "ShowHistoricalZoneBorders", true);
            Scribe_Values.Look(ref HistoricalZoneFillOpacityMultiplier, "HistoricalZoneFillOpacityMultiplier", 1f);
            Scribe_Values.Look(ref AbnormalEclipseLightBrightness, "AbnormalEclipseLightBrightness", 1.5f);
            Scribe_Values.Look(ref AbnormalEclipseLightSaturation, "AbnormalEclipseLightSaturation", 1.4f);
            Scribe_Values.Look(ref AbnormalEclipseShadowBrightness, "AbnormalEclipseShadowBrightness", 1.5f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                SettlementAreaMultiplier = Mathf.Clamp(SettlementAreaMultiplier, 0.25f, 3f);
                SettlementProbabilityMultiplier = Mathf.Clamp(SettlementProbabilityMultiplier, 0f, 2f);
                SettlementDistributionTimeMultiplier = Mathf.Clamp(SettlementDistributionTimeMultiplier, 0f, 4f);
                MaxPlacementCandidates = Mathf.Clamp(MaxPlacementCandidates, 1, 256);
                MinimumMainComponentRetention = Mathf.Clamp(MinimumMainComponentRetention, 0.1f, 1f);
                MinimumPreferredCorridorWidth = Mathf.Clamp(MinimumPreferredCorridorWidth, 1, 32);
                SettlementRecoverySpeedMultiplier = Mathf.Clamp(SettlementRecoverySpeedMultiplier, 0f, 3f);
                VillageDialogueFrequency = Mathf.Clamp(VillageDialogueFrequency, 1, 3);
                CinematicMusicVolume = Mathf.Clamp01(CinematicMusicVolume);
                CinematicSoundVolume = Mathf.Clamp01(CinematicSoundVolume);
                GratitudeFrequency = Mathf.Clamp(GratitudeFrequency, 0, 2);
                HistoricalZoneFillOpacityMultiplier = Mathf.Clamp(HistoricalZoneFillOpacityMultiplier, 0.25f, 2f);
                AbnormalEclipseLightBrightness = Mathf.Clamp(AbnormalEclipseLightBrightness, 0.5f, 3f);
                AbnormalEclipseLightSaturation = Mathf.Clamp(AbnormalEclipseLightSaturation, 0.25f, 2f);
                AbnormalEclipseShadowBrightness = Mathf.Clamp(AbnormalEclipseShadowBrightness, 0.5f, 3f);
                if (!System.Enum.IsDefined(typeof(HistoricalPawnLabelMode), HistoricalPawnLabelMode))
                    HistoricalPawnLabelMode = HistoricalPawnLabelMode.ImportantOnly;
                DefaultDialogueReadingSpeed = HistoricalDialoguePlayback.NormalizeReadingSpeed(DefaultDialogueReadingSpeed);
                if (!System.Enum.TryParse(DefaultDialoguePlaybackMode, out HistoricalDialoguePlaybackMode _))
                    DefaultDialoguePlaybackMode = "ManualReading";
            }
            base.ExposeData();
        }

        public void DoWindowContents(Rect inRect)
        {
            Rect viewRect = new Rect(0f, 0f, inRect.width - 18f, inRect.height + 1600f);
            Widgets.BeginScrollView(inRect, ref settingsScrollPosition, viewRect);
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(viewRect);
            listing.CheckboxLabeled("Enable debug logging", ref EnableDebugLogging);
            listing.GapLine();
            listing.Label("民间聚落");
            listing.CheckboxLabeled("启用新聚落生成", ref EnableDynamicPopulationSettlements);
            listing.Label("新聚落面积倍率：" + SettlementAreaMultiplier.ToString("0.00"));
            SettlementAreaMultiplier = listing.Slider(SettlementAreaMultiplier, 0.25f, 3f);
            listing.CheckboxLabeled("DPS 调试日志", ref EnableDPSDebugLogging);
            listing.CheckboxLabeled("DPS 调试覆盖层（预留）", ref EnableDPSDebugOverlay);
            listing.Label("聚落出现概率倍率：" + SettlementProbabilityMultiplier.ToString("0.00"));
            SettlementProbabilityMultiplier = listing.Slider(SettlementProbabilityMultiplier, 0f, 2f);
            listing.Label("聚落分布时间倍率：" + SettlementDistributionTimeMultiplier.ToString("0.00"));
            SettlementDistributionTimeMultiplier = listing.Slider(SettlementDistributionTimeMultiplier, 0f, 4f);
            listing.CheckboxLabeled("启用历史区域聚落修正", ref EnableRegionalSettlementModifiers);
            listing.CheckboxLabeled("聚落分布调试覆盖层（预留）", ref EnableSettlementDistributionOverlay);
            listing.GapLine();
            listing.Label("聚落地图生成（DPS-003）");
            listing.CheckboxLabeled("启用开放式聚落自动生成", ref EnableSettlementMapGeneration);
            listing.CheckboxLabeled("启用地域化村庄布局（DPS-009）", ref EnableRegionalSettlementArchitecture);
            listing.CheckboxLabeled("按局部地形选择布局", ref EnableTerrainAdaptiveLayouts);
            listing.CheckboxLabeled("启用地域建筑材料偏好", ref EnableRegionalMaterialPreferences);
            listing.CheckboxLabeled("允许院落住宅", ref EnableSettlementCourtyards);
            listing.CheckboxLabeled("允许不规则聚落范围", ref EnableIrregularSettlementRegions);
            listing.CheckboxLabeled("统一使用完整外围围墙", ref ForceFullSettlementEnclosure);
            listing.CheckboxLabeled("生成民间居民", ref EnableCivilianResidents);
            listing.CheckboxLabeled("启用聚落离线恢复", ref EnableOfflineSettlementRecovery);
            listing.CheckboxLabeled("启用离线建筑维修", ref EnableOfflineBuildingRepair);
            listing.Label("聚落恢复速度倍率：" + SettlementRecoverySpeedMultiplier.ToString("0.0"));
            SettlementRecoverySpeedMultiplier = listing.Slider(SettlementRecoverySpeedMultiplier, 0f, 3f);
            listing.CheckboxLabeled("居民日常活动", ref EnableCivilianDailyLife);
            listing.GapLine();
            listing.Label("村民普通生活对白（VLS-007）");
            listing.CheckboxLabeled("启用非阻塞生活气泡", ref EnableVillageAmbientDialogue);
            listing.Label("对白频率：" + (VillageDialogueFrequency == 1 ? "低" : VillageDialogueFrequency == 3 ? "高" : "普通"));
            VillageDialogueFrequency = Mathf.Clamp(Mathf.RoundToInt(listing.Slider(VillageDialogueFrequency, 1f, 3f)), 1, 3);
            listing.CheckboxLabeled("允许双人及三人连续对白", ref EnableVillageMultiLineConversation);
            listing.CheckboxLabeled("居民主动避险", ref EnableCivilianDangerResponse);
            listing.CheckboxLabeled("居民社交活动", ref EnableCivilianSocialActivities);
            listing.CheckboxLabeled("恶劣天气减少户外活动", ref EnableCivilianWeatherBehavior);
            listing.CheckboxLabeled("生成民间居民普通疾病", ref EnableCivilianOrdinaryDiseases);
            listing.Label("普通疾病频率倍率：" + CivilianDiseaseFrequencyMultiplier.ToString("0.0"));
            CivilianDiseaseFrequencyMultiplier = listing.Slider(CivilianDiseaseFrequencyMultiplier, 0f, 2f);
            listing.CheckboxLabeled("启用饥饿与疲劳安全底线", ref EnableCivilianNeedSafety);
            listing.CheckboxLabeled("允许民间居民生物衰老", ref EnableCivilianBiologicalAging);
            listing.CheckboxLabeled("启用普通气候安全保护", ref EnableCivilianClimateSafety);
            listing.CheckboxLabeled("允许居民衣物自然损耗", ref EnableCivilianNaturalApparelWear);
            listing.CheckboxLabeled("生成未成年居民（需要生物科技）", ref EnableCivilianChildren);
            listing.CheckboxLabeled("生成老年居民", ref EnableCivilianElders);
            listing.Label("民间人口倍率：" + CivilianPopulationMultiplier.ToString("0.0"));
            CivilianPopulationMultiplier = listing.Slider(CivilianPopulationMultiplier, 0.5f, 2f);
            listing.CheckboxLabeled("启用聚落生成预览", ref EnableSettlementGenerationPreview);
            listing.Label("预览会实际生成开放式静态聚落。");
            listing.CheckboxLabeled("允许聚落规模降级", ref AllowSettlementSizeDowngrade);
            listing.CheckboxLabeled("按地形调整选址", ref EnableTerrainAdaptivePlacement);
            listing.Label("候选区域上限：" + MaxPlacementCandidates);
            MaxPlacementCandidates = Mathf.RoundToInt(listing.Slider(MaxPlacementCandidates, 1, 256));
            listing.Label("主连通区域保留率：" + MinimumMainComponentRetention.ToString("P0"));
            MinimumMainComponentRetention = listing.Slider(MinimumMainComponentRetention, 0.1f, 1f);
            listing.Label("偏好最小通道宽度：" + MinimumPreferredCorridorWidth + " 格");
            MinimumPreferredCorridorWidth = Mathf.RoundToInt(listing.Slider(MinimumPreferredCorridorWidth, 1, 32));
            listing.GapLine();
            listing.Label("历史演出视听表现");
            listing.Label("历史对话阅读控制");
            Rect modeRect = listing.GetRect(30f);
            if (Widgets.ButtonText(modeRect, "默认阅读模式：" + DialogueModeLabel(DefaultDialoguePlaybackMode) + "（点击切换）"))
                DefaultDialoguePlaybackMode = NextDialogueMode(DefaultDialoguePlaybackMode).ToString();
            listing.Label("默认阅读速度：" + DefaultDialogueReadingSpeed.ToString("0.##") + "×");
            DefaultDialogueReadingSpeed = HistoricalDialoguePlayback.NormalizeReadingSpeed(
                listing.Slider(DefaultDialogueReadingSpeed, 0.5f, 2f));
            listing.CheckboxLabeled("允许回顾上一页对白", ref AllowDialoguePreviousPage);
            listing.CheckboxLabeled("记住最近使用的阅读模式", ref RememberDialoguePlaybackMode);
            listing.CheckboxLabeled("记住最近使用的阅读速度", ref RememberDialogueReadingSpeed);
            listing.CheckboxLabeled("回顾对白时重新聚焦镜头", ref RefocusCameraWhenReviewingDialogue);
            listing.GapLine();
            listing.Label("历史战场显示");
            listing.GapLine();
            listing.Label("历史场景区域显示（HZO）");
            listing.CheckboxLabeled("启用历史区域显示", ref EnableHistoricalZoneOverlay);
            listing.CheckboxLabeled("显示区域名称", ref ShowHistoricalZoneLabels);
            listing.CheckboxLabeled("显示区域边界", ref ShowHistoricalZoneBorders);
            listing.Label("区域填充透明度倍率：" + HistoricalZoneFillOpacityMultiplier.ToString("0.00"));
            HistoricalZoneFillOpacityMultiplier = Mathf.Clamp(listing.Slider(HistoricalZoneFillOpacityMultiplier, 0.25f, 2f), 0.25f, 2f);
            listing.GapLine();
            listing.Label("异常月食灯光效果");
            listing.Label("局部光源亮度倍率：" + AbnormalEclipseLightBrightness.ToString("0.00") + "×");
            AbnormalEclipseLightBrightness = Mathf.Clamp(listing.Slider(AbnormalEclipseLightBrightness, 0.5f, 3f), 0.5f, 3f);
            listing.Label("局部光源色彩饱和度：" + AbnormalEclipseLightSaturation.ToString("0.00") + "×");
            AbnormalEclipseLightSaturation = Mathf.Clamp(listing.Slider(AbnormalEclipseLightSaturation, 0.25f, 2f), 0.25f, 2f);
            listing.Label("夜间阴影亮度倍率：" + AbnormalEclipseShadowBrightness.ToString("0.00") + "×");
            AbnormalEclipseShadowBrightness = Mathf.Clamp(listing.Slider(AbnormalEclipseShadowBrightness, 0.5f, 3f), 0.5f, 3f);
            listing.Label("灯光只增强局部光源；阴影倍率只影响建筑阴影，不会抬亮整片夜空。");
            listing.GapLine();
            Rect historicalNamesRect = listing.GetRect(30f);
            if (Widgets.ButtonText(historicalNamesRect, "历史人物姓名：" + HistoricalPawnLabelModeLabel(HistoricalPawnLabelMode) + "（点击切换）"))
                HistoricalPawnLabelMode = (HistoricalPawnLabelMode)(((int)HistoricalPawnLabelMode + 1) % 3);
            listing.CheckboxLabeled("单独选中时显示普通历史士兵姓名", ref ShowSelectedHistoricalPawnLabel);
            listing.CheckboxLabeled("重要历史人物姓名使用身份颜色", ref UseHistoricalRankLabelColor);
            listing.CheckboxLabeled("启用演出自动镜头", ref EnableCinematicCamera);
            listing.CheckboxLabeled("对白时自动聚焦说话者", ref AutoFocusDialogueSpeaker);
            listing.CheckboxLabeled("启用历史事件标题", ref EnableCinematicTitles);
            listing.CheckboxLabeled("启用画面淡入淡出", ref EnableCinematicFades);
            listing.CheckboxLabeled("启用电影式黑边", ref EnableCinematicLetterbox);
            listing.CheckboxLabeled("启用历史演出音效", ref EnableCinematicSoundEffects);
            listing.CheckboxLabeled("启用历史演出音乐", ref EnableCinematicMusic);
            listing.GapLine();
            listing.Label("郑武公即位现场气泡");
            listing.CheckboxLabeled("显示固定历史剧情对白", ref ShowFixedHistoricalDialogue);
            listing.CheckboxLabeled("显示历史人物环境对白", ref ShowHistoricalAmbientDialogue);
            listing.CheckboxLabeled("显示动态人物反馈对白", ref ShowHistoricalDynamicDialogue);
            listing.Label("历史演出音效音量：" + CinematicSoundVolume.ToString("P0"));
            CinematicSoundVolume = listing.Slider(CinematicSoundVolume, 0f, 1f);
            listing.Label("历史演出音乐音量：" + CinematicMusicVolume.ToString("P0"));
            CinematicMusicVolume = listing.Slider(CinematicMusicVolume, 0f, 1f);
            listing.GapLine();
            listing.Label("人道主义档案");
            listing.CheckboxLabeled("启用人道主义声望", ref EnableHumanitarianReputation);
            listing.CheckboxLabeled("启用人道主义成就", ref EnableHumanitarianAchievements);
            listing.CheckboxLabeled("显示成就解锁通知", ref ShowAchievementNotifications);
            listing.CheckboxLabeled("显示荣誉等级提升信件", ref ShowReputationRankLetters);
            listing.CheckboxLabeled("成就解锁后自动打开档案", ref AutoOpenHumanitarianArchive);
            listing.GapLine();
            listing.Label("获救者感恩故事");
            listing.CheckboxLabeled("启用感恩信与个人故事", ref EnableGratitudeLetters);
            listing.CheckboxLabeled("允许故事显示个人姓名", ref EnablePersonalIdentityReveal);
            listing.CheckboxLabeled("启用救援者心情", ref EnableReliefThoughts);
            listing.CheckboxLabeled("启用感恩故事成就", ref EnableGratitudeAchievements);
            listing.CheckboxLabeled("首次成功救援保证收到一封感恩信", ref GuaranteeFirstLifetimeGratitude);
            listing.GapLine();
            listing.Label("医生个人荣誉与医疗经验（HRS-005）");
            listing.CheckboxLabeled("记录医生个人医疗档案", ref EnableMedicalCareerArchive);
            bool previousMedicalBonusSetting = EnableMedicalExperienceBonuses;
            listing.CheckboxLabeled("启用医疗荣誉 Stat 加成", ref EnableMedicalExperienceBonuses);
            if (previousMedicalBonusSetting != EnableMedicalExperienceBonuses)
                HistoricalMedicalCareerService.SynchronizeAllPresentPawns();
            listing.CheckboxLabeled("发送个人荣誉晋升信", ref EnableMedicalHonorLetters);
            bool previousMedicalAchievementSetting = EnableMedicalCareerAchievements;
            listing.CheckboxLabeled("启用医生个人成就", ref EnableMedicalCareerAchievements);
            if (!previousMedicalAchievementSetting && EnableMedicalCareerAchievements)
                HistoricalMedicalCareerService.ReevaluateAchievements();
            listing.GapLine();
            listing.Label("历史战后安葬（HRS-006）");
            bool burialWasEnabled = EnableHistoricalBurial;
            listing.CheckboxLabeled("启用历史安葬任务", ref EnableHistoricalBurial);
            listing.CheckboxLabeled("启用安葬声望奖励", ref EnableBurialReputation);
            listing.CheckboxLabeled("启用安葬成就", ref EnableBurialAchievements);
            listing.CheckboxLabeled("启用安葬特殊心情", ref EnableBurialMoodRewards);
            listing.CheckboxLabeled("显示安葬任务开始通知", ref ShowBurialStartLetter);
            listing.CheckboxLabeled("显示安葬任务完成通知", ref ShowBurialCompletionLetter);
            listing.GapLine();
            listing.Label("历史纪念地标（HRS-006.4）");
            bool previousMemorialVisibility = ShowHistoricalMemorialLandmarks;
            bool previousLongTermMemorialAchievements = EnableLongTermMemorialAchievements;
            listing.CheckboxLabeled("显示历史纪念地标", ref ShowHistoricalMemorialLandmarks);
            listing.CheckboxLabeled("显示地标历史年龄", ref ShowMemorialLandmarkAge);
            listing.CheckboxLabeled("启用长期历史纪念成就", ref EnableLongTermMemorialAchievements);
            if (previousMemorialVisibility != ShowHistoricalMemorialLandmarks)
                WorldComponent_HistoricalMemorialLandmarks.Current?.MarkPresentationDirty();
            if (!previousLongTermMemorialAchievements && EnableLongTermMemorialAchievements)
                HistoricalMemorialLandmarkService.EvaluateAchievements();
            if (burialWasEnabled && !EnableHistoricalBurial)
                HistoricalBurialUtility.CloseAll("设置中关闭了历史安葬任务");
            string frequencyLabel = GratitudeFrequency switch
            {
                0 => "低（5%，每场最多1封）",
                2 => "高（30%，每场最多5封）",
                _ => "标准（15%，每场最多3封）"
            };
            if (Widgets.ButtonText(listing.GetRect(30f), "感恩信频率：" + frequencyLabel + "（点击切换）"))
                GratitudeFrequency = (GratitudeFrequency + 1) % 3;
            listing.End();
            Widgets.EndScrollView();
        }

        private static HistoricalDialoguePlaybackMode NextDialogueMode(string mode)
        {
            HistoricalDialoguePlaybackMode current = System.Enum.TryParse(mode, out HistoricalDialoguePlaybackMode parsed)
                ? parsed : HistoricalDialoguePlaybackMode.ManualReading;
            return (HistoricalDialoguePlaybackMode)(((int)current + 1) % 3);
        }

        private static string DialogueModeLabel(string mode) =>
            System.Enum.TryParse(mode, out HistoricalDialoguePlaybackMode parsed) ? parsed switch
            {
                HistoricalDialoguePlaybackMode.AutoReading => "自动阅读",
                HistoricalDialoguePlaybackMode.ContinuousPlayback => "连续演出",
                _ => "手动阅读"
            } : "手动阅读";

        private static string HistoricalPawnLabelModeLabel(HistoricalPawnLabelMode mode) => mode switch
        {
            HistoricalPawnLabelMode.ShowAll => "显示全部",
            HistoricalPawnLabelMode.HideAll => "全部隐藏",
            _ => "仅重要人物"
        };
    }
}
