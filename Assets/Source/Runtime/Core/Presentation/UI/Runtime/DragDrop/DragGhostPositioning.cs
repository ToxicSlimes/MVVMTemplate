using UnityEngine;
using UnityEngine.EventSystems;

namespace Core.Presentation.UI.DragDrop
{
    internal static class DragGhostPositioning
    {
        internal static void UpdateGhostPosition(RectTransform ghost, Canvas rootCanvas, PointerEventData eventData)
        {
            if (rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                ghost.position = (Vector3)eventData.position;
            }
            else
            {
                RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    rootCanvas.GetComponent<RectTransform>(),
                    eventData.position,
                    eventData.pressEventCamera,
                    out var worldPoint);
                ghost.position = worldPoint;
            }
        }

        internal static Canvas GetRootCanvas(Component source)
        {
            var canvas = source.GetComponentInParent<Canvas>();
            while (canvas != null && !canvas.isRootCanvas)
            {
                var parent = canvas.transform.parent;
                canvas = parent != null ? parent.GetComponentInParent<Canvas>() : null;
            }
            return canvas;
        }
    }
}
