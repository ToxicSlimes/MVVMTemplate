using System;
using System.Reflection;
using Core.Network.FusionAdapter.Runner;
using Fusion;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Tests.Network.ReflexProvider
{
    public sealed class FusionRunnerShutdownTests
    {
        [Test]
        public void StaleShutdownCompletionDoesNotUnblockStartWhileReplacementShutdownIsPending()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var oldObject = new GameObject("Old runner");
            var replacementObject = new GameObject("Replacement runner");
            try
            {
                var oldRunner = oldObject.AddComponent<NetworkRunner>();
                var replacement = replacementObject.AddComponent<NetworkRunner>();
                var type = typeof(FusionRunnerController);
                var controller = Activator.CreateInstance(type, new object[] { null, null, null });
                var runner = type.GetField("_runner", flags);
                var pending = type.GetField("_shutdownCompletion", flags);
                var oldCompletion = Activator.CreateInstance(pending.FieldType);
                var replacementCompletion = Activator.CreateInstance(pending.FieldType);
                var oldTask = pending.FieldType.GetProperty("Task").GetValue(oldCompletion);
                var awaiter = oldTask.GetType().GetMethod("GetAwaiter").Invoke(oldTask, null);
                runner.SetValue(controller, replacement);
                pending.SetValue(controller, replacementCompletion);

                type.GetMethod("CompleteShutdownAsync", flags)
                    .Invoke(controller, new[] { (object)oldRunner, oldCompletion, false });

                Assert.That(awaiter.GetType().GetProperty("IsCompleted").GetValue(awaiter), Is.True);
                var failure = Assert.Throws<TargetInvocationException>(() => awaiter.GetType().GetMethod("GetResult").Invoke(awaiter, null));
                Assert.That(failure.InnerException, Is.TypeOf<InvalidOperationException>()
                    .With.Message.EqualTo("Runner changed during shutdown."));
                Assert.That(runner.GetValue(controller), Is.SameAs(replacement));
                Assert.That(pending.GetValue(controller), Is.SameAs(replacementCompletion));
                Assert.Throws<InvalidOperationException>(() => ((FusionRunnerController)controller).Start(default));
            }
            finally
            {
                Object.DestroyImmediate(replacementObject);
                Object.DestroyImmediate(oldObject);
            }
        }
    }
}
