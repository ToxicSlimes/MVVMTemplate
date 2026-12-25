using System;
using Core.Mediator.Abstractions;

namespace Core.Application.Notifications.Player
{
    public readonly struct GameplayActivityChangedNotification : INotification
    {
        public bool Active { get; }
        public Action<Func<bool>> ObservePauseIdle { get; }

        public GameplayActivityChangedNotification(bool active) : this(active, null) { }

        public GameplayActivityChangedNotification(bool active, Action<Func<bool>> observePauseIdle)
        {
            Active = active;
            ObservePauseIdle = observePauseIdle;
        }
    }
}
