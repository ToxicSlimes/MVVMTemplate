using System;
using FFS.Libraries.StaticEcs;
using NUnit.Framework;
using Core.Infrastructure.StaticEcs;

namespace Core.Tests.StaticEcs
{
    public sealed class StaticEcsRuntimeTests
    {
        private struct TestWorld : IWorldType { }
        private struct TestSystems : ISystemsType { }

        [Test]
        public void DebugWorld_IsRegisteredForOwnerLifetimeAndRemovedOnDispose()
        {
            var debug = typeof(FFS.Libraries.StaticEcs.Unity.EcsDebug<TestWorld>);
            var property = debug.GetProperty("DebugViewSystem");
            if (property == null) Assert.Ignore("StaticEcs debug support is disabled in this editor.");
            Assert.That(property.GetValue(null), Is.Null);
            var runtime = new StaticEcsRuntime<TestWorld, TestSystems>();
            try
            {
                Assert.That(property.GetValue(null), Is.Not.Null);
                runtime.Initialize();
                runtime.Update();
            }
            finally { runtime.Dispose(); }
            Assert.That(property.GetValue(null), Is.Null);
            using (var retry = new StaticEcsRuntime<TestWorld, TestSystems>())
                Assert.That(property.GetValue(null), Is.Not.Null);
            Assert.That(property.GetValue(null), Is.Null);
        }
        private sealed class Counter : ISystem
        {
            public int InitCount, UpdateCount, DestroyCount;
            public void Init() => InitCount++;
            public void Update() => UpdateCount++;
            public void Destroy() => DestroyCount++;
        }

        private sealed class ExplicitSystem : ISystem
        {
            void ISystem.Update() { }
        }

        [Test]
        public void Add_ExplicitImplementation_IsRejectedRatherThanSilentlyIgnored()
        {
            using (var runtime = new StaticEcsRuntime<TestWorld, TestSystems>())
            {
                var error = Assert.Throws<NotSupportedException>(() => runtime.Add(new ExplicitSystem()));
                Assert.That(error.Message, Does.Contain("explicit"));
                var counter = new Counter();
                runtime.Add(counter);
                runtime.Initialize();
                runtime.Update();
                Assert.That(counter.UpdateCount, Is.EqualTo(1));
            }
            using (var retry = new StaticEcsRuntime<TestWorld, TestSystems>()) { }
        }

        private struct OtherSystems : ISystemsType { }
        private struct OtherWorld : IWorldType { }

        [Test]
        public void SecondWorld_CannotReuseLiveSystemsMarker()
        {
            using (var first = new StaticEcsRuntime<TestWorld, TestSystems>())
                Assert.Throws<InvalidOperationException>(() => new StaticEcsRuntime<OtherWorld, TestSystems>());
            using (var second = new StaticEcsRuntime<OtherWorld, TestSystems>()) { }
        }
        private struct ThrowWorld : IWorldType { }
        private struct ThrowSystems : ISystemsType { }
        private sealed class ThrowOnDestroy : ISystem
        {
            private bool _failed;
            public void Destroy()
            {
                if (_failed) return;
                _failed = true;
                throw new InvalidOperationException("destroy failed");
            }
        }

        [Test]
        public void FailedDestroy_DoesNotPermitReusingCorruptStaticPipeline()
        {
            var runtime = new StaticEcsRuntime<ThrowWorld, ThrowSystems>();
            runtime.Add(new ThrowOnDestroy());
            runtime.Initialize();
            Assert.Throws<InvalidOperationException>(() => runtime.Dispose());
            try
            {
                Assert.Throws<InvalidOperationException>(() => new StaticEcsRuntime<ThrowWorld, ThrowSystems>());
                Assert.Throws<InvalidOperationException>(() => new StaticEcsRuntime<OtherWorld, ThrowSystems>());
            }
            finally
            {
                // The failed hook deliberately poisons this private test world. Repair it so
                // repeated EditMode runs in the same domain do not inherit the failure.
                World<ThrowWorld>.Create();
                World<ThrowWorld>.Systems<ThrowSystems>.Destroy();
                World<ThrowWorld>.Destroy();
                var guard = typeof(StaticEcsRuntime<ThrowWorld, ThrowSystems>).Assembly
                    .GetType("Core.Infrastructure.StaticEcs.WorldOwnership`1")
                    .MakeGenericType(typeof(ThrowWorld));
                guard.GetField("Reserved", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(null, false);
                var systemsGuard = guard.Assembly.GetType("Core.Infrastructure.StaticEcs.SystemsOwnership`1")
                    .MakeGenericType(typeof(ThrowSystems));
                systemsGuard.GetField("Reserved", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(null, false);
            }
        }

        private struct CreateFailureWorld : IWorldType { }

        private sealed class Feature : INetworkStaticEcsFeature
        {
            public readonly Counter System = new Counter();
            public bool AddFailingSystem;

            public void Configure(StaticEcsRuntime<NetworkWorld, NetworkSystems> runtime, Reflex.Core.Container container)
            {
                runtime.Add(System);
                if (AddFailingSystem) runtime.Add(new ThrowOnInit(), 1);
            }
        }

        private sealed class DeferredFeature : StaticEcsFeature, INetworkStaticEcsFeature
        {
            public readonly Counter System = new Counter();
            public readonly Counter DirectSystem = new Counter();
            public int ConfigureCount;
            public bool FailConfigure, FailInit, AddDirectSystem;

            public DeferredFeature()
            {
                AddSystem(System);
                Enable();
            }

            public void Configure(StaticEcsRuntime<NetworkWorld, NetworkSystems> runtime, Reflex.Core.Container container)
            {
                ConfigureCount++;
                runtime.Add(this);
                if (FailConfigure) throw new InvalidOperationException("configure failed");
                if (AddDirectSystem)
                {
                    runtime.Add(DirectSystem);
                    runtime.Add(new ThrowOnInit(), 1);
                }
                if (FailInit) runtime.Add(new FailingGroup(), 1);
            }
        }

        private sealed class FailingGroup : StaticEcsFeature
        {
            public FailingGroup() => AddSystem(new ThrowOnInit());
        }

        private sealed class GroupRegistration : INetworkStaticEcsFeature
        {
            private readonly DeferredFeature _group;

            public GroupRegistration(DeferredFeature group) => _group = group;

            public void Configure(StaticEcsRuntime<NetworkWorld, NetworkSystems> runtime, Reflex.Core.Container container)
                => _group.Configure(runtime, container);
        }

        private sealed class ThrowOnInit : ISystem
        {
            public void Init() => throw new InvalidOperationException("init failed");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeferredOwner_RejectsDirectSystemsBeforeAnyInit(bool fromGroup)
        {
            var group = new DeferredFeature { AddDirectSystem = fromGroup };
            var direct = new Feature { AddFailingSystem = true };
            var builder = new Reflex.Core.ContainerBuilder();
            builder.AddSingleton(new DeferredNetworkWorld());
            builder.AddSingleton(group, typeof(INetworkStaticEcsFeature));
            if (!fromGroup) builder.AddSingleton(direct, typeof(INetworkStaticEcsFeature));
            using var container = builder.Build();
            using var owner = new StaticEcsOwner();
            owner.Initialize(container, false);

            var error = Assert.Throws<NotSupportedException>(owner.StartNetwork);
            Assert.That(error.Message, Does.Contain(nameof(StaticEcsFeature)));
            Assert.That(group.System.InitCount, Is.Zero);
            Assert.That((fromGroup ? group.DirectSystem : direct.System).InitCount, Is.Zero);
            Assert.That(owner.NetworkActive, Is.False);
            Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
            Assert.That(World<ViewWorld>.Status, Is.EqualTo(WorldStatus.Initialized));
        }

        [Test]
        public void NonDeferredOwner_CanRestartWithDirectSystems()
        {
            var feature = new Feature();
            var builder = new Reflex.Core.ContainerBuilder();
            builder.AddSingleton(feature, typeof(INetworkStaticEcsFeature));
            using var container = builder.Build();
            using var owner = new StaticEcsOwner();
            owner.Initialize(container, false);
            owner.Update();
            owner.StopNetwork();
            Assert.That(feature.System.DestroyCount, Is.EqualTo(1));
            Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));

            owner.StartNetwork();
            owner.Update();
            Assert.That(owner.NetworkActive, Is.True);
            Assert.That(feature.System.InitCount, Is.EqualTo(2));
            Assert.That(feature.System.UpdateCount, Is.EqualTo(2));
            owner.StopNetwork();
            Assert.That(feature.System.DestroyCount, Is.EqualTo(2));
        }

        [Test]
        public void DeferredOwner_OnlyRunsViewUntilExplicitNetworkStartAndCanRestart()
        {
            var feature = new DeferredFeature();
            var builder = new Reflex.Core.ContainerBuilder();
            builder.AddSingleton(new DeferredNetworkWorld());
            builder.AddSingleton(feature, typeof(INetworkStaticEcsFeature));
            using var container = builder.Build();
            using var owner = new StaticEcsOwner();
            owner.Initialize(container, false);
            var viewTick = World<ViewWorld>.CurrentTick;
            owner.Update();
            owner.UpdateNetwork();
            owner.StopNetwork();

            Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
            Assert.That(owner.NetworkActive, Is.False);
            Assert.That(feature.ConfigureCount, Is.Zero);
            Assert.That(feature.System.InitCount, Is.Zero);
            Assert.That(feature.System.UpdateCount, Is.Zero);
            Assert.That(feature.System.DestroyCount, Is.Zero);
            Assert.That(World<ViewWorld>.CurrentTick, Is.EqualTo(viewTick + 1));

            owner.StartNetwork();
            owner.StartNetwork();
            owner.Update();
            Assert.That(owner.NetworkActive, Is.True);
            Assert.That(feature.ConfigureCount, Is.EqualTo(1));
            Assert.That(feature.System.InitCount, Is.EqualTo(1));
            Assert.That(feature.System.UpdateCount, Is.Zero);
            owner.UpdateNetwork();
            owner.StopNetwork();
            owner.StopNetwork();
            Assert.That(owner.NetworkActive, Is.False);
            Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
            Assert.That(feature.System.DestroyCount, Is.EqualTo(1));

            using (var foreign = new StaticEcsRuntime<NetworkWorld, NetworkSystems>())
            {
                Assert.Throws<InvalidOperationException>(owner.StartNetwork);
                owner.StopNetwork();
                Assert.That(owner.NetworkActive, Is.False);
                Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.Created));
            }

            owner.StartNetwork();
            owner.UpdateNetwork();
            Assert.That(feature.ConfigureCount, Is.EqualTo(2));
            Assert.That(feature.System.InitCount, Is.EqualTo(2));
            Assert.That(feature.System.UpdateCount, Is.EqualTo(2));
            Assert.That(World<ViewWorld>.CurrentTick, Is.EqualTo(viewTick + 2));
        }

        [TestCase(true, "configure failed")]
        [TestCase(false, "init failed")]
        public void DeferredOwner_FailedStartKeepsViewAndCanRetry(bool failConfigure, string message)
        {
            var feature = new DeferredFeature { FailConfigure = failConfigure, FailInit = !failConfigure };
            var builder = new Reflex.Core.ContainerBuilder();
            builder.AddSingleton(new DeferredNetworkWorld());
            builder.AddSingleton(new GroupRegistration(feature), typeof(INetworkStaticEcsFeature));
            using var container = builder.Build();
            using var owner = new StaticEcsOwner();
            owner.Initialize(container, false);

            Assert.That(Assert.Throws<InvalidOperationException>(owner.StartNetwork).Message, Is.EqualTo(message));
            Assert.That(owner.NetworkActive, Is.False);
            Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
            Assert.That(feature.System.InitCount, Is.EqualTo(failConfigure ? 0 : 1));
            Assert.That(feature.System.DestroyCount, Is.EqualTo(failConfigure ? 0 : 1));
            var viewTick = World<ViewWorld>.CurrentTick;
            owner.Update();
            Assert.That(World<ViewWorld>.CurrentTick, Is.EqualTo(viewTick + 1));

            feature.FailConfigure = feature.FailInit = false;
            owner.StartNetwork();
            owner.UpdateNetwork();
            Assert.That(owner.NetworkActive, Is.True);
            Assert.That(feature.ConfigureCount, Is.EqualTo(2));
            Assert.That(feature.System.UpdateCount, Is.EqualTo(1));
        }

        [Test]
        public void Feature_RegistersSystemBeforeInitializationAndContainerDisposesIt()
        {
            var feature = new Feature();
            var builder = new Reflex.Core.ContainerBuilder();
            builder.AddSingleton(feature, typeof(INetworkStaticEcsFeature));
            var contributor = new StaticEcsRegistrationContributor();
            contributor.RegisterBindings(builder);
            using (var container = builder.Build())
            {
                var owner = container.Resolve<StaticEcsOwner>();
                owner.Initialize(container, false);
                owner.Update();
                Assert.That(feature.System.InitCount, Is.EqualTo(1));
                Assert.That(feature.System.UpdateCount, Is.EqualTo(1));
            }
            Assert.That(feature.System.DestroyCount, Is.EqualTo(1));
        }

        [Test]
        public void Contributor_RegistersSingletonOwnerAndStartupInitializesIt()
        {
            var builder = new Reflex.Core.ContainerBuilder();
            var contributor = new StaticEcsRegistrationContributor();
            contributor.RegisterBindings(builder);
            using (var container = builder.Build())
            {
                var owner = container.Resolve<StaticEcsOwner>();
                Assert.That(container.Resolve<StaticEcsOwner>(), Is.SameAs(owner));
                contributor.Initialize(container);
                Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.Initialized));
            }
            Assert.That(World<NetworkWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
        }

        [Test]
        public void FailedWorldCreate_DoesNotLeakReservationWhenWorldWasNotCreated()
        {
            Assert.Catch(() => new StaticEcsRuntime<CreateFailureWorld, TestSystems>(
                new WorldConfig { BaseComponentTypesCount = uint.MaxValue }));
            Assert.That(World<CreateFailureWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
            using (var retry = new StaticEcsRuntime<CreateFailureWorld, TestSystems>()) { }
        }

        [Test]
        public void SecondOwner_IsRejectedEvenWithDifferentPipeline()
        {
            using (var runtime = new StaticEcsRuntime<TestWorld, TestSystems>())
                Assert.Throws<InvalidOperationException>(() => new StaticEcsRuntime<TestWorld, OtherSystems>());
        }

        [Test]
        public void Dispose_TwiceDoesNotDestroyAnotherOwner()
        {
            var first = new StaticEcsRuntime<TestWorld, TestSystems>();
            first.Dispose();
            using (var second = new StaticEcsRuntime<TestWorld, TestSystems>())
            {
                first.Dispose();
                Assert.That(World<TestWorld>.Status, Is.EqualTo(WorldStatus.Created));
            }
        }

        [Test]
        public void InvalidTransitions_AreRejected()
        {
            var runtime = new StaticEcsRuntime<TestWorld, TestSystems>();
            Assert.Throws<InvalidOperationException>(() => runtime.Update());
            runtime.Initialize();
            Assert.Throws<InvalidOperationException>(() => runtime.Add(new Counter()));
            Assert.Throws<InvalidOperationException>(() => runtime.Initialize());
            runtime.Dispose();
            Assert.Throws<ObjectDisposedException>(() => runtime.Update());
        }

        [Test]
        public void Update_WithTrackingDisabled_DoesNotTick()
        {
            using (var runtime = new StaticEcsRuntime<TestWorld, TestSystems>(new WorldConfig { TrackingBufferSize = 0 }))
            {
                runtime.Initialize();
                Assert.DoesNotThrow(() => runtime.Update());
            }
        }

        [Test]
        public void DisposeBeforeInitialize_ReleasesWorld()
        {
            var runtime = new StaticEcsRuntime<TestWorld, TestSystems>();
            runtime.Add(new Counter());
            runtime.Dispose();
            Assert.That(World<TestWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
        }

        [Test]
        public void Lifecycle_InitializesUpdatesAndDestroysOnce()
        {
            var system = new Counter();
            using (var runtime = new StaticEcsRuntime<TestWorld, TestSystems>())
            {
                runtime.Add(system);
                runtime.Initialize();
                runtime.Update();
                Assert.That(system.InitCount, Is.EqualTo(1));
                Assert.That(system.UpdateCount, Is.EqualTo(1));
            }
            Assert.That(system.DestroyCount, Is.EqualTo(1));
            Assert.That(World<TestWorld>.Status, Is.EqualTo(WorldStatus.NotCreated));
        }
    }
}
