using System;
using System.Collections.Generic;
using Core.Abstractions.Services;
using Core.Infrastructure.Services.Audio;
using Core.Infrastructure.Services.Data;
using Core.Presentation.MVVM.Models.Settings;
using NUnit.Framework;
using Services;
using UnityEngine;

namespace Core.Tests
{
    public sealed class SettingsPersistenceTests
    {
        [Test]
        public void PendingAudioSharesTheSettingsBatchAndDiscardRestoresCommittedAudio()
        {
            var go = new GameObject(nameof(PendingAudioSharesTheSettingsBatchAndDiscardRestoresCommittedAudio));
            try
            {
                var audio = go.AddComponent<AudioService>();
                audio.ResetToDefaults();
                audio.SetMusicVolume(0.35f);
                audio.MuteSfx(true);
                var prefs = new MemoryPrefs { FlushFailures = 1 };
                const string oldAudio = "{\"MusicVolume\":0.35,\"IsSfxMuted\":true}";
                prefs.Values["AudioSettings"] = oldAudio;
                var participant = new Participant();
                using var service = new SettingsService(prefs, new[] { participant }, audio);
                using var model = new SettingsModel();
                service.Load(model);
                Assert.That(model.Audio.MusicVolume, Is.EqualTo(0.35f));
                Assert.That(model.Audio.IsMuteSfx, Is.True);

                service.ResetDrafts();
                Assert.That(participant.ResetCount, Is.EqualTo(1));
                Assert.That(participant.DiscardCount, Is.Zero);
                model.Audio.MusicVolume = 0.52f;
                model.Audio.IsMuteMusic = true;
                Assert.That(prefs.Writes, Is.Zero);
                Assert.That(prefs.Flushes, Is.Zero);
                Assert.That(audio.MusicVolume, Is.EqualTo(0.35f));
                Assert.That(audio.IsMusicMuted, Is.False);

                Assert.Throws<InvalidOperationException>(() => service.Apply(model));
                Assert.That(prefs.FirstFlush, Has.Count.EqualTo(6));
                var payload = JsonUtility.FromJson<AudioPayload>(prefs.FirstFlush["AudioSettings"]);
                Assert.That(payload.MusicVolume, Is.EqualTo(0.52f));
                Assert.That(payload.IsMusicMuted, Is.True);
                Assert.That(prefs.FirstFlush.ContainsKey("Settings.WorldGlyphs"), Is.True);
                Assert.That(prefs.Values.ContainsKey("Settings.WorldGlyphs"), Is.False);
                Assert.That(prefs.Values["AudioSettings"], Is.EqualTo(oldAudio));
                Assert.That(participant.Applied, Is.False);
                Assert.That(model.Audio.MusicVolume, Is.EqualTo(0.52f));

                var flushes = prefs.Flushes;
                var writes = prefs.Writes;
                service.DiscardDrafts(model);
                Assert.That(participant.DiscardCount, Is.EqualTo(1));
                Assert.That(model.Audio.MusicVolume, Is.EqualTo(0.35f));
                Assert.That(model.Audio.IsMuteSfx, Is.True);
                Assert.That(model.Audio.IsMuteMusic, Is.False);
                Assert.That(prefs.Flushes, Is.EqualTo(flushes));
                Assert.That(prefs.Writes, Is.EqualTo(writes));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void LateParticipantStagingFailureLeavesTheStoreUntouched()
        {
            var prefs = new MemoryPrefs();
            prefs.Values["Settings.Video"] = "old";
            var participant = new Participant { FailStaging = true };
            var service = new SettingsService(prefs, new[] { participant });

            Assert.Throws<InvalidOperationException>(() => service.Apply(new SettingsModel()));
            Assert.That(prefs.Values, Has.Count.EqualTo(1));
            Assert.That(prefs.Values["Settings.Video"], Is.EqualTo("old"));
            Assert.That(prefs.Writes, Is.Zero);
            Assert.That(prefs.Flushes, Is.Zero);
            Assert.That(participant.Applied, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LateWriteOrFlushFailureRestoresExistingAndAbsentSettings(bool failFlush)
        {
            var prefs = new MemoryPrefs { FailWrite = !failFlush, FlushFailures = failFlush ? 1 : 0 };
            prefs.Values["Settings.Video"] = string.Empty;
            prefs.Values["Settings.WorldGlyphs"] = "old glyphs";
            var participant = new Participant();
            var service = new SettingsService(prefs, new[] { participant });

            Assert.Throws<InvalidOperationException>(() => service.Apply(new SettingsModel()));

            Assert.That(prefs.Values, Has.Count.EqualTo(2));
            Assert.That(prefs.Values["Settings.Video"], Is.Empty);
            Assert.That(prefs.Values["Settings.WorldGlyphs"], Is.EqualTo("old glyphs"));
            Assert.That(prefs.WritesAtFailure, Is.EqualTo(5));
            Assert.That(prefs.Flushes, Is.EqualTo(failFlush ? 2 : 0));
            if (failFlush)
                Assert.That(prefs.Flushed, Is.EqualTo(prefs.Values));
            Assert.That(participant.Applied, Is.False);
        }

        [Test]
        public void RollbackFlushFailureReportsBothErrors()
        {
            var prefs = new MemoryPrefs { FlushFailures = 2 };
            var service = new SettingsService(prefs, Array.Empty<ISettingsParticipant>());

            var error = Assert.Throws<AggregateException>(() => service.Apply(new SettingsModel()));

            Assert.That(error.InnerExceptions, Has.Count.EqualTo(2));
            Assert.That(error.InnerExceptions[0].Message, Is.EqualTo("flush 1"));
            Assert.That(error.InnerExceptions[1].Message, Is.EqualTo("flush 2"));
            Assert.That(prefs.Values, Is.Empty);
        }

        [Test]
        public void RollbackWriteFailureDoesNotSkipOtherRestores()
        {
            var prefs = new MemoryPrefs { FailWrite = true, FailDelete = true };
            prefs.Values["Settings.Video"] = "old video";
            var service = new SettingsService(prefs, new[] { new Participant() });

            var error = Assert.Throws<AggregateException>(() => service.Apply(new SettingsModel()));

            Assert.That(error.InnerExceptions, Has.Count.EqualTo(2));
            Assert.That(error.InnerExceptions[0].Message, Is.EqualTo("late write after mutation"));
            Assert.That(error.InnerExceptions[1].Message, Is.EqualTo("rollback delete"));
            Assert.That(prefs.Values, Has.Count.EqualTo(2));
            Assert.That(prefs.Values["Settings.Video"], Is.EqualTo("old video"));
            Assert.That(prefs.Values.ContainsKey("Settings.WorldGlyphs"), Is.True);
            Assert.That(prefs.Flushes, Is.Zero);
        }

        [Test]
        public void SuccessfulBatchFlushesOnceWithAllValuesPresent()
        {
            var prefs = new MemoryPrefs();
            prefs.SaveSettings(batch =>
            {
                batch.Stage("Settings.Video", new Data { Density = 1 });
                batch.Stage("Settings.WorldGlyphs", new Data { Density = 2 });
                Assert.That(prefs.Values, Is.Empty);
            });

            Assert.That(prefs.Flushes, Is.EqualTo(1));
            Assert.That(prefs.Flushed, Has.Count.EqualTo(2));
            Assert.That(prefs.Flushed["Settings.WorldGlyphs"], Is.EqualTo("{\"Density\":2}"));
        }

        [Test]
        public void DiscardRestoresStartupDefaultsWithoutReadingAnEmptyProfileAgain()
        {
            var prefs = new MemoryPrefs();
            var service = new SettingsService(prefs, Array.Empty<ISettingsParticipant>());
            var model = new SettingsModel();
            service.Load(model);
            var initialReads = prefs.Reads;
            model.Video.ResolutionIndex = 99;
            model.Display.Brightness = 0.9f;
            model.Controls.InvertYAxis = true;
            model.Game.ShowTutorials = false;

            service.DiscardDrafts(model);

            Assert.That(model.Video.ResolutionIndex, Is.Zero);
            Assert.That(model.Display.Brightness, Is.EqualTo(0.5f));
            Assert.That(model.Controls.InvertYAxis, Is.False);
            Assert.That(model.Game.ShowTutorials, Is.True);
            Assert.That(prefs.Reads, Is.EqualTo(initialReads));
            Assert.That(prefs.Values, Is.Empty);
        }

        [Serializable]
        private struct AudioPayload
        {
            public float MusicVolume;
            public bool IsMusicMuted;
        }

        [Serializable]
        private struct Data
        {
            public int Density;
        }

        private sealed class Participant : ISettingsParticipant
        {
            public bool Applied;
            public bool FailStaging;
            public int ResetCount;
            public int DiscardCount;

            public void StageDraft(ISettingsWriter batch)
            {
                batch.Stage("Settings.WorldGlyphs", new Data { Density = 2 });
                if (FailStaging)
                    throw new InvalidOperationException("late staging");
            }

            public void ApplyDraft() => Applied = true;
            public void ResetDraft() => ResetCount++;
            public void DiscardDraft() => DiscardCount++;
        }

        private sealed class MemoryPrefs : PrefsService
        {
            public readonly Dictionary<string, string> Values = new();
            public Dictionary<string, string> Flushed;
            public Dictionary<string, string> FirstFlush;
            public int Writes;
            public int WritesAtFailure;
            public int Reads;
            public int Flushes;
            public int FlushFailures;
            public bool FailWrite;
            public bool FailDelete;

            protected override string ReadValue(string key)
            {
                Reads++;
                return Values.TryGetValue(key, out var value) ? value : null;
            }

            protected override void WriteSettingsValue(string key, string value)
            {
                Values[key] = value;
                Writes++;
                if (key == "Settings.WorldGlyphs" && FailWrite)
                {
                    FailWrite = false;
                    WritesAtFailure = Writes;
                    throw new InvalidOperationException("late write after mutation");
                }
            }

            protected override void DeleteSettingsValue(string key)
            {
                if (key == "Settings.WorldGlyphs" && FailDelete)
                    throw new InvalidOperationException("rollback delete");
                Values.Remove(key);
            }

            protected override void FlushSettings()
            {
                Flushes++;
                Flushed = new Dictionary<string, string>(Values);
                FirstFlush ??= Flushed;
                if (Flushes <= FlushFailures)
                {
                    WritesAtFailure = Writes;
                    throw new InvalidOperationException($"flush {Flushes}");
                }
            }
        }
    }
}
