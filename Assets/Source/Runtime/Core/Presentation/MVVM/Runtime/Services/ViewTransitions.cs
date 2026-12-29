using Core.Abstractions.MVVM.Animation;
using Core.Abstractions.MVVM.Views;
using Core.Presentation.MVVM.Animation;
using Cysharp.Threading.Tasks;

namespace Core.Presentation.MVVM.Services
{
    internal sealed class ViewTransitions
    {
        private readonly IViewAnimator _viewAnimator;
        private readonly ViewNavigationState _state;

        internal ViewTransitions(IViewAnimator viewAnimator, ViewNavigationState state)
        {
            _viewAnimator = viewAnimator;
            _state = state;
        }

        internal void StopAnimation(IView view) => _viewAnimator.StopAnimation(view);

        internal async UniTask<long> HideInNavigationAsync(IView view, int generation, long previousStamp, bool addToHistory,
            ViewShowParams showParams = null, bool? updateCurrent = null)
        {
            _state.ThrowIfSuperseded(view, generation, previousStamp);
            var stamp = _state.Restamp(view);
            await HideAsync(view, generation, stamp, addToHistory, showParams);
            _state.ThrowIfSuperseded(view, generation, stamp);
            if (updateCurrent.HasValue) _state.RemoveAfterTransition(view, updateCurrent.Value);
            return stamp;
        }

        internal async UniTask HideAsync(IView view, int generation, long stamp, bool addToHistory, ViewShowParams showParams)
        {
            _state.ThrowIfSuperseded(view, generation, stamp);
            _viewAnimator.StopAnimation(view);
            _state.ThrowIfSuperseded(view, generation, stamp);
            if (showParams?.OnHidden != null)
            {
                await showParams.OnHidden.Invoke();
            }
            _state.ThrowIfSuperseded(view, generation, stamp);

            if (addToHistory)
            {
                _state.History.Push(view);
            }

            if (showParams != null && showParams.TransitionStyle != ViewTransitionStyle.None)
            {
                await _viewAnimator.AnimateHideAsync(view, showParams.TransitionStyle, showParams.AnimationDuration);
            }
            _state.ThrowIfSuperseded(view, generation, stamp);

            switch (view)
            {
                case IHideable hideable:
                    await hideable.HideAsync();
                    break;

                case UnityEngine.Component component:
                    component.gameObject.SetActive(false);
                    break;
            }
            _state.ThrowIfSuperseded(view, generation, stamp);
        }

        internal async UniTask ShowAsync(IView view, int generation, long stamp, ViewShowParams showParams = null)
        {
            _state.ThrowIfSuperseded(view, generation, stamp);
            _viewAnimator.StopAnimation(view);
            _state.ThrowIfSuperseded(view, generation, stamp);
            if (showParams != null)
            {
                await _viewAnimator.AnimateShowAsync(view, showParams.TransitionStyle, showParams.AnimationDuration);
            }
            _state.ThrowIfSuperseded(view, generation, stamp);
            if (_viewAnimator is ViewAnimator animator && (showParams == null || !showParams.TransitionStyle.HasFlag(ViewTransitionStyle.Fade)))
            {
                animator.RestoreFade(view);
                _state.ThrowIfSuperseded(view, generation, stamp);
            }

            switch (view)
            {
                case IShowable showable:
                    await showable.ShowAsync();
                    break;

                case UnityEngine.Component component:
                    component.gameObject.SetActive(true);
                    break;
            }

            _state.ThrowIfSuperseded(view, generation, stamp);
        }
    }
}
