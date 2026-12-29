using System.Collections.Generic;
using System.Linq;
using Core.Abstractions.MVVM.Views;
using Cysharp.Threading.Tasks;
using LitMotion;
using UnityEngine;

namespace Core.Presentation.MVVM.Animation
{
    internal sealed class PanelMotion
    {
        private readonly List<MotionHandle> _activeHandles = new();
        internal CanvasGroup CanvasGroup { get; private set; }
        internal bool IsAnimating => _activeHandles.Count > 0 && _activeHandles.Any(h => h.IsActive());

        private RectTransform _rect;
        private Vector2 _originalPosition;
        private bool _positionCaptured;

        internal void Initialize(Component panel)
        {
            _rect = panel.GetComponent<RectTransform>();
            CanvasGroup = panel.GetComponent<CanvasGroup>();
            if (CanvasGroup == null)
                CanvasGroup = panel.gameObject.AddComponent<CanvasGroup>();

            CaptureOriginalPosition();
        }

        internal void StopImmediate()
        {
            foreach (var handle in _activeHandles)
            {
                if (handle.IsActive())
                    handle.Cancel();
            }
            _activeHandles.Clear();
        }

        internal void ResetToHiddenState()
        {
            StopImmediate();
            CanvasGroup.alpha = 0f;
            CanvasGroup.interactable = false;
            CanvasGroup.blocksRaycasts = false;
        }

        internal void ResetToShownState(Component panel)
        {
            StopImmediate();
            if (_rect != null && _positionCaptured)
                _rect.anchoredPosition = _originalPosition;
            panel.transform.localScale = Vector3.one;
            CanvasGroup.alpha = 1f;
            CanvasGroup.interactable = true;
            CanvasGroup.blocksRaycasts = true;
        }

        internal void CaptureOriginalPosition()
        {
            if (_rect != null && !_positionCaptured)
            {
                _originalPosition = _rect.anchoredPosition;
                _positionCaptured = true;
            }
        }

        internal UniTask AnimateFade(float from, float to, float duration, Ease ease)
        {
            CanvasGroup.alpha = from;
            var handle = LMotion.Create(from, to, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .Bind(a => { if (CanvasGroup != null) CanvasGroup.alpha = a; });
            _activeHandles.Add(handle);
            return handle.ToUniTask();
        }

        internal UniTask AnimateScale(Component panel, float from, float to, float duration, Ease ease)
        {
            panel.transform.localScale = Vector3.one * from;
            var handle = LMotion.Create(from, to, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .Bind(s => panel.transform.localScale = Vector3.one * s);
            _activeHandles.Add(handle);
            return handle.ToUniTask();
        }

        internal UniTask AnimateSlideIn(ViewTransitionStyle style, float duration, Ease ease, PanelTransitionPreset preset, float slideOffset)
        {
            if (_rect == null) return UniTask.CompletedTask;

            var offset = GetSlideOffset(style, preset, slideOffset);
            _rect.anchoredPosition = _originalPosition + offset;

            var handle = LMotion.Create(_rect.anchoredPosition, _originalPosition, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .Bind(p => { if (_rect != null) _rect.anchoredPosition = p; });
            _activeHandles.Add(handle);
            return handle.ToUniTask();
        }

        internal UniTask AnimateSlideOut(ViewTransitionStyle style, float duration, Ease ease, PanelTransitionPreset preset, float slideOffset)
        {
            if (_rect == null) return UniTask.CompletedTask;

            var target = _originalPosition + GetSlideOffset(style, preset, slideOffset);

            var handle = LMotion.Create(_rect.anchoredPosition, target, duration)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithEase(ease)
                .Bind(p => { if (_rect != null) _rect.anchoredPosition = p; });
            _activeHandles.Add(handle);
            return handle.ToUniTask();
        }

        private Vector2 GetSlideOffset(ViewTransitionStyle style, PanelTransitionPreset preset, float slideOffset)
        {
            var offset = Vector2.zero;
            var rect = _rect.rect;
            var multiplier = preset != null ? preset.SlideOffset : slideOffset;

            if (style.HasFlag(ViewTransitionStyle.SlideUp))
                offset.y -= (rect.height + 50f) * multiplier;
            if (style.HasFlag(ViewTransitionStyle.SlideDown))
                offset.y += (rect.height + 50f) * multiplier;
            if (style.HasFlag(ViewTransitionStyle.SlideLeft))
                offset.x -= (rect.width + 50f) * multiplier;
            if (style.HasFlag(ViewTransitionStyle.SlideRight))
                offset.x += (rect.width + 50f) * multiplier;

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
