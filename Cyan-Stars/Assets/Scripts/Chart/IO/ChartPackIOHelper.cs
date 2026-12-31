#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CyanStars.Framework;
using CyanStars.Framework.Asset;
using CyanStars.Framework.File;
using CyanStars.Framework.File.AppPaths;
using CyanStars.Gameplay.MusicGame;
using CyanStars.Utils;
using UnityEngine;

namespace CyanStars.Chart.IO
{
    /// <summary>
    /// 谱包读写器 — 负责谱包的批量/增量加载
    /// </summary>
    public static class ChartPackIOHelper
    {

        #region 常量与配置

        /// <summary>
        /// 谱包索引文件的文件名
        /// </summary>
        public const string ChartPackFileName = "ChartPack.json";

        /// <summary>
        /// 谱包内存放曲绘、音频等资源文件的文件夹名
        /// </summary>
        public const string ChartPackAssetsFolder = "Assets";

        /// <summary>
        /// 内置谱包 SO 文件路径
        /// </summary>
        private const string InternalChartPackSOPath =
            "Assets/BundleRes/ScriptObjects/InternalMap/InternalMapList.asset";

        private static string PlayerChartPacksRootFolderPath =>
            FileManager.GetAppPath(AppPathKind.PlayerChartPacks);

        private static AssetManager AssetManager => GameRoot.Asset;
        private static FileManager FileManager => GameRoot.File;

        #endregion

        #region API

        /// <summary>
        /// 从磁盘加载全部谱包，包括内置和玩家谱包，并返回加载的谱包
        /// </summary>
        /// <returns>每张谱包的加载结果，成功与失败项均包含在内</returns>
        /// <remarks>内置谱包按 SO 顺序排列在玩家谱包之前</remarks>
        public static async Task<List<ChartPackLoadResult>> LoadAllChartPacksAsync()
        {
            // 避免反复 get
            string playerChartPacksRootFolderPath = PlayerChartPacksRootFolderPath;

            Task<List<string>> loadInternalPathsTask = LoadInternalChartPackSOAsync();
            List<string> playerPaths = ScanPlayerChartPackPaths(playerChartPacksRootFolderPath);
            Task<List<ChartPackLoadResult>> playerResultsTask = LoadChartPacksAsync(playerPaths, isInternal: false);

            List<string> internalPaths = await loadInternalPathsTask;
            Task<List<ChartPackLoadResult>> internalResultsTask = LoadChartPacksAsync(internalPaths, isInternal: true);

            List<ChartPackLoadResult> internalResults = await internalResultsTask;
            List<ChartPackLoadResult> playerResults = await playerResultsTask;

            var results = new List<ChartPackLoadResult>(internalResults.Count + playerResults.Count);
            results.AddRange(internalResults);
            results.AddRange(playerResults);
            return results;
        }

        /// <summary>
        /// 从磁盘加载一张谱包（视为玩家谱包）
        /// </summary>
        /// <param name="chartPackFilePath">谱包索引文件的绝对路径</param>
        /// <returns>加载结果</returns>
        public static async Task<ChartPackLoadResult> LoadChartPackAsync(string chartPackFilePath)
        {
            ChartPackLoadResult result = await LoadChartPackAsync(chartPackFilePath, isInternal: false);

            if (result.ChartPack != null)
                Debug.Log($"已增量加载谱包 {chartPackFilePath}");

            return result;
        }

        #endregion

        #region 扫描、加载与校验

        /// <summary>
        /// 加载内置谱包的 SO 文件
        /// </summary>
        /// <returns>内置谱包路径列表（从 Unity Assets/ 开始）</returns>
        private static async Task<List<string>> LoadInternalChartPackSOAsync()
        {
            using var listHandler =
                await AssetManager.LoadAssetAsync<InternalChartPackListSO>(InternalChartPackSOPath);

            if (!listHandler.IsSuccess || listHandler.Asset == null)
                throw new InvalidOperationException($"加载内置谱 SO 失败：{InternalChartPackSOPath}（{listHandler.Error}）");

            return new List<string>(listHandler.Asset.ChartPackFilePaths);
        }

        /// <summary>
        /// 扫描玩家谱包根目录下的第一层目录，并验证是否携带了谱包元数据文件
        /// </summary>
        /// <param name="rootFolderPath">要扫描的玩家谱包根目录</param>
        /// <returns>谱包索引文件绝对路径的列表</returns>
        private static List<string> ScanPlayerChartPackPaths(string rootFolderPath)
        {
            var packs = new List<string>();
            if (!Directory.Exists(rootFolderPath))
            {
                Debug.LogWarning($"要扫描的谱包根目录不存在：{rootFolderPath}");
                return packs;
            }

            foreach (string packFolderPath in Directory.EnumerateDirectories(rootFolderPath))
            {
                string chartPackFilePath = PathUtil.Combine(packFolderPath, ChartPackFileName);
                if (!FileManager.IsFileExists(chartPackFilePath))
                {
                    Debug.LogWarning($"谱包文件夹 {packFolderPath} 中不存在 {ChartPackFileName}，已跳过。");
                    continue;
                }

                packs.Add(chartPackFilePath);
            }

            return packs;
        }

        /// <summary>
        /// 并发加载并校验一组谱包
        /// </summary>
        private static async Task<List<ChartPackLoadResult>> LoadChartPacksAsync(
            IReadOnlyList<string> chartPackFilePaths,
            bool isInternal
        )
        {
            var tasks = new Task<ChartPackLoadResult>[chartPackFilePaths.Count];
            for (int i = 0; i < tasks.Length; i++)
                tasks[i] = LoadChartPackAsync(chartPackFilePaths[i], isInternal);

            ChartPackLoadResult[] results = await Task.WhenAll(tasks);
            return new List<ChartPackLoadResult>(results);
        }

        /// <summary>
        /// 加载并校验单个谱包
        /// </summary>
        private static async Task<ChartPackLoadResult> LoadChartPackAsync(
            string chartPackFilePath,
            bool isInternal
        )
        {
            using var handler = await AssetManager.LoadAssetAsync<ChartPackData>(chartPackFilePath);
            return CreateChartPackLoadResult(chartPackFilePath, handler.Asset, isInternal);
        }

        /// <summary>
        /// 校验加载出的谱包数据并创建加载结果
        /// </summary>
        /// <param name="chartPackMetaFilePath">谱包索引文件的绝对路径</param>
        /// <param name="chartPackData">加载出的谱包数据；加载失败时为 null</param>
        /// <param name="isInternal">是否为内置谱包</param>
        /// <returns>加载结果；校验不通过时仍保留谱包数据，但有效性不做保证</returns>
        private static ChartPackLoadResult CreateChartPackLoadResult(
            string chartPackMetaFilePath,
            ChartPackData? chartPackData,
            bool isInternal
        )
        {
            if (chartPackData == null)
            {
                Debug.LogError($"无法将 {chartPackMetaFilePath} 转换为 {nameof(ChartPackData)}，相关谱包无法加载！");
                return new ChartPackLoadResult(chartPackMetaFilePath, ChartPackLoadIssue.LoadOrConvertFailed, null);
            }

            string workspacePath = GetWorkspacePath(chartPackMetaFilePath);
            if (string.IsNullOrEmpty(workspacePath))
            {
                Debug.LogError($"谱包路径为空：{chartPackData.Title}，相关谱包无法加载！");
                return new ChartPackLoadResult(chartPackMetaFilePath, ChartPackLoadIssue.LoadOrConvertFailed, null);
            }

            ChartPackLoadIssue? issue = isInternal ? ValidateInternalChartPack(chartPackData) : null;

            return new ChartPackLoadResult(
                chartPackMetaFilePath,
                issue,
                new RuntimeChartPack(chartPackData, isInternal, workspacePath, chartPackMetaFilePath));
        }

        /// <summary>
        /// 校验内置谱包的谱面数量与难度顺序
        /// </summary>
        private static ChartPackLoadIssue? ValidateInternalChartPack(ChartPackData chartPackData)
        {
            if (chartPackData.ChartMetaDatas.Count != 4)
            {
                Debug.LogWarning($"内置谱包的谱面数量不正确：{chartPackData.Title}，当前已允许加载，正式发布时应当修复");
                return ChartPackLoadIssue.InternalChartPackChartCountIncorrect;
            }
            if (chartPackData.ChartMetaDatas[0].Difficulty != ChartDifficulty.KuiXing ||
                chartPackData.ChartMetaDatas[1].Difficulty != ChartDifficulty.QiMing ||
                chartPackData.ChartMetaDatas[2].Difficulty != ChartDifficulty.TianShu ||
                chartPackData.ChartMetaDatas[3].Difficulty != ChartDifficulty.WuYin)
            {
                Debug.LogWarning($"内置谱包的难度顺序不正确：{chartPackData.Title}，当前已允许加载，正式发布时应当修复");
                return ChartPackLoadIssue.InternalChartPackChartOrderIncorrect;
            }
            return null;
        }

        #endregion

        private static string GetWorkspacePath(string chartPackMetaFilePath)
        {
            return Path.GetDirectoryName(PathUtil.Normalize(chartPackMetaFilePath)) ?? string.Empty;
        }

    }

}
