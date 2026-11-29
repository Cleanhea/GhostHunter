using GhostHunter.Gameplay.Sanity;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 플레이어 개인 HP를 화면 좌측 하단에 카드형 가로 바로 표시한다(docs/project/death-system.md 0.2 · 2026-11-29 확정).
    /// Player 프리팹에 붙어 있으며 <b>로컬 소유 플레이어가 살아 있는 동안에만</b> 캔버스를 표시한다.
    /// 크기·여백·색상은 <see cref="SanitySystemSettings"/>에서 매 프레임 읽으므로 F2 튜닝 창에서 즉시 조정할 수 있다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HealthHud : MonoBehaviour
    {
        // StaminaHud(130) 위, 가구 드라이버 게이지(140) 아래.
        private const int CanvasSortingOrder = 135;
        private const float CardPadX = 14f;
        private const float CardPadTop = 10f;
        private const float CardPadBottom = 11f;
        private const float BadgeSize = 38f;
        private const float BadgeGap = 12f;
        private const float HeaderGap = 6f;
        private const float DamageShakeSeconds = 0.22f;
        private const float DamageShakeAmplitude = 6f;
        private const float HealFlashSeconds = 0.38f;

        [SerializeField] private SanityNetworkState _health;

        private readonly HudUiFactory _ui = new();
        private Canvas _canvas;
        private RectTransform _card;
        private Image _cardBackground;
        private Image _cardBorder;
        private Image _leftAccent;
        private Image _badgeBackground;
        private Image _vitalIcon;
        private RectTransform _vitalIconRect;
        private Text _tagLabel;
        private GameObject _invulnChip;
        private Image _invulnChipBg;
        private Text _invulnChipText;
        private Text _valueLabel;
        private RectTransform _headerRow;
        private RectTransform _trackRect;
        private RectTransform _trailRect;
        private RectTransform _fillRect;
        private RectTransform _fillTipRect;
        private Image _trail;
        private Image _fill;
        private Image _fillTip;

        private Sprite _heartSprite;
        private Sprite _shieldSprite;

        private bool _initialized;
        private int _lastHealth;
        private int _displayedHealth = -1;
        private int _displayedMaxHealth = -1;
        private string _cachedHealthText = string.Empty;
        private float _trailRatio = 1f;
        private float _trailDelayRemaining;
        private float _damageFlashRemaining;
        private float _damageShakeRemaining;
        private float _healFlashRemaining;
        private float _invulnVisualRemaining;
        private int _shownInvulnTenths = -1;
        private bool _showingShieldIcon;

        /// <summary>테스트·디버그용 — 현재 개인 HP HUD가 표시 중인가.</summary>
        public bool IsVisible => _canvas != null && _canvas.enabled;

        /// <summary>테스트·디버그용 — 마지막으로 표시한 HP 수치.</summary>
        public int DisplayedHealth => _displayedHealth;

        /// <summary>테스트·디버그용 — HP 라벨 문구("HP 100 / 100").</summary>
        public string HealthText => _cachedHealthText;

        /// <summary>테스트·디버그용 — 메인 HP 바 채움 비율(0~1).</summary>
        public float FillRatio => _fillRect != null ? _fillRect.anchorMax.x : 0f;

        /// <summary>테스트·레이아웃 검증용 — 기준 해상도 좌표계의 카드 외곽 영역.</summary>
        public Rect CardRect => _card != null
            ? new Rect(_card.anchoredPosition.x, _card.anchoredPosition.y, _card.sizeDelta.x, _card.sizeDelta.y)
            : default;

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
                _damageShakeRemaining = 0f;
                _healFlashRemaining = 0f;
                _invulnVisualRemaining = 0f;
            }
            else if (current < _lastHealth)
            {
                _trailDelayRemaining = settings.HudTrailDelaySeconds;
                _damageFlashRemaining = settings.HudDamageFlashSeconds;
                _damageShakeRemaining = DamageShakeSeconds;
                _invulnVisualRemaining = settings.PostAttackInvulnerabilitySeconds;
                _lastHealth = current;
            }
            else if (current > _lastHealth)
            {
                _trailRatio = Mathf.Max(_trailRatio, ratio);
                _healFlashRemaining = HealFlashSeconds;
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
            if (_damageShakeRemaining > 0f)
                _damageShakeRemaining = Mathf.Max(0f, _damageShakeRemaining - deltaTime);
            if (_healFlashRemaining > 0f)
                _healFlashRemaining = Mathf.Max(0f, _healFlashRemaining - deltaTime);
            if (_invulnVisualRemaining > 0f)
                _invulnVisualRemaining = Mathf.Max(0f, _invulnVisualRemaining - deltaTime);

            ApplyLayoutAndVisuals(settings, ratio);
            UpdateLabels(current, max);
            _canvas.enabled = true;
        }

        private void ApplyLayoutAndVisuals(SanitySystemSettings settings, float ratio)
        {
            float barWidth = settings.HudBarWidth;
            float barHeight = settings.HudBarHeight;
            float headerHeight = Mathf.Max(20f, settings.HudFontSize * 1.25f);
            float contentLeft = CardPadX + BadgeSize + BadgeGap;
            float cardWidth = contentLeft + barWidth + CardPadX;
            float cardHeight = CardPadTop + headerHeight + HeaderGap + barHeight + CardPadBottom;

            float shakeX = 0f;
            if (_damageShakeRemaining > 0f)
            {
                float progress = 1f - _damageShakeRemaining / DamageShakeSeconds;
                shakeX = Mathf.Sin(progress * 3.5f * 2f * Mathf.PI) * DamageShakeAmplitude * (1f - progress);
            }

            _card.sizeDelta = new Vector2(cardWidth, cardHeight);
            _card.anchoredPosition = new Vector2(settings.HudLeftMargin + shakeX, settings.HudBottomMargin);

            _headerRow.offsetMin = new Vector2(contentLeft, CardPadBottom + barHeight + HeaderGap);
            _headerRow.offsetMax = new Vector2(-CardPadX, -CardPadTop);

            _trackRect.offsetMin = new Vector2(contentLeft, CardPadBottom);
            _trackRect.offsetMax = new Vector2(-CardPadX, CardPadBottom + barHeight);

            _cardBackground.color = settings.HudBackgroundColor;
            _trail.color = settings.HudTrailColor;
            _trailRect.anchorMax = new Vector2(_trailRatio, 1f);
            _fillRect.anchorMax = new Vector2(ratio, 1f);

            bool lowHealth = ratio <= settings.HudLowHealthRatio;
            bool invulnerable = _invulnVisualRemaining > 0f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (lowHealth ? 7.5f : 4f));

            Color baseFill = lowHealth
                ? Color.Lerp(settings.HudLowHealthColor * 0.78f, settings.HudLowHealthColor, pulse)
                : settings.HudFillColor;
            baseFill.a = 1f;

            float dmgFlash = _damageFlashRemaining > 0f && settings.HudDamageFlashSeconds > 0f
                ? Mathf.Clamp01(_damageFlashRemaining / settings.HudDamageFlashSeconds)
                : 0f;
            float healFlash = _healFlashRemaining > 0f
                ? Mathf.Clamp01(_healFlashRemaining / HealFlashSeconds)
                : 0f;

            Color fillColor = Color.Lerp(baseFill, Color.white, dmgFlash * 0.78f);
            if (healFlash > 0f)
                fillColor = Color.Lerp(fillColor, HudUiFactory.CashMint, healFlash * 0.55f);
            _fill.color = fillColor;

            // 채움 끝부분 하이라이트 팁 — 바가 거의 비었거나 가득 찼을 때는 숨겨 끝선이 어색하게 튀지 않게 한다.
            bool showTip = ratio > 0.03f && ratio < 0.985f;
            if (_fillTip.enabled != showTip)
                _fillTip.enabled = showTip;
            if (showTip)
            {
                _fillTipRect.anchorMin = new Vector2(ratio, 0f);
                _fillTipRect.anchorMax = new Vector2(ratio, 1f);
                _fillTip.color = new Color(1f, 1f, 1f, 0.75f + 0.25f * dmgFlash);
            }

            // 좌측 강조선·외곽 테두리·배지 상태 색 전환.
            Color accentColor = invulnerable
                ? HudUiFactory.WarmAmber
                : healFlash > 0.05f
                    ? Color.Lerp(baseFill, HudUiFactory.CashMint, healFlash)
                    : baseFill;
            _leftAccent.color = accentColor;

            Color borderColor = HudUiFactory.CardBorder;
            if (invulnerable)
                borderColor = new Color(1f, 0.85f, 0.42f, 0.45f + 0.45f * Mathf.PingPong(Time.unscaledTime * 5f, 1f));
            else if (dmgFlash > 0f)
                borderColor = Color.Lerp(HudUiFactory.CardBorder, new Color(1f, 0.88f, 0.88f, 0.95f), dmgFlash);
            else if (healFlash > 0f)
                borderColor = Color.Lerp(HudUiFactory.CardBorder, new Color(0.33f, 0.84f, 0.68f, 0.85f), healFlash);
            else if (lowHealth)
                borderColor = Color.Lerp(new Color(0.95f, 0.22f, 0.24f, 0.28f), new Color(1f, 0.26f, 0.26f, 0.82f), pulse);
            _cardBorder.color = borderColor;

            // 아이콘: 무적 중에는 방패, 평소에는 하트(저체력 시 두근거림 펄스).
            if (_showingShieldIcon != invulnerable)
            {
                _showingShieldIcon = invulnerable;
                _vitalIcon.sprite = invulnerable ? _shieldSprite : _heartSprite;
            }
            _vitalIcon.color = invulnerable
                ? HudUiFactory.WarmAmber
                : Color.Lerp(baseFill, Color.white, dmgFlash * 0.65f + 0.12f);
            _badgeBackground.color = invulnerable
                ? new Color(0.98f, 0.77f, 0.34f, 0.14f)
                : lowHealth
                    ? new Color(0.94f, 0.22f, 0.24f, 0.12f + 0.12f * pulse)
                    : new Color(1f, 1f, 1f, 0.055f);

            float iconScale = 1f;
            if (dmgFlash > 0f)
                iconScale += dmgFlash * 0.22f;
            else if (healFlash > 0f)
                iconScale += Mathf.Sin(healFlash * Mathf.PI) * 0.18f;
            else if (lowHealth && !invulnerable)
            {
                // 심장 박동 리듬(두근-두근).
                float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * 5.2f)), 4f);
                iconScale += beat * 0.16f;
            }
            _vitalIconRect.localScale = new Vector3(iconScale, iconScale, 1f);

            // 무적 칩("무적 2.4s").
            if (_invulnChip.activeSelf != invulnerable)
                _invulnChip.SetActive(invulnerable);
            if (invulnerable)
            {
                int tenths = Mathf.CeilToInt(_invulnVisualRemaining * 10f);
                if (tenths != _shownInvulnTenths)
                {
                    _shownInvulnTenths = tenths;
                    int whole = tenths / 10;
                    int frac = tenths % 10;
                    _invulnChipText.text = $"무적 {whole}.{frac}s";
                }
                _invulnChipBg.color = new Color(0.98f, 0.77f, 0.34f, 0.20f + 0.12f * pulse);
            }
            else
            {
                _shownInvulnTenths = -1;
            }

            // 수치 텍스트 크기·색상 동기화.
            if (_valueLabel.fontSize != settings.HudFontSize)
            {
                _valueLabel.fontSize = settings.HudFontSize;
                _tagLabel.fontSize = Mathf.Max(11, settings.HudFontSize - 4);
            }

            Color valueColor = lowHealth ? new Color(1f, 0.56f, 0.56f, 1f) : HudUiFactory.Paper;
            if (healFlash > 0f)
                valueColor = Color.Lerp(valueColor, HudUiFactory.CashMint, healFlash * 0.85f);
            else if (dmgFlash > 0f)
                valueColor = Color.Lerp(valueColor, Color.white, dmgFlash);
            _valueLabel.color = valueColor;
        }

        private void UpdateLabels(int current, int max)
        {
            if (_displayedHealth == current && _displayedMaxHealth == max)
                return;

            _displayedHealth = current;
            _displayedMaxHealth = max;
            _cachedHealthText = $"HP {current} / {max}";
            _valueLabel.text = $"{current} / {max}";
        }

        private void BuildCanvas(SanitySystemSettings settings, float ratio)
        {
            _canvas = _ui.CreateCanvas("HealthCanvas", transform, CanvasSortingOrder, settings.HudReferenceResolution);
            Font font = HudUiFactory.DefaultFont;

            Sprite cardSprite = _ui.CreateRoundedRectSprite(64, 12f, "HealthCardRuntime");
            Sprite borderSprite = _ui.CreateRoundedBorderSprite(64, 12f, 1.8f, "HealthBorderRuntime");
            Sprite shadowSprite = _ui.CreateSoftShadowSprite(64, 12f, 12f, "HealthShadowRuntime");
            Sprite trackSprite = _ui.CreateGlossBarSprite(48, 24, 9f, "HealthTrackRuntime", verticalGloss: false);
            Sprite fillSprite = _ui.CreateGlossBarSprite(48, 24, 9f, "HealthFillRuntime", verticalGloss: true);
            Sprite trackRimSprite = _ui.CreateRoundedBorderSprite(32, 6f, 1.3f, "HealthTrackRimRuntime");
            Sprite badgeSprite = _ui.CreateRoundedRectSprite(48, 10f, "HealthBadgeRuntime");
            Sprite badgeRimSprite = _ui.CreateRoundedBorderSprite(48, 10f, 1.5f, "HealthBadgeRimRuntime");
            Sprite chipSprite = _ui.CreateRoundedRectSprite(32, 8f, "HealthChipRuntime");
            Sprite whiteSprite = _ui.CreateWhiteSprite("HealthWhiteRuntime");
            _heartSprite = _ui.CreateHeartIconSprite(64, "HealthHeartIconRuntime");
            _shieldSprite = _ui.CreateShieldIconSprite(64, "HealthShieldIconRuntime");

            // 카드 루트(좌측 하단 고정).
            _card = HudUiFactory.CreateRect("HealthCard", _canvas.transform);
            _card.anchorMin = Vector2.zero;
            _card.anchorMax = Vector2.zero;
            _card.pivot = Vector2.zero;

            // 부드러운 외곽 드롭 섀도우.
            Image shadow = HudUiFactory.CreateSlicedImage("Shadow", _card, shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-12f, -12f), new Vector2(12f, 12f));

            // 다크 잉크 글래스 카드 표면.
            _cardBackground = HudUiFactory.CreateSlicedImage("Surface", _card, cardSprite, settings.HudBackgroundColor);
            HudUiFactory.Stretch(_cardBackground.rectTransform);

            // 상단 1px 미세 광택선.
            Image sheen = HudUiFactory.CreateImage("TopSheen", _card, whiteSprite);
            sheen.color = HudUiFactory.TopSheen;
            sheen.rectTransform.anchorMin = new Vector2(0f, 1f);
            sheen.rectTransform.anchorMax = new Vector2(1f, 1f);
            sheen.rectTransform.offsetMin = new Vector2(14f, -2f);
            sheen.rectTransform.offsetMax = new Vector2(-14f, -1f);

            // 좌측 상태 액센트 바.
            _leftAccent = HudUiFactory.CreateSlicedImage("LeftAccent", _card, chipSprite, settings.HudFillColor);
            _leftAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            _leftAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            _leftAccent.rectTransform.offsetMin = new Vector2(4f, 10f);
            _leftAccent.rectTransform.offsetMax = new Vector2(7.5f, -10f);

            // 좌측 바이탈 아이콘 배지.
            RectTransform badge = HudUiFactory.CreateRect("VitalBadge", _card);
            badge.anchorMin = new Vector2(0f, 0.5f);
            badge.anchorMax = new Vector2(0f, 0.5f);
            badge.pivot = new Vector2(0f, 0.5f);
            badge.sizeDelta = new Vector2(BadgeSize, BadgeSize);
            badge.anchoredPosition = new Vector2(CardPadX, 0f);

            _badgeBackground = HudUiFactory.CreateSlicedImage("BadgeBg", badge, badgeSprite, new Color(1f, 1f, 1f, 0.055f));
            Image badgeRim = HudUiFactory.CreateSlicedImage("BadgeRim", badge, badgeRimSprite, new Color(1f, 1f, 1f, 0.12f));
            HudUiFactory.Stretch(badgeRim.rectTransform);

            _vitalIcon = HudUiFactory.CreateImage("VitalIcon", badge, _heartSprite);
            _vitalIcon.preserveAspect = true;
            _vitalIconRect = _vitalIcon.rectTransform;
            HudUiFactory.Stretch(_vitalIconRect, new Vector2(7f, 7f), new Vector2(-7f, -7f));

            // 헤더 행("HP" 태그 + 무적 칩 + 우측 수치).
            _headerRow = HudUiFactory.CreateRect("HeaderRow", _card);
            _headerRow.anchorMin = Vector2.zero;
            _headerRow.anchorMax = Vector2.one;

            _tagLabel = HudUiFactory.CreateText("TagLabel", _headerRow, font, "HP",
                Mathf.Max(11, settings.HudFontSize - 4), TextAnchor.MiddleLeft, HudUiFactory.PaperDim, FontStyle.Bold);

            // 3초 무적 상태 칩.
            RectTransform chipRect = HudUiFactory.CreateRect("InvulnChip", _headerRow);
            chipRect.anchorMin = new Vector2(0f, 0.5f);
            chipRect.anchorMax = new Vector2(0f, 0.5f);
            chipRect.pivot = new Vector2(0f, 0.5f);
            chipRect.anchoredPosition = new Vector2(34f, 0f);
            chipRect.sizeDelta = new Vector2(76f, 18f);
            _invulnChipBg = HudUiFactory.CreateSlicedImage("ChipBg", chipRect, chipSprite, new Color(0.98f, 0.77f, 0.34f, 0.22f));
            _invulnChipText = HudUiFactory.CreateText("ChipText", chipRect, font, string.Empty, 11,
                TextAnchor.MiddleCenter, HudUiFactory.WarmAmber, FontStyle.Bold, addShadow: false);
            _invulnChip = chipRect.gameObject;
            _invulnChip.SetActive(false);

            _valueLabel = HudUiFactory.CreateText("HealthLabel", _headerRow, font, string.Empty,
                settings.HudFontSize, TextAnchor.MiddleRight, HudUiFactory.Paper, FontStyle.Bold);

            // 바 트랙 + 잔상 + 메인 필 + 25/50/75 눈금 + 끝단 글로우.
            _trackRect = HudUiFactory.CreateRect("HealthBar", _card);
            _trackRect.anchorMin = Vector2.zero;
            _trackRect.anchorMax = Vector2.right;

            Image trackBg = HudUiFactory.CreateSlicedImage("TrackBg", _trackRect, trackSprite, HudUiFactory.TrackSurface);
            HudUiFactory.Stretch(trackBg.rectTransform);

            _trail = HudUiFactory.CreateSlicedImage("DamageTrail", _trackRect, fillSprite, settings.HudTrailColor);
            _trailRect = _trail.rectTransform;
            _trailRect.anchorMin = Vector2.zero;
            _trailRect.anchorMax = new Vector2(ratio, 1f);
            _trailRect.offsetMin = Vector2.zero;
            _trailRect.offsetMax = Vector2.zero;

            _fill = HudUiFactory.CreateSlicedImage("Fill", _trackRect, fillSprite, settings.HudFillColor);
            _fillRect = _fill.rectTransform;
            _fillRect.anchorMin = Vector2.zero;
            _fillRect.anchorMax = new Vector2(ratio, 1f);
            _fillRect.offsetMin = Vector2.zero;
            _fillRect.offsetMax = Vector2.zero;

            // 25 / 50 / 75% 눈금선(공격 등급별 2~3타 기준 체감 강화).
            for (int i = 1; i <= 3; i++)
            {
                float x = i * 0.25f;
                Image tick = HudUiFactory.CreateImage($"Tick_{i * 25}", _trackRect, whiteSprite);
                tick.color = new Color(0f, 0f, 0f, 0.32f);
                RectTransform tickRect = tick.rectTransform;
                tickRect.anchorMin = new Vector2(x, 0f);
                tickRect.anchorMax = new Vector2(x, 1f);
                tickRect.pivot = new Vector2(0.5f, 0.5f);
                tickRect.sizeDelta = new Vector2(1.5f, 0f);
                tickRect.anchoredPosition = Vector2.zero;
            }

            // 채움 선단 미세 하이라이트.
            _fillTip = HudUiFactory.CreateImage("FillTip", _trackRect, whiteSprite);
            _fillTip.color = new Color(1f, 1f, 1f, 0.78f);
            _fillTipRect = _fillTip.rectTransform;
            _fillTipRect.anchorMin = new Vector2(ratio, 0f);
            _fillTipRect.anchorMax = new Vector2(ratio, 1f);
            _fillTipRect.pivot = new Vector2(1f, 0.5f);
            _fillTipRect.sizeDelta = new Vector2(2.5f, -2f);
            _fillTipRect.anchoredPosition = Vector2.zero;

            Image trackRim = HudUiFactory.CreateSlicedImage("TrackRim", _trackRect, trackRimSprite, new Color(1f, 1f, 1f, 0.12f));
            HudUiFactory.Stretch(trackRim.rectTransform);

            // 카드 최상단 외곽 테두리.
            _cardBorder = HudUiFactory.CreateSlicedImage("Border", _card, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(_cardBorder.rectTransform);
        }
    }
}
