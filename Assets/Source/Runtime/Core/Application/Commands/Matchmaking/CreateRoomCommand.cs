using System;
using Core.Mediator.Abstractions;

namespace Core.Application.Commands.Matchmaking
{
    /// <summary>
    /// Исход не возвращается: он ложится в модель лобби статусом и кодом комнаты. Иначе
    /// вызывающему из UI пришлось бы знать сетевые типы.
    /// </summary>
    public readonly struct CreateRoomCommand : IRequest<Nothing>
    {
        public readonly string Nickname;
        public readonly Action<string> OnStartingRoom;

        public CreateRoomCommand(string nickname)
            : this(nickname, null)
        {
        }

        public CreateRoomCommand(string nickname, Action<string> onStartingRoom)
        {
            Nickname = nickname;
            OnStartingRoom = onStartingRoom;
        }
    }
}
