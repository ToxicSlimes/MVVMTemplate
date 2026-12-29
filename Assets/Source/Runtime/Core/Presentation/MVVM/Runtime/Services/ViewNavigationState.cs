using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;

namespace Core.Presentation.MVVM.Services
{
    internal sealed class ViewNavigationState
    {
        private readonly Stack<IView> _activeViews = new();
        private readonly ConcurrentDictionary<Type, IView> _viewCache = new();
        private readonly HashSet<IView> _ownedViews = new();
        private readonly Dictionary<IView, (long Stamp, ViewShowParams Params)> _activations = new();
        private long _activationStamp;
        private readonly object _sync;
        private IView _currentView;

        internal ViewNavigationState(object sync)
        {
            _sync = sync;
            History = new ViewHistory(sync);
        }

        internal IView CurrentView => _currentView;
        internal int Generation { get; private set; }
        internal ViewHistory History { get; }
        internal IReadOnlyCollection<IView> ActiveViews
        {
            get
            {
                lock (_sync) return _activeViews.ToArray();
            }
        }

        internal bool TryGetCached(Type type, out IView view) => _viewCache.TryGetValue(type, out view);
        internal void Cache(Type type, IView view) => _viewCache[type] = view;
        internal void Own(IView view) => _ownedViews.Add(view);
        internal ViewShowParams GetParams(IView view) => _activations.TryGetValue(view, out var activation) ? activation.Params : null;
        internal long Stamp(IView view) => view != null && _activations.TryGetValue(view, out var active) ? active.Stamp : 0;
        internal TView FindActive<TView>() where TView : IView => _activeViews.OfType<TView>().FirstOrDefault();

        internal bool OwnsActivation(IView view, int generation, long stamp)
        {
            lock (_sync) return Generation == generation && Stamp(view) == stamp;
        }

        internal long Restamp(IView view, ViewShowParams parameters = null)
        {
            if (!_ownedViews.Contains(view)) throw new OperationCanceledException();
            var stamp = ++_activationStamp;
            _activations[view] = (stamp, parameters ?? GetParams(view));
            return stamp;
        }

        internal long Activate(IView view, ViewShowParams showParams = null)
        {
            lock (_sync)
            {
                if (!_activeViews.Contains(view)) _activeViews.Push(view);
                Interlocked.Exchange(ref _currentView, view);
                return Restamp(view, showParams);
            }
        }

        internal (IView View, long Stamp)[] SnapshotNonPersistent() =>
            ActiveViews.Select(view => (View: view, Stamp: Stamp(view))).ToArray().Where(entry => !entry.View.IsPersistent).ToArray();

        internal void RemoveAfterTransition(IView view, bool updateCurrent)
        {
            lock (_sync)
            {
                RemoveActive(view);
                if (updateCurrent && ReferenceEquals(_currentView, view)) UpdateCurrent();
            }
        }

        internal bool TryDetachForHide(IView view, int generation, out ViewShowParams showParams, out bool destroy, out long stamp)
        {
            lock (_sync)
            {
                showParams = null;
                destroy = false;
                stamp = 0;
                if (!_activeViews.Any(active => ReferenceEquals(active, view))) return false;
                var active = Stamp(view);
                var persistent = view.IsPersistent;
                ThrowIfSuperseded(view, generation, active);
                showParams = GetParams(view);
                RemoveActive(view);
                stamp = Restamp(view);
                UpdateCurrent();
                if (!persistent)
                {
                    destroy = true;
                    foreach (var cached in _viewCache)
                    {
                        if (ReferenceEquals(cached.Value, view)) _viewCache.TryRemove(cached.Key, out _);
                    }
                }
                return true;
            }
        }

        internal bool TryClaimView(IView view, int generation)
        {
            lock (_sync) return Generation == generation && _ownedViews.Remove(view);
        }

        private void RemoveActive(IView view)
        {
            var buffer = new Stack<IView>();
            while (_activeViews.Count > 0)
            {
                var top = _activeViews.Pop();
                if (!ReferenceEquals(top, view)) buffer.Push(top);
            }
            while (buffer.Count > 0) _activeViews.Push(buffer.Pop());
            _activations.Remove(view);
        }

        private void UpdateCurrent()
        {
            var newCurrent = _activeViews.Count > 0 ? _activeViews.Peek() : null;
            Interlocked.Exchange(ref _currentView, newCurrent);
        }

        internal IView FindActiveByModel(Type viewModelType)
        {
            lock (_sync)
            {
                return _viewCache.TryGetValue(viewModelType, out var view) && _activeViews.Contains(view) ? view : null;
            }
        }

        internal TViewModel GetViewModel<TViewModel>() where TViewModel : DisposableObject
        {
            lock (_sync) return FindActiveByModel(typeof(TViewModel))?.ViewModel as TViewModel;
        }

        internal bool IsViewActive<TView>() where TView : IView
        {
            lock (_sync) return _activeViews.OfType<TView>().Any();
        }

        internal TView GetActiveView<TView>() where TView : IView
        {
            lock (_sync) return FindActive<TView>();
        }

        internal IView[] ClearCache()
        {
            lock (_sync)
            {
                Generation++;
                var views = _ownedViews.ToArray();
                _ownedViews.Clear();
                _viewCache.Clear();
                _activeViews.Clear();
                _activations.Clear();
                History.Clear();
                UpdateCurrent();
                return views;
            }
        }

        internal void ThrowIfCleared(int generation)
        {
            if (Generation != generation) throw new OperationCanceledException();
        }

        internal void ThrowIfSuperseded(IView view, int generation, long stamp)
        {
            if (!OwnsActivation(view, generation, stamp)) throw new OperationCanceledException();
        }

        internal void FinishHide(IView view) => _activations.Remove(view);
    }
}
