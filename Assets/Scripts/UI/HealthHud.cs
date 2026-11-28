using GhostHunter.Gameplay.Sanity;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 플레이어 개인 HP를 화면 좌측 하단에 가로 바로 표시한다(docs/project/death-system.md 0.2 · 2026-11-29 확정).
    /// Player 프리팹에 붙어 있으며 <b>로컬 소유 플레이어가 살아 있는 동안에만</b> 캔버스를 표시한다.
    /// 크기·여백·색상은 <see cref="SanitySystemSettings"/>에서 매 프레임 읽으므로 F2 튜닝 창에서 즉시 조정할 수 있다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HealthHud : MonoBehaviour
    {
        // StaminaHud(130) 위, 가구 드라이버 게이지(140) 아래.
        private const int CanvasSortingOrder = 135;

        [SerializeField] private SanityNetworkState _health;

        private readonly HudUiFactory _ui = new();
        private Canvas _canvas;
        private RectTransform _bar;
        private RectTransform _trailRect;
        private RectTransform _fillRect;
        private RectTransform _labelRect;
        private Image _background;
        private Image _trail;
        private Image _fill;
        private Outline _border;
        private Text _label;

        private bool _initialized;
        private int _lastHealth;
        private int _displayedHealth = -1;
        private int _displayedMaxHealth = -1;
        private float _trailRatio = 1f;
        private float _trailDelayRemaining;
        private float _damageFlashRemaining;
        private float _invulnVisualRemaining;

        /// <summary>테스트·디버그용 — 현재 개인 HP HUD가 표시 중인가.</summary>
        public bool IsVisible => _canvas != null && _canvas.enabled;

        /// <summary>테스트·디버그용 — 마지막으로 표시한 HP 수치.</summary>
        public int DisplayedHealth => _displayedHealth;

        /// <summary>테스트·디버그용 — HP 라벨 문구("HP 100 / 100").</summary>
        public string HealthText => _label != null ? _label.text : string.Empty;

        /// <summary>테스트·디버그용 — 메인 HP 바 채움 비율(0~1).</summary>
        public float FillRatio => _fillRect != null ? _fillRect.anchorMax.x : 0f;

        private void Awake()
        {
            if (_health == null)
            {
                Debug.LogError($"{nameof(HealthHud)}: SanityNetworkState 가 Player 프리팹에 배선되지 않았습니다.", this);
                enabled = false;
            }
        }

        private void OnDestroy() => _ui.Dispose();

        private void LateUpdate()
        {
            SanitySystemSettings settings = _health != null ? _health.Settings : null;
            if (_health == null || !_health.IsLocalOwner || !_health.IsAlive || settings == null)
            {
                _initialized = false;
                if (_canvas != null)
                    _canvas.enabled = false;
                return;
            }

            int current = _health.Health;
            int max = _health.MaximumHealth;
            float ratio = _health.HealthRatio;

            if (_canvas == null)
                BuildCanvas(settings, ratio);

            if (!_initialized)
            {
                _initialized = true;
                _lastHealth = current;
                _trailRatio = ratio;
                _trailDelayRemaining = 0f;
                _damageFlashRemaining = 0f;
                _invulnVisualRemaining = 0f;
            }
            else if (current < _lastHealth)
            {
                _trailDelayRemaining = settings.HudTrailDelaySeconds;
                _damageFlashRemaining = settings.HudDamageFlashSeconds;
                _invulnVisualRemaining = settings.PostAttackInvulnerabilitySeconds;
                _lastHealth = current;
            }
            else if (current > _lastHealth)
            {
                _trailRatio = Mathf.Max(_trailRatio, ratio);
                _lastHealth = current;
            }

            float deltaTime = Time.unscaledDeltaTime;
            if (_trailDelayRemaining > 0f)
                _trailDelayRemaining = Mathf.Max(0f, _trailDelayRemaining - deltaTime);
            else if (_trailRatio > ratio)
                _trailRatio = Mathf.MoveTowards(_trailRatio, ratio, deltaTime * settings.HudTrailSpeed);
            else
                _trailRatio = ratio;

            if (_damageFlashRemaining > 0f)
                _damageFlashRemaining = Mathf.Max(0f, _damageFlashRemaining - deltaTime);
            if (_invulnVisualRemaining > 0f)
                _invulnVisualRemaining = Mathf.Max(0f, _invulnVisualRemaining - deltaTime);

            ApplyLayout(settings, ratio);
            UpdateLabel(current, max);
            _canvas.enabled = true;
        }

        private void ApplyLayout(SanitySystemSettings settings, float ratio)
        {
            _bar.sizeDelta = new Vector2(settings.HudBarWidth, settings.HudBarHeight);
            _bar.anchoredPosition = new Vector2(settings.HudLeftMargin, settings.HudBottomMargin);
            _background.color = settings.HudBackgroundColor;
            _trail.color = settings.HudTrailColor;
            _trailRect.anchorMax = new Vector2(_trailRatio, 1f);
            _fillRect.anchorMax = new Vector2(ratio, 1f);

            Color fillColor = ratio <= settings.HudLowHealthRatio
                ? Color.Lerp(settings.HudLowHealthColor * 0.75f, settings.HudLowHealthColor,
                    Mathf.PingPong(Time.unscaledTime * 3.5f, 1f))
                : settings.HudFillColor;
            fillColor.a = 1f;

            if (_damageFlashRemaining > 0f && settings.HudDamageFlashSeconds > 0f)
            {
                float flash = Mathf.Clamp01(_damageFlashRemaining / settings.HudDamageFlashSeconds);
                fillColor = Color.Lerp(fillColor, Color.white, flash * 0.75f);
            }

            _fill.color = fillColor;

            if (_border != null)
            {
                _border.effectColor = _invulnVisualRemaining > 0f
                    ? new Color(1f, 0.92f, 0.55f, 0.5f + 0.4f * Mathf.PingPong(Time.unscaledTime * 6f, 1f))
                    : new Color(0f, 0f, 0f, 0.85f);
            }

            if (_label.fontSize != settings.HudFontSize)
            {
                _label.fontSize = settings.HudFontSize;
                _labelRect.sizeDelta = new Vector2(0f, settings.HudFontSize * 1.45f);
            }
        }

        private void UpdateLabel(int current, int max)
        {
            if (_displayedHealth == current && _displayedMaxHealth == max)
                return;

            _displayedHealth = current;
            _displayedMaxHealth = max;
            _label.text = $"HP {current} / {max}";
        }

        private void BuildCanvas(SanitySystemSettings settings, float ratio)
        {
            _canvas = _ui.CreateCanvas("HealthCanvas", transform, CanvasSortingOrder, settings.HudReferenceResolution);
            Sprite white = _ui.CreateWhiteSprite("HealthWhiteRuntime");
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _bar = HudUiFactory.CreateRect("HealthBar", _canvas.transform);
            _bar.anchorMin = Vector2.zero;
            _bar.anchorMax = Vector2.zero;
            _bar.pivot = Vector2.zero;
            _background = _bar.gameObject.AddComponent<Image>();
            _background.sprite = white;
            _background.raycastTarget = false;

            _border = _bar.gameObject.AddComponent<Outline>();
            _border.effectColor = new Color(0f, 0f, 0f, 0.85f);
            _border.effectDistance = new Vector2(2f, -2f);

            _trail = HudUiFactory.CreateImage("DamageTrail", _bar, white);
            _trailRect = _trail.rectTransform;
            _trailRect.anchorMin = Vector2.zero;
            _trailRect.anchorMax = new Vector2(ratio, 1f);

            _fill = HudUiFactory.CreateImage("Fill", _bar, white);
            _fillRect = _fill.rectTransform;
            _fillRect.anchorMin = Vector2.zero;
            _fillRect.anchorMax = new Vector2(ratio, 1f);

            _labelRect = HudUiFactory.CreateRect("HealthLabel", _bar);
            _labelRect.anchorMin = new Vector2(0f, 1f);
            _labelRect.anchorMax = new Vector2(1f, 1f);
            _labelRect.pivot = new Vector2(0f, 0f);
            _labelRect.anchoredPosition = new Vector2(0f, 6f);
            _labelRect.sizeDelta = new Vector2(0f, settings.HudFontSize * 1.45f);

            _label = _labelRect.gameObject.AddComponent<Text>();
            _label.font = font;
            _label.fontStyle = FontStyle.Bold;
            _label.fontSize = settings.HudFontSize;
            _label.alignment = TextAnchor.LowerLeft;
            _label.color = Color.white;
            _label.raycastTarget = false;
            _label.horizontalOverflow = HorizontalWrapMode.Overflow;
            _label.verticalOverflow = VerticalWrapMode.Overflow;

            Shadow shadow = _label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
        }
    }
}
