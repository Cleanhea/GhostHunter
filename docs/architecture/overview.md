# 아키텍처 개요

근접 음성은 Bootstrap의 `IVoiceCaptureService`와 Game의 `IVoiceChatService`,
Player의 `PlayerVoiceEmitter`/`VoiceReceiver`로 구성한다. Steam 캡처와 NGO 전송을 분리하며
Gameplay·테스트에 기존 Unity.Collections 참조를 추가했다 → [voice-chat.md](voice-chat.md).

청소 프로토타입은 `Gameplay/Cleaning`의 씬 얼룩 풀과 `PlayerCleaningController`로 구성한다.
`GameInstaller`가 `ICleaningService`를 등록하며 UI·디버그 HUD는 해당 계약을 사용한다.
어셈블리 참조 변경은 없다 → [cleaning-system.md](cleaning-system.md).

상점의 구매·수리 가능 여부와 상태 변경 계산은 `Core/Steam/StageShopRules`에 모은다(2026-11-02).
`Systems/Shop/StageShopService`와 `Systems/Steam/SteamLobbyManager`는 이 계산을 사용하고 각 세션의
참가자 검사·저장·전송·변경 알림을 담당한다. 기존 서비스 인터페이스와 asmdef 경계는 유지한다 → [steam.md](steam.md).

> 씬 구조(§4), 의존성 획득(§8), 스크립트 레이어(§2), asmdef 10개(§3)는 현재 프로젝트에 반영됐다.
> 남은 이관 상태는 [../project/roadmap.md §2](../project/roadmap.md)를 본다.

## 1. 폴더 구조 (Assets)

```
Assets/
├── Scenes/            Bootstrap, Title, Lobby(일반 로비), InGameLobby(세션 유지 — ADR-0018), Tutorial(첫 스테이지 — ADR-0021), Stage1(스테이지 — ADR-0019), Stage2(Stage1 다음 — ADR-0025),
│                      ProtoTypeGame(구 Game — 프로토타입 검증), Result
├── Scripts/           런타임 C# (§2)
├── Prefabs/           Player, Furniture_*, Ghost/Ghost_Prototype, UI_*
├── Mesh/              캐릭터 모델·애니메이션 FBX — MainCharacter(두더지), Idle, Walking
├── Animations/        AnimatorController — PlayerCharacter(대기↔걷기)
├── Settings/          URP RP Asset · Renderer, Gameplay SO, Scenes SO, PostProcessing Volume 프로필
├── Materials/         M_*
├── Shaders/           SH_*
├── Sprite/            UI 스프라이트 — Skill_icon/(두더지 스킬 아이콘 4종)
├── Tests/             EditMode / PlayMode 테스트 어셈블리
└── InputSystem_Actions.inputactions
```

저장소 루트의 `tools/`는 개발 스크립트(테스트 실행 요약 `run-tests.ps1` — [testing.md §5.2](../workflow/testing.md)),
`.claude/`는 Claude Code 프로젝트 설정·훅이다. 둘 다 `Assets/` 밖이라 Unity가 임포트하지 않는다.

**`Assets/_Project/` 래퍼를 쓰지 않는다** → [ADR-0007](decisions/ADR-0007-flat-assets-layout.md).
폴더는 **에셋 종류**로 1차 분류하고, 그 아래를 기능으로 2차 분류한다.
네이밍은 [../conventions/unity-assets.md](../conventions/unity-assets.md).

## 2. 스크립트 레이어

```
Assets/Scripts/
├── Core/          엔진 비의존에 가까운 기반 (서비스 로케이터, 서비스 인터페이스, 상수, 상태머신)
│   ├── Networking/ IConnectionService · TransportMode
│   ├── Player/     IPlayerSpawnRegistry
│   ├── Settings/   IUserSettings · 설정 범위 (개인 설정 계약 → settings-menu.md)
│   └── Steam/      ISteamLobbyService · 로비 DTO (Steamworks 타입을 노출하지 않는다)
├── Data/          ScriptableObject 정의 + SceneReference / SceneNameSO (런타임 로직 없음)
├── Gameplay/      실제 게임 로직
│   ├── Player/        이동·시점·스폰·두더지 스킬(탐지·굴착)
│   ├── Interaction/   가구 조준 외곽선·플레이어 밀치기·문·상호작용
│   ├── Furniture/     가구 오브젝트·물기 대상 상태(입 안·끌림)·서버 끌림 물리·내구도·아웃라인
│   ├── Ghost/         귀신 프로토타입 상태·탐지·추격·스폰 서비스
│   ├── Sanity/        개인 정신력·팀 평균·감소 누적·디버프 상태
│   ├── Lighting/      스테이지 집 천장등·해·환경광 (로컬 연출, HUD 조절)
│   ├── Lift/          리프트 — 서버 승강 발판·정지 포인트 규칙·버튼·설정 (lift-system.md)
│   ├── Loot/          입 운반 — 플레이어 입(F 물기·R 뱉기·끌기)·순수 규칙·설정 (theft-system.md, 2026-11-27)
│   ├── Theft/         도둑질 — 귀중품(씬 컴포넌트)·스테이지 귀중품 상태 서비스·상태 전파 RPC·반출 정산·설정 (theft-system.md)
│   └── Map/           방 슬롯·프리셋·랜덤 가구 설정/후보/서버 배치
├── Networking/    연결·세션 관리 (트랜스포트 구현은 모른다)
├── UI/            뷰·프리젠터. Gameplay를 참조하되 그 반대는 금지
├── Systems/       매니저·부트스트랩·씬 로딩 등 횡단 시스템
│   ├── SceneFlow/     SceneFlowController
│   ├── Installers/    BootstrapInstaller, GameInstaller, SceneInstaller 파생
│   ├── Settings/      UserSettingsStore (PlayerPrefs 저장·엔진 적용)
│   ├── Shop/          StageShopService (Steam 위임·Local 상태/전송, 계산은 Core의 StageShopRules)
│   ├── Voice/         MicrophoneVoiceCapture · Opus 블록 · 내 목소리 듣기 (ADR-0022)
│   └── Steam/         SteamLobbyManager. **Steamworks 참조는 여기에만 존재**
├── DebugTools/    개발 전용 HUD·스모크 테스트 (릴리스 빌드 대상 아님)
└── Editor/        에디터 전용 도구 — 빌드 가드·로컬 테스트 봇·Scene Ruler (별도 asmdef, 일회성 설치 도구는 두지 않는다 — ADR-0020)
```

> 폴더명이 `Debug`가 아니라 **`DebugTools`**인 이유: `GhostHunter.Debug` 네임스페이스는
> `UnityEngine.Debug`를 가려 그 안의 모든 `Debug.Log` 호출을 깨뜨린다.

**의존 방향 (MUST 지킬 것)**

```
UI ─────────┐
            ├──▶ Gameplay ──▶ Core
Systems ────┘           └──▶ Data
Networking ──▶ Gameplay, Data, Core
DebugTools ──▶ 전부 (개발 전용, 아무도 DebugTools를 참조하지 않는다)
```

- `Core`는 **UnityEngine 과 UniTask 외에는 아무것도 참조하지 않는다.**
  UniTask 예외의 근거는 §3.1.
- `Data`는 로직을 갖지 않는다. 값과 참조만 보유한다.
- **역방향 참조 금지.** 필요하면 이벤트/인터페이스로 역전시킨다.
- 순환 참조가 생기면 asmdef 컴파일이 실패한다 — 그게 정상 동작이며, 우회하지 말고 설계를 고친다.
- **`Steamworks` 네임스페이스는 `Systems/Steam`에만 등장한다.** `Gameplay`·`UI`·`Networking`이
  플레이어 이름·아바타 같은 Steam 정보를 필요로 하면 `Core/Steam`의 `ISteamLobbyService`로 받는다.

> **AlienGhost 규약과 다른 점 하나** — `Gameplay`가 `Unity.Netcode.Runtime`을 참조한다.
> 가구·문·그랩이 전부 `NetworkBehaviour`라 이걸 `Networking` 레이어로 빼면 게임 로직이 통째로 이동한다.
> **NGO는 프레임워크지 트랜스포트가 아니므로** 참조를 허용하고, 격리 대상은 트랜스포트 구현
> (`FacepunchTransport`)과 `Steamworks`로 한정한다.

## 3. 어셈블리 정의 (asmdef)

| asmdef | 경로 | 참조 |
| --- | --- | --- |
| `GhostHunter.Core` | `Scripts/Core` | UniTask (§3.1) |
| `GhostHunter.Data` | `Scripts/Data` | Core |
| `GhostHunter.Gameplay` | `Scripts/Gameplay` | Core, Data, Unity.Netcode.Runtime, Unity.InputSystem, UniTask |
| `GhostHunter.Networking` | `Scripts/Networking` | Core, Data, Gameplay, Unity.Netcode.Runtime, UniTask |
| `GhostHunter.UI` | `Scripts/UI` | Core, Data, Gameplay, Unity.Netcode.Runtime, **Unity.InputSystem**, UnityEngine.UI, Unity.RenderPipelines.Core.Runtime, **Unity.RenderPipelines.Universal.Runtime**(2026-11-12 — 도둑질 회복 테두리 렌더러 피처 `TheftRecoveryGlowFeature`), UniTask |
| `GhostHunter.Systems` | `Scripts/Systems` | Core, Data, Gameplay, Networking, Unity.Netcode.Runtime, UnityEngine.UI, FacepunchTransport, UniTask |
| `GhostHunter.DebugTools` | `Scripts/DebugTools` | Core, Gameplay, Unity.Netcode.Runtime, Unity.InputSystem |
| `GhostHunter.Editor` | `Scripts/Editor` | 런타임 7개 + 에디터/패키지 참조 (Editor 플랫폼 한정) |
| `GhostHunter.Tests.EditMode` | `Tests/EditMode` | 런타임 7개 + Test Framework + nunit + Concentus.dll (Editor 한정) |
| `GhostHunter.Tests.PlayMode` | `Tests/PlayMode` | Core, Data, Gameplay, Networking + Test Framework + nunit |

**규칙**
- asmdef를 추가/변경하면 MUST 이 표를 갱신한다.
- 새 참조를 추가하기 전에 §2 의존 방향을 위반하지 않는지 확인한다.
- `Auto Referenced`는 런타임 어셈블리에서 끄지 않는다(기본값 유지). **테스트 어셈블리는 끈다.**
- 테스트 어셈블리는 `defineConstraints: ["UNITY_INCLUDE_TESTS"]`로 플레이어 빌드에서 빠진다.
  **`GhostHunter.Tests.PlayMode`는 `GhostHunter.Systems`를 참조하지 않는다** — Systems 의
  플랫폼 제한(§3.2)을 물려받으면 다른 플랫폼에서 테스트가 통째로 사라진다.

### 3.1 `Core`가 UniTask를 참조하는 이유

`Core`는 "아무것도 참조하지 않는다"가 원칙이지만 **UniTask 하나만 예외로 둔다.**

`Core`에 있는 서비스 인터페이스 중 일부는 본질적으로 awaitable 이어야 한다.
`ISteamLobbyService.CreateLobbyAsync()` 는 소비자(UI)가 결과를 기다렸다가 실패를 표시해야 하고,
이것을 void + 이벤트로 바꾸면 호출부가 "요청했다"와 "끝났다"를 따로 배선하게 된다.

**UniTask는 도메인 의존이 아니라 언어 수준의 비동기 원시 타입이다.** BCL의 `Task`가 인터페이스
시그니처에 등장하는 것을 의존성이라 부르지 않는 것과 같은 이유로, 이 예외는 레이어 규칙을 무너뜨리지 않는다.

**다른 어떤 것도 `Core` 참조에 추가하지 않는다.** NGO·Steamworks·UI·Gameplay 타입이 `Core`에
등장하면 그것은 설계가 틀린 것이다.

> `ISceneFlow`는 반대로 **void + 이벤트**로 두었다. 씬 전환은 UI 버튼이 던지는 "요청"이고
> 완료를 기다릴 호출부가 없어서, awaitable 로 만들 이유가 없다.

### 3.2 플랫폼 제한은 `Systems`에만 건다

Facepunch 패키지는 **Editor / Windows32·64 / Linux64 / macOS**에만 매니지드 DLL을 제공한다.
목록에 없는 플랫폼을 타겟하면 그 DLL을 참조하는 어셈블리가 통째로 빠진다.

- **`GhostHunter.Systems`에만** `includePlatforms`(Editor + WindowsStandalone64 + macOSStandalone)를 건다.
- 나머지 런타임 어셈블리는 플랫폼 제한 없이 둔다.

단일 `GhostHunter.Runtime` 시절에는 게임플레이 코드 전체가 이 제한을 뒤집어썼다
(Mac 빌드에서 게임이 통째로 사라지는 증상). **레이어 분리의 실질적 이득 중 하나가 이것이다.**

`Networking/ConnectionManager`는 `NetworkTransport` 기반 타입과 `Core` 인터페이스만 사용한다.
Facepunch의 구체 API(`targetSteamId`) 설정은 `ISteamLobbyService.TrySetConnectionTarget`으로 위임하고,
구현체인 `Systems/Steam/SteamLobbyManager`만 `FacepunchTransport`를 안다.

## 4. 씬 구성

**멀티씬 아키텍처를 쓴다.** `Bootstrap`은 앱 실행 내내 로드된 채로 남고, 나머지 씬을 그 위에
additive로 얹었다 내린다 → [ADR-0004](decisions/ADR-0004-multi-scene-additive.md)

| 씬 | 역할 | 로드 방식 |
| --- | --- | --- |
| `Bootstrap` | 최초 진입. 전역 서비스 등록 후 Title로 전환 | **빌드 인덱스 0. 언로드하지 않는다** |
| `Title` | 타이틀/메뉴. 방 생성·방 코드 참가·설정·종료 | Additive (로컬) |
| `Lobby` | 방 코드 표시·멤버 목록·준비·시작 | Additive (로컬) |
| `InGameLobby` | 세션을 연 채 스테이지 사이에 머무는 방 — 상점·정산 이력·스테이지 출발([ADR-0018](decisions/ADR-0018-persistent-session-in-game-lobby.md)). 로우폴리 카지노 홀(20×14m, 캐셔 카운터 = 상점·출발 단말기, 슬롯·블랙잭·룰렛·경마는 `CasinoLobbyManager` 명명 메시지 서버 권위) — [stage-system.md §1.1.1](../project/stage-system.md) | Additive — `NetworkManager.SceneManager` |
| `Tutorial` | 첫 스테이지 원룸(202호)·청소/반출·귀신·튜토리얼 UI·앞마당 드릴카·정신력·종료 단말기. 정산 후 다음 출발은 Stage1([ADR-0021](decisions/ADR-0021-tutorial-first-stage.md)) | Additive — `NetworkManager.SceneManager` |
| `Stage1` | 스테이지. B안 집·드릴카(모델 프리팹 `Prefabs/Map/DrillCar` — 실내 안전 구역·실내 반출 구역(짐칸, 2026-12-11)·차 밖 왼쪽 아이템 선반)·같은 오른쪽 옆 가구 조립 영역. 귀신·청소·부활 의식 포함([ADR-0019](decisions/ADR-0019-stage1-scene-split.md)). ProtoTypeGame 에서 복사해 만들었다 | Additive — `NetworkManager.SceneManager` |
| `Stage2` | Stage1 정산 뒤 출발하는 원본 OBJ 맵. 드릴카 실내 4인 스폰·가구 잡기/반출·청소·기본 귀신·부활·상태 HUD. [구성/검증](../project/stage2.md), [ADR-0025](decisions/ADR-0025-stage2-progression.md) | Additive — `NetworkManager.SceneManager` |
| `ProtoTypeGame` | 프로토타입 검증 씬(구 `Game`). 비교용 집·테스트베드·귀신·청소까지 전부. 자동 검증 대상 | Additive — `NetworkManager.SceneManager` |
| `Result` | 결과 정산 | Additive |
| `DinoTest` | **개발 전용** 박치기 공룡 귀신 시험장(2026-11-09). 24×24m 평지에 정면 벽·25° 비스듬한 벽·의자·낮은 상자(0.25·0.22m)·식탁·소파·좁은 복도+닫힌 문, 바닥 글씨 A~D. 귀신은 `Ghost_Tutorial`(박치기 설정 `GhostDinoSettings` — Tutorial 과 같은 귀신, 쉬움이라 돌진 5m/s. Default 는 기본 귀신이라 쓰지 않는다, ADR-0024). 드릴카·청소·반출 없음. F1 접속 HUD "Host → 박치기 시험장 (Local)"로만 들어간다. Tutorial 을 복사해 시스템(설치기·정신력·UI·일시정지·조명)을 두고 지형을 바꿨다 | Additive — `NetworkManager.SceneManager` |

"스테이지인가"는 `SceneIdExtensions.IsStage()`(ProtoTypeGame·Stage1·Stage2·Tutorial·DinoTest) 한 곳에서 판정한다 — 정신력·사망·정산·호스트 이전·음성 그룹이
이 판정을 쓴다. 2026-09-28 이전 문서의 "Game 씬"은 지금의 ProtoTypeGame 이다.

**규칙**
- `Bootstrap`은 MUST 언로드하지 않는다. 영속 시스템은 `Bootstrap`에 두면 되고, **`DontDestroyOnLoad`를 쓰지 않는다.**
- 씬을 올릴 때 MUST `SceneManager.SetActiveScene()`으로 활성 씬을 새 씬으로 지정한다.
  누락하면 라이팅·스카이박스가 `Bootstrap` 기준이 되고 런타임 생성 오브젝트가 `Bootstrap`에 쌓인다.
- 일반 전환 순서는 **① 새 씬 additive 로드 → ② `SetActiveScene` → ③ 이전 씬 언로드**다.
  플레이어 서비스를 공유하는 인게임 로비 ⇄ 스테이지 전환은 등록 충돌을 피하려고 이전 씬을 먼저 내린다(ADR-0018).
- 전환 중 씬이 겹치는 구간에는 `SceneFlowController`가 이전 씬의 `EventSystem`·`AudioListener`를
  먼저 비활성화한다. 로드 시작 실패 시 다시 활성화한다.
- 씬 전환은 `SceneFlowController`가 조율하고 internal `SceneTransitionOperations`가 실행한다.
  **외부 호출자는 `SceneManager`를 직접 호출하지 않고 `ISceneFlow`를 경유한다.**
- 다른 레이어에서 씬 전환이 필요하면 MUST `Services.Get<ISceneFlow>()`(`Core`)로 받아 쓴다.
- 네트워크 세션 중 씬 전환은 MUST `NetworkManager.SceneManager.LoadScene`을 쓴다.
- `NetworkManager` GameObject는 NGO 제약상 다른 GameObject의 자식으로 둘 수 없으므로 씬 root에 둔다.
- 씬 단위 서비스는 그 씬의 `SceneInstaller` 파생 컴포넌트에서 `Bind`로 등록한다. 씬이 내려가면 자동 해제된다.
- 씬 이름을 코드에서 문자열로 쓰지 않는다 → [../conventions/unity-assets.md](../conventions/unity-assets.md)

### 4.1 Bootstrap 구성

```
Bootstrap                     (root 3개)
├── --- Systems ---
│   ├── SceneFlowController   씬 전환 단일 진입점 (SceneNameSO 참조, 첫 씬 = Title)
│   └── BootstrapInstaller    전역 서비스 등록 (ISceneFlow, ISteamLobbyService, IConnectionService)
├── NetworkRig                (씬 root — NetworkManager 는 중첩할 수 없다)
│   ├── Unity.Netcode.NetworkManager
│   ├── FacepunchTransport
│   ├── UnityTransport        개발 전용. 기본값은 항상 Steam → ADR-0011
│   ├── SteamLobbyManager
│   ├── ConnectionManager     autoStartFromLobbyEvents = false (메뉴 흐름이 직접 몬다)
│   ├── ConnectionHud         개발용 IMGUI HUD (F1)
│   └── PrototypeRuntimeSmoke -smoke-test 인자가 있을 때만 동작
└── --- UI ---                (로딩 화면 자리)
```

`NetworkRig`는 재사용 프리팹이 아니라 `Bootstrap` 씬이 직접 소유하는 root 오브젝트다.
`Bootstrap`이 언로드되지 않으므로 `DontDestroyOnLoad`나 씬별 생성 부트스트랩이 필요 없다.

- **카메라와 라이트를 두지 않는다.** 멀티씬에서 `Bootstrap`은 내려가지 않으므로 게임플레이 씬과
  `AudioListener`·카메라가 중복된다. 카메라는 각 게임플레이 씬이 갖는다.
- `NetworkManager.NetworkConfig.NetworkTransport`는 같은 GameObject의 트랜스포트를 참조한다.
- NGO Scene Management는 활성화하고 `Assets/DefaultNetworkPrefabs.asset`을 등록한다.

이전 구조(`NetworkRig.prefab` + 씬별 `NetworkBootstrap`)는 MIG-3에서 제거했다.

### 4.2 에디터에서 플레이하기

서비스는 `Bootstrap`에서 등록되므로, `Bootstrap` 없이 다른 씬만 단독 실행하면 `Services.Get`이 실패한다.
메뉴 **`GhostHunter/Play From Bootstrap`** 으로 두 방식을 전환한다(기본 켜짐).

| 메뉴 | 동작 | 쓰는 때 |
| --- | --- | --- |
| **켜짐** (기본) | 어느 씬을 열고 있든 플레이하면 빌드 목록 첫 씬(`Bootstrap`)에서 시작한다 | 실제 부팅 흐름 그대로 확인할 때 |
| **꺼짐** | 지금 열려 있는 씬 구성 그대로 플레이한다 | 특정 씬을 반복 수정하며 볼 때 |

- 메뉴를 **끄고** 작업할 때는 `Bootstrap`과 작업 중인 씬을 **함께 열어둔다.**
- 강제 시작 씬은 경로가 아니라 **빌드 목록의 첫 활성 씬**을 기준으로 잡는다.

## 5. 런타임 컴포넌트 맵

```
Player 프리팹 (NetworkObject, 플레이어당 1개 스폰)
├─ CharacterController
├─ PlayerInputReader        Input System → 입력 값 노출 (로컬 소유자만 활성)
├─ PlayerMotor              이동/중력/점프. Update (스윕 이동)
├─ PlayerLook               피치/요. 카메라는 로컬 소유자만 활성화
├─ PlayerInteractor         조준선 끝의 문을 찾아 E 입력을 넘김
├─ ClientNetworkTransform   소유자 권위 위치/회전 복제
├─ PlayerVisuals            원격 플레이어 몸통 표시, 로컬은 숨김
├─ PlayerNameTag            닉네임 복제. 소유자가 Steam 이름을 1회 요청 → 서버가 정리해 NetworkVariable 확정
├─ PlayerNameTagView        (UI 어셈블리) 원격 플레이어 머리 위 World Space 닉네임. 로컬은 숨김
├─ FurnitureTargeter        카메라 레이캐스트 → 현재 조준 대상 (로컬 전용)
├─ GrabController           투척 준비/2인 잡기 입력, Grab/Release RPC 송신
├─ DetectionSkillController 탐지 상태 머신. 로컬 소유자만 실행, NetworkVariable/RPC 없음
├─ DetectionTargetMarker    작업 시스템이 활성화한 대상 마커(이동 가구/얼룩 enum)
├─ MoleBurrowController     굴착 상태·이동 잠금·매몰 상태
└─ SanityNetworkState       서버 권위 개인 정신력·생존 복제

스테이지 씬 서비스 (ProtoTypeGame·Stage1·Tutorial)
├─ GameInstaller            Player·Sanity 스테이지 서비스 등록. Ghost·Cleaning 은 있으면 등록(Tutorial·Stage1 에 배선)
├─ PlayerSpawnRegistry      clientId별 시작 위치
├─ LocalPlayerContext       로컬 소유 플레이어의 Targeter/Grab/Interactor 참조
├─ GhostPrototypeSpawner    F1 HUD의 Host 전용 귀신 동적 스폰·제거·어택 강제·강제 진정·청소 진행도 스텁
├─ SanityTeamService        생존 플레이어 팀 평균·F1 정신력 연동 검증
└─ StageLightingController  (Tutorial·Stage1) 천장등·해·환경광을 StageLightingSettings 에 맞춤. IStageLightingDebug 로 HUD "조명" 섹션 제공, 네트워크 동기화 없음

Ghost_Prototype 프리팹 (서버 동적 스폰 NetworkObject)
├─ CharacterController      서버 전용 NavMesh 코너를 따라 배회·추격 이동·벽 충돌
├─ NetworkTransform         서버 권위 위치·Y 회전 복제
└─ GhostPrototypeController 활동·경고·어택·자연 진정, 시야·소리 탐지, 추격·10초 수색, 잡힘→사망
   └─ AI 실험 (F2 토글)     단서 기억·수색 점수·짧은 예측·가구 충돌 조사·현상 간격 완화 → project/ghost-ai-experiments.md

Furniture (씬 배치 NetworkObject, 프리팹 인스턴스)
├─ Rigidbody (서버만 non-kinematic)
├─ Collider
├─ NetworkTransform         서버 권위 복제
├─ FurnitureGrabTarget      홀더 슬롯(NetworkList) 관리, 잡기 가능 여부 판정
├─ FurnitureHoverMotor      서버 전용. 2인 운반 — 두 손잡이 추종(FurnitureCarrySession)·끼임 보조·운반 중 마찰/문짝 충돌 처리
├─ FurnitureLauncher        서버 전용. 발사 속도와 보정 각도 계산·적용
└─ FurnitureOutline         클라이언트 전용. 조준/홀드 상태에 따라 윤곽선 표시

RandomFurniture (B안, ProtoTypeGame·Stage1 씬에 저장)
├─ FurniturePool            씬 프리팹 인스턴스. NetworkObject를 가진 부모를 두지 않음
│  └─ RandomFurnitureItem   배치/대상 상태 복제, 미선택 가구 숨김·충돌/잡기 제한·탐지 마커 제어
├─ SpawnPoints              FurnitureSpawnPoint: 타입·크기·풀·방 지정
└─ Controller               NetworkObject + FurnitureSpawnController + FurnitureResetter
                            서버 전체 계획 검증→이동→완료 상태 복제. 클라이언트 재계산 없음

Door (씬 배치 NetworkObject)
├─ 키네마틱 Rigidbody (경첩)
└─ DoorInteractable         열림/닫힘 bool 하나만 복제. 서버 권위, 거리 검증

Lift (씬 배치 NetworkObject, 프리팹 Prefabs/Map/Lift — Tutorial·Stage1, 2026-11-06)
├─ 가구 파이프라인           Rigidbody(회전 고정)·NetworkTransform·FurnitureNetworkPhysics·GrabTarget·Launcher — 하부 본체를 좌클릭 1인으로 수평 밀기
├─ LiftController           서버 승강 발판 구동·막힘 판정. 높이·이동 중 여부만 복제. 발판(키네마틱 Rigidbody)은 실행 때 본체에서 떼어내 MovePosition 으로 구동
├─ LiftButton ×4            발판 위 2 + 본체 2(상승·하강). 우클릭 → PlayerInteractor → 서버 RPC
└─ LiftPlatform             발판 표지. PlayerMotor(PlatformCarry)가 발판 위 플레이어를 같이 옮긴다

UI (씬별, 로컬 전용)
├─ CrosshairUI              조준 대상 유무에 따른 상태 변화
├─ ChargeGaugeUI            투척 준비 게이지, 1인 준비/2인 잡기 표시
├─ SanityHudUI              Game 후면 World Space 모니터의 4인 개인 수치·팀 평균 퍼센트
├─ PauseMenuController      Game 씬 ESC 메뉴 — 계속하기/설정(stub)/타이틀로/종료, 끊김 모달
├─ MoleSkillHud             탐지·굴착 공통 우측 상단 원형 게이지 + 탐지 시전 파란빛 오버레이(로컬 읽기 전용 상태)
├─ TitleMenuController      방 생성 / 방 코드 참가 / 설정 / 종료 / 로비로 돌아가기
└─ LobbyScreenController    방 코드·멤버 목록·준비·시작
```

데이터 흐름(물기 → 뱉기 → 반출 정산)은 [theft-system.md](theft-system.md).

2026-11-02 입력·행동 리팩토링: `PlayerInputReader`는 internal 값 타입 `PlayerInputPolicy`로
잠금 우선순위·허용 입력을 결정한다. `GrabController`는 입력 우선순위와 가구 처리·기존 서버 RPC를 유지하고,
시체/플레이어 밀치기 로컬 상태를 일반 C# 클래스 `CorpseInteraction`·`PlayerShoveInteraction`에 맡긴다.
헬퍼는 컴포넌트로 추가하지 않으며 프리팹 배선·NetworkBehaviour 구성·어셈블리 경계는 그대로다.
입력 규칙은 [player-controller.md](player-controller.md), 시체는 [death-system.md](death-system.md)를 따른다.

같은 날 귀신 구조 정리에서는 일반 C# 클래스 `GhostPerception`·`GhostNavigation`으로 감지·이동을 분리했다.
`GhostPrototypeController`는 상태/행동 흐름·타깃 선정·포획·정신력·기존 RPC와 복구를 조율한다.
상태 기계·설정은 기존 `GhostStateMachine`·`GhostPrototypeSettings`를 사용한다. 새 NetworkBehaviour·
어셈블리·프리팹 배선은 없으며 [ghost-prototype.md §1](ghost-prototype.md#1-구성과-서버-권위)에 경계를 기록한다.

### 5.1 HUD 생성과 자원 수명 (2026-11-02)

`UI/HudUiFactory`는 HUD별 Canvas와 원·링·흰 픽셀·화살표 스프라이트를 만들고, 생성한
스프라이트·텍스처·Canvas를 `Dispose`에서 해제한다. 에셋에서 받은 아이콘은 소유하지 않는다.
`UI/RadialGaugeView`는 원형 배경·진행 링·아이콘·문구를 구성한다.

`MoleSkillHud`·`HeadlampChargeHud`·`LighterFuelHud`·`FurnitureDriverActionHud`·`QuickSlotWheelUi`가
같은 생성 경로를 사용한다. 각 HUD는 기존 상태 읽기·표시 조건·색·배치·채움 방향을 계속 담당한다.
스킬 링은 반시계 방향, 충전·연료·드라이버 링은 시계 방향이고, 드라이버 링 두께 계산도 기존 값을 유지한다.
기존 컴포넌트·직렬화 필드·GUID와 asmdef 경계는 변경하지 않았다.

검증 범위와 결과는 [testing.md](../workflow/testing.md)의 2026-11-02 기록을 본다.

### 5.2 씬 전환과 정산 이력 (2026-11-03)

`SceneFlowController`는 `ISceneFlow`의 단일 진입점으로 권한·전환 순서·현재 씬·이벤트·정산 보상을 조율한다.
`SceneTransitionOperations`는 로컬/NGO 로드·언로드, 완료/세션 종료 대기, 이벤트 구독 해제와 이전 씬 입력 잠금/복원을 맡는다.
NGO 로드와 언로드는 한 실행 루프를 사용하되 시작 거절·완료·세션 종료를 구분하고 기존 로컬 폴백을 유지한다.
`StageSessionFlow`는 Tutorial 진행 기억과 사망자 우선 디스폰·새 씬 재스폰을 계속 맡는다.

`StageSettlementHistory`는 방 이력·판별 중복 방지·현재 판 결과 범위·게시 대기열·1초 재시도 시점을 보관한다.
로비 권한 검사·서버 보상 지급·게시 호출은 Controller에 남긴다. 게시 성공 전에는 대기열에서 지우지 않으며,
게시 재시도는 보상을 다시 지급하지 않는다. 두 헬퍼는 일반 C# 클래스이고 새 컴포넌트·프리팹 배선은 없다.
기존 어셈블리 참조는 유지하고 Systems 내부 이력 검증에 기존 EditMode 어셈블리의 접근만 허용했다.

전환·정산·호스트 복구 계약은 기존 인터페이스/데이터 형식을 유지한다.
검증 결과와 기존 NGO 씬 핸들 문제(SF-FIX-1)는 [testing.md](../workflow/testing.md)의 6단계 기록을 따른다.

## 6. 레이어 / 태그

| 레이어 | 용도 |
| --- | --- |
| `Default` | 지형, 벽, 붙박이 |
| `Player` | 플레이어 캐릭터 콜라이더 |
| `Furniture` | 던질 수 있는 가구. **타겟팅 레이캐스트의 마스크** |
| `Ignore Raycast` | 조준을 막으면 안 되는 것 |

레이어 인덱스를 코드에 하드코딩하지 않는다. `Core/GameLayers.cs`에 `LayerMask.NameToLayer` 결과를 캐싱해 노출한다.

## 7. 설정 에셋 (ScriptableObject)

튜닝 수치는 전부 여기에 모은다. 코드 재컴파일 없이 플레이 중 조정하기 위해서다.

| 에셋 | 담는 값 |
| --- | --- |
| `PlayerMoveSettings` | 이동 속도, 가속, 점프 높이, 중력 배수, 마우스 감도 |
| `FurnitureThrowSettings` | 2인 운반 손잡이 거리·응답 시간·속도/가속 제한·기울기·마찰·끼임 보조, 휠 한 칸 각도, 차지 시간, 1인/2인 발사 속도, 최대 사거리 |
| `FurnitureDefinition` | 가구 종류별 질량, 무게 등급(1인/2인), 기본 프리팹 참조 |
| `FurnitureSpawnSettings` | 맵별 풀·Target Type/Count 범위·방 상한·시드·탐색 예산·B안 후보 설치값. 최초 임시 4종 16개 |
| `GhostPrototypeSettings` | 팀 평균 임계값(80/60/30), 상태 지속시간, §7.3 어택 확률표, 시야·소리·추격·수색 수치. **정신력 값 필드도 활동도 필드도 없다** |
| `SanitySystemSettings` | 시작 100%, 감소 시간·양, 디버프 임계값·속삭임 간격 |
| `DetectionSkillSettings` | 탐지 시전 임시 구간, 5초 표시, 10초 쿨타임, 시전 화면 파란빛 색·최대 불투명도, 가구/얼룩 색, 렌더링 모드, 사망 취소 정책 |
| `MoleSkillUiSettings` | 원형 게이지 크기·여백·간격, 배경/시전/쿨타임 색, 런타임 텍스처 해상도 |
| `PlayerNameTagSettings` | 머리 위 닉네임 높이(눈높이 기준)·최대 표시 거리·글자 높이/해상도·색·외곽선 |
| `StageLightingSettings` | 천장등 밝기·반경 배율·색온도·그림자·패널 발광, 해 밝기·그림자, 환경광 배율. HUD(Tab "조명")·튜닝 창(F2)에서 조절 |
| `LiftSettings` | 리프트 층 높이(Stage1 3m·Tutorial 3.57m 에셋 각각)·정지 포인트 수·최대 속력·가속·버튼 사용 거리·바퀴 마찰·막힘 여유. 어셈블리 경계 변경 없음 → [lift-system.md](lift-system.md) |
| `SceneNameSO` | 씬 참조 목록 (문자열 대신) |

경로: `Assets/Settings/Gameplay/`, `Assets/Settings/Scenes/`

## 8. 런타임 구조 원칙

- **매니저는 최소화.** 전역 서비스는 씬 로딩·네트워크·Steam·오디오·입력 정도로 제한한다.
- **데이터는 SO, 상태는 컴포넌트.** 밸런스 수치를 `MonoBehaviour` 필드에 하드코딩하지 않는다.
- **결합은 인터페이스로.** 서로 다른 레이어를 직접 참조해야 할 것 같으면 `Core` 인터페이스를 검토한다.
- **초기화 순서에 의존하지 않는다.** `Awake`에서 자기 자신, `Start`에서 타인을 참조한다.
  단 `Services.Get<T>()`는 예외다 → [../conventions/code-style.md §7.1](../conventions/code-style.md)

## 9. 렌더링

- URP 17.3. PC 프리셋(`Assets/Settings/PC_RPAsset.asset`)을 쓴다.
- 품질 설정 변경은 MUST 사용자 승인 후 진행한다.
- 포스트 프로세싱은 Volume Profile로 관리한다. 카메라에 직접 설정을 박지 않는다.

## 10. 미결 사항

| 항목 | 상태 |
| --- | --- |
| `Result` 씬 내용 | TBD — 승패 조건 확정 후 |
| 클라이언트 씬 동기화 모드(`Single`/`Additive`) | **미검증** — [networking.md §3.5](networking.md), [pause-menu.md §5.5](pause-menu.md) |
| 세이브/영속 데이터 방식 | TBD |
| 오디오 시스템 | 효과음·환경음 3D 사운드 기반은 구현됨(2026-10-29) → [audio-system.md](audio-system.md). 상황별 소리 내용(GDD §9)은 TBD |

---

관련: [networking.md](networking.md) · [steam.md](steam.md) · [decisions/](decisions/README.md)

최종 갱신: 2026-11-27 (입 운반 `Gameplay/Loot` 폴더 추가, 좌클릭 잡기·투척 스크립트 삭제 — 새 어셈블리 경계 없음). 이전: 2026-11-12 (도둑질 `Gameplay/Theft` 추가, `GhostHunter.UI` 에 URP 런타임 참조 추가 — 새 어셈블리 경계 없음). 이전: 2026-11-06 (리프트 `Gameplay/Lift`·프리팹·`LiftSettings` 추가 — 어셈블리 경계 변경 없음). 이전: 2026-09-28 (일회성 에디터 설치·생성 도구 삭제 — ADR-0020, 어셈블리 경계 변경 없음. 씬 구성: `Game` → `ProtoTypeGame` 이름 변경, 스테이지 씬 `Stage1` 추가, `SceneId.IsStage()` 판정 — ADR-0019.
어셈블리 경계 변경 없음. 이전: 2026-09-27 Player 프리팹에 머리 위 닉네임 `PlayerNameTag`·`PlayerNameTagView`와 설정 에셋 추가 —
어셈블리 경계 변경 없음 → [player-controller.md](player-controller.md) "머리 위 닉네임". 이전: 2026-09-12 B안 랜덤 가구
설정·후보·서버 배치 구조와 Game 씬 배선 반영. 풀 16개·후보 91개 저장, 기존 어셈블리 경계 유지.)
