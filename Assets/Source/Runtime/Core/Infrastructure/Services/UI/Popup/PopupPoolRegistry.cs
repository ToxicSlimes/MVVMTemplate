using System;
using System.Collections.Generic;
using Core.Abstractions.Popup;
using Core.Infrastructure.Extensions;
using UnityEngine;

namespace Core.Infrastructure.Popup
{
    internal sealed class PopupPoolRegistry
    {
        private readonly IPopupPoolFactory _poolFactory;
        private readonly Transform _poolContainer;
        private readonly Dictionary<Type, GameObject> _prefabs = new();
        private readonly Dictionary<Type, IPopupPool> _pools = new();

        internal PopupPoolRegistry(IPopupPoolFactory poolFactory)
        {
            _poolFactory = poolFactory;

            var poolGo = new GameObject("[PopupPool]");
            poolGo.SetActive(true);
            if (UnityEngine.Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(poolGo);
            _poolContainer = poolGo.transform;
        }

        internal void RegisterPrefab<TPopup>(GameObject prefab) where TPopup : class, IPopup
        {
            if (prefab == null)
                throw new ArgumentNullException(nameof(prefab));

            var popupType = typeof(TPopup);

            if (prefab.GetComponent<TPopup>() == null)
            {
                Debug.LogError($"Prefab {prefab.name} does not have component of type {popupType.Name}");
                return;
            }

            _prefabs[popupType] = prefab;
        }

        internal Type GetOrRegisterPrefab(GameObject prefab)
        {
            if (prefab == null) return null;

            var popupComponent = prefab.GetComponent<PopupBase>();
            if (popupComponent == null) return null;

            var popupType = popupComponent.GetType();

            _prefabs.TryAdd(popupType, prefab);
            return popupType;
        }

        internal IPopupPool GetOrCreatePool(Type popupType)
        {
            if (_pools.TryGetValue(popupType, out var existingPool))
                return existingPool;

            if (!_prefabs.TryGetValue(popupType, out var prefab))
            {
                Debug.LogError($"No prefab registered for popup type {popupType.Name}. Call RegisterPrefab<{popupType.Name}>() first.");
                return null;
            }

            var pool = _poolFactory.CreatePool(prefab, _poolContainer);
            _pools[popupType] = pool;
            return pool;
        }

        internal void Clear()
        {
            foreach (var pool in _pools.Values)
                pool.Clear();

            _pools.Clear();
            _prefabs.Clear();
        }

        internal void DestroyContainer()
        {
            if (_poolContainer != null)
                _poolContainer.gameObject.SafeDestroy();
        }
    }
}
