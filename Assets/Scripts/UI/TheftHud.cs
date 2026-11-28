using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Theft;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 도둑질 UI(theft-system.md §4). Player 프리팹에 붙어 있고 <b>로컬 소유 플레이어에서만</b> 캔버스를 만든다.
    /// <list type="bullet">
    /// <item>재물을 조준하면 우측 하단에 "F 입에 넣기"(입에 안 들어가는 큰 재물은 "F 물고 끌기"), 공간이 모자라면
    /// 같은 자리에 "입 안 공간 부족"(1.0 의 "E 훔치기" 자리 — 오른쪽 378·아래 161 여백, 높이 50).</item>
    /// <item>화면 중앙 하단에 입 안 용량 게이지 — 재물 개수가 아니라 "사용 용량 / 최대 용량"을 연속으로 채운다
    /// (배경 #5e5e5e, 채움 #FFFFFF). 입이 비어 있고 조준한 재물도 없으면 숨긴다.</item>
    /// <item>반출 구역에 재물을 뱉어 정산되면 화면 가운데 아래에 "+ n$"(#54d6ad)와 화면 테두리 2초 빛(#c2fcf3) —
    /// 전역 셰이더 값을 넣으면 <see cref="TheftRecoveryGlowFeature"/> 가 그린다.</item>
    /// </list>
    /// 폰트는 원문 Noto Sans KR Bold 지만 저장소에 폰트 에셋이 없어 [TEMP] 기본 폰트 굵게로 쓴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TheftHud : MonoBehaviour
    {
        private const int CanvasSortingOrder = 205;
        private const string SwallowLabel = "입에 넣기";
        private const string DragLabel = "물고 끌기";
        private const string NoSpaceLabel = "입 안 공간 부족";

        [SerializeField] private PlayerTheft _theft;
        [SerializeField] private PlayerMouth _mouth;

        private readonly HudUiFactory _ui = new();
        private TheftSettings _settings;
        private Canvas _canvas;
        private GameObject _prompt;
        private RectTransform _promptRect;
        private GameObject _promptKey;
        private RectTransform _promptLabelRect;
        private Text _promptLabel;
        private GameObject _gauge;
        private RectTransform _gaugeFill;
        private Text _gaugeText;
        private Text _price;
        private RectTransform _priceRect;
        private float _stolenAt = float.NegativeInfinity;
        private float _rejectedAt = float.NegativeInfinity;
        private bool _subscribed;
        private bool _glowActive;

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

        private void OnDisable()
        {
            Unsubscribe();
            ClearGlow();
        }

        private void OnDestroy()
        {
            ClearGlow();
            _ui.Dispose();
        }

        private void LateUpdate()
        {
            bool local = _theft.IsSpawned && _theft.IsOwner;
            if (!local)
            {
                Unsubscribe();
                ClearGlow();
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
                _subscribed = true;
            }

            UpdatePrompt();
            UpdateGauge();
            UpdatePrice();
        }

        private void UpdatePrompt()
        {
            PlayerMouth.Prompt prompt = _mouth.CurrentPrompt;
            bool flashing = Time.time - _rejectedAt < _settings.NoSpaceFlashSeconds
                && (_mouth.TargetFurniture != null || _mouth.TargetValuable != null);
            if (flashing)
                prompt = PlayerMouth.Prompt.NoSpace;

            bool show = prompt != PlayerMouth.Prompt.None;
            if (_prompt.activeSelf != show)
                _prompt.SetActive(show);
            if (!show)
                return;

            bool withKey = prompt != PlayerMouth.Prompt.NoSpace;
            string label = prompt switch
            {
                PlayerMouth.Prompt.Drag => DragLabel,
                PlayerMouth.Prompt.NoSpace => NoSpaceLabel,
                _ => SwallowLabel,
            };
            if (_promptLabel.text == label && _promptKey.activeSelf == withKey)
                return;

            _promptLabel.text = label;
            _promptKey.SetActive(withKey);
            // 문구 길이에 맞춰 패널 폭을 늘린다(오른쪽 끝은 원문 여백에 고정).
            float height = _settings.PromptSize.y;
            float keySize = Mathf.Round(height * 0.56f);
            float padding = Mathf.Round((height - keySize) * 0.5f);
            float left = withKey ? padding * 2f + keySize : padding * 1.5f;
            _promptLabelRect.offsetMin = new Vector2(left, 0f);
            float width = left + _promptLabel.preferredWidth + padding * 1.5f;
            _promptRect.sizeDelta = new Vector2(Mathf.Max(_settings.PromptSize.x, width), height);
        }

        private void UpdateGauge()
        {
            int used = _mouth.UsedCapacity;
            int max = Mathf.Max(1, _mouth.MaxCapacity);
            bool show = used > 0 || _mouth.CurrentPrompt != PlayerMouth.Prompt.None || _mouth.IsDragging;
            if (_gauge.activeSelf != show)
                _gauge.SetActive(show);
            if (!show)
                return;

            _gaugeFill.anchorMax = new Vector2(Mathf.Clamp01(used / (float)max), 1f);
            string text = $"{used} / {max}";
            if (_gaugeText.text != text)
                _gaugeText.text = text;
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
                // 나타날 때 살짝 커졌다가 돌아오고, 보이는 동안 위로 떠오른다(모두 선형).
                _priceRect.localScale = Vector3.one * _settings.PriceScaleAt(elapsed);
                _priceRect.anchoredPosition = new Vector2(0f,
                    -_settings.PriceOffsetBelowCenter + _settings.PriceRiseAt(elapsed));
            }

            // 가장자리에서 안쪽으로 빛의 폭과 밝기가 선형으로 차오르고, 폭을 유지한 채 선형으로 빠진다.
            float glow = _settings.GlowIntensityAt(elapsed) * _settings.GlowStrength;
            if (glow > 0f)
            {
                Shader.SetGlobalFloat(TheftRecoveryGlowFeature.IntensityId, glow);
                Shader.SetGlobalColor(TheftRecoveryGlowFeature.ColorId, _settings.GlowColor);
                Shader.SetGlobalFloat(TheftRecoveryGlowFeature.EdgeId, _settings.GlowWidthAt(elapsed));
                _glowActive = true;
            }
            else
                ClearGlow();
        }

        private void OnStealConfirmed(int price)
        {
            _stolenAt = Time.time;
            if (_price != null)
                _price.text = $"+ {price}$";
        }

        private void OnBiteRejected() => _rejectedAt = Time.time;

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;
            if (_theft != null)
                _theft.LocalStealConfirmed -= OnStealConfirmed;
            if (_mouth != null)
                _mouth.LocalBiteRejected -= OnBiteRejected;
            _subscribed = false;
        }

        private void ClearGlow()
        {
            if (!_glowActive)
                return;
            Shader.SetGlobalFloat(TheftRecoveryGlowFeature.IntensityId, 0f);
            _glowActive = false;
        }

        private void BuildCanvas()
        {
            _canvas = _ui.CreateCanvas("TheftCanvas", transform, CanvasSortingOrder, _settings.ReferenceResolution);
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite white = _ui.CreateWhiteSprite("TheftHudWhite");

            // 물기 안내 — 우측 하단. 오른쪽 378·아래 161(1080p), 높이 50. 폭은 문구에 맞춰 늘어난다.
            RectTransform prompt = HudUiFactory.CreateRect("BitePrompt", _canvas.transform);
            prompt.anchorMin = prompt.anchorMax = new Vector2(1f, 0f);
            prompt.pivot = new Vector2(1f, 0f);
            prompt.sizeDelta = _settings.PromptSize;
            prompt.anchoredPosition = new Vector2(-_settings.PromptRightMargin, _settings.PromptBottomMargin);
            Image panel = prompt.gameObject.AddComponent<Image>();
            panel.sprite = white;
            panel.color = new Color(0f, 0f, 0f, 0.55f);
            panel.raycastTarget = false;

            float height = _settings.PromptSize.y;
            float keySize = Mathf.Round(height * 0.56f);
            float padding = Mathf.Round((height - keySize) * 0.5f);
            RectTransform key = HudUiFactory.CreateRect("KeyCap", prompt);
            key.anchorMin = key.anchorMax = new Vector2(0f, 0.5f);
            key.pivot = new Vector2(0f, 0.5f);
            key.sizeDelta = new Vector2(keySize, keySize);
            key.anchoredPosition = new Vector2(padding, 0f);
            Image keyImage = key.gameObject.AddComponent<Image>();
            keyImage.sprite = white;
            keyImage.color = new Color(1f, 1f, 1f, 0.08f);
            keyImage.raycastTarget = false;
            Outline keyOutline = key.gameObject.AddComponent<Outline>();
            keyOutline.effectColor = new Color(1f, 1f, 1f, 0.9f);
            keyOutline.effectDistance = new Vector2(1.5f, -1.5f);
            CreateText("Key", key, font, "F", _settings.PromptFontSize, TextAnchor.MiddleCenter, Color.white, stretch: true);
            _promptKey = key.gameObject;

            RectTransform labelRect = HudUiFactory.CreateRect("LabelArea", prompt);
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(padding * 2f + keySize, 0f);
            labelRect.offsetMax = new Vector2(-padding, 0f);
            _promptLabel = CreateText("Label", labelRect, font, string.Empty, _settings.PromptFontSize,
                TextAnchor.MiddleLeft, Color.white, stretch: true);
            _promptLabelRect = labelRect;
            _promptRect = prompt;
            _prompt = prompt.gameObject;
            _prompt.SetActive(false);

            // 입 안 용량 게이지 — 화면 중앙 하단 하얀 막대(배경 #5e5e5e). 위에 "사용 / 최대".
            RectTransform gauge = HudUiFactory.CreateRect("MouthGauge", _canvas.transform);
            gauge.anchorMin = gauge.anchorMax = new Vector2(0.5f, 0f);
            gauge.pivot = new Vector2(0.5f, 0f);
            gauge.sizeDelta = _settings.GaugeSize;
            gauge.anchoredPosition = new Vector2(0f, _settings.GaugeBottomMargin);
            Image background = gauge.gameObject.AddComponent<Image>();
            background.sprite = white;
            background.color = _settings.GaugeBackground;
            background.raycastTarget = false;

            RectTransform fill = HudUiFactory.CreateRect("Fill", gauge);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            Image fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.sprite = white;
            fillImage.color = _settings.GaugeFill;
            fillImage.raycastTarget = false;
            _gaugeFill = fill;

            RectTransform textRect = HudUiFactory.CreateRect("Amount", gauge);
            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = new Vector2(1f, 1f);
            textRect.pivot = new Vector2(0.5f, 0f);
            textRect.sizeDelta = new Vector2(0f, _settings.GaugeFontSize * 1.6f);
            textRect.anchoredPosition = new Vector2(0f, 4f);
            _gaugeText = CreateText("Text", textRect, font, string.Empty, _settings.GaugeFontSize,
                TextAnchor.LowerCenter, Color.white, stretch: true);
            Shadow gaugeShadow = _gaugeText.gameObject.AddComponent<Shadow>();
            gaugeShadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            gaugeShadow.effectDistance = new Vector2(1f, -1f);
            _gauge = gauge.gameObject;
            _gauge.SetActive(false);

            // "+ n$" — 화면 가로 가운데, 세로 중앙선에서 원문 61px 아래가 글자 위쪽.
            RectTransform priceRect = HudUiFactory.CreateRect("StolenPrice", _canvas.transform);
            priceRect.anchorMin = priceRect.anchorMax = new Vector2(0.5f, 0.5f);
            priceRect.pivot = new Vector2(0.5f, 1f);
            priceRect.sizeDelta = new Vector2(480f, _settings.PriceFontSize * 1.5f);
            priceRect.anchoredPosition = new Vector2(0f, -_settings.PriceOffsetBelowCenter);
            _priceRect = priceRect;
            _price = CreateText("Price", priceRect, font, string.Empty, _settings.PriceFontSize,
                TextAnchor.UpperCenter, _settings.PriceColor, stretch: true);
            Shadow shadow = _price.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(2f, -2f);
            _price.gameObject.SetActive(false);
        }

        private static Text CreateText(string name, RectTransform parent, Font font, string value, int size,
            TextAnchor anchor, Color color, bool stretch)
        {
            RectTransform rect = HudUiFactory.CreateRect(name, parent);
            if (stretch)
                HudUiFactory.Stretch(rect);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = color;
            text.text = value;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
