using System;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Models.Lobby;
using Core.Abstractions.MVVM.Views;
using Core.Domain.Enums;
using Core.Abstractions.Services.Input;
using Core.Application.Commands.Common;
using Core.Application.Commands.Matchmaking;
using Core.Application.Notifications.Player;
using Core.Application.Requests.Views;
using Core.Mediator.Abstractions;
using Core.Mediator.Attributes;
using Core.Presentation.MVVM.Views.Pause;
using Cysharp.Threading.Tasks;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Pause
{
    /// <summary>
    /// Меню паузы: выход из матча и возврат в игру.
    /// </summary>
    /// <remarks>
    /// Открытие и закрытие меняют не только видимость, но и режим ввода: в бою курсор заперт в
    /// центре экрана, потому что мышью поворачивают обзор, а по кнопкам мышью надо попадать.
    /// Переключение делает сама вьюмодель — она единственная знает, открыт экран или закрыт.
    /// </remarks>
    [GenerateViewCommands]
    public class PauseViewModel : DisposableObject
    {
        private readonly IMediator _mediator;
        private readonly IInputService _input;
        private readonly ILobbyModel _lobby;
        private IView _view;
        private bool _opening;
        private bool _closing;
        private bool _leavingRoom;
        private int _invalidating;
        private bool? _gameplayActive;
        private SessionPhase _phase;
        private int _revision;

        public ReactiveProperty<bool> IsVisible { get; }

        public ReactiveCommand<Unit> ResumeCommand { get; set; }
        public ReactiveCommand<Unit> LeaveCommand { get; set; }

        public PauseViewModel(IMediator mediator, IInputService input, ILobbyModel lobby)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
            _input = input ?? throw new ArgumentNullException(nameof(input));
            _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));

            IsVisible = new ReactiveProperty<bool>(false);

            SetupCommands();
            ObserveEvent(h => _lobby.PhaseChanged += h, h => _lobby.PhaseChanged -= h)
                .Subscribe(_ => OnPhaseChanged()).AddTo(ref Disposables);
            _mediator.CreateNotificationObservable<GameplayActivityChangedNotification>()
                .Subscribe(value => value.ObservePauseIdle?.Invoke(() => !_opening && !_closing && _invalidating == 0))
                .AddTo(ref Disposables);
        }

        private void SetupCommands()
        {
            ResumeCommand = new ReactiveCommand<Unit>(_ => Resume().Forget());
            ResumeCommand.AddTo(ref Disposables);

            LeaveCommand = new ReactiveCommand<Unit>(_ => Leave().Forget());
            LeaveCommand.AddTo(ref Disposables);
        }

        /// <summary>
        /// Переключает паузу по клавише выхода.
        /// </summary>
        public void Toggle()
        {
            if (!CanPause || _closing) return;
            if (IsVisible.Value)
            {
                Resume().Forget();
                return;
            }

            Open().Forget();
        }

        private async UniTaskVoid Open()
        {
            if (_opening) return;
            _opening = true;
            var revision = ++_revision;
            _phase = _lobby.Phase;
            _input.DisablePlayerActions();
            _input.EnableUIActions();

            try
            {
                IsVisible.Value = true;
                if (!IsCurrent(revision)) return;
                var view = await _mediator.Send(new ShowPauseRequest());
                if (IsCurrent(revision)) _view = view;
                else await _mediator.Send(new HidePauseRequest(view));
            }
            catch
            {
                if (IsCurrent(revision))
                {
                    RestoreGameplayInput();
                    IsVisible.Value = false;
                }
                throw;
            }
            finally
            {
                _opening = false;
            }
        }

        private void OnPhaseChanged()
        {
            var previous = _phase;
            var phase = _lobby.Phase;
            if (phase == previous) return;
            _phase = phase;
            if (_leavingRoom && phase == SessionPhase.None) return;
            if (_gameplayActive == true && previous is (SessionPhase.Lobby or SessionPhase.Playing)
                && phase is (SessionPhase.Lobby or SessionPhase.Playing)) return;

            InvalidatePause(phase == SessionPhase.Ended);
        }

        internal void SetGameplayActive(bool active)
        {
            if (IsDisposed || _gameplayActive == active) return;
            _gameplayActive = active;
            if (active || !_leavingRoom) InvalidatePause();
        }

        private void InvalidatePause(bool ended = false)
        {
            ++_revision;
            if (ended)
            {
                _input.DisablePlayerActions();
                _input.EnableUIActions();
            }
            IsVisible.Value = false;
            HideInvalidatedPause().Forget();
        }

        private async UniTask HideInvalidatedPause()
        {
            _invalidating++;
            try { await HideCurrent(); }
            finally { _invalidating--; }
        }

        private bool CanPause => !IsDisposed && _lobby.Phase is not (SessionPhase.Countdown or SessionPhase.Ended)
            && (_gameplayActive ?? (_lobby.Phase == SessionPhase.Playing));

        private bool IsCurrent(int revision) => CanPause && revision == _revision;

        private async UniTask HideCurrent()
        {
            var view = _view;
            _view = null;
            if (view != null) await _mediator.Send(new HidePauseRequest(view));
            else if (_opening) await _mediator.Send(new HideViewRequest<PauseToolkitView, PauseViewModel>());
        }

        private void RestoreGameplayInput()
        {
            _input.DisableUIActions();
            _input.EnablePlayerActions();
        }

        private async UniTaskVoid Resume()
        {
            if (!CanPause || _closing || !IsVisible.Value) return;
            ++_revision;
            _closing = true;
            try
            {
                RestoreGameplayInput();
                IsVisible.Value = false;
                await HideCurrent();
            }
            finally
            {
                _closing = false;
            }
        }

        /// <summary>
        /// Уводит из матча: гасит меню, закрывает сессию и возвращает в главное меню.
        /// </summary>
        /// <remarks>
        /// Переход обязателен и делается здесь. Закрытие сессии само никуда не уводит — на
        /// выключение сети подписан лишь тот, кто чистит модель лобби, — и без этого шага
        /// приложение осталось бы на игровом экране без матча под ним. Кнопка выхода в лобби
        /// устроена так же: сначала закрыть комнату, потом уйти с экрана.
        ///
        /// Ввод отдаётся интерфейсу: в меню курсор нужен свободным, а тело игрока к этому моменту
        /// уже деспавнено и вернуть его само некому.
        /// </remarks>
        private async UniTaskVoid Leave()
        {
            if (!CanPause || _closing || !IsVisible.Value) return;
            var revision = ++_revision;
            _closing = true;
            try
            {
                IsVisible.Value = false;
                await HideCurrent();
                if (!IsCurrent(revision)) return;
                _leavingRoom = true;
                await _mediator.Send(new LeaveRoomCommand());
                _leavingRoom = false;
                if (IsDisposed || revision != _revision) return;

                _input.DisablePlayerActions();
                _input.EnableUIActions();

                await _mediator.Send(Navigate.ToMainMenu());
            }
            finally
            {
                _leavingRoom = false;
                _closing = false;
            }
        }
    }
}
