#nullable enable

using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace CyanStars.Graphics
{
    /// <summary>
    /// 在最后一个相机完成渲染后，对相机输出执行双重模糊（Dual Kawase Blur）。
    /// </summary>
    /// <remarks>
    /// 模糊强度跟随 <see cref="ScreenBlur.Strength"/>，没有弹窗显示时跳过整个渲染通道；
    /// 通道位于 Overlay UI 之前，因此 Overlay 弹窗不会被模糊。
    /// </remarks>
    public class ScreenBlurRendererFeature : ScriptableRendererFeature
    {
        [Serializable]
        public class Settings
        {
            public RenderPassEvent RenderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            public Material? Material;

            /// <summary>
            /// 弹窗完全显示时的模糊半径，单位为全分辨率像素。
            /// </summary>
            [Min(0f)]
            public float MaxBlurRadius = 10f;
        }

        [SerializeField]
        private Settings settings = new();

        private ScreenBlurPass blurPass = null!;

        public override void Create()
        {
            blurPass = new ScreenBlurPass(name);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!ScreenBlur.IsActive)
                return;

            if (!renderingData.cameraData.resolveFinalTarget)
                return;

            CameraType cameraType = renderingData.cameraData.cameraType;
            if (cameraType != CameraType.Game && cameraType != CameraType.VR)
                return;

            Material? material = settings.Material;
            if (material == null)
                throw new InvalidOperationException($"{name} 未配置模糊材质，无法执行屏幕模糊");

            blurPass.Setup(material, settings.MaxBlurRadius);
            blurPass.renderPassEvent = settings.RenderPassEvent;
            renderer.EnqueuePass(blurPass);
        }

        private sealed class ScreenBlurPass : ScriptableRenderPass
        {
            private const int MaxLevels = 2;
            private const float MaxKernelScale = 2f;

            private static readonly string[] DownsampleNames =
            {
                "_ScreenBlurDownsample0",
                "_ScreenBlurDownsample1"
            };

            private static readonly string[] UpsampleNames =
            {
                "_ScreenBlurUpsample0",
                "_ScreenBlurUpsample1"
            };

            private static readonly int BlitTextureId = Shader.PropertyToID("_BlitTexture");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int TexelSizeId = Shader.PropertyToID("_ScreenBlurTexelSize");
            private static readonly int RadiusId = Shader.PropertyToID("_ScreenBlurRadius");

            private static readonly MaterialPropertyBlock PropertyBlock = new();

            private readonly Vector2Int[] levelSizes = new Vector2Int[MaxLevels];
            private readonly TextureHandle[] downsamples = new TextureHandle[MaxLevels];

            private Material material = null!;
            private float maxBlurRadius;

            public ScreenBlurPass(string passName)
            {
                profilingSampler = new ProfilingSampler(passName);
                requiresIntermediateTexture = true;
            }

            public void Setup(Material blurMaterial, float radius)
            {
                material = blurMaterial;
                maxBlurRadius = Mathf.Max(0f, radius);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                float strength = ScreenBlur.Strength;
                if (strength <= 0f)
                    return;

                float radius = strength * maxBlurRadius;
                if (radius <= 0f)
                    return;

                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                if (!cameraData.resolveFinalTarget)
                    return;

                Debug.Assert(resourceData.cameraColor.IsValid());
                if (resourceData.isActiveTargetBackBuffer)
                    throw new InvalidOperationException("屏幕模糊需要中间颜色缓冲，但当前渲染目标为 BackBuffer");

                TextureHandle source = resourceData.activeColorTexture;
                var targetDesc = renderGraph.GetTextureDesc(source);

                var outputDesc = targetDesc;
                outputDesc.name = "_ScreenBlurOutput";
                outputDesc.filterMode = FilterMode.Bilinear;
                outputDesc.wrapMode = TextureWrapMode.Clamp;
                outputDesc.msaaSamples = MSAASamples.None;
                outputDesc.useMipMap = false;
                outputDesc.autoGenerateMips = false;
                outputDesc.clearBuffer = false;
                outputDesc.discardBuffer = false;
                TextureHandle output = renderGraph.CreateTexture(outputDesc);

                RecordBlurChain(renderGraph, source, output, targetDesc, radius);

                resourceData.cameraColor = output;
            }

            private void RecordBlurChain(
                RenderGraph renderGraph,
                TextureHandle source,
                TextureHandle destination,
                TextureDesc targetDesc,
                float radius)
            {
                int width = Mathf.Max(1, targetDesc.width);
                int height = Mathf.Max(1, targetDesc.height);

                int maxAvailableLevels = 0;
                int sampleWidth = width;
                int sampleHeight = height;
                while (maxAvailableLevels < MaxLevels && (sampleWidth > 1 || sampleHeight > 1))
                {
                    sampleWidth = Mathf.Max(1, sampleWidth / 2);
                    sampleHeight = Mathf.Max(1, sampleHeight / 2);
                    maxAvailableLevels++;
                }

                // 按目标半径选择金字塔层数，并反算采样偏移；层数切换时有效半径保持连续。
                int levels = Mathf.Clamp(
                    Mathf.CeilToInt(Mathf.Log(radius / 1.5f, 2f)),
                    1,
                    Mathf.Max(1, maxAvailableLevels)
                );
                float kernelScale = Mathf.Clamp(radius / (1 << levels) - 0.5f, 0.25f, MaxKernelScale);

                int currentWidth = width;
                int currentHeight = height;
                for (int i = 0; i < levels; i++)
                {
                    currentWidth = Mathf.Max(1, currentWidth / 2);
                    currentHeight = Mathf.Max(1, currentHeight / 2);
                    levelSizes[i] = new Vector2Int(currentWidth, currentHeight);
                    downsamples[i] = renderGraph.CreateTexture(
                        CreateBlurDesc(targetDesc, currentWidth, currentHeight, DownsampleNames[i]));
                }

                TextureHandle lastDown = source;
                Vector4 sourceTexelSize = new Vector4(1f / width, 1f / height, width, height);
                for (int i = 0; i < levels; i++)
                {
                    AddBlurPass(renderGraph, "Screen Blur Downsample", lastDown, downsamples[i], 0,
                        sourceTexelSize, kernelScale);
                    lastDown = downsamples[i];
                    sourceTexelSize = GetTexelSize(levelSizes[i]);
                }

                TextureHandle lastUp = lastDown;
                for (int i = levels - 2; i >= 0; i--)
                {
                    TextureHandle upsample = renderGraph.CreateTexture(
                        CreateBlurDesc(targetDesc, levelSizes[i].x, levelSizes[i].y, UpsampleNames[i]));
                    AddBlurPass(renderGraph, "Screen Blur Upsample", lastUp, upsample, 1,
                        sourceTexelSize, kernelScale);
                    lastUp = upsample;
                    sourceTexelSize = GetTexelSize(levelSizes[i]);
                }

                AddBlurPass(renderGraph, "Screen Blur Upsample", lastUp, destination, 1,
                    sourceTexelSize, kernelScale);
            }

            private static TextureDesc CreateBlurDesc(TextureDesc source, int width, int height, string name)
            {
                var desc = source;
                desc.name = name;
                desc.width = width;
                desc.height = height;
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.msaaSamples = MSAASamples.None;
                desc.useMipMap = false;
                desc.autoGenerateMips = false;
                desc.clearBuffer = false;
                desc.discardBuffer = true;
                return desc;
            }

            private static Vector4 GetTexelSize(Vector2Int size)
            {
                return new Vector4(1f / size.x, 1f / size.y, size.x, size.y);
            }

            private void AddBlurPass(
                RenderGraph renderGraph,
                string passName,
                TextureHandle source,
                TextureHandle destination,
                int shaderPass,
                Vector4 texelSize,
                float radius)
            {
                using (var builder = renderGraph.AddRasterRenderPass<PassData>(passName, out var passData, profilingSampler))
                {
                    passData.material = material;
                    passData.source = source;
                    passData.shaderPass = shaderPass;
                    passData.texelSize = texelSize;
                    passData.radius = radius;

                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc((PassData data, RasterGraphContext context) => ExecutePass(context.cmd, data));
                }
            }

            private static void ExecutePass(RasterCommandBuffer cmd, PassData data)
            {
                PropertyBlock.Clear();
                PropertyBlock.SetTexture(BlitTextureId, (Texture)data.source);
                PropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                PropertyBlock.SetVector(TexelSizeId, data.texelSize);
                PropertyBlock.SetFloat(RadiusId, data.radius);

                cmd.DrawProcedural(Matrix4x4.identity, data.material, data.shaderPass, MeshTopology.Triangles, 3, 1, PropertyBlock);
            }

            private sealed class PassData
            {
                public Material material = null!;
                public TextureHandle source;
                public int shaderPass;
                public Vector4 texelSize;
                public float radius;
            }
        }
    }
}
