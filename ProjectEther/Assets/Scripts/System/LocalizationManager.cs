using System;
using System.Collections.Generic;
using UnityEngine;

namespace OsuVR
{
    public enum Language
    {
        English = 0,
        Chinese = 1,
        Japanese = 2,
    }

    public static class LocalizationManager
    {
        private const string PREF_KEY = "GameLanguage";
        private static Language currentLanguage;
        private static Dictionary<string, string[]> localizationDict;

        public static event Action OnLanguageChanged;

        static LocalizationManager()
        {
            InitializeDictionary();
            LoadLanguage();
        }

        private static void InitializeDictionary()
        {
            localizationDict = new Dictionary<string, string[]>
            {
                { "ui_greeting_morning", new[] { "Good morning", "早上好", "おはようございます" } },
                { "ui_greeting_day", new[] { "Good afternoon", "下午好", "こんにちは" } },
                { "ui_greeting_evening", new[] { "Good evening", "晚上好", "こんばんは" } },
                {
                    "ui_greeting_late",
                    new[] { "One last song?", "夜深了，来首轻松的吧", "夜更けに、ゆったり一曲" }
                },
                {
                    "ui_greeting_anniversary",
                    new[]
                    {
                        "{0} years of Ether · Thank you!",
                        "Ether {0} 周年，感谢相伴",
                        "Ether {0} 周年、ありがとう",
                    }
                },
                {
                    "ui_greeting_first_year",
                    new[]
                    {
                        "One year of Ether · Thank you!",
                        "Ether 一周年，感谢相伴",
                        "Ether 1 周年、ありがとう",
                    }
                },
                {
                    "ui_session_minutes",
                    new[] { "Session   {0} min", "本次游玩   {0} 分钟", "プレイ時間   {0} 分" }
                },
                {
                    "ui_session_hours",
                    new[]
                    {
                        "Session   {0} h {1} min",
                        "本次游玩   {0} 小时 {1} 分",
                        "プレイ時間   {0} 時間 {1} 分",
                    }
                },
                { "ui_full_combo_short", new[] { "FC", "FC", "FC" } },
                { "ui_beatmaps", new[] { "BEATMAPS", "曲目列表", "ビートマップ" } },
                { "ui_mods", new[] { "MODS", "玩法修改", "モッド" } },
                { "ui_confirm_mods", new[] { "CONFIRM MODS", "确认修改", "モッド確定" } },
                { "ui_play", new[] { "PLAY", "开始游戏", "ゲーム開始" } },
                { "ui_back", new[] { "BACK", "返回", "戻る" } },
                { "ui_cs", new[] { "CS", "圈距 (CS)", "CS" } },
                { "ui_ar", new[] { "AR", "缩圈 (AR)", "AR" } },
                { "ui_od", new[] { "OD", "判定 (OD)", "OD" } },
                { "ui_hp", new[] { "HP", "血量 (HP)", "HP" } },
                { "ui_settings", new[] { "SETTINGS", "游戏设置", "設定" } },
                { "ui_language", new[] { "Language", "游戏语言", "言語" } },
                { "ui_no_mod", new[] { "No Mod", "无 Mod", "モッドなし" } },
                {
                    "ui_select_beatmap",
                    new[] { "Select a Beatmap", "选择一首曲目", "ビートマップを選択" }
                },
                { "ui_unknown_title", new[] { "Unknown Title", "未知曲目", "不明なタイトル" } },
                { "ui_normal", new[] { "Normal", "普通", "ノーマル" } },
                { "ui_stats_short", new[] { "Statistics", "个人统计", "プレイ統計" } },
                { "ui_backup_short", new[] { "Backups", "存档备份", "バックアップ" } },
                { "ui_stats_title", new[] { "Play statistics", "个人统计", "プレイ統計" } },
                {
                    "ui_backups_title",
                    new[] { "Save backups", "存档备份", "セーブデータのバックアップ" }
                },
                {
                    "ui_stats_scope",
                    new[]
                    {
                        "Completed manual plays on this device",
                        "本机已完成的手打记录",
                        "この端末で完走した手動プレイ",
                    }
                },
                { "ui_stats_plays", new[] { "Plays", "演奏局数", "プレイ回数" } },
                { "ui_stats_hits", new[] { "Hits", "累计击打", "ヒット数" } },
                { "ui_stats_time", new[] { "Time played", "演奏时长", "プレイ時間" } },
                { "ui_stats_fc", new[] { "Full combos", "全连局数", "フルコンボ" } },
                { "ui_stats_ranks", new[] { "Grades", "评级分布", "評価の分布" } },
                { "ui_stats_top", new[] { "Most played", "常玩曲目", "よく遊ぶ曲" } },
                {
                    "ui_stats_wait",
                    new[] { "Reading your scores…", "正在读取本机成绩…", "スコアを読み込み中…" }
                },
                {
                    "ui_stats_no_plays",
                    new[] { "No plays recorded yet", "还没有手打记录", "まだ記録がありません" }
                },
                {
                    "ui_stats_no_plays_hint",
                    new[]
                    {
                        "Finish a song to see your stats here. AutoPlay doesn’t count.",
                        "手打完成一首歌后就能在这里看到统计。AutoPlay 不计入。",
                        "手動で1曲完走するとここに記録されます。AutoPlay は対象外です。",
                    }
                },
                {
                    "ui_stats_error",
                    new[]
                    {
                        "Some scores couldn’t be read.",
                        "部分成绩无法读取。",
                        "一部のスコアを読み込めませんでした。",
                    }
                },
                {
                    "ui_stats_fallback",
                    new[]
                    {
                        "Includes recovered scores.",
                        "含从备份读取的成绩。",
                        "予備データの記録を含みます。",
                    }
                },
                {
                    "ui_stats_time_old",
                    new[]
                    {
                        "Time tracking starts with v0.8.5.",
                        "演奏时长从 v0.8.5 起记录。",
                        "プレイ時間は v0.8.5 以降の記録です。",
                    }
                },
                {
                    "ui_stats_time_part",
                    new[]
                    {
                        "Time includes {0} plays",
                        "演奏时长计入了 {0} 局",
                        "プレイ時間は {0} 回分です",
                    }
                },
                {
                    "ui_stats_time_one",
                    new[]
                    {
                        "Time includes 1 play",
                        "演奏时长计入了 1 局",
                        "プレイ時間は 1 回分です",
                    }
                },
                {
                    "ui_stats_maps",
                    new[]
                    {
                        "{0} difficulties played",
                        "已演奏 {0} 个难度",
                        "プレイした譜面数  {0}",
                    }
                },
                {
                    "ui_stats_one_map",
                    new[] { "1 difficulty played", "已演奏 1 个难度", "プレイした譜面数  1" }
                },
                {
                    "ui_stats_unavailable",
                    new[] { "No track details", "暂无曲目信息", "曲情報がありません" }
                },
                {
                    "archive_other_instance",
                    new[]
                    {
                        "Close other copies of Project Ether and try again.",
                        "请关闭其他正在运行的 Project Ether 后重试。",
                        "他の Project Ether を閉じてから、もう一度お試しください。",
                    }
                },
                {
                    "archive_in_use",
                    new[]
                    {
                        "Another game is restoring your save",
                        "另一窗口正在还原存档",
                        "別のウィンドウで復元中です",
                    }
                },
                {
                    "archive_restart",
                    new[]
                    {
                        "Quit this copy. Open the game again once the restore finishes.",
                        "请先退出此窗口，等还原完成后再启动游戏。",
                        "この画面を閉じて、復元が終わってからゲームを起動してください。",
                    }
                },
                {
                    "archive_invalid_help",
                    new[]
                    {
                        "Check the ZIP file or try another backup.",
                        "请检查 ZIP 文件是否完整，或选择另一份备份。",
                        "ZIP ファイルを確認するか、別のバックアップを選んでください。",
                    }
                },
                {
                    "archive_scope",
                    new[]
                    {
                        "Backups do not include songs or beatmaps.",
                        "备份不含曲库里的歌曲和谱面文件。",
                        "楽曲・譜面ファイルは含まれません。",
                    }
                },
                {
                    "archive_current_changed",
                    new[]
                    {
                        "The save on this device changed. Please preview the backup again.",
                        "本机存档已变化，请重新预览。",
                        "この端末のセーブが変更されました。もう一度プレビューしてください。",
                    }
                },
                {
                    "archive_current_readable",
                    new[] { "Local (readable only)", "本机（仅可读项）", "この端末（読取可能分）" }
                },
                {
                    "archive_damaged_preview",
                    new[]
                    {
                        "The selected backup will replace this save.\nDamaged originals will be kept separately.",
                        "所选备份将替换本机存档。\n损坏原件会另存。",
                        "選んだバックアップでセーブを置き換えます。\n破損した元のファイルは別に保存されます。",
                    }
                },
                {
                    "archive_damaged_preview_cross_platform",
                    new[]
                    {
                        "This backup will replace this save. Damaged files will be kept separately.\nThis device keeps its graphics settings.",
                        "所选备份将替换本机存档。损坏原件会另存。\n本机画质设置会保留。",
                        "選んだバックアップでセーブを置き換え、破損した元ファイルは別に保存します。\nこの端末の画質設定は保持されます。",
                    }
                },
                {
                    "archive_damaged_confirm_warning",
                    new[]
                    {
                        "The selected backup will replace the save on this device.\nDamaged originals will be kept separately and readable data will be backed up.",
                        "确认后，所选备份将替换本机存档。\n损坏原件会另存，可读数据会另行备份。",
                        "確認すると、この端末のセーブを選んだバックアップで置き換えます。\n破損した元のファイルは別に保存し、読めるデータもバックアップします。",
                    }
                },
                {
                    "archive_storage_unavailable",
                    new[]
                    {
                        "Save storage unavailable",
                        "暂时无法访问存档",
                        "セーブデータにアクセスできません",
                    }
                },
                {
                    "archive_storage_help",
                    new[]
                    {
                        "Check folder access and free space, then try again.",
                        "请检查存档目录的访问权限和剩余空间，再重试。",
                        "保存先のアクセス権と空き容量を確認してから、もう一度お試しください。",
                    }
                },
                { "archive_create", new[] { "Create Backup", "创建本机备份", "バックアップ作成" } },
                {
                    "archive_folder",
                    new[] { "Open backup folder", "打开备份目录", "保存先を開く" }
                },
                { "archive_refresh", new[] { "Refresh", "刷新", "更新" } },
                { "archive_import", new[] { "Import", "导入备份", "読み込み" } },
                { "archive_save_copy", new[] { "Save Copy", "另存备份", "別名で保存" } },
                { "archive_page", new[] { "{0} / {1}", "{0} / {1}", "{0} / {1}" } },
                {
                    "archive_empty",
                    new[] { "No backups here yet.", "还没有备份", "バックアップはまだありません" }
                },
                {
                    "archive_pc_hint",
                    new[]
                    {
                        "Copy a ZIP here, then refresh.",
                        "将备份 ZIP 放入目录后，点击刷新。",
                        "ZIP をフォルダーに入れて「更新」を押します。",
                    }
                },
                {
                    "archive_folder_failed",
                    new[]
                    {
                        "The backup folder could not be opened.",
                        "无法打开备份目录。",
                        "バックアップフォルダーを開けませんでした。",
                    }
                },
                {
                    "archive_loading",
                    new[]
                    {
                        "Reading backup folder and local data…",
                        "正在读取备份目录和本机存档…",
                        "バックアップフォルダーと端末のデータを読み込み中…",
                    }
                },
                {
                    "archive_creating",
                    new[]
                    {
                        "Creating a local backup…",
                        "正在创建本机备份…",
                        "端末にバックアップを作成中…",
                    }
                },
                {
                    "archive_created",
                    new[]
                    {
                        "Local backup created.",
                        "已创建本机备份。",
                        "端末にバックアップを作成しました。",
                    }
                },
                {
                    "archive_created_refresh_failed",
                    new[]
                    {
                        "Backup created. Could not refresh the list.",
                        "已创建备份，但列表刷新失败。",
                        "バックアップは作成されました。一覧を更新できませんでした。",
                    }
                },
                {
                    "archive_never",
                    new[]
                    {
                        "No local backup yet",
                        "尚未创建本机备份",
                        "端末のバックアップはまだありません",
                    }
                },
                {
                    "archive_latest",
                    new[]
                    {
                        "Last local backup · {0}",
                        "上次本机备份 · {0}",
                        "前回の端末バックアップ · {0}",
                    }
                },
                {
                    "archive_summary",
                    new[]
                    {
                        "{0} scores · {1} favorites · {2} playlists · Nickname & settings",
                        "{0} 条成绩 · {1} 个收藏 · {2} 份歌单 · 昵称与设置",
                        "スコア {0} 件 · お気に入り {1} 件 · プレイリスト {2} 件 · 名前と設定",
                    }
                },
                {
                    "archive_summary_unavailable",
                    new[]
                    {
                        "Local save summary unavailable",
                        "无法读取本机存档摘要",
                        "端末のセーブ内容を表示できません",
                    }
                },
                { "archive_manual", new[] { "Manual", "手动", "手動" } },
                { "archive_automatic", new[] { "Auto", "自动", "自動" } },
                { "archive_external", new[] { "File", "外部", "外部" } },
                { "archive_platform_line", new[] { "{0} · {1}", "{0} · {1}", "{0} · {1}" } },
                {
                    "archive_external_line",
                    new[] { "{0} · {1} · {2}", "{0} · {1} · {2}", "{0} · {1} · {2}" }
                },
                { "archive_windows", new[] { "PC", "PC", "PC" } },
                { "archive_android", new[] { "Android", "Android", "Android" } },
                {
                    "archive_unchecked",
                    new[]
                    {
                        "Preview to check the contents",
                        "点击预览查看内容",
                        "内容はプレビューで確認できます",
                    }
                },
                {
                    "archive_row_counts",
                    new[]
                    {
                        "{0} scores · {1} favorites · {2} playlists",
                        "{0} 条成绩 · {1} 个收藏 · {2} 份歌单",
                        "スコア {0} 件 · お気に入り {1} 件 · プレイリスト {2} 件",
                    }
                },
                {
                    "archive_before_restore",
                    new[]
                    {
                        "Saved automatically before restoring",
                        "还原前自动备份",
                        "復元前の自動バックアップ",
                    }
                },
                { "archive_preview", new[] { "Preview Restore", "预览还原", "確認・復元" } },
                { "archive_details", new[] { "Details", "详情", "詳細" } },
                {
                    "archive_preview_title",
                    new[] { "Restore Preview", "还原预览", "復元内容の確認" }
                },
                {
                    "archive_checking",
                    new[] { "Checking the backup…", "正在检查备份…", "バックアップを確認中…" }
                },
                { "archive_on_device", new[] { "On this device", "本机存档", "この端末" } },
                { "archive_in_backup", new[] { "In the backup", "备份存档", "バックアップ" } },
                { "archive_scores", new[] { "Scores", "成绩", "スコア" } },
                { "archive_favorites", new[] { "Favorites", "收藏", "お気に入り" } },
                { "archive_playlists", new[] { "Playlists", "歌单", "プレイリスト" } },
                { "archive_nickname", new[] { "Nickname", "昵称", "名前" } },
                { "archive_language", new[] { "Language", "语言", "言語" } },
                { "archive_default", new[] { "Default", "默认", "既定" } },
                { "archive_language_en", new[] { "English", "英语", "英語" } },
                {
                    "archive_language_zh",
                    new[] { "Simplified Chinese", "简体中文", "簡体字中国語" }
                },
                { "archive_language_ja", new[] { "Japanese", "日语", "日本語" } },
                {
                    "archive_cross_platform",
                    new[]
                    {
                        "This backup is from another platform. This device keeps its graphics settings.",
                        "此备份来自其他平台，将保留本机画质设置。",
                        "別のプラットフォームのバックアップです。この端末の画質設定は保持されます。",
                    }
                },
                {
                    "archive_restore_hint",
                    new[]
                    {
                        "Review both columns. Nothing changes until you confirm.",
                        "请核对两列数据。最终确认前不会改动存档。",
                        "左右の内容をご確認ください。最終確認までは変更されません。",
                    }
                },
                {
                    "archive_copy_hint",
                    new[]
                    {
                        "Choose where to save a copy of this backup ZIP.",
                        "请选择此备份 ZIP 的另存位置。",
                        "このバックアップ ZIP の保存先を選択してください。",
                    }
                },
                {
                    "archive_choose_copy",
                    new[]
                    {
                        "Select the backup you want to save as a copy.",
                        "请选择要另存的备份。",
                        "別名で保存するバックアップを選択してください。",
                    }
                },
                { "archive_continue", new[] { "Continue to Restore", "继续还原", "復元へ進む" } },
                {
                    "archive_confirm_title",
                    new[] { "Confirm Restore", "确认还原", "復元の最終確認" }
                },
                {
                    "archive_replace_warning",
                    new[]
                    {
                        "Your current save will be backed up first.\nRestoring will replace it with the selected backup.",
                        "将用所选备份替换本机存档。\n替换前会自动备份当前数据。",
                        "現在のセーブを自動でバックアップしてから、\n選択したデータで上書きします。",
                    }
                },
                { "archive_restore", new[] { "Restore Save", "还原存档", "セーブを復元" } },
                { "archive_cancel", new[] { "Cancel", "取消", "キャンセル" } },
                { "archive_close", new[] { "Close", "关闭", "閉じる" } },
                {
                    "archive_restoring",
                    new[]
                    {
                        "Restoring. Keep this page open.",
                        "正在还原，请保持此页打开。",
                        "復元中です。この画面を開いたままにしてください。",
                    }
                },
                {
                    "archive_restored",
                    new[]
                    {
                        "Save restored. Safety backup kept.",
                        "已还原存档，自动备份已保留。",
                        "セーブを復元しました。自動バックアップは保持されています。",
                    }
                },
                {
                    "archive_restored_refresh_failed",
                    new[]
                    {
                        "Save restored. Could not refresh the list.",
                        "已还原存档，但列表刷新失败。",
                        "セーブは復元されました。一覧を更新できませんでした。",
                    }
                },
                {
                    "archive_invalid",
                    new[]
                    {
                        "Invalid, damaged, or changed backup.",
                        "备份格式无效、已损坏或已更改。",
                        "バックアップの形式が無効か、破損または変更されています。",
                    }
                },
                {
                    "archive_version",
                    new[]
                    {
                        "This backup needs a newer game version.",
                        "此备份需要更新版本的游戏。",
                        "このバックアップには新しいバージョンが必要です。",
                    }
                },
                {
                    "archive_current_invalid",
                    new[]
                    {
                        "The current save cannot be backed up safely.",
                        "当前存档无法完整备份。",
                        "現在のセーブを安全にバックアップできません。",
                    }
                },
                {
                    "archive_io_failed",
                    new[]
                    {
                        "Unable to read or write the backup.",
                        "无法读取或写入备份。",
                        "バックアップを読み書きできません。",
                    }
                },
                {
                    "archive_settings_failed",
                    new[]
                    {
                        "Unable to read or apply save settings.",
                        "无法读取或应用存档设置。",
                        "セーブの設定を読み込み、または適用できません。",
                    }
                },
                {
                    "archive_failed_protected",
                    new[]
                    {
                        "Restore failed. The safety backup is kept.",
                        "还原失败，自动备份已保留。",
                        "復元に失敗しました。自動バックアップは保持されています。",
                    }
                },
                {
                    "archive_recovery_required",
                    new[]
                    {
                        "The last restore did not finish.",
                        "上次还原未完成。",
                        "前回の復元が完了していません。",
                    }
                },
                {
                    "archive_recovery_help",
                    new[]
                    {
                        "First try recovering your previous save. If that fails, you can choose a backup.",
                        "请先尝试恢复还原前的存档。如果失败，可以另选一份备份。",
                        "まず復元前のセーブを戻してください。失敗した場合は、別のバックアップを選べます。",
                    }
                },
                {
                    "archive_retry",
                    new[] { "Try Automatic Recovery", "尝试自动恢复", "自動復旧を試す" }
                },
                {
                    "archive_recovering",
                    new[]
                    {
                        "Recovering your previous save…",
                        "正在恢复还原前的存档…",
                        "復元前のセーブを復旧中…",
                    }
                },
                {
                    "archive_recovered",
                    new[]
                    {
                        "Previous save recovered.",
                        "已恢复上次还原前的数据。",
                        "復元前のセーブに戻しました。",
                    }
                },
                {
                    "archive_recovery_failed",
                    new[]
                    {
                        "Automatic recovery failed. You can choose a backup.",
                        "自动恢复失败，可以另选备份。",
                        "自動復旧に失敗しました。別のバックアップを選べます。",
                    }
                },
                {
                    "archive_saf_waiting",
                    new[]
                    {
                        "Waiting for the file operation. You can go back.",
                        "正在等待文件操作，可以先返回。",
                        "ファイル操作を待っています。この画面から戻れます。",
                    }
                },
                {
                    "archive_saf_cancelled",
                    new[]
                    {
                        "File operation cancelled.",
                        "已取消文件操作。",
                        "ファイル操作をキャンセルしました。",
                    }
                },
                {
                    "archive_saved_copy",
                    new[]
                    {
                        "Backup copy saved.",
                        "已另存备份。",
                        "バックアップを別名で保存しました。",
                    }
                },
                {
                    "archive_import_failed",
                    new[]
                    {
                        "Could not read the selected backup ZIP.",
                        "无法读取所选备份 ZIP。",
                        "選択したバックアップ ZIP を読み込めませんでした。",
                    }
                },
                {
                    "archive_copy_failed",
                    new[]
                    {
                        "Could not save the backup copy.",
                        "无法另存备份。",
                        "バックアップを別名で保存できませんでした。",
                    }
                },
                {
                    "archive_transfer_unavailable",
                    new[]
                    {
                        "No file operation result. Try again.",
                        "未收到文件操作结果，请重试。",
                        "ファイル操作の結果を取得できませんでした。再試行してください。",
                    }
                },
                {
                    "archive_recovery_options",
                    new[] { "Recovery Options", "返回恢复选项", "復旧方法に戻る" }
                },
                {
                    "archive_browse_recovery",
                    new[] { "Choose a Backup", "另选备份", "バックアップを選ぶ" }
                },
                { "archive_quit_recovery", new[] { "Quit Game", "退出游戏", "ゲームを終了" } },
                {
                    "archive_rescue_current",
                    new[]
                    {
                        "The current save may be incomplete. Check the backup before using it.",
                        "本机存档可能不完整。请先核对备份内容。",
                        "端末のセーブは一部欠けている可能性があります。バックアップの内容を確認してください。",
                    }
                },
                {
                    "archive_rescue_unknown",
                    new[]
                    {
                        "On this device (unverified)",
                        "本机存档（待确认）",
                        "この端末（未確認）",
                    }
                },
                {
                    "archive_rescue_preview_title",
                    new[] { "Recovery Preview", "备份恢复预览", "復旧内容の確認" }
                },
                {
                    "archive_rescue_confirm_title",
                    new[] { "Use This Backup?", "使用此备份？", "このバックアップを使いますか？" }
                },
                {
                    "archive_rescue_confirm_warning",
                    new[]
                    {
                        "This backup will replace the save on this device. A copy of the interrupted save will be kept separately.",
                        "此备份将替换本机存档。上次未完成还原时的数据会另行保留。",
                        "このバックアップで端末のセーブを置き換えます。中断時のセーブは別に保存されます。",
                    }
                },
                {
                    "archive_rescue_cross_platform",
                    new[]
                    {
                        "The current save may be incomplete. This device keeps its graphics settings.",
                        "本机存档可能不完整。本机画质设置会保留。",
                        "端末のセーブは一部欠けている可能性があります。この端末の画質設定は保持されます。",
                    }
                },
                {
                    "archive_rescue_continue",
                    new[] { "Continue to Recovery", "继续恢复", "復旧へ進む" }
                },
                {
                    "archive_rescue_action",
                    new[] { "Use This Backup", "用此备份恢复", "このバックアップで復旧" }
                },
                {
                    "archive_rescue_failed",
                    new[]
                    {
                        "Recovery did not finish. You can try again or choose another backup.",
                        "备份恢复未完成。可重试或更换备份。",
                        "復旧が完了しませんでした。再試行するか、別のバックアップを選んでください。",
                    }
                },
                {
                    "archive_rescue_restored",
                    new[]
                    {
                        "Save recovered from the selected backup.",
                        "已使用所选备份恢复存档。",
                        "選択したバックアップからセーブを復旧しました。",
                    }
                },
                {
                    "archive_incompatible_paths",
                    new[]
                    {
                        "This device cannot read the song paths in this backup.",
                        "当前设备无法识别备份里的谱面路径。",
                        "この端末ではバックアップ内の譜面パスを読み取れません。",
                    }
                },
                {
                    "archive_generated_line",
                    new[] { "{0} · {1} · {2}", "{0} · {1} · {2}", "{0} · {1} · {2}" }
                },
                { "ui_play_button", new[] { "PLAY", "开始", "プレイ" } },
                { "ui_quit", new[] { "Quit", "退出", "終了" } },
                { "ui_credits", new[] { "Credits", "制作人员", "クレジット" } },
                { "ui_credits_section_dev", new[] { "Development", "开发", "開発" } },
                {
                    "ui_credits_section_word",
                    new[] { "A Word from the Developer", "开发者的话", "開発者より" }
                },
                {
                    "ui_credits_word_text",
                    new[]
                    {
                        "This project began with a simple wish: to bring the vast world of osu! beatmaps into VR. May you find your own flow among the waves of sound and light.\n\n— NyaonSaya><",
                        "这个项目始于一个简单的愿望：把 osu! 的海量谱面带进 VR。愿你在音波与光影之间，找到属于自己的心流。\n\n— NyaonSaya><",
                        "このプロジェクトは、osu! の膨大な譜面の世界を VR に届けたい——ただその小さな願いから始まりました。音と光の波の中で、あなただけのフローを見つけてください。\n\n— NyaonSaya><",
                    }
                },
                {
                    "ui_credits_section_opensource",
                    new[] { "Open Source Acknowledgments", "开源致谢", "オープンソース謝辞" }
                },
                {
                    "ui_credits_group_gameplay",
                    new[]
                    {
                        "Gameplay & Beatmap Format",
                        "玩法与谱面格式",
                        "ゲームプレイと譜面形式",
                    }
                },
                {
                    "ui_credits_group_stage_references",
                    new[] { "Stage Design References", "舞台演出参考", "ステージ演出の参考資料" }
                },
                {
                    "ui_credits_group_tools",
                    new[] { "Engine & Tools", "引擎与工具", "エンジンとツール" }
                },
                {
                    "ui_credits_section_licenses",
                    new[] { "Open Source Licenses", "开源许可", "オープンソースライセンス" }
                },
                {
                    "ui_credits_section_disclaimer",
                    new[] { "Copyright & Trademarks", "版权与商标", "著作権と商標" }
                },
                { "ui_tab_game", new[] { "Game", "游戏", "ゲーム" } },
                { "ui_tab_audio", new[] { "Audio", "音频", "オーディオ" } },
                { "ui_tab_graphics", new[] { "Graphics", "画面", "グラフィック" } },
                { "mod_hardrock_name", new[] { "Hard Rock", "困难模式", "ハードロック" } },
                {
                    "mod_hardrock_desc",
                    new[]
                    {
                        "Everything becomes harder...",
                        "一切变得更难了...",
                        "すべてが難しくなる...",
                    }
                },
                { "mod_easy_name", new[] { "Easy", "简单模式", "イージー" } },
                {
                    "mod_easy_desc",
                    new[]
                    {
                        "Relax and take it easy...",
                        "放轻松，慢慢来...",
                        "リラックスして楽しもう...",
                    }
                },
                { "mod_auto_name", new[] { "Auto", "自动演示", "オート" } },
                {
                    "mod_auto_desc",
                    new[]
                    {
                        "Watch a perfect autoplay",
                        "观看完美的自动演示",
                        "完璧なオートプレイを見る",
                    }
                },
                { "mod_doubletime_name", new[] { "Double Time", "双倍速", "ダブルタイム" } },
                {
                    "mod_doubletime_desc",
                    new[] { "Speed up to 150%", "加速至 150%", "150%に加速" }
                },
                { "mod_halftime_name", new[] { "Half Time", "半速", "ハーフタイム" } },
                { "mod_halftime_desc", new[] { "Slow down to 75%", "减速至 75%", "75%に減速" } },
                { "mod_hidden_name", new[] { "Hidden", "隐藏", "ヒドゥン" } },
                {
                    "mod_hidden_desc",
                    new[] { "Notes fade out gradually", "音符逐渐消失", "ノーツが徐々に消える" }
                },
                { "mod_flashlight_name", new[] { "Flashlight", "手电筒", "フラッシュライト" } },
                {
                    "mod_flashlight_desc",
                    new[] { "Restricted visibility area", "有限的可见区域", "視界が制限される" }
                },
                { "ui_retry", new[] { "RETRY", "重试", "リトライ" } },
                { "ui_playlist_next", new[] { "NEXT SONG", "下一首", "次の曲" } },
                {
                    "ui_playlist_cancel_auto",
                    new[] { "Cancel timer", "取消连播", "連続再生を停止" }
                },
                { "ui_skip_intro", new[] { "SKIP INTRO", "跳过前奏", "イントロをスキップ" } },
                { "ui_skip_outro", new[] { "SKIP OUTRO", "跳过尾奏", "アウトロをスキップ" } },
                { "ui_score", new[] { "Score", "分数", "スコア" } },
                { "ui_accuracy", new[] { "Accuracy", "准确率", "精度" } },
                { "ui_max_combo", new[] { "Max Combo", "最大连击", "最大コンボ" } },
                { "ui_rank", new[] { "Rank", "评级", "ランク" } },
                { "ui_hit300", new[] { "300", "300", "300" } },
                { "ui_hit100", new[] { "100", "100", "100" } },
                { "ui_hit50", new[] { "50", "50", "50" } },
                { "ui_miss", new[] { "Miss", "Miss", "Miss" } },
                { "ui_score_back", new[] { "Difficulties", "选择难度", "難易度選択" } },
                { "ui_record_entry", new[] { "My scores", "个人记录", "自己記録" } },
                { "ui_scores", new[] { "Local ranking", "本地排名", "ローカル順位" } },
                { "ui_scores_count", new[] { "{0} scores", "共 {0} 局", "{0} 回" } },
                { "ui_score_best", new[] { "Best score", "最佳纪录", "ベスト" } },
                {
                    "ui_scores_empty",
                    new[] { "No scores yet", "暂无个人记录", "自己記録はまだありません" }
                },
                {
                    "ui_score_unavailable",
                    new[] { "Scores unavailable", "成绩暂时无法读取", "スコアを読み込めません" }
                },
                { "ui_score_delete", new[] { "Delete score", "删除这条成绩", "この記録を削除" } },
                {
                    "ui_score_confirm",
                    new[]
                    {
                        "Delete permanently?",
                        "删除这条成绩？此操作无法撤销。",
                        "この記録を完全に削除しますか？",
                    }
                },
                { "ui_score_confirm_delete", new[] { "Delete", "确认删除", "削除する" } },
                {
                    "ui_score_delete_error",
                    new[]
                    {
                        "Deletion incomplete. Check storage.",
                        "删除未完成，请检查存储空间和权限",
                        "削除できませんでした。保存先をご確認ください",
                    }
                },
                { "ui_score_name", new[] { "Nickname", "玩家昵称", "ニックネーム" } },
                { "ui_score_edit", new[] { "Edit nickname", "修改昵称", "名前を変更" } },
                {
                    "ui_score_hint",
                    new[]
                    {
                        "Up to {0} characters. Leave blank for Ether. Past scores keep their names.",
                        "最多 {0} 个字符，留空恢复 Ether。旧成绩保留原昵称。",
                        "{0} 文字まで。空欄で Ether に戻ります。過去の記録の名前は変わりません。",
                    }
                },
                {
                    "ui_score_invalid_name",
                    new[]
                    {
                        "Remove control characters.",
                        "昵称不能包含控制字符",
                        "制御文字は使えません",
                    }
                },
                {
                    "ui_scores_clear",
                    new[]
                    {
                        "Clear all local scores",
                        "清空全部本地成绩",
                        "ローカルスコアを全て消去",
                    }
                },
                {
                    "ui_scores_clear_warning",
                    new[]
                    {
                        "Permanently delete scores for every difficulty and player?",
                        "确定清空所有难度、所有昵称的本地成绩吗？此操作无法撤销。",
                        "全難易度、全プレイヤーの記録を消去しますか？元に戻せません。",
                    }
                },
                {
                    "ui_scores_preserve",
                    new[]
                    {
                        "Nickname, settings, songs, favourites and playlists will be kept.",
                        "昵称、设置、曲库、收藏和歌单都会保留。",
                        "名前、設定、楽曲、お気に入り、プレイリストは残ります。",
                    }
                },
                {
                    "ui_scores_confirm",
                    new[] { "Clear all scores", "确认清空成绩", "全て消去する" }
                },
                {
                    "ui_scores_cleared",
                    new[]
                    {
                        "All local scores cleared",
                        "全部本地成绩已清空",
                        "全てのローカルスコアを消去しました",
                    }
                },
                {
                    "ui_score_unsaved",
                    new[] { "Score not saved", "成绩未能保存", "スコアを保存できません" }
                },
                { "ui_score_first", new[] { "FIRST SCORE", "首次记录", "初記録" } },
                { "ui_score_record", new[] { "NEW RECORD", "新纪录", "新記録" } },
                { "ui_score_tie", new[] { "BEST MATCHED", "追平最佳", "ベストタイ" } },
                { "ui_score_gap", new[] { "BEST GAP", "距最佳", "ベストとの差" } },
                { "ui_result_title", new[] { "RESULT", "结算", "リザルト" } },
                { "ui_length", new[] { "Length", "时长", "長さ" } },
                { "ui_mapper", new[] { "Mapper", "谱师", "マッパー" } },
                { "ui_spinner_prepare", new[] { "SPINNER READY", "转盘预备", "スピナー準備" } },
                { "ui_spinner_spin", new[] { "SPIN", "画圈旋转", "回して！" } },
                { "ui_max", new[] { "MAX", "MAX", "MAX" } },
                { "ui_tab_controller", new[] { "Controller", "控制器", "コントローラー" } },
                {
                    "ui_controller_appearance",
                    new[] { "Controller Appearance", "手柄外观", "コントローラー外観" }
                },
                {
                    "ui_controller_appearance_hint",
                    new[]
                    {
                        "Choose a design. Both hands update immediately.",
                        "选择喜欢的外观，即时应用到双手。",
                        "デザインを選ぶと両手にすぐ反映されます。",
                    }
                },
                {
                    "ui_controller_auto_save",
                    new[]
                    {
                        "Changes are saved automatically",
                        "选择后自动保存",
                        "変更は自動で保存されます",
                    }
                },
                { "ui_controller_selected", new[] { "Selected", "当前使用", "選択中" } },
                { "ui_controller_select", new[] { "Select", "点击切换", "選択する" } },
                { "ui_controller_model_a", new[] { "Star Shuttle", "星梭", "スターシャトル" } },
                { "ui_controller_model_b", new[] { "Twin Fin", "双鳍", "ツインフィン" } },
                { "ui_controller_model_c", new[] { "Halo Core", "环核", "リングコア" } },
                {
                    "ui_controller_description_a",
                    new[]
                    {
                        "Tapered shell, a single light seam.",
                        "收口梭形，单道光缝。",
                        "細身のシェルと一筋の光。",
                    }
                },
                {
                    "ui_controller_description_b",
                    new[]
                    {
                        "Twin fins around a compact core.",
                        "双鳍轮廓，紧凑光芯。",
                        "小さな光のコアを包む二枚のフィン。",
                    }
                },
                {
                    "ui_controller_description_c",
                    new[]
                    {
                        "An open ring around a glowing core.",
                        "开放环形，悬浮光芯。",
                        "光のコアを囲む開いたリング。",
                    }
                },
                { "ui_master_volume", new[] { "Master Volume", "主音量", "マスターボリューム" } },
                { "ui_music_volume", new[] { "Music Volume", "音乐音量", "音楽ボリューム" } },
                { "ui_sfx_volume", new[] { "SFX Volume", "音效音量", "効果音ボリューム" } },
                { "ui_audio_offset", new[] { "Audio Offset", "音频偏移", "オーディオオフセット" } },
                { "ui_quality", new[] { "Quality", "画质", "品質" } },
                { "ui_anti_aliasing", new[] { "Anti-Aliasing", "抗锯齿", "アンチエイリアス" } },
                {
                    "ui_particle_density",
                    new[] { "Particle Density", "粒子密度", "パーティクル密度" }
                },
                { "ui_render_scale", new[] { "Render Scale", "渲染缩放", "レンダースケール" } },
                {
                    "ui_dynamic_stage",
                    new[] { "Dynamic Stage", "动态舞台", "ダイナミックステージ" }
                },
                { "ui_stage_scenery", new[] { "Distant Lights", "远景灯阵", "遠景ライト" } },
                {
                    "ui_stage_reflections",
                    new[] { "Screen Reflections", "幕布映光", "スクリーン反射" }
                },
                { "ui_stage_particles", new[] { "Stage Particles", "舞台粒子", "ステージ粒子" } },
                { "ui_soft_stage", new[] { "Softer Lighting", "柔和灯光", "やわらかい照明" } },
                {
                    "ui_show_fps",
                    new[] { "Performance Monitor", "性能监视器", "パフォーマンスモニター" }
                },
                {
                    "fps_current",
                    new[] { "Frame Rate (FPS)", "帧率 (FPS)", "フレームレート (FPS)" }
                },
                { "fps_average", new[] { "Average", "平均帧率", "平均FPS" } },
                { "fps_one_percent_low", new[] { "1% Low", "1% 低帧率", "1%低FPS" } },
                { "fps_point_one_percent_low", new[] { "0.1% Low", "0.1% 低帧率", "0.1%低FPS" } },
                {
                    "fps_frame_time",
                    new[] { "Frame Time (ms)", "帧耗时 (ms)", "フレーム時間 (ms)" }
                },
                { "graphy_fps", new[] { "Frame Rate", "帧率", "フレームレート" } },
                { "graphy_memory", new[] { "Memory (MB)", "内存 (MB)", "メモリ (MB)" } },
                { "graphy_audio", new[] { "Audio", "音频", "オーディオ" } },
                { "graphy_allocated", new[] { "Allocated", "已分配", "使用中" } },
                { "graphy_reserved", new[] { "Reserved", "已预留", "予約済み" } },
                { "graphy_managed", new[] { "Managed", "托管内存", "マネージド" } },
                { "graphy_level", new[] { "Level (dB)", "电平 (dB)", "レベル (dB)" } },
                { "ui_enable_haptics", new[] { "Enable Haptics", "启用手柄震动", "触覚を有効化" } },
                { "ui_haptic_intensity", new[] { "Haptic Intensity", "震动强度", "触覚強度" } },
                {
                    "ui_display_original_language",
                    new[]
                    {
                        "Display Song Names in Original Language",
                        "显示歌曲原名",
                        "曲名を原語で表示",
                    }
                },
                {
                    "ui_enable_storyboard",
                    new[] { "Background Screen", "背景板", "背景スクリーン" }
                },
                {
                    "ui_enable_storyboard_playback",
                    new[] { "Storyboard Playback", "故事板", "ストーリーボード" }
                },
                {
                    "ui_storyboard_distance",
                    new[] { "Screen Distance", "屏幕距离", "スクリーン距離" }
                },
                {
                    "ui_storyboard_alpha",
                    new[] { "Screen Opacity", "屏幕不透明度", "スクリーン不透明度" }
                },
                {
                    "ui_select_song_prompt",
                    new[]
                    {
                        "Please select a song first",
                        "请先选择歌曲",
                        "まず曲を選択してください",
                    }
                },
                {
                    "ui_import_osz",
                    new[] { "Import Beatmap", "导入谱面", "ビートマップをインポート" }
                },
                {
                    "ui_import_success",
                    new[] { "Imported: {0}", "导入成功: {0}", "インポート完了: {0}" }
                },
                {
                    "ui_import_cancelled",
                    new[] { "Import cancelled", "导入已取消", "キャンセルされました" }
                },
                {
                    "ui_library_loading",
                    new[] { "Reading library…", "正在读取曲库…", "ライブラリを読み込み中…" }
                },
                {
                    "ui_library_indexing",
                    new[]
                    {
                        "Scanning folders  {0} / {1}",
                        "扫描文件夹  {0} / {1}",
                        "フォルダーを確認中  {0} / {1}",
                    }
                },
                {
                    "ui_library_grouping",
                    new[]
                    {
                        "Organizing maps  {0} / {1}",
                        "整理谱面  {0} / {1}",
                        "譜面を整理中  {0} / {1}",
                    }
                },
                {
                    "ui_library_importing",
                    new[]
                    {
                        "Importing  {0} / {1}",
                        "正在导入  {0} / {1}",
                        "インポート中  {0} / {1}",
                    }
                },
                {
                    "ui_library_media",
                    new[]
                    {
                        "Checking media  {0} / {1}",
                        "检查媒体  {0} / {1}",
                        "メディアを確認中  {0} / {1}",
                    }
                },
                {
                    "ui_library_read_failed",
                    new[]
                    {
                        "Couldn’t read the library",
                        "未能读取曲库",
                        "ライブラリを読み込めません",
                    }
                },
                { "ui_library_retry", new[] { "Retry", "重新读取", "再読み込み" } },
                {
                    "ui_import_summary",
                    new[]
                    {
                        "Imported {0}   ·   Duplicates {1}   ·   Failed {2}",
                        "导入 {0}   ·   重复 {1}   ·   失败 {2}",
                        "追加 {0}   ·   重複 {1}   ·   失敗 {2}",
                    }
                },
                { "ui_import_error", new[] { "Import failed", "导入失败", "インポート失敗" } },
                {
                    "ui_import_partial_error",
                    new[]
                    {
                        "Some files failed: {0}",
                        "部分文件导入失败: {0}",
                        "一部のファイルをインポートできませんでした: {0}",
                    }
                },
                {
                    "ui_import_invalid_filename",
                    new[]
                    {
                        "Invalid archive filename",
                        "谱面压缩包文件名无效",
                        "アーカイブ名が無効です",
                    }
                },
                {
                    "ui_import_empty_result",
                    new[]
                    {
                        "The file picker returned no readable file",
                        "文件选择器没有返回可读取的文件",
                        "読み取り可能なファイルが返されませんでした",
                    }
                },
                {
                    "ui_import_file_missing",
                    new[]
                    {
                        "Archive file is missing",
                        "谱面压缩包文件不存在",
                        "アーカイブが見つかりません",
                    }
                },
                {
                    "ui_import_name_conflict",
                    new[]
                    {
                        "A different folder has the same name. The archive was kept. Rename it to import.",
                        "同名文件夹已存在，已保留压缩包。请改名后再导入。",
                        "同名のフォルダーがあります。保存されたアーカイブの名前を変えて再度インポートしてください。",
                    }
                },
                {
                    "ui_import_no_standard",
                    new[]
                    {
                        "No readable osu! Standard difficulty. The archive was kept.",
                        "未找到可读取的 osu! 标准模式难度，已保留压缩包。",
                        "読み込める osu! Standard の譜面がありません。アーカイブは保存されています。",
                    }
                },
                {
                    "ui_import_multiple_folders",
                    new[]
                    {
                        "Beatmaps are in different folders. Import each folder separately.",
                        "谱面分散在多个文件夹中，请分别打包导入。",
                        "譜面が複数のフォルダーにあります。別々にインポートしてください。",
                    }
                },
                {
                    "ui_import_duplicate",
                    new[]
                    {
                        "Skipped duplicate beatmap: {0}",
                        "已跳过重复谱面: {0}",
                        "重複ビートマップをスキップ: {0}",
                    }
                },
                {
                    "ui_import_folder_failed",
                    new[]
                    {
                        "Could not open the Songs folder.",
                        "无法打开 Songs 文件夹，请检查目录权限。",
                        "Songs フォルダを開けませんでした。",
                    }
                },
                {
                    "ui_import_folder_opened",
                    new[]
                    {
                        "Drag .osz files into the opened folder",
                        "请将 .osz 文件拖入已打开的文件夹",
                        "開いたフォルダに.oszファイルをドロップしてください",
                    }
                },
                {
                    "ui_left_controller_z_offset",
                    new[] { "Left Hand Fwd/Back", "左手前后偏移", "左手前後オフセット" }
                },
                {
                    "ui_right_controller_z_offset",
                    new[] { "Right Hand Fwd/Back", "右手前后偏移", "右手前後オフセット" }
                },
                {
                    "ui_left_controller_y_offset",
                    new[] { "Left Hand Up/Down", "左手上下偏移", "左手上下オフセット" }
                },
                {
                    "ui_right_controller_y_offset",
                    new[] { "Right Hand Up/Down", "右手上下偏移", "右手上下オフセット" }
                },
                {
                    "ui_controller_rotation_offset",
                    new[] { "Ray Angle Offset", "射线角度偏移", "レーザー角度補正" }
                },
                { "ui_reset", new[] { "RESET", "重置", "リセット" } },
                {
                    "ui_reset_all",
                    new[] { "Reset All Settings", "重置全部设置", "すべての設定をリセット" }
                },
                {
                    "ui_reset_all_warning",
                    new[]
                    {
                        "Restore the default settings? This cannot be undone.",
                        "确定恢复默认设置吗？此操作无法撤销。",
                        "初期設定に戻しますか？この操作は取り消せません。",
                    }
                },
                {
                    "ui_reset_all_scope",
                    new[]
                    {
                        "Volume, audio offset, graphics and stage lighting will reset.",
                        "音量、音频偏移、画质和舞台效果将恢复默认值。",
                        "音量、音ズレ補正、画質、ステージ演出が初期値に戻ります。",
                    }
                },
                {
                    "ui_reset_all_scope_more",
                    new[]
                    {
                        "Haptics, controller offsets, ray angle and display options will also reset.",
                        "震动、手柄偏移、射线角度和显示选项也会重置。",
                        "振動、手の位置補正、レーザーの角度、表示設定もリセットされます。",
                    }
                },
                {
                    "ui_reset_all_preserve",
                    new[]
                    {
                        "You keep your language, nickname, controller style and scores.\nYour songs, favorites and playlists stay on this device.",
                        "游戏语言、昵称、手柄外观和本地成绩保持不变。\n曲库、收藏和歌单也会保留。",
                        "言語、ニックネーム、コントローラーの外観、スコアはそのままです。\n楽曲、お気に入り、プレイリストも残ります。",
                    }
                },
                {
                    "ui_reset_all_confirm",
                    new[] { "Reset all settings", "确认重置全部设置", "設定をすべてリセット" }
                },
                { "ui_resume", new[] { "RESUME", "继续", "再開" } },
                { "ui_pause", new[] { "PAUSE", "暂停", "一時停止" } },
                { "ui_song_select", new[] { "BACK", "返回选歌", "選曲へ" } },
                { "ui_low", new[] { "Low", "低", "低" } },
                { "ui_medium", new[] { "Medium", "中", "中" } },
                { "ui_high", new[] { "High", "高", "高" } },
                { "ui_ultra", new[] { "Ultra", "超高", "ウルトラ" } },
                { "ui_off", new[] { "Off", "关闭", "オフ" } },
                {
                    "ui_sliders_info",
                    new[]
                    {
                        "Sliders: {0}/{1} Perfect",
                        "滑条: {0}/{1} 完美",
                        "スライダー: {0}/{1} パーフェクト",
                    }
                },
                {
                    "ui_spinner_bonus_text",
                    new[] { "{0} Spinner Bonus", "{0} 转盘奖励", "{0} スピナーボーナス" }
                },
                {
                    "ui_unknown_artist",
                    new[] { "Unknown Artist", "未知艺术家", "不明なアーティスト" }
                },
                { "ui_unknown_mapper", new[] { "Unknown", "未知", "不明" } },
                { "ui_mapped_by", new[] { "Mapped by {0}", "谱师: {0}", "マッパー: {0}" } },
                { "ui_mods_demo", new[] { "{0}  ·  Demo", "{0}  ·  演示", "{0}  ·  デモ" } },
                {
                    "ui_slider_invalid",
                    new[]
                    {
                        "A slider is invalid or too complex to load. Returning to song selection",
                        "滑条数据异常或过于复杂，正在返回选歌",
                        "スライダーのデータが不正または複雑すぎるため、曲選択に戻ります",
                    }
                },
                {
                    "ui_audio_timeout",
                    new[]
                    {
                        "Audio loading timed out. Returning to song selection",
                        "音频加载超时，正在返回选歌",
                        "音声の読み込みがタイムアウトしました。曲選択に戻ります",
                    }
                },
                {
                    "ui_beatmap_load_failed",
                    new[]
                    {
                        "Could not read the beatmap. Returning to song selection",
                        "无法读取谱面，正在返回选歌",
                        "譜面を読み込めませんでした。曲選択に戻ります",
                    }
                },
                {
                    "ui_beatmap_missing",
                    new[]
                    {
                        "Beatmap file is missing. Returning to song selection",
                        "找不到谱面文件，正在返回选歌",
                        "譜面ファイルが見つかりません。曲選択に戻ります",
                    }
                },
                {
                    "ui_beatmap_empty",
                    new[]
                    {
                        "Beatmap has no playable notes. Returning to song selection",
                        "谱面没有可演奏的物件，正在返回选歌",
                        "譜面にプレイできるノーツがありません。曲選択に戻ります",
                    }
                },
                {
                    "ui_audio_missing",
                    new[]
                    {
                        "Beatmap audio file is missing. Returning to song selection",
                        "找不到谱面音频文件，正在返回选歌",
                        "譜面の音声ファイルが見つかりません。曲選択に戻ります",
                    }
                },
                {
                    "ui_audio_load_failed",
                    new[]
                    {
                        "Could not decode beatmap audio. Returning to song selection",
                        "无法解码谱面音频，正在返回选歌",
                        "譜面の音声をデコードできません。曲選択に戻ります",
                    }
                },
            };
            AddSongLibraryTexts();
        }

        private static void AddSongLibraryTexts()
        {
            var entries = new Dictionary<string, string[]>
            {
                { "ui_library_title", new[] { "LIBRARY", "曲库", "ライブラリ" } },
                { "ui_library_stat_cs", new[] { "CS", "CS", "CS" } },
                { "ui_library_stat_ar", new[] { "AR", "AR", "AR" } },
                { "ui_library_stat_od", new[] { "OD", "OD", "OD" } },
                { "ui_library_stat_hp", new[] { "HP", "HP", "HP" } },
                { "ui_library_stat_length", new[] { "Length", "时长", "長さ" } },
                { "ui_library_all", new[] { "All", "全部", "すべて" } },
                { "ui_library_favorites", new[] { "Favorites", "收藏", "お気に入り" } },
                { "ui_library_recent", new[] { "Recent", "最近游玩", "最近プレイ" } },
                {
                    "ui_library_browse_all",
                    new[] { "Browse all songs", "浏览全部曲目", "すべての曲を見る" }
                },
                { "ui_library_random", new[] { "Random song", "随机选歌", "ランダム選曲" } },
                { "ui_library_newest", new[] { "Newest first", "最新优先", "新しい順" } },
                { "ui_library_oldest", new[] { "Oldest first", "最早优先", "古い順" } },
                {
                    "ui_library_recent_empty",
                    new[]
                    {
                        "No recently played songs",
                        "还没有最近游玩的曲目",
                        "最近プレイした曲はありません",
                    }
                },
                { "ui_library_search", new[] { "Search songs", "搜索曲库", "曲を検索" } },
                {
                    "ui_library_search_placeholder",
                    new[]
                    {
                        "Search song, artist, mapper",
                        "搜索歌曲、艺术家、谱师",
                        "曲名・アーティスト・譜面作者",
                    }
                },
                { "ui_library_keys", new[] { "Keys", "键盘", "入力" } },
                { "ui_library_clear", new[] { "Clear filters", "清除筛选", "条件をクリア" } },
                { "ui_library_filter", new[] { "Filter", "筛选", "絞込" } },
                {
                    "ui_media_any",
                    new[] { "Media · match either", "媒体 · 满足任一项", "メディア · いずれか" }
                },
                { "ui_media_sb", new[] { "Storyboard", "有 SB", "SB あり" } },
                { "ui_media_video", new[] { "Video", "有视频", "動画あり" } },
                { "ui_playlists", new[] { "My playlists", "我的歌单", "マイリスト" } },
                {
                    "ui_playlist_search",
                    new[] { "Search playlists", "搜索歌单名称", "リスト名を検索" }
                },
                { "ui_playlist_manual", new[] { "Manual order", "手动顺序", "手動順" } },
                { "ui_playlist_name_asc", new[] { "Name A–Z", "名称升序", "名前の昇順" } },
                { "ui_playlist_name_desc", new[] { "Name Z–A", "名称降序", "名前の降順" } },
                { "ui_playlist_sort_tracks", new[] { "Sort tracks", "曲目排序", "曲順の変更" } },
                { "ui_playlist_preview", new[] { "Order preview", "顺序预览", "曲順プレビュー" } },
                { "ui_playlist_cancel", new[] { "Cancel", "取消", "キャンセル" } },
                {
                    "ui_playlist_sort_hint",
                    new[]
                    {
                        "Saving replaces the current order and changes which track plays next.",
                        "确认后将保存新顺序，下一首和连播都会按新顺序播放。",
                        "保存すると曲順が変わり、次の曲や連続再生にも反映されます。",
                    }
                },
                {
                    "ui_playlist_save_order",
                    new[] { "Save new order", "确认并保存", "曲順を保存" }
                },
                {
                    "ui_playlist_count",
                    new[] { "{0} / {1} playlists", "{0} / {1} 张歌单", "{0} / {1} リスト" }
                },
                {
                    "ui_playlist_no_match",
                    new[]
                    {
                        "No matching playlists",
                        "没有匹配的歌单",
                        "該当するリストがありません",
                    }
                },
                { "ui_playlist_enter", new[] { "Playlists", "进入歌单", "リストへ" } },
                { "ui_playlist_exit", new[] { "Library", "返回曲库", "曲一覧へ" } },
                { "ui_playlist_mode", new[] { "PLAYLIST", "歌单模式", "リストモード" } },
                { "ui_playlist_manage", new[] { "Manage", "管理歌单", "リストを管理" } },
                { "ui_playlist_play", new[] { "START PLAYLIST", "歌单演奏", "リスト演奏" } },
                { "ui_playlist_auto", new[] { "AUTO-PLAY LIST", "歌单连播", "連続再生" } },
                {
                    "ui_playlist_open_row",
                    new[] { "{0}   ·   {1}", "{0} 首   ·   {1}", "{0} 曲   ·   {1}" }
                },
                {
                    "ui_playlist_add_row",
                    new[] { "{0}   ·   Add", "{0} 首   ·   加入", "{0} 曲   ·   追加" }
                },
                { "ui_playlist_add", new[] { "Add to playlist", "加入歌单", "リストに追加" } },
                { "ui_playlist_added", new[] { "Added to playlist", "已加入歌单", "追加済み" } },
                {
                    "ui_playlist_pick",
                    new[]
                    {
                        "Open a playlist, then choose a song to start from.",
                        "点选歌单进入歌单模式，再选择从哪首开始。",
                        "リストを開いて、再生を始める曲を選んでください。",
                    }
                },
                {
                    "ui_playlist_first",
                    new[]
                    {
                        "Create a playlist, then pick a difficulty in your library and select Add to playlist.",
                        "新建歌单后，回曲库选好难度，点击「加入歌单」。",
                        "リストを作成し、曲一覧で難易度を選んで「リストに追加」を押してください。",
                    }
                },
                { "ui_playlist_new", new[] { "New playlist", "新建歌单", "新しいリスト" } },
                { "ui_playlist_rename", new[] { "Rename", "改名", "名前変更" } },
                { "ui_playlist_name", new[] { "Playlist name", "歌单名称", "リスト名" } },
                {
                    "ui_playlist_name_hint",
                    new[]
                    {
                        "Enter a name · up to 32 characters",
                        "输入歌单名称，最多 32 个字符",
                        "リスト名を入力してください（32 文字以内）",
                    }
                },
                {
                    "ui_playlist_invalid",
                    new[]
                    {
                        "Enter a name that isn't already in use",
                        "请输入未使用的歌单名称",
                        "使用されていない名前を入力してください",
                    }
                },
                { "ui_playlist_save", new[] { "Save", "保存", "保存" } },
                { "ui_playlist_delete", new[] { "Delete", "删除", "削除" } },
                {
                    "ui_playlist_delete_confirm",
                    new[]
                    {
                        "Delete this playlist?",
                        "删除这张歌单？",
                        "このリストを削除しますか？",
                    }
                },
                {
                    "ui_playlist_keep_maps",
                    new[]
                    {
                        "All beatmaps will stay in your library.",
                        "曲库里的谱面会保留。",
                        "譜面はライブラリに残ります。",
                    }
                },
                {
                    "ui_playlist_remove_confirm",
                    new[]
                    {
                        "Remove this difficulty from the playlist?",
                        "从歌单移除这个难度？",
                        "この難易度をリストから外しますか？",
                    }
                },
                { "ui_playlist_up", new[] { "Move up", "上移", "上へ" } },
                { "ui_playlist_down", new[] { "Move down", "下移", "下へ" } },
                { "ui_playlist_remove", new[] { "Remove", "移除", "外す" } },
                {
                    "ui_playlist_missing",
                    new[] { "Missing beatmap", "谱面已失效", "譜面が見つかりません" }
                },
                {
                    "ui_playlist_position",
                    new[] { "Track   {0} / {1}", "曲目   {0} / {1}", "曲順   {0} / {1}" }
                },
                {
                    "ui_playlist_error",
                    new[] { "Couldn't update playlist", "无法更新歌单", "リストを更新できません" }
                },
                {
                    "ui_playlist_empty",
                    new[]
                    {
                        "Add a difficulty from your library",
                        "去曲库选择难度，加入歌单",
                        "ライブラリから難易度を追加してください",
                    }
                },
                { "ui_library_sort", new[] { "Sort by", "排序方式", "並び順" } },
                { "ui_library_sort_title", new[] { "Title", "曲名", "曲名" } },
                { "ui_library_sort_artist", new[] { "Artist", "艺术家", "アーティスト" } },
                { "ui_library_sort_bpm", new[] { "BPM", "BPM", "BPM" } },
                { "ui_library_sort_length", new[] { "Length", "时长", "長さ" } },
                { "ui_library_ascending", new[] { "Ascending", "升序", "昇順" } },
                { "ui_library_descending", new[] { "Descending", "降序", "降順" } },
                { "ui_library_any", new[] { "Any", "不限", "すべて" } },
                { "ui_library_bpm", new[] { "BPM", "BPM", "BPM" } },
                { "ui_library_length", new[] { "Length", "时长", "長さ" } },
                { "ui_library_ar", new[] { "AR (base)", "AR（谱面原值）", "AR（元の値）" } },
                {
                    "ui_library_count",
                    new[] { "{0} / {1} songs", "{0} / {1} 首曲目", "{0} / {1} 曲" }
                },
                {
                    "ui_library_empty",
                    new[] { "Your library is empty", "曲库为空", "曲がありません" }
                },
                {
                    "ui_library_no_matches",
                    new[]
                    {
                        "No matching songs\nTry clearing your filters",
                        "没有匹配的曲目\n试试清除搜索或筛选",
                        "一致する曲がありません\n検索条件を変えてください",
                    }
                },
                {
                    "ui_library_open_import",
                    new[] { "Import settings", "前往导入", "譜面の追加へ" }
                },
                { "ui_library_difficulty", new[] { "DIFFICULTY", "选择难度", "難易度" } },
                { "ui_library_favorite_add", new[] { "Favorite", "收藏", "お気に入り" } },
                { "ui_library_favorite_remove", new[] { "Favorited", "已收藏", "登録済み" } },
                {
                    "ui_library_favorite_failed",
                    new[]
                    {
                        "Could not save favorite",
                        "收藏保存失败，请检查存储空间",
                        "お気に入りを保存できません",
                    }
                },
                {
                    "ui_library_metadata",
                    new[]
                    {
                        "Mapper  {0}   ·   {1} BPM",
                        "谱师  {0}   ·   {1} BPM",
                        "譜面作者  {0}   ·   {1} BPM",
                    }
                },
                {
                    "ui_library_row_metadata",
                    new[]
                    {
                        "{0} BPM · {1} · {2} diffs",
                        "{0} BPM · {1} · {2} 个难度",
                        "{0} BPM · {1} · {2} 譜面",
                    }
                },
                {
                    "ui_library_pick_hint",
                    new[]
                    {
                        "Choose a song to preview, then select a difficulty",
                        "选择左侧曲目试听，再选择难度开始演奏",
                        "曲を試聴して難易度を選びましょう",
                    }
                },
                { "ui_library_play", new[] { "PLAY", "开始演奏", "プレイ" } },
                { "ui_library_scroll_up", new[] { "Up", "向上", "上へ" } },
                { "ui_library_scroll_down", new[] { "Down", "向下", "下へ" } },
                { "ui_library_paste", new[] { "Paste", "粘贴", "貼り付け" } },
                { "ui_library_space", new[] { "Space", "空格", "スペース" } },
                { "ui_library_backspace", new[] { "Backspace", "退格", "削除" } },
                { "ui_library_done", new[] { "Done", "完成", "完了" } },
                {
                    "ui_library_score_multiplier",
                    new[] { "Score multiplier", "分数倍率", "スコア倍率" }
                },
            };
            foreach (var entry in entries)
                localizationDict.Add(entry.Key, entry.Value);
        }

        private static void LoadLanguage()
        {
            int savedIndex = PlayerPrefs.GetInt(PREF_KEY, 0);
            currentLanguage = (Language)savedIndex;
        }

        public static void SetLanguage(Language language)
        {
            if (currentLanguage == language)
                return;

            currentLanguage = language;
            PlayerPrefs.SetInt(PREF_KEY, (int)language);
            PlayerPrefs.Save();

            OnLanguageChanged?.Invoke();
        }

        public static Language GetCurrentLanguage()
        {
            return currentLanguage;
        }

        public static int GetCurrentLanguageIndex()
        {
            return (int)currentLanguage;
        }

        public static void SetLanguageByIndex(int index)
        {
            if (index >= 0 && index <= 2)
            {
                SetLanguage((Language)index);
            }
        }

        public static void ForceUpdateLanguage()
        {
            OnLanguageChanged?.Invoke();
        }

        public static void ReloadAndNotify()
        {
            LoadLanguage();
            OnLanguageChanged?.Invoke();
        }

        // Mod 面板已有独立倍率读数，选歌状态栏和结算页则把倍率放在同一行。
        internal static string FormatModStatus(
            string mods,
            bool isAutoPlay,
            float? multiplier = null
        )
        {
            string label = multiplier.HasValue
                ? FormattableString.Invariant($"{mods} ({multiplier.Value:F2}x)")
                : mods;
            return isAutoPlay ? string.Format(GetText("ui_mods_demo"), label) : label;
        }

        public static string GetText(string key)
        {
            if (string.IsNullOrEmpty(key))
                return key;

            if (localizationDict.TryGetValue(key, out var translations))
            {
                int index = (int)currentLanguage;
                if (index >= 0 && index < translations.Length)
                {
                    return translations[index];
                }
            }

            return key;
        }

        public static bool HasKey(string key)
        {
            return !string.IsNullOrEmpty(key) && localizationDict.ContainsKey(key);
        }

        public static string[] GetAllLanguageNames()
        {
            return new[] { "English", "简体中文", "日本語" };
        }
    }
}
