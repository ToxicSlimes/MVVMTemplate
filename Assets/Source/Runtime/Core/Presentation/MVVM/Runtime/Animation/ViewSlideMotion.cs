using Core.Abstractions.MVVM.Views;
using LitMotion;
using UnityEngine;

namespace Core.Presentation.MVVM.Animation
{
    internal static class ViewSlideMotion
    {
        internal static MotionHandle AnimateSlideIn(Component component, ViewTransitionStyle style, float duration, bool useBounce = false)
        {
            var rectTransform = component.GetComponent<RectTransform>();
            if (rectTransform == null)
                return default;

            var startPosition = GetOffscreenPosition(rectTransform, style);
            var endPosition = Vector2.zero;

            rectTransform.anchoredPosition = startPosition;

            var ease = useBounce ? Ease.OutBack : Ease.OutCubic;

            return LMotion.Create(startPosition, endPosition, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .WithOnComplete(() => rectTransform.anchoredPosition = endPosition)
                .Bind(pos => rectTransform.anchoredPosition = pos);
        }

        internal static MotionHandle AnimateSlideOut(Component component, ViewTransitionStyle style, float duration, bool useBounce = false)
        {
            var rectTransform = component.GetComponent<RectTransform>();
            if (rectTransform == null)
                return default;

            var startPosition = rectTransform.anchoredPosition;
            var endPosition = GetOffscreenPosition(rectTransform, style);

            var ease = useBounce ? Ease.InBack : Ease.InCubic;

            return LMotion.Create(startPosition, endPosition, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .WithOnComplete(() => rectTransform.anchoredPosition = endPosition)
                .Bind(pos => rectTransform.anchoredPosition = pos);
        }

        private static Vector2 GetOffscreenPosition(RectTransform rectTransform, ViewTransitionStyle style)
        {
            var offset = Vector2.zero;
            var rect = rectTransform.rect;

            if (style.HasFlag(ViewTransitionStyle.SlideUp))
                offset.y -= rect.height + 100f;

            if (style.HasFlag(ViewTransitionStyle.SlideDown))
                offset.y += rect.height + 100f;

            if (style.HasFlag(ViewTransitionStyle.SlideLeft))
                offset.x += rect.width + 100f;

            if (style.HasFlag(ViewTransitionStyle.SlideRight))
                offset.x -= rect.width + 100f;

            return offset;
        }

        internal static bool HasSlideFlag(ViewTransitionStyle style)
        {
            return style.HasFlag(ViewTransitionStyle.SlideUp) ||
                   style.HasFlag(ViewTransitionStyle.SlideDown) ||
                   style.HasFlag(ViewTransitionStyle.SlideLeft) ||
                   style.HasFlag(ViewTransitionStyle.SlideRight);
        }
    }
}
