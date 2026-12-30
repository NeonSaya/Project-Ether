using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace OsuVR
{
    /// <summary>存档中可迁移的 PlayerPrefs。读取和应用须在 Unity 主线程调用。</summary>
    internal static class PlayerArchiveSettings
    {
        private const int Version = 1;
        private const int MaxJsonLength = 16 * 1024;
        private const string Windows = "windows";
        private const string Android = "android";

        // 仅列举两版都持久化的玩家设置。没有键时保留 null，由目标运行时提供默认值。
        private static readonly Preference[] Preferences =
        {
            Float(nameof(GameSettings.audioOffsetMs), "Settings_AudioOffset", -200, 200),
            Float(nameof(GameSettings.masterVolume), "Settings_MasterVolume"),
            Float(nameof(GameSettings.musicVolume), "Settings_MusicVolume"),
            Float(nameof(GameSettings.sfxVolume), "Settings_SFXVolume"),
            Int(nameof(GameSettings.qualityLevel), "Settings_QualityLevel", 0, 3, local: true),
            Bool(nameof(GameSettings.enableVSync), "Settings_VSync", local: true),
            Bool(nameof(GameSettings.showFps), "Settings_ShowFps", local: true),
            Int(
                nameof(GameSettings.antiAliasing),
                "Settings_AA",
                0,
                8,
                local: true,
                allowed: value => value == 0 || value == 2 || value == 4 || value == 8
            ),
            Float(nameof(GameSettings.particleDensity), "Settings_ParticleDensity", local: true),
            Float(nameof(GameSettings.renderScale), "Settings_RenderScale", 0.5, 1, local: true),
            Bool(nameof(GameSettings.enableHaptics), "Settings_Haptics"),
            Float(nameof(GameSettings.hapticIntensity), "Settings_HapticIntensity"),
            Float(nameof(GameSettings.playerHeightOffset), "Settings_HeightOffset", -0.5, 0.5),
            Float(nameof(GameSettings.leftControllerZOffset), "Settings_LeftCtrlZ", -0.5, 0.5),
            Float(nameof(GameSettings.rightControllerZOffset), "Settings_RightCtrlZ", -0.5, 0.5),
            Float(nameof(GameSettings.leftControllerYOffset), "Settings_LeftCtrlY", -0.3, 0.3),
            Float(nameof(GameSettings.rightControllerYOffset), "Settings_RightCtrlY", -0.3, 0.3),
            Float(nameof(GameSettings.controllerRotationOffset), "Settings_CtrlRot", -45, 45),
            Bool(nameof(GameSettings.showAccuracy), "Settings_ShowAccuracy"),
            Bool(nameof(GameSettings.displayOriginalLanguage), "Settings_DisplayOriginalLang"),
            Bool(nameof(GameSettings.dynamicStage), "Settings_DynamicStage"),
            Bool(nameof(GameSettings.stageScenery), "Settings_StageScenery"),
            Bool(nameof(GameSettings.stageReflections), "Settings_StageReflections"),
            Bool(nameof(GameSettings.stageParticles), "Settings_StageParticles"),
            Bool(nameof(GameSettings.softStageLighting), "Settings_SoftStageLighting"),
            Bool(nameof(GameSettings.enableStoryboard), "Settings_EnableStoryboard"),
            Bool(nameof(GameSettings.enableStoryboardPlayback), "Settings_EnableSBPlayback"),
            Float(
                nameof(GameSettings.storyboardScreenDistance),
                "Settings_SBScreenDistance",
                7.5,
                15
            ),
            Float(nameof(GameSettings.storyboardScreenAlpha), "Settings_SBScreenAlpha"),
            new Preference("nickname", "LocalScoreNickname", ValueKind.Nickname),
            Int(
                "language",
                "GameLanguage",
                (int)Language.English,
                (int)Language.Japanese,
                allowed: value => Enum.IsDefined(typeof(Language), value)
            ),
            Int(
                "controllerAppearance",
                ControllerAppearance.PreferenceKey,
                0,
                ControllerAppearance.ModelCount - 1
            ),
        };

        private static readonly string[] PreferenceNames = Array.ConvertAll(
            Preferences,
            preference => preference.Name
        );

        private static string CurrentPlatform =>
            Application.platform == RuntimePlatform.Android ? Android : Windows;

        internal static string Capture()
        {
            var json = new StringBuilder("{\"version\":");
            json.Append(Version.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"sourcePlatform\":\"")
                .Append(CurrentPlatform)
                .Append("\",\"preferences\":{");
            bool first = true;
            foreach (var preference in Preferences)
            {
                if (!first)
                    json.Append(',');
                first = false;
                json.Append('"').Append(preference.Name).Append("\":");
                AppendValue(json, preference.ReadCurrent());
            }
            return json.Append("}}").ToString();
        }

        internal static void Validate(string json) => Parse(json, out _);

        internal static void Apply(string json)
        {
            var values = Parse(json, out string sourcePlatform);
            bool samePlatform = sourcePlatform == CurrentPlatform;
            foreach (var preference in Preferences)
            {
                if (samePlatform || !preference.Local)
                    preference.Write(values[preference]);
            }

            PlayerPrefs.Save();

            // 已加载的消费者沿用现有重载入口。启动时首次加载会读取刚写入的偏好。
            var manager = SettingsManager.Instance;
            if (manager != null)
            {
                manager.LoadSettings();
                manager.ApplyAllSettings();
            }
            ControllerAppearance.ReloadAndNotify();
            LocalizationManager.ReloadAndNotify();
        }

        private static Dictionary<Preference, object> Parse(string json, out string sourcePlatform)
        {
            if (string.IsNullOrEmpty(json) || json.Length > MaxJsonLength)
                throw Invalid("设置存档长度无效");
            if (json.IndexOf('\0') >= 0)
                throw Invalid("设置存档包含 NUL 字符");

            Dictionary<string, object> root;
            try
            {
                root = PlayerArchiveJson.Read(PlayerArchiveJson.Encode(json));
            }
            catch (EncoderFallbackException ex)
            {
                throw new InvalidDataException("设置存档含无效 Unicode", ex);
            }
            long version = PlayerArchiveJson.Integer(root.Field("version"));
            if (version > Version)
                throw new NotSupportedException("备份包含新版本设置");
            if (version != Version)
                throw Invalid("设置存档版本不受支持");
            root.Fields("version", "sourcePlatform", "preferences");

            sourcePlatform = PlayerArchiveJson.String(root.Field("sourcePlatform"));
            if (sourcePlatform != Windows && sourcePlatform != Android)
                throw Invalid("设置存档的平台无效");

            var fields = PlayerArchiveJson.Object(root.Field("preferences"));
            fields.Fields(PreferenceNames);
            var values = new Dictionary<Preference, object>();
            foreach (var preference in Preferences)
                values.Add(preference, preference.ReadArchive(fields.Field(preference.Name)));
            return values;
        }

        private static void AppendValue(StringBuilder json, object value)
        {
            switch (value)
            {
                case null:
                    json.Append("null");
                    break;
                case bool boolean:
                    json.Append(boolean ? "true" : "false");
                    break;
                case int integer:
                    json.Append(integer.ToString(CultureInfo.InvariantCulture));
                    break;
                case float number:
                    json.Append(number.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case string text:
                    // 昵称校验已保证没有控制字符，JSON 仅需转义引号和反斜杠。
                    json.Append('"')
                        .Append(text.Replace("\\", "\\\\").Replace("\"", "\\\""))
                        .Append('"');
                    break;
            }
        }

        private static Preference Float(
            string name,
            string key,
            double min = 0,
            double max = 1,
            bool local = false
        ) => new(name, key, ValueKind.Float, min, max, local);

        private static Preference Int(
            string name,
            string key,
            int min,
            int max,
            bool local = false,
            Func<int, bool> allowed = null
        ) => new(name, key, ValueKind.Integer, min, max, local, allowed);

        private static Preference Bool(string name, string key, bool local = false) =>
            new(name, key, ValueKind.Boolean, local: local);

        private static InvalidDataException Invalid(string reason) => new(reason);

        private enum ValueKind
        {
            Float,
            Integer,
            Boolean,
            Nickname,
        }

        private sealed class Preference
        {
            internal string Name { get; }
            internal bool Local { get; }
            private readonly string key;
            private readonly ValueKind kind;
            private readonly double min;
            private readonly double max;
            private readonly Func<int, bool> allowed;

            internal Preference(
                string name,
                string key,
                ValueKind kind,
                double min = 0,
                double max = 0,
                bool local = false,
                Func<int, bool> allowed = null
            )
            {
                Name = name;
                Local = local;
                this.key = key;
                this.kind = kind;
                // 同时容纳十进制边界与 Unity float 写出的边界值，例如 0.3f。
                this.min = Math.Min(min, (float)min);
                this.max = Math.Max(max, (float)max);
                this.allowed = allowed;
            }

            internal object ReadCurrent()
            {
                if (!PlayerPrefs.HasKey(key))
                    return null;

                switch (kind)
                {
                    case ValueKind.Float:
                        float number = PlayerPrefs.GetFloat(key, float.NaN);
                        if (InRange(number))
                            return number;
                        break;
                    case ValueKind.Integer:
                        int integer = PlayerPrefs.GetInt(key, int.MinValue);
                        if (IsAllowed(integer))
                            return integer;
                        break;
                    case ValueKind.Boolean:
                        int boolean = PlayerPrefs.GetInt(key, int.MinValue);
                        if (boolean == 0 || boolean == 1)
                            return boolean == 1;
                        break;
                    case ValueKind.Nickname:
                        string text = PlayerPrefs.GetString(key, "");
                        if (IsNickname(text))
                            return text;
                        break;
                }
                throw Invalid($"本机偏好值无效（{Name}）");
            }

            internal object ReadArchive(object token)
            {
                if (token == null)
                    return null;

                switch (kind)
                {
                    case ValueKind.Float:
                        double number = PlayerArchiveJson.Decimal(token);
                        if (InRange(number))
                            return (float)number;
                        break;
                    case ValueKind.Integer:
                        long integer = PlayerArchiveJson.Integer(token);
                        if (
                            integer >= int.MinValue
                            && integer <= int.MaxValue
                            && IsAllowed((int)integer)
                        )
                            return (int)integer;
                        break;
                    case ValueKind.Boolean:
                        if (token is bool boolean)
                            return boolean;
                        break;
                    case ValueKind.Nickname:
                        string text = PlayerArchiveJson.String(token);
                        if (IsNickname(text))
                            return text;
                        break;
                }
                throw Invalid($"设置存档偏好值无效（{Name}）");
            }

            internal void Write(object value)
            {
                switch (value)
                {
                    case null:
                        PlayerPrefs.DeleteKey(key);
                        break;
                    case float number:
                        PlayerPrefs.SetFloat(key, number);
                        break;
                    case int integer:
                        PlayerPrefs.SetInt(key, integer);
                        break;
                    case bool boolean:
                        PlayerPrefs.SetInt(key, boolean ? 1 : 0);
                        break;
                    case string text:
                        PlayerPrefs.SetString(key, text);
                        break;
                }
            }

            private bool InRange(double value) => value >= min && value <= max;

            private bool IsAllowed(int value) =>
                InRange(value) && (allowed == null || allowed(value));

            private static bool IsNickname(string value)
            {
                if (
                    string.IsNullOrEmpty(value)
                    || value.Length > LocalScoreStore.NameLimit
                    || value != value.Trim()
                )
                    return false;

                for (int i = 0; i < value.Length; i++)
                {
                    if (char.IsControl(value[i]))
                        return false;
                    if (char.IsSurrogate(value[i]))
                    {
                        if (!char.IsSurrogatePair(value, i))
                            return false;
                        i++;
                    }
                }
                return true;
            }
        }
    }
}
