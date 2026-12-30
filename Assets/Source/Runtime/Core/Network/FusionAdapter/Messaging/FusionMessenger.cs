using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Core.Network.Abstractions.Messaging;
using Core.Network.Abstractions.Services;
using Core.Network.Abstractions.Types;
using Core.Network.FusionAdapter.Callbacks;
using Core.Network.FusionAdapter.Mapping;
using Core.Network.FusionAdapter.Runner;
using Fusion;
using Fusion.Sockets;
using Newtonsoft.Json;
using ILogger = Core.Abstractions.Services.ILogger;

namespace Core.Network.FusionAdapter.Messaging
{
    /// <summary>
    /// Типизированный обмен сообщениями поверх надёжного канала Fusion.
    /// Не требует NetworkObject и кодогенерации RPC.
    /// </summary>
    public sealed class FusionMessenger : FusionCallbacksBase, INetworkMessenger, IDisposable
    {
        private readonly FusionMessageRouter _router;

        private readonly INetworkRunnerAccessor _accessor;
        private readonly ILogger _logger;
        private readonly NetworkMessageRegistry _registry = new();
        private readonly Dictionary<int, List<Action<NetworkPlayerId, object>>> _handlers = new();

        public FusionMessenger(INetworkRunnerAccessor accessor, ILogger logger)
        {
            _accessor = accessor;
            _logger = logger;
            _router = new FusionMessageRouter(logger, IsCurrent, Dispatch);
            _accessor.RegisterCallbacks(this);
        }

        public void Send<TMessage>(TMessage message, NetworkTarget target) where TMessage : INetworkMessage
        {
            var runner = RequireRunner();
            var typeId = _registry.Register(typeof(TMessage));
            var payload = Encode(message);

            switch (target.Kind)
            {
                case NetworkTargetKind.StateAuthority:
                    _router.SendToStateAuthority(runner, typeId, payload);
                    break;

                case NetworkTargetKind.Player:
                    _router.SendToPlayer(runner, typeId, target.Player, payload, message is IBinaryNetworkMessage);
                    break;

                default:
                    _router.SendToAll(runner, typeId, payload);
                    break;
            }
        }

        public IDisposable Subscribe<TMessage>(Action<NetworkPlayerId, TMessage> handler) where TMessage : INetworkMessage
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            var typeId = _registry.Register(typeof(TMessage));

            if (!_handlers.TryGetValue(typeId, out var list))
            {
                list = new List<Action<NetworkPlayerId, object>>();
                _handlers[typeId] = list;
            }

            void Wrapper(NetworkPlayerId sender, object payload) => handler(sender, (TMessage)payload);

            list.Add(Wrapper);
            return new Subscription(list, Wrapper);
        }

        public void Dispose()
        {
            _handlers.Clear();
        }

        protected override void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
        {
            if (!IsCurrent(runner)) return;
            key.GetInts(out var magic, out var typeId, out var routeCode, out var routeArg);

            if (magic != FusionMessageRouter.ChannelMagic)
            {
                return;
            }

            var payload = data.ToArray();

            if (runner.GameMode == GameMode.Shared)
            {
                if (FusionMessageRouter.IsStream(routeCode) &&
                    _registry.TryResolve(typeId, out var type) && typeof(IBinaryNetworkMessage).IsAssignableFrom(type))
                    ReceiveShared(runner, PlayerRef.FromEncoded(routeArg), false, typeId, payload);
                return;
            }

            switch ((NetworkMessageRoute)routeCode)
            {
                case NetworkMessageRoute.RelayToAll:
                    _router.RelayToAll(runner, typeId, player, payload);
                    Dispatch(runner, typeId, player.ToCore(), payload);
                    break;

                case NetworkMessageRoute.RelayToPlayer:
                    _router.RelayToPlayer(runner, typeId, PlayerRef.FromEncoded(routeArg), payload, player);
                    break;

                default:
                    Dispatch(runner, typeId, FusionMessageRouter.ResolveOrigin(runner, player, routeArg).ToCore(), payload);
                    break;
            }
        }

        internal void ReceiveShared(NetworkRunner runner, PlayerRef source, bool authorityOnly, int typeId, byte[] payload)
        {
            if (!IsCurrent(runner) || runner.GameMode != GameMode.Shared ||
                !source.IsRealPlayer || source == runner.LocalPlayer || !runner.IsPlayerValid(source) ||
                (authorityOnly && !runner.IsSharedModeMasterClient)) return;

            Dispatch(runner, typeId, source.ToCore(), payload);
        }

        private void Dispatch(NetworkRunner runner, int typeId, NetworkPlayerId sender, byte[] payload)
        {
            if (!IsCurrent(runner)) return;
            if (!_handlers.TryGetValue(typeId, out var list) || list.Count == 0)
            {
                return;
            }

            if (!_registry.TryResolve(typeId, out var type))
            {
                _logger.Warn("[Network] Получено сообщение с неизвестным идентификатором {0}", typeId);
                return;
            }

            var message = Decode(payload, type);
            var snapshot = list.ToArray();

            for (var i = 0; i < snapshot.Length; i++)
            {
                if (!IsCurrent(runner)) return;
                snapshot[i](sender, message);
            }
        }

        private static byte[] Encode(INetworkMessage message)
        {
            if (message is not IBinaryNetworkMessage binary)
                return Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(message));

            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            binary.Write(writer);
            writer.Flush();
            return stream.ToArray();
        }

        private static object Decode(byte[] payload, Type type)
        {
            if (!typeof(IBinaryNetworkMessage).IsAssignableFrom(type))
                return JsonConvert.DeserializeObject(Encoding.UTF8.GetString(payload), type);

            var message = (IBinaryNetworkMessage)Activator.CreateInstance(type);
            using var reader = new BinaryReader(new MemoryStream(payload, false));
            message.Read(reader);
            return message;
        }

        private bool IsCurrent(NetworkRunner runner) =>
            runner != null && ReferenceEquals(runner, _accessor.Runner) && _accessor.IsRunning;


        private NetworkRunner RequireRunner()
        {
            if (!_accessor.IsRunning)
            {
                throw new InvalidOperationException("Отправка сетевого сообщения невозможна: сессия не запущена");
            }

            return _accessor.Runner;
        }

        private sealed class Subscription : IDisposable
        {
            private readonly List<Action<NetworkPlayerId, object>> _list;
            private readonly Action<NetworkPlayerId, object> _handler;

            public Subscription(List<Action<NetworkPlayerId, object>> list, Action<NetworkPlayerId, object> handler)
            {
                _list = list;
                _handler = handler;
            }

            public void Dispose() => _list.Remove(_handler);
        }
    }
}
