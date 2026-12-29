using System;
using System.Collections.Generic;
using Core.Abstractions.Popup;
using Core.Infrastructure.Extensions;
using UnityEngine;

namespace Core.Infrastructure.Popup
{
    public class PopupPool : IPopupPool
    {
        private readonly GameObject _prefab;
        private readonly Transform _poolContainer;
        private readonly Stack<PopupBase> _inactive = new();
        private readonly HashSet<PopupBase> _active = new();
        private readonly int _maxSize;

        public int CountActive => _active.Count;
        public int CountInactive => _inactive.Count;

        public PopupPool(GameObject prefab, Transform poolContainer, int initialSize = 2, int maxSize = 20)
        {
            _prefab = prefab ?? throw new ArgumentNullException(nameof(prefab));
            _poolContainer = poolContainer;
            _maxSize = maxSize;

            for (var i = 0; i < Math.Min(initialSize, _maxSize); i++)
            {
                var popup = CreateInstance();
                if (popup == null) break;
                _inactive.Push(popup);
            }
        }

        public IPopup Get()
        {
            while (_inactive.TryPop(out var free))
            {
                if (free != null)
                    return Checkout(free);
            }

            if (_active.Count >= _maxSize)
                _active.RemoveWhere(static popup => popup == null);

            if (_active.Count < _maxSize)
            {
                var popup = CreateInstance();
                return popup != null ? Checkout(popup) : null;
            }

            Debug.LogWarning($"PopupPool for {_prefab.name} reached max size ({_maxSize}). Consider increasing max size.");
            return null;
        }

        private IPopup Checkout(PopupBase popup)
        {
            _active.Add(popup);
            popup.OnGetFromPool();
            return popup;
        }

        public void Return(IPopup popup)
        {
            if (popup is not PopupBase popupBase) return;
            if (!_active.Remove(popupBase) || popupBase == null) return;

            popupBase.OnReturnToPool();
            if (popupBase == null) return;
            popupBase.gameObject.SetActive(false);
            if (popupBase == null) return;
            popupBase.transform.SetParent(_poolContainer);
            if (popupBase != null)
                _inactive.Push(popupBase);
        }

        public void Clear()
        {
            foreach (var popup in _active)
            {
                if (popup != null)
                    popup.gameObject.SafeDestroy();
            }
            _active.Clear();

            foreach (var popup in _inactive)
            {
                if (popup != null)
                    popup.gameObject.SafeDestroy();
            }
            _inactive.Clear();
        }

        private PopupBase CreateInstance()
        {
            var instance = UnityEngine.Object.Instantiate(_prefab, _poolContainer);
            instance.SetActive(false);

            var popup = instance.GetComponent<PopupBase>();
            if (popup == null)
            {
                Debug.LogError($"Prefab {_prefab.name} does not have PopupBase component");
                instance.SafeDestroy();
                return null;
            }

            return popup;
        }
    }
}