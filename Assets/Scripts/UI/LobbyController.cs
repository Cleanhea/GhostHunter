using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Networking;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 일반 로비(대기실) 화면. 여기까지는 Steam 로비만 살아 있고 NGO 세션은 없다.
    /// - 호스트: 전원 준비 확인 후 "게임 시작" → <b>Tutorial</b> 씬 로드 → StartHost → 로비에 시작 신호.
    /// - 게스트: 로비 데이터의 시작 신호를 보고 StartClient. NGO 씬 동기화가 Tutorial 로 데려간다.
    /// 상점은 인게임 로비로 옮겼다(2026-09-28, ADR-0018). 세션은 그 뒤 인게임 로비 ⇄ 스테이지를 오가며 유지된다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyController : MonoBehaviour
    {
        [Header("표시")]
        [SerializeField] private Text _roomCodeText;
        [SerializeField] private Text _statusText;
        [SerializeField] private Text _memberCountText;
        [SerializeField] private Text _startHintText;
        [SerializeField] private bool _roomCodeValueOnly;

        [Header("멤버 목록")]
        [SerializeField] private Transform _memberListRoot;
        [SerializeField] private LobbyMemberEntry _memberEntryTemplate;
        [SerializeField] private GameObject _emptySlotTemplate;

        [Header("버튼")]
        [SerializeField] private Button _copyCodeButton;
        [SerializeField] private Button _inviteButton;
        [SerializeField] private Button _readyButton;
        [SerializeField] private Text _readyButtonLabel;
        [SerializeField] private Button _startButton;
        [SerializeField] private Button _leaveButton;
        [SerializeField] private MenuButtonPolish _readyButtonPolish;
        [SerializeField] private MenuButtonPolish _startButtonPolish;

        private const int MaxSquadSlots = 4;

        // 무채색만 쓴다: 주 동작은 흰 면 + 검은 글자, 보조 동작은 짙은 회색 면 + 흰 글자.
        // 리니어 색 공간에서는 반투명 흰 면이 생각보다 밝게 뜨므로 보조 면은 불투명에 가까운 회색으로 둔다.
        private static readonly Color Paper = new(0.93f, 0.92f, 0.89f, 1f);
        private static readonly Color PaperHover = new(1f, 1f, 1f, 1f);
        private static readonly Color PaperPress = new(0.78f, 0.77f, 0.74f, 1f);
        private static readonly Color InkText = new(0.07f, 0.07f, 0.07f, 1f);
        private static readonly Color QuietBg = new(0.13f, 0.13f, 0.13f, 0.92f);
        private static readonly Color QuietHoverBg = new(0.21f, 0.21f, 0.21f, 0.95f);
        private static readonly Color QuietPressBg = new(0.09f, 0.09f, 0.09f, 0.95f);
        private static readonly Color HintReadyColor = new(0.93f, 0.92f, 0.89f, 1f);
        private static readonly Color HintWaitColor = new(0.58f, 0.58f, 0.56f, 1f);

        private ISteamLobbyService _lobby;
        private IConnectionService _connection;
        private ISceneFlow _sceneFlow;
        private readonly List<LobbyMemberEntry> _entries = new();
        private readonly List<GameObject> _emptySlots = new();
        private bool _localReady;
        private bool _departing; // 게임 시작 또는 접속 절차에 들어갔다.

        private void Awake()
        {
            Services.TryGet(out _lobby);
            Services.TryGet(out _connection);
            Services.TryGet(out _sceneFlow);
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _copyCodeButton.onClick.AddListener(HandleCopyCodeClicked);
            _inviteButton.onClick.AddListener(HandleInviteClicked);
            _readyButton.onClick.AddListener(HandleReadyClicked);
            _startButton.onClick.AddListener(HandleStartClicked);
            _leaveButton.onClick.AddListener(HandleLeaveClicked);

            _memberEntryTemplate.gameObject.SetActive(false);
            if (_emptySlotTemplate != null)
                _emptySlotTemplate.SetActive(false);

            if (_lobby == null || !_lobby.IsInLobby)
            {
                // 로비 씬을 단독으로 열었거나 로비가 이미 사라진 경우.
                SetStatus("로비 정보가 없습니다. 메인메뉴로 돌아가세요.");
                _copyCodeButton.interactable = false;
                _inviteButton.interactable = false;
                _readyButton.interactable = false;
                _startButton.gameObject.SetActive(false);
                _roomCodeText.text = _roomCodeValueOnly ? "------" : "방 코드: -";
                if (_memberCountText != null)
                    _memberCountText.text = $"0 / {MaxSquadSlots}명";
                if (_startHintText != null)
                {
                    _startHintText.text = "로비에 연결되어 있지 않습니다";
                    _startHintText.color = HintWaitColor;
                }
                RebuildEmptySlots(0);
                return;
            }

            _lobby.StatusChanged += HandleStatus;
            _lobby.LobbyUpdated += HandleLobbyUpdated;
            _lobby.LobbyLeft += HandleLobbyLeft;

            // 준비 상태는 로비 씬에 들어올 때마다 초기화한다(재입장 시 이전 값 잔존 방지).
            _localReady = false;
            _lobby.SetLocalReady(false);

            SetStatus(_lobby.IsLobbyOwner
                ? "방 코드를 알려 주거나 친구를 초대하세요."
                : "방에 들어왔습니다.");

            Refresh();
            TryResumeLoadingAsHost();
            TryConnectToStartedGame();
        }

        private void OnDestroy()
        {
            if (_lobby == null)
                return;

            _lobby.StatusChanged -= HandleStatus;
            _lobby.LobbyUpdated -= HandleLobbyUpdated;
            _lobby.LobbyLeft -= HandleLobbyLeft;
        }

        private void Update()
        {
            if (!_departing && CancelLoadingIfUnderpopulated())
                return;
            if (!_departing && _lobby != null && _lobby.IsGameLoading && _lobby.IsLobbyOwner)
                TryResumeLoadingAsHost();
        }

        private void HandleLobbyUpdated()
        {
            if (CancelLoadingIfUnderpopulated())
                return;
            Refresh();
            if (_lobby != null && _lobby.IsGameLoading)
                SetStatus("스테이지 로딩 중...");
            TryResumeLoadingAsHost();
            TryConnectToStartedGame();
        }

        private bool CancelLoadingIfUnderpopulated()
        {
            if (_lobby == null || !_lobby.IsGameLoading || _lobby.GetMembers().Count >= 2)
                return false;
            SetStatus("참여 인원이 부족하여 시작이 취소되었습니다");
            _lobby.LeaveLobby();
            return true;
        }

        private void TryResumeLoadingAsHost()
        {
            if (_departing || _lobby == null || !_lobby.IsGameLoading
                || !_lobby.IsLobbyOwner || _lobby.GetMembers().Count < 2
                || _connection == null || _connection.IsRunning)
                return;

            _departing = true;
            SetStatus("이전 호스트가 떠났습니다. 스테이지 로딩을 이어갑니다.");
            _connection.SetTransportMode(TransportMode.Steam);
            _connection.StartHostInGameScene(SceneId.InGameLobby);
        }

        /// <summary>
        /// 게스트 전용: 호스트가 이미 게임을 시작했으면(늦은 초대 수락 포함) 바로 접속한다.
        /// NGO 씬 동기화가 접속 직후 게임 씬을 로드해 준다.
        /// </summary>
        private void TryConnectToStartedGame()
        {
            if (_departing || _lobby.IsLobbyOwner || !_lobby.IsGameStarted)
                return;

            if (_connection == null || _connection.IsRunning)
                return;

            _departing = true;
            SetStatus("호스트가 게임을 시작했습니다. 접속 중...");
            _connection.ConnectToSteamHost(_lobby.CurrentHostSteamId);
        }

        private void HandleStartClicked()
        {
            if (_departing || _lobby == null || !_lobby.IsLobbyOwner || _connection == null)
                return;

            if (!_lobby.AllGuestsReady())
            {
                SetStatus("2명 이상 참가하고 모든 게스트가 준비해야 시작할 수 있습니다.");
                return;
            }

            _departing = true;
            _connection.SetTransportMode(TransportMode.Steam);
            _connection.StartHostInGameScene(SceneId.InGameLobby);
        }

        private void HandleReadyClicked()
        {
            if (_lobby == null || !_lobby.IsInLobby)
                return;

            _localReady = !_localReady;
            _lobby.SetLocalReady(_localReady);
            Refresh();
        }

        private void HandleInviteClicked()
        {
            _lobby?.OpenInviteOverlay();
        }

        private void HandleCopyCodeClicked()
        {
            if (_lobby == null || string.IsNullOrEmpty(_lobby.CurrentRoomCode))
                return;

            GUIUtility.systemCopyBuffer = _lobby.CurrentRoomCode;
            SetStatus($"방 코드 {_lobby.CurrentRoomCode} 를 복사했습니다.");
        }

        private void HandleLeaveClicked()
        {
            _lobby?.LeaveLobby();

            // LobbyLeft 이벤트로도 돌아가지만, 로비가 애초에 없던 경우를 위해 직접 이동한다.
            if (!_departing)
            {
                _departing = true;
                _sceneFlow?.Load(SceneId.Title);
            }
        }

        private void HandleLobbyLeft()
        {
            if (_departing)
                return;

            _departing = true;
            _sceneFlow?.Load(SceneId.Title);
        }

        private void Refresh()
        {
            if (_lobby == null || !_lobby.IsInLobby)
                return;

            if (_roomCodeValueOnly)
            {
                _roomCodeText.text = string.IsNullOrEmpty(_lobby.CurrentRoomCode)
                    ? "------"
                    : _lobby.CurrentRoomCode;
            }
            else
            {
                _roomCodeText.text = string.IsNullOrEmpty(_lobby.CurrentRoomCode)
                    ? "방 코드: (없음)"
                    : $"방 코드: {_lobby.CurrentRoomCode}";
            }

            bool isOwner = _lobby.IsLobbyOwner;
            bool allGuestsReady = _lobby.AllGuestsReady();
            bool canStart = !_departing && allGuestsReady;

            // 방장은 준비 개념이 없고(시작 버튼이 그 역할), 게스트에게는 시작 버튼이 없다.
            _readyButton.gameObject.SetActive(!isOwner);
            _startButton.gameObject.SetActive(isOwner);
            _startButton.interactable = canStart;
            _readyButtonLabel.text = _localReady ? "준비 해제" : "준비 완료";

            // 준비 전에는 눌러야 할 주 버튼, 준비 뒤에는 되돌리기용 보조 버튼으로 보인다.
            if (_readyButtonPolish != null)
            {
                if (_localReady)
                    _readyButtonPolish.SetPalette(QuietBg, QuietHoverBg, QuietPressBg, Paper, PaperHover);
                else
                    _readyButtonPolish.SetPalette(Paper, PaperHover, PaperPress, InkText, InkText);
            }
            if (_startButtonPolish != null)
                _startButtonPolish.SetPalette(Paper, PaperHover, PaperPress, InkText, InkText);

            int memberCount = RebuildMemberList();

            if (_memberCountText != null)
                _memberCountText.text = $"{memberCount} / {MaxSquadSlots}명";

            if (_startHintText != null)
            {
                if (isOwner)
                {
                    _startHintText.text = canStart
                        ? "모두 준비됐습니다"
                        : memberCount < 2
                            ? "2명 이상 모여야 시작할 수 있습니다"
                            : "모든 대원이 준비하면 시작할 수 있습니다";
                    _startHintText.color = canStart ? HintReadyColor : HintWaitColor;
                }
                else
                {
                    _startHintText.text = _localReady
                        ? "방장이 시작하기를 기다리는 중"
                        : "준비되면 준비 완료를 눌러 주세요";
                    _startHintText.color = _localReady ? HintReadyColor : HintWaitColor;
                }
            }
        }

        private int RebuildMemberList()
        {
            foreach (LobbyMemberEntry entry in _entries)
            {
                if (entry != null)
                    Destroy(entry.gameObject);
            }

            _entries.Clear();

            // 정렬(방장 우선)은 서비스가 이미 해서 넘겨준다.
            IReadOnlyList<LobbyMemberInfo> members = _lobby.GetMembers();
            foreach (LobbyMemberInfo member in members)
            {
                LobbyMemberEntry entry = Instantiate(_memberEntryTemplate, _memberListRoot);
                entry.gameObject.SetActive(true);
                entry.Bind(member, _lobby);
                _entries.Add(entry);
            }

            RebuildEmptySlots(members.Count);
            return members.Count;
        }

        private void RebuildEmptySlots(int activeCount)
        {
            foreach (GameObject slot in _emptySlots)
            {
                if (slot != null)
                    Destroy(slot);
            }
            _emptySlots.Clear();

            if (_emptySlotTemplate == null || _memberListRoot == null)
                return;

            int missing = Mathf.Max(0, MaxSquadSlots - activeCount);
            for (int i = 0; i < missing; i++)
            {
                GameObject slot = Instantiate(_emptySlotTemplate, _memberListRoot);
                slot.SetActive(true);
                _emptySlots.Add(slot);
            }
        }

        private void HandleStatus(string message) => SetStatus(message);

        private void SetStatus(string message)
        {
            if (_statusText != null)
                _statusText.text = message;
        }
    }
}
