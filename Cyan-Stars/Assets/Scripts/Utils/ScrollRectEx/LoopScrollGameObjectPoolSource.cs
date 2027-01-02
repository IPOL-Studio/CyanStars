#nullable enable

using CyanStars.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace CyanStars.Utils.ScrollRectEx
{
    /// <summary>
    /// 基于 <see cref="GameRoot.GameObjectPool"/> 的 <see cref="LoopScrollPrefabSource"/> 实现。
    /// </summary>
    public class LoopScrollGameObjectPoolSource : MonoBehaviour, LoopScrollPrefabSource
    {
        /// <summary>
        /// 列表元素预制体
        /// </summary>
        [SerializeField]
        private GameObject cellPrefab = null!;

        /// <inheritdoc />
        public GameObject GetObject(int index)
        {
            return GameRoot.GameObjectPool.GetGameObject(cellPrefab, transform);
        }

        /// <inheritdoc />
        public void ReturnObject(Transform trans)
        {
            GameRoot.GameObjectPool.ReleaseGameObject(cellPrefab, trans.gameObject);
        }
    }
}
