using System;
using Core.Abstractions.MVVM.Models.Settings;
using Core.Abstractions.Services;
using Core.Application.Commands.Common;
using Core.Application.Commands.Settings;
using Core.Domain.Enums;
using Core.Mediator.Abstractions;
using Cysharp.Threading.Tasks;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Settings
{
    internal sealed class SettingsCommands
    {
        private readonly SettingsViewModel _viewModel;
        private readonly ISettingsModel _model;
        private readonly IMediator _mediator;
        private readonly ISettingsService _settingsService;
        private readonly ILogger _logger;
        private readonly int _rawResolutionCount;
        private int _visibilityVersion;
        private bool _applying;

        internal SettingsCommands(SettingsViewModel viewModel, ISettingsModel model, IMediator mediator,
            ISettingsService settingsService, ILogger logger, int rawResolutionCount)
        {
            _viewModel = viewModel;
            _model = model;
            _mediator = mediator;
            _settingsService = settingsService;
            _logger = logger;
            _rawResolutionCount = rawResolutionCount;
        }

        internal void Bind(ref DisposableBag disposables)
        {
            _viewModel.IsVisible.Subscribe(_ => _visibilityVersion++).AddTo(ref disposables);

            _viewModel.ToggleCommand = new ReactiveCommand<Unit>(_ => Toggle());
            _viewModel.ToggleCommand.AddTo(ref disposables);

            _viewModel.CloseCommand = new ReactiveCommand<Unit>(_ => Cancel().Forget());
            _viewModel.CloseCommand.AddTo(ref disposables);

            _viewModel.ApplyCommand = new ReactiveCommand<Unit>(_ => Apply().Forget());
            _viewModel.ApplyCommand.AddTo(ref disposables);

            _viewModel.ResetCommand = new ReactiveCommand<Unit>(_ => ResetToDefaults());
            _viewModel.ResetCommand.AddTo(ref disposables);

            _viewModel.CancelCommand = new ReactiveCommand<Unit>(_ => Cancel().Forget());
            _viewModel.CancelCommand.AddTo(ref disposables);

            _viewModel.SelectTabCommand = new ReactiveCommand<SettingsTab>(SelectTab);
            _viewModel.SelectTabCommand.AddTo(ref disposables);

            _viewModel.NextTabCommand = new ReactiveCommand<Unit>(_ => NavigateTab(1));
            _viewModel.NextTabCommand.AddTo(ref disposables);

            _viewModel.PreviousTabCommand = new ReactiveCommand<Unit>(_ => NavigateTab(-1));
            _viewModel.PreviousTabCommand.AddTo(ref disposables);
        }

        private void Toggle() => _model.IsVisible = !_model.IsVisible;

        private async UniTaskVoid Close()
        {
            var expectedVersion = _model.IsVisible ? _visibilityVersion + 1 : _visibilityVersion;
            _model.IsVisible = false;
            if (IsCurrentLifetime(expectedVersion) && !_model.IsVisible)
                await _mediator.Send(new NavigateBackCommand());
        }

        private bool IsCurrentLifetime(int version) => !_viewModel.IsDisposed && _visibilityVersion == version;

        private async UniTaskVoid Apply()
        {
            if (_applying || _viewModel.IsDisposed)
                return;

            _applying = true;
            var version = _visibilityVersion;
            try
            {
                var language = _viewModel.Language.Value;
                await _mediator.Send(new ApplySettingsCommand(_model));
                _mediator.Send(new SetLanguageCommand(language)).Forget();
                if (IsCurrentLifetime(version))
                    Close().Forget();
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to apply settings");
            }
            finally
            {
                _applying = false;
            }
        }

        private void ResetToDefaults()
        {
            _model.ResetToDefaults();
            _viewModel.ResolutionIndex.Value = Math.Max(0, _rawResolutionCount - 1);
            _settingsService.ResetDrafts();
        }

        private async UniTaskVoid Cancel()
        {
            if (!_model.IsVisible)
                _settingsService.DiscardDrafts(_model);
            _model.IsVisible = false;
            await _mediator.Send(new NavigateBackCommand());
        }

        private void SelectTab(SettingsTab tab) => _model.CurrentTab = tab;

        private void NavigateTab(int direction)
        {
            const int tabCount = 5;
            var currentIndex = (int)_model.CurrentTab;
            var newIndex = (currentIndex + direction + tabCount) % tabCount;
            _model.CurrentTab = (SettingsTab)newIndex;
        }
    }
}
