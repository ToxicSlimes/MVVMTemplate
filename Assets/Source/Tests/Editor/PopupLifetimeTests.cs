using System.Reflection;
using Core.Abstractions.MVVM.Canvas;
using Core.Abstractions.Popup;
using Core.Infrastructure.Popup;
using Core.Presentation.MVVM.Canvas;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Core.Tests.Infrastructure.Popup
{
    public sealed class PopupLifetimeTests : IPopupPoolFactory
    {
        private GameObject _prefab;
        private RectTransform _target;
        private PopupPool _pool;

        [SetUp]
        public void SetUp()
        {
            _prefab = new GameObject("popup", typeof(RectTransform), typeof(CanvasGroup), typeof(InstantPopup));
            _target = (RectTransform)new GameObject("target", typeof(RectTransform)).transform;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_prefab);
            if (_target != null) Object.DestroyImmediate(_target.gameObject);
        }

        public IPopupPool CreatePool(GameObject prefab, Transform poolContainer) =>
            _pool = new PopupPool(prefab, poolContainer, 1, 4);

        [Test]
        public void Expansion_ChecksOutEachInstanceOnce_AndReusesReturnedWindows()
        {
            var pool = CreatePool(_prefab, _target);
            var windows = new[] { pool.Get(), pool.Get(), pool.Get() };
            Assert.That(windows, Is.Unique);
            Assert.That(pool.CountActive, Is.EqualTo(3));
            Assert.That(pool.CountInactive, Is.Zero);
            foreach (var window in windows)
            {
                pool.Return(window);
                pool.Return(window);
                Assert.That(((InstantPopup)window).Returns, Is.EqualTo(1));
            }

            Assert.That(pool.CountActive, Is.Zero);
            Assert.That(pool.CountInactive, Is.EqualTo(3));
            Assert.That(new[] { pool.Get(), pool.Get(), pool.Get() }, Is.EquivalentTo(windows));
            Assert.That(pool.Get(), Is.Not.Null);
            Assert.That(pool.Get(), Is.Null);
            Assert.That(pool.CountActive, Is.EqualTo(4));
            pool.Clear();
        }

        [Test]
        public void Prewarm_RespectsMaximumSize()
        {
            var pool = new PopupPool(_prefab, _target, 2, 1);
            Assert.That(pool.Get(), Is.Not.Null);
            Assert.That(pool.Get(), Is.Null);
            pool.Clear();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidTarget_DoesNotReserveAnInstance(bool destroyed)
        {
            using var service = new PopupService(null, this);
            var first = Show(service);
            service.HideAsync(first).GetAwaiter().GetResult();
            RectTransform invalid = null;
            if (destroyed)
            {
                invalid = (RectTransform)new GameObject("gone", typeof(RectTransform)).transform;
                Object.DestroyImmediate(invalid.gameObject);
            }

            LogAssert.Expect(LogType.Error, "[PopupService] Target is NULL! Cannot show popup.");
            Assert.That(service.ShowFromPrefabAsync(_prefab, invalid).GetAwaiter().GetResult(), Is.Null);
            Assert.That(_pool.CountActive, Is.Zero);
            Assert.That(service.ActivePopups, Is.Empty);
            Assert.That(Show(service), Is.SameAs(first));
        }

        [Test]
        public void InvalidExclusiveRequest_DoesNotHideTheCurrentPopup()
        {
            using var service = new PopupService(null, this);
            var current = Show(service);
            LogAssert.Expect(LogType.Error, "[PopupService] Target is NULL! Cannot show popup.");
            var next = service.ShowAsync<InstantPopup>(null, PopupShowParams.Default().SetExclusive());
            Assert.That(next.GetAwaiter().GetResult(), Is.Null);
            Assert.That(service.ActivePopups, Does.Contain(current));
            Assert.That(current.IsVisible, Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NextShow_UsesTheRegisteredOverlay_WithoutOwningIt(bool destroyOld)
        {
            var provider = new CanvasProvider();
            var original = Overlay();
            provider.RegisterCanvas(CanvasLayer.Overlay, original);
            Transform parent;
            Canvas replacement;
            using (var service = new PopupService(provider, this))
            {
                var first = Show(service);
                Assert.That(first.RectTransform.parent, Is.SameAs(original.transform));
                service.HideAsync(first).GetAwaiter().GetResult();
                provider.UnregisterCanvas(CanvasLayer.Overlay);
                if (destroyOld) Object.DestroyImmediate(original.gameObject);
                replacement = Overlay();
                provider.RegisterCanvas(CanvasLayer.Overlay, replacement);
                parent = Show(service).RectTransform.parent;
            }
            Assert.That(parent, Is.SameAs(replacement.transform));
            Assert.That(replacement != null, Is.True);
            Assert.That(original != null, Is.EqualTo(!destroyOld));
        }

        [Test]
        public void WithoutProvider_ReusesAndDestroysOnlyItsOwnOverlay()
        {
            Transform overlay;
            using (var service = new PopupService(null, this))
            {
                var first = Show(service);
                overlay = first.RectTransform.parent;
                Assert.That(overlay.GetComponent<Canvas>(), Is.Not.Null);
                service.HideAsync(first).GetAwaiter().GetResult();
                Assert.That(Show(service).RectTransform.parent, Is.SameAs(overlay));
            }
            Assert.That(overlay == null, Is.True);
            Assert.That(_target != null, Is.True);
        }

        [Test]
        public void FirstClickAfterOverlayDestruction_OpensOnTheReplacement()
        {
            var provider = new CanvasProvider();
            var original = Overlay();
            provider.RegisterCanvas(CanvasLayer.Overlay, original);
            using var service = new PopupService(provider, this);
            var trigger = CreateClickTrigger(service);

            trigger.OnPointerClick(null);
            Assert.That(trigger.IsShowing, Is.True);
            Assert.That(trigger.CurrentPopup.RectTransform.parent, Is.SameAs(original.transform));
            var replacement = Overlay();
            provider.RegisterCanvas(CanvasLayer.Overlay, replacement);
            Object.DestroyImmediate(original.gameObject);
            trigger.OnPointerClick(null);
            Assert.That(trigger.IsShowing, Is.True);
            Assert.That(trigger.CurrentPopup.RectTransform.parent, Is.SameAs(replacement.transform));
            Assert.That(service.ActivePopups, Is.EquivalentTo(new[] { trigger.CurrentPopup }));
            Assert.That(_pool.CountActive, Is.EqualTo(1));
            trigger.OnPointerClick(null);
            Assert.That(trigger.IsShowing, Is.False);
            Assert.That(trigger.CurrentPopup, Is.Null);
            Assert.That(service.ActivePopups, Is.Empty);
            Assert.That(_pool.CountActive, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TriggerDisabledDuringShow_ReleasesTheWindow(bool destroyOverlay)
        {
            var provider = new CanvasProvider();
            var original = Overlay();
            provider.RegisterCanvas(CanvasLayer.Overlay, original);
            using var service = new PopupService(provider, this);
            var trigger = CreateClickTrigger(service);
            service.PopupShown += _ =>
            {
                trigger.enabled = false;
                if (destroyOverlay) Object.DestroyImmediate(original.gameObject);
            };

            trigger.OnPointerClick(null);
            Assert.That(trigger.enabled, Is.False);
            Assert.That(service.ActivePopups, Is.Empty);
            Assert.That(_pool.CountActive, Is.Zero);
            Assert.That(_pool.CountInactive, Is.EqualTo(destroyOverlay ? 0 : 1));
            Assert.That(trigger.IsShowing, Is.False);
            Assert.That(trigger.CurrentPopup, Is.Null);
        }

        [Test]
        public void LateRegistration_OnlyAffectsNewShows_AndPreservesOwnership()
        {
            var provider = new CanvasProvider();
            var external = Overlay();
            Transform owned;
            using (var service = new PopupService(provider, this))
            {
                var first = Show(service);
                owned = first.RectTransform.parent;
                provider.RegisterCanvas(CanvasLayer.Overlay, external);
                var second = Show(service);
                Assert.That(first.RectTransform.parent, Is.SameAs(owned));
                Assert.That(second.RectTransform.parent, Is.SameAs(external.transform));
                provider.UnregisterCanvas(CanvasLayer.Overlay);
                Assert.That(Show(service).RectTransform.parent, Is.SameAs(owned));
                Assert.That(second.RectTransform.parent, Is.SameAs(external.transform));
            }
            Assert.That(owned == null, Is.True);
            Assert.That(external != null, Is.True);
        }

        [Test]
        public void TargetDestroyedDuringExclusiveHide_DoesNotReserveAnInstance()
        {
            using var service = new PopupService(null, this);
            Show(service);
            var nextTarget = (RectTransform)new GameObject("next", typeof(RectTransform)).transform;
            nextTarget.SetParent(_target, false);
            service.PopupHidden += _ => Object.DestroyImmediate(nextTarget.gameObject);
            LogAssert.Expect(LogType.Error, "[PopupService] Target is NULL! Cannot show popup.");
            var next = service.ShowAsync<InstantPopup>(nextTarget, PopupShowParams.Default().SetExclusive());
            Assert.That(next.GetAwaiter().GetResult(), Is.Null);
            Assert.That(service.ActivePopups, Is.Empty);
            Assert.That(_pool.CountActive, Is.Zero);
            Assert.That(_pool.CountInactive, Is.EqualTo(1));
        }

        private PopupTrigger CreateClickTrigger(PopupService service)
        {
            var trigger = _target.gameObject.AddComponent<PopupTrigger>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(PopupTrigger).GetField("_popupService", flags).SetValue(trigger, service);
            typeof(PopupTrigger).GetField("_popupPrefab", flags).SetValue(trigger, _prefab);
            typeof(PopupTrigger).GetField("_triggerType", flags).SetValue(trigger, PopupTriggerType.Click);
            typeof(PopupTrigger).GetMethod("Awake", flags).Invoke(trigger, null);
            return trigger;
        }

        private IPopup Show(PopupService service) =>
            service.ShowFromPrefabAsync(_prefab, _target).GetAwaiter().GetResult();

        private Canvas Overlay()
        {
            var canvas = new GameObject("overlay", typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(_target, false);
            return canvas;
        }
    }

    public sealed class InstantPopup : PopupBase
    {
        public int Returns { get; private set; }
        protected override PopupAnimator GetShowAnimation() => Animate();
        protected override PopupAnimator GetHideAnimation() => Animate();

        public override void OnReturnToPool()
        {
            base.OnReturnToPool();
            Returns++;
        }
    }
}
