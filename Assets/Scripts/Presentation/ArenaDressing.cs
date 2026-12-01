// Presentation layer (graphics): dresses the blockout arena at runtime. Floor / wall boxes keep their transforms and
// colliders; only their materials change, and every added object is visual only (no colliders).

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MicroArena.Presentation
{
    /// <summary>
    /// "Đấu Trường Hư Vô" look: tiled stone floor with glowing grout, a slowly turning rune circle at the centre, dark
    /// stone walls with a glowing rim, fire braziers on pillars at the corners and wall midpoints, floating rocks in the
    /// void outside, drifting embers, purple fog, and a URP post-processing volume (bloom, vignette, ACES tonemapping,
    /// colour grading). Arena size is read from the floor box, so it follows the WaveConfig used by the builder.
    /// </summary>
    public sealed class ArenaDressing : MonoBehaviour
    {
        private const string FloorName = "Floor";
        private static readonly string[] WallNames = { "Wall North", "Wall South", "Wall East", "Wall West" };

        private Camera _camera;
        private Transform _runeCircle;
        private Light[] _fireLights;
        private float[] _fireSeeds;
        private Volume _volume;
        private VolumeProfile _profile;

        /// <summary>Injects the camera (post-processing is enabled on it).</summary>
        public void Configure(Camera camera)
        {
            _camera = camera;
        }

        private void Start()
        {
            GameObject floor = GameObject.Find(FloorName);
            if (floor == null)
            {
                Debug.LogWarning("ArenaDressing: no 'Floor' object; arena left undressed.");
                return;
            }
            Bounds bounds = floor.GetComponent<Renderer>().bounds;
            float size = Mathf.Min(bounds.size.x, bounds.size.z);
            float half = size * 0.5f;
            float wallHeight = 2f;

            DressFloor(floor, size);
            foreach (string wallName in WallNames)
            {
                GameObject wall = GameObject.Find(wallName);
                if (wall != null)
                {
                    wallHeight = DressWall(wall);
                }
            }
            BuildRuneCircle(size);
            BuildPillars(half, wallHeight);
            BuildVoid(half);
            BuildEmbers(size);
            SetupLighting();
            SetupPostProcessing();
        }

        private void OnDestroy()
        {
            if (_profile != null)
            {
                Destroy(_profile);
            }
        }

        private void Update()
        {
            if (_runeCircle != null)
            {
                _runeCircle.Rotate(0f, 6f * Time.deltaTime, 0f, Space.World);
            }
            if (_fireLights != null)
            {
                float t = Time.time;
                for (int i = 0; i < _fireLights.Length; i++)
                {
                    float seed = _fireSeeds[i];
                    float flicker = 0.75f + 0.25f * Mathf.PerlinNoise(t * 6f + seed, seed * 3f);
                    _fireLights[i].intensity = 6f * flicker;
                }
            }
        }

        private static void DressFloor(GameObject floor, float size)
        {
            PresentationAssets.MakeStoneTiles(512, 4, new Color(0.23f, 0.22f, 0.27f), new Color(0.06f, 0.05f, 0.08f),
                out Texture2D albedo, out Texture2D emission);
            Material material = PresentationAssets.LitMaterial("ArenaFloor", Color.white, 0.25f, 0f,
                new Color(0.35f, 0.12f, 0.75f), albedo, emission);
            float tiling = size / 6f; // one texture = 4 x 4 slabs of 1.5 m
            material.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            material.mainTextureScale = new Vector2(tiling, tiling);
            var renderer = floor.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        private static float DressWall(GameObject wall)
        {
            PresentationAssets.MakeStoneTiles(256, 2, new Color(0.17f, 0.15f, 0.2f), new Color(0.05f, 0.04f, 0.06f),
                out Texture2D albedo, out Texture2D emission);
            Bounds bounds = wall.GetComponent<Renderer>().bounds;
            float length = Mathf.Max(bounds.size.x, bounds.size.z);
            Material material = PresentationAssets.LitMaterial("ArenaWall", Color.white, 0.15f, 0f, new Color(0.12f, 0.04f, 0.25f), albedo, emission);
            material.SetTextureScale("_BaseMap", new Vector2(length / 3f, bounds.size.y / 3f));
            material.mainTextureScale = new Vector2(length / 3f, bounds.size.y / 3f);
            wall.GetComponent<Renderer>().sharedMaterial = material;

            // Glowing rim along the top edge, and a darker coping stone.
            Material rim = PresentationAssets.LitMaterial("ArenaRim", new Color(0.6f, 0.3f, 1f), 0.8f, 0f, new Color(2.2f, 0.7f, 4.5f));
            Material coping = PresentationAssets.LitMaterial("ArenaCoping", new Color(0.1f, 0.09f, 0.13f), 0.4f);
            Vector3 top = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            var holder = new GameObject($"{wall.name} Trim").transform;
            PresentationAssets.Part("Coping", holder, PrimitiveType.Cube, coping, top + Vector3.up * 0.1f,
                new Vector3(bounds.size.x + 0.2f, 0.2f, bounds.size.z + 0.2f));
            PresentationAssets.Part("Rim", holder, PrimitiveType.Cube, rim, top + Vector3.up * 0.22f,
                new Vector3(bounds.size.x * (bounds.size.x > bounds.size.z ? 1f : 0.35f), 0.05f, bounds.size.z * (bounds.size.z > bounds.size.x ? 1f : 0.35f)), default, false);
            return bounds.size.y;
        }

        private void BuildRuneCircle(float size)
        {
            Texture2D texture = PresentationAssets.MakeRuneCircle(1024);
            Material material = PresentationAssets.ParticleMaterial("ArenaRunes", texture, true, new Color(0.55f, 0.25f, 1f, 0.55f));
            var go = new GameObject("RuneCircle");
            go.transform.position = new Vector3(0f, 0.012f, 0f);
            go.transform.localScale = new Vector3(size * 0.45f, 1f, size * 0.45f);
            go.AddComponent<MeshFilter>().sharedMesh = PresentationAssets.FlatQuad;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _runeCircle = go.transform;

            // A faint second ring turning the other way for depth.
            var outer = new GameObject("RuneCircleOuter");
            outer.transform.SetParent(go.transform, false);
            outer.transform.localScale = new Vector3(1.9f, 1f, 1.9f);
            outer.transform.localRotation = Quaternion.Euler(0f, 15f, 0f);
            outer.transform.localPosition = new Vector3(0f, -0.002f, 0f);
            outer.AddComponent<MeshFilter>().sharedMesh = PresentationAssets.FlatQuad;
            var outerRenderer = outer.AddComponent<MeshRenderer>();
            outerRenderer.sharedMaterial = PresentationAssets.ParticleMaterial("ArenaRunesOuter", texture, true, new Color(0.35f, 0.15f, 0.8f, 0.22f));
            outerRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildPillars(float half, float wallHeight)
        {
            Material stone = PresentationAssets.LitMaterial("PillarStone", new Color(0.2f, 0.18f, 0.24f), 0.2f);
            Material trim = PresentationAssets.LitMaterial("PillarTrim", new Color(0.5f, 0.42f, 0.3f), 0.7f, 0.8f);
            Material coal = PresentationAssets.LitMaterial("PillarCoal", new Color(1f, 0.45f, 0.1f), 0.5f, 0f, new Color(5f, 1.5f, 0.2f));
            Material fireMaterial = PresentationAssets.ParticleMaterial("Fire", PresentationAssets.SoftDot, true);
            Vector3[] spots =
            {
                new Vector3(-half, 0f, -half), new Vector3(half, 0f, -half), new Vector3(-half, 0f, half), new Vector3(half, 0f, half),
                new Vector3(0f, 0f, -half), new Vector3(0f, 0f, half), new Vector3(-half, 0f, 0f), new Vector3(half, 0f, 0f),
            };
            _fireLights = new Light[spots.Length];
            _fireSeeds = new float[spots.Length];
            float height = wallHeight + 1.6f;
            for (int i = 0; i < spots.Length; i++)
            {
                var pillar = new GameObject($"Pillar{i}").transform;
                pillar.position = spots[i];
                bool corner = i < 4;
                float radius = corner ? 1.3f : 0.9f;
                PresentationAssets.Part("Base", pillar, PrimitiveType.Cube, trim, new Vector3(0f, 0.2f, 0f), new Vector3(radius * 1.25f, 0.4f, radius * 1.25f));
                PresentationAssets.Part("Shaft", pillar, PrimitiveType.Cylinder, stone, new Vector3(0f, height * 0.5f, 0f), new Vector3(radius, height * 0.5f, radius));
                PresentationAssets.Part("Capital", pillar, PrimitiveType.Cube, trim, new Vector3(0f, height, 0f), new Vector3(radius * 1.3f, 0.25f, radius * 1.3f));
                PresentationAssets.Part("Bowl", pillar, PrimitiveType.Cylinder, stone, new Vector3(0f, height + 0.3f, 0f), new Vector3(radius * 1.1f, 0.18f, radius * 1.1f));
                PresentationAssets.Part("Coals", pillar, PrimitiveType.Sphere, coal, new Vector3(0f, height + 0.45f, 0f), new Vector3(radius * 0.9f, 0.2f, radius * 0.9f), default, false);

                ParticleSystem fire = Fire(pillar, fireMaterial, new Vector3(0f, height + 0.5f, 0f), radius * 0.35f);
                fire.Play();

                var lightObject = new GameObject("FireLight");
                lightObject.transform.SetParent(pillar, false);
                lightObject.transform.localPosition = new Vector3(0f, height + 1.2f, 0f);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.55f, 0.25f);
                light.range = corner ? 16f : 12f;
                light.intensity = 6f;
                light.shadows = LightShadows.None;
                _fireLights[i] = light;
                _fireSeeds[i] = i * 7.3f;
            }
        }

        private static ParticleSystem Fire(Transform parent, Material material, Vector3 localPosition, float radius)
        {
            var go = new GameObject("Fire");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.3f, 0.05f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 120;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 45f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.1f), 0.5f), new GradientColorKey(new Color(0.4f, 0.1f, 0.3f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(gradient);
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(true);
            return system;
        }

        private static void BuildVoid(float half)
        {
            // Deep "abyss" plane far below, and broken rocks floating in the void around the arena.
            Material abyss = PresentationAssets.LitMaterial("Abyss", new Color(0.02f, 0.01f, 0.04f), 0f, 0f, new Color(0.05f, 0.01f, 0.12f));
            var abyssPlane = PresentationAssets.Part("Abyss", null, PrimitiveType.Cube, abyss, new Vector3(0f, -14f, 0f), new Vector3(400f, 1f, 400f), default, false);
            abyssPlane.GetComponent<Renderer>().receiveShadows = false;

            Material rock = PresentationAssets.LitMaterial("VoidRock", new Color(0.13f, 0.11f, 0.16f), 0.15f);
            Material crystal = PresentationAssets.LitMaterial("VoidCrystal", new Color(0.6f, 0.3f, 1f), 0.9f, 0f, new Color(2f, 0.6f, 4.5f));
            var random = new System.Random(77);
            var holder = new GameObject("VoidRocks").transform;
            for (int i = 0; i < 34; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float distance = half + 4f + (float)random.NextDouble() * 22f;
                var position = new Vector3(Mathf.Cos(angle) * distance, -2f - (float)random.NextDouble() * 9f, Mathf.Sin(angle) * distance);
                float scale = 1f + (float)random.NextDouble() * 3.5f;
                var euler = new Vector3((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f);
                Transform chunk = PresentationAssets.Part($"Rock{i}", holder, PrimitiveType.Cube, rock, position,
                    new Vector3(scale, scale * 0.6f, scale * 0.8f), euler);
                chunk.gameObject.AddComponent<FloatingRock>().Init((float)random.NextDouble() * 10f, 0.2f + (float)random.NextDouble() * 0.4f);
                if (i % 3 == 0)
                {
                    PresentationAssets.Part("Crystal", chunk, PrimitiveType.Cube, crystal, new Vector3(0f, 0.6f, 0f), new Vector3(0.18f, 0.9f, 0.18f), new Vector3(0f, 0f, 20f), false);
                }
            }
        }

        private static void BuildEmbers(float size)
        {
            var go = new GameObject("Embers");
            go.SetActive(false);
            go.transform.position = new Vector3(0f, 0.2f, 0f);
            var system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.45f, 1f), new Color(1f, 0.6f, 0.3f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 220;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 28f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.rotation = new Vector3(-90f, 0f, 0f); // emit upwards; after this rotation local Z is world up
            shape.scale = new Vector3(size + 8f, size + 8f, 0.2f);
            ParticleSystem.NoiseModule noise = system.noise;
            noise.enabled = true;
            noise.strength = 0.4f;
            noise.frequency = 0.3f;
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(gradient);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = PresentationAssets.ParticleMaterial("Embers", PresentationAssets.Spark, true);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(true);
        }

        private void SetupLighting()
        {
            GameObject sunObject = GameObject.Find("Directional Light"); // created by ArenaSceneBuilder
            Light sun = sunObject != null ? sunObject.GetComponent<Light>() : null;
            if (sun != null)
            {
                sun.color = new Color(0.72f, 0.7f, 0.95f);
                sun.intensity = 0.85f;
                sun.shadowStrength = 0.75f;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.22f, 0.18f, 0.35f);
            RenderSettings.ambientEquatorColor = new Color(0.14f, 0.1f, 0.2f);
            RenderSettings.ambientGroundColor = new Color(0.06f, 0.04f, 0.08f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.05f, 0.02f, 0.09f);
            RenderSettings.fogStartDistance = 22f;
            RenderSettings.fogEndDistance = 60f;
            if (_camera != null)
            {
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = new Color(0.03f, 0.01f, 0.06f);
            }
        }

        private void SetupPostProcessing()
        {
            if (_camera != null)
            {
                UniversalAdditionalCameraData data = _camera.GetUniversalAdditionalCameraData();
                if (data != null)
                {
                    data.renderPostProcessing = true;
                }
            }
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            Bloom bloom = _profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.9f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(new Color(1f, 0.92f, 1f));
            Vignette vignette = _profile.Add<Vignette>(true);
            vignette.intensity.Override(0.38f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0.05f, 0f, 0.08f));
            Tonemapping tonemapping = _profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);
            ColorAdjustments colour = _profile.Add<ColorAdjustments>(true);
            colour.postExposure.Override(0.35f);
            colour.contrast.Override(12f);
            colour.saturation.Override(8f);
            colour.colorFilter.Override(new Color(1f, 0.97f, 1f));

            var go = new GameObject("PostProcessVolume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 10f;
            _volume.sharedProfile = _profile;
        }
    }

    /// <summary>Slow bob and spin of a rock floating in the void.</summary>
    public sealed class FloatingRock : MonoBehaviour
    {
        private Vector3 _origin;
        private float _phase;
        private float _speed;

        /// <summary>Sets the motion seed.</summary>
        public void Init(float phase, float speed)
        {
            _origin = transform.position;
            _phase = phase;
            _speed = speed;
        }

        private void Update()
        {
            float t = Time.time * _speed + _phase;
            transform.position = _origin + Vector3.up * Mathf.Sin(t) * 0.4f;
            transform.Rotate(0f, 8f * _speed * Time.deltaTime, 3f * _speed * Time.deltaTime, Space.Self);
        }
    }
}
