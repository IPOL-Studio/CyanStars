namespace CyanStars.Chart.IO
{
    /// <summary>
    /// 谱包加载问题
    /// </summary>
    public enum ChartPackLoadIssue
    {
        /// <summary>
        /// 内置谱包的谱面数量不正确
        /// </summary>
        InternalChartPackChartCountIncorrect,

        /// <summary>
        /// 内置谱包的谱面数量正确，但顺序不正确
        /// </summary>
        InternalChartPackChartOrderIncorrect,

        /// <summary>
        /// 谱包加载或转换失败
        /// </summary>
        LoadOrConvertFailed,
    }
}
