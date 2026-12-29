using System;
using System.Reflection;
using System.Threading;
using Core.Network.FusionAdapter.Runner;
using Cysharp.Threading.Tasks;
using Fusion;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Tests.Network.ReflexProvider
{
    public sealed class FusionRunnerShutdownTests
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo Pending = typeof(FusionRunnerController).GetField("_shutdownCompletion", Flags);

        [Test]
        public void StaleShutdownCompletionDoesNotUnblockStartWhileReplacementShutdownIsPending()
        {
            var oldObject = new GameObject("Old runner");
            var replacementObject = new GameObject("Replacement runner");
            try
            {
                var oldRunner = oldObject.AddComponent<NetworkRunner>();
                var replacement = replacementObject.AddComponent<NetworkRunner>();
                var type = typeof(FusionRunnerController);
                var controller = CreateController();
                var runner = type.GetField("_runner", Flags);
                var oldCompletion = new UniTaskCompletionSource();
                var replacementCompletion = new UniTaskCompletionSource();
                runner.SetValue(controller, replacement);
                Pending.SetValue(controller, replacementCompletion);

                type.GetMethod("CompleteShutdownAsync", Flags)
                    .Invoke(controller, new[] { (object)oldRunner, oldCompletion, false });

                var awaiter = oldCompletion.Task.GetAwaiter();
                Assert.That(awaiter.IsCompleted, Is.True);
                var failure = Assert.Throws<InvalidOperationException>(() => awaiter.GetResult());
                Assert.That(failure.Message, Is.EqualTo("Runner changed during shutdown."));
                Assert.That(runner.GetValue(controller), Is.SameAs(replacement));
                Assert.That(Pending.GetValue(controller), Is.SameAs(replacementCompletion));
                Assert.Throws<InvalidOperationException>(() => controller.Start(default));
            }
            finally
            {
                Object.DestroyImmediate(replacementObject);
                Object.DestroyImmediate(oldObject);
            }
        }

        [Test]
        public void CancelingOneShutdownWaiterLeavesOtherWaiterAndOwnerPending()
        {
            var controller = CreateController();
            using var canceledToken = new CancellationTokenSource();
            using var survivingToken = new CancellationTokenSource();
            var completion = new UniTaskCompletionSource();
            Pending.SetValue(controller, completion);

            var canceled = controller.ShutdownAsync(canceledToken.Token);
            var surviving = controller.ShutdownAsync(survivingToken.Token);
            Assert.That(canceled.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(surviving.Status, Is.EqualTo(UniTaskStatus.Pending));

            canceledToken.Cancel();

            Assert.That(canceled.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(canceled.SuppressCancellationThrow().GetAwaiter().GetResult(), Is.True);
            Assert.That(completion.Task.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(Pending.GetValue(controller), Is.SameAs(completion));
            Assert.That(surviving.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.Throws<InvalidOperationException>(() => controller.Start(default));

            Assert.That(completion.TrySetResult(), Is.True);
            Assert.That(surviving.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            Assert.That(surviving.SuppressCancellationThrow().GetAwaiter().GetResult(), Is.False);
        }

        [Test]
        public void ShutdownFaultReachesBothRegisteredWaitersWithoutWrapping()
        {
            var controller = CreateController();
            using var firstToken = new CancellationTokenSource();
            using var secondToken = new CancellationTokenSource();
            var completion = new UniTaskCompletionSource();
            Pending.SetValue(controller, completion);

            var first = controller.ShutdownAsync(firstToken.Token);
            var second = controller.ShutdownAsync(secondToken.Token);
            Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));

            var failure = new InvalidOperationException("Shutdown failed.");
            Assert.That(completion.TrySetException(failure), Is.True);
            Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Faulted));
            Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Faulted));
            Assert.That(Assert.Throws<InvalidOperationException>(() => first.GetAwaiter().GetResult()), Is.SameAs(failure));
            Assert.That(Assert.Throws<InvalidOperationException>(() => second.GetAwaiter().GetResult()), Is.SameAs(failure));
        }

        [Test]
        public void PreCanceledStartDoesNotAllocateRunnerOrAdvanceGeneration()
        {
            var controller = CreateController();
            var generation = controller.SessionGeneration;

            var start = controller.StartAsync(default, new CancellationToken(true));

            Assert.That(start.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(start.SuppressCancellationThrow().GetAwaiter().GetResult().IsCanceled, Is.True);
            Assert.That(controller.Runner, Is.Null);
            Assert.That(controller.SessionGeneration, Is.EqualTo(generation));
        }

        private static FusionRunnerController CreateController() =>
            (FusionRunnerController)Activator.CreateInstance(typeof(FusionRunnerController), new object[] { null, null, null });
    }
}
