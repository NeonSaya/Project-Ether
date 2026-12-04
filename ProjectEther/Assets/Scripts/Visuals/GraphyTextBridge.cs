using System;
using Tayx.Graphy;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    public class GraphyTextBridge : MonoBehaviour
    {
        [Serializable]
        private struct TextBinding
        {
            public Text source;
            public TextMeshProUGUI target;
        }

        [SerializeField]
        private TextBinding[] bindings;

        private void Start()
        {
            if (!TryGetComponent<GraphyManager>(out var graphy))
                return;

            graphy.BackgroundColor = new Color32(26, 22, 36, 238);
            graphy.GoodFPSColor = MainMenuStyle.Cyan;
            graphy.CautionFPSColor = MainMenuStyle.Amber;
            graphy.CriticalFPSColor = new Color32(238, 135, 154, 255);
            graphy.AllocatedRamColor = MainMenuStyle.Amber;
            graphy.ReservedRamColor = new Color32(176, 159, 216, 255);
            graphy.MonoRamColor = MainMenuStyle.Cyan;
            graphy.AudioGraphColor = MainMenuStyle.Rose;

            var area = transform.Find("SafeArea");
            if (area?.Find("FPS - Module") is RectTransform fps)
                FrameRate(fps);
            if (area?.Find("RAM - Module") is RectTransform memory)
                Memory(memory, graphy);
            if (area?.Find("AUDIO - Module") is RectTransform audio)
                Audio(audio);
            foreach (var graphic in GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
        }

        private static void FrameRate(RectTransform module)
        {
            Frame(module, MainMenuStyle.Cyan, 95, 0f);
            Chart(module, "fps_graph", "fps_text_inside_graph", 129, 60);
            Readout(module, "fps_text", "fps_text_value", 16, 52, 166, 43, primary: true);
            Readout(module, "ms_text", "ms_text_value", 215, 52, 169, 34, primary: true);
            MainMenuStyle.Stroke(module, 196, 61, 196, 113, MainMenuStyle.DimRule);
            Readout(module, "avg_fps_text", "avg_fps_value", 16, 201, 116, 24);
            Readout(module, "1%_fps_text", "1%_fps_value", 142, 201, 116, 24);
            Readout(module, "0.1%_fps_text", "0.1%_fps_value", 268, 201, 116, 24);
        }

        private static void Memory(RectTransform module, GraphyManager graphy)
        {
            Frame(module, MainMenuStyle.Amber, 201, 0.045f);
            Chart(module, "ram_allocated_graph", "ram_text_inside_graph", 133, 119);
            Readout(
                module,
                "allocated_ram_text",
                "allocated_system_memory_size_text",
                16,
                57,
                116,
                27,
                swatch: graphy.AllocatedRamColor
            );
            Readout(
                module,
                "reserved_ram_text",
                "reserved_system_memory_size_text",
                142,
                57,
                116,
                27,
                swatch: graphy.ReservedRamColor
            );
            Readout(
                module,
                "mono_ram_text",
                "mono_system_memory_size_text",
                268,
                57,
                116,
                27,
                swatch: graphy.MonoRamColor
            );
        }

        private static void Audio(RectTransform module)
        {
            Frame(module, MainMenuStyle.Rose, 303, 0.085f);
            Readout(module, "db_text", "db_value_text", 16, 50, 368, 32);
            Chart(module, "audio_spectrum_graph", "audio_text_inside_graph", 126, 126);
        }

        private static void Frame(RectTransform module, Color accent, float join, float delay)
        {
            foreach (var image in module.GetComponentsInChildren<Image>(true))
            {
                if (image.name.StartsWith("BG_Image", StringComparison.Ordinal))
                {
                    image.type = Image.Type.Simple;
                    image.sprite = null;
                }
            }

            if (
                module.Find("ModuleIcon") is RectTransform icon
                && icon.TryGetComponent<Image>(out var iconImage)
            )
            {
                SongSelectionStyle.Place(icon, 16, 15, 23, 23);
                iconImage.color = accent;
            }
            TextBox(module, "ModuleTitle", 48, 9, 336, 35, 17, false, MainMenuStyle.Foreground);
            MainMenuStyle.HeaderSeam(
                module,
                46,
                16,
                join / 400f,
                new Color(accent.r, accent.g, accent.b, 0.48f)
            );
            MenuReveal.Fade(module, delay, 0.25f);
        }

        private static void Chart(
            RectTransform module,
            string name,
            string caption,
            float top,
            float height
        )
        {
            if (module.Find(name) is not RectTransform graph)
                return;

            // 继续使用 Graphy 的采样及绘图材质，只重设显示矩形。
            SongSelectionStyle.Place(graph, 16, top, 368, height);
            foreach (RectTransform child in graph)
            {
                if (child.name == caption)
                    child.gameObject.SetActive(false);
                else
                    MenuPageStyle.Stretch(child);
            }
            MainMenuStyle.HorizontalRule(module, top + height, MainMenuStyle.DimRule, 16);
        }

        private static void Readout(
            RectTransform module,
            string label,
            string value,
            float x,
            float y,
            float width,
            float size,
            bool primary = false,
            Color? swatch = null
        )
        {
            float labelInset = swatch.HasValue ? 15 : 0;
            if (swatch.HasValue)
            {
                var mark = MenuPageStyle.Rect(module, label + "_swatch", x, y + 12, 10, 2);
                SongSelectionStyle.Fill(mark, swatch.Value);
            }
            TextBox(
                module,
                label,
                x + labelInset,
                y,
                width - labelInset,
                28,
                primary ? 16 : 13,
                false,
                primary ? MainMenuStyle.Foreground : MainMenuStyle.Muted
            );
            TextBox(module, value, x, y + 24, width, Mathf.Max(34, size * 1.3f), size, true);
        }

        private static void TextBox(
            RectTransform module,
            string name,
            float x,
            float y,
            float width,
            float height,
            float size,
            bool numeric,
            Color? color = null
        )
        {
            if (module.Find(name) is not RectTransform slot)
                return;
            SongSelectionStyle.Place(slot, x, y, width, height);
            var text = slot.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text == null)
                return;
            MenuPageStyle.Stretch(text.rectTransform);
            SongSelectionStyle.ConfigureText(text, size);
            text.color = color ?? MainMenuStyle.Foreground;
            text.fontStyle = FontStyles.Normal;
            if (numeric && MainMenuStyle.DisplayFont != null)
                text.font = MainMenuStyle.DisplayFont;
        }

        private void LateUpdate()
        {
            // 保留 Graphy 的统计与颜色更新，只将显示交给项目的 TMP 字体。
            foreach (var binding in bindings)
            {
                if (binding.target.text != binding.source.text)
                    binding.target.text = binding.source.text;
                if (binding.target.color != binding.source.color)
                    binding.target.color = binding.source.color;
            }
        }
    }
}
