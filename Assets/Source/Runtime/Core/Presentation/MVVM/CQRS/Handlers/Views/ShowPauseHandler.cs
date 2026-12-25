using System.Threading;
using Core.Abstractions.MVVM.Services;
using Core.Abstractions.MVVM.Views;
using Core.Application.Requests.Views;
using Core.Mediator.Handlers;
using Core.Presentation.MVVM.ViewModels.Pause;
using Cysharp.Threading.Tasks;

namespace Core.Application.Handlers.Views
{
    public sealed class ShowPauseHandler : IRequestHandler<ShowPauseRequest, IView>
    {
        private readonly IViewService _views;

        public ShowPauseHandler(IViewService views) => _views = views;

        public async UniTask<IView> Handle(ShowPauseRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return await _views.ShowAsync<PauseViewModel>();
            }
            catch
            {
                await _views.HideViewAsync<PauseViewModel>();
                throw;
            }
        }
    }
}
