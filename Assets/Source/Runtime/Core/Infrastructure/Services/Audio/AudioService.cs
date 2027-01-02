using System;
using Core.Abstractions.Services;
using Core.Domain.Audio;
using Core.Domain.Enums;
using Core.Domain.Models;
using Core.Infrastructure.Configs.Audio;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;

namespace Core.Infrastructure.Services.Audio
{
    public class AudioService : MonoBehaviour, IAudioService
    {
        private readonly AudioSettingsControls _settings = new();
        private readonly AudioPlayback _playback = new();

        public float MasterVolume => _settings.MasterVolume;
        public float MusicVolume => _settings.MusicVolume;
        public float SfxVolume => _settings.SfxVolume;
        public bool IsMasterMuted => _settings.IsMasterMuted;
        public bool IsMusicMuted => _settings.IsMusicMuted;
        public bool IsSfxMuted => _settings.IsSfxMuted;
        public bool IsMusicPlaying { get; private set; }

        public event Action<float> MasterVolumeChanged;
        public event Action<float> MusicVolumeChanged;
        public event Action<float> SfxVolumeChanged;
        public event Action<bool> MasterMutedChanged;
        public event Action<bool> MusicMutedChanged;
        public event Action<bool> SfxMutedChanged;

        public void Initialize(IPrefsService prefsService, AudioMixer audioMixer, SoundConfig soundConfig, AudioMixerGroupConfig mixerGroupConfig, GameObject audioSourcePrefab)
        {
            IsMusicPlaying = false;
            _settings.Initialize(prefsService, audioMixer);
            _playback.Initialize(this, soundConfig, mixerGroupConfig, audioSourcePrefab);
            LoadSettings();
        }

        private void Update() => _playback.Sources.Tick(Time.deltaTime);

        public void Play(SoundType sound, bool randomPitch = true, Vector3 position = default, Transform followTarget = null)
        {
            _playback.Play(sound, randomPitch, position, followTarget, isMusic: false, destroyCancellationToken).Forget();
        }

        public void PlayLocal(SoundSetup setup, Transform followTarget, float volumeScale = 1f)
        {
            if (setup == null || setup.PlaybackScope != SoundPlaybackScope.Local)
                throw new ArgumentException("Expected a local sound setup.", nameof(setup));
            if (!followTarget || !followTarget.gameObject.activeInHierarchy || !(volumeScale > 0f)) return;
            _playback.Play(setup, false, followTarget.position, followTarget, false, destroyCancellationToken,
                Mathf.Clamp01(volumeScale)).Forget();
        }

        public void StopLocal(Transform followTarget) => _playback.Sources.StopLocal(followTarget);

        public void PlayMusic(SoundType music)
        {
            IsMusicPlaying = true;
            _playback.Play(music, randomPitch: false, Vector3.zero, null, isMusic: true, destroyCancellationToken).Forget();
        }

        public void StopMusic()
        {
            IsMusicPlaying = false;
            _playback.Sources.StopMusic();
        }

        public void StopAll()
        {
            IsMusicPlaying = false;
            _playback.Sources.StopAll();
        }

        public void SetMasterVolume(float value)
        {
            var applied = _settings.SetMasterVolume(value);
            MasterVolumeChanged?.Invoke(applied);
        }

        public void SetMusicVolume(float value, bool save = true)
        {
            var applied = _settings.SetMusicVolume(value, save);
            MusicVolumeChanged?.Invoke(applied);
        }

        public void SetSfxVolume(float value)
        {
            var applied = _settings.SetSfxVolume(value);
            SfxVolumeChanged?.Invoke(applied);
        }

        public void MuteMaster(bool muted)
        {
            _settings.MuteMaster(muted);
            MasterMutedChanged?.Invoke(muted);
        }

        public void MuteMusic(bool muted)
        {
            _settings.MuteMusic(muted);
            MusicMutedChanged?.Invoke(muted);
        }

        public void MuteSfx(bool muted)
        {
            _settings.MuteSfx(muted);
            SfxMutedChanged?.Invoke(muted);
        }

        public void SaveSettings() => _settings.SaveSettings();
        public void LoadSettings() => _settings.LoadSettings();
        public void ResetToDefaults() => _settings.ResetToDefaults();

        internal void StageSettingsDraft(ISettingsWriter batch, AudioSettingsData draft) => _settings.StageSettingsDraft(batch, draft);
        internal void PreviewSettingsDraft(AudioSettingsData draft) => _settings.PreviewSettingsDraft(draft);
        internal void DiscardSettingsPreview() => _settings.DiscardSettingsPreview();
        internal void CommitSettingsDraft(AudioSettingsData draft) => _settings.CommitSettingsDraft(draft);

        private void OnDestroy()
        {
            IsMusicPlaying = false;
            _playback.Dispose();
        }
    }
}
