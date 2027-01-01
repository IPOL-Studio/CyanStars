#nullable enable

using System;
using System.IO;
using System.Security;
using System.Threading.Tasks;
using CyanStars.Framework;
using CyanStars.Framework.File.Serialization;

namespace CyanStars.Chart.IO
{
    /// <summary>
    /// 谱包读写器 — 负责谱包索引与谱面文件的加载、写入、复制和删除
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

        #endregion

        #region 加载

        /// <summary>
        /// 从磁盘加载谱包索引文件并转换为谱包数据
        /// </summary>
        /// <param name="chartPackFilePath">谱包索引文件的路径</param>
        /// <returns>加载出的谱包数据；加载或转换失败时为 null</returns>
        public static async Task<ChartPackData?> LoadChartPackDataAsync(string chartPackFilePath)
        {
            using var handler = await GameRoot.Asset.LoadAssetAsync<ChartPackData>(chartPackFilePath);
            return handler.Asset;
        }

        #endregion

        #region 写入、复制与删除

        /// <summary>
        /// 写入谱包索引文件
        /// </summary>
        /// <param name="chartPackFilePath">谱包索引文件的绝对路径</param>
        /// <param name="chartPackData">要写入的谱包数据</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否写入成功</returns>
        /// <exception cref="ArgumentException">路径为空</exception>
        /// <exception cref="ArgumentNullException">谱包数据为 null</exception>
        public static bool TryWriteChartPackData(
            string chartPackFilePath,
            ChartPackData chartPackData,
            out string error
        )
        {
            if (string.IsNullOrWhiteSpace(chartPackFilePath))
                throw new ArgumentException("谱包索引文件路径不能为空", nameof(chartPackFilePath));
            if (chartPackData == null)
                throw new ArgumentNullException(nameof(chartPackData));

            return TryWriteJsonFile(chartPackFilePath, chartPackData, "写入谱包索引失败", out error);
        }

        /// <summary>
        /// 写入谱面文件
        /// </summary>
        /// <param name="chartFilePath">谱面文件的路径</param>
        /// <param name="chartData">要写入的谱面数据</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否写入成功</returns>
        /// <exception cref="ArgumentException">路径为空</exception>
        /// <exception cref="ArgumentNullException">谱面数据为 null</exception>
        public static bool TryWriteChartData(string chartFilePath, ChartData chartData, out string error)
        {
            if (string.IsNullOrWhiteSpace(chartFilePath))
                throw new ArgumentException("谱面文件路径不能为空", nameof(chartFilePath));
            if (chartData == null)
                throw new ArgumentNullException(nameof(chartData));

            return TryWriteJsonFile(chartFilePath, chartData, "写入谱面文件失败", out error);
        }

        /// <summary>
        /// 复制谱面文件，目标目录不存在时自动创建
        /// </summary>
        /// <param name="sourceChartFilePath">源谱面文件路径</param>
        /// <param name="targetChartFilePath">目标谱面文件路径</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否复制成功</returns>
        /// <exception cref="ArgumentException">路径为空</exception>
        public static bool TryCopyChartFile(
            string sourceChartFilePath,
            string targetChartFilePath,
            out string error
        )
        {
            if (string.IsNullOrWhiteSpace(sourceChartFilePath))
                throw new ArgumentException("源谱面文件路径不能为空", nameof(sourceChartFilePath));
            if (string.IsNullOrWhiteSpace(targetChartFilePath))
                throw new ArgumentException("目标谱面文件路径不能为空", nameof(targetChartFilePath));

            error = string.Empty;

            if (!File.Exists(sourceChartFilePath))
            {
                error = $"要复制的谱面文件不存在：{sourceChartFilePath}";
                return false;
            }

            try
            {
                string? targetDirectory = Path.GetDirectoryName(targetChartFilePath);
                if (!string.IsNullOrEmpty(targetDirectory))
                    Directory.CreateDirectory(targetDirectory);

                File.Copy(sourceChartFilePath, targetChartFilePath);
                return true;
            }
            catch (Exception e) when (IsExpectedFileSystemFailure(e))
            {
                error = $"复制谱面文件失败：{sourceChartFilePath} -> {targetChartFilePath}（{e.Message}）";
                return false;
            }
        }

        /// <summary>
        /// 删除谱面文件，文件不存在时视为成功
        /// </summary>
        /// <param name="chartFilePath">要删除的谱面文件路径</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否删除成功</returns>
        /// <exception cref="ArgumentException">路径为空</exception>
        public static bool TryDeleteChartFile(string chartFilePath, out string error)
        {
            if (string.IsNullOrWhiteSpace(chartFilePath))
                throw new ArgumentException("谱面文件路径不能为空", nameof(chartFilePath));

            error = string.Empty;

            try
            {
                if (File.Exists(chartFilePath))
                    File.Delete(chartFilePath);
                return true;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception e) when (IsExpectedFileSystemFailure(e))
            {
                error = $"删除谱面文件失败：{chartFilePath}（{e.Message}）";
                return false;
            }
        }

        /// <summary>
        /// 删除谱包目录及其全部内容
        /// </summary>
        /// <param name="chartPackFolderPath">要删除的谱包目录路径</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否删除成功</returns>
        /// <exception cref="ArgumentException">路径为空</exception>
        public static bool TryDeleteChartPackFolder(string chartPackFolderPath, out string error)
        {
            if (string.IsNullOrWhiteSpace(chartPackFolderPath))
                throw new ArgumentException("谱包目录路径不能为空", nameof(chartPackFolderPath));

            error = string.Empty;

            try
            {
                if (Directory.Exists(chartPackFolderPath))
                    Directory.Delete(chartPackFolderPath, true);
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception e) when (IsExpectedFileSystemFailure(e))
            {
                error = $"删除谱包目录失败：{chartPackFolderPath}（{e.Message}）";
                return false;
            }
        }

        private static bool TryWriteJsonFile(string filePath, object data, string failureMessage, out string error)
        {
            if (!JsonSerializer.TrySerialize(data, out string json))
            {
                error = $"{failureMessage}：{filePath}（序列化失败）";
                return false;
            }

            if (!GameRoot.File.TryWriteTextToPath(filePath, json))
            {
                error = $"{failureMessage}：{filePath}";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool IsExpectedFileSystemFailure(Exception e) =>
            e is IOException or UnauthorizedAccessException or NotSupportedException or SecurityException;

        #endregion
    }
}
