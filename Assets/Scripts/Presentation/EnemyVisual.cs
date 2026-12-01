// Presentation layer (graphics + animation): composite models for the enemies and bosses, animated procedurally.
// The gameplay body (primitive + collider) is untouched; only its renderer is hidden, and the model follows it.

using System.Collections.Generic;
using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using UnityEngine;

namespace MicroArena.Presentation
{
    /// <summary>
    /// A separate model object that follows one enemy (no parenting, so the non-uniform scale of the gameplay body never
    /// skews it and no extra collider ever joins the overlap queries). Hides the body renderer, mirrors its tint (the
    /// husk's fuse flash), flashes white on every hit, faces Kaelen, rises out of the floor on spawn, sinks on death,
    /// and animates per kind: crawler legs, caster hover and orb, husk swelling, boss weapon wind-up and strike timed
    /// on the boss telegraphs.
    /// </summary>
    public sealed class EnemyVisual : MonoBehaviour
    {
        private const float SpawnSeconds = 0.45f;
        private const float DeathSeconds = 0.25f;
        private const float FlashSeconds = 0.12f;

        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        private enum Model
        {
            Crawler,
            Caster,
            Husk,
            Gargoyle,
            Warden,
        }

        private EnemyBase _enemy;
        private Transform _player;
        private Renderer _hostRenderer;
        private Color _hostBaseColor;
        private Model _model;
        private Transform _rig;
        private Renderer[] _renderers;
        private Color[] _baseColors;
        private Color[] _baseEmission;
        private MaterialPropertyBlock _block;
        private bool _blockApplied;

        private readonly List<Transform> _legs = new List<Transform>();
        private Transform _orb;
        private Transform _core;
        private Transform _weaponArm;
        private Transform _offArm;
        private Transform _wingLeft;
        private Transform _wingRight;
        private Transform _halo;
        private Transform _runeDisc;
        private Renderer[] _phaseRenderers;

        private float _time;
        private float _gait;
        private float _flash;
        private float _spawn;
        private float _death = -1f;
        private float _lastHealth;
        private float _yaw;
        private Vector3 _lastPosition;
        private float _speed;
        private float _windup;
        private float _windupDuration;
        private float _strike = 1f;
        private float _cast = 1f;
        private bool _phaseTwo;
        private BossBase _boss;

        /// <summary>Builds the model for <paramref name="enemy"/> and starts following it.</summary>
        public static EnemyVisual Attach(EnemyBase enemy, Transform player, VfxDirector vfx)
        {
            var go = new GameObject($"{enemy.name.Replace("(Clone)", string.Empty)}Model");
            var visual = go.AddComponent<EnemyVisual>();
            visual.Init(enemy, player);
            return visual;
        }

        private void Init(EnemyBase enemy, Transform player)
        {
            _enemy = enemy;
            _player = player;
            _hostRenderer = enemy.GetComponent<Renderer>();
            if (_hostRenderer != null)
            {
                _hostBaseColor = _hostRenderer.sharedMaterial != null ? _hostRenderer.sharedMaterial.color : Color.white;
                _hostRenderer.enabled = false;
            }
            _model = enemy is VoidWarden ? Model.Warden
                : enemy is GargoyleTyrant ? Model.Gargoyle
                : enemy.Kind == EnemyKind.VoidCaster ? Model.Caster
                : enemy.Kind == EnemyKind.VolatileHusk ? Model.Husk
                : Model.Crawler;

            _rig = new GameObject("Rig").transform;
            _rig.SetParent(transform, false);
            switch (_model)
            {
                case Model.Crawler: BuildCrawler(); break;
                case Model.Caster: BuildCaster(); break;
                case Model.Husk: BuildHusk(); break;
                case Model.Gargoyle: BuildGargoyle(); break;
                case Model.Warden: BuildWarden(); break;
            }

            _renderers = GetComponentsInChildren<Renderer>();
            _baseColors = new Color[_renderers.Length];
            _baseEmission = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                Material material = _renderers[i].sharedMaterial;
                _baseColors[i] = material != null && material.HasProperty(PresentationAssets.BaseColor) ? material.GetColor(PresentationAssets.BaseColor) : Color.white;
                _baseEmission[i] = material != null && material.HasProperty(PresentationAssets.EmissionColor) && material.IsKeywordEnabled("_EMISSION")
                    ? material.GetColor(PresentationAssets.EmissionColor) : Color.black;
            }
            _block = new MaterialPropertyBlock();
            _lastHealth = enemy.CurrentHealth;
            Vector3 position = enemy.transform.position;
            transform.position = new Vector3(position.x, 0f, position.z);
            _lastPosition = position;
            _yaw = Random.Range(0f, 360f);
            if (_player != null)
            {
                Vector3 look = _player.position - position;
                look.y = 0f;
                if (look.sqrMagnitude > 0.001f)
                {
                    _yaw = Quaternion.LookRotation(look).eulerAngles.y;
                }
            }

            if (enemy is BossBase boss)
            {
                _boss = boss;
                boss.Brain.OnTelegraphPlaced += HandleTelegraphPlaced;
                boss.Brain.OnTelegraphRemoved += HandleTelegraphRemoved;
                if (boss is VoidWarden warden)
                {
                    warden.OnPhaseTwoStarted += HandlePhaseTwo;
                }
            }
            if (enemy is VoidCaster caster)
            {
                caster.OnFired += HandleFired;
            }
            Apply(0f);
        }

        private void OnDestroy()
        {
            if (_boss != null && _boss.Brain != null)
            {
                _boss.Brain.OnTelegraphPlaced -= HandleTelegraphPlaced;
                _boss.Brain.OnTelegraphRemoved -= HandleTelegraphRemoved;
            }
            if (_boss is VoidWarden warden && warden != null)
            {
                warden.OnPhaseTwoStarted -= HandlePhaseTwo;
            }
            if (_enemy is VoidCaster caster && caster != null)
            {
                caster.OnFired -= HandleFired;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (_enemy == null || !_enemy.IsAlive)
            {
                // Host gone (killed or despawned): sink and shrink, then remove.
                if (_death < 0f)
                {
                    _death = 0f;
                }
                _death += dt;
                float k = Mathf.Clamp01(_death / DeathSeconds);
                _rig.localScale = Vector3.one * (1f - k * 0.85f);
                _rig.localPosition = new Vector3(0f, -k * 0.6f, 0f);
                if (k >= 1f)
                {
                    Destroy(gameObject);
                }
                return;
            }

            _time += dt;
            _spawn = Mathf.Min(1f, _spawn + dt / SpawnSeconds);
            _flash = Mathf.Max(0f, _flash - dt / FlashSeconds);
            _strike = Mathf.Min(1f, _strike + dt / 0.35f);
            _cast = Mathf.Min(1f, _cast + dt / 0.3f);
            if (_windupDuration > 0f)
            {
                _windup = Mathf.Min(1f, _windup + dt / _windupDuration);
            }

            float health = _enemy.CurrentHealth;
            if (health < _lastHealth - 0.01f)
            {
                _flash = 1f;
            }
            _lastHealth = health;

            Vector3 position = _enemy.transform.position;
            Vector3 moved = position - _lastPosition;
            moved.y = 0f;
            _lastPosition = position;
            float instant = dt > 0f ? moved.magnitude / dt : 0f;
            _speed = Mathf.Lerp(_speed, instant, 1f - Mathf.Exp(-dt * 10f));
            transform.position = new Vector3(position.x, 0f, position.z);

            if (_player != null)
            {
                Vector3 look = _player.position - position;
                look.y = 0f;
                if (look.sqrMagnitude > 0.001f)
                {
                    float target = Quaternion.LookRotation(look).eulerAngles.y;
                    float turnRate = _model == Model.Gargoyle || _model == Model.Warden ? 160f : 420f;
                    _yaw = Mathf.MoveTowardsAngle(_yaw, target, turnRate * dt);
                }
            }
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            Apply(dt);
        }

        private bool HostAlert()
        {
            if (_hostRenderer == null || _hostRenderer.sharedMaterial == null)
            {
                return false;
            }
            Color current = _hostRenderer.sharedMaterial.color;
            return Mathf.Abs(current.r - _hostBaseColor.r) + Mathf.Abs(current.g - _hostBaseColor.g) + Mathf.Abs(current.b - _hostBaseColor.b) > 0.05f;
        }

        private void Apply(float dt)
        {
            float spawnEase = 1f - Mathf.Pow(1f - _spawn, 3f);
            float height = _model == Model.Warden ? 3.6f : _model == Model.Gargoyle ? 2.2f : 1.2f;
            _rig.localPosition = new Vector3(0f, Mathf.Lerp(-height, 0f, spawnEase), 0f);
            _rig.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, spawnEase);

            float moving = Mathf.Clamp01(_speed / 3f);
            _gait += dt * (2f + _speed * 3.2f);
            bool alert = false;

            switch (_model)
            {
                case Model.Crawler:
                {
                    for (int i = 0; i < _legs.Count; i++)
                    {
                        float side = i < _legs.Count / 2 ? 1f : -1f;
                        float offset = (i % 3) * 2.1f + (side > 0 ? 0f : Mathf.PI);
                        float swing = Mathf.Sin(_gait * 2.4f + offset) * Mathf.Lerp(8f, 32f, moving);
                        float lift = Mathf.Max(0f, Mathf.Cos(_gait * 2.4f + offset)) * Mathf.Lerp(4f, 20f, moving);
                        _legs[i].localRotation = Quaternion.Euler(0f, swing, side * (35f - lift));
                    }
                    _rig.localPosition += Vector3.up * (Mathf.Abs(Mathf.Sin(_gait * 4.8f)) * 0.04f * moving);
                    break;
                }
                case Model.Caster:
                {
                    float hover = 0.15f + Mathf.Sin(_time * 2.2f) * 0.08f;
                    _rig.localPosition += Vector3.up * hover;
                    float pop = 1f + (1f - _cast) * 0.9f;
                    _orb.localPosition = new Vector3(Mathf.Sin(_time * 1.7f) * 0.1f, 1.35f + Mathf.Sin(_time * 3.1f) * 0.08f, 0.62f - (1f - _cast) * 0.25f);
                    _orb.localScale = Vector3.one * 0.3f * pop * (1f + Mathf.Sin(_time * 6f) * 0.06f);
                    _orb.Rotate(0f, 180f * dt, 90f * dt, Space.Self);
                    if (_offArm != null)
                    {
                        _offArm.localRotation = Quaternion.Euler(-55f - (1f - _cast) * 40f, 0f, 0f);
                    }
                    break;
                }
                case Model.Husk:
                {
                    alert = HostAlert();
                    float hop = Mathf.Abs(Mathf.Sin(_gait * 3.5f)) * 0.18f * moving;
                    _rig.localPosition += Vector3.up * hop;
                    float swell = alert ? 1.3f + Mathf.Sin(_time * 40f) * 0.06f : 1f + Mathf.Sin(_time * 5f) * 0.04f;
                    _rig.localScale *= swell;
                    _core.localRotation = Quaternion.Euler(_time * 120f, _time * 70f, 0f);
                    break;
                }
                case Model.Gargoyle:
                {
                    float breathe = Mathf.Sin(_time * 1.6f) * 0.03f;
                    _rig.localPosition += Vector3.up * (breathe + Mathf.Abs(Mathf.Sin(_gait * 1.6f)) * 0.06f * moving);
                    float flap = Mathf.Sin(_time * 2.4f) * 12f;
                    _wingLeft.localRotation = Quaternion.Euler(10f, -35f + flap, 25f);
                    _wingRight.localRotation = Quaternion.Euler(10f, 35f - flap, -25f);
                    _weaponArm.localRotation = Quaternion.Euler(WeaponPitch(20f, -150f, 70f), 0f, 0f);
                    _offArm.localRotation = Quaternion.Euler(15f + Mathf.Sin(_gait * 1.6f) * 18f * moving, 0f, 10f);
                    for (int i = 0; i < _legs.Count; i++)
                    {
                        _legs[i].localRotation = Quaternion.Euler(Mathf.Sin(_gait * 1.6f + i * Mathf.PI) * 22f * moving, 0f, 0f);
                    }
                    break;
                }
                case Model.Warden:
                {
                    _rig.localPosition += Vector3.up * (0.25f + Mathf.Sin(_time * 1.4f) * 0.12f);
                    _weaponArm.localRotation = Quaternion.Euler(WeaponPitch(35f, -160f, 80f), _windup > 0f && _windupDuration > 0f ? -30f * _windup : 0f, 0f);
                    _offArm.localRotation = Quaternion.Euler(-20f - _windup * 50f, 0f, 20f + _windup * 40f);
                    _halo.localRotation = Quaternion.Euler(0f, 0f, _time * (_phaseTwo ? 140f : 45f));
                    _runeDisc.localRotation = Quaternion.Euler(0f, -_time * (_phaseTwo ? 60f : 20f), 0f);
                    _runeDisc.position = new Vector3(transform.position.x, 0.03f, transform.position.z);
                    break;
                }
            }

            // Hit flash (white) and the husk's fuse (host tint): per-renderer property blocks while active.
            Color hostTint = _hostRenderer != null && _hostRenderer.sharedMaterial != null ? _hostRenderer.sharedMaterial.color : Color.white;
            float flash = _flash * _flash;
            if (flash > 0f || alert)
            {
                bool blink = alert && Mathf.Repeat(_time * 9f, 1f) < 0.5f;
                for (int i = 0; i < _renderers.Length; i++)
                {
                    Renderer renderer = _renderers[i];
                    renderer.GetPropertyBlock(_block);
                    Color baseColor = blink ? Color.Lerp(_baseColors[i], hostTint, 0.7f) : _baseColors[i];
                    _block.SetColor(PresentationAssets.BaseColor, Color.Lerp(baseColor, Color.white, flash));
                    Color emission = Color.Lerp(_baseEmission[i], new Color(2f, 2f, 2f), flash);
                    if (blink)
                    {
                        emission += hostTint * 3f;
                    }
                    _block.SetColor(PresentationAssets.EmissionColor, emission);
                    renderer.SetPropertyBlock(_block);
                }
                _blockApplied = true;
            }
            else if (_blockApplied)
            {
                foreach (Renderer renderer in _renderers)
                {
                    renderer.SetPropertyBlock(null);
                }
                _blockApplied = false;
                if (_phaseTwo)
                {
                    ApplyPhaseTwoTint(); // the flash cleared it
                }
            }
        }

        // Rest pitch, raised pitch at full wind-up, struck pitch right after the hit.
        private float WeaponPitch(float rest, float raised, float struck)
        {
            if (_strike < 1f)
            {
                float k = _strike;
                return k < 0.25f ? Mathf.Lerp(raised, struck, k / 0.25f) : Mathf.Lerp(struck, rest, (k - 0.25f) / 0.75f);
            }
            if (_windupDuration > 0f)
            {
                float k = 1f - Mathf.Pow(1f - _windup, 2f);
                return Mathf.Lerp(rest, raised, k);
            }
            return rest + Mathf.Sin(_time * 1.6f) * 4f;
        }

        private void HandleTelegraphPlaced(Telegraph telegraph)
        {
            if (telegraph.Damage <= 0f)
            {
                _windupDuration = Mathf.Max(0.1f, telegraph.Duration);
                _windup = 0f;
                return;
            }
            // Many meteors at once: keep the first wind-up.
            if (_windupDuration > 0f && _windup < 1f)
            {
                return;
            }
            _windupDuration = Mathf.Max(0.1f, telegraph.Duration);
            _windup = 0f;
        }

        private void HandleTelegraphRemoved(Telegraph telegraph)
        {
            if (_windupDuration <= 0f)
            {
                return;
            }
            _windupDuration = 0f;
            _windup = 0f;
            if (telegraph.Progress >= 1f)
            {
                _strike = 0f;
            }
        }

        private void HandleFired(Projectile projectile)
        {
            _cast = 0f;
        }

        private void HandlePhaseTwo()
        {
            _phaseTwo = true;
            ApplyPhaseTwoTint();
        }

        private void ApplyPhaseTwoTint()
        {
            if (_phaseRenderers == null)
            {
                return;
            }
            foreach (Renderer renderer in _phaseRenderers)
            {
                renderer.GetPropertyBlock(_block);
                _block.SetColor(PresentationAssets.BaseColor, new Color(1f, 0.3f, 0.35f));
                _block.SetColor(PresentationAssets.EmissionColor, new Color(6f, 0.6f, 1.2f));
                renderer.SetPropertyBlock(_block);
            }
        }

        // ------------------------------------------------------------------ models (feet at y = 0, facing +Z)

        private static Material Mat(string key, Color color, float smoothness = 0.3f, float metallic = 0f, Color? emission = null)
        {
            if (!Materials.TryGetValue(key, out Material material) || material == null)
            {
                material = PresentationAssets.LitMaterial(key, color, smoothness, metallic, emission);
                Materials[key] = material;
            }
            return material;
        }

        private Transform P(string name, Transform parent, PrimitiveType type, Material material, Vector3 position, Vector3 scale, Vector3 euler = default)
        {
            return PresentationAssets.Part(name, parent, type, material, position, scale, euler);
        }

        private void BuildCrawler()
        {
            Material shell = Mat("CrawlerShell", new Color(0.22f, 0.42f, 0.12f), 0.6f, 0.1f);
            Material belly = Mat("CrawlerBelly", new Color(0.45f, 0.7f, 0.2f), 0.3f);
            Material leg = Mat("CrawlerLeg", new Color(0.12f, 0.16f, 0.08f), 0.4f);
            Material eye = Mat("CrawlerEye", new Color(1f, 1f, 0.6f), 0.9f, 0f, new Color(4f, 3.2f, 0.6f));
            P("Belly", _rig, PrimitiveType.Sphere, belly, new Vector3(0f, 0.32f, -0.05f), new Vector3(0.8f, 0.42f, 1f));
            P("Shell", _rig, PrimitiveType.Sphere, shell, new Vector3(0f, 0.42f, -0.12f), new Vector3(0.86f, 0.38f, 0.95f));
            P("ShellRidge", _rig, PrimitiveType.Cube, shell, new Vector3(0f, 0.58f, -0.15f), new Vector3(0.12f, 0.12f, 0.75f));
            // Parts are never rotated under a non-uniformly scaled parent (that would skew them): heads are pivots.
            Transform head = PresentationAssets.Pivot("Head", _rig, new Vector3(0f, 0.36f, 0.45f));
            P("Skull", head, PrimitiveType.Sphere, belly, Vector3.zero, new Vector3(0.48f, 0.34f, 0.4f));
            P("EyeL", head, PrimitiveType.Sphere, eye, new Vector3(-0.15f, 0.085f, 0.22f), Vector3.one * 0.11f);
            P("EyeR", head, PrimitiveType.Sphere, eye, new Vector3(0.15f, 0.085f, 0.22f), Vector3.one * 0.11f);
            P("MandibleL", head, PrimitiveType.Cube, leg, new Vector3(-0.14f, -0.12f, 0.34f), new Vector3(0.08f, 0.06f, 0.28f), new Vector3(0f, 25f, 0f));
            P("MandibleR", head, PrimitiveType.Cube, leg, new Vector3(0.14f, -0.12f, 0.34f), new Vector3(0.08f, 0.06f, 0.28f), new Vector3(0f, -25f, 0f));
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? 1f : -1f;
                for (int i = 0; i < 3; i++)
                {
                    Transform pivot = PresentationAssets.Pivot($"Leg{side}{i}", _rig, new Vector3(0.3f * s, 0.32f, 0.25f - i * 0.25f));
                    P("Upper", pivot, PrimitiveType.Cube, leg, new Vector3(0.22f * s, 0.06f, 0f), new Vector3(0.42f, 0.07f, 0.07f));
                    P("Lower", pivot, PrimitiveType.Cube, leg, new Vector3(0.46f * s, -0.12f, 0f), new Vector3(0.07f, 0.36f, 0.07f), new Vector3(0f, 0f, 20f * s));
                    _legs.Add(pivot);
                }
            }
        }

        private void BuildCaster()
        {
            Material robe = Mat("CasterRobe", new Color(0.2f, 0.07f, 0.32f), 0.2f);
            Material trim = Mat("CasterTrim", new Color(0.55f, 0.35f, 0.9f), 0.6f, 0.4f);
            Material skin = Mat("CasterSkin", new Color(0.06f, 0.04f, 0.08f), 0.1f);
            Material glow = Mat("CasterGlow", new Color(0.9f, 0.6f, 1f), 0.9f, 0f, new Color(3.5f, 1.2f, 6f));
            P("RobeLow", _rig, PrimitiveType.Cylinder, robe, new Vector3(0f, 0.4f, 0f), new Vector3(0.95f, 0.4f, 0.95f));
            P("RobeHem", _rig, PrimitiveType.Cylinder, trim, new Vector3(0f, 0.06f, 0f), new Vector3(1f, 0.04f, 1f));
            P("Torso", _rig, PrimitiveType.Cylinder, robe, new Vector3(0f, 1.05f, 0f), new Vector3(0.62f, 0.3f, 0.62f));
            P("Belt", _rig, PrimitiveType.Cylinder, trim, new Vector3(0f, 0.8f, 0f), new Vector3(0.7f, 0.05f, 0.7f));
            P("ShoulderL", _rig, PrimitiveType.Sphere, trim, new Vector3(-0.36f, 1.3f, 0f), new Vector3(0.32f, 0.22f, 0.32f));
            P("ShoulderR", _rig, PrimitiveType.Sphere, trim, new Vector3(0.36f, 1.3f, 0f), new Vector3(0.32f, 0.22f, 0.32f));
            P("Hood", _rig, PrimitiveType.Sphere, robe, new Vector3(0f, 1.58f, -0.02f), new Vector3(0.52f, 0.56f, 0.52f));
            P("HoodTip", _rig, PrimitiveType.Cube, robe, new Vector3(0f, 1.9f, -0.14f), new Vector3(0.16f, 0.36f, 0.16f), new Vector3(-25f, 0f, 45f));
            P("Face", _rig, PrimitiveType.Sphere, skin, new Vector3(0f, 1.55f, 0.13f), new Vector3(0.38f, 0.4f, 0.32f));
            P("EyeL", _rig, PrimitiveType.Sphere, glow, new Vector3(-0.08f, 1.58f, 0.28f), Vector3.one * 0.07f);
            P("EyeR", _rig, PrimitiveType.Sphere, glow, new Vector3(0.08f, 1.58f, 0.28f), Vector3.one * 0.07f);
            _offArm = PresentationAssets.Pivot("CastArm", _rig, new Vector3(0.36f, 1.25f, 0.05f));
            P("Sleeve", _offArm, PrimitiveType.Cylinder, robe, new Vector3(0f, -0.3f, 0f), new Vector3(0.18f, 0.3f, 0.18f));
            P("Hand", _offArm, PrimitiveType.Sphere, skin, new Vector3(0f, -0.62f, 0f), Vector3.one * 0.14f);
            Transform otherArm = PresentationAssets.Pivot("OtherArm", _rig, new Vector3(-0.36f, 1.25f, 0.05f), new Vector3(-20f, 0f, -10f));
            P("Sleeve", otherArm, PrimitiveType.Cylinder, robe, new Vector3(0f, -0.3f, 0f), new Vector3(0.18f, 0.3f, 0.18f));
            _orb = P("Orb", _rig, PrimitiveType.Sphere, glow, new Vector3(0f, 1.35f, 0.62f), Vector3.one * 0.3f);
            P("OrbRing", _orb, PrimitiveType.Cylinder, trim, Vector3.zero, new Vector3(1.6f, 0.04f, 1.6f), new Vector3(70f, 0f, 0f));
        }

        private void BuildHusk()
        {
            Material core = Mat("HuskCore", new Color(1f, 0.6f, 0.2f), 0.8f, 0f, new Color(5f, 1.8f, 0.3f));
            Material rock = Mat("HuskRock", new Color(0.18f, 0.12f, 0.1f), 0.15f);
            Transform body = PresentationAssets.Pivot("Body", _rig, new Vector3(0f, 0.42f, 0f));
            _core = P("Core", body, PrimitiveType.Sphere, core, Vector3.zero, Vector3.one * 0.7f);
            var random = new System.Random(42);
            for (int i = 0; i < 12; i++)
            {
                Vector3 direction = new Vector3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f).normalized;
                Quaternion facing = Quaternion.LookRotation(direction);
                P($"Plate{i}", _core, PrimitiveType.Cube, rock, direction * 0.42f, new Vector3(0.55f, 0.55f, 0.22f), facing.eulerAngles);
            }
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f;
                Quaternion spin = Quaternion.Euler(Mathf.Sin(i) * 40f, angle, 0f);
                Vector3 direction = spin * Vector3.forward;
                P($"Spike{i}", _core, PrimitiveType.Cube, rock, direction * 0.55f, new Vector3(0.1f, 0.1f, 0.5f), Quaternion.LookRotation(direction).eulerAngles);
            }
        }

        private void BuildGargoyle()
        {
            Material stone = Mat("GargoyleStone", new Color(0.42f, 0.4f, 0.38f), 0.15f);
            Material darkStone = Mat("GargoyleDark", new Color(0.22f, 0.2f, 0.2f), 0.2f);
            Material lava = Mat("GargoyleLava", new Color(1f, 0.4f, 0.1f), 0.6f, 0f, new Color(4f, 1.2f, 0.2f));
            Material iron = Mat("GargoyleIron", new Color(0.3f, 0.28f, 0.3f), 0.7f, 0.9f);
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;
                Transform hip = PresentationAssets.Pivot($"Leg{side}", _rig, new Vector3(0.55f * s, 0.9f, -0.1f));
                P("Thigh", hip, PrimitiveType.Cube, darkStone, new Vector3(0f, -0.35f, 0f), new Vector3(0.55f, 0.75f, 0.6f));
                P("Foot", hip, PrimitiveType.Cube, darkStone, new Vector3(0f, -0.8f, 0.15f), new Vector3(0.6f, 0.22f, 0.85f));
                _legs.Add(hip);
            }
            P("Torso", _rig, PrimitiveType.Cube, stone, new Vector3(0f, 1.45f, 0f), new Vector3(1.7f, 1.1f, 1.1f), new Vector3(12f, 0f, 0f));
            P("Chest", _rig, PrimitiveType.Cube, darkStone, new Vector3(0f, 1.65f, 0.35f), new Vector3(1.3f, 0.6f, 0.6f), new Vector3(12f, 0f, 0f));
            P("Crack", _rig, PrimitiveType.Cube, lava, new Vector3(0f, 1.55f, 0.66f), new Vector3(0.12f, 0.6f, 0.05f), new Vector3(12f, 0f, 15f));
            Transform head = PresentationAssets.Pivot("Head", _rig, new Vector3(0f, 2.15f, 0.55f));
            P("Skull", head, PrimitiveType.Cube, stone, Vector3.zero, new Vector3(0.7f, 0.55f, 0.65f));
            P("EyeL", head, PrimitiveType.Cube, lava, new Vector3(-0.15f, 0.055f, 0.33f), new Vector3(0.14f, 0.07f, 0.07f));
            P("EyeR", head, PrimitiveType.Cube, lava, new Vector3(0.15f, 0.055f, 0.33f), new Vector3(0.14f, 0.07f, 0.07f));
            P("Jaw", head, PrimitiveType.Cube, darkStone, new Vector3(0f, -0.25f, 0.13f), new Vector3(0.56f, 0.17f, 0.46f));
            P("HornL", head, PrimitiveType.Cube, darkStone, new Vector3(-0.32f, 0.36f, -0.07f), new Vector3(0.13f, 0.5f, 0.13f), new Vector3(-30f, 0f, 30f));
            P("HornR", head, PrimitiveType.Cube, darkStone, new Vector3(0.32f, 0.36f, -0.07f), new Vector3(0.13f, 0.5f, 0.13f), new Vector3(-30f, 0f, -30f));
            _wingLeft = PresentationAssets.Pivot("WingL", _rig, new Vector3(-0.5f, 1.85f, -0.45f));
            P("Membrane", _wingLeft, PrimitiveType.Cube, darkStone, new Vector3(-0.9f, 0.2f, -0.1f), new Vector3(1.8f, 1.1f, 0.06f), new Vector3(0f, 0f, 15f));
            _wingRight = PresentationAssets.Pivot("WingR", _rig, new Vector3(0.5f, 1.85f, -0.45f));
            P("Membrane", _wingRight, PrimitiveType.Cube, darkStone, new Vector3(0.9f, 0.2f, -0.1f), new Vector3(1.8f, 1.1f, 0.06f), new Vector3(0f, 0f, -15f));
            _offArm = PresentationAssets.Pivot("ArmL", _rig, new Vector3(-1f, 1.8f, 0.2f));
            P("Arm", _offArm, PrimitiveType.Cube, stone, new Vector3(0f, -0.55f, 0f), new Vector3(0.45f, 1.1f, 0.45f));
            P("Fist", _offArm, PrimitiveType.Cube, darkStone, new Vector3(0f, -1.15f, 0.05f), new Vector3(0.55f, 0.45f, 0.55f));
            _weaponArm = PresentationAssets.Pivot("ArmR", _rig, new Vector3(1f, 1.8f, 0.2f));
            P("Arm", _weaponArm, PrimitiveType.Cube, stone, new Vector3(0f, -0.55f, 0f), new Vector3(0.45f, 1.1f, 0.45f));
            Transform hammer = PresentationAssets.Pivot("Hammer", _weaponArm, new Vector3(0f, -1.15f, 0.1f), new Vector3(90f, 0f, 0f));
            P("Handle", hammer, PrimitiveType.Cylinder, iron, new Vector3(0f, 0.6f, 0f), new Vector3(0.14f, 1f, 0.14f));
            P("Head", hammer, PrimitiveType.Cube, darkStone, new Vector3(0f, 1.6f, 0f), new Vector3(1.1f, 0.6f, 0.6f));
            P("Glow", hammer, PrimitiveType.Cube, lava, new Vector3(0f, 1.6f, 0f), new Vector3(1.14f, 0.12f, 0.64f));
        }

        private void BuildWarden()
        {
            Material robe = Mat("WardenRobe", new Color(0.08f, 0.03f, 0.16f), 0.25f);
            Material armor = Mat("WardenArmor", new Color(0.18f, 0.14f, 0.28f), 0.75f, 0.8f);
            Material gold = Mat("WardenGold", new Color(0.85f, 0.65f, 0.3f), 0.8f, 1f);
            Material glow = new Material(Mat("WardenGlow", new Color(0.8f, 0.6f, 1f), 0.9f, 0f, new Color(4f, 2f, 8f))); // per instance: phase two recolours it
            PresentationAssets.Own(glow);
            Material blade = Mat("WardenBlade", new Color(0.55f, 0.5f, 0.7f), 0.95f, 1f, new Color(0.6f, 0.3f, 1.5f));

            P("RobeLow", _rig, PrimitiveType.Cylinder, robe, new Vector3(0f, 0.75f, 0f), new Vector3(1.6f, 0.75f, 1.6f));
            P("RobeMid", _rig, PrimitiveType.Cylinder, robe, new Vector3(0f, 1.8f, 0f), new Vector3(1.15f, 0.45f, 1.15f));
            P("Hem", _rig, PrimitiveType.Cylinder, gold, new Vector3(0f, 0.08f, 0f), new Vector3(1.65f, 0.05f, 1.65f));
            P("Chest", _rig, PrimitiveType.Cube, armor, new Vector3(0f, 2.55f, 0.05f), new Vector3(1.25f, 0.9f, 0.75f));
            P("Sigil", _rig, PrimitiveType.Cube, glow, new Vector3(0f, 2.6f, 0.44f), new Vector3(0.18f, 0.45f, 0.05f), new Vector3(0f, 0f, 45f));
            P("PauldronL", _rig, PrimitiveType.Sphere, armor, new Vector3(-0.78f, 2.95f, 0f), new Vector3(0.7f, 0.45f, 0.7f));
            P("PauldronR", _rig, PrimitiveType.Sphere, armor, new Vector3(0.78f, 2.95f, 0f), new Vector3(0.7f, 0.45f, 0.7f));
            P("SpikeL", _rig, PrimitiveType.Cube, gold, new Vector3(-0.95f, 3.3f, 0f), new Vector3(0.12f, 0.6f, 0.12f), new Vector3(0f, 0f, 25f));
            P("SpikeR", _rig, PrimitiveType.Cube, gold, new Vector3(0.95f, 3.3f, 0f), new Vector3(0.12f, 0.6f, 0.12f), new Vector3(0f, 0f, -25f));
            P("Cape", _rig, PrimitiveType.Cube, robe, new Vector3(0f, 1.9f, -0.55f), new Vector3(1.5f, 2.4f, 0.08f), new Vector3(-8f, 0f, 0f));
            Transform head = PresentationAssets.Pivot("Head", _rig, new Vector3(0f, 3.35f, 0.05f));
            P("Helm", head, PrimitiveType.Sphere, armor, Vector3.zero, new Vector3(0.62f, 0.7f, 0.62f));
            Transform visor = P("Visor", head, PrimitiveType.Cube, glow, new Vector3(0f, 0.035f, 0.26f), new Vector3(0.44f, 0.07f, 0.12f));
            var phase = new List<Renderer> { visor.GetComponent<Renderer>() };
            for (int i = 0; i < 5; i++)
            {
                float angle = -60f + i * 30f;
                Quaternion around = Quaternion.Euler(0f, angle, 0f);
                Transform point = P($"Crown{i}", head, PrimitiveType.Cube, glow, around * new Vector3(0f, 0.38f, 0.2f),
                    new Vector3(0.07f, i == 2 ? 0.42f : 0.28f, 0.07f), new Vector3(-15f, angle, 0f));
                phase.Add(point.GetComponent<Renderer>());
            }
            _halo = PresentationAssets.Pivot("Halo", _rig, new Vector3(0f, 3.45f, -0.45f));
            for (int i = 0; i < 12; i++)
            {
                float angle = i * 30f * Mathf.Deg2Rad;
                Transform shard = P($"Shard{i}", _halo, PrimitiveType.Cube, glow, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.85f,
                    new Vector3(0.08f, 0.22f, 0.05f), new Vector3(0f, 0f, i * 30f + 90f));
                phase.Add(shard.GetComponent<Renderer>());
            }
            _offArm = PresentationAssets.Pivot("ArmL", _rig, new Vector3(-0.85f, 2.85f, 0.1f));
            P("Arm", _offArm, PrimitiveType.Cylinder, armor, new Vector3(0f, -0.55f, 0f), new Vector3(0.32f, 0.55f, 0.32f));
            P("Hand", _offArm, PrimitiveType.Sphere, glow, new Vector3(0f, -1.15f, 0f), Vector3.one * 0.3f);
            _weaponArm = PresentationAssets.Pivot("ArmR", _rig, new Vector3(0.85f, 2.85f, 0.1f));
            P("Arm", _weaponArm, PrimitiveType.Cylinder, armor, new Vector3(0f, -0.55f, 0f), new Vector3(0.32f, 0.55f, 0.32f));
            Transform sword = PresentationAssets.Pivot("Sword", _weaponArm, new Vector3(0f, -1.15f, 0.1f), new Vector3(90f, 0f, 0f));
            P("Grip", sword, PrimitiveType.Cylinder, gold, new Vector3(0f, 0f, 0f), new Vector3(0.12f, 0.3f, 0.12f));
            P("Guard", sword, PrimitiveType.Cube, gold, new Vector3(0f, 0.32f, 0f), new Vector3(0.9f, 0.12f, 0.2f));
            P("Blade", sword, PrimitiveType.Cube, blade, new Vector3(0f, 2.1f, 0f), new Vector3(0.38f, 3.4f, 0.08f));
            Transform edge = P("Edge", sword, PrimitiveType.Cube, glow, new Vector3(0f, 2.1f, 0f), new Vector3(0.08f, 3.45f, 0.1f));
            phase.Add(edge.GetComponent<Renderer>());
            _phaseRenderers = phase.ToArray();

            // Floor rune disc (additive, follows the boss on the floor).
            var disc = new GameObject("RuneDisc");
            disc.transform.SetParent(transform, false);
            disc.AddComponent<MeshFilter>().sharedMesh = PresentationAssets.FlatQuad;
            var renderer = disc.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuneMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            disc.transform.localScale = new Vector3(5.5f, 1f, 5.5f);
            _runeDisc = disc.transform;
        }

        private static Material RuneMaterial()
        {
            if (!Materials.TryGetValue("WardenRune", out Material material) || material == null)
            {
                material = PresentationAssets.ParticleMaterial("WardenRune", PresentationAssets.MakeRuneCircle(512), true, new Color(0.7f, 0.3f, 1f, 0.8f));
                Materials["WardenRune"] = material;
            }
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Materials.Clear();
        }
    }
}
