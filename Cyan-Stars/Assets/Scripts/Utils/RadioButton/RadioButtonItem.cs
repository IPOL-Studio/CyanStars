#nullable enable

using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CyanStars.Utils.RadioButton
{
    public class RadioButtonItem : Selectable, IPointerClickHandler, ISubmitHandler
    {
        [SerializeField]
        private RadioButtonGroup? group;

        [SerializeField]
        private bool isChecked;

        [SerializeField]
        private UnityEvent<bool> onValueChanged = new UnityEvent<bool>();

        [SerializeField]
        private UnityEvent<RadioButtonGroup?, RadioButtonGroup?> onGroupChanged = new UnityEvent<RadioButtonGroup?, RadioButtonGroup?>();


        public RadioButtonGroup? Group
        {
            get => group;
            set
            {
                if (group == value)
                    return;

                RadioButtonGroup? oldGroup = group;

                if (oldGroup != null)
                    oldGroup.Remove(this);

                group = value;

                if (group != null && IsActive())
                    group.Add(this);

                onGroupChanged.Invoke(oldGroup, value);
            }
        }

        public bool IsChecked
        {
            get => isChecked;
            set => SetIsChecked(value, true, false);
        }

        public UnityEvent<bool> OnValueChanged => onValueChanged;
        public UnityEvent<RadioButtonGroup?, RadioButtonGroup?> OnGroupChanged => onGroupChanged;


        private void SetIsChecked(bool value, bool isNotifyValueChanged, bool isPlayer)
        {
            if (isChecked == value)
                return;

            if (group == null)
            {
                isChecked = value;
                if (isNotifyValueChanged)
                    onValueChanged.Invoke(isChecked);
            }
            else
            {
                if (group.TrySetIsChecked(this, value, isPlayer))
                {
                    isChecked = value;
                    if (isNotifyValueChanged)
                        onValueChanged.Invoke(isChecked);
                }
            }
        }

        internal void SetIsCheckedByGroup(bool value)
        {
            if (isChecked == value)
                return;
            isChecked = value;
            onValueChanged.Invoke(value);
        }

        internal void SetIsCheckedByGroupSilent(bool value)
        {
            isChecked = value;
        }

        /// <summary>
        /// 设置选中状态，但不触发 <see cref="OnValueChanged"/>。
        /// </summary>
        /// <param name="value">目标选中状态。</param>
        /// <remarks>依赖 <see cref="OnValueChanged"/> 的视觉组件不会自动刷新。</remarks>
        public void SetIsCheckedWithoutNotify(bool value)
        {
            if (isChecked == value)
                return;

            if (group == null)
            {
                isChecked = value;
                return;
            }

            if (value)
                group.SetSelectedItemWithoutNotify(this);
            else if (ReferenceEquals(group.SelectedItem, this))
                group.SetSelectedItemWithoutNotify(null);
            else
                isChecked = false;
        }

        private void SetIsCheckedByPlayer(bool value) => SetIsChecked(value, true, true);


        protected override void OnEnable()
        {
            if (group != null)
                group.Add(this);
            base.OnEnable();
        }

        protected override void OnDisable()
        {
            if (group != null)
                group.Remove(this);
            base.OnDisable();
        }

#if UNITY_EDITOR
        protected override void Reset()
        {
            base.Reset();
            transition = Transition.None;
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            if (IsActive() && IsInteractable())
            {
                SetIsCheckedByPlayer(!IsChecked);
            }
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (IsActive() && IsInteractable())
            {
                SetIsCheckedByPlayer(!IsChecked);
            }
        }
    }
}
