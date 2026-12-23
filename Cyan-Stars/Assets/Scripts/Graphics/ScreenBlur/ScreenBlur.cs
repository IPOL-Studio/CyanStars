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
        private static readonly Dictionary<PopupVisibility, float> ProgressByPopup = new();

        /// <summary>
        /// 当前全屏模糊强度，取所有弹窗进度的最大值，范围为 0 到 1。
        /// </summary>
        public static float Strength { get; private set; }

        /// <summary>
        /// 是否存在需要全屏模糊的弹窗。
        /// </summary>
        public static bool IsActive => Strength > 0f;

        /// <summary>
        /// 更新指定弹窗的模糊进度。
        /// </summary>
        /// <param name="source">弹窗可见性组件。</param>
        /// <param name="progress">弹窗显示进度，范围为 0 到 1。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 null。</exception>
        public static void SetProgress(PopupVisibility source, float progress)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            if (progress <= 0f)
                ProgressByPopup.Remove(source);
            else
                ProgressByPopup[source] = Mathf.Clamp01(progress);

            RecalculateStrength();
        }

        private static void RecalculateStrength()
        {
            float strength = 0f;
            foreach (float progress in ProgressByPopup.Values)
            {
                if (progress > strength)
                    strength = progress;
            }

            Strength = strength;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ProgressByPopup.Clear();
            Strength = 0f;
        }
    }
}
