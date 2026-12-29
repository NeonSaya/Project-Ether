using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>制作人员与完整开源许可的单列滚动页；正文集中在 C# 层。</summary>
    public class SimpleCreditsMenu : MonoBehaviour
    {
        [Header("音效资源（需在 Inspector 中配置）")]
        public AudioClip hoverSound;
        public AudioClip clickSound;

        // ---- 布局常量（与 SimpleVRSettingsMenu 一致） ----
        private const float CanvasScale = 0.0025f;
        private const int SortingOrder = 100;
        private const float CanvasWidth = 660f;
        private const float CanvasHeight = 495f;

        // ---- 颜色（沿用设置菜单配色） ----
        private static readonly Color SectionTitleColor = MainMenuStyle.Cyan;
        private static readonly Color GroupTitleColor = MainMenuStyle.Muted;
        private static readonly Color EntryColor = MainMenuStyle.Foreground;
        private static readonly Color MutedColor = MainMenuStyle.Muted;

        // ---- 开源许可全文（所有文本集中在 C# 层，改这里即可） ----
        private const string MitLicenseText =
            "Permission is hereby granted, free of charge, to any person obtaining a copy "
            + "of this software and associated documentation files (the \"Software\"), to deal "
            + "in the Software without restriction, including without limitation the rights "
            + "to use, copy, modify, merge, publish, distribute, sublicense, and/or sell "
            + "copies of the Software, and to permit persons to whom the Software is "
            + "furnished to do so, subject to the following conditions:\n\n"
            + "The above copyright notice and this permission notice shall be included in all "
            + "copies or substantial portions of the Software.\n\n"
            + "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR "
            + "IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, "
            + "FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE "
            + "AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER "
            + "LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, "
            + "OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE "
            + "SOFTWARE.";

        private const string UnlicenseText =
            "This is free and unencumbered software released into the public domain.\n\n"
            + "Anyone is free to copy, modify, publish, use, compile, sell, or distribute this "
            + "software, either in source code form or as a compiled binary, for any purpose, "
            + "commercial or non-commercial, and by any means.\n\n"
            + "In jurisdictions that recognize copyright laws, the author or authors of this "
            + "software dedicate any and all copyright interest in the software to the public "
            + "domain. We make this dedication for the benefit of the public at large and to "
            + "the detriment of our heirs and successors. We intend this dedication to be an "
            + "overt act of relinquishment in perpetuity of all present and future rights to "
            + "this software under copyright law.\n\n"
            + "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR "
            + "IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, "
            + "FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE "
            + "AUTHORS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN "
            + "ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION "
            + "WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.\n\n"
            + "For more information, please refer to <https://unlicense.org>";

        private TextMeshProUGUI wordText;

        // ============================================================
        //  生命周期
        // ============================================================

        void Start()
        {
            BuildUI();
            LocalizationManager.OnLanguageChanged += RefreshWordStyle;
            LocalizationManager.ReloadAndNotify();
        }

        private void OnDestroy()
        {
            LocalizationManager.OnLanguageChanged -= RefreshWordStyle;
        }

        // ============================================================
        //  UI 构建
        // ============================================================

        private void BuildUI()
        {
            var canvas = UILayoutHelper.CreateCanvas("CreditsCanvas", CanvasWidth, CanvasHeight);
            canvas.sortingOrder = SortingOrder;
            canvas.transform.SetParent(transform, false);
            canvas.transform.localPosition = MenuPageStyle.ReadingPosition;
            canvas.transform.localScale = Vector3.one * CanvasScale;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10;

            var container = MenuPageStyle.Rect(
                canvas.transform,
                "CreditsContainer",
                0,
                0,
                660,
                495
            );
            MenuPageStyle.Stretch(container);
            SongSelectionStyle.Fill(container, Color.clear, true);
            MenuPageStyle.Backdrop(container);
            var header = MenuPageStyle.Rect(container, "TitleBar", 28, 8, 604, 44);
            MenuPageStyle.Label(
                header,
                "Title",
                "Credits",
                "ui_credits",
                0,
                0,
                300,
                44,
                22,
                EntryColor
            );
            MenuPageStyle.Label(
                header,
                "Version",
                $"Project Ether v{Application.version}",
                null,
                310,
                8,
                294,
                30,
                12,
                MutedColor,
                TextAlignmentOptions.MidlineRight
            );
            var versionRule = MainMenuStyle.Rose;
            versionRule.a = 0.46f;
            MainMenuStyle.HeaderSeam(container, 54, 28, 0.81f, versionRule);

            var reading = MenuPageStyle.Scroll(
                container,
                "ContentArea",
                28,
                68,
                604,
                338,
                out var content
            );
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 10, 4, 12);
            layout.spacing = 6;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            BuildSections(content);
            MenuReveal.Fade(header);
            MenuReveal.Fade(reading.transform, 0.06f, 0.28f);

            var bottom = MenuPageStyle.Rect(container, "BottomButtons", 28, 425, 604, 50);
            var bottomLayout = bottom.gameObject.AddComponent<HorizontalLayoutGroup>();
            bottomLayout.childControlWidth = bottomLayout.childControlHeight = true;
            bottomLayout.childForceExpandWidth = bottomLayout.childForceExpandHeight = true;
            var back = MenuPageStyle.Button(
                bottom,
                "Back",
                "Back",
                "ui_back",
                () =>
                {
                    MenuSounds.Play(MenuCue.Back, "Credits/Back", clickSound);
                    VRSceneTransitionManager.Instance.TransitionToScene("MainMenuScene");
                }
            );
            MainMenuStyle.StyleButton(back, new Color32(28, 24, 38, 203));
            var footer = (RectTransform)back.transform;
            MainMenuStyle.HorizontalRule(footer, 0, MainMenuStyle.DimRule, end: 0.84f);
            MainMenuStyle.HorizontalRule(footer, 4, versionRule, start: 0.86f, end: 0.97f);
            MenuReveal.Fade(bottom, 0.10f);
            MenuControlSound.Watch(back, "Credits/Back", hoverSound);
            StartCoroutine(NotifyRayControllerNextFrame());
        }

        // ============================================================
        //  正文内容（节 → 分组 → 条目），许可全文保持原样
        // ============================================================

        private void BuildSections(RectTransform parent)
        {
            // ============ 第 1 节：开发者 ============
            AddSectionTitle(parent, "Development", "ui_credits_section_dev");
            AddEntry(parent, "NyaonSaya><", 21f, EntryColor, FontStyles.Bold);
            AddEntry(parent, "Project Ether · Design & Code", 13f, MutedColor);
            AddSpacing(parent, 8f);

            AddGroupTitle(parent, "A Word from the Developer", "ui_credits_section_word");
            wordText = CreateText(
                parent,
                "",
                13f,
                EntryColor,
                TextAlignmentOptions.Left,
                FontStyles.Normal,
                "ui_credits_word_text"
            );
            wordText.raycastTarget = false;
            RefreshWordStyle();
            var quoteLine = MenuPageStyle.Rect(wordText.transform, "QuoteRule", -5, 0, 1, 0);
            quoteLine.anchorMin = Vector2.zero;
            quoteLine.anchorMax = new Vector2(0, 1);
            quoteLine.offsetMin = new Vector2(-5, 3);
            quoteLine.offsetMax = new Vector2(-5 + MainMenuStyle.LineThickness, -3);
            var quoteTint = MainMenuStyle.Rose;
            quoteTint.a = 0.58f;
            SongSelectionStyle.Fill(quoteLine, quoteTint);
            MenuPageStyle.Divider(parent);

            // ============ 第 2 节：开源鸣谢 ============
            AddSectionTitle(parent, "Open Source Acknowledgments", "ui_credits_section_opensource");

            AddGroupTitle(parent, "Gameplay & Beatmap Format", "ui_credits_group_gameplay");
            AddEntry(
                parent,
                "osu! (peppy) — the soul of this project's gameplay, and its open beatmap format (.osu)"
            );
            AddEntry(
                parent,
                "osu!lazer [MIT] — reference implementation for storyboard command evaluation"
            );
            AddEntry(
                parent,
                "storybrew (Damnae) [MIT] — storyboard timeline & rendering reference"
            );
            AddEntry(parent, "osu-droid [Apache-2.0] — reference for the beatmap parser");
            AddEntry(parent, "OsuParsers (mrflashstudio) [MIT] — .osu/.osb decoding reference");
            AddSpacing(parent, 8f);

            AddGroupTitle(parent, "Audio", "ui_tab_audio");
            AddEntry(
                parent,
                "Lasp 2.1.8 (Keijiro Takahashi) [Unlicense] — FFT for spectrum and song pitch analysis"
            );
            AddEntry(
                parent,
                "AudioLink 3.1.2 (llealloo & contributors) [MIT] — live spectrum for the rails and arcs"
            );
            AddSpacing(parent, 8f);

            AddGroupTitle(parent, "Graphics", "ui_tab_graphics");
            AddEntry(
                parent,
                "StbImageSharp 2.30.16 (StbImageSharpTeam) [Unlicense] — Storyboard image decoding"
            );
            AddEntry(
                parent,
                "KlakMath (Keijiro Takahashi) [Unlicense] — CdsTween for spotlight motion"
            );
            AddEntry(
                parent,
                "VideoAreaLight (Matt Town) [MIT] — specular reflections from the screen"
            );
            AddEntry(parent, "Effekseer [MIT] — stage, hall and Kiai particles");
            AddEntry(
                parent,
                "X-PostProcessing-Library (QianMo) [MIT] — post-processing design inspiration"
            );
            AddSpacing(parent, 8f);

            AddGroupTitle(parent, "Stage Design References", "ui_credits_group_stage_references");
            AddEntry(parent, "pychorus (vivjay30) [MIT] — detecting repeated musical phrases");
            AddEntry(parent, "Sonosthesia (jbat100) — multi-band stage light shaping inspiration");
            AddEntry(
                parent,
                "Unity StageLightManeuver (murasaqi) [MIT] — light group choreography inspiration"
            );
            AddEntry(
                parent,
                "Unity URP Volumetric Light (CristianQiu) [MIT] — light scattering inspiration"
            );
            AddEntry(
                parent,
                "Volumetric Lines (johannesugb) [MIT] — slender beam geometry inspiration"
            );
            AddSpacing(parent, 8f);

            AddGroupTitle(parent, "Engine & Tools", "ui_credits_group_tools");
            AddEntry(
                parent,
                "Unity [Unity Companion License] — URP / XR Interaction Toolkit / VFX Graph / TextMeshPro / Input System"
            );
            AddEntry(
                parent,
                "OpenXR / Oculus XR Plugin [Unity Package Distribution License] — XR headset support"
            );
            AddEntry(
                parent,
                "Graphy (Tayx94 / Martín Pane) [MIT] - FPS, Memory & Audio stats and graphs\n"
                    + "https://github.com/Tayx94/graphy"
            );
            AddEntry(
                parent,
                "Liberation Sans (Google / Red Hat) [SIL OFL 1.1] — Latin UI and judgement fallback font"
            );
            AddEntry(
                parent,
                "Source Han Sans (Adobe & Google) [SIL OFL 1.1] — CJK UI font (Simplified Chinese / Japanese)"
            );
            AddEntry(
                parent,
                "Oxanium SemiBold (Severin Meyer) [SIL OFL 1.1] — display font for the main title and gameplay UI"
            );
            AddSpacing(parent, 12f);

            // ============ 第 3 节：开源许可 ============
            AddSectionTitle(parent, "Open Source Licenses", "ui_credits_section_licenses");

            AddEntry(
                parent,
                "MIT License — copyright notices of the libraries and design references listed above:",
                12f,
                MutedColor
            );
            AddEntry(
                parent,
                "osu!lazer — Copyright (c) 2025 ppy Pty Ltd <contact@ppy.sh>.",
                12f,
                MutedColor
            );
            AddEntry(parent, "storybrew — Copyright (c) 2020 Damnae", 12f, MutedColor);
            AddEntry(parent, "OsuParsers — Copyright (c) 2021 mrflashstudio", 12f, MutedColor);
            AddEntry(
                parent,
                "AudioLink — Copyright 2026 llealloo, cnlohr, lox9973, pema99, float3, and other AudioLink contributors",
                12f,
                MutedColor
            );
            AddEntry(parent, "Effekseer — Copyright (c) 2011 Effekseer Project", 12f, MutedColor);
            AddEntry(parent, "X-PostProcessing-Library — Copyright (c) 2020 浅墨", 12f, MutedColor);
            AddEntry(parent, "Graphy — Copyright (c) 2018 Martín Pane", 12f, MutedColor);
            AddEntry(parent, "VideoAreaLight — Copyright (c) 2026 Matt Town", 12f, MutedColor);
            AddEntry(parent, "pychorus — Copyright (c) 2018 vivjay30", 12f, MutedColor);
            AddEntry(
                parent,
                "Additional MIT notices — Copyright (c) 2023 Murasaqi; Copyright (c) 2024-2026 Cristian Qiu; Copyright (c) 2016 Johannes Unterguggenberger.",
                12f,
                MutedColor
            );
            AddParagraph(parent, MitLicenseText, 11f);
            AddSpacing(parent, 10f);

            AddEntry(
                parent,
                "GNU General Public License v3.0 — applies to Project Ether's own source code (c) 2026 NyaonSaya><. See https://www.gnu.org/licenses/gpl-3.0.html",
                12f,
                MutedColor
            );
            AddSpacing(parent, 10f);

            AddEntry(
                parent,
                "The Unlicense — Lasp and KlakMath (Keijiro Takahashi), StbImageSharp (StbImageSharpTeam, Unlicense OR MIT, used under Unlicense)",
                12f,
                MutedColor
            );
            AddParagraph(parent, UnlicenseText, 11f);
            AddSpacing(parent, 10f);

            AddEntry(
                parent,
                "Apache License 2.0 — applies to: osu-droid. Licensed under the Apache License, Version 2.0. See https://www.apache.org/licenses/LICENSE-2.0",
                12f,
                MutedColor
            );
            AddSpacing(parent, 10f);

            AddEntry(
                parent,
                "Source Han Sans, Liberation Sans and Oxanium are licensed under the SIL Open Font License 1.1 (https://openfontlicense.org). Bundled OFL texts ship with the fonts.",
                12f,
                MutedColor
            );
            AddEntry(
                parent,
                "Source Han Sans — Copyright 2014-2021 Adobe (http://www.adobe.com/), with Reserved Font Name 'Source'.",
                12f,
                MutedColor
            );
            AddEntry(
                parent,
                "Liberation Sans — Digitized data copyright (c) 2010 Google Corporation, with Reserved Font Arimo, Tinos and Cousine. Copyright (c) 2012 Red Hat, Inc. with Reserved Font Name Liberation.",
                12f,
                MutedColor
            );
            AddEntry(
                parent,
                "Oxanium — Copyright 2019 The Oxanium Project Authors (https://github.com/sevmeyer/oxanium)",
                12f,
                MutedColor
            );
            AddEntry(
                parent,
                "Unity packages are subject to the Unity Companion License; OpenXR and Oculus XR Plugin runtime binaries also carry the Unity Package Distribution License. See https://unity.com/legal",
                12f,
                MutedColor
            );
            AddSpacing(parent, 12f);

            // ============ 第 4 节：版权与商标 ============
            AddSectionTitle(parent, "Copyright & Trademarks", "ui_credits_section_disclaimer");
            AddEntry(
                parent,
                "Project Ether is a free, fan-made open-source VR beatmap player. It is not affiliated with osu! or ppy Pty Ltd."
            );
            AddEntry(parent, "\"osu!\" is a trademark of ppy Pty Ltd.");
            AddEntry(
                parent,
                "All beatmaps, music, videos and storyboards belong to their original creators and artists."
            );
            AddEntry(
                parent,
                "Project Ether source code (c) 2026 NyaonSaya>< — open source under the GNU General Public License v3.0. Third-party components keep their own licenses."
            );
        }

        // ============================================================
        //  内容构建 Helper
        // ============================================================

        /// <summary>节标题（三语本地化，青色加粗）</summary>
        private void AddSectionTitle(RectTransform parent, string defaultText, string locKey)
        {
            var tmp = CreateText(
                parent,
                defaultText,
                16f,
                SectionTitleColor,
                TextAlignmentOptions.Left,
                FontStyles.Bold,
                locKey
            );
            tmp.rectTransform.sizeDelta = new Vector2(0, 30f);
        }

        /// <summary>分组小标题（可选本地化）</summary>
        private void AddGroupTitle(RectTransform parent, string defaultText, string locKey)
        {
            var tmp = CreateText(
                parent,
                defaultText,
                13f,
                GroupTitleColor,
                TextAlignmentOptions.Left,
                FontStyles.Bold,
                locKey
            );
            tmp.rectTransform.sizeDelta = new Vector2(0, 25f);
        }

        /// <summary>普通条目（英文正文）</summary>
        private void AddEntry(
            RectTransform parent,
            string text,
            float fontSize = 13f,
            Color? color = null,
            FontStyles style = FontStyles.Normal
        )
        {
            CreateText(
                parent,
                text,
                fontSize,
                color ?? EntryColor,
                TextAlignmentOptions.Left,
                style,
                null
            );
        }

        /// <summary>长段落（自动换行，如许可全文）</summary>
        private void AddParagraph(RectTransform parent, string text, float fontSize)
        {
            CreateText(
                parent,
                text,
                fontSize,
                MutedColor,
                TextAlignmentOptions.Left,
                FontStyles.Normal,
                null
            );
        }

        /// <summary>占位间距</summary>
        private static void AddSpacing(RectTransform parent, float height)
        {
            var go = new GameObject("Spacing");
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleHeight = 0f;
        }

        /// <summary>创建 TMP 文本（自动换行，高度由布局撑开）</summary>
        private static TextMeshProUGUI CreateText(
            Transform parent,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment,
            FontStyles style,
            string locKey
        )
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = MenuPageStyle.Font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.richText = false;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableAutoSizing = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;

            if (!string.IsNullOrEmpty(locKey))
            {
                var lt = go.AddComponent<LocalizedText>();
                lt.localizationKey = locKey;
            }
            return tmp;
        }

        // 思源黑体无原生斜体字重，中日引文保持直立，仅英语保留斜体。
        private void RefreshWordStyle()
        {
            if (wordText == null)
                return;

            var targetStyle =
                LocalizationManager.GetCurrentLanguage() == Language.English
                    ? FontStyles.Italic
                    : FontStyles.Normal;
            if (wordText.fontStyle != targetStyle)
                wordText.fontStyle = targetStyle;
        }

        // ============================================================
        //  音效 & RayController 通知
        // ============================================================

        private IEnumerator NotifyRayControllerNextFrame()
        {
            yield return null;
            RayController.NotifyUICanvasChanged();
            Debug.Log("[SimpleCreditsMenu] RayController 缓存已刷新");
        }
    }
}
