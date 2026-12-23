#nullable enable

using System;
using TMPro;
using UnityEngine;

namespace CyanStars.Gameplay.MusicGame
{
    /// <summary>
    /// 谱包管理弹窗中的谱包列表项
    /// </summary>
    public class ChartPackListItem : BaseSelectionPopupItem
    {
        [SerializeField]
        private TMP_Text titleText = null!;

        [SerializeField]
        private TMP_Text badgeText = null!;

        protected override void Awake()
        {
            if (titleText == null || badgeText == null)
                throw new MissingReferenceException("谱包列表项的序列化字段未在检查器中赋值");

            base.Awake();
        }

        public void Bind(
            int itemIndex,
            string title,
            bool showInternalBadge,
            bool isSelected,
            Action<int> onSelected
        )
        {
            titleText.text = title;
            badgeText.gameObject.SetActive(showInternalBadge);
            BindSelection(itemIndex, isSelected, onSelected);
        }
    }
}
