using System;
using System.Collections.Generic;
using Core.Abstractions.MVVM.Animation;
using Core.Abstractions.MVVM.Factory;
using Core.Abstractions.MVVM.Services;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Cysharp.Threading.Tasks;

namespace Core.Presentation.MVVM.Services
{
    public class ViewService : IViewService
    {
        private readonly IViewFactory _viewFactory;
        private readonly ViewNavigationState _state;
        private readonly ViewSorting _sorting;
        private readonly ViewTransitions _transitions;
        private readonly ViewShowing _showing;

        public event Action<IView> ViewShown;
        public event Action<IView> ViewHidden;

        public ViewService(IViewFactory viewFactory, IViewAnimator viewAnimator)
        {
            _viewFactory = viewFactory ?? throw new ArgumentNullException(nameof(viewFactory));
            if (viewAnimator == null) throw new ArgumentNullException(nameof(viewAnimator));

            var sync = new object();
            _state = new ViewNavigationState(sync);
            _sorting = new ViewSorting(sync, _state);
            _transitions = new ViewTransitions(viewAnimator, _state);
            _showing = new ViewShowing(viewFactory, _state, _sorting, _transitions, NotifyShown, CloseAllNonPersistentAsync, HideAsync);
        }

        public IView CurrentView => _state.CurrentView;
        public IReadOnlyCollection<IView> ViewHistory => _state.History.Snapshot();
        public IReadOnlyCollection<IView> ActiveViews => _state.ActiveViews;

        public UniTask<TView> ShowAsync<TView, TViewModel>(bool hideCurrentView = true)
            where TView : BindableView<TViewModel> where TViewModel : DisposableObject =>
            _showing.ShowAsync<TView, TViewModel>(hideCurrentView);

        public UniTask<IView> ShowAsync<TViewModel>(ViewShowParams showParams = null) where TViewModel : DisposableObject =>
            _showing.ShowAsync<TViewModel>(showParams);

        public UniTask<TView> ShowAsync<TView, TViewModel>(ViewShowParams showParams)
            where TView : BindableView<TViewModel> where TViewModel : DisposableObject =>
            _showing.ShowAsync<TView, TViewModel>(showParams);

        public async UniTask<bool> HideViewAsync<TViewModel>() where TViewModel : DisposableObject
        {
            var view = _state.FindActiveByModel(typeof(TViewModel));
            if (view == null) return false;

            await HideAsync(view);
            return true;
        }

        public TViewModel GetViewModel<TViewModel>() where TViewModel : DisposableObject => _state.GetViewModel<TViewModel>();

        public async UniTask HideAsync<TView>() where TView : IView
        {
            var view = _state.FindActive<TView>();
            if (view != null) await HideAsync(view);
        }

        public async UniTask HideAsync(IView view)
        {
            var generation = _state.Generation;
            if (view == null || !_state.TryDetachForHide(view, generation, out var viewParams, out var destroy, out var stamp)) return;

            try
            {
                try
                {
                    await _transitions.HideAsync(view, generation, stamp, false, viewParams);
                }
                finally
                {
                    if (_state.OwnsActivation(view, generation, stamp)) ReleaseSortingOrder(view);
                }
                Notify(ViewHidden, view, generation, stamp);
            }
            finally
            {
                if (_state.OwnsActivation(view, generation, stamp))
                {
                    _state.FinishHide(view);
                    if (destroy && _state.TryClaimView(view, generation)) _viewFactory.Destroy(view);
                }
            }
            _state.ThrowIfCleared(generation);
        }

        public UniTask HideCurrentAsync() => HideAsync(CurrentView);

        public async UniTask GoBackAsync()
        {
            var generation = _state.Generation;
            if (!_state.History.TryPop(out var previousView)) return;

            var previousStamp = _state.Stamp(previousView);
            var current = CurrentView;
            if (current != null) await HideAsync(current);

            _state.ThrowIfSuperseded(previousView, generation, previousStamp);
            var sortingStamp = _state.Restamp(previousView);
            AssignSortingOrder(previousView);
            _state.ThrowIfSuperseded(previousView, generation, sortingStamp);
            var activation = _state.Activate(previousView);
            await _transitions.ShowAsync(previousView, generation, activation);
            NotifyShown(previousView, generation, activation);
        }

        public async UniTask GoToRootAsync()
        {
            var generation = _state.Generation;
            while (_state.History.HasEntries)
            {
                await GoBackAsync();
                _state.ThrowIfCleared(generation);
            }
        }

        public async UniTask CloseAllNonPersistentAsync()
        {
            var generation = _state.Generation;
            foreach (var (view, stamp) in _state.SnapshotNonPersistent())
            {
                _state.ThrowIfCleared(generation);
                if (_state.Stamp(view) == stamp) await HideAsync(view);
            }
            _state.ThrowIfCleared(generation);
        }

        public void ClearHistory() => _state.History.Clear();
        public bool IsViewActive<TView>() where TView : IView => _state.IsViewActive<TView>();
        public TView GetActiveView<TView>() where TView : IView => _state.GetActiveView<TView>();
        public void ClearCache()
        {
            var views = _state.ClearCache();
            _sorting.Clear();
            List<Exception> errors = null;
            foreach (var view in views)
            {
                try
                {
                    _transitions.StopAnimation(view);
                    if (view is not UnityEngine.Component && view is IUnbindable unbindable) unbindable.Unbind();
                }
                catch (Exception error) { (errors ??= new()).Add(error); }

                try { _viewFactory.Destroy(view); }
                catch (Exception error) { (errors ??= new()).Add(error); }
            }
            if (errors != null) throw new AggregateException(errors);
        }

        private void NotifyShown(IView view, int generation, long stamp) => Notify(ViewShown, view, generation, stamp, requireOwnershipAfterHandler: false);
        private void AssignSortingOrder(IView view) => _sorting.AssignSortingOrder(view, _state.Generation);
        private void ReleaseSortingOrder(IView view) => _sorting.ReleaseSortingOrder(view);

        private void Notify(Action<IView> handlers, IView view, int generation, long stamp, bool requireOwnershipAfterHandler = true)
        {
            _state.ThrowIfSuperseded(view, generation, stamp);
            if (handlers == null) return;
            foreach (Action<IView> handler in handlers.GetInvocationList())
            {
                handler(view);
                if (requireOwnershipAfterHandler) _state.ThrowIfSuperseded(view, generation, stamp);
                else _state.ThrowIfCleared(generation);
            }
        }
    }
}