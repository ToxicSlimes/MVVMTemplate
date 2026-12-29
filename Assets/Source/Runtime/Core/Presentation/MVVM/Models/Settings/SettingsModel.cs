using System;
using Core.Abstractions.MVVM.Models.Settings;
using Core.Domain.Enums;
using Core.Domain.Models;

namespace Core.Presentation.MVVM.Models.Settings
{
    public class SettingsModel : ISettingsModel
    {
        private bool _isVisible;
        private SettingsTab _currentTab = SettingsTab.Audio;

        public event Action<bool> IsVisibleChanged;
        public event Action<SettingsTab> CurrentTabChanged;

        public bool IsVisible
        {
            get => _isVisible;
            set
            {
                if (_isVisible == value) return;
                _isVisible = value;
                IsVisibleChanged?.Invoke(_isVisible);
            }
        }

        public SettingsTab CurrentTab
        {
            get => _currentTab;
            set
            {
                if (_currentTab == value) return;
                _currentTab = value;
                CurrentTabChanged?.Invoke(_currentTab);
            }
        }

        public IAudioSettings Audio { get; }
        public IVideoSettings Video { get; }
        public IDisplaySettings Display { get; }
        public IControlsSettings Controls { get; }
        public IGameSettings Game { get; }

        public bool IsValid => true;

        public SettingsModel()
        {
            Audio = new AudioSettings();
            Video = new VideoSettings();
            Display = new DisplaySettings();
            Controls = new ControlsSettings();
            Game = new GameSettings();
        }

        public void ResetToDefaults()
        {
            Video.Reset();
            Display.Reset();
            Controls.Reset();
            Game.Reset();
        }

        public void Reset()
        {
            IsVisible = false;
            CurrentTab = SettingsTab.Audio;
            ResetToDefaults();
        }

        public void Dispose()
        {
            IsVisibleChanged = null;
            CurrentTabChanged = null;
        }
    }

    public class AudioSettings : IAudioSettings
    {
        public event Action AudioSettingsChanged;

        private float _masterVolume = 1f;
        private float _musicVolume = 0.7f;
        private float _sfxVolume = 0.8f;
        private float _voiceVolume = 1f;
        private bool _isMuteAll;
        private bool _isMuteMusic;
        private bool _isMuteSfx;

        public float MasterVolume
        {
            get => _masterVolume;
            set { _masterVolume = value; AudioSettingsChanged?.Invoke(); }
        }

        public float MusicVolume
        {
            get => _musicVolume;
            set { _musicVolume = value; AudioSettingsChanged?.Invoke(); }
        }

        public float SfxVolume
        {
            get => _sfxVolume;
            set { _sfxVolume = value; AudioSettingsChanged?.Invoke(); }
        }

        public float VoiceVolume
        {
            get => _voiceVolume;
            set { _voiceVolume = value; AudioSettingsChanged?.Invoke(); }
        }

        public bool IsMuteAll
        {
            get => _isMuteAll;
            set { _isMuteAll = value; AudioSettingsChanged?.Invoke(); }
        }

        public bool IsMuteMusic
        {
            get => _isMuteMusic;
            set { _isMuteMusic = value; AudioSettingsChanged?.Invoke(); }
        }

        public bool IsMuteSfx
        {
            get => _isMuteSfx;
            set { _isMuteSfx = value; AudioSettingsChanged?.Invoke(); }
        }

        public void Reset()
        {
            var defaults = AudioSettingsData.Default;
            _masterVolume = defaults.MasterVolume;
            _musicVolume = defaults.MusicVolume;
            _sfxVolume = defaults.SfxVolume;
            _voiceVolume = 1f;
            _isMuteAll = defaults.IsMasterMuted;
            _isMuteMusic = defaults.IsMusicMuted;
            _isMuteSfx = defaults.IsSfxMuted;
            AudioSettingsChanged?.Invoke();
        }
    }

    public class VideoSettings : IVideoSettings
    {
        public event Action VideoSettingsChanged;

        private int _resolutionIndex;
        private QualityPreset _quality = (QualityPreset)(-1);
        private bool _isFullscreen = true;
        private bool _isVSync = true;
        private bool _showFps;
        private TargetFpsOption _targetFps = TargetFpsOption.Fps60;

        public int ResolutionIndex
        {
            get => _resolutionIndex;
            set { _resolutionIndex = value; VideoSettingsChanged?.Invoke(); }
        }

        public QualityPreset Quality
        {
            get => _quality;
            set { _quality = value; VideoSettingsChanged?.Invoke(); }
        }

        public bool IsFullscreen
        {
            get => _isFullscreen;
            set { _isFullscreen = value; VideoSettingsChanged?.Invoke(); }
        }

        public bool IsVSync
        {
            get => _isVSync;
            set { _isVSync = value; VideoSettingsChanged?.Invoke(); }
        }

        public bool ShowFps
        {
            get => _showFps;
            set { _showFps = value; VideoSettingsChanged?.Invoke(); }
        }

        public TargetFpsOption TargetFps
        {
            get => _targetFps;
            set { _targetFps = value; VideoSettingsChanged?.Invoke(); }
        }

        public void Reset()
        {
            _resolutionIndex = 0;
            _quality = (QualityPreset)(-1);
            _isFullscreen = true;
            _isVSync = true;
            _showFps = false;
            _targetFps = TargetFpsOption.Fps60;
            VideoSettingsChanged?.Invoke();
        }
    }

    public class DisplaySettings : IDisplaySettings
    {
        public event Action DisplaySettingsChanged;

        private float _brightness = 0.5f;
        private float _gamma = 1f;
        private float _uiScale = 1f;
        private bool _isColorblindMode;
        private ColorblindType _colorblindType;

        public float Brightness
        {
            get => _brightness;
            set { _brightness = Math.Clamp(value, 0f, 1f); DisplaySettingsChanged?.Invoke(); }
        }

        public float Gamma
        {
            get => _gamma;
            set { _gamma = Math.Clamp(value, 0.5f, 2f); DisplaySettingsChanged?.Invoke(); }
        }

        public float UiScale
        {
            get => _uiScale;
            set { _uiScale = Math.Clamp(value, 0.75f, 1.5f); DisplaySettingsChanged?.Invoke(); }
        }

        public bool IsColorblindMode
        {
            get => _isColorblindMode;
            set { _isColorblindMode = value; DisplaySettingsChanged?.Invoke(); }
        }

        public ColorblindType ColorblindType
        {
            get => _colorblindType;
            set { _colorblindType = value; DisplaySettingsChanged?.Invoke(); }
        }

        public void Reset()
        {
            _brightness = 0.5f;
            _gamma = 1f;
            _uiScale = 1f;
            _isColorblindMode = false;
            _colorblindType = ColorblindType.None;
            DisplaySettingsChanged?.Invoke();
        }
    }

    public class ControlsSettings : IControlsSettings
    {
        public event Action ControlsSettingsChanged;

        private float _mouseSensitivity = 5f;
        private bool _invertYAxis;

        public float MouseSensitivity
        {
            get => _mouseSensitivity;
            set { _mouseSensitivity = Math.Clamp(value, 0.1f, 10f); ControlsSettingsChanged?.Invoke(); }
        }

        public bool InvertYAxis
        {
            get => _invertYAxis;
            set { _invertYAxis = value; ControlsSettingsChanged?.Invoke(); }
        }

        public void Reset()
        {
            _mouseSensitivity = 5f;
            _invertYAxis = false;
            ControlsSettingsChanged?.Invoke();
        }
    }

    public class GameSettings : IGameSettings
    {
        public event Action GameSettingsChanged;

        private GameLanguage _language = GameLanguage.English;
        private bool _isAutoSave = true;
        private bool _showTutorials = true;
        private bool _screenShake = true;
        private bool _matureContent;

        public GameLanguage Language
        {
            get => _language;
            set { _language = value; GameSettingsChanged?.Invoke(); }
        }

        public bool IsAutoSave
        {
            get => _isAutoSave;
            set { _isAutoSave = value; GameSettingsChanged?.Invoke(); }
        }

        public bool ShowTutorials
        {
            get => _showTutorials;
            set { _showTutorials = value; GameSettingsChanged?.Invoke(); }
        }

        public bool ScreenShake
        {
            get => _screenShake;
            set { _screenShake = value; GameSettingsChanged?.Invoke(); }
        }

        public bool MatureContent
        {
            get => _matureContent;
            set { _matureContent = value; GameSettingsChanged?.Invoke(); }
        }

        public void Reset()
        {
            _language = GameLanguage.English;
            _isAutoSave = true;
            _showTutorials = true;
            _screenShake = true;
            _matureContent = false;
            GameSettingsChanged?.Invoke();
        }
    }
}
