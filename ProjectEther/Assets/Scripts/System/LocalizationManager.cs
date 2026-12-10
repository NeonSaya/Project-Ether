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
                { "ui_lang_name", new[] { "English", "简体中文", "日本語" } },
                { "ui_no_mod", new[] { "No Mod", "无 Mod", "モッドなし" } },
                {
                    "ui_select_beatmap",
                    new[] { "Select a Beatmap", "选择一首曲目", "ビートマップを選択" }
                },
                { "ui_unknown_title", new[] { "Unknown Title", "未知曲目", "不明なタイトル" } },
                { "ui_normal", new[] { "Normal", "普通", "ノーマル" } },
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
                    "ui_credits_section_licenses",
                    new[] { "Open Source Licenses", "开源许可", "オープンソースライセンス" }
                },
                {
                    "ui_credits_section_disclaimer",
                    new[] { "Copyright & Trademarks", "版权与商标", "著作権と商標" }
                },
                { "ui_multiplier", new[] { "Multiplier:", "分数倍率:", "スコア倍率:" } },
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
                { "ui_skip_intro", new[] { "SKIP INTRO", "跳过前奏", "イントロをスキップ" } },
                { "ui_watch_replay", new[] { "WATCH REPLAY", "观看回放", "リプレイを見る" } },
                { "ui_score", new[] { "Score", "分数", "スコア" } },
                { "ui_accuracy", new[] { "Accuracy", "准确率", "精度" } },
                { "ui_max_combo", new[] { "Max Combo", "最大连击", "最大コンボ" } },
                { "ui_rank", new[] { "Rank", "评级", "ランク" } },
                { "ui_hit300", new[] { "300", "300", "300" } },
                { "ui_hit100", new[] { "100", "100", "100" } },
                { "ui_hit50", new[] { "50", "50", "50" } },
                { "ui_miss", new[] { "Miss", "Miss", "Miss" } },
                { "ui_result_title", new[] { "RESULT", "结算", "リザルト" } },
                { "ui_length", new[] { "Length", "时长", "長さ" } },
                { "ui_difficulty", new[] { "Difficulty", "难度", "難易度" } },
                { "ui_mapper", new[] { "Mapper", "谱师", "マッパー" } },
                { "ui_spinner_prepare", new[] { "SPINNER READY", "转盘预备", "スピナー準備" } },
                { "ui_spinner_spin", new[] { "SPIN", "画圈旋转", "回して！" } },
                { "ui_spinner_bonus", new[] { "Spinner Bonus", "转盘奖励", "スピナーボーナス" } },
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
                    "ui_import_duplicate",
                    new[]
                    {
                        "Skipped duplicate beatmap: {0}",
                        "已跳过重复谱面: {0}",
                        "重複ビートマップをスキップ: {0}",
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
                    new[]
                    {
                        "Left Controller Z Offset",
                        "左手控制器Z轴偏移",
                        "左コントローラーZオフセット",
                    }
                },
                {
                    "ui_right_controller_z_offset",
                    new[]
                    {
                        "Right Controller Z Offset",
                        "右手控制器Z轴偏移",
                        "右コントローラーZオフセット",
                    }
                },
                {
                    "ui_left_controller_y_offset",
                    new[]
                    {
                        "Left Controller Y Offset",
                        "左手控制器Y轴偏移",
                        "左コントローラーYオフセット",
                    }
                },
                {
                    "ui_right_controller_y_offset",
                    new[]
                    {
                        "Right Controller Y Offset",
                        "右手控制器Y轴偏移",
                        "右コントローラーYオフセット",
                    }
                },
                {
                    "ui_controller_rotation_offset",
                    new[]
                    {
                        "Controller Rotation",
                        "控制器旋转偏移",
                        "コントローラー回転オフセット",
                    }
                },
                { "ui_reset", new[] { "RESET", "重置", "リセット" } },
                { "ui_save", new[] { "SAVE", "保存", "保存" } },
                { "ui_resume", new[] { "RESUME", "继续", "再開" } },
                { "ui_pause", new[] { "PAUSE", "暂停", "一時停止" } },
                { "ui_main_menu", new[] { "MAIN MENU", "主菜单", "メインメニュー" } },
                { "ui_song_select", new[] { "BACK", "返回选歌", "選曲へ" } },
                { "ui_low", new[] { "Low", "低", "低" } },
                { "ui_medium", new[] { "Medium", "中", "中" } },
                { "ui_high", new[] { "High", "高", "高" } },
                { "ui_ultra", new[] { "Ultra", "超高", "ウルトラ" } },
                { "ui_off", new[] { "Off", "关闭", "オフ" } },
                { "ui_on", new[] { "On", "开启", "オン" } },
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
                    new[] { "+{0} Spinner Bonus", "+{0} 转盘奖励", "+{0} スピナーボーナス" }
                },
                {
                    "ui_unknown_artist",
                    new[] { "Unknown Artist", "未知艺术家", "不明なアーティスト" }
                },
                { "ui_unknown_mapper", new[] { "Unknown", "未知", "不明" } },
                { "ui_mapped_by", new[] { "Mapped by {0}", "谱师: {0}", "マッパー: {0}" } },
                { "ui_mods_display", new[] { "Mods: {0}", "Mods: {0}", "モッド: {0}" } },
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
                { "ui_library_sort", new[] { "Sort by", "排序方式", "並び順" } },
                { "ui_library_sort_title", new[] { "Title", "曲名", "曲名" } },
                { "ui_library_sort_artist", new[] { "Artist", "艺术家", "アーティスト" } },
                { "ui_library_sort_bpm", new[] { "BPM", "BPM", "BPM" } },
                { "ui_library_sort_length", new[] { "Length", "时长", "長さ" } },
                { "ui_library_ascending", new[] { "Ascending ↑", "升序 ↑", "昇順 ↑" } },
                { "ui_library_descending", new[] { "Descending ↓", "降序 ↓", "降順 ↓" } },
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
                { "ui_library_favorite_add", new[] { "☆ Favorite", "☆ 收藏", "☆ お気に入り" } },
                { "ui_library_favorite_remove", new[] { "★ Favorited", "★ 已收藏", "★ 登録済み" } },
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
                { "ui_library_scroll_up", new[] { "▲ Up", "▲ 向上", "▲ 上へ" } },
                { "ui_library_scroll_down", new[] { "▼ Down", "▼ 向下", "▼ 下へ" } },
                { "ui_library_paste", new[] { "Paste", "粘贴", "貼り付け" } },
                { "ui_library_space", new[] { "Space", "空格", "スペース" } },
                { "ui_library_backspace", new[] { "Backspace", "退格", "削除" } },
                { "ui_library_done", new[] { "Done", "完成", "完了" } },
                {
                    "ui_library_score_multiplier",
                    new[] { "Score multiplier", "分数倍率", "スコア倍率" }
                },
                {
                    "ui_library_auto_unranked",
                    new[] { "Demo · Unranked", "演示 · 不计排名", "デモ・ランキング対象外" }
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

        public static void CycleLanguage()
        {
            int nextIndex = ((int)currentLanguage + 1) % 3;
            currentLanguage = (Language)nextIndex;
            PlayerPrefs.SetInt(PREF_KEY, nextIndex);
            PlayerPrefs.Save();

            OnLanguageChanged?.Invoke();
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

        public static string GetText(string key, Language language)
        {
            if (string.IsNullOrEmpty(key))
                return key;

            if (localizationDict.TryGetValue(key, out var translations))
            {
                int index = (int)language;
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

        public static string GetLanguageName(Language language)
        {
            return language switch
            {
                Language.English => "English",
                Language.Chinese => "简体中文",
                Language.Japanese => "日本語",
                _ => "English",
            };
        }

        public static string GetCurrentLanguageName()
        {
            return GetLanguageName(currentLanguage);
        }

        public static string[] GetAllLanguageNames()
        {
            return new[] { "English", "简体中文", "日本語" };
        }
    }
}
