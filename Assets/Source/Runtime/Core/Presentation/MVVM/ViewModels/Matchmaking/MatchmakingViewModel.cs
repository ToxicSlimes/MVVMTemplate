using System;
using System.Collections.Generic;
using System.Threading;
using Core.Abstractions.MVVM.Models.Lobby;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Core.Application.Commands.Common;
using Core.Application.Commands.Matchmaking;
using Core.Application.Handlers.Matchmaking;
using Core.Application.Requests.Views;
using Core.Domain.Models.Lobby;
using Core.Presentation.MVVM.ViewModels.ConnectingOverlay;
using Core.Presentation.MVVM.ViewModels.LobbyRoom;
using Core.Presentation.MVVM.Views.ConnectingOverlay;
using Core.Presentation.MVVM.Views.LobbyRoom;
using Core.Mediator.Abstractions;
using Core.Mediator.Attributes;
using Cysharp.Threading.Tasks;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Matchmaking
{
    [GenerateViewCommands]
    public class MatchmakingViewModel : DisposableObject, IVisibilityAware
    {
        private const string MissingCodeStatus = "Enter a room code";
        private const string RefreshingStatus = "Refreshing sessions...";
        private const string BusyStatus = "Connecting, please wait...";

        private readonly ILobbyModel _model;
        private readonly IMediator _mediator;
        private readonly Subject<Unit> _sessionsUpdated = new();

        private bool _roomNavigationHandled;
        private bool _openingRoom;
        private string _observedRoomCode;
        private long? _observedGeneration;
        private int _roomVersion;
        private long? _manualGeneration;
        private Func<bool> _ownsNavigation;
        private bool _refreshInProgress;
        private bool _manualConnectionInProgress;

        public ReactiveProperty<string> Nickname { get; }
        public ReactiveProperty<string> RoomCodeInput { get; }
        public ReactiveProperty<string> StatusText { get; }
        public ReactiveProperty<bool> IsBusy { get; }
        public ReactiveProperty<bool> IsVisible { get; }

        public IReadOnlyList<SessionSummary> Sessions => _model.Sessions;

        public Observable<Unit> SessionsUpdated => _sessionsUpdated;

        public ReactiveCommand<Unit> CreateCommand { get; set; }
        public ReactiveCommand<Unit> JoinCommand { get; set; }
        public ReactiveCommand<Unit> RefreshCommand { get; set; }
        public ReactiveCommand<Unit> BackCommand { get; set; }

        public MatchmakingViewModel(ILobbyModel model, IMediator mediator)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
            _observedRoomCode = _model.RoomCode;
            _observedGeneration = _model.RoomSessionGeneration;

            Nickname = new ReactiveProperty<string>(_model.Nickname);
            RoomCodeInput = new ReactiveProperty<string>(string.Empty);
            StatusText = new ReactiveProperty<string>(_model.StatusText);
            IsBusy = new ReactiveProperty<bool>(_model.IsBusy);
            IsVisible = new ReactiveProperty<bool>(false);

            _sessionsUpdated.AddTo(ref Disposables);

            SetupModelSubscriptions();
            SetupViewModelSubscriptions();
            SetupCommands();
        }

        private void SetupModelSubscriptions()
        {
            _model.RosterChanged += OnModelRosterChanged;
            _model.SessionsChanged += OnModelSessionsChanged;
            _model.StatusChanged += OnModelStatusChanged;
        }

        private void SetupViewModelSubscriptions()
        {
            Nickname
                .Subscribe(this, static (v, s) => s._model.SetNickname(v))
                .AddTo(ref Disposables);
        }

        private void SetupCommands()
        {
            CreateCommand = new ReactiveCommand<Unit>(_ => OnCreate().Forget());
            CreateCommand.AddTo(ref Disposables);

            JoinCommand = new ReactiveCommand<Unit>(_ => OnJoin().Forget());
            JoinCommand.AddTo(ref Disposables);

            RefreshCommand = new ReactiveCommand<Unit>(_ => OnRefresh().Forget());
            RefreshCommand.AddTo(ref Disposables);

            BackCommand = new ReactiveCommand<Unit>(_ => OnBack().Forget());
            BackCommand.AddTo(ref Disposables);
        }

        /// <summary>
        /// Пустой код комнаты означает, что комнаты больше нет — снимаем флаг перехода.
        /// Вьюмодель живёт в контейнере и переживает выход, поэтому без сброса второй заход
        /// в комнату не открыл бы экран.
        /// </summary>
        private void OnModelRosterChanged()
        {
            Nickname.Value = _model.Nickname;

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
                while (!IsDisposed && !_roomNavigationHandled && !string.IsNullOrEmpty(_model.RoomCode))
                {
                    var version = _roomVersion;
                    if (_observedGeneration.HasValue && (_observedGeneration == _model.UnreadyRoomGeneration ||
                        (_observedGeneration == _manualGeneration && _ownsNavigation?.Invoke() != true)))
                        return;
                    if (!await _mediator.Send(new ShowViewRequest<LobbyRoomToolkitView, LobbyRoomViewModel>(
                            () => !IsDisposed && version == _roomVersion)))
                    {
                        if (!IsDisposed && version == _roomVersion)
                        {
                            _roomNavigationHandled = true;
                            return;
                        }
                        continue;
                    }

                    if (!IsDisposed && version == _roomVersion)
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

        private void OnModelSessionsChanged() => _sessionsUpdated.OnNext(Unit.Default);

        private void OnModelStatusChanged()
        {
            StatusText.Value = _model.StatusText;
            IsBusy.Value = _model.IsBusy;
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
        private bool IsLaunching(bool updateStatus = true)
        {
            if (_manualConnectionInProgress || _openingRoom)
                return true;

            if (!IsBusy.Value)
            {
                return false;
            }

            if (updateStatus)
                StatusText.Value = BusyStatus;
            return true;
        }

        private async UniTaskVoid OnCreate()
        {
            if (_refreshInProgress || IsLaunching())
            {
                return;
            }

            await LaunchManualConnection(new CreateRoomCommand(Nickname.Value, OnStartingRoom));
        }

        private async UniTaskVoid OnJoin()
        {
            if (_refreshInProgress || IsLaunching())
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(RoomCodeInput.Value))
            {
                StatusText.Value = MissingCodeStatus;
                return;
            }

            await LaunchManualConnection(new JoinRoomCommand(RoomCodeInput.Value, Nickname.Value, OnStartingRoom));
        }

        private void OnStartingRoom(string roomCode)
        {
            _manualGeneration = _model.UnreadyRoomGeneration;
        }

        private async UniTask LaunchManualConnection(IRequest<Nothing> command, string selectedRoomCode = null)
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(LifetimeToken);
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
                                RoomCodeInput.Value = selectedRoomCode;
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

        /// <summary>
        /// Вход по строке из списка. Код заодно подставляется в поле ввода: игрок видит, куда
        /// именно он идёт, и при обрыве может повторить попытку, ничего не набирая заново.
        /// </summary>
        public void JoinSession(string roomCode)
        {
            if (string.IsNullOrWhiteSpace(roomCode) || _refreshInProgress || IsLaunching())
            {
                return;
            }

            LaunchManualConnection(new JoinRoomCommand(roomCode, Nickname.Value, OnStartingRoom), roomCode).Forget();
        }

        private async UniTaskVoid OnRefresh()
        {
            if (_refreshInProgress || IsLaunching(updateStatus: false))
                return;

            // UI callbacks run on the main thread; reserve before notifying observers or awaiting.
            _refreshInProgress = true;
            var succeeded = false;
            var cancelled = false;
            try
            {
                StatusText.Value = RefreshingStatus;
                await _mediator.Send(new RefreshSessionListCommand());
                succeeded = true;
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                throw;
            }
            catch (RefreshSessionListHandler.LobbyJoinFailedException)
            {
                // An unsuccessful join is an expected result; unexpected exceptions still propagate.
            }
            finally
            {
                try
                {
                    if (StatusText.Value == RefreshingStatus)
                        StatusText.Value = succeeded || cancelled ? _model.StatusText : "Could not refresh sessions";
                }
                finally
                {
                    _refreshInProgress = false;
                }
            }
        }

        private async UniTaskVoid OnBack()
        {
            if (_manualConnectionInProgress || _openingRoom)
                return;

            await _mediator.Send(new NavigateBackCommand());
        }

        public override void Dispose()
        {
            _model.RosterChanged -= OnModelRosterChanged;
            _model.SessionsChanged -= OnModelSessionsChanged;
            _model.StatusChanged -= OnModelStatusChanged;
            base.Dispose();
        }
    }
}
