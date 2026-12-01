// Presentation layer (audio): listens to gameplay events and plays the synthesised sound effects and music loops.

using System.Collections.Generic;
using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Waves;
using MicroArena.UI;
using UnityEngine;

namespace MicroArena.Presentation
{
    /// <summary>
    /// Plays every sound of the game. Sound effects go through a small pool of 2D sources with per-sound rate limits and
    /// a little pitch variation; music crossfades between the Menu, Combat and Boss loops and is muffled (low-pass)
    /// while a pause owner is held. Volumes come from <see cref="GameSettings"/>.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        private const int VoiceCount = 20;
        private const float CrossfadeSeconds = 1.2f;

        private struct SfxInfo
        {
            public float Volume;
            public float PitchJitter;
            public float MinInterval;
        }

        private readonly Dictionary<Sfx, AudioClip> _clips = new Dictionary<Sfx, AudioClip>();
        private readonly Dictionary<Sfx, float> _lastPlayed = new Dictionary<Sfx, float>();
        private readonly Dictionary<MusicTrack, AudioClip> _music = new Dictionary<MusicTrack, AudioClip>();
        private readonly HashSet<MusicTrack> _rendering = new HashSet<MusicTrack>();
        private readonly List<AudioClip> _owned = new List<AudioClip>();
        private AudioSource[] _voices;
        private int _nextVoice;
        private AudioSource[] _musicSources;
        private AudioLowPassFilter[] _musicFilters;
        private int _activeMusic;
        private MusicTrack? _wantedTrack;
        private MusicTrack? _playingTrack;
        private float _musicDuck = 1f;
        private float _musicDuckTarget = 1f;
        private float _fade = 1f;

        private WaveDirector _director;
        private RunState _runState;
        private Health _health;
        private Dash _dash;
        private AutoAttack _attack;
        private SoulBurst _soulBurst;
        private GameMenus _menus;
        private float _lastHealth = -1f;

        /// <summary>Injects dependencies. Call before the object is activated.</summary>
        public void Configure(WaveDirector director, RunState runState, Health health, Dash dash, AutoAttack attack,
            SoulBurst soulBurst, GameMenus menus)
        {
            _director = director;
            _runState = runState;
            _health = health;
            _dash = dash;
            _attack = attack;
            _soulBurst = soulBurst;
            _menus = menus;
        }

        /// <summary>Plays <paramref name="sfx"/> once (2D). Ignored when the same sound played too recently.</summary>
        public void Play(Sfx sfx, float volumeScale = 1f)
        {
            SfxInfo info = Info(sfx);
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(sfx, out float last) && now - last < info.MinInterval)
            {
                return;
            }
            _lastPlayed[sfx] = now;
            if (!_clips.TryGetValue(sfx, out AudioClip clip))
            {
                clip = ProceduralAudio.CreateSfx(sfx);
                _clips[sfx] = clip;
                _owned.Add(clip);
            }
            AudioSource voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            voice.Stop();
            voice.clip = clip;
            voice.volume = info.Volume * volumeScale * GameSettings.SfxVolume;
            voice.pitch = 1f + Random.Range(-info.PitchJitter, info.PitchJitter);
            voice.Play();
        }

        /// <summary>Requests a music loop (rendered on first use, then crossfaded in). Null fades the music out.</summary>
        public void SetMusic(MusicTrack? track)
        {
            _wantedTrack = track;
            if (track.HasValue && !_music.ContainsKey(track.Value) && _rendering.Add(track.Value))
            {
                MusicTrack value = track.Value;
                StartCoroutine(ProceduralAudio.RenderMusic(value, clip =>
                {
                    _music[value] = clip;
                    _owned.Add(clip);
                    _rendering.Remove(value);
                }));
            }
        }

        private void Awake()
        {
            GameSettings.EnsureLoaded();
            _voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                _voices[i] = CreateSource($"Sfx{i}", false);
            }
            _musicSources = new AudioSource[2];
            _musicFilters = new AudioLowPassFilter[2];
            for (int i = 0; i < 2; i++)
            {
                _musicSources[i] = CreateSource($"Music{i}", true);
                _musicFilters[i] = _musicSources[i].gameObject.AddComponent<AudioLowPassFilter>();
                _musicFilters[i].cutoffFrequency = 22000f;
            }
            // Warm the clips used in the first seconds (cheap) and start rendering the loops in the background.
            foreach (Sfx sfx in new[] { Sfx.UiHover, Sfx.UiClick, Sfx.UiOpen, Sfx.UiStart, Sfx.Swing1, Sfx.Hit, Sfx.WaveStart })
            {
                _clips[sfx] = ProceduralAudio.CreateSfx(sfx);
                _owned.Add(_clips[sfx]);
            }
        }

        private void Start()
        {
            // Render the first loop, then pre-render the others while the player reads the menu (SetMusic only renders
            // a missing loop once); the last call decides what plays.
            MusicTrack first = _menus != null && _menus.IsMainMenuShown ? MusicTrack.Menu : MusicTrack.Combat;
            SetMusic(first);
            SetMusic(MusicTrack.Combat);
            SetMusic(MusicTrack.Boss);
            SetMusic(MusicTrack.Menu);
            SetMusic(first);
        }

        private void OnEnable()
        {
            _director.OnWaveStarted += HandleWaveStarted;
            _director.OnCardPickRequested += HandleCardPick;
            _director.OnEnemyKilled += HandleEnemyKilled;
            _director.OnEnemyExploded += HandleExploded;
            _director.OnEnemySpawned += HandleEnemySpawned;
            _director.OnProjectileFired += HandleProjectile;
            _runState.OnPhaseChanged += HandlePhaseChanged;
            _health.OnHealthChanged += HandleHealthChanged;
            _health.OnRevived += HandleRevived;
            _dash.OnDashStarted += HandleDash;
            _attack.OnSwingStarted += HandleSwing;
            _attack.OnHitLanded += HandleHit;
            _soulBurst.OnBurst += HandleBurst;
            if (_menus != null)
            {
                _menus.SoundHandler = HandleMenuSound;
                _menus.OnMainMenuToggled += HandleMainMenu;
            }
        }

        private void OnDisable()
        {
            _director.OnWaveStarted -= HandleWaveStarted;
            _director.OnCardPickRequested -= HandleCardPick;
            _director.OnEnemyKilled -= HandleEnemyKilled;
            _director.OnEnemyExploded -= HandleExploded;
            _director.OnEnemySpawned -= HandleEnemySpawned;
            _director.OnProjectileFired -= HandleProjectile;
            _runState.OnPhaseChanged -= HandlePhaseChanged;
            _health.OnHealthChanged -= HandleHealthChanged;
            _health.OnRevived -= HandleRevived;
            _dash.OnDashStarted -= HandleDash;
            _attack.OnSwingStarted -= HandleSwing;
            _attack.OnHitLanded -= HandleHit;
            _soulBurst.OnBurst -= HandleBurst;
            if (_menus != null)
            {
                _menus.SoundHandler = null;
                _menus.OnMainMenuToggled -= HandleMainMenu;
            }
        }

        private void OnDestroy()
        {
            foreach (AudioClip clip in _owned)
            {
                if (clip != null)
                {
                    Destroy(clip);
                }
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // Muffle the music under any pause (menus, card pick, end screens), not under hit-stop.
            bool muffled = GamePause.IsPaused && !(_menus != null && _menus.IsMainMenuShown);
            float cutoff = muffled ? 1100f : 22000f;
            foreach (AudioLowPassFilter filter in _musicFilters)
            {
                filter.cutoffFrequency = Mathf.Lerp(filter.cutoffFrequency, cutoff, 1f - Mathf.Exp(-dt * 6f));
            }
            _musicDuck = Mathf.MoveTowards(_musicDuck, _musicDuckTarget, dt * 0.8f);

            // Crossfade towards the wanted track once it is rendered.
            if (_wantedTrack != _playingTrack)
            {
                bool ready = !_wantedTrack.HasValue || _music.ContainsKey(_wantedTrack.Value);
                if (ready)
                {
                    _fade -= dt / CrossfadeSeconds;
                    if (_fade <= 0f || _playingTrack == null)
                    {
                        _musicSources[_activeMusic].Stop();
                        _activeMusic = 1 - _activeMusic;
                        _playingTrack = _wantedTrack;
                        if (_wantedTrack.HasValue)
                        {
                            AudioSource source = _musicSources[_activeMusic];
                            source.clip = _music[_wantedTrack.Value];
                            source.Play();
                        }
                        _fade = 0f;
                    }
                }
            }
            else
            {
                _fade = Mathf.Min(1f, _fade + dt / CrossfadeSeconds);
            }
            float volume = GameSettings.MusicVolume * 0.7f * _musicDuck * Mathf.Clamp01(_fade);
            _musicSources[_activeMusic].volume = volume;
            _musicSources[1 - _activeMusic].volume = 0f;
        }

        private AudioSource CreateSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
            return source;
        }

        private static SfxInfo Info(Sfx sfx)
        {
            switch (sfx)
            {
                case Sfx.Swing1:
                case Sfx.Swing2:
                case Sfx.Swing3: return new SfxInfo { Volume = 0.5f, PitchJitter = 0.08f, MinInterval = 0.05f };
                case Sfx.Hit: return new SfxInfo { Volume = 0.55f, PitchJitter = 0.12f, MinInterval = 0.035f };
                case Sfx.Crit: return new SfxInfo { Volume = 0.7f, PitchJitter = 0.05f, MinInterval = 0.06f };
                case Sfx.EnemyDeath: return new SfxInfo { Volume = 0.45f, PitchJitter = 0.15f, MinInterval = 0.04f };
                case Sfx.Explosion: return new SfxInfo { Volume = 0.8f, PitchJitter = 0.08f, MinInterval = 0.06f };
                case Sfx.Shoot: return new SfxInfo { Volume = 0.35f, PitchJitter = 0.1f, MinInterval = 0.05f };
                case Sfx.Spawn: return new SfxInfo { Volume = 0.18f, PitchJitter = 0.15f, MinInterval = 0.12f };
                case Sfx.Telegraph: return new SfxInfo { Volume = 0.4f, PitchJitter = 0f, MinInterval = 0.25f };
                case Sfx.Slam: return new SfxInfo { Volume = 0.65f, PitchJitter = 0.1f, MinInterval = 0.08f };
                case Sfx.Hurt: return new SfxInfo { Volume = 0.6f, PitchJitter = 0.06f, MinInterval = 0.1f };
                case Sfx.UiHover: return new SfxInfo { Volume = 0.35f, PitchJitter = 0f, MinInterval = 0.03f };
                case Sfx.BossDeath:
                case Sfx.SoulBurst:
                case Sfx.BossRoar: return new SfxInfo { Volume = 0.9f, PitchJitter = 0f, MinInterval = 0.3f };
                default: return new SfxInfo { Volume = 0.6f, PitchJitter = 0f, MinInterval = 0.05f };
            }
        }

        // ------------------------------------------------------------------ handlers

        private void HandleMenuSound(MenuSound sound)
        {
            switch (sound)
            {
                case MenuSound.Hover: Play(Sfx.UiHover); break;
                case MenuSound.Click: Play(Sfx.UiClick); break;
                case MenuSound.Open: Play(Sfx.UiOpen); break;
                case MenuSound.Back: Play(Sfx.UiBack); break;
                case MenuSound.StartRun: Play(Sfx.UiStart); break;
            }
        }

        private void HandleMainMenu(bool shown)
        {
            _musicDuckTarget = 1f;
            _musicDuck = 1f;
            if (shown)
            {
                SetMusic(MusicTrack.Menu);
            }
        }

        private void HandleWaveStarted(int wave)
        {
            bool boss = _director.CurrentGoal == WaveGoal.Boss;
            _musicDuckTarget = 1f;
            if (_menus != null && _menus.IsMainMenuShown)
            {
                return; // the run waiting behind the main menu
            }
            SetMusic(boss ? MusicTrack.Boss : MusicTrack.Combat);
            Play(Sfx.WaveStart);
        }

        private void HandleCardPick(int wave)
        {
            Play(Sfx.CardReveal);
        }

        private void HandleEnemyKilled(EnemyDied died)
        {
            Play(died.Kind == EnemyKind.Boss ? Sfx.BossDeath : Sfx.EnemyDeath);
        }

        private void HandleExploded(Vector3 position)
        {
            Play(Sfx.Explosion);
        }

        private void HandleEnemySpawned(EnemyBase enemy)
        {
            if (_menus != null && _menus.IsMainMenuShown)
            {
                return;
            }
            if (enemy is BossBase boss)
            {
                Play(Sfx.BossRoar);
                boss.Brain.OnTelegraphPlaced += HandleTelegraphPlaced;
                boss.Brain.OnTelegraphRemoved += HandleTelegraphRemoved;
                if (boss is VoidWarden warden)
                {
                    warden.OnPhaseTwoStarted += () => Play(Sfx.BossRoar);
                }
            }
            else
            {
                Play(Sfx.Spawn);
            }
        }

        private void HandleTelegraphPlaced(Telegraph telegraph)
        {
            Play(Sfx.Telegraph, telegraph.Damage > 0f ? 1f : 0.6f);
        }

        private void HandleTelegraphRemoved(Telegraph telegraph)
        {
            if (telegraph.Progress >= 1f && telegraph.Damage > 0f) // resolved on time, not cancelled
            {
                Play(Sfx.Slam);
            }
        }

        private void HandleProjectile(Projectile projectile)
        {
            Play(Sfx.Shoot);
        }

        private void HandlePhaseChanged(RunPhase previous, RunPhase next)
        {
            if (next == RunPhase.Victory)
            {
                SetMusic(null);
                Play(Sfx.Victory);
            }
            else if (next == RunPhase.Defeat)
            {
                SetMusic(null);
                Play(Sfx.Defeat);
            }
            else if (next == RunPhase.CardPick)
            {
                _musicDuckTarget = 0.6f;
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            if (_lastHealth >= 0f && current < _lastHealth - 0.01f && _health.IsAlive)
            {
                Play(Sfx.Hurt);
            }
            _lastHealth = current;
        }

        private void HandleRevived()
        {
            Play(Sfx.Revive);
        }

        private void HandleDash(Vector3 position)
        {
            Play(Sfx.Dash);
        }

        private void HandleSwing(int step)
        {
            Play(step == 0 ? Sfx.Swing1 : step == 1 ? Sfx.Swing2 : Sfx.Swing3);
        }

        private void HandleHit(IDamageable target, DamageInfo info)
        {
            Play(info.IsCritical ? Sfx.Crit : Sfx.Hit);
        }

        private void HandleBurst(int hits)
        {
            Play(Sfx.SoulBurst);
        }
    }
}
