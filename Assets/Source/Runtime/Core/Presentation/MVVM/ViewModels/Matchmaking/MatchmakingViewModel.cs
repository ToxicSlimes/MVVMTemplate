using System;
using System.Collections.Generic;
using Core.Abstractions.MVVM.Models.Lobby;
using Core.Abstractions.MVVM.ViewModels;
using Core.Application.Commands.Common;
using Core.Application.Commands.Matchmaking;
using Core.Application.Handlers.Matchmaking;
using Core.Domain.Models.Lobby;
using Core.Mediator.Abstractions;
using Core.Mediator.Attributes;
using Cysharp.Threading.Tasks;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Matchmaking
{
    [GenerateViewCommands]
    public class MatchmakingViewModel : DisposableObject, IVisibilityAware
    {
        private const string RefreshingStatus = "Refreshing sessions...";

        private readonly ILobbyModel _model;
        private readonly IMediator _mediator;
        private readonly Subject<Unit> _sessionsUpdated = new();

        private readonly MatchmakingRoomFlow _roomFlow;
        private bool _refreshInProgress;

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
            _roomFlow = new MatchmakingRoomFlow(_model, _mediator, this, () => LifetimeToken);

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

        private void OnModelRosterChanged()
        {
            Nickname.Value = _model.Nickname;
            _roomFlow.OnRosterChanged();
        }

        private void OnModelSessionsChanged() => _sessionsUpdated.OnNext(Unit.Default);

        private void OnModelStatusChanged()
        {
            StatusText.Value = _model.StatusText;
            IsBusy.Value = _model.IsBusy;
        }

        private async UniTaskVoid OnCreate()
        {
            if (_refreshInProgress || _roomFlow.IsLaunching())
            {
                return;
            }

            await _roomFlow.Create();
        }

        private async UniTaskVoid OnJoin()
        {
            if (_refreshInProgress || _roomFlow.IsLaunching())
            {
                return;
            }

            await _roomFlow.JoinFromInput();
        }

        /// <summary>
        /// Вход по строке из списка. Код заодно подставляется в поле ввода: игрок видит, куда
        /// именно он идёт, и при обрыве может повторить попытку, ничего не набирая заново.
        /// </summary>
        public void JoinSession(string roomCode)
        {
            if (string.IsNullOrWhiteSpace(roomCode) || _refreshInProgress || _roomFlow.IsLaunching())
            {
                return;
            }

            _roomFlow.Join(roomCode, roomCode).Forget();
        }

        private async UniTaskVoid OnRefresh()
        {
            if (_refreshInProgress || _roomFlow.IsLaunching(updateStatus: false))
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
            if (_roomFlow.IsTransitioning)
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
