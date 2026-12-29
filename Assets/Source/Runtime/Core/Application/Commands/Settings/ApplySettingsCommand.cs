using Core.Abstractions.MVVM.Models.Settings;
using Core.Mediator.Abstractions;

namespace Core.Application.Commands.Settings
{
    public readonly struct ApplySettingsCommand : IRequest<Nothing>
    {
        public ISettingsModel Model { get; }

        public ApplySettingsCommand(ISettingsModel model)
        {
            Model = model;
        }
    }
}
