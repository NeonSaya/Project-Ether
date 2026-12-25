using System.Globalization;
using TMPro;
using UnityEngine;

namespace OsuVR
{
    /// <summary>曲库搜索与歌单命名共用的射线键盘，不依赖平台软键盘。</summary>
    public sealed class SongSearchKeyboard : MonoBehaviour
    {
        private TMP_InputField input;
        private TextMeshProUGUI heading;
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
            SongSelectionStyle.Place(heading.rectTransform, 14, 8, 670, 30);
            heading.color = MainMenuStyle.Foreground;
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
                    () => Insert(key),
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

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            VisibilityChanged?.Invoke();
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
