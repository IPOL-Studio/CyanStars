#nullable enable

using System;
using System.IO;
using CyanStars.Chart;
using TMPro;
using UnityEngine;

namespace CyanStars.Gameplay.MusicGame
{
    /// <summary>
    /// 谱包管理弹窗中的谱面列表项
    /// </summary>
    public class ChartListItem : BaseSelectionPopupItem
    {
        [SerializeField]
        private TMP_Text titleText = null!;

        [SerializeField]
        private TMP_Text difficultyText = null!;

        protected override void Awake()
        {
            if (titleText == null || difficultyText == null)
                throw new MissingReferenceException("谱面列表项的序列化字段未在检查器中赋值");

            base.Awake();
        }

        public void Bind(int itemIndex, ChartMetaData chartMetaData, bool isSelected, Action<int> onSelected)
        {
            titleText.text = Path.GetFileNameWithoutExtension(chartMetaData.FilePath);
            difficultyText.text = GetDifficultyText(chartMetaData);
            BindSelection(itemIndex, isSelected, onSelected);
        }

        private static string GetDifficultyText(ChartMetaData chartMetaData)
        {
            if (!string.IsNullOrEmpty(chartMetaData.OverrideDifficultyText))
                return chartMetaData.OverrideDifficultyText;

            if (chartMetaData.Difficulty == null)
                return "未定义";

            string difficultyName = chartMetaData.Difficulty.Value switch
            {
                ChartDifficulty.KuiXing => "窥星",
                ChartDifficulty.QiMing => "启明",
                ChartDifficulty.TianShu => "天枢",
                ChartDifficulty.WuYin => "无垠",
                _ => throw new ArgumentOutOfRangeException(nameof(chartMetaData), chartMetaData.Difficulty, "未知的谱面难度")
            };

            return $"{difficultyName} Lv.{(int)chartMetaData.Level}";
        }
    }
}
