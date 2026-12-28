using System;
using Core.Abstractions.MVVM.Views;
using Core.Application.Requests.Views;
using Core.Mediator.Abstractions;
using Core.Presentation.MVVM.Views.Pause;
using Cysharp.Threading.Tasks;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Pause
{
    internal sealed class PauseWindow
    {
        private readonly IMediator _mediator;
        private readonly ReactiveProperty<bool> _visible;
        private IView _view;
        private bool _opening;
        private int _invalidating;

        internal bool IsClosing { get; private set; }
        internal bool IsIdle => !_opening && !IsClosing && _invalidating == 0;
        internal int Revision { get; private set; }

        internal PauseWindow(IMediator mediator, ReactiveProperty<bool> visible)
        {
            _mediator = mediator;
            _visible = visible;
        }

        internal async UniTaskVoid Open(Action prepareInput, Func<bool> canPause, Action restoreInput)
        {
            if (_opening) return;
            _opening = true;
            var revision = ++Revision;
            prepareInput();

            try
            {
                _visible.Value = true;
                if (!IsCurrent()) return;
                var view = await _mediator.Send(new ShowPauseRequest());
                if (IsCurrent()) _view = view;
                else await _mediator.Send(new HidePauseRequest(view));
            }
            catch
            {
                if (IsCurrent())
                {
                    restoreInput();
                    _visible.Value = false;
                }
                throw;
            }
            finally
            {
                _opening = false;
            }

            bool IsCurrent() => canPause() && revision == Revision;
        }

        internal void Invalidate() => ++Revision;

        internal int BeginClose()
        {
            var revision = ++Revision;
            IsClosing = true;
            return revision;
        }

        internal void EndClose() => IsClosing = false;

        internal async UniTask HideInvalidated()
        {
            _invalidating++;
            try { await HideCurrent(); }
            finally { _invalidating--; }
        }

        internal async UniTask HideCurrent()
        {
            var view = _view;
            _view = null;
            if (view != null) await _mediator.Send(new HidePauseRequest(view));
            else if (_opening) await _mediator.Send(new HideViewRequest<PauseToolkitView, PauseViewModel>());
        }
    }
}
