using Core.Abstractions.MVVM.Models.Settings;
using Core.Domain.Enums;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Settings
{
    internal sealed class SettingsDraftState
    {
        private readonly ISettingsModel _model;
        internal readonly SettingsAudioDraft Audio;

        public ReactiveProperty<int> ResolutionIndex { get; }
        public ReactiveProperty<QualityPreset> Quality { get; }
        public ReactiveProperty<bool> IsFullscreen { get; }
        public ReactiveProperty<bool> IsVSync { get; }
        public ReactiveProperty<bool> ShowFps { get; }
        public ReactiveProperty<TargetFpsOption> TargetFps { get; }

        public ReactiveProperty<float> Brightness { get; }
        public ReactiveProperty<float> Gamma { get; }
        public ReactiveProperty<float> UiScale { get; }
        public ReactiveProperty<bool> IsColorblindMode { get; }
        public ReactiveProperty<ColorblindType> ColorblindType { get; }

        public ReactiveProperty<float> MouseSensitivity { get; }
        public ReactiveProperty<bool> InvertYAxis { get; }

        public ReactiveProperty<GameLanguage> Language { get; }
        public ReactiveProperty<bool> IsAutoSave { get; }
        public ReactiveProperty<bool> ShowTutorials { get; }
        public ReactiveProperty<bool> ScreenShake { get; }
        public ReactiveProperty<bool> MatureContent { get; }

        internal SettingsDraftState(ISettingsModel model)
        {
            _model = model;
            Audio = new SettingsAudioDraft(model);
            ResolutionIndex = new ReactiveProperty<int>(_model.Video.ResolutionIndex);
            Quality = new ReactiveProperty<QualityPreset>(_model.Video.Quality);
            IsFullscreen = new ReactiveProperty<bool>(_model.Video.IsFullscreen);
            IsVSync = new ReactiveProperty<bool>(_model.Video.IsVSync);
            ShowFps = new ReactiveProperty<bool>(_model.Video.ShowFps);
            TargetFps = new ReactiveProperty<TargetFpsOption>(_model.Video.TargetFps);

            Brightness = new ReactiveProperty<float>(_model.Display.Brightness);
            Gamma = new ReactiveProperty<float>(_model.Display.Gamma);
            UiScale = new ReactiveProperty<float>(_model.Display.UiScale);
            IsColorblindMode = new ReactiveProperty<bool>(_model.Display.IsColorblindMode);
            ColorblindType = new ReactiveProperty<ColorblindType>(_model.Display.ColorblindType);

            MouseSensitivity = new ReactiveProperty<float>(_model.Controls.MouseSensitivity);
            InvertYAxis = new ReactiveProperty<bool>(_model.Controls.InvertYAxis);

            Language = new ReactiveProperty<GameLanguage>(_model.Game.Language);
            IsAutoSave = new ReactiveProperty<bool>(_model.Game.IsAutoSave);
            ShowTutorials = new ReactiveProperty<bool>(_model.Game.ShowTutorials);
            ScreenShake = new ReactiveProperty<bool>(_model.Game.ScreenShake);
            MatureContent = new ReactiveProperty<bool>(_model.Game.MatureContent);
        }

        internal void Attach()
        {
            Audio.Attach();
            _model.Video.VideoSettingsChanged += OnVideoSettingsChanged;
            _model.Display.DisplaySettingsChanged += OnDisplaySettingsChanged;
            _model.Controls.ControlsSettingsChanged += OnControlsSettingsChanged;
            _model.Game.GameSettingsChanged += OnGameSettingsChanged;
        }

        internal void Detach()
        {
            Audio.Detach();
            _model.Video.VideoSettingsChanged -= OnVideoSettingsChanged;
            _model.Display.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _model.Controls.ControlsSettingsChanged -= OnControlsSettingsChanged;
            _model.Game.GameSettingsChanged -= OnGameSettingsChanged;
        }

        internal void Bind(ref DisposableBag disposables)
        {
            Audio.Bind(ref disposables);
            ResolutionIndex.Subscribe(this, static (v, s) => s._model.Video.ResolutionIndex = v).AddTo(ref disposables);
            Quality.Subscribe(this, static (v, s) => s._model.Video.Quality = v).AddTo(ref disposables);
            IsFullscreen.Subscribe(this, static (v, s) => s._model.Video.IsFullscreen = v).AddTo(ref disposables);
            IsVSync.Subscribe(this, static (v, s) => s._model.Video.IsVSync = v).AddTo(ref disposables);
            ShowFps.Subscribe(this, static (v, s) => s._model.Video.ShowFps = v).AddTo(ref disposables);
            TargetFps.Subscribe(this, static (v, s) => s._model.Video.TargetFps = v).AddTo(ref disposables);

            Brightness.Subscribe(this, static (v, s) => s._model.Display.Brightness = v).AddTo(ref disposables);
            Gamma.Subscribe(this, static (v, s) => s._model.Display.Gamma = v).AddTo(ref disposables);
            UiScale.Subscribe(this, static (v, s) => s._model.Display.UiScale = v).AddTo(ref disposables);
            IsColorblindMode.Subscribe(this, static (v, s) => s._model.Display.IsColorblindMode = v).AddTo(ref disposables);
            ColorblindType.Subscribe(this, static (v, s) => s._model.Display.ColorblindType = v).AddTo(ref disposables);

            MouseSensitivity.Subscribe(this, static (v, s) => s._model.Controls.MouseSensitivity = v).AddTo(ref disposables);
            InvertYAxis.Subscribe(this, static (v, s) => s._model.Controls.InvertYAxis = v).AddTo(ref disposables);

            Language.Subscribe(this, static (v, s) => s._model.Game.Language = v).AddTo(ref disposables);
            IsAutoSave.Subscribe(this, static (v, s) => s._model.Game.IsAutoSave = v).AddTo(ref disposables);
            ShowTutorials.Subscribe(this, static (v, s) => s._model.Game.ShowTutorials = v).AddTo(ref disposables);
            ScreenShake.Subscribe(this, static (v, s) => s._model.Game.ScreenShake = v).AddTo(ref disposables);
            MatureContent.Subscribe(this, static (v, s) => s._model.Game.MatureContent = v).AddTo(ref disposables);
        }

        private void OnVideoSettingsChanged()
        {
            ResolutionIndex.Value = _model.Video.ResolutionIndex;
            Quality.Value = _model.Video.Quality;
            IsFullscreen.Value = _model.Video.IsFullscreen;
            IsVSync.Value = _model.Video.IsVSync;
            ShowFps.Value = _model.Video.ShowFps;
            TargetFps.Value = _model.Video.TargetFps;
        }

        private void OnDisplaySettingsChanged()
        {
            Brightness.Value = _model.Display.Brightness;
            Gamma.Value = _model.Display.Gamma;
            UiScale.Value = _model.Display.UiScale;
            IsColorblindMode.Value = _model.Display.IsColorblindMode;
            ColorblindType.Value = _model.Display.ColorblindType;
        }

        private void OnControlsSettingsChanged()
        {
            MouseSensitivity.Value = _model.Controls.MouseSensitivity;
            InvertYAxis.Value = _model.Controls.InvertYAxis;
        }

        private void OnGameSettingsChanged()
        {
            Language.Value = _model.Game.Language;
            IsAutoSave.Value = _model.Game.IsAutoSave;
            ShowTutorials.Value = _model.Game.ShowTutorials;
            ScreenShake.Value = _model.Game.ScreenShake;
            MatureContent.Value = _model.Game.MatureContent;
        }
    }
}
