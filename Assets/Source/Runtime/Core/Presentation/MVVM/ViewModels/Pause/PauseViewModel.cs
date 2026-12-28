using System;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Models.Lobby;
using Core.Domain.Enums;
using Core.Abstractions.Services.Input;
using Core.Application.Commands.Common;
using Core.Application.Commands.Matchmaking;
using Core.Application.Notifications.Player;
using Core.Mediator.Abstractions;
using Core.Mediator.Attributes;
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
        private readonly PauseWindow _window;
        private bool _leavingRoom;
        private bool? _gameplayActive;
        private SessionPhase _phase;

        public ReactiveProperty<bool> IsVisible { get; }

        public ReactiveCommand<Unit> ResumeCommand { get; set; }
        public ReactiveCommand<Unit> LeaveCommand { get; set; }

        public PauseViewModel(IMediator mediator, IInputService input, ILobbyModel lobby)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
            _input = input ?? throw new ArgumentNullException(nameof(input));
            _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));

            IsVisible = new ReactiveProperty<bool>(false);
            _window = new PauseWindow(_mediator, IsVisible);

            SetupCommands();
            ObserveEvent(h => _lobby.PhaseChanged += h, h => _lobby.PhaseChanged -= h)
                .Subscribe(_ => OnPhaseChanged()).AddTo(ref Disposables);
            _mediator.CreateNotificationObservable<GameplayActivityChangedNotification>()
                .Subscribe(value => value.ObservePauseIdle?.Invoke(() => _window.IsIdle))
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
            if (!CanPause || _window.IsClosing) return;
            if (IsVisible.Value)
            {
                Resume().Forget();
                return;
            }

            _window.Open(PrepareOpen, () => CanPause, RestoreGameplayInput).Forget();
        }

        private void PrepareOpen()
        {
            _phase = _lobby.Phase;
            _input.DisablePlayerActions();
            _input.EnableUIActions();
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
            _window.Invalidate();
            if (ended)
            {
                _input.DisablePlayerActions();
                _input.EnableUIActions();
            }
            IsVisible.Value = false;
            _window.HideInvalidated().Forget();
        }

        private bool CanPause => !IsDisposed && _lobby.Phase is not (SessionPhase.Countdown or SessionPhase.Ended)
            && (_gameplayActive ?? (_lobby.Phase == SessionPhase.Playing));

        private void RestoreGameplayInput()
        {
            _input.DisableUIActions();
            _input.EnablePlayerActions();
        }

        private async UniTaskVoid Resume()
        {
            if (!CanPause || _window.IsClosing || !IsVisible.Value) return;
            _window.BeginClose();
            try
            {
                RestoreGameplayInput();
                IsVisible.Value = false;
                await _window.HideCurrent();
            }
            finally
            {
                _window.EndClose();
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
            if (!CanPause || _window.IsClosing || !IsVisible.Value) return;
            var revision = _window.BeginClose();
            try
            {
                IsVisible.Value = false;
                await _window.HideCurrent();
                if (!CanPause || revision != _window.Revision) return;
                _leavingRoom = true;
                await _mediator.Send(new LeaveRoomCommand());
                _leavingRoom = false;
                if (IsDisposed || revision != _window.Revision) return;

                _input.DisablePlayerActions();
                _input.EnableUIActions();

                await _mediator.Send(Navigate.ToMainMenu());
            }
            finally
            {
                _leavingRoom = false;
                _window.EndClose();
            }
        }
    }
}
