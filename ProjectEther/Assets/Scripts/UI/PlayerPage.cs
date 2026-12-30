using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static OsuVR.MainMenuStyle;
using static OsuVR.MenuPageStyle;

namespace OsuVR
{
    /// <summary>两张个人页面沿用展台的阅读平面和大厅，切换时不重新加载场景。</summary>
    internal abstract class PlayerPage : MonoBehaviour
    {
        private Action returnHome;
        private Button back;
        private bool showing;
        protected RectTransform Body { get; private set; }

        internal static T Create<T>(Transform parent, string name, string title, Action close)
            where T : PlayerPage
        {
            var canvas = UILayoutHelper.CreateCanvas(name, 660, 495);
            canvas.gameObject.SetActive(false);
            canvas.worldCamera = Camera.main;
            canvas.sortingOrder = 110;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;
            var root = (RectTransform)canvas.transform;
            root.SetParent(parent, false);
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one * .5f;
            root.localScale = Vector3.one * .0025f;
            root.localPosition = HomePosition;
            var page = canvas.gameObject.AddComponent<T>();
            page.returnHome = close;
            page.Body = Rect(root, "PlayerPage", 0, 0, 660, 495);
            var body = page.Body;
            MenuLightShade.Place(body, -8);
            var label = Label(
                body,
                "PageTitle",
                LocalizationManager.GetText(title),
                title,
                24,
                6,
                260,
                49,
                25
            );
            label.fontStyle = FontStyles.Bold;
            HeaderSeam(body, 61, 24, .66f, Cyan);
            page.back = SongSelectionStyle.Button(
                body,
                "PlayerBack",
                "",
                MenuPageStyle.Font,
                page.Close,
                24,
                439,
                136,
                46,
                17,
                MenuCue.Back
            );
            MainMenuStyle.StyleButton(page.back, new Color32(21, 18, 33, 72), Cyan);
            var text = page.back.GetComponentInChildren<TextMeshProUGUI>(true);
            SongSelectionStyle.Place(text.rectTransform, 22, 0, 110, 42);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.fontStyle = FontStyles.Bold;
            text.gameObject.AddComponent<LocalizedText>().SetKey("ui_back");
            var rect = (RectTransform)page.back.transform;
            Stroke(rect, 12, 14, 5, 21, Rule, 1.45f);
            Stroke(rect, 5, 21, 12, 28, Rule, 1.45f);
            Stroke(rect, 1, 41, 26, 41, Cyan);
            Stroke(rect, 30, 41, 121, 41, DimRule);
            Stroke(rect, 121, 41, 129, 35, DimRule);
            page.Build();
            MenuReveal.Fade(body, duration: .20f);
            return page;
        }

        internal void Show()
        {
            if (showing)
                return;
            showing = true;
            gameObject.SetActive(true);
            LocalizationManager.OnLanguageChanged += RefreshText;
            LockBack(false);
            Enter();
            RefreshText();
            RefreshRays();
        }

        private void Close()
        {
            if (!showing || !back.IsInteractable() || PlayerDataRecovery.Required)
                return;
            gameObject.SetActive(false);
            returnHome();
            RefreshRays();
        }

        private void OnDisable()
        {
            if (!showing)
                return;
            showing = false;
            LocalizationManager.OnLanguageChanged -= RefreshText;
            Leave();
        }

        private static void RefreshRays()
        {
            Canvas.ForceUpdateCanvases();
            RayController.NotifyUICanvasChanged();
        }

        protected void LockBack(bool locked) =>
            back.interactable = !locked && !PlayerDataRecovery.Required;

        protected abstract void Build();
        protected abstract void Enter();
        protected abstract void RefreshText();

        protected virtual void Leave() { }
    }
}
