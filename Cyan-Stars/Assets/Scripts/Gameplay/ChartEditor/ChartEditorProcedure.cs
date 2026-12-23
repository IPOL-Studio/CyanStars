#nullable enable

using System;
using System.Collections.Generic;
using CatAsset.Runtime;
using CyanStars.Chart;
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
            if (chartModule.SelectedChartPackIndex != null && chartModule.SelectedChartIndex != null)
                await chartModule.LoadSelectedChartDataAsync();

            List<string> assetsToInit = ChartEditorAssetHelper.AllPaths;
            await GameRoot.Asset.BatchLoadAssetAsync(assetsToInit).BindTo(sceneRoot.gameObject);

            sceneRoot.gameObject.SetActive(true);

            // 初始化场景
            sceneRoot.InitSceneRoot();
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
