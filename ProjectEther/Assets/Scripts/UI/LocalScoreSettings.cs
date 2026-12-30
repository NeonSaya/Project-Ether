using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static OsuVR.ScoreDialog;

namespace OsuVR
{
    /// <summary>游戏设置内的昵称与本地成绩管理，独立于画质和玩法的重置。</summary>
    internal sealed class LocalScoreSettings : MonoBehaviour
    {
        private ScoreDialog dialog;
        private TextMeshProUGUI player;

        internal static void Build(
            RectTransform page,
            RectTransform surface,
            ScrollRect scroll,
            ScoreDialog sharedDialog = null
        )
        {
            MenuPageStyle.Divider(page);
            var row = SongSelectionStyle.Rect(page, "LocalScoreSettings", 0, 0, 556, 104);
            var settings = row.gameObject.AddComponent<LocalScoreSettings>();
            // 与设置页共用同一遮罩对话框，避免同层面板挂多个 CanvasGroup 或重名弹窗
            settings.dialog = sharedDialog ?? new ScoreDialog(surface, scroll);
            Label(row, "Nickname", 0, 0, 144, 44, 17)
                .gameObject.AddComponent<LocalizedText>()
                .SetKey("ui_score_name");
            settings.player = Label(row, "PlayerName", 146, 0, 230, 44, 19);
            settings.player.color = MainMenuStyle.Cyan;
            settings.player.text = LocalScoreStore.Nickname;
            Action(row, "EditNickname", "ui_score_edit", settings.Edit, 386, 0, 160, MenuCue.Open);
            var clear = Action(
                row,
                "ClearScores",
                "ui_scores_clear",
                settings.ConfirmClear,
                0,
                58,
                546,
                MenuCue.Reset
            );
            StyleRoseOutline(clear);
        }

        private void OnDisable() => dialog?.Close();

        internal void RefreshNickname()
        {
            if (player != null)
                player.text = LocalScoreStore.Nickname;
        }

        private void Edit()
        {
            if (dialog.IsOpen)
                return;
            dialog.Open("ui_score_edit", 632, 474);
            var panel = dialog.Panel;
            var hint = Label(panel, "NameHint", 24, 69, 584, 34, 16);
            hint.text = string.Format(
                LocalizationManager.GetText("ui_score_hint"),
                LocalScoreStore.NameLimit
            );
            hint.color = MainMenuStyle.Muted;
            var field = SongSearchKeyboard.CreateField(
                panel,
                MenuPageStyle.Font,
                "ScoreName",
                108,
                584,
                560,
                LocalScoreStore.Nickname,
                LocalScoreStore.NameLimit
            );
            var keys = SongSelectionStyle.Rect(panel, "NicknameKeyboard", 24, 164, 702, 278);
            var keyboard = keys.gameObject.AddComponent<SongSearchKeyboard>();
            keyboard.Build(panel, field, MenuPageStyle.Font, "ui_score_name");
            keyboard.EnableCaseSwitch();
            SongSelectionStyle.Place(keys, 24, 164, 702, 278);
            keys.localScale = Vector3.one * (584f / 702f);
            keyboard.Show();
            field.onSelect.AddListener(_ => keyboard.Show());
            Action(
                panel,
                "CancelName",
                "ui_playlist_cancel",
                dialog.Close,
                24,
                410,
                180,
                MenuCue.Back
            );
            Action(
                panel,
                "SaveName",
                "ui_playlist_save",
                () =>
                {
                    if (System.Array.Exists(field.text.ToCharArray(), char.IsControl))
                    {
                        hint.text = LocalizationManager.GetText("ui_score_invalid_name");
                        hint.color = MainMenuStyle.Rose;
                        return;
                    }
                    LocalScoreStore.SetNickname(field.text);
                    player.text = LocalScoreStore.Nickname;
                    dialog.Close();
                },
                428,
                410,
                180,
                MenuCue.Confirm
            );
        }

        private void ConfirmClear()
        {
            if (dialog.IsOpen)
                return;
            dialog.Open("ui_scores_clear", 632, 286);
            var panel = dialog.Panel;
            var warning = Label(panel, "ClearWarning", 24, 78, 584, 46, 19);
            warning.text = LocalizationManager.GetText("ui_scores_clear_warning");
            warning.color = MainMenuStyle.Rose;
            Label(panel, "Preserved", 24, 128, 584, 42, 17).text = LocalizationManager.GetText(
                "ui_scores_preserve"
            );
            var cancel = Action(
                panel,
                "CancelClear",
                "ui_playlist_cancel",
                dialog.Close,
                24,
                216,
                182,
                MenuCue.Back
            );
            var confirmClear = DeleteAction(
                panel,
                "ConfirmClearScores",
                "ui_scores_confirm",
                () =>
                {
                    cancel.gameObject.SetActive(false);
                    panel.Find("ConfirmClearScores").gameObject.SetActive(false);
                    StartCoroutine(ClearScores(warning));
                },
                388,
                216,
                220,
                MenuCue.Reset
            );
            StyleRoseOutline(confirmClear);
            confirmClear.BeginConfirmation();
        }

        private IEnumerator ClearScores(TextMeshProUGUI warning)
        {
            var operation = LocalScoreStore.Current.Clear();
            while (!operation.IsCompleted)
                yield return null;
            warning.color = operation.Result ? MainMenuStyle.Cyan : MainMenuStyle.Rose;
            warning.text = LocalizationManager.GetText(
                operation.Result ? "ui_scores_cleared" : "ui_score_delete_error"
            );
            Action(
                dialog.Panel,
                "ReturnToSettings",
                "ui_back",
                dialog.Close,
                24,
                216,
                182,
                MenuCue.Back
            );
        }
    }
}
