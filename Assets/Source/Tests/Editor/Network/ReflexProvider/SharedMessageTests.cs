using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using Core.Network.Abstractions.Messaging;
using Core.Network.FusionAdapter.Messaging;
using Core.Network.FusionAdapter.Runner;
using Fusion;
using Fusion.Sockets;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Tests.Network.ReflexProvider
{
    public sealed class SharedMessageTests
    {
        private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly int TypeId = new NetworkMessageRegistry().Register(typeof(ProbeMessage));
        private static readonly byte[] Payload = Encoding.UTF8.GetBytes("{\"Value\":17}");
        private static readonly PlayerRef Remote = PlayerRef.FromEncoded(4);

        [TestCase(175, true)]
        [TestCase(500, true)]
        [TestCase(501, false)]
        [TestCase(512, false)]
        [TestCase(174920, false)]
        public void SharedChoosesReliableOnlyWhenFullPayloadFits(int payloadLength, bool expected)
        {
            var rpc = typeof(FusionMessenger).Assembly.GetType("Core.Network.FusionAdapter.Messaging.SharedMessageRpc", true);
            var fits = rpc.GetMethod("FitsReliable", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(fits, Is.Not.Null);
            Assert.That(fits.Invoke(null, new object[] { payloadLength }), Is.EqualTo(expected));
        }

        [Test]
        public void ClientLegacyDirectUsesEncodedZeroRatherThanCallbackSender()
        {
            var runner = CreateRunner(GameMode.Client);
            try
            {
                var accessor = new RunnerAccessor { Runner = runner, IsRunning = true };
                using var messenger = new FusionMessenger(accessor, null);
                var count = 0;
                using var subscription = messenger.Subscribe<ProbeMessage>((sender, message) =>
                {
                    Assert.That(sender.Raw, Is.Zero);
                    Assert.That(message.Value, Is.EqualTo(17));
                    count++;
                });
                var key = ReliableKey.FromInts(0x46534D47, TypeId, (int)NetworkMessageRoute.Direct, 0);
                accessor.Callbacks.OnReliableDataReceived(runner, Remote, key, Payload);
                Assert.That(count, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(runner.gameObject);
            }
        }

        [TestCase(GameMode.Shared, NetworkMessageRoute.Direct, 0)]
        [TestCase(GameMode.Shared, NetworkMessageRoute.RelayToAll, 0)]
        [TestCase(GameMode.Shared, NetworkMessageRoute.RelayToPlayer, 0)]
        [TestCase(GameMode.Client, NetworkMessageRoute.Direct, 1)]
        public void LegacyCallbackOnlyDeliversOutsideShared(GameMode mode, NetworkMessageRoute route, int expectedCount)
        {
            var runner = CreateRunner(mode);
            try
            {
                var accessor = new RunnerAccessor { Runner = runner, IsRunning = true };
                using var messenger = new FusionMessenger(accessor, null);
                var count = 0;
                using var subscription = messenger.Subscribe<ProbeMessage>((sender, message) =>
                {
                    Assert.That(sender.Raw, Is.EqualTo(Remote.RawEncoded));
                    Assert.That(message.Value, Is.EqualTo(17));
                    count++;
                });
                var routeArg = route == NetworkMessageRoute.RelayToPlayer ? runner.LocalPlayer.RawEncoded : Remote.RawEncoded;
                var key = ReliableKey.FromInts(0x46534D47, TypeId, (int)route, routeArg);
                accessor.Callbacks.OnReliableDataReceived(runner, Remote, key, Payload);
                Assert.That(count, Is.EqualTo(expectedCount));
            }
            finally
            {
                Object.DestroyImmediate(runner.gameObject);
            }
        }

        [TestCase(GameMode.Shared, true, true, 4)]
        [TestCase(GameMode.Shared, false, false, 4)]
        [TestCase(GameMode.Client, true, false, 4)]
        [TestCase(GameMode.Shared, true, false, 0)]
        [TestCase(GameMode.Shared, true, false, -1)]
        public void SharedReceiveRejectsInvalidRunnerOrSource(GameMode mode, bool running, bool stale, int source)
        {
            var runner = CreateRunner(mode);
            var replacement = stale ? CreateRunner(mode) : runner;
            try
            {
                using var messenger = new FusionMessenger(new RunnerAccessor { Runner = replacement, IsRunning = running }, null);
                var count = 0;
                using var subscription = messenger.Subscribe<ProbeMessage>((_, _) => count++);
                ReceiveShared(messenger, runner, PlayerRef.FromEncoded(source), false);
                Assert.That(count, Is.Zero);
            }
            finally
            {
                if (stale) Object.DestroyImmediate(replacement.gameObject);
                Object.DestroyImmediate(runner.gameObject);
            }
        }

        [Test]
        public void SharedReceiveDeliversActiveSourceButNotInactiveSourceOrAuthorityRouteToNonMaster()
        {
            var runner = CreateRunner(GameMode.Shared);
            var simulationField = typeof(NetworkRunner).GetField("_simulation", InstancePrivate);
            try
            {
                var type = simulationField.FieldType;
                var simulation = FormatterServices.GetUninitializedObject(type.GetNestedType("Server", BindingFlags.NonPublic | BindingFlags.Public));
                var players = new HashSet<PlayerRef> { Remote };
                type.GetField("_players", InstancePrivate).SetValue(simulation, players);
                simulationField.SetValue(runner, simulation);

                using var messenger = new FusionMessenger(new RunnerAccessor { Runner = runner, IsRunning = true }, null);
                var count = 0;
                using var subscription = messenger.Subscribe<ProbeMessage>((sender, message) =>
                {
                    Assert.That(sender.Raw, Is.EqualTo(Remote.RawEncoded));
                    Assert.That(message.Value, Is.EqualTo(17));
                    count++;
                });
                Assert.That(runner.IsPlayerValid(Remote), Is.True);
                Assert.That(runner.IsSharedModeMasterClient, Is.False);
                ReceiveShared(messenger, runner, Remote, false);
                Assert.That(count, Is.EqualTo(1));

                ReceiveShared(messenger, runner, Remote, true);
                Assert.That(count, Is.EqualTo(1));

                Assert.That(players.Remove(Remote), Is.True);
                Assert.That(runner.IsPlayerValid(Remote), Is.False);
                ReceiveShared(messenger, runner, Remote, false);
                Assert.That(count, Is.EqualTo(1));
            }
            finally
            {
                simulationField.SetValue(runner, null);
                Object.DestroyImmediate(runner.gameObject);
            }
        }

        [TestCase(NetworkMessageRoute.SharedStream, true, 1)]
        [TestCase(NetworkMessageRoute.Direct, true, 0)]
        [TestCase(NetworkMessageRoute.SharedStream, false, 0)]
        public void SharedStreamDeliversOnlyBinaryMessageFromActiveSource(NetworkMessageRoute route, bool active, int expected)
        {
            var runner = CreateRunner(GameMode.Shared);
            var simulationField = typeof(NetworkRunner).GetField("_simulation", InstancePrivate);
            try
            {
                var type = simulationField.FieldType;
                var simulation = FormatterServices.GetUninitializedObject(type.GetNestedType("Server", BindingFlags.NonPublic | BindingFlags.Public));
                var players = new HashSet<PlayerRef>();
                if (active) players.Add(Remote);
                type.GetField("_players", InstancePrivate).SetValue(simulation, players);
                simulationField.SetValue(runner, simulation);
                var accessor = new RunnerAccessor { Runner = runner, IsRunning = true };
                using var messenger = new FusionMessenger(accessor, null);
                var count = 0;
                using var binary = messenger.Subscribe<BinaryProbe>((sender, message) =>
                {
                    Assert.That(sender.Raw, Is.EqualTo(Remote.RawEncoded));
                    Assert.That(message.Value, Is.EqualTo(17));
                    count++;
                });
                using var json = messenger.Subscribe<ProbeMessage>((_, _) => count++);
                var binaryId = new NetworkMessageRegistry().Register(typeof(BinaryProbe));
                var receiver = PlayerRef.FromEncoded(3);
                accessor.Callbacks.OnReliableDataReceived(runner, receiver,
                    ReliableKey.FromInts(0x46534D47, binaryId, 1 << 8 | (int)route, Remote.RawEncoded), new byte[] { 17, 0, 0, 0 });
                accessor.Callbacks.OnReliableDataReceived(runner, receiver,
                    ReliableKey.FromInts(0x46534D47, TypeId, 2 << 8 | (int)route, Remote.RawEncoded), Payload);
                Assert.That(count, Is.EqualTo(expected));
            }
            finally
            {
                simulationField.SetValue(runner, null);
                Object.DestroyImmediate(runner.gameObject);
            }
        }

        private static void ReceiveShared(FusionMessenger messenger, NetworkRunner runner, PlayerRef source, bool authorityOnly)
        {
            var receive = typeof(FusionMessenger).GetMethod("ReceiveShared", InstancePrivate);
            Assert.That(receive, Is.Not.Null);
            receive.Invoke(messenger, new object[] { runner, source, authorityOnly, TypeId, Payload });
        }

        private static NetworkRunner CreateRunner(GameMode mode)
        {
            var runner = new GameObject("Messenger test runner").AddComponent<NetworkRunner>();
            typeof(NetworkRunner).GetProperty(nameof(NetworkRunner.GameMode)).GetSetMethod(true)
                .Invoke(runner, new object[] { mode });
            return runner;
        }

        private sealed class RunnerAccessor : INetworkRunnerAccessor
        {
            public NetworkRunner Runner { get; set; }
            public bool IsRunning { get; set; }
            public INetworkRunnerCallbacks Callbacks { get; private set; }
            public void RegisterCallbacks(INetworkRunnerCallbacks callbacks) => Callbacks = callbacks;
        }

        private sealed class BinaryProbe : IBinaryNetworkMessage
        {
            public int Value;

            public void Write(BinaryWriter writer) => writer.Write(Value);

            public void Read(BinaryReader reader) => Value = reader.ReadInt32();
        }

        private sealed class ProbeMessage : INetworkMessage
        {
            public int Value { get; set; }
        }
    }
}
