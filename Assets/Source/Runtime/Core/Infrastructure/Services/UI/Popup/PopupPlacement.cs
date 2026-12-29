using System;
using Core.Abstractions.Popup;
using UnityEngine;

namespace Core.Infrastructure.Popup
{
    internal static class PopupPlacement
    {
        internal static void Update(PopupBase popup, ref PopupShowParams showParams, ref RectTransform canvas,
            ref Func<Vector2> mousePositionProvider, ref bool needsLayoutRebuild)
        {
            if (showParams.Position == PopupPosition.Mouse)
            {
                RebuildLayoutIfNeeded(popup, ref needsLayoutRebuild);
                var screenPos = mousePositionProvider?.Invoke() ?? Vector2.zero;
                PlaceAtMouse(popup.RectTransform, ref canvas, screenPos, ref showParams);
                return;
            }

            if (popup.Target == null) return;

            RebuildLayoutIfNeeded(popup, ref needsLayoutRebuild);
            PlaceAtTarget(popup.RectTransform, popup.Target, canvas, showParams);
        }

        private static void RebuildLayoutIfNeeded(PopupBase popup, ref bool needsLayoutRebuild)
        {
            if (!needsLayoutRebuild) return;

            Canvas.ForceUpdateCanvases();
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(popup.RectTransform);
            needsLayoutRebuild = false;
        }

        private static void PlaceAtMouse(RectTransform popup, ref RectTransform canvas, Vector2 screenPos,
            ref PopupShowParams showParams)
        {
            var mousePos = ScreenClampUtility.GetMousePosition(canvas, screenPos);
            popup.anchoredPosition = mousePos + showParams.Offset;

            if (showParams.ClampToScreen && canvas != null)
                popup.anchoredPosition = ScreenClampUtility.ClampToCanvas(
                    popup.anchoredPosition,
                    popup.rect.size,
                    canvas.rect.size,
                    showParams.ScreenPadding);
        }

        private static void PlaceAtTarget(RectTransform popup, RectTransform target, RectTransform canvas,
            PopupShowParams showParams)
        {
            var basePosition = GetTargetPositionInParentSpace(popup, target);
            var popupSize = popup.rect.size;
            var targetSize = target.rect.size;
            var halfTarget = targetSize * 0.5f;
            var halfPopup = popupSize * 0.5f;
            var padding = showParams.ScreenPadding;

            var position = showParams.Position;
            if (position == PopupPosition.Auto && canvas != null)
                position = ScreenClampUtility.GetBestPosition(basePosition, popupSize, canvas.rect.size, padding);
            else if (position == PopupPosition.Auto)
                position = PopupPosition.Bottom;

            var offset = ScreenClampUtility.CalculateOffset(position, halfTarget, halfPopup, showParams.Offset);
            var finalPos = basePosition + offset;

            if (showParams.ClampToScreen && canvas != null)
            {
                var canvasSize = canvas.rect.size;
                finalPos = ScreenClampUtility.ClampToCanvas(finalPos, popupSize, canvasSize, padding);

                if (showParams.AllowFlip && ScreenClampUtility.IsOutOfBounds(finalPos, popupSize, canvasSize, padding))
                {
                    var flipped = ScreenClampUtility.FlipPosition(position);
                    var flippedOffset = ScreenClampUtility.CalculateOffset(flipped, halfTarget, halfPopup, showParams.Offset);
                    var flippedPos = ScreenClampUtility.ClampToCanvas(basePosition + flippedOffset, popupSize, canvasSize, padding);

                    if (!ScreenClampUtility.IsOutOfBounds(flippedPos, popupSize, canvasSize, padding))
                        finalPos = flippedPos;
                }
            }

            popup.anchoredPosition = finalPos;
        }

        private static Vector2 GetTargetPositionInParentSpace(RectTransform popup, RectTransform target)
        {
            var popupParent = popup.parent as RectTransform;
            if (popupParent == null || popupParent == target)
                return Vector2.zero;

            var targetWorldCenter = target.TransformPoint(target.rect.center);
            var localPoint = popupParent.InverseTransformPoint(targetWorldCenter);
            return new Vector2(localPoint.x, localPoint.y);
        }
    }
}
