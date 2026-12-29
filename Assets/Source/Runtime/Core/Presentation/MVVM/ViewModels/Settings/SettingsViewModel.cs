using System;
using System.Collections.Generic;
using System.Linq;
using Core.Abstractions.Services;
using Core.Abstractions.MVVM.Models.Settings;
using Core.Abstractions.MVVM.ViewModels;
using Core.Application.Queries.Settings;
using Core.Domain.Enums;
using Core.Mediator.Abstractions;
using Core.Mediator.Attributes;
using Cysharp.Threading.Tasks;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Settings
{
    [GenerateViewCommands]
    public class SettingsViewModel : DisposableObject, IVisibilityAware
    {
        private readonly ISettingsModel _model;
        private readonly IMediator _mediator;
        private readonly ISettingsService _settingsService;
        private readonly string[] _rawResolutionLabels;
        private readonly string[] _resolutionChoices;
        private readonly SettingsDraftState _draft;

        public ReactiveProperty<bool> IsVisible { get; }
        public ReactiveProperty<SettingsTab> CurrentTab { get; }

        public ReactiveProperty<float> MasterVolume => _draft.Audio.MasterVolume;
        public ReactiveProperty<float> MusicVolume => _draft.Audio.MusicVolume;
        public ReactiveProperty<float> SfxVolume => _draft.Audio.SfxVolume;
        public ReactiveProperty<float> VoiceVolume => _draft.Audio.VoiceVolume;
        public ReactiveProperty<bool> IsMuteAll => _draft.Audio.IsMuteAll;
        public ReactiveProperty<bool> IsMuteMusic => _draft.Audio.IsMuteMusic;
        public ReactiveProperty<bool> IsMuteSfx => _draft.Audio.IsMuteSfx;

        public ReactiveProperty<int> ResolutionIndex => _draft.ResolutionIndex;
        public IReadOnlyList<string> ResolutionChoices => _resolutionChoices;
        public ReactiveProperty<QualityPreset> Quality => _draft.Quality;
        public ReactiveProperty<bool> IsFullscreen => _draft.IsFullscreen;
        public ReactiveProperty<bool> IsVSync => _draft.IsVSync;
        public ReactiveProperty<bool> ShowFps => _draft.ShowFps;
        public ReactiveProperty<TargetFpsOption> TargetFps => _draft.TargetFps;

        public ReactiveProperty<float> Brightness => _draft.Brightness;
        public ReactiveProperty<float> Gamma => _draft.Gamma;
        public ReactiveProperty<float> UiScale => _draft.UiScale;
        public ReactiveProperty<bool> IsColorblindMode => _draft.IsColorblindMode;
        public ReactiveProperty<ColorblindType> ColorblindType => _draft.ColorblindType;

        public ReactiveProperty<float> MouseSensitivity => _draft.MouseSensitivity;
        public ReactiveProperty<bool> InvertYAxis => _draft.InvertYAxis;

        public ReactiveProperty<GameLanguage> Language => _draft.Language;
        public ReactiveProperty<bool> IsAutoSave => _draft.IsAutoSave;
        public ReactiveProperty<bool> ShowTutorials => _draft.ShowTutorials;
        public ReactiveProperty<bool> ScreenShake => _draft.ScreenShake;
        public ReactiveProperty<bool> MatureContent => _draft.MatureContent;

        public ReactiveCommand<Unit> ToggleCommand { get; set; }
        public ReactiveCommand<Unit> CloseCommand { get; set; }
        public ReactiveCommand<Unit> ApplyCommand { get; set; }
        public ReactiveCommand<Unit> ResetCommand { get; set; }
        public ReactiveCommand<Unit> CancelCommand { get; set; }
        public ReactiveCommand<SettingsTab> SelectTabCommand { get; set; }
        public ReactiveCommand<Unit> NextTabCommand { get; set; }
        public ReactiveCommand<Unit> PreviousTabCommand { get; set; }

        public SettingsViewModel(ISettingsModel model, IMediator mediator, ISettingsService settingsService, ILogger logger)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));

            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
            if (logger == null) throw new ArgumentNullException(nameof(logger));
            _rawResolutionLabels = _settingsService.RawResolutionLabels.ToArray();
            _resolutionChoices = _rawResolutionLabels.Distinct().ToArray();
            _settingsService.Load(_model);

            IsVisible = new ReactiveProperty<bool>(_model.IsVisible);
            CurrentTab = new ReactiveProperty<SettingsTab>(_model.CurrentTab);

            _draft = new SettingsDraftState(_model);

            SetupModelSubscriptions();
            SetupViewModelSubscriptions();
            var commands = new SettingsCommands(this, _model, _mediator, _settingsService, logger, _rawResolutionLabels.Length);
            commands.Bind(ref Disposables);
            LoadLocalizationStateAsync().Forget();
        }

        private async UniTaskVoid LoadLocalizationStateAsync()
        {
            try
            {
                var state = await _mediator.Send(new GetLocalizationStateQuery());
                Language.Value = state.CurrentLanguage;
            }
            catch (Exception)
            {
            }
        }

        private void SetupModelSubscriptions()
        {
            _model.IsVisibleChanged += OnModelIsVisibleChanged;
            _model.CurrentTabChanged += OnModelCurrentTabChanged;
            _draft.Attach();
        }

        private void SetupViewModelSubscriptions()
        {
            IsVisible.Subscribe(this, static (v, s) => s._model.IsVisible = v).AddTo(ref Disposables);
            CurrentTab.Subscribe(this, static (v, s) => s._model.CurrentTab = v).AddTo(ref Disposables);

            _draft.Bind(ref Disposables);
        }

        private void OnModelIsVisibleChanged(bool value)
        {
            if (!value)
                _settingsService.DiscardDrafts(_model);
            IsVisible.Value = value;
        }
        private void OnModelCurrentTabChanged(SettingsTab value) => CurrentTab.Value = value;

        public int GetResolutionChoiceIndex(int rawIndex) => (uint)rawIndex < (uint)_rawResolutionLabels.Length
            ? Array.IndexOf(_resolutionChoices, _rawResolutionLabels[rawIndex])
            : -1;

        public void SelectResolutionChoice(int choiceIndex)
        {
            if ((uint)choiceIndex < (uint)_resolutionChoices.Length &&
                choiceIndex != GetResolutionChoiceIndex(ResolutionIndex.Value))
                ResolutionIndex.Value = Array.IndexOf(_rawResolutionLabels, _resolutionChoices[choiceIndex]);
        }

        internal string[] GetQualityChoices()
        {
            var names = UnityEngine.QualitySettings.names;
            return names
                .Where(name => !string.IsNullOrEmpty(name) && Array.IndexOf(names, name) == Array.LastIndexOf(names, name))
                .ToArray();
        }

        internal int GetQualityChoiceIndex(QualityPreset ordinal, string[] choices)
        {
            var names = UnityEngine.QualitySettings.names;
            var index = (int)ordinal;
            return (uint)index < (uint)names.Length
                ? Array.IndexOf(choices, names[index]) : -1;
        }

        internal void SelectQualityChoice(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            var names = UnityEngine.QualitySettings.names;
            var ordinal = Array.IndexOf(names, name);
            if (ordinal >= 0 && ordinal == Array.LastIndexOf(names, name))
                Quality.Value = (QualityPreset)ordinal;
        }

        public override void Dispose()
        {
            _model.IsVisibleChanged -= OnModelIsVisibleChanged;
            _model.CurrentTabChanged -= OnModelCurrentTabChanged;
            _draft.Detach();
            _settingsService.DiscardDrafts(_model);
            _model.Dispose();
            base.Dispose();
        }
    }
}
