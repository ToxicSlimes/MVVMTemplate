using System;
using System.Collections.Generic;
using System.Threading;
using Core.Abstractions.MVVM.Animation;
using Core.Abstractions.MVVM.Factory;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Core.Application.Commands.Matchmaking;
using Core.Application.Commands.Common;
using Core.Application.Handlers.Matchmaking;
using Core.Application.Handlers.Lobby;
using Core.Application.Handlers.Views;
using Core.Application.Notifications.Network;
using Core.Application.Requests.Views;
using Core.Mediator.Abstractions;
using Core.Network.Abstractions.Services;
using Core.Network.Abstractions.Entities;
using Core.Network.Abstractions.Types;
using Core.Presentation.MVVM.Models.Lobby;
using Core.Presentation.MVVM.Services;
using Core.Presentation.MVVM.ViewModels.ConnectingOverlay;
using Core.Presentation.MVVM.ViewModels.LobbyRoom;
using Core.Presentation.MVVM.ViewModels.Matchmaking;
using Core.Presentation.MVVM.Views.ConnectingOverlay;
using Core.Presentation.MVVM.Views.LobbyRoom;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using R3;
using UnityEngine;

namespace Core.Tests.Network
{
    public sealed class MatchmakingRefreshTests
    {
        [TestCase("create", "success")]
        [TestCase("join", "failure")]
        [TestCase("list", "cancel")]
        public void ManualLaunchOwnsOverlayUntilSettled(string route, string outcome)
        {
            var model = new LobbyModel { UnreadyRoomGeneration = 1 };
            var mediator = new FakeMediator(new FakeLobby());
            using var vm = new MatchmakingViewModel(model, mediator);
            using var overlay = new ConnectingOverlayViewModel(model, mediator);
            mediator.Overlay = overlay;

            switch (route)
            {
                case "create": vm.CreateCommand.Execute(Unit.Default); break;
                case "join":
                    vm.RoomCodeInput.Value = "ABC123";
                    vm.JoinCommand.Execute(Unit.Default);
                    break;
                case "list": vm.JoinSession("ABC123"); break;
            }

            Assert.That(mediator.OverlayShows, Is.EqualTo(1));
            Assert.That(mediator.LaunchCalls, Is.EqualTo(1));
            Assert.That(overlay.IsVisible.Value, Is.True);
            model.SetStatus("Waiting for transport", true);
            Assert.That(overlay.StatusText.Value, Is.EqualTo("Waiting for transport"));
            if (outcome == "cancel")
                overlay.CancelCommand.Execute(Unit.Default);
            Assert.That(mediator.LaunchToken.IsCancellationRequested, Is.EqualTo(outcome == "cancel"));

            if (outcome != "failure")
                model.SetNetworkRoom("ABC123", route == "create", 1);
            else
                model.SetStatus("Room not found", false);

            model.SetStatus(model.StatusText, false);
            vm.CreateCommand.Execute(Unit.Default);
            vm.RefreshCommand.Execute(Unit.Default);
            Assert.That(mediator.LaunchCalls, Is.EqualTo(1));
            Assert.That(mediator.RoomShows, Is.Zero);
            Assert.That(overlay.IsVisible.Value, Is.True);
            if (outcome == "success")
                model.UnreadyRoomGeneration = null;
            mediator.PendingLaunch.TrySetResult(Nothing.Value);
            Assert.That(mediator.OverlayHides, Is.EqualTo(1));
            Assert.That(overlay.IsVisible.Value, Is.False);
            Assert.That(mediator.RoomShows, Is.EqualTo(outcome == "success" ? 1 : 0));
            Assert.That(mediator.RoomOpenedUnderOverlay, Is.False);
            if (outcome == "cancel")
            {
                model.SetRoster(Array.Empty<Core.Domain.Models.Lobby.LobbyPlayerInfo>());
                Assert.That(mediator.RoomShows, Is.Zero);
                model.ClearRoom();
                model.SetRoom("ABC123", false);
                Assert.That(mediator.RoomShows, Is.EqualTo(1));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CancelledAttemptDoesNotSuppressReplacementRoom(bool reuseCode)
        {
            var model = new LobbyModel { UnreadyRoomGeneration = 1 };
            var mediator = new FakeMediator(new FakeLobby());
            using var vm = new MatchmakingViewModel(model, mediator);
            using var overlay = new ConnectingOverlayViewModel(model, mediator);
            mediator.Overlay = overlay;

            vm.JoinSession("ABC234");
            model.SetNetworkRoom("ABC234", false, 1);
            overlay.CancelCommand.Execute(Unit.Default);
            model.ClearRoom();
            model.SetRoom(reuseCode ? "ABC234" : "DEF567", false);
            Assert.That(mediator.RoomShows, Is.Zero);
            mediator.PendingLaunch.TrySetCanceled(mediator.LaunchToken);

            Assert.That(mediator.OverlayHides, Is.EqualTo(1));
            Assert.That(mediator.RoomShows, Is.EqualTo(1));
            Assert.That(mediator.RoomOpenedUnderOverlay, Is.False);
        }

        [Test]
        public async System.Threading.Tasks.Task SuccessfulManualJoinOpensOwnedRoomWhenOverlayHideThrows()
        {
            var lobby = new FakeLobby();
            var model = new LobbyModel();
            var runner = new SuspendedRunner();
            var factory = new SuspendedViewFactory();
            var views = new ViewService(factory, factory);
            await views.ShowAsync<MatchmakingViewModel>();
            var room = new NavigationView();
            factory.PendingRoom.TrySetResult(room);
            var hideError = new InvalidOperationException("overlay hide failed");
            factory.Overlay.HideError = hideError;
            var mediator = new FakeMediator(lobby)
            {
                Views = views,
                JoinHandler = new JoinRoomHandler(runner, lobby, null, runner, model)
            };
            using var vm = new MatchmakingViewModel(model, mediator);
            Exception reported = null;
            void Capture(Exception error) => reported = error;
            var dispatch = UniTaskScheduler.DispatchUnityMainThread;
            UniTaskScheduler.DispatchUnityMainThread = false;
            UniTaskScheduler.UnobservedTaskException += Capture;
            try
            {
                vm.RoomCodeInput.Value = "ABC234";
                vm.JoinCommand.Execute(Unit.Default);
                Assert.That(runner.Calls, Is.EqualTo(1));
                Assert.That(views.CurrentView, Is.SameAs(factory.Overlay));
                runner.IsRunning = true;
                var connected = new NetworkConnectedNotification(new NetworkSessionInfo("ABC234", null, 1, 4, true, true));
                await new RoomEnteredSyncHandler(model, runner).Handle(connected, default);
                Assert.That(room.ShowCount, Is.Zero);
                runner.Pending.TrySetResult(NetworkStartResult.Success);

                Assert.That(reported, Is.SameAs(hideError));
                Assert.That(factory.Overlay.HideCount, Is.EqualTo(1));
                Assert.That(factory.Destroyed, Is.EqualTo(new[] { factory.Overlay }));
                Assert.That(views.ActiveViews, Has.No.Member(factory.Overlay));
                Assert.That(model.CancelManualConnection, Is.Null);
                Assert.That(runner.IsRunning, Is.True);
                Assert.That(model.RoomCode, Is.EqualTo("ABC234"));
                Assert.That(model.RoomSessionGeneration, Is.EqualTo(runner.SessionGeneration));
                Assert.That(views.CurrentView, Is.SameAs(room));
                Assert.That(room.ShowCount, Is.EqualTo(1));
            }
            finally
            {
                UniTaskScheduler.UnobservedTaskException -= Capture;
                UniTaskScheduler.DispatchUnityMainThread = dispatch;
            }
        }

        [Test]
        public async System.Threading.Tasks.Task AlreadyAbandonedRoomDoesNotStartLoading()
        {
            var factory = new SuspendedViewFactory();
            var views = new ViewService(factory, factory);
            var original = await views.ShowAsync<MatchmakingViewModel>();
            var handler = new ShowViewRequestHandler<LobbyRoomToolkitView, LobbyRoomViewModel>(views);
            var opening = handler.Handle(new ShowViewRequest<LobbyRoomToolkitView, LobbyRoomViewModel>(() => false), default);
            Assert.That(opening.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            Assert.That(await opening, Is.False);
            Assert.That(views.CurrentView, Is.SameAs(original));
            Assert.That(factory.Destroyed, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async System.Threading.Tasks.Task LateRoomOpenLeavesReplacementCurrent(bool roomStillExists)
        {
            var factory = new SuspendedViewFactory();
            var views = new ViewService(factory, factory);
            await views.ShowAsync<MatchmakingViewModel>();
            var handler = new ShowViewRequestHandler<LobbyRoomToolkitView, LobbyRoomViewModel>(views);

            var stillCurrent = true;
            var opening = handler.Handle(
                new ShowViewRequest<LobbyRoomToolkitView, LobbyRoomViewModel>(() => stillCurrent), default);
            Assert.That(opening.Status, Is.EqualTo(UniTaskStatus.Pending));
            stillCurrent = roomStillExists;
            var replacement = (NavigationView)await views.ShowAsync<ConnectingOverlayViewModel>();
            var history = views.ViewHistory;
            var lateRoom = new NavigationView();
            var showedRoom = false;
            views.ViewShown += view => showedRoom |= ReferenceEquals(view, lateRoom);
            factory.PendingRoom.TrySetResult(lateRoom);

            Assert.That(await opening, Is.False);
            Assert.That(views.CurrentView, Is.SameAs(replacement));
            Assert.That(views.ViewHistory, Is.EqualTo(history));
            Assert.That(replacement.HideCount, Is.Zero);
            Assert.That(showedRoom, Is.False);
            Assert.That(lateRoom.ShowCount, Is.Zero);
            Assert.That(lateRoom.HideCount, Is.Zero);
            Assert.That(factory.Destroyed, Is.EqualTo(new[] { lateRoom }));
        }

        [Test]
        public async System.Threading.Tasks.Task SameRoomReplacementReportsReadyWhileOldCancelDelegateRemains()
        {
            var model = new LobbyModel();
            var runner = new SuspendedRunner { IsRunning = true };
            var handler = new RoomEnteredSyncHandler(model, runner);
            var connected = new NetworkConnectedNotification(new NetworkSessionInfo("ABC234", null, 1, 4, true, true));
            var mediator = new FakeMediator(new FakeLobby());
            using var vm = new MatchmakingViewModel(model, mediator);
            await handler.Handle(connected, default);
            Assert.That(mediator.RoomShows, Is.EqualTo(1));

            model.CancelManualConnection = () => { };
            model.SetStatus("Cleanup failed", false);
            runner.SessionGeneration++;
            await handler.Handle(connected, default);

            Assert.That(model.StatusText, Is.EqualTo("In room"));
            Assert.That(mediator.RoomShows, Is.EqualTo(2));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async System.Threading.Tasks.Task AdditiveReplacementRetainsNavigationDuringOverlayFlow(bool pendingOverlay)
        {
            var factory = new SuspendedViewFactory();
            var views = new ViewService(factory, factory);
            var source = await views.ShowAsync<MatchmakingViewModel>();
            if (pendingOverlay)
                factory.PendingOverlay = new UniTaskCompletionSource<IView>();
            var pendingLaunch = new UniTaskCompletionSource();
            Func<bool> ownsNavigation = null;
            var handler = new ShowViewRequestHandler<ConnectingOverlayToolkitView, ConnectingOverlayViewModel>(views);

            var operation = handler.Handle(new ShowViewRequest<ConnectingOverlayToolkitView, ConnectingOverlayViewModel>(
                () => true, ViewShowParams.Overlay(), guard =>
                {
                    ownsNavigation = guard;
                    return pendingLaunch.Task;
                }), default);
            var replacement = (NavigationView)await views.ShowAsync<MatchmakingViewModelReplacement>(ViewShowParams.Overlay());
            if (pendingOverlay)
                factory.PendingOverlay.TrySetResult(factory.Overlay);
            else
                pendingLaunch.TrySetResult();

            await operation;
            if (pendingOverlay)
                Assert.That(ownsNavigation, Is.Null);
            else
                Assert.That(ownsNavigation(), Is.False);
            Assert.That(views.CurrentView, Is.SameAs(replacement));
            Assert.That(views.ActiveViews, Has.Member(source));
            Assert.That(views.ActiveViews, Has.No.Member(factory.Overlay));
            Assert.That(replacement.HideCount, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CancelDuringStartOnlyStopsASessionReturnedByThatStart(bool lateSuccess)
        {
            var lobby = new FakeLobby();
            var model = new LobbyModel();
            var runner = new SuspendedRunner();
            var mediator = new FakeMediator(lobby)
            {
                JoinHandler = new JoinRoomHandler(runner, lobby, null, runner, model)
            };
            using var vm = new MatchmakingViewModel(model, mediator);
            using var overlay = new ConnectingOverlayViewModel(model, mediator);
            mediator.Overlay = overlay;

            vm.JoinSession("ABC234");
            Assert.That(runner.Calls, Is.EqualTo(1));
            Assert.That(overlay.StatusText.Value, Is.EqualTo("Joining ABC234..."));
            Assert.That(runner.IsRunning, Is.False);
            overlay.CancelCommand.Execute(Unit.Default);
            Assert.That(runner.Token.IsCancellationRequested, Is.True);
            Assert.That(runner.Shutdowns, Is.Zero);
            Assert.That(overlay.IsVisible.Value, Is.True);

            runner.IsRunning = true;
            if (lateSuccess)
            {
                model.SetNetworkRoom("ABC234", false, runner.SessionGeneration);
                runner.Pending.TrySetResult(NetworkStartResult.Success);
            }
            else
            {
                runner.Pending.TrySetCanceled(runner.Token);
            }

            Assert.That(runner.Shutdowns, Is.EqualTo(lateSuccess ? 1 : 0));
            Assert.That(runner.IsRunning, Is.EqualTo(!lateSuccess));
            Assert.That(model.IsBusy, Is.False);
            Assert.That(overlay.IsVisible.Value, Is.False);
            Assert.That(mediator.RoomShows, Is.Zero);
        }

        [Test]
        public void CancelDuringLobbyExitDrainsExitAndDoesNotStartRoom()
        {
            var lobby = new FakeLobby { PendingLeave = new UniTaskCompletionSource() };
            var model = new LobbyModel();
            var runner = new SuspendedRunner();
            var mediator = new FakeMediator(lobby)
            {
                JoinHandler = new JoinRoomHandler(runner, lobby, null, runner, model)
            };
            using var vm = new MatchmakingViewModel(model, mediator);
            using var overlay = new ConnectingOverlayViewModel(model, mediator);
            mediator.Overlay = overlay;

            vm.JoinSession("ABC234");
            overlay.CancelCommand.Execute(Unit.Default);
            Assert.That(runner.Calls, Is.Zero);
            Assert.That(overlay.IsVisible.Value, Is.True);
            Assert.That(lobby.LeaveToken.IsCancellationRequested, Is.False);
            Assert.That(overlay.StatusText.Value, Is.EqualTo("Cancelling connection..."));

            lobby.PendingLeave.TrySetResult();
            Assert.That(runner.Calls, Is.Zero);
            Assert.That(mediator.OverlayHides, Is.EqualTo(1));
            Assert.That(overlay.IsVisible.Value, Is.False);
            Assert.That(model.IsBusy, Is.False);
        }

        [Test]
        public void LateRoomViewIsClosedBeforeOpeningReplacementWithSameCode()
        {
            var model = new LobbyModel();
            var mediator = new FakeMediator(new FakeLobby()) { PendingRoom = new UniTaskCompletionSource<bool>() };
            using var vm = new MatchmakingViewModel(model, mediator);

            model.SetRoom("ABC234", false);
            model.ClearRoom();
            model.SetRoom("ABC234", false);
            Assert.That(mediator.RoomShows, Is.EqualTo(1));

            var pending = mediator.PendingRoom;
            mediator.PendingRoom = null;
            pending.TrySetResult(true);
            Assert.That(mediator.RoomHides, Is.EqualTo(1));
            Assert.That(mediator.RoomShows, Is.EqualTo(2));
            Assert.That(mediator.MatchmakingShows, Is.Zero);
        }

        [Test]
        public async System.Threading.Tasks.Task LateRoomViewWithoutReplacementRestoresMatchmaking()
        {
            var factory = new SuspendedViewFactory();
            var views = new ViewService(factory, factory);
            var source = await views.ShowAsync<MatchmakingViewModel>();
            var handler = new ShowViewRequestHandler<LobbyRoomToolkitView, LobbyRoomViewModel>(views);
            var valid = true;
            var opening = handler.Handle(
                new ShowViewRequest<LobbyRoomToolkitView, LobbyRoomViewModel>(() => valid), default);

            valid = false;
            var lateRoom = new NavigationView();
            var showedRoom = false;
            views.ViewShown += view => showedRoom |= ReferenceEquals(view, lateRoom);
            factory.PendingRoom.TrySetResult(lateRoom);

            Assert.That(await opening, Is.True);
            Assert.That(views.CurrentView, Is.SameAs(source));
            Assert.That(views.ViewHistory, Is.Empty);
            Assert.That(showedRoom, Is.False);
            Assert.That(lateRoom.ShowCount, Is.Zero);
            Assert.That(lateRoom.HideCount, Is.Zero);
            Assert.That(factory.Destroyed, Is.EqualTo(new[] { lateRoom }));
        }

        [Test]
        public async System.Threading.Tasks.Task HostReportsReadyOnlyAfterGameSessionSpawn()
        {
            var lobby = new FakeLobby();
            var model = new LobbyModel { CancelManualConnection = () => { } };
            var runner = new SuspendedRunner { IsRunning = true };
            var spawner = new SuspendedSpawner();
            var launch = new CreateRoomHandler(runner, lobby, spawner, runner, model)
                .Handle(new CreateRoomCommand(model.Nickname), default);
            await new RoomEnteredSyncHandler(model, runner).Handle(new NetworkConnectedNotification(
                new NetworkSessionInfo("ABC234", null, 1, 4, true, true)), default);
            runner.Pending.TrySetResult(NetworkStartResult.Success);

            Assert.That(model.StatusText, Is.EqualTo("Creating room..."));
            Assert.That(model.IsBusy, Is.True);
            spawner.Pending.TrySetResult(null);
            await launch;
            Assert.That(model.StatusText, Is.EqualTo("In room"));
            Assert.That(model.IsBusy, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SpawnFailureKeepsOriginalErrorAndOnlyStopsOwnedGeneration(bool replaced)
        {
            var lobby = new FakeLobby();
            var model = new LobbyModel();
            var runner = new SuspendedRunner { IsRunning = true };
            var spawner = new SuspendedSpawner();
            var launch = new CreateRoomHandler(runner, lobby, spawner, runner, model)
                .Handle(new CreateRoomCommand(model.Nickname), default).AsTask();
            runner.Pending.TrySetResult(NetworkStartResult.Success);
            if (replaced)
                runner.SessionGeneration++;
            var failure = new InvalidOperationException("spawn failed");
            spawner.Pending.TrySetException(failure);

            Assert.That(Assert.ThrowsAsync<InvalidOperationException>(async () => await launch), Is.SameAs(failure));
            Assert.That(runner.Shutdowns, Is.EqualTo(replaced ? 0 : 1));
            if (!replaced)
                Assert.That(model.StatusText, Is.EqualTo(failure.Message));
        }

        [Test]
        public void FailedCancelCleanupIsNotReportedAsOrdinaryCancellation()
        {
            var lobby = new FakeLobby();
            var cleanup = new InvalidOperationException("shutdown failed");
            var runner = new SuspendedRunner { ShutdownError = cleanup };
            var model = new LobbyModel();
            using var cancel = new CancellationTokenSource();
            var launch = new JoinRoomHandler(runner, lobby, null, runner, model)
                .Handle(new JoinRoomCommand("ABC234", model.Nickname), cancel.Token).AsTask();
            runner.IsRunning = true;
            cancel.Cancel();
            runner.Pending.TrySetResult(NetworkStartResult.Success);

            var error = Assert.ThrowsAsync<AggregateException>(async () => await launch);
            Assert.That(error.InnerExceptions[0], Is.InstanceOf<OperationCanceledException>());
            Assert.That(error.InnerExceptions[1], Is.SameAs(cleanup));
            Assert.That(model.StatusText, Does.Contain(cleanup.Message));
            Assert.That(model.IsBusy, Is.False);
            Assert.That(runner.IsRunning, Is.True);
        }

        [Test]
        public void FailedCancelCleanupClosesOverlayAndReportsDiagnostic()
        {
            var lobby = new FakeLobby();
            var cleanup = new InvalidOperationException("shutdown failed");
            var runner = new SuspendedRunner { ShutdownError = cleanup };
            var model = new LobbyModel();
            var mediator = new FakeMediator(lobby)
            {
                JoinHandler = new JoinRoomHandler(runner, lobby, null, runner, model)
            };
            using var vm = new MatchmakingViewModel(model, mediator);
            using var overlay = new ConnectingOverlayViewModel(model, mediator);
            mediator.Overlay = overlay;
            Exception reported = null;
            void Capture(Exception error) => reported = error;
            var dispatch = UniTaskScheduler.DispatchUnityMainThread;
            UniTaskScheduler.DispatchUnityMainThread = false;
            UniTaskScheduler.UnobservedTaskException += Capture;
            try
            {
                vm.JoinSession("ABC234");
                overlay.CancelCommand.Execute(Unit.Default);
                runner.IsRunning = true;
                runner.Pending.TrySetResult(NetworkStartResult.Success);

                Assert.That(mediator.OverlayHides, Is.EqualTo(1));
                Assert.That(mediator.RoomShows, Is.Zero);
                Assert.That(vm.StatusText.Value, Does.Contain(cleanup.Message));
                Assert.That(reported, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)reported).InnerExceptions[1], Is.SameAs(cleanup));
            }
            finally
            {
                UniTaskScheduler.UnobservedTaskException -= Capture;
                UniTaskScheduler.DispatchUnityMainThread = dispatch;
            }
        }

        [Test]
        public void SuccessfulRefreshRestoresModelStatus()
        {
            var lobby = new FakeLobby();
            var model = new LobbyModel();
            var mediator = new FakeMediator(lobby);
            using var vm = new MatchmakingViewModel(model, mediator);
            vm.RefreshCommand.Execute(Unit.Default);
            Assert.That(vm.StatusText.Value, Is.EqualTo("Refreshing sessions..."));
            lobby.Pending.TrySetResult(NetworkStartResult.Success);
            Assert.That(vm.StatusText.Value, Is.EqualTo(model.StatusText));
            Assert.That(lobby.Calls, Is.EqualTo(1));
            Assert.That(mediator.OverlayShows, Is.Zero);
        }

        [Test]
        public void AutomaticRoomEntryDoesNotShowConnectionOverlay()
        {
            var model = new LobbyModel();
            var mediator = new FakeMediator(new FakeLobby());
            using var vm = new MatchmakingViewModel(model, mediator);

            model.SetRoom("ABC234", false);

            Assert.That(mediator.RoomShows, Is.EqualTo(1));
            Assert.That(mediator.OverlayShows, Is.Zero);
        }

        [Test]
        public void FailedRefreshReportsFailure()
        {
            var lobby = new FakeLobby();
            using var vm = new MatchmakingViewModel(new LobbyModel(), new FakeMediator(lobby));
            vm.RefreshCommand.Execute(Unit.Default);
            lobby.Pending.TrySetResult(NetworkStartResult.Failure("private", NetworkShutdownReason.InvalidArguments));
            Assert.That(vm.StatusText.Value, Is.EqualTo("Could not refresh sessions"));
        }

        [Test]
        public void RefreshWhileConnectingDoesNotJoinOrChangeStatus()
        {
            var lobby = new FakeLobby();
            var model = new LobbyModel();
            model.SetStatus("Connecting to room...", true);
            using var vm = new MatchmakingViewModel(model, new FakeMediator(lobby));
            vm.RefreshCommand.Execute(Unit.Default);
            Assert.That(lobby.Calls, Is.Zero);
            Assert.That(vm.StatusText.Value, Is.EqualTo("Connecting to room..."));
            Assert.That(vm.IsBusy.Value, Is.True);
        }

        [Test]
        public void OverlappingRefreshIsIgnoredAndNextRefreshIsAllowed()
        {
            var lobby = new FakeLobby();
            using var vm = new MatchmakingViewModel(new LobbyModel(), new FakeMediator(lobby));
            vm.RefreshCommand.Execute(Unit.Default);
            vm.RefreshCommand.Execute(Unit.Default);
            Assert.That(lobby.Calls, Is.EqualTo(1));
            Assert.That(vm.IsBusy.Value, Is.False);
            lobby.Pending.TrySetResult(NetworkStartResult.Success);
            vm.RefreshCommand.Execute(Unit.Default);
            Assert.That(lobby.Calls, Is.EqualTo(2));
            lobby.Pending.TrySetResult(NetworkStartResult.Success);
        }

        [Test]
        public void ExpectedFailureReleasesRefreshGuard()
        {
            var lobby = new FakeLobby();
            using var vm = new MatchmakingViewModel(new LobbyModel(), new FakeMediator(lobby));
            vm.RefreshCommand.Execute(Unit.Default);
            lobby.Pending.TrySetResult(NetworkStartResult.Failure("private", NetworkShutdownReason.InvalidArguments));
            vm.RefreshCommand.Execute(Unit.Default);
            Assert.That(lobby.Calls, Is.EqualTo(2));
            lobby.Pending.TrySetResult(NetworkStartResult.Success);
        }

        [Test]
        public void CancellationReleasesRefreshGuardAndRestoresStatus()
        {
            var lobby = new FakeLobby();
            var model = new LobbyModel();
            using var vm = new MatchmakingViewModel(model, new FakeMediator(lobby));
            Exception reported = null;
            void Capture(Exception exception) => reported = exception;
            var dispatch = UniTaskScheduler.DispatchUnityMainThread;
            var propagate = UniTaskScheduler.PropagateOperationCanceledException;
            UniTaskScheduler.DispatchUnityMainThread = false;
            UniTaskScheduler.PropagateOperationCanceledException = true;
            UniTaskScheduler.UnobservedTaskException += Capture;
            try
            {
                vm.RefreshCommand.Execute(Unit.Default);
                lobby.Pending.TrySetCanceled();
                Assert.That(reported, Is.InstanceOf<OperationCanceledException>());
                Assert.That(vm.StatusText.Value, Is.EqualTo(model.StatusText));
                vm.RefreshCommand.Execute(Unit.Default);
                Assert.That(lobby.Calls, Is.EqualTo(2));
                lobby.Pending.TrySetResult(NetworkStartResult.Success);
            }
            finally
            {
                UniTaskScheduler.UnobservedTaskException -= Capture;
                UniTaskScheduler.DispatchUnityMainThread = dispatch;
                UniTaskScheduler.PropagateOperationCanceledException = propagate;
            }
        }

        [Test]
        public void UnexpectedExceptionIsReportedAndReleasesRefreshGuard()
        {
            var lobby = new FakeLobby();
            using var vm = new MatchmakingViewModel(new LobbyModel(), new FakeMediator(lobby));
            var error = new InvalidOperationException("unexpected");
            Exception reported = null;
            void Capture(Exception exception) => reported = exception;
            var dispatch = UniTaskScheduler.DispatchUnityMainThread;
            UniTaskScheduler.DispatchUnityMainThread = false;
            UniTaskScheduler.UnobservedTaskException += Capture;
            try
            {
                vm.RefreshCommand.Execute(Unit.Default);
                lobby.Pending.TrySetException(error);
                Assert.That(reported, Is.SameAs(error));
                vm.RefreshCommand.Execute(Unit.Default);
                Assert.That(lobby.Calls, Is.EqualTo(2));
                lobby.Pending.TrySetResult(NetworkStartResult.Success);
            }
            finally
            {
                UniTaskScheduler.UnobservedTaskException -= Capture;
                UniTaskScheduler.DispatchUnityMainThread = dispatch;
            }
        }

        private sealed class NavigationView : IView, IShowable, IHideable
        {
            public bool IsPersistent => false;
            public IViewModel ViewModel => null;
            public int HideCount { get; private set; }
            public int ShowCount { get; private set; }
            public Exception HideError;
            public UniTask ShowAsync()
            {
                ShowCount++;
                return UniTask.CompletedTask;
            }
            public UniTask HideAsync()
            {
                HideCount++;
                return HideError == null ? UniTask.CompletedTask : UniTask.FromException(HideError);
            }
            public void Dispose() { }
        }

        private sealed class MatchmakingViewModelReplacement : DisposableObject { }

        private sealed class SuspendedViewFactory : IViewFactory, IViewAnimator
        {
            public readonly UniTaskCompletionSource<IView> PendingRoom = new();
            public readonly List<IView> Destroyed = new();
            public readonly NavigationView Overlay = new();
            public UniTaskCompletionSource<IView> PendingOverlay;

            public UniTask<IView> CreateAsync(Type viewModelType, ViewShowParams showParams = null)
            {
                if (viewModelType == typeof(ConnectingOverlayViewModel))
                    return PendingOverlay == null ? UniTask.FromResult<IView>(Overlay) : PendingOverlay.Task;
                return viewModelType == typeof(LobbyRoomViewModel) ? PendingRoom.Task : UniTask.FromResult<IView>(new NavigationView());
            }

            public UniTask<TView> CreateAsync<TView, TViewModel>(Transform parent = null)
                where TView : BindableView<TViewModel> where TViewModel : DisposableObject => throw new NotSupportedException();
            public UniTask<TView> CreateAsync<TView, TViewModel>(string address, Transform parent = null)
                where TView : BindableView<TViewModel> where TViewModel : DisposableObject => throw new NotSupportedException();
            public UniTask<TView> CreateAsync<TView, TViewModel>(ViewShowParams showParams)
                where TView : BindableView<TViewModel> where TViewModel : DisposableObject => throw new NotSupportedException();
            public void Destroy(IView view) => Destroyed.Add(view);
            public UniTask AnimateShowAsync(IView view, ViewTransitionStyle transitionStyle, float? duration = null) => UniTask.CompletedTask;
            public UniTask AnimateHideAsync(IView view, ViewTransitionStyle transitionStyle, float? duration = null) => UniTask.CompletedTask;
            public void StopAnimation(IView view) { }
        }

        private sealed class FakeLobby : INetworkLobby
        {
            public int Calls;
            public UniTaskCompletionSource<NetworkStartResult> Pending;
            public UniTaskCompletionSource PendingLeave;
            public CancellationToken LeaveToken;
            public bool IsInLobby => false;
            public IReadOnlyList<NetworkSessionInfo> Sessions => Array.Empty<NetworkSessionInfo>();
            public UniTask<NetworkStartResult> JoinAsync(string lobbyName = null, CancellationToken cancellationToken = default)
            {
                Calls++;
                Pending = new UniTaskCompletionSource<NetworkStartResult>();
                return Pending.Task;
            }
            public UniTask LeaveAsync(CancellationToken cancellationToken = default)
            {
                LeaveToken = cancellationToken;
                return PendingLeave == null ? UniTask.CompletedTask : PendingLeave.Task;
            }
        }

        private sealed class FakeMediator : IMediator
        {
            private readonly RefreshSessionListHandler _handler;
            public ViewService Views;
            public JoinRoomHandler JoinHandler;
            public ConnectingOverlayViewModel Overlay;
            public int OverlayShows;
            public int OverlayHides;
            public int RoomShows;
            public int RoomHides;
            public int MatchmakingShows;
            public UniTaskCompletionSource<bool> PendingRoom;
            public bool RoomOpenedUnderOverlay;
            public int LaunchCalls;
            public CancellationToken LaunchToken;
            public readonly UniTaskCompletionSource<Nothing> PendingLaunch = new();

            public FakeMediator(INetworkLobby lobby) => _handler = new RefreshSessionListHandler(lobby);
            public UniTask<T> Send<T>(IRequest<T> request, CancellationToken cancellationToken = default)
            {
                if (request is RefreshSessionListCommand command && typeof(T) == typeof(Nothing))
                    return (UniTask<T>)(object)_handler.Handle(command, cancellationToken);
                if (request is ShowViewRequest<ConnectingOverlayToolkitView, ConnectingOverlayViewModel> overlay)
                    return (UniTask<T>)(object)(Views == null ? ShowOverlay(overlay) :
                        new ShowViewRequestHandler<ConnectingOverlayToolkitView, ConnectingOverlayViewModel>(Views)
                            .Handle(overlay, cancellationToken));
                else if (request is ShowViewRequest<LobbyRoomToolkitView, LobbyRoomViewModel> room)
                {
                    if (Views != null)
                        return (UniTask<T>)(object)new ShowViewRequestHandler<LobbyRoomToolkitView, LobbyRoomViewModel>(Views)
                            .Handle(room, cancellationToken);
                    RoomOpenedUnderOverlay = Overlay?.IsVisible.Value == true;
                    RoomShows++;
                    if (PendingRoom != null)
                        return (UniTask<T>)(object)CompleteRoomShow(PendingRoom.Task, room);
                }
                else if (request is NavigateBackCommand)
                {
                    RoomHides++;
                    MatchmakingShows++;
                    return UniTask.FromResult((T)(object)Nothing.Value);
                }
                else if (request is CreateRoomCommand || request is JoinRoomCommand)
                {
                    LaunchCalls++;
                    LaunchToken = cancellationToken;
                    if (JoinHandler != null && request is JoinRoomCommand join)
                        return (UniTask<T>)(object)JoinHandler.Handle(join, cancellationToken);
                    if (request is JoinRoomCommand fakeJoin)
                        fakeJoin.OnStartingRoom?.Invoke(RoomCodeGenerator.Normalize(fakeJoin.RoomCode));
                    else if (request is CreateRoomCommand create)
                        create.OnStartingRoom?.Invoke("ABC123");
                    return (UniTask<T>)(object)PendingLaunch.Task;
                }
                else
                {
                    throw new NotSupportedException();
                }
                return UniTask.FromResult((T)(object)true);
            }
            private async UniTask<bool> CompleteRoomShow(UniTask<bool> pending, ShowViewRequest<LobbyRoomToolkitView, LobbyRoomViewModel> room)
            {
                var shown = await pending;
                if (shown && room.CanKeepView?.Invoke() == false)
                    RoomHides++;
                return shown;
            }
            private async UniTask<bool> ShowOverlay(ShowViewRequest<ConnectingOverlayToolkitView, ConnectingOverlayViewModel> request)
            {
                OverlayShows++;
                Overlay.IsVisible.Value = true;
                try { await request.WhileShown(() => true); }
                finally
                {
                    OverlayHides++;
                    Overlay.IsVisible.Value = false;
                }
                return true;
            }
            public UniTask Send(IRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public IUniTaskAsyncEnumerable<T> CreateStream<T>(IStreamRequest<T> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public UniTask Publish<T>(T notification, CancellationToken cancellationToken = default) where T : INotification => throw new NotSupportedException();
            public Observable<T> CreateNotificationObservable<T>() where T : INotification => throw new NotSupportedException();
        }

        private sealed class SuspendedSpawner : INetworkSpawner
        {
            public readonly UniTaskCompletionSource<INetworkEntity> Pending = new();

            public UniTask<INetworkEntity> SpawnAsync(NetworkPrefabKey prefab, Vector3? position = null,
                Quaternion? rotation = null, NetworkPlayerId? inputAuthority = null,
                Action<INetworkEntity> beforeSpawned = null, CancellationToken cancellationToken = default) => Pending.Task;

            public INetworkEntity Spawn(NetworkPrefabKey prefab, Vector3? position = null,
                Quaternion? rotation = null, NetworkPlayerId? inputAuthority = null,
                Action<INetworkEntity> beforeSpawned = null) => throw new NotSupportedException();

            public void Despawn(INetworkEntity entity) => throw new NotSupportedException();
            public bool TryGetEntity(NetworkEntityId id, out INetworkEntity entity) => throw new NotSupportedException();
        }

        private sealed class SuspendedRunner : INetworkRunnerController, INetworkSessionOptionsProvider
        {
            public readonly UniTaskCompletionSource<NetworkStartResult> Pending = new();
            public CancellationToken Token;
            public int Calls;
            public int Shutdowns;
            public bool IsRunning { get; set; }
            public long SessionGeneration { get; set; } = 1;
            public Exception ShutdownError;
            public NetworkMode Mode => NetworkMode.Client;
            public NetworkPlayerId LocalPlayer => default;
            public IReadOnlyList<NetworkPlayerId> ActivePlayers => Array.Empty<NetworkPlayerId>();
            public NetworkSessionInfo Session => default;
            public bool IsStateAuthority => false;

            public bool TryGet(out NetworkSessionOptions options)
            {
                options = new NetworkSessionOptions(4, true, true, null);
                return true;
            }

            public UniTask<NetworkStartResult> StartAsync(NetworkStartRequest request, CancellationToken cancellationToken = default)
            {
                Calls++;
                SessionGeneration++;
                Token = cancellationToken;
                return Pending.Task;
            }

            public UniTask ShutdownAsync(CancellationToken cancellationToken = default)
            {
                Shutdowns++;
                if (ShutdownError != null)
                    return UniTask.FromException(ShutdownError);
                IsRunning = false;
                return UniTask.CompletedTask;
            }

            public void Start(NetworkStartRequest request, Action<NetworkStartResult> onCompleted = null) => throw new NotSupportedException();
            public void Shutdown() => throw new NotSupportedException();
            public void LoadNetworkScene(string scenePath) => throw new NotSupportedException();
            public UniTask LoadNetworkSceneAsync(string scenePath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public void Dispose() { }
        }
    }
}