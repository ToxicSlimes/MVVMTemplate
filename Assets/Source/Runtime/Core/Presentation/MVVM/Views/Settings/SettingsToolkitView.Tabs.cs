using System;
using System.Linq;
using Core.Abstractions.Localization;
using Core.Abstractions.Services.Input;
using Core.Abstractions.Services;
using Core.Domain.Enums;
using Core.Presentation.MVVM.ViewModels.Settings;
using Core.UI.Toolkit;
using R3;
using Reflex.Attributes;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.Presentation.MVVM.Views.Settings
{
    public partial class SettingsToolkitView
    {
        private static class AudioTab
        {
            internal static void BindAudio(VisualElement root, SettingsViewModel model, ILocalizationService localization, ref DisposableBag disposables)
            {
                Bind(root?.Q<Slider>("master-volume"), model.MasterVolume, ref disposables);
                Bind(root?.Q<Slider>("music-volume"), model.MusicVolume, root?.Q<Label>("music-volume-value"), "{0:P0}", ref disposables);
                Bind(root?.Q<Slider>("sfx-volume"), model.SfxVolume, root?.Q<Label>("sfx-volume-value"), "{0:P0}", ref disposables);
                Bind(root?.Q<Slider>("voice-volume"), model.VoiceVolume, root?.Q<Label>("voice-volume-value"), "{0:P0}", ref disposables);

                var label = root?.Q<Label>("master-volume-value");
                if (localization != null && label != null)
                {
                    RefreshMasterLabel();
                    model.MasterVolume.Subscribe(_ => RefreshMasterLabel())
                        .AddTo(ref disposables);
                    Action<GameLanguage> onLanguageChanged = _ => RefreshMasterLabel();
                    localization.LanguageChanged += onLanguageChanged;
                    disposables.Add(Disposable.Create(() => localization.LanguageChanged -= onLanguageChanged));

                    void RefreshMasterLabel() => label.text = localization.Localize(
                        UiLocalizationKeys.Table, UiLocalizationKeys.Settings.VolumeLabel,
                        Mathf.RoundToInt(model.MasterVolume.Value * 100f));
                }
                else
                {
                    Bind(root?.Q<Slider>("master-volume"), model.MasterVolume, label, "{0:P0}", ref disposables);
                }

                Bind(root?.Q<Toggle>("mute-all-toggle"), model.IsMuteAll, ref disposables);
                Bind(root?.Q<Toggle>("mute-music-toggle"), model.IsMuteMusic, ref disposables);
                Bind(root?.Q<Toggle>("mute-sfx-toggle"), model.IsMuteSfx, ref disposables);
            }
        }

        private static class VideoTab
        {
            internal static void BindVideo(VisualElement root, SettingsViewModel model, ref DisposableBag disposables)
            {
                var resolution = root?.Q<DropdownField>("resolution-dropdown");
                if (resolution != null)
                {
                    resolution.choices = model.ResolutionChoices.ToList();
                    model.ResolutionIndex.Subscribe(rawIndex =>
                    {
                        var index = model.GetResolutionChoiceIndex(rawIndex);
                        resolution.SetValueWithoutNotify(index >= 0 ? resolution.choices[index] : null);
                    }).AddTo(ref disposables);
                    EventCallback<ChangeEvent<string>> onResolution = evt =>
                        model.SelectResolutionChoice(resolution.choices.IndexOf(evt.newValue));
                    resolution.RegisterValueChangedCallback(onResolution);
                    disposables.Add(Disposable.Create(() => resolution.UnregisterValueChangedCallback(onResolution)));
                }

                var quality = root?.Q<DropdownField>("quality-dropdown");
                if (quality != null)
                {
                    var choices = model.GetQualityChoices();
                    quality.choices = choices.ToList();
                    quality.SetEnabled(quality.choices.Count != 0);
                    model.Quality.Subscribe(ordinal =>
                    {
                        var index = model.GetQualityChoiceIndex(ordinal, choices);
                        quality.SetValueWithoutNotify(index >= 0 ? choices[index] : null);
                    }).AddTo(ref disposables);
                    EventCallback<ChangeEvent<string>> onQuality = evt => model.SelectQualityChoice(evt.newValue);
                    quality.RegisterValueChangedCallback(onQuality);
                    disposables.Add(Disposable.Create(() => quality.UnregisterValueChangedCallback(onQuality)));
                }

                Bind(root?.Q<Toggle>("fullscreen-toggle"), model.IsFullscreen, ref disposables);
                Bind(root?.Q<Toggle>("vsync-toggle"), model.IsVSync, ref disposables);
                Bind(root?.Q<Toggle>("show-fps-toggle"), model.ShowFps, ref disposables);
                BindTargetFps(root?.Q<DropdownField>("target-fps-dropdown"), model, ref disposables);
            }

            private static void BindTargetFps(DropdownField target, SettingsViewModel model, ref DisposableBag disposables)
            {
                if (target == null) return;
                target.choices = new() { "30 FPS", "60 FPS", "120 FPS", "Unlimited" };

                model.TargetFps
                    .Subscribe(target, static (fps, dropdown) =>
                    {
                        dropdown.index = fps switch
                        {
                            TargetFpsOption.Fps30 => 0,
                            TargetFpsOption.Fps60 => 1,
                            TargetFpsOption.Fps120 => 2,
                            TargetFpsOption.Unlimited => 3,
                            _ => 1
                        };
                    })
                    .AddTo(ref disposables);

                void OnChanged(ChangeEvent<string> evt)
                {
                    var index = target.choices.IndexOf(evt.newValue);
                    model.TargetFps.Value = index switch
                    {
                        0 => TargetFpsOption.Fps30,
                        1 => TargetFpsOption.Fps60,
                        2 => TargetFpsOption.Fps120,
                        3 => TargetFpsOption.Unlimited,
                        _ => TargetFpsOption.Fps60
                    };
                }

                target.RegisterValueChangedCallback(OnChanged);
                disposables.Add(Disposable.Create(() => target.UnregisterValueChangedCallback(OnChanged)));
            }
        }

        private static class OtherTabs
        {
            internal static void BindDisplay(VisualElement root, SettingsViewModel model, ref DisposableBag disposables)
            {
                var gammaSlider = root?.Q<Slider>("gamma-slider");
                var uiScaleSlider = root?.Q<Slider>("ui-scale-slider");
                if (gammaSlider != null)
                {
                    gammaSlider.lowValue = 0.5f;
                    gammaSlider.highValue = 2f;
                }

                if (uiScaleSlider != null)
                {
                    uiScaleSlider.lowValue = 0.75f;
                    uiScaleSlider.highValue = 1.5f;
                }

                Bind(root?.Q<Slider>("brightness-slider"), model.Brightness, root?.Q<Label>("brightness-value"), "{0:P0}", ref disposables);
                Bind(gammaSlider, model.Gamma, root?.Q<Label>("gamma-value"), "{0:F1}", ref disposables);
                Bind(uiScaleSlider, model.UiScale, root?.Q<Label>("ui-scale-value"), "{0:P0}", ref disposables);
                Bind(root?.Q<Toggle>("colorblind-toggle"), model.IsColorblindMode, ref disposables);
                BindEnum(root?.Q<DropdownField>("colorblind-type-dropdown"), model.ColorblindType, ref disposables);
            }

            internal static void BindControls(VisualElement root, SettingsViewModel model, ref DisposableBag disposables)
            {
                var mouseSensitivitySlider = root?.Q<Slider>("mouse-sensitivity-slider");
                if (mouseSensitivitySlider != null)
                {
                    mouseSensitivitySlider.lowValue = 0.1f;
                    mouseSensitivitySlider.highValue = 10f;
                }

                Bind(mouseSensitivitySlider, model.MouseSensitivity, root?.Q<Label>("mouse-sensitivity-value"), "{0:F1}", ref disposables);
                Bind(root?.Q<Toggle>("invert-y-toggle"), model.InvertYAxis, ref disposables);
            }

            internal static void BindGame(VisualElement root, SettingsViewModel model, ref DisposableBag disposables)
            {
                BindEnum(root?.Q<DropdownField>("language-dropdown"), model.Language, ref disposables);
                Bind(root?.Q<Toggle>("autosave-toggle"), model.IsAutoSave, ref disposables);
                Bind(root?.Q<Toggle>("tutorials-toggle"), model.ShowTutorials, ref disposables);
                Bind(root?.Q<Toggle>("screen-shake-toggle"), model.ScreenShake, ref disposables);
                Bind(root?.Q<Toggle>("mature-content-toggle"), model.MatureContent, ref disposables);
            }
        }
    }
}
