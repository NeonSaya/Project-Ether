using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using static OsuVR.LocalizationManager;
using static OsuVR.PlayerArchiveJson;

namespace OsuVR
{
    internal sealed class PlayerArchivePage : PlayerPage
    {
        private const int PageSize = 4;
#if UNITY_ANDROID && !UNITY_EDITOR
        private static readonly bool UsesSaf = true;
#else
        private static readonly bool UsesSaf = false;
#endif
        private static readonly Color Card = new Color32(22, 18, 34, 204);
        private static readonly Color Lavender = new Color32(196, 173, 224, 255);

        private sealed class Row
        {
            internal Button Button;
            internal TextMeshProUGUI Source,
                Title,
                Detail,
                Action;
            internal Image Marker;
        }

        private readonly struct SettingsView
        {
            internal readonly string Platform,
                Nickname;
            internal readonly Language? Language;

            internal SettingsView(string json)
            {
                var root = PlayerArchiveJson.Read(PlayerArchiveJson.Encode(json));
                var preferences = PlayerArchiveJson.Object(root.Field("preferences"));
                Platform = PlayerArchiveJson.String(root.Field("sourcePlatform"));
                Nickname = preferences.Field("nickname") as string;
                var language = preferences.Field("language");
                Language = language == null ? null : (Language)PlayerArchiveJson.Integer(language);
            }
        }

        private enum DialogStep
        {
            None,
            Preview,
            Confirm,
            SaveCopy,
            Invalid,
        }

        private readonly Row[] rows = new Row[PageSize];
        private List<PlayerArchive.Snapshot> snapshots = new List<PlayerArchive.Snapshot>();
        private PlayerArchive archive;
        private PlayerArchive.Summary current;
        private PlayerArchive.Preview preview;
        private PlayerArchive.Review currentReview;
        private SettingsView reviewedSettings;
        private SettingsView currentSettings,
            previewSettings;
        private ScoreDialog dialog;
        private DialogStep dialogStep;
        private string dialogError,
            dialogExternalName;
        private PlayerArchive.Snapshot dialogSnapshot;
        private float dialogReadyAt;
        private int lastDialogClickFrame = -1;
        private Button deferredDialogAction;
        private readonly List<(TextMeshProUGUI Label, Func<string> Value)> dialogText =
            new List<(TextMeshProUGUI, Func<string>)>();

        private RectTransform normal,
            recovery;
        private TextMeshProUGUI latest,
            localSummary,
            recoveryTitle,
            recoveryHelp,
            status,
            empty,
            pageNumber;
        private Button create,
            folder,
            refresh,
            import,
            saveCopy,
            previous,
            next,
            retry;
        private int page,
            visibility;
        private bool active,
            working,
            transaction,
            choosingCopy,
            safPending;
        private float pollAt,
            safDeadline;
        private string statusKey;
        private Button browseRecovery;
        private Button recoveryOptions;
        private Button quitRecovery;
        private bool retryFailed;
        private bool recoveryBrowse;
        private bool previewForRecovery;
        private bool refreshOnIdle;

        private bool BrowsingRecovery => PlayerDataRecovery.Required && recoveryBrowse;
        private bool HasDamagedCurrent => currentReview?.DamagedCount > 0;

#if UNITY_EDITOR
        // Play Mode 测试使用临时存档和内存设置，避免调用真机偏好写入。
        private Func<string> testCaptureSettings = null;
        private Action<string> testApplySettings = null;
#endif

        protected override void Build()
        {
            dialog = new ScoreDialog(Body);
            normal = MenuPageStyle.Rect(Body, "ArchiveContent", 0, 0, 660, 495);
            latest = Label(
                normal,
                "ArchiveLatest",
                285,
                12,
                351,
                42,
                14,
                MainMenuStyle.Muted,
                TextAlignmentOptions.MidlineRight
            );

            var summary = CardAt(normal, "ArchiveSummary", 24, 66, 612, 62);
            localSummary = Label(summary, "CurrentData", 16, 1, 580, 32, 17);
            Label(summary, "Scope", 16, 31, 580, 27, 13, MainMenuStyle.Muted, key: "archive_scope");

            create = Action(
                normal,
                "ArchiveCreate",
                "archive_create",
                Create,
                24,
                136,
                UsesSaf ? 244 : 254,
                primary: true
            );
            if (UsesSaf)
            {
                import = Action(
                    normal,
                    "ArchiveImport",
                    "archive_import",
                    StartImport,
                    280,
                    136,
                    172
                );
                saveCopy = Action(
                    normal,
                    "ArchiveSaveCopy",
                    "archive_save_copy",
                    ChooseCopy,
                    464,
                    136,
                    172
                );
            }
            else
            {
                folder = Action(
                    normal,
                    "ArchiveFolder",
                    "archive_folder",
                    OpenFolder,
                    290,
                    136,
                    230
                );
                refresh = Action(
                    normal,
                    "ArchiveRefresh",
                    "archive_refresh",
                    Refresh,
                    532,
                    136,
                    104
                );
            }

            recoveryOptions = Action(
                normal,
                "ArchiveRecoveryOptions",
                "archive_recovery_options",
                ShowRecoveryOptions,
                24,
                136,
                UsesSaf ? 244 : 254,
                primary: true
            );

            var list = CardAt(normal, "ArchiveList", 24, 194, 612, 236);
            empty = Label(
                list,
                "ArchiveEmpty",
                12,
                84,
                588,
                68,
                16,
                MainMenuStyle.Muted,
                TextAlignmentOptions.Center
            );
            for (int i = 0; i < rows.Length; i++)
                rows[i] = BuildRow(list, i);

            status = Label(Body, "ArchiveStatus", 172, 439, 296, 46, 12, MainMenuStyle.Muted);
            Wrap(status);
            previous = PageArrow("ArchivePrevious", -1, 478);
            pageNumber = Label(
                normal,
                "ArchivePageNumber",
                524,
                439,
                66,
                46,
                13,
                MainMenuStyle.Muted,
                TextAlignmentOptions.Center
            );
            next = PageArrow("ArchiveNext", 1, 592);

            recovery = CardAt(Body, "ArchiveRecovery", 24, 143, 612, 176);
            recoveryTitle = Label(
                recovery,
                "ArchiveRecoveryHeading",
                16,
                10,
                580,
                36,
                18,
                MainMenuStyle.Rose
            );
            recoveryHelp = Label(
                recovery,
                "ArchiveRecoveryHelp",
                16,
                49,
                580,
                54,
                14,
                MainMenuStyle.Muted
            );
            Wrap(recoveryHelp);
            retry = Action(
                recovery,
                "ArchiveRetry",
                "archive_retry",
                Retry,
                16,
                108,
                184,
                primary: true
            );
            browseRecovery = Action(
                recovery,
                "ArchiveBrowseRecovery",
                "archive_browse_recovery",
                BrowseRecovery,
                212,
                108,
                210
            );
            quitRecovery = Action(
                recovery,
                "ArchiveQuitRecovery",
                "archive_quit_recovery",
                QuitRecovery,
                434,
                108,
                162
            );
        }

        private Button PageArrow(string name, int direction, int x)
        {
            var button = Action(normal, name, null, () => Turn(direction), x, 439, 44);
            var rect = (RectTransform)button.transform;
            MainMenuStyle.Stroke(
                rect,
                22 - direction * 3,
                16,
                22 + direction * 3,
                22,
                MainMenuStyle.Muted,
                1.5f
            );
            MainMenuStyle.Stroke(
                rect,
                22 + direction * 3,
                22,
                22 - direction * 3,
                28,
                MainMenuStyle.Muted,
                1.5f
            );
            return button;
        }

        private Row BuildRow(RectTransform list, int index)
        {
            var button = SongSelectionStyle.Button(
                list,
                $"ArchiveRow{index}",
                "",
                MenuPageStyle.Font,
                () => SelectRow(index),
                1,
                6 + index * 56,
                610,
                56,
                cue: MenuCue.Open
            );
            var rect = (RectTransform)button.transform;
            button.transform.Find("Text").gameObject.SetActive(false);
            MainMenuStyle.StyleButton(button, new Color32(24, 19, 35, 130));
            if (index > 0)
                MainMenuStyle.HorizontalRule(rect, 0, MainMenuStyle.DimRule, 12);

            var marker = MenuPageStyle.Rect(rect, "ArchiveSourceMarker", 13, 16, 52, 25);
            return new Row
            {
                Button = button,
                Source = Label(
                    marker,
                    "ArchiveSource",
                    0,
                    0,
                    52,
                    25,
                    11.5f,
                    align: TextAlignmentOptions.Center
                ),
                Title = Label(rect, "ArchiveRowTitle", 80, 1, 398, 28, 15),
                Detail = Label(
                    rect,
                    "ArchiveRowDetail",
                    80,
                    29,
                    398,
                    25,
                    12.5f,
                    MainMenuStyle.Muted
                ),
                Action = Label(
                    rect,
                    "ArchiveRowAction",
                    482,
                    0,
                    116,
                    56,
                    13,
                    MainMenuStyle.Cyan,
                    TextAlignmentOptions.MidlineRight
                ),
                Marker = MainMenuStyle.HorizontalRule(marker, 23, MainMenuStyle.Cyan, 5),
            };
        }

        protected override void Enter()
        {
            visibility++;
            active = true;
            archive ??= new PlayerArchive(PlayerDataRecovery.Root, LocalScoreStore.Current);
            pollAt = 0;
            if (working)
            {
                refreshOnIdle = true;
                return;
            }

            RefreshOnEnter();
        }

        private void RefreshOnEnter()
        {
            if (PlayerDataRecovery.Required && !BrowsingRecovery)
                SetStatus(retryFailed ? "archive_recovery_failed" : null);
            else
                Refresh();
        }

        protected override void Leave()
        {
            visibility++;
            active = false;
            choosingCopy = false;
            CloseDialog();
        }

        private void Update()
        {
            if (!active)
                return;

            float now = Time.realtimeSinceStartup;
            if (deferredDialogAction != null && now >= dialogReadyAt)
            {
                deferredDialogAction.interactable = true;
                deferredDialogAction = null;
            }

            if (!UsesSaf || !CanAct)
                return;
            if (!Application.isFocused || now < pollAt)
                return;

            pollAt = now + 0.35f;
            HandleTransfer(PlayerArchiveTransfer.Poll(), now);
        }

        private void HandleTransfer(PlayerArchiveTransfer.Result result, float now)
        {
            switch (result.Status)
            {
                case PlayerArchiveTransfer.State.Pending:
                    if (!safPending)
                        MarkSafPending(now);
                    break;
                case PlayerArchiveTransfer.State.Succeeded:
                    safPending = false;
                    if (result.Kind == PlayerArchiveTransfer.Operation.Import)
                    {
                        int entered = visibility;
                        RunWork(
                            "archive_checking",
                            false,
                            async () =>
                            {
                                await LoadList();
                                await OpenPreview(result.ImportedZipPath, false, entered);
                            },
                            allowRecovery: BrowsingRecovery
                        );
                    }
                    else
                        SetStatus("archive_saved_copy");
                    break;
                case PlayerArchiveTransfer.State.Cancelled:
                    safPending = false;
                    SetStatus("archive_saf_cancelled");
                    break;
                case PlayerArchiveTransfer.State.Failed:
                    safPending = false;
                    SetStatus(
                        result.Kind == PlayerArchiveTransfer.Operation.Import
                            ? "archive_import_failed"
                            : "archive_copy_failed"
                    );
                    break;
                case PlayerArchiveTransfer.State.Idle when safPending && now >= safDeadline:
                    safPending = false;
                    SetStatus("archive_transfer_unavailable");
                    break;
            }
        }

        private void MarkSafPending(float now)
        {
            safPending = true;
            // 丢失桥接回执时仍可返回大厅，且页面内有明确失败出口。
            safDeadline = now + 15 * 60;
            SetStatus("archive_saf_waiting");
        }

        private void StartImport()
        {
            if (!CanAct || safPending)
                return;
            choosingCopy = false;
            if (PlayerArchiveTransfer.Import())
                MarkSafPending(Time.realtimeSinceStartup);
            else
                SetStatus("archive_import_failed");
        }

        private void ChooseCopy()
        {
            if (!CanAct || safPending || snapshots.Count == 0)
                return;
            choosingCopy = !choosingCopy;
            SetStatus(choosingCopy ? "archive_choose_copy" : null);
        }

        private void OpenFolder()
        {
            if (CanAct)
                SetStatus(
                    PlayerArchiveTransfer.OpenDirectory()
                        ? "archive_pc_hint"
                        : "archive_folder_failed"
                );
        }

        private void Create() =>
            RunWork(
                "archive_creating",
                true,
                async () =>
                {
                    var exported = await archive.ExportAsync(
                        CaptureSettings(),
                        PlayerArchiveSettings.Validate
                    );
                    current = exported;
                    PlayerArchive.RememberSnapshotSummary(
                        exported.Path,
                        PlayerArchive.ReadSnapshotStamp(exported.Path),
                        exported
                    );
                    await RefreshAfterCommit("archive_created", "archive_created_refresh_failed");
                }
            );

        private void Refresh() =>
            RunWork(
                "archive_loading",
                false,
                async () =>
                {
                    await LoadList();
                    if (!BrowsingRecovery)
                        await LoadCurrent();
                    SetStatus(null);
                },
                allowRecovery: BrowsingRecovery
            );

        private void Turn(int offset)
        {
            int target = page + offset;
            if (target < 0 || target >= PageCount)
                return;
            RunWork(
                "archive_loading",
                false,
                () => LoadPage(target),
                allowRecovery: BrowsingRecovery
            );
        }

        private async Task LoadList()
        {
            var listing = await archive.ListAsync();
            await PlayerArchive.InspectPageAsync(listing, 0, PageSize);
            PlayerArchive.UpdateSnapshotLabels(listing);
            snapshots = listing;
            page = 0;
        }

        private async Task LoadPage(int target)
        {
            await PlayerArchive.InspectPageAsync(snapshots, target * PageSize, PageSize);
            PlayerArchive.UpdateSnapshotLabels(snapshots);
            page = target;
            SetStatus(choosingCopy ? "archive_choose_copy" : null);
        }

        private async Task LoadCurrent()
        {
            current = null;
            current = await archive.ReadCurrentSummaryAsync(
                CaptureSettings(),
                PlayerArchiveSettings.Validate
            );
        }

        private string CaptureSettings()
        {
            try
            {
#if UNITY_EDITOR
                string json = testCaptureSettings?.Invoke() ?? PlayerArchiveSettings.Capture();
#else
                string json = PlayerArchiveSettings.Capture();
#endif
                currentSettings = new SettingsView(json);
                return json;
            }
            catch (Exception ex)
            {
                throw new PlayerArchive.ArchiveException(
                    PlayerArchive.Error.SettingsFailure,
                    "无法读取本机设置",
                    ex,
                    null
                );
            }
        }

        private void ApplySettings(string json)
        {
#if UNITY_EDITOR
            if (testApplySettings != null)
            {
                testApplySettings(json);
                return;
            }
#endif
            PlayerArchiveSettings.Apply(json);
        }

        private void SelectRow(int slot)
        {
            int index = page * PageSize + slot;
            if (
                !CanAct
                || safPending
                || index >= snapshots.Count
                || lastDialogClickFrame == Time.frameCount
            )
                return;
            string path = snapshots[index].Path;
            int entered = visibility;
            RunWork(
                "archive_checking",
                false,
                () => OpenPreview(path, choosingCopy, entered),
                allowRecovery: BrowsingRecovery
            );
        }

        private async Task OpenPreview(string path, bool copy, int entered)
        {
            SettingsView incoming = default;
            var stamp = PlayerArchive.ReadSnapshotStamp(path);
            PlayerArchive.Preview checkedArchive;
            try
            {
                checkedArchive = await archive.PreviewAsync(
                    path,
                    json =>
                    {
                        PlayerArchiveSettings.Validate(json);
                        incoming = new SettingsView(json);
                    }
                );
            }
            catch (PlayerArchive.ArchiveException ex)
                when (ex.Kind == PlayerArchive.Error.InvalidArchive
                    || ex.Kind == PlayerArchive.Error.UnsupportedVersion
                    || ex.Kind == PlayerArchive.Error.IncompatiblePaths
                    || ex.Kind == PlayerArchive.Error.IoFailure
                )
            {
                PlayerArchive.ForgetSnapshotSummary(path);
                if (active && visibility == entered)
                {
                    var invalid = snapshots.Find(snapshot => snapshot.Path == path);
                    if (invalid != null)
                        invalid.IndexError = ex.Kind;
                    SetDialogFile(path, invalid);
                    dialogError = ErrorKey(ex.Kind);
                    ShowDialog(DialogStep.Invalid);
                }
                SetStatus(ErrorKey(ex.Kind));
                return;
            }

            var counts = PlayerArchive.RememberSnapshotSummary(path, stamp, checkedArchive);
            if (!active || visibility != entered)
            {
                SetStatus(null);
                return;
            }
            var item = snapshots.Find(snapshot => snapshot.Path == path);
            if (item != null)
            {
                item.IndexError = null;
                item.CreatedUtc = checkedArchive.CreatedUtc;
                item.Platform = incoming.Platform;
                item.ValidatedSummary = counts ?? new PlayerArchive.SnapshotCounts(checkedArchive);
                PlayerArchive.UpdateSnapshotLabels(snapshots);
            }
            bool rescue = BrowsingRecovery && !copy;
            PlayerArchive.Review reviewed = null;
            SettingsView localSettings = default;
            if (!copy && !rescue)
            {
                string settings = CaptureSettings();
                localSettings = currentSettings;
                reviewed = await archive.ReviewCurrentAsync(
                    settings,
                    PlayerArchiveSettings.Validate
                );
            }

            if (
                !active
                || visibility != entered
                || (!copy && rescue != PlayerDataRecovery.Required)
            )
            {
                SetStatus(null);
                return;
            }

            currentReview = reviewed;
            reviewedSettings = localSettings;
            preview = checkedArchive;
            previewSettings = incoming;
            previewForRecovery = rescue;
            SetDialogFile(path, item);
            ShowDialog(copy ? DialogStep.SaveCopy : DialogStep.Preview);
            SetStatus(null);
        }

        private void ContinueRestore(RectTransform panel)
        {
            if (TakeDialogClick(panel, DialogStep.Preview, requireDelay: true))
                ShowDialog(DialogStep.Confirm);
        }

        private void ConfirmRestore(RectTransform panel)
        {
            if (!TakeDialogClick(panel, DialogStep.Confirm, requireDelay: true))
                return;

            var confirmed = preview;
            var review = currentReview;
            bool rescue = previewForRecovery;
            CloseDialog();
            if (
                rescue != PlayerDataRecovery.Required
                || (rescue && !BrowsingRecovery)
                || PlayerDataRecovery.OtherPlayer
                || (!rescue && review == null)
            )
            {
                RefreshText();
                return;
            }

            RunWork(
                "archive_restoring",
                true,
                async () =>
                {
                    using var reservation = PlayerDataRecovery.Reserve();
                    if (rescue)
                    {
                        await archive.RescueAsync(
                            confirmed,
                            CaptureSettings,
                            PlayerArchiveSettings.Validate,
                            ApplySettings
                        );
                        // 救援入口完成后，沿统一入口核对未完成标记并恢复正常访问。
                        if (!PlayerDataRecovery.TryRecover())
                        {
                            SetStatus("archive_rescue_failed");
                            return;
                        }
                        recoveryBrowse = retryFailed = false;
                    }
                    else
                    {
                        await archive.RestoreReviewedAsync(
                            confirmed,
                            review,
                            CaptureSettings,
                            PlayerArchiveSettings.Validate,
                            ApplySettings
                        );
                    }

                    ClearSession();
                    current = confirmed;
                    await RefreshAfterCommit(
                        rescue ? "archive_rescue_restored" : "archive_restored",
                        "archive_restored_refresh_failed",
                        reloadSettings: true
                    );
                },
                allowRecovery: rescue
            );
        }

        private async Task RefreshAfterCommit(
            string success,
            string refreshFailed,
            bool reloadSettings = false
        )
        {
            try
            {
                if (reloadSettings)
                    CaptureSettings();
                await LoadList();
                SetStatus(success);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PlayerArchivePage] 无法刷新备份页: {ex.GetType().Name}");
                SetStatus(refreshFailed);
            }
        }

        private void ConfirmCopy(RectTransform panel)
        {
            if (safPending || !TakeDialogClick(panel, DialogStep.SaveCopy, requireDelay: true))
                return;
            string path = preview.SourcePath;
            CloseDialog();
            choosingCopy = false;
            if (PlayerArchiveTransfer.Export(path))
                MarkSafPending(Time.realtimeSinceStartup);
            else
                SetStatus("archive_copy_failed");
        }

        private void BrowseRecovery()
        {
            if (
                !active
                || working
                || !retryFailed
                || !PlayerDataRecovery.Required
                || PlayerDataRecovery.OtherPlayer
                || PlayerDataRecovery.StorageUnavailable
                || dialog.IsOpen
            )
                return;
            recoveryBrowse = true;
            Refresh();
        }

        private void ShowRecoveryOptions()
        {
            if (!BrowsingRecovery || !CanAct)
                return;
            recoveryBrowse = false;
            choosingCopy = false;
            SetStatus("archive_recovery_failed");
        }

        private void QuitRecovery()
        {
            if (
                active
                && !working
                && PlayerDataRecovery.Required
                && !recoveryBrowse
                && !dialog.IsOpen
            )
                Application.Quit();
        }

        private void Retry()
        {
            if (
                !active
                || working
                || !PlayerDataRecovery.Required
                || PlayerDataRecovery.OtherPlayer
                || recoveryBrowse
                || dialog.IsOpen
            )
                return;

            // 先锁住底层，再调用主线程回滚入口。
            RunWork(
                "archive_recovering",
                true,
                async () =>
                {
                    await Task.Yield();
                    if (!PlayerDataRecovery.TryRecover())
                    {
                        retryFailed = true;
                        SetStatus("archive_recovery_failed");
                        return;
                    }
                    recoveryBrowse = retryFailed = false;
                    ClearSession();
                    await LoadList();
                    await LoadCurrent();
                    SetStatus("archive_recovered");
                },
                allowRecovery: true
            );
        }

        private static void ClearSession()
        {
            var context = GameContext.Instance;
            if (context == null)
                return;
            context.ClearResult();
            context.RecentScore = null;
            context.PlaylistName = null;
            context.PlaylistMap = null;
            context.PlaylistScroll = 1f;
            context.ShouldRetry = false;
        }

        private bool CanAct =>
            active
            && !working
            && !dialog.IsOpen
            && (!PlayerDataRecovery.Required || recoveryBrowse);
        private int PageCount => snapshots.Count == 0 ? 0 : (snapshots.Count - 1) / PageSize + 1;

        private async void RunWork(
            string progress,
            bool locksBack,
            Func<Task> work,
            bool allowRecovery = false
        )
        {
            if (
                !active
                || working
                || dialog.IsOpen
                || (!allowRecovery && PlayerDataRecovery.Required)
            )
                return;

            working = true;
            transaction = locksBack;
            SetStatus(progress);
            try
            {
                await work();
            }
            catch (PlayerArchive.ArchiveException ex)
            {
                if (ex.Kind == PlayerArchive.Error.RecoveryRequired)
                {
                    if (!PlayerDataRecovery.Required)
                    {
                        recoveryBrowse = retryFailed = false;
                        PlayerDataRecovery.Require();
                    }
                    SetStatus(BrowsingRecovery ? "archive_rescue_failed" : ErrorKey(ex.Kind));
                }
                else
                {
                    SetStatus(
                        ex.Kind != PlayerArchive.Error.CurrentDataChanged
                        && !BrowsingRecovery
                        && !string.IsNullOrEmpty(ex.AutomaticBackupPath)
                            ? "archive_failed_protected"
                            : ErrorKey(ex.Kind)
                    );
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PlayerArchivePage] 备份页操作失败: {ex.GetType().Name}");
                SetStatus("archive_io_failed");
            }
            finally
            {
                working = transaction = false;
                if (this != null && active)
                {
                    if (refreshOnIdle && !dialog.IsOpen)
                    {
                        refreshOnIdle = false;
                        RefreshOnEnter();
                    }
                    else
                        RefreshText();
                }
            }
        }

        private static string ErrorKey(PlayerArchive.Error error) =>
            error switch
            {
                PlayerArchive.Error.InvalidArchive => "archive_invalid",
                PlayerArchive.Error.UnsupportedVersion => "archive_version",
                PlayerArchive.Error.CurrentDataInvalid => "archive_current_invalid",
                PlayerArchive.Error.CurrentDataChanged => "archive_current_changed",
                PlayerArchive.Error.SettingsFailure => "archive_settings_failed",
                PlayerArchive.Error.IncompatiblePaths => "archive_incompatible_paths",
                PlayerArchive.Error.OtherInstance => "archive_other_instance",
                PlayerArchive.Error.RecoveryRequired => "archive_recovery_required",
                _ => "archive_io_failed",
            };

        private void SetStatus(string key)
        {
            statusKey = key;
            if (this != null && active)
                RefreshText();
        }

        protected override void RefreshText()
        {
            if (normal == null)
                return;

            bool needsRecovery = PlayerDataRecovery.Required;
            bool showRecoveryOptions = needsRecovery && !recoveryBrowse;
            normal.gameObject.SetActive(!showRecoveryOptions);
            recovery.gameObject.SetActive(showRecoveryOptions);
            retry.interactable = quitRecovery.interactable = !working;
            retry.gameObject.SetActive(!PlayerDataRecovery.OtherPlayer);
            bool blocked = PlayerDataRecovery.StorageUnavailable;
            browseRecovery.gameObject.SetActive(
                retryFailed && !PlayerDataRecovery.OtherPlayer && !blocked
            );
            browseRecovery.interactable = !working;
            if (showRecoveryOptions)
            {
                SetDynamic(
                    recoveryTitle,
                    GetText(
                        PlayerDataRecovery.OtherPlayer ? "archive_in_use"
                        : blocked ? "archive_storage_unavailable"
                        : "archive_recovery_required"
                    )
                );
                SetDynamic(
                    recoveryHelp,
                    GetText(
                        PlayerDataRecovery.OtherPlayer ? "archive_restart"
                        : blocked ? "archive_storage_help"
                        : "archive_recovery_help"
                    )
                );
            }

            string message = statusKey;
            if (showRecoveryOptions && !working && (blocked || PlayerDataRecovery.OtherPlayer))
                message = "";
            if (string.IsNullOrEmpty(message))
            {
                if (safPending)
                    message = "archive_saf_waiting";
                else if (choosingCopy)
                    message = "archive_choose_copy";
                else if (showRecoveryOptions)
                    message =
                        PlayerDataRecovery.OtherPlayer || blocked
                            ? ""
                            : "archive_recovery_required";
                else if (!UsesSaf)
                    message = "archive_pc_hint";
            }
            SetDynamic(status, message == null ? "" : GetText(message));
            status.color = needsRecovery ? MainMenuStyle.Rose : MainMenuStyle.Muted;
            LockBack(needsRecovery || transaction || dialog.IsOpen);
            if (showRecoveryOptions)
                return;

            var last = snapshots.Find(row => row.Source != PlayerArchive.SnapshotSource.External);
            SetDynamic(
                latest,
                last == null
                    ? GetText("archive_never")
                    : Format("archive_latest", DateLabel(last.CreatedUtc))
            );
            SetDynamic(
                localSummary,
                needsRecovery ? GetText("archive_rescue_current")
                    : current == null
                        ? GetText(working ? "archive_loading" : "archive_summary_unavailable")
                    : Format(
                        "archive_summary",
                        Count(current.ScoreCount),
                        Count(current.FavoriteCount),
                        Count(current.PlaylistCount)
                    )
            );

            bool controls = CanAct;
            create.gameObject.SetActive(!needsRecovery);
            create.interactable = controls && !safPending && !needsRecovery;
            recoveryOptions.gameObject.SetActive(needsRecovery);
            recoveryOptions.interactable = controls;
            if (UsesSaf)
            {
                import.interactable = controls && !safPending;
                saveCopy.interactable = controls && !safPending && snapshots.Count > 0;
                var caption = saveCopy.GetComponentInChildren<LocalizedText>(true);
                string key = choosingCopy ? "archive_cancel" : "archive_save_copy";
                if (caption.localizationKey != key)
                    caption.SetKey(key);
            }
            else
            {
                folder.interactable = refresh.interactable = controls;
            }
            int pages = PageCount;
            bool showPaging = pages > 1;
            previous.gameObject.SetActive(showPaging);
            pageNumber.gameObject.SetActive(showPaging);
            next.gameObject.SetActive(showPaging);
            previous.interactable = showPaging && controls && page > 0;
            next.interactable = showPaging && controls && page + 1 < pages;
            if (showPaging)
                pageNumber.text = Format("archive_page", page + 1, pages);
            empty.gameObject.SetActive(snapshots.Count == 0);
            SetDynamic(empty, GetText(working ? "archive_loading" : "archive_empty"));

            for (int slot = 0; slot < rows.Length; slot++)
            {
                int index = page * PageSize + slot;
                var row = rows[slot];
                row.Button.gameObject.SetActive(index < snapshots.Count);
                if (index < snapshots.Count)
                    RenderRow(row, snapshots[index], controls);
            }
            foreach (var (label, value) in dialogText)
                SetDynamic(label, value());
        }

        private void RenderRow(Row row, PlayerArchive.Snapshot item, bool controls)
        {
            row.Button.interactable = controls && !safPending;
            var (label, color) = item.Source switch
            {
                PlayerArchive.SnapshotSource.Manual => ("archive_manual", MainMenuStyle.Cyan),
                PlayerArchive.SnapshotSource.Automatic => ("archive_automatic", Lavender),
                _ => ("archive_external", MainMenuStyle.Amber),
            };
            SetDynamic(row.Source, GetText(label));
            row.Source.color = color;
            row.Marker.color = color;

            string date = DateLabel(item.CreatedUtc);
            string platform = item.Platform == "android" ? "archive_android" : "archive_windows";
            if (item.Source == PlayerArchive.SnapshotSource.External)
            {
                string filename = ExternalName(item);
                SetDynamic(
                    row.Title,
                    item.Platform == null
                        ? filename
                        : Format("archive_external_line", date, GetText(platform), filename)
                );
            }
            else
            {
                SetDynamic(row.Title, GeneratedBackupLabel(item));
            }
            SetDynamic(
                row.Detail,
                item.IndexError.HasValue ? GetText(ErrorKey(item.IndexError.Value))
                    : item.ValidatedSummary is { } counts
                        ? Format(
                            "archive_row_counts",
                            Count(counts.ScoreCount),
                            Count(counts.FavoriteCount),
                            Count(counts.PlaylistCount)
                        )
                    : GetText(
                        item.Source == PlayerArchive.SnapshotSource.Automatic
                            ? "archive_before_restore"
                            : "archive_unchecked"
                    )
            );
            row.Detail.color = item.IndexError.HasValue ? MainMenuStyle.Rose : MainMenuStyle.Muted;
            SetDynamic(
                row.Action,
                GetText(
                    item.IndexError.HasValue ? "archive_details"
                    : choosingCopy ? "archive_save_copy"
                    : "archive_preview"
                )
            );
        }

        private void ShowDialog(DialogStep step)
        {
            dialogStep = step;
            deferredDialogAction = null;
            dialogReadyAt = Time.realtimeSinceStartup + 0.25f;
            dialogText.Clear();
            string title = step switch
            {
                DialogStep.Confirm => previewForRecovery
                    ? "archive_rescue_confirm_title"
                    : "archive_confirm_title",
                DialogStep.Preview when previewForRecovery => "archive_rescue_preview_title",
                DialogStep.SaveCopy => "archive_save_copy",
                DialogStep.Invalid => "archive_details",
                _ => "archive_preview_title",
            };
            bool compare = step == DialogStep.Preview || step == DialogStep.SaveCopy;
            dialog.Open(title, 612, compare ? 448 : 328);
            Body.GetComponent<CanvasGroup>().alpha = .04f;
            var panel = dialog.Panel;
            var filename = Label(panel, "ArchiveFileName", 24, 69, 564, 106, 15);
            Wrap(filename);
            filename.enableAutoSizing = true;
            filename.fontSizeMin = 11;
            filename.fontSizeMax = 15;
            Bind(filename, DialogFileName);

            if (compare)
            {
                BuildComparison(panel);
                bool crossPlatform = previewSettings.Platform != (UsesSaf ? "android" : "windows");
                string warning =
                    step == DialogStep.SaveCopy ? "archive_copy_hint"
                    : previewForRecovery
                        ? (
                            crossPlatform
                                ? "archive_rescue_cross_platform"
                                : "archive_rescue_current"
                        )
                    : HasDamagedCurrent
                        ? (
                            crossPlatform
                                ? "archive_damaged_preview_cross_platform"
                                : "archive_damaged_preview"
                        )
                    : crossPlatform ? "archive_cross_platform"
                    : "archive_restore_hint";
                var note = Label(
                    panel,
                    "ArchivePreviewNote",
                    24,
                    340,
                    564,
                    42,
                    13,
                    HasDamagedCurrent ? MainMenuStyle.Rose : MainMenuStyle.Amber,
                    key: warning
                );
                Wrap(note);
                ScoreDialog.Action(
                    panel,
                    "ArchiveCancel",
                    "archive_cancel",
                    () => Cancel(panel),
                    24,
                    388,
                    172
                );
                deferredDialogAction = ScoreDialog.Action(
                    panel,
                    step == DialogStep.SaveCopy ? "ArchiveConfirmCopy" : "ArchiveContinue",
                    step == DialogStep.SaveCopy ? "archive_save_copy"
                        : previewForRecovery ? "archive_rescue_continue"
                        : "archive_continue",
                    () =>
                    {
                        if (step == DialogStep.SaveCopy)
                            ConfirmCopy(panel);
                        else
                            ContinueRestore(panel);
                    },
                    402,
                    388,
                    186
                );
            }
            else if (step == DialogStep.Confirm)
            {
                var note = Label(
                    panel,
                    "ArchiveRestoreWarning",
                    24,
                    176,
                    564,
                    62,
                    15,
                    MainMenuStyle.Rose,
                    key: previewForRecovery ? "archive_rescue_confirm_warning"
                        : HasDamagedCurrent ? "archive_damaged_confirm_warning"
                        : "archive_replace_warning"
                );
                Wrap(note);
                ScoreDialog.Action(
                    panel,
                    "ArchiveCancel",
                    "archive_cancel",
                    () => Cancel(panel),
                    402,
                    264,
                    186
                );
                var confirm = ScoreDialog.Action(
                    panel,
                    "ArchiveConfirm",
                    previewForRecovery ? "archive_rescue_action" : "archive_restore",
                    () => ConfirmRestore(panel),
                    196,
                    264,
                    188,
                    MenuCue.Reset
                );
                ScoreDialog.StyleRoseOutline(confirm);
                deferredDialogAction = confirm;
            }
            else
            {
                var error = Label(
                    panel,
                    "ArchivePreviewError",
                    24,
                    176,
                    564,
                    56,
                    16,
                    MainMenuStyle.Rose,
                    key: dialogError
                );
                Wrap(error);
                if (dialogError == "archive_invalid")
                    Label(
                        panel,
                        "ArchiveCheckHelp",
                        24,
                        218,
                        564,
                        34,
                        13,
                        MainMenuStyle.Muted,
                        key: "archive_invalid_help"
                    );
                ScoreDialog.Action(
                    panel,
                    "ArchiveCancel",
                    "archive_close",
                    () => Cancel(panel),
                    402,
                    264,
                    186
                );
            }
            if (deferredDialogAction != null)
                deferredDialogAction.interactable = false;
            RefreshText();
        }

        private void BuildComparison(RectTransform panel)
        {
            var area = CardAt(panel, "ArchiveComparison", 24, 175, 564, 162);
            PlayerArchive.Summary onDevice = currentReview ?? current;
            var localSettings = currentReview == null ? currentSettings : reviewedSettings;
            Label(
                area,
                "ArchiveCurrentHeading",
                168,
                0,
                185,
                28,
                13,
                MainMenuStyle.Cyan,
                key: BrowsingRecovery ? "archive_rescue_unknown"
                    : HasDamagedCurrent ? "archive_current_readable"
                    : "archive_on_device"
            );
            Label(
                area,
                "ArchiveBackupHeading",
                366,
                0,
                185,
                28,
                13,
                MainMenuStyle.Cyan,
                key: "archive_in_backup"
            );

            MainMenuStyle.HorizontalRule(area, 29, MainMenuStyle.DimRule, 12);
            Compare(
                area,
                0,
                "archive_scores",
                () => BrowsingRecovery ? "—" : Count(onDevice?.ScoreCount),
                () => Count(preview.ScoreCount)
            );
            Compare(
                area,
                1,
                "archive_favorites",
                () => BrowsingRecovery ? "—" : Count(onDevice?.FavoriteCount),
                () => Count(preview.FavoriteCount)
            );
            Compare(
                area,
                2,
                "archive_playlists",
                () => BrowsingRecovery ? "—" : Count(onDevice?.PlaylistCount),
                () => Count(preview.PlaylistCount)
            );
            Compare(
                area,
                3,
                "archive_nickname",
                () => BrowsingRecovery ? "—" : Nickname(localSettings),
                () => Nickname(previewSettings)
            );
            Compare(
                area,
                4,
                "archive_language",
                () => BrowsingRecovery ? "—" : LanguageName(localSettings),
                () => LanguageName(previewSettings)
            );
        }

        private void Compare(
            RectTransform area,
            int row,
            string key,
            Func<string> mine,
            Func<string> theirs
        )
        {
            int y = 30 + 26 * row;
            Label(area, $"ArchiveMetric{row}", 12, y, 144, 26, 13, MainMenuStyle.Muted, key: key);
            Bind(Label(area, $"ArchiveCurrent{row}", 168, y, 184, 26, 13), mine);
            Bind(Label(area, $"ArchiveBackup{row}", 366, y, 186, 26, 13), theirs);
        }

        private void Bind(TextMeshProUGUI label, Func<string> value) =>
            dialogText.Add((label, value));

        private bool TakeDialogClick(RectTransform panel, DialogStep step, bool requireDelay)
        {
            // 旧窗口的双手点击不能提交新窗口的预览。
            if (
                !active
                || working
                || !ReferenceEquals(panel, dialog.Panel)
                || step == DialogStep.None
                || dialogStep != step
                || lastDialogClickFrame == Time.frameCount
                || (requireDelay && Time.realtimeSinceStartup < dialogReadyAt)
            )
                return false;

            lastDialogClickFrame = Time.frameCount;
            return true;
        }

        private void Cancel(RectTransform panel)
        {
            if (!TakeDialogClick(panel, dialogStep, requireDelay: false))
                return;
            CloseDialog();
            RefreshText();
        }

        private void CloseDialog()
        {
            dialog?.Close();
            if (Body != null)
                Body.GetComponent<CanvasGroup>().alpha = 1f;
            dialogStep = DialogStep.None;
            deferredDialogAction = null;
            dialogText.Clear();
            preview = null;
            currentReview = null;
            reviewedSettings = default;
            previewForRecovery = false;
            dialogSnapshot = null;
            dialogExternalName = dialogError = null;
        }

        private static RectTransform CardAt(
            Transform parent,
            string name,
            int x,
            int y,
            int w,
            int h
        )
        {
            var rect = MenuPageStyle.Rect(parent, name, x, y, w, h);
            SongSelectionStyle.Fill(rect, Card);
            MainMenuStyle.HorizontalRule(rect, 0, MainMenuStyle.Cyan, end: 0.10f);
            MainMenuStyle.HorizontalRule(rect, 0, MainMenuStyle.DimRule, start: 0.11f, end: 0.22f);
            MainMenuStyle.Stroke(rect, w, 0, w, 9, MainMenuStyle.DimRule);
            MainMenuStyle.Stroke(rect, w - 12, 0, w, 0, MainMenuStyle.DimRule);
            return rect;
        }

        private static TextMeshProUGUI Label(
            Transform parent,
            string name,
            int x,
            int y,
            int w,
            int h,
            float size,
            Color? color = null,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft,
            string key = null
        )
        {
            var label = MenuPageStyle.Label(
                parent,
                name,
                key == null ? "" : GetText(key),
                key,
                x,
                y,
                w,
                h,
                size,
                color,
                align
            );
            if (key == null)
                label.gameObject.AddComponent<LocalizedText>();
            return label;
        }

        private static void SetDynamic(TextMeshProUGUI label, string value)
        {
            if (label.text != value)
                label.GetComponent<LocalizedText>().SetTextDirectly(value);
        }

        private static Button Action(
            Transform parent,
            string name,
            string key,
            UnityAction click,
            int x,
            int y,
            int width,
            bool primary = false
        )
        {
            var button = SongSelectionStyle.Button(
                parent,
                name,
                key == null ? "" : GetText(key),
                MenuPageStyle.Font,
                click,
                x,
                y,
                width,
                46,
                width <= 110 ? 14 : 16,
                MenuCue.Tap
            );
            if (key != null)
                button
                    .GetComponentInChildren<TextMeshProUGUI>(true)
                    .gameObject.AddComponent<LocalizedText>()
                    .SetKey(key);
            if (primary)
                MainMenuStyle.StyleAction(
                    button,
                    MainMenuStyle.SelectedSurface,
                    MainMenuStyle.Cyan
                );
            else
                MainMenuStyle.HorizontalRule(
                    (RectTransform)button.transform,
                    43,
                    MainMenuStyle.DimRule,
                    7
                );
            return button;
        }

        private static void Wrap(TextMeshProUGUI label)
        {
#if UNITY_6000_0_OR_NEWER
            label.textWrappingMode = TextWrappingModes.Normal;
#else
            label.enableWordWrapping = true;
#endif
        }

        private void SetDialogFile(string path, PlayerArchive.Snapshot item)
        {
            dialogSnapshot = item;
            dialogExternalName =
                item == null ? ExternalName(path)
                : item.Source == PlayerArchive.SnapshotSource.External ? ExternalName(item)
                : null;
        }

        private string DialogFileName()
        {
            if (dialogExternalName != null)
                return dialogExternalName;

            var item = dialogSnapshot;
            string kind =
                item.Source == PlayerArchive.SnapshotSource.Automatic
                    ? "archive_automatic"
                    : "archive_manual";
            return Format("archive_platform_line", GetText(kind), GeneratedBackupLabel(item));
        }

        private static string GeneratedBackupLabel(PlayerArchive.Snapshot item)
        {
            string date = DateLabel(item.CreatedUtc, item.ShowSeconds);
            if (item.Platform == null)
                return item.ShortId == null
                    ? date
                    : Format("archive_platform_line", date, item.ShortId);

            string platform = GetText(
                item.Platform == "android" ? "archive_android" : "archive_windows"
            );
            return item.ShortId == null
                ? Format("archive_platform_line", date, platform)
                : Format("archive_generated_line", date, platform, item.ShortId);
        }

        private static string ExternalName(PlayerArchive.Snapshot item) =>
            item.DisplayName ??= ExternalName(item.Path);

        private static string ExternalName(string path)
        {
            // SAF 名称只进入界面文本，打开文件始终使用受控本机路径。
            string name = SanitizeDisplayName(PlayerArchiveTransfer.DisplayName(path));
            return name.Length > 0 ? name : SanitizeDisplayName(Path.GetFileName(path));
        }

        private static string SanitizeDisplayName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "";

            var clean = new StringBuilder(name.Length);
            for (int index = 0; index < name.Length; )
            {
                int width = char.IsSurrogatePair(name, index) ? 2 : 1;
                var category = CharUnicodeInfo.GetUnicodeCategory(name, index);
                switch (category)
                {
                    case UnicodeCategory.Control:
                    case UnicodeCategory.LineSeparator:
                    case UnicodeCategory.ParagraphSeparator:
                        if (char.IsWhiteSpace(name, index))
                            clean.Append(' ');
                        break;
                    case UnicodeCategory.Format:
                    case UnicodeCategory.Surrogate:
                        break;
                    default:
                        clean.Append(name, index, width);
                        break;
                }
                index += width;
            }

            return clean.ToString().Trim();
        }

        private static string Count(long? value) =>
            value?.ToString("N0", CultureInfo.CurrentCulture) ?? "—";

        private static string DateLabel(DateTime utc, bool showSeconds = false) =>
            utc.ToLocalTime()
                .ToString(
                    showSeconds ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm",
                    CultureInfo.InvariantCulture
                );

        private static string Nickname(SettingsView view) =>
            view.Platform == null ? "—" : view.Nickname ?? GetText("archive_default");

        private static string LanguageName(SettingsView view) =>
            view.Platform == null ? "—"
            : view.Language == Language.English ? GetText("archive_language_en")
            : view.Language == Language.Chinese ? GetText("archive_language_zh")
            : view.Language == Language.Japanese ? GetText("archive_language_ja")
            : GetText("archive_default");

        private static string Format(string key, params object[] args) =>
            string.Format(CultureInfo.CurrentCulture, GetText(key), args);
    }
}
