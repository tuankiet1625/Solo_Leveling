// Presentation layer (graphics, animation, VFX). Runtime-generated materials, textures, meshes and particle systems,
// so the game needs no imported art. Nothing here touches gameplay state.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MicroArena.Presentation
{
    /// <summary>
    /// Factory and cache for runtime materials (URP Lit / Unlit / Particles), procedural textures, primitive meshes and
    /// burst particle systems. Shaders are looked up by name; <c>Assets/Resources/PresentationShaderKeepers</c>
    /// (written by the arena builder) keeps the needed shader variants in player builds.
    /// </summary>
    public static class PresentationAssets
    {
        private const string LitName = "Universal Render Pipeline/Lit";
        private const string UnlitName = "Universal Render Pipeline/Unlit";
        private const string ParticlesName = "Universal Render Pipeline/Particles/Unlit";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

        private static readonly Dictionary<PrimitiveType, Mesh> Meshes = new Dictionary<PrimitiveType, Mesh>();
        private static readonly List<Object> Owned = new List<Object>();
        private static Shader _lit;
        private static Shader _unlit;
        private static Shader _particles;
        private static Texture2D _softDot;
        private static Texture2D _ring;
        private static Texture2D _spark;
        private static Mesh _quad;

        /// <summary>The URP Lit shader (falls back to the shader of any scene material).</summary>
        public static Shader Lit => _lit != null ? _lit : _lit = FindShader(LitName);

        /// <summary>URP Particles/Unlit (falls back to Unlit, then Lit).</summary>
        public static Shader Particles
        {
            get
            {
                if (_particles == null)
                {
                    _particles = Shader.Find(ParticlesName);
                    if (_particles == null)
                    {
                        _particles = Shader.Find(UnlitName);
                    }
                    if (_particles == null)
                    {
                        _particles = Lit;
                    }
                }
                return _particles;
            }
        }

        /// <summary>URP Unlit (falls back to Lit).</summary>
        public static Shader Unlit => _unlit != null ? _unlit : _unlit = Shader.Find(UnlitName) ?? Lit;

        /// <summary>Soft round dot (white, radial alpha falloff), for glows and puffs.</summary>
        public static Texture2D SoftDot => _softDot != null ? _softDot : _softDot = MakeRadial("SoftDot", 64, r => Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f));

        /// <summary>Thin bright ring with soft edges, for shockwaves and portals.</summary>
        public static Texture2D Ring => _ring != null ? _ring : _ring = MakeRadial("Ring", 256, r => Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.06f, 2f)));

        /// <summary>Sharp bright core, for sparks.</summary>
        public static Texture2D Spark => _spark != null ? _spark : _spark = MakeRadial("Spark", 32, r => Mathf.Pow(Mathf.Clamp01(1f - r), 5f));

        /// <summary>Flat unit quad on the XZ plane (facing up), centred.</summary>
        public static Mesh FlatQuad
        {
            get
            {
                if (_quad == null)
                {
                    _quad = new Mesh { name = "FlatQuad" };
                    _quad.vertices = new[]
                    {
                        new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f),
                    };
                    _quad.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
                    _quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                    _quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                    _quad.RecalculateBounds();
                    Owned.Add(_quad);
                }
                return _quad;
            }
        }

        /// <summary>The mesh of a Unity primitive (cached; no collider involved).</summary>
        public static Mesh PrimitiveMesh(PrimitiveType type)
        {
            if (!Meshes.TryGetValue(type, out Mesh mesh) || mesh == null)
            {
                GameObject temp = GameObject.CreatePrimitive(type);
                mesh = temp.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(temp);
                Meshes[type] = mesh;
            }
            return mesh;
        }

        /// <summary>Creates a collider-free primitive part under <paramref name="parent"/>.</summary>
        public static Transform Part(string name, Transform parent, PrimitiveType type, Material material, Vector3 localPosition,
            Vector3 localScale, Vector3 localEuler = default, bool castShadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>Creates an empty pivot under <paramref name="parent"/>.</summary>
        public static Transform Pivot(string name, Transform parent, Vector3 localPosition, Vector3 localEuler = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            return go.transform;
        }

        /// <summary>Opaque URP Lit material. <paramref name="emission"/> (HDR) turns emission on.</summary>
        public static Material LitMaterial(string name, Color color, float smoothness = 0.35f, float metallic = 0f,
            Color? emission = null, Texture2D albedo = null, Texture2D emissionMap = null)
        {
            var material = new Material(Lit) { name = name };
            material.SetColor(BaseColorId, color);
            material.color = color;
            if (albedo != null)
            {
                material.SetTexture(BaseMapId, albedo);
                material.mainTexture = albedo;
            }
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor(EmissionColorId, emission.Value);
                if (emissionMap != null)
                {
                    material.SetTexture(EmissionMapId, emissionMap);
                }
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            Owned.Add(material);
            return material;
        }

        /// <summary>
        /// Transparent particle material (URP Particles/Unlit). Additive for glows, sparks and rings; alpha-blended for
        /// smoke and dust. The colour multiplies the texture and the particle colour.
        /// </summary>
        public static Material ParticleMaterial(string name, Texture2D texture, bool additive, Color? tint = null)
        {
            var material = new Material(Particles) { name = name };
            Color color = tint ?? Color.white;
            material.SetColor(BaseColorId, color);
            material.SetTexture(BaseMapId, texture);
            material.mainTexture = texture;
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            Owned.Add(material);
            return material;
        }

        /// <summary>Sets the colour of a material made here (both the URP and the legacy colour slots).</summary>
        public static void SetColor(MaterialPropertyBlock block, Color color)
        {
            block.SetColor(BaseColorId, color);
        }

        /// <summary>Property id of _BaseColor.</summary>
        public static int BaseColor => BaseColorId;

        /// <summary>Property id of _EmissionColor.</summary>
        public static int EmissionColor => EmissionColorId;

        /// <summary>Keeps a runtime object so <see cref="ReleaseAll"/> destroys it.</summary>
        public static T Own<T>(T asset) where T : Object
        {
            Owned.Add(asset);
            return asset;
        }

        /// <summary>
        /// Creates a world-space burst particle system (no emission of its own; call <see cref="ParticleSystem.Emit(ParticleSystem.EmitParams, int)"/>).
        /// Particles fade out and shrink over their life. Runs on scaled time, so it freezes with pauses and hit-stop.
        /// </summary>
        public static ParticleSystem BurstSystem(string name, Transform parent, Material material, Vector2 lifetime, Vector2 speed,
            Vector2 size, float gravity, float shapeRadius, bool stretch = false, float drag = 0f, int maxParticles = 1500)
        {
            var go = new GameObject(name);
            go.SetActive(false); // configure before Awake so it never plays its default emission
            go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = shapeRadius;

            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = system.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f));

            if (drag > 0f)
            {
                ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.drag = drag;
                limit.multiplyDragByParticleSize = false;
                limit.multiplyDragByParticleVelocity = true;
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (stretch)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.06f;
                renderer.lengthScale = 1.6f;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }
            go.SetActive(true);
            return system;
        }

        /// <summary>Emits <paramref name="count"/> particles of <paramref name="color"/> around <paramref name="position"/>.</summary>
        public static void Emit(ParticleSystem system, Vector3 position, int count, Color color, float sizeScale = 1f)
        {
            if (system == null || count <= 0)
            {
                return;
            }
            var emit = new ParticleSystem.EmitParams
            {
                position = position,
                applyShapeToPosition = true,
                startColor = color,
            };
            if (!Mathf.Approximately(sizeScale, 1f))
            {
                ParticleSystem.MinMaxCurve size = system.main.startSize;
                emit.startSize = Random.Range(size.constantMin, size.constantMax) * sizeScale;
            }
            system.Emit(emit, count);
        }

        /// <summary>Destroys every runtime asset made here (scene teardown).</summary>
        public static void ReleaseAll()
        {
            foreach (Object asset in Owned)
            {
                if (asset != null)
                {
                    Object.Destroy(asset);
                }
            }
            Owned.Clear();
            _softDot = null;
            _ring = null;
            _spark = null;
            _quad = null;
        }

        /// <summary>Creates a tiling stone texture with grout lines (albedo) and its glowing-grout emission mask.</summary>
        public static void MakeStoneTiles(int size, int tiles, Color stone, Color grout, out Texture2D albedo, out Texture2D emission)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "StoneAlbedo", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            emission = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "StoneEmission", wrapMode = TextureWrapMode.Repeat };
            var colours = new Color32[size * size];
            var glow = new Color32[size * size];
            float cell = (float)size / tiles;
            var random = new System.Random(1234);
            var shades = new float[tiles * tiles];
            for (int i = 0; i < shades.Length; i++)
            {
                shades[i] = 0.82f + (float)random.NextDouble() * 0.3f;
            }
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int cx = Mathf.Min(tiles - 1, (int)(x / cell));
                    int cy = Mathf.Min(tiles - 1, (int)(y / cell));
                    float lx = x - cx * cell;
                    float ly = y - cy * cell;
                    float edge = Mathf.Min(Mathf.Min(lx, cell - lx), Mathf.Min(ly, cell - ly));
                    float noise = Mathf.PerlinNoise(x * 0.045f, y * 0.045f) * 0.5f + Mathf.PerlinNoise(x * 0.18f, y * 0.18f) * 0.25f;
                    float shade = shades[cy * tiles + cx] * (0.8f + noise * 0.45f);
                    float groutMask = Mathf.Clamp01(1f - (edge - 1.5f) / 2.5f);
                    Color c = Color.Lerp(stone * shade, grout, groutMask);
                    c.a = 1f;
                    colours[y * size + x] = c;
                    float crack = Mathf.Abs(Mathf.PerlinNoise(x * 0.03f + 40f, y * 0.03f + 40f) - 0.5f) < 0.012f ? 0.55f : 0f;
                    float g = Mathf.Clamp01(groutMask * 0.9f + crack);
                    glow[y * size + x] = new Color(g, g, g, 1f);
                }
            }
            albedo.SetPixels32(colours);
            albedo.Apply(true);
            emission.SetPixels32(glow);
            emission.Apply(true);
            Owned.Add(albedo);
            Owned.Add(emission);
        }

        /// <summary>A rune circle (concentric rings, spokes and glyph ticks) as an additive decal texture.</summary>
        public static Texture2D MakeRuneCircle(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "RuneCircle", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float angle = Mathf.Atan2(dy, dx);
                    float a = 0f;
                    a += Line(r, 0.97f, 0.008f) + Line(r, 0.93f, 0.004f) + Line(r, 0.7f, 0.006f) + Line(r, 0.66f, 0.003f) + Line(r, 0.3f, 0.006f);
                    // Glyph ticks between the two outer rings.
                    if (r > 0.71f && r < 0.92f)
                    {
                        float segment = Mathf.Repeat(angle * 24f / (2f * Mathf.PI), 1f);
                        float glyph = Mathf.Abs(segment - 0.5f) < 0.03f ? 0.9f : 0f;
                        float bar = Mathf.Abs(r - (0.76f + 0.1f * Mathf.Repeat(Mathf.Floor(angle * 24f / (2f * Mathf.PI)) * 0.37f, 1f))) < 0.006f ? 0.8f : 0f;
                        a += glyph * (r < 0.88f ? 1f : 0f) + bar;
                    }
                    // Hexagram spokes inside the inner ring.
                    if (r < 0.66f)
                    {
                        for (int k = 0; k < 6; k++)
                        {
                            float theta = k * Mathf.PI / 3f;
                            float distance = Mathf.Abs(dx * Mathf.Sin(theta) - dy * Mathf.Cos(theta));
                            a += Mathf.Clamp01(1f - distance / 0.006f) * 0.6f;
                        }
                    }
                    a = Mathf.Clamp01(a) * Mathf.Clamp01((1f - r) * 30f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(true);
            Owned.Add(texture);
            return texture;
        }

        private static float Line(float value, float centre, float width)
        {
            return Mathf.Clamp01(1f - Mathf.Abs(value - centre) / width);
        }

        private static Texture2D MakeRadial(string name, int size, System.Func<float, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float a = r >= 1f ? 0f : Mathf.Clamp01(alpha(r));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            Owned.Add(texture);
            return texture;
        }

        private static Shader FindShader(string name)
        {
            Shader shader = Shader.Find(name);
            if (shader != null)
            {
                return shader;
            }
            // Fallback: any renderer in the scene uses URP Lit (the builder's materials).
            Renderer any = Object.FindAnyObjectByType<MeshRenderer>();
            return any != null && any.sharedMaterial != null ? any.sharedMaterial.shader : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Meshes.Clear();
            Owned.Clear();
            _lit = null;
            _unlit = null;
            _particles = null;
            _softDot = null;
            _ring = null;
            _spark = null;
            _quad = null;
        }
    }
}
