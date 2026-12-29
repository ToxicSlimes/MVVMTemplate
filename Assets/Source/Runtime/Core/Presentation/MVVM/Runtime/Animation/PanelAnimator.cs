using System;
using System.Collections.Generic;
using System.Linq;
using Core.Abstractions.MVVM.Animation;
using Core.Abstractions.MVVM.Views;
using Cysharp.Threading.Tasks;
using LitMotion;
using UnityEngine;

namespace Core.Presentation.MVVM.Animation
{
    [DisallowMultipleComponent]
    public class PanelAnimator : MonoBehaviour, IPanelAnimator
    {
        [SerializeField] private string _panelId;
        [SerializeField] private int _order;

        [Header("Transition (inline or preset)")]
        [SerializeField] private PanelTransitionPreset _preset;

        [Header("Inline Config (used when no preset)")]
        [SerializeField] private ViewTransitionStyle _showTransition = ViewTransitionStyle.Fade;
        [SerializeField] private float _showDuration = 0.25f;
        [SerializeField] private float _showDelay;
        [SerializeField] private Ease _showEase = Ease.OutQuad;

        [SerializeField] private ViewTransitionStyle _hideTransition = ViewTransitionStyle.Fade;
        [SerializeField] private float _hideDuration = 0.2f;
        [SerializeField] private float _hideDelay;
        [SerializeField] private Ease _hideEase = Ease.InQuad;

        [SerializeField, Range(0f, 2f)] private float _slideOffset = 1f;

        public string PanelId => string.IsNullOrEmpty(_panelId) ? gameObject.name : _panelId;
        public int Order => _order;
        public bool IsAnimating => _motion.IsAnimating;

        private readonly PanelMotion _motion = new();
        private readonly List<IAnimationHook> _hooks = new();

        private ViewTransitionStyle ShowStyle => _preset != null ? _preset.ShowTransition : _showTransition;
        private float ShowDuration => _preset != null ? _preset.ShowDuration : _showDuration;
        private float ShowDelay => _preset != null ? _preset.ShowDelay : _showDelay;
        private Ease ShowEase => _preset != null ? _preset.ShowEase : _showEase;
        private ViewTransitionStyle HideStyle => _preset != null ? _preset.HideTransition : _hideTransition;
        private float HideDuration => _preset != null ? _preset.HideDuration : _hideDuration;
        private float HideDelay => _preset != null ? _preset.HideDelay : _hideDelay;
        private Ease HideEase => _preset != null ? _preset.HideEase : _hideEase;

        private void Awake()
        {
            _motion.Initialize(this);
        }

        public void AddHook(IAnimationHook hook)
        {
            _hooks.Add(hook);
        }

        public void RemoveHook(IAnimationHook hook)
        {
            _hooks.Remove(hook);
        }

        public void ClearHooks()
        {
            _hooks.Clear();
        }

        public async UniTask PlayShowAsync()
        {
            StopImmediate();
            _motion.CaptureOriginalPosition();

            await RunHooksAsync(AnimationPhase.BeforeShow);

            if (ShowDelay > 0)
                await UniTask.Delay(TimeSpan.FromSeconds(ShowDelay), ignoreTimeScale: true, cancellationToken: destroyCancellationToken);

            var tasks = new List<UniTask>();

            if (ShowStyle.HasFlag(ViewTransitionStyle.Fade))
                tasks.Add(_motion.AnimateFade(0f, 1f, ShowDuration, ShowEase));

            if (PanelMotion.HasSlideFlag(ShowStyle))
                tasks.Add(_motion.AnimateSlideIn(ShowStyle, ShowDuration, ShowEase, _preset, _slideOffset));

            if (ShowStyle.HasFlag(ViewTransitionStyle.Scale))
                tasks.Add(_motion.AnimateScale(this, 0f, 1f, ShowDuration, ShowStyle.HasFlag(ViewTransitionStyle.Bounce) ? Ease.OutBack : ShowEase));

            if (ShowStyle == ViewTransitionStyle.None)
            {
                _motion.CanvasGroup.alpha = 1f;
                _motion.CanvasGroup.interactable = true;
                _motion.CanvasGroup.blocksRaycasts = true;
            }

            if (tasks.Count > 0)
                await UniTask.WhenAll(tasks);

            _motion.CanvasGroup.interactable = true;
            _motion.CanvasGroup.blocksRaycasts = true;

            await RunHooksAsync(AnimationPhase.AfterShow);
        }

        public async UniTask PlayHideAsync()
        {
            StopImmediate();

            await RunHooksAsync(AnimationPhase.BeforeHide);

            if (HideDelay > 0)
                await UniTask.Delay(TimeSpan.FromSeconds(HideDelay), ignoreTimeScale: true, cancellationToken: destroyCancellationToken);

            _motion.CanvasGroup.interactable = false;

            var tasks = new List<UniTask>();

            if (HideStyle.HasFlag(ViewTransitionStyle.Fade))
                tasks.Add(_motion.AnimateFade(1f, 0f, HideDuration, HideEase));

            if (PanelMotion.HasSlideFlag(HideStyle))
                tasks.Add(_motion.AnimateSlideOut(HideStyle, HideDuration, HideEase, _preset, _slideOffset));

            if (HideStyle.HasFlag(ViewTransitionStyle.Scale))
                tasks.Add(_motion.AnimateScale(this, 1f, 0f, HideDuration, HideStyle.HasFlag(ViewTransitionStyle.Bounce) ? Ease.InBack : HideEase));

            if (HideStyle == ViewTransitionStyle.None)
            {
                _motion.CanvasGroup.alpha = 0f;
                _motion.CanvasGroup.blocksRaycasts = false;
            }

            if (tasks.Count > 0)
                await UniTask.WhenAll(tasks);

            _motion.CanvasGroup.blocksRaycasts = false;

            await RunHooksAsync(AnimationPhase.AfterHide);
        }

        public void StopImmediate() => _motion.StopImmediate();

        public void ResetToHiddenState() => _motion.ResetToHiddenState();

        public void ResetToShownState() => _motion.ResetToShownState(this);

        private async UniTask RunHooksAsync(AnimationPhase phase)
        {
            var phaseHooks = _hooks
                .Where(h => h.Phase == phase)
                .OrderBy(h => h.Priority)
                .ToList();

            var fireAndForget = new List<UniTask>();

            foreach (var hook in phaseHooks)
            {
                if (hook.IsBlocking)
                    await hook.ExecuteAsync();
                else
                    fireAndForget.Add(hook.ExecuteAsync());
            }

            if (fireAndForget.Count > 0)
                UniTask.WhenAll(fireAndForget).Forget();
        }

        private void OnDestroy()
        {
            StopImmediate();
        }
    }
}
