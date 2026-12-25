using System.Threading;
using Core.Application.Notifications.Player;
using Core.Mediator.Handlers;
using Cysharp.Threading.Tasks;

namespace Core.Presentation.MVVM.ViewModels.Pause
{
    public sealed class GameplayActivityChangedHandler : INotificationHandler<GameplayActivityChangedNotification>
    {
        private readonly PauseViewModel _pause;

        public GameplayActivityChangedHandler(PauseViewModel pause) => _pause = pause;

        public UniTask Handle(GameplayActivityChangedNotification notification, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _pause.SetGameplayActive(notification.Active);
            return UniTask.CompletedTask;
        }
    }
}
