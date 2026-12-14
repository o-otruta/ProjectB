using System.Collections.Generic;
using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Sprint 22.5a4: puts a bridge model over every bridge of the arena's canal layout. The floor draws liquid under
    /// the bridges; the model covers the bridge squares exactly, and its rail colliders keep the hero on the deck.
    /// </summary>
    public static class CanalBridgePlacer
    {
        public static void Place(CanalLayout canals, GameObject prefab, Transform parent, int layer, List<GameObject> placed)
        {
            placed.Clear();
            if (canals == null || canals.IsEmpty || prefab == null) return;

            var container = new GameObject("CanalBridges").transform;
            container.SetParent(parent, false);
            IReadOnlyList<CanalBridge> bridges = canals.Bridges;
            for (int i = 0; i < bridges.Count; i++)
            {
                CanalBridge bridge = bridges[i];
                // The model is walked along z; a bridge walked along x turns a quarter.
                Quaternion rotation = bridge.AlongX ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
                GameObject go = Object.Instantiate(prefab, bridge.Center, rotation, container);
                if (layer >= 0)
                {
                    foreach (Transform child in go.GetComponentsInChildren<Transform>(true))
                        child.gameObject.layer = layer;
                }

                placed.Add(go);
            }
        }
    }
}
