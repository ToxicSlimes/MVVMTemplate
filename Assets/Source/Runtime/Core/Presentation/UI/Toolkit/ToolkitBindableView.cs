using System;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.UI.Toolkit
{
    public abstract class ToolkitBindableView<TViewModel> : MonoBehaviour, IView, IShowable, IHideable, IUnbindable
        where TViewModel : DisposableObject
    {
        [SerializeField] private UIDocument _uiDocument;
#if UNITY_6000_5_OR_NEWER
        [SerializeField] private PanelRenderer _panelRenderer;
        private ToolkitRendererBinding _rendererBinding;
#endif
        [SerializeField] private VisualTreeAsset _layout;
        [SerializeField] private StyleSheet[] _styleSheets;
        [SerializeField] private bool _isPersistent;

        private readonly ReactiveProperty<TViewModel> _viewModel = new(null);
        private DisposableBag _disposables;
        private bool _bound;
        private bool _destroyed;
        private int _visibilityOperation;
        private int _bindingGeneration;
        private VisualElement _root;

        public TViewModel ViewModel => _viewModel.Value;
        IViewModel IView.ViewModel => _viewModel.Value;
        public bool IsVisible { get; protected set; }
        public virtual bool IsPersistent => _isPersistent;
        protected VisualElement Root => _root;
        protected UIDocument Document => _uiDocument;

        protected bool IsQuitting { get; private set; }

        protected virtual void Awake()
        {
            ToolkitPanelSettingsBootstrap.Apply(_uiDocument);
            EnsureRoot();
        }

        protected virtual void OnApplicationQuit() => IsQuitting = true;

        protected virtual void OnEnable()
        {
            EnsureRoot();
            BindCurrent();
        }

        protected virtual void OnDisable()
        {
            ++_visibilityOperation;
            ReleaseBindings();
#if UNITY_6000_5_OR_NEWER
            _rendererBinding.Unregister(_panelRenderer, OnRendererReload);
            if (_uiDocument == null && _panelRenderer != null)
                SetRoot(null);
#endif
        }

        public IDisposable BindTo(TViewModel viewModel)
        {
            if (_destroyed)
                throw new ObjectDisposedException(GetType().Name);
            var generation = ++_bindingGeneration;
            ReleaseBindings();
            _viewModel.Value = viewModel;
            EnsureRoot(activate: true);
            BindCurrent();
            return new BindingHandle(this, generation);
        }

        public Observable<TViewModel> ObserveViewModel(bool includeCurrent = true)
            => includeCurrent ? _viewModel : _viewModel.Skip(1);

        protected abstract void OnBind(ref DisposableBag disposables);

        public virtual void Unbind()
        {
            ++_bindingGeneration;
            if (_destroyed && _viewModel.Value == null) return;
            _viewModel.Value = null;
            ReleaseBindings();
        }

        private sealed class BindingHandle : IDisposable
        {
            private ToolkitBindableView<TViewModel> _owner;
            private readonly int _generation;

            public BindingHandle(ToolkitBindableView<TViewModel> owner, int generation)
            {
                _owner = owner;
                _generation = generation;
            }

            public void Dispose()
            {
                var owner = _owner;
                _owner = null;
                if (owner != null && !owner._destroyed && owner._bindingGeneration == _generation)
                    owner.Unbind();
            }
        }

        public virtual async UniTask ShowAsync()
        {
            var operation = ++_visibilityOperation;
            gameObject.SetActive(true);
            EnsureRoot(activate: true);
            ToolkitRootStyles.SetVisibility(Root, true);

            BindCurrent();

            IsVisible = true;
            await OnBeforeShow();
            if (_destroyed || operation != _visibilityOperation) return;
            await PlayShowAnimation();
            if (_destroyed || operation != _visibilityOperation) return;
            await OnAfterShow();
        }

        public virtual async UniTask HideAsync()
        {
            var operation = ++_visibilityOperation;
            await OnBeforeHide();
            if (_destroyed || operation != _visibilityOperation) return;
            await PlayHideAnimation();
            if (_destroyed || operation != _visibilityOperation) return;
            await OnAfterHide();
            if (_destroyed || operation != _visibilityOperation) return;

            ToolkitRootStyles.SetVisibility(Root, false);

            IsVisible = false;
            gameObject.SetActive(false);
        }

        protected virtual UniTask OnBeforeShow() => UniTask.CompletedTask;
        protected virtual UniTask OnAfterShow() => UniTask.CompletedTask;
        protected virtual UniTask OnBeforeHide() => UniTask.CompletedTask;
        protected virtual UniTask OnAfterHide() => UniTask.CompletedTask;

        protected virtual UniTask PlayShowAnimation() => UniTask.CompletedTask;
        protected virtual UniTask PlayHideAnimation() => UniTask.CompletedTask;

        protected virtual void OnDestroy() => Dispose();

        public void Dispose()
        {
            if (_destroyed) return;
            _destroyed = true;
            ++_visibilityOperation;
            Unbind();
#if UNITY_6000_5_OR_NEWER
            _rendererBinding.Unregister(_panelRenderer, OnRendererReload);
#endif
            SetRoot(null);
            _viewModel.Dispose();
        }

        private void EnsureRoot(bool activate = false)
        {
            if (activate && !gameObject.activeSelf)
                gameObject.SetActive(true);

            if (_destroyed)
                return;
            if (ToolkitRootStyles.TryPrepareDocument(this, ref _uiDocument, _layout, out var root))
                SetRoot(root);
#if UNITY_6000_5_OR_NEWER
            else
                _rendererBinding.EnsureRegistered(this, ref _panelRenderer, _layout, OnRendererReload);
#endif
        }

#if UNITY_6000_5_OR_NEWER
        private void OnRendererReload(PanelRenderer renderer, VisualElement root, int version)
        {
            if (_destroyed || !_rendererBinding.AcceptReload(_panelRenderer, renderer, Root, root, version))
                return;
            ReleaseBindings();
            SetRoot(root);
            BindCurrent();
        }
#endif

        private void SetRoot(VisualElement root)
        {
            ToolkitRootStyles.Replace(ref _root, root, ReleaseBindings);
#if UNITY_6000_5_OR_NEWER
            var layout = _uiDocument != null || _panelRenderer == null ? _layout : null;
#else
            var layout = _layout;
#endif
            ToolkitRootStyles.Apply(ref _root, layout, _styleSheets);
            if (IsVisible)
                ToolkitRootStyles.SetVisibility(Root, true);
        }

        private void ReleaseBindings()
        {
            _disposables.Dispose();
            _disposables = new DisposableBag();
            _bound = false;
        }

        private void BindCurrent()
        {
            if (_bound || _destroyed || Root == null || _viewModel.Value == null || !isActiveAndEnabled)
                return;
            _bound = true;
            OnBind(ref _disposables);
        }
    }
}
