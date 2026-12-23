using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CyanStars.Framework;
using CyanStars.Chart;
using CyanStars.MarkdownRenderer.Utils;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CyanStars.Gameplay.MusicGame
{
    [RequireComponent(typeof(CanvasGroup))]
    public class MapListPage : MonoBehaviour, IMapSelectionPage
    {
        [SerializeField]
        private GameObject mapItemTemplate;

        [SerializeField]
        private CircularLayout circularMapList;

        [SerializeField]
        private Button nextStepButton;

        [SerializeField]
        private TextMeshProUGUI mapTitleText;


        private MapSelectionPanel owner;
        private CanvasGroup canvasGroup;

        private IPageElementAnimation[] animationElements;
        private Tween runningTween;

        private ChartModule chartModule;
        private List<MapItem> mapItems;

        private Task currentRefreshTask = Task.CompletedTask;
        private int pageVersion;
        private int refreshVersion;

        private readonly HashSet<string> staffNames = new();


        public void OnInit(MapSelectionPanel owner, ChartModule chartModule)
        {
            this.owner = owner;
            this.chartModule = chartModule;
            canvasGroup = GetComponent<CanvasGroup>();

            animationElements = GetComponentsInChildren<IPageElementAnimation>(true);

            mapItems = new List<MapItem>();

            mapTitleText.text = ""; // 防止编辑器内的示例标题参与首次打开 UI 时的淡出动画
            nextStepButton.onClick.AddListener(this.owner.ChangePage<StaffPage>);
        }

        public async void OnEnter(MapSelectionPageChangeArgs args)
        {
            if (runningTween?.IsPlaying() ?? false)
            {
                runningTween.Kill(true);
            }

            int version = ++pageVersion;

            canvasGroup.alpha = 0;
            gameObject.SetActive(true);

            StartRefresh();
            await WaitForLatestRefreshAsync();
            if (version != pageVersion)
            {
                return;
            }

            runningTween = canvasGroup.DOFade(1, args.FadeTime)
                .SetEase(args.AnimationEase)
                .OnKill(() => runningTween = null);

            foreach (var elem in animationElements)
            {
                elem.OnEnter(args);
            }
        }

        public void OnExit(MapSelectionPageChangeArgs args)
        {
            pageVersion++;
            refreshVersion++;

            if (runningTween?.IsPlaying() ?? false)
            {
                runningTween.Kill(true);
            }

            canvasGroup.alpha = 1;

            foreach (var elem in animationElements)
            {
                elem.OnExit(args);
            }

            runningTween = canvasGroup.DOFade(0, args.FadeTime)
                .SetEase(args.AnimationEase)
                .OnComplete(() =>
                {
                    ClearMapItems();
                    gameObject.SetActive(false);
                })
                .OnKill(() => runningTween = null);
        }

        /// <summary>
        /// 重置列表页的界面与数据状态
        /// </summary>
        public void ResetState()
        {
            pageVersion++;
            refreshVersion++;

            runningTween?.Kill(false);
            runningTween = null;
            ClearMapItems();
            circularMapList.ResetItems();
            staffNames.Clear();

            mapTitleText.DOKill();
            mapTitleText.text = "";
            mapTitleText.alpha = 1;
            nextStepButton.interactable = true;

            foreach (var elem in animationElements)
            {
                elem.ResetState();
            }

            canvasGroup.alpha = 1;
            gameObject.SetActive(false);
        }

        /// <summary>
        /// 按模块中的最新谱包数据重建轮盘列表，并重新应用选中态
        /// </summary>
        public Task RefreshAsync()
        {
            return StartRefresh();
        }

        private Task StartRefresh()
        {
            int version = ++refreshVersion;
            currentRefreshTask = RefreshListAsync(version);
            return currentRefreshTask;
        }

        private async Task WaitForLatestRefreshAsync()
        {
            while (true)
            {
                Task task = currentRefreshTask;
                await task;
                if (ReferenceEquals(task, currentRefreshTask))
                {
                    return;
                }
            }
        }

        /// <summary>
        /// 清理旧列表并按模块中的谱包数据重新生成
        /// </summary>
        private async Task RefreshListAsync(int version)
        {
            ClearMapItems();
            circularMapList.ResetItems();
            owner.CurrentSelectedMap = null;

            if (!await RefreshMusicList(version) || version != refreshVersion)
            {
                return;
            }

            SelectCurrentChartPack();
        }

        /// <summary>
        /// 选中模块中当前选中的谱包
        /// </summary>
        private void SelectCurrentChartPack()
        {
            nextStepButton.interactable = true;
            OnSelectMap(mapItems[chartModule.SelectedChartPackIndex]);
        }

        /// <summary>
        /// 清理旧的谱面项，解绑事件并销毁/回收物体
        /// </summary>
        private void ClearMapItems()
        {
            if (mapItems == null)
                return;

            for (int i = mapItems.Count - 1; i >= 0; i--)
            {
                var item = mapItems[i];
                item.OnSelect -= OnSelectMap;
                GameRoot.UI.ReleaseUIItem(item);
            }

            mapItems.Clear();
        }

        /// <summary>
        /// 刷新谱面列表
        /// </summary>
        /// <returns>刷新完成且未被新刷新取代时返回 true</returns>
        private async Task<bool> RefreshMusicList(int version)
        {
            IReadOnlyList<RuntimeChartPack> chartPacks = chartModule.RuntimeChartPacks;

            for (int i = 0; i < chartPacks.Count; i++)
            {
                if (version != refreshVersion)
                {
                    return false;
                }

                RuntimeChartPack runtimeChartPack = chartPacks[i];
                MapItem mapItem = await GameRoot.UI.GetUIItemAsync<MapItem>(mapItemTemplate, circularMapList.transform);
                if (version != refreshVersion)
                {
                    GameRoot.UI.ReleaseUIItem(mapItem);
                    return false;
                }

                MapItemData data = MapItemData.Create(i, runtimeChartPack);
                await mapItem.Init(data);
                if (version != refreshVersion)
                {
                    GameRoot.UI.ReleaseUIItem(mapItem);
                    return false;
                }

                circularMapList.AddItem(mapItem);
                mapItems.Add(mapItem);
                mapItem.OnSelect += OnSelectMap;
            }

            return version == refreshVersion;
        }

        private void OnSelectMap(MapItem mapItem)
        {
            // 在谱包轮盘中选中谱包
            if (mapItem.Data == null)
                throw new NullReferenceException(nameof(mapItem.Data));
            chartModule.SelectChartPack(mapItem.Data.Index);

            // 将选中的谱面移到圆环中央，即使当前已经选中也执行
            circularMapList.MoveToItemAt(mapItem.Data!.Index);

            if (owner.CurrentSelectedMap == mapItem.Data)
            {
                return;
            }

            owner.CurrentSelectedMap = mapItem.Data;

            Debug.Log("当前选中:" + mapItem.Data.RuntimeChartPack!.ChartPackData.Title);

            // 标题和Staff信息渐变动画
            mapTitleText.DOFade(0, 0.2f).OnComplete(() =>
            {
                mapTitleText.text = mapItem.Data.RuntimeChartPack.ChartPackData.Title;
                mapTitleText.DOFade(1, 0.2f);
            });

            if (chartModule.SelectedMusicVersionIndex == null)
            {
                Debug.LogWarning("没有设置音乐版本");
                return;
            }

            string chartPackInfo = mapItem.Data.RuntimeChartPack.ChartPackData.ChartPackInfo;
            staffNames.Clear();

            foreach (AtInfo atInfo in MarkdownUtils.CollectCysAtInfo(chartPackInfo))
            {
                staffNames.Add(atInfo.Content);
            }

            owner.StarController.ResetAllStaffGroup(staffNames);
        }
    }
}
