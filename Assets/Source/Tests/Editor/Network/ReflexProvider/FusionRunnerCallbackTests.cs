using System;
using System.Collections;
using System.Reflection;
using Core.Network.FusionAdapter.Input;
using Core.Network.FusionAdapter.Runner;
using Fusion;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Tests.Network.ReflexProvider
{
    public sealed class FusionRunnerCallbackTests
    {
        [Test]
        public void StartGuardRejectsPendingShutdownEvenWithoutARunningRunner()
        {
            var controllerType = typeof(FusionRunnerController);
            var controller = Activator.CreateInstance(controllerType, new object[] { null, null, null });
            var guard = controllerType.GetMethod("ThrowIfCannotStart", BindingFlags.Instance | BindingFlags.NonPublic);
            var pending = controllerType.GetField("_shutdownCompletion", BindingFlags.Instance | BindingFlags.NonPublic);
            var completion = Activator.CreateInstance(pending.FieldType);
            pending.SetValue(controller, completion);
            try
            {
                var error = Assert.Throws<TargetInvocationException>(() => guard.Invoke(controller, null));
                Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
            }
            finally
            {
                pending.SetValue(controller, null);
                pending.FieldType.GetMethod("TrySetResult").Invoke(completion, null);
            }
            Assert.DoesNotThrow(() => guard.Invoke(controller, null));
        }

        [Test]
        public void ReplacedRunnerCannotTouchCurrentInputAndOwnerShutdownClearsIt()
        {
            var oldObject = new GameObject("Old input runner");
            var currentObject = new GameObject("Current input runner");
            try
            {
                var oldRunner = oldObject.AddComponent<NetworkRunner>();
                var currentRunner = currentObject.AddComponent<NetworkRunner>();
                var accessor = new Accessor { Runner = oldRunner, IsRunning = true };
                using var source = new FusionInputSource(accessor) { RepeatLastInputOnMissing = false };
                var writer = new RecordingInputWriter();
                source.Register(writer);
                accessor.Callbacks.OnInput(oldRunner, default);
                var previousClears = writer.Clears;
                accessor.Runner = currentRunner;
                accessor.Callbacks.OnInput(currentRunner, default);
                Assert.That(writer.Clears, Is.EqualTo(previousClears + 1));
                source.RepeatLastInputOnMissing = true;
                var clears = writer.Clears;
                var player = PlayerRef.FromIndex(0);
                var players = (IList)typeof(FusionInputSource).GetField("_players", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(source);
                players.Add(player);

                accessor.Callbacks.OnInput(oldRunner, default);
                accessor.Callbacks.OnInputMissing(oldRunner, player, default);
                accessor.Callbacks.OnPlayerJoined(oldRunner, player);
                accessor.Callbacks.OnPlayerLeft(oldRunner, player);
                accessor.Callbacks.OnShutdown(oldRunner, default);
                Assert.That(writer.Writes, Is.EqualTo(2));
                Assert.That(writer.CachedWrites, Is.Zero);
                Assert.That(writer.Forgotten, Is.Zero);
                Assert.That(writer.Clears, Is.EqualTo(clears));
                Assert.That(players, Has.Count.EqualTo(1));

                accessor.IsRunning = false;
                accessor.Runner = null;
                accessor.Callbacks.OnShutdown(currentRunner, default);
                Assert.That(writer.Clears, Is.EqualTo(clears + 1));
                Assert.That(players, Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(currentObject);
                Object.DestroyImmediate(oldObject);
            }
        }

        private sealed class Accessor : INetworkRunnerAccessor
        {
            public NetworkRunner Runner { get; set; }
            public bool IsRunning { get; set; }
            public INetworkRunnerCallbacks Callbacks { get; private set; }
            public void RegisterCallbacks(INetworkRunnerCallbacks callbacks) => Callbacks = callbacks;
        }

        private sealed class RecordingInputWriter : IFusionInputWriter
        {
            public Type InputType => typeof(int);
            public int Writes { get; private set; }
            public int CachedWrites { get; private set; }
            public int Forgotten { get; private set; }
            public int Clears { get; private set; }
            public void Write(NetworkInput input) => Writes++;
            public void Snapshot(NetworkRunner runner, PlayerRef player) => Assert.Fail("Unexpected snapshot");
            public bool TryWriteCached(NetworkInput input, PlayerRef player)
            {
                CachedWrites++;
                return true;
            }
            public void Forget(PlayerRef player) => Forgotten++;
            public void ClearCache() => Clears++;
            public void Dispose() { }
        }

        [Test]
        public void ReplacedRunnerCannotTouchCurrentControllerThroughCallbacks()
        {
            var oldObject = new GameObject("Old runner");
            var currentObject = new GameObject("Current runner");
            try
            {
                var oldRunner = oldObject.AddComponent<NetworkRunner>();
                var currentRunner = currentObject.AddComponent<NetworkRunner>();
                var controllerType = typeof(FusionRunnerController);
                var controller = Activator.CreateInstance(controllerType, new object[] { null, null, null });
                var runnerField = controllerType.GetField("_runner", BindingFlags.Instance | BindingFlags.NonPublic);
                runnerField.SetValue(controller, currentRunner);
                controllerType.GetField("_generationValid", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(controller, true);
                var callbacks = (INetworkRunnerCallbacks)controller;

                Assert.DoesNotThrow(() => callbacks.OnPlayerLeft(oldRunner, default));
                Assert.DoesNotThrow(() => callbacks.OnSceneLoadDone(oldRunner));
                Assert.DoesNotThrow(() => callbacks.OnConnectedToServer(oldRunner));
                Assert.DoesNotThrow(() => callbacks.OnShutdown(oldRunner, default));
                Assert.That(runnerField.GetValue(controller), Is.SameAs(currentRunner));
            }
            finally
            {
                Object.DestroyImmediate(currentObject);
                Object.DestroyImmediate(oldObject);
            }
        }
    }
}
