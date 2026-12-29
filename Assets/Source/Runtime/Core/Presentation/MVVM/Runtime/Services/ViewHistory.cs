using System.Collections.Generic;
using Core.Abstractions.MVVM.Views;

namespace Core.Presentation.MVVM.Services
{
    internal sealed class ViewHistory
    {
        private readonly Stack<IView> _viewHistory = new();
        private readonly object _sync;

        internal ViewHistory(object sync) => _sync = sync;

        internal bool HasEntries => _viewHistory.Count > 0;
        internal IReadOnlyCollection<IView> Snapshot() => _viewHistory.ToArray();

        internal void Push(IView view)
        {
            lock (_sync)
            {
                if (!_viewHistory.Contains(view)) _viewHistory.Push(view);
            }
        }

        internal bool TryPop(out IView view)
        {
            lock (_sync) return _viewHistory.TryPop(out view);
        }

        internal bool TryPopOrigin(IView origin, IView current)
        {
            if (!ReferenceEquals(origin, current) || _viewHistory.Count == 0 || !ReferenceEquals(origin, _viewHistory.Peek()))
                return false;
            _viewHistory.Pop();
            return true;
        }

        internal void Clear()
        {
            lock (_sync) _viewHistory.Clear();
        }
    }
}
