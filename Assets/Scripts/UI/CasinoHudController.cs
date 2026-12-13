using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Gameplay.Casino;
using GhostHunter.Gameplay.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 인게임 로비 카지노(슬롯머신 · 블랙잭 · 룰렛 · 경마) UGUI 오버레이 수명·입력 잠금·커서 전환을 총괄한다.
    /// <see cref="PauseMenuController"/>(sortingOrder 100) 아래인 sortingOrder 80 으로 배치해
    /// 일시정지 메뉴가 열릴 때 자연스럽게 위에 표시되고, 커서가 다시 잠기면 카지노 창도 안전하게 닫힌다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CasinoHudController : MonoBehaviour
    {
        private const int CanvasSortingOrder = 80;
        private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);

        private CasinoLobbyManager _manager;
        private PauseMenuController _pauseMenu;
        private ILocalPlayerContext _localPlayer;
        private ISceneFlow _sceneFlow;

        private GameObject _canvasRoot;
        private CasinoWorldDisplays _worldDisplays;
        private CasinoJuiceOverlay _juiceOverlay;
        private CasinoSlotUi _slotUi;
        private CasinoBlackjackUi _blackjackUi;
        private CasinoRouletteUi _rouletteUi;
        private CasinoHorseRaceUi _raceUi;
        private bool _isOpen;

        public bool IsOpen => _isOpen;
        public bool IsSlotOpen => _slotUi != null && _slotUi.IsVisible;
        public bool IsBlackjackOpen => _blackjackUi != null && _blackjackUi.IsVisible;
        public bool IsBlackjackDealingViewVisible => _blackjackUi != null && _blackjackUi.IsDealingViewVisible;
        public bool IsRouletteOpen => _rouletteUi != null && _rouletteUi.IsVisible;
        public bool IsHorseRaceOpen => _raceUi != null && _raceUi.IsVisible;

        private void Awake()
        {
            Services.TryGet(out _localPlayer);
            Services.TryGet(out _sceneFlow);
        }

        private void Start()
        {
            _manager = FindFirstObjectByType<CasinoLobbyManager>();
            _pauseMenu = FindFirstObjectByType<PauseMenuController>();
            if (_manager == null)
                return;

            BuildCanvas();
            _worldDisplays = new CasinoWorldDisplays(_manager);
            _manager.LocalSlotOpened += HandleSlotOpened;
            _manager.LocalBlackjackOpened += HandleBlackjackOpened;
            _manager.LocalRouletteOpened += HandleRouletteOpened;
            _manager.LocalHorseRaceOpened += HandleHorseRaceOpened;
            _manager.LocalCasinoClosed += HandleCasinoClosed;
            _manager.LocalNoticeReceived += HandleNoticeReceived;
        }

        private void OnDisable()
        {
            if (_isOpen)
                CloseUiOnly(restoreCursor: true);
        }

        private void OnDestroy()
        {
            if (_manager != null)
            {
                _manager.LocalSlotOpened -= HandleSlotOpened;
                _manager.LocalBlackjackOpened -= HandleBlackjackOpened;
                _manager.LocalRouletteOpened -= HandleRouletteOpened;
                _manager.LocalHorseRaceOpened -= HandleHorseRaceOpened;
                _manager.LocalCasinoClosed -= HandleCasinoClosed;
                _manager.LocalNoticeReceived -= HandleNoticeReceived;
            }
            if (_isOpen)
                CloseUiOnly(restoreCursor: true);
            _juiceOverlay?.Dispose();
            _juiceOverlay = null;
            _worldDisplays?.Dispose();
            _worldDisplays = null;
            if (_canvasRoot != null)
            {
                Destroy(_canvasRoot);
                _canvasRoot = null;
            }
        }

        private void Update()
        {
            _worldDisplays?.Tick();
            _juiceOverlay?.Tick(Time.unscaledDeltaTime, _isOpen);

            if (_manager != null)
                _manager.IsPointerOverHud = _isOpen && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (!_isOpen)
                return;

            // 일시정지 메뉴가 닫히며 커서를 잠갔거나 씬 전환이 시작되면 카지노 세션도 닫는다.
            if (Cursor.lockState == CursorLockMode.Locked || (_sceneFlow != null && _sceneFlow.IsLoading))
            {
                Close();
                return;
            }

            bool pauseOpen = _pauseMenu != null && _pauseMenu.IsOpen;
            if (!pauseOpen && Keyboard.current != null
                && (Keyboard.current.qKey.wasPressedThisFrame || Keyboard.current.tabKey.wasPressedThisFrame))
            {
                Close();
                return;
            }

            float dt = Time.unscaledDeltaTime;
            bool allowHotkeys = !pauseOpen;
            if (_slotUi != null && _slotUi.IsVisible)
                _slotUi.Tick(dt, allowHotkeys);
            if (_blackjackUi != null && _blackjackUi.IsVisible)
                _blackjackUi.Tick(dt, allowHotkeys);
            if (_rouletteUi != null && _rouletteUi.IsVisible)
                _rouletteUi.Tick(dt, allowHotkeys);
            if (_raceUi != null && _raceUi.IsVisible)
                _raceUi.Tick(dt, allowHotkeys);
        }

        public void Close()
        {
            if (_manager != null)
                _manager.CloseLocalSession();
            else
                CloseUiOnly(restoreCursor: true);
        }

        private void BuildCanvas()
        {
            if (_canvasRoot != null || _manager == null || _manager.Art == null)
                return;

            _canvasRoot = new GameObject("CasinoOverlayCanvas");
            _canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = _canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = CanvasSortingOrder;

            CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _canvasRoot.AddComponent<GraphicRaycaster>();

            _slotUi = new CasinoSlotUi(_canvasRoot.transform, _manager, Close);
            _blackjackUi = new CasinoBlackjackUi(_canvasRoot.transform, _manager, Close);
            _rouletteUi = new CasinoRouletteUi(_canvasRoot.transform, _manager, Close);
            _raceUi = new CasinoHorseRaceUi(_canvasRoot.transform, _manager, Close);
            _juiceOverlay = new CasinoJuiceOverlay(_canvasRoot.transform, _manager.Juice);
        }

        private void HandleSlotOpened(CasinoSlotMachine machine)
        {
            BuildCanvas();
            if (_slotUi == null || machine == null)
                return;

            CloseAllGameUis();
            _slotUi.Open(machine);
            EnterOpenState();
        }

        private void HandleBlackjackOpened(CasinoBlackjackTable table)
        {
            BuildCanvas();
            if (_blackjackUi == null || table == null)
                return;

            CloseAllGameUis();
            _blackjackUi.Open(table);
            EnterOpenState();
        }

        private void HandleRouletteOpened(CasinoRouletteTable table)
        {
            BuildCanvas();
            if (_rouletteUi == null || table == null)
                return;
            CloseAllGameUis();
            _rouletteUi.Open(table);
            EnterOpenState();
        }

        private void HandleHorseRaceOpened(CasinoHorseRaceTrack track)
        {
            BuildCanvas();
            if (_raceUi == null || track == null)
                return;
            CloseAllGameUis();
            _raceUi.Open(track);
            EnterOpenState();
        }

        private void CloseAllGameUis()
        {
            _slotUi?.Close();
            _blackjackUi?.Close();
            _rouletteUi?.Close();
            _raceUi?.Close();
        }

        private void HandleCasinoClosed()
        {
            CloseUiOnly(restoreCursor: true);
        }

        private void HandleNoticeReceived(string message)
        {
            if (_slotUi != null && _slotUi.IsVisible)
                _slotUi.ShowNotice(message);
            else if (_blackjackUi != null && _blackjackUi.IsVisible)
                _blackjackUi.ShowNotice(message);
            else if (_rouletteUi != null && _rouletteUi.IsVisible)
                _rouletteUi.ShowNotice(message);
            else if (_raceUi != null && _raceUi.IsVisible)
                _raceUi.ShowNotice(message);
        }

        private void EnterOpenState()
        {
            _isOpen = true;
            SetGameplayLocked(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseUiOnly(bool restoreCursor)
        {
            CloseAllGameUis();
            _juiceOverlay?.HideImmediate();
            if (!_isOpen)
                return;

            _isOpen = false;
            bool pauseClosed = _pauseMenu == null || !_pauseMenu.IsOpen;
            if (pauseClosed)
                SetGameplayLocked(false);
            if (restoreCursor && pauseClosed)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void SetGameplayLocked(bool locked)
        {
            PlayerInputReader input = _localPlayer != null ? _localPlayer.Input : null;
            if (input != null)
                input.SetGameplayInputLocked(locked);
        }
    }
}
