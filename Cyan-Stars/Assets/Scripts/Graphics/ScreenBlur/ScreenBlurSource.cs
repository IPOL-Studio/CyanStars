#nullable enable

using CyanStars.Utils;
using UnityEngine;

namespace CyanStars.Graphics
{
    /// <summary>
    /// 记录弹窗的透明度，并向 <see cref="ScreenBlur"/> 上报模糊强度。
    /// </summary>
    /// <remarks>
    /// 透明度由同对象的 <see cref="PopupEffectController"/> 动画驱动。
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PopupEffectController))]
    public class ScreenBlurSource : MonoBehaviour
    {
        private PopupEffectController effectController = null!;
        private float alpha;
        private float reportedStrength;

        private void Awake()
        {
            effectController = GetComponent<PopupEffectController>();
            effectController.OnAlphaChanged += OnAlphaChanged;
        }

        private void OnEnable()
        {
            Report();
        }

        private void OnDisable()
        {
            SetReportedStrength(0f);
        }

        private void OnDestroy()
        {
            effectController.OnAlphaChanged -= OnAlphaChanged;
        }

        private void OnAlphaChanged(float value)
        {
            alpha = Mathf.Clamp01(value);
            Report();
        }

        private void Report()
        {
            if (!isActiveAndEnabled)
                return;

            SetReportedStrength(alpha);
        }

        private void SetReportedStrength(float strength)
        {
            if (Mathf.Approximately(reportedStrength, strength))
                return;

            reportedStrength = strength;
            ScreenBlur.RecordAlpha(this, strength);
        }
    }
}
