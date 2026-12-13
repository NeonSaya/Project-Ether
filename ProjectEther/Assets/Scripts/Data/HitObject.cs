using UnityEngine;
using UnityEngine.Scripting;

namespace OsuVR
{
    /// <summary>
    /// 表示一个击打对象（基类）
    /// </summary>
    [Preserve]
    public abstract class HitObject
    {
        /// <summary>
        /// 击打对象开始的时间（毫秒）
        /// </summary>
        public readonly double StartTime;

        /// <summary>
        /// 击打对象的位置（osu!像素坐标）
        /// </summary>
        public Vector2 Position { get; set; }

        /// <summary>
        /// 击打对象的类型
        /// </summary>
        public HitObjectType ObjectType { get; protected set; }

        /// <summary>
        /// 是否开始新连击
        /// </summary>
        public readonly bool IsNewCombo;

        /// <summary>
        /// 连击偏移量
        /// </summary>
        public readonly int ComboOffset;

        /// <summary>
        /// 击打对象的结束时间（虚拟属性，子类需要重写）
        /// </summary>
        public virtual double EndTime => StartTime;

        /// <summary>
        /// 击打对象的结束位置（虚拟属性，子类需要重写）
        /// </summary>
        public virtual Vector2 EndPosition => Position;

        /// <summary>
        /// 在当前连击中的索引
        /// </summary>
        public int IndexInCurrentCombo { get; internal set; }

        /// <summary>
        /// 在谱面中的连击索引
        /// </summary>
        public int ComboIndex { get; internal set; }

        /// <summary>
        /// 连击颜色
        /// </summary>
        public Color Color { get; set; } = Color.white;

        /// <summary>
        /// 应用了偏移后的连击索引
        /// </summary>
        public int ComboIndexWithOffsets { get; internal set; }

        /// <summary>
        /// 是否当前连击的最后一个对象
        /// </summary>
        public bool IsLastInCombo { get; internal set; }

        /// <summary>
        /// 圆圈出现时间（毫秒）
        /// </summary>
        public double TimePreempt = 600.0;

        /// <summary>
        /// 打击音效类型 (Normal/Whistle/Finish/Clap)
        /// </summary>
        public HitSoundType HitSound { get; set; }

        /// <summary>
        /// 采样集 (Normal/Soft/Drum) - 决定用哪套鼓点
        /// </summary>
        public SampleSet SampleSet { get; set; }

        /// <summary>
        /// 附加采样集 (用于 Whistle/Finish/Clap)
        /// </summary>
        public SampleSet AdditionSet { get; set; }

        /// <summary>
        /// 自定义索引 (0=自动, 1=默认, 2+=自定义文件)
        /// 对应文件名: soft-hitnormal2.wav
        /// </summary>
        public int CustomIndex { get; set; }

        /// <summary>
        /// 音量 (0-100)，作为倍率使用
        /// 最终音量 = TimingPointVolume × (SampleVolume / 100)
        /// </summary>
        public float SampleVolume { get; set; } = 100f;

        /// <summary>
        /// TimingPoint 的音量 (由 OsuParser 设置)
        /// </summary>
        public float TimingPointVolume { get; set; } = 100f;

        /// <summary>
        /// 原始音频文件名 (如果有的话)
        /// </summary>
        public string AudioFilename { get; set; }

        /// <summary>
        /// 堆叠顺序标记
        /// </summary>
        public int StackOrder { get; set; }

        // 构造函数
        protected HitObject(
            double startTime,
            Vector2 position,
            HitObjectType type,
            bool isNewCombo,
            int comboOffset
        )
        {
            StartTime = startTime;
            Position = position;
            ObjectType = type;
            IsNewCombo = isNewCombo;
            ComboOffset = comboOffset;

            SampleSet = SampleSet.Normal;
            AdditionSet = SampleSet.Normal;
            CustomIndex = 0;
            SampleVolume = 100;
        }

        /// <summary>
        /// 更新连击信息
        /// </summary>
        public void UpdateComboInformation(HitObject lastObj)
        {
            ComboIndex = lastObj?.ComboIndex ?? 0;
            ComboIndexWithOffsets = lastObj?.ComboIndexWithOffsets ?? 0;
            IndexInCurrentCombo = lastObj != null ? lastObj.IndexInCurrentCombo + 1 : 0;

            if (IsNewCombo || lastObj == null || lastObj is SpinnerObject)
            {
                IndexInCurrentCombo = 0;
                ComboIndex++;

                // 旋转圆圈不影响连击颜色偏移
                if (!(this is SpinnerObject))
                {
                    ComboIndexWithOffsets += ComboOffset + 1;
                }

                if (lastObj != null)
                {
                    lastObj.IsLastInCombo = true;
                }
            }
        }

        /// <summary>
        /// 获取击打对象的字符串表示
        /// </summary>
        public override string ToString()
        {
            return $"{ObjectType} at {StartTime}ms, Position: {Position}";
        }
    }

    /// <summary>
    /// 音效信息基类
    /// </summary>
    [Preserve]
    public abstract class HitSampleInfo
    {
        public string Name { get; set; }
        public SampleBank Bank { get; set; }
        public int Volume { get; set; }
    }

    /// <summary>
    /// 默认音效库信息 (修复构造函数版)
    /// </summary>
    [Preserve]
    public class BankHitSampleInfo : HitSampleInfo
    {
        // 这里的常量用于 OsuParser 中的引用
        public const string HIT_NORMAL = "hitnormal";
        public const string HIT_WHISTLE = "hitwhistle";
        public const string HIT_FINISH = "hitfinish";
        public const string HIT_CLAP = "hitclap";

        public new string Name { get; set; }
        public new SampleBank Bank { get; set; }
        public int CustomSampleBank { get; set; }
        public new int Volume { get; set; }
        public bool IsLayered { get; set; }

        // 注意最后参数 isLayered = false 是默认值，这样也可以兼容 4 个参数的调用
        public BankHitSampleInfo(
            string name,
            SampleBank bank,
            int customBank,
            int volume,
            bool isLayered = false
        )
        {
            Name = name;
            Bank = bank;
            CustomSampleBank = customBank;
            Volume = volume;
            IsLayered = isLayered;
        }
    }
}
