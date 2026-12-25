using Core.Mediator.Abstractions;

namespace Core.Application.Commands.Common
{
    public readonly struct QuitApplicationCommand : IRequest<Nothing> { }
}
