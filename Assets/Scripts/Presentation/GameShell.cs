// Composition root of everything around the gameplay: menus, settings, audio, graphics, animation, VFX and combat text.
// Added to Arena.unity by ArenaSceneBuilder; if the scene was built before this existed, GameShellBootstrap installs it
// at load, so the project works without rebuilding the scene.

using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Feel;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Waves;
using MicroArena.UI;
using TMPro;
using UnityEngine;

namespace MicroArena.Presentation
{
    /// <summary>
    /// Builds and wires the presentation systems on top of the gameplay scene (dependency injection, no searches
    /// beyond <see cref="GameShellBootstrap"/>):
    /// <code>
    ///   GameMenus          main menu, pause (Esc / P), settings, guide; end screens get a "Menu chính" button
    ///   AudioDirector      synthesised SFX + music loops, settings volumes
    ///   VfxDirector        particles, rings, flashes; attaches EnemyVisual models on spawn
    ///   KaelenRig          Kaelen's model and procedural animation
    ///   ArenaDressing      arena materials, props, lights, fog, post-processing
    ///   CombatTextOverlay  damage numbers, wave banner, hurt vignette
    /// </code>
    /// Settings changes are pushed to the screen shake (intensity).
    /// </summary>
    public sealed class GameShell : MonoBehaviour
    {
        [SerializeField] private RunState _runState;
        [SerializeField] private WaveDirector _director;
        [SerializeField] private PlayerController _player;
        [SerializeField] private EndScreens _endScreens;
        [SerializeField] private ScreenShake _shake;
        [SerializeField] private Camera _camera;
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private TMP_FontAsset _boldFont;

        /// <summary>The menus (null until Awake).</summary>
        public GameMenus Menus { get; private set; }

        /// <summary>The audio director (null until Awake).</summary>
        public AudioDirector Audio { get; private set; }

        /// <summary>Injects dependencies when building the scene. Call before the object is activated.</summary>
        public void Configure(RunState runState, WaveDirector director, PlayerController player, EndScreens endScreens,
            ScreenShake shake, Camera camera, TMP_FontAsset font, TMP_FontAsset boldFont)
        {
            _runState = runState;
            _director = director;
            _player = player;
            _endScreens = endScreens;
            _shake = shake;
            _camera = camera;
            _font = font;
            _boldFont = boldFont;
        }

        private void Awake()
        {
            GameSettings.EnsureLoaded();
            var health = _player.GetComponent<Health>();
            var dash = _player.GetComponent<Dash>();
            var attack = _player.GetComponent<AutoAttack>();
            var soulBurst = _player.GetComponent<SoulBurst>();

            Menus = Create<GameMenus>("Menus", menus => menus.Configure(_runState, _director, _endScreens, _font, _boldFont));
            Create<CombatTextOverlay>("CombatText", overlay => overlay.Configure(_director, health, attack, _camera, _font, _boldFont));
            Create<VfxDirector>("Vfx", vfx => vfx.Configure(_director, health, dash, attack, soulBurst, _shake));
            Audio = Create<AudioDirector>("Audio", audio => audio.Configure(_director, _runState, health, dash, attack, soulBurst, Menus));
            Create<ArenaDressing>("ArenaDressing", dressing => dressing.Configure(_camera));
            KaelenRig.Attach(_player, attack, dash, health, soulBurst);
            ApplySettings();
        }

        private void OnEnable()
        {
            GameSettings.Changed += ApplySettings;
        }

        private void OnDisable()
        {
            GameSettings.Changed -= ApplySettings;
        }

        private void OnDestroy()
        {
            PresentationAssets.ReleaseAll();
        }

        private void ApplySettings()
        {
            if (_shake != null)
            {
                _shake.IntensityScale = GameSettings.ShakeIntensity;
            }
        }

        private T Create<T>(string name, System.Action<T> configure) where T : Component
        {
            var go = new GameObject(name);
            go.SetActive(false); // configure before Awake / OnEnable
            go.transform.SetParent(transform, false);
            T component = go.AddComponent<T>();
            configure(component);
            go.SetActive(true);
            return component;
        }
    }

    /// <summary>
    /// Installs a <see cref="GameShell"/> into a loaded arena scene that has none (a scene built before the shell
    /// existed). References are resolved once from the scene; fonts are taken from the HUD's own labels.
    /// </summary>
    public static class GameShellBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Object.FindAnyObjectByType<GameShell>() != null)
            {
                return;
            }
            var director = Object.FindAnyObjectByType<WaveDirector>();
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (director == null || player == null || director.Run == null)
            {
                return; // not the arena (e.g. the player sandbox)
            }
            var endScreens = Object.FindAnyObjectByType<EndScreens>();
            var shake = Object.FindAnyObjectByType<ScreenShake>();
            Camera camera = Camera.main;
            ResolveFonts(out TMP_FontAsset font, out TMP_FontAsset boldFont);

            var go = new GameObject("GameShell");
            go.SetActive(false);
            var shell = go.AddComponent<GameShell>();
            shell.Configure(director.Run, director, player, endScreens, shake, camera, font, boldFont);
            go.SetActive(true);
        }

        private static void ResolveFonts(out TMP_FontAsset font, out TMP_FontAsset boldFont)
        {
            font = null;
            boldFont = null;
            var hud = Object.FindAnyObjectByType<HudController>();
            if (hud != null)
            {
                foreach (TextMeshProUGUI text in hud.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (text.name == "WaveText" && boldFont == null)
                    {
                        boldFont = text.font; // the HUD's wave label is bold
                    }
                    else if (text.name == "RemainingText" && font == null)
                    {
                        font = text.font; // the remaining count is regular
                    }
                }
            }
            TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
            font = font != null ? font : boldFont != null ? boldFont : fallback;
            boldFont = boldFont != null ? boldFont : font;
        }
    }
}
