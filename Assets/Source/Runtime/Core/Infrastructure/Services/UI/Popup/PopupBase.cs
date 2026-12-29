using System;
using System.Threading;
using Core.Abstractions.Popup;
using Core.Domain.UI;
using Cysharp.Threading.Tasks;
using LitMotion;
using UnityEngine;

namespace Core.Infrastructure.Popup
{
    [RequireComponent(typeof(CanvasGroup))]
    public abstract class PopupBase : MonoBehaviour, IPopup
    {
        [SerializeField] protected CanvasGroup _canvasGroup;
        [SerializeField] protected RectTransform _contentRoot;

        private RectTransform _rectTransform;
        private RectTransform _canvasRect;
        private PopupShowParams _currentParams;
        private CancellationTokenSource _animationCts;
        private PopupAnimator _currentAnimator;
        private Func<Vector2> _mousePositionProvider;
        private bool _needsLayoutRebuild;

        public RectTransform RectTransform => _rectTransform ??= GetComponent<RectTransform>();
        public RectTransform Target { get; private set; }
        public bool IsVisible { get; private set; }

        public void SetMousePositionProvider(Func<Vector2> provider)
        {
            _mousePositionProvider = provider;
        }

        protected virtual void Awake()
        {
            if (_canvasGroup == null)
                _canvasGroup = GetComponent<CanvasGroup>();
            
            _rectTransform = GetComponent<RectTransform>();
        }

        public void SetTarget(RectTransform target)
        {
            Target = target;
        }

        public void SetCanvasRect(RectTransform canvasRect)
        {
            _canvasRect = canvasRect;
        }

        public void UpdatePosition(PopupShowParams showParams)
        {
            _currentParams = showParams ?? PopupShowParams.Default();
            PopupPlacement.Update(this, ref _currentParams, ref _canvasRect, ref _mousePositionProvider,
                ref _needsLayoutRebuild);
        }

        public virtual async UniTask ShowAsync()
        {
            CancelAnimation();

            gameObject.SetActive(true);
            IsVisible = true;

            _animationCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _currentAnimator = GetShowAnimation();
            
            try
            {
                await _currentAnimator.Play(_animationCts.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }

        public virtual async UniTask HideAsync()
        {
            CancelAnimation();

            _animationCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _currentAnimator = GetHideAnimation();
            
            try
            {
                await _currentAnimator.Play(_animationCts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                IsVisible = false;
                if (this != null)
                    gameObject.SetActive(false);
            }
        }

        protected virtual PopupAnimator GetShowAnimation()
        {
            return Animate()
                .FadeIn(0.15f)
                .Scale(0.9f, 1f, 0.15f, Ease.OutBack);
        }

        protected virtual PopupAnimator GetHideAnimation()
        {
            return Animate()
                .FadeOut(0.1f)
                .Scale(1f, 0.95f, 0.1f, Ease.InQuad);
        }

        public PopupAnimator Animate()
        {
            return new PopupAnimator(_canvasGroup, RectTransform);
        }

        private void CancelAnimation()
        {
            _currentAnimator?.Cancel();
            _currentAnimator = null;
            
            _animationCts?.Cancel();
            _animationCts?.Dispose();
            _animationCts = null;
        }

        public virtual void OnGetFromPool()
        {
            _needsLayoutRebuild = true;

            if (_canvasGroup == null)
                _canvasGroup = GetComponent<CanvasGroup>();
            
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = true;
                _canvasGroup.blocksRaycasts = true;
            }

            RectTransform.localScale = Vector3.one;
        }

        public virtual void OnReturnToPool()
        {
            CancelAnimation();
            Target = null;
            _currentParams = null;
            IsVisible = false;
            
            if (_canvasGroup == null)
                _canvasGroup = GetComponent<CanvasGroup>();
            
            if (_canvasGroup != null)
            {
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
            }
        }

        public virtual void SetData(IPopupData data)
        {
            _needsLayoutRebuild = true;
        }

        public virtual void Dispose()
        {
            CancelAnimation();
        }

        protected virtual void OnDestroy()
        {
            Dispose();
        }

        protected virtual void LateUpdate()
        {
            if (!IsVisible || _currentParams == null) return;

            if (_currentParams.FollowTarget && Target != null)
                UpdatePosition(_currentParams);

            if (_currentParams.Position == PopupPosition.Mouse)
                UpdatePosition(_currentParams);
        }
    }

    public abstract class PopupBase<TData> : PopupBase, IPopup<TData> where TData : IPopupData
    {
        public TData Data { get; private set; }

        public void SetData(TData data)
        {
            base.SetData(data);
            Data = data;
            OnDataSet(data);
        }

        public override void SetData(IPopupData data)
        {
            if (data is TData typedData)
                SetData(typedData);
        }

        protected abstract void OnDataSet(TData data);

        public override void OnReturnToPool()
        {
            base.OnReturnToPool();
            Data = default;
            OnDataCleared();
        }

        protected virtual void OnDataCleared() { }
    }
}
