using System;

namespace Core.Network.Abstractions.Types
{
    public readonly struct NetworkStartRequest
    {
        public readonly NetworkMode Mode;
        public readonly string SessionName;
        public readonly int PlayerCount;
        public readonly string ScenePath;
        public readonly bool IsVisible;
        public readonly bool IsOpen;
        public readonly byte[] ConnectionToken;
        public readonly Func<byte[], bool> AcceptConnection;
        public readonly bool? EnableClientSessionCreation;
        public readonly Action<NetworkPlayerId, byte[]> PlayerConnected;

        public NetworkStartRequest(
            NetworkMode mode,
            string sessionName = null,
            int playerCount = 0,
            string scenePath = null,
            bool isVisible = true,
            bool isOpen = true,
            byte[] connectionToken = null,
            Func<byte[], bool> acceptConnection = null,
            bool? enableClientSessionCreation = null,
            Action<NetworkPlayerId, byte[]> playerConnected = null)
        {
            Mode = mode;
            SessionName = sessionName;
            PlayerCount = playerCount;
            ScenePath = scenePath;
            IsVisible = isVisible;
            IsOpen = isOpen;
            ConnectionToken = connectionToken;
            AcceptConnection = acceptConnection;
            EnableClientSessionCreation = enableClientSessionCreation;
            PlayerConnected = playerConnected;
        }

        public override string ToString() => $"StartRequest({Mode}, {SessionName ?? "auto"})";
    }
}
