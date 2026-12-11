using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Theft;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 도둑질·입 운반 HUD(theft-system.md §4). Player 프리팹에 붙어 있고 <b>로컬 소유 플레이어에서만</b> 캔버스를 만든다.
    /// <list type="bullet">
    /// <item>재물을 조준하면 우측 하단에 "F 입에 넣기" / "F 물고 끌기" / "입 안 공간 부족" 카드(오른쪽 378·아래 161, 높이 50).</item>
    /// <item>화면 중앙 하단에 입 안 용량 카드 게이지 — 좌측 하단 개인 HP 카드와 동일한 하단 기준선(28px)에 정렬되고,
    /// 위쪽 스태미나 바(112px)와 겹치지 않는다. 볼 부풂 단계 눈금(30·60·90)과 조준 대상 용량 미리보기를 함께 표시한다.</item>
    /// <item>반출 구역에 재물을 뱉어 정산되면 화면 가운데 아래에 "+ n$"(#54d6ad) 수입 알림을 띄운다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TheftHud : MonoBehaviour
    {
        private const int CanvasSortingOrder = 205;
        private const string SwallowLabel = "입에 넣기";
        private const string DragLabel = "물고 끌기";
        private const string NoSpaceLabel = "입 안 공간 부족";
        private const string CapacityTitle = "입 안 용량";
        private const string DraggingTitle = "물고 끄는 중";

        private const float GaugeCardPadX = 14f;
        private const float GaugeCardPadTop = 10f;
        private const float GaugeCardPadBottom = 11f;
        private const float GaugeBadgeSize = 36f;
        private const float GaugeBadgeGap = 12f;
        private const float GaugeHeaderGap = 6f;
        private const float RejectShakeSeconds = 0.28f;
        private const float RejectShakeAmplitude = 7f;
        private const float FillSmoothSpeed = 9f;
        private const float ShoveHitMarkerSeconds = 0.22f;
        private const float BatHitMarkerSeconds = 0.30f;
        private const float ShoveVictimFlashSeconds = 0.28f;
        private const float BatVictimFlashSeconds = 0.36f;
        private static readonly Color ShoveHitMarkerColor = new(1f, 0.92f, 0.68f, 1f);
        private static readonly Color BatHitMarkerColor = new(1f, 0.56f, 0.24f, 1f);
        private static readonly Color ShoveVictimFlashColor = new(1f, 0.68f, 0.44f, 1f);
        private static readonly Color ShoveVictimFlashFadeColor = new(0.95f, 0.30f, 0.26f, 1f);
        private static readonly Color BatVictimFlashColor = new(1f, 0.48f, 0.22f, 1f);
        private static readonly Color BatVictimFlashFadeColor = new(0.92f, 0.14f, 0.16f, 1f);

        [SerializeField] private PlayerTheft _theft;
        [SerializeField] private PlayerMouth _mouth;

        private readonly HudUiFactory _ui = new();
        private TheftSettings _settings;
        private Canvas _canvas;

        // 우측 하단 물기 안내.
        private GameObject _prompt;
        private RectTransform _promptRect;
        private Image _promptBorder;
        private Image _promptAccent;
        private GameObject _promptKey;
        private RectTransform _promptLabelRect;
        private Text _promptLabel;
        private PlayerMouth.Prompt _shownPrompt = PlayerMouth.Prompt.None;
        private bool _shownPromptKey;

        // 중앙 하단 입 안 용량 게이지 카드.
        private GameObject _gauge;
        private RectTransform _gaugeCardRect;
        private Image _gaugeCardBorder;
        private Image _gaugeLeftAccent;
        private Image _gaugeBadgeBg;
        private Image _gaugeIcon;
        private Text _gaugeTitle;
        private Text _gaugeText;
        private RectTransform _gaugeFill;
        private Image _gaugeFillImage;
        private RectTransform _gaugeFillTip;
        private Image _gaugeFillTipImage;
        private RectTransform _gaugePreview;
        private Image _gaugePreviewImage;
        private readonly RectTransform[] _cheekTicks = new RectTransform[3];

        // 중앙 아래 "+ n$" 수입 팝업.
        private Text _price;
        private RectTransform _priceRect;

        // 밀치기 타격감 피드백(가해자 중앙 X 히트마커 · 피해자 방향성 화면 테두리 플래시).
        private RectTransform _shoveHitMarkerRect;
        private readonly Image[] _shoveHitTicks = new Image[4];
        private GameObject _shoveVictimFlashRoot;
        private readonly Image[] _shoveVictimEdges = new Image[4]; // 0=Top, 1=Bottom, 2=Left, 3=Right
        private readonly float[] _shoveVictimEdgeWeights = new float[4];

        private float _stolenAt = float.NegativeInfinity;
        private float _rejectedAt = float.NegativeInfinity;
        private float _shoveHitAt = float.NegativeInfinity;
        private float _shoveHitIntensity = 1f;
        private bool _shoveHitWasBat;
        private float _shoveVictimAt = float.NegativeInfinity;
        private float _shoveVictimIntensity = 1f;
        private bool _shoveVictimWasBat;
        private float _displayedRatio;
        private bool _gaugeWasVisible;
        private int _shownUsed = -1;
        private int _shownMax = -1;
        private bool _shownDragging;
        private bool _subscribed;

        // 조준 대상 점유 용량 캐시(매 프레임 MeasureVolume 재계산 방지).
        private FurnitureGrabTarget _cachedTargetFurniture;
        private Valuable _cachedTargetValuable;
        private int _cachedTargetCapacity;

        /// <summary>테스트·디버그용 — 지금 물기 안내가 보이는가.</summary>
        public bool IsPromptVisible => _prompt != null && _prompt.activeSelf;

        /// <summary>테스트·디버그용 — 지금 안내 문구("입에 넣기" 등).</summary>
        public string PromptText => _promptLabel != null ? _promptLabel.text : string.Empty;

        /// <summary>테스트·디버그용 — 지금 용량 게이지가 보이는가.</summary>
        public bool IsGaugeVisible => _gauge != null && _gauge.activeSelf;

        /// <summary>테스트·디버그용 — 게이지 숫자("30 / 100").</summary>
        public string GaugeText => _gaugeText != null ? _gaugeText.text : string.Empty;

        /// <summary>테스트·디버그용 — 마지막으로 띄운 가격 문구.</summary>
        public string PriceText => _price != null ? _price.text : string.Empty;

        /// <summary>테스트·디버그용 — 밀치기 가해자 조준점 히트마커가 보이는가.</summary>
        public bool IsShoveHitMarkerVisible =>
            _shoveHitMarkerRect != null && _shoveHitMarkerRect.gameObject.activeSelf;

        /// <summary>테스트·디버그용 — 밀치기 피해자 화면 테두리 플래시가 보이는가.</summary>
        public bool IsShoveVictimFlashVisible =>
            _shoveVictimFlashRoot != null && _shoveVictimFlashRoot.activeSelf;

        /// <summary>테스트·레이아웃 검증용 — 기준 해상도 좌표계의 입 안 용량 카드 외곽 영역.</summary>
        public Rect GaugeCardRect
        {
            get
            {
                if (_gaugeCardRect == null)
                    return default;
                float refWidth = _settings != null ? _settings.ReferenceResolution.x : 1920f;
                float halfW = _gaugeCardRect.sizeDelta.x * 0.5f;
                float left = refWidth * 0.5f + _gaugeCardRect.anchoredPosition.x - halfW;
                return new Rect(left, _gaugeCardRect.anchoredPosition.y, _gaugeCardRect.sizeDelta.x, _gaugeCardRect.sizeDelta.y);
            }
        }

        private void Awake()
        {
            if (_theft == null || _mouth == null || _theft.Settings == null)
            {
                Debug.LogError($"{nameof(TheftHud)}: 도둑질·입 컴포넌트가 Player 프리팹에 배선되지 않았습니다.", this);
                enabled = false;
                return;
            }
            _settings = _theft.Settings;
        }

        private void LateUpdate()
        {
            bool local = _theft.IsSpawned && _theft.IsOwner;
            if (!local)
            {
                Unsubscribe();
                if (_canvas != null && _canvas.gameObject.activeSelf)
                    _canvas.gameObject.SetActive(false);
                return;
            }

            if (_canvas == null)
                BuildCanvas();
            if (!_canvas.gameObject.activeSelf)
                _canvas.gameObject.SetActive(true);
            if (!_subscribed)
            {
                _theft.LocalStealConfirmed += OnStealConfirmed;
                _mouth.LocalBiteRejected += OnBiteRejected;
                PlayerShoveController.LocalShoveFeedback += OnShoveFeedback;
                _subscribed = true;
            }

            UpdatePrompt();
            UpdateGauge();
            UpdatePrice();
            UpdateShoveFeedback();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            _ui.Dispose();
        }

        private void UpdatePrompt()
        {
            PlayerMouth.Prompt prompt = _mouth.CurrentPrompt;
            float rejectElapsed = Time.time - _rejectedAt;
            bool flashing = rejectElapsed < _settings.NoSpaceFlashSeconds
                && (_mouth.TargetFurniture != null || _mouth.TargetValuable != null);
            if (flashing)
                prompt = PlayerMouth.Prompt.NoSpace;

            bool show = prompt != PlayerMouth.Prompt.None;
            if (_prompt.activeSelf != show)
                _prompt.SetActive(show);
            if (!show)
                return;

            bool withKey = prompt != PlayerMouth.Prompt.NoSpace;
            if (_shownPrompt != prompt || _shownPromptKey != withKey)
            {
                _shownPrompt = prompt;
                _shownPromptKey = withKey;
                string label = prompt switch
                {
                    PlayerMouth.Prompt.Drag => DragLabel,
                    PlayerMouth.Prompt.NoSpace => NoSpaceLabel,
                    _ => SwallowLabel,
                };
                _promptLabel.text = label;
                _promptKey.SetActive(withKey);

                Color accent = prompt switch
                {
                    PlayerMouth.Prompt.Drag => HudUiFactory.WarmAmber,
                    PlayerMouth.Prompt.NoSpace => HudUiFactory.AlertCrimson,
                    _ => HudUiFactory.CashMint,
                };
                _promptAccent.color = accent;
                _promptLabel.color = prompt == PlayerMouth.Prompt.NoSpace
                    ? new Color(1f, 0.72f, 0.72f, 1f)
                    : HudUiFactory.Paper;

                // 문구 길이에 맞춰 카드 폭을 조정한다(오른쪽 끝은 원문 여백 378px에 고정).
                float height = _settings.PromptSize.y;
                float keySize = Mathf.Round(height * 0.56f);
                float padding = Mathf.Round((height - keySize) * 0.5f);
                float left = withKey ? 10f + padding + keySize + 10f : 16f;
                _promptLabelRect.offsetMin = new Vector2(left, 0f);
                float width = left + _promptLabel.preferredWidth + 18f;
                _promptRect.sizeDelta = new Vector2(Mathf.Max(_settings.PromptSize.x, width), height);
            }

            // 공간 부족 거절 시 짧은 수평 미세 흔들림 + 경고 테두리.
            float shakeX = ComputeRejectShake(rejectElapsed);
            _promptRect.anchoredPosition = new Vector2(-_settings.PromptRightMargin + shakeX, _settings.PromptBottomMargin);
            _promptBorder.color = prompt == PlayerMouth.Prompt.NoSpace
                ? new Color(0.95f, 0.28f, 0.30f, 0.48f + 0.36f * Mathf.PingPong(Time.unscaledTime * 6f, 1f))
                : HudUiFactory.CardBorder;
        }

        private void UpdateGauge()
        {
            int used = _mouth.UsedCapacity;
            int max = Mathf.Max(1, _mouth.MaxCapacity);
            bool dragging = _mouth.IsDragging;
            PlayerMouth.Prompt prompt = _mouth.CurrentPrompt;
            bool show = used > 0 || prompt != PlayerMouth.Prompt.None || dragging;

            if (_gauge.activeSelf != show)
            {
                _gauge.SetActive(show);
                if (!show)
                    _gaugeWasVisible = false;
            }
            if (!show)
                return;

            float targetRatio = Mathf.Clamp01(used / (float)max);
            if (!_gaugeWasVisible)
            {
                _gaugeWasVisible = true;
                _displayedRatio = targetRatio;
            }
            else
            {
                _displayedRatio = Mathf.Lerp(_displayedRatio, targetRatio,
                    1f - Mathf.Exp(-FillSmoothSpeed * Time.unscaledDeltaTime));
                if (Mathf.Abs(_displayedRatio - targetRatio) < 0.002f)
                    _displayedRatio = targetRatio;
            }

            _gaugeFill.anchorMax = new Vector2(_displayedRatio, 1f);

            // 채움 선단 하이라이트.
            bool showTip = _displayedRatio > 0.025f && _displayedRatio < 0.985f;
            if (_gaugeFillTipImage.enabled != showTip)
                _gaugeFillTipImage.enabled = showTip;
            if (showTip)
            {
                _gaugeFillTip.anchorMin = new Vector2(_displayedRatio, 0f);
                _gaugeFillTip.anchorMax = new Vector2(_displayedRatio, 1f);
            }

            // 조준 중인 재물이 차지할 용량 미리보기.
            UpdateCapacityPreview(used, max, prompt);

            // 수치·제목 갱신(값이 바뀔 때만 문자열 할당).
            if (_shownUsed != used || _shownMax != max)
            {
                _shownUsed = used;
                _shownMax = max;
                _gaugeText.text = $"{used} / {max}";
            }
            if (_shownDragging != dragging)
            {
                _shownDragging = dragging;
                _gaugeTitle.text = dragging ? DraggingTitle : CapacityTitle;
            }

            // 상태별 색상·거절 흔들림 피드백(원문 흰색 게이지를 기본으로 유지).
            float rejectElapsed = Time.time - _rejectedAt;
            bool rejecting = rejectElapsed < RejectShakeSeconds;
            bool nearFull = targetRatio >= 0.9f || prompt == PlayerMouth.Prompt.NoSpace;
            bool heavy = targetRatio >= 0.6f;

            float shakeX = ComputeRejectShake(rejectElapsed);
            _gaugeCardRect.anchoredPosition = new Vector2(shakeX, _settings.GaugeBottomMargin);

            Color fillColor = _settings.GaugeFill;
            if (rejecting)
                fillColor = Color.Lerp(fillColor, HudUiFactory.AlertCrimson, 0.55f);
            else if (nearFull)
                fillColor = Color.Lerp(fillColor, HudUiFactory.WarmAmber, 0.25f);
            _gaugeFillImage.color = fillColor;

            Color accent = rejecting || prompt == PlayerMouth.Prompt.NoSpace
                ? HudUiFactory.AlertCrimson
                : dragging || heavy
                    ? HudUiFactory.WarmAmber
                    : HudUiFactory.CashMint;
            _gaugeLeftAccent.color = accent;
            _gaugeIcon.color = Color.Lerp(HudUiFactory.Paper, accent, 0.45f);
            _gaugeBadgeBg.color = new Color(accent.r, accent.g, accent.b, 0.13f);
            _gaugeTitle.color = dragging ? HudUiFactory.WarmAmber : HudUiFactory.PaperDim;
            _gaugeText.color = nearFull ? new Color(1f, 0.84f, 0.58f, 1f) : HudUiFactory.Paper;

            _gaugeCardBorder.color = rejecting
                ? new Color(0.95f, 0.28f, 0.30f, 0.85f)
                : prompt == PlayerMouth.Prompt.NoSpace
                    ? new Color(0.95f, 0.28f, 0.30f, 0.42f + 0.30f * Mathf.PingPong(Time.unscaledTime * 5f, 1f))
                    : HudUiFactory.CardBorder;
        }

        private void UpdateCapacityPreview(int used, int max, PlayerMouth.Prompt prompt)
        {
            int aimedCap = ResolveAimedCapacity();
            bool showPreview = (prompt == PlayerMouth.Prompt.Swallow || prompt == PlayerMouth.Prompt.NoSpace) && aimedCap > 0;
            if (_gaugePreviewImage.enabled != showPreview)
                _gaugePreviewImage.enabled = showPreview;
            if (!showPreview)
                return;

            float start = Mathf.Clamp01(used / (float)max);
            float end = Mathf.Clamp01((used + aimedCap) / (float)max);
            if (end <= start)
                end = Mathf.Min(1f, start + 0.04f);

            _gaugePreview.anchorMin = new Vector2(start, 0f);
            _gaugePreview.anchorMax = new Vector2(end, 1f);
            float pulse = 0.42f + 0.28f * Mathf.PingPong(Time.unscaledTime * 3.2f, 1f);
            Color previewColor = prompt == PlayerMouth.Prompt.NoSpace
                ? HudUiFactory.AlertCrimson
                : HudUiFactory.CashMint;
            previewColor.a = pulse;
            _gaugePreviewImage.color = previewColor;
        }

        private int ResolveAimedCapacity()
        {
            Valuable valuable = _mouth.TargetValuable;
            if (valuable != null)
            {
                if (valuable != _cachedTargetValuable)
                {
                    _cachedTargetValuable = valuable;
                    _cachedTargetFurniture = null;
                    _cachedTargetCapacity = valuable.Capacity;
                }
                return _cachedTargetCapacity;
            }

            FurnitureGrabTarget furniture = _mouth.TargetFurniture;
            if (furniture != null)
            {
                if (furniture != _cachedTargetFurniture)
                {
                    _cachedTargetFurniture = furniture;
                    _cachedTargetValuable = null;
                    _cachedTargetCapacity = furniture.Metrics.Capacity;
                }
                return _cachedTargetCapacity;
            }

            _cachedTargetFurniture = null;
            _cachedTargetValuable = null;
            _cachedTargetCapacity = 0;
            return 0;
        }

        private void UpdatePrice()
        {
            float elapsed = Time.time - _stolenAt;
            float alpha = _settings.PriceAlphaAt(elapsed);
            bool showPrice = alpha > 0f;
            if (_price.gameObject.activeSelf != showPrice)
                _price.gameObject.SetActive(showPrice);
            if (showPrice)
            {
                Color color = _settings.PriceColor;
                color.a *= alpha;
                _price.color = color;
                _priceRect.localScale = Vector3.one * _settings.PriceScaleAt(elapsed);
                _priceRect.anchoredPosition = new Vector2(0f,
                    -_settings.PriceOffsetBelowCenter + _settings.PriceRiseAt(elapsed));
            }
        }

        private void OnStealConfirmed(int price)
        {
            _stolenAt = Time.time;
            if (_price != null)
                _price.text = $"+ {price}$";
        }

        private void OnBiteRejected() => _rejectedAt = Time.time;

        private void OnShoveFeedback(PlayerShoveController.ShoveFeedbackEvent ev)
        {
            if (_theft == null || !_theft.IsSpawned || ev.ParticipantObjectId != _theft.NetworkObjectId)
                return;

            float intensity = Mathf.Clamp(ev.Intensity, 0.4f, 1.5f);
            if (ev.IsShover)
            {
                _shoveHitAt = Time.unscaledTime;
                _shoveHitIntensity = intensity;
                _shoveHitWasBat = ev.IsBatHit;
                UpdateShoveFeedback();
                return;
            }

            _shoveVictimAt = Time.unscaledTime;
            _shoveVictimIntensity = intensity;
            _shoveVictimWasBat = ev.IsBatHit;

            // 밀려난 방향의 반대편(충격이 날아온 방향) 테두리를 강하게 강조한다.
            Vector3 localPush = transform.InverseTransformDirection(ev.Direction);
            localPush.y = 0f;
            if (localPush.sqrMagnitude > 1e-6f)
                localPush.Normalize();
            Vector3 incoming = -localPush;

            // 0=Top(정면 충격), 1=Bottom(후방 충격), 2=Left(좌측 충격), 3=Right(우측 충격)
            _shoveVictimEdgeWeights[0] = 0.36f + 0.64f * Mathf.Clamp01(incoming.z);
            _shoveVictimEdgeWeights[1] = 0.36f + 0.64f * Mathf.Clamp01(-incoming.z);
            _shoveVictimEdgeWeights[2] = 0.36f + 0.64f * Mathf.Clamp01(-incoming.x);
            _shoveVictimEdgeWeights[3] = 0.36f + 0.64f * Mathf.Clamp01(incoming.x);
            UpdateShoveFeedback();
        }

        private void UpdateShoveFeedback()
        {
            float now = Time.unscaledTime;

            if (_shoveHitMarkerRect != null)
            {
                float hitDuration = _shoveHitWasBat ? BatHitMarkerSeconds : ShoveHitMarkerSeconds;
                float hitElapsed = now - _shoveHitAt;
                bool showHit = hitElapsed >= 0f && hitElapsed < hitDuration;
                if (_shoveHitMarkerRect.gameObject.activeSelf != showHit)
                    _shoveHitMarkerRect.gameObject.SetActive(showHit);

                if (showHit)
                {
                    float t = hitElapsed / hitDuration;
                    float easeOut = 1f - (1f - t) * (1f - t) * (1f - t);
                    float batBoost = _shoveHitWasBat ? 1.32f : 1f;
                    float scale = Mathf.Lerp(1.55f, 0.92f, easeOut)
                        * Mathf.Lerp(0.88f, 1.15f, (_shoveHitIntensity - 0.4f) / 1.1f)
                        * batBoost;
                    _shoveHitMarkerRect.localScale = Vector3.one * scale;

                    float alpha = t < 0.35f ? 1f : 1f - (t - 0.35f) / 0.65f;
                    alpha = alpha * alpha;
                    Color tickColor = _shoveHitWasBat ? BatHitMarkerColor : ShoveHitMarkerColor;
                    tickColor.a = alpha;
                    for (int i = 0; i < _shoveHitTicks.Length; i++)
                    {
                        if (_shoveHitTicks[i] != null)
                            _shoveHitTicks[i].color = tickColor;
                    }
                }
            }

            if (_shoveVictimFlashRoot != null)
            {
                float victimDuration = _shoveVictimWasBat ? BatVictimFlashSeconds : ShoveVictimFlashSeconds;
                float victimElapsed = now - _shoveVictimAt;
                bool showVictim = victimElapsed >= 0f && victimElapsed < victimDuration;
                if (_shoveVictimFlashRoot.activeSelf != showVictim)
                    _shoveVictimFlashRoot.SetActive(showVictim);

                if (showVictim)
                {
                    float t = victimElapsed / victimDuration;
                    float fade = (1f - t) * (1f - t);
                    Color baseColor = _shoveVictimWasBat
                        ? Color.Lerp(BatVictimFlashColor, BatVictimFlashFadeColor, t * 0.75f)
                        : Color.Lerp(ShoveVictimFlashColor, ShoveVictimFlashFadeColor, t * 0.7f);
                    float peakAlpha = Mathf.Clamp((_shoveVictimWasBat ? 0.60f : 0.46f) * _shoveVictimIntensity, 0.22f, 0.72f);

                    for (int i = 0; i < _shoveVictimEdges.Length; i++)
                    {
                        if (_shoveVictimEdges[i] == null)
                            continue;
                        Color edgeColor = baseColor;
                        edgeColor.a = peakAlpha * _shoveVictimEdgeWeights[i] * fade;
                        _shoveVictimEdges[i].color = edgeColor;
                    }
                }
            }
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;
            if (_theft != null)
                _theft.LocalStealConfirmed -= OnStealConfirmed;
            if (_mouth != null)
                _mouth.LocalBiteRejected -= OnBiteRejected;
            PlayerShoveController.LocalShoveFeedback -= OnShoveFeedback;
            _subscribed = false;
        }

        private static float ComputeRejectShake(float elapsed)
        {
            if (elapsed < 0f || elapsed >= RejectShakeSeconds)
                return 0f;
            float t = elapsed / RejectShakeSeconds;
            return Mathf.Sin(t * 3.5f * 2f * Mathf.PI) * RejectShakeAmplitude * (1f - t);
        }

        private void BuildCanvas()
        {
            _canvas = _ui.CreateCanvas("TheftCanvas", transform, CanvasSortingOrder, _settings.ReferenceResolution);
            Font font = HudUiFactory.DefaultFont;

            Sprite cardSprite = _ui.CreateRoundedRectSprite(64, 12f, "TheftCardRuntime");
            Sprite borderSprite = _ui.CreateRoundedBorderSprite(64, 12f, 1.8f, "TheftBorderRuntime");
            Sprite shadowSprite = _ui.CreateSoftShadowSprite(64, 12f, 12f, "TheftShadowRuntime");
            Sprite keySprite = _ui.CreateRoundedRectSprite(48, 8f, "TheftKeycapRuntime");
            Sprite keyRimSprite = _ui.CreateRoundedBorderSprite(48, 8f, 1.4f, "TheftKeycapRimRuntime");
            Sprite chipSprite = _ui.CreateRoundedRectSprite(32, 6f, "TheftAccentRuntime");
            Sprite trackSprite = _ui.CreateGlossBarSprite(48, 24, 9f, "TheftTrackRuntime", verticalGloss: false);
            Sprite fillSprite = _ui.CreateGlossBarSprite(48, 24, 9f, "TheftFillRuntime", verticalGloss: true);
            Sprite trackRimSprite = _ui.CreateRoundedBorderSprite(32, 6f, 1.3f, "TheftTrackRimRuntime");
            Sprite badgeSprite = _ui.CreateRoundedRectSprite(48, 10f, "TheftBadgeRuntime");
            Sprite badgeRimSprite = _ui.CreateRoundedBorderSprite(48, 10f, 1.4f, "TheftBadgeRimRuntime");
            Sprite pouchSprite = _ui.CreatePouchIconSprite(64, "TheftPouchIconRuntime");
            Sprite whiteSprite = _ui.CreateWhiteSprite("TheftHudWhite");
            Sprite edgeVertSprite = _ui.CreateEdgeGradientSprite(32, vertical: true, "TheftShoveEdgeVertRuntime");
            Sprite edgeHorizSprite = _ui.CreateEdgeGradientSprite(32, vertical: false, "TheftShoveEdgeHorizRuntime");

            BuildShoveVictimFlash(edgeVertSprite, edgeHorizSprite);
            BuildPrompt(font, cardSprite, borderSprite, shadowSprite, keySprite, keyRimSprite, chipSprite, whiteSprite);
            BuildMouthGauge(font, cardSprite, borderSprite, shadowSprite, chipSprite, trackSprite, fillSprite,
                trackRimSprite, badgeSprite, badgeRimSprite, pouchSprite, whiteSprite);
            BuildPricePopup(font);
            BuildShoveHitMarker(whiteSprite);
        }

        private void BuildPrompt(
            Font font,
            Sprite cardSprite,
            Sprite borderSprite,
            Sprite shadowSprite,
            Sprite keySprite,
            Sprite keyRimSprite,
            Sprite chipSprite,
            Sprite whiteSprite)
        {
            // 물기 안내 — 우측 하단. 오른쪽 378·아래 161(1080p), 높이 50.
            RectTransform prompt = HudUiFactory.CreateRect("BitePrompt", _canvas.transform);
            prompt.anchorMin = prompt.anchorMax = new Vector2(1f, 0f);
            prompt.pivot = new Vector2(1f, 0f);
            prompt.sizeDelta = _settings.PromptSize;
            prompt.anchoredPosition = new Vector2(-_settings.PromptRightMargin, _settings.PromptBottomMargin);

            Image shadow = HudUiFactory.CreateSlicedImage("Shadow", prompt, shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-10f, -10f), new Vector2(10f, 10f));

            Image surface = HudUiFactory.CreateSlicedImage("Surface", prompt, cardSprite, HudUiFactory.CardSurfaceStrong);
            HudUiFactory.Stretch(surface.rectTransform);

            Image sheen = HudUiFactory.CreateImage("TopSheen", prompt, whiteSprite);
            sheen.color = HudUiFactory.TopSheen;
            sheen.rectTransform.anchorMin = new Vector2(0f, 1f);
            sheen.rectTransform.anchorMax = new Vector2(1f, 1f);
            sheen.rectTransform.offsetMin = new Vector2(12f, -2f);
            sheen.rectTransform.offsetMax = new Vector2(-12f, -1f);

            _promptAccent = HudUiFactory.CreateSlicedImage("Accent", prompt, chipSprite, HudUiFactory.CashMint);
            _promptAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            _promptAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            _promptAccent.rectTransform.offsetMin = new Vector2(4f, 8f);
            _promptAccent.rectTransform.offsetMax = new Vector2(7.5f, -8f);

            float height = _settings.PromptSize.y;
            float keySize = Mathf.Round(height * 0.56f);
            float padding = Mathf.Round((height - keySize) * 0.5f);
            RectTransform key = HudUiFactory.CreateKeycapBadge("KeyCap", prompt, "F", keySize, keySize,
                Mathf.Max(14, _settings.PromptFontSize - 2), keySprite, keyRimSprite, font, out _);
            key.anchorMin = key.anchorMax = new Vector2(0f, 0.5f);
            key.pivot = new Vector2(0f, 0.5f);
            key.anchoredPosition = new Vector2(10f + padding, 0f);
            _promptKey = key.gameObject;

            RectTransform labelRect = HudUiFactory.CreateRect("LabelArea", prompt);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(10f + padding + keySize + 10f, 0f);
            labelRect.offsetMax = new Vector2(-14f, 0f);
            _promptLabel = HudUiFactory.CreateText("Label", labelRect, font, string.Empty,
                _settings.PromptFontSize, TextAnchor.MiddleLeft, HudUiFactory.Paper);

            _promptBorder = HudUiFactory.CreateSlicedImage("Border", prompt, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(_promptBorder.rectTransform);

            _promptLabelRect = labelRect;
            _promptRect = prompt;
            _prompt = prompt.gameObject;
            _prompt.SetActive(false);
        }

        private void BuildMouthGauge(
            Font font,
            Sprite cardSprite,
            Sprite borderSprite,
            Sprite shadowSprite,
            Sprite chipSprite,
            Sprite trackSprite,
            Sprite fillSprite,
            Sprite trackRimSprite,
            Sprite badgeSprite,
            Sprite badgeRimSprite,
            Sprite pouchSprite,
            Sprite whiteSprite)
        {
            float barWidth = _settings.GaugeSize.x;
            float barHeight = _settings.GaugeSize.y;
            float headerHeight = Mathf.Max(20f, _settings.GaugeFontSize * 1.35f);
            float contentLeft = GaugeCardPadX + GaugeBadgeSize + GaugeBadgeGap;
            float cardWidth = contentLeft + barWidth + GaugeCardPadX;
            float cardHeight = GaugeCardPadTop + headerHeight + GaugeHeaderGap + barHeight + GaugeCardPadBottom;

            RectTransform card = HudUiFactory.CreateRect("MouthGauge", _canvas.transform);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0f);
            card.pivot = new Vector2(0.5f, 0f);
            card.sizeDelta = new Vector2(cardWidth, cardHeight);
            card.anchoredPosition = new Vector2(0f, _settings.GaugeBottomMargin);

            Image shadow = HudUiFactory.CreateSlicedImage("Shadow", card, shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-12f, -12f), new Vector2(12f, 12f));

            Image surface = HudUiFactory.CreateSlicedImage("Surface", card, cardSprite, HudUiFactory.CardSurface);
            HudUiFactory.Stretch(surface.rectTransform);

            Image sheen = HudUiFactory.CreateImage("TopSheen", card, whiteSprite);
            sheen.color = HudUiFactory.TopSheen;
            sheen.rectTransform.anchorMin = new Vector2(0f, 1f);
            sheen.rectTransform.anchorMax = new Vector2(1f, 1f);
            sheen.rectTransform.offsetMin = new Vector2(14f, -2f);
            sheen.rectTransform.offsetMax = new Vector2(-14f, -1f);

            _gaugeLeftAccent = HudUiFactory.CreateSlicedImage("LeftAccent", card, chipSprite, HudUiFactory.CashMint);
            _gaugeLeftAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            _gaugeLeftAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            _gaugeLeftAccent.rectTransform.offsetMin = new Vector2(4f, 10f);
            _gaugeLeftAccent.rectTransform.offsetMax = new Vector2(7.5f, -10f);

            // 좌측 전리품 주머니 아이콘 배지.
            RectTransform badge = HudUiFactory.CreateRect("CapacityBadge", card);
            badge.anchorMin = badge.anchorMax = new Vector2(0f, 0.5f);
            badge.pivot = new Vector2(0f, 0.5f);
            badge.sizeDelta = new Vector2(GaugeBadgeSize, GaugeBadgeSize);
            badge.anchoredPosition = new Vector2(GaugeCardPadX, 0f);
            _gaugeBadgeBg = HudUiFactory.CreateSlicedImage("BadgeBg", badge, badgeSprite, new Color(0.33f, 0.84f, 0.68f, 0.13f));
            Image badgeRim = HudUiFactory.CreateSlicedImage("BadgeRim", badge, badgeRimSprite, new Color(1f, 1f, 1f, 0.12f));
            HudUiFactory.Stretch(badgeRim.rectTransform);
            _gaugeIcon = HudUiFactory.CreateImage("PouchIcon", badge, pouchSprite);
            _gaugeIcon.preserveAspect = true;
            HudUiFactory.Stretch(_gaugeIcon.rectTransform, new Vector2(6f, 6f), new Vector2(-6f, -6f));

            // 헤더 행(좌측 제목 + 우측 "사용 / 최대").
            RectTransform headerRow = HudUiFactory.CreateRect("HeaderRow", card);
            headerRow.anchorMin = Vector2.zero;
            headerRow.anchorMax = Vector2.one;
            headerRow.offsetMin = new Vector2(contentLeft, GaugeCardPadBottom + barHeight + GaugeHeaderGap);
            headerRow.offsetMax = new Vector2(-GaugeCardPadX, -GaugeCardPadTop);

            _gaugeTitle = HudUiFactory.CreateText("Title", headerRow, font, CapacityTitle,
                Mathf.Max(12, _settings.GaugeFontSize - 2), TextAnchor.MiddleLeft, HudUiFactory.PaperDim, FontStyle.Bold);
            _gaugeText = HudUiFactory.CreateText("Amount", headerRow, font, string.Empty,
                _settings.GaugeFontSize, TextAnchor.MiddleRight, HudUiFactory.Paper, FontStyle.Bold);

            // 게이지 트랙.
            RectTransform track = HudUiFactory.CreateRect("Track", card);
            track.anchorMin = Vector2.zero;
            track.anchorMax = Vector2.right;
            track.offsetMin = new Vector2(contentLeft, GaugeCardPadBottom);
            track.offsetMax = new Vector2(-GaugeCardPadX, GaugeCardPadBottom + barHeight);

            Color trackColor = Color.Lerp(_settings.GaugeBackground, HudUiFactory.TrackSurface, 0.62f);
            trackColor.a = 0.92f;
            Image trackBg = HudUiFactory.CreateSlicedImage("TrackBg", track, trackSprite, trackColor);
            HudUiFactory.Stretch(trackBg.rectTransform);

            // 조준 대상 용량 미리보기 세그먼트.
            _gaugePreviewImage = HudUiFactory.CreateSlicedImage("Preview", track, fillSprite, new Color(0.33f, 0.84f, 0.68f, 0.55f));
            _gaugePreview = _gaugePreviewImage.rectTransform;
            _gaugePreview.anchorMin = Vector2.zero;
            _gaugePreview.anchorMax = new Vector2(0f, 1f);
            _gaugePreview.offsetMin = _gaugePreview.offsetMax = Vector2.zero;
            _gaugePreviewImage.enabled = false;

            // 메인 채움 막대(원문 #FFFFFF).
            _gaugeFillImage = HudUiFactory.CreateSlicedImage("Fill", track, fillSprite, _settings.GaugeFill);
            _gaugeFill = _gaugeFillImage.rectTransform;
            _gaugeFill.anchorMin = Vector2.zero;
            _gaugeFill.anchorMax = new Vector2(0f, 1f);
            _gaugeFill.offsetMin = _gaugeFill.offsetMax = Vector2.zero;

            // 볼 부풂 단계 눈금선(기본 30 / 60 / 90).
            MouthCarrySettings mouthSettings = _mouth.Settings;
            int maxCap = Mathf.Max(1, _mouth.MaxCapacity);
            int[] stages = mouthSettings != null
                ? new[] { mouthSettings.CheekStage1, mouthSettings.CheekStage2, mouthSettings.CheekStage3 }
                : new[] { 30, 60, 90 };
            for (int i = 0; i < _cheekTicks.Length; i++)
            {
                float ratio = Mathf.Clamp01(stages[i] / (float)maxCap);
                Image tick = HudUiFactory.CreateImage($"CheekTick_{i + 1}", track, whiteSprite);
                tick.color = new Color(0f, 0f, 0f, 0.36f);
                RectTransform tickRect = tick.rectTransform;
                tickRect.anchorMin = new Vector2(ratio, 0f);
                tickRect.anchorMax = new Vector2(ratio, 1f);
                tickRect.pivot = new Vector2(0.5f, 0.5f);
                tickRect.sizeDelta = new Vector2(1.5f, 0f);
                tickRect.anchoredPosition = Vector2.zero;
                _cheekTicks[i] = tickRect;
            }

            // 채움 선단 미세 하이라이트.
            _gaugeFillTipImage = HudUiFactory.CreateImage("FillTip", track, whiteSprite);
            _gaugeFillTipImage.color = new Color(1f, 1f, 1f, 0.9f);
            _gaugeFillTip = _gaugeFillTipImage.rectTransform;
            _gaugeFillTip.anchorMin = new Vector2(0f, 0f);
            _gaugeFillTip.anchorMax = new Vector2(0f, 1f);
            _gaugeFillTip.pivot = new Vector2(1f, 0.5f);
            _gaugeFillTip.sizeDelta = new Vector2(2.5f, -2f);
            _gaugeFillTip.anchoredPosition = Vector2.zero;
            _gaugeFillTipImage.enabled = false;

            Image trackRim = HudUiFactory.CreateSlicedImage("TrackRim", track, trackRimSprite, new Color(1f, 1f, 1f, 0.14f));
            HudUiFactory.Stretch(trackRim.rectTransform);

            _gaugeCardBorder = HudUiFactory.CreateSlicedImage("Border", card, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(_gaugeCardBorder.rectTransform);

            _gaugeCardRect = card;
            _gauge = card.gameObject;
            _gauge.SetActive(false);
        }

        private void BuildPricePopup(Font font)
        {
            // "+ n$" — 화면 가로 가운데, 세로 중앙선에서 원문 61px 아래가 글자 위쪽.
            RectTransform priceRect = HudUiFactory.CreateRect("StolenPrice", _canvas.transform);
            priceRect.anchorMin = priceRect.anchorMax = new Vector2(0.5f, 0.5f);
            priceRect.pivot = new Vector2(0.5f, 1f);
            priceRect.sizeDelta = new Vector2(480f, _settings.PriceFontSize * 1.5f);
            priceRect.anchoredPosition = new Vector2(0f, -_settings.PriceOffsetBelowCenter);
            _priceRect = priceRect;

            _price = HudUiFactory.CreateText("Price", priceRect, font, string.Empty,
                _settings.PriceFontSize, TextAnchor.UpperCenter, _settings.PriceColor, FontStyle.Bold, addShadow: false);
            Outline outline = _price.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.03f, 0.08f, 0.07f, 0.72f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            Shadow shadow = _price.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
            shadow.effectDistance = new Vector2(0f, -3.5f);
            _price.gameObject.SetActive(false);
        }

        private void BuildShoveHitMarker(Sprite whiteSprite)
        {
            RectTransform root = HudUiFactory.CreateRect("ShoveHitMarker", _canvas.transform);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(56f, 56f);
            root.anchoredPosition = Vector2.zero;

            for (int i = 0; i < _shoveHitTicks.Length; i++)
            {
                float angleDeg = 45f + i * 90f;
                float rad = angleDeg * Mathf.Deg2Rad;
                Image tick = HudUiFactory.CreateImage($"Tick_{i}", root, whiteSprite);
                tick.color = ShoveHitMarkerColor;
                RectTransform rect = tick.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(15f, 3.4f);
                rect.anchoredPosition = new Vector2(Mathf.Cos(rad) * 14f, Mathf.Sin(rad) * 14f);
                rect.localRotation = Quaternion.Euler(0f, 0f, angleDeg);

                Outline outline = tick.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.06f, 0.05f, 0.03f, 0.78f);
                outline.effectDistance = new Vector2(1f, -1f);
                _shoveHitTicks[i] = tick;
            }

            _shoveHitMarkerRect = root;
            root.gameObject.SetActive(false);
        }

        private void BuildShoveVictimFlash(Sprite edgeVertSprite, Sprite edgeHorizSprite)
        {
            RectTransform root = HudUiFactory.CreateRect("ShoveVictimFlash", _canvas.transform);
            HudUiFactory.Stretch(root);

            // 0=Top, 1=Bottom, 2=Left, 3=Right
            Image top = HudUiFactory.CreateImage("EdgeTop", root, edgeVertSprite);
            top.rectTransform.anchorMin = new Vector2(0f, 1f);
            top.rectTransform.anchorMax = new Vector2(1f, 1f);
            top.rectTransform.pivot = new Vector2(0.5f, 0f);
            top.rectTransform.sizeDelta = new Vector2(0f, 165f);
            top.rectTransform.anchoredPosition = Vector2.zero;
            top.rectTransform.localScale = new Vector3(1f, -1f, 1f);
            _shoveVictimEdges[0] = top;

            Image bottom = HudUiFactory.CreateImage("EdgeBottom", root, edgeVertSprite);
            bottom.rectTransform.anchorMin = new Vector2(0f, 0f);
            bottom.rectTransform.anchorMax = new Vector2(1f, 0f);
            bottom.rectTransform.pivot = new Vector2(0.5f, 0f);
            bottom.rectTransform.sizeDelta = new Vector2(0f, 165f);
            bottom.rectTransform.anchoredPosition = Vector2.zero;
            _shoveVictimEdges[1] = bottom;

            Image left = HudUiFactory.CreateImage("EdgeLeft", root, edgeHorizSprite);
            left.rectTransform.anchorMin = new Vector2(0f, 0f);
            left.rectTransform.anchorMax = new Vector2(0f, 1f);
            left.rectTransform.pivot = new Vector2(0f, 0.5f);
            left.rectTransform.sizeDelta = new Vector2(195f, 0f);
            left.rectTransform.anchoredPosition = Vector2.zero;
            _shoveVictimEdges[2] = left;

            Image right = HudUiFactory.CreateImage("EdgeRight", root, edgeHorizSprite);
            right.rectTransform.anchorMin = new Vector2(1f, 0f);
            right.rectTransform.anchorMax = new Vector2(1f, 1f);
            right.rectTransform.pivot = new Vector2(0f, 0.5f);
            right.rectTransform.sizeDelta = new Vector2(195f, 0f);
            right.rectTransform.anchoredPosition = Vector2.zero;
            right.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            _shoveVictimEdges[3] = right;

            _shoveVictimFlashRoot = root.gameObject;
            _shoveVictimFlashRoot.SetActive(false);
        }
    }
}
