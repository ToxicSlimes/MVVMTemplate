using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Core.Abstractions.MVVM.Animation;
using Core.Abstractions.MVVM.Factory;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Core.Application.Handlers.Common;
using Core.Application.Handlers.Views;
using Core.Presentation.MVVM.Services;
using Core.Presentation.MVVM.ViewModels.Pause;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using R3;
using UnityEngine;

namespace Core.Tests.Infrastructure.MVVM
{
    public sealed class ViewServiceTests
    {
        [Test]
        public async Task RejectedBeforeActivationNeverHidesTheSharedModel()
        {
            var view = new FakeView(new FirstViewModel());
            var factory = new FakeViewFactory(view);
            var service = new ViewService(factory, new FakeViewAnimator());
            var result = await service.ShowAsync<FirstViewModel>(new ViewShowParams { CanShow = () => false });
            Assert.That(result, Is.Null);
            Assert.That(view.HideCount, Is.Zero);
            Assert.That(factory.Destroyed, Is.EqualTo(new[] { view }));
            Assert.That(service.ActiveViews, Is.Empty);
        }

        [Test]
        public async Task HideAsync_FailedHideReleasesExactViewAndPropagatesError()
        {
            var failure = new InvalidOperationException("failed to hide");
            var first = new FakeView(new FirstViewModel()) { HideError = failure };
            var next = new FakeView(new FirstViewModel());
            var factory = new FakeViewFactory(first, next);
            var service = new ViewService(factory, new FakeViewAnimator());
            await service.ShowAsync<FirstViewModel>();
            Exception caught = null;
            try { await service.HideAsync(first); }
            catch (InvalidOperationException error) { caught = error; }
            Assert.That(caught, Is.SameAs(failure));
            Assert.That(factory.Destroyed, Is.EqualTo(new[] { first }));
            Assert.That(service.CurrentView, Is.Null);
            Assert.That(await service.ShowAsync<FirstViewModel>(), Is.SameAs(next));
            await service.HideAsync(first);
            Assert.That(factory.Destroyed, Is.EqualTo(new[] { first }));
        }

        [Test]
        public async Task GoBackAsync_HidesCurrentViewExactlyOnce()
        {
            var first = new FakeView(new FirstViewModel());
            var second = new FakeView(new SecondViewModel());
            var service = new ViewService(new FakeViewFactory(first, second), new FakeViewAnimator());

            await service.ShowAsync<FirstViewModel>();
            await service.ShowAsync<SecondViewModel>();
            await service.GoBackAsync();

            Assert.That(second.HideCount, Is.EqualTo(1));
            Assert.That(service.CurrentView, Is.SameAs(first));
        }

        [Test]
        public async Task ShowAsync_WhileSameViewIsHiding_KeepsNewViewAndDestroysOldOnce()
        {
            var hiding = new FakeView(new FirstViewModel());
            var shown = new FakeView(new FirstViewModel());
            var factory = new FakeViewFactory(hiding, shown);
            var hideAnimation = new UniTaskCompletionSource();
            var service = new ViewService(factory, new FakeViewAnimator(hideAnimation));

            await service.ShowAsync<FirstViewModel>();
            var firstHide = service.HideViewAsync<FirstViewModel>();
            var secondHide = service.HideViewAsync<FirstViewModel>();
            await service.ShowAsync<FirstViewModel>();
            hideAnimation.TrySetResult();
            await UniTask.WhenAll(firstHide, secondHide);

            Assert.That(service.CurrentView, Is.SameAs(shown));
            Assert.That(service.ActiveViews, Is.EquivalentTo(new[] { shown }));
            Assert.That(factory.Destroyed, Is.EqualTo(new[] { hiding }));
        }

        [Test]
        public async Task ShowAsync_WhilePersistentViewIsHiding_CancelsTheHide()
        {
            var view = new FakeView(new FirstViewModel(), isPersistent: true);
            var hideAnimation = new UniTaskCompletionSource();
            var service = new ViewService(new FakeViewFactory(view), new FakeViewAnimator(hideAnimation));

            await service.ShowAsync<FirstViewModel>();
            var hide = service.HideViewAsync<FirstViewModel>();
            await service.ShowAsync<FirstViewModel>();
            hideAnimation.TrySetResult();

            Assert.That(hide.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(view.HideCount, Is.Zero);
            Assert.That(service.CurrentView, Is.SameAs(view));
        }

        [Test]
        public async Task HideViewAsync_WhileViewIsShowing_HidesItAndCancelsTheShow()
        {
            var showAnimation = new UniTaskCompletionSource();
            var view = new FakeView(new FirstViewModel(), showAnimation: showAnimation);
            var factory = new FakeViewFactory(view);
            var service = new ViewService(factory, new FakeViewAnimator());

            var show = service.ShowAsync<FirstViewModel>();
            var hidden = await service.HideViewAsync<FirstViewModel>();
            showAnimation.TrySetResult();

            Assert.That(hidden, Is.True);
            Assert.That(show.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(service.CurrentView, Is.Null);
            Assert.That(factory.Destroyed, Is.EqualTo(new[] { view }));
        }

        [Test]
        public async Task ShowAsync_TypedViewAfterHide_CreatesNewViewTrackedByViewModelType()
        {
            var hidden = CreateBindableView();
            var shown = CreateBindableView();
            var service = new ViewService(new FakeViewFactory(hidden, shown), new FakeViewAnimator());

            await service.ShowAsync<FakeBindableView, FirstViewModel>();
            await service.HideAsync(hidden);
            var view = await service.ShowAsync<FakeBindableView, FirstViewModel>();

            Assert.That(view, Is.SameAs(shown));
            Assert.That(service.GetViewModel<FirstViewModel>(), Is.SameAs(shown.ViewModel));
            Assert.That(await service.HideViewAsync<FirstViewModel>(), Is.True);
        }

        [TestFixture]
        public sealed class NavigationTests
        {
            [Test]
            public async Task ClearCacheDropsHistoryAndSortingBeforeOpeningAnotherWindow()
            {
                var first = CreateBindableView();
                var next = CreateBindableView();
                var child = new FakeView(new SecondViewModel());
                try
                {
                    var factory = new FakeViewFactory(first, child, next);
                    var service = new ViewService(factory, new FakeViewAnimator());
                    await service.ShowAsync<FakeBindableView, FirstViewModel>();
                    await service.ShowAsync<SecondViewModel>();
                    Assert.That(service.ViewHistory, Is.EqualTo(new[] { first }));
                    Assert.That(service.ActiveViews, Is.EquivalentTo(new IView[] { first, child }));

                    service.ClearCache();
                    service.ClearCache();
                    Assert.That(service.CurrentView, Is.Null);
                    Assert.That(service.ActiveViews, Is.Empty);
                    Assert.That(service.ViewHistory, Is.Empty);
                    await service.GoBackAsync();
                    await service.HideAsync(child);
                    Assert.That(factory.Destroyed, Is.EquivalentTo(new IView[] { first, child }));
                    Assert.That(await service.ShowAsync<FakeBindableView, FirstViewModel>(), Is.SameAs(next));
                    Assert.That(service.ActiveViews, Is.EqualTo(new[] { next }));
                    Assert.That(next.GetComponent<Canvas>().sortingOrder, Is.EqualTo(1));
                }
                finally
                {
                    if (first != null) UnityEngine.Object.DestroyImmediate(first.gameObject);
                    if (next != null) UnityEngine.Object.DestroyImmediate(next.gameObject);
                }
            }

            [Test]
            public async Task ClearCacheDuringBackDoesNotResurrectThePoppedWindow()
            {
                var origin = new FakeView(new FirstViewModel());
                var current = new FakeView(new SecondViewModel()) { HideCompletion = new UniTaskCompletionSource() };
                var replacement = new FakeView(new FirstViewModel());
                var factory = new FakeViewFactory(origin, current, replacement);
                var service = new ViewService(factory, new FakeViewAnimator());
                await service.ShowAsync<FirstViewModel>();
                await service.ShowAsync<SecondViewModel>();
                var back = service.GoBackAsync();
                Assert.That(back.Status, Is.EqualTo(UniTaskStatus.Pending));

                service.ClearCache();
                Assert.That(factory.Destroyed, Is.EquivalentTo(new[] { current, origin }));
                await service.ShowAsync<FirstViewModel>();
                current.HideCompletion.TrySetResult();
                await back.SuppressCancellationThrow();

                Assert.That(origin.ShowCount, Is.EqualTo(1));
                Assert.That(service.CurrentView, Is.SameAs(replacement));
                Assert.That(service.ActiveViews, Is.EqualTo(new[] { replacement }));
                Assert.That(factory.Destroyed, Is.EquivalentTo(new[] { current, origin }));
            }

            [Test]
            public async Task ClearCacheDuringCreationDiscardsOnlyTheLateInstance()
            {
                var late = new FakeView(new FirstViewModel());
                var current = new FakeView(new FirstViewModel());
                var creation = new UniTaskCompletionSource<IView>();
                var factory = new FakeViewFactory(current) { Pending = creation };
                var service = new ViewService(factory, new FakeViewAnimator());
                var shown = new List<IView>();
                service.ViewShown += shown.Add;
                var request = service.ShowAsync<FirstViewModel>();
                Assert.That(request.Status, Is.EqualTo(UniTaskStatus.Pending));

                service.ClearCache();
                await service.ShowAsync<FirstViewModel>();
                creation.TrySetResult(late);

                Assert.That((await request.SuppressCancellationThrow()).IsCanceled, Is.True);
                Assert.That(factory.Destroyed, Is.EqualTo(new[] { late }));
                Assert.That(shown, Is.EqualTo(new[] { current }));
                Assert.That(service.GetViewModel<FirstViewModel>(), Is.SameAs(current.ViewModel));
                Assert.That(service.ActiveViews, Is.EqualTo(new[] { current }));
            }

            [Test]
            public async Task ClearCacheDuringGuardedHideDoesNotRestoreOriginOrLeakPendingView()
            {
                var origin = new FakeView(new FirstViewModel()) { HideCompletion = new UniTaskCompletionSource() };
                var pending = new FakeView(new SecondViewModel());
                var factory = new FakeViewFactory(origin, pending);
                var service = new ViewService(factory, new FakeViewAnimator());
                await service.ShowAsync<FirstViewModel>();
                var request = service.ShowAsync<SecondViewModel>(new ViewShowParams { CanShow = () => true });
                Assert.That(request.Status, Is.EqualTo(UniTaskStatus.Pending));

                service.ClearCache();
                var destroyedAtClear = factory.Destroyed.ToArray();
                origin.HideCompletion.TrySetResult();
                await request.SuppressCancellationThrow();

                Assert.That(destroyedAtClear, Is.EquivalentTo(new[] { origin, pending }));
                Assert.That(service.CurrentView, Is.Null);
                Assert.That(service.ViewHistory, Is.Empty);
                Assert.That(origin.ShowCount, Is.EqualTo(1));
                Assert.That(pending.ShowCount, Is.Zero);
                Assert.That(factory.Destroyed, Is.EquivalentTo(new[] { origin, pending }));
            }

            [Test]
            public async Task ShowAsync_GuardRejectsAfterOriginHide_RestoresOriginWithoutPublishing()
            {
                var origin = new FakeView(new FirstViewModel());
                var rejected = new FakeView(new SecondViewModel());
                var factory = new FakeViewFactory(origin, rejected);
                var service = new ViewService(factory, new FakeViewAnimator());
                var shown = new List<IView>();
                var hidden = new List<IView>();
                service.ViewShown += shown.Add;
                service.ViewHidden += hidden.Add;
                await service.ShowAsync<FirstViewModel>();
                var hide = new UniTaskCompletionSource();
                origin.HideCompletion = hide;
                var allowed = true;

                var pending = service.ShowAsync<SecondViewModel>(new ViewShowParams { CanShow = () => allowed });
                var historyWhileHiding = service.ViewHistory;
                allowed = false;
                hide.TrySetResult();

                Assert.That(await pending, Is.Null);
                Assert.That(historyWhileHiding, Is.EqualTo(new[] { origin }));
                Assert.That(service.CurrentView, Is.SameAs(origin));
                Assert.That(service.ActiveViews, Is.EqualTo(new[] { origin }));
                Assert.That(service.ViewHistory, Is.Empty);
                Assert.That(origin.ShowCount, Is.EqualTo(2));
                Assert.That(shown, Is.EqualTo(new[] { origin }));
                Assert.That(hidden, Is.Empty);
                Assert.That(factory.Destroyed, Is.EqualTo(new[] { rejected }));
            }

            [Test]
            public async Task GoToRootAsync_PreservesPersistentView_AndClearCacheDestroysCachedViews()
            {
                var persistent = new FakeView(new ThirdViewModel(), isPersistent: true);
                var root = new FakeView(new FirstViewModel());
                var child = new FakeView(new SecondViewModel());
                var factory = new FakeViewFactory(persistent, root, child);
                var service = new ViewService(factory, new FakeViewAnimator());
                await service.ShowAsync<ThirdViewModel>();
                await service.ShowAsync<FirstViewModel>();
                await service.ShowAsync<SecondViewModel>();

                await service.GoToRootAsync();

                Assert.That(service.CurrentView, Is.SameAs(root));
                Assert.That(service.ActiveViews, Is.EqualTo(new[] { root, persistent }));
                Assert.That(service.ViewHistory, Is.Empty);
                Assert.That(persistent.HideCount, Is.Zero);
                Assert.That(factory.Destroyed, Is.EqualTo(new[] { child }));

                service.ClearCache();

                Assert.That(factory.Destroyed, Is.EquivalentTo(new[] { child, root, persistent }));
                Assert.That(root.UnbindCount, Is.EqualTo(1));
                Assert.That(persistent.UnbindCount, Is.EqualTo(1));
                Assert.That(child.UnbindCount, Is.Zero);
            }
        }

        [TestFixture]
        public sealed class InterruptedNavigationTests
        {
            [TestCase(false)]
            [TestCase(true)]
            public async Task ViewShownCanCloseItsWindowUnlessCacheIsCleared(bool clear)
            {
                var first = CreateBindableView();
                try
                {
                    var factory = new FakeViewFactory(first);
                    var service = new ViewService(factory, new FakeViewAnimator());
                    var observed = new List<IView>();
                    service.ViewShown += _ =>
                    {
                        if (clear) service.ClearCache();
                        else service.HideCurrentAsync().GetAwaiter().GetResult();
                    };
                    service.ViewShown += observed.Add;
                    var parameters = ViewShowParams.Instant().SetOnShown(() =>
                    {
                        Assert.Fail("A closed view must not run its activation callback.");
                        return UniTask.CompletedTask;
                    });
                    var result = await service.ShowAsync<FakeBindableView, FirstViewModel>(parameters).SuppressCancellationThrow();
                    Assert.That(result.IsCanceled, Is.EqualTo(clear));
                    Assert.That(observed, Is.EqualTo(clear ? Array.Empty<IView>() : new IView[] { first }));
                    Assert.That(factory.Destroyed, Is.EqualTo(new[] { first }));
                    Assert.That(service.CurrentView, Is.Null);
                }
                finally
                {
                    if (first != null) UnityEngine.Object.DestroyImmediate(first.gameObject);
                }
            }

            [Test]
            public async Task OldShowFailureDoesNotCloseReopenedPersistentView()
            {
                var pending = new UniTaskCompletionSource();
                var view = new FakeView(new FirstViewModel(), true, pending);
                var service = new ViewService(new FakeViewFactory(view), new FakeViewAnimator());
                var parameters = new ViewShowParams();
                var old = service.ShowAsync<FirstViewModel>(parameters);
                Assert.That(old.Status, Is.EqualTo(UniTaskStatus.Pending));
                await service.HideAsync(view);
                Assert.That(await service.ShowAsync<FirstViewModel>(parameters), Is.SameAs(view));
                var failure = new InvalidOperationException("first show failed");
                pending.TrySetException(failure);
                Exception caught = null;
                try { await old; }
                catch (InvalidOperationException error) { caught = error; }
                Assert.That(caught, Is.SameAs(failure));
                Assert.That(view.HideCount, Is.EqualTo(1));
                Assert.That(service.CurrentView, Is.SameAs(view));
            }

            [TestCase(false)]
            [TestCase(true)]
            public async Task OldPauseCannotHideReplacementAfterClear(bool failCreation)
            {
                var old = new FakeView(new FirstViewModel());
                var current = new FakeView(new FirstViewModel());
                var creation = new UniTaskCompletionSource<IView>();
                var factory = new FakeViewFactory(current) { Pending = creation };
                var service = new ViewService(factory, new FakeViewAnimator());
                var request = new ShowPauseHandler(service).Handle(default, default);
                Assert.That(request.Status, Is.EqualTo(UniTaskStatus.Pending));
                service.ClearCache();
                Assert.That(await new ShowViewHandler<PauseViewModel>(service).Handle(default, default), Is.True);
                var failure = new InvalidOperationException("old pause failed");
                if (failCreation) creation.TrySetException(failure);
                else creation.TrySetResult(old);

                Exception caught = null;
                try { await request; }
                catch (Exception error) { caught = error; }
                if (failCreation) Assert.That(caught, Is.SameAs(failure));
                else Assert.That(caught, Is.InstanceOf<OperationCanceledException>());
                Assert.That(current.HideCount, Is.Zero);
                Assert.That(service.ActiveViews, Is.EqualTo(new[] { current }));
                Assert.That(service.CurrentView, Is.SameAs(current));
                Assert.That(factory.Destroyed, Is.EqualTo(failCreation ? Array.Empty<IView>() : new IView[] { old }));
            }

            [Test]
            public async Task ClearStopsClosingAnimationAndReleasesTheViewOnlyOnce()
            {
                var closing = new FakeView(new FirstViewModel());
                var next = new FakeView(new FirstViewModel());
                var factory = new FakeViewFactory(closing, next);
                var animation = new UniTaskCompletionSource();
                var service = new ViewService(factory, new FakeViewAnimator(animation));
                await service.ShowAsync<FirstViewModel>();
                var hide = service.HideAsync(closing);
                Assert.That(hide.Status, Is.EqualTo(UniTaskStatus.Pending));
                service.ClearCache();
                Assert.That(animation.Task.Status, Is.EqualTo(UniTaskStatus.Canceled));
                Assert.That(factory.Destroyed, Is.EqualTo(new[] { closing }));
                Assert.That(closing.UnbindCount, Is.EqualTo(1));
                await service.ShowAsync<FirstViewModel>();
                Assert.That(await hide.SuppressCancellationThrow(), Is.True);
                Assert.That(service.CurrentView, Is.SameAs(next));
                Assert.That(factory.Destroyed, Is.EqualTo(new[] { closing }));
            }
        }

        [TestFixture]
        public sealed class OverlappingTransitionTests
        {
            [TestCase(false)]
            [TestCase(true)]
            public async Task TypedSingleSkipsStaleSnapshotEntryAndPreservesHistory(bool reactivate)
            {
                var next = CreateBindableView();
                try
                {
                    var remaining = new FakeView(new ThirdViewModel());
                    var first = new FakeView(new SecondViewModel());
                    var pending = new FakeView(new FourthViewModel()) { HideCompletion = new UniTaskCompletionSource() };
                    var service = new ViewService(new FakeViewFactory(remaining, first, pending, next), new FakeViewAnimator());
                    await service.ShowAsync<ThirdViewModel>();
                    await service.ShowAsync<SecondViewModel>(ViewShowParams.Overlay());
                    await service.ShowAsync<FourthViewModel>(ViewShowParams.Overlay());
                    var show = service.ShowAsync<FakeBindableView, FirstViewModel>(ViewShowParams.Instant());
                    Assert.That(show.Status, Is.EqualTo(UniTaskStatus.Pending));
                    if (reactivate)
                        Assert.That(await service.ShowAsync<SecondViewModel>(ViewShowParams.Overlay()), Is.SameAs(first));
                    else await service.HideAsync(first);
                    pending.HideCompletion.TrySetResult();

                    var (canceled, shown) = await show.SuppressCancellationThrow();
                    Assert.That(canceled, Is.False);
                    Assert.That(shown, Is.SameAs(next));
                    Assert.That(service.CurrentView, Is.SameAs(next));
                    Assert.That(first.HideCount, Is.EqualTo(reactivate ? 0 : 1));
                    Assert.That(remaining.HideCount, Is.EqualTo(1));
                    Assert.That(service.ViewHistory, Is.EqualTo(new[] { remaining, pending }));
                    if (reactivate) Assert.That(service.ActiveViews, Does.Contain(first));
                }
                finally
                {
                    if (next != null) UnityEngine.Object.DestroyImmediate(next.gameObject);
                }
            }

            [TestCase(false, false)]
            [TestCase(true, false)]
            [TestCase(false, true)]
            public async Task CloseAllSkipsStaleEntriesAndContinues(bool closeSeparately, bool reactivate)
            {
                var remaining = new FakeView(new ThirdViewModel());
                var first = new FakeView(new FirstViewModel());
                var second = new FakeView(new SecondViewModel()) { HideCompletion = new UniTaskCompletionSource() };
                var next = new FakeView(new ThirdViewModel());
                var service = new ViewService(new FakeViewFactory(remaining, first, second, next), new FakeViewAnimator());
                await service.ShowAsync<ThirdViewModel>();
                await service.ShowAsync<FirstViewModel>(ViewShowParams.Overlay());
                await service.ShowAsync<SecondViewModel>(ViewShowParams.Overlay());
                var close = service.CloseAllNonPersistentAsync();
                Assert.That(close.Status, Is.EqualTo(UniTaskStatus.Pending));
                if (closeSeparately) await service.HideAsync(first);
                if (reactivate)
                    Assert.That(await service.ShowAsync<FirstViewModel>(ViewShowParams.Overlay()), Is.SameAs(first));
                second.HideCompletion.TrySetResult();
                Assert.That(await close.SuppressCancellationThrow(), Is.False);
                Assert.That(first.HideCount, Is.EqualTo(reactivate ? 0 : 1));
                Assert.That(second.HideCount, Is.EqualTo(1));
                Assert.That(remaining.HideCount, Is.EqualTo(1));
                if (reactivate) Assert.That(service.ActiveViews, Is.EqualTo(new[] { first }));
                else Assert.That(service.ActiveViews, Is.Empty);
                Assert.That(await service.ShowAsync<ThirdViewModel>(ViewShowParams.Overlay()), Is.SameAs(next));
            }

            [TestCase(false)]
            [TestCase(true)]
            public async Task CloseAllPropagatesHideCancellationAndCacheClear(bool clear)
            {
                var first = new FakeView(new FirstViewModel());
                var second = new FakeView(new SecondViewModel()) { HideCompletion = new UniTaskCompletionSource() };
                var service = new ViewService(new FakeViewFactory(first, second), new FakeViewAnimator());
                await service.ShowAsync<FirstViewModel>();
                await service.ShowAsync<SecondViewModel>(ViewShowParams.Overlay());
                var close = service.CloseAllNonPersistentAsync();
                Assert.That(close.Status, Is.EqualTo(UniTaskStatus.Pending));
                if (clear)
                {
                    service.ClearCache();
                    second.HideCompletion.TrySetResult();
                }
                else second.HideCompletion.TrySetCanceled();
                Assert.That(await close.SuppressCancellationThrow(), Is.True);
                Assert.That(first.HideCount, Is.Zero);
            }

            [TestCase(false)]
            [TestCase(true)]
            public async Task OnShownCanCloseItsWindowUnlessCacheIsCleared(bool clear)
            {
                var first = CreateBindableView();
                try
                {
                    var factory = new FakeViewFactory(first);
                    var service = new ViewService(factory, new FakeViewAnimator());
                    var parameters = ViewShowParams.Instant().SetOnShown(() =>
                    {
                        if (!clear) return service.HideCurrentAsync();
                        service.ClearCache();
                        return UniTask.CompletedTask;
                    });
                    var result = await service.ShowAsync<FakeBindableView, FirstViewModel>(parameters).SuppressCancellationThrow();
                    Assert.That(result.IsCanceled, Is.EqualTo(clear));
                    Assert.That(factory.Destroyed, Is.EqualTo(new[] { first }));
                    Assert.That(service.CurrentView, Is.Null);
                }
                finally
                {
                    if (first != null) UnityEngine.Object.DestroyImmediate(first.gameObject);
                }
            }

            [TestCase(false)]
            [TestCase(true)]
            public async Task BackRestoresOnlyCanvasGroupControlledByRealFade(bool fade)
            {
                var first = CreateBindableView();
                try
                {
                    if (!fade)
                    {
                        var authored = first.gameObject.AddComponent<CanvasGroup>();
                        authored.alpha = 0.4f;
                        authored.interactable = false;
                        authored.blocksRaycasts = false;
                    }
                    var animator = new Core.Presentation.MVVM.Animation.ViewAnimator();
                    var service = new ViewService(new FakeViewFactory(first, new FakeView(new SecondViewModel())), animator);
                    var parameters = fade ? new ViewShowParams().SetAnimationDuration(1f) : ViewShowParams.Instant();
                    var show = service.ShowAsync<FakeBindableView, FirstViewModel>(parameters);
                    Assert.That(show.Status, Is.EqualTo(fade ? UniTaskStatus.Pending : UniTaskStatus.Succeeded));
                    await service.ShowAsync<SecondViewModel>();
                    Assert.That((await show.SuppressCancellationThrow()).IsCanceled, Is.EqualTo(fade));
                    await service.GoBackAsync();
                    var group = first.GetComponent<CanvasGroup>();
                    Assert.That(first.gameObject.activeSelf, Is.True);
                    Assert.That(service.CurrentView, Is.SameAs(first));
                    Assert.That(group.alpha, Is.EqualTo(fade ? 1f : 0.4f));
                    Assert.That(group.interactable, Is.EqualTo(fade));
                    Assert.That(group.blocksRaycasts, Is.EqualTo(fade));
                }
                finally
                {
                    if (first != null) UnityEngine.Object.DestroyImmediate(first.gameObject);
                }
            }

            [Test]
            public async Task LateShowDoesNotAnnounceReopenedPersistentViewTwice()
            {
                var pending = new UniTaskCompletionSource();
                var view = new FakeView(new FirstViewModel(), true, pending);
                var service = new ViewService(new FakeViewFactory(view), new FakeViewAnimator());
                var shown = new List<IView>();
                service.ViewShown += shown.Add;
                var parameters = new ViewShowParams();
                var old = service.ShowAsync<FirstViewModel>(parameters);
                Assert.That(old.Status, Is.EqualTo(UniTaskStatus.Pending));
                await service.HideAsync(view);
                Assert.That(await service.ShowAsync<FirstViewModel>(parameters), Is.SameAs(view));
                pending.TrySetResult();

                var result = await old.SuppressCancellationThrow();
                Assert.That(shown, Is.EqualTo(new[] { view }));
                Assert.That(result.IsCanceled, Is.True);
                Assert.That(service.ActiveViews, Is.EqualTo(new[] { view }));
            }

            [Test]
            public async Task InterruptedHideKeepsReopenedCanvasBelowLaterOverlay()
            {
                var first = CreateBindableView();
                first.Persistent = true;
                var overlay = new GameObject(nameof(OverlayView)).AddComponent<OverlayView>();
                try
                {
                    overlay.BindTo(new SecondViewModel());
                    var animation = new UniTaskCompletionSource();
                    var service = new ViewService(new FakeViewFactory(first, overlay), new FakeViewAnimator(animation));
                    await service.ShowAsync<FirstViewModel>();
                    var hide = service.HideAsync(first);
                    Assert.That(hide.Status, Is.EqualTo(UniTaskStatus.Pending));
                    Assert.That(await service.ShowAsync<FirstViewModel>(), Is.SameAs(first));
                    Assert.That(hide.Status, Is.EqualTo(UniTaskStatus.Canceled));
                    Assert.That(await hide.SuppressCancellationThrow(), Is.True);
                    await service.ShowAsync<SecondViewModel>(ViewShowParams.Overlay());

                    Assert.That(overlay.GetComponent<Canvas>().sortingOrder,
                        Is.GreaterThan(first.GetComponent<Canvas>().sortingOrder));
                }
                finally
                {
                    if (first != null) UnityEngine.Object.DestroyImmediate(first.gameObject);
                    if (overlay != null) UnityEngine.Object.DestroyImmediate(overlay.gameObject);
                }
            }

            [Test]
            public async Task SingleInterruptsAnimatedShowWithoutDestroyingHistoryEntry()
            {
                var first = CreateBindableView();
                try
                {
                    var next = new FakeView(new SecondViewModel());
                    var factory = new FakeViewFactory(first, next);
                    var animator = new FakeViewAnimator { ShowAnimation = new UniTaskCompletionSource() };
                    var service = new ViewService(factory, animator);
                    var old = service.ShowAsync<FakeBindableView, FirstViewModel>(new ViewShowParams());
                    Assert.That(old.Status, Is.EqualTo(UniTaskStatus.Pending));
                    await service.ShowAsync<SecondViewModel>();
                    Assert.That(old.Status, Is.EqualTo(UniTaskStatus.Canceled));
                    Assert.That((await old.SuppressCancellationThrow()).IsCanceled, Is.True);
                    Assert.That(factory.Destroyed, Is.Empty);
                    Assert.That(service.ViewHistory, Is.EqualTo(new[] { first }));
                    await service.GoBackAsync();

                    Assert.That(first.gameObject.activeSelf, Is.True);
                    Assert.That(service.CurrentView, Is.SameAs(first));
                    Assert.That(factory.Destroyed, Is.EqualTo(new[] { next }));
                }
                finally
                {
                    if (first != null) UnityEngine.Object.DestroyImmediate(first.gameObject);
                }
            }
        }

        private static FakeBindableView CreateBindableView()
        {
            var view = new GameObject(nameof(FakeBindableView)).AddComponent<FakeBindableView>();
            view.BindTo(new FirstViewModel());
            return view;
        }

        private sealed class FirstViewModel : DisposableObject
        {
        }

        private sealed class SecondViewModel : DisposableObject
        {
        }

        private sealed class ThirdViewModel : DisposableObject
        {
        }

        private sealed class FourthViewModel : DisposableObject
        {
        }

        private sealed class FakeView : IView, IShowable, IHideable, IUnbindable
        {
            private readonly UniTaskCompletionSource _showAnimation;

            public bool IsPersistent { get; }
            public IViewModel ViewModel { get; }
            public Exception HideError { get; set; }
            public int HideCount { get; private set; }
            public int ShowCount { get; private set; }
            public int UnbindCount { get; private set; }
            public UniTaskCompletionSource HideCompletion { get; set; }

            public FakeView(IViewModel viewModel, bool isPersistent = false, UniTaskCompletionSource showAnimation = null)
            {
                ViewModel = viewModel;
                IsPersistent = isPersistent;
                _showAnimation = showAnimation;
            }

            public UniTask ShowAsync()
            {
                ShowCount++;
                return ShowCount == 1 && _showAnimation != null ? _showAnimation.Task : UniTask.CompletedTask;
            }

            public void Unbind() => UnbindCount++;

            public UniTask HideAsync()
            {
                HideCount++;
                if (HideError != null) throw HideError;
                return HideCompletion?.Task ?? UniTask.CompletedTask;
            }

            public void Dispose()
            {
            }
        }

        private sealed class FakeBindableView : BindableView<FirstViewModel>
        {
            public bool Persistent { get; set; }
            public override bool IsPersistent => Persistent;

            protected override void OnBind(ref DisposableBag disposables)
            {
            }
        }

        private sealed class OverlayView : BindableView<SecondViewModel>
        {
            protected override void OnBind(ref DisposableBag disposables)
            {
            }
        }

        private sealed class FakeViewFactory : IViewFactory
        {
            private readonly Queue<IView> _views;

            public List<IView> Destroyed { get; } = new();
            public UniTaskCompletionSource<IView> Pending { get; set; }

            public FakeViewFactory(params IView[] views)
            {
                _views = new Queue<IView>(views);
            }

            public UniTask<IView> CreateAsync(Type viewModelType, ViewShowParams showParams = null)
            {
                var pending = Pending;
                Pending = null;
                return pending?.Task ?? UniTask.FromResult(_views.Dequeue());
            }

            public UniTask<TView> CreateAsync<TView, TViewModel>(Transform parent = null)
                where TView : BindableView<TViewModel>
                where TViewModel : DisposableObject => UniTask.FromResult((TView)_views.Dequeue());

            public UniTask<TView> CreateAsync<TView, TViewModel>(string address, Transform parent = null)
                where TView : BindableView<TViewModel>
                where TViewModel : DisposableObject => throw new NotSupportedException();

            public UniTask<TView> CreateAsync<TView, TViewModel>(ViewShowParams showParams)
                where TView : BindableView<TViewModel>
                where TViewModel : DisposableObject => UniTask.FromResult((TView)_views.Dequeue());

            public void Destroy(IView view)
            {
                Destroyed.Add(view);
                if (view is Component component)
                {
                    UnityEngine.Object.DestroyImmediate(component.gameObject);
                }
            }
        }

        private sealed class FakeViewAnimator : IViewAnimator
        {
            private readonly UniTaskCompletionSource _hideAnimation;
            private IView _hidingView;
            private IView _showingView;
            public UniTaskCompletionSource ShowAnimation { get; set; }

            public FakeViewAnimator(UniTaskCompletionSource hideAnimation = null)
            {
                _hideAnimation = hideAnimation;
            }

            public UniTask AnimateShowAsync(
                IView view,
                ViewTransitionStyle transitionStyle,
                float? duration = null)
            {
                _showingView = view;
                return ShowAnimation?.Task ?? UniTask.CompletedTask;
            }

            public UniTask AnimateHideAsync(
                IView view,
                ViewTransitionStyle transitionStyle,
                float? duration = null)
            {
                _hidingView = view;
                return _hideAnimation?.Task ?? UniTask.CompletedTask;
            }

            public void StopAnimation(IView view)
            {
                if (ReferenceEquals(view, _showingView))
                {
                    _showingView = null;
                    var animation = ShowAnimation;
                    ShowAnimation = null;
                    animation?.TrySetCanceled();
                }
                if (ReferenceEquals(view, _hidingView))
                {
                    _hidingView = null;
                    _hideAnimation?.TrySetCanceled();
                }
            }
        }
    }
}
