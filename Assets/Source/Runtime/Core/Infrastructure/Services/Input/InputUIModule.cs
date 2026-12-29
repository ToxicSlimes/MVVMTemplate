using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using R3;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Core.Infrastructure.Services.Input
{
    internal sealed class InputUIModule
    {
        private bool _uiModuleAdopted;

        private readonly Subject<Unit> _onCancel = new();
        private readonly Subject<Unit> _onSubmit = new();
        private readonly Subject<Vector2> _onNavigate = new();
        private readonly Subject<Vector2> _onPoint = new();
        private readonly Subject<Unit> _onClick = new();
        private readonly Subject<Unit> _onRightClick = new();
        private readonly Subject<Vector2> _onScroll = new();

        internal Observable<Unit> OnCancel => _onCancel;
        internal Observable<Unit> OnSubmit => _onSubmit;
        internal Observable<Vector2> OnNavigate => _onNavigate;
        internal Observable<Vector2> OnPoint => _onPoint;
        internal Observable<Unit> OnClick => _onClick;
        internal Observable<Unit> OnRightClick => _onRightClick;
        internal Observable<Vector2> OnScroll => _onScroll;

        internal void Subscribe(InputSystem_Actions.UIActions actions)
        {
            actions.Cancel.performed += OnCancelPerformed;
            actions.Submit.performed += OnSubmitPerformed;
            actions.Navigate.performed += OnNavigatePerformed;
            actions.Point.performed += OnPointPerformed;
            actions.Click.performed += OnClickPerformed;
            actions.RightClick.performed += OnRightClickPerformed;
            actions.ScrollWheel.performed += OnScrollPerformed;
        }

        internal void Unsubscribe(InputSystem_Actions.UIActions actions)
        {
            actions.Cancel.performed -= OnCancelPerformed;
            actions.Submit.performed -= OnSubmitPerformed;
            actions.Navigate.performed -= OnNavigatePerformed;
            actions.Point.performed -= OnPointPerformed;
            actions.Click.performed -= OnClickPerformed;
            actions.RightClick.performed -= OnRightClickPerformed;
            actions.ScrollWheel.performed -= OnScrollPerformed;
        }

        private void OnCancelPerformed(InputAction.CallbackContext ctx) => _onCancel.OnNext(Unit.Default);
        private void OnSubmitPerformed(InputAction.CallbackContext ctx) => _onSubmit.OnNext(Unit.Default);
        private void OnNavigatePerformed(InputAction.CallbackContext ctx) => _onNavigate.OnNext(ctx.ReadValue<Vector2>());
        private void OnPointPerformed(InputAction.CallbackContext ctx) => _onPoint.OnNext(ctx.ReadValue<Vector2>());
        private void OnClickPerformed(InputAction.CallbackContext ctx) => _onClick.OnNext(Unit.Default);
        private void OnRightClickPerformed(InputAction.CallbackContext ctx) => _onRightClick.OnNext(Unit.Default);
        private void OnScrollPerformed(InputAction.CallbackContext ctx) => _onScroll.OnNext(ctx.ReadValue<Vector2>());

        internal void DisposeSubjects()
        {
            _onCancel.Dispose();
            _onSubmit.Dispose();
            _onNavigate.Dispose();
            _onPoint.Dispose();
            _onClick.Dispose();
            _onRightClick.Dispose();
            _onScroll.Dispose();
        }

        /// <summary>
        /// Приводит модуль ввода EventSystem к общему с сервисом ассету действий и открывает
        /// либо закрывает ему доступ к вводу.
        /// </summary>
        /// <remarks>
        /// По умолчанию модуль ссылается на пакетный <c>DefaultInputActions</c> — отдельный
        /// экземпляр, из-за чего в игре жили две независимые копии действий: выключение карты
        /// здесь до модуля не доходило, а WASD продолжал двигать выделение по кнопкам экрана.
        /// Отдаём модулю наш ассет — ссылки он перевяжет сам, сопоставив имена карты и действий,
        /// а они совпадают со всеми десятью, которые он ищет.
        /// Гасим при этом сам модуль, а не карту: включением и выключением своих действий он
        /// распоряжается сам, со счётчиком ссылок, и вмешательство извне этот учёт ломает.
        /// EventSystem создаётся позже сервиса, поэтому привязка ленивая.
        /// </remarks>
        internal void SetEnabled(InputSystem_Actions actions, bool isEnabled)
        {
            var eventSystem = EventSystem.current;

            if (eventSystem == null)
            {
                return;
            }

            var module = eventSystem.currentInputModule as InputSystemUIInputModule;

            if (module == null)
            {
                return;
            }

            AdoptUIModule(module, actions);
            module.enabled = isEnabled;
        }

        /// <summary>
        /// Смена ассета действия заново не включает, поэтому работающий модуль передёргиваем:
        /// его собственные OnDisable и OnEnable сделают это правильно.
        /// </summary>
        private void AdoptUIModule(InputSystemUIInputModule module, InputSystem_Actions actions)
        {
            if (_uiModuleAdopted)
            {
                return;
            }

            _uiModuleAdopted = true;
            module.actionsAsset = actions.asset;

            if (!module.enabled)
            {
                return;
            }

            module.enabled = false;
            module.enabled = true;
        }
    }
}
