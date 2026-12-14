using System;
using Cysharp.Threading.Tasks;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 메인메뉴 화면. 방 생성/참가는 Steam 로비까지만 처리하고(네트워크 세션은 시작하지 않음),
    /// 로비에 들어가면 Lobby 씬으로 넘어간다. 실제 StartHost/StartClient 는 로비 씬에서
    /// "게임 시작" 시점에 일어난다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [Header("메인 버튼")]
        [SerializeField] private Button _createRoomButton;
        [SerializeField] private Button _joinRoomButton;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _quitButton;

        [Tooltip("매치에서만 빠져나온 게스트가 남아 있는 Steam 로비로 돌아가는 버튼. " +
                 "로비에 속해 있을 때만 보인다.")]
        [SerializeField] private Button _returnToLobbyButton;

        [Header("방 참가 패널")]
        [SerializeField] private GameObject _joinPanel;
        [SerializeField] private InputField _roomCodeInput;
        [SerializeField] private Button _joinConfirmButton;
        [SerializeField] private Button _joinCancelButton;

        [Header("상태 표시")]
        [SerializeField] private Text _statusText;
        [SerializeField] private MenuUiAudio _uiAudio;

        private ISteamLobbyService _lobby;
        private ISceneFlow _sceneFlow;
        private bool _navigating;
        private SettingsMenuView _settingsView;

        private void Awake()
        {
            Services.TryGet(out _lobby);
            Services.TryGet(out _sceneFlow);
        }

        private void Start()
        {
            // 게임 씬에서 잠긴 커서가 남아 있을 수 있다.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _createRoomButton.onClick.AddListener(HandleCreateRoomClicked);
            _joinRoomButton.onClick.AddListener(HandleJoinRoomClicked);
            _settingsButton.onClick.AddListener(HandleSettingsClicked);
            _quitButton.onClick.AddListener(HandleQuitClicked);
            _joinConfirmButton.onClick.AddListener(HandleJoinConfirmClicked);
            _joinCancelButton.onClick.AddListener(HandleJoinCancelClicked);
            _roomCodeInput.onValueChanged.AddListener(HandleRoomCodeChanged);

            if (_returnToLobbyButton != null)
                _returnToLobbyButton.onClick.AddListener(HandleReturnToLobbyClicked);

            _joinPanel.SetActive(false);
            RefreshReturnToLobby();

            if (_lobby == null)
            {
                SetStatus("네트워크 리그 서비스가 없습니다. Bootstrap 씬 배선을 확인하세요.");
                SetMenuInteractable(false);
                _quitButton.interactable = true;
                return;
            }

            _lobby.StatusChanged += HandleStatus;
            _lobby.HostLobbyReady += HandleEnteredLobby;
            _lobby.JoinTargetResolved += HandleJoinTargetResolved;
            _lobby.LobbyLeft += RefreshReturnToLobby;

            RefreshReturnToLobby();

            SetStatus(_lobby.IsSteamReady
                ? $"Steam 연결됨 · {_lobby.LocalName}"
                : "Steam 에 연결되지 않았습니다. Steam 을 켠 뒤 게임을 다시 시작하세요.");
        }

        private void Update()
        {
            if (_joinPanel == null || !_joinPanel.activeSelf)
                return;
            if (_settingsView != null && _settingsView.IsOpen)
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                _uiAudio?.Play(MenuSoundKind.Cancel);
                HandleJoinCancelClicked();
            }
            else if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
                     && _joinConfirmButton != null && _joinConfirmButton.interactable)
            {
                _uiAudio?.Play(MenuSoundKind.Confirm);
                HandleJoinConfirmClicked();
            }
        }

        private void OnDestroy()
        {
            if (_settingsView != null)
                Destroy(_settingsView.gameObject);

            if (_lobby == null)
                return;

            _lobby.StatusChanged -= HandleStatus;
            _lobby.HostLobbyReady -= HandleEnteredLobby;
            _lobby.JoinTargetResolved -= HandleJoinTargetResolved;
            _lobby.LobbyLeft -= RefreshReturnToLobby;
        }

        private void HandleCreateRoomClicked() => CreateRoomAsync().Forget();

        private async UniTaskVoid CreateRoomAsync()
        {
            if (_lobby == null || _navigating)
                return;

            SetMenuInteractable(false);

            try
            {
                await _lobby.CreateLobbyAsync();
            }
            catch (OperationCanceledException)
            {
                // 대기 도중 씬이 바뀌었다. 정상 종료.
                return;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MainMenuController] 방 생성 중 예외: {e}", this);
                SetStatus($"방 생성 실패: {e.Message}");
            }
            finally
            {
                if (!_navigating)
                    SetMenuInteractable(true);
            }
        }

        private void HandleJoinRoomClicked()
        {
            _roomCodeInput.text = string.Empty;
            _joinPanel.SetActive(true);
            _roomCodeInput.ActivateInputField();
        }

        private void HandleJoinConfirmClicked() => JoinRoomAsync().Forget();

        private async UniTaskVoid JoinRoomAsync()
        {
            if (_lobby == null || _navigating)
                return;

            SetMenuInteractable(false);
            _joinConfirmButton.interactable = false;

            try
            {
                await _lobby.JoinLobbyByCodeAsync(_roomCodeInput.text);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MainMenuController] 방 참가 중 예외: {e}", this);
                SetStatus($"방 참가 실패: {e.Message}");
            }
            finally
            {
                if (!_navigating)
                {
                    SetMenuInteractable(true);
                    _joinConfirmButton.interactable = true;
                }
            }
        }

        private void HandleJoinCancelClicked()
        {
            _joinPanel.SetActive(false);
        }

        private void HandleRoomCodeChanged(string value)
        {
            // 방 코드는 대문자로만 다룬다. SetTextWithoutNotify 로 재귀 호출을 막는다.
            string upper = value.ToUpperInvariant();
            if (upper != value)
                _roomCodeInput.SetTextWithoutNotify(upper);
        }

        private void HandleSettingsClicked()
        {
            if (_settingsView == null)
                _settingsView = SettingsMenuView.Create(transform, closeOnEscape: true);

            _settingsView.Open();
        }

        /// <summary>
        /// 매치에서만 빠져나온 게스트는 Steam 로비 멤버로 남아 있다. 로비 씬으로 돌아가면
        /// LobbyController 가 호스트의 시작 신호를 보고 다시 접속한다
        /// → docs/project/pause-menu-system.md §4.4 (PM-14)
        /// </summary>
        private void HandleReturnToLobbyClicked()
        {
            if (_navigating || _lobby == null || !_lobby.IsInLobby)
                return;

            _navigating = true;
            _sceneFlow?.Load(SceneId.Lobby);
        }

        /// <summary>로비에 속해 있을 때만 복귀 버튼을 보인다.</summary>
        private void RefreshReturnToLobby()
        {
            if (_returnToLobbyButton == null)
                return;

            bool inLobby = _lobby != null && _lobby.IsInLobby;
            _returnToLobbyButton.gameObject.SetActive(inLobby);
        }

        private void HandleQuitClicked()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#else
            Application.Quit();
#endif
        }

        /// <summary>호스트로 로비를 만들었을 때. 로비 씬으로 이동한다.</summary>
        private void HandleEnteredLobby()
        {
            NavigateToLobby();
        }

        /// <summary>게스트로 로비에 들어갔을 때(코드 참가 또는 초대 수락). 로비 씬으로 이동한다.</summary>
        private void HandleJoinTargetResolved(ulong hostSteamId)
        {
            NavigateToLobby();
        }

        private void NavigateToLobby()
        {
            if (_navigating)
                return;

            _navigating = true;
            _sceneFlow?.Load(SceneId.Lobby);
        }

        private void SetMenuInteractable(bool interactable)
        {
            _createRoomButton.interactable = interactable;
            _joinRoomButton.interactable = interactable;
            _settingsButton.interactable = interactable;
            _quitButton.interactable = interactable;

            if (_returnToLobbyButton != null)
                _returnToLobbyButton.interactable = interactable;
        }

        private void HandleStatus(string message) => SetStatus(message);

        private void SetStatus(string message)
        {
            if (_statusText != null)
                _statusText.text = message;
        }
    }
}
