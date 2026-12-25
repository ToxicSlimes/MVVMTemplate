using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Core.Abstractions.MVVM.Services;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Core.Mediator.Handlers;
using Cysharp.Threading.Tasks;
using Core.Application.Requests.Views;

namespace Core.Application.Handlers.Views
{
    public sealed class ShowViewRequestHandler<TView, TViewModel>
        : IRequestHandler<ShowViewRequest<TView, TViewModel>, bool>
        where TView : class, IView
        where TViewModel : DisposableObject
    {
        private readonly IViewService _viewService;

        public ShowViewRequestHandler(IViewService viewService)
        {
            _viewService = viewService;
        }

        public async UniTask<bool> Handle(
            ShowViewRequest<TView, TViewModel> request,
            CancellationToken ct)
        {
            if (request.WhileShown != null)
                return await ShowForOperation(request, ct);

            if (request.CanKeepView == null)
            {
                await _viewService.ShowAsync<TViewModel>();
                return true;
            }

            if (ct.IsCancellationRequested || !request.CanKeepView())
                return false;

            var origin = _viewService.CurrentView;
            var active = _viewService.ActiveViews;
            var shown = new List<IView>();
            var originHidden = false;
            void OnShown(IView view) => shown.Add(view);
            void OnHidden(IView view)
            {
                if (ReferenceEquals(view, origin))
                    originHidden = true;
            }

            _viewService.ViewShown += OnShown;
            _viewService.ViewHidden += OnHidden;
            IView opened;
            bool OwnsNavigation() => !originHidden && shown.Count == 0 && ReferenceEquals(origin, _viewService.CurrentView);
            var parameters = new ViewShowParams { CanShow = () => OwnsNavigation() && !ct.IsCancellationRequested && request.CanKeepView() };
            try
            {
                opened = await _viewService.ShowAsync<TViewModel>(parameters);
                if (opened == null) return OwnsNavigation() && !ct.IsCancellationRequested;
            }
            finally
            {
                parameters.CanShow = null;
                _viewService.ViewShown -= OnShown;
                _viewService.ViewHidden -= OnHidden;
            }

            var isCurrent = ReferenceEquals(_viewService.CurrentView, opened);
            var navigatedAway = originHidden || !isCurrent || shown.Any(view => !ReferenceEquals(view, opened)) ||
                _viewService.ActiveViews.Any(view =>
                !ReferenceEquals(view, opened) && !active.Any(previous => ReferenceEquals(previous, view)));
            if (!navigatedAway && !ct.IsCancellationRequested && request.CanKeepView())
                return true;

            if (!navigatedAway && origin != null && ReferenceEquals(_viewService.ViewHistory.FirstOrDefault(), origin))
                await _viewService.GoBackAsync();
            else
                await _viewService.HideAsync(opened);

            return !navigatedAway && !ct.IsCancellationRequested;
        }

        private async UniTask<bool> ShowForOperation(ShowViewRequest<TView, TViewModel> request, CancellationToken ct)
        {
            var origin = _viewService.CurrentView;
            var shown = new List<IView>();
            IView opened = null;
            var closed = false;
            var lostNavigation = false;
            Exception failure = null;
            void OnShown(IView view) => shown.Add(view);
            void OnHidden(IView view)
            {
                if (ReferenceEquals(view, origin))
                    lostNavigation = true;
            }
            bool OwnsNavigation() => !lostNavigation &&
                ReferenceEquals(_viewService.CurrentView, closed ? origin : opened ?? origin) &&
                !shown.Any(view => !ReferenceEquals(view, opened));

            var parameters = request.Parameters;
            parameters.CanShow = () => OwnsNavigation() && !ct.IsCancellationRequested && request.CanKeepView();
            _viewService.ViewShown += OnShown;
            _viewService.ViewHidden += OnHidden;
            try
            {
                opened = await _viewService.ShowAsync<TViewModel>(parameters);
                if (opened == null || !OwnsNavigation() || ct.IsCancellationRequested)
                    return false;

                await request.WhileShown(OwnsNavigation);
                return true;
            }
            catch (Exception error)
            {
                failure = error;
                throw;
            }
            finally
            {
                lostNavigation |= !OwnsNavigation();
                closed = true;
                parameters.CanShow = null;
                try
                {
                    if (opened != null)
                        await _viewService.HideAsync(opened);
                }
                catch (Exception closeError) when (failure != null)
                {
                    failure.Data["ConnectingOverlayCloseException"] = closeError;
                }
                finally
                {
                    _viewService.ViewShown -= OnShown;
                    _viewService.ViewHidden -= OnHidden;
                }
            }
        }
    }
}
