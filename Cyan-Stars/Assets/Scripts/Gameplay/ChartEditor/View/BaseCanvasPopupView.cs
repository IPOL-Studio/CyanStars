#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using CyanStars.Framework;
using CyanStars.Gameplay.ChartEditor.Command;
using CyanStars.Gameplay.ChartEditor.ViewModel;
using CyanStars.Graphics;
using CyanStars.Utils;
using R3;
using UnityEngine;
using UnityEngine.UI;

namespace CyanStars.Gameplay.ChartEditor.View
{
    /// <summary>
    /// 制谱器弹窗 View 基类
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public abstract class BaseCanvasPopupView<TViewModel> : BaseView<TViewModel>
        where TViewModel : BaseViewModel
    {
        [SerializeField]
        private Button closeCanvasButton = null!;

        private Canvas canvas = null!;
        private CommandStack commandStack = null!;

        private PopupEffectController? effectController;
        private CancellationTokenSource? cts;
        private readonly ReactiveProperty<bool> CanvasVisibility = new(false);


        protected virtual void Awake()
        {
            canvas = GetComponent<Canvas>();
            TryGetComponent<PopupEffectController>(out effectController);
            PopupVisibility.GetOrAdd(gameObject);
        }

        protected virtual void OnDestroy()
        {
            if (CanvasVisibility.CurrentValue) // 如果销毁时弹窗出于打开状态，先发送关闭通知。之后如果改用对象池需要再次验证逻辑，目前无问题
                ViewModel.NotifyCanvasVisibilityChanged(false);

            CancelCts();
        }


        public override void Bind(TViewModel targetViewModel)
        {
            base.Bind(targetViewModel);

            commandStack = GameRoot.GetDataModule<ChartEditorDataModule>().CommandStack;

            CanvasVisibility
                .Skip(1) // 避免在 Bind 时误触发 CloseCanvas 加载音乐的副作用；MvvmBindManager 会主动在进入制谱器时显式加载。
                .Subscribe(visible =>
                {
                    if (visible)
                        _ = OpenCanvas();
                    else
                        _ = CloseCanvas();
                })
                .AddTo(this);
            CanvasVisibility
                .Skip(1) // 防止初始化时意外计数
                .Subscribe(visible => ViewModel.NotifyCanvasVisibilityChanged(visible))
                .AddTo(this);

            closeCanvasButton
                .OnClickAsObservable()
                .Subscribe(_ => SetCanvasVisibility(false))
                .AddTo(this);
        }

        public void SetCanvasVisibility(bool visible)
        {
            if (CanvasVisibility.CurrentValue == visible)
                return;

            commandStack.ExecuteCommand(
                () => CanvasVisibility.Value = visible,
                () => CanvasVisibility.Value = !visible,
                affectsSavedData: false
            );
        }


        protected virtual async Task OpenCanvas()
        {
            CancellationToken token = ResetCts();

            canvas.enabled = true;

            if (effectController == null)
                return;

            try
            {
                await effectController.ShowPopupCanvas(token);
            }
            catch (OperationCanceledException)
            {
                // 被新的操作或销毁取消，Pass
            }
        }

        protected virtual async Task CloseCanvas()
        {
            CancellationToken token = ResetCts();

            if (effectController != null)
            {
                try
                {
                    await effectController.HidePopupCanvas(token);
                }
                catch (OperationCanceledException)
                {
                    // 被新的操作或销毁取消，由新操作接管画布状态
                    return;
                }
            }

            canvas.enabled = false;
        }

        private CancellationToken ResetCts()
        {
            CancelCts();
            cts = new CancellationTokenSource();
            return cts.Token;
        }

        private void CancelCts()
        {
            cts?.Cancel();
            cts?.Dispose();
            cts = null;
        }
    }
}
