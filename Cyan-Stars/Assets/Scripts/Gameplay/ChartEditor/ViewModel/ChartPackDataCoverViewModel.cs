#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using CatAsset.Runtime;
using CyanStars.Framework;
using CyanStars.Framework.File;
using CyanStars.Framework.File.Staging;
using CyanStars.Gameplay.ChartEditor.Command;
using CyanStars.Gameplay.ChartEditor.Model;
using CyanStars.Gameplay.ChartEditor.View;
using R3;
using UnityEngine;

namespace CyanStars.Gameplay.ChartEditor.ViewModel
{
    public class ChartPackDataCoverViewModel : BaseViewModel
    {
        private const string CoverFileName = "Cover.png";

        /// <summary>
        /// 曲绘裁剪框的宽高比
        /// </summary>
        private const float CropAspectRatio = 4f;


        private CancellationTokenSource? coverLoadCts;

        /// <summary>
        /// 本 ViewModel 是否已经结束生命周期，用于丢弃退出后的异步加载结果
        /// </summary>
        private bool isDisposed;


        private readonly ReactiveProperty<AssetHandler<Sprite?>?> CoverSpriteHandler;
        public readonly ReadOnlyReactiveProperty<Sprite?> CoverSprite;


        public readonly ReadOnlyReactiveProperty<float> ImageFrameAspectRatio; // 小方框内底图宽高比

        public readonly ReadOnlyReactiveProperty<Vector2> CropLeftBottomPercentPos;
        public readonly ReadOnlyReactiveProperty<Vector2> CropRightTopPercentPos;


        public ChartPackDataCoverViewModel(ChartEditorModel model)
            : base(model)
        {
            // API 触发 --> FilePath 更新 & CoverSprite 卸载和异步加载 --> CoverFrame 可见性更新 --> ImageFrame 宽高比更新 --> 计算裁剪区域位置和大小 --> CoverRectTransform 位置更新 --> RectMask 边距更新

            CoverSpriteHandler = new ReactiveProperty<AssetHandler<Sprite?>?>().AddTo(base.Disposables);

            // 绑定曲绘路径、裁剪等 Model 属性
            // 由于可以撤销重做，故不足以根据路径变化事件来判断是否需要重置裁剪位置和高度。
            // 考虑到异步加载的问题，在导入新图时由 API 一并刷新图像、裁剪位置和高度。
            // 此处在初始化时仅一次性加载图像，不做绑定。
            ReadOnlyReactiveProperty<string?> filePath = Model.ChartPackData
                .Select(data => data.CoverFilePath.AsObservable())
                .Switch()
                .ToReadOnlyReactiveProperty()
                .AddTo(base.Disposables);
            if (!string.IsNullOrEmpty(filePath.CurrentValue))
                _ = ReplaceCoverSpriteAsync(filePath.CurrentValue);

            // 绑定图像、显示比例等 UI 显示相关属性
            CoverSprite = CoverSpriteHandler
                .Select(handler => handler?.Asset)
                .ToReadOnlyReactiveProperty()
                .AddTo(base.Disposables);
            ImageFrameAspectRatio = CoverSprite
                .Select(sprite =>
                    sprite != null && sprite.rect.height != 0
                        ? sprite.rect.width / sprite.rect.height
                        : 1.0f)
                .ToReadOnlyReactiveProperty()
                .AddTo(base.Disposables);

            // 绑定裁剪框 UI 相关属性
            CropLeftBottomPercentPos = Observable
                .CombineLatest(
                    CoverSprite,
                    Model.ChartPackData.CurrentValue.CropStartPositionPercent,
                    (sprite, startPercent) =>
                    {
                        if (sprite == null || startPercent == null)
                            return Vector2.zero;

                        return new Vector2(
                            Mathf.Clamp01(startPercent.Value.x),
                            Mathf.Clamp01(startPercent.Value.y)
                        );
                    }
                )
                .ToReadOnlyReactiveProperty()
                .AddTo(Disposables);
            CropRightTopPercentPos = Observable
                .CombineLatest(
                    CoverSprite,
                    Model.ChartPackData.CurrentValue.CropStartPositionPercent,
                    Model.ChartPackData.CurrentValue.CropHeightPercent,
                    (sprite, startPercent, heightPercent) =>
                    {
                        if (sprite == null || startPercent == null || heightPercent == null)
                            return Vector2.zero;

                        return new Vector2(
                            Mathf.Clamp01(startPercent.Value.x + heightPercent.Value * sprite.rect.height * CropAspectRatio / sprite.rect.width),
                            Mathf.Clamp01(startPercent.Value.y + heightPercent.Value)
                        );
                    }
                )
                .ToReadOnlyReactiveProperty()
                .AddTo(Disposables);
        }

        /// <summary>
        /// 按谱包里记录的相对路径换上曲绘
        /// </summary>
        /// <param name="coverRelativePath">谱包数据里的相对路径；传空字符串只卸载不加载</param>
        /// <returns>本次加载出来的图片；路径为空、加载失败时为 null</returns>
        private async Task<Sprite?> ReplaceCoverSpriteAsync(string coverRelativePath)
        {
            UnloadCoverSprite();

            if (string.IsNullOrEmpty(coverRelativePath))
                return null;

            // TODO: 当前依赖 CatAsset 取消后不恢复续体的行为；若该行为变化，需在 await 后补充取消检查
            var cts = new CancellationTokenSource();
            coverLoadCts = cts;

            try
            {
                string readablePath = Model.ResolveAssetReadablePath(coverRelativePath);
                AssetHandler<Sprite?> handler = await GameRoot.Asset.LoadAssetAsync<Sprite?>(readablePath, cts.Token);

                if (isDisposed)
                {
                    // 加载期间退出了制谱器，直接卸载，避免把结果写进已经销毁的 ViewModel
                    handler.Unload();
                    return null;
                }

                // 本次加载已经完成且没有被取消
                CoverSpriteHandler.Value = handler;
                return handler.Asset;
            }
            finally
            {
                // 加载被取消时续体不会恢复，coverLoadCts 已由取消方复位
                if (ReferenceEquals(coverLoadCts, cts))
                    coverLoadCts = null;

                cts.Dispose();
            }
        }

        /// <summary>
        /// 卸载当前正在显示的曲绘，并取消在途加载
        /// </summary>
        private void UnloadCoverSprite()
        {
            CancellationTokenSource? cts = coverLoadCts;
            coverLoadCts = null;
            cts?.Cancel();

            CoverSpriteHandler.CurrentValue?.Unload();
            CoverSpriteHandler.Value = null;
        }

        private void GetDefaultCoverCropData(Sprite sprite, out Vector2 startPosPercent, out float heightPercent)
        {
            float imageWidth = sprite.rect.width;
            float imageHeight = sprite.rect.height;

            if (imageWidth / imageHeight >= CropAspectRatio)
            {
                // 宽图，左右裁剪
                heightPercent = 1;
                startPosPercent = new Vector2((imageWidth - imageHeight * CropAspectRatio) / 2.0f / imageWidth, 0.0f);
            }
            else
            {
                // 高图，上下裁剪
                heightPercent = imageWidth / CropAspectRatio / imageHeight;
                startPosPercent = new Vector2(0.0f, (imageHeight - imageWidth / CropAspectRatio) / 2.0f / imageHeight);
            }
        }


        public void OpenCoverBrowser()
        {
            if (!GameRoot.File.TryOpenLoadFilePathBrowser(
                    SetCoverFile,
                    title: "打开曲绘",
                    filters: new[]
                    {
                        ChartEditorFileFilters.Sprite
                    }
                ))
            {
                ButtonPopupView.ShowError("无法导入曲绘", "无法打开文件选择对话框，请稍后重试。");
            }
        }

        /// <summary>
        /// 把玩家选中的曲绘导入为谱包的曲绘
        /// </summary>
        /// <param name="coverFilePath">选中文件的路径</param>
        /// <remarks>
        /// <para>曲绘文件名固定为 Assets/Cover.png：导入时把新句柄指到它，保存时覆盖旧文件</para>
        /// <para>旧曲绘若是本次会话导入的，会在命令里先解绑再让新句柄占用目标路径，撤销时再换回来</para>
        /// </remarks>
        private void SetCoverFile(string coverFilePath)
        {
            // 文件对话框的回调可能晚于编辑会话结束才到达
            if (Model.IsDisposed)
                return;

            if (!Model.TryImportAsset(coverFilePath, CoverFileName, out FileHandle? coverFileHandle, out string newTargetRelativePath))
            {
                ButtonPopupView.ShowError("无法导入曲绘", "无法读取选中的图片，或图片无法保存到谱包工作区，请检查日志。");
                return;
            }

            FileHandle newCoverHandle = coverFileHandle!;

            var oldTargetRelativePath = Model.ChartPackData.CurrentValue.CoverFilePath.CurrentValue ?? "";

            var oldTargetAbsolutePath = Model.GetAssetAbsolutePath(oldTargetRelativePath);
            var newTargetAbsolutePath = Model.GetAssetAbsolutePath(newTargetRelativePath);

            Vector2? oldCropStartPosPercent = Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value;
            float? oldCropHeightPercent = Model.ChartPackData.CurrentValue.CropHeightPercent.Value;

            // 旧曲绘的句柄在命令执行时解绑：重做时撤销可能已经把旧句柄换回来了
            FileHandle? oldAssetHandle = null;

            // TODO: 下列异步 lambda 在 await 之后抛出的异常无人接管，后续考虑改造成可等待的命令
            CommandStack.ExecuteCommand(
                async () =>
                {
                    oldAssetHandle = Model.DetachAssetHandle(oldTargetAbsolutePath);
                    Model.AddAssetHandle(newTargetAbsolutePath, newCoverHandle);

                    Model.ChartPackData.CurrentValue.CoverFilePath.Value = newTargetRelativePath;
                    Sprite? sprite = await ReplaceCoverSpriteAsync(newTargetRelativePath);

                    if (sprite == null)
                    {
                        Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value = null;
                        Model.ChartPackData.CurrentValue.CropHeightPercent.Value = null;
                    }
                    else
                    {
                        GetDefaultCoverCropData(sprite, out Vector2 newCropStartPos, out float newCropHeight);
                        Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value = newCropStartPos;
                        Model.ChartPackData.CurrentValue.CropHeightPercent.Value = newCropHeight;
                    }
                },
                async () =>
                {
                    Model.DetachAssetHandle(newTargetAbsolutePath);

                    if (oldAssetHandle != null)
                        Model.ReattachAssetHandle(oldTargetAbsolutePath, oldAssetHandle);

                    Model.ChartPackData.CurrentValue.CoverFilePath.Value = oldTargetRelativePath;
                    await ReplaceCoverSpriteAsync(oldTargetRelativePath);

                    Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value = oldCropStartPosPercent;
                    Model.ChartPackData.CurrentValue.CropHeightPercent.Value = oldCropHeightPercent;
                }
            );
        }

        /// <summary>
        /// 记录拖拽开始时的裁剪数据，拖拽结束后传给 <see cref="CommitCropDrag"/>
        /// </summary>
        public CropDragSnapshot BeginCropDrag()
        {
            return new CropDragSnapshot(
                Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value,
                Model.ChartPackData.CurrentValue.CropHeightPercent.Value
            );
        }

        /// <summary>
        /// 拖拽结束：用开始时的快照与当前值生成一条可撤销的命令
        /// </summary>
        /// <param name="snapshot">拖拽开始时由 <see cref="BeginCropDrag"/> 取得的快照</param>
        public void CommitCropDrag(CropDragSnapshot snapshot)
        {
            Vector2? newCropStartPos = Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value;
            float? newCropHeight = Model.ChartPackData.CurrentValue.CropHeightPercent.Value;

            if (newCropStartPos == snapshot.StartPosPercent && newCropHeight == snapshot.HeightPercent)
                return;

            CommandStack.ExecuteCommand(
                () =>
                {
                    Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value = newCropStartPos;
                    Model.ChartPackData.CurrentValue.CropHeightPercent.Value = newCropHeight;
                },
                () =>
                {
                    Model.ChartPackData.CurrentValue.CropStartPositionPercent.Value = snapshot.StartPosPercent;
                    Model.ChartPackData.CurrentValue.CropHeightPercent.Value = snapshot.HeightPercent;
                }
            );
        }

        public void OnHandlerDragging(CoverCropHandlerType handlerType, Vector2 percentPos)
        {
            if (CoverSprite.CurrentValue == null)
                throw new InvalidOperationException("不允许在未加载曲绘时设置裁剪框位置");

            // 限制坐标在 0~1 之间
            percentPos.x = Mathf.Clamp01(percentPos.x);
            percentPos.y = Mathf.Clamp01(percentPos.y);

            Vector2 coverPixelSize = new Vector2(
                CoverSprite.CurrentValue.rect.width,
                CoverSprite.CurrentValue.rect.height
            );

            // 计算鼠标在原图上的像素坐标
            Vector2 mousePixelPos = new Vector2(percentPos.x * coverPixelSize.x, percentPos.y * coverPixelSize.y);

            // 将百分比坐标转为像素坐标
            var cropData = Model.ChartPackData.CurrentValue;
            Vector2 currentStartPercent = cropData.CropStartPositionPercent.CurrentValue ?? Vector2.zero;
            float currentHeightPercent = cropData.CropHeightPercent.CurrentValue ?? 0.0f;

            // 获取当前的状态作为基础（主要用于确定不动点）
            float currentStartX = currentStartPercent.x * coverPixelSize.x;
            float currentStartY = currentStartPercent.y * coverPixelSize.y;
            float currentHeight = currentHeightPercent * coverPixelSize.y;
            float currentWidth = currentHeight * CropAspectRatio;

            Vector2 newCropStartPixel;
            float newCropHeightPixel;


            // 自动计算 percentPosX，校验并调整裁剪区域，确保不会超出曲绘范围；然后更新 Model 中的裁剪数据
            // 1. 确定对角点（不动点）
            // 2. 计算鼠标到对角点的距离
            // 3. 根据 4:1 比例，计算需要的 Height
            //    为了让裁剪框跟随鼠标，取 Max(dy, dx / 4)。即：如果鼠标拉得很宽，就由宽度决定高度；如果拉得很高，就由高度决定
            // 4. 计算边界限制，防止超出图片
            switch (handlerType)
            {
                case CoverCropHandlerType.LeftTop:
                {
                    Vector2 pivot = new Vector2(currentStartX + currentWidth, currentStartY);

                    float dx = Mathf.Max(0, pivot.x - mousePixelPos.x);
                    float dy = Mathf.Max(0, mousePixelPos.y - pivot.y);

                    float maxH = Mathf.Min(pivot.x / CropAspectRatio, coverPixelSize.y - pivot.y);

                    newCropHeightPixel = Mathf.Clamp(Mathf.Max(dx / CropAspectRatio, dy), 0, maxH);
                    newCropStartPixel = new Vector2(pivot.x - newCropHeightPixel * CropAspectRatio, pivot.y);
                    break;
                }
                case CoverCropHandlerType.LeftBottom:
                {
                    Vector2 pivot = new Vector2(currentStartX + currentWidth, currentStartY + currentHeight);

                    float dx = Mathf.Max(0, pivot.x - mousePixelPos.x);
                    float dy = Mathf.Max(0, pivot.y - mousePixelPos.y);

                    float maxH = Mathf.Min(pivot.x / CropAspectRatio, pivot.y);

                    newCropHeightPixel = Mathf.Clamp(Mathf.Max(dx / CropAspectRatio, dy), 0, maxH);
                    newCropStartPixel = new Vector2(pivot.x - newCropHeightPixel * CropAspectRatio, pivot.y - newCropHeightPixel);
                    break;
                }
                case CoverCropHandlerType.RightTop:
                {
                    Vector2 pivot = new Vector2(currentStartX, currentStartY);

                    float dx = Mathf.Max(0, mousePixelPos.x - pivot.x);
                    float dy = Mathf.Max(0, mousePixelPos.y - pivot.y);

                    float maxH = Mathf.Min((coverPixelSize.x - pivot.x) / CropAspectRatio, coverPixelSize.y - pivot.y);

                    newCropHeightPixel = Mathf.Clamp(Mathf.Max(dx / CropAspectRatio, dy), 0, maxH);
                    newCropStartPixel = pivot;
                    break;
                }
                case CoverCropHandlerType.RightBottom:
                {
                    Vector2 pivot = new Vector2(currentStartX, currentStartY + currentHeight);

                    float dx = Mathf.Max(0, mousePixelPos.x - pivot.x);
                    float dy = Mathf.Max(0, pivot.y - mousePixelPos.y);

                    float maxH = Mathf.Min((coverPixelSize.x - pivot.x) / CropAspectRatio, pivot.y);

                    newCropHeightPixel = Mathf.Clamp(Mathf.Max(dx / CropAspectRatio, dy), 0, maxH);
                    newCropStartPixel = new Vector2(pivot.x, pivot.y - newCropHeightPixel);
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(handlerType), handlerType, null);
            }

            // 将计算出的像素结果重新转回百分比形式
            Vector2 newCropStartPercent = new Vector2(newCropStartPixel.x / coverPixelSize.x, newCropStartPixel.y / coverPixelSize.y);
            float newCropHeightPercent = newCropHeightPixel / coverPixelSize.y;

            // 实时更新 Model 数据以实现实时预览，不生成命令
            bool changed = cropData.CropStartPositionPercent.Value != newCropStartPercent ||
                cropData.CropHeightPercent.Value != newCropHeightPercent;
            cropData.CropStartPositionPercent.Value = newCropStartPercent;
            cropData.CropHeightPercent.Value = newCropHeightPercent;

            // 拖拽预览绕过命令栈直接写 Model，手动标记脏状态
            if (changed)
                CommandStack.MarkDirty();
        }

        /// <summary>
        /// 移动整个裁剪框
        /// </summary>
        /// <param name="deltaRatio">X/Y 轴的移动量（相对于图片尺寸的百分比）</param>
        public void OnFrameDragging(Vector2 deltaRatio)
        {
            if (CoverSprite.CurrentValue == null)
                return;

            var sprite = CoverSprite.CurrentValue;
            float imgW = sprite.rect.width;
            float imgH = sprite.rect.height;

            // 获取当前 Model 数据
            var cropData = Model.ChartPackData.CurrentValue;
            Vector2 currentStartPercent = cropData.CropStartPositionPercent.CurrentValue ?? Vector2.zero;
            float currentHeightPercent = cropData.CropHeightPercent.CurrentValue ?? 0f;

            // 将比例转为像素
            Vector2 currentStartPixel = new Vector2(currentStartPercent.x * imgW, currentStartPercent.y * imgH);
            float currentHeightPixel = currentHeightPercent * imgH;
            float currentWidthPixel = currentHeightPixel * CropAspectRatio;

            // 计算像素偏移
            Vector2 deltaPixel = new Vector2(deltaRatio.x * imgW, deltaRatio.y * imgH);
            Vector2 targetPixelPos = currentStartPixel + deltaPixel;

            // 限制范围，确保裁剪框不超出图片边界
            float maxX = imgW - currentWidthPixel;
            float maxY = imgH - currentHeightPixel;
            targetPixelPos.x = Mathf.Clamp(targetPixelPos.x, 0f, maxX);
            targetPixelPos.y = Mathf.Clamp(targetPixelPos.y, 0f, maxY);

            if (targetPixelPos != currentStartPixel)
            {
                Vector2 targetPercentPos = new Vector2(targetPixelPos.x / imgW, targetPixelPos.y / imgH);
                cropData.CropStartPositionPercent.Value = targetPercentPos;

                // 拖拽预览绕过命令栈直接写 Model，手动标记脏状态
                CommandStack.MarkDirty();
            }
        }

        public override void Dispose()
        {
            isDisposed = true;

            // 取消在途加载并卸载当前曲绘：被取消的加载不会恢复执行，因而不会再碰已经销毁的 VM
            UnloadCoverSprite();
            base.Dispose();
        }


        /// <summary>
        /// 一次裁剪拖拽开始时的快照，拖拽结束后用它生成撤销命令
        /// </summary>
        public readonly struct CropDragSnapshot
        {
            public readonly Vector2? StartPosPercent;
            public readonly float? HeightPercent;

            public CropDragSnapshot(Vector2? startPosPercent, float? heightPercent)
            {
                StartPosPercent = startPosPercent;
                HeightPercent = heightPercent;
            }
        }
    }

    public enum CoverCropHandlerType
    {
        LeftTop,
        LeftBottom,
        RightTop,
        RightBottom
    }
}
