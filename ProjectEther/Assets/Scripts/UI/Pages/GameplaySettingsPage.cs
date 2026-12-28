using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>
    /// 游戏设置页面：Language, Display Original Language, Haptics, 导入谱面
    /// </summary>
    public class GameplaySettingsPage : SettingsPageBase
    {
        private Toggle hapticsToggle;
        private Slider hapticIntensitySlider;
        private HapticIntensityPreview hapticPreview;
        private Toggle displayOriginalLanguageToggle;
        private TMP_Dropdown languageDropdown;

        private const string PercentFormat = "{0:F0}%";

        public override void BuildContent(
            RectTransform parent,
            GameSettings tempSettings,
            float contentWidth
        )
        {
            // 语言下拉框
            var languageNames = new List<string>(LocalizationManager.GetAllLanguageNames());
            int currentLangIndex = LocalizationManager.GetCurrentLanguageIndex();
            languageDropdown = CreateDropdown(
                parent,
                "Language",
                "ui_language",
                languageNames,
                currentLangIndex,
                v =>
                {
                    LocalizationManager.SetLanguageByIndex(v);
                    SettingsManager.Instance.SaveSettings();
                }
            );

            // 以原文显示歌名开关
            displayOriginalLanguageToggle = CreateToggle(
                parent,
                "Display Song Names in Original Language",
                "ui_display_original_language",
                tempSettings.displayOriginalLanguage,
                v =>
                {
                    tempSettings.displayOriginalLanguage = v;
                    SettingsManager.Instance.Settings.displayOriginalLanguage = v;
                    SettingsManager.Instance.SaveSettings();
                    LocalizationManager.ForceUpdateLanguage();
                }
            );

            // 触觉反馈开关
            hapticsToggle = CreateToggle(
                parent,
                "Enable Haptics",
                "ui_enable_haptics",
                tempSettings.enableHaptics,
                v =>
                {
                    hapticPreview?.Cancel();
                    tempSettings.enableHaptics = v;
                    SettingsManager.Instance.SetHapticsEnabled(v);
                }
            );

            // 触觉强度滑条
            hapticIntensitySlider = CreateSlider(
                parent,
                "Haptic Intensity",
                "ui_haptic_intensity",
                0f,
                1f,
                tempSettings.hapticIntensity,
                PercentFormat,
                v =>
                {
                    tempSettings.hapticIntensity = v;
                    SettingsManager.Instance.SetHapticIntensity(v);
                },
                valueScale: 100f
            );

            if (hapticIntensitySlider != null && hapticsToggle != null)
            {
                hapticPreview =
                    hapticIntensitySlider.gameObject.AddComponent<HapticIntensityPreview>();
                hapticPreview.Initialize(hapticIntensitySlider, hapticsToggle);
            }

            // --- 导入谱面按钮 ---
            MenuPageStyle.Divider(parent);
            var importButton = UILayoutHelper.CreateButton(
                parent,
                LocalizationManager.GetText("ui_import_osz"),
                () =>
                {
                    MenuSounds.Play(MenuCue.Open, "Import", clickSound);
                    OnImportButtonClicked();
                },
                localizationKey: "ui_import_osz",
                width: 360f,
                height: 50f,
                fontSize: 18f,
                addBoxCollider: true
            );
            MenuControlSound.Watch(importButton, "Import", hoverSound);
            MenuPageStyle.ButtonStyle(
                importButton,
                MainMenuStyle.SelectedSurface,
                16,
                MainMenuStyle.Cyan
            );
            var rowEdge = MainMenuStyle.Cyan;
            rowEdge.a = 0.54f;
            MainMenuStyle.HorizontalRule(
                (RectTransform)importButton.transform,
                0,
                rowEdge,
                10,
                end: 0.31f
            );
        }

        public override void RefreshUI(GameSettings tempSettings)
        {
            hapticPreview?.Cancel();
            SetDropdownValueWithoutNotify(
                languageDropdown,
                LocalizationManager.GetCurrentLanguageIndex()
            );
            SetToggleValueWithoutNotify(
                displayOriginalLanguageToggle,
                tempSettings.displayOriginalLanguage
            );
            SetSliderValueWithoutNotify(
                hapticIntensitySlider,
                tempSettings.hapticIntensity,
                PercentFormat,
                100f
            );
            SetToggleValueWithoutNotify(hapticsToggle, tempSettings.enableHaptics);
        }

        private void OnImportButtonClicked()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            BeatmapImporter.OpenAndroidFilePicker();
#else
            bool opened = BeatmapImporter.OpenSongsDirectory();
            ShowToast(
                LocalizationManager.GetText(
                    opened ? "ui_import_folder_opened" : "ui_import_folder_failed"
                ),
                opened ? new Color(0.4f, 0.8f, 1f) : MainMenuStyle.Rose
            );
#endif
        }

        // ============================================================
        //  Toast 提示
        // ============================================================

        private void ShowToast(string message, Color color, float duration = 3f)
        {
            VRToast.Show(message, color, duration);
        }

        public void RefreshLanguageDropdown()
        {
            if (languageDropdown == null)
                return;
            var languageNames = new List<string>(LocalizationManager.GetAllLanguageNames());
            languageDropdown.ClearOptions();
            languageDropdown.AddOptions(languageNames);
            SetDropdownValueWithoutNotify(
                languageDropdown,
                LocalizationManager.GetCurrentLanguageIndex()
            );
        }
    }

    /// <summary>仅在调整强度的射线完成操作时预览同一只手。</summary>
    internal sealed class HapticIntensityPreview
        : MonoBehaviour,
            IInitializePotentialDragHandler,
            IPointerDownHandler,
            IDragHandler,
            IPointerUpHandler
    {
        private Slider slider;
        private Toggle enableToggle;
        private RayPointerEventData owner;
        private float initialValue;
        private float lastPointerValue;

#if UNITY_EDITOR
        internal System.Action<UnityEngine.XR.XRNode, float, float> PreviewOutput { get; set; }
#endif

        internal void Initialize(Slider target, Toggle toggle)
        {
            slider = target;
            enableToggle = toggle;
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            // RayController 在 Slider 改值之前发送此事件。
            owner = eventData as RayPointerEventData;
            if (owner?.IsControllerPress != true || !CanPreview())
                Cancel();
            initialValue = slider.value;
        }

        public void OnPointerDown(PointerEventData eventData) => RecordPointerValue(eventData);

        public void OnDrag(PointerEventData eventData) => RecordPointerValue(eventData);

        private void RecordPointerValue(PointerEventData eventData)
        {
            if (owner == null)
                return;
            if (eventData != owner || !CanPreview())
                Cancel();
            else
                lastPointerValue = slider.value;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (owner == null || eventData != owner)
                return;

            var released = owner;
            Cancel();
            if (
                !released.ReleasedByController
                || !CanPreview()
                || slider.value != lastPointerValue
                || Mathf.Approximately(slider.value, initialValue)
            )
                return;

#if UNITY_EDITOR
            HapticManager.PlayPreviewHaptic(released.IsRightHand, slider.value, PreviewOutput);
#else
            HapticManager.PlayPreviewHaptic(released.IsRightHand, slider.value);
#endif
        }

        private bool CanPreview() =>
            slider.isActiveAndEnabled && slider.IsInteractable() && enableToggle.isOn;

        internal void Cancel() => owner = null;

        private void OnDisable() => Cancel();
    }
}
