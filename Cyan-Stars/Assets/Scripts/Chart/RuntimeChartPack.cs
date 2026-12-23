#nullable enable

namespace CyanStars.Chart
{
    /// <summary>
    /// 运行时谱包数据
    /// </summary>
    public class RuntimeChartPack
    {
        public readonly ChartPackData ChartPackData;

        /// <summary>
        /// 是否为内置谱包，内置谱包的定数可用于计算玩家实力水平，内置谱包的定数要求为 1~20 的 float
        /// </summary>
        /// <remarks>
        /// 此值在加载时根据加载方式确定
        /// </remarks>
        public readonly bool IsInternal;

        /// <summary>
        /// 谱包工作区的绝对路径
        /// </summary>
        /// <remarks>谱包索引文件所在的目录，基于此路径读取其中的谱面和资源文件</remarks>
        public readonly string WorkspacePath;

        /// <summary>
        /// 谱包索引文件的路径
        /// </summary>
        /// <remarks>玩家谱包为绝对路径；内置谱包为 Unity Assets 目录下的相对路径</remarks>
        public readonly string SourcePath;


        public RuntimeChartPack(ChartPackData chartPackData, bool isInternal, string workspacePath, string sourcePath)
        {
            ChartPackData = chartPackData;
            IsInternal = isInternal;
            WorkspacePath = workspacePath;
            SourcePath = sourcePath;
        }
    }
}
