// Main menu, pause menu (Esc), settings and how-to-play panels. Runtime-built UGUI on TextMeshPro (Be Vietnam Pro),
// same toolkit as the HUD and end screens. Every pause goes through GamePause, so card pick / end screens / hit-stop
// keep working unchanged.

using System;
using System.Collections.Generic;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Waves;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MicroArena.UI
{
    /// <summary>Sounds the menus ask for; played by the audio director.</summary>
    public enum MenuSound
    {
        /// <summary>Pointer entered / selection moved onto a button.</summary>
        Hover,
        /// <summary>A button was pressed.</summary>
        Click,
        /// <summary>A menu or panel opened.</summary>
        Open,
        /// <summary>A panel closed / back.</summary>
        Back,
        /// <summary>A run is starting from the menu.</summary>
        StartRun,
    }

    /// <summary>
    /// Menus of the game shell.
    /// <code>
    /// Screens
    ///   Main     shown at launch (game paused behind it): Bắt đầu / Hướng dẫn / Cài đặt / Thoát
    ///   Pause    Esc while a wave is being fought and nothing else holds a pause: Tiếp tục / Chơi lại / Hướng dẫn /
    ///            Cài đặt / Menu chính / Thoát
    ///   Settings / Guide  sub-panels opened from Main or Pause; Esc or "Quay lại" returns to the opener
    /// Esc:  sub-panel -> back;  Pause -> resume;  nothing open and phase Playing and not paused -> Pause
    /// </code>
    /// </summary>
    public sealed class GameMenus : MonoBehaviour
    {
        /// <summary>Command-line switch that skips the main menu at launch (evidence capture, automated checks).</summary>
        public const string SkipMenuArgument = "-skipMainMenu";

        private enum MenuScreen
        {
            None,
            Main,
            Pause,
        }

        private enum Panel
        {
            None,
            Settings,
            Guide,
        }

        [SerializeField] private RunState _runState;
        [SerializeField] private WaveDirector _director;
        [SerializeField] private EndScreens _endScreens;
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private TMP_FontAsset _boldFont;

        [Header("Layout (presentation only)")]
        [SerializeField] private Vector2 _referenceResolution = new Vector2(1920f, 1080f);
        [SerializeField] private int _sortingOrder = 300;

        [Header("Colours")]
        [SerializeField] private Color _dim = new Color(0.02f, 0.01f, 0.05f, 0.62f);
        [SerializeField] private Color _panel = new Color(0.05f, 0.03f, 0.1f, 0.92f);
        [SerializeField] private Color _accent = new Color(0.72f, 0.45f, 1f);
        [SerializeField] private Color _text = new Color(0.95f, 0.94f, 1f);
        [SerializeField] private Color _muted = new Color(0.72f, 0.7f, 0.82f);
        [SerializeField] private Color _button = new Color(0.14f, 0.1f, 0.24f, 0.95f);
        [SerializeField] private Color _buttonHover = new Color(0.42f, 0.24f, 0.72f, 1f);

        private MenuScreen _screen = MenuScreen.None;
        private Panel _panelOpen = Panel.None;
        private Sprite _circle;
        private GameObject _root;
        private GameObject _mainRoot;
        private GameObject _pauseRoot;
        private GameObject _settingsRoot;
        private GameObject _guideRoot;
        private GameObject _escHint;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _pauseWave;
        private Selectable _mainFirst;
        private Selectable _pauseFirst;
        private Selectable _settingsFirst;
        private Selectable _guideFirst;
        private readonly List<Action> _refreshSettings = new List<Action>();
        private bool _skipAtLaunch;

        /// <summary>Called for every menu sound (set by the audio director).</summary>
        public Action<MenuSound> SoundHandler { get; set; }

        /// <summary>True while the main menu is up.</summary>
        public bool IsMainMenuShown => _screen == MenuScreen.Main;

        /// <summary>True while the pause menu is up.</summary>
        public bool IsPauseShown => _screen == MenuScreen.Pause;

        /// <summary>True while any menu holds the game paused.</summary>
        public bool IsAnyShown => _screen != MenuScreen.None;

        /// <summary>Raised when the player starts or restarts a run from a menu.</summary>
        public event Action OnRunStartedFromMenu;

        /// <summary>Raised when the main menu opens or closes: (shown).</summary>
        public event Action<bool> OnMainMenuToggled;

        /// <summary>Raised when the pause menu opens or closes: (shown).</summary>
        public event Action<bool> OnPauseToggled;

        /// <summary>Injects dependencies when building the scene. Call before the object is activated.</summary>
        public void Configure(RunState runState, WaveDirector director, EndScreens endScreens, TMP_FontAsset font, TMP_FontAsset boldFont)
        {
            _runState = runState;
            _director = director;
            _endScreens = endScreens;
            _font = font;
            _boldFont = boldFont;
        }

        /// <summary>Shows the main menu and pauses the game.</summary>
        public void ShowMainMenu()
        {
            ClosePanel(false);
            SetScreen(MenuScreen.Main);
        }

        /// <summary>Opens the pause menu (only while a wave is fought and nothing else holds a pause).</summary>
        public void OpenPause()
        {
            if (_screen != MenuScreen.None || _runState.Phase != RunPhase.Playing || GamePause.IsPaused)
            {
                return;
            }
            Play(MenuSound.Open);
            SetScreen(MenuScreen.Pause);
        }

        /// <summary>Closes the pause menu and resumes.</summary>
        public void Resume()
        {
            if (_screen != MenuScreen.Pause)
            {
                return;
            }
            Play(MenuSound.Back);
            ClosePanel(false);
            SetScreen(MenuScreen.None);
        }

        /// <summary>Starts a fresh run at Wave 1 from any menu.</summary>
        public void StartRun()
        {
            Play(MenuSound.StartRun);
            ClosePanel(false);
            SetScreen(MenuScreen.None);
            _director.RestartRun();
            OnRunStartedFromMenu?.Invoke();
        }

        /// <summary>Abandons the current run and returns to the main menu.</summary>
        public void ReturnToMainMenu()
        {
            Play(MenuSound.Back);
            ClosePanel(false);
            SetScreen(MenuScreen.None);
            _director.RestartRun(); // clean arena behind the menu
            SetScreen(MenuScreen.Main);
        }

        /// <summary>Quits the application (leaves play mode in the editor).</summary>
        public void Quit()
        {
            Play(MenuSound.Click);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Awake()
        {
            GameSettings.EnsureLoaded();
            string[] args = Environment.GetCommandLineArgs();
            // The automated checks launch with -arena* debug switches: they expect the run to start at once.
            _skipAtLaunch = Array.IndexOf(args, SkipMenuArgument) >= 0;
            if (Debug.isDebugBuild)
            {
                foreach (string arg in args)
                {
                    _skipAtLaunch |= arg.StartsWith("-arena", StringComparison.Ordinal);
                }
            }
            Build();
            // Shown from Awake (not Start) so the run waiting behind it never plays its wave-start sound or music first.
            if (!_skipAtLaunch)
            {
                ShowMainMenu();
            }
        }

        private void OnEnable()
        {
            if (_endScreens != null)
            {
                _endScreens.SetMainMenuHandler(ShowMainMenuFromEnd);
            }
            GameSettings.Changed += RefreshSettings;
        }

        private void OnDisable()
        {
            if (_endScreens != null)
            {
                _endScreens.SetMainMenuHandler(null);
            }
            GameSettings.Changed -= RefreshSettings;
            GamePause.Release(this);
        }

        private void OnDestroy()
        {
            if (_circle != null)
            {
                Destroy(_circle.texture);
                Destroy(_circle);
            }
        }

        private void Update()
        {
            if (_title != null && _mainRoot.activeSelf)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 1.6f);
                _title.color = Color.Lerp(_text, _accent, pulse * 0.45f);
            }
            _escHint.SetActive(_screen == MenuScreen.None && _runState.Phase == RunPhase.Playing && !GamePause.IsPaused);

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (_panelOpen != Panel.None)
                {
                    ClosePanel(true);
                }
                else if (_screen == MenuScreen.Pause)
                {
                    Resume();
                }
                else if (_screen == MenuScreen.None)
                {
                    OpenPause();
                }
            }
            else if (_screen == MenuScreen.Pause && _panelOpen == Panel.None && keyboard.pKey.wasPressedThisFrame)
            {
                Resume();
            }
            else if (_screen == MenuScreen.None && keyboard.pKey.wasPressedThisFrame)
            {
                OpenPause();
            }
        }

        private void ShowMainMenuFromEnd()
        {
            _director.RestartRun();
            ShowMainMenu();
        }

        private void SetScreen(MenuScreen screen)
        {
            MenuScreen previous = _screen;
            _screen = screen;
            _mainRoot.SetActive(screen == MenuScreen.Main);
            _pauseRoot.SetActive(screen == MenuScreen.Pause);
            _root.SetActive(screen != MenuScreen.None);
            if (screen == MenuScreen.None)
            {
                GamePause.Release(this);
            }
            else
            {
                GamePause.Acquire(this);
                UiKit.EnsureEventSystem();
                if (screen == MenuScreen.Pause)
                {
                    _pauseWave.text = $"ĐỢT {_runState.WaveNumber:00}/{_director.WaveCount:00}";
                }
                Select(screen == MenuScreen.Main ? _mainFirst : _pauseFirst);
            }
            if ((previous == MenuScreen.Main) != (screen == MenuScreen.Main))
            {
                OnMainMenuToggled?.Invoke(screen == MenuScreen.Main);
            }
            if ((previous == MenuScreen.Pause) != (screen == MenuScreen.Pause))
            {
                OnPauseToggled?.Invoke(screen == MenuScreen.Pause);
            }
        }

        private void OpenPanel(Panel panel)
        {
            Play(MenuSound.Open);
            _panelOpen = panel;
            _settingsRoot.SetActive(panel == Panel.Settings);
            _guideRoot.SetActive(panel == Panel.Guide);
            _mainRoot.SetActive(false);
            _pauseRoot.SetActive(false);
            if (panel == Panel.Settings)
            {
                RefreshSettings();
            }
            Select(panel == Panel.Settings ? _settingsFirst : _guideFirst);
        }

        private void ClosePanel(bool withSound)
        {
            if (_panelOpen == Panel.None)
            {
                return;
            }
            if (withSound)
            {
                Play(MenuSound.Back);
            }
            _panelOpen = Panel.None;
            _settingsRoot.SetActive(false);
            _guideRoot.SetActive(false);
            _mainRoot.SetActive(_screen == MenuScreen.Main);
            _pauseRoot.SetActive(_screen == MenuScreen.Pause);
            Select(_screen == MenuScreen.Main ? _mainFirst : _pauseFirst);
        }

        private void Play(MenuSound sound)
        {
            SoundHandler?.Invoke(sound);
        }

        private static void Select(Selectable selectable)
        {
            if (selectable != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(selectable.gameObject);
            }
        }

        private void RefreshSettings()
        {
            foreach (Action refresh in _refreshSettings)
            {
                refresh();
            }
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            _circle = UiKit.CreateCircleSprite(64);
            GameObject canvas = UiKit.CreateCanvas("MenuCanvas", transform, _sortingOrder, _referenceResolution, true);
            _root = UiKit.CreateRect("Menus", canvas.transform).gameObject;
            UiKit.Stretch((RectTransform)_root.transform);
            RectTransform dim = UiKit.CreateRect("Dim", _root.transform);
            UiKit.Stretch(dim);
            UiKit.AddImage(dim, _dim).raycastTarget = true; // blocks clicks to the HUD / world

            BuildMain();
            BuildPause();
            BuildSettings();
            BuildGuide();
            _root.SetActive(false);

            // Small always-on hint while fighting (top right; the HUD uses the top left and top centre).
            TextMeshProUGUI hint = UiKit.CreateText("EscHint", canvas.transform, "ESC  Tạm dừng", _font, 22f,
                new Color(_text.r, _text.g, _text.b, 0.55f), TextAlignmentOptions.MidlineRight);
            Fit(hint.rectTransform, new Vector2(1f, 1f), new Vector2(-28f, -24f), new Vector2(360f, 34f));
            _escHint = hint.gameObject;
        }

        private void BuildMain()
        {
            RectTransform main = UiKit.CreateRect("MainMenu", _root.transform);
            UiKit.Stretch(main);
            _mainRoot = main.gameObject;

            RectTransform side = UiKit.CreateRect("SidePanel", main);
            side.anchorMin = new Vector2(0f, 0f);
            side.anchorMax = new Vector2(0f, 1f);
            side.pivot = new Vector2(0f, 0.5f);
            side.sizeDelta = new Vector2(780f, 0f);
            side.anchoredPosition = Vector2.zero;
            UiKit.AddImage(side, _panel);
            RectTransform stripe = UiKit.CreateRect("Stripe", side);
            stripe.anchorMin = new Vector2(1f, 0f);
            stripe.anchorMax = new Vector2(1f, 1f);
            stripe.pivot = new Vector2(1f, 0.5f);
            stripe.sizeDelta = new Vector2(4f, 0f);
            UiKit.AddImage(stripe, _accent);

            var topLeft = new Vector2(0f, 1f);
            TextMeshProUGUI kicker = UiKit.CreateText("Kicker", side, "MICRO ARENA SURVIVOR", _boldFont, 26f, _accent, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 18f;
            Fit(kicker.rectTransform, topLeft, new Vector2(110f, -150f), new Vector2(640f, 40f));
            _title = UiKit.CreateText("Title", side, "VANGUARD", _boldFont, 128f, _text, TextAlignmentOptions.MidlineLeft);
            Fit(_title.rectTransform, topLeft, new Vector2(104f, -190f), new Vector2(680f, 150f));
            TextMeshProUGUI subtitle = UiKit.CreateText("Subtitle", side, "ASTRAL PIT", _boldFont, 54f, _accent, TextAlignmentOptions.MidlineLeft);
            subtitle.characterSpacing = 28f;
            Fit(subtitle.rectTransform, topLeft, new Vector2(110f, -330f), new Vector2(640f, 70f));
            TextMeshProUGUI tagline = UiKit.CreateText("Tagline", side,
                "Kaelen bị giam trong Đấu Trường Hư Vô. Sống sót qua 10 đợt quái, hạ Chúa Tể Hư Vô để giành lại tự do.",
                _font, 26f, _muted, TextAlignmentOptions.TopLeft);
            Fit(tagline.rectTransform, topLeft, new Vector2(110f, -420f), new Vector2(580f, 110f));

            RectTransform column = Column("Buttons", side, topLeft, new Vector2(110f, -560f), new Vector2(460f, 400f));
            _mainFirst = MenuButton(column, "BẮT ĐẦU", StartRun);
            MenuButton(column, "HƯỚNG DẪN", () => OpenPanel(Panel.Guide));
            MenuButton(column, "CÀI ĐẶT", () => OpenPanel(Panel.Settings));
            MenuButton(column, "THOÁT", Quit);

            TextMeshProUGUI footer = UiKit.CreateText("Footer", side, "Enter: chọn  •  Mũi tên / chuột: di chuyển", _font, 20f,
                new Color(_muted.r, _muted.g, _muted.b, 0.7f), TextAlignmentOptions.MidlineLeft);
            Fit(footer.rectTransform, new Vector2(0f, 0f), new Vector2(110f, 50f), new Vector2(620f, 30f));
        }

        private void BuildPause()
        {
            RectTransform pause = UiKit.CreateRect("PauseMenu", _root.transform);
            UiKit.Stretch(pause);
            _pauseRoot = pause.gameObject;
            var centre = new Vector2(0.5f, 0.5f);
            RectTransform box = UiKit.Place("Box", pause, centre, Vector2.zero, new Vector2(620f, 760f));
            UiKit.AddImage(box, _panel);
            RectTransform top = UiKit.CreateRect("TopLine", box);
            top.anchorMin = new Vector2(0f, 1f);
            top.anchorMax = new Vector2(1f, 1f);
            top.pivot = new Vector2(0.5f, 1f);
            top.sizeDelta = new Vector2(0f, 4f);
            UiKit.AddImage(top, _accent);

            var topCentre = new Vector2(0.5f, 1f);
            TextMeshProUGUI title = UiKit.CreateText("Title", box, "TẠM DỪNG", _boldFont, 64f, _text, TextAlignmentOptions.Center);
            Fit(title.rectTransform, topCentre, new Vector2(0f, -40f), new Vector2(600f, 80f));
            _pauseWave = UiKit.CreateText("Wave", box, string.Empty, _font, 26f, _muted, TextAlignmentOptions.Center);
            Fit(_pauseWave.rectTransform, topCentre, new Vector2(0f, -120f), new Vector2(600f, 36f));

            RectTransform column = Column("Buttons", box, topCentre, new Vector2(0f, -180f), new Vector2(440f, 560f));
            _pauseFirst = MenuButton(column, "TIẾP TỤC", Resume);
            MenuButton(column, "CHƠI LẠI", StartRun);
            MenuButton(column, "HƯỚNG DẪN", () => OpenPanel(Panel.Guide));
            MenuButton(column, "CÀI ĐẶT", () => OpenPanel(Panel.Settings));
            MenuButton(column, "MENU CHÍNH", ReturnToMainMenu);
            MenuButton(column, "THOÁT GAME", Quit);
        }

        private void BuildSettings()
        {
            RectTransform settings = UiKit.CreateRect("Settings", _root.transform);
            UiKit.Stretch(settings);
            _settingsRoot = settings.gameObject;
            var centre = new Vector2(0.5f, 0.5f);
            RectTransform box = UiKit.Place("Box", settings, centre, Vector2.zero, new Vector2(1000f, 860f));
            UiKit.AddImage(box, _panel);
            var topCentre = new Vector2(0.5f, 1f);
            TextMeshProUGUI title = UiKit.CreateText("Title", box, "CÀI ĐẶT", _boldFont, 60f, _text, TextAlignmentOptions.Center);
            Fit(title.rectTransform, topCentre, new Vector2(0f, -36f), new Vector2(900f, 76f));

            float y = -150f;
            const float step = 82f;
            _settingsFirst = SliderRow(box, "Âm lượng tổng", y, 0f, 1f, () => GameSettings.MasterVolume, v => GameSettings.MasterVolume = v, Percent);
            y -= step;
            SliderRow(box, "Nhạc nền", y, 0f, 1f, () => GameSettings.MusicVolume, v => GameSettings.MusicVolume = v, Percent);
            y -= step;
            SliderRow(box, "Hiệu ứng âm thanh", y, 0f, 1f, () => GameSettings.SfxVolume, v => GameSettings.SfxVolume = v, Percent);
            y -= step;
            SliderRow(box, "Rung màn hình", y, 0f, 1.5f, () => GameSettings.ShakeIntensity, v => GameSettings.ShakeIntensity = v,
                v => v <= 0.001f ? "TẮT" : Percent(v));
            y -= step;
            ChoiceRow(box, "Số sát thương", y, () => GameSettings.DamageNumbers ? "BẬT" : "TẮT",
                () => GameSettings.DamageNumbers = !GameSettings.DamageNumbers);
            y -= step;
            ChoiceRow(box, "Chế độ hiển thị", y, () => GameSettings.Fullscreen ? "TOÀN MÀN HÌNH" : "CỬA SỔ",
                () => GameSettings.Fullscreen = !GameSettings.Fullscreen);
            y -= step;
            ChoiceRow(box, "Chất lượng đồ họa", y, QualityName, () =>
            {
                int count = Mathf.Max(1, QualitySettings.names.Length);
                GameSettings.QualityLevel = (GameSettings.QualityLevel + 1) % count;
            });

            var bottomCentre = new Vector2(0.5f, 0f);
            RectTransform row = UiKit.Place("BottomRow", box, bottomCentre, new Vector2(0f, 50f), new Vector2(900f, 84f));
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 30f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            MenuButton(row, "KHÔI PHỤC MẶC ĐỊNH", () => { Play(MenuSound.Click); GameSettings.ResetToDefaults(); }, new Vector2(420f, 76f), 30f);
            MenuButton(row, "QUAY LẠI", () => ClosePanel(true), new Vector2(320f, 76f), 30f);
            _settingsRoot.SetActive(false);
        }

        private void BuildGuide()
        {
            RectTransform guide = UiKit.CreateRect("Guide", _root.transform);
            UiKit.Stretch(guide);
            _guideRoot = guide.gameObject;
            var centre = new Vector2(0.5f, 0.5f);
            RectTransform box = UiKit.Place("Box", guide, centre, Vector2.zero, new Vector2(1200f, 880f));
            UiKit.AddImage(box, _panel);
            var topCentre = new Vector2(0.5f, 1f);
            TextMeshProUGUI title = UiKit.CreateText("Title", box, "HƯỚNG DẪN", _boldFont, 60f, _text, TextAlignmentOptions.Center);
            Fit(title.rectTransform, topCentre, new Vector2(0f, -36f), new Vector2(1100f, 76f));

            string accent = ColorUtility.ToHtmlStringRGB(_accent);
            string body =
                $"<color=#{accent}><b>ĐIỀU KHIỂN</b></color>\n" +
                "<b>W A S D</b>   Di chuyển 8 hướng\n" +
                "<b>Tự động</b>   Kaelen tự chém mục tiêu gần nhất — combo 3 đòn: chém ngang, chém chéo, đâm thẳng\n" +
                "<b>Space</b>   Lướt né 5m, bất tử trong khoảnh khắc đầu (tích 2 lượt)\n" +
                "<b>Q</b>   Soul Burst khi thanh nộ đầy 100%: sóng xung kích diện rộng\n" +
                "<b>Esc / P</b>   Tạm dừng\n\n" +
                $"<color=#{accent}><b>MỤC TIÊU</b></color>\n" +
                "Vượt qua 10 đợt quái. Đợt 5: Gargoyle Bạo Quân. Đợt 10: Chúa Tể Hư Vô.\n" +
                "Sau mỗi đợt, chọn 1 trong 3 thẻ nâng cấp (phím 1–3 hoặc bấm chuột).\n" +
                "Vùng đỏ trên sàn là đòn sắp đánh xuống — hãy lướt ra ngoài.\n" +
                "Kaelen có 1 lượt hồi sinh mỗi lần chơi.";
            TextMeshProUGUI text = UiKit.CreateText("Body", box, body, _font, 28f, _text, TextAlignmentOptions.TopLeft);
            text.lineSpacing = 18f;
            Fit(text.rectTransform, topCentre, new Vector2(0f, -140f), new Vector2(1060f, 600f));

            RectTransform back = UiKit.Place("BackRow", box, new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(320f, 76f));
            _guideFirst = MenuButton(back, "QUAY LẠI", () => ClosePanel(true), new Vector2(320f, 76f), 30f);
            _guideRoot.SetActive(false);
        }

        // ---------------------------------------------------------------- widgets

        private RectTransform Column(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform column = UiKit.Place(name, parent, anchor, position, size);
            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return column;
        }

        private Button MenuButton(Transform parent, string label, Action onClick, Vector2? size = null, float fontSize = 34f)
        {
            Vector2 buttonSize = size ?? new Vector2(440f, 76f);
            // Each action plays its own sound (open / back / start), so the button itself stays silent on click.
            Button button = UiKit.CreateButton(label, parent, label, _boldFont, fontSize, buttonSize, _button, _buttonHover, _text, () => onClick());
            button.gameObject.AddComponent<MenuHoverSound>().Handler = () => Play(MenuSound.Hover);
            return button;
        }

        private Selectable SliderRow(RectTransform box, string label, float y, float min, float max, Func<float> get,
            Action<float> set, Func<float, string> format)
        {
            RectTransform row = Row(box, label, y);
            Slider slider = UiKit.CreateSlider("Slider", row, new Vector2(380f, 30f), min, max,
                new Color(0f, 0f, 0f, 0.6f), _accent, _text, _circle);
            Fit((RectTransform)slider.transform, new Vector2(0f, 0.5f), new Vector2(420f, 0f), new Vector2(380f, 30f));
            TextMeshProUGUI value = UiKit.CreateText("Value", row, string.Empty, _boldFont, 28f, _text, TextAlignmentOptions.MidlineRight);
            Fit(value.rectTransform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(200f, 40f));
            bool syncing = false;
            slider.onValueChanged.AddListener(v =>
            {
                value.text = format(v);
                if (!syncing)
                {
                    set(v);
                }
            });
            _refreshSettings.Add(() =>
            {
                syncing = true;
                slider.SetValueWithoutNotify(get());
                value.text = format(get());
                syncing = false;
            });
            slider.gameObject.AddComponent<MenuHoverSound>().Handler = () => Play(MenuSound.Hover);
            return slider;
        }

        private void ChoiceRow(RectTransform box, string label, float y, Func<string> current, Action next)
        {
            RectTransform row = Row(box, label, y);
            Button button = UiKit.CreateButton("Choice", row, string.Empty, _boldFont, 26f, new Vector2(420f, 58f), _button, _buttonHover, _text, () =>
            {
                Play(MenuSound.Click);
                next();
            });
            Fit((RectTransform)button.transform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(420f, 58f));
            TextMeshProUGUI text = button.GetComponentInChildren<TextMeshProUGUI>();
            _refreshSettings.Add(() => text.text = $"<  {current()}  >");
            button.gameObject.AddComponent<MenuHoverSound>().Handler = () => Play(MenuSound.Hover);
        }

        private RectTransform Row(RectTransform box, string label, float y)
        {
            RectTransform row = UiKit.Place(label, box, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(860f, 64f));
            TextMeshProUGUI text = UiKit.CreateText("Label", row, label, _font, 30f, _text, TextAlignmentOptions.MidlineLeft);
            Fit(text.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(400f, 50f));
            return row;
        }

        private static string Percent(float value)
        {
            return $"{Mathf.RoundToInt(value * 100f)}%";
        }

        private static string QualityName()
        {
            string[] names = QualitySettings.names;
            int level = GameSettings.QualityLevel;
            if (names.Length == 0)
            {
                return "MẶC ĐỊNH";
            }
            string name = names[Mathf.Clamp(level, 0, names.Length - 1)];
            // The project's two levels (ProjectSettings/QualitySettings.asset).
            return name == "Mobile" ? "THẤP" : name == "PC" ? "CAO" : name.ToUpperInvariant();
        }

        private static void Fit(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }

    /// <summary>Calls <see cref="Handler"/> when the pointer enters or keyboard selection lands on the object.</summary>
    public sealed class MenuHoverSound : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        /// <summary>What to call (the menu's hover sound).</summary>
        public Action Handler { get; set; }

        /// <inheritdoc />
        public void OnPointerEnter(PointerEventData eventData)
        {
            Handler?.Invoke();
        }

        /// <inheritdoc />
        public void OnSelect(BaseEventData eventData)
        {
            Handler?.Invoke();
        }
    }
}
