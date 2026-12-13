using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Player;
using GhostHunter.Gameplay.Player;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 퀵슬롯 — Tab 홀드 라디얼 휠과 새 장비 획득 알림(2026-12-13 개편 → docs/project/quick-slot-system.md). 상시 슬롯바는
    /// 같은 날 사용자 요청으로 뺐다 — 휠을 열지 않을 때 화면에 퀵슬롯이 떠 있지 않다.
    ///
    /// <para><b>칸</b> — 맨손 1칸(휠 12시, 늘 있음) + 아이템 5칸. 아이템은 가진 것만 칸에 보이고, 새로 얻으면 첫 빈 칸에
    /// 들어가며 획득 알림이 뜬다. 휠이 열린 동안 아이템을 좌클릭으로 끌어 다른 칸에 놓으면 옮기거나 맞바꾼다
    /// (<see cref="QuickSlotInventory"/>, 배치는 <see cref="IQuickSlotLayoutStore"/> 로 씬 너머 유지).</para>
    ///
    /// <para><b>장착</b> — Tab 을 떼는 순간 가리킨 칸을 플레이어 장착 요청으로 넘긴다(카탈로그 번호 → 서버 검증). 빈 칸·데드존은
    /// 그대로 둔다.</para>
    ///
    /// <para><b>열림 조건</b> — 일시정지 메뉴·굴착 잠금이 없고, 사망하지 않았고, 큰 가구를 끌고 있지 않을 때만 연다(QS-9).
    /// 열려 있는 동안 조건이 깨지면 선택·끌기를 버리고 닫는다 → docs/architecture/quick-slot.md §4.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QuickSlotWheelUi : MonoBehaviour
    {
        private const int CanvasSortingOrder = 150;
        private const int WheelSlotCount = QuickSlotInventory.ItemSlotCount + 1;
        private const float WheelExtentMargin = 34f;
        private const float PopSeconds = 0.55f;

        private static readonly Color EmptyFill = new(0.035f, 0.04f, 0.056f, 0.74f);
        private static readonly Color ItemFill = new(0.05f, 0.06f, 0.088f, 0.9f);
        private static readonly Color RestBorder = new(1f, 1f, 1f, 0.11f);
        private static readonly Color EmptyMark = new(1f, 1f, 1f, 0.24f);
        private static readonly Color IconRest = new(0.93f, 0.92f, 0.89f, 0.86f);

        [Header("설정")]
        [SerializeField] private QuickSlotUiSettings _uiSettings;
        [SerializeField] private QuickSlotLoadout _loadout;

        private ILocalPlayerContext _localPlayer;
        private IQuickSlotLayoutStore _layoutStore;
        private readonly QuickSlotInventory _inventory = new();
        private readonly List<int> _ownedItems = new();
        private readonly List<int> _addedSlots = new();
        private readonly bool[] _isNew = new bool[QuickSlotInventory.ItemSlotCount];
        private bool[] _owned = System.Array.Empty<bool>();
        private int _equippedCatalog = -1;
        private float _driverRatio = -1f;
        private float _fuelRatio = -1f;
        private PlayerCleaningController _boundCleaning;
        private PlayerLighter _lighter;
        private int _centerKey = int.MinValue;
        private int _headerOwned = -1;

        private readonly HudUiFactory _ui = new();
        private Canvas _canvas;
        private Font _font;
        private Sprite _whiteSprite;
        private Sprite _wedgeFill;
        private Sprite _wedgeBorder;
        private Sprite _wedgeGlow;
        private Sprite _discSprite;
        private Sprite _ringSprite;
        private Sprite _circleSprite;
        private Sprite _dashedRing;
        private Sprite _arrowSprite;
        private Sprite _vignette;
        private Sprite _cardSprite;
        private Sprite _borderSprite;
        private Sprite _shadowSprite;
        private Sprite _pillSprite;
        private Sprite _keySprite;
        private Sprite _keyRimSprite;

        private GameObject _wheelRoot;
        private CanvasGroup _wheelGroup;
        private RectTransform _wheelContent;
        private WedgeView[] _wedges;
        private Text _headerCount;
        private Text _centerEyebrow;
        private Text _centerTitle;
        private Text _centerStatus;
        private Text _centerHint;
        private RectTransform _centerBarTrack;
        private RectTransform _centerBarFill;
        private Image _centerBarFillImage;
        private RectTransform _centerEquippedPill;
        private Image _centerRing;
        private RectTransform _pointerRect;
        private Image _pointerImage;
        private RectTransform _dragGhost;
        private Image _dragGhostIcon;

        private RectTransform _toast;
        private CanvasGroup _toastGroup;
        private Image _toastIcon;
        private Text _toastTitle;
        private Text _toastBody;

        private bool _isOpen;
        private float _openT;
        private Vector2 _pointer;
        private int _hoverIndex = -1;
        private int _dragFrom = -1;
        private float _toastUntil = -1f;
        private float _toastT;

        private sealed class WedgeView
        {
            public RectTransform Root;
            public Image Glow;
            public Image Fill;
            public Image Border;
            public RectTransform IconRect;
            public Image Icon;
            public Image EmptyMark;
            public Text Number;
            public Image EquippedDot;
            public RectTransform NewBadge;
            public Vector2 Direction;
            public float Hover;
            public float Equip;
            public float PopT = 1f;
        }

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
            if (!Services.TryGet(out _layoutStore))
                _layoutStore = new QuickSlotLayoutStore();
            _inventory.Restore(_layoutStore.Load(), _loadout.IndexOfId);
            _font = HudUiFactory.DefaultFont;
            BuildCanvas();
        }

        private void OnDestroy() => _ui.Dispose();

        private void OnDisable()
        {
            // 비활성화되며 휠 잠금이 남지 않게 한다.
            if (_isOpen)
                Close(_localPlayer != null ? _localPlayer.Input : null);
        }

        private void Update()
        {
            if (_localPlayer == null)
                Services.TryGet(out _localPlayer);

            PlayerInputReader input = _localPlayer != null ? _localPlayer.Input : null;
            GatherModel();

            if (!_isOpen)
            {
                if (input != null && input.QuickSlotPressedThisFrame && CanOpen(input))
                    Open(input);
            }
            else if (input == null || !CanRemainOpen(input))
            {
                Close(input);
            }
            else
            {
                _pointer += input.RawLookDelta * _uiSettings.Sensitivity;
                _pointer = Vector2.ClampMagnitude(_pointer, _uiSettings.OuterRadius);
                _hoverIndex = QuickSlotSelection.Resolve(
                    _pointer, WheelSlotCount, _uiSettings.DeadZoneRadius, EquippedWheelIndex());
                UpdateDrag(input);

                if (input.QuickSlotReleasedThisFrame)
                {
                    // 끌던 중에 Tab 을 떼면 가리킨 칸에 놓기만 하고 장착은 바꾸지 않는다.
                    if (_dragFrom >= 0)
                        CompleteDrag();
                    else
                        Confirm(_hoverIndex);
                    Close(input);
                }
            }

            Animate(Time.unscaledDeltaTime);
        }

        // ───────────────────────────── 모델 ─────────────────────────────

        private void GatherModel()
        {
            PlayerCleaningController cleaning = _localPlayer != null ? _localPlayer.CleaningController : null;
            PlayerFurnitureDriverController driver = _localPlayer != null ? _localPlayer.FurnitureDriverController : null;
            if (cleaning == null && driver == null)
                return;

            if (cleaning != _boundCleaning)
            {
                _boundCleaning = cleaning;
                _lighter = cleaning != null ? cleaning.GetComponent<PlayerLighter>() : null;
            }

            EnsureOwnedArray();
            for (int i = 0; i < _owned.Length; i++)
            {
                QuickSlotItemDefinition item = _loadout.GetSlot(i);
                if (item == null)
                    _owned[i] = false;
                else if (cleaning != null)
                    _owned[i] = cleaning.IsSlotOwned(i);
                else
                    _owned[i] = !item.IsDriver || driver.HasDriver;
            }

            _equippedCatalog = cleaning != null ? cleaning.EquippedSlot : driver.EquippedSlot;
            _driverRatio = driver != null && driver.HasDriver ? Mathf.Clamp01(driver.ItemDurability / 100f) : -1f;
            _fuelRatio = _lighter != null && _lighter.IsOwned ? Mathf.Clamp01(_lighter.Fuel / Mathf.Max(1f, _lighter.MaxFuel)) : -1f;
            SyncInventory();
        }

        /// <summary>
        /// 로컬 플레이어 없이 표시만 맞춘다 — 렌더 테스트용. <paramref name="owned"/> 는 카탈로그 번호별 보유,
        /// 비율은 없으면 음수.
        /// </summary>
        private void ApplyPreviewState(bool[] owned, int equippedCatalog, float driverRatio, float fuelRatio)
        {
            EnsureOwnedArray();
            for (int i = 0; i < _owned.Length; i++)
                _owned[i] = owned != null && i < owned.Length && owned[i];
            _equippedCatalog = equippedCatalog;
            _driverRatio = driverRatio;
            _fuelRatio = fuelRatio;
            SyncInventory();
        }

        private void EnsureOwnedArray()
        {
            if (_owned.Length != _loadout.SlotCount)
                _owned = new bool[_loadout.SlotCount];
        }

        private bool IsOwned(int catalogIndex) =>
            catalogIndex >= 0 && catalogIndex < _owned.Length && _owned[catalogIndex];

        private void SyncInventory()
        {
            _ownedItems.Clear();
            for (int i = 0; i < _owned.Length; i++)
            {
                QuickSlotItemDefinition item = _loadout.GetSlot(i);
                if (item != null && !item.IsBareHands && _owned[i])
                    _ownedItems.Add(i);
            }

            _addedSlots.Clear();
            if (!_inventory.Sync(_ownedItems, _addedSlots))
                return;

            SaveLayout();
            foreach (int slot in _addedSlots)
            {
                _isNew[slot] = true;
                if (_wedges != null)
                    _wedges[slot + 1].PopT = 0f;
            }
            ShowPickupToast(_addedSlots);
        }

        private void SaveLayout() => _layoutStore?.Save(_inventory.ToIds(IdOf));

        private string IdOf(int catalogIndex)
        {
            QuickSlotItemDefinition item = _loadout.GetSlot(catalogIndex);
            return item != null ? item.Id : string.Empty;
        }

        /// <summary>휠 칸(0 = 맨손, 1~5 = 아이템 칸)의 카탈로그 번호. 빈 칸·갖지 않은 아이템이면 -1.</summary>
        private int CatalogIndexAt(int wheelIndex)
        {
            if (wheelIndex == 0)
                return _loadout.BareHandsIndex;
            if (wheelIndex < 1 || wheelIndex >= WheelSlotCount)
                return -1;
            int item = _inventory.GetItem(wheelIndex - 1);
            return IsOwned(item) ? item : -1;
        }

        private QuickSlotItemDefinition ItemAt(int wheelIndex)
        {
            int catalog = CatalogIndexAt(wheelIndex);
            return catalog >= 0 ? _loadout.GetSlot(catalog) : null;
        }

        private int EquippedWheelIndex()
        {
            QuickSlotItemDefinition item = _loadout.GetSlot(_equippedCatalog);
            if (item == null || item.IsBareHands)
                return 0;
            int slot = _inventory.SlotOf(_equippedCatalog);
            return slot >= 0 && IsOwned(_equippedCatalog) ? slot + 1 : 0;
        }

        private int OwnedSlotCount()
        {
            int count = 0;
            for (int i = 1; i < WheelSlotCount; i++)
                if (CatalogIndexAt(i) >= 0)
                    count++;
            return count;
        }

        /// <summary>장비 상태 막대 비율(드라이버 내구도·라이터 연료). 없으면 음수.</summary>
        private float StatusRatio(QuickSlotItemDefinition item)
        {
            if (item == null)
                return -1f;
            if (item.IsDriver)
                return _driverRatio;
            if (item.IsLighter)
                return _fuelRatio;
            return -1f;
        }

        private static string StatusLabel(QuickSlotItemDefinition item, float ratio)
        {
            if (item == null || ratio < 0f)
                return string.Empty;
            int percent = Mathf.RoundToInt(ratio * 100f);
            return item.IsLighter ? $"연료 {percent}%" : $"내구도 {percent}%";
        }

        private Color StatusColor(float ratio) => ratio > 0.5f ? HudUiFactory.CashMint
            : ratio > 0.2f ? HudUiFactory.WarmAmber : HudUiFactory.AlertCrimson;

        // ───────────────────────────── 입력 흐름 ─────────────────────────────

        private bool CanOpen(PlayerInputReader input)
        {
            return !input.IsGameplayInputLocked
                && !input.IsSkillInputLocked
                && (_localPlayer.Sanity == null || _localPlayer.Sanity.HasSanity)
                && (_localPlayer.Mouth == null || !_localPlayer.Mouth.IsDragging);
        }

        private bool CanRemainOpen(PlayerInputReader input) => CanOpen(input);

        private void Open(PlayerInputReader input)
        {
            _isOpen = true;
            _pointer = Vector2.zero;
            _hoverIndex = -1;
            _dragFrom = -1;
            input.SetWheelInputLocked(true);
            _wheelRoot.SetActive(true);
        }

        private void Close(PlayerInputReader input)
        {
            _isOpen = false;
            _dragFrom = -1;
            _hoverIndex = -1;
            if (input != null)
                input.SetWheelInputLocked(false);
            // 휠을 한 번 열어 봤으면 새 장비 표시를 지운다.
            for (int i = 0; i < _isNew.Length; i++)
                _isNew[i] = false;
        }

        private void UpdateDrag(PlayerInputReader input)
        {
            if (_dragFrom < 0)
            {
                if (input.WheelGrabPressedThisFrame && _hoverIndex >= 1 && CatalogIndexAt(_hoverIndex) >= 0)
                    _dragFrom = _hoverIndex - 1;
                return;
            }

            if (input.WheelGrabReleasedThisFrame || !input.WheelGrabHeld)
                CompleteDrag();
        }

        /// <summary>끌던 아이템을 가리킨 아이템 칸에 놓는다. 맨손·데드존·제자리면 취소한다.</summary>
        private void CompleteDrag()
        {
            int from = _dragFrom;
            _dragFrom = -1;
            if (from < 0 || _hoverIndex < 1)
                return;

            int to = _hoverIndex - 1;
            if (!_inventory.Move(from, to))
                return;

            (_isNew[from], _isNew[to]) = (_isNew[to], _isNew[from]);
            SaveLayout();
            _wedges[to + 1].PopT = 0f;
            if (CatalogIndexAt(from + 1) >= 0)
                _wedges[from + 1].PopT = 0f;
        }

        /// <summary>휠 칸(0 = 맨손, 1~5)을 확정한다. 데드존(-1)·빈 칸이면 아무것도 바꾸지 않는다.</summary>
        private void Confirm(int wheelIndex)
        {
            int catalog = CatalogIndexAt(wheelIndex);
            if (catalog >= 0)
                EquipCatalogItem(catalog);
        }

        /// <summary>
        /// 카탈로그 번호를 플레이어 장착 요청으로 넘긴다. 드라이버 이외를 골라도 양쪽에 전달해야 이전 도구의 장착이 서버에
        /// 남지 않는다. 서버가 거절하면 소유자 회신으로 표시가 되돌아온다.
        /// </summary>
        private bool EquipCatalogItem(int index)
        {
            QuickSlotItemDefinition item = _loadout.GetSlot(index);
            if (item == null)
                return false;

            PlayerCleaningController cleaning = _localPlayer != null ? _localPlayer.CleaningController : null;
            PlayerFurnitureDriverController driver = _localPlayer != null ? _localPlayer.FurnitureDriverController : null;
            if (item.IsDriver && driver == null)
                return false;
            if (cleaning != null && !cleaning.EquipSlot(index))
                return false;
            if (driver != null && !driver.EquipSlot(index))
                return false;

            _equippedCatalog = index;
            return true;
        }

        // ───────────────────────────── 연출 ─────────────────────────────

        private void Animate(float dt)
        {
            float target = _isOpen ? 1f : 0f;
            _openT = Mathf.MoveTowards(_openT, target, dt / Mathf.Max(0.01f, _uiSettings.OpenSeconds));
            float eased = 1f - Mathf.Pow(1f - _openT, 3f);
            if (_wheelRoot.activeSelf)
            {
                _wheelGroup.alpha = eased;
                _wheelContent.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, eased);
                UpdateWheelVisual(dt);
                if (!_isOpen && _openT <= 0f)
                    _wheelRoot.SetActive(false);
            }

            UpdateToast(dt);
        }

        private float Approach(float current, float target, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-_uiSettings.HoverResponse * dt));

        private static float PopScale(float t)
        {
            if (t >= 1f)
                return 1f;
            // 빠르게 부풀었다가 살짝 되튀며 가라앉는다.
            float s = Mathf.Sin(t * Mathf.PI);
            return 1f + s * 0.22f * (1f - t) + Mathf.Sin(t * Mathf.PI * 2f) * 0.04f * (1f - t);
        }

        private void UpdateWheelVisual(float dt)
        {
            Color accent = _uiSettings.AccentColor;
            int equippedWheel = EquippedWheelIndex();
            bool dragging = _dragFrom >= 0;

            for (int w = 0; w < WheelSlotCount; w++)
            {
                WedgeView view = _wedges[w];
                QuickSlotItemDefinition item = ItemAt(w);
                bool empty = item == null;
                bool hoverable = !dragging || w >= 1;
                view.Hover = Approach(view.Hover, w == _hoverIndex && hoverable ? 1f : 0f, dt);
                view.Equip = Approach(view.Equip, w == equippedWheel ? 1f : 0f, dt);
                view.PopT = Mathf.Min(1f, view.PopT + dt / PopSeconds);

                view.Root.anchoredPosition = view.Direction * (_uiSettings.HoverPop * view.Hover);

                Color fill = empty ? EmptyFill : ItemFill;
                Color hoverFill = Color.Lerp(fill, new Color(accent.r * 0.42f, accent.g * 0.3f, accent.b * 0.16f, 0.94f), 0.85f);
                view.Fill.color = Color.Lerp(fill, hoverFill, view.Hover);
                Color border = Color.Lerp(RestBorder, WithAlpha(accent, 0.5f), view.Equip);
                view.Border.color = Color.Lerp(border, accent, view.Hover);
                view.Glow.color = WithAlpha(accent, 0.34f * view.Hover);

                bool dragSource = dragging && w == _dragFrom + 1;
                view.Icon.enabled = !empty;
                if (!empty)
                {
                    ApplyIcon(view.Icon, item);
                    Color iconColor = item.Icon != null ? Color.Lerp(IconRest, Color.white, Mathf.Max(view.Hover, view.Equip)) : item.PlaceholderColor;
                    iconColor.a *= dragSource ? 0.22f : 1f;
                    view.Icon.color = iconColor;
                }
                float iconScale = (1f + 0.12f * view.Hover) * PopScale(view.PopT);
                view.IconRect.localScale = Vector3.one * iconScale;

                view.EmptyMark.enabled = empty && w > 0;
                view.EmptyMark.color = WithAlpha(Color.white, EmptyMark.a + 0.3f * view.Hover);

                if (view.Number != null)
                    view.Number.color = Color.Lerp(WithAlpha(HudUiFactory.PaperDim, empty ? 0.45f : 0.8f), accent,
                        Mathf.Max(view.Equip, view.Hover * 0.6f));
                view.EquippedDot.color = WithAlpha(accent, view.Equip);
                if (view.NewBadge != null)
                    view.NewBadge.gameObject.SetActive(w >= 1 && _isNew[w - 1] && !empty);
            }

            UpdateCenterPanel(equippedWheel, dragging);

            int ownedCount = OwnedSlotCount();
            if (ownedCount != _headerOwned)
            {
                _headerOwned = ownedCount;
                _headerCount.text = $"보유 {ownedCount} / {QuickSlotInventory.ItemSlotCount}";
            }

            bool pointing = _isOpen && _pointer.magnitude >= _uiSettings.DeadZoneRadius;
            _pointerImage.enabled = pointing;
            if (pointing)
            {
                float angle = Mathf.Atan2(_pointer.x, _pointer.y) * Mathf.Rad2Deg;
                float radians = angle * Mathf.Deg2Rad;
                float radius = _uiSettings.OuterRadius + _uiSettings.HoverPop + 12f;
                _pointerRect.anchoredPosition = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * radius;
                _pointerRect.localRotation = Quaternion.Euler(0f, 0f, -angle);
                _pointerImage.color = WithAlpha(accent, 0.95f);
            }

            _dragGhost.gameObject.SetActive(dragging);
            if (dragging)
            {
                QuickSlotItemDefinition dragged = ItemAt(_dragFrom + 1);
                if (dragged != null)
                    ApplyIcon(_dragGhostIcon, dragged);
                float mid = (_uiSettings.InnerRadius + _uiSettings.OuterRadius) * 0.5f;
                Vector2 direction = _pointer.sqrMagnitude > 1f ? _pointer.normalized : Vector2.up;
                float reach = Mathf.Lerp(_uiSettings.InnerRadius * 0.6f, mid, Mathf.Clamp01(_pointer.magnitude / mid));
                _dragGhost.anchoredPosition = direction * reach;
            }
        }

        private void UpdateCenterPanel(int equippedWheel, bool dragging)
        {
            Color accent = _uiSettings.AccentColor;
            int shown = _hoverIndex >= 0 ? _hoverIndex : equippedWheel;
            QuickSlotItemDefinition item = ItemAt(shown);
            _centerRing.color = WithAlpha(accent, _hoverIndex >= 0 ? 0.42f : 0.16f);

            float ratio = dragging ? -1f : StatusRatio(item);
            int key = ((((shown + 2) * 8 + (dragging ? _dragFrom + 2 : 0)) * 8 + _hoverIndex + 2) * 8 + equippedWheel + 1) * 128
                + (ratio < 0f ? 127 : Mathf.RoundToInt(ratio * 100f));
            key = key * 31 + CatalogIndexAt(shown) + 1;
            if (key == _centerKey)
                return;
            _centerKey = key;
            bool showEquipped = false;

            if (dragging)
            {
                QuickSlotItemDefinition dragged = ItemAt(_dragFrom + 1);
                _centerEyebrow.text = "칸 옮기기";
                _centerTitle.text = dragged != null ? dragged.DisplayName : string.Empty;
                if (_hoverIndex < 1)
                    _centerStatus.text = "놓을 칸을 가리키세요";
                else if (_hoverIndex - 1 == _dragFrom)
                    _centerStatus.text = $"{_dragFrom + 1}번 칸 그대로";
                else
                    _centerStatus.text = CatalogIndexAt(_hoverIndex) >= 0
                        ? $"{_dragFrom + 1}번 ⇄ {_hoverIndex}번 맞바꾸기"
                        : $"{_dragFrom + 1}번 → {_hoverIndex}번 칸";
                _centerHint.text = "좌클릭을 떼면 놓습니다";
            }
            else if (shown == 0)
            {
                QuickSlotItemDefinition hands = _loadout.GetSlot(_loadout.BareHandsIndex);
                _centerEyebrow.text = hands != null && !string.IsNullOrEmpty(hands.Category) ? hands.Category : "기본";
                _centerTitle.text = hands != null ? hands.DisplayName : "맨손";
                _centerStatus.text = string.Empty;
                _centerHint.text = hands != null ? hands.UseHint : string.Empty;
                showEquipped = equippedWheel == 0;
            }
            else if (item != null)
            {
                _centerEyebrow.text = string.IsNullOrEmpty(item.Category) ? $"{shown}번 칸" : $"{shown}번 칸 · {item.Category}";
                _centerTitle.text = item.DisplayName;
                _centerStatus.text = StatusLabel(item, ratio);
                _centerHint.text = item.UseHint;
                showEquipped = equippedWheel == shown;
            }
            else
            {
                _centerEyebrow.text = $"{shown}번 칸";
                _centerTitle.text = "빈 칸";
                _centerStatus.text = string.Empty;
                _centerHint.text = "드릴카 선반에서 장비를 꺼내면\n빈 칸에 들어옵니다";
            }

            _centerTitle.color = item == null && shown > 0 && !dragging ? HudUiFactory.PaperDim : HudUiFactory.Paper;
            _centerEyebrow.color = WithAlpha(accent, 0.92f);
            _centerBarTrack.gameObject.SetActive(ratio >= 0f);
            if (ratio >= 0f)
            {
                _centerBarFill.anchorMax = new Vector2(Mathf.Max(0.02f, ratio), 1f);
                _centerBarFillImage.color = StatusColor(ratio);
            }
            _centerEquippedPill.gameObject.SetActive(showEquipped);
        }

        private void ShowPickupToast(List<int> slots)
        {
            if (_toast == null || slots.Count == 0)
                return;

            QuickSlotItemDefinition first = ItemAt(slots[0] + 1);
            if (first == null)
                return;

            ApplyIcon(_toastIcon, first);
            _toastIcon.color = first.Icon != null ? Color.white : first.PlaceholderColor;
            _toastTitle.text = "새 장비 획득";
            _toastBody.text = slots.Count == 1
                ? $"{first.DisplayName}  →  {slots[0] + 1}번 칸"
                : $"{first.DisplayName} 외 {slots.Count - 1}개  →  빈 칸";
            _toastUntil = Time.unscaledTime + _uiSettings.PickupToastSeconds;
        }

        private void UpdateToast(float dt)
        {
            bool visible = Time.unscaledTime < _toastUntil;
            _toastT = Mathf.MoveTowards(_toastT, visible ? 1f : 0f, dt / (visible ? 0.2f : 0.35f));
            float eased = 1f - Mathf.Pow(1f - _toastT, 3f);
            _toastGroup.alpha = eased;
            _toast.gameObject.SetActive(_toastT > 0f);
            Vector2 margin = _uiSettings.ToastMargin;
            _toast.anchoredPosition = new Vector2(-margin.x, margin.y - 14f * (1f - eased));
        }

        private void ApplyIcon(Image image, QuickSlotItemDefinition item)
        {
            Sprite sprite = item.Icon != null ? item.Icon : _circleSprite;
            if (image.sprite != sprite)
                image.sprite = sprite;
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        // ───────────────────────────── 구성 ─────────────────────────────

        private void BuildCanvas()
        {
            _canvas = _ui.CreateCanvas("QuickSlotCanvas", transform, CanvasSortingOrder, _uiSettings.ReferenceResolution);
            float extent = _uiSettings.OuterRadius + _uiSettings.HoverPop + WheelExtentMargin;
            int resolution = _uiSettings.TextureResolution;
            float inner = _uiSettings.InnerRadius;
            float outer = _uiSettings.OuterRadius;

            _whiteSprite = _ui.CreateWhiteSprite("QuickSlotWhiteRuntime");
            _wedgeFill = _ui.CreateWheelWedgeSprite(resolution, extent, inner, outer, WheelSlotCount,
                _uiSettings.WedgeGap, _uiSettings.WedgeCornerRadius, 0, 0f, "QuickSlotWedgeFillRuntime");
            _wedgeBorder = _ui.CreateWheelWedgeSprite(resolution, extent, inner, outer, WheelSlotCount,
                _uiSettings.WedgeGap, _uiSettings.WedgeCornerRadius, 1, 1.6f, "QuickSlotWedgeBorderRuntime");
            _wedgeGlow = _ui.CreateWheelWedgeSprite(resolution / 2, extent, inner, outer, WheelSlotCount,
                _uiSettings.WedgeGap, _uiSettings.WedgeCornerRadius, 2, 0f, "QuickSlotWedgeGlowRuntime");
            _discSprite = _ui.CreateShadedDiscSprite(256, "QuickSlotDiscRuntime");
            _ringSprite = _ui.CreateRingSprite(256, 127f, 2.2f, "QuickSlotRingRuntime");
            _circleSprite = _ui.CreateCircleSprite(64, 31f, "QuickSlotCircleRuntime");
            _dashedRing = _ui.CreateDashedRingSprite(96, 46f, 2.6f, 14, "QuickSlotDashedRingRuntime");
            _arrowSprite = _ui.CreateArrowSprite(32, "QuickSlotArrowRuntime");
            _vignette = _ui.CreateRadialVignetteSprite(128, 0.62f, "QuickSlotVignetteRuntime");
            _cardSprite = _ui.CreateRoundedRectSprite(64, 12f, "QuickSlotCardRuntime");
            _borderSprite = _ui.CreateRoundedBorderSprite(64, 12f, 1.4f, "QuickSlotBorderRuntime");
            _shadowSprite = _ui.CreateSoftShadowSprite(64, 12f, 12f, "QuickSlotShadowRuntime");
            _pillSprite = _ui.CreateRoundedRectSprite(32, 15f, "QuickSlotPillRuntime");
            _keySprite = _ui.CreateRoundedRectSprite(48, 6f, "QuickSlotKeyRuntime");
            _keyRimSprite = _ui.CreateRoundedBorderSprite(48, 6f, 1.2f, "QuickSlotKeyRimRuntime");

            BuildToast(_canvas.transform);
            BuildWheel(_canvas.transform, extent);
            _wheelRoot.SetActive(false);
        }

        private void BuildWheel(Transform parent, float extent)
        {
            RectTransform root = HudUiFactory.CreateRect("Wheel", parent);
            HudUiFactory.Stretch(root);
            _wheelRoot = root.gameObject;
            _wheelGroup = _wheelRoot.AddComponent<CanvasGroup>();
            _wheelGroup.interactable = false;
            _wheelGroup.blocksRaycasts = false;

            // 가장자리가 짙은 타원 디밍(QS-8, 로컬 디밍만).
            Image dim = HudUiFactory.CreateImage("DimOverlay", root, _vignette);
            dim.color = new Color(0.01f, 0.012f, 0.02f, _uiSettings.BackgroundDimAlpha);

            _wheelContent = HudUiFactory.CreateRect("Content", root);
            _wheelContent.anchorMin = _wheelContent.anchorMax = new Vector2(0.5f, 0.5f);
            _wheelContent.pivot = new Vector2(0.5f, 0.5f);
            _wheelContent.sizeDelta = Vector2.one * extent * 2f;
            _wheelContent.anchoredPosition = new Vector2(0f, 18f);

            // 포인터 궤도 — 아주 옅은 바깥 원.
            Image track = HudUiFactory.CreateImage("PointerTrack", _wheelContent, _ringSprite);
            track.rectTransform.anchorMin = track.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            track.rectTransform.sizeDelta = Vector2.one * (_uiSettings.OuterRadius + _uiSettings.HoverPop + 12f) * 2f;
            track.color = new Color(1f, 1f, 1f, 0.07f);

            _wedges = new WedgeView[WheelSlotCount];
            float step = 360f / WheelSlotCount;
            float mid = (_uiSettings.InnerRadius + _uiSettings.OuterRadius) * 0.5f;
            for (int w = 0; w < WheelSlotCount; w++)
                _wedges[w] = BuildWedge(_wheelContent, w, step, mid, extent);

            BuildCenterPanel(_wheelContent);

            _pointerRect = HudUiFactory.CreateRect("PointerArrow", _wheelContent);
            _pointerRect.anchorMin = _pointerRect.anchorMax = new Vector2(0.5f, 0.5f);
            _pointerRect.sizeDelta = new Vector2(18f, 14f);
            _pointerImage = _pointerRect.gameObject.AddComponent<Image>();
            _pointerImage.sprite = _arrowSprite;
            _pointerImage.raycastTarget = false;
            _pointerImage.enabled = false;

            _dragGhost = HudUiFactory.CreateRect("DragGhost", _wheelContent);
            _dragGhost.anchorMin = _dragGhost.anchorMax = new Vector2(0.5f, 0.5f);
            _dragGhost.sizeDelta = Vector2.one * (_uiSettings.WheelIconSize + 22f);
            Image ghostShadow = HudUiFactory.CreateImage("Shadow", _dragGhost, _circleSprite);
            ghostShadow.color = new Color(0f, 0f, 0f, 0.55f);
            Image ghostBg = HudUiFactory.CreateImage("Backplate", _dragGhost, _circleSprite);
            HudUiFactory.Stretch(ghostBg.rectTransform, new Vector2(5f, 5f), new Vector2(-5f, -5f));
            ghostBg.color = WithAlpha(_uiSettings.AccentColor, 0.9f);
            _dragGhostIcon = HudUiFactory.CreateImage("Icon", _dragGhost, _circleSprite);
            HudUiFactory.Stretch(_dragGhostIcon.rectTransform, new Vector2(17f, 17f), new Vector2(-17f, -17f));
            _dragGhostIcon.preserveAspect = true;
            _dragGhostIcon.color = HudUiFactory.DarkInk;
            _dragGhost.gameObject.SetActive(false);

            BuildWheelHeader(_wheelContent, extent);
            BuildWheelFooter(_wheelContent, extent);
        }

        private WedgeView BuildWedge(RectTransform parent, int index, float step, float mid, float extent)
        {
            var view = new WedgeView();
            float angle = index * step;
            float radians = angle * Mathf.Deg2Rad;
            view.Direction = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));

            view.Root = HudUiFactory.CreateRect($"Wedge_{index}", parent);
            view.Root.anchorMin = view.Root.anchorMax = new Vector2(0.5f, 0.5f);
            view.Root.pivot = new Vector2(0.5f, 0.5f);
            view.Root.sizeDelta = Vector2.one * extent * 2f;

            // 회전은 도형에만 준다 — 아이콘·글자는 똑바로 선다.
            RectTransform shape = HudUiFactory.CreateRect("Shape", view.Root);
            HudUiFactory.Stretch(shape);
            shape.localRotation = Quaternion.Euler(0f, 0f, -angle);
            view.Glow = HudUiFactory.CreateImage("Glow", shape, _wedgeGlow);
            view.Glow.color = Color.clear;
            view.Fill = HudUiFactory.CreateImage("Fill", shape, _wedgeFill);
            view.Border = HudUiFactory.CreateImage("Border", shape, _wedgeBorder);

            float iconSize = _uiSettings.WheelIconSize;
            Vector2 iconCenter = view.Direction * mid;
            view.IconRect = HudUiFactory.CreateRect("IconRoot", view.Root);
            view.IconRect.anchorMin = view.IconRect.anchorMax = new Vector2(0.5f, 0.5f);
            view.IconRect.sizeDelta = Vector2.one * iconSize;
            view.IconRect.anchoredPosition = iconCenter;
            view.Icon = HudUiFactory.CreateImage("Icon", view.IconRect, _circleSprite);
            view.Icon.preserveAspect = true;
            view.Icon.enabled = false;

            view.EmptyMark = HudUiFactory.CreateImage("EmptyMark", view.Root, _dashedRing);
            view.EmptyMark.rectTransform.anchorMin = view.EmptyMark.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            view.EmptyMark.rectTransform.sizeDelta = Vector2.one * iconSize * 0.62f;
            view.EmptyMark.rectTransform.anchoredPosition = iconCenter;
            view.EmptyMark.enabled = false;

            // 칸 번호는 바깥 가장자리 쪽에 — 획득 알림의 "n번 칸"과 같다. 맨손은 번호 대신 장착 점만 쓴다.
            if (index > 0)
            {
                RectTransform numberRect = HudUiFactory.CreateRect("Number", view.Root);
                numberRect.anchorMin = numberRect.anchorMax = new Vector2(0.5f, 0.5f);
                numberRect.sizeDelta = new Vector2(24f, 18f);
                numberRect.anchoredPosition = view.Direction * (_uiSettings.OuterRadius - 17f);
                view.Number = HudUiFactory.CreateText("Text", numberRect, _font, index.ToString(), 13,
                    TextAnchor.MiddleCenter, HudUiFactory.PaperDim, FontStyle.Bold, addShadow: false);
            }

            RectTransform dot = HudUiFactory.CreateRect("EquippedDot", view.Root);
            dot.anchorMin = dot.anchorMax = new Vector2(0.5f, 0.5f);
            dot.sizeDelta = new Vector2(7f, 7f);
            dot.anchoredPosition = view.Direction * (_uiSettings.InnerRadius + 13f);
            view.EquippedDot = dot.gameObject.AddComponent<Image>();
            view.EquippedDot.sprite = _circleSprite;
            view.EquippedDot.raycastTarget = false;
            view.EquippedDot.color = Color.clear;

            if (index > 0)
            {
                view.NewBadge = BuildNewBadge(view.Root);
                view.NewBadge.anchorMin = view.NewBadge.anchorMax = new Vector2(0.5f, 0.5f);
                // 칸 번호(바깥 가장자리)와 겹치지 않게 아이콘 아래에 붙인다.
                view.NewBadge.anchoredPosition = iconCenter + new Vector2(0f, -iconSize * 0.62f);
            }
            return view;
        }

        private void BuildCenterPanel(RectTransform parent)
        {
            float diameter = (_uiSettings.InnerRadius - 12f) * 2f;
            RectTransform center = HudUiFactory.CreateRect("CenterPanel", parent);
            center.anchorMin = center.anchorMax = new Vector2(0.5f, 0.5f);
            center.sizeDelta = Vector2.one * diameter;

            Image shadow = HudUiFactory.CreateImage("Shadow", center, _circleSprite);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-6f, -10f), new Vector2(6f, 2f));
            shadow.color = new Color(0f, 0f, 0f, 0.45f);
            Image disc = HudUiFactory.CreateImage("Disc", center, _discSprite);
            disc.color = new Color(0.07f, 0.08f, 0.115f, 0.95f);
            _centerRing = HudUiFactory.CreateImage("Ring", center, _ringSprite);
            _centerRing.color = Color.clear;

            float width = diameter * 0.8f;
            _centerEyebrow = CreateLine(center, "Eyebrow", 12, 52f, width, FontStyle.Bold);
            _centerTitle = CreateLine(center, "Title", _uiSettings.TitleFontSize, 22f, width, FontStyle.Bold);
            _centerTitle.resizeTextForBestFit = true;
            _centerTitle.resizeTextMinSize = 14;
            _centerTitle.resizeTextMaxSize = _uiSettings.TitleFontSize;
            _centerTitle.verticalOverflow = VerticalWrapMode.Truncate;
            _centerStatus = CreateLine(center, "Status", 13, -8f, width, FontStyle.Bold);
            _centerStatus.color = HudUiFactory.PaperDim;

            _centerBarTrack = HudUiFactory.CreateRect("StatusBar", center);
            _centerBarTrack.anchorMin = _centerBarTrack.anchorMax = new Vector2(0.5f, 0.5f);
            _centerBarTrack.sizeDelta = new Vector2(width * 0.62f, 5f);
            _centerBarTrack.anchoredPosition = new Vector2(0f, -24f);
            HudUiFactory.CreateSlicedImage("Track", _centerBarTrack, _pillSprite, new Color(1f, 1f, 1f, 0.1f));
            _centerBarFill = HudUiFactory.CreateRect("Fill", _centerBarTrack);
            _centerBarFill.anchorMin = Vector2.zero;
            _centerBarFill.anchorMax = Vector2.one;
            _centerBarFill.offsetMin = _centerBarFill.offsetMax = Vector2.zero;
            _centerBarFill.pivot = new Vector2(0f, 0.5f);
            _centerBarFillImage = _centerBarFill.gameObject.AddComponent<Image>();
            _centerBarFillImage.sprite = _pillSprite;
            _centerBarFillImage.type = Image.Type.Sliced;
            _centerBarFillImage.raycastTarget = false;
            _centerBarTrack.gameObject.SetActive(false);

            _centerHint = CreateLine(center, "Hint", _uiSettings.DescriptionFontSize, -50f, width, FontStyle.Normal, 36f);
            _centerHint.color = WithAlpha(HudUiFactory.PaperDim, 0.95f);

            _centerEquippedPill = HudUiFactory.CreateRect("EquippedPill", center);
            _centerEquippedPill.anchorMin = _centerEquippedPill.anchorMax = new Vector2(0.5f, 0.5f);
            _centerEquippedPill.sizeDelta = new Vector2(62f, 20f);
            _centerEquippedPill.anchoredPosition = new Vector2(0f, -diameter * 0.5f + 22f);
            HudUiFactory.CreateSlicedImage("Bg", _centerEquippedPill, _pillSprite, _uiSettings.AccentColor);
            HudUiFactory.CreateText("Text", _centerEquippedPill, _font, "장착 중", 11, TextAnchor.MiddleCenter,
                HudUiFactory.DarkInk, FontStyle.Bold, addShadow: false);
            _centerEquippedPill.gameObject.SetActive(false);
        }

        private Text CreateLine(RectTransform parent, string name, int size, float y, float width, FontStyle style,
            float height = 0f)
        {
            RectTransform rect = HudUiFactory.CreateRect(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height > 0f ? height : size + 10f);
            rect.anchoredPosition = new Vector2(0f, y);
            Text text = HudUiFactory.CreateText("Text", rect, _font, string.Empty, size, TextAnchor.MiddleCenter,
                HudUiFactory.Paper, style, addShadow: false);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.05f;
            return text;
        }

        private void BuildWheelHeader(RectTransform parent, float extent)
        {
            RectTransform header = HudUiFactory.CreateRect("Header", parent);
            header.anchorMin = header.anchorMax = new Vector2(0.5f, 0.5f);
            header.sizeDelta = new Vector2(320f, 24f);
            header.anchoredPosition = new Vector2(0f, _uiSettings.OuterRadius + _uiSettings.HoverPop + 40f);
            Text title = HudUiFactory.CreateText("Title", header, _font, "장  비", 17, TextAnchor.MiddleCenter,
                HudUiFactory.Paper, FontStyle.Bold);
            title.rectTransform.offsetMax = new Vector2(0f, 14f);
            title.rectTransform.offsetMin = new Vector2(0f, 14f);

            RectTransform count = HudUiFactory.CreateRect("Count", header);
            HudUiFactory.Stretch(count, new Vector2(0f, -8f), new Vector2(0f, -8f));
            _headerCount = HudUiFactory.CreateText("Text", count, _font, string.Empty, 13, TextAnchor.MiddleCenter,
                HudUiFactory.PaperDim, FontStyle.Normal);
        }

        private void BuildWheelFooter(RectTransform parent, float extent)
        {
            RectTransform footer = HudUiFactory.CreateRect("Footer", parent);
            footer.anchorMin = footer.anchorMax = new Vector2(0.5f, 0.5f);
            footer.sizeDelta = new Vector2(460f, 26f);
            footer.anchoredPosition = new Vector2(0f, -(_uiSettings.OuterRadius + _uiSettings.HoverPop + 40f));

            float x = -205f;
            x = AddFooterHint(footer, x, "TAB", 40f, "놓아서 장착");
            x += 22f;
            AddFooterHint(footer, x, "좌클릭", 52f, "끌어서 칸 옮기기");
        }

        private float AddFooterHint(RectTransform footer, float x, string key, float keyWidth, string label)
        {
            RectTransform badge = HudUiFactory.CreateKeycapBadge($"Key_{key}", footer, key, keyWidth, 22f, 11,
                _keySprite, _keyRimSprite, _font, out _);
            badge.anchorMin = badge.anchorMax = new Vector2(0.5f, 0.5f);
            badge.pivot = new Vector2(0f, 0.5f);
            badge.anchoredPosition = new Vector2(x, 0f);
            x += keyWidth + 8f;

            float width = label.Length * 13f + 8f;
            RectTransform text = HudUiFactory.CreateRect($"Label_{key}", footer);
            text.anchorMin = text.anchorMax = new Vector2(0.5f, 0.5f);
            text.pivot = new Vector2(0f, 0.5f);
            text.sizeDelta = new Vector2(width, 22f);
            text.anchoredPosition = new Vector2(x, 0f);
            HudUiFactory.CreateText("Text", text, _font, label, 13, TextAnchor.MiddleLeft, HudUiFactory.Paper,
                FontStyle.Normal);
            return x + width;
        }

        private RectTransform BuildNewBadge(Transform parent)
        {
            RectTransform badge = HudUiFactory.CreateRect("NewBadge", parent);
            badge.sizeDelta = new Vector2(34f, 15f);
            HudUiFactory.CreateSlicedImage("Bg", badge, _pillSprite, _uiSettings.AccentColor);
            HudUiFactory.CreateText("Text", badge, _font, "NEW", 9, TextAnchor.MiddleCenter, HudUiFactory.DarkInk,
                FontStyle.Bold, addShadow: false);
            badge.gameObject.SetActive(false);
            return badge;
        }

        private void BuildToast(Transform parent)
        {
            _toast = HudUiFactory.CreateRect("PickupToast", parent);
            _toast.anchorMin = _toast.anchorMax = new Vector2(1f, 0f);
            _toast.pivot = new Vector2(1f, 0f);
            _toast.sizeDelta = new Vector2(300f, 54f);
            _toastGroup = _toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.interactable = false;
            _toastGroup.blocksRaycasts = false;

            Image shadow = HudUiFactory.CreateSlicedImage("Shadow", _toast, _shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-12f, -12f), new Vector2(12f, 12f));
            HudUiFactory.CreateSlicedImage("Surface", _toast, _cardSprite, HudUiFactory.CardSurfaceStrong);
            Image accent = HudUiFactory.CreateSlicedImage("Accent", _toast, _pillSprite, _uiSettings.AccentColor);
            accent.rectTransform.anchorMin = new Vector2(0f, 0f);
            accent.rectTransform.anchorMax = new Vector2(0f, 1f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.offsetMin = new Vector2(7f, 10f);
            accent.rectTransform.offsetMax = new Vector2(11f, -10f);
            HudUiFactory.CreateSlicedImage("Border", _toast, _borderSprite, HudUiFactory.CardBorder);

            RectTransform iconRect = HudUiFactory.CreateRect("IconSlot", _toast);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.sizeDelta = new Vector2(38f, 38f);
            iconRect.anchoredPosition = new Vector2(20f, 0f);
            HudUiFactory.CreateSlicedImage("Bg", iconRect, _cardSprite, new Color(1f, 1f, 1f, 0.07f));
            _toastIcon = HudUiFactory.CreateImage("Icon", iconRect, _circleSprite);
            HudUiFactory.Stretch(_toastIcon.rectTransform, new Vector2(5f, 5f), new Vector2(-5f, -5f));
            _toastIcon.preserveAspect = true;

            RectTransform titleRect = HudUiFactory.CreateRect("Title", _toast);
            titleRect.anchorMin = new Vector2(0f, 0.5f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.offsetMin = new Vector2(68f, 0f);
            titleRect.offsetMax = new Vector2(-12f, -7f);
            _toastTitle = HudUiFactory.CreateText("Text", titleRect, _font, string.Empty, 11, TextAnchor.MiddleLeft,
                _uiSettings.AccentColor, FontStyle.Bold, addShadow: false);

            RectTransform bodyRect = HudUiFactory.CreateRect("Body", _toast);
            bodyRect.anchorMin = new Vector2(0f, 0f);
            bodyRect.anchorMax = new Vector2(1f, 0.5f);
            bodyRect.offsetMin = new Vector2(68f, 7f);
            bodyRect.offsetMax = new Vector2(-12f, 0f);
            _toastBody = HudUiFactory.CreateText("Text", bodyRect, _font, string.Empty, 15, TextAnchor.MiddleLeft,
                HudUiFactory.Paper, FontStyle.Bold, addShadow: false);
            _toast.gameObject.SetActive(false);
        }
    }
}
