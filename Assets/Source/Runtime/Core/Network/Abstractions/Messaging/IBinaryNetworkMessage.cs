using System.IO;

namespace Core.Network.Abstractions.Messaging
{
    /// <summary>
    /// Сообщение с собственной двоичной кодировкой вместо JSON.
    /// В Shared крупное адресное сообщение идёт потоком данных, а не через очередь RPC.
    /// Порядок доставки таких сообщений не гарантирован.
    /// </summary>
    public interface IBinaryNetworkMessage : INetworkMessage
    {
        void Write(BinaryWriter writer);

        void Read(BinaryReader reader);
    }
}
