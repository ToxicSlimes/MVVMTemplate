using Core.Abstractions.MVVM.Models.Settings;
using R3;

namespace Core.Presentation.MVVM.ViewModels.Settings
{
    internal sealed class SettingsAudioDraft
    {
        private readonly ISettingsModel _model;
        private bool _syncingAudio;

        public ReactiveProperty<float> MasterVolume { get; }
        public ReactiveProperty<float> MusicVolume { get; }
        public ReactiveProperty<float> SfxVolume { get; }
        public ReactiveProperty<float> VoiceVolume { get; }
        public ReactiveProperty<bool> IsMuteAll { get; }
        public ReactiveProperty<bool> IsMuteMusic { get; }
        public ReactiveProperty<bool> IsMuteSfx { get; }

        internal SettingsAudioDraft(ISettingsModel model)
        {
            _model = model;
            MasterVolume = new ReactiveProperty<float>(_model.Audio.MasterVolume);
            MusicVolume = new ReactiveProperty<float>(_model.Audio.MusicVolume);
            SfxVolume = new ReactiveProperty<float>(_model.Audio.SfxVolume);
            VoiceVolume = new ReactiveProperty<float>(_model.Audio.VoiceVolume);
            IsMuteAll = new ReactiveProperty<bool>(_model.Audio.IsMuteAll);
            IsMuteMusic = new ReactiveProperty<bool>(_model.Audio.IsMuteMusic);
            IsMuteSfx = new ReactiveProperty<bool>(_model.Audio.IsMuteSfx);
        }

        internal void Attach() => _model.Audio.AudioSettingsChanged += OnAudioSettingsChanged;

        internal void Detach()
        {
            if (_model.Audio != null) _model.Audio.AudioSettingsChanged -= OnAudioSettingsChanged;
        }

        internal void Bind(ref DisposableBag disposables)
        {
            MasterVolume.Skip(1).Subscribe(this, static (v, s) =>
            {
                if (!s._syncingAudio) s._model.Audio.MasterVolume = v;
            }).AddTo(ref disposables);
            MusicVolume.Skip(1).Subscribe(this, static (v, s) =>
            {
                if (!s._syncingAudio) s._model.Audio.MusicVolume = v;
            }).AddTo(ref disposables);
            SfxVolume.Skip(1).Subscribe(this, static (v, s) =>
            {
                if (!s._syncingAudio) s._model.Audio.SfxVolume = v;
            }).AddTo(ref disposables);
            VoiceVolume.Skip(1).Subscribe(this, static (v, s) =>
            {
                if (!s._syncingAudio) s._model.Audio.VoiceVolume = v;
            }).AddTo(ref disposables);
            IsMuteAll.Skip(1).Subscribe(this, static (v, s) =>
            {
                if (!s._syncingAudio) s._model.Audio.IsMuteAll = v;
            }).AddTo(ref disposables);
            IsMuteMusic.Skip(1).Subscribe(this, static (v, s) =>
            {
                if (!s._syncingAudio) s._model.Audio.IsMuteMusic = v;
            }).AddTo(ref disposables);
            IsMuteSfx.Skip(1).Subscribe(this, static (v, s) =>
            {
                if (!s._syncingAudio) s._model.Audio.IsMuteSfx = v;
            }).AddTo(ref disposables);
        }

        private void OnAudioSettingsChanged()
        {
            _syncingAudio = true;
            try
            {
                MasterVolume.Value = _model.Audio.MasterVolume;
                MusicVolume.Value = _model.Audio.MusicVolume;
                SfxVolume.Value = _model.Audio.SfxVolume;
                VoiceVolume.Value = _model.Audio.VoiceVolume;
                IsMuteAll.Value = _model.Audio.IsMuteAll;
                IsMuteMusic.Value = _model.Audio.IsMuteMusic;
                IsMuteSfx.Value = _model.Audio.IsMuteSfx;
            }
            finally
            {
                _syncingAudio = false;
            }
        }
    }
}
