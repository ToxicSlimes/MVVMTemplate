using System;
using Core.Abstractions.MVVM.Models.Settings;
using Core.Domain.Enums;
using Core.Domain.Models;

namespace Core.Infrastructure.Services.Data
{
    internal static class SettingsSnapshot
    {
        internal static void RestoreVideo(ISettingsModel model, VideoSettingsData data, string[] qualityNames)
        {
            model.Video.Quality = GetDraftQuality(data, qualityNames);
            if (data == null) return;

            model.Video.ResolutionIndex = data.ResolutionIndex;
            model.Video.IsFullscreen = data.IsFullscreen;
            model.Video.IsVSync = data.IsVSync;
            model.Video.ShowFps = data.ShowFps;
            model.Video.TargetFps = data.TargetFps;
        }

        internal static int ResolveQuality(string name, string[] names)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            var index = Array.IndexOf(names, name);
            return index >= 0 && index == Array.LastIndexOf(names, name) ? index : -1;
        }

        internal static void CaptureQuality(VideoSettingsData draft, VideoSettingsData accepted, string[] names)
        {
            var index = (int)draft.Quality;
            if (index != -1 && draft.Quality != GetDraftQuality(accepted, names))
            {
                if ((uint)index >= (uint)names.Length && !Enum.IsDefined(typeof(QualityPreset), draft.Quality)) return;
                if ((uint)index < (uint)names.Length && ResolveQuality(names[index], names) == index)
                {
                    draft.QualityName = names[index];
                    return;
                }
            }

            draft.Quality = accepted?.Quality ?? (QualityPreset)(-1);
            draft.QualityName = accepted?.QualityName;
        }

        private static QualityPreset GetDraftQuality(VideoSettingsData data, string[] names)
        {
            if (data != null && string.IsNullOrEmpty(data.QualityName) &&
                (uint)data.Quality >= (uint)names.Length && !Enum.IsDefined(typeof(QualityPreset), data.Quality))
                return data.Quality;
            return (QualityPreset)ResolveQuality(data?.QualityName, names);
        }

        internal static void RestoreDisplay(ISettingsModel model, DisplaySettingsData data)
        {
            if (data == null) return;

            model.Display.Brightness = data.Brightness;
            model.Display.Gamma = data.Gamma;
            model.Display.UiScale = data.UiScale;
            model.Display.IsColorblindMode = data.IsColorblindMode;
            model.Display.ColorblindType = data.ColorblindType;
        }

        internal static void RestoreControls(ISettingsModel model, ControlsSettingsData data)
        {
            if (data == null) return;

            model.Controls.MouseSensitivity = data.MouseSensitivity;
            model.Controls.InvertYAxis = data.InvertYAxis;
        }

        internal static void RestoreGame(ISettingsModel model, GameSettingsData data)
        {
            if (data == null) return;

            model.Game.Language = data.Language;
            model.Game.IsAutoSave = data.IsAutoSave;
            model.Game.ShowTutorials = data.ShowTutorials;
            model.Game.ScreenShake = data.ScreenShake;
            model.Game.MatureContent = data.MatureContent;
        }

        internal static (VideoSettingsData Video, DisplaySettingsData Display, ControlsSettingsData Controls, GameSettingsData Game)
            Capture(ISettingsModel model) => (CaptureVideo(model), CaptureDisplay(model), CaptureControls(model), CaptureGame(model));

        private static VideoSettingsData CaptureVideo(ISettingsModel model) => new()
        {
            ResolutionIndex = model.Video.ResolutionIndex,
            Quality = model.Video.Quality,
            IsFullscreen = model.Video.IsFullscreen,
            IsVSync = model.Video.IsVSync,
            ShowFps = model.Video.ShowFps,
            TargetFps = model.Video.TargetFps
        };

        private static DisplaySettingsData CaptureDisplay(ISettingsModel model) => new()
        {
            Brightness = model.Display.Brightness,
            Gamma = model.Display.Gamma,
            UiScale = model.Display.UiScale,
            IsColorblindMode = model.Display.IsColorblindMode,
            ColorblindType = model.Display.ColorblindType
        };

        private static ControlsSettingsData CaptureControls(ISettingsModel model) => new()
        {
            MouseSensitivity = model.Controls.MouseSensitivity,
            InvertYAxis = model.Controls.InvertYAxis
        };

        private static GameSettingsData CaptureGame(ISettingsModel model) => new()
        {
            Language = model.Game.Language,
            IsAutoSave = model.Game.IsAutoSave,
            ShowTutorials = model.Game.ShowTutorials,
            ScreenShake = model.Game.ScreenShake,
            MatureContent = model.Game.MatureContent
        };
    }
}
