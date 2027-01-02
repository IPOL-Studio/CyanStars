#nullable enable

using System;
using System.Threading.Tasks;
using CyanStars.MarkdownRenderer;
using CyanStars.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace CyanStars
{
    [RequireComponent(typeof(PopupEffectController))]
    public class ChartPackInfoPopup : MonoBehaviour
    {
        [SerializeField]
        private Button closePopupButton = null!;

        [SerializeField]
        private TextMeshProMarkdown infoTMPMarkdown = null!;

        private PopupEffectController? effectController;

        private PopupEffectController EffectController =>
            effectController != null ? effectController : effectController = GetComponent<PopupEffectController>();

        public void SetInfoRawText(string rawText) => infoTMPMarkdown.Text = rawText;

        /// <summary>
        /// 关闭弹窗并清空内容
        /// </summary>
        public void ResetState()
        {
            EffectController.ResetState();
            infoTMPMarkdown.Text = "";
            gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            closePopupButton.onClick.AddListener(ClosePopup);
            EffectController.ResetState();
            PlayOpenAnimation();
        }

        private void OnDisable() => closePopupButton.onClick.RemoveListener(ClosePopup);

        private async void PlayOpenAnimation()
        {
            try
            {
                await EffectController.ShowPopupCanvas();
            }
            catch (OperationCanceledException)
            {
                // 被后续操作或重置取消
            }
        }

        private async void ClosePopup()
        {
            try
            {
                await EffectController.HidePopupCanvas();
            }
            catch (OperationCanceledException)
            {
                return;
            }

            gameObject.SetActive(false);
        }
    }
}
