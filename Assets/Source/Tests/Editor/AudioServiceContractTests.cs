using System.Collections.Generic;
using Core.Abstractions.Services;
using Core.Domain.Enums;
using Core.Domain.Models;
using Core.Infrastructure.Services.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Core.Tests
{
    public sealed class AudioServiceContractTests
    {
        [Test]
        public void VolumePreviewNotifiesWithoutSavingAndMuteSavesBeforeNotifying()
        {
            var go = new GameObject(nameof(AudioServiceContractTests));
            try
            {
                var audio = go.AddComponent<AudioService>();
                var prefs = new MemoryPrefs();
                prefs.Save("AudioSettings", new AudioSettingsData { MusicVolume = 0.25f });
                audio.Initialize(prefs, null, null, null, null);
                Assert.That(audio.MusicVolume, Is.EqualTo(0.25f));

                var volumeNotifications = new List<float>();
                audio.MusicVolumeChanged += value =>
                {
                    Assert.That(prefs.Load<AudioSettingsData>("AudioSettings").MusicVolume, Is.EqualTo(0.25f));
                    volumeNotifications.Add(value);
                };
                audio.SetMusicVolume(2f, save: false);
                Assert.That(volumeNotifications, Is.EqualTo(new[] { 1f }));

                var muteNotifications = new List<bool>();
                audio.MusicMutedChanged += muted =>
                {
                    var saved = prefs.Load<AudioSettingsData>("AudioSettings");
                    Assert.That(saved.IsMusicMuted, Is.EqualTo(muted));
                    Assert.That(saved.MusicVolume, Is.EqualTo(1f));
                    muteNotifications.Add(muted);
                };
                audio.MuteMusic(true);
                Assert.That(muteNotifications, Is.EqualTo(new[] { true }));
                audio.LoadSettings();
                Assert.That(audio.MusicVolume, Is.EqualTo(1f));
                Assert.That(audio.IsMusicMuted, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MusicFlagTracksRequestUntilStopped(bool stopAll)
        {
            var go = new GameObject(nameof(AudioServiceContractTests));
            try
            {
                var audio = go.AddComponent<AudioService>();
                Assert.That(audio.IsMusicPlaying, Is.False);
                LogAssert.Expect(LogType.Warning, "[AudioService] Unknown sound type");
                audio.PlayMusic(SoundType.Unknown);
                Assert.That(audio.IsMusicPlaying, Is.True);
                if (stopAll)
                    audio.StopAll();
                else
                    audio.StopMusic();
                Assert.That(audio.IsMusicPlaying, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private sealed class MemoryPrefs : IPrefsService
        {
            private readonly Dictionary<string, string> _values = new();

            public void Save<T>(string key, T data) => _values[key] = JsonUtility.ToJson(data);
            public T Load<T>(string key) => _values.TryGetValue(key, out var value) ? JsonUtility.FromJson<T>(value) : default;
            public bool HasKey(string key) => _values.ContainsKey(key);
            public void Delete(string key) => _values.Remove(key);
        }
    }
}
