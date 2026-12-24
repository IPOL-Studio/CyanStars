#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

namespace CyanStars.Graphics
{
    /// <summary>
    /// 汇总当前弹窗的淡入淡出进度，用于驱动全屏模糊强度。
    /// </summary>
    public static class ScreenBlur
    {
        private static readonly Dictionary<ScreenBlurSource, float> AlphaBySource = new();

        /// <summary>
        /// 当前全屏模糊强度，取所有弹窗透明度的最大值，范围为 0 到 1。
        /// </summary>
        public static float Strength { get; private set; }

        /// <summary>
        /// 是否存在需要全屏模糊的弹窗。
        /// </summary>
        public static bool IsActive => Strength > 0f;

        /// <summary>
        /// 记录弹窗来源的透明度。
        /// </summary>
        /// <param name="source">来源组件。</param>
        /// <param name="alpha">弹窗透明度，范围为 0 到 1。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 null。</exception>
        public static void RecordAlpha(ScreenBlurSource source, float alpha)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            if (alpha <= 0f)
                AlphaBySource.Remove(source);
            else
                AlphaBySource[source] = Mathf.Clamp01(alpha);

            RecalculateStrength();
        }

        private static void RecalculateStrength()
        {
            float strength = 0f;
            foreach (float alpha in AlphaBySource.Values)
            {
                if (alpha > strength)
                    strength = alpha;
            }

            Strength = strength;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            AlphaBySource.Clear();
            Strength = 0f;
        }
    }
}
