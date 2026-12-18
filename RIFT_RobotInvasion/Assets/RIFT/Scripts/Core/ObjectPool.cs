using System.Collections.Generic;
using UnityEngine;

namespace RIFT.Core
{
    /// <summary>
    /// Lightweight zero-allocation GameObject pool for VFX, tracers, and repeated runtime effects.
    /// </summary>
    public class ObjectPool : MonoBehaviour
    {
        public static ObjectPool Instance { get; private set; }

        private readonly Dictionary<GameObject, Queue<GameObject>> _pools = new Dictionary<GameObject, Queue<GameObject>>();
        private readonly Dictionary<GameObject, GameObject> _instanceToPrefab = new Dictionary<GameObject, GameObject>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Prewarm(GameObject prefab, int count)
        {
            if (prefab == null || count <= 0) return;

            if (!_pools.TryGetValue(prefab, out Queue<GameObject> queue))
            {
                queue = new Queue<GameObject>(count);
                _pools[prefab] = queue;
            }

            for (int i = 0; i < count; i++)
            {
                GameObject obj = Instantiate(prefab, transform);
                obj.SetActive(false);
                _instanceToPrefab[obj] = prefab;
                queue.Enqueue(obj);
            }
        }

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) return null;

            if (!_pools.TryGetValue(prefab, out Queue<GameObject> queue))
            {
                queue = new Queue<GameObject>();
                _pools[prefab] = queue;
            }

            GameObject obj = null;
            while (queue.Count > 0 && obj == null)
            {
                obj = queue.Dequeue();
            }

            if (obj == null)
            {
                obj = Instantiate(prefab, position, rotation, transform);
                _instanceToPrefab[obj] = prefab;
            }
            else
            {
                Transform t = obj.transform;
                t.SetPositionAndRotation(position, rotation);
            }

            obj.SetActive(true);
            return obj;
        }

        public void Despawn(GameObject instance)
        {
            if (instance == null) return;

            if (_instanceToPrefab.TryGetValue(instance, out GameObject prefab))
            {
                instance.SetActive(false);
                instance.transform.SetParent(transform, false);
                if (!_pools.TryGetValue(prefab, out Queue<GameObject> queue))
                {
                    queue = new Queue<GameObject>();
                    _pools[prefab] = queue;
                }
                queue.Enqueue(instance);
            }
            else
            {
                Destroy(instance);
            }
        }
    }
}
