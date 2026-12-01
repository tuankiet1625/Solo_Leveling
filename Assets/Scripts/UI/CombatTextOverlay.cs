// In-world combat feedback on a screen-space canvas below the HUD: floating damage numbers, the wave announcement
// banner, the boss rage banner and the red hurt / low-HP vignette.

using System.Collections.Generic;
using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Waves;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MicroArena.UI
{
    /// <summary>
    /// Damage numbers come from every enemy's <see cref="EnemyBase.OnHealthChanged"/> (so cards, Soul Burst and burn
    /// show too); a hit flagged critical by <see cref="AutoAttack.OnHitLanded"/> in the same frame is drawn bigger and
    /// gold. Kaelen's own damage is red. Everything animates on scaled time (freezes with pauses and hit-stop).
    /// </summary>
    public sealed class CombatTextOverlay : MonoBehaviour
    {
        private const int PoolSize = 48;
        private const float NumberSeconds = 0.8f;
        private const float BannerSeconds = 2.6f;

        private struct Pending
        {
            public EnemyBase Enemy;
            public float Amount;
            public Vector3 Position;
        }

        private sealed class Number
        {
            public TextMeshProUGUI Text;
            public Vector3 World;
            public Vector3 Velocity;
            public float Age;
            public float Scale;
            public bool Active;
        }

        private WaveDirector _director;
        private Health _player;
        private AutoAttack _attack;
        private Camera _camera;
        private TMP_FontAsset _font;
        private TMP_FontAsset _boldFont;

        private RectTransform _canvasRect;
        private readonly List<Number> _numbers = new List<Number>();
        private readonly List<Pending> _pending = new List<Pending>();
        private readonly Dictionary<EnemyBase, float> _lastHealth = new Dictionary<EnemyBase, float>();
        private readonly HashSet<IDamageable> _critThisFrame = new HashSet<IDamageable>();
        private int _nextNumber;
        private float _lastPlayerHealth = -1f;

        private TextMeshProUGUI _bannerTitle;
        private TextMeshProUGUI _bannerSubtitle;
        private CanvasGroup _banner;
        private float _bannerAge = BannerSeconds;
        private int _pendingWave = -1;
        private string _pendingBoss;
        private Image _vignette;
        private float _hurtFlash;
        private Texture2D _vignetteTexture;
        private Sprite _vignetteSprite;

        /// <summary>Injects dependencies. Call before the object is activated.</summary>
        public void Configure(WaveDirector director, Health player, AutoAttack attack, Camera camera, TMP_FontAsset font, TMP_FontAsset boldFont)
        {
            _director = director;
            _player = player;
            _attack = attack;
            _camera = camera;
            _font = font;
            _boldFont = boldFont;
        }

        private void Awake()
        {
            GameObject canvas = UiKit.CreateCanvas("CombatTextCanvas", transform, 5, new Vector2(1920f, 1080f), false);
            _canvasRect = (RectTransform)canvas.transform;

            // Hurt vignette (below the numbers).
            _vignetteTexture = MakeVignette(256);
            _vignetteSprite = Sprite.Create(_vignetteTexture, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f));
            RectTransform vignette = UiKit.CreateRect("HurtVignette", canvas.transform);
            UiKit.Stretch(vignette);
            _vignette = UiKit.AddImage(vignette, new Color(0.85f, 0.05f, 0.08f, 0f), _vignetteSprite);

            for (int i = 0; i < PoolSize; i++)
            {
                TextMeshProUGUI text = UiKit.CreateText($"Number{i}", canvas.transform, string.Empty, _boldFont, 34f, Color.white, TextAlignmentOptions.Center);
                text.rectTransform.sizeDelta = new Vector2(240f, 60f);
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.outlineWidth = 0.22f;
                text.outlineColor = new Color32(10, 5, 20, 255);
                text.gameObject.SetActive(false);
                _numbers.Add(new Number { Text = text });
            }

            RectTransform banner = UiKit.Place("WaveBanner", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 230f), new Vector2(1400f, 200f));
            _banner = banner.gameObject.AddComponent<CanvasGroup>();
            _banner.alpha = 0f;
            _banner.blocksRaycasts = false;
            _bannerTitle = UiKit.CreateText("Title", banner, string.Empty, _boldFont, 104f, Color.white, TextAlignmentOptions.Center);
            _bannerTitle.characterSpacing = 14f;
            _bannerTitle.outlineWidth = 0.18f;
            _bannerTitle.outlineColor = new Color32(30, 8, 60, 255);
            Fit(_bannerTitle.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1400f, 120f));
            _bannerSubtitle = UiKit.CreateText("Subtitle", banner, string.Empty, _font, 34f, new Color(0.85f, 0.75f, 1f), TextAlignmentOptions.Center);
            _bannerSubtitle.outlineWidth = 0.2f;
            _bannerSubtitle.outlineColor = new Color32(10, 5, 20, 255);
            Fit(_bannerSubtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -122f), new Vector2(1400f, 50f));
        }

        private void OnEnable()
        {
            _director.OnEnemySpawned += HandleSpawned;
            _director.OnWaveStarted += HandleWaveStarted;
            _director.OnBossSpawned += HandleBossSpawned;
            _director.OnRunReset += HandleReset;
            _attack.OnHitLanded += HandleHitLanded;
            _player.OnHealthChanged += HandlePlayerHealth;
        }

        private void OnDisable()
        {
            _director.OnEnemySpawned -= HandleSpawned;
            _director.OnWaveStarted -= HandleWaveStarted;
            _director.OnBossSpawned -= HandleBossSpawned;
            _director.OnRunReset -= HandleReset;
            _attack.OnHitLanded -= HandleHitLanded;
            _player.OnHealthChanged -= HandlePlayerHealth;
        }

        private void OnDestroy()
        {
            if (_vignetteSprite != null)
            {
                Destroy(_vignetteSprite);
            }
            if (_vignetteTexture != null)
            {
                Destroy(_vignetteTexture);
            }
        }

        private void HandleReset()
        {
            foreach (Number number in _numbers)
            {
                number.Active = false;
                number.Text.gameObject.SetActive(false);
            }
            _pending.Clear();
            _lastHealth.Clear();
            _lastPlayerHealth = -1f;
            _hurtFlash = 0f;
        }

        private void HandleSpawned(EnemyBase enemy)
        {
            _lastHealth[enemy] = enemy.CurrentHealth;
            enemy.OnHealthChanged += (current, max) => HandleEnemyHealth(enemy, current);
            enemy.OnDied += died => _lastHealth.Remove(enemy);
            if (enemy is VoidWarden warden)
            {
                warden.OnPhaseTwoStarted += () => ShowBanner("CUỒNG NỘ", $"{warden.DisplayName} bước vào giai đoạn 2 — mưa thiên thạch!", new Color(1f, 0.35f, 0.45f));
            }
        }

        private void HandleEnemyHealth(EnemyBase enemy, float current)
        {
            if (enemy == null)
            {
                return;
            }
            float previous = _lastHealth.TryGetValue(enemy, out float last) ? last : enemy.MaxHealth;
            _lastHealth[enemy] = current;
            float amount = previous - current;
            if (amount <= 0.01f)
            {
                return;
            }
            float height = enemy is BossBase ? (enemy is VoidWarden ? 4f : 2.8f) : 1.4f;
            _pending.Add(new Pending { Enemy = enemy, Amount = amount, Position = enemy.transform.position + Vector3.up * height });
        }

        private void HandleHitLanded(IDamageable target, DamageInfo info)
        {
            if (info.IsCritical)
            {
                _critThisFrame.Add(target);
            }
        }

        private void HandlePlayerHealth(float current, float max)
        {
            if (_lastPlayerHealth >= 0f && current < _lastPlayerHealth - 0.01f)
            {
                _hurtFlash = 1f;
                if (GameSettings.DamageNumbers)
                {
                    Spawn(_player.transform.position + Vector3.up * 2.3f, $"-{Mathf.RoundToInt(_lastPlayerHealth - current)}",
                        new Color(1f, 0.3f, 0.3f), 1.05f);
                }
            }
            _lastPlayerHealth = current;
        }

        private void HandleWaveStarted(int wave)
        {
            _pendingWave = wave;
        }

        private void HandleBossSpawned(string name, float current, float max)
        {
            _pendingBoss = name;
        }

        private void LateUpdate()
        {
            // Flush this frame's damage (crit flags from OnHitLanded arrive after the health event).
            if (_pending.Count > 0)
            {
                foreach (Pending pending in _pending)
                {
                    bool crit = pending.Enemy != null && _critThisFrame.Contains(pending.Enemy);
                    if (!GameSettings.DamageNumbers)
                    {
                        continue;
                    }
                    string text = Mathf.RoundToInt(pending.Amount).ToString();
                    if (crit)
                    {
                        Spawn(pending.Position, text + "!", new Color(1f, 0.82f, 0.25f), 1.45f);
                    }
                    else
                    {
                        Spawn(pending.Position, text, Color.white, pending.Amount >= 60f ? 1.2f : 0.9f);
                    }
                }
                _pending.Clear();
            }
            _critThisFrame.Clear();

            if (_pendingWave > 0)
            {
                int wave = _pendingWave;
                _pendingWave = -1;
                ShowWaveBanner(wave);
            }

            float dt = Time.deltaTime;
            Camera camera = _camera != null ? _camera : Camera.main;
            foreach (Number number in _numbers)
            {
                if (!number.Active)
                {
                    continue;
                }
                number.Age += dt;
                float t = number.Age / NumberSeconds;
                if (t >= 1f || camera == null)
                {
                    number.Active = false;
                    number.Text.gameObject.SetActive(false);
                    continue;
                }
                number.World += number.Velocity * dt;
                number.Velocity += Vector3.down * (6f * dt);
                Vector3 screen = camera.WorldToScreenPoint(number.World);
                if (screen.z <= 0f)
                {
                    number.Text.gameObject.SetActive(false);
                    continue;
                }
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out Vector2 local);
                RectTransform rect = number.Text.rectTransform;
                rect.anchoredPosition = local;
                float pop = t < 0.12f ? Mathf.Lerp(1.6f, 1f, t / 0.12f) : 1f;
                rect.localScale = Vector3.one * number.Scale * pop;
                Color color = number.Text.color;
                color.a = t < 0.65f ? 1f : 1f - (t - 0.65f) / 0.35f;
                number.Text.color = color;
                number.Text.gameObject.SetActive(true);
            }

            // Banner.
            if (_bannerAge < BannerSeconds)
            {
                _bannerAge += dt;
                float t = _bannerAge / BannerSeconds;
                _banner.alpha = t < 0.12f ? t / 0.12f : t > 0.75f ? Mathf.Clamp01(1f - (t - 0.75f) / 0.25f) : 1f;
                float scale = t < 0.12f ? Mathf.Lerp(1.35f, 1f, Mathf.SmoothStep(0f, 1f, t / 0.12f)) : 1f + (t - 0.12f) * 0.04f;
                _banner.transform.localScale = Vector3.one * scale;
            }
            else
            {
                _banner.alpha = 0f;
            }

            // Hurt flash and low-HP pulse.
            _hurtFlash = Mathf.Max(0f, _hurtFlash - dt / 0.45f);
            float low = 0f;
            if (_player.IsAlive && _player.Max > 0f && _player.Current / _player.Max < 0.3f)
            {
                low = 0.28f + 0.14f * Mathf.Sin(Time.time * 5f);
            }
            Color vignette = _vignette.color;
            vignette.a = Mathf.Max(_hurtFlash * 0.75f, low);
            _vignette.color = vignette;
        }

        private void ShowWaveBanner(int wave)
        {
            int count = _director.WaveCount;
            string title = $"ĐỢT {wave:00}/{count:00}";
            string subtitle;
            Color color = Color.white;
            switch (_director.CurrentGoal)
            {
                case WaveGoal.Boss:
                    bool final = wave >= count;
                    title = final ? "TRÙM CUỐI" : "MINI-BOSS";
                    subtitle = $"Đợt {wave:00} — {(_pendingBoss ?? "Boss")}";
                    color = final ? new Color(1f, 0.4f, 0.6f) : new Color(1f, 0.65f, 0.3f);
                    break;
                case WaveGoal.SurviveOrKill:
                    float seconds = _director.SurviveTimeRemaining;
                    subtitle = seconds > 0f
                        ? $"Sống sót {Mathf.CeilToInt(seconds)} giây hoặc tiêu diệt {_director.RemainingTarget} quái"
                        : $"Tiêu diệt {_director.RemainingTarget} quái";
                    break;
                default:
                    subtitle = $"Tiêu diệt {_director.RemainingTarget} quái";
                    break;
            }
            _pendingBoss = null;
            ShowBanner(title, subtitle, color);
        }

        private void ShowBanner(string title, string subtitle, Color color)
        {
            _bannerTitle.text = title;
            _bannerTitle.color = color;
            _bannerSubtitle.text = subtitle;
            _bannerAge = 0f;
        }

        private void Spawn(Vector3 world, string text, Color color, float scale)
        {
            Number number = _numbers[_nextNumber];
            _nextNumber = (_nextNumber + 1) % _numbers.Count;
            number.Active = true;
            number.Age = 0f;
            number.World = world + new Vector3(Random.Range(-0.3f, 0.3f), 0f, Random.Range(-0.2f, 0.2f));
            number.Velocity = new Vector3(Random.Range(-0.6f, 0.6f), 3.2f, 0f);
            number.Scale = scale;
            number.Text.text = text;
            number.Text.color = color;
            number.Text.gameObject.SetActive(false); // positioned before it is shown (next LateUpdate step)
        }

        private static Texture2D MakeVignette(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HurtVignette", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 0.8f);
                    float a = Mathf.Clamp01((r - 0.55f) / 0.6f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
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
}
