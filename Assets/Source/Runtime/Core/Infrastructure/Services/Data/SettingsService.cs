using System;
using System.Collections.Generic;
using System.Linq;
using Core.Abstractions.MVVM.Models.Settings;
using Core.Abstractions.Services;
using Core.Domain.Models;
using Core.Infrastructure.Services.Audio;
using Services;
using UnityEngine;

namespace Core.Infrastructure.Services.Data
{
    public sealed class SettingsService : ISettingsService, IDisposable
    {
        private const string VideoSettingsKey = "Settings.Video";
        private const string DisplaySettingsKey = "Settings.Display";
        private const string ControlsSettingsKey = "Settings.Controls";
        private const string GameSettingsKey = "Settings.Game";

        private readonly PrefsService _prefsService;
        private (VideoSettingsData Video, DisplaySettingsData Display, ControlsSettingsData Controls, GameSettingsData Game) _accepted;

        private readonly ISettingsParticipant[] _participants;
        private readonly Resolution[] _resolutions;
        private readonly AudioService _audio;
        private IAudioSettings _audioDraft;
        private AudioSettingsData _audioBaseline;
        private float _acceptedVoiceVolume;
        private bool _restoringAudio;
        private bool _resetAudioDraft;

        public SettingsService(PrefsService prefsService, IEnumerable<ISettingsParticipant> participants)
            : this(prefsService, participants, null)
        {
        }

        public SettingsService(PrefsService prefsService, IEnumerable<ISettingsParticipant> participants, AudioService audio)
        {
            _prefsService = prefsService;
            _participants = participants.ToArray();
            _audio = audio;
            _resolutions = Screen.resolutions;
            RawResolutionLabels = _resolutions.Select(r => $"{r.width}x{r.height}").ToArray();
        }

        public IReadOnlyList<string> RawResolutionLabels { get; }

        public void Load(ISettingsModel model)
        {
            RestoreVideo(model, _prefsService.Load<VideoSettingsData>(VideoSettingsKey));
            RestoreDisplay(model, _prefsService.Load<DisplaySettingsData>(DisplaySettingsKey));
            RestoreControls(model, _prefsService.Load<ControlsSettingsData>(ControlsSettingsKey));
            RestoreGame(model, _prefsService.Load<GameSettingsData>(GameSettingsKey));
            _accepted = Capture(model);

            if (_audioDraft != null)
                _audioDraft.AudioSettingsChanged -= PreviewAudio;
            _audioDraft = model.Audio;
            _acceptedVoiceVolume = _audioDraft.VoiceVolume;
            RestoreAudioDraft(restorePreview: false);
            _audioDraft.AudioSettingsChanged += PreviewAudio;
        }

        public void Apply(ISettingsModel model)
        {
            var draft = Capture(model);
            var audio = _audio != null && _audioBaseline != null ? GetPendingAudio(model.Audio) : null;
            _prefsService.SaveSettings(batch =>
            {
                batch.Stage(VideoSettingsKey, draft.Video);
                batch.Stage(DisplaySettingsKey, draft.Display);
                batch.Stage(ControlsSettingsKey, draft.Controls);
                batch.Stage(GameSettingsKey, draft.Game);
                if (audio != null)
                    _audio.StageSettingsDraft(batch, audio);
                foreach (var participant in _participants)
                    participant.StageDraft(batch);
            });

            ApplyVideoSettings(draft.Video);
            if (audio != null)
                _audio.CommitSettingsDraft(audio);
            foreach (var participant in _participants)
                participant.ApplyDraft();
            _accepted = draft;
            _acceptedVoiceVolume = model.Audio.VoiceVolume;
            RestoreAudioDraft(restorePreview: audio == null);
        }

        public void ResetDrafts()
        {
            if (_audioDraft != null)
            {
                _resetAudioDraft = true;
                _restoringAudio = true;
                try
                {
                    _audioDraft.Reset();
                }
                finally
                {
                    _restoringAudio = false;
                }
                PreviewAudio();
            }

            foreach (var participant in _participants)
                participant.ResetDraft();
        }

        public void DiscardDrafts(ISettingsModel model)
        {
            RestoreVideo(model, _accepted.Video);
            RestoreDisplay(model, _accepted.Display);
            RestoreControls(model, _accepted.Controls);
            RestoreGame(model, _accepted.Game);
            RestoreAudioDraft();
            foreach (var participant in _participants)
                participant.DiscardDraft();
        }

        public void Dispose()
        {
            if (_audioDraft != null)
                _audioDraft.AudioSettingsChanged -= PreviewAudio;
            _audioDraft = null;
        }

        private void RestoreAudioDraft(bool restorePreview = true)
        {
            if (_audioDraft == null)
                return;

            _resetAudioDraft = false;
            _audioBaseline = ReadCommittedAudio();
            _restoringAudio = true;
            try
            {
                _audioDraft.MasterVolume = _audioBaseline.MasterVolume;
                _audioDraft.MusicVolume = _audioBaseline.MusicVolume;
                _audioDraft.SfxVolume = _audioBaseline.SfxVolume;
                _audioDraft.IsMuteAll = _audioBaseline.IsMasterMuted;
                _audioDraft.IsMuteMusic = _audioBaseline.IsMusicMuted;
                _audioDraft.IsMuteSfx = _audioBaseline.IsSfxMuted;
                _audioDraft.VoiceVolume = _acceptedVoiceVolume;
            }
            finally
            {
                _restoringAudio = false;
            }

            if (restorePreview && _audio != null)
                _audio.DiscardSettingsPreview();
        }

        private AudioSettingsData ReadCommittedAudio() => _audio == null ? AudioSettingsData.Default : new AudioSettingsData
        {
            MasterVolume = _audio.MasterVolume,
            MusicVolume = _audio.MusicVolume,
            SfxVolume = _audio.SfxVolume,
            IsMasterMuted = _audio.IsMasterMuted,
            IsMusicMuted = _audio.IsMusicMuted,
            IsSfxMuted = _audio.IsSfxMuted
        };

        private void PreviewAudio()
        {
            if (_restoringAudio || _audio == null)
                return;

            var pending = GetPendingAudio(_audioDraft);
            if (pending == null)
                _audio.DiscardSettingsPreview();
            else
                _audio.PreviewSettingsDraft(pending);
        }

        private AudioSettingsData GetPendingAudio(IAudioSettings audio)
        {
            var result = ReadCommittedAudio();
            var baseline = _resetAudioDraft ? result : _audioBaseline;
            var masterChanged = !audio.MasterVolume.Equals(baseline.MasterVolume);
            var musicChanged = !audio.MusicVolume.Equals(baseline.MusicVolume);
            var sfxChanged = !audio.SfxVolume.Equals(baseline.SfxVolume);
            var masterMuteChanged = audio.IsMuteAll != baseline.IsMasterMuted;
            var musicMuteChanged = audio.IsMuteMusic != baseline.IsMusicMuted;
            var sfxMuteChanged = audio.IsMuteSfx != baseline.IsSfxMuted;
            if (!masterChanged && !musicChanged && !sfxChanged && !masterMuteChanged && !musicMuteChanged && !sfxMuteChanged)
                return null;

            if (masterChanged) result.MasterVolume = Mathf.Clamp01(audio.MasterVolume);
            if (musicChanged) result.MusicVolume = Mathf.Clamp01(audio.MusicVolume);
            if (sfxChanged) result.SfxVolume = Mathf.Clamp01(audio.SfxVolume);
            if (masterMuteChanged) result.IsMasterMuted = audio.IsMuteAll;
            if (musicMuteChanged) result.IsMusicMuted = audio.IsMuteMusic;
            if (sfxMuteChanged) result.IsSfxMuted = audio.IsMuteSfx;
            return result;
        }

        private void ApplyVideoSettings(VideoSettingsData video)
        {
            QualitySettings.SetQualityLevel((int)video.Quality);
            QualitySettings.vSyncCount = video.IsVSync ? 1 : 0;
#if !UNITY_WEBGL || UNITY_EDITOR
            UnityEngine.Application.targetFrameRate = (int)video.TargetFps;
#endif
            if (UnityEngine.Application.isMobilePlatform)
            {
                return;
            }

            Screen.fullScreen = video.IsFullscreen;

            if (video.ResolutionIndex >= 0 && video.ResolutionIndex < _resolutions.Length)
            {
                var res = _resolutions[video.ResolutionIndex];
                Screen.SetResolution(res.width, res.height, video.IsFullscreen);
            }
        }

        private static void RestoreVideo(ISettingsModel model, VideoSettingsData data)
        {
            if (data == null) return;

            model.Video.ResolutionIndex = data.ResolutionIndex;
            model.Video.Quality = data.Quality;
            model.Video.IsFullscreen = data.IsFullscreen;
            model.Video.IsVSync = data.IsVSync;
            model.Video.ShowFps = data.ShowFps;
            model.Video.TargetFps = data.TargetFps;
        }

        private static void RestoreDisplay(ISettingsModel model, DisplaySettingsData data)
        {
            if (data == null) return;

            model.Display.Brightness = data.Brightness;
            model.Display.Gamma = data.Gamma;
            model.Display.UiScale = data.UiScale;
            model.Display.IsColorblindMode = data.IsColorblindMode;
            model.Display.ColorblindType = data.ColorblindType;
        }

        private static void RestoreControls(ISettingsModel model, ControlsSettingsData data)
        {
            if (data == null) return;

            model.Controls.MouseSensitivity = data.MouseSensitivity;
            model.Controls.InvertYAxis = data.InvertYAxis;
        }

        private static void RestoreGame(ISettingsModel model, GameSettingsData data)
        {
            if (data == null) return;

            model.Game.Language = data.Language;
            model.Game.IsAutoSave = data.IsAutoSave;
            model.Game.ShowTutorials = data.ShowTutorials;
            model.Game.ScreenShake = data.ScreenShake;
            model.Game.MatureContent = data.MatureContent;
        }

        private static (VideoSettingsData Video, DisplaySettingsData Display, ControlsSettingsData Controls, GameSettingsData Game)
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
