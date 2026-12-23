#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CyanStars.Framework;
using CyanStars.Framework.Asset;
using CyanStars.Framework.File;
using CyanStars.Framework.File.AppPaths;
using CyanStars.Framework.File.Serialization;
using CyanStars.Gameplay.MusicGame;
using CyanStars.Utils;
using UnityEngine;

namespace CyanStars.Chart.IO
{
    /// <summary>
    /// 谱包读写器 — 负责谱包的批量/增量加载和顺序文件读写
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

        /// <summary>
        /// 玩家谱包排序文件相对路径（相对于应用数据路径）
        /// </summary>
        private const string OrderFileRelativePath = "Data/PlayerChartPackOrder.json";

        private static string OrderFilePath =>
            PathUtil.Combine(GameRoot.File.Environment.PersistentDataRoot, OrderFileRelativePath);

        private static string PlayerChartPacksRootFolderPath =>
            FileManager.GetAppPath(AppPathKind.PlayerChartPacks);

        private static AssetManager AssetManager => GameRoot.Asset;
        private static FileManager FileManager => GameRoot.File;

        #endregion

        #region API

        /// <summary>
        /// 从磁盘加载全部谱包，包括内置和玩家谱包，并返回加载的谱包
        /// </summary>
        /// <returns>按展示顺序排列的每张谱包的结果，成功与失败项均包含在内</returns>
        /// <remarks>内置谱包按 SO 顺序排在最前，玩家谱包按顺序文件记录的顺序排列</remarks>
        public static async Task<List<ChartPackLoadResult>> LoadAndSortAllChartPacksAsync()
        {
            // 避免反复 get
            string playerChartPacksRootFolderPath = PlayerChartPacksRootFolderPath;
            string orderFilePath = OrderFilePath;

            Task<List<string>> loadInternalPathsTask = LoadInternalChartPackSOAsync();
            List<string> playerPaths = ScanPlayerChartPackPaths(playerChartPacksRootFolderPath);
            Task<List<ChartPackLoadResult>> playerResultsTask = LoadChartPacksAsync(playerPaths, isInternal: false);

            // TODO: 将底层的跨平台读写优化为支持异步的方法
            IReadOnlyList<string> savedOrder = LoadPlayerChartPacksOrder(orderFilePath, playerChartPacksRootFolderPath);

            List<string> internalPaths = await loadInternalPathsTask;
            Task<List<ChartPackLoadResult>> internalResultsTask = LoadChartPacksAsync(internalPaths, isInternal: true);

            List<ChartPackLoadResult> internalResults = await internalResultsTask;
            List<ChartPackLoadResult> playerResults = await playerResultsTask;

            List<ChartPackLoadResult> sortedPlayerResults = SortPlayerChartPacks(playerResults, savedOrder);

            var results = new List<ChartPackLoadResult>(internalResults.Count + sortedPlayerResults.Count);
            results.AddRange(internalResults);
            results.AddRange(sortedPlayerResults);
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

        /// <summary>
        /// 用指定的玩家谱包文件夹名顺序覆盖写入顺序文件
        /// </summary>
        /// <param name="chartPackFolderNames">按展示顺序排列的玩家谱包文件夹名</param>
        /// <returns>是否写入成功</returns>
        public static bool TrySavePlayerChartPackOrderFile(IReadOnlyList<string> chartPackFolderNames)
        {
            var orders = new Dictionary<string, List<string>>
            {
                [PlayerChartPacksRootFolderPath] = FilterEmptyOrDuplicateFolderNames(chartPackFolderNames)
            };

            if (!JsonSerializer.TrySerialize(orders, out string json) ||
                !FileManager.TryWriteTextToPath(OrderFilePath, json))
            {
                Debug.LogWarning("谱包顺序保存失败");
                return false;
            }

            return true;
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

        #region 排序与顺序文件辅助

        /// <summary>
        /// 加载玩家谱包排序文件
        /// </summary>
        private static IReadOnlyList<string> LoadPlayerChartPacksOrder(string orderFilePath, string rootFolderPath)
        {
            if (!FileManager.IsFileExists(orderFilePath))
                return Array.Empty<string>();

            if (!FileManager.TryReadTextFromPath(orderFilePath, out string text))
            {
                Debug.LogWarning($"顺序文件读取失败：{orderFilePath}");
                return Array.Empty<string>();
            }

            Dictionary<string, List<string>>? orderMap =
                JsonLoadHelper.LoadData<Dictionary<string, List<string>>>(text);

            if (orderMap == null)
            {
                Debug.LogWarning($"顺序文件反序列化失败：{orderFilePath}");
                return Array.Empty<string>();
            }

            foreach (KeyValuePair<string, List<string>> pair in orderMap)
            {
                if (!PathUtil.PathEquals(pair.Key, rootFolderPath))
                    continue;

                if (pair.Value == null)
                {
                    Debug.LogWarning($"顺序文件中根目录的顺序为空：{rootFolderPath}，文件：{orderFilePath}");
                    return Array.Empty<string>();
                }

                return FilterEmptyOrDuplicateFolderNames(pair.Value);
            }

            Debug.LogWarning($"顺序文件缺少根目录键：{rootFolderPath}，文件：{orderFilePath}，现有键：{string.Join(", ", orderMap.Keys)}");
            return Array.Empty<string>();
        }

        private static List<ChartPackLoadResult> SortPlayerChartPacks(
            IReadOnlyList<ChartPackLoadResult> chartPacks,
            IReadOnlyList<string> savedOrder
        )
        {
            var pendingResults = new Dictionary<string, ChartPackLoadResult>(chartPacks.Count, PathUtil.PathComparer);
            foreach (ChartPackLoadResult chartPack in chartPacks)
            {
                string folderName = GetChartPackFolderName(chartPack.SourcePath);
                pendingResults.Add(folderName, chartPack);
            }

            var orderedResults = new List<ChartPackLoadResult>(chartPacks.Count);

            // 按已保存顺序还原磁盘上的实际名称，找不到说明谱包已删除
            foreach (string savedName in savedOrder)
            {
                if (!pendingResults.TryGetValue(savedName, out ChartPackLoadResult chartPack))
                    continue;

                orderedResults.Add(chartPack);
                pendingResults.Remove(savedName);
            }

            // 新增谱包按名称序追加到末尾
            var newNames = new List<string>(pendingResults.Keys);
            newNames.Sort(CompareFolderNames);
            foreach (string name in newNames)
            {
                orderedResults.Add(pendingResults[name]);
            }

            return orderedResults;
        }

        /// <summary>
        /// 过滤文件夹名中的空项与重复项
        /// </summary>
        /// <param name="folderNames">待过滤的文件夹名，可以包含 null 项</param>
        /// <returns>保持原顺序的文件夹名列表</returns>
        private static List<string> FilterEmptyOrDuplicateFolderNames(IEnumerable<string?> folderNames)
        {
            var names = new List<string>();
            var usedNames = new HashSet<string>(PathUtil.PathComparer);

            foreach (string? name in folderNames)
            {
                if (!string.IsNullOrEmpty(name) && usedNames.Add(name))
                    names.Add(name);
            }

            return names;
        }

        private static string GetWorkspacePath(string chartPackMetaFilePath)
        {
            return Path.GetDirectoryName(PathUtil.Normalize(chartPackMetaFilePath)) ?? string.Empty;
        }

        private static string GetChartPackFolderName(string chartPackFilePath)
        {
            return PathUtil.GetName(GetWorkspacePath(chartPackFilePath));
        }

        private static int CompareFolderNames(string first, string second)
        {
            int comparison = StringComparer.OrdinalIgnoreCase.Compare(first, second);
            return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(first, second);
        }

        #endregion

    }

}
