using Core.Abstractions.Services;
using Core.Domain.Models;
using UnityEngine;
using UnityEngine.Audio;

namespace Core.Infrastructure.Services.Audio
{
    internal sealed class AudioSettingsControls
    {
        private const string PrefsKey = "AudioSettings";
        private const float MutedDb = -80f;

        private const string MasterParam = "Master";
        private const string MusicParam = "Music";
        private const string SfxParam = "SoundEffects";

        private AudioMixer _audioMixer;
        private IPrefsService _prefsService;
        private AudioSettingsData _settings;

        internal float MasterVolume => _settings?.MasterVolume ?? 1f;
        internal float MusicVolume => _settings?.MusicVolume ?? 0.7f;
        internal float SfxVolume => _settings?.SfxVolume ?? 0.8f;
        internal bool IsMasterMuted => _settings?.IsMasterMuted ?? false;
        internal bool IsMusicMuted => _settings?.IsMusicMuted ?? false;
        internal bool IsSfxMuted => _settings?.IsSfxMuted ?? false;

        internal void Initialize(IPrefsService prefsService, AudioMixer audioMixer)
        {
            _prefsService = prefsService;
            _audioMixer = audioMixer;
        }

        internal float SetMasterVolume(float value)
        {
            _settings.MasterVolume = Mathf.Clamp01(value);
            ApplyMasterVolume();
            SaveSettings();
            return _settings.MasterVolume;
        }

        internal float SetMusicVolume(float value, bool save = true)
        {
            _settings.MusicVolume = Mathf.Clamp01(value);
            ApplyMusicVolume();
            if (save) SaveSettings();
            return _settings.MusicVolume;
        }

        internal float SetSfxVolume(float value)
        {
            _settings.SfxVolume = Mathf.Clamp01(value);
            ApplySfxVolume();
            SaveSettings();
            return _settings.SfxVolume;
        }

        internal void MuteMaster(bool muted)
        {
            _settings.IsMasterMuted = muted;
            ApplyMasterVolume();
            SaveSettings();
        }

        internal void MuteMusic(bool muted)
        {
            _settings.IsMusicMuted = muted;
            ApplyMusicVolume();
            SaveSettings();
        }

        internal void MuteSfx(bool muted)
        {
            _settings.IsSfxMuted = muted;
            ApplySfxVolume();
            SaveSettings();
        }

        internal void SaveSettings()
        {
            _prefsService?.Save(PrefsKey, _settings);
        }

        internal void LoadSettings()
        {
            _settings = _prefsService?.Load<AudioSettingsData>(PrefsKey) ?? AudioSettingsData.Default;
            ApplyAllVolumes();
        }

        internal void ResetToDefaults()
        {
            _settings = AudioSettingsData.Default;
            ApplyAllVolumes();
            SaveSettings();
        }

        internal void StageSettingsDraft(ISettingsWriter batch, AudioSettingsData draft) => batch.Stage(PrefsKey, draft);

        internal void PreviewSettingsDraft(AudioSettingsData draft)
        {
            ApplyVolume(MasterParam, draft.MasterVolume, draft.IsMasterMuted);
            ApplyVolume(MusicParam, draft.MusicVolume, draft.IsMusicMuted);
            ApplyVolume(SfxParam, draft.SfxVolume, draft.IsSfxMuted);
        }

        internal void DiscardSettingsPreview() => ApplyAllVolumes();

        internal void CommitSettingsDraft(AudioSettingsData draft)
        {
            _settings = draft;
            ApplyAllVolumes();
        }

        private void ApplyAllVolumes()
        {
            ApplyMasterVolume();
            ApplyMusicVolume();
            ApplySfxVolume();
        }

        private void ApplyMasterVolume()
        {
            ApplyVolume(MasterParam, _settings.MasterVolume, _settings.IsMasterMuted);
        }

        private void ApplyMusicVolume()
        {
            ApplyVolume(MusicParam, _settings.MusicVolume, _settings.IsMusicMuted);
        }

        private void ApplySfxVolume()
        {
            ApplyVolume(SfxParam, _settings.SfxVolume, _settings.IsSfxMuted);
        }

        private void ApplyVolume(string parameter, float value, bool muted) =>
            _audioMixer?.SetFloat(parameter, muted ? MutedDb : SliderToDb(value));

        private static float SliderToDb(float sliderValue)
        {
            return sliderValue <= 0 ? MutedDb : Mathf.Log10(sliderValue) * 20f;
        }
    }
}
