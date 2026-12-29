using System;
using System.Collections.Generic;
using System.Linq;
using Core.Abstractions.Services.Input;
using Core.Domain.Enums;
using R3;
using Reflex.Attributes;
using Core.Presentation.MVVM.ViewModels.Settings;
using Core.UI.Binding;
using Core.UI.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Core.Presentation.MVVM.Views.Settings
{
    public class SettingsView : PanelView<SettingsViewModel>
    {
        public override bool IsPersistent => true;

        [Header("Modal")]
        [SerializeField] private BaseButton _dimBackground;
        [SerializeField] private BaseButton _closeButton;
        [SerializeField] private GameObject _modalWindow;

        [Header("Tabs")]
        [SerializeField] private Toggle _tabAudio;
        [SerializeField] private Toggle _tabVideo;
        [SerializeField] private Toggle _tabDisplay;
        [SerializeField] private Toggle _tabControls;
        [SerializeField] private Toggle _tabGame;

        [Header("Tab Contents")]
        [SerializeField] private GameObject _audioContent;
        [SerializeField] private GameObject _videoContent;
        [SerializeField] private GameObject _displayContent;
        [SerializeField] private GameObject _controlsContent;
        [SerializeField] private GameObject _gameContent;

        [Header("Audio Settings")]
        [SerializeField] private BaseSlider _masterVolumeSlider;
        [SerializeField] private TMP_Text _masterVolumeValue;
        [SerializeField] private BaseSlider _musicVolumeSlider;
        [SerializeField] private TMP_Text _musicVolumeValue;
        [SerializeField] private BaseSlider _sfxVolumeSlider;
        [SerializeField] private TMP_Text _sfxVolumeValue;
        [SerializeField] private BaseSlider _voiceVolumeSlider;
        [SerializeField] private TMP_Text _voiceVolumeValue;
        [SerializeField] private BaseToggle _muteAllToggle;
        [SerializeField] private BaseToggle _muteMusicToggle;
        [SerializeField] private BaseToggle _muteSfxToggle;

        [Header("Video Settings")]
        [SerializeField] private BaseDropdown _resolutionDropdown;
        [SerializeField] private BaseDropdown _qualityDropdown;
        [SerializeField] private BaseToggle _fullscreenToggle;
        [SerializeField] private BaseToggle _vsyncToggle;
        [SerializeField] private BaseToggle _showFpsToggle;
        [SerializeField] private BaseDropdown _targetFpsDropdown;

        [Header("Display Settings")]
        [SerializeField] private BaseSlider _brightnessSlider;
        [SerializeField] private TMP_Text _brightnessValue;
        [SerializeField] private BaseSlider _gammaSlider;
        [SerializeField] private TMP_Text _gammaValue;
        [SerializeField] private BaseSlider _uiScaleSlider;
        [SerializeField] private TMP_Text _uiScaleValue;
        [SerializeField] private BaseToggle _colorblindModeToggle;
        [SerializeField] private BaseDropdown _colorblindTypeDropdown;

        [Header("Controls Settings")]
        [SerializeField] private BaseSlider _mouseSensitivitySlider;
        [SerializeField] private TMP_Text _mouseSensitivityValue;
        [SerializeField] private BaseToggle _invertYAxisToggle;

        [Header("Game Settings")]
        [SerializeField] private BaseDropdown _languageDropdown;
        [SerializeField] private BaseToggle _autoSaveToggle;
        [SerializeField] private BaseToggle _showTutorialsToggle;
        [SerializeField] private BaseToggle _screenShakeToggle;
        [SerializeField] private BaseToggle _matureContentToggle;

        [Header("Footer")]
        [SerializeField] private BaseButton _applyButton;
        [SerializeField] private BaseButton _resetButton;
        [SerializeField] private BaseButton _cancelButton;

        [Header("Tab Visuals")]
        [SerializeField] private Color _tabNormalColor = new(0.25f, 0.25f, 0.3f, 1f);
        [SerializeField] private Color _tabSelectedColor = new(0.4f, 0.6f, 1f, 1f);

        private Toggle[] _tabToggles;
        private GameObject[] _tabContents;
        private Image[] _tabImages;

        [Inject] private IInputService _inputService;

        protected override void BindPanel(ref DisposableBag disposables)
        {
            InitializeTabArrays();
            var model = ViewModel;
            SettingsViewBindings.SetOptions(_resolutionDropdown, model.ResolutionChoices);
            SettingsViewBindings.SetOptions(_targetFpsDropdown, new[] { "30 FPS", "60 FPS", "120 FPS", "Unlimited" });
            SettingsViewBindings.SetOptions(_colorblindTypeDropdown, Enum.GetNames(typeof(ColorblindType)));
            SettingsViewBindings.SetOptions(_languageDropdown, Enum.GetNames(typeof(GameLanguage)));

            Bind(_dimBackground, model.CloseCommand, ref disposables);
            Bind(_closeButton, model.CloseCommand, ref disposables);
            SettingsViewBindings.BindTabs(model, _tabToggles, UpdateTabVisuals, ref disposables);
            SettingsViewBindings.BindKeyboardNavigation(_inputService, model, ref disposables);

            _masterVolumeSlider.BindTo(model.MasterVolume, _masterVolumeValue, "{0:P0}", ref disposables);
            _musicVolumeSlider.BindTo(model.MusicVolume, _musicVolumeValue, "{0:P0}", ref disposables);
            _sfxVolumeSlider.BindTo(model.SfxVolume, _sfxVolumeValue, "{0:P0}", ref disposables);
            _voiceVolumeSlider.BindTo(model.VoiceVolume, _voiceVolumeValue, "{0:P0}", ref disposables);
            _muteAllToggle.BindTo(model.IsMuteAll, ref disposables);
            _muteMusicToggle.BindTo(model.IsMuteMusic, ref disposables);
            _muteSfxToggle.BindTo(model.IsMuteSfx, ref disposables);

            SettingsViewBindings.BindResolution(_resolutionDropdown, model, ref disposables);
            SettingsViewBindings.BindQuality(_qualityDropdown, model, ref disposables);
            _fullscreenToggle.BindTo(model.IsFullscreen, ref disposables);
            _vsyncToggle.BindTo(model.IsVSync, ref disposables);
            _showFpsToggle.BindTo(model.ShowFps, ref disposables);
            SettingsViewBindings.BindTargetFps(_targetFpsDropdown, model.TargetFps, ref disposables);

            _brightnessSlider.BindTo(model.Brightness, _brightnessValue, "{0:P0}", ref disposables);
            SettingsViewBindings.BindSlider(_gammaSlider, model.Gamma, _gammaValue, 0.5f, 2f, "{0:F1}", ref disposables);
            SettingsViewBindings.BindSlider(_uiScaleSlider, model.UiScale, _uiScaleValue, 0.75f, 1.5f, "{0:P0}", ref disposables);
            _colorblindModeToggle.BindTo(model.IsColorblindMode, ref disposables);
            _colorblindTypeDropdown.BindToEnum(model.ColorblindType, ref disposables);

            SettingsViewBindings.BindSlider(_mouseSensitivitySlider, model.MouseSensitivity, _mouseSensitivityValue,
                0.1f, 10f, "{0:F1}", ref disposables);
            _invertYAxisToggle.BindTo(model.InvertYAxis, ref disposables);
            _languageDropdown.BindToEnum(model.Language, ref disposables);
            _autoSaveToggle.BindTo(model.IsAutoSave, ref disposables);
            _showTutorialsToggle.BindTo(model.ShowTutorials, ref disposables);
            _screenShakeToggle.BindTo(model.ScreenShake, ref disposables);
            _matureContentToggle.BindTo(model.MatureContent, ref disposables);

            Bind(_applyButton, model.ApplyCommand, ref disposables);
            Bind(_resetButton, model.ResetCommand, ref disposables);
            Bind(_cancelButton, model.CancelCommand, ref disposables);
        }

        private void InitializeTabArrays()
        {
            _tabToggles = new[] { _tabAudio, _tabVideo, _tabDisplay, _tabControls, _tabGame };
            _tabContents = new[] { _audioContent, _videoContent, _displayContent, _controlsContent, _gameContent };
            _tabImages = _tabToggles
                .Where(t => t != null)
                .Select(t => t.GetComponent<Image>())
                .ToArray();
        }

        private void UpdateTabVisuals(SettingsTab selectedTab)
        {
            var selectedIndex = (int)selectedTab;

            for (var i = 0; i < _tabContents.Length; i++)
            {
                var isSelected = i == selectedIndex;

                if (_tabContents[i] != null)
                    _tabContents[i].SetActive(isSelected);

                if (i < _tabToggles.Length && _tabToggles[i] != null)
                    _tabToggles[i].SetIsOnWithoutNotify(isSelected);

                if (i < _tabImages.Length && _tabImages[i] != null)
                    _tabImages[i].color = isSelected ? _tabSelectedColor : _tabNormalColor;
            }
        }
    }

    internal static class SettingsViewBindings
    {
        internal static void SetOptions(BaseDropdown dropdown, IEnumerable<string> options)
        {
            if (dropdown == null) return;
            dropdown.ClearOptions();
            dropdown.AddOptions(options.ToList());
        }

        internal static void BindTabs(SettingsViewModel model, Toggle[] toggles,
            Action<SettingsTab> updateVisuals, ref DisposableBag disposables)
        {
            for (var i = 0; i < toggles.Length; i++)
            {
                if (toggles[i] == null) continue;

                var tab = (SettingsTab)i;

                toggles[i].onValueChanged.AsObservable()
                    .Where(isOn => isOn)
                    .Subscribe((tab, model.SelectTabCommand), static (_, state) =>
                        state.Item2.Execute(state.tab))
                    .AddTo(ref disposables);
            }

            model.CurrentTab.Subscribe(updateVisuals)
                .AddTo(ref disposables);
        }

        internal static void BindKeyboardNavigation(IInputService inputService, SettingsViewModel model,
            ref DisposableBag disposables)
        {
            if (inputService == null) return;

            inputService.OnNavigate
                .Where(model, static (_, vm) => vm.IsVisible.CurrentValue)
                .Where(static dir => Mathf.Abs(dir.x) > 0.5f)
                .ThrottleFirst(TimeSpan.FromMilliseconds(200))
                .Subscribe(model, static (dir, vm) =>
                {
                    if (dir.x > 0)
                        vm.NextTabCommand.Execute(Unit.Default);
                    else
                        vm.PreviousTabCommand.Execute(Unit.Default);
                })
                .AddTo(ref disposables);

            inputService.OnCancel
                .Where(model, static (_, vm) => vm.IsVisible.CurrentValue)
                .Subscribe(model.CancelCommand, static (_, cmd) => cmd.Execute(Unit.Default))
                .AddTo(ref disposables);
        }

        internal static void BindResolution(BaseDropdown dropdown, SettingsViewModel model, ref DisposableBag disposables)
        {
            if (dropdown == null) return;
            model.ResolutionIndex.Subscribe((dropdown, model), static (rawIndex, state) =>
                    state.dropdown.SetValueWithoutNotify(state.model.GetResolutionChoiceIndex(rawIndex)))
                .AddTo(ref disposables);
            dropdown.onValueChanged.AsObservable()
                .Subscribe(model, static (index, vm) => vm.SelectResolutionChoice(index))
                .AddTo(ref disposables);
        }

        internal static void BindQuality(BaseDropdown dropdown, SettingsViewModel model, ref DisposableBag disposables)
        {
            if (dropdown == null) return;

            var names = model.GetQualityChoices();
            dropdown.interactable = names.Length != 0;
            var unavailable = false;
            var updatingSelection = false;
            model.Quality.Subscribe(ordinal =>
            {
                var index = model.GetQualityChoiceIndex(ordinal, names);
                unavailable = index < 0;
                dropdown.ClearOptions();
                if (unavailable)
                    dropdown.options.Add(new TMP_Dropdown.OptionData("—"));
                dropdown.AddOptions(names.ToList());
                dropdown.SetValueWithoutNotify(unavailable ? 0 : index);
                updatingSelection = true;
                try
                {
                    dropdown.SelectedIndex.Value = dropdown.value;
                }
                finally
                {
                    updatingSelection = false;
                }
            }).AddTo(ref disposables);
            dropdown.SelectedIndex.Skip(1)
                .Where(_ => !updatingSelection)
                .Select(index => unavailable ? index - 1 : index)
                .Where(index => (uint)index < (uint)names.Length)
                .Subscribe(index => model.SelectQualityChoice(names[index]))
                .AddTo(ref disposables);
        }

        internal static void BindTargetFps(BaseDropdown dropdown, ReactiveProperty<TargetFpsOption> property,
            ref DisposableBag disposables)
        {
            if (dropdown == null) return;
            property
                .Subscribe(dropdown, static (fps, dd) =>
                {
                    dd.value = fps switch
                    {
                        TargetFpsOption.Fps30 => 0,
                        TargetFpsOption.Fps60 => 1,
                        TargetFpsOption.Fps120 => 2,
                        TargetFpsOption.Unlimited => 3,
                        _ => 1
                    };
                })
                .AddTo(ref disposables);

            dropdown.onValueChanged.AsObservable()
                .Subscribe(property, static (v, prop) =>
                {
                    prop.Value = v switch
                    {
                        0 => TargetFpsOption.Fps30,
                        1 => TargetFpsOption.Fps60,
                        2 => TargetFpsOption.Fps120,
                        3 => TargetFpsOption.Unlimited,
                        _ => TargetFpsOption.Fps60
                    };
                })
                .AddTo(ref disposables);
        }

        internal static void BindSlider(BaseSlider slider, ReactiveProperty<float> property, TMP_Text label,
            float min, float max, string format, ref DisposableBag disposables)
        {
            if (slider == null) return;
            slider.minValue = min;
            slider.maxValue = max;
            slider.BindTo(property, label, format, ref disposables);
        }
    }
}
