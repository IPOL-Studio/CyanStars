#nullable enable

using System;
using System.Collections.Generic;
using CatAsset.Runtime;
using CyanStars.Chart;
using CyanStars.Chart.IO;
using CyanStars.Framework;
using CyanStars.Framework.FSM;
using Gameplay.ChartEditor;
using UnityEngine.SceneManagement;

namespace CyanStars.Gameplay.ChartEditor.Procedure
{
    [ProcedureState]
    public class ChartEditorProcedure : BaseState
    {
        private const string ScenePath = "Assets/BundleRes/Scenes/ChartEditor.unity";
        private const string SceneRootName = "SceneRoot";

        private SceneHandler chartEditorSceneHandler = null!;


        public override async void OnEnter()
        {
            // 关闭主相机避免重复渲染
            GameRoot.MainCamera.gameObject.SetActive(false);

            // 打开场景并检查制谱器 SceneRoot 状态
            chartEditorSceneHandler = await GameRoot.Asset.LoadSceneAsync(ScenePath);
            Scene chartEditorScene = chartEditorSceneHandler.Scene;
            SceneManager.SetActiveScene(chartEditorScene);

            ChartEditorSceneRoot? sceneRoot = null;
            int foundCount = 0;
            foreach (var rootGameObject in chartEditorScene.GetRootGameObjects())
            {
                if (rootGameObject.name != SceneRootName)
                {
                    continue;
                }

                sceneRoot = rootGameObject.GetComponent<ChartEditorSceneRoot>();
                if (sceneRoot == null)
                {
                    throw new ArgumentNullException(nameof(sceneRoot), "在制谱器中找到了 SceneRoot，但未挂载 ChartEditorSceneRoot 类，请检查！");
                }

                foundCount++;
            }

            if (foundCount != 1)
            {
                throw new Exception("未找到制谱器 SceneRoot 或找到了多个！");
            }

            // 更新制谱器 DataModule 相关数据
            ChartEditorDataModule chartEditorDataModule = GameRoot.GetDataModule<ChartEditorDataModule>();
            chartEditorDataModule.OnEnterChartEditorProcedure(ChartEditorSceneRoot.CommandStack);

            // 预热资源
            sceneRoot!.gameObject.SetActive(false);

            var chartModule = GameRoot.GetDataModule<ChartModule>();

            int chartMetadataIndex = chartModule.SelectedChartIndex
                ?? throw new InvalidOperationException("进入制谱器时未选中谱面");

            // 从磁盘重新加载一份独立副本，避免制谱器修改 ChartModule 内存中的数据
            string sourceChartPackPath = chartModule.SelectedRuntimeChartPack.SourcePath;
            ChartPackLoadResult loadResult = await ChartModule.LoadChartPackCopyAsync(sourceChartPackPath);
            RuntimeChartPack chartPack = loadResult.ChartPack
                ?? throw new InvalidOperationException($"进入制谱器时无法加载谱包：{sourceChartPackPath}");
            ChartData chartData = await ChartDataLoader.LoadAsync(chartPack, chartMetadataIndex)
                ?? throw new InvalidOperationException("进入制谱器时无法加载谱面数据");

            List<string> assetsToInit = ChartEditorAssetHelper.AllPaths;
            await GameRoot.Asset.BatchLoadAssetAsync(assetsToInit).BindTo(sceneRoot.gameObject);

            sceneRoot.gameObject.SetActive(true);

            // 初始化场景
            sceneRoot.InitSceneRoot(chartPack, chartMetadataIndex, chartData);
        }

        public override void OnUpdate(float deltaTime)
        {
        }

        public override void OnExit()
        {
            // 恢复主相机
            GameRoot.MainCamera.gameObject.SetActive(true);

            ChartEditorDataModule chartEditorDataModule = GameRoot.GetDataModule<ChartEditorDataModule>();
            chartEditorDataModule.OnExitChartEditorProcedure();
            GameRoot.Asset.UnloadScene(chartEditorSceneHandler);
        }
    }
}
