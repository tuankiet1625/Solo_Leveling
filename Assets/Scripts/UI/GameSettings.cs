// Player-facing settings (Settings menu): volumes, screen shake, damage numbers, display mode and graphics quality.
// Saved in PlayerPrefs so they survive between sessions.

using System;
using UnityEngine;

namespace MicroArena.UI
{
    /// <summary>
    /// Settings chosen in the Settings menu, persisted in <see cref="PlayerPrefs"/>. Readers subscribe to
    /// <see cref="Changed"/>; every setter saves, applies the engine-side part (listener volume, full screen, quality)
    /// and raises <see cref="Changed"/>.
    /// </summary>
    /// <remarks>Static because the values are global to the application. Statics are reset on SubsystemRegistration,
    /// so it is safe with domain reload off.</remarks>
    public static class GameSettings
    {
        private const string Prefix = "MicroArena.Settings.";
        private const string MasterKey = Prefix + "MasterVolume";
        private const string MusicKey = Prefix + "MusicVolume";
        private const string SfxKey = Prefix + "SfxVolume";
        private const string ShakeKey = Prefix + "ShakeIntensity";
        private const string NumbersKey = Prefix + "DamageNumbers";
        private const string FullscreenKey = Prefix + "Fullscreen";
        private const string QualityKey = Prefix + "Quality";

        /// <summary>Default values (also used by "Khôi phục mặc định").</summary>
        public const float DefaultMaster = 0.8f;
        /// <summary>Default music volume.</summary>
        public const float DefaultMusic = 0.55f;
        /// <summary>Default sound-effect volume.</summary>
        public const float DefaultSfx = 0.85f;
        /// <summary>Default screen shake multiplier.</summary>
        public const float DefaultShake = 1f;

        private static bool _loaded;
        private static float _master = DefaultMaster;
        private static float _music = DefaultMusic;
        private static float _sfx = DefaultSfx;
        private static float _shake = DefaultShake;
        private static bool _damageNumbers = true;
        private static bool _fullscreen = true;
        private static int _quality = -1;

        /// <summary>Raised after any setting changes.</summary>
        public static event Action Changed;

        /// <summary>Master volume 0..1 (drives <see cref="AudioListener.volume"/>).</summary>
        public static float MasterVolume { get { EnsureLoaded(); return _master; } set { EnsureLoaded(); _master = Mathf.Clamp01(value); Commit(); } }
        /// <summary>Music volume 0..1.</summary>
        public static float MusicVolume { get { EnsureLoaded(); return _music; } set { EnsureLoaded(); _music = Mathf.Clamp01(value); Commit(); } }
        /// <summary>Sound-effect volume 0..1.</summary>
        public static float SfxVolume { get { EnsureLoaded(); return _sfx; } set { EnsureLoaded(); _sfx = Mathf.Clamp01(value); Commit(); } }
        /// <summary>Screen shake multiplier 0..1.5 (0 = off).</summary>
        public static float ShakeIntensity { get { EnsureLoaded(); return _shake; } set { EnsureLoaded(); _shake = Mathf.Clamp(value, 0f, 1.5f); Commit(); } }
        /// <summary>Show floating damage numbers.</summary>
        public static bool DamageNumbers { get { EnsureLoaded(); return _damageNumbers; } set { EnsureLoaded(); _damageNumbers = value; Commit(); } }
        /// <summary>Full screen (player builds only; the editor ignores it).</summary>
        public static bool Fullscreen { get { EnsureLoaded(); return _fullscreen; } set { EnsureLoaded(); _fullscreen = value; Commit(); } }
        /// <summary>Index into <see cref="QualitySettings.names"/>.</summary>
        public static int QualityLevel { get { EnsureLoaded(); return _quality; } set { EnsureLoaded(); _quality = Mathf.Clamp(value, 0, Mathf.Max(0, QualitySettings.names.Length - 1)); Commit(); } }

        /// <summary>Reads the saved values (once) and applies them to the engine.</summary>
        public static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }
            _loaded = true;
            _master = PlayerPrefs.GetFloat(MasterKey, DefaultMaster);
            _music = PlayerPrefs.GetFloat(MusicKey, DefaultMusic);
            _sfx = PlayerPrefs.GetFloat(SfxKey, DefaultSfx);
            _shake = PlayerPrefs.GetFloat(ShakeKey, DefaultShake);
            _damageNumbers = PlayerPrefs.GetInt(NumbersKey, 1) != 0;
            _fullscreen = PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) != 0;
            _quality = PlayerPrefs.GetInt(QualityKey, QualitySettings.GetQualityLevel());
            _quality = Mathf.Clamp(_quality, 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            ApplyToEngine();
        }

        /// <summary>Restores the audio, shake and damage-number defaults (display and quality are kept).</summary>
        public static void ResetToDefaults()
        {
            EnsureLoaded();
            _master = DefaultMaster;
            _music = DefaultMusic;
            _sfx = DefaultSfx;
            _shake = DefaultShake;
            _damageNumbers = true;
            Commit();
        }

        private static void Commit()
        {
            PlayerPrefs.SetFloat(MasterKey, _master);
            PlayerPrefs.SetFloat(MusicKey, _music);
            PlayerPrefs.SetFloat(SfxKey, _sfx);
            PlayerPrefs.SetFloat(ShakeKey, _shake);
            PlayerPrefs.SetInt(NumbersKey, _damageNumbers ? 1 : 0);
            PlayerPrefs.SetInt(FullscreenKey, _fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(QualityKey, _quality);
            PlayerPrefs.Save();
            ApplyToEngine();
            Changed?.Invoke();
        }

        private static void ApplyToEngine()
        {
            AudioListener.volume = _master;
            if (!Application.isEditor)
            {
                FullScreenMode mode = _fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                if (Screen.fullScreenMode != mode)
                {
                    Screen.fullScreenMode = mode;
                }
            }
            if (QualitySettings.names.Length > 0 && QualitySettings.GetQualityLevel() != _quality)
            {
                QualitySettings.SetQualityLevel(_quality, true);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            Changed = null;
        }
    }
}
