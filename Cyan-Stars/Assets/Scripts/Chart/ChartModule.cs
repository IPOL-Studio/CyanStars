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

        private void NotifyChartDataChanged()
        {
            OnChartDataChanged?.Invoke();
        }
    }
}
