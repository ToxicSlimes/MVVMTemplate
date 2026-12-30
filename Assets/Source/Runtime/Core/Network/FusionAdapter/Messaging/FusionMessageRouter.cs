using System;
using Core.Network.Abstractions.Types;
using Core.Network.FusionAdapter.Mapping;
using Fusion;
using Fusion.Sockets;
using ILogger = Core.Abstractions.Services.ILogger;

namespace Core.Network.FusionAdapter.Messaging
{
    internal sealed class FusionMessageRouter
    {
        internal const int ChannelMagic = 0x46534D47;

        private readonly ILogger _logger;
        private readonly Func<NetworkRunner, bool> _isCurrent;
        private readonly Action<NetworkRunner, int, NetworkPlayerId, byte[]> _dispatch;
        private int _streamId;

        internal FusionMessageRouter(ILogger logger, Func<NetworkRunner, bool> isCurrent,
            Action<NetworkRunner, int, NetworkPlayerId, byte[]> dispatch)
        {
            _logger = logger;
            _isCurrent = isCurrent;
            _dispatch = dispatch;
        }

        internal void SendToAll(NetworkRunner runner, int typeId, byte[] payload)
        {
            if (runner.GameMode == GameMode.Shared)
            {
                foreach (var player in runner.ActivePlayers)
                {
                    if (!_isCurrent(runner)) return;
                    if (player.IsRealPlayer && player != runner.LocalPlayer)
                        SharedMessageRpc.Send(runner, player, typeId, payload, false);
                }
            }
            else if (runner.IsServer)
            {
                BroadcastToPeers(runner, typeId, PlayerRef.None, payload, runner.LocalPlayer);
            }
            else
            {
                runner.SendReliableDataToServer(BuildKey(typeId, NetworkMessageRoute.RelayToAll), payload);
            }

            if (_isCurrent(runner)) _dispatch(runner, typeId, runner.LocalPlayer.ToCore(), payload);
        }

        internal void SendToPlayer(NetworkRunner runner, int typeId, NetworkPlayerId targetPlayer, byte[] payload, bool binary)
        {
            var target = targetPlayer.ToFusion();

            if (target == runner.LocalPlayer)
            {
                _dispatch(runner, typeId, runner.LocalPlayer.ToCore(), payload);
                return;
            }

            if (runner.GameMode == GameMode.Shared)
            {
                if (!target.IsRealPlayer) return;
                if (binary && !SharedMessageRpc.FitsReliable(payload.Length))
                    runner.SendReliableDataToPlayer(target,
                        BuildStreamKey(typeId, runner.LocalPlayer, unchecked(++_streamId)), payload);
                else
                    SharedMessageRpc.Send(runner, target, typeId, payload, false);
                return;
            }

            if (runner.IsServer)
            {
                runner.SendReliableDataToPlayer(target, BuildDirectKey(typeId, runner.LocalPlayer), payload);
                return;
            }

            runner.SendReliableDataToServer(
                BuildKey(typeId, NetworkMessageRoute.RelayToPlayer, target.RawEncoded),
                payload);
        }

        internal void SendToStateAuthority(NetworkRunner runner, int typeId, byte[] payload)
        {
            if (runner.GameMode == GameMode.Shared)
            {
                var master = runner.GetMasterClient();
                if (!master.IsRealPlayer) return;
                if (master != runner.LocalPlayer)
                    SharedMessageRpc.Send(runner, master, typeId, payload, true);
                else if (runner.IsSharedModeMasterClient)
                    _dispatch(runner, typeId, master.ToCore(), payload);
                return;
            }

            if (runner.IsServer)
            {
                _dispatch(runner, typeId, runner.LocalPlayer.ToCore(), payload);
                return;
            }

            runner.SendReliableDataToServer(BuildDirectKey(typeId, runner.LocalPlayer), payload);
        }

        internal void RelayToAll(NetworkRunner runner, int typeId, PlayerRef origin, byte[] payload)
        {
            if (!runner.IsServer)
            {
                _logger.Warn("[Network] Ретрансляция запрошена у пира без прав рассылки, сообщение отброшено");
                return;
            }

            BroadcastToPeers(runner, typeId, origin, payload, origin);
        }

        internal void RelayToPlayer(NetworkRunner runner, int typeId, PlayerRef target, byte[] payload, PlayerRef origin)
        {
            if (target == runner.LocalPlayer)
            {
                _dispatch(runner, typeId, origin.ToCore(), payload);
                return;
            }

            runner.SendReliableDataToPlayer(target, BuildDirectKey(typeId, origin), payload);
        }

        private void BroadcastToPeers(NetworkRunner runner, int typeId, PlayerRef excluded, byte[] payload, PlayerRef origin)
        {
            var key = BuildDirectKey(typeId, origin);

            foreach (var player in runner.ActivePlayers)
            {
                if (!_isCurrent(runner)) return;
                if (player == runner.LocalPlayer || player == excluded)
                {
                    continue;
                }

                runner.SendReliableDataToPlayer(player, key, payload);
            }
        }

        private static ReliableKey BuildKey(int typeId, NetworkMessageRoute route, int routeArg = 0) =>
            ReliableKey.FromInts(ChannelMagic, typeId, (int)route, routeArg);

        /// <summary>
        /// В прямом сообщении routeArg несёт исходного отправителя: после ретрансляции
        /// транспортным отправителем становится сервер, и без этого подписчик увидел бы его.
        /// </summary>
        private static ReliableKey BuildDirectKey(int typeId, PlayerRef origin) =>
            BuildKey(typeId, NetworkMessageRoute.Direct, origin.RawEncoded);

        /// <summary>
        /// В Shared колбэк потока сообщает получателя, а не отправителя, поэтому отправитель едет в ключе.
        /// Транспорт его не подтверждает: подлинность содержимого проверяет подписчик.
        /// </summary>
        internal static ReliableKey BuildStreamKey(int typeId, PlayerRef origin, int streamId) =>
            ReliableKey.FromInts(ChannelMagic, typeId, unchecked(streamId << 8) | (int)NetworkMessageRoute.SharedStream, origin.RawEncoded);

        internal static bool IsStream(int routeCode) => (routeCode & 0xFF) == (int)NetworkMessageRoute.SharedStream;

        internal static PlayerRef ResolveOrigin(
            NetworkRunner runner,
            PlayerRef transportSender,
            int routeArg)
        {
            // On the authority, the Fusion transport identity is authoritative.
            // routeArg is only trusted by clients receiving a message relayed by authority.
            if (runner.IsServer)
                return transportSender;

            return runner.GameMode == GameMode.Client || routeArg != 0
                ? PlayerRef.FromEncoded(routeArg)
                : transportSender;
        }
    }
}
