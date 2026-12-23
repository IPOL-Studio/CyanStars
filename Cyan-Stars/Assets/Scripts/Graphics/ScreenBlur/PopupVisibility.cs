#nullable enable

using UnityEngine;

namespace CyanStars.Graphics
{
    /// <summary>
    /// 跟踪弹窗的显示状态与淡入淡出进度，统一向 <see cref="ScreenBlur"/> 上报模糊强度。
    /// </summary>
    /// <remarks>根据 Canvas 的启用状态与 CanvasGroup 的透明度自动同步，组件禁用时会注销。</remarks>
    [DisallowMultipleComponent]
    public class PopupVisibility : MonoBehaviour
    {
        private Canvas? canvas;
        private CanvasGroup? canvasGroup;
        private float reportedProgress = -1f;

        /// <summary>
        /// 获取或添加目标上的弹窗可见性组件。
        /// </summary>
        /// <param name="target">弹窗根节点。</param>
        /// <returns>目标上的弹窗可见性组件。</returns>
        public static PopupVisibility GetOrAdd(GameObject target)
        {
            return target.TryGetComponent(out PopupVisibility visibility)
                ? visibility
                : target.AddComponent<PopupVisibility>();
        }

        private void Awake()
        {
            TryGetComponent(out canvas);
            TryGetComponent(out canvasGroup);
        }

        private void LateUpdate()
        {
            bool visible = canvas == null || canvas.enabled;
            if (!visible)
            {
                SetProgress(0f);
                return;
            }

            SetProgress(canvasGroup == null ? 1f : Mathf.Clamp01(canvasGroup.alpha));
        }

        private void OnDisable()
        {
            SetProgress(0f);
        }

        private void SetProgress(float progress)
        {
            if (Mathf.Approximately(reportedProgress, progress))
                return;

            reportedProgress = progress;
            ScreenBlur.SetProgress(this, progress);
        }
    }
}
