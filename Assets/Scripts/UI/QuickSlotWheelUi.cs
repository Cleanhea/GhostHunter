using GhostHunter.Core;
using GhostHunter.Gameplay.Player;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// Tab 홀드형 라디얼 퀵슬롯 휠. <see cref="PlayerInputReader.QuickSlotHeld"/> 동안 열리고,
    /// 마우스 델타 누적으로 슬롯을 고른 뒤 떼는 순간 플레이어의 장착을 요청한다.
    ///
    /// <para><b>열림 조건</b> — 일시정지 메뉴·굴착 잠금이 없고, 사망하지 않았고, 가구를 잡고
    /// 있지 않을 때만 연다(QS-9, 사용자 확정 + 관전 기획서 SP-2 QS-사망 게이팅, 2026-09-12).
    /// 열려 있는 동안 이 조건이 깨지면 선택을 버리고 즉시 닫는다 — 사망 시에도 같은 경로로
    /// 닫히므로 별도의 사망 처리 분기가 없다 → docs/architecture/quick-slot.md §5.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QuickSlotWheelUi : MonoBehaviour
    {
        private const int CanvasSortingOrder = 150;

        [Header("설정")]
        [SerializeField] private QuickSlotUiSettings _uiSettings;
        [SerializeField] private QuickSlotLoadout _loadout;

        private ILocalPlayerContext _localPlayer;
        private readonly HudUiFactory _ui = new();
        private Canvas _canvas;
        private Font _font;

        private Sprite _circleSprite;
        private Sprite _ringSprite;
        private Sprite _whiteSprite;
        private Sprite _arrowSprite;

        private GameObject _wheelRoot;
        private Image _dimOverlay;
        private Image[] _slotMarkers;
        private Image[] _slotIcons;
        private Text _titleText;
        private Text _descriptionText;
        private RectTransform _arrowRect;
        private Image _arrowImage;

        private Image _equippedIcon;
        private Text _equippedTitleText;
        private Text _equippedHintText;

        private bool _isOpen;
        private Vector2 _pointer;
        private int _selectedIndex = -1;
        private int _equippedIndex = -1;
        private QuickSlotItemDefinition _equippedItem;

        private void Awake()
        {
            if (_uiSettings == null || _loadout == null)
            {
                Debug.LogError(
                    $"{nameof(QuickSlotWheelUi)}: UI 설정 또는 로드아웃 에셋이 배선되지 않았습니다.",
                    this);
                enabled = false;
                return;
            }

            Services.TryGet(out _localPlayer);
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildCanvas();
        }

        private void OnDestroy() => _ui.Dispose();

        private void Update()
        {
            if (_localPlayer == null)
                Services.TryGet(out _localPlayer);

            PlayerInputReader input = _localPlayer != null ? _localPlayer.Input : null;
            PlayerCleaningController cleaning = _localPlayer != null ? _localPlayer.CleaningController : null;
            PlayerFurnitureDriverController driver = _localPlayer != null ? _localPlayer.FurnitureDriverController : null;
            int equipped = cleaning != null ? cleaning.EquippedSlot : driver != null ? driver.EquippedSlot : -1;
            if (_equippedIndex != equipped)
            {
                _equippedIndex = equipped;
                _equippedItem = _loadout.GetSlot(equipped);
                UpdateEquippedDisplay();
            }

            if (!_isOpen)
            {
                if (input != null && input.QuickSlotPressedThisFrame && CanOpen(input))
                    Open(input);
                return;
            }

            if (input == null || !CanRemainOpen(input))
            {
                Close(input);
                return;
            }

            _pointer += input.RawLookDelta * _uiSettings.Sensitivity;
            _pointer = Vector2.ClampMagnitude(_pointer, _uiSettings.OuterRadius);

            _selectedIndex = QuickSlotSelection.Resolve(
                _pointer, _loadout.SlotCount, _uiSettings.DeadZoneRadius, _equippedIndex);

            UpdateWheelVisual();

            if (input.QuickSlotReleasedThisFrame)
            {
                Confirm(_selectedIndex);
                Close(input);
            }
        }

        private bool CanOpen(PlayerInputReader input)
        {
            return !input.IsGameplayInputLocked
                && !input.IsSkillInputLocked
                && (_localPlayer.Sanity == null || _localPlayer.Sanity.HasSanity)
                && (_localPlayer.Mouth == null || !_localPlayer.Mouth.IsDragging);
        }

        private bool CanRemainOpen(PlayerInputReader input)
        {
            return CanOpen(input);
        }

        private void Open(PlayerInputReader input)
        {
            _isOpen = true;
            _pointer = Vector2.zero;
            _selectedIndex = -1;
            input.SetWheelInputLocked(true);
            _wheelRoot.SetActive(true);
            UpdateWheelVisual();
        }

        private void Close(PlayerInputReader input)
        {
            _isOpen = false;
            if (input != null)
                input.SetWheelInputLocked(false);
            _wheelRoot.SetActive(false);
        }

        /// <summary>확정 — 데드존(-1)이면 변경 없이 무시하고, 빈 슬롯이면 확정하지 않는다(QS-2).</summary>
        private void Confirm(int index)
        {
            if (index < 0)
                return;

            QuickSlotItemDefinition item = _loadout.GetSlot(index);
            if (item == null)
                return;

            PlayerCleaningController cleaning = _localPlayer != null ? _localPlayer.CleaningController : null;
            PlayerFurnitureDriverController driver = _localPlayer != null ? _localPlayer.FurnitureDriverController : null;
            if (item.IsDriver && driver == null)
                return;
            if (cleaning != null && !cleaning.EquipSlot(index))
                return;
            // 다른 슬롯 선택도 전달해야 이전 드라이버 장착이 서버에 남지 않는다.
            if (driver != null && !driver.EquipSlot(index))
                return;

            _equippedIndex = index;
            _equippedItem = item;
            UpdateEquippedDisplay();
        }

        private void UpdateWheelVisual()
        {
            int slotCount = _loadout.SlotCount;
            PlayerCleaningController owner = _localPlayer != null ? _localPlayer.CleaningController : null;

            for (int i = 0; i < slotCount; i++)
            {
                QuickSlotItemDefinition item = _loadout.GetSlot(i);
                bool selected = i == _selectedIndex;
                // 아직 사지 않은 라이터는 흐리게 — 골라도 장착되지 않는다.
                bool owned = owner == null || owner.IsSlotOwned(i);

                Image marker = _slotMarkers[i];
                marker.color = selected
                    ? _uiSettings.SlotHighlightColor
                    : (item != null ? _uiSettings.SlotBaseColor : _uiSettings.EmptySlotColor);

                Image icon = _slotIcons[i];
                icon.enabled = item != null;
                if (item != null)
                {
                    icon.sprite = item.Icon != null ? item.Icon : _circleSprite;
                    Color color = item.Icon != null ? Color.white : item.PlaceholderColor;
                    if (!owned)
                        color.a *= 0.25f;
                    icon.color = color;
                }
            }

            QuickSlotItemDefinition hovered = _selectedIndex >= 0 ? _loadout.GetSlot(_selectedIndex) : null;
            bool hoveredOwned = owner == null || _selectedIndex < 0 || owner.IsSlotOwned(_selectedIndex);
            _titleText.text = hovered != null ? hovered.DisplayName : string.Empty;
            _descriptionText.text = hovered == null ? string.Empty
                : hoveredOwned ? hovered.Description : "아직 없습니다 — 인게임 로비 상점에서 삽니다.";

            bool hasDirection = _selectedIndex >= 0;
            _arrowImage.enabled = hasDirection;
            if (hasDirection)
            {
                // 화살표는 고정 위치에서 회전만 하지 않고, 링을 따라 마우스 각도로 궤도를 돈다.
                float pointerAngle = Mathf.Atan2(_pointer.x, _pointer.y) * Mathf.Rad2Deg;
                float radians = pointerAngle * Mathf.Deg2Rad;
                float orbitRadius = _uiSettings.OuterRadius * (1f - _uiSettings.RingThicknessRatio * 0.5f);
                _arrowRect.anchoredPosition = new Vector2(
                    Mathf.Sin(radians) * orbitRadius,
                    Mathf.Cos(radians) * orbitRadius);
                _arrowRect.localRotation = Quaternion.Euler(0f, 0f, -pointerAngle);
            }
        }

        private void UpdateEquippedDisplay()
        {
            if (_equippedItem != null && _equippedItem.IsMop)
            {
                _equippedTitleText.text = "대걸레";
                _equippedHintText.text = "좌클릭 청소";
            }
            else if (_equippedItem != null && _equippedItem.IsDriver)
            {
                _equippedTitleText.text = "드라이버";
                _equippedHintText.text = "우클릭 분해/조립";
            }
            else if (_equippedItem != null && _equippedItem.IsLighter)
            {
                _equippedTitleText.text = "라이터";
                _equippedHintText.text = "들고 있는 동안 점등";
            }
            else if (_equippedItem != null && _equippedItem.IsBat)
            {
                _equippedTitleText.text = "야구 배트";
                _equippedHintText.text = "좌클릭 강타 스윙";
            }
            else
            {
                _equippedTitleText.text = "맨손";
                _equippedHintText.text = "장비 선택";
            }

            if (_equippedItem == null)
            {
                _equippedIcon.enabled = false;
                return;
            }

            _equippedIcon.enabled = true;
            _equippedIcon.sprite = _equippedItem.Icon != null ? _equippedItem.Icon : _circleSprite;
            _equippedIcon.color = _equippedItem.Icon != null ? Color.white : _equippedItem.PlaceholderColor;
        }

        private void BuildCanvas()
        {
            _canvas = _ui.CreateCanvas("QuickSlotCanvas", transform, CanvasSortingOrder, _uiSettings.ReferenceResolution);
            int resolution = _uiSettings.TextureResolution;
            _circleSprite = _ui.CreateCircleSprite(resolution, resolution * 0.5f - 1f, "QuickSlotCircleRuntime");
            _ringSprite = _ui.CreateRingSprite(resolution, resolution * 0.5f - 1f,
                resolution * _uiSettings.RingThicknessRatio, "QuickSlotRingRuntime");
            _whiteSprite = _ui.CreateWhiteSprite("QuickSlotWhiteRuntime");
            _arrowSprite = _ui.CreateArrowSprite(32, "QuickSlotArrowRuntime");
            BuildWheel(_canvas.transform);
            BuildEquippedDisplay(_canvas.transform);
            _wheelRoot.SetActive(false);
        }

        /// <summary>
        /// 화면 전체를 덮는 딤 오버레이 — <paramref name="parent"/>가 <see cref="_wheelRoot"/>라
        /// 휠이 열려 있을 때만 <c>SetActive</c>로 함께 켜지고 꺼진다(QS-8, 로컬 디밍만).
        /// </summary>
        private void BuildDimOverlay(Transform parent)
        {
            GameObject overlayObject = new("DimOverlay");
            overlayObject.transform.SetParent(parent, false);
            HudUiFactory.Stretch(overlayObject.AddComponent<RectTransform>());

            _dimOverlay = overlayObject.AddComponent<Image>();
            _dimOverlay.sprite = _whiteSprite;
            _dimOverlay.color = new Color(0f, 0f, 0f, _uiSettings.BackgroundDimAlpha);
            _dimOverlay.raycastTarget = false;
        }

        private void BuildWheel(Transform parent)
        {
            _wheelRoot = new GameObject("Wheel");
            _wheelRoot.transform.SetParent(parent, false);
            RectTransform wheelRect = _wheelRoot.AddComponent<RectTransform>();
            wheelRect.anchorMin = Vector2.zero;
            wheelRect.anchorMax = Vector2.one;
            wheelRect.offsetMin = Vector2.zero;
            wheelRect.offsetMax = Vector2.zero;

            // 딤 오버레이는 화면을 덮어야 하므로 wheelRect 스트레치 전체를 쓰고, 링·슬롯은
            // 그 위에 중앙 고정 크기로 따로 얹는다.
            BuildDimOverlay(_wheelRoot.transform);

            GameObject ringContainer = new("RingContainer");
            ringContainer.transform.SetParent(_wheelRoot.transform, false);
            RectTransform ringContainerRect = ringContainer.AddComponent<RectTransform>();
            ringContainerRect.anchorMin = new Vector2(0.5f, 0.5f);
            ringContainerRect.anchorMax = new Vector2(0.5f, 0.5f);
            ringContainerRect.pivot = new Vector2(0.5f, 0.5f);
            ringContainerRect.anchoredPosition = Vector2.zero;
            ringContainerRect.sizeDelta = new Vector2(_uiSettings.OuterRadius, _uiSettings.OuterRadius) * 2f;

            GameObject ringObject = new("Ring");
            ringObject.transform.SetParent(ringContainer.transform, false);
            HudUiFactory.Stretch(ringObject.AddComponent<RectTransform>());
            Image ring = ringObject.AddComponent<Image>();
            ring.sprite = _ringSprite;
            ring.color = _uiSettings.SlotBaseColor;
            ring.raycastTarget = false;

            int slotCount = _loadout.SlotCount;
            _slotMarkers = new Image[slotCount];
            _slotIcons = new Image[slotCount];
            float markerDiameter = _uiSettings.OuterRadius * _uiSettings.RingThicknessRatio * 0.9f;
            float markerRadius = _uiSettings.OuterRadius * (1f - _uiSettings.RingThicknessRatio * 0.5f);
            float slotAngleStep = 360f / slotCount;

            for (int i = 0; i < slotCount; i++)
            {
                GameObject markerObject = new($"Slot_{i}");
                markerObject.transform.SetParent(ringContainer.transform, false);
                RectTransform markerRect = markerObject.AddComponent<RectTransform>();
                markerRect.anchorMin = new Vector2(0.5f, 0.5f);
                markerRect.anchorMax = new Vector2(0.5f, 0.5f);
                markerRect.pivot = new Vector2(0.5f, 0.5f);
                markerRect.sizeDelta = new Vector2(markerDiameter, markerDiameter);

                // 12시가 0번, 시계 방향 증가 — QuickSlotSelection과 같은 각도 규약.
                float angle = i * slotAngleStep * Mathf.Deg2Rad;
                markerRect.anchoredPosition = new Vector2(
                    Mathf.Sin(angle) * markerRadius,
                    Mathf.Cos(angle) * markerRadius);

                Image marker = markerObject.AddComponent<Image>();
                marker.sprite = _circleSprite;
                marker.raycastTarget = false;
                _slotMarkers[i] = marker;

                GameObject iconObject = new("Icon");
                iconObject.transform.SetParent(markerObject.transform, false);
                RectTransform iconRect = iconObject.AddComponent<RectTransform>();
                float inset = markerDiameter * 0.2f;
                iconRect.anchorMin = Vector2.zero;
                iconRect.anchorMax = Vector2.one;
                iconRect.offsetMin = new Vector2(inset, inset);
                iconRect.offsetMax = new Vector2(-inset, -inset);
                Image icon = iconObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.enabled = false;
                _slotIcons[i] = icon;
            }

            BuildCenterPanel(ringContainer.transform);
            BuildArrow(ringContainer.transform);
        }

        private void BuildCenterPanel(Transform parent)
        {
            float centerDiameter = _uiSettings.OuterRadius * (1f - _uiSettings.RingThicknessRatio) * 1.8f;

            GameObject centerObject = new("CenterPanel");
            centerObject.transform.SetParent(parent, false);
            RectTransform centerRect = centerObject.AddComponent<RectTransform>();
            centerRect.anchorMin = new Vector2(0.5f, 0.5f);
            centerRect.anchorMax = new Vector2(0.5f, 0.5f);
            centerRect.pivot = new Vector2(0.5f, 0.5f);
            centerRect.sizeDelta = new Vector2(centerDiameter, centerDiameter);

            Image background = centerObject.AddComponent<Image>();
            background.sprite = _circleSprite;
            background.color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
            background.raycastTarget = false;

            _titleText = CreateText(centerObject.transform, "Title", _uiSettings.TitleFontSize, TextAnchor.MiddleCenter);
            RectTransform titleRect = (RectTransform)_titleText.transform;
            titleRect.anchorMin = new Vector2(0.1f, 0.55f);
            titleRect.anchorMax = new Vector2(0.9f, 0.85f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            _descriptionText = CreateText(
                centerObject.transform, "Description", _uiSettings.DescriptionFontSize, TextAnchor.UpperCenter);
            RectTransform descriptionRect = (RectTransform)_descriptionText.transform;
            descriptionRect.anchorMin = new Vector2(0.1f, 0.15f);
            descriptionRect.anchorMax = new Vector2(0.9f, 0.55f);
            descriptionRect.offsetMin = Vector2.zero;
            descriptionRect.offsetMax = Vector2.zero;
        }

        private void BuildArrow(Transform parent)
        {
            GameObject arrowObject = new("PointerArrow");
            arrowObject.transform.SetParent(parent, false);
            _arrowRect = arrowObject.AddComponent<RectTransform>();
            _arrowRect.anchorMin = new Vector2(0.5f, 0.5f);
            _arrowRect.anchorMax = new Vector2(0.5f, 0.5f);
            _arrowRect.pivot = new Vector2(0.5f, 0.5f);
            _arrowRect.sizeDelta = new Vector2(28f, 28f);
            // 실제 위치는 UpdateWheelVisual()이 매 프레임 포인터 각도로 다시 계산한다(링을 따라 도는 궤도).
            _arrowRect.anchoredPosition = new Vector2(
                0f, -_uiSettings.OuterRadius * (1f - _uiSettings.RingThicknessRatio * 0.5f));

            _arrowImage = arrowObject.AddComponent<Image>();
            _arrowImage.sprite = _arrowSprite;
            _arrowImage.color = _uiSettings.TextColor;
            _arrowImage.raycastTarget = false;
            _arrowImage.enabled = false;
        }

        private void BuildEquippedDisplay(Transform parent)
        {
            Sprite cardSprite = _ui.CreateRoundedRectSprite(64, 12f, "QuickSlotCardRuntime");
            Sprite borderSprite = _ui.CreateRoundedBorderSprite(64, 12f, 1.6f, "QuickSlotBorderRuntime");
            Sprite shadowSprite = _ui.CreateSoftShadowSprite(64, 12f, 12f, "QuickSlotShadowRuntime");
            Sprite keySprite = _ui.CreateRoundedRectSprite(48, 6f, "QuickSlotKeyRuntime");
            Sprite keyRimSprite = _ui.CreateRoundedBorderSprite(48, 6f, 1.2f, "QuickSlotKeyRimRuntime");
            Sprite badgeSprite = _ui.CreateRoundedRectSprite(48, 10f, "QuickSlotIconBadgeRuntime");
            Sprite badgeRimSprite = _ui.CreateRoundedBorderSprite(48, 10f, 1.4f, "QuickSlotIconBadgeRimRuntime");

            // 하단 기준선(28px)·높이(64px)를 HealthHud·MouthGauge 카드와 맞춘다.
            RectTransform rootRect = HudUiFactory.CreateRect("EquippedDisplay", parent);
            rootRect.anchorMin = new Vector2(1f, 0f);
            rootRect.anchorMax = new Vector2(1f, 0f);
            rootRect.pivot = new Vector2(1f, 0f);
            rootRect.sizeDelta = new Vector2(238f, 64f);
            rootRect.anchoredPosition = new Vector2(-32f, 28f);

            Image shadow = HudUiFactory.CreateSlicedImage("Shadow", rootRect, shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-12f, -12f), new Vector2(12f, 12f));

            Image surface = HudUiFactory.CreateSlicedImage("Surface", rootRect, cardSprite, HudUiFactory.CardSurface);
            HudUiFactory.Stretch(surface.rectTransform);

            Image sheen = HudUiFactory.CreateImage("TopSheen", rootRect, _whiteSprite);
            sheen.color = HudUiFactory.TopSheen;
            sheen.rectTransform.anchorMin = new Vector2(0f, 1f);
            sheen.rectTransform.anchorMax = new Vector2(1f, 1f);
            sheen.rectTransform.offsetMin = new Vector2(14f, -2f);
            sheen.rectTransform.offsetMax = new Vector2(-14f, -1f);

            // 좌측 [Tab] 키캡 + 장비명·조작 설명.
            RectTransform tabKey = HudUiFactory.CreateKeycapBadge("TabKey", rootRect, "TAB", 40f, 22f, 11,
                keySprite, keyRimSprite, _font, out _);
            tabKey.anchorMin = tabKey.anchorMax = new Vector2(0f, 1f);
            tabKey.pivot = new Vector2(0f, 1f);
            tabKey.anchoredPosition = new Vector2(14f, -11f);

            RectTransform titleArea = HudUiFactory.CreateRect("TitleArea", rootRect);
            titleArea.anchorMin = new Vector2(0f, 1f);
            titleArea.anchorMax = new Vector2(1f, 1f);
            titleArea.offsetMin = new Vector2(62f, -34f);
            titleArea.offsetMax = new Vector2(-64f, -10f);
            _equippedTitleText = HudUiFactory.CreateText("EquippedTitle", titleArea, _font, "맨손", 16,
                TextAnchor.MiddleLeft, HudUiFactory.Paper);

            RectTransform hintArea = HudUiFactory.CreateRect("KeyHintArea", rootRect);
            hintArea.anchorMin = Vector2.zero;
            hintArea.anchorMax = Vector2.right;
            hintArea.offsetMin = new Vector2(14f, 9f);
            hintArea.offsetMax = new Vector2(-64f, 30f);
            _equippedHintText = HudUiFactory.CreateText("KeyHint", hintArea, _font, "장비 선택", 13,
                TextAnchor.MiddleLeft, HudUiFactory.PaperDim, FontStyle.Normal);

            // 우측 장비 아이콘 슬롯.
            RectTransform iconSlot = HudUiFactory.CreateRect("IconSlot", rootRect);
            iconSlot.anchorMin = iconSlot.anchorMax = new Vector2(1f, 0.5f);
            iconSlot.pivot = new Vector2(1f, 0.5f);
            iconSlot.sizeDelta = new Vector2(44f, 44f);
            iconSlot.anchoredPosition = new Vector2(-12f, 0f);
            HudUiFactory.CreateSlicedImage("SlotBg", iconSlot, badgeSprite, new Color(1f, 1f, 1f, 0.06f));
            HudUiFactory.CreateSlicedImage("SlotRim", iconSlot, badgeRimSprite, new Color(1f, 1f, 1f, 0.14f));

            _equippedIcon = HudUiFactory.CreateImage("Icon", iconSlot, _circleSprite);
            HudUiFactory.Stretch(_equippedIcon.rectTransform, new Vector2(6f, 6f), new Vector2(-6f, -6f));
            _equippedIcon.preserveAspect = true;
            _equippedIcon.enabled = false;

            Image border = HudUiFactory.CreateSlicedImage("Border", rootRect, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(border.rectTransform);
        }

        private Text CreateText(Transform parent, string objectName, int fontSize, TextAnchor alignment)
        {
            GameObject textObject = new(objectName);
            textObject.transform.SetParent(parent, false);
            textObject.AddComponent<RectTransform>();

            Text text = textObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = _uiSettings.TextColor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }
    }
}
