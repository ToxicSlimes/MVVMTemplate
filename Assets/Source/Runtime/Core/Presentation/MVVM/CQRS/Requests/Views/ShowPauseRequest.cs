using Core.Abstractions.MVVM.Views;
using Core.Mediator.Abstractions;

namespace Core.Application.Requests.Views
{
    public readonly struct ShowPauseRequest : IRequest<IView> { }
}
