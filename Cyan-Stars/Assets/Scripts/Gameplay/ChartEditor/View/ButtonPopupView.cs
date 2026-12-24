#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CyanStars.Graphics;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CyanStars.Gameplay.ChartEditor.View
{
    [RequireComponent(typeof(Canvas))]
    public class ButtonPopupView : MonoBehaviour
    {
        private enum PopupState
        {
            Closed,
            Opening,
            Open,
            Closing
        }

        private static ButtonPopupView instance = null!;

        [SerializeField]
        private Canvas canvas = null!;

        [SerializeField]
        private GameObject buttonPrefab = null!;

        [SerializeField]
        private Button closeCanvasButton = null!;

        [SerializeField]
        private TMP_Text titleText = null!;

        [SerializeField]
        private TMP_Text describeText = null!;

        [SerializeField]
        private GameObject buttonsFrame = null!;

        /// <summary>
        /// 弹窗开始打开时触发。
        /// </summary>
        /// <remarks>
        /// 订阅者应返回表示打开动画完成的任务，弹窗会等待所有订阅者完成。
        /// 无订阅者时弹窗立即完成打开。
        /// </remarks>
        public event Func<CancellationToken, Task>? Opening;

        /// <summary>
        /// 弹窗开始关闭时触发。
        /// </summary>
        /// <remarks>
        /// 订阅者应返回表示关闭动画完成的任务，弹窗会等待所有订阅者完成后再禁用画布并清理按钮。
        /// 无订阅者时弹窗立即关闭。
        /// </remarks>
        public event Func<CancellationToken, Task>? Closing;

        private PopupState state = PopupState.Closed;
        private CancellationTokenSource? cts;

        private void Awake()
        {
            instance = this;
            canvas.enabled = false;
            PopupVisibility.GetOrAdd(gameObject);
            closeCanvasButton
                .OnClickAsObservable()
                .Subscribe(_ => Close())
                .AddTo(this);
        }

        private void OnDestroy()
        {
            CancelPendingAnimation();

            if (instance == this)
                instance = null!;
        }

        public static void Show(string title, string describe, bool showCloseButton = false, Dictionary<string, Action?>? buttonCallBackMap = null)
        {
            if (instance.state is PopupState.Opening or PopupState.Open)
                throw new InvalidOperationException("已经有一个弹窗打开了，不允许再开一个");

            instance.state = PopupState.Opening;
            instance.titleText.text = title;
            instance.describeText.text = describe;
            instance.closeCanvasButton.gameObject.SetActive(showCloseButton);
            instance.ClearButtons();

            if (buttonCallBackMap != null)
            {
                foreach ((string key, Action? callback) in buttonCallBackMap)
                {
                    var go = Instantiate(instance.buttonPrefab, instance.buttonsFrame.transform);
                    var popupButton = go.GetComponent<PopupButton>();
                    popupButton.Text.text = key;
                    popupButton.Button
                        .OnClickAsObservable()
                        .Subscribe(_ =>
                            {
                                callback?.Invoke();
                                Close();
                            }
                        )
                        .AddTo(go);
                }
            }

            instance.canvas.enabled = true;
            instance.PlayOpenAsync();
        }

        /// <summary>
        /// 弹出一个只有确定按钮的提示弹窗。
        /// </summary>
        public static void ShowError(string title, string message)
        {
            Show(title, message, true, new Dictionary<string, Action?>
            {
                ["确定"] = null
            });
        }

        public static void Close()
        {
            if (instance.state == PopupState.Closed)
                throw new InvalidOperationException("弹窗已经关闭了，不能再次关闭");

            if (instance.state == PopupState.Closing)
                return;

            instance.state = PopupState.Closing;
            instance.PlayCloseAsync();
        }

        private async void PlayOpenAsync()
        {
            CancellationToken token = ResetCts();
            try
            {
                await InvokeHandlersAsync(Opening, token);
                state = PopupState.Open;
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async void PlayCloseAsync()
        {
            CancellationToken token = ResetCts();
            try
            {
                await InvokeHandlersAsync(Closing, token);
                SetClosed();
                state = PopupState.Closed;
            }
            catch (OperationCanceledException)
            {
            }
        }

        private static async Task InvokeHandlersAsync(Func<CancellationToken, Task>? handlers, CancellationToken token)
        {
            if (handlers is null)
                return;

            foreach (Delegate subscriber in handlers.GetInvocationList())
            {
                token.ThrowIfCancellationRequested();
                await ((Func<CancellationToken, Task>)subscriber)(token);
            }
        }

        private CancellationToken ResetCts()
        {
            CancelPendingAnimation();
            cts = new CancellationTokenSource();
            return cts.Token;
        }

        private void CancelPendingAnimation()
        {
            cts?.Cancel();
            cts?.Dispose();
            cts = null;
        }

        private void ClearButtons()
        {
            for (int i = buttonsFrame.transform.childCount - 1; i >= 0; i--)
                Destroy(buttonsFrame.transform.GetChild(i).gameObject);
        }

        private void SetClosed()
        {
            canvas.enabled = false;
            ClearButtons();
        }
    }
}
