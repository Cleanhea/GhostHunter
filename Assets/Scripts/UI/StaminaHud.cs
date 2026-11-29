using GhostHunter.Gameplay.Player;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 스태미나를 화면 아래 가운데(입 안 용량 카드 위쪽)에 슬림 캡슐 가로 바로 띄운다.
    /// 바는 왼쪽에서 채워지고, 스태미나가 가득 차 있으면 잠시 뒤 서서히 사라진다(<see cref="StaminaSettings.AlwaysShowBar"/> 로 유지 가능).
    /// 지침 구간에서는 따뜻한 앰버, 탈진 시에는 경고 레드로 맥동해 상태를 직관적으로 보여 준다.
    /// Player 프리팹에 붙어 있으며 <b>로컬 소유 플레이어에서만</b> 캔버스를 만든다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StaminaHud : MonoBehaviour
    {
        // 가구 드라이버 게이지(140) 아래 — 화면 가운데 근처를 쓰는 게이지·퀵슬롯 휠이 위에 그려진다.
        private const int CanvasSortingOrder = 130;

        // 이 비율 이상이면 가득 찬 것으로 본다(부동소수 오차 방지).
        private const float FullRatio = 0.9999f;

        private const float BackdropPadLeft = 32f;
        private const float BackdropPadRight = 10f;
        private const float BackdropPadY = 7f;
        private const float IconSize = 16f;

        [SerializeField] private PlayerStamina _stamina;

        private readonly HudUiFactory _ui = new();
        private Canvas _canvas;
        private CanvasGroup _group;
        private RectTransform _backdrop;
        private Image _backdropBorder;
        private Image _boltIcon;
        private RectTransform _bar;
        private RectTransform _fillRect;
        private RectTransform _fillTipRect;
        private Image _background;
        private Image _fill;
        private Image _fillTip;
        private float _alpha;
        private float _fullSeconds;

        /// <summary>테스트·레이아웃 검증용 — 기준 해상도 좌표계의 스태미나 캡슐 외곽 영역.</summary>
        public Rect BackdropRect
        {
            get
            {
                if (_backdrop == null)
                    return default;
                StaminaSettings settings = _stamina != null ? _stamina.Settings : null;
                float refWidth = settings != null ? settings.ReferenceResolution.x : 1920f;
                float halfW = _backdrop.sizeDelta.x * 0.5f;
                float left = refWidth * 0.5f + _backdrop.anchoredPosition.x - halfW;
                return new Rect(left, _backdrop.anchoredPosition.y, _backdrop.sizeDelta.x, _backdrop.sizeDelta.y);
            }
        }

        private void Awake()
        {
            if (_stamina == null)
            {
                Debug.LogError($"{nameof(StaminaHud)}: PlayerStamina 가 Player 프리팹에 배선되지 않았습니다.", this);
                enabled = false;
            }
        }

        private void LateUpdate()
        {
            StaminaSettings settings = _stamina.Settings;
            if (!_stamina.IsLocalOwner || settings == null)
            {
                if (_canvas != null)
                    _canvas.enabled = false;
                return;
            }

            float ratio = _stamina.Ratio;
            if (_canvas == null)
                BuildCanvas(settings, ratio);

            ApplyLayout(settings);
            ApplyRuntimeState(settings, ratio);

            float deltaTime = Time.unscaledDeltaTime;
            bool full = ratio >= FullRatio;
            _fullSeconds = full ? _fullSeconds + deltaTime : 0f;
            float target = settings.AlwaysShowBar || _stamina.Exhausted || _fullSeconds < settings.HideDelaySeconds ? 1f : 0f;
            _alpha = Mathf.MoveTowards(_alpha, target, deltaTime / settings.FadeSeconds);

            _group.alpha = _alpha;
            // 완전히 사라졌으면 그리지도 않는다.
            _canvas.enabled = _alpha > 0.001f;
        }

        private void OnDestroy() => _ui.Dispose();

        private void ApplyLayout(StaminaSettings settings)
        {
            _bar.sizeDelta = new Vector2(settings.BarWidth, settings.BarHeight);
            _bar.anchoredPosition = new Vector2(0f, settings.BottomMargin);
            _background.color = settings.BackgroundColor;
            _fill.color = settings.BarColor;

            // 외곽 캡슐은 바를 감싸되 왼쪽에 번개 아이콘 여유(BackdropPadLeft)를 둔다.
            float totalWidth = settings.BarWidth + BackdropPadLeft + BackdropPadRight;
            float totalHeight = settings.BarHeight + BackdropPadY * 2f;
            float centerShiftX = (BackdropPadRight - BackdropPadLeft) * 0.5f;
            _backdrop.sizeDelta = new Vector2(totalWidth, totalHeight);
            _backdrop.anchoredPosition = new Vector2(centerShiftX, settings.BottomMargin - BackdropPadY);
        }

        private void ApplyRuntimeState(StaminaSettings settings, float ratio)
        {
            _fillRect.anchorMax = new Vector2(ratio, 1f);

            bool exhausted = _stamina.Exhausted;
            bool low = !exhausted && settings.SlowStartRatio > 0f && ratio <= settings.SlowStartRatio;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);

            Color fillColor = settings.BarColor;
            Color iconColor = HudUiFactory.Paper;
            Color borderColor = HudUiFactory.CardBorder;

            if (exhausted)
            {
                fillColor = Color.Lerp(new Color(0.92f, 0.24f, 0.26f, 1f), new Color(1f, 0.45f, 0.42f, 1f), pulse);
                iconColor = fillColor;
                borderColor = new Color(0.95f, 0.28f, 0.30f, 0.35f + 0.45f * pulse);
            }
            else if (low)
            {
                float t = 1f - Mathf.Clamp01(ratio / Mathf.Max(0.01f, settings.SlowStartRatio));
                fillColor = Color.Lerp(settings.BarColor, HudUiFactory.WarmAmber, 0.45f + 0.45f * t);
                iconColor = Color.Lerp(HudUiFactory.Paper, HudUiFactory.WarmAmber, 0.7f);
                borderColor = new Color(0.98f, 0.77f, 0.34f, 0.28f + 0.2f * t);
            }

            _fill.color = fillColor;
            _boltIcon.color = iconColor;
            _backdropBorder.color = borderColor;

            bool showTip = ratio > 0.03f && ratio < 0.985f;
            if (_fillTip.enabled != showTip)
                _fillTip.enabled = showTip;
            if (showTip)
            {
                _fillTipRect.anchorMin = new Vector2(ratio, 0f);
                _fillTipRect.anchorMax = new Vector2(ratio, 1f);
            }
        }

        private void BuildCanvas(StaminaSettings settings, float ratio)
        {
            _canvas = _ui.CreateCanvas("StaminaCanvas", transform, CanvasSortingOrder, settings.ReferenceResolution);
            _group = _canvas.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            Sprite cardSprite = _ui.CreateRoundedRectSprite(48, 10f, "StaminaCardRuntime");
            Sprite borderSprite = _ui.CreateRoundedBorderSprite(48, 10f, 1.5f, "StaminaBorderRuntime");
            Sprite shadowSprite = _ui.CreateSoftShadowSprite(48, 10f, 10f, "StaminaShadowRuntime");
            Sprite trackSprite = _ui.CreateGlossBarSprite(48, 20, 8f, "StaminaTrackRuntime", verticalGloss: false);
            Sprite fillSprite = _ui.CreateGlossBarSprite(48, 20, 8f, "StaminaFillRuntime", verticalGloss: true);
            Sprite boltSprite = _ui.CreateBoltIconSprite(48, "StaminaBoltIconRuntime");
            Sprite whiteSprite = _ui.CreateWhiteSprite("StaminaWhiteRuntime");

            // 스태미나 바 뒤쪽 슬림 다크 캡슐 + 번개 아이콘(StaminaBar 보다 먼저 그려져 배경이 된다).
            _backdrop = HudUiFactory.CreateRect("StaminaBackdrop", _canvas.transform);
            _backdrop.anchorMin = new Vector2(0.5f, 0f);
            _backdrop.anchorMax = new Vector2(0.5f, 0f);
            _backdrop.pivot = new Vector2(0.5f, 0f);

            Image shadow = HudUiFactory.CreateSlicedImage("Shadow", _backdrop, shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-10f, -10f), new Vector2(10f, 10f));

            Image surface = HudUiFactory.CreateSlicedImage("Surface", _backdrop, cardSprite, HudUiFactory.CardSurface);
            HudUiFactory.Stretch(surface.rectTransform);

            _boltIcon = HudUiFactory.CreateImage("BoltIcon", _backdrop, boltSprite);
            _boltIcon.preserveAspect = true;
            _boltIcon.color = HudUiFactory.Paper;
            RectTransform boltRect = _boltIcon.rectTransform;
            boltRect.anchorMin = new Vector2(0f, 0.5f);
            boltRect.anchorMax = new Vector2(0f, 0.5f);
            boltRect.pivot = new Vector2(0.5f, 0.5f);
            boltRect.sizeDelta = new Vector2(IconSize, IconSize);
            boltRect.anchoredPosition = new Vector2(BackdropPadLeft * 0.5f + 1f, 0f);

            _backdropBorder = HudUiFactory.CreateSlicedImage("Border", _backdrop, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(_backdropBorder.rectTransform);

            // StaminaBar — 테스트·F2 튜닝 계약을 유지하기 위해 Canvas 직계 자식으로 둔다.
            _bar = HudUiFactory.CreateRect("StaminaBar", _canvas.transform);
            _bar.anchorMin = new Vector2(0.5f, 0f);
            _bar.anchorMax = new Vector2(0.5f, 0f);
            _bar.pivot = new Vector2(0.5f, 0f);
            _background = _bar.gameObject.AddComponent<Image>();
            _background.sprite = trackSprite;
            _background.type = Image.Type.Sliced;
            _background.raycastTarget = false;

            _fill = HudUiFactory.CreateSlicedImage("Fill", _bar, fillSprite, settings.BarColor);
            _fillRect = _fill.rectTransform;
            _fillRect.anchorMin = Vector2.zero;
            _fillRect.anchorMax = new Vector2(ratio, 1f);
            _fillRect.offsetMin = Vector2.zero;
            _fillRect.offsetMax = Vector2.zero;

            _fillTip = HudUiFactory.CreateImage("FillTip", _bar, whiteSprite);
            _fillTip.color = new Color(1f, 1f, 1f, 0.85f);
            _fillTipRect = _fillTip.rectTransform;
            _fillTipRect.anchorMin = new Vector2(ratio, 0f);
            _fillTipRect.anchorMax = new Vector2(ratio, 1f);
            _fillTipRect.pivot = new Vector2(1f, 0.5f);
            _fillTipRect.sizeDelta = new Vector2(2f, -2f);
            _fillTipRect.anchoredPosition = Vector2.zero;
            _fillTip.enabled = ratio > 0.03f && ratio < 0.985f;

            // 가득 찬 채 스폰하면 바가 번쩍였다 사라지지 않고 처음부터 숨어 있게 한다.
            bool startsHidden = ratio >= FullRatio && !settings.AlwaysShowBar;
            _alpha = startsHidden ? 0f : 1f;
            _group.alpha = _alpha;
            _fullSeconds = startsHidden ? settings.HideDelaySeconds : 0f;
            ApplyLayout(settings);
        }
    }
}
