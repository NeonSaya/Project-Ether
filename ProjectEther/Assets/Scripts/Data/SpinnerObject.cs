using UnityEngine;
using UnityEngine.Scripting;

namespace OsuVR
{
    /// <summary>
    /// 表示一个转盘
    /// </summary>
    [Preserve]
    public class SpinnerObject : HitObject
    {
        /// <summary>
        /// 转盘结束时间
        /// </summary>
        private readonly double _endTime;

        /// <summary>
        /// 转盘结束时间
        /// </summary>
        public override double EndTime => _endTime;

        /// <summary>
        /// 构造函数
        /// </summary>
        public SpinnerObject(double startTime, double endTime, bool isNewCombo)
            : base(startTime, new Vector2(256f, 192f), HitObjectType.Spinner, isNewCombo, 0)
        {
            _endTime = endTime;
        }
    }
}
