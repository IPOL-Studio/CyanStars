#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CyanStars.Chart;
using CyanStars.Framework;
using CyanStars.Framework.UI;
using CyanStars.Gameplay.Base;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace CyanStars.Gameplay.MusicGame
{
    [UIData(UIGroupName = UIConst.UIGroupButtom,
        UIPrefabName = "Assets/BundleRes/Prefabs/MapSelectionUI/MapSelectionPanel.prefab")]
    public class MapSelectionPanel : BaseUIPanel
    {
        [SerializeField]
        private Toggle autoModeToggle = null!;

        [SerializeField]
        private Button backButton = null!;

        [SerializeField]
        private Button openChartPackPopupButton = null!;

        [SerializeField]
        private Button showInfoButton = null!;

        [SerializeField]
        private ChartPackInfoPopup chartPackInfoPopupPrefab = null!;

        [SerializeField]
        private ChartPackSelectionPopup chartPackSelectionPopupPrefab = null!;

        private ChartPackInfoPopup chartPackInfoPopup = null!;
        private ChartPackSelectionPopup chartPackSelectionPopup = null!;


        public StarController StarController = null!;

        private readonly Dictionary<Type, IMapSelectionPage> PageDict = new();
        private readonly Stack<IMapSelectionPage> PageStack = new();

        private float pageRatio;
        private Tween? starTween;
        private Task? uiRefreshTask;
        private ChartModule chartModule = null!;

        public MapItemData? CurrentSelectedMap { get; set; }


        protected override void OnCreate()
        {
            chartModule = GameRoot.GetDataModule<ChartModule>();

            Transform popupRoot = GameRoot.UI.GetUIGroupRoot(UIConst.UIGroupPopup);
            chartPackInfoPopup = Instantiate(chartPackInfoPopupPrefab, popupRoot);
            chartPackSelectionPopup = Instantiate(chartPackSelectionPopupPrefab, popupRoot);

            chartPackSelectionPopup.Init(chartModule);
            chartPackSelectionPopup.OnClosed += OnChartPackSelectionPopupClosed;

            // 查找、初始化、注册选曲页子页面组件
            var pages = this.GetComponentsInChildren<IMapSelectionPage>(true);
            foreach (var page in pages)
            {
                page.OnInit(this, chartModule);
                PageDict.Add(page.GetType(), page);
                ((Component)page).gameObject.SetActive(false);
            }

            // 绑定各个组件回调
            autoModeToggle.onValueChanged.AddListener((isOn) =>
                GameRoot.GetDataModule<MusicGamePlayingDataModule>().IsAutoMode = isOn
            );
            backButton.onClick.AddListener(() =>
            {
                if (PageStack.Count > 1)
                {
                    BackToPrePage();
                }
                else if (PageStack.Count == 1)
                {
                    // TODO: 返回到主菜单
                }
            });
            openChartPackPopupButton.onClick.AddListener(chartPackSelectionPopup.OpenCanvas);
        }

        public override void OnOpen()
        {
            pageRatio = 0;
            PageStack.Clear();

            showInfoButton.onClick.AddListener(OpenInfoPopup);

            ChangePage<MapListPage>();
            StarController.GenerateStars();
        }

        /// <summary>
        /// 重置选曲面板及其子组件的全部状态
        /// </summary>
        /// <remarks>面板回收前调用，避免下次从对象池取回时残留上次界面与数据状态</remarks>
        public void ResetState()
        {
            starTween?.Kill();
            starTween = null;
            pageRatio = 0;
            CurrentSelectedMap = null;

            foreach (IMapSelectionPage page in PageDict.Values)
            {
                page.ResetState();
            }

            PageStack.Clear();

            autoModeToggle.SetIsOnWithoutNotify(
                GameRoot.GetDataModule<MusicGamePlayingDataModule>().IsAutoMode);
            chartPackInfoPopup.ResetState();
            chartPackSelectionPopup.ResetState();
            StarController.ResetState();
        }

        public override void OnClose()
        {
            showInfoButton.onClick.RemoveListener(OpenInfoPopup);
            ResetState();
            base.OnClose();
        }

        private void OnEnable()
        {
            chartPackSelectionPopup.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            chartPackInfoPopup.gameObject.SetActive(false);
            chartPackSelectionPopup.gameObject.SetActive(false);
        }

        public override void OnDestroy()
        {
            chartPackSelectionPopup.OnClosed -= OnChartPackSelectionPopupClosed;
            Destroy(chartPackSelectionPopup.gameObject);
            Destroy(chartPackInfoPopup.gameObject);
            base.OnDestroy();
        }

        private void OnChartPackSelectionPopupClosed()
        {
            _ = RefreshChartPackUIAsync();
        }

        /// <summary>
        /// 用内存中的谱包数据刷新选曲界面
        /// </summary>
        public async Task RefreshChartPackUIAsync()
        {
            if (uiRefreshTask is { IsCompleted: false })
            {
                await uiRefreshTask;
                return;
            }

            uiRefreshTask = RefreshChartPackUIInternalAsync();
            await uiRefreshTask;
        }

        private async Task RefreshChartPackUIInternalAsync()
        {
            if (IsActive<MapListPage>())
            {
                await ((MapListPage)PageDict[typeof(MapListPage)]).RefreshAsync();
            }
        }

        public void ChangePage<T>() where T : IMapSelectionPage
        {
            if (!PageDict.TryGetValue(typeof(T), out IMapSelectionPage page))
            {
                Debug.LogWarning("page can not be null");
                return;
            }

            var args = new MapSelectionPageChangeArgs()
            {
                FadeTime = 1.2f, AnimationEase = Ease.OutQuart
            };

            var currentPage = PageStack.Count > 0 ? PageStack.Peek() : null;

            if (starTween?.IsPlaying() ?? false)
                starTween.Kill(false);

            starTween = DOTween.To(() => pageRatio, x => pageRatio = x, pageRatio + 1, args.FadeTime)
                .SetEase(args.AnimationEase)
                .OnUpdate(() => StarController.OnUpdate(pageRatio))
                .OnComplete(() => starTween = null);

            currentPage?.OnExit(args);

            currentPage = page;
            PageStack.Push(currentPage);
            currentPage.OnEnter(args);
        }

        private void BackToPrePage()
        {
            var args = new MapSelectionPageChangeArgs()
            {
                FadeTime = 1.2f, AnimationEase = Ease.OutQuart
            };

            if (starTween?.IsPlaying() ?? false)
                starTween.Kill(false);

            starTween = DOTween.To(() => pageRatio, x => pageRatio = x, pageRatio - 1, args.FadeTime)
                .SetEase(args.AnimationEase)
                .OnUpdate(() => StarController.OnUpdate(pageRatio))
                .OnComplete(() => starTween = null);

            PageStack.Pop().OnExit(args);
            PageStack.Peek().OnEnter(args);
        }

        public bool IsActive<T>() where T : IMapSelectionPage
        {
            return PageStack.Count > 0 && PageStack.Peek().GetType() == typeof(T);
        }

        private void OpenInfoPopup()
        {
            RuntimeChartPack selectedChartPack = chartModule.SelectedRuntimeChartPack;
            chartPackInfoPopup.SetInfoRawText(selectedChartPack.ChartPackData.ChartPackInfo);
            chartPackInfoPopup.gameObject.SetActive(true);
        }
    }

    public interface IMapSelectionPage
    {
        void OnInit(MapSelectionPanel owner, ChartModule chartModule);
        void OnEnter(MapSelectionPageChangeArgs args);
        void OnExit(MapSelectionPageChangeArgs args);
        void ResetState();
    }

    public struct MapSelectionPageChangeArgs
    {
        public float FadeTime;
        public Ease AnimationEase;
    }
}
