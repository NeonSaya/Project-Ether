using System.Globalization;
using TMPro;
using UnityEngine;

namespace OsuVR
{
    /// <summary>曲库、歌单与玩家昵称共用的射线键盘，不依赖平台软键盘。</summary>
    public sealed class SongSearchKeyboard : MonoBehaviour
    {
        private TMP_InputField input;
        private TextMeshProUGUI heading;
        private TextMeshProUGUI preview;
        private TextMeshProUGUI results;
        private bool uppercase;
        private string lastText;
        private int lastCaret;
        private string headingKey;
        private UnityEngine.UI.Button paste;
        private UnityEngine.UI.Button space;
        private UnityEngine.UI.Button backspace;
        private UnityEngine.UI.Button done;

        public event System.Action VisibilityChanged;

        public void Build(
            Transform parent,
            TMP_InputField field,
            TMP_FontAsset font,
            string titleKey = "ui_library_search"
        )
        {
            input = field;
            headingKey = titleKey;
            transform.SetParent(parent, false);
            var rect = (RectTransform)transform;
            SongSelectionStyle.Place(rect, 24, 326, 702, 278);
            SongSelectionStyle.Fill(rect, MainMenuStyle.Surface, true);
            heading = SongSelectionStyle.Label(rect, "KeyboardHeading", font, 16);
            SongSelectionStyle.Place(heading.rectTransform, 14, 5, 156, 32);
            heading.color = MainMenuStyle.Foreground;
            preview = SongSelectionStyle.Label(
                rect,
                "KeyboardPreview",
                font,
                17,
                TextAlignmentOptions.Center
            );
            SongSelectionStyle.Place(preview.rectTransform, 174, 5, 354, 32);
            preview.color = MainMenuStyle.Cyan;
            preview.enableAutoSizing = true;
            preview.fontSizeMin = 13;
            preview.fontSizeMax = 17;
            results = SongSelectionStyle.Label(
                rect,
                "KeyboardCount",
                font,
                15,
                TextAlignmentOptions.MidlineRight
            );
            SongSelectionStyle.Place(results.rectTransform, 532, 5, 156, 32);
            results.color = MainMenuStyle.Muted;
            results.enableAutoSizing = true;
            results.fontSizeMin = 12;
            results.fontSizeMax = 15;
            MainMenuStyle.HeaderSeam(rect, 38, 14, 0.28f);
            string[] rows = { "1234567890", "qwertyuiop", "asdfghjkl-", "zxcvbnm,./" };
            var numberSurface = Color.Lerp(
                MainMenuStyle.Surface,
                MainMenuStyle.SelectedSurface,
                0.55f
            );
            for (int row = 0; row < rows.Length; row++)
            for (int column = 0; column < rows[row].Length; column++)
            {
                string key = rows[row][column].ToString();
                var button = SongSelectionStyle.Button(
                    rect,
                    "Key_" + key,
                    key,
                    font,
                    () => Insert(uppercase ? key.ToUpperInvariant() : key),
                    14 + column * 68,
                    44 + row * 44,
                    62,
                    38,
                    20,
                    MenuCue.Key
                );
                if (row == 0)
                {
                    MainMenuStyle.StyleButton(button, numberSurface);
                    button.GetComponentInChildren<TextMeshProUGUI>().color = MainMenuStyle.Muted;
                }
            }
            paste = SongSelectionStyle.Button(
                rect,
                "Paste",
                "",
                font,
                () => Insert(GUIUtility.systemCopyBuffer),
                14,
                224,
                160,
                40,
                18,
                cue: MenuCue.Select
            );
            space = SongSelectionStyle.Button(
                rect,
                "Space",
                "",
                font,
                () => Insert(" "),
                182,
                224,
                160,
                40,
                18,
                cue: MenuCue.Key
            );
            backspace = SongSelectionStyle.Button(
                rect,
                "Backspace",
                "",
                font,
                Backspace,
                350,
                224,
                160,
                40,
                18,
                cue: MenuCue.Deselect
            );
            done = SongSelectionStyle.Button(
                rect,
                "Done",
                "",
                font,
                Close,
                518,
                224,
                170,
                40,
                18,
                cue: MenuCue.Confirm
            );
            paste.GetComponentInChildren<TextMeshProUGUI>().color = MainMenuStyle.Muted;
            MainMenuStyle.StyleButton(
                backspace,
                Color.Lerp(MainMenuStyle.Control, MainMenuStyle.RoseSurface, 0.60f),
                MainMenuStyle.Rose
            );
            MainMenuStyle.StyleAction(done, MainMenuStyle.SelectedSurface, MainMenuStyle.Cyan);
            done.GetComponentInChildren<TextMeshProUGUI>().fontStyle = FontStyles.Bold;
            RefreshLanguage();
            gameObject.SetActive(false);
            MenuReveal.Fade(rect, duration: 0.17f);
        }

        internal static TMP_InputField CreateField(
            Transform panel,
            TMP_FontAsset font,
            string name,
            float y,
            float width,
            float textWidth,
            string value,
            int limit
        )
        {
            var root = SongSelectionStyle.Rect(panel, name, 24, y, width, 46);
            var image = SongSelectionStyle.Fill(root, MainMenuStyle.Control, true);
            var viewport = SongSelectionStyle.Rect(root, "Viewport", 12, 0, textWidth, 46);
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var text = SongSelectionStyle.Label(viewport, "Value", font, 18);
            SongSelectionStyle.Place(text.rectTransform, 0, 0, textWidth, 46);
            text.overflowMode = TextOverflowModes.Overflow;
            var input = root.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = image;
            input.textViewport = viewport;
            input.textComponent = text;
            input.characterLimit = limit;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.richText = false;
            input.shouldHideSoftKeyboard = true;
            input.onFocusSelectAll = false;
            input.resetOnDeActivation = false;
            input.SetTextWithoutNotify(value);
            input.stringPosition = input.text.Length;
            MenuControlSound.Input(input);
            return input;
        }

        internal void EnableCaseSwitch()
        {
            results.gameObject.SetActive(false);
            SongSelectionStyle.Button(
                transform,
                "ChangeCase",
                "Aa",
                heading.font,
                () =>
                {
                    uppercase = !uppercase;
                    foreach (Transform child in transform)
                    {
                        if (!child.name.StartsWith("Key_", System.StringComparison.Ordinal))
                            continue;
                        string key = child.name.Substring(4);
                        child.GetComponentInChildren<TextMeshProUGUI>().text = uppercase
                            ? key.ToUpperInvariant()
                            : key;
                    }
                },
                566,
                4,
                122,
                32,
                16,
                MenuCue.Key
            );
        }

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            RefreshPreview();
            VisibilityChanged?.Invoke();
        }

        internal void SetResultCount(string value) => results.text = value ?? "";

        // 射线按键在设置文字之后才移动光标。等输入处理完再回显，也覆盖粘贴和光标移动。
        private void LateUpdate() => RefreshPreview();

        private void RefreshPreview()
        {
            if (input == null || preview == null)
                return;
            string text = input.text;
            int caret = input.selectionStringFocusPosition;
            if (lastText == text && lastCaret == caret)
                return;
            lastText = text;
            lastCaret = caret;
            const int window = 18;
            if (text.Length <= window)
            {
                preview.text = text;
                return;
            }

            // 只截取光标附近的完整文本元素，避免截断代理对和组合字符。
            var starts = StringInfo.ParseCombiningCharacters(text);
            if (starts.Length <= window)
            {
                preview.text = text;
                return;
            }
            int index = System.Array.BinarySearch(starts, caret);
            if (index < 0)
                index = ~index;
            int first = Mathf.Clamp(index - window / 2, 0, starts.Length - window);
            int end = first + window;
            int stop = end == starts.Length ? text.Length : starts[end];
            preview.text =
                (first > 0 ? "…" : "")
                + text.Substring(starts[first], stop - starts[first])
                + (stop < text.Length ? "…" : "");
        }

        public void Close()
        {
            gameObject.SetActive(false);
            if (input != null)
                input.DeactivateInputField();
            VisibilityChanged?.Invoke();
        }

        public void Insert(string value)
        {
            if (input == null || string.IsNullOrEmpty(value))
                return;
            string text = input.text;
            int start = Mathf.Clamp(
                Mathf.Min(input.selectionStringAnchorPosition, input.selectionStringFocusPosition),
                0,
                text.Length
            );
            int end = Mathf.Clamp(
                Mathf.Max(input.selectionStringAnchorPosition, input.selectionStringFocusPosition),
                start,
                text.Length
            );
            value = value.Replace('\r', ' ').Replace('\n', ' ');
            string next = text.Remove(start, end - start).Insert(start, value);
            if (input.characterLimit > 0 && next.Length > input.characterLimit)
            {
                next = next.Substring(0, input.characterLimit);
                if (char.IsHighSurrogate(next[next.Length - 1]))
                    next = next.Substring(0, next.Length - 1);
            }
            input.text = next;
            int position = Mathf.Min(start + value.Length, next.Length);
            input.selectionStringAnchorPosition = input.selectionStringFocusPosition = position;
            input.ForceLabelUpdate();
        }

        public void Backspace()
        {
            if (input == null)
                return;
            string text = input.text;
            int start = Mathf.Clamp(
                Mathf.Min(input.selectionStringAnchorPosition, input.selectionStringFocusPosition),
                0,
                text.Length
            );
            int end = Mathf.Clamp(
                Mathf.Max(input.selectionStringAnchorPosition, input.selectionStringFocusPosition),
                start,
                text.Length
            );
            if (start == end)
            {
                if (start == 0)
                    return;
                int[] elements = StringInfo.ParseCombiningCharacters(text.Substring(0, start));
                start = elements[elements.Length - 1];
            }
            input.text = text.Remove(start, end - start);
            input.selectionStringAnchorPosition = input.selectionStringFocusPosition = start;
            input.ForceLabelUpdate();
        }

        public void RefreshLanguage()
        {
            if (heading == null)
                return;
            heading.text = LocalizationManager.GetText(headingKey);
            paste.GetComponentInChildren<TextMeshProUGUI>().text = LocalizationManager.GetText(
                "ui_library_paste"
            );
            space.GetComponentInChildren<TextMeshProUGUI>().text = LocalizationManager.GetText(
                "ui_library_space"
            );
            backspace.GetComponentInChildren<TextMeshProUGUI>().text = LocalizationManager.GetText(
                "ui_library_backspace"
            );
            done.GetComponentInChildren<TextMeshProUGUI>().text = LocalizationManager.GetText(
                "ui_library_done"
            );
        }
    }
}
