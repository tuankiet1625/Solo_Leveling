// Presentation layer (VFX): particle bursts, shockwave rings and light flashes driven by gameplay events. It also
// attaches the enemy models (EnemyVisual) and the projectile glow when the wave director spawns them.

using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Feel;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Waves;
using UnityEngine;
using UnityEngine.Rendering;

namespace MicroArena.Presentation
{
    /// <summary>
    /// Owns the shared burst particle systems and spawns every combat effect: hit sparks, death bursts, the husk
    /// explosion, spawn portals, dash dust, the Soul Burst wave, boss slams and phase change, Kaelen's hurt and revive.
    /// Effects run on scaled time, so they freeze with pauses and hit-stop like the rest of the game.
    /// </summary>
    public sealed class VfxDirector : MonoBehaviour
    {
        private WaveDirector _director;
        private Health _health;
        private Dash _dash;
        private AutoAttack _attack;
        private SoulBurst _soulBurst;
        private ScreenShake _shake;

        private ParticleSystem _sparks;
        private ParticleSystem _glow;
        private ParticleSystem _smoke;
        private ParticleSystem _embers;
        private ParticleSystem _shards;
        private Material _ringMaterial;
        private Material _projectileMaterial;
        private Material _trailMaterial;
        private float _lastHealth = -1f;

        /// <summary>Injects dependencies. Call before the object is activated.</summary>
        public void Configure(WaveDirector director, Health health, Dash dash, AutoAttack attack, SoulBurst soulBurst, ScreenShake shake)
        {
            _director = director;
            _health = health;
            _dash = dash;
            _attack = attack;
            _soulBurst = soulBurst;
            _shake = shake;
        }

        /// <summary>Kind colour used by bursts and models.</summary>
        public static Color KindColor(EnemyKind kind)
        {
            switch (kind)
            {
                case EnemyKind.Crawler: return new Color(0.55f, 1f, 0.3f);
                case EnemyKind.VoidCaster: return new Color(0.75f, 0.35f, 1f);
                case EnemyKind.VolatileHusk: return new Color(1f, 0.55f, 0.15f);
                default: return new Color(0.85f, 0.3f, 1f);
            }
        }

        /// <summary>Flat shockwave ring at <paramref name="position"/> growing to <paramref name="radius"/>.</summary>
        public void Ring(Vector3 position, float radius, Color color, float seconds)
        {
            var go = new GameObject("FxRing");
            go.transform.position = new Vector3(position.x, 0.05f, position.z);
            go.AddComponent<MeshFilter>().sharedMesh = PresentationAssets.FlatQuad;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _ringMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.AddComponent<FadingRing>().Begin(radius * 2.2f, color, seconds);
        }

        /// <summary>Short point-light flash.</summary>
        public void Flash(Vector3 position, Color color, float intensity, float range, float seconds)
        {
            var go = new GameObject("FxFlash");
            go.transform.position = position + Vector3.up * 1.2f;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            go.AddComponent<FadingLight>().Begin(intensity, seconds);
        }

        private void Kick(float amplitude, float duration)
        {
            if (_shake != null)
            {
                _shake.Kick(amplitude, duration);
            }
        }

        private void Awake()
        {
            Texture2D dot = PresentationAssets.SoftDot;
            Material additive = PresentationAssets.ParticleMaterial("FxAdditive", dot, true);
            Material spark = PresentationAssets.ParticleMaterial("FxSpark", PresentationAssets.Spark, true);
            Material smoke = PresentationAssets.ParticleMaterial("FxSmoke", dot, false);
            _ringMaterial = PresentationAssets.ParticleMaterial("FxRing", PresentationAssets.Ring, true);
            _trailMaterial = PresentationAssets.ParticleMaterial("FxTrail", dot, true);
            _projectileMaterial = PresentationAssets.LitMaterial("FxBolt", new Color(0.9f, 0.6f, 1f), 0.8f, 0f, new Color(3f, 1.2f, 5f));

            _sparks = PresentationAssets.BurstSystem("Sparks", transform, spark, new Vector2(0.15f, 0.4f), new Vector2(6f, 14f),
                new Vector2(0.08f, 0.18f), 1.2f, 0.2f, true, 4f);
            _glow = PresentationAssets.BurstSystem("Glow", transform, additive, new Vector2(0.25f, 0.6f), new Vector2(0.5f, 3f),
                new Vector2(0.4f, 1.2f), 0f, 0.4f, false, 3f);
            _smoke = PresentationAssets.BurstSystem("Smoke", transform, smoke, new Vector2(0.6f, 1.3f), new Vector2(0.6f, 2.2f),
                new Vector2(0.8f, 1.8f), -0.05f, 0.6f, false, 2f);
            _embers = PresentationAssets.BurstSystem("Embers", transform, spark, new Vector2(0.5f, 1.2f), new Vector2(2f, 7f),
                new Vector2(0.06f, 0.14f), -0.3f, 0.5f, true, 1.5f);
            _shards = PresentationAssets.BurstSystem("Shards", transform, additive, new Vector2(0.4f, 0.9f), new Vector2(3f, 9f),
                new Vector2(0.12f, 0.3f), 2.2f, 0.3f, false, 1f);
        }

        private void OnEnable()
        {
            _director.OnEnemySpawned += HandleSpawned;
            _director.OnEnemyKilled += HandleKilled;
            _director.OnEnemyExploded += HandleExploded;
            _director.OnProjectileFired += HandleProjectile;
            _director.OnRunReset += HandleRunReset;
            _attack.OnHitLanded += HandleHit;
            _dash.OnDashStarted += HandleDash;
            _soulBurst.OnBurst += HandleBurst;
            _health.OnHealthChanged += HandleHealthChanged;
            _health.OnRevived += HandleRevived;
        }

        private void OnDisable()
        {
            _director.OnEnemySpawned -= HandleSpawned;
            _director.OnEnemyKilled -= HandleKilled;
            _director.OnEnemyExploded -= HandleExploded;
            _director.OnProjectileFired -= HandleProjectile;
            _director.OnRunReset -= HandleRunReset;
            _attack.OnHitLanded -= HandleHit;
            _dash.OnDashStarted -= HandleDash;
            _soulBurst.OnBurst -= HandleBurst;
            _health.OnHealthChanged -= HandleHealthChanged;
            _health.OnRevived -= HandleRevived;
        }

        private void HandleRunReset()
        {
            foreach (ParticleSystem system in new[] { _sparks, _glow, _smoke, _embers, _shards })
            {
                system.Clear();
            }
            _lastHealth = -1f;
        }

        private void HandleSpawned(EnemyBase enemy)
        {
            Vector3 position = enemy.transform.position;
            Color color = enemy is BossBase ? new Color(1f, 0.25f, 0.6f) : KindColor(enemy.Kind);
            float scale = enemy is BossBase ? 2.5f : 1f;
            Ring(position, 1.4f * scale, color * 1.6f, 0.6f);
            PresentationAssets.Emit(_glow, position + Vector3.up * 0.3f, Mathf.RoundToInt(8 * scale), color);
            EnemyVisual.Attach(enemy, _health.transform, this);
            if (enemy is BossBase boss)
            {
                boss.Brain.OnTelegraphRemoved += HandleTelegraphRemoved;
                if (boss is VoidWarden warden)
                {
                    warden.OnPhaseTwoStarted += () => HandlePhaseTwo(warden);
                }
                Kick(0.35f, 0.6f);
            }
        }

        private void HandleKilled(EnemyDied died)
        {
            Vector3 position = died.Position;
            if (died.Kind == EnemyKind.Boss)
            {
                Color color = new Color(1f, 0.3f, 0.9f);
                PresentationAssets.Emit(_glow, position + Vector3.up, 60, color * 1.5f, 2f);
                PresentationAssets.Emit(_shards, position + Vector3.up, 80, color);
                PresentationAssets.Emit(_embers, position + Vector3.up, 90, new Color(1f, 0.7f, 0.3f));
                PresentationAssets.Emit(_smoke, position, 30, new Color(0.15f, 0.08f, 0.2f, 0.8f), 2.5f);
                Ring(position, 9f, color * 2f, 1.1f);
                Ring(position, 5f, Color.white, 0.6f);
                Flash(position, color, 12f, 18f, 0.9f);
                Kick(0.6f, 1f);
                return;
            }
            Color kind = KindColor(died.Kind);
            Vector3 centre = position + Vector3.up * 0.5f;
            PresentationAssets.Emit(_glow, centre, 10, kind);
            PresentationAssets.Emit(_shards, centre, 16, kind);
            PresentationAssets.Emit(_smoke, position, 4, new Color(0.12f, 0.1f, 0.14f, 0.6f));
            Ring(position, 1.3f, kind, 0.35f);
        }

        private void HandleExploded(Vector3 position)
        {
            Color fire = new Color(1f, 0.55f, 0.12f);
            PresentationAssets.Emit(_glow, position + Vector3.up * 0.6f, 30, fire * 1.6f, 1.8f);
            PresentationAssets.Emit(_embers, position + Vector3.up * 0.5f, 50, new Color(1f, 0.8f, 0.3f));
            PresentationAssets.Emit(_smoke, position + Vector3.up * 0.4f, 16, new Color(0.2f, 0.12f, 0.08f, 0.75f), 1.5f);
            Ring(position, 3.2f, fire * 2f, 0.45f);
            Flash(position, fire, 8f, 9f, 0.4f);
        }

        private void HandleProjectile(Projectile projectile)
        {
            if (projectile == null)
            {
                return;
            }
            var renderer = projectile.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = _projectileMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            var trail = projectile.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = _trailMaterial;
            trail.time = 0.25f;
            trail.startWidth = 0.35f;
            trail.endWidth = 0f;
            trail.startColor = new Color(0.85f, 0.4f, 1f, 1f);
            trail.endColor = new Color(0.5f, 0.1f, 1f, 0f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.minVertexDistance = 0.1f;
            var light = projectile.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.8f, 0.4f, 1f);
            light.range = 3.5f;
            light.intensity = 3f;
            light.shadows = LightShadows.None;
            PresentationAssets.Emit(_glow, projectile.transform.position, 4, new Color(0.8f, 0.4f, 1f));
        }

        private void HandleHit(IDamageable target, DamageInfo info)
        {
            if (target == null || target.Transform == null)
            {
                return;
            }
            Vector3 position = target.Transform.position;
            position.y = Mathf.Max(0.6f, position.y);
            if (info.IsCritical)
            {
                PresentationAssets.Emit(_sparks, position, 18, new Color(1f, 0.85f, 0.35f));
                PresentationAssets.Emit(_glow, position, 4, new Color(1f, 0.7f, 0.2f), 1.4f);
                Ring(position, 1.6f, new Color(1f, 0.8f, 0.3f) * 1.5f, 0.25f);
            }
            else
            {
                PresentationAssets.Emit(_sparks, position, 9, new Color(0.7f, 0.95f, 1f));
                PresentationAssets.Emit(_glow, position, 2, new Color(0.4f, 0.75f, 1f));
            }
        }

        private void HandleDash(Vector3 position)
        {
            PresentationAssets.Emit(_smoke, position - Vector3.up * 0.8f, 8, new Color(0.35f, 0.32f, 0.4f, 0.55f), 0.7f);
            PresentationAssets.Emit(_glow, position, 6, new Color(0.35f, 0.6f, 1f));
            Ring(position, 1.2f, new Color(0.4f, 0.7f, 1f), 0.3f);
        }

        private void HandleBurst(int hits)
        {
            Vector3 position = _health.transform.position;
            float radius = _soulBurst.Config != null ? _soulBurst.Config.ShockwaveRadius : 6f;
            Color violet = new Color(0.75f, 0.35f, 1f);
            Ring(position, radius, violet * 2.2f, 0.55f);
            Ring(position, radius * 0.6f, Color.white * 1.5f, 0.35f);
            PresentationAssets.Emit(_embers, position, 80, new Color(0.85f, 0.6f, 1f));
            PresentationAssets.Emit(_glow, position, 30, violet * 1.4f, 1.6f);
            PresentationAssets.Emit(_smoke, position - Vector3.up * 0.8f, 18, new Color(0.25f, 0.15f, 0.35f, 0.6f), 1.6f);
            Flash(position, violet, 10f, radius * 2.5f, 0.6f);
            Kick(0.45f, 0.45f);
        }

        private void HandleHealthChanged(float current, float max)
        {
            if (_lastHealth >= 0f && current < _lastHealth - 0.01f)
            {
                Vector3 position = _health.transform.position;
                PresentationAssets.Emit(_shards, position, 12, new Color(1f, 0.2f, 0.2f));
                Kick(0.18f, 0.2f);
            }
            _lastHealth = current;
        }

        private void HandleRevived()
        {
            Vector3 position = _health.transform.position;
            Color gold = new Color(1f, 0.85f, 0.4f);
            Ring(position, 5f, gold * 2f, 0.8f);
            PresentationAssets.Emit(_embers, position, 70, gold);
            PresentationAssets.Emit(_glow, position + Vector3.up, 24, gold, 1.5f);
            Flash(position, gold, 9f, 12f, 1f);
        }

        private void HandleTelegraphRemoved(Telegraph telegraph)
        {
            if (telegraph.Progress < 1f || telegraph.Damage <= 0f)
            {
                return; // cancelled, or the pull's warning
            }
            TelegraphShape shape = telegraph.Shape;
            Vector3 centre = shape.IsCircle ? shape.Origin : shape.Origin + shape.Direction * (shape.Radius * 0.55f);
            float size = shape.IsCircle ? shape.Radius : shape.Radius * 0.6f;
            PresentationAssets.Emit(_smoke, centre, Mathf.RoundToInt(6 + size * 3f), new Color(0.3f, 0.22f, 0.25f, 0.7f), 1.4f);
            PresentationAssets.Emit(_shards, centre, Mathf.RoundToInt(10 + size * 4f), new Color(1f, 0.35f, 0.25f));
            Ring(shape.IsCircle ? shape.Origin : centre, size, new Color(1f, 0.3f, 0.2f) * 1.8f, 0.4f);
            Kick(Mathf.Clamp(size * 0.05f, 0.1f, 0.35f), 0.3f);
        }

        private void HandlePhaseTwo(VoidWarden warden)
        {
            if (warden == null)
            {
                return;
            }
            Vector3 position = warden.transform.position;
            Color red = new Color(1f, 0.15f, 0.35f);
            Ring(position, 8f, red * 2f, 0.9f);
            PresentationAssets.Emit(_glow, position + Vector3.up, 40, red, 2f);
            PresentationAssets.Emit(_embers, position + Vector3.up, 60, new Color(1f, 0.4f, 0.6f));
            Flash(position, red, 10f, 16f, 1f);
            Kick(0.5f, 0.8f);
        }
    }

    /// <summary>Grows a ring quad and fades its colour out, then destroys it.</summary>
    public sealed class FadingRing : MonoBehaviour
    {
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _block;
        private float _size;
        private float _seconds;
        private float _elapsed;
        private Color _color;

        /// <summary>Starts the effect.</summary>
        public void Begin(float size, Color color, float seconds)
        {
            _renderer = GetComponent<MeshRenderer>();
            _block = new MaterialPropertyBlock();
            _size = size;
            _color = color;
            _seconds = Mathf.Max(0.05f, seconds);
            Apply(0f);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = _elapsed / _seconds;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            Apply(t);
        }

        private void Apply(float t)
        {
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            float scale = Mathf.Lerp(0.15f, 1f, eased) * _size;
            transform.localScale = new Vector3(scale, 1f, scale);
            Color color = _color;
            color.a = _color.a * (1f - t) * (1f - t);
            _block.SetColor(PresentationAssets.BaseColor, color);
            _renderer.SetPropertyBlock(_block);
        }
    }

    /// <summary>Fades a light's intensity to zero, then destroys it.</summary>
    public sealed class FadingLight : MonoBehaviour
    {
        private Light _light;
        private float _intensity;
        private float _seconds;
        private float _elapsed;

        /// <summary>Starts the fade.</summary>
        public void Begin(float intensity, float seconds)
        {
            _light = GetComponent<Light>();
            _intensity = intensity;
            _seconds = Mathf.Max(0.05f, seconds);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = _elapsed / _seconds;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            _light.intensity = _intensity * (1f - t) * (1f - t);
        }
    }
}
