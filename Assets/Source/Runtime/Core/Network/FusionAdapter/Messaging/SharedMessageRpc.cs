using Fusion;

namespace Core.Network.FusionAdapter.Messaging
{
    internal sealed class SharedMessageRpc : SimulationBehaviour
    {
        private FusionMessenger _messenger;

        internal void Bind(FusionMessenger messenger) => _messenger = messenger;

        internal static void Send(NetworkRunner runner, PlayerRef target, int typeId, byte[] payload, bool authorityOnly)
        {
            if (FitsReliable(payload.Length))
                RPC_ReceiveSmall(runner, target, typeId, payload, authorityOnly);
            else
                RPC_Receive(runner, target, typeId, payload, authorityOnly);
        }

        private const int ReliableRpcPayloadOverhead = 3 * sizeof(int);

        internal static bool FitsReliable(int payloadLength) =>
            payloadLength <= RpcAttribute.MaxPayloadSize - ReliableRpcPayloadOverhead;

        [Rpc(Channel = RpcChannel.ReliableLargeData, TickAligned = false, InvokeLocal = false)]
        private static RpcInvokeInfo RPC_Receive(NetworkRunner runner, [RpcTarget] PlayerRef target, int typeId,
            byte[] payload, bool authorityOnly, RpcInfo info = default) =>
            Receive(runner, info, typeId, payload, authorityOnly);

        [Rpc(Channel = RpcChannel.Reliable, TickAligned = false, InvokeLocal = false)]
        private static RpcInvokeInfo RPC_ReceiveSmall(NetworkRunner runner, [RpcTarget] PlayerRef target, int typeId,
            byte[] payload, bool authorityOnly, RpcInfo info = default) =>
            Receive(runner, info, typeId, payload, authorityOnly);

        private static RpcInvokeInfo Receive(NetworkRunner runner, RpcInfo info, int typeId,
            byte[] payload, bool authorityOnly)
        {
            if (runner.TryGetComponent<SharedMessageRpc>(out var receiver))
                receiver._messenger.ReceiveShared(runner, info.Source, authorityOnly, typeId, payload);
            return default;
        }
    }
}
