#nullable enable

namespace CyanStars.Chart.IO
{
    /// <summary>
    /// 一次谱包加载的结果
    /// </summary>
    public readonly struct ChartPackLoadResult
    {
        /// <summary>
        /// 谱包文件正确加载并通过校验，谱包数据保证有效
        /// </summary>
        public bool IsValid => Issue == null;

        /// <summary>
        /// 谱包索引文件的绝对路径
        /// </summary>
        public readonly string SourcePath;

        /// <summary>
        /// 加载问题；没有问题时为 null，有问题时谱包有效性不做保证
        /// </summary>
        public readonly ChartPackLoadIssue? Issue;

        /// <summary>
        /// 加载出的谱包，可能为 null 或不规范的谱包
        /// </summary>
        public readonly RuntimeChartPack? ChartPack;


        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="sourcePath">谱包索引文件的绝对路径</param>
        /// <param name="issue">加载问题；没有问题时为 null，有问题时谱包有效性不做保证</param>
        /// <param name="chartPack">加载出的谱包</param>
        public ChartPackLoadResult(string sourcePath, ChartPackLoadIssue? issue, RuntimeChartPack? chartPack)
        {
            SourcePath = sourcePath;
            ChartPack = chartPack;
            Issue = issue;
        }
    }
}
