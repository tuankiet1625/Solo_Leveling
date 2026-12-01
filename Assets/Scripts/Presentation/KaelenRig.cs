// Presentation layer (graphics + animation): Kaelen's composite model, animated procedurally from gameplay state.
// The gameplay capsule keeps its collider and rotation; only its renderers are hidden.

using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace MicroArena.Presentation
{
    /// <summary>
    /// Kaelen's armoured swordsman model, a child of the gameplay capsule (which PlayerController turns to face).
    /// <code>
    /// Animation layers (all procedural, scaled time so hit-stop freezes them):
    ///   locomotion  leg / arm swing and bob from PlayerController.MoveDirection, cape sway
    ///   combo       3 swings timed on PlayerConfig.SwingDuration and SwingHitFraction:
    ///               1 horizontal slash, 2 diagonal slash, 3 forward thrust with a lunge; sword trail on the strike
    ///   dash        forward lean, tucked legs, fading afterimages
    ///   soul burst  hop and two-handed ground slam
    ///   hurt        red flash and recoil;  down: falls on his back;  revive: stands up with a golden glow
    /// </code>
    /// </summary>
    public sealed class KaelenRig : MonoBehaviour
    {
        private const float GhostInterval = 0.035f;

        private PlayerController _controller;
        private AutoAttack _attack;
        private Dash _dash;
        private Health _health;
        private SoulBurst _soulBurst;
        private PlayerConfig _config;

        private Transform _root;
        private Transform _hips;
        private Transform _torso;
        private Transform _head;
        private Transform _legL;
        private Transform _legR;
        private Transform _armL;
        private Transform _armR;
        private Transform _sword;
        private Transform _cape;
        private TrailRenderer _trail;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Material _ghostMaterial;

        private float _time;
        private float _gait;
        private float _swingTime = -1f;
        private int _swingStep;
        private float _burstTime = -1f;
        private float _hurt;
        private float _down;
        private float _revive;
        private float _ghostTimer;
        private float _lastHealth = -1f;
        private bool _blockApplied;

        /// <summary>Builds the model under <paramref name="controller"/>'s object and hides the capsule.</summary>
        public static KaelenRig Attach(PlayerController controller, AutoAttack attack, Dash dash, Health health, SoulBurst soulBurst)
        {
            var rig = controller.gameObject.AddComponent<KaelenRig>();
            rig._controller = controller;
            rig._attack = attack;
            rig._dash = dash;
            rig._health = health;
            rig._soulBurst = soulBurst;
            rig._config = controller.Config;
            rig.Build();
            rig.Subscribe();
            return rig;
        }

        private void OnDestroy()
        {
            if (_attack != null)
            {
                _attack.OnSwingStarted -= HandleSwing;
            }
            if (_soulBurst != null)
            {
                _soulBurst.OnBurst -= HandleBurst;
            }
            if (_health != null)
            {
                _health.OnHealthChanged -= HandleHealth;
                _health.OnRevived -= HandleRevived;
            }
        }

        private void Subscribe()
        {
            _attack.OnSwingStarted += HandleSwing;
            _soulBurst.OnBurst += HandleBurst;
            _health.OnHealthChanged += HandleHealth;
            _health.OnRevived += HandleRevived;
        }

        private void HandleSwing(int step)
        {
            _swingStep = step;
            _swingTime = 0f;
        }

        private void HandleBurst(int hits)
        {
            _burstTime = 0f;
        }

        private void HandleHealth(float current, float max)
        {
            if (_lastHealth >= 0f && current < _lastHealth - 0.01f)
            {
                _hurt = 1f;
            }
            if (current > _lastHealth + 0.01f && _lastHealth >= 0f && _health.IsAlive && _down > 0.5f)
            {
                _revive = 1f; // new run reset while lying down
            }
            _lastHealth = current;
        }

        private void HandleRevived()
        {
            _revive = 1f;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            _time += dt;
            Vector3 move = _controller.MoveDirection;
            bool dashing = _dash.IsDashing;
            bool moving = move.sqrMagnitude > 0.01f && !_controller.IsMovementLocked && _health.IsAlive;
            float speed = moving ? move.magnitude : 0f;
            _gait += dt * (speed > 0f ? 11f * speed : 1.5f);

            // Local move direction relative to facing (so legs step correctly when strafing while swinging).
            Vector3 localMove = transform.InverseTransformDirection(move);
            float forward = moving ? Mathf.Clamp(localMove.z, -1f, 1f) : 0f;
            float strafe = moving ? Mathf.Clamp(localMove.x, -1f, 1f) : 0f;

            // ---------------- locomotion
            float stride = Mathf.Sin(_gait) * 38f * speed;
            float bob = moving ? Mathf.Abs(Mathf.Sin(_gait)) * 0.08f : Mathf.Sin(_time * 2f) * 0.015f;
            Vector3 rootPosition = new Vector3(0f, -1f + bob, 0f);
            Quaternion rootRotation = Quaternion.Euler(forward * 6f * speed, 0f, -strafe * 6f);
            Quaternion legL = Quaternion.Euler(stride * Mathf.Sign(forward == 0f ? 1f : forward), 0f, strafe * 8f);
            Quaternion legR = Quaternion.Euler(-stride * Mathf.Sign(forward == 0f ? 1f : forward), 0f, strafe * 8f);
            Quaternion armL = Quaternion.Euler(-stride * 0.8f, 0f, -8f);
            Quaternion armR = Quaternion.Euler(stride * 0.6f - 15f, 0f, 10f);
            Quaternion torso = Quaternion.Euler(moving ? 6f : Mathf.Sin(_time * 2f) * 1.5f, Mathf.Sin(_gait) * 6f * speed, 0f);
            Quaternion sword = Quaternion.Euler(100f, 0f, 0f); // resting: blade held forward, tip slightly down
            bool trail = false;

            // ---------------- combo swings (override the right arm and the torso)
            if (_swingTime >= 0f && _config != null)
            {
                _swingTime += dt;
                float duration = Mathf.Max(0.05f, _config.SwingDuration);
                float hitAt = Mathf.Clamp(_config.SwingHitFraction, 0.1f, 0.9f);
                float t = _swingTime / duration;
                if (t >= 1.25f)
                {
                    _swingTime = -1f;
                }
                else
                {
                    SwingPose(_swingStep, t, hitAt, out Quaternion arm, out Quaternion body, out float lunge, out trail);
                    armR = arm;
                    torso = body;
                    sword = Quaternion.Euler(150f, 0f, 0f); // blade continues the arm, slightly raised
                    armL = Quaternion.Euler(-30f, 0f, -25f);
                    rootPosition += new Vector3(0f, 0f, lunge);
                }
            }

            // ---------------- dash
            if (dashing)
            {
                rootRotation = Quaternion.Euler(28f, 0f, 0f);
                legL = Quaternion.Euler(-50f, 0f, 0f);
                legR = Quaternion.Euler(30f, 0f, 0f);
                armL = Quaternion.Euler(50f, 0f, -20f);
                armR = Quaternion.Euler(60f, 0f, 20f);
                rootPosition.y = -1f + 0.1f;
                _ghostTimer -= dt;
                if (_ghostTimer <= 0f)
                {
                    _ghostTimer = GhostInterval;
                    SpawnGhost();
                }
            }

            // ---------------- soul burst: hop then slam
            if (_burstTime >= 0f)
            {
                _burstTime += dt;
                float t = _burstTime / 0.55f;
                if (t >= 1f)
                {
                    _burstTime = -1f;
                }
                else
                {
                    float hop = t < 0.35f ? Mathf.Sin(t / 0.35f * Mathf.PI * 0.5f) * 0.6f : Mathf.Lerp(0.6f, 0f, Mathf.Clamp01((t - 0.35f) / 0.15f));
                    rootPosition.y += hop;
                    float raise = t < 0.35f ? Mathf.Lerp(0f, -170f, t / 0.35f) : Mathf.Lerp(-170f, -35f, Mathf.Clamp01((t - 0.35f) / 0.12f));
                    armR = Quaternion.Euler(raise, 0f, 6f);
                    armL = Quaternion.Euler(raise, 0f, -6f);
                    sword = Quaternion.Euler(150f, 0f, 0f);
                    legL = Quaternion.Euler(-25f, 0f, 0f);
                    legR = Quaternion.Euler(25f, 0f, 0f);
                    trail = t > 0.3f && t < 0.6f;
                }
            }

            // ---------------- hurt recoil
            _hurt = Mathf.Max(0f, _hurt - dt / 0.25f);
            if (_hurt > 0f)
            {
                rootRotation *= Quaternion.Euler(-14f * _hurt, 0f, 0f);
            }

            // ---------------- down / revive
            float downTarget = _health.IsAlive ? 0f : 1f;
            _down = Mathf.MoveTowards(_down, downTarget, dt * (downTarget > _down ? 2.5f : 1.8f));
            if (_down > 0f)
            {
                float k = Mathf.SmoothStep(0f, 1f, _down);
                rootRotation = Quaternion.Slerp(rootRotation, Quaternion.Euler(-82f, 0f, 0f), k);
                rootPosition = Vector3.Lerp(rootPosition, new Vector3(0f, -0.82f, -0.6f), k);
                armR = Quaternion.Slerp(armR, Quaternion.Euler(-150f, 0f, 30f), k);
                armL = Quaternion.Slerp(armL, Quaternion.Euler(-150f, 0f, -30f), k);
            }
            _revive = Mathf.Max(0f, _revive - dt / 1.2f);

            // ---------------- apply
            _root.localPosition = rootPosition;
            _root.localRotation = rootRotation;
            _legL.localRotation = legL;
            _legR.localRotation = legR;
            _armL.localRotation = armL;
            _armR.localRotation = armR;
            _torso.localRotation = torso;
            _sword.localRotation = sword;
            _head.localRotation = Quaternion.Euler(Mathf.Sin(_time * 1.3f) * 2f, Mathf.Sin(_time * 0.7f) * 4f, 0f);
            _cape.localRotation = Quaternion.Euler(12f + speed * 25f + (dashing ? 35f : 0f) + Mathf.Sin(_time * 3f) * 3f, 0f, 0f);
            _trail.emitting = trail;
            ApplyTint();
        }

        // Pose of the sword arm through one swing. t: 0..1 over the swing (and a little after), hit at hitAt.
        private static void SwingPose(int step, float t, float hitAt, out Quaternion arm, out Quaternion body, out float lunge, out bool trail)
        {
            float windEnd = hitAt * 0.75f;
            float strikeEnd = Mathf.Min(1f, hitAt + 0.18f);
            Vector3 rest = new Vector3(-15f, 0f, 10f);
            Vector3 from;
            Vector3 to;
            float twistFrom;
            float twistTo;
            float lungeAmount = 0f;
            switch (step)
            {
                case 0: // horizontal slash: right to left
                    from = new Vector3(-90f, 115f, 0f);
                    to = new Vector3(-90f, -95f, 0f);
                    twistFrom = 35f;
                    twistTo = -40f;
                    break;
                case 1: // diagonal slash: high right to low left
                    from = new Vector3(-165f, 60f, 30f);
                    to = new Vector3(-25f, -70f, -20f);
                    twistFrom = 25f;
                    twistTo = -30f;
                    break;
                default: // thrust: pull back, then stab straight ahead with a lunge
                    from = new Vector3(-60f, 35f, 0f);
                    to = new Vector3(-90f, 0f, 0f);
                    twistFrom = 30f;
                    twistTo = -5f;
                    lungeAmount = 0.55f;
                    break;
            }

            Vector3 euler;
            float twist;
            lunge = 0f;
            if (t < windEnd)
            {
                float k = Ease(t / windEnd);
                euler = LerpEuler(rest, from, k);
                twist = Mathf.Lerp(0f, twistFrom, k);
                lunge = -lungeAmount * 0.25f * k;
                trail = false;
            }
            else if (t < strikeEnd)
            {
                float k = Mathf.Clamp01((t - windEnd) / (strikeEnd - windEnd));
                k = 1f - Mathf.Pow(1f - k, 3f);
                euler = LerpEuler(from, to, k);
                twist = Mathf.Lerp(twistFrom, twistTo, k);
                lunge = Mathf.Lerp(-lungeAmount * 0.25f, lungeAmount, k);
                trail = true;
            }
            else
            {
                float k = Ease(Mathf.Clamp01((t - strikeEnd) / Mathf.Max(0.05f, 1.25f - strikeEnd)));
                euler = LerpEuler(to, rest, k);
                twist = Mathf.Lerp(twistTo, 0f, k);
                lunge = Mathf.Lerp(lungeAmount, 0f, k);
                trail = k < 0.15f;
            }
            arm = Quaternion.Euler(euler);
            body = Quaternion.Euler(4f, twist, 0f);
        }

        private static Vector3 LerpEuler(Vector3 a, Vector3 b, float k)
        {
            return new Vector3(Mathf.Lerp(a.x, b.x, k), Mathf.Lerp(a.y, b.y, k), Mathf.Lerp(a.z, b.z, k));
        }

        private static float Ease(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        private void ApplyTint()
        {
            float hurt = _hurt * _hurt;
            float revive = _revive;
            bool invulnerable = _health.IsAlive && _health.IsInvulnerable && !_dash.IsDashing && Mathf.Repeat(_time * 10f, 1f) < 0.35f;
            if (hurt <= 0.001f && revive <= 0.001f && !invulnerable)
            {
                if (_blockApplied)
                {
                    foreach (Renderer renderer in _renderers)
                    {
                        renderer.SetPropertyBlock(null);
                    }
                    _blockApplied = false;
                }
                return;
            }
            Color emission = new Color(3f, 0.3f, 0.3f) * hurt + new Color(2.5f, 1.8f, 0.6f) * revive + (invulnerable ? new Color(0.6f, 0.6f, 0.9f) : Color.black);
            _block.SetColor(PresentationAssets.EmissionColor, emission);
            foreach (Renderer renderer in _renderers)
            {
                renderer.SetPropertyBlock(_block);
            }
            _blockApplied = true;
        }

        private void SpawnGhost()
        {
            GameObject ghost = Instantiate(_root.gameObject, _root.position, _root.rotation);
            ghost.name = "KaelenGhost";
            ghost.transform.localScale = _root.lossyScale;
            foreach (TrailRenderer trail in ghost.GetComponentsInChildren<TrailRenderer>())
            {
                Destroy(trail);
            }
            foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterial = _ghostMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.SetPropertyBlock(null);
            }
            ghost.AddComponent<GhostFade>().Begin(0.28f, new Color(0.35f, 0.6f, 1f, 0.5f));
        }

        // ------------------------------------------------------------------ model (feet at the capsule bottom, facing +Z)

        private void Build()
        {
            // Hide the gameplay capsule and its facing marker.
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
            {
                renderer.enabled = false;
            }

            Material steel = PresentationAssets.LitMaterial("KaelenSteel", new Color(0.62f, 0.66f, 0.74f), 0.8f, 0.9f, Color.black);
            Material darkSteel = PresentationAssets.LitMaterial("KaelenDarkSteel", new Color(0.16f, 0.18f, 0.24f), 0.7f, 0.8f, Color.black);
            Material cloth = PresentationAssets.LitMaterial("KaelenCloth", new Color(0.1f, 0.22f, 0.55f), 0.2f, 0f, Color.black);
            Material leather = PresentationAssets.LitMaterial("KaelenLeather", new Color(0.22f, 0.15f, 0.1f), 0.3f, 0f, Color.black);
            Material skin = PresentationAssets.LitMaterial("KaelenSkin", new Color(0.85f, 0.68f, 0.55f), 0.3f, 0f, Color.black);
            Material glow = PresentationAssets.LitMaterial("KaelenGlow", new Color(0.5f, 0.85f, 1f), 0.9f, 0f, new Color(1.2f, 3.5f, 6f));
            Material blade = PresentationAssets.LitMaterial("KaelenBlade", new Color(0.8f, 0.88f, 1f), 0.95f, 1f, new Color(0.15f, 0.5f, 1.2f));
            _ghostMaterial = PresentationAssets.ParticleMaterial("KaelenGhost", Texture2D.whiteTexture, true, new Color(0.35f, 0.6f, 1f, 0.5f));

            _root = PresentationAssets.Pivot("KaelenModel", transform, new Vector3(0f, -1f, 0f));
            _hips = PresentationAssets.Pivot("Hips", _root, new Vector3(0f, 0.95f, 0f));
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;
                Transform leg = PresentationAssets.Pivot(side == 0 ? "LegL" : "LegR", _hips, new Vector3(0.17f * s, 0f, 0f));
                PresentationAssets.Part("Thigh", leg, PrimitiveType.Capsule, cloth, new Vector3(0f, -0.25f, 0f), new Vector3(0.22f, 0.27f, 0.22f));
                PresentationAssets.Part("Greave", leg, PrimitiveType.Cube, steel, new Vector3(0f, -0.62f, 0.02f), new Vector3(0.2f, 0.36f, 0.22f));
                PresentationAssets.Part("Boot", leg, PrimitiveType.Cube, darkSteel, new Vector3(0f, -0.88f, 0.06f), new Vector3(0.22f, 0.14f, 0.34f));
                if (side == 0)
                {
                    _legL = leg;
                }
                else
                {
                    _legR = leg;
                }
            }
            PresentationAssets.Part("Belt", _hips, PrimitiveType.Cylinder, leather, new Vector3(0f, 0.05f, 0f), new Vector3(0.5f, 0.06f, 0.36f));
            PresentationAssets.Part("Tasset", _hips, PrimitiveType.Cube, cloth, new Vector3(0f, -0.12f, 0.12f), new Vector3(0.4f, 0.3f, 0.08f), new Vector3(-8f, 0f, 0f));

            _torso = PresentationAssets.Pivot("Torso", _hips, new Vector3(0f, 0.08f, 0f));
            PresentationAssets.Part("Chest", _torso, PrimitiveType.Cube, steel, new Vector3(0f, 0.32f, 0f), new Vector3(0.52f, 0.5f, 0.32f));
            PresentationAssets.Part("Abdomen", _torso, PrimitiveType.Cube, darkSteel, new Vector3(0f, 0.05f, 0f), new Vector3(0.44f, 0.16f, 0.28f));
            PresentationAssets.Part("Gem", _torso, PrimitiveType.Sphere, glow, new Vector3(0f, 0.36f, 0.17f), Vector3.one * 0.09f);
            PresentationAssets.Part("PauldronL", _torso, PrimitiveType.Sphere, darkSteel, new Vector3(-0.33f, 0.55f, 0f), new Vector3(0.28f, 0.2f, 0.3f));
            PresentationAssets.Part("PauldronR", _torso, PrimitiveType.Sphere, darkSteel, new Vector3(0.33f, 0.55f, 0f), new Vector3(0.28f, 0.2f, 0.3f));

            _cape = PresentationAssets.Pivot("Cape", _torso, new Vector3(0f, 0.55f, -0.17f));
            PresentationAssets.Part("Cloth", _cape, PrimitiveType.Cube, cloth, new Vector3(0f, -0.45f, 0f), new Vector3(0.5f, 0.9f, 0.04f));

            _head = PresentationAssets.Pivot("Head", _torso, new Vector3(0f, 0.68f, 0f));
            PresentationAssets.Part("Neck", _head, PrimitiveType.Cylinder, skin, new Vector3(0f, -0.04f, 0f), new Vector3(0.14f, 0.06f, 0.14f));
            PresentationAssets.Part("Helmet", _head, PrimitiveType.Sphere, steel, new Vector3(0f, 0.17f, 0f), new Vector3(0.32f, 0.34f, 0.34f));
            PresentationAssets.Part("Visor", _head, PrimitiveType.Cube, glow, new Vector3(0f, 0.17f, 0.15f), new Vector3(0.24f, 0.05f, 0.06f));
            PresentationAssets.Part("Crest", _head, PrimitiveType.Cube, cloth, new Vector3(0f, 0.36f, -0.02f), new Vector3(0.05f, 0.12f, 0.3f));

            _armL = PresentationAssets.Pivot("ArmL", _torso, new Vector3(-0.34f, 0.5f, 0f));
            PresentationAssets.Part("Upper", _armL, PrimitiveType.Capsule, cloth, new Vector3(0f, -0.18f, 0f), new Vector3(0.15f, 0.2f, 0.15f));
            PresentationAssets.Part("Bracer", _armL, PrimitiveType.Cube, steel, new Vector3(0f, -0.45f, 0f), new Vector3(0.15f, 0.26f, 0.15f));
            PresentationAssets.Part("Hand", _armL, PrimitiveType.Sphere, leather, new Vector3(0f, -0.62f, 0f), Vector3.one * 0.12f);

            _armR = PresentationAssets.Pivot("ArmR", _torso, new Vector3(0.34f, 0.5f, 0f));
            PresentationAssets.Part("Upper", _armR, PrimitiveType.Capsule, cloth, new Vector3(0f, -0.18f, 0f), new Vector3(0.15f, 0.2f, 0.15f));
            PresentationAssets.Part("Bracer", _armR, PrimitiveType.Cube, steel, new Vector3(0f, -0.45f, 0f), new Vector3(0.15f, 0.26f, 0.15f));
            PresentationAssets.Part("Hand", _armR, PrimitiveType.Sphere, leather, new Vector3(0f, -0.62f, 0f), Vector3.one * 0.12f);

            // Sword in the right hand; its local -Y runs along the arm, so pitch 90 points the blade out of the fist.
            _sword = PresentationAssets.Pivot("Sword", _armR, new Vector3(0f, -0.64f, 0f), new Vector3(70f, 0f, 0f));
            PresentationAssets.Part("Grip", _sword, PrimitiveType.Cylinder, leather, new Vector3(0f, 0f, 0f), new Vector3(0.06f, 0.12f, 0.06f));
            PresentationAssets.Part("Pommel", _sword, PrimitiveType.Sphere, steel, new Vector3(0f, -0.14f, 0f), Vector3.one * 0.08f);
            PresentationAssets.Part("Guard", _sword, PrimitiveType.Cube, darkSteel, new Vector3(0f, 0.13f, 0f), new Vector3(0.36f, 0.05f, 0.08f));
            PresentationAssets.Part("Blade", _sword, PrimitiveType.Cube, blade, new Vector3(0f, 0.75f, 0f), new Vector3(0.1f, 1.2f, 0.025f));
            Transform tip = PresentationAssets.Pivot("Tip", _sword, new Vector3(0f, 1.35f, 0f));

            // Sword trail: emitted only during the strike window.
            _trail = tip.gameObject.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = PresentationAssets.ParticleMaterial("KaelenTrail", PresentationAssets.SoftDot, true);
            _trail.time = 0.14f;
            _trail.minVertexDistance = 0.04f;
            _trail.widthMultiplier = 1f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.9f), new Keyframe(1f, 0.05f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(0.75f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.25f, 0.45f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            _trail.colorGradient = gradient;
            _trail.shadowCastingMode = ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            _trail.emitting = false;
            _trail.alignment = LineAlignment.View;

            // Small cool rim light so Kaelen reads against the dark arena.
            var lightObject = new GameObject("KaelenLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 1.6f, -0.6f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.45f, 0.65f, 1f);
            light.range = 5f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;

            _renderers = _root.GetComponentsInChildren<Renderer>();
            _block = new MaterialPropertyBlock();
        }
    }

    /// <summary>Fades an afterimage (all its renderers share one additive material) and destroys it.</summary>
    public sealed class GhostFade : MonoBehaviour
    {
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private float _seconds;
        private float _elapsed;
        private Color _color;

        /// <summary>Starts the fade.</summary>
        public void Begin(float seconds, Color color)
        {
            _renderers = GetComponentsInChildren<Renderer>();
            _block = new MaterialPropertyBlock();
            _seconds = seconds;
            _color = color;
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
            Color color = _color;
            color.a *= 1f - t;
            _block.SetColor(PresentationAssets.BaseColor, color);
            foreach (Renderer renderer in _renderers)
            {
                renderer.SetPropertyBlock(_block);
            }
        }
    }
}
