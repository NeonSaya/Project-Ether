using UnityEngine;

namespace OsuVR
{
    /// <summary>只决定演奏环境的资源预算。用户选择的画质、分辨率和抗锯齿保持独立。</summary>
    internal readonly struct StageProfile
    {
        internal readonly int Tier;
        internal readonly bool Active;
        internal readonly bool Scenery;
        internal readonly bool Reflections;
        internal readonly bool Particles;
        internal readonly bool Soft;
        internal readonly bool Standalone;

        // 采样频率按实际时间限制，变速 Mod 不会提高 GPU 每秒工作量。
        internal int LightColumns =>
            !Standalone ? 24
            : Tier == 3 ? 18
            : Tier == 2 ? 12
            : 9;
        internal int SamplesPerSecond =>
            !Standalone ? 24
            : Tier == 3 ? 12
            : Tier == 2 ? 8
            : 5;

        internal static StageProfile Current =>
            Resolve(SettingsManager.Instance?.Settings, Application.platform);

        internal static StageProfile Resolve(GameSettings settings, RuntimePlatform platform) =>
            new StageProfile(settings, platform == RuntimePlatform.Android);

        private StageProfile(GameSettings settings, bool standalone)
        {
            Standalone = standalone;
            Active = settings != null && settings.dynamicStage;
            Tier = Active && !standalone ? 3 : Mathf.Clamp(settings?.qualityLevel ?? 1, 0, 3);
            Scenery = Active && settings.stageScenery;
            Soft = Active && settings.softStageLighting;
            Reflections = Active && (standalone ? Tier >= 1 : settings.stageReflections);
            Particles = !Active || standalone || settings.stageParticles;
        }
    }
}
