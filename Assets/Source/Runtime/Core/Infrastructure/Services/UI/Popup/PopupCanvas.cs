using System;
using Core.Abstractions.MVVM.Canvas;
using Core.Abstractions.Popup;
using Core.Domain.UI;
using Core.Infrastructure.Extensions;
using UnityEngine;
using UnityEngine.UI;

namespace Core.Infrastructure.Popup
{
    internal sealed class PopupCanvas
    {
        private readonly ICanvasProvider _canvasProvider;
        private UnityEngine.Canvas _ownedOverlay;

        internal PopupCanvas(ICanvasProvider canvasProvider)
        {
            _canvasProvider = canvasProvider;
        }

        private RectTransform ResolveOverlay()
        {
            var registeredOverlay = _canvasProvider?.GetCanvas(CanvasLayer.Overlay);
            if (registeredOverlay != null)
                return (RectTransform)registeredOverlay.transform;

            if (_ownedOverlay != null)
                return (RectTransform)_ownedOverlay.transform;

            var canvasGo = new GameObject("[PopupOverlay]");
            _ownedOverlay = canvasGo.AddComponent<UnityEngine.Canvas>();
            _ownedOverlay.renderMode = RenderMode.ScreenSpaceOverlay;
            _ownedOverlay.sortingOrder = 999;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            if (UnityEngine.Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(canvasGo);

            return (RectTransform)_ownedOverlay.transform;
        }

        internal void Prepare(IPopup popup, RectTransform target, PopupShowParams showParams, IPopupData data,
            Func<Vector2> mousePositionProvider)
        {
            var canvasRect = ResolveOverlay();
            popup.RectTransform.SetParent(canvasRect, false);
            popup.RectTransform.gameObject.SetActive(true);
            popup.RectTransform.SetAsLastSibling();

            popup.SetCanvasRect(canvasRect);

            popup.SetMousePositionProvider(mousePositionProvider);
            popup.SetTarget(target);

            if (data != null)
                popup.SetData(data);

            popup.UpdatePosition(showParams);
        }

        internal void Destroy()
        {
            if (_ownedOverlay != null)
                _ownedOverlay.gameObject.SafeDestroy();
        }
    }
}
