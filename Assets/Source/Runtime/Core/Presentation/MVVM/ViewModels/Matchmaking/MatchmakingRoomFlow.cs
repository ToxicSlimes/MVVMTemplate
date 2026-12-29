using System;
using System.Threading;
using Core.Abstractions.MVVM.Models.Lobby;
using Core.Abstractions.MVVM.Views;
using Core.Application.Commands.Matchmaking;
using Core.Application.Requests.Views;
using Core.Presentation.MVVM.ViewModels.ConnectingOverlay;
using Core.Presentation.MVVM.ViewModels.LobbyRoom;
using Core.Presentation.MVVM.Views.ConnectingOverlay;
using Core.Presentation.MVVM.Views.LobbyRoom;
using Core.Mediator.Abstractions;
using Cysharp.Threading.Tasks;

namespace Core.Presentation.MVVM.ViewModels.Matchmaking
{
    internal sealed class MatchmakingRoomFlow
    {
        private const string MissingCodeStatus = "Enter a room code";
        private const string BusyStatus = "Connecting, please wait...";

        private readonly ILobbyModel _model;
        private readonly IMediator _mediator;
        private readonly MatchmakingViewModel _viewModel;
        private readonly Func<CancellationToken> _lifetimeToken;

        private bool _roomNavigationHandled;
        private bool _openingRoom;
        private string _observedRoomCode;
        private long? _observedGeneration;
        private int _roomVersion;
        private long? _manualGeneration;
        private Func<bool> _ownsNavigation;
        private bool _manualConnectionInProgress;

        internal MatchmakingRoomFlow(ILobbyModel model, IMediator mediator, MatchmakingViewModel viewModel,
            Func<CancellationToken> lifetimeToken)
        {
            _model = model;
            _mediator = mediator;
            _viewModel = viewModel;
            _lifetimeToken = lifetimeToken;
            _observedRoomCode = _model.RoomCode;
            _observedGeneration = _model.RoomSessionGeneration;
        }

        internal bool IsTransitioning => _manualConnectionInProgress || _openingRoom;

        /// <summary>
        /// Пустой код комнаты означает, что комнаты больше нет — снимаем флаг перехода.
        /// Вьюмодель живёт в контейнере и переживает выход, поэтому без сброса второй заход
        /// в комнату не открыл бы экран.
        /// </summary>
        internal void OnRosterChanged()
        {
            if (_observedRoomCode != _model.RoomCode || _observedGeneration != _model.RoomSessionGeneration)
            {
                _observedRoomCode = _model.RoomCode;
                _observedGeneration = _model.RoomSessionGeneration;
                _roomVersion++;
                _roomNavigationHandled = false;
            }

            if (!_manualConnectionInProgress)
                OpenRoom().Forget();
        }

        private async UniTask OpenRoom()
        {
            if (_openingRoom)
                return;

            _openingRoom = true;
            try
            {
                while (!_viewModel.IsDisposed && !_roomNavigationHandled && !string.IsNullOrEmpty(_model.RoomCode))
                {
                    var version = _roomVersion;
                    if (_observedGeneration.HasValue && (_observedGeneration == _model.UnreadyRoomGeneration ||
                        (_observedGeneration == _manualGeneration && _ownsNavigation?.Invoke() != true)))
                        return;
                    await _mediator.Send(new ShowViewRequest<LobbyRoomToolkitView, LobbyRoomViewModel>(
                        () => !_viewModel.IsDisposed && version == _roomVersion));

                    if (!_viewModel.IsDisposed && version == _roomVersion)
                    {
                        _roomNavigationHandled = true;
                        return;
                    }
                }
            }
            finally
            {
                _openingRoom = false;
            }
        }

        /// <summary>
        /// Пока идёт подключение, второй запрос отбрасывается.
        /// </summary>
        /// <remarks>
        /// Старт сессии длится секунды, и всё это время кнопка остаётся нажимаемой. Раньше второй
        /// клик поднимал второй раннер: игрок входил в комнату дважды, занимая два места в ростере
        /// и получая два тела на матч. Нижний слой такой повтор теперь отвергает исключением, но
        /// доводить до него нельзя — обычный двойной клик не должен выглядеть как сбой.
        /// </remarks>
        internal bool IsLaunching(bool updateStatus = true)
        {
            if (IsTransitioning)
                return true;

            if (!_viewModel.IsBusy.Value)
                return false;

            if (updateStatus)
                _viewModel.StatusText.Value = BusyStatus;
            return true;
        }

        internal UniTask Create() => LaunchManualConnection(new CreateRoomCommand(_viewModel.Nickname.Value, OnStartingRoom));

        internal UniTask JoinFromInput()
        {
            if (string.IsNullOrWhiteSpace(_viewModel.RoomCodeInput.Value))
            {
                _viewModel.StatusText.Value = MissingCodeStatus;
                return UniTask.CompletedTask;
            }

            return Join(_viewModel.RoomCodeInput.Value);
        }

        internal UniTask Join(string roomCode, string selectedRoomCode = null) =>
            LaunchManualConnection(new JoinRoomCommand(roomCode, _viewModel.Nickname.Value, OnStartingRoom), selectedRoomCode);

        private void OnStartingRoom(string roomCode)
        {
            _manualGeneration = _model.UnreadyRoomGeneration;
        }

        private async UniTask LaunchManualConnection(IRequest<Nothing> command, string selectedRoomCode = null)
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken());
            var token = attempt.Token;
            var previousVersion = _roomVersion;
            var previousManualGeneration = _manualGeneration;
            _manualConnectionInProgress = true;
            Action cancel = attempt.Cancel;
            _model.CancelManualConnection = cancel;
            var overlayClosed = false;
            int? readyRoomVersion = null;
            try
            {
                var parameters = ViewShowParams.Overlay().SetTransition(ViewTransitionStyle.None);
                await _mediator.Send(new ShowViewRequest<ConnectingOverlayToolkitView, ConnectingOverlayViewModel>(
                    () => !token.IsCancellationRequested, parameters, async ownsNavigation =>
                    {
                        _ownsNavigation = ownsNavigation;
                        try
                        {
                            if (selectedRoomCode != null)
                                _viewModel.RoomCodeInput.Value = selectedRoomCode;
                            token.ThrowIfCancellationRequested();
                            await _mediator.Send(command, token);
                            if (_manualGeneration.HasValue && _manualGeneration != previousManualGeneration &&
                                _observedGeneration == _manualGeneration && !_model.UnreadyRoomGeneration.HasValue)
                                readyRoomVersion = _roomVersion;
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested)
                        {
                        }
                        finally
                        {
                            if (ReferenceEquals(_model.CancelManualConnection, cancel))
                                _model.CancelManualConnection = null;
                        }
                    }));
                overlayClosed = true;
            }
            finally
            {
                if (ReferenceEquals(_model.CancelManualConnection, cancel))
                    _model.CancelManualConnection = null;
                var canOpenAfterHideError = !overlayClosed && !token.IsCancellationRequested &&
                    readyRoomVersion == _roomVersion && _ownsNavigation?.Invoke() == true;
                if ((!overlayClosed && !canOpenAfterHideError) || token.IsCancellationRequested)
                    _ownsNavigation = null;
                _manualConnectionInProgress = false;
                if ((overlayClosed || canOpenAfterHideError) && previousVersion != _roomVersion)
                    OpenRoom().Forget();
            }
        }
    }
}
