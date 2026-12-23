#nullable enable

using System;
using CyanStars.Utils.SelectableUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CyanStars.Gameplay.MusicGame
{
    /// <summary>
    /// 谱包管理弹窗循环列表项基类；选中后再次点击时不再取消
    /// </summary>
    [RequireComponent(typeof(SelectableStateObserver))]
    public abstract class BaseSelectionPopupItem : Toggle
    {
        private SelectableStateObserver stateObserver = null!;
        private Action<int>? onSelected;
        private int itemIndex;

        protected override void Awake()
        {
            base.Awake();
            stateObserver = GetComponent<SelectableStateObserver>();
            onValueChanged.AddListener(OnToggleValueChanged);
        }

        /// <summary>
        /// 绑定列表项下标、选中状态和选中回调
        /// </summary>
        /// <param name="itemIndex">列表项下标</param>
        /// <param name="isSelected">是否处于选中状态</param>
        /// <param name="onSelected">选中时回调</param>
        protected void BindSelection(int itemIndex, bool isSelected, Action<int> onSelected)
        {
            this.itemIndex = itemIndex;
            this.onSelected = onSelected;
            SetIsOnWithoutNotify(isSelected);
            stateObserver.RefreshState();
        }

        /// <summary>
        /// 处理玩家的指针点击；已选中时保持选中，未选中时选中该项
        /// </summary>
        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            SelectByPlayer();
        }

        /// <summary>
        /// 处理玩家的提交操作；已选中时保持选中，未选中时选中该项
        /// </summary>
        public override void OnSubmit(BaseEventData eventData)
        {
            SelectByPlayer();
        }

        private void SelectByPlayer()
        {
            if (!IsActive() || !IsInteractable())
                return;

            // 已选中的列表项被再次点击时保持选中
            if (isOn)
                return;

            isOn = true;
        }

        private void OnToggleValueChanged(bool isOn)
        {
            if (isOn)
                onSelected?.Invoke(itemIndex);
        }
    }
}
