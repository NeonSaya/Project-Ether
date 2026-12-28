using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// 全局数据容器：用于跨场景传递数据
    /// 本质上是一个"中转站"，选歌场景选中的路径传递给游戏场景
    /// </summary>
    public class GameContext : MonoBehaviour
    {
        public static GameContext Instance { get; private set; }

        // =========================================================
        // 跨场景数据
        // =========================================================

        /// <summary>
        /// 当前选中的 .osu 文件绝对路径
        /// </summary>
        public string SelectedBeatmapPath { get; set; }

        /// <summary>
        /// 最近一次游戏的结算数据
        /// </summary>
        public ResultData LastResult { get; set; }

        // 回看成绩单独传递，不能改变当前游玩路径、重试状态或歌单的播放顺序。
        internal sealed class ScoreReview
        {
            internal string Map;
            internal LocalScoreStore.Board Board;
            internal LocalScoreStore.Entry Score;
            internal float Scroll;
        }

        internal ScoreReview Review;

        // 仅本次启动有效。回看历史不会替换最近一局，AutoPlay 或下一次开局会清除标记。
        internal System.Threading.Tasks.Task<LocalScoreStore.Comparison> RecentScore;
        internal SongShuffle Shuffle { get; } = new SongShuffle();

        private double activeSince;
        private double elapsed;
        private bool paused;
        private bool unfocused;
        internal double SessionSeconds =>
            elapsed + (paused || unfocused ? 0 : Time.realtimeSinceStartupAsDouble - activeSince);

        /// <summary>
        /// 是否需要重试 (用于场景切换时判断)
        /// </summary>
        public bool ShouldRetry { get; set; } = false;

        // =========================================================
        // 选歌浏览状态：仅在本次运行内保留，不与游玩/重试路径混用
        // =========================================================

        /// <summary>上次选中的难度文件路径。</summary>
        public string SongSelectionBeatmapPath { get; set; }

        /// <summary>上次选中的谱面目录，用于原难度删除后的回退。</summary>
        public string SongSelectionFolderPath { get; set; }

        /// <summary>列表的归一化滚动位置，1 表示顶部。</summary>
        public float SongSelectionScrollPosition { get; set; } = 1f;

        /// <summary>本次运行的搜索、排序和筛选条件。</summary>
        public SongLibraryQuery SongSelectionQuery { get; } = new SongLibraryQuery();

        // 歌单单独记住选中行与滚动位置，不覆盖曲库的搜索条件和返回书签。
        internal string PlaylistName;
        internal string PlaylistMap;
        internal float PlaylistScroll = 1f;
        private readonly List<BeatmapMetadata> playOrder = new List<BeatmapMetadata>();

        // 仅从歌单启动时保存这一轮的播放顺序。重试留在当前难度，最近游玩不参与排序。
        internal void BeginSong(BeatmapMetadata map, IReadOnlyList<BeatmapSet> playlist)
        {
            playOrder.Clear();
            if (PlaylistName != null && playlist != null)
                foreach (var row in playlist)
                    if (!row.Missing)
                        playOrder.Add(row.Difficulties[0]);
            SelectForPlay(map);
        }

        internal BeatmapMetadata NextSong()
        {
            if (PlaylistName == null || playOrder.Count == 0)
                return null;
            int current = playOrder.FindIndex(map => map.OsuFilePath == CurrentBeatmapPath);
            if (current < 0)
                return null;
            for (int i = current + 1; i < playOrder.Count; ++i)
                if (File.Exists(playOrder[i].OsuFilePath))
                    return playOrder[i];
            return null;
        }

        internal void SelectForPlay(BeatmapMetadata map)
        {
            ClearResult();
            ShouldRetry = false;
            SelectedBeatmapPath = CurrentBeatmapPath = map.OsuFilePath;
            if (PlaylistName != null)
                PlaylistMap = map.OsuFilePath;
        }

        // =========================================================
        // Mod 系统
        // =========================================================

        /// <summary>
        /// 当前选中的 Mod 列表
        /// </summary>
        private ModSelection _selectedMods = new ModSelection();

        /// <summary>
        /// 获取当前 Mod 选择
        /// </summary>
        public ModSelection SelectedMods => _selectedMods;

        /// <summary>
        /// 设置 Mod 选择 (用于重试时恢复)
        /// </summary>
        public void SetSelectedMods(ModSelection mods)
        {
            _selectedMods = mods?.Clone() ?? new ModSelection();
        }

        // =========================================================
        // 场景配置
        // =========================================================

        /// <summary>
        /// 菜单场景名称
        /// </summary>
        public string MenuSceneName { get; set; } = "MainMenuScene";

        /// <summary>
        /// 选歌场景名称
        /// </summary>
        public string SongSelectSceneName { get; set; } = "SongSelectScene";

        /// <summary>
        /// 游戏场景名称
        /// </summary>
        public string GameSceneName { get; set; } = "GameScene";

        /// <summary>
        /// 结算场景名称
        /// </summary>
        public string ResultSceneName { get; set; } = "ResultScene";

        /// <summary>
        /// 设置场景名称
        /// </summary>
        public string SettingsSceneName { get; set; } = "SettingsScene";

        internal bool OpenSettingsForImport { get; set; }

        /// <summary>
        /// 当前游玩的谱面路径 (用于重试)
        /// </summary>
        public string CurrentBeatmapPath { get; set; }

        // =========================================================
        // 生命周期
        // =========================================================

        void Awake()
        {
            // 单例模式：保证全局只有一个实例
            if (Instance == null)
            {
                Instance = this;
                activeSince = Time.realtimeSinceStartupAsDouble;
                DontDestroyOnLoad(gameObject);

                // 初始化 MusicManager（确保它存在）
                if (MusicManager.Instance == null)
                {
                    gameObject.AddComponent<MusicManager>();
                }
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void OnApplicationPause(bool value) => SetSessionState(value, unfocused);

        private void OnApplicationFocus(bool focused) => SetSessionState(paused, !focused);

        // 两个通知可能交错到达，只在前后台真正切换时结算一次。
        private void SetSessionState(bool nextPaused, bool nextUnfocused)
        {
            if ((paused || unfocused) != (nextPaused || nextUnfocused))
            {
                elapsed = SessionSeconds;
                activeSince = Time.realtimeSinceStartupAsDouble;
            }
            paused = nextPaused;
            unfocused = nextUnfocused;
        }

        void OnEnable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDisable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        /// <summary>
        /// 场景加载完成回调
        /// </summary>
        private void OnSceneLoaded(
            UnityEngine.SceneManagement.Scene scene,
            UnityEngine.SceneManagement.LoadSceneMode mode
        )
        {
            if (scene.name == SongSelectSceneName || scene.name == MenuSceneName)
                playOrder.Clear();
            // 如果是重试，清除标记
            if (scene.name == GameSceneName)
            {
                RecentScore = null;
                ShouldRetry = false;
            }
        }

        // =========================================================
        // 公开接口
        // =========================================================

        /// <summary>
        /// 清除结算数据
        /// </summary>
        public void ClearResult()
        {
            LastResult = null;
            Review = null;
        }
    }
}
