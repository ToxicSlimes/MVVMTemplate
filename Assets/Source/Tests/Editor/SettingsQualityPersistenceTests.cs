using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Abstractions.Services;
using Core.Domain.Enums;
using Core.Domain.Models;
using Core.Infrastructure.Services.Data;
using Core.Presentation.MVVM.Models.Settings;
using NUnit.Framework;
using Services;
using UnityEngine;

namespace Core.Tests
{
    public sealed class SettingsQualityPersistenceTests
    {
        [Test]
        public void StaleSavedQualityDoesNotApplyAnotherLevelOrBlockOtherSettings()
        {
            var prefs = new MemoryPrefs();
            using var service = new SettingsService(prefs, Array.Empty<ISettingsParticipant>());
            using var model = new SettingsModel();
            var quality = QualitySettings.GetQualityLevel();
            var vsync = QualitySettings.vSyncCount;
            var fullscreen = Screen.fullScreen;
            var fps = UnityEngine.Application.targetFrameRate;
            try
            {
                service.Load(model);
                model.Video.Quality = (QualityPreset)int.MaxValue;
                model.Video.ResolutionIndex = -1;
                model.Video.IsFullscreen = fullscreen;
                model.Video.TargetFps = (TargetFpsOption)fps;
                model.Video.IsVSync = vsync == 0;
                service.Apply(model);

                Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(quality));
                Assert.That(QualitySettings.vSyncCount, Is.EqualTo(vsync == 0 ? 1 : 0));
                var writes = prefs.Writes;
                using var reloaded = new SettingsModel();
                service.Load(reloaded);
                Assert.That((int)reloaded.Video.Quality, Is.EqualTo(int.MaxValue));
                Assert.That(prefs.Writes, Is.EqualTo(writes));
            }
            finally
            {
                if (QualitySettings.GetQualityLevel() != quality)
                    QualitySettings.SetQualityLevel(quality);
                QualitySettings.vSyncCount = vsync;
                Screen.fullScreen = fullscreen;
                UnityEngine.Application.targetFrameRate = fps;
            }
        }

        [TestCase("legacy")]
        [TestCase("removed")]
        [TestCase("reordered")]
        [TestCase("missing")]
        public void QualityIdentitySurvivesResetCancelFailedSaveAndColdReload(string scenario)
        {
            const string key = "Settings.Video";
            var original = QualitySettings.GetQualityLevel();
            var vsync = QualitySettings.vSyncCount;
            var fullscreen = Screen.fullScreen;
            var fps = UnityEngine.Application.targetFrameRate;
            var names = QualitySettings.names;
            Assert.That(names.Length, Is.GreaterThan(1));
            var target = (original + 1) % names.Length;
            var reordered = scenario == "reordered";
            var saved = new VideoSettingsData
            {
                Quality = (QualityPreset)(reordered ? original : target),
                QualityName = reordered ? names[target] : scenario == "removed" ? names[target] + " " : null,
                ResolutionIndex = -1
            };
            var prefs = new MemoryPrefs();
            if (scenario == "legacy")
                prefs.Seed(key, "{\"Quality\":" + target + ",\"ResolutionIndex\":-1}");
            else if (scenario != "missing")
                prefs.Seed(key, JsonUtility.ToJson(saved));
            var raw = prefs.Load<VideoSettingsData>(key);

            int targetVsync;
            try
            {
                QualitySettings.SetQualityLevel(target);
                targetVsync = QualitySettings.vSyncCount;
            }
            finally
            {
                QualitySettings.SetQualityLevel(original);
            }

            try
            {
                using var service = new SettingsService(prefs, Array.Empty<ISettingsParticipant>());
                using var model = new SettingsModel();
                service.Load(model);
                Assert.That((int)model.Video.Quality, Is.EqualTo(reordered ? target : -1));
                if (!reordered)
                {
                    model.Video.Quality = (QualityPreset)target;
                    model.ResetToDefaults();
                    Assert.That((int)model.Video.Quality, Is.EqualTo(-1));
                    model.Video.Quality = (QualityPreset)target;
                    prefs.FailNextFlush = true;
                    Assert.Throws<InvalidOperationException>(() => service.Apply(model));
                    Assert.That((int)model.Video.Quality, Is.EqualTo(target));
                    Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(original));
                    Assert.That(prefs.Load<VideoSettingsData>(key)?.QualityName, Is.EqualTo(raw?.QualityName));
                    Assert.That(prefs.Load<VideoSettingsData>(key)?.Quality, Is.EqualTo(raw?.Quality));
                    service.DiscardDrafts(model);
                    Assert.That((int)model.Video.Quality, Is.EqualTo(-1));
                }

                model.Video.ResolutionIndex = -1;
                model.Video.IsFullscreen = fullscreen;
                model.Video.TargetFps = (TargetFpsOption)fps;
                model.Video.IsVSync = vsync == 0;
                service.Apply(model);
                Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(reordered ? target : original));
                Assert.That(QualitySettings.vSyncCount, Is.EqualTo(vsync == 0 ? 1 : 0));
                if (!reordered && raw != null)
                {
                    var persisted = prefs.Load<VideoSettingsData>(key);
                    Assert.That(persisted.QualityName ?? "", Is.EqualTo(raw.QualityName ?? ""));
                    Assert.That(persisted.Quality, Is.EqualTo(raw.Quality));
                }

                using var coldService = new SettingsService(prefs, Array.Empty<ISettingsParticipant>());
                using var reloaded = new SettingsModel();
                coldService.Load(reloaded);
                Assert.That((int)reloaded.Video.Quality, Is.EqualTo(reordered ? target : -1));
                reloaded.Video.Quality = (QualityPreset)target;
                coldService.Apply(reloaded);
                Assert.That(prefs.Load<VideoSettingsData>(key).QualityName, Is.EqualTo(names[target]));
                Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(target));

                using var savedService = new SettingsService(prefs, Array.Empty<ISettingsParticipant>());
                using var savedModel = new SettingsModel();
                savedService.Load(savedModel);
                Assert.That((int)savedModel.Video.Quality, Is.EqualTo(target));
            }
            finally
            {
                try
                {
                    if (QualitySettings.GetQualityLevel() != target)
                        QualitySettings.SetQualityLevel(target);
                    QualitySettings.vSyncCount = targetVsync;
                }
                finally
                {
                    QualitySettings.SetQualityLevel(original);
                    QualitySettings.vSyncCount = vsync;
                    Screen.fullScreen = fullscreen;
                    UnityEngine.Application.targetFrameRate = fps;
                }
            }
        }

        [TestCase("Profile", 1)]
        [TestCase("Fifth", 4)]
        [TestCase("Duplicate", -1)]
        [TestCase("profile", -1)]
        [TestCase("", -1)]
        public void QualityResolverRequiresOneExactNonemptyMatch(string name, int expected)
        {
            var resolver = typeof(SettingsService).Assembly.GetType("Core.Infrastructure.Services.Data.SettingsSnapshot")
                .GetMethod("ResolveQuality", BindingFlags.Static | BindingFlags.NonPublic);
            var catalog = new[] { "Duplicate", "Profile", "Duplicate", "", "Fifth" };
            Assert.That(resolver.Invoke(null, new object[] { name, catalog }), Is.EqualTo(expected));
        }

        private sealed class MemoryPrefs : PrefsService
        {
            private readonly Dictionary<string, string> _values = new();
            internal int Writes;
            internal bool FailNextFlush;

            internal void Seed(string key, string json) => _values[key] = json;

            protected override string ReadValue(string key) => _values.TryGetValue(key, out var value) ? value : null;
            protected override void WriteSettingsValue(string key, string value)
            {
                Writes++;
                _values[key] = value;
            }

            protected override void DeleteSettingsValue(string key) => _values.Remove(key);

            protected override void FlushSettings()
            {
                if (!FailNextFlush) return;
                FailNextFlush = false;
                throw new InvalidOperationException("Save failed");
            }
        }
    }
}
