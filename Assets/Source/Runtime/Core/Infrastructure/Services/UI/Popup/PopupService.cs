using System;
using System.Collections.Generic;
using Core.Abstractions.MVVM.Canvas;
using Core.Abstractions.Popup;
using Core.Abstractions.Services.Input;
using Core.Domain.UI;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;

namespace Core.Infrastructure.Popup
{
    public class PopupService : IPopupService, IDisposable
    {
        private readonly IInputService _inputService;
        private readonly PopupPoolRegistry _poolRegistry;
        private readonly PopupCanvas _canvas;
        private readonly List<IPopup> _activePopups = new();
        private readonly Dictionary<IPopup, IPopupPool> _popupPoolMap = new();
        private IDisposable _cancelSubscription;

        public IReadOnlyCollection<IPopup> ActivePopups => _activePopups;

        public event Action<IPopup> PopupShown;
        public event Action<IPopup> PopupHidden;

        public PopupService(
            ICanvasProvider canvasProvider,
            IPopupPoolFactory poolFactory,
            IInputService inputService = null)
        {
            _inputService = inputService;
            _poolRegistry = new PopupPoolRegistry(poolFactory);

            _canvas = new PopupCanvas(canvasProvider);
            if (_inputService != null)
                _cancelSubscription = _inputService.OnCancel
                    .Subscribe(this,static (_, self) => self.HideTopPopup());
        }

        public void HideTopPopup() => HideTopPopupAsync().Forget();

        public async UniTask HideTopPopupAsync()
        {
            if (_activePopups.Count == 0) return;
            
            await HideAsync(_activePopups[^1]);
        }

        private Vector2 GetMouseScreenPosition() => _inputService?.MouseScreenPosition ?? Vector2.zero;

        public void RegisterPrefab<TPopup>(GameObject prefab) where TPopup : class, IPopup
        {
            _poolRegistry.RegisterPrefab<TPopup>(prefab);
        }

        public async UniTask<TPopup> ShowAsync<TPopup, TData>(
            RectTransform target,
            TData data,
            PopupShowParams showParams = null)
            where TPopup : class, IPopup<TData>
            where TData : IPopupData
        {
            var popup = await ShowInternalAsync(typeof(TPopup), target, showParams, data);
            return popup as TPopup;
        }

        public async UniTask<TPopup> ShowAsync<TPopup>(
            RectTransform target,
            PopupShowParams showParams = null)
            where TPopup : class, IPopup
        {
            var popup = await ShowInternalAsync(typeof(TPopup), target, showParams);
            return popup as TPopup;
        }

        public UniTask<IPopup> ShowFromPrefabAsync(
            GameObject prefab,
            RectTransform target,
            PopupShowParams showParams = null) => ShowFromPrefabAsync(prefab, target, null, showParams);

        public async UniTask<IPopup> ShowFromPrefabAsync(
            GameObject prefab,
            RectTransform target,
            IPopupData data,
            PopupShowParams showParams = null)
        {
            var popupType = _poolRegistry.GetOrRegisterPrefab(prefab);
            if (popupType == null) return null;

            return await ShowInternalAsync(popupType, target, showParams, data);
        }

        private async UniTask<IPopup> ShowInternalAsync(
            Type popupType,
            RectTransform target,
            PopupShowParams showParams,
            IPopupData data = null)
        {
            if (!ValidateTarget(target)) return null;
            showParams ??= PopupShowParams.Default();

            if (showParams.Exclusive && _activePopups.Count > 0)
            {
                await HideAllAsync();
                if (!ValidateTarget(target)) return null;
            }

            var pool = _poolRegistry.GetOrCreatePool(popupType);

            if (pool == null)
            {
                Debug.LogError($"Failed to get pool for popup type {popupType.Name}. Make sure prefab is registered.");
                return null;
            }

            var popup = pool.Get();
            if (popup == null)
            {
                Debug.LogError($"[PopupService] pool.Get() returned NULL for {popupType.Name}");
                return null;
            }

            if (popup.RectTransform != null)
                _canvas.Prepare(popup, target, showParams, data, GetMouseScreenPosition);

            if (showParams.ShowDelay > 0)
                await UniTask.Delay(TimeSpan.FromSeconds(showParams.ShowDelay), ignoreTimeScale: true);

            _activePopups.Add(popup);
            _popupPoolMap[popup] = pool;

            await popup.ShowAsync();

            PopupShown?.Invoke(popup);

            return popup;
        }

        private static bool ValidateTarget(RectTransform target)
        {
            if (target != null) return true;
            Debug.LogError("[PopupService] Target is NULL! Cannot show popup.");
            return false;
        }

        public async UniTask HideAsync(IPopup popup)
        {
            if (popup == null || !_activePopups.Contains(popup))
                return;

            if (popup is not UnityEngine.Object unityPopup || unityPopup != null)
                await popup.HideAsync();

            _activePopups.Remove(popup);

            if (_popupPoolMap.Remove(popup, out var pool))
                pool.Return(popup);

            PopupHidden?.Invoke(popup);
        }

        public void HideAll() => HideAllAsync().Forget();

        public async UniTask HideAllAsync()
        {
            var popupsToHide = new List<IPopup>(_activePopups);
            var hideTasks = new List<UniTask>();
            
            foreach (var popup in popupsToHide)
                hideTasks.Add(HideAsync(popup));
            
            await UniTask.WhenAll(hideTasks);
        }

        public void Dispose()
        {
            _cancelSubscription?.Dispose();
            
            HideAll();
            
            _poolRegistry.Clear();
            _activePopups.Clear();
            _popupPoolMap.Clear();

            _poolRegistry.DestroyContainer();
            _canvas.Destroy();
        }
    }
}
