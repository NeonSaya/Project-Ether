using System.Collections.Generic;
using OsuVR.Storyboard;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>
    /// 画面设置页面：Quality, Anti-Aliasing, Particle Density, 背景板/故事板
    /// </summary>
    public class GraphicsSettingsPage : SettingsPageBase
    {
        private TMP_Dropdown qualityDropdown;
        private TMP_Dropdown antiAliasingDropdown;
        private Slider particleDensitySlider;
        private Slider renderScaleSlider;
        private Toggle showFpsToggle;
        private Toggle dynamicStageToggle;
        private Toggle sceneryToggle;
        private Toggle softToggle;
        private Toggle reflectionToggle;
        private Toggle stageParticleToggle;
        private RectTransform stageOptions;

        private Toggle enableStoryboardToggle;
        private Toggle enableStoryboardPlaybackToggle;
        private Slider storyboardDistanceSlider;
        private Slider storyboardAlphaSlider;

        private static readonly int[] AaIndexToValue = { 0, 2, 4, 8 };
        private const string PercentFormat = "{0:F0}%";

        public override void BuildContent(
            RectTransform parent,
            GameSettings tempSettings,
            float contentWidth
        )
        {
            // 画质下拉框
            var qualityOptions = BuildQualityOptions();
            qualityDropdown = CreateDropdown(
                parent,
                "Quality",
                "ui_quality",
                qualityOptions,
                tempSettings.qualityLevel,
                v =>
                {
                    // 应用平台预设：切换档位时联动 AA / RenderScale / Particle
                    var presets = SettingsManager.Instance.GetPlatformPresets();
                    int idx = Mathf.Clamp(v, 0, presets.Length - 1);
                    var preset = presets[idx];
                    preset.CopyTo(tempSettings);
                    SettingsManager.Instance.ApplyPreset(preset);
                    // 同步更新 UI 控件显示（PC 端显示 AA/RS/PD 控件）
                    if (antiAliasingDropdown != null)
                        SetDropdownValueWithoutNotify(
                            antiAliasingDropdown,
                            AaValueToIndex(preset.aa)
                        );
                    if (particleDensitySlider != null)
                        SetSliderValueWithoutNotify(
                            particleDensitySlider,
                            preset.particleDensity,
                            PercentFormat,
                            100f
                        );
                    if (renderScaleSlider != null)
                        SetSliderValueWithoutNotify(
                            renderScaleSlider,
                            preset.renderScale,
                            PercentFormat,
                            100f
                        );
                }
            );

#if !UNITY_ANDROID || UNITY_EDITOR
            // 抗锯齿下拉框（Android 隐藏，由预设自动管理）
            var aaOptions = BuildAntiAliasingOptions();
            int aaIndex = AaValueToIndex(tempSettings.antiAliasing);
            antiAliasingDropdown = CreateDropdown(
                parent,
                "Anti-Aliasing",
                "ui_anti_aliasing",
                aaOptions,
                aaIndex,
                v =>
                {
                    int aaValue = AaIndexToValue[Mathf.Clamp(v, 0, AaIndexToValue.Length - 1)];
                    tempSettings.antiAliasing = aaValue;
                    SettingsManager.Instance.SetAntiAliasing(aaValue);
                }
            );
#endif

#if !UNITY_ANDROID || UNITY_EDITOR
            // 粒子密度滑条（Android 隐藏，由预设自动管理）
            particleDensitySlider = CreateSlider(
                parent,
                "Particle Density",
                "ui_particle_density",
                0f,
                1f,
                tempSettings.particleDensity,
                PercentFormat,
                v =>
                {
                    tempSettings.particleDensity = v;
                    SettingsManager.Instance.SetParticleDensity(v);
                },
                valueScale: 100f
            );

            // Render Scale 滑条（Android 隐藏，由预设自动管理）
            renderScaleSlider = CreateSlider(
                parent,
                "Render Scale",
                "ui_render_scale",
                0.5f,
                1f,
                tempSettings.renderScale,
                PercentFormat,
                v =>
                {
                    tempSettings.renderScale = v;
                    SettingsManager.Instance.SetRenderScale(v);
                },
                valueScale: 100f
            );
#endif

            if (antiAliasingDropdown != null)
                MenuPageStyle.PairDropdowns(qualityDropdown, antiAliasingDropdown);
            MenuPageStyle.Divider(parent);
            showFpsToggle = CreateToggle(
                parent,
                "Performance Monitor",
                "ui_show_fps",
                tempSettings.showFps,
                v =>
                {
                    tempSettings.showFps = v;
                    SettingsManager.Instance.SetShowFps(v);
                }
            );

            BuildStageControls(parent, tempSettings);
            MenuPageStyle.Divider(parent);

            // --- 背景板 / 故事板 ---

            enableStoryboardToggle = CreateToggle(
                parent,
                "Background Screen",
                "ui_enable_storyboard",
                tempSettings.enableStoryboard,
                v =>
                {
                    tempSettings.enableStoryboard = v;
                    SettingsManager.Instance.Settings.enableStoryboard = v;
                    SettingsManager.Instance.SaveSettings();
                    HolographicScreenManager.Instance?.OnSettingsChanged();
                }
            );

            enableStoryboardPlaybackToggle = CreateToggle(
                parent,
                "Storyboard Playback",
                "ui_enable_storyboard_playback",
                tempSettings.enableStoryboardPlayback,
                v =>
                {
                    tempSettings.enableStoryboardPlayback = v;
                    SettingsManager.Instance.Settings.enableStoryboardPlayback = v;
                    SettingsManager.Instance.SaveSettings();
                    HolographicScreenManager.Instance?.OnSettingsChanged();
                }
            );

            MenuPageStyle.Divider(parent);
            storyboardDistanceSlider = CreateSlider(
                parent,
                "Screen Distance",
                "ui_storyboard_distance",
                7.5f,
                15f,
                tempSettings.storyboardScreenDistance,
                "{0:F1}m",
                v =>
                {
                    tempSettings.storyboardScreenDistance = v;
                    SettingsManager.Instance.Settings.storyboardScreenDistance = v;
                    SettingsManager.Instance.SaveSettings();
                    HolographicScreenManager.Instance?.OnSettingsChanged();
                }
            );

            storyboardAlphaSlider = CreateSlider(
                parent,
                "Screen Opacity",
                "ui_storyboard_alpha",
                0f,
                1f,
                tempSettings.storyboardScreenAlpha,
                PercentFormat,
                v =>
                {
                    tempSettings.storyboardScreenAlpha = v;
                    SettingsManager.Instance.Settings.storyboardScreenAlpha = v;
                    SettingsManager.Instance.SaveSettings();
                    HolographicScreenManager.Instance?.OnSettingsChanged();
                },
                valueScale: 100f
            );
        }

        private void BuildStageControls(RectTransform parent, GameSettings temp)
        {
            dynamicStageToggle = StageToggle(
                parent,
                "Dynamic Stage",
                "ui_dynamic_stage",
                temp.dynamicStage,
                v =>
                {
                    temp.dynamicStage = SettingsManager.Instance.Settings.dynamicStage = v;
                    ShowOptions(v);
                }
            );

            bool standalone = Application.platform == RuntimePlatform.Android;
            float height = standalone ? 42 : 82;
            stageOptions = MenuPageStyle.Rect(parent, "StageOptions", 0, 0, 0, height);
            stageOptions.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            SongSelectionStyle.Fill(stageOptions, new Color32(65, 88, 128, 29)).raycastTarget =
                false;
            var rule = MenuPageStyle.Rect(stageOptions, "Inset", 0, 0, 1.5f, height);
            SongSelectionStyle.Fill(rule, MainMenuStyle.Cyan).raycastTarget = false;
            sceneryToggle = StageToggle(
                stageOptions,
                "Distant Lights",
                "ui_stage_scenery",
                temp.stageScenery,
                v => temp.stageScenery = SettingsManager.Instance.Settings.stageScenery = v,
                0
            );
            softToggle = StageToggle(
                stageOptions,
                "Softer Lighting",
                "ui_soft_stage",
                temp.softStageLighting,
                v =>
                    temp.softStageLighting = SettingsManager.Instance.Settings.softStageLighting =
                        v,
                1
            );
            if (!standalone)
            {
                reflectionToggle = StageToggle(
                    stageOptions,
                    "Screen Reflections",
                    "ui_stage_reflections",
                    temp.stageReflections,
                    v =>
                        temp.stageReflections = SettingsManager.Instance.Settings.stageReflections =
                            v,
                    2
                );
                stageParticleToggle = StageToggle(
                    stageOptions,
                    "Stage Particles",
                    "ui_stage_particles",
                    temp.stageParticles,
                    v => temp.stageParticles = SettingsManager.Instance.Settings.stageParticles = v,
                    3
                );
            }
            ShowOptions(temp.dynamicStage);
        }

        private Toggle StageToggle(
            RectTransform parent,
            string name,
            string key,
            bool initial,
            System.Action<bool> change,
            int slot = -1
        )
        {
            var toggle = CreateToggle(
                parent,
                name,
                key,
                initial,
                v =>
                {
                    change(v);
                    SettingsManager.Instance.SaveSettings();
                }
            );
            var row = (RectTransform)toggle.transform.parent;
            row.name = name;
            if (slot >= 0)
            {
                float x = (slot % 2) * .5f;
                row.anchorMin = new Vector2(x, 1);
                row.anchorMax = new Vector2(x + .5f, 1);
                float top = -5 - 40 * (slot / 2);
                row.offsetMin = new Vector2(16, top - 32);
                row.offsetMax = new Vector2(-10, top);
            }
            // 行内空白和文字也可操作，勾选框本身仍由原 Toggle 处理。
            var target = row.GetComponent<Image>() ?? row.gameObject.AddComponent<Image>();
            target.color = Color.clear;
            target.raycastTarget = true;
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => toggle.isOn = !toggle.isOn);
            return toggle;
        }

        private void ShowOptions(bool visible)
        {
            if (stageOptions.gameObject.activeSelf == visible)
                return;
            stageOptions.gameObject.SetActive(visible);
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)stageOptions.parent);
        }

        public override void RefreshUI(GameSettings tempSettings)
        {
            ApplyDropdownOptions(qualityDropdown, BuildQualityOptions(), tempSettings.qualityLevel);
#if !UNITY_ANDROID || UNITY_EDITOR
            if (antiAliasingDropdown != null)
                ApplyDropdownOptions(
                    antiAliasingDropdown,
                    BuildAntiAliasingOptions(),
                    AaValueToIndex(tempSettings.antiAliasing)
                );
#endif
            if (particleDensitySlider != null)
                SetSliderValueWithoutNotify(
                    particleDensitySlider,
                    tempSettings.particleDensity,
                    PercentFormat,
                    100f
                );
            if (renderScaleSlider != null)
                SetSliderValueWithoutNotify(
                    renderScaleSlider,
                    tempSettings.renderScale,
                    PercentFormat,
                    100f
                );

            SetToggleValueWithoutNotify(showFpsToggle, tempSettings.showFps);
            SetToggleValueWithoutNotify(dynamicStageToggle, tempSettings.dynamicStage);
            SetToggleValueWithoutNotify(sceneryToggle, tempSettings.stageScenery);
            SetToggleValueWithoutNotify(softToggle, tempSettings.softStageLighting);
            if (reflectionToggle != null)
            {
                SetToggleValueWithoutNotify(reflectionToggle, tempSettings.stageReflections);
                SetToggleValueWithoutNotify(stageParticleToggle, tempSettings.stageParticles);
            }
            ShowOptions(tempSettings.dynamicStage);
            SetToggleValueWithoutNotify(enableStoryboardToggle, tempSettings.enableStoryboard);
            SetToggleValueWithoutNotify(
                enableStoryboardPlaybackToggle,
                tempSettings.enableStoryboardPlayback
            );
            SetSliderValueWithoutNotify(
                storyboardDistanceSlider,
                tempSettings.storyboardScreenDistance,
                "{0:F1}m"
            );
            SetSliderValueWithoutNotify(
                storyboardAlphaSlider,
                tempSettings.storyboardScreenAlpha,
                PercentFormat,
                100f
            );
        }

        public void RefreshLocalizedOptions()
        {
            if (qualityDropdown != null)
                ApplyDropdownOptions(qualityDropdown, BuildQualityOptions(), qualityDropdown.value);
#if !UNITY_ANDROID || UNITY_EDITOR
            if (antiAliasingDropdown != null)
                ApplyDropdownOptions(
                    antiAliasingDropdown,
                    BuildAntiAliasingOptions(),
                    antiAliasingDropdown.value
                );
#endif
        }

        private static List<string> BuildQualityOptions() =>
            new List<string>
            {
                LocalizationManager.GetText("ui_low"),
                LocalizationManager.GetText("ui_medium"),
                LocalizationManager.GetText("ui_high"),
                LocalizationManager.GetText("ui_ultra"),
            };

#if !UNITY_ANDROID || UNITY_EDITOR
        private static List<string> BuildAntiAliasingOptions() =>
            new List<string> { LocalizationManager.GetText("ui_off"), "2x", "4x", "8x" };
#endif

        private void ApplyDropdownOptions(
            TMP_Dropdown dropdown,
            List<string> options,
            int selectedIndex
        )
        {
            if (dropdown == null || options == null || options.Count == 0)
                return;
            int clamped = Mathf.Clamp(selectedIndex, 0, options.Count - 1);
            if (dropdown.options.Count == options.Count)
            {
                for (int i = 0; i < options.Count; i++)
                    dropdown.options[i].text = options[i];
                SetDropdownValueWithoutNotify(dropdown, clamped);
            }
            else
            {
                dropdown.ClearOptions();
                dropdown.AddOptions(options);
                SetDropdownValueWithoutNotify(dropdown, clamped);
            }

            // 下拉列表展开时同步更新可见选项文案，跳过未激活的模板 Item。
            var list = dropdown.transform.Find("Dropdown List");
            if (list != null)
            {
                var items = list.GetComponentsInChildren<Toggle>(false);
                int count = Mathf.Min(items.Length, options.Count);
                for (int i = 0; i < count; i++)
                {
                    var label = items[i].transform.Find("Item Label")?.GetComponent<TMP_Text>();
                    if (label != null)
                        label.text = options[i];
                }
            }
        }

        private static int AaValueToIndex(int value)
        {
            for (int i = 0; i < AaIndexToValue.Length; i++)
            {
                if (AaIndexToValue[i] == value)
                    return i;
            }
            return 2;
        }
    }
}
