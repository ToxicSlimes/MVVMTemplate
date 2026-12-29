using System.Threading;
using Core.Abstractions.Services;
using Core.Application.Commands.Settings;
using Core.Mediator.Abstractions;
using Core.Mediator.Handlers;
using Cysharp.Threading.Tasks;

namespace Core.Application.Handlers.Settings
{
    public sealed class ApplySettingsHandler : IRequestHandler<ApplySettingsCommand, Nothing>
    {
        private readonly ISettingsService _settingsService;

        public ApplySettingsHandler(ISettingsService settingsService)
        {
            _settingsService = settingsService;
        }

        public UniTask<Nothing> Handle(ApplySettingsCommand command, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _settingsService.Apply(command.Model);
            return UniTask.FromResult(Nothing.Value);
        }
    }
}
