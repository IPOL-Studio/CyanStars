#nullable enable

namespace CyanStars.Utils.RadioButton
{
    /// <summary>
    /// 单选组的取消选中权限。
    /// </summary>
    public enum RadioButtonSwitchOffMode
    {
        /// <summary>
        /// 不允许取消选中。组内没有选中项时自动选中首个可用项。
        /// </summary>
        Never,

        /// <summary>
        /// 仅脚本可以取消选中。组内允许没有选中项。
        /// </summary>
        ScriptOnly,

        /// <summary>
        /// 玩家和脚本都可以取消选中。组内允许没有选中项。
        /// </summary>
        PlayerAndScript
    }
}
