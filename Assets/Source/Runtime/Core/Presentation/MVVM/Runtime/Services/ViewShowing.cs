using System;
using Core.Abstractions.MVVM.Factory;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Cysharp.Threading.Tasks;

namespace Core.Presentation.MVVM.Services
{
    internal sealed class ViewShowing
    {
        private readonly IViewFactory _viewFactory;
        private readonly ViewNavigationState _state;
        private readonly ViewSorting _sorting;
        private readonly ViewTransitions _transitions;
        private readonly Action<IView, int, long> _shown;
        private readonly Func<UniTask> _closeAllNonPersistent;
        private readonly Func<IView, UniTask> _hide;

        internal ViewShowing(IViewFactory viewFactory, ViewNavigationState state, ViewSorting sorting,
            ViewTransitions transitions, Action<IView, int, long> shown, Func<UniTask> closeAllNonPersistent, Func<IView, UniTask> hide)
        {
            _viewFactory = viewFactory;
            _state = state;
            _sorting = sorting;
            _transitions = transitions;
            _shown = shown;
            _closeAllNonPersistent = closeAllNonPersistent;
            _hide = hide;
        }

        internal async UniTask<TView> ShowAsync<TView, TViewModel>(bool hideCurrentView)
            where TView : BindableView<TViewModel> where TViewModel : DisposableObject
        {
            var generation = _state.Generation;
            var origin = _state.CurrentView;
            var stamp = _state.Stamp(origin);
            if (hideCurrentView && origin != null && !origin.IsPersistent)
                await _transitions.HideInNavigationAsync(origin, generation, stamp, true);

            var view = await GetOrCreate<TView, TViewModel>(generation);
            return await ActivateAndShow(view, generation);
        }

        internal async UniTask<IView> ShowAsync<TViewModel>(ViewShowParams showParams) where TViewModel : DisposableObject
        {
            var generation = _state.Generation;
            var viewModelType = typeof(TViewModel);
            var effectiveParams = showParams ?? new ViewShowParams();
            var guard = effectiveParams.CanShow;
            var origin = _state.CurrentView;
            var originStamp = _state.Stamp(origin);
            var hideOrigin = effectiveParams.DisplayMode == ViewDisplayMode.Single && origin != null && !origin.IsPersistent;
            if (guard == null && hideOrigin)
                await _transitions.HideInNavigationAsync(origin, generation, originStamp, true);
            _state.ThrowIfCleared(generation);

            var created = !_state.TryGetCached(viewModelType, out var view);
            if (created) view = OwnCreated(await _viewFactory.CreateAsync(viewModelType, effectiveParams), generation);
            var targetStamp = _state.Stamp(view);
            if (guard != null)
            {
                long hidden = 0;
                var accepted = false;
                try
                {
                    if (!CanShow(guard, generation)) return null;
                    if (hideOrigin)
                    {
                        hidden = await _transitions.HideInNavigationAsync(origin, generation, originStamp, true);
                        if (!CanShow(guard, generation)) return null;
                        _state.ThrowIfSuperseded(origin, generation, hidden);
                        if (ReferenceEquals(view, origin)) targetStamp = hidden;
                    }
                    if (!created) _state.ThrowIfSuperseded(view, generation, targetStamp);
                    accepted = true;
                }
                finally
                {
                    if (!accepted)
                    {
                        if (created && _state.TryClaimView(view, generation)) _viewFactory.Destroy(view);
                        if (hidden != 0 && _state.OwnsActivation(origin, generation, hidden) && _state.History.TryPopOrigin(origin, _state.CurrentView))
                            await _transitions.ShowAsync(origin, generation, _state.Restamp(origin));
                    }
                }
            }
            if (created) _state.Cache(viewModelType, view);
            return await ActivateAndShow(view, generation, effectiveParams);
        }

        internal async UniTask<TView> ShowAsync<TView, TViewModel>(ViewShowParams showParams)
            where TView : BindableView<TViewModel> where TViewModel : DisposableObject
        {
            if (showParams == null) throw new ArgumentNullException(nameof(showParams));

            var generation = _state.Generation;
            switch (showParams.DisplayMode)
            {
                case ViewDisplayMode.Single:
                    foreach (var (viewToClose, stamp) in _state.SnapshotNonPersistent())
                        if (_state.OwnsActivation(viewToClose, generation, stamp))
                            await _transitions.HideInNavigationAsync(viewToClose, generation, stamp, true, _state.GetParams(viewToClose), updateCurrent: true);
                    break;

                case ViewDisplayMode.SingleClearAll:
                    await _closeAllNonPersistent();
                    break;

                case ViewDisplayMode.Replace:
                    if (_state.CurrentView is { } viewToReplace)
                        await _transitions.HideInNavigationAsync(viewToReplace, generation, _state.Stamp(viewToReplace), false, showParams, updateCurrent: false);
                    break;
            }

            var view = await GetOrCreate<TView, TViewModel>(generation, showParams);
            return await ActivateAndShow(view, generation, showParams, showParams);
        }

        private bool CanShow(Func<bool> guard, int generation)
        {
            _state.ThrowIfCleared(generation);
            var accepted = guard();
            _state.ThrowIfCleared(generation);
            return accepted;
        }

        private async UniTask<TView> GetOrCreate<TView, TViewModel>(int generation, ViewShowParams showParams = null)
            where TView : BindableView<TViewModel> where TViewModel : DisposableObject
        {
            _state.ThrowIfCleared(generation);
            if (_state.TryGetCached(typeof(TViewModel), out var cached)) return (TView)cached;
            var view = await (showParams == null
                ? _viewFactory.CreateAsync<TView, TViewModel>()
                : _viewFactory.CreateAsync<TView, TViewModel>(showParams));
            _state.Cache(typeof(TViewModel), OwnCreated(view, generation));
            return view;
        }

        private TView OwnCreated<TView>(TView view, int generation) where TView : IView
        {
            if (_state.Generation != generation) _viewFactory.Destroy(view);
            _state.ThrowIfCleared(generation);
            _state.Own(view);
            return view;
        }

        private async UniTask<TView> ActivateAndShow<TView>(TView view, int generation, ViewShowParams parameters = null,
            ViewShowParams animation = null) where TView : IView
        {
            _state.ThrowIfCleared(generation);
            var sortingStamp = _state.Restamp(view);
            _sorting.AssignSortingOrder(view, generation);
            _state.ThrowIfSuperseded(view, generation, sortingStamp);
            var activation = _state.Activate(view, parameters);
            try
            {
                await _transitions.ShowAsync(view, generation, activation, animation);
                _shown(view, generation, activation);
            }
            catch (Exception error) when (_state.OwnsActivation(view, generation, activation))
            {
                try { await _hide(view); }
                catch (Exception cleanupError) { error.Data["ViewShowCleanupException"] = cleanupError; }
                throw;
            }
            if (animation?.OnShown != null && _state.OwnsActivation(view, generation, activation))
                await animation.OnShown.Invoke();
            _state.ThrowIfCleared(generation);
            return view;
        }
    }
}
