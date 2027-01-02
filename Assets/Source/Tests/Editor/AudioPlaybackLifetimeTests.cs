using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core.Domain.Audio;
using Core.Domain.Enums;
using Core.Infrastructure.Configs.Audio;
using Core.Infrastructure.Services.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.TestTools;

namespace Core.Tests
{
    public sealed class AudioPlaybackLifetimeTests
    {
        private GameObject _owner, _prefab;
        private AudioService _audio;
        private AudioClip _delayed, _replacement;
        private AssetReferenceT<AudioClip> _reference;
        private ResourceLocationMap _locator;
        private DelayedProvider _provider;
        private SoundConfig _sounds;
        private AudioMixerGroupConfig _groups;
        private AudioSource _channel;

        [SetUp]
        public void SetUp()
        {
            Addressables.InitializeAsync().WaitForCompletion();
            var key = System.Guid.NewGuid().ToString("N");
            _provider = new DelayedProvider();
            _provider.Initialize(key, null);
            Addressables.ResourceManager.ResourceProviders.Add(_provider);
            _locator = new ResourceLocationMap(key);
            _locator.Add(key, new ResourceLocationBase(key, key, _provider.ProviderId, typeof(AudioClip)));
            Addressables.AddResourceLocator(_locator);
            _reference = new AssetReferenceT<AudioClip>(key);
            _delayed = AudioClip.Create("Delayed", 44100, 1, 44100, false);
            _replacement = AudioClip.Create("Replacement", 44100, 1, 44100, false);
            _owner = new GameObject(nameof(AudioPlaybackLifetimeTests));
            _prefab = new GameObject("Source", typeof(AudioSource));
            _prefab.GetComponent<AudioSource>().playOnAwake = false;
            _sounds = ScriptableObject.CreateInstance<SoundConfig>();
            _groups = ScriptableObject.CreateInstance<AudioMixerGroupConfig>();
            var sounds = (List<SoundSetup>)_sounds.SoundSetups;
            sounds.Add(new SoundSetup { Id = SoundType.Music_MainMenu, MixerGroup = AudioMixerGroupType.Music,
                Clips = { new AudioClipEntry { ClipReference = _reference, Weight = 1 } } });
            sounds.Add(new SoundSetup { Id = SoundType.Music_Battle, MixerGroup = AudioMixerGroupType.Music,
                Clips = { new AudioClipEntry(_replacement) } });
            ((List<AudioMixerGroupSetup>)_groups.MixerGroupSetups).Add(new AudioMixerGroupSetup
                { Id = AudioMixerGroupType.Music, Loop = true, PoolSize = 1 });
            _audio = _owner.AddComponent<AudioService>();
            _audio.Initialize(null, null, _sounds, _groups, _prefab);
            _channel = _owner.GetComponentInChildren<AudioSource>();
        }

        [TearDown]
        public void TearDown()
        {
            DestroyOwnerInEditMode();
            if (_provider.Pending.HasValue) _provider.Complete(_delayed);
            if (_reference.IsValid()) _reference.ReleaseAsset();
            Addressables.RemoveResourceLocator(_locator);
            Addressables.ResourceManager.ResourceProviders.Remove(_provider);
            Object.DestroyImmediate(_prefab);
            Object.DestroyImmediate(_sounds);
            Object.DestroyImmediate(_groups);
            Object.DestroyImmediate(_delayed);
            Object.DestroyImmediate(_replacement);
        }

        private void DestroyOwnerInEditMode()
        {
            if (_owner == null) return;
            typeof(AudioService).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_audio, null);
            Object.DestroyImmediate(_owner);
        }

        [UnityTest]
        public IEnumerator LocalGainAndPendingStopAreIsolatedAcrossWearers()
        {
            var first = new GameObject("First");
            var second = new GameObject("Second");
            try
            {
                var setup = _sounds.SoundSetups[0];
                setup.PlaybackScope = SoundPlaybackScope.Local;
                setup.Volume = .4f;
                Core.Abstractions.Services.IAudioService service = _audio;
                service.PlayLocal(setup, first.transform, 0f);
                Assert.That(first.transform.childCount, Is.Zero);
                service.PlayLocal(setup, first.transform, 1f);
                service.PlayLocal(setup, second.transform, .25f);
                Assert.That(first.transform.childCount, Is.EqualTo(1));
                service.StopLocal(first.transform);
                first.SetActive(false);
                first.SetActive(true);
                yield return CompleteLoad();
                Assert.That(first.transform.childCount, Is.Zero);
                var source = second.GetComponentInChildren<AudioSource>();
                Assert.That(source.clip, Is.SameAs(_delayed));
                Assert.That(source.volume, Is.EqualTo(.1f).Within(.0001f));
                Assert.That(setup.Volume, Is.EqualTo(.4f));
                service.StopLocal(second.transform);
                Assert.That(second.transform.childCount, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [UnityTest]
        public IEnumerator PendingChannelStaysReservedAcrossTick()
        {
            _audio.Play(SoundType.Music_MainMenu);
            typeof(AudioService).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_audio, null);
            _audio.Play(SoundType.Music_Battle);
            var whileLoading = _channel.clip;
            yield return CompleteLoad();
            Assert.That(whileLoading, Is.Null);
            Assert.That(_channel.clip, Is.SameAs(_delayed));
        }

        [UnityTest]
        public IEnumerator LateLoadCannotRestartStoppedMusic()
        {
            _audio.PlayMusic(SoundType.Music_MainMenu);
            _audio.StopMusic();
            yield return CompleteLoad();
            Assert.That(_channel.clip, Is.Null);
            Assert.That(_audio.IsMusicPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator StopAllThenReuseKeepsNewClip()
        {
            _audio.PlayMusic(SoundType.Music_MainMenu);
            _audio.StopAll();
            _audio.PlayMusic(SoundType.Music_Battle);
            Assert.That(_channel.clip, Is.SameAs(_replacement));
            yield return CompleteLoad();
            Assert.That(_channel.clip, Is.SameAs(_replacement));
        }

        [UnityTest]
        public IEnumerator LateFailureCannotStopReplacementAndAllowsRetry()
        {
            _audio.PlayMusic(SoundType.Music_MainMenu);
            _audio.PlayMusic(SoundType.Music_Battle);
            Assert.That(_channel.clip, Is.SameAs(_replacement));
            var failure = new System.InvalidOperationException("Delayed clip failed");
            var previous = ResourceManager.ExceptionHandler;
            var observed = 0;
            try
            {
                ResourceManager.ExceptionHandler = (_, error) =>
                {
                    if (error != failure) throw error;
                    observed++;
                };
                _provider.Complete(null, failure);
                yield return null;
                yield return null;
            }
            finally { ResourceManager.ExceptionHandler = previous; }
            Assert.That(observed, Is.EqualTo(1));
            Assert.That(_channel.clip, Is.SameAs(_replacement));
            _audio.PlayMusic(SoundType.Music_MainMenu);
            yield return CompleteLoad();
            Assert.That(_channel.clip, Is.SameAs(_delayed));
        }

        [UnityTest]
        public IEnumerator DestroyedFollowTargetDoesNotResumeLocalPlayback()
        {
            _sounds.SoundSetups[0].PlaybackScope = SoundPlaybackScope.Local;
            var target = new GameObject("Follow");
            try
            {
                _audio.Play(SoundType.Music_MainMenu, followTarget: target.transform);
                Assert.That(target.GetComponentInChildren<AudioSource>(), Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(target);
            }
            yield return CompleteLoad();
            _audio.StopAll();
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator ExternalReloadSharesTheOperationNotTheOwnership()
        {
            var original = _reference.LoadAssetAsync();
            yield return CompleteLoad();
            _audio.PlayMusic(SoundType.Music_MainMenu);
            yield return null;
            Assert.That(_channel.clip, Is.SameAs(_delayed));
            _reference.ReleaseAsset();
            Assert.That(original.IsValid(), Is.True);
            var external = _reference.LoadAssetAsync();
            Assert.That(external, Is.EqualTo(original));
            DestroyOwnerInEditMode();
            yield return null;
            Assert.That(_reference.IsValid(), Is.True);
            Assert.That(external.Result, Is.SameAs(_delayed));
            _reference.ReleaseAsset();
            Assert.That(external.IsValid(), Is.False);
            Assert.That(_provider.Releases, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ServiceOwnedClipReleasedOnReinitialize()
        {
            _audio.PlayMusic(SoundType.Music_MainMenu);
            yield return CompleteLoad();
            Assert.That(_channel.clip, Is.SameAs(_delayed));
            _audio.Initialize(null, null, null, null, null);
            yield return null;
            Assert.That(_provider.Releases, Is.EqualTo(1));
            Assert.That(_reference.IsValid(), Is.False);
            Assert.That(_owner.GetComponentsInChildren<AudioSource>(), Is.Empty);
        }

        private IEnumerator CompleteLoad()
        {
            Assert.That(_provider.Pending.HasValue, Is.True);
            _provider.Complete(_delayed);
            yield return null;
            yield return null;
        }

        private sealed class DelayedProvider : ResourceProviderBase
        {
            internal ProvideHandle? Pending;
            internal int Releases;
            public override void Provide(ProvideHandle handle) => Pending = handle;
            public override void Release(IResourceLocation location, object asset) => Releases++;

            internal void Complete(AudioClip clip, System.Exception failure = null)
            {
                var handle = Pending.Value;
                Pending = null;
                handle.Complete(clip, failure == null, failure);
            }
        }
    }
}
