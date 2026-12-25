using System.Threading;
using Core.Abstractions.MVVM.Services;
using Core.Application.Requests.Views;
using Core.Mediator.Abstractions;
using Core.Mediator.Handlers;
using Cysharp.Threading.Tasks;

namespace Core.Application.Handlers.Views
{
    public sealed class HidePauseHandler : IRequestHandler<HidePauseRequest, Nothing>
    {
        private readonly IViewService _views;

        public HidePauseHandler(IViewService views) => _views = views;

        public async UniTask<Nothing> Handle(HidePauseRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            await _views.HideAsync(request.View);
            return Nothing.Value;
        }
    }
}
