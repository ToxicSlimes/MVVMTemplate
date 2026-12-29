using System;
using Core.Abstractions.MVVM.Models.Settings;
using Core.Abstractions.Services;
using Core.Domain.Models;
using Core.Infrastructure.Services.Audio;
using UnityEngine;

namespace Core.Infrastructure.Services.Data
{
    internal sealed class SettingsAudioPreview : IDisposable
    {
        private readonly AudioService _audio;
        private IAudioSettings _audioDraft;
        private AudioSettingsData _audioBaseline;
        private float _acceptedVoiceVolume;
        private bool _restoringAudio;
        private bool _resetAudioDraft;

        internal SettingsAudioPreview(AudioService audio) => _audio = audio;

        internal void Load(ISettingsModel model)
        {
            if (_audioDraft != null)
                _audioDraft.AudioSettingsChanged -= PreviewAudio;
            _audioDraft = model.Audio;
            _acceptedVoiceVolume = _audioDraft.VoiceVolume;
            RestoreAudioDraft(restorePreview: false);
            _audioDraft.AudioSettingsChanged += PreviewAudio;
        }

        internal AudioSettingsData CapturePending(ISettingsModel model) =>
            _audio != null && _audioBaseline != null ? GetPendingAudio(model.Audio) : null;

        internal void Commit(AudioSettingsData audio)
        {
            if (audio != null)
                _audio.CommitSettingsDraft(audio);
        }

        internal void Accept(ISettingsModel model, bool restorePreview)
        {
            _acceptedVoiceVolume = model.Audio.VoiceVolume;
            RestoreAudioDraft(restorePreview);
        }

        internal void Stage(ISettingsWriter batch, AudioSettingsData audio)
        {
            if (audio != null)
                _audio.StageSettingsDraft(batch, audio);
        }

        internal void Reset()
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

        }

        public void Dispose()
        {
            if (_audioDraft != null)
                _audioDraft.AudioSettingsChanged -= PreviewAudio;
            _audioDraft = null;
        }

        internal void RestoreAudioDraft(bool restorePreview = true)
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
    }
}
