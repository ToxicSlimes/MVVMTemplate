using System;
using Core.Abstractions.MVVM.Models.Lobby;
using Core.Abstractions.MVVM.ViewModels;
using Core.Mediator.Abstractions;
using Core.Mediator.Attributes;
using R3;

namespace Core.Presentation.MVVM.ViewModels.ConnectingOverlay
{
    [GenerateViewCommands]
    public class ConnectingOverlayViewModel : DisposableObject, IVisibilityAware
    {
        private readonly ILobbyModel _model;
        private bool _cancelling;

        public ReactiveProperty<string> StatusText { get; }
        public ReactiveProperty<bool> IsVisible { get; }

        public ReactiveCommand<Unit> CancelCommand { get; set; }

        public ConnectingOverlayViewModel(ILobbyModel model, IMediator mediator)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            if (mediator == null) throw new ArgumentNullException(nameof(mediator));

            StatusText = new ReactiveProperty<string>(_model.StatusText);
            IsVisible = new ReactiveProperty<bool>(false);

            SetupViewModelSubscriptions();
            SetupCommands();
        }

        private void SetupViewModelSubscriptions()
        {
            ObserveEvent(h => _model.StatusChanged += h, h => _model.StatusChanged -= h)
                .Subscribe(this, static (_, s) =>
                {
                    if (!s._cancelling)
                        s.StatusText.Value = s._model.StatusText;
                })
                .AddTo(ref Disposables);

            IsVisible.Skip(1)
                .Subscribe(this, static (visible, s) =>
                {
                    if (visible)
                    {
                        s._cancelling = false;
                        s.StatusText.Value = s._model.StatusText;
                    }
                    else
                        s._model.CancelManualConnection?.Invoke();
                })
                .AddTo(ref Disposables);
        }

        private void SetupCommands()
        {
            CancelCommand = new ReactiveCommand<Unit>(_ =>
            {
                if (!IsVisible.Value || _cancelling || _model.CancelManualConnection is not { } cancel)
                    return;

                _cancelling = true;
                StatusText.Value = "Cancelling connection...";
                if (ReferenceEquals(_model.CancelManualConnection, cancel))
                    cancel();
            });
            CancelCommand.AddTo(ref Disposables);
        }
    }
}
