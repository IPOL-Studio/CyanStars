#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using CyanStars.Gameplay.ChartEditor.View;
using DG.Tweening;
using UnityEngine;

namespace CyanStars.Utils
{
    /// <summary>
    /// 控制弹窗整体的打开与关闭动画。
    /// </summary>
    /// <remarks>
    /// 挂载到弹窗预制体。同对象存在 <see cref="ButtonPopupView"/> 时自动订阅其开关事件。
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public class PopupEffectController : MonoBehaviour
    {
        [SerializeField]
        private float tweenDuration = 0.2f;

        [SerializeField]
        private float closedScale = 1.02f;

        private CanvasGroup canvasGroup = null!;
        private RectTransform rectTransform = null!;
        private ButtonPopupView? popupView;
        private Tween? activeSequence;
        private int operationVersion;

        /// <summary>
        /// 当弹窗透明度发生变化时触发。
        /// </summary>
        public event Action<float>? OnAlphaChanged;

        /// <summary>
        /// 当前弹窗透明度，范围为 0 到 1。
        /// </summary>
        public float Alpha => canvasGroup.alpha;

        private void Awake()
        {
            canvasGroup = GetComponent<CanvasGroup>();
            rectTransform = (RectTransform)transform;
            ApplyClosedState();
            NotifyAlphaChanged();

            if (TryGetComponent(out ButtonPopupView view))
            {
                popupView = view;
                view.Opening += ShowPopupCanvas;
                view.Closing += HidePopupCanvas;
            }
        }

        private void OnDestroy()
        {
            operationVersion++;
            activeSequence?.Kill();
            activeSequence = null;

            if (popupView is null)
                return;

            popupView.Opening -= ShowPopupCanvas;
            popupView.Closing -= HidePopupCanvas;
        }

        /// <summary>
        /// 播放弹窗打开动画。
        /// </summary>
        /// <param name="token">用于取消动画的令牌。</param>
        /// <returns>表示动画完成或取消的任务。</returns>
        /// <exception cref="OperationCanceledException">
        /// 动画被取消，或被新的操作取代。
        /// </exception>
        /// <remarks>
        /// 建议在调用前手动启用 Canvas 组件。
        /// </remarks>
        public Task ShowPopupCanvas(CancellationToken token = default)
        {
            return PlayAsync(1f, 1f, token);
        }

        /// <summary>
        /// 播放弹窗关闭动画。
        /// </summary>
        /// <param name="token">用于取消动画的令牌。</param>
        /// <returns>表示动画完成或取消的任务。</returns>
        /// <exception cref="OperationCanceledException">
        /// 动画被取消，或被新的操作取代。
        /// </exception>
        /// <remarks>
        /// 可以通过返回值来在播放完毕后禁用 Canvas 组件。
        /// </remarks>
        public Task HidePopupCanvas(CancellationToken token = default)
        {
            return PlayAsync(0f, closedScale, token);
        }

        private async Task PlayAsync(float targetAlpha, float targetScale, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            int version = ++operationVersion;
            activeSequence?.Kill();
            activeSequence = null;

            Tween sequence = DOTween.Sequence()
                .Append(canvasGroup.DOFade(targetAlpha, tweenDuration))
                .Join(rectTransform.DOScale(targetScale, tweenDuration))
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .SetLink(gameObject)
                .OnUpdate(NotifyAlphaChanged);
            activeSequence = sequence;

            try
            {
                await AwaitTweenSafely(sequence, token);

                if (version != operationVersion)
                    throw new OperationCanceledException();
            }
            finally
            {
                if (ReferenceEquals(activeSequence, sequence))
                    activeSequence = null;

                if (canvasGroup != null)
                    NotifyAlphaChanged();
            }
        }

        private void ApplyClosedState()
        {
            canvasGroup.alpha = 0f;
            rectTransform.localScale = new Vector3(closedScale, closedScale, closedScale);
        }

        private void NotifyAlphaChanged()
        {
            OnAlphaChanged?.Invoke(canvasGroup.alpha);
        }

        /// <summary>
        /// 安全等待 Tween 完成。
        /// </summary>
        /// <param name="tween">等待的 Tween。</param>
        /// <param name="token">用于取消等待的令牌。</param>
        /// <exception cref="OperationCanceledException">
        /// 等待被 <paramref name="token"/> 取消。
        /// </exception>
        private static async Task AwaitTweenSafely(Tween tween, CancellationToken token)
        {
            try
            {
                await using (token.Register(() => tween.Kill()))
                {
                    await tween.AsyncWaitForCompletion();
                }
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                throw new OperationCanceledException(token);
            }

            token.ThrowIfCancellationRequested();
        }
    }
}
