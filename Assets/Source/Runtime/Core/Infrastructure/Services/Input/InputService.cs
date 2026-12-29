using Core.Abstractions.Services.Input;
using R3;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Core.Infrastructure.Services.Input
{
    public sealed class InputService : IInputService
    {
        private readonly InputSystem_Actions _actions;
        private bool _disposed;
        private readonly InputUIModule _uiModule = new();

        private readonly Subject<Vector2> _onMove = new();
        private readonly Subject<Vector2> _onLook = new();
        private readonly Subject<Unit> _onAttack = new();
        private readonly Subject<Unit> _onInteract = new();
        private readonly Subject<Unit> _onJump = new();
        private readonly Subject<Unit> _onSprint = new();
        private readonly Subject<Unit> _onCrouch = new();
        private readonly Subject<Unit> _onNext = new();
        private readonly Subject<Unit> _onPrevious = new();

        public Observable<Unit> OnCancel => _uiModule.OnCancel;
        public Observable<Unit> OnSubmit => _uiModule.OnSubmit;
        public Observable<Vector2> OnNavigate => _uiModule.OnNavigate;
        public Observable<Vector2> OnPoint => _uiModule.OnPoint;
        public Observable<Unit> OnClick => _uiModule.OnClick;
        public Observable<Unit> OnRightClick => _uiModule.OnRightClick;
        public Observable<Vector2> OnScroll => _uiModule.OnScroll;

        public Observable<Vector2> OnMove => _onMove;
        public Observable<Vector2> OnLook => _onLook;
        public Observable<Unit> OnAttack => _onAttack;
        public Observable<Unit> OnInteract => _onInteract;
        public Observable<Unit> OnJump => _onJump;
        public Observable<Unit> OnSprint => _onSprint;
        public Observable<Unit> OnCrouch => _onCrouch;
        public Observable<Unit> OnNext => _onNext;
        public Observable<Unit> OnPrevious => _onPrevious;

        public Vector2 MoveVector => _actions.Player.Move.ReadValue<Vector2>();
        public Vector2 LookVector => _actions.Player.Look.ReadValue<Vector2>();
        public Vector2 MouseScreenPosition => UnityEngine.InputSystem.Mouse.current?.position.ReadValue() ?? Vector2.zero;
        public bool IsAttackPressed => _actions.Player.Attack.IsPressed();

        /// <summary>
        /// Читается нажатие, а не срабатывание действия: на <c>Interact</c> висит интеракция
        /// Hold, и её <c>performed</c> приходит только после удержания. Симуляции нужен факт
        /// «кнопка нажата в этот тик», из которого сама выводится и нажатие, и удержание.
        /// </summary>
        public bool IsInteractPressed => _actions.Player.Interact.IsPressed();
        public bool IsJumpPressed => _actions.Player.Jump.IsPressed();
        public bool IsSprintPressed => _actions.Player.Sprint.IsPressed();

        /// <summary>
        /// Игра начинается в меню, поэтому включена только карта UI. Держать обе разом нельзя:
        /// WASD со стрелками привязаны и к <c>Player/Move</c>, и к <c>UI/Navigate</c>, а левая
        /// кнопка мыши — к <c>Player/Attack</c> и <c>UI/Click</c>. Одно нажатие делало бы два дела.
        /// </summary>
        public InputService()
        {
            _actions = new InputSystem_Actions();
            SubscribeToActions();
            EnableUIActions();
        }

        private void SubscribeToActions()
        {
            _uiModule.Subscribe(_actions.UI);

            _actions.Player.Move.performed += OnMovePerformed;
            _actions.Player.Move.canceled += OnMoveCanceled;
            _actions.Player.Look.performed += OnLookPerformed;
            _actions.Player.Look.canceled += OnLookCanceled;
            _actions.Player.Attack.performed += OnAttackPerformed;
            _actions.Player.Interact.performed += OnInteractPerformed;
            _actions.Player.Jump.performed += OnJumpPerformed;
            _actions.Player.Sprint.performed += OnSprintPerformed;
            _actions.Player.Crouch.performed += OnCrouchPerformed;
            _actions.Player.Next.performed += OnNextPerformed;
            _actions.Player.Previous.performed += OnPreviousPerformed;
        }

        private void UnsubscribeFromActions()
        {
            _uiModule.Unsubscribe(_actions.UI);

            _actions.Player.Move.performed -= OnMovePerformed;
            _actions.Player.Move.canceled -= OnMoveCanceled;
            _actions.Player.Look.performed -= OnLookPerformed;
            _actions.Player.Look.canceled -= OnLookCanceled;
            _actions.Player.Attack.performed -= OnAttackPerformed;
            _actions.Player.Interact.performed -= OnInteractPerformed;
            _actions.Player.Jump.performed -= OnJumpPerformed;
            _actions.Player.Sprint.performed -= OnSprintPerformed;
            _actions.Player.Crouch.performed -= OnCrouchPerformed;
            _actions.Player.Next.performed -= OnNextPerformed;
            _actions.Player.Previous.performed -= OnPreviousPerformed;
        }

        private void OnMovePerformed(InputAction.CallbackContext ctx) => _onMove.OnNext(ctx.ReadValue<Vector2>());
        private void OnMoveCanceled(InputAction.CallbackContext ctx) => _onMove.OnNext(Vector2.zero);
        private void OnLookPerformed(InputAction.CallbackContext ctx) => _onLook.OnNext(ctx.ReadValue<Vector2>());
        private void OnLookCanceled(InputAction.CallbackContext ctx) => _onLook.OnNext(Vector2.zero);
        private void OnAttackPerformed(InputAction.CallbackContext ctx) => _onAttack.OnNext(Unit.Default);
        private void OnInteractPerformed(InputAction.CallbackContext ctx) => _onInteract.OnNext(Unit.Default);
        private void OnJumpPerformed(InputAction.CallbackContext ctx) => _onJump.OnNext(Unit.Default);
        private void OnSprintPerformed(InputAction.CallbackContext ctx) => _onSprint.OnNext(Unit.Default);
        private void OnCrouchPerformed(InputAction.CallbackContext ctx) => _onCrouch.OnNext(Unit.Default);
        private void OnNextPerformed(InputAction.CallbackContext ctx) => _onNext.OnNext(Unit.Default);
        private void OnPreviousPerformed(InputAction.CallbackContext ctx) => _onPrevious.OnNext(Unit.Default);

        /// <remarks>
        /// Курсор прячется вместе с включением игрового ввода, а не отдельным вызовом: обзор
        /// поворачивается мышью, и видимый курсор в этот момент упирался бы в край экрана,
        /// обрывая поворот. Оба состояния меняются в одном месте, чтобы не разъезжались.
        /// На мобильных курсор не блокируется: стилус и мышь Android приходят в UI указателем,
        /// и заблокированный курсор прибил бы каждое их нажатие к центру экрана.
        /// </remarks>
        public void EnablePlayerActions()
        {
            _actions.Player.Enable();
            SetCursorLocked(!UnityEngine.Application.isMobilePlatform);
        }

        public void DisablePlayerActions() => _actions.Player.Disable();

        public void EnableUIActions()
        {
            _actions.UI.Enable();
            _uiModule.SetEnabled(_actions, true);
            SetCursorLocked(false);
        }

        public void DisableUIActions()
        {
            _uiModule.SetEnabled(_actions, false);
            _actions.UI.Disable();
        }

        /// <summary>
        /// Нажатие клавиши выхода, работающее в любом состоянии ввода.
        /// </summary>
        /// <remarks>
        /// Читается прямо с клавиатуры, а не действием из карты: <c>Cancel</c> живёт в карте UI,
        /// а в бою она выключена — меню паузы оттуда было бы не открыть. Заводить то же самое
        /// вторым действием в игровой карте значило бы держать две привязки к одной клавише и
        /// ловить её дважды, когда обе карты активны.
        /// </remarks>
        public bool IsMenuPressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        private static void SetCursorLocked(bool isLocked)
        {
            Cursor.lockState = isLocked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !isLocked;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            UnsubscribeFromActions();

            _uiModule.DisposeSubjects();

            _onMove.Dispose();
            _onLook.Dispose();
            _onAttack.Dispose();
            _onInteract.Dispose();
            _onJump.Dispose();
            _onSprint.Dispose();
            _onCrouch.Dispose();
            _onNext.Dispose();
            _onPrevious.Dispose();

            _actions.Dispose();
        }
    }
}
