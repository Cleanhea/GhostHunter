using GhostHunter.Core.Audio;
using GhostHunter.Core.Voice;
using GhostHunter.Core.Networking;
using GhostHunter.Core.Player;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Settings;
using GhostHunter.Core.Steam;
using GhostHunter.Data.Audio;
using GhostHunter.Networking;
using GhostHunter.Systems.Audio;
using GhostHunter.Systems.Steam;
using GhostHunter.Systems.SceneFlow;
using GhostHunter.Systems.Settings;
using GhostHunter.Systems.Voice;
using GhostHunter.Systems.Shop;
using GhostHunter.Data;
using UnityEngine;

namespace GhostHunter.Systems.Installers
{
    /// <summary>
    /// 전역 스코프의 컴포지션 루트. Bootstrap 은 앱 종료까지 언로드되지 않으므로
    /// 여기서 등록한 서비스는 앱 수명 전체를 산다.
    /// </summary>
    [DefaultExecutionOrder(SceneInstaller.ExecutionOrder)]
    [DisallowMultipleComponent]
    public sealed class BootstrapInstaller : SceneInstaller
    {
        [SerializeField] private SceneFlowController _sceneFlow;
        [SerializeField] private SteamLobbyManager _steamLobby;
        [SerializeField] private ConnectionManager _connection;
        [SerializeField] private MicrophoneVoiceCapture _voiceCapture;
        [SerializeField] private VoiceChatSettings _lobbyVoiceSettings;
        [SerializeField] private GameAudioSettings _audioSettings;

        protected override void InstallBindings()
        {
            // 개인 설정은 다른 서비스가 만들어질 때 이미 있어야 한다 — 음성 서비스가 생성자에서 읽는다.
            var userSettings = new UserSettingsStore(new PlayerPrefsSettingsStorage());
            Bind<IUserSettings>(userSettings);

            Bind<ISceneFlow>(_sceneFlow);
            Bind<ISteamLobbyService>(_steamLobby);
            Bind<IConnectionService>(_connection);

            // 퀵슬롯 칸 배치는 스테이지 씬마다 새로 생기는 HUD 너머로 유지한다(quick-slot.md §5).
            Bind<IQuickSlotLayoutStore>(new QuickSlotLayoutStore());

            // 상점은 Steam 방·로컬 세션 모두에서 쓴다(stage-system.md §2.2). 세션과 같이 앱 수명 동안 산다.
            StageShopService shop = GetComponent<StageShopService>();
            if (shop == null)
                shop = gameObject.AddComponent<StageShopService>();
            shop.Initialize(_steamLobby, _sceneFlow);
            Bind<IStageShopService>(shop);
            if (_sceneFlow != null)
            {
                // 인게임 로비 ⇄ 스테이지 전환(ADR-0018). 세션과 같이 앱 수명 동안 산다.
                StageSessionFlow stageFlow = GetComponent<StageSessionFlow>();
                if (stageFlow == null)
                    stageFlow = gameObject.AddComponent<StageSessionFlow>();
                stageFlow.Initialize(_sceneFlow);
                Bind<IStageSessionFlow>(stageFlow);
            }
            if (_steamLobby != null && _connection != null && _sceneFlow != null)
            {
                StageRecoveryCoordinator recovery = GetComponent<StageRecoveryCoordinator>();
                if (recovery == null)
                    recovery = gameObject.AddComponent<StageRecoveryCoordinator>();
                recovery.Initialize(_steamLobby, _connection, _sceneFlow);
            }
            if (_audioSettings != null)
            {
                // 효과음·환경음용 3D 사운드. 오디오 소스 풀은 앱 수명 동안 산다.
                AudioService audio = GetComponent<AudioService>();
                if (audio == null)
                    audio = gameObject.AddComponent<AudioService>();
                audio.Initialize(_audioSettings, userSettings);
                Bind<IAudioService>(audio);
            }
            if (_voiceCapture != null)
            {
                // 마이크 장치·게인·게이트는 개인 설정을, 게이트 튜닝·Opus 비트레이트는 음성 설정 에셋을 따른다.
                _voiceCapture.Initialize(userSettings, _lobbyVoiceSettings);
                Bind<IVoiceCaptureService>(_voiceCapture);
            }
            if (_steamLobby != null && _voiceCapture != null && _sceneFlow != null)
            {
                LobbyVoiceService lobbyVoice = GetComponent<LobbyVoiceService>();
                if (lobbyVoice == null)
                    lobbyVoice = gameObject.AddComponent<LobbyVoiceService>();
                lobbyVoice.Initialize(_steamLobby, _voiceCapture, _sceneFlow, _connection,
                    _lobbyVoiceSettings, userSettings);
            }
        }
    }
}
