using System;
using Core.Abstractions.MVVM.Views;
using Core.Mediator.Abstractions;

namespace Core.Application.Requests.Views
{
    public readonly struct HidePauseRequest : IRequest<Nothing>
    {
        public IView View { get; }

        public HidePauseRequest(IView view) => View = view ?? throw new ArgumentNullException(nameof(view));
    }
}
