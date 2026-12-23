#nullable enable

using System;
using System.IO;
using CyanStars.Framework;
using CyanStars.Framework.File.Serialization;

namespace CyanStars.Chart.IO
{
    /// <summary>
    /// 谱包工作区存储
    /// </summary>
    /// <remarks>面向选曲页弹窗，负责单个谱包内的文件复制、写入、删除操作</remarks>
    public static class ChartPackWorkspaceStorage
    {
        /// <summary>
        /// 写入谱包索引文件
        /// </summary>
        /// <param name="chartPackFilePath">谱包索引文件的绝对路径</param>
        /// <param name="chartPackData">要写入的谱包数据</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否写入成功</returns>
        public static bool TryWriteChartPackData(
            string chartPackFilePath,
            ChartPackData chartPackData,
            out string error
        ) =>
            TryWriteJsonFile(chartPackFilePath, chartPackData, "写入谱包索引失败", out error);

        /// <summary>
        /// 写入谱面文件
        /// </summary>
        /// <param name="chartFilePath">谱面文件的路径</param>
        /// <param name="chartData">要写入的谱面数据</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否写入成功</returns>
        public static bool TryWriteChartData(string chartFilePath, ChartData chartData, out string error) =>
            TryWriteJsonFile(chartFilePath, chartData, "写入谱面文件失败", out error);

        /// <summary>
        /// 复制谱面文件，目标目录不存在时自动创建
        /// </summary>
        /// <param name="sourceChartFilePath">源谱面文件路径</param>
        /// <param name="targetChartFilePath">目标谱面文件路径</param>
        /// <param name="error">失败时的错误信息</param>
        /// <returns>是否复制成功</returns>
        public static bool TryCopyChartFile(
            string sourceChartFilePath,
            string targetChartFilePath,
            out string error
        )
        {
            try
            {
                if (!File.Exists(sourceChartFilePath))
                {
                    error = $"要复制的谱面文件不存在：{sourceChartFilePath}";
                    return false;
                }

                string? targetDirectory = Path.GetDirectoryName(targetChartFilePath);
                if (!string.IsNullOrEmpty(targetDirectory))
                    Directory.CreateDirectory(targetDirectory);

                File.Copy(sourceChartFilePath, targetChartFilePath);
                error = string.Empty;
                return true;
            }
            catch (Exception e)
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
        public static bool TryDeleteChartFile(string chartFilePath, out string error)
        {
            try
            {
                if (File.Exists(chartFilePath))
                    File.Delete(chartFilePath);
                error = string.Empty;
                return true;
            }
            catch (Exception e)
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
        public static bool TryDeleteChartPackFolder(string chartPackFolderPath, out string error)
        {
            try
            {
                if (Directory.Exists(chartPackFolderPath))
                    Directory.Delete(chartPackFolderPath, true);
            }
            catch (Exception e)
            {
                error = $"删除谱包目录失败：{chartPackFolderPath}（{e.Message}）";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool TryWriteJsonFile(string filePath, object data, string failureMessage, out string error)
        {
            if (!JsonSerializer.TrySerialize(data, out string json) ||
                !GameRoot.File.TryWriteTextToPath(filePath, json))
            {
                error = $"{failureMessage}：{filePath}";
                return false;
            }

            error = string.Empty;
            return true;
        }
    }
}
