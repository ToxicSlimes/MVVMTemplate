using LitMotion;
using LitMotion.Extensions;
using UnityEngine;

namespace Core.Infrastructure.Popup
{
    internal static class PopupMotion
    {
        internal static MotionHandle Fade(CanvasGroup canvasGroup, float from, float to, float duration, Ease ease,
            ref float delay)
        {
            if (canvasGroup == null) return default;
            canvasGroup.alpha = from;
            return LMotion.Create(from, to, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .WithDelay(delay)
                .Bind(alpha =>
                {
                    if (canvasGroup != null)
                        canvasGroup.alpha = alpha;
                });
        }

        internal static MotionHandle Scale(RectTransform rectTransform, float from, float to, float duration, Ease ease,
            ref float delay)
        {
            if (rectTransform == null) return default;
            rectTransform.localScale = Vector3.one * from;
            return LMotion.Create(from, to, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .WithDelay(delay)
                .Bind(s =>
                {
                    if (rectTransform != null)
                        rectTransform.localScale = new Vector3(s, s, 1f);
                });
        }

        internal static MotionHandle MoveOffset(RectTransform rectTransform, Vector2 basePosition, Vector2 from,
            Vector2 to, float duration, Ease ease, float delay)
        {
            if (rectTransform == null) return default;
            return LMotion.Create(from, to, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .WithDelay(delay)
                .Bind(offset =>
                {
                    if (rectTransform != null)
                        rectTransform.anchoredPosition = basePosition + offset;
                });
        }

        internal static MotionHandle Punch(RectTransform rectTransform, Vector3 strength, float duration, int frequency,
            float dampingRatio, float delay)
        {
            if (rectTransform == null) return default;
            return LMotion.Punch.Create(Vector3.zero, strength, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithFrequency(frequency)
                .WithDampingRatio(dampingRatio)
                .WithDelay(delay)
                .BindToLocalPosition(rectTransform);
        }

        internal static MotionHandle Shake(RectTransform rectTransform, Vector3 strength, float duration, int frequency,
            float dampingRatio, float delay)
        {
            if (rectTransform == null) return default;
            return LMotion.Shake.Create(Vector3.zero, strength, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithFrequency(frequency)
                .WithDampingRatio(dampingRatio)
                .WithDelay(delay)
                .BindToLocalPosition(rectTransform);
        }
    }
}
