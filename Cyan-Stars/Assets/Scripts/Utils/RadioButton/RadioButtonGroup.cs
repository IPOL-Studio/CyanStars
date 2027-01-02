#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace CyanStars.Utils.RadioButton
{
    public class RadioButtonGroup : UIBehaviour, IEnumerable<RadioButtonItem>
    {
        public enum CollectionChangeType
        {
            Add,
            Remove
        }

        [SerializeField]
        private RadioButtonSwitchOffMode switchOffMode = RadioButtonSwitchOffMode.Never;

        [SerializeField]
        private UnityEvent<RadioButtonItem?, RadioButtonItem?> onSelectedItemChanged = new UnityEvent<RadioButtonItem?, RadioButtonItem?>();

        [SerializeField]
        private UnityEvent<RadioButtonItem, CollectionChangeType> onCollectionChanged = new UnityEvent<RadioButtonItem, CollectionChangeType>();


        /// <summary>
        /// 取消选中权限。
        /// </summary>
        public RadioButtonSwitchOffMode SwitchOffMode
        {
            get => switchOffMode;
            set
            {
                switchOffMode = value;
                EnsureValidState();
            }
        }

        public RadioButtonItem? SelectedItem { get; private set; }
        public UnityEvent<RadioButtonItem?, RadioButtonItem?> OnSelectedItemChanged => onSelectedItemChanged;
        public UnityEvent<RadioButtonItem, CollectionChangeType> OnCollectionChanged => onCollectionChanged;

        private readonly List<RadioButtonItem> Buttons = new List<RadioButtonItem>();


        /// <summary>
        /// Only add a button to the group
        /// <para>If you want to set the group of a radio button, please set the <see cref="RadioButtonItem.Group"/> or use the <see cref="RadioButtonGroupExtensions.Register"/></para>
        /// </summary>
        internal void Add(RadioButtonItem button)
        {
            if (button == null || Buttons.Contains(button))
                return;

            Buttons.Add(button);

            if (button.IsChecked)
            {
                if (SelectedItem == null)
                {
                    SelectedItem = button;
                }
                else if (SelectedItem != button)
                {
                    button.SetIsCheckedByGroup(false);
                }
            }

            onCollectionChanged.Invoke(button, CollectionChangeType.Add);
            EnsureValidState();
        }

        /// <summary>
        /// Only remove a button from the group
        /// <para>If you want to unset the group of a radio button, please set the <see cref="RadioButtonItem.Group"/> to null or use the <see cref="RadioButtonGroupExtensions.Unregister"/></para>
        /// </summary>
        internal bool Remove(RadioButtonItem button)
        {
            if (button is null || !Buttons.Remove(button))
                return false;

            if (SelectedItem == button)
            {
                SelectedItem = null;
                onSelectedItemChanged.Invoke(button, null);
            }

            EnsureValidState();
            onCollectionChanged.Invoke(button, CollectionChangeType.Remove);
            return true;
        }

        public void EnsureValidState()
        {
            if (switchOffMode != RadioButtonSwitchOffMode.Never)
                return;

            if (SelectedItem != null && SelectedItem.IsActive())
                return;

            for (int i = 0; i < Buttons.Count; i++)
            {
                RadioButtonItem item = Buttons[i];
                if (item.IsInteractable() && item.IsActive())
                {
                    item.IsChecked = true;
                    return;
                }
            }
        }

        /// <summary>
        /// 设置选中项，但不触发 <see cref="OnSelectedItemChanged"/>。
        /// </summary>
        /// <param name="item">目标选中项，null 表示取消选中。</param>
        /// <exception cref="ArgumentException">目标项不属于此组。</exception>
        /// <remarks>
        /// <see cref="RadioButtonSwitchOffMode.Never"/> 模式下取消选中会被忽略。
        /// 不触发 <see cref="RadioButtonItem.OnValueChanged"/>，依赖该事件的视觉组件需自行刷新。
        /// </remarks>
        public void SetSelectedItemWithoutNotify(RadioButtonItem? item)
        {
            if (item != null && !Buttons.Contains(item))
                throw new ArgumentException("目标项不属于此组。", nameof(item));

            if (item == null && switchOffMode == RadioButtonSwitchOffMode.Never)
                return;

            if (SelectedItem == item)
            {
                if (item != null)
                    item.SetIsCheckedByGroupSilent(true);
                return;
            }

            if (SelectedItem != null)
                SelectedItem.SetIsCheckedByGroupSilent(false);

            SelectedItem = item;

            if (item != null)
                item.SetIsCheckedByGroupSilent(true);
        }

        /// <summary>
        /// 通过脚本设置选中状态。
        /// </summary>
        /// <param name="button">目标项。</param>
        /// <param name="targetValue">目标选中状态。</param>
        /// <returns>状态改变时返回 true。</returns>
        public bool TrySetIsChecked(RadioButtonItem button, bool targetValue) =>
            TrySetIsChecked(button, targetValue, false);

        internal bool TrySetIsChecked(RadioButtonItem button, bool targetValue, bool isPlayer)
        {
            if (button == null || !Buttons.Contains(button))
                return false;

            var old = SelectedItem;

            if (!targetValue)
            {
                // -- 处理取消选中 --
                if (switchOffMode == RadioButtonSwitchOffMode.Never)
                    return false;

                if (isPlayer && switchOffMode == RadioButtonSwitchOffMode.ScriptOnly)
                    return false;

                if (old == button)
                {
                    SelectedItem = null;
                    onSelectedItemChanged.Invoke(old, null);
                }

                return true;
            }
            else
            {
                // -- 处理选中 --
                if (old == button)
                    return false;

                if (old != null)
                {
                    old.SetIsCheckedByGroup(false);
                }

                SelectedItem = button;
                onSelectedItemChanged.Invoke(old, SelectedItem);
                return true;
            }
        }

        public IEnumerator<RadioButtonItem> GetEnumerator()
        {
            return Buttons.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            if (!Application.isPlaying)
                return;

            EnsureValidState();
        }
#endif
    }
}
