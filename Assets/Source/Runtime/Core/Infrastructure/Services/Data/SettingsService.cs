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
        private readonly SettingsAudioPreview _audioPreview;

        public SettingsService(PrefsService prefsService, IEnumerable<ISettingsParticipant> participants)
            : this(prefsService, participants, null)
        {
        }

        public SettingsService(PrefsService prefsService, IEnumerable<ISettingsParticipant> participants, AudioService audio)
        {
            _prefsService = prefsService;
            _participants = participants.ToArray();
            _audioPreview = new SettingsAudioPreview(audio);
            _resolutions = Screen.resolutions;
            RawResolutionLabels = _resolutions.Select(r => $"{r.width}x{r.height}").ToArray();
        }

        public IReadOnlyList<string> RawResolutionLabels { get; }

        public void Load(ISettingsModel model)
        {
            var video = _prefsService.Load<VideoSettingsData>(VideoSettingsKey);
            SettingsSnapshot.RestoreVideo(model, video, QualitySettings.names);
            SettingsSnapshot.RestoreDisplay(model, _prefsService.Load<DisplaySettingsData>(DisplaySettingsKey));
            SettingsSnapshot.RestoreControls(model, _prefsService.Load<ControlsSettingsData>(ControlsSettingsKey));
            SettingsSnapshot.RestoreGame(model, _prefsService.Load<GameSettingsData>(GameSettingsKey));
            _accepted = SettingsSnapshot.Capture(model);
            _accepted.Video = video ?? _accepted.Video;

            _audioPreview.Load(model);
        }

        public void Apply(ISettingsModel model)
        {
            var draft = SettingsSnapshot.Capture(model);
            var qualityNames = QualitySettings.names;
            SettingsSnapshot.CaptureQuality(draft.Video, _accepted.Video, qualityNames);
            var audio = _audioPreview.CapturePending(model);
            _prefsService.SaveSettings(batch =>
            {
                batch.Stage(VideoSettingsKey, draft.Video);
                batch.Stage(DisplaySettingsKey, draft.Display);
                batch.Stage(ControlsSettingsKey, draft.Controls);
                batch.Stage(GameSettingsKey, draft.Game);
                _audioPreview.Stage(batch, audio);
                foreach (var participant in _participants)
                    participant.StageDraft(batch);
            });

            ApplyVideoSettings(draft.Video, SettingsSnapshot.ResolveQuality(draft.Video.QualityName, qualityNames));
            _audioPreview.Commit(audio);
            foreach (var participant in _participants)
                participant.ApplyDraft();
            _accepted = draft;
            _audioPreview.Accept(model, restorePreview: audio == null);
        }

        public void ResetDrafts()
        {
            _audioPreview.Reset();

            foreach (var participant in _participants)
                participant.ResetDraft();
        }

        public void DiscardDrafts(ISettingsModel model)
        {
            SettingsSnapshot.RestoreVideo(model, _accepted.Video, QualitySettings.names);
            SettingsSnapshot.RestoreDisplay(model, _accepted.Display);
            SettingsSnapshot.RestoreControls(model, _accepted.Controls);
            SettingsSnapshot.RestoreGame(model, _accepted.Game);
            _audioPreview.RestoreAudioDraft();
            foreach (var participant in _participants)
                participant.DiscardDraft();
        }

        public void Dispose() => _audioPreview.Dispose();

        private void ApplyVideoSettings(VideoSettingsData video, int quality)
        {
            if (quality >= 0)
                QualitySettings.SetQualityLevel(quality);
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

    }
}
