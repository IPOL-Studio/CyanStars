#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using CyanStars.Chart.IO;
using CyanStars.Chart.Tracks;
using CyanStars.Framework;
using CyanStars.Framework.File.AppPaths;
using CyanStars.Framework.File.Transfer;
using CyanStars.Utils;
using UnityEngine;

namespace CyanStars.Chart
{
    /// <summary>
    /// 谱包与谱面数据模块
    /// </summary>
    /// <remarks>
    /// <para>谱包与谱面的加载数据和选中状态数据模块，以及磁盘读写门户。</para>
    /// <para>所有写操作在成功落盘后同步更新内存状态，并触发 <see cref="OnChartDataChanged"/>。</para>
    /// </remarks>
    // ReSharper disable once ClassNeverInstantiated.Global // 由反射实例化
    public class ChartModule : BaseDataModule
    {
        private readonly List<RuntimeChartPack> runtimeChartPacks = new();
        private Task<IReadOnlyList<ChartPackLoadResult>>? chartPackLoadTask;

        /* 谱包&谱面加载逻辑：
         * 谱包（谱面索引文件）较小，所有的谱包会加载到内存
         * 谱面文件较大，因此采取预选一个谱面+主动加载谱面数据的方式，内存中只存在 0 或 1 个谱面数据
         */

        /// <summary>
        /// 玩家谱包根目录的绝对路径
        /// </summary>
        public static string PlayerChartPacksRootPath => GameRoot.File.GetAppPath(AppPathKind.PlayerChartPacks);

        /// <summary>
        /// 目前所有已加载的运行时谱包（只读列表）
        /// </summary>
        public IReadOnlyList<RuntimeChartPack> RuntimeChartPacks => runtimeChartPacks;

        /// <summary>
        /// 选中的谱包下标
        /// </summary>
        public int SelectedChartPackIndex { get; private set; }

        /// <summary>
        /// 当前选中的谱包
        /// </summary>
        public RuntimeChartPack SelectedRuntimeChartPack => runtimeChartPacks[SelectedChartPackIndex];

        /// <summary>
        /// 选中的音乐版本下标
        /// </summary>
        /// <remarks>为 null 时无法进入音游</remarks>
        public int? SelectedMusicVersionIndex { get; private set; }

        /// <summary>
        /// 选中的谱面下标
        /// </summary>
        /// <remarks>为 null 时表示当前谱包没有选中的谱面</remarks>
        public int? SelectedChartIndex { get; private set; }

        /// <summary>
        /// 当前加载的谱面
        /// </summary>
        public ChartData? ChartData { get; private set; }

        /// <summary>
        /// 谱包列表、谱面列表或选中状态发生变化时触发
        /// </summary>
        public event Action? OnChartDataChanged;


        public override void OnInit()
        {
            TrackTypeRegistry.Initialize();

            string chartPacksFolderPath = GameRoot.File.GetAppPath(AppPathKind.PlayerChartPacks);
            try
            {
                Directory.CreateDirectory(chartPacksFolderPath);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"无法创建玩家谱包目录：{chartPacksFolderPath}", e);
            }
        }


        #region 谱包读写管理

        /// <summary>
        /// 清空内存数据，从磁盘重新加载全部谱包到内存，并按 Uid 恢复选中态
        /// </summary>
        /// <returns>按加载顺序排列的每张谱包的结果，成功与失败项均包含在内</returns>
        /// <remarks>
        /// 重新扫描磁盘并替换内存中的谱包列表，只保留加载成功的谱包。原选中的谱包按 Uid 找回并重新选中，
        /// 找不到时选中第一个；没有任何可用谱包时清空选中。并发调用时复用正在进行中的加载。
        /// </remarks>
        public async Task<IReadOnlyList<ChartPackLoadResult>> ReloadAllChartPacksAsync()
        {
            // TODO: 考虑用 CTS
            if (chartPackLoadTask != null && !chartPackLoadTask.IsCompleted)
                return await chartPackLoadTask;

            chartPackLoadTask = ReloadAllChartPacksInternalAsync();
            return await chartPackLoadTask;
        }

        private async Task<IReadOnlyList<ChartPackLoadResult>> ReloadAllChartPacksInternalAsync()
        {
            runtimeChartPacks.Clear();


            List<ChartPackLoadResult> results = await ChartPackIOHelper.LoadAndSortAllChartPacksAsync();

            var chartPacks = new List<RuntimeChartPack>(results.Count);
            foreach (ChartPackLoadResult result in results)
            {
                if (result.ChartPack != null) // TODO: 目前放行了谱面验证失败的内置谱，后续补齐谱面后收紧
                    chartPacks.Add(result.ChartPack);
            }

            runtimeChartPacks.AddRange(chartPacks);
            ApplyChartPackSelection(0); // TODO: 后续从持久化文件中获取上次选择的谱包 UID
            NotifyChartDataChanged();
            return results;
        }

        /// <summary>
        /// 把外部谱包目录复制进玩家谱包目录
        /// </summary>
        /// <param name="sourceFolderPath">外部谱包目录的绝对路径（谱包索引文件所在目录），仅支持普通本地路径</param>
        /// <param name="copiedChartPackFilePath">复制后的谱包索引文件绝对路径</param>
        /// <returns>是否复制成功</returns>
        /// <remarks>
        /// <para>已存在同名谱包目录时依次追加 (1)、(2) 等后缀</para>
        /// <para>不允许导入已位于游戏数据目录内的谱包</para>
        /// </remarks>
        private bool TryCopyChartPackToPlayerFolder(string sourceFolderPath, out string copiedChartPackFilePath)
        {
            copiedChartPackFilePath = "";

            if (string.IsNullOrEmpty(sourceFolderPath) || !Directory.Exists(sourceFolderPath))
            {
                Debug.LogError($"要导入的谱包目录不存在：{sourceFolderPath}");
                return false;
            }

            string sourceChartPackFilePath = PathUtil.Combine(sourceFolderPath, ChartPackIOHelper.ChartPackFileName);
            if (!File.Exists(sourceChartPackFilePath))
            {
                Debug.LogError($"要导入的谱包目录里没有 {ChartPackIOHelper.ChartPackFileName}：{sourceFolderPath}");
                return false;
            }

            string sourceFolderName = PathUtil.GetName(sourceFolderPath);
            if (string.IsNullOrEmpty(sourceFolderName))
            {
                Debug.LogError($"无法获取谱包目录的名称：{sourceFolderPath}");
                return false;
            }

            string targetFolderPath = PathUtil.Combine(
                GameRoot.File.GetAppPath(AppPathKind.PlayerChartPacks), sourceFolderName);

            // 导入的方向性校验由 FileManager 统一完成，失败原因见日志
            if (!GameRoot.File.TryImportFolder(sourceFolderPath, targetFolderPath, out string copiedFolderPath, out _))
                return false;

            copiedChartPackFilePath = PathUtil.Combine(copiedFolderPath, ChartPackIOHelper.ChartPackFileName);
            return true;
        }

        /// <summary>
        /// 导入一份外部谱包到玩家谱包目录，加载成功后追加到列表并选中
        /// </summary>
        public async Task<RuntimeChartPack?> ImportChartPackAsync(string sourceFolderPath)
        {
            if (!TryCopyChartPackToPlayerFolder(sourceFolderPath, out string copiedFilePath))
                return null;

            ChartPackLoadResult result = await ChartPackIOHelper.LoadChartPackAsync(copiedFilePath);
            if (result.ChartPack == null)
            {
                CleanupChartPackFolder(Path.GetDirectoryName(PathUtil.Normalize(copiedFilePath))!);
                return null;
            }

            return AddAndSelectCopiedChartPack(result.ChartPack);
        }

        /// <summary>
        /// 复制一个谱包并选中副本，内置谱包副本写入玩家谱包目录，副本使用新的 Uid
        /// </summary>
        public async Task<RuntimeChartPack?> CopyChartPackAsync(int index)
        {
            if (index < 0 || index >= runtimeChartPacks.Count)
            {
                Debug.LogWarning($"谱包无法复制：{index}");
                return null;
            }

            RuntimeChartPack source = runtimeChartPacks[index];
            return source.IsInternal
                ? await CopyInternalChartPackAsync(source)
                : await CopyPlayerChartPackAsync(source);
        }

        /// <summary>
        /// 判断一个谱包能否删除
        /// </summary>
        public bool CanDeleteChartPack(int index) =>
            index >= 0 && index < runtimeChartPacks.Count && !runtimeChartPacks[index].IsInternal;

        /// <summary>
        /// 删除一个玩家谱包，并同步调整选中项与顺序文件
        /// </summary>
        public bool DeleteChartPack(int index)
        {
            if (!CanDeleteChartPack(index))
                return false;

            RuntimeChartPack chartPack = runtimeChartPacks[index];
            if (!ChartPackWorkspaceStorage.TryDeleteChartPackFolder(chartPack.WorkspacePath, out string deleteError))
            {
                Debug.LogError(deleteError);
                return false;
            }

            runtimeChartPacks.RemoveAt(index);
            AdjustChartPackSelectionAfterRemoved(index);
            if (!TrySaveCurrentChartPackOrder())
                Debug.LogWarning("删除谱包后保存谱包顺序失败");

            NotifyChartDataChanged();
            return true;
        }

        private async Task<RuntimeChartPack?> CopyPlayerChartPackAsync(RuntimeChartPack source)
        {
            if (!FolderUtil.TryCopyFolder(
                    GameRoot.File.Environment,
                    source.WorkspacePath,
                    source.WorkspacePath,
                    FolderCopyMode.UniqueName,
                    out string copiedFolderPath))
            {
                return null;
            }

            string copiedChartPackFilePath =
                PathUtil.Combine(copiedFolderPath, ChartPackIOHelper.ChartPackFileName);
            RuntimeChartPack? copiedChartPack = await LoadCopiedChartPackAsync(copiedChartPackFilePath);
            if (copiedChartPack == null)
            {
                CleanupChartPackFolder(copiedFolderPath);
                return null;
            }

            return AddAndSelectCopiedChartPack(copiedChartPack);
        }

        private async Task<RuntimeChartPack?> CopyInternalChartPackAsync(RuntimeChartPack source)
        {
            string targetFolderPath = CreateUniqueFolderPath(
                PathUtil.Combine(PlayerChartPacksRootPath, PathUtil.GetName(source.WorkspacePath)));
            RuntimeChartPack? copiedChartPack = await WriteInternalChartPackCopyAsync(source, targetFolderPath);
            if (copiedChartPack == null)
            {
                CleanupChartPackFolder(targetFolderPath);
                return null;
            }

            return AddAndSelectCopiedChartPack(copiedChartPack);
        }

        /// <summary>
        /// 把内置谱包的文件写入目标目录，再从副本索引文件读取数据并重置 Uid
        /// </summary>
        /// <param name="source">要复制的内置谱包</param>
        /// <param name="targetFolderPath">副本写入的目标目录</param>
        /// <returns>副本对应的谱包；失败时为 null</returns>
        private static async Task<RuntimeChartPack?> WriteInternalChartPackCopyAsync(
            RuntimeChartPack source,
            string targetFolderPath
        )
        {
            string copiedChartPackFilePath =
                PathUtil.Combine(targetFolderPath, ChartPackIOHelper.ChartPackFileName);

            try
            {
                if (!await TryCopyInternalFileAsync(source.SourcePath, copiedChartPackFilePath))
                    return null;

                ChartPackLoadResult loadResult = await ChartPackIOHelper.LoadChartPackAsync(copiedChartPackFilePath);
                if (loadResult.ChartPack == null)
                    return null;

                ChartPackData copiedData = loadResult.ChartPack.ChartPackData;
                foreach (string relativeFilePath in CollectReferencedRelativeFilePaths(copiedData))
                {
                    string sourceFilePath = PathUtil.Combine(source.WorkspacePath, relativeFilePath);
                    string targetFilePath = PathUtil.Combine(targetFolderPath, relativeFilePath);
                    if (!await TryCopyInternalFileAsync(sourceFilePath, targetFilePath))
                        return null;
                }

                RegenerateChartPackUids(copiedData);
                if (!ChartPackWorkspaceStorage.TryWriteChartPackData(copiedChartPackFilePath, copiedData, out string error))
                {
                    Debug.LogError(error);
                    return null;
                }

                return loadResult.ChartPack;
            }
            catch (Exception e)
            {
                Debug.LogError($"写入谱包副本失败：{targetFolderPath}（{e.Message}）");
                return null;
            }
        }

        /// <summary>
        /// 读取谱包索引文件副本，重置谱包与谱面 Uid 后写回文件
        /// </summary>
        /// <param name="copiedChartPackFilePath">副本谱包索引文件的路径</param>
        /// <returns>加载并更新后的谱包；失败时为 null</returns>
        private static async Task<RuntimeChartPack?> LoadCopiedChartPackAsync(string copiedChartPackFilePath)
        {
            ChartPackLoadResult loadResult = await ChartPackIOHelper.LoadChartPackAsync(copiedChartPackFilePath);
            if (loadResult.ChartPack == null)
                return null;

            ChartPackData copiedData = loadResult.ChartPack.ChartPackData;
            RegenerateChartPackUids(copiedData);
            if (!ChartPackWorkspaceStorage.TryWriteChartPackData(copiedChartPackFilePath, copiedData, out string error))
            {
                Debug.LogError(error);
                return null;
            }

            return loadResult.ChartPack;
        }

        private static async Task<bool> TryCopyInternalFileAsync(string sourceFilePath, string targetFilePath)
        {
            using var handler = GameRoot.Asset.LoadAssetAsync<byte[]>(sourceFilePath);
            if (!handler.IsDone)
                await handler;

            if (handler.Asset == null)
            {
                Debug.LogError($"读取内置谱包资源失败：{sourceFilePath}");
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetFilePath)!);
            File.WriteAllBytes(targetFilePath, handler.Asset);
            return true;
        }

        private static HashSet<string> CollectReferencedRelativeFilePaths(ChartPackData chartPackData)
        {
            var relativeFilePaths = new HashSet<string>(PathUtil.PathComparer);
            string? coverFilePath = chartPackData.CoverFilePath;
            if (!string.IsNullOrEmpty(coverFilePath))
                relativeFilePaths.Add(PathUtil.Normalize(coverFilePath));
            foreach (MusicVersionData musicVersion in chartPackData.MusicVersionDatas)
            {
                if (!string.IsNullOrEmpty(musicVersion.AudioFilePath))
                    relativeFilePaths.Add(PathUtil.Normalize(musicVersion.AudioFilePath));
            }
            foreach (ChartMetaData chartMetaData in chartPackData.ChartMetaDatas)
            {
                if (!string.IsNullOrEmpty(chartMetaData.FilePath))
                    relativeFilePaths.Add(PathUtil.Normalize(chartMetaData.FilePath));
            }

            return relativeFilePaths;
        }

        private RuntimeChartPack AddAndSelectCopiedChartPack(RuntimeChartPack chartPack)
        {
            runtimeChartPacks.Add(chartPack);
            if (!TrySaveCurrentChartPackOrder())
                Debug.LogWarning($"保存新增谱包后的顺序文件失败：{PathUtil.GetName(chartPack.WorkspacePath)}");

            ApplyChartPackSelection(runtimeChartPacks.Count - 1);
            NotifyChartDataChanged();
            return chartPack;
        }

        private static void RegenerateChartPackUids(ChartPackData chartPackData)
        {
            chartPackData.Uid = UidHelper.GenerateChartPackUid();
            foreach (ChartMetaData chartMetaData in chartPackData.ChartMetaDatas)
                chartMetaData.Uid = UidHelper.GenerateChartUid();
        }

        private static string CreateUniqueFolderPath(string desiredFolderPath)
        {
            string folderPath = desiredFolderPath;
            for (int counter = 1; Directory.Exists(folderPath) || File.Exists(folderPath); counter++)
                folderPath = $"{desiredFolderPath} ({counter})";
            return folderPath;
        }

        private static void CleanupChartPackFolder(string folderPath)
        {
            if (!ChartPackWorkspaceStorage.TryDeleteChartPackFolder(folderPath, out string error))
                Debug.LogWarning($"清理谱包目录失败：{error}");
        }

        /// <summary>
        /// 创建一张新的玩家谱包及其首个谱面并选中，仅用于进入制谱器编辑
        /// </summary>
        /// <returns>创建成功时为新建的谱包，否则为 null</returns>
        /// <remarks>先写盘并更新顺序文件，再更新内存数据和选中状态</remarks>
        public RuntimeChartPack? CreateNewChartPack()
        {
            string randomName = CreateTimestampedRandomName();
            string workspacePath = PathUtil.Combine(PlayerChartPacksRootPath, randomName);
            string chartPackFilePath = PathUtil.Combine(workspacePath, ChartPackIOHelper.ChartPackFileName);

            if (!Beat.TryCreateBeat(0, 0, 1, out Beat beat))
                throw new InvalidOperationException("无法创建新谱包的初始拍子");

            var bpmGroup = new List<BpmGroupItem>
            {
                new BpmGroupItem(128, beat)
            };
            var chartMetaDatas = new List<ChartMetaData>
            {
                CreateNewChartMetaData()
            };
            var chartPackData = new ChartPackData(
                randomName,
                uid: UidHelper.GenerateChartPackUid(),
                bpmGroup: bpmGroup,
                chartMetaDatas: chartMetaDatas
            );
            string chartFilePath = PathUtil.Combine(workspacePath, chartMetaDatas[0].FilePath);

            if (!ChartPackWorkspaceStorage.TryWriteChartData(chartFilePath, new ChartData(), out string error) ||
                !ChartPackWorkspaceStorage.TryWriteChartPackData(chartPackFilePath, chartPackData, out error))
            {
                Debug.LogError(error);
                CleanupChartPackFolder(workspacePath);
                return null;
            }

            if (!TrySaveChartPackOrderWithNewChartPack(randomName))
            {
                CleanupChartPackFolder(workspacePath);
                return null;
            }

            var chartPack = new RuntimeChartPack(chartPackData, false, workspacePath, chartPackFilePath);
            runtimeChartPacks.Add(chartPack);
            ApplyChartPackSelection(runtimeChartPacks.Count - 1);
            ChartData = new ChartData();
            NotifyChartDataChanged();
            return chartPack;
        }

        #endregion

        #region 谱包顺序管理

        /// <summary>
        /// 判断一个谱包能否向上移动一位
        /// </summary>
        /// <param name="index">谱包下标</param>
        /// <returns>能否移动；内置谱包或已在顶部时返回 false</returns>
        public bool CanMoveUp(int index) => CanReorderChartPack(index, index - 1);

        /// <summary>
        /// 判断一个谱包能否向下移动一位
        /// </summary>
        /// <param name="index">谱包下标</param>
        /// <returns>能否移动；内置谱包或已在底部时返回 false</returns>
        public bool CanMoveDown(int index) => CanReorderChartPack(index, index + 1);

        /// <summary>
        /// 将一个玩家谱包向上移动一位
        /// </summary>
        /// <param name="index">谱包下标</param>
        /// <returns>是否移动；无法移动或写入顺序文件失败时返回 false</returns>
        /// <remarks>写入顺序文件成功后调整内存中的顺序；选中的谱包下标会跟随移动</remarks>
        public bool MoveUp(int index) => ReorderChartPack(index, index - 1);

        /// <summary>
        /// 将一个玩家谱包向下移动一位
        /// </summary>
        /// <param name="index">谱包下标</param>
        /// <returns>是否移动；无法移动或写入顺序文件失败时返回 false</returns>
        /// <remarks>写入顺序文件成功后调整内存中的顺序；选中的谱包下标会跟随移动</remarks>
        public bool MoveDown(int index) => ReorderChartPack(index, index + 1);

        private bool TrySaveCurrentChartPackOrder() => TrySaveChartPackOrder(runtimeChartPacks);

        private bool TrySaveChartPackOrder(IReadOnlyList<RuntimeChartPack> orderedChartPacks) =>
            ChartPackIOHelper.TrySavePlayerChartPackOrderFile(
                CollectPlayerChartPackFolderNames(orderedChartPacks));

        private bool TrySaveChartPackOrderWithNewChartPack(string newChartPackFolderName) =>
            ChartPackIOHelper.TrySavePlayerChartPackOrderFile(
                CollectPlayerChartPackFolderNames(runtimeChartPacks, newChartPackFolderName));

        private static List<string> CollectPlayerChartPackFolderNames(
            IReadOnlyList<RuntimeChartPack> orderedChartPacks,
            string? newChartPackFolderName = null
        )
        {
            var chartPackFolderNames = new List<string>();
            foreach (RuntimeChartPack chartPack in orderedChartPacks)
            {
                if (!chartPack.IsInternal)
                    chartPackFolderNames.Add(PathUtil.GetName(chartPack.WorkspacePath));
            }

            if (!string.IsNullOrEmpty(newChartPackFolderName))
                chartPackFolderNames.Add(newChartPackFolderName);

            return chartPackFolderNames;
        }

        /// <summary>
        /// 判断一个玩家谱包能否移动到目标位置
        /// </summary>
        /// <param name="fromIndex">谱包当前下标</param>
        /// <param name="toIndex">目标下标</param>
        /// <returns>能否移动；内置谱包或下标越界时返回 false</returns>
        private bool CanReorderChartPack(int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || fromIndex >= runtimeChartPacks.Count)
                return false;

            if (toIndex < 0 || toIndex >= runtimeChartPacks.Count)
                return false;

            return !runtimeChartPacks[fromIndex].IsInternal && !runtimeChartPacks[toIndex].IsInternal;
        }

        /// <summary>
        /// 将一个玩家谱包移动到目标位置，并调整其他谱包的下标
        /// </summary>
        /// <param name="fromIndex">谱包当前下标</param>
        /// <param name="toIndex">目标下标</param>
        /// <returns>是否移动；写入顺序文件失败时返回 false</returns>
        /// <remarks>先写入顺序文件，成功后再调整内存中的顺序；选中的谱包下标会跟随移动</remarks>
        private bool ReorderChartPack(int fromIndex, int toIndex)
        {
            if (!CanReorderChartPack(fromIndex, toIndex))
            {
                Debug.LogWarning($"谱包无法移动到目标位置：{fromIndex} -> {toIndex}");
                return false;
            }

            if (fromIndex == toIndex)
                return true;

            var reorderedChartPacks = new List<RuntimeChartPack>(runtimeChartPacks);
            RuntimeChartPack chartPack = reorderedChartPacks[fromIndex];
            reorderedChartPacks.RemoveAt(fromIndex);
            reorderedChartPacks.Insert(toIndex, chartPack);
            if (!TrySaveChartPackOrder(reorderedChartPacks))
                return false;

            runtimeChartPacks.Clear();
            runtimeChartPacks.AddRange(reorderedChartPacks);

            SelectedChartPackIndex = AdjustSelectedIndexAfterMove(SelectedChartPackIndex, fromIndex, toIndex);
            NotifyChartDataChanged();
            return true;
        }

        #endregion

        #region 谱面管理

        /// <summary>
        /// 判断指定谱包中的一个谱面能否修改，包括复制、删除、排序和进入制谱器
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <param name="chartIndex">谱面下标</param>
        /// <returns>玩家谱包且谱面下标有效时返回 true</returns>
        public bool CanModifyChart(int chartPackIndex, int chartIndex) =>
            IsChartPackEditable(chartPackIndex) &&
            chartIndex >= 0 &&
            chartIndex < runtimeChartPacks[chartPackIndex].ChartPackData.ChartMetaDatas.Count;

        /// <summary>
        /// 判断指定谱包中的一个谱面能否向上移动一位
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <param name="chartIndex">谱面下标</param>
        /// <returns>能否移动；下标越界、已在顶部或内置谱包时返回 false</returns>
        public bool CanMoveUpChart(int chartPackIndex, int chartIndex) =>
            CanModifyChart(chartPackIndex, chartIndex) && chartIndex > 0;

        /// <summary>
        /// 判断指定谱包中的一个谱面能否向下移动一位
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <param name="chartIndex">谱面下标</param>
        /// <returns>能否移动；下标越界、已在底部或内置谱包时返回 false</returns>
        public bool CanMoveDownChart(int chartPackIndex, int chartIndex) =>
            CanModifyChart(chartPackIndex, chartIndex) &&
            chartIndex < runtimeChartPacks[chartPackIndex].ChartPackData.ChartMetaDatas.Count - 1;

        /// <summary>
        /// 判断指定谱包能否创建新谱面
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <returns>玩家谱包返回 true，内置谱包或下标越界返回 false</returns>
        public bool CanCreateChart(int chartPackIndex) => IsChartPackEditable(chartPackIndex);

        /// <summary>
        /// 复制指定谱包中的一个谱面并选中副本
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <param name="chartIndex">要复制的谱面下标</param>
        /// <returns>是否复制成功</returns>
        /// <remarks>复制谱面文件后从谱包索引文件读取数据，追加新的谱面元数据并写回；成功后选中该谱包与副本</remarks>
        public async Task<bool> CopyChartAsync(int chartPackIndex, int chartIndex)
        {
            if (!CanModifyChart(chartPackIndex, chartIndex))
            {
                Debug.LogWarning($"谱面无法复制：谱包 {chartPackIndex} 谱面 {chartIndex}");
                return false;
            }

            RuntimeChartPack chartPack = runtimeChartPacks[chartPackIndex];
            ChartMetaData sourceMetaData = chartPack.ChartPackData.ChartMetaDatas[chartIndex];
            var copiedMetaData = new ChartMetaData(
                $"Charts/{CreateTimestampedRandomName()}.json",
                sourceMetaData.OverrideDifficultyText,
                sourceMetaData.Difficulty,
                sourceMetaData.Level,
                UidHelper.GenerateChartUid()
            );

            string sourceChartFilePath = PathUtil.Combine(chartPack.WorkspacePath, sourceMetaData.FilePath);
            string copiedChartFilePath = PathUtil.Combine(chartPack.WorkspacePath, copiedMetaData.FilePath);
            if (!ChartPackWorkspaceStorage.TryCopyChartFile(sourceChartFilePath, copiedChartFilePath, out string error))
            {
                Debug.LogError(error);
                return false;
            }

            ChartPackLoadResult loadResult = await ChartPackIOHelper.LoadChartPackAsync(chartPack.SourcePath);
            if (loadResult.ChartPack == null)
            {
                Debug.LogError($"复制谱面后读取谱包索引失败：{chartPack.SourcePath}");
                CleanupCopiedChartFile(copiedChartFilePath);
                return false;
            }

            List<ChartMetaData> chartMetaDatas = loadResult.ChartPack.ChartPackData.ChartMetaDatas;
            int copiedChartIndex = chartMetaDatas.Count;
            chartMetaDatas.Add(copiedMetaData);
            if (!ChartPackWorkspaceStorage.TryWriteChartPackData(chartPack.SourcePath, loadResult.ChartPack.ChartPackData, out error))
            {
                Debug.LogError(error);
                CleanupCopiedChartFile(copiedChartFilePath);
                return false;
            }

            ApplyChartMetaDatas(chartPack, chartMetaDatas, () =>
            {
                SelectChartAndPackWithoutNotify(chartPackIndex, copiedChartIndex);
            });
            return true;
        }

        private static void CleanupCopiedChartFile(string copiedChartFilePath)
        {
            if (!ChartPackWorkspaceStorage.TryDeleteChartFile(copiedChartFilePath, out string deleteError))
                Debug.LogWarning(deleteError);
        }

        /// <summary>
        /// 删除指定谱包中的一个谱面并调整选中项
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <param name="chartIndex">要删除的谱面下标</param>
        /// <returns>是否删除成功</returns>
        /// <remarks>先从谱包索引文件移除谱面并更新内存数据，再删除谱面文件；删除文件失败时仅记录警告</remarks>
        public bool DeleteChart(int chartPackIndex, int chartIndex)
        {
            if (!CanModifyChart(chartPackIndex, chartIndex))
            {
                Debug.LogWarning($"谱面无法删除：谱包 {chartPackIndex} 谱面 {chartIndex}");
                return false;
            }

            RuntimeChartPack chartPack = runtimeChartPacks[chartPackIndex];
            ChartPackData chartPackData = chartPack.ChartPackData;
            ChartMetaData chartMetaData = chartPackData.ChartMetaDatas[chartIndex];
            var chartMetaDatas = new List<ChartMetaData>(chartPackData.ChartMetaDatas);
            chartMetaDatas.RemoveAt(chartIndex);

            Action? applySelectionChange = chartPackIndex == SelectedChartPackIndex
                ? () => AdjustChartSelectionAfterRemoved(chartIndex)
                : null;
            if (!TrySaveAndApplyChartMetaDatas(chartPack, chartMetaDatas, applySelectionChange))
                return false;

            string chartFilePath = PathUtil.Combine(chartPack.WorkspacePath, chartMetaData.FilePath);
            if (!ChartPackWorkspaceStorage.TryDeleteChartFile(chartFilePath, out string error))
                Debug.LogWarning($"已从谱包索引移除谱面，但{error}");

            return true;
        }

        /// <summary>
        /// 将指定谱包中的一个谱面向上移动一位
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <param name="chartIndex">要移动的谱面下标</param>
        /// <returns>是否移动成功</returns>
        public bool MoveUpChart(int chartPackIndex, int chartIndex) =>
            ReorderChart(chartPackIndex, chartIndex, chartIndex - 1);

        /// <summary>
        /// 将指定谱包中的一个谱面向下移动一位
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <param name="chartIndex">要移动的谱面下标</param>
        /// <returns>是否移动成功</returns>
        public bool MoveDownChart(int chartPackIndex, int chartIndex) =>
            ReorderChart(chartPackIndex, chartIndex, chartIndex + 1);

        /// <summary>
        /// 在指定谱包中创建一张新谱面并选中，仅写入磁盘并更新内存数据
        /// </summary>
        /// <param name="chartPackIndex">谱包下标</param>
        /// <returns>创建成功时为 true，否则为 false</returns>
        /// <remarks>先创建谱面文件并更新谱包索引文件，再更新内存数据和选中状态；不加载谱面数据</remarks>
        public bool CreateNewChart(int chartPackIndex)
        {
            if (!CanCreateChart(chartPackIndex))
            {
                Debug.LogWarning($"无法在该谱包中创建新谱面：{chartPackIndex}");
                return false;
            }

            RuntimeChartPack chartPack = runtimeChartPacks[chartPackIndex];
            ChartPackData chartPackData = chartPack.ChartPackData;
            ChartMetaData chartMetaData = CreateNewChartMetaData();
            int chartIndex = chartPackData.ChartMetaDatas.Count;
            string chartFilePath = PathUtil.Combine(chartPack.WorkspacePath, chartMetaData.FilePath);
            if (!ChartPackWorkspaceStorage.TryWriteChartData(chartFilePath, new ChartData(), out string error))
            {
                Debug.LogError(error);
                return false;
            }

            var chartMetaDatas = new List<ChartMetaData>(chartPackData.ChartMetaDatas)
            {
                chartMetaData
            };
            if (!TrySaveAndApplyChartMetaDatas(chartPack, chartMetaDatas, () =>
                {
                    SelectChartAndPackWithoutNotify(chartPackIndex, chartIndex);
                }))
            {
                if (!ChartPackWorkspaceStorage.TryDeleteChartFile(chartFilePath, out string deleteError))
                    Debug.LogWarning(deleteError);
                return false;
            }

            return true;
        }

        private bool IsChartPackEditable(int chartPackIndex) =>
            chartPackIndex >= 0 &&
            chartPackIndex < runtimeChartPacks.Count &&
            !runtimeChartPacks[chartPackIndex].IsInternal;

        /// <summary>
        /// 写入谱包索引快照，成功后将谱面列表应用到内存并触发变更通知
        /// </summary>
        private bool TrySaveAndApplyChartMetaDatas(
            RuntimeChartPack chartPack,
            List<ChartMetaData> chartMetaDatas,
            Action? applySelectionChange = null
        )
        {
            ChartPackData snapshot = new ChartPackData(chartPack.ChartPackData)
            {
                ChartMetaDatas = chartMetaDatas
            };
            if (!ChartPackWorkspaceStorage.TryWriteChartPackData(chartPack.SourcePath, snapshot, out string error))
            {
                Debug.LogError(error);
                return false;
            }

            ApplyChartMetaDatas(chartPack, chartMetaDatas, applySelectionChange);
            return true;
        }

        private void ApplyChartMetaDatas(
            RuntimeChartPack chartPack,
            List<ChartMetaData> chartMetaDatas,
            Action? applySelectionChange = null
        )
        {
            chartPack.ChartPackData.ChartMetaDatas.Clear();
            chartPack.ChartPackData.ChartMetaDatas.AddRange(chartMetaDatas);
            applySelectionChange?.Invoke();
            NotifyChartDataChanged();
        }

        private bool ReorderChart(int chartPackIndex, int fromIndex, int toIndex)
        {
            if (!CanModifyChart(chartPackIndex, fromIndex) ||
                toIndex < 0 ||
                toIndex >= runtimeChartPacks[chartPackIndex].ChartPackData.ChartMetaDatas.Count)
            {
                Debug.LogWarning($"谱面无法移动到目标位置：谱包 {chartPackIndex} 谱面 {fromIndex} -> {toIndex}");
                return false;
            }

            if (fromIndex == toIndex)
                return true;

            RuntimeChartPack chartPack = runtimeChartPacks[chartPackIndex];
            var chartMetaDatas = new List<ChartMetaData>(chartPack.ChartPackData.ChartMetaDatas);
            ChartMetaData chartMetaData = chartMetaDatas[fromIndex];
            chartMetaDatas.RemoveAt(fromIndex);
            chartMetaDatas.Insert(toIndex, chartMetaData);

            int? selectedIndex = chartPackIndex == SelectedChartPackIndex ? SelectedChartIndex : null;
            Action? applySelectionChange = selectedIndex is int index
                ? () => SelectedChartIndex = AdjustSelectedIndexAfterMove(index, fromIndex, toIndex)
                : null;
            return TrySaveAndApplyChartMetaDatas(chartPack, chartMetaDatas, applySelectionChange);
        }

        private void AdjustChartSelectionAfterRemoved(int removedIndex)
        {
            if (SelectedChartIndex is not int selectedIndex)
                return;

            if (selectedIndex > removedIndex)
            {
                SetSelectedChartIndex(selectedIndex - 1);
                return;
            }

            if (selectedIndex != removedIndex)
                return;

            int chartCount = SelectedRuntimeChartPack.ChartPackData.ChartMetaDatas.Count;
            if (chartCount == 0)
                SetSelectedChartIndex(null);
            else
                SetSelectedChartIndex(Math.Min(removedIndex, chartCount - 1));
        }

        private static ChartMetaData CreateNewChartMetaData()
        {
            string randomName = CreateTimestampedRandomName();
            return new ChartMetaData($"Charts/{randomName}.json", uid: UidHelper.GenerateChartUid());
        }

        #endregion

        #region 谱包、谱面、音乐版本选择

        /// <summary>
        /// 选择一个谱包，并自动调整选定的音乐和谱面
        /// </summary>
        /// <param name="index">新的谱包下标</param>
        public void SelectChartPack(int index)
        {
            if (SelectedChartPackIndex == index)
                return;

            ApplyChartPackSelection(index);
            NotifyChartDataChanged();
        }

        /// <summary>
        /// 应用谱包选中状态，并重置其音乐和谱面的预选
        /// </summary>
        private void ApplyChartPackSelection(int index)
        {
            SelectedChartPackIndex = index;
            RuntimeChartPack runtimeChartPack = SelectedRuntimeChartPack;
            // TODO: 将选择的谱包 UID 写入配置文件

            SetSelectedMusicVersionIndex(runtimeChartPack.ChartPackData.MusicVersionDatas.Count > 0 ? 0 : null);
            SetSelectedChartIndex(runtimeChartPack.ChartPackData.ChartMetaDatas.Count > 0 ? 0 : null);
        }

        /// <summary>
        /// 预选音乐版本，不加载
        /// </summary>
        /// <param name="index">音乐下标，为 null 时取消选择音乐</param>
        public void PreSelectMusicVersion(int? index)
        {
            if (SelectedMusicVersionIndex == index)
                return;

            SetSelectedMusicVersionIndex(index);
            NotifyChartDataChanged();
        }

        /// <summary>
        /// 根据下标预选谱面，不加载
        /// </summary>
        /// <param name="index">谱面下标，为 null 时取消选择</param>
        public void PreSelectChart(int? index)
        {
            if (SelectedChartIndex == index)
                return;

            SetSelectedChartIndex(index);
            NotifyChartDataChanged();
        }

        private void SetSelectedMusicVersionIndex(int? index)
        {
            if (index != null &&
                (index.Value < 0 || index.Value >= SelectedRuntimeChartPack.ChartPackData.MusicVersionDatas.Count))
            {
                throw new IndexOutOfRangeException("预选音乐下标越界");
            }

            SelectedMusicVersionIndex = index;
        }

        private void SetSelectedChartIndex(int? index)
        {
            if (index != null &&
                (index.Value < 0 || index.Value >= SelectedRuntimeChartPack.ChartPackData.ChartMetaDatas.Count))
            {
                throw new IndexOutOfRangeException("预选谱面下标越界");
            }

            SelectedChartIndex = index;
            ChartData = null;
        }

        /// <summary>
        /// 选中指定谱包中的指定谱面，不触发通知
        /// </summary>
        private void SelectChartAndPackWithoutNotify(int chartPackIndex, int chartIndex)
        {
            if (SelectedChartPackIndex != chartPackIndex)
                ApplyChartPackSelection(chartPackIndex);

            SetSelectedChartIndex(chartIndex);
        }

        /// <summary>
        /// 根据用户设备的日期时间和随机 7 位 GUID 拼接字符串
        /// </summary>
        private static string CreateTimestampedRandomName()
        {
            // ReSharper disable once StringLiteralTypo
            string timeStr = DateTime.Now.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture);
            string guidPart = Guid.NewGuid().ToString("N").Substring(0, 7);
            return $"{timeStr}-{guidPart}";
        }

        private void AdjustChartPackSelectionAfterRemoved(int removedIndex)
        {
            int selectedIndex = SelectedChartPackIndex;
            if (selectedIndex > removedIndex)
            {
                SelectedChartPackIndex = selectedIndex - 1;
                return;
            }
            if (selectedIndex != removedIndex)
                return;
            if (runtimeChartPacks.Count == 0)
                throw new InvalidOperationException("删除谱包后没有任何可用谱包");

            ApplyChartPackSelection(Math.Min(removedIndex, runtimeChartPacks.Count - 1));
        }

        /// <summary>
        /// 加载当前选中的谱面
        /// </summary>
        public async Task LoadSelectedChartDataAsync()
        {
            if (SelectedChartIndex is not int chartIndex)
            {
                Debug.LogError("尚未选择谱面，未加载谱面数据。");
                return;
            }

            RuntimeChartPack chartPack = SelectedRuntimeChartPack;
            ChartData? chartData = await ChartDataLoader.LoadAsync(chartPack, chartIndex);
            if (SelectedRuntimeChartPack != chartPack || SelectedChartIndex != chartIndex)
            {
                Debug.LogWarning("谱面加载完成时选中项已变化，丢弃本次加载结果");
                return;
            }

            ChartData = chartData;
        }

        #endregion

        private static int AdjustSelectedIndexAfterMove(int selectedIndex, int fromIndex, int toIndex)
        {
            if (selectedIndex == fromIndex)
                return toIndex;
            if (fromIndex < selectedIndex && selectedIndex <= toIndex)
                return selectedIndex - 1;
            if (toIndex <= selectedIndex && selectedIndex < fromIndex)
                return selectedIndex + 1;
            return selectedIndex;
        }

        private void NotifyChartDataChanged()
        {
            OnChartDataChanged?.Invoke();
        }
    }
}
