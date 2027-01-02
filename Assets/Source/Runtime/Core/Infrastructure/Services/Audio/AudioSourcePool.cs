using System.Collections;
using System.Collections.Generic;
using Core.Domain.Audio;
using Core.Domain.Enums;
using Core.Infrastructure.Configs.Audio;
using Core.Infrastructure.Extensions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Infrastructure.Services.Audio
{
    internal sealed class AudioSourcePool
    {
        private AudioMixerGroupConfig _mixerGroupConfig;
        private GameObject _audioSourcePrefab;
        private readonly Dictionary<AudioMixerGroupType, AudioMixerGroupWrapper> _mixerGroups = new();
        private readonly HashSet<AudioSource> _localSources = new();
        private Transform _container;

        internal void Initialize(Transform owner, AudioMixerGroupConfig mixerGroupConfig, GameObject audioSourcePrefab)
        {
            _mixerGroupConfig = mixerGroupConfig;
            _audioSourcePrefab = audioSourcePrefab;
            var containerGo = new GameObject("AudioSourcesContainer");
            containerGo.transform.SetParent(owner);
            _container = containerGo.transform;
            CreateMixerGroupWrappers();
        }

        internal AudioMixerGroupSetup GetSetup(AudioMixerGroupType group) => _mixerGroupConfig?.GetSetup(group);

        internal AudioSourceWrapper RentGlobal(AudioMixerGroupType group, bool isMusic)
        {
            if (!_mixerGroups.TryGetValue(group, out var wrapper))
                return null;

            var source = isMusic ? wrapper.GetForMusic() : wrapper.GetAvailable();
            if (source?.Source == null)
                return null;
            source.Reserve(isMusic);
            return source;
        }

        internal void Tick(float deltaTime)
        {
            foreach (var wrapper in _mixerGroups.Values)
                wrapper.Tick(deltaTime);
            _localSources.RemoveWhere(source => source == null);
        }

        internal void StopMusic()
        {
            foreach (var (group, wrapper) in _mixerGroups)
            {
                if (group == AudioMixerGroupType.Music) wrapper.StopAll();
                else wrapper.StopMusic();
            }
        }

        internal void StopAll()
        {
            foreach (var wrapper in _mixerGroups.Values)
                wrapper.StopAll();
            StopLocalSources();
        }

        internal void Clear()
        {
            StopAll();
            _mixerGroups.Clear();
            if (_container != null) _container.gameObject.SafeDestroy();
            _container = null;
            _mixerGroupConfig = null;
            _audioSourcePrefab = null;
        }

        private void CreateMixerGroupWrappers()
        {
            if (_mixerGroupConfig == null) return;

            foreach (var setup in _mixerGroupConfig.MixerGroupSetups)
            {
                var groupGo = new GameObject($"{setup.Id}Group");
                groupGo.transform.SetParent(_container);

                var wrapper = new AudioMixerGroupWrapper(setup.MixerGroup, setup.Cooldown);
                _mixerGroups[setup.Id] = wrapper;

                for (var i = 0; i < setup.PoolSize; i++)
                {
                    var sourceGo = Object.Instantiate(_audioSourcePrefab, groupGo.transform);
                    sourceGo.name = $"{setup.Id}Source_{i}";

                    var source = sourceGo.GetComponent<AudioSource>();
                    source.outputAudioMixerGroup = setup.MixerGroup;

                    wrapper.Add(new AudioSourceWrapper(source));
                }
            }
        }

        internal AudioSource CreateLocalSource(AudioMixerGroupSetup groupSetup, Vector3 position, Transform followTarget)
        {
            if (_audioSourcePrefab == null || groupSetup == null)
                return null;

            var parent = followTarget != null ? followTarget : _container;
            var instance = Object.Instantiate(_audioSourcePrefab, parent);

            if (followTarget != null)
                instance.transform.localPosition = Vector3.zero;
            else
                instance.transform.position = position;

            var source = instance.GetComponent<AudioSource>();
            source.outputAudioMixerGroup = groupSetup.MixerGroup;
            source.spatialBlend = 1f;
            source.loop = false;

            _localSources.Add(source);
            return source;
        }

        internal bool OwnsLocalSource(AudioSource source) => _localSources.Contains(source);

        internal void CleanupLocalSource(AudioSource source)
        {
            if (_localSources.Remove(source)) DestroyLocalSource(source);
        }

        internal IEnumerator ReleaseWhenDone(AudioSource source)
        {
            while (source != null && source.isPlaying)
                yield return null;

            CleanupLocalSource(source);
        }

        internal void StopLocal(Transform followTarget)
        {
            if (!followTarget || _localSources.Count == 0) return;
            _localSources.RemoveWhere(source =>
            {
                if (!source || source.transform.parent != followTarget) return false;
                DestroyLocalSource(source);
                return true;
            });
        }

        private void StopLocalSources()
        {
            foreach (var source in _localSources)
                DestroyLocalSource(source);
            _localSources.Clear();
        }

        private static void DestroyLocalSource(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            source.clip = null;
            source.gameObject.SafeDestroy();
        }
    }
}
