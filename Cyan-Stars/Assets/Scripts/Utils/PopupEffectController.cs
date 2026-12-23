#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using DG.Tweening;
using UnityEngine;

namespace CyanStars.Gameplay.ChartEditor
{
    /// <summary>
    /// 用于控制弹窗整体的打开/关闭动画效果
    /// </summary>
    /// <remarks>
    /// 挂在到弹窗预制体下，然后由其他脚本在开关时调用方法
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
        private Tween? activeSequence;
        private int operationVersion;

        private void Awake()
        {
            canvasGroup = GetComponent<CanvasGroup>();
            rectTransform = (transform as RectTransform)!;
            ApplyClosedState();
        }


        /// <summary>
        /// 立即重置弹窗的显示状态与动画
        /// </summary>
        /// <remarks>会使正在播放的打开或关闭动画任务抛出 <see cref="OperationCanceledException"/></remarks>
        public void ResetState()
        {
            operationVersion++;
            activeSequence?.Kill();
            activeSequence = null;
            ApplyClosedState();
        }

        /// <summary>
        /// 播放弹窗打开动画
        /// </summary>
        /// <exception cref="OperationCanceledException">
        /// 动画被取消、被新操作取代或被重置
        /// </exception>
        /// <remarks>
        /// 建议在调用前手动启用 Canvas 组件
        /// </remarks>
        public Task ShowPopupCanvas(CancellationToken token = default)
        {
            return PlayAsync(1f, 1f, token);
        }

        /// <summary>
        /// 播放弹窗关闭动画
        /// </summary>
        /// <exception cref="OperationCanceledException">
        /// 动画被取消、被新操作取代或被重置
        /// </exception>
        /// <remarks>
        /// 可以通过返回值来在播放完毕后禁用 Canvas 组件
        /// </remarks>
        public Task HidePopupCanvas(CancellationToken token = default)
        {
            return PlayAsync(0f, closedScale, token);
        }

        private async Task PlayAsync(float targetAlpha, float targetScale, CancellationToken token)
        {
            int version = ++operationVersion;
            activeSequence?.Kill();
            activeSequence = null;

            token.ThrowIfCancellationRequested();

            Tween sequence = DOTween.Sequence()
                .Append(canvasGroup.DOFade(targetAlpha, tweenDuration))
                .Join(rectTransform.DOScale(targetScale, tweenDuration))
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .SetLink(gameObject);
            activeSequence = sequence;

            await AwaitTweenSafely(sequence, token);

            if (version != operationVersion)
            {
                throw new OperationCanceledException();
            }

            activeSequence = null;
        }

        private void ApplyClosedState()
        {
            canvasGroup.alpha = 0;
            rectTransform.localScale = new Vector3(closedScale, closedScale, closedScale);
        }


        /// <summary>
        /// 安全等待 Tween 完成
        /// </summary>
        /// <exception cref="OperationCanceledException">
        /// 动画被 CancellationToken 取消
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
            catch (Exception)
            {
                if (token.IsCancellationRequested)
                {
                    // 如果是由于 Token 取消导致的任何异常，一律转为 OperationCanceledException
                    throw new OperationCanceledException(token);
                }

                // 否则如果是其他真正的异常，则继续向上抛出
                throw;
            }

            token.ThrowIfCancellationRequested();
        }
    }
}
