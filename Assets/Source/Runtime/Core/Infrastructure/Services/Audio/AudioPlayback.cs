using System.Threading;
using Core.Domain.Audio;
using Core.Domain.Enums;
using Core.Infrastructure.Configs.Audio;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Core.Infrastructure.Services.Audio
{
    internal sealed class AudioPlayback
    {
        private MonoBehaviour _owner;
        private SoundConfig _soundConfig;
        private readonly AudioClipAssets _clips = new();

        internal AudioSourcePool Sources { get; } = new();

        internal void Initialize(MonoBehaviour owner, SoundConfig soundConfig, AudioMixerGroupConfig mixerGroupConfig, GameObject audioSourcePrefab)
        {
            Sources.Clear();
            if (!ReferenceEquals(_soundConfig, soundConfig)) _clips.Clear();
            _owner = owner;
            _soundConfig = soundConfig;
            Sources.Initialize(owner.transform, mixerGroupConfig, audioSourcePrefab);
        }

        internal void Dispose()
        {
            Sources.Clear();
            _clips.Clear();
            _soundConfig = null;
            _owner = null;
        }

        internal async UniTaskVoid Play(SoundType soundType, bool randomPitch, Vector3 position, Transform followTarget, bool isMusic, CancellationToken ct)
        {
            if (soundType == SoundType.Unknown)
            {
                Debug.LogWarning("[AudioService] Unknown sound type");
                return;
            }

            var soundSetup = _soundConfig?.GetSetup(soundType);
            if (soundSetup == null)
            {
                Debug.LogWarning($"[AudioService] Sound setup not found for {soundType}");
                return;
            }

            await Play(soundSetup, randomPitch, position, followTarget, isMusic, ct, 1f);
        }

        internal async UniTask Play(SoundSetup soundSetup, bool randomPitch, Vector3 position, Transform followTarget,
            bool isMusic, CancellationToken ct, float volumeScale)
        {
            var soundType = soundSetup.Id;
            if (soundSetup.Clips == null || soundSetup.Clips.Count == 0)
            {
                Debug.LogWarning($"[AudioService] Sound {soundType} has no clips");
                return;
            }

            var groupSetup = Sources.GetSetup(soundSetup.MixerGroup);
            if (groupSetup == null)
            {
                Debug.LogWarning($"[AudioService] Mixer group not found for {soundSetup.MixerGroup}");
                return;
            }

            AudioSourceWrapper wrapper = null;
            AudioSource source;
            bool useGlobalSource = soundSetup.PlaybackScope == SoundPlaybackScope.Global || isMusic;

            if (useGlobalSource)
            {
                wrapper = Sources.RentGlobal(soundSetup.MixerGroup, isMusic);
                if (wrapper == null) return;

                source = wrapper.Source;
            }
            else
            {
                source = Sources.CreateLocalSource(groupSetup, position, followTarget);
                if (source == null) return;
            }

            var request = wrapper?.Request;
            var followsTarget = followTarget != null;
            bool IsCurrent() => wrapper != null ? wrapper.Request == request : Sources.OwnsLocalSource(source);
            var started = false;
            try
            {
                source.pitch = randomPitch ? UnityEngine.Random.Range(0.95f, 1.1f) : 1f;
                if (!AudioClipAssets.TryGetWeightedClip(soundSetup.Clips, out var clipEntry) || ct.IsCancellationRequested)
                    return;

                ConfigureSource(source, soundSetup);
                var clip = await _clips.LoadAsync(clipEntry);
                if (!IsCurrent() || ct.IsCancellationRequested || source == null ||
                    (!useGlobalSource && followsTarget && (!followTarget || !followTarget.gameObject.activeInHierarchy))) return;

                if (clip == null)
                {
                    Debug.LogWarning($"[AudioService] Clip missing for {soundType}");
                    return;
                }

                var playPosition = followTarget != null ? followTarget.position : position;
                PlayClip(clip, source, soundSetup.Volume * volumeScale, playPosition, groupSetup.Loop);
                if (wrapper != null) wrapper.IsPending = false;
                if (!useGlobalSource && !groupSetup.Loop)
                    _owner.StartCoroutine(Sources.ReleaseWhenDone(source));
                started = true;
            }
            finally
            {
                if (!started && IsCurrent())
                {
                    if (wrapper != null) wrapper.Stop();
                    else Sources.CleanupLocalSource(source);
                }
            }
        }

        private static void ConfigureSource(AudioSource source, SoundSetup setup)
        {
            source.minDistance = Mathf.Max(0.01f, setup.MinDistance);
            source.maxDistance = Mathf.Max(source.minDistance, setup.MaxDistance);

            if (setup.OverrideSpatialSettings)
            {
                source.spatialBlend = Mathf.Clamp01(setup.SpatialBlend);
                source.dopplerLevel = Mathf.Clamp(setup.DopplerLevel, 0f, 5f);
                source.spread = Mathf.Clamp(setup.Spread, 0f, 360f);
                source.rolloffMode = setup.RolloffMode;
            }
            else
            {
                source.spatialBlend = setup.PlaybackScope == SoundPlaybackScope.Local ? 1f : 0f;
                source.dopplerLevel = 1f;
                source.spread = 0f;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
            }

            var reverbFilter = source.GetComponent<AudioReverbFilter>();
            if (setup.ReverbLevel > 0f)
            {
                if (reverbFilter == null)
                    reverbFilter = source.gameObject.AddComponent<AudioReverbFilter>();

                reverbFilter.enabled = true;
                reverbFilter.reverbLevel = Mathf.Lerp(-10000f, 0f, setup.ReverbLevel);
            }
            else if (reverbFilter != null)
            {
                reverbFilter.enabled = false;
            }
        }

        private static void PlayClip(AudioClip clip, AudioSource source, float volume, Vector3 position, bool loop)
        {
            if (loop)
            {
                source.loop = true;
                source.clip = clip;
                source.volume = volume;
                source.Play();
            }
            else
            {
                source.transform.position = position;
                source.PlayOneShot(clip, volume);
            }
        }
    }
}
