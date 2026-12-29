using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Core.Abstractions.MVVM.Animation;
using Core.Abstractions.MVVM.Views;
using Cysharp.Threading.Tasks;
using LitMotion;
using UnityEngine;

namespace Core.Presentation.MVVM.Animation
{
    public class ViewAnimator : IViewAnimator
    {
        private const float DefaultShowDuration = 0.25f;
        private const float DefaultHideDuration = 0.2f;

        private readonly Dictionary<IView, List<MotionHandle>> _activeAnimations = new();
        private readonly ConditionalWeakTable<IView, CanvasGroup> _pendingFadeRestore = new();

        public UniTask AnimateShowAsync(IView view, ViewTransitionStyle transitionStyle, float? duration = null) =>
            AnimateAsync(view, transitionStyle, duration ?? DefaultShowDuration, showing: true);

        public UniTask AnimateHideAsync(IView view, ViewTransitionStyle transitionStyle, float? duration = null) =>
            AnimateAsync(view, transitionStyle, duration ?? DefaultHideDuration, showing: false);

        private async UniTask AnimateAsync(IView view, ViewTransitionStyle transitionStyle, float duration, bool showing)
        {
            if (view is not Component component)
                return;

            if (transitionStyle == ViewTransitionStyle.None)
                return;

            var from = showing ? 0f : 1f;
            var to = showing ? 1f : 0f;
            var handles = new List<MotionHandle>();
            _activeAnimations[view] = handles;

            try
            {
                var tasks = new List<UniTask>();

                if (transitionStyle.HasFlag(ViewTransitionStyle.Fade))
                {
                    var handle = AnimateFade(view, component, from, to, duration, showing ? Ease.OutQuad : Ease.InQuad);
                    handles.Add(handle);
                    tasks.Add(handle.ToUniTask());
                }

                if (HasSlideFlag(transitionStyle))
                {
                    var useBounce = transitionStyle.HasFlag(ViewTransitionStyle.Bounce);
                    var handle = showing ? AnimateSlideIn(component, transitionStyle, duration, useBounce)
                        : AnimateSlideOut(component, transitionStyle, duration, useBounce);
                    handles.Add(handle);
                    tasks.Add(handle.ToUniTask());
                }

                if (transitionStyle.HasFlag(ViewTransitionStyle.Scale))
                {
                    var handle = AnimateScale(component, from, to, duration, showing ? Ease.OutBack : Ease.InCubic);
                    handles.Add(handle);
                    tasks.Add(handle.ToUniTask());
                }

                if (tasks.Count > 0)
                    await UniTask.WhenAll(tasks);
                if (showing && transitionStyle.HasFlag(ViewTransitionStyle.Fade) && OwnsAnimations(view, handles))
                    _pendingFadeRestore.Remove(view);
            }
            finally
            {
                if (OwnsAnimations(view, handles)) _activeAnimations.Remove(view);
            }
        }

        private bool OwnsAnimations(IView view, List<MotionHandle> handles) =>
            _activeAnimations.TryGetValue(view, out var current) && ReferenceEquals(current, handles);

        public void StopAnimation(IView view)
        {
            if (view == null || !_activeAnimations.Remove(view, out var handles))
                return;

            foreach (var handle in handles)
            {
                if (handle.IsActive())
                    handle.Cancel();
            }
        }

        internal void RestoreFade(IView view)
        {
            if (!_pendingFadeRestore.TryGetValue(view, out var group)) return;
            _pendingFadeRestore.Remove(view);
            if (group != null) SetFade(group, 1f);
        }

        private static void SetFade(CanvasGroup group, float alpha)
        {
            group.alpha = alpha;
            group.interactable = alpha > 0.5f;
            group.blocksRaycasts = alpha > 0.5f;
        }

        private MotionHandle AnimateFade(IView view, Component component, float from, float to, float duration, Ease ease)
        {
            var canvasGroup = component.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
                canvasGroup = component.gameObject.AddComponent<CanvasGroup>();

            _pendingFadeRestore.Remove(view);
            _pendingFadeRestore.Add(view, canvasGroup);
            canvasGroup.alpha = from;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = to > 0.5f;

            return LMotion.Create(from, to, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .WithOnComplete(() =>
                {
                    if (canvasGroup != null) SetFade(canvasGroup, to);
                })
                .Bind(alpha =>
                {
                    if (canvasGroup != null)
                        canvasGroup.alpha = alpha;
                });
        }

        private static MotionHandle AnimateScale(Component component, float from, float to, float duration, Ease ease)
        {
            var transform = component.transform;
            transform.localScale = Vector3.one * from;

            return LMotion.Create(from, to, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .WithOnComplete(() => transform.localScale = Vector3.one * to)
                .Bind(s => transform.localScale = Vector3.one * s);
        }

        private static MotionHandle AnimateSlideIn(Component component, ViewTransitionStyle style, float duration, bool useBounce = false)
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

        private static MotionHandle AnimateSlideOut(Component component, ViewTransitionStyle style, float duration, bool useBounce = false)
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

        private static bool HasSlideFlag(ViewTransitionStyle style)
        {
            return style.HasFlag(ViewTransitionStyle.SlideUp) ||
                   style.HasFlag(ViewTransitionStyle.SlideDown) ||
                   style.HasFlag(ViewTransitionStyle.SlideLeft) ||
                   style.HasFlag(ViewTransitionStyle.SlideRight);
        }
    }
}
