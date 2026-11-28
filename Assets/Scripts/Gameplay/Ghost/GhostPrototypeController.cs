using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Sanity;
using GhostHunter.Gameplay.Recovery;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using GhostHunter.Gameplay.Loot;

namespace GhostHunter.Gameplay.Ghost
{
    /// <summary>
    /// 서버 권위 귀신 프로토타입. 서버는 <see cref="GhostStateMachine"/> 로 상태를 정하고, 어택 중에는
    /// 원뿔 시야·소리로 플레이어를 탐지해 추격·수색·공격(§8·§9)한다. 잡히면 기존 정신력 시스템의
    /// <see cref="SanityNetworkState.ServerMarkDead"/> 를 호출한다. 클라이언트는 복제된
    /// <see cref="GhostPhase"/> 로 본체·점광원·빨간 시야 표시만 재생한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class GhostPrototypeController : NetworkBehaviour
    {
        private const int MaxTrackedPlayers = 4;
        private const int RoamPickAttempts = 20;
        private const int SearchWanderPickAttempts = 6;
        private const float RoamScoreJitterSeconds = 4f;
        private const float LookAroundTurnDegrees = 150f;
        private const float DoorRayHeight = 1f;
        private const float DoorCollisionRefreshInterval = 0.2f;
        private const float ShakePulseInterval = 0.05f;
        private const float ShakeAngularFrequency = Mathf.PI * 2f * 9f; // 초당 9회 좌우 왕복
        // 바라봄 보고: 바뀔 때 즉시, 바라보는 동안은 이 주기로 다시 보낸다. 서버는 타임아웃 안에 못 받으면 놓은 것으로 친다.
        private const float GazeReportHeartbeat = 0.25f;
        private const float GazeReportTimeout = 0.8f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private enum Pursuit : byte
        {
            Roam = 0,
            Chase = 1,
            Search = 2,
        }

        [SerializeField] private GhostPrototypeSettings _settings;

        [Header("Visuals")]
        [SerializeField] private GameObject _body;
        [SerializeField] private Renderer[] _bodyRenderers;
        [SerializeField] private Light _stateLight;
        [SerializeField] private GameObject _visionConeRoot;
        [SerializeField] private MeshFilter _visionConeFilter;
        [SerializeField] private AudioClip _warningHeartbeatClip;

        [Header("Phenomena")]
        [SerializeField] private GhostPhenomenaPlayer _phenomenaPlayer;

        private readonly NetworkVariable<GhostPhase> _phase = new(
            GhostPhase.Active,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<bool> _highRisk = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // 디버그 전용. 상태 노출 정책(§3.3)과 무관하게 본체를 강제로 보이게 한다. F1 HUD 토글.
        private readonly NetworkVariable<bool> _debugForceVisible = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly SanityNetworkState[] _players = new SanityNetworkState[MaxTrackedPlayers];
        private readonly Dictionary<ulong, float> _bodyWitnessTimers = new();

        private readonly struct GazeReport
        {
            public readonly bool Gazing;
            public readonly float At;

            public GazeReport(bool gazing, float at)
            {
                Gazing = gazing;
                At = at;
            }
        }

        // 베이스 귀신 '뒤돌아보지마'(project/ghost-base.md). 서버: 플레이어별 바라봄 보고와 정지 상태 기계.
        // 클라이언트: 자기 화면에 귀신이 렌더링되는지 계산해 서버에 알린다.
        private readonly Dictionary<ulong, GazeReport> _gazeReports = new();
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private GhostGazeFreeze _gaze;
        private Camera _localCamera;
        private bool _gazeReported;
        private float _gazeReportRemaining;

        private GhostNavigation _navigation;
        private GhostPerception _perception;
        private CharacterController _controller;
        private GhostStateMachine _machine;
        private GhostPhenomenaDirector _phenomena;
        private ISanityTeamService _sanity;
        private SanityNetworkState _localViewer;
        private Mesh _generatedConeMesh;
        private AudioSource _warningAudio;
        private AudioClip _generatedHeartbeat;
        private MaterialPropertyBlock _bodyBlock;
        private bool _serverReady;

        private FurnitureGrabTarget[] _sceneFurniture;
        private DoorInteractable[] _sceneDoors;
        private Collider[][] _sceneDoorColliders;
        private bool[] _doorCollisionIgnored;
        private float _doorCollisionRefreshRemaining;
        private GhostPhenomenonKind _lastPhenomenon;

        private readonly struct ShakeTarget
        {
            public readonly Rigidbody Body;
            public readonly Vector3 Axis;

            public ShakeTarget(Rigidbody body, Vector3 axis)
            {
                Body = body;
                Axis = axis;
            }
        }

        private readonly List<ShakeTarget> _shakeTargets = new();
        private float _shakeSign;
        private float _shakeElapsed;
        private float _shakeRemaining;
        private float _shakePulseRemaining;

        private Vector3 _roamCenter;
        private bool _restrictRoamHeight;
        private Vector3 _roamExtents = new(6f, 1.5f, 5f);
        private Vector3 _roamDestination;
        private float _roamGiveUpAt;
        private GhostRoamMemory _roamMemory;
        private float _lookAroundRemaining;
        private float _lookYaw;

        private Pursuit _pursuit;
        private SanityNetworkState _target;
        private bool _targetWasVisible;
        private SanityNetworkState _witnessedHidingPlayer;
        private SanityNetworkState _witnessedBurrowPlayer;
        private Vector3 _lastKnownPosition;

        // 플레이어별 '침대 밑 은신' 성립 판정(§9.5, 사용자 확정 2026-09-03). 어택 중에만 돈다.
        private readonly Dictionary<ulong, BedHideEvaluator> _bedHide = new();

        // 플레이어별 '굴착 은신 무효' 판정(두더지 스킬 §5.2.1, 사용자 확정 2026-09-05).
        // 감지된 상태에서 매몰하면 땅속에서도 계속 감지된다. 어택 중에만 돈다.
        private readonly Dictionary<ulong, BurrowExposureTracker> _burrowExposure = new();
        private float _searchRemaining;
        private float _targetSelectionRemaining;
        private float _repathRemaining;
        private float _catchCooldownRemaining;

        private Vector3 _searchDestination;
        private bool _searchWandering;

        private readonly GhostTrackingMemory _trackingMemory = new();
        private GhostSearchMemory _searchMemory;
        private float _searchScanRemaining;
        private int _aiFeatureMask;
        private bool _hasPendingImpact;
        private Vector3 _pendingImpactPosition;
        private float _pendingImpactAt;
        private float _nextImpactAt;

        // 원문 0.4 §7 — 소리 조사 > 층 활동량 > 배회. 충돌 조사(위 _hasPendingImpact)와 별개 경로다.
        private readonly GhostNoiseMemory _noise = new();
        private readonly GhostActivityMap _activity = new();
        private readonly GhostFurnitureNoiseScanner _furnitureNoise = new();
        private float _noiseScanElapsed;
        private bool _noiseScanAttacking;
        private System.Action<Vector3, GhostNoiseLevel> _reportFurnitureNoise;
        private System.Func<FurnitureGrabTarget, bool> _isSmallProp;
        private float _tension;
        private SanityNetworkState _witnessedBedPlayer;

        private int _cleaningProgress;
        private StageRecoverySnapshot.GhostState _pendingRecoveryState;

        public GhostPhase Phase => _phase.Value;
        public float SecondsUntilNextRoll => _machine != null ? _machine.SecondsUntilNextRoll : 0f;
        public bool CleaningBoostActive => _machine != null && _machine.CleaningBoostActive;
        public int CleaningProgress => _cleaningProgress;
        private bool IsHighRiskAttack => _machine != null && _machine.IsHighRiskAttack;

        public StageRecoverySnapshot.GhostState CaptureStageState()
        {
            var snapshot = new StageRecoverySnapshot.GhostState
            {
                Exists = IsSpawned,
                Position = transform.position,
                Rotation = transform.rotation,
                PhenomenonCooldown = _phenomena != null ? _phenomena.SecondsUntilNext : 0f,
                LastPhenomenon = (int)_lastPhenomenon,
                PhenomenaPoolMask = _phenomena != null ? _phenomena.PoolMask : 0,
                CleaningProgress = _cleaningProgress,
                Pursuit = (int)_pursuit,
                TargetSteamId = SteamIdOf(_target),
                WitnessedHidingSteamId = SteamIdOf(_witnessedHidingPlayer),
                WitnessedBurrowSteamId = SteamIdOf(_witnessedBurrowPlayer),
                TargetWasVisible = _targetWasVisible,
                LastKnownPosition = _lastKnownPosition,
                RoamDestination = _roamDestination,
                RoamGiveUpRemaining = Mathf.Max(0f, _roamGiveUpAt - Time.time),
                SearchRemaining = _searchRemaining,
                TargetSelectionRemaining = _targetSelectionRemaining,
                RepathRemaining = _repathRemaining,
                PathRebuildRemaining = _navigation != null ? _navigation.RebuildRemaining : 0f,
                CatchCooldownRemaining = _catchCooldownRemaining,
            };
            var tracked = new List<StageRecoverySnapshot.GhostTrackedPlayerState>(4);
            for (int i = 0; i < _players.Length; i++)
            {
                SanityNetworkState player = _players[i];
                ulong steamId = SteamIdOf(player);
                if (steamId == 0)
                    continue;
                ulong clientId = player.OwnerClientId;
                _bedHide.TryGetValue(clientId, out BedHideEvaluator bed);
                _burrowExposure.TryGetValue(clientId, out BurrowExposureTracker burrow);
                _bodyWitnessTimers.TryGetValue(clientId, out float witness);
                tracked.Add(new StageRecoverySnapshot.GhostTrackedPlayerState
                {
                    SteamId = steamId,
                    BodyWitnessRemaining = witness,
                    BedConcealTimer = bed != null ? bed.ConcealTimer : 0f,
                    BedGranted = bed != null && bed.Granted,
                    WasBurrowed = burrow != null && burrow.WasBurrowed,
                    BurrowExposed = burrow != null && burrow.Exposed,
                });
            }
            snapshot.TrackedPlayers = tracked.ToArray();
            if (_machine != null)
            {
                GhostStateMachine.Snapshot machine = _machine.CaptureSnapshot();
                snapshot.Phase = (int)machine.Phase;
                snapshot.PhaseElapsed = machine.PhaseElapsed;
                snapshot.NextRoll = machine.SecondsUntilNextRoll;
                snapshot.CleaningThresholdReached = machine.CleaningThresholdReached;
                snapshot.HighRiskAttack = machine.HighRiskAttack;
                snapshot.AttackStartedBelowRecoveryThreshold =
                    machine.AttackStartedBelowRecoveryThreshold;
                snapshot.LastTeamSanity = machine.LastTeamSanity;
                snapshot.CleaningAttackPending = machine.CleaningAttackPending;
                snapshot.CleaningAttackFired = machine.CleaningAttackFired;
            }
            return snapshot;
        }

        public void ServerRestoreStageState(StageRecoverySnapshot.GhostState snapshot)
        {
            if (!IsServer || !IsSpawned || _machine == null)
                return;
            _machine.RestoreSnapshot(new GhostStateMachine.Snapshot((GhostPhase)snapshot.Phase,
                snapshot.PhaseElapsed, snapshot.NextRoll, snapshot.CleaningThresholdReached,
                snapshot.HighRiskAttack, snapshot.AttackStartedBelowRecoveryThreshold,
                snapshot.LastTeamSanity, snapshot.CleaningAttackPending, snapshot.CleaningAttackFired));
            if (_phenomena != null)
                _phenomena.RestorePool(snapshot.PhenomenaPoolMask);
            _phenomena?.RestoreStageState(snapshot.PhenomenonCooldown,
                (GhostPhenomenonKind)snapshot.LastPhenomenon);
            _lastPhenomenon = (GhostPhenomenonKind)snapshot.LastPhenomenon;
            _cleaningProgress = snapshot.CleaningProgress;
            _pendingRecoveryState = snapshot;
            _phase.Value = _machine.Phase;
            _highRisk.Value = _machine.IsHighRiskAttack;
            _controller.enabled = false;
            transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
            _controller.enabled = true;
            _roamDestination = snapshot.RoamDestination;
            _roamGiveUpAt = Time.time + Mathf.Max(0f, snapshot.RoamGiveUpRemaining);
            _lastKnownPosition = snapshot.LastKnownPosition;
            _target = null;
            _witnessedHidingPlayer = null;
            _witnessedBurrowPlayer = null;
            _pursuit = snapshot.Pursuit is >= 0 and <= 2
                ? (Pursuit)snapshot.Pursuit : Pursuit.Roam;
            _targetWasVisible = snapshot.TargetWasVisible;
            _searchRemaining = snapshot.SearchRemaining;
            _targetSelectionRemaining = snapshot.TargetSelectionRemaining;
            _repathRemaining = snapshot.RepathRemaining;
            _navigation.RebuildRemaining = snapshot.PathRebuildRemaining;
            _catchCooldownRemaining = snapshot.CatchCooldownRemaining;
            _navigation.InvalidatePath();
            _trackingMemory.Clear();
            _hasPendingImpact = false;
            ClearNoiseSense();
            _activity.Clear();
            _searchWandering = false;
            _searchScanRemaining = 0f;
            _witnessedBedPlayer = null;
            if (_searchMemory != null)
                _searchMemory.Clear();
            _bedHide.Clear();
            _burrowExposure.Clear();
            _bodyWitnessTimers.Clear();
            ResetGaze();
            _serverReady = true;
        }

        public void ServerRebindRecoveredPlayers()
        {
            if (!IsServer || !IsSpawned || _pendingRecoveryState.TrackedPlayers == null)
                return;
            if (_target == null)
                _target = FindPlayerBySteamId(_pendingRecoveryState.TargetSteamId);
            if (_settings.EvidenceTrackingEnabled && _pursuit == Pursuit.Search
                && _target != null && _target.IsProne && BedHideZone.Contains(_target.transform.position))
                _witnessedBedPlayer = _target;
            if (_witnessedHidingPlayer == null)
                _witnessedHidingPlayer = FindPlayerBySteamId(
                    _pendingRecoveryState.WitnessedHidingSteamId);
            if (_witnessedBurrowPlayer == null)
                _witnessedBurrowPlayer = FindPlayerBySteamId(
                    _pendingRecoveryState.WitnessedBurrowSteamId);
            foreach (StageRecoverySnapshot.GhostTrackedPlayerState state
                in _pendingRecoveryState.TrackedPlayers)
            {
                SanityNetworkState player = FindPlayerBySteamId(state.SteamId);
                if (player == null)
                    continue;
                ulong id = player.OwnerClientId;
                if (!_bedHide.ContainsKey(id))
                {
                    var bed = new BedHideEvaluator();
                    bed.Restore(state.BedConcealTimer, state.BedGranted);
                    _bedHide[id] = bed;
                }
                if (!_burrowExposure.ContainsKey(id))
                {
                    var burrow = new BurrowExposureTracker();
                    burrow.Restore(state.WasBurrowed, state.BurrowExposed);
                    _burrowExposure[id] = burrow;
                }
                if (state.BodyWitnessRemaining > 0f && !_bodyWitnessTimers.ContainsKey(id))
                    _bodyWitnessTimers[id] = state.BodyWitnessRemaining;
            }
        }

        private static ulong SteamIdOf(SanityNetworkState player)
            => player != null ? player.GetComponent<Player.PlayerNameTag>()?.SteamId ?? 0 : 0;

        private static SanityNetworkState FindPlayerBySteamId(ulong steamId)
        {
            if (steamId == 0)
                return null;
            foreach (Player.PlayerNameTag tag in FindObjectsByType<Player.PlayerNameTag>(
                FindObjectsSortMode.None))
                if (tag.IsSpawned && tag.SteamId == steamId)
                    return tag.GetComponent<SanityNetworkState>();
            return null;
        }

        public GhostPhenomenonKind LastPhenomenon => _lastPhenomenon;
        public float SecondsUntilNextPhenomenon => _phenomena != null ? _phenomena.SecondsUntilNext : 0f;
        public bool DebugForceVisible => _debugForceVisible.Value;

        /// <summary>이 귀신(또는 프리팹)의 설정 — 종류는 설정 타입이 정한다(ADR-0024). 스포너가 종류 목록에서 인커를 찾는 데 쓴다.</summary>
        public GhostPrototypeSettings Settings => _settings;

        /// <summary>이 귀신이 기존 공통 초자연현상을 쓰는가(<see cref="GhostPrototypeSettings.UsesClassicPhenomena"/>).</summary>
        public bool HasClassicPhenomena => _settings != null && _settings.UsesClassicPhenomena;

        public string PhenomenonSummary => !HasClassicPhenomena
            ? "없음 (이 귀신은 공통 현상 없음)"
            : _serverReady && _phase.Value is GhostPhase.Idle or GhostPhase.Active
                ? $"{(_lastPhenomenon == GhostPhenomenonKind.None ? "-" : _lastPhenomenon.ToString())}" +
                  $"  (다음 {SecondsUntilNextPhenomenon:0.0}s)"
                : "-";

        public string PursuitSummary => _serverReady && _phase.Value == GhostPhase.Attack
            ? _pursuit.ToString().ToUpperInvariant()
            : "-";

        private void EnsureRuntimeHelpers()
        {
            _navigation ??= new GhostNavigation(_controller, _settings, PathCrossesClosedDoor, this);
            _perception ??= new GhostPerception(transform, _settings, CanChasePlayer);
        }

        private void Awake()
        {
            // 인커 글씨 목록(NetworkList)은 설정과 무관하게 스폰 전에 있어야 한다.
            InkerAwake();
            _controller = GetComponent<CharacterController>();
            _warningAudio = GetComponent<AudioSource>();
            if (_warningAudio == null)
                _warningAudio = gameObject.AddComponent<AudioSource>();
            _warningAudio.spatialBlend = 0f;
            _warningAudio.playOnAwake = false;
            _warningAudio.loop = true;
            _warningAudio.volume = 0.5f;
            _generatedHeartbeat = _warningHeartbeatClip == null ? CreateHeartbeatClip() : null;
            _warningAudio.clip = _warningHeartbeatClip != null ? _warningHeartbeatClip : _generatedHeartbeat;
            IgnoreLevelActorCollisions();

            if (_settings == null)
            {
                Debug.LogError($"{nameof(GhostPrototypeController)}: 설정 에셋이 없습니다.", this);
                enabled = false;
            }
        }

        /// <summary>
        /// 귀신 몸은 플레이어 콜라이더를 밀거나 막지 않는다(포획은 거리 판정). 가구(시체 포함)와는
        /// <see cref="GhostPrototypeSettings.CollideWithFurniture"/> 가 켜져 있으면(기본) 물리 충돌한다 —
        /// 가구가 귀신을 통과하지 않고, 귀신도 가구를 뚫고 걷지 못한다. 가구는 경로에도 장애물로 반영한다
        /// (<see cref="FurnitureNavObstacle"/>). 벽·바닥(Default)과는 항상 충돌한다.
        /// 레이어 간 무시라 전역 설정이고 idempotent 하다.
        /// </summary>
        private void IgnoreLevelActorCollisions()
        {
            int ghost = GameLayers.GhostPrototype;
            if (ghost < 0)
                return;

            if (GameLayers.Player >= 0)
                Physics.IgnoreLayerCollision(ghost, GameLayers.Player, true);
            if (GameLayers.Furniture >= 0)
                Physics.IgnoreLayerCollision(ghost, GameLayers.Furniture, !CollidesWithFurniture);
        }

        private bool CollidesWithFurniture => _settings == null || _settings.CollideWithFurniture;

        /// <summary>
        /// 흔들기 대상 가구와 귀신 캡슐의 충돌을 흔드는 동안만 끈다 — 귀신 바로 옆에서 떨리는 가구가 캡슐에 걸려
        /// 이상하게 튀지 않게 한다. 흔들기가 끝나면(<see cref="ClearShake"/>) 되돌린다.
        /// </summary>
        private void SetShakeCollisionIgnored(Rigidbody body, bool ignore)
        {
            if (body == null || _controller == null || !CollidesWithFurniture)
                return;

            foreach (Collider collider in body.GetComponentsInChildren<Collider>())
            {
                if (collider != null && !collider.isTrigger && collider.enabled
                    && collider.gameObject.activeInHierarchy)
                {
                    Physics.IgnoreCollision(_controller, collider, ignore);
                }
            }
        }

        public override void OnNetworkSpawn()
        {
            if (_settings == null)
                return;

            EnsureRuntimeHelpers();
            RebuildVisionCone();
            IgnoreLevelActorCollisions();

            _phase.OnValueChanged += HandlePhaseChanged;
            _highRisk.OnValueChanged += HandleHighRiskChanged;
            _debugForceVisible.OnValueChanged += HandleDebugVisibleChanged;
            DinoSpawn();
            InkerSpawn();
            TryBindLocalViewer();
            ApplyPhaseVisual(_phase.Value);
            _gazeReported = false;
            _gazeReportRemaining = 0f;

            if (!IsServer)
                return;

            if (!Services.TryGet(out _sanity))
            {
                Debug.LogError(
                    $"{nameof(GhostPrototypeController)}: ISanityTeamService 를 찾지 못했습니다. " +
                    "Game 씬에서 스폰됐는지 확인하세요.",
                    this);
                enabled = false;
                return;
            }

            _machine = new GhostStateMachine(_settings);
            // 공통 초자연현상은 그 현상을 가진 귀신 종류(지금은 박치기 [임시])에만 만든다 — 사용자 결정 2026-11-15.
            _phenomena = _settings.UsesClassicPhenomena ? new GhostPhenomenaDirector(_settings) : null;
            _roamMemory = new GhostRoamMemory(_settings.RoamCellSize, _settings.RoamMemorySeconds);
            _roamCenter = transform.position;
            _roamDestination = transform.position;
            _phase.Value = GhostPhase.Active;
            _searchMemory = new GhostSearchMemory(_settings.RoamCellSize, _settings.SearchDuration);
            _aiFeatureMask = _settings.AiFeatureMask;
            _trackingMemory.Clear();
            _gaze = _settings.GazeFreezeEnabled
                ? new GhostGazeFreeze(_settings.GazeFreezeMaxSeconds, _settings.GazeImmunitySeconds,
                    _settings.GazeSpeedBoostSeconds, _settings.GazeSpeedMultiplier)
                : null;
            _gazeReports.Clear();
            FurnitureNetworkPhysics.ServerImpactReported += HandleServerImpact;
            _serverReady = true;
        }

        public override void OnNetworkDespawn()
        {
            FurnitureNetworkPhysics.ServerImpactReported -= HandleServerImpact;
            _trackingMemory.Clear();
            _searchMemory = null;
            _hasPendingImpact = false;
            ClearNoiseSense();
            _activity.Clear();
            _witnessedBedPlayer = null;
            _tension = 0f;
            _phase.OnValueChanged -= HandlePhaseChanged;
            _highRisk.OnValueChanged -= HandleHighRiskChanged;
            _debugForceVisible.OnValueChanged -= HandleDebugVisibleChanged;
            DinoDespawn();
            InkerDespawn();
            if (_localViewer != null)
            {
                _localViewer.AliveStateChanged -= HandleLocalViewerAliveChanged;
                _localViewer.SanityChanged -= HandleLocalViewerSanityChanged;
            }
            _localViewer = null;
            _localCamera = null;
            _gaze = null;
            _gazeReports.Clear();
            _sanity = null;
            _machine = null;
            _phenomena = null;
            _sceneFurniture = null;
            _sceneDoors = null;
            _sceneDoorColliders = null;
            _doorCollisionIgnored = null;
            _roamMemory = null;
            _shakeTargets.Clear();
            _shakeRemaining = 0f;
            _target = null;
            _serverReady = false;
            _perception?.Clear();
            _bodyWitnessTimers.Clear();
            _bedHide.Clear();
            _burrowExposure.Clear();
            _navigation?.Dispose();
            ApplyEnvironmentLights(GhostPhase.Active);
            if (_warningAudio != null)
                _warningAudio.Stop();

            if (_generatedConeMesh != null)
            {
                Destroy(_generatedConeMesh);
                _generatedConeMesh = null;
            }
            if (_generatedHeartbeat != null)
            {
                Destroy(_generatedHeartbeat);
                _generatedHeartbeat = null;
            }
        }

        public override void OnDestroy()
        {
            FurnitureNetworkPhysics.ServerImpactReported -= HandleServerImpact;
            // NavMesh 데이터는 씬과 무관하게 전역에 남으므로 despawn 없이 파괴되는 경우도 치운다.
            _navigation?.Dispose();
            // 인커 글씨·인형은 씬 루트에 만든 연출 오브젝트라 귀신과 함께 치운다.
            InkerUnbindService();
            InkerDestroyViews();
            base.OnDestroy();
        }

        private void Update()
        {
            if (IsSpawned && _localViewer == null)
                TryBindLocalViewer();

            if (IsSpawned && _phase.Value == GhostPhase.Warning)
            {
                PulseWarningLight();
                ApplyEnvironmentLights(GhostPhase.Warning);
            }
            else if (IsSpawned && _phase.Value == GhostPhase.Attack)
            {
                ApplyEnvironmentLights(GhostPhase.Attack);
            }

            TickDinoVisual();
            TickInkerVisual();

            TickLocalGazeReport();

            if (!IsServer || !_serverReady || StageRecoveryGate.Restoring)
                return;

            ServerTick(Time.deltaTime);
        }

        /// <summary>
        /// 이 피어의 로컬 플레이어 화면에 귀신 본체가 렌더링되면 서버에 알린다('바라봄' = 화면 안 렌더링,
        /// ghost-base.md BG-1). 어택 중에만 계산하고, 바뀔 때 즉시·바라보는 동안 주기적으로 보낸다.
        /// </summary>
        private void TickLocalGazeReport()
        {
            if (!IsSpawned || _settings == null || !_settings.GazeFreezeEnabled)
                return;

            bool gazing = _phase.Value == GhostPhase.Attack && IsGhostOnLocalScreen();
            _gazeReportRemaining -= Time.deltaTime;
            if (gazing == _gazeReported && (!gazing || _gazeReportRemaining > 0f))
                return;

            _gazeReported = gazing;
            _gazeReportRemaining = GazeReportHeartbeat;
            ReportGazeRpc(gazing);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void ReportGazeRpc(bool gazing, RpcParams rpcParams = default)
        {
            if (!_serverReady)
                return;
            _gazeReports[rpcParams.Receive.SenderClientId] = new GazeReport(gazing, Time.time);
        }

        /// <summary>
        /// 켜져 있는 본체 렌더러 중 하나라도 로컬 카메라 절두체 안에 있고, 카메라에서 벽·가구에 가려지지
        /// 않는 표본점(중앙·위·아래)이 있으면 참이다.
        /// </summary>
        private bool IsGhostOnLocalScreen()
        {
            if (_localViewer == null || !_localViewer.HasSanity || _bodyRenderers == null)
                return false;

            if (_localCamera == null)
            {
                Player.PlayerLook look = _localViewer.GetComponentInChildren<Player.PlayerLook>();
                _localCamera = look != null ? look.PlayerCamera : null;
            }
            if (_localCamera == null || !_localCamera.enabled)
                return false;

            GeometryUtility.CalculateFrustumPlanes(_localCamera, _frustumPlanes);
            Vector3 origin = _localCamera.transform.position;
            int mask = GameLayers.NonGhostPrototypeRaycastMask;
            if (GameLayers.Player >= 0)
                mask &= ~(1 << GameLayers.Player);

            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                Renderer bodyRenderer = _bodyRenderers[i];
                if (bodyRenderer == null || !bodyRenderer.enabled
                    || !bodyRenderer.gameObject.activeInHierarchy)
                    continue;

                Bounds bounds = bodyRenderer.bounds;
                if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds))
                    continue;

                float half = bounds.extents.y * 0.7f;
                for (int s = -1; s <= 1; s++)
                {
                    Vector3 point = bounds.center + Vector3.up * (half * s);
                    if (IsPointInFrustum(point)
                        && !Physics.Linecast(origin, point, mask, QueryTriggerInteraction.Ignore))
                        return true;
                }
            }

            return false;
        }

        private bool IsPointInFrustum(Vector3 point)
        {
            for (int i = 0; i < _frustumPlanes.Length; i++)
            {
                if (_frustumPlanes[i].GetDistanceToPoint(point) < 0f)
                    return false;
            }
            return true;
        }

        private bool IsPlayerGazing(SanityNetworkState player)
        {
            return player != null && player.HasSanity
                && _gazeReports.TryGetValue(player.OwnerClientId, out GazeReport report)
                && report.Gazing && Time.time - report.At <= GazeReportTimeout;
        }

        private bool IsAnyoneGazing(int playerCount)
        {
            for (int i = 0; i < playerCount; i++)
            {
                if (IsPlayerGazing(_players[i]))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 포획 가능한 거리인가. 기믹이 꺼져 있으면 기존 <c>CatchRadius</c>. 켜져 있으면 ghost-base.md §3.4 —
        /// 상한 밖 불가, 근접 이하는 시선 무관(정지도 푼다), 그 사이는 정지 중이 아니고 그 플레이어가 안 볼 때만.
        /// </summary>
        private bool CanCatchAt(SanityNetworkState player, float horizontalDistance)
        {
            if (_gaze == null)
                return horizontalDistance <= _settings.CatchRadius;
            if (horizontalDistance > _settings.GazeCatchFarRadius)
                return false;
            if (horizontalDistance <= _settings.GazeCatchNearRadius)
            {
                _gaze.ForceRelease();
                return true;
            }
            return !_gaze.IsFrozen && !IsPlayerGazing(player);
        }

        private void ResetGaze()
        {
            _gaze?.Reset();
            _gazeReports.Clear();
        }

        /// <summary>
        /// 스폰 직후 스포너가 부른다. 집 X/Z 경계를 정하고 집 루트의 충돌체로 귀신 전용 NavMesh 를 굽는다.
        /// 배회 목적지는 이 NavMesh 에서 뽑으므로 계단으로 이어진 모든 층이 대상이다(MAP-11).
        /// </summary>
        public void ServerConfigureRoam(Vector3 center, Vector3 size, Transform navigationRoot,
            bool restrictRoamHeight = false)
        {
            if (!IsServer)
                return;

            _roamCenter = center;
            _restrictRoamHeight = restrictRoamHeight;
            _roamExtents = new Vector3(
                Mathf.Max(0.5f, size.x * 0.5f),
                Mathf.Max(0.5f, size.y * 0.5f),
                Mathf.Max(0.5f, size.z * 0.5f));
            _roamGiveUpAt = 0f;
            ClampToHouseBounds();
            _navigation.EnsureNavMesh(navigationRoot, _roamCenter, _roamExtents, _restrictRoamHeight);
        }

        public void ServerSetCleaningProgress(int percent)
        {
            if (IsServer)
                _cleaningProgress = Mathf.Clamp(percent, 0, 100);
        }

        public bool ServerForceSpecialAttack()
        {
            return IsServer && _machine != null && _machine.ForceSpecialAttack();
        }

        public bool ServerForceSuppression()
        {
            return IsServer && _machine != null && _machine.ForceSuppression();
        }

        /// <summary>디버그 — 상태와 무관하게 본체 렌더를 강제로 켠다/끈다(§3.3 정책은 그대로).</summary>
        public void ServerSetDebugForceVisible(bool value)
        {
            if (IsServer && IsSpawned)
                _debugForceVisible.Value = value;
        }

        private void ServerTick(float deltaTime)
        {
            ClampToHouseBounds();
            RefreshAiFeatures();
            _roamMemory.MarkVisited(transform.position, Time.time);
            RefreshDoorCollisions(deltaTime);

            int playerCount = _sanity.CopyPlayerStates(_players);
            _perception.UpdateSpeeds(_players, playerCount, deltaTime);

            bool hasLiving = _sanity.TryGetTeamAverage(out _, out int teamSanity, out int living)
                && living > 0;
            if (!hasLiving)
                teamSanity = 100;

            // 쉬움 난이도: 어택 중 누가 죽었으면 이번 틱에 어택을 끝낸다(원문 0.3).
            if (_phase.Value == GhostPhase.Attack)
                ServerTickDifficultyRules(living);
            // 박치기 공룡: 돌진 준비·돌진 중이면 어택 시간이 끝나도 돌진을 마칠 때까지 어택을 끝내지 않는다.
            _machine.HoldAttackEnd = DinoHoldsAttackEnd;
            GhostPhase previous = _phase.Value;
            GhostPhase current = _machine.Tick(deltaTime, teamSanity, hasLiving, _cleaningProgress);
            if (_highRisk.Value != _machine.IsHighRiskAttack)
                _highRisk.Value = _machine.IsHighRiskAttack;
            ServerTickBodyWitness(deltaTime, playerCount, current);
            if (current != previous)
            {
                _phase.Value = current;
                DinoReset();
                if (current == GhostPhase.Attack)
                    ServerBeginAttackRules(playerCount, living);
                if (current != GhostPhase.Attack)
                {
                    _noise.Clear();
                    ResetPursuit();
                    _bedHide.Clear();
                    _burrowExposure.Clear();
                    ResetGaze();
                }
            }

            if (_catchCooldownRemaining > 0f)
                _catchCooldownRemaining = Mathf.Max(0f, _catchCooldownRemaining - deltaTime);

            ServerTickNoiseSense(deltaTime, playerCount, current);

            if (current == GhostPhase.Attack)
                ServerTickAttack(deltaTime, playerCount);
            else
                ServerTickRoam(deltaTime, _settings.RoamSpeed, attacking: false);

            UpdateTension(deltaTime, current, playerCount);
            ServerTickPhenomena(deltaTime, current, teamSanity);
            ServerTickShake(deltaTime);
            // 인커: 명령 글씨 현상·발견·위반(설정이 GhostInkerSettings 일 때만, project/ghost-inker.md).
            ServerTickInker(deltaTime, current, playerCount);
        }

        private void RefreshAiFeatures()
        {
            int mask = _settings.AiFeatureMask;
            if (_aiFeatureMask == mask)
                return;
            _aiFeatureMask = mask;
            _targetSelectionRemaining = 0f;
            _navigation.RebuildRemaining = 0f;
            _searchScanRemaining = 0f;
            _searchWandering = false;
            _hasPendingImpact = false;
            ClearNoiseSense();
            _activity.Clear();
            _trackingMemory.Clear();
            _searchMemory.Clear();
            if (!_settings.EvidenceTrackingEnabled)
                _witnessedBedPlayer = null;
        }

        private void HandleServerImpact(Vector3 position, float speed)
        {
            if (!IsServer || !_serverReady || !IsSpawned || StageRecoveryGate.Restoring
                || !_settings.ImpactInvestigationEnabled || _phase.Value != GhostPhase.Attack
                || _pursuit == Pursuit.Chase || _witnessedHidingPlayer != null
                || _witnessedBurrowPlayer != null || _witnessedBedPlayer != null
                || speed < _settings.ImpactMinimumSpeed || Time.time < _nextImpactAt
                || !IsInsideHouseBounds(position) || DrillCarSafeZone.Contains(position))
                return;

            if (!CanHearNoiseAt(position, _settings.ImpactHearingRadius))
                return;

            _hasPendingImpact = true;
            _pendingImpactPosition = position;
            _pendingImpactAt = Time.time;
            _nextImpactAt = Time.time + _settings.ImpactInvestigateCooldown;
        }

        /// <summary>
        /// 소리가 귀신에게 들리는가 — 직선거리와 NavMesh 경로 길이가 모두 반경 안이어야 하고,
        /// 벽·문에 가리면 반경을 <c>OccludedImpactMultiplier</c>배로 줄인다. 집 안·드릴 카 밖 검사는 호출자가 한다.
        /// </summary>
        private bool CanHearNoiseAt(Vector3 position, float radius)
        {
            Vector3 ear = transform.position + Vector3.up * _settings.GhostEyeHeight;
            int mask = GameLayers.NonGhostPrototypeRaycastMask;
            if (GameLayers.Furniture >= 0)
                mask &= ~(1 << GameLayers.Furniture);
            if (GameLayers.Player >= 0)
                mask &= ~(1 << GameLayers.Player);
            if (Physics.Linecast(ear, position + Vector3.up * DoorRayHeight,
                    mask, QueryTriggerInteraction.Ignore))
                radius *= _settings.OccludedImpactMultiplier;
            return Vector3.Distance(ear, position) <= radius
                && _navigation.TryMeasurePath(position, out float length) && length <= radius;
        }

        /// <summary>
        /// 원문 0.4 §7.4 — 0.5초마다 (1) 가구 운반 소리를 훑고 (2) 층별 활동량을 갱신한다.
        /// 소리는 어택 중에만 기억하고, 활동량은 모든 상태에서 쌓아 어택이 시작될 때 이미 알고 있게 한다.
        /// </summary>
        private void ServerTickNoiseSense(float deltaTime, int playerCount, GhostPhase phase)
        {
            if (!_settings.NoiseReactionEnabled)
                return;

            _noiseScanElapsed += deltaTime;
            if (_noiseScanElapsed < _settings.NoiseScanInterval)
                return;

            float elapsed = _noiseScanElapsed;
            _noiseScanElapsed = 0f;

            _activity.Decay(elapsed, _settings.ActivityHalfLifeSeconds);
            for (int i = 0; i < playerCount; i++)
            {
                SanityNetworkState player = _players[i];
                if (player == null || !player.IsSpawned || !player.HasSanity)
                    continue;
                Vector3 position = player.transform.position;
                if (!IsInsideHouseBounds(position) || DrillCarSafeZone.Contains(position))
                    continue;

                float weight = _settings.ActivityIdleWeight;
                if (!player.IsCrouching && !player.IsProne && _perception.TryGetSpeed(player, out float speed))
                {
                    if (speed >= _settings.RunSpeedThreshold)
                        weight = _settings.ActivityRunWeight;
                    else if (speed >= _settings.WalkSpeedThreshold)
                        weight = _settings.ActivityWalkWeight;
                }
                if (player.TryGetComponent(out PlayerMouth mouth) && (mouth.IsDragging || mouth.ItemCount > 0))
                    weight += _settings.ActivityCarryWeight;
                _activity.Add(GhostRoamMemory.FloorOf(position.y), weight * elapsed);
            }

            EnsureSceneCollections();
            _noiseScanAttacking = phase == GhostPhase.Attack;
            _reportFurnitureNoise ??= ReportFurnitureNoise;
            _isSmallProp ??= IsSmallProp;
            _furnitureNoise.Scan(_sceneFurniture, _settings.LargeFurnitureMoveThreshold,
                _isSmallProp, _reportFurnitureNoise);
            ReportVoiceNoise(playerCount);
        }

        private void ReportFurnitureNoise(Vector3 position, GhostNoiseLevel level)
        {
            if (!_noiseScanAttacking || _pursuit != Pursuit.Roam || !IsInsideHouseBounds(position)
                || DrillCarSafeZone.Contains(position))
                return;

            float radius = level == GhostNoiseLevel.Medium
                ? _settings.SmallPropNoiseRadius : _settings.LargeFurnitureNoiseRadius;
            if (CanHearNoiseAt(position, radius))
                _noise.Report(position, level, Time.time, _settings.EvidenceMemorySeconds);
        }

        private void ClearNoiseSense()
        {
            _noise.Clear();
            _furnitureNoise.Clear();
            _noiseScanElapsed = 0f;
        }

        private void UpdateTension(float deltaTime, GhostPhase phase, int playerCount)
        {
            if (!_settings.TensionPacingEnabled)
            {
                _tension = 0f;
                _phenomena?.SetTension(0f);
                return;
            }
            bool pressure = phase is GhostPhase.Warning or GhostPhase.Attack;
            if (!pressure)
            {
                for (int i = 0; i < playerCount; i++)
                {
                    SanityNetworkState player = _players[i];
                    if (player != null && player.HasSanity && IsInsideHouseBounds(player.transform.position)
                        && !DrillCarSafeZone.Contains(player.transform.position)
                        && Vector3.Distance(player.transform.position, transform.position)
                            <= _settings.PhenomenonRadius && _perception.CanWitnessBody(player))
                    {
                        pressure = true;
                        break;
                    }
                }
            }
            _tension = pressure ? 1f : Mathf.MoveTowards(_tension, 0f,
                deltaTime / Mathf.Max(0.1f, _settings.TensionReleaseSeconds));
            _phenomena?.SetTension(_tension);
        }

        private void ServerTickPhenomena(float deltaTime, GhostPhase phase, int teamSanity)
        {
            // 공통 현상이 없는 귀신(기본·인커)은 아무것도 하지 않는다 — 인커 현상은 ServerTickInker 가 따로 돈다.
            if (_phenomena == null)
                return;

            // 디렉터가 상태를 스스로 걸러 낸다 — 평상시·활동에서만 현상이 나온다(§4.1·§6.1).
            GhostPhenomenonKind fired = _phenomena.Tick(
                deltaTime,
                phase,
                teamSanity,
                _machine.CleaningBoostActive);

            if (fired != GhostPhenomenonKind.None)
                ServerExecutePhenomenon(fired);
        }

        private void ServerTickBodyWitness(float deltaTime, int playerCount, GhostPhase phase)
        {
            for (int i = 0; i < playerCount; i++)
            {
                SanityNetworkState player = _players[i];
                if (player == null || !player.IsSpawned)
                    continue;

                ulong id = player.OwnerClientId;
                if (phase != GhostPhase.Active || !_perception.CanWitnessBody(player))
                {
                    _bodyWitnessTimers.Remove(id);
                    continue;
                }

                if (!_bodyWitnessTimers.TryGetValue(id, out float remaining))
                {
                    player.ServerApplyGhostBodyWitnessed();
                    _bodyWitnessTimers[id] = 5f;
                    continue;
                }

                remaining -= deltaTime;
                if (remaining <= 0f)
                {
                    player.ServerApplyGhostBodyWitnessed();
                    remaining = 5f;
                }

                _bodyWitnessTimers[id] = remaining;
            }
        }

        /// <summary>F1 디버그 — 주기를 무시하고 현상 하나를 즉시 실행한다.</summary>
        public GhostPhenomenonKind ServerForcePhenomenon()
        {
            if (!IsServer || !_serverReady || _phenomena == null)
                return GhostPhenomenonKind.None;

            GhostPhenomenonKind kind = _phenomena.ForceNext(
                _phase.Value,
                CurrentTeamSanity(),
                _machine.CleaningBoostActive);

            if (kind != GhostPhenomenonKind.None)
                ServerExecutePhenomenon(kind);

            return kind;
        }

        /// <summary>F1 디버그 — 지정한 현상 하나를 상태·주기와 무관하게 즉시 실행한다(기능별 패턴 시험).</summary>
        public GhostPhenomenonKind ServerRunPhenomenon(GhostPhenomenonKind kind)
        {
            if (!IsServer || !_serverReady || kind == GhostPhenomenonKind.None || _phenomena == null)
                return GhostPhenomenonKind.None;

            if (!ServerExecutePhenomenon(kind))
            {
                Debug.Log(
                    $"[GhostPrototype] {kind} 시험 — 귀신 반경 {_settings.PhenomenonRadius:0.#}m 안에 대상 가구·문이 없습니다.",
                    this);
            }

            return kind;
        }

        private int CurrentTeamSanity()
        {
            return _sanity != null
                && _sanity.TryGetTeamAverage(out _, out int teamSanity, out int living)
                && living > 0
                    ? teamSanity
                    : 100;
        }

        /// <summary>현상을 실행하고 RPC로 연출을 뿌린다. 물리·문 현상이 대상을 찾았으면 true.</summary>
        private bool ServerExecutePhenomenon(GhostPhenomenonKind kind)
        {
            _lastPhenomenon = kind;
            Vector3 origin = transform.position;
            int seed = Random.Range(1, int.MaxValue);
            bool affected = true;

            switch (kind)
            {
                case GhostPhenomenonKind.ObjectShake:
                    affected = ServerShakeNearbyFurniture();
                    break;

                case GhostPhenomenonKind.SmallObjectDrop:
                    affected = ServerDropNearbyProp();
                    break;

                case GhostPhenomenonKind.DoorMove:
                    affected = ServerMoveNearbyDoor();
                    break;

                // DrawerOpen / LightFlicker / Apparition 은 연출뿐이라 RPC 로만 재생한다(§10).
                // WallKnock / Footsteps 는 오디오 에셋 대기 — 디렉터 Pool 에서 이미 빠져 있다.
            }

            ServerCheckPhenomenonWitnessed(origin);
            PlayPhenomenonRpc(kind, origin, seed);
            if (_settings.TensionPacingEnabled && kind == GhostPhenomenonKind.Apparition)
            {
                _tension = 1f;
                _phenomena?.SetTension(_tension);
            }
            return affected;
        }

        /// <summary>
        /// §6.3 귀신 이벤트 목격 (G-6 해결 — 사용자 확정 2026-08-31): 어떤 초자연현상이든 실제로
        /// "본" 플레이어의 정신력을 <see cref="SanitySystemSettings.GhostEventDecrease"/> 만큼 깎는다.
        /// 물리적으로 대상을 찾았는지(<c>affected</c>)와 무관하게, 현상 발생 지점을 볼 수 있었는가만
        /// 본다. 서버는 카메라 피치를 모르므로(<see cref="Sanity.SanityWitnessProp"/> 과 같은 이유)
        /// 플레이어 정면(요) 기준 각도·거리·가림만으로 판정한다.
        /// </summary>
        private void ServerCheckPhenomenonWitnessed(Vector3 origin)
        {
            int playerCount = _sanity.CopyPlayerStates(_players);

            for (int i = 0; i < playerCount; i++)
            {
                SanityNetworkState player = _players[i];
                if (player == null || !player.IsSpawned || !player.HasSanity || player.IsBurrowed)
                    continue;

                Vector3 eye = player.transform.position + Vector3.up * _settings.PhenomenonWitnessEyeHeight;
                Vector3 toOrigin = origin - eye;
                float distance = toOrigin.magnitude;

                bool inCone = GhostVision.IsInsideCone(
                    player.transform.forward,
                    toOrigin,
                    _settings.PhenomenonWitnessAngle,
                    distance,
                    _settings.PhenomenonWitnessDistance);

                if (inCone && GhostPerception.HasLineOfSight(eye, origin, transform))
                    player.ServerApplyGhostEventWitnessed();
            }
        }

        /// <summary>귀신 반경(`PhenomenonRadius`) 안의 Idle 가구를 전부 동시에 흔든다(§6.5 #1·#9).</summary>
        private bool ServerShakeNearbyFurniture()
        {
            EnsureSceneCollections();
            ClearShake();

            float radiusSqr = _settings.PhenomenonRadius * _settings.PhenomenonRadius;

            for (int i = 0; i < _sceneFurniture.Length; i++)
            {
                FurnitureGrabTarget furniture = _sceneFurniture[i];
                if (furniture == null || !furniture.IsSpawned
                    || furniture.State != FurnitureState.Idle)
                {
                    continue;
                }

                if ((furniture.transform.position - transform.position).sqrMagnitude > radiusSqr)
                    continue;

                var body = furniture.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic)
                    continue;

                body.WakeUp();
                SetShakeCollisionIgnored(body, true);
                // 가구마다 축을 따로 잡아 저마다 부르르 떨게 한다. 대부분 수직이라 넘어가지 않는다.
                Vector3 axis = new Vector3(
                    Random.Range(-0.5f, 0.5f),
                    1f,
                    Random.Range(-0.5f, 0.5f)).normalized;
                _shakeTargets.Add(new ShakeTarget(body, axis));
            }

            if (_shakeTargets.Count == 0)
                return false;

            _shakeSign = 1f;
            _shakeElapsed = 0f;
            _shakeRemaining = _settings.ShakeDuration;
            _shakePulseRemaining = 0f;
            return true;
        }

        /// <summary>귀신 반경 안의 작은 소품(§6.5 #2)을 전부 위로 튕겨 올린다. 질량과 무관하게 속도를 직접 준다.</summary>
        private bool ServerDropNearbyProp()
        {
            EnsureSceneCollections();

            float radiusSqr = _settings.PhenomenonRadius * _settings.PhenomenonRadius;
            int count = 0;

            for (int i = 0; i < _sceneFurniture.Length; i++)
            {
                FurnitureGrabTarget furniture = _sceneFurniture[i];
                if (furniture == null || !furniture.IsSpawned
                    || furniture.State != FurnitureState.Idle
                    || !IsSmallProp(furniture))
                {
                    continue;
                }

                if ((furniture.transform.position - transform.position).sqrMagnitude > radiusSqr)
                    continue;

                var body = furniture.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic)
                    continue;

                body.WakeUp();
                Vector3 pop = (Vector3.up
                    + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized * 0.6f)
                    .normalized * _settings.DropSpeed;
                body.linearVelocity = pop;
                body.angularVelocity = Random.onUnitSphere * (_settings.DropSpeed * 2.5f);
                count++;
            }

            return count > 0;
        }

        private void ServerTickShake(float deltaTime)
        {
            if (_shakeRemaining <= 0f)
                return;

            _shakeRemaining -= deltaTime;
            _shakeElapsed += deltaTime;
            _shakePulseRemaining -= deltaTime;

            // 사인파 각속도로 좌우로 크게 비튼다. 왕복이라 알짜 회전은 0에 가깝고, 질량과 무관하게
            // 진폭(ShakeTorque)만큼 확실히 흔들린다.
            float wave = Mathf.Sin(_shakeElapsed * ShakeAngularFrequency) * _settings.ShakeTorque;

            bool shove = _shakePulseRemaining <= 0f;
            if (shove)
            {
                _shakePulseRemaining = ShakePulseInterval;
                _shakeSign = -_shakeSign;
            }

            for (int i = _shakeTargets.Count - 1; i >= 0; i--)
            {
                Rigidbody body = _shakeTargets[i].Body;
                if (body == null || body.isKinematic)
                {
                    SetShakeCollisionIgnored(body, false);
                    _shakeTargets.RemoveAt(i);
                    continue;
                }

                body.angularVelocity = _shakeTargets[i].Axis * wave;
                if (shove)
                {
                    // 바닥에서 달그락 — 좌우로 번갈아 밀고 살짝만 튀어 오른다. 번갈이라 제자리를 지킨다.
                    Vector3 push = new Vector3(
                        _shakeSign,
                        0.12f,
                        _shakeSign * Random.Range(-0.6f, 0.6f));
                    body.AddForce(push * _settings.ShakeShoveSpeed, ForceMode.VelocityChange);
                }
            }

            if (_shakeRemaining <= 0f || _shakeTargets.Count == 0)
                ClearShake();
        }

        private void ClearShake()
        {
            for (int i = 0; i < _shakeTargets.Count; i++)
            {
                Rigidbody body = _shakeTargets[i].Body;
                if (body != null && !body.isKinematic)
                    body.angularVelocity = Vector3.zero;
                SetShakeCollisionIgnored(body, false);
            }

            _shakeTargets.Clear();
            _shakeRemaining = 0f;
        }

        private bool ServerMoveNearbyDoor()
        {
            EnsureSceneCollections();

            DoorInteractable nearest = null;
            float nearestSqr = _settings.PhenomenonRadius * _settings.PhenomenonRadius;

            for (int i = 0; i < _sceneDoors.Length; i++)
            {
                DoorInteractable door = _sceneDoors[i];
                if (door == null || !door.IsSpawned)
                    continue;

                float sqr = (door.transform.position - transform.position).sqrMagnitude;
                if (sqr <= nearestSqr)
                {
                    nearestSqr = sqr;
                    nearest = door;
                }
            }

            if (nearest == null)
                return false;

            nearest.ServerForceToggle();
            return true;
        }

        private void EnsureSceneCollections()
        {
            _sceneFurniture ??= FindObjectsByType<FurnitureGrabTarget>(FindObjectsSortMode.None);
            if (_sceneDoors != null)
                return;

            _sceneDoors = FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            _sceneDoorColliders = new Collider[_sceneDoors.Length][];
            _doorCollisionIgnored = new bool[_sceneDoors.Length];
            for (int i = 0; i < _sceneDoors.Length; i++)
            {
                _sceneDoorColliders[i] = System.Array.FindAll(
                    _sceneDoors[i].GetComponentsInChildren<Collider>(true),
                    collider => !collider.isTrigger);
            }
        }

        /// <summary>
        /// '작은 물건' 기준: Light 무게 등급 + 렌더러 바운즈의 최대 변이 `SmallPropMaxSize` 이하.
        /// 무게 등급만으로는 커피 테이블·TV까지 걸려 "작은 물건"이 안 된다.
        /// </summary>
        private bool IsSmallProp(FurnitureGrabTarget furniture)
        {
            var physics = furniture.GetComponent<FurnitureNetworkPhysics>();
            if (physics == null || physics.Definition == null
                || physics.Definition.WeightClass != FurnitureWeightClass.Light)
            {
                return false;
            }

            return TryGetMaxDimension(furniture.transform, out float size)
                && size <= _settings.SmallPropMaxSize;
        }

        private static bool TryGetMaxDimension(Transform root, out float maxDimension)
        {
            maxDimension = 0f;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return false;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);

            Vector3 size = bounds.size;
            maxDimension = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            return true;
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayPhenomenonRpc(GhostPhenomenonKind kind, Vector3 position, int seed)
        {
            if (_phenomenaPlayer != null)
                _phenomenaPlayer.Play(kind, position, seed);
        }

        private void ServerTickAttack(float deltaTime, int playerCount)
        {
            // 박치기 공룡: 돌진 준비·돌진·스턴 단계는 이동을 직접 맡는다. 추격 단계는 아래 기존 규칙 그대로.
            if (ServerTickDino(deltaTime, playerCount))
                return;

            EvaluateBedHide(playerCount, deltaTime);
            EvaluateBurrowExposure(playerCount);
            _gaze?.Tick(deltaTime, IsAnyoneGazing(playerCount));
            // 정지 중에는 걷지 않는다(공격 판정 TryCatch 는 계속 돈다 — 근접 시 정지를 풀고 잡는다).
            bool frozen = _gaze != null && _gaze.IsFrozen;
            float attackSpeed = _settings.ChaseSpeed * (_gaze != null ? _gaze.SpeedMultiplier : 1f);
            _repathRemaining -= deltaTime;
            _targetSelectionRemaining -= deltaTime;
            if (_pursuit == Pursuit.Chase && _target != null
                && HidingSpot.Contains(_target.transform.position))
            {
                if (_targetWasVisible)
                {
                    _witnessedHidingPlayer = _target;
                    _lastKnownPosition = _target.transform.position;
                }
                BeginSearch();
            }

            if (_targetSelectionRemaining <= 0f)
            {
                _targetSelectionRemaining = _settings.TargetSelectionInterval;
                SanityNetworkState detected = null;
                bool hasTarget = false;
                if (_witnessedHidingPlayer == null && _witnessedBurrowPlayer == null
                    && _witnessedBedPlayer == null)
                {
                    hasTarget = _settings.EvidenceTrackingEnabled
                        ? TrySelectChaseTarget(playerCount, out detected, observedOnly: true)
                        : _pursuit == Pursuit.Roam
                            ? _perception.TryDetect(_players, playerCount, IsHighRiskAttack, out detected)
                            : TrySelectChaseTarget(playerCount, out detected);
                }

                if (hasTarget)
                {
                    _target = detected;
                    _pursuit = Pursuit.Chase;
                    _searchWandering = false;
                    _searchScanRemaining = 0f;
                    _hasPendingImpact = false;
                    _noise.Clear();
                    _witnessedHidingPlayer = null;
                    ObserveTarget(detected);
                }
                else if (_pursuit == Pursuit.Chase)
                {
                    BeginSearch();
                }
                else if (_settings.ImpactInvestigationEnabled && _hasPendingImpact
                    && _witnessedHidingPlayer == null && _witnessedBurrowPlayer == null
                    && _witnessedBedPlayer == null)
                {
                    if (Time.time - _pendingImpactAt <= _settings.EvidenceMemorySeconds)
                    {
                        _trackingMemory.Clear();
                        _lastKnownPosition = _pendingImpactPosition;
                        BeginSearch();
                    }
                    _hasPendingImpact = false;
                }
                else if (_settings.NoiseReactionEnabled && _witnessedHidingPlayer == null
                    && _witnessedBurrowPlayer == null && _witnessedBedPlayer == null
                    && _noise.TryTake(Time.time, _settings.EvidenceMemorySeconds, out Vector3 noisePosition))
                {
                    // 원문 0.4 §7.1: 배회 → 반응(소리 감지) → 조사(발생지로 이동·확인) → 배회.
                    // 조사는 기존 수색(마지막 위치로 가서 주변을 둘러본 뒤 배회 복귀)을 그대로 쓴다.
                    _trackingMemory.Clear();
                    _lastKnownPosition = noisePosition;
                    BeginSearch();
                }
            }

            if (_pursuit == Pursuit.Chase && _target != null)
            {
                if (!_settings.EvidenceTrackingEnabled)
                    _lastKnownPosition = _target.transform.position;
                _targetWasVisible = _perception.CanSee(_target, IsHighRiskAttack);
            }

            switch (_pursuit)
            {
                case Pursuit.Chase:
                    if (!frozen && !_navigation.MoveToward(ChaseDestination(), attackSpeed, deltaTime, _roamCenter, _roamExtents, allowPartial: true))
                        _repathRemaining = 0f;
                    TryCatch();
                    break;
                case Pursuit.Search:
                    if (_witnessedHidingPlayer == null && _witnessedBurrowPlayer == null
                        && _witnessedBedPlayer == null)
                        _searchRemaining -= deltaTime;
                    if (_witnessedHidingPlayer != null)
                        _lastKnownPosition = _witnessedHidingPlayer.transform.position;
                    else if (_witnessedBurrowPlayer != null)
                        _lastKnownPosition = _witnessedBurrowPlayer.transform.position;
                    else if (_witnessedBedPlayer != null)
                        _lastKnownPosition = _witnessedBedPlayer.transform.position;
                    if (!frozen)
                        MoveSearch(deltaTime, attackSpeed);
                    TryCatch();
                    ServerTickWitnessedShelter();
                    ServerTickWitnessedBed();
                    if (_searchRemaining <= 0f && _witnessedHidingPlayer == null
                        && _witnessedBurrowPlayer == null && _witnessedBedPlayer == null)
                        ResetPursuit();
                    break;
                default:
                    if (!frozen)
                        ServerTickRoam(deltaTime, attackSpeed, attacking: true);
                    break;
            }

            if (_repathRemaining <= 0f)
            {
                _repathRemaining = _settings.RepathInterval;
                if (!frozen)
                    TryOpenBlockingDoor();
            }
        }

        private void BeginSearch()
        {
            _target = _witnessedBedPlayer;
            _pursuit = Pursuit.Search;
            _searchRemaining = _settings.SearchDuration;
            _searchWandering = false;
            _searchScanRemaining = 0f;
            if (_searchMemory != null)
                _searchMemory.Clear();
        }

        private void ObserveTarget(SanityNetworkState player)
        {
            _lastKnownPosition = player.transform.position;
            _trackingMemory.Observe(player.OwnerClientId, _lastKnownPosition,
                Time.time, _settings.ObservedSpeedLimit);
        }

        private Vector3 ChaseDestination()
        {
            if (!_settings.PredictiveChaseEnabled || !_trackingMemory.HasObservation)
                return _lastKnownPosition;
            Vector3 predicted = _trackingMemory.Predict(Time.time, _settings.EvidenceMemorySeconds,
                _settings.PredictionSeconds, _settings.PredictionMaxDistance);
            if (!IsInsideHouseBounds(predicted)
                || !NavMesh.SamplePosition(predicted, out NavMeshHit hit, GhostNavigation.SampleRadius, NavMesh.AllAreas)
                || Mathf.Abs(hit.position.y - _lastKnownPosition.y) > GhostNavigation.ArrivalVerticalTolerance
                || Vector3.Distance(hit.position, _lastKnownPosition) > _settings.PredictionMaxDistance
                || !GhostNavigation.TrySampleNavMesh(_lastKnownPosition, out Vector3 origin)
                || NavMesh.Raycast(origin, hit.position, out _, NavMesh.AllAreas))
                return _lastKnownPosition;
            return hit.position;
        }

        /// <summary>
        /// §9.3 수색 이동. 목격한 은신·굴착은 그 플레이어에게 곧장 간다. 아니면 마지막 위치로 간 뒤
        /// 그 주변(`SearchWanderRadius`)을 돌아다니며 시야·소리 재탐지 기회를 만든다.
        /// </summary>
        private void MoveSearch(float deltaTime, float speed)
        {
            if (_witnessedHidingPlayer != null || _witnessedBurrowPlayer != null
                || _witnessedBedPlayer != null)
            {
                _navigation.MoveToward(_lastKnownPosition, speed, deltaTime, _roamCenter, _roamExtents, allowPartial: true);
                return;
            }

            if (_settings.UtilitySearchEnabled && _searchScanRemaining > 0f)
            {
                _searchScanRemaining -= deltaTime;
                LookAround(deltaTime);
                return;
            }
            Vector3 destination = _searchWandering ? _searchDestination : _lastKnownPosition;
            bool arrived = _navigation.HasArrived(destination);
            if (arrived || !_navigation.MoveToward(destination, speed, deltaTime, _roamCenter, _roamExtents, allowPartial: true))
            {
                if (_settings.UtilitySearchEnabled && _searchMemory != null)
                {
                    _searchMemory.MarkVisited(destination, Time.time);
                    if (arrived)
                    {
                        _searchScanRemaining = _settings.SearchScanSeconds;
                        _lookYaw = transform.eulerAngles.y + 90f;
                    }
                }
                PickSearchWanderPoint();
            }
        }

        private void PickSearchWanderPoint()
        {
            if (_settings.UtilitySearchEnabled)
            {
                PickUtilitySearchPoint();
                return;
            }
            _searchWandering = true;
            for (int attempt = 0; attempt < SearchWanderPickAttempts; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * _settings.SearchWanderRadius;
                Vector3 probe = _lastKnownPosition + new Vector3(offset.x, 0f, offset.y);
                if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)
                    && Mathf.Abs(hit.position.y - _lastKnownPosition.y) <= GhostNavigation.ArrivalVerticalTolerance
                    && !_navigation.HasArrived(hit.position)
                    && _navigation.TryMeasurePath(hit.position, out _))
                {
                    _searchDestination = hit.position;
                    return;
                }
            }

            _searchDestination = transform.position;
        }

        private void PickUtilitySearchPoint()
        {
            _searchWandering = true;
            float bestScore = float.MinValue;
            _searchDestination = transform.position;
            for (int i = 0; i < _settings.SearchCandidateCount; i++)
            {
                Vector2 offset = Random.insideUnitCircle * _settings.SearchWanderRadius;
                EvaluateSearchCandidate(_lastKnownPosition + new Vector3(offset.x, 0f, offset.y),
                    ref bestScore);
            }

            EnsureSceneCollections();
            Vector3 nearestDoor = default;
            float nearestSqr = _settings.SearchWanderRadius * _settings.SearchWanderRadius;
            bool foundDoor = false;
            for (int i = 0; i < _sceneDoors.Length; i++)
            {
                DoorInteractable door = _sceneDoors[i];
                if (door == null || !door.IsSpawned
                    || Mathf.Abs(door.transform.position.y - _lastKnownPosition.y) > GhostNavigation.ArrivalVerticalTolerance)
                    continue;
                float sqr = (door.transform.position - _lastKnownPosition).sqrMagnitude;
                if (sqr < nearestSqr && !_navigation.HasArrived(door.transform.position))
                {
                    nearestSqr = sqr;
                    nearestDoor = door.transform.position;
                    foundDoor = true;
                }
            }
            if (foundDoor)
                EvaluateSearchCandidate(nearestDoor, ref bestScore);
        }

        private void EvaluateSearchCandidate(Vector3 candidate, ref float bestScore)
        {
            if (!IsInsideHouseBounds(candidate)
                || !NavMesh.SamplePosition(candidate, out NavMeshHit hit, GhostNavigation.SampleRadius, NavMesh.AllAreas)
                || !IsInsideHouseBounds(hit.position)
                || Mathf.Abs(hit.position.y - _lastKnownPosition.y) > GhostNavigation.ArrivalVerticalTolerance
                || _navigation.HasArrived(hit.position) || !_navigation.TryMeasurePath(hit.position, out float length))
                return;
            float novelty = _searchMemory != null
                ? _searchMemory.Staleness(hit.position, Time.time) / Mathf.Max(0.1f, _settings.SearchDuration)
                : 1f;
            float confidence = _trackingMemory.Confidence(Time.time, _settings.EvidenceMemorySeconds);
            float score = GhostTrackingMemory.SearchScore(hit.position, _lastKnownPosition,
                _trackingMemory.Velocity, confidence, novelty, length, _settings);
            if (score <= bestScore)
                return;
            bestScore = score;
            _searchDestination = hit.position;
        }

        /// <summary>목격한 일반 은신처와 굴착 은신을 확률 없이 검사한다.</summary>
        private void ServerTickWitnessedShelter()
        {
            bool hidingSpot = _witnessedHidingPlayer != null;
            SanityNetworkState player = hidingSpot
                ? _witnessedHidingPlayer
                : _witnessedBurrowPlayer;
            if (player == null || !player.IsSpawned || !player.HasSanity
                || !IsInsideHouseBounds(player.transform.position)
                || DrillCarSafeZone.Contains(player.transform.position)
                || (hidingSpot
                    ? !HidingSpot.Contains(player.transform.position)
                    : !player.IsBurrowed))
            {
                if (hidingSpot)
                    _witnessedHidingPlayer = null;
                else
                    _witnessedBurrowPlayer = null;
                return;
            }

            Vector3 offset = player.transform.position - transform.position;
            if (_settings.EvidenceTrackingEnabled && Mathf.Abs(offset.y) > GhostNavigation.ArrivalVerticalTolerance)
                return;
            offset.y = 0f;
            if (CanCatchAt(player, offset.magnitude))
            {
                player.ServerMarkDead();
                if (hidingSpot)
                    _witnessedHidingPlayer = null;
                else
                    _witnessedBurrowPlayer = null;
            }
        }

        /// <summary>
        /// 집 내부 배회(§9.1). 활동 중에는 목적지에 닿으면 잠깐 멈춰 두리번거리고, 어택 중(<paramref name="attacking"/>)
        /// 에는 멈추지 않고 곧장 다음 곳으로 간다. 문은 어택 중에만 열 수 있으므로(§9.4) 활동 중에는 닫힌 문 너머를
        /// 목적지로 고르지 않는다.
        /// </summary>
        private void ServerTickRoam(float deltaTime, float speed, bool attacking)
        {
            if (attacking)
                _lookAroundRemaining = 0f;

            if (_lookAroundRemaining > 0f)
            {
                _lookAroundRemaining -= deltaTime;
                LookAround(deltaTime);
                return;
            }

            bool arrived = _navigation.HasArrived(_roamDestination);
            if (arrived || Time.time >= _roamGiveUpAt)
            {
                PickRoamDestination(speed, avoidClosedDoors: !attacking, useActivity: attacking);
                if (arrived && !attacking && _settings.RoamLookAroundMax > 0f)
                {
                    _lookAroundRemaining = Random.Range(_settings.RoamLookAroundMin, _settings.RoamLookAroundMax);
                    _lookYaw = transform.eulerAngles.y + Random.Range(60f, 150f) * (Random.value < 0.5f ? -1f : 1f);
                    // 포기 시간은 걷는 시간 기준이다 — 서서 두리번거리는 시간만큼 미룬다.
                    _roamGiveUpAt += _lookAroundRemaining;
                    _navigation.ResetStuckCheck();
                    return;
                }
            }

            // 경로가 끊겼거나(닫힌 문 등) 제자리에 걸렸으면 다음 틱에 다른 목적지를 고른다.
            if (!_navigation.MoveToward(_roamDestination, speed, deltaTime, _roamCenter, _roamExtents, allowPartial: false))
                _roamGiveUpAt = 0f;
        }

        /// <summary>제자리에서 좌우로 고개를 돌린다. 한쪽을 다 보면 반대쪽으로 새 각도를 잡는다.</summary>
        private void LookAround(float deltaTime)
        {
            Quaternion look = Quaternion.Euler(0f, _lookYaw, 0f);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, look, LookAroundTurnDegrees * deltaTime);
            if (Quaternion.Angle(transform.rotation, look) < 1f)
                _lookYaw += Random.Range(70f, 140f) * (Random.value < 0.5f ? -1f : 1f);

            _controller.Move(Vector3.down * _settings.Gravity * deltaTime);
        }

        /// <summary>
        /// NavMesh 삼각형을 면적 비례로 뽑은 후보 중 <see cref="GhostRoamMemory"/> 점수(오래 안 간 곳 − 걸리는 시간)가
        /// 가장 높은 곳을 배회 목적지로 정한다. 계단으로 이어진 모든 층이 후보이고, 완전한 경로가 있는 곳만 고른다
        /// (지붕 위 같은 끊긴 섬 제외). `RoamMinDistance` 이상 떨어진 곳을 우선한다.
        /// </summary>
        private void PickRoamDestination(float speed, bool avoidClosedDoors, bool useActivity = false)
        {
            // 원문 0.4 §7.2: 어택 중 배회는 플레이어가 많이 활동한 층을 더 자주 고른다(점수 가산).
            bool weightByActivity = useActivity && _settings.NoiseReactionEnabled;
            float minSqr = _settings.RoamMinDistance * _settings.RoamMinDistance;
            int wanted = Mathf.Max(1, _settings.RoamCandidateCount);
            int found = 0;
            bool hasBest = false;
            bool bestIsFar = false;
            Vector3 best = default;
            float bestLength = 0f;
            float bestScore = float.MinValue;

            for (int attempt = 0; attempt < RoamPickAttempts && found < wanted; attempt++)
            {
                if (!_navigation.TryRandomNavPoint(out Vector3 candidate))
                    break;
                if (!_navigation.TryMeasurePath(candidate, out float length, avoidClosedDoors))
                    continue;

                bool far = (candidate - transform.position).sqrMagnitude >= minSqr;
                if (far)
                    found++;
                // 가까운 후보는 먼 후보가 하나도 없을 때만 쓴다.
                if (bestIsFar && !far)
                    continue;

                float score = _roamMemory.Score(candidate, length, speed, Time.time)
                    + Random.value * RoamScoreJitterSeconds;
                if (weightByActivity)
                    score += _activity.Bonus(GhostRoamMemory.FloorOf(candidate.y),
                        _settings.ActivityBonusSeconds, _settings.ActivityMinimumPeak);
                if (!hasBest || (far && !bestIsFar) || score > bestScore)
                {
                    hasBest = true;
                    bestIsFar = far;
                    best = candidate;
                    bestLength = length;
                    bestScore = score;
                }
            }

            if (hasBest)
            {
                SetRoamDestination(best, bestLength, speed);
                return;
            }

            _roamDestination = transform.position;
            _roamGiveUpAt = Time.time + 1f;
        }

        private void SetRoamDestination(Vector3 destination, float pathLength, float speed)
        {
            _roamDestination = destination;
            _roamGiveUpAt = Time.time + GhostNavigation.RoamGiveUpSeconds(pathLength, speed);
        }

        /// <summary>경로 코너를 잇는 선분(허리 높이)이 닫힌 문짝의 충돌체를 지나는가.</summary>
        private bool PathCrossesClosedDoor(Vector3[] corners, int count)
        {
            EnsureSceneCollections();
            for (int d = 0; d < _sceneDoors.Length; d++)
            {
                DoorInteractable door = _sceneDoors[d];
                if (door == null || !door.IsSpawned || door.IsOpen)
                    continue;

                Collider[] colliders = _sceneDoorColliders[d];
                for (int i = 1; i < count; i++)
                {
                    Vector3 a = corners[i - 1] + Vector3.up * DoorRayHeight;
                    Vector3 segment = corners[i] + Vector3.up * DoorRayHeight - a;
                    float length = segment.magnitude;
                    if (length < 1e-3f)
                        continue;

                    var ray = new Ray(a, segment / length);
                    for (int c = 0; c < colliders.Length; c++)
                    {
                        if (colliders[c] != null
                            && colliders[c].bounds.IntersectRay(ray, out float hit)
                            && hit <= length)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 열린 문짝은 귀신을 막지 않는다 — NavMesh 가 문을 빼고 구워서 경로가 열린 문짝을 스쳐 지나가면 캡슐이
        /// 걸려 제자리에 멈췄다. 닫힌 문은 계속 막는다(어택 중에는 <see cref="TryOpenBlockingDoor"/> 가 연다).
        /// </summary>
        private void RefreshDoorCollisions(float deltaTime)
        {
            _doorCollisionRefreshRemaining -= deltaTime;
            if (_doorCollisionRefreshRemaining > 0f)
                return;

            _doorCollisionRefreshRemaining = DoorCollisionRefreshInterval;
            EnsureSceneCollections();
            for (int d = 0; d < _sceneDoors.Length; d++)
            {
                DoorInteractable door = _sceneDoors[d];
                bool ignore = door != null && door.IsSpawned && door.IsOpen;
                if (_doorCollisionIgnored[d] == ignore)
                    continue;

                _doorCollisionIgnored[d] = ignore;
                Collider[] colliders = _sceneDoorColliders[d];
                for (int c = 0; c < colliders.Length; c++)
                {
                    if (colliders[c] != null)
                        Physics.IgnoreCollision(_controller, colliders[c], ignore);
                }
            }
        }

        private bool CanSelectTarget(SanityNetworkState player, bool observedOnly)
        {
            return CanChasePlayer(player) && (!observedOnly || _perception.CanSense(player, IsHighRiskAttack));
        }

        private bool TrySelectChaseTarget(int playerCount, out SanityNetworkState selected, bool observedOnly = false)
        {
            selected = CanSelectTarget(_target, observedOnly) ? _target : null;
            bool retainingCurrent = selected != null;
            float bestDistance = selected != null
                ? Vector3.Distance(transform.position, selected.transform.position)
                : float.MaxValue;

            for (int i = 0; i < playerCount; i++)
            {
                SanityNetworkState candidate = _players[i];
                if (candidate == selected || !CanSelectTarget(candidate, observedOnly))
                    continue;

                float distance = Vector3.Distance(transform.position, candidate.transform.position);
                if (selected == null || (retainingCurrent
                        ? ShouldSwitchTarget(bestDistance, distance, _settings.TargetSwitchDistance)
                        : distance < bestDistance))
                {
                    selected = candidate;
                    bestDistance = distance;
                }
            }

            return selected != null;
        }

        internal static bool ShouldSwitchTarget(float currentDistance, float candidateDistance, float margin)
        {
            return candidateDistance + margin <= currentDistance;
        }

        private bool CanChasePlayer(SanityNetworkState player)
        {
            return player != null && player.IsSpawned && player.HasSanity
                && !player.IsBurrowed
                && !IsBedHidden(player)
                && IsInsideHouseBounds(player.transform.position)
                && !DrillCarSafeZone.Contains(player.transform.position)
                && !HidingSpot.Contains(player.transform.position);
        }

        /// <summary>
        /// 어택 틱마다 플레이어별 '침대 밑 은신' 성립 여부를 갱신한다(§9.5, 사용자 확정 2026-09-03).
        /// 이전 틱의 추격 상태(<see cref="_pursuit"/>·<see cref="_target"/>)를 보고 판정하므로
        /// <see cref="GhostPerception.TryDetect"/> 보다 먼저 부른다.
        /// </summary>
        private void EvaluateBedHide(int playerCount, float deltaTime)
        {
            for (int i = 0; i < playerCount; i++)
            {
                SanityNetworkState player = _players[i];
                if (player == null || !player.IsSpawned)
                    continue;

                ulong id = player.OwnerClientId;
                if (!_bedHide.TryGetValue(id, out BedHideEvaluator evaluator))
                {
                    evaluator = new BedHideEvaluator();
                    _bedHide[id] = evaluator;
                }

                if (!player.HasSanity)
                {
                    evaluator.Reset();
                    continue;
                }

                bool eligible = player.IsProne
                    && BedHideZone.Contains(player.transform.position);

                // 들어가는 걸 귀신이 봤다 = 지금도 이 플레이어를 쫓거나 마지막 위치로 수색 중이다.
                // 놓쳐서 배회로 돌아가면(_pursuit == Roam) 그제서야 성립할 수 있다.
                bool chased = _pursuit != Pursuit.Roam
                    && (_target == player || _witnessedBedPlayer == player);
                bool visible = eligible && !chased && _perception.CanSee(player, IsHighRiskAttack);
                if (_settings.EvidenceTrackingEnabled && eligible && !evaluator.Granted
                    && _witnessedBedPlayer == null && ((chased && _targetWasVisible) || visible))
                {
                    _witnessedBedPlayer = player;
                    _lastKnownPosition = player.transform.position;
                    BeginSearch();
                }
                if (_witnessedBedPlayer == player && (!eligible || !player.HasSanity))
                    _witnessedBedPlayer = null;

                evaluator.Tick(deltaTime, eligible, chased, visible, _settings.BedHideConcealSeconds);
            }
        }

        /// <summary>
        /// 어택 틱마다 감지된 상태에서 굴착했는지 기록하고, 목격한 구멍을 별도 수색 대상으로 둔다.
        /// 굴착 중에는 일반 추격 타깃 후보에서 제외한다.
        /// </summary>
        private void EvaluateBurrowExposure(int playerCount)
        {
            for (int i = 0; i < playerCount; i++)
            {
                SanityNetworkState player = _players[i];
                if (player == null || !player.IsSpawned)
                    continue;

                ulong id = player.OwnerClientId;
                if (!_burrowExposure.TryGetValue(id, out BurrowExposureTracker tracker))
                {
                    tracker = new BurrowExposureTracker();
                    _burrowExposure[id] = tracker;
                }

                if (!player.HasSanity)
                {
                    tracker.Reset();
                    continue;
                }

                // 침대 밑과 같은 기준의 "귀신이 봤다" — 쫓는 중이거나 마지막 위치를 수색 중이다.
                bool chased = _pursuit != Pursuit.Roam && _target == player;
                tracker.Tick(player.IsBurrowed, chased);
                if (tracker.Exposed && _witnessedBurrowPlayer == null
                    && IsInsideHouseBounds(player.transform.position)
                    && !DrillCarSafeZone.Contains(player.transform.position))
                {
                    _witnessedBurrowPlayer = player;
                    _lastKnownPosition = player.transform.position;
                    _target = null;
                    _targetWasVisible = false;
                    _pursuit = Pursuit.Search;
                    _searchRemaining = _settings.SearchDuration;
                }
            }
        }

        /// <summary>침대 밑 은신이 성립해 귀신의 탐지·잡힘·수색 훔쳐보기에서 완전히 빠지는가.</summary>
        private void ServerTickWitnessedBed()
        {
            SanityNetworkState player = _witnessedBedPlayer;
            if (player == null)
                return;
            if (!player.IsSpawned || !player.HasSanity || !player.IsProne
                || !BedHideZone.Contains(player.transform.position)
                || !IsInsideHouseBounds(player.transform.position)
                || DrillCarSafeZone.Contains(player.transform.position))
            {
                _witnessedBedPlayer = null;
                return;
            }
            Vector3 delta = player.transform.position - transform.position;
            if (Mathf.Abs(delta.y) <= GhostNavigation.ArrivalVerticalTolerance
                && CanCatchAt(player, new Vector2(delta.x, delta.z).magnitude))
            {
                player.ServerMarkDead();
                _witnessedBedPlayer = null;
            }
        }

        private bool IsBedHidden(SanityNetworkState player)
        {
            return player != null
                && _bedHide.TryGetValue(player.OwnerClientId, out BedHideEvaluator evaluator)
                && evaluator.Granted;
        }

        private void TryCatch()
        {
            if (_target == null || _catchCooldownRemaining > 0f || !_target.HasSanity)
                return;

            if (!IsInsideHouseBounds(_target.transform.position))
                return;

            // 드릴 카 세이프 존 안에서는 잡히지 않는다(§11.1, 임시 구현).
            if (DrillCarSafeZone.Contains(_target.transform.position))
                return;

            // 은신처 안이면 일반적으로 잡히지 않는다(§9.5) — 수색 중 명시적 검사만 통한다.
            if (HidingSpot.Contains(_target.transform.position))
                return;

            // 침대 밑 은신이 성립했으면 잡지 않는다. 성립 전(들어가는 걸 봤을 때)에는
            // 침대 밑까지 쫓아와 그대로 잡는다(사용자 확정 2026-09-03).
            if (IsBedHidden(_target))
                return;

            // 굴착 중에는 일반 잡힘 판정에서 빠진다. 목격한 굴착은 수색의 별도 검사로 처치한다.
            if (_target.IsBurrowed)
                return;

            Vector3 delta = _target.transform.position - transform.position;
            if (_settings.EvidenceTrackingEnabled
                && (Mathf.Abs(delta.y) > GhostNavigation.ArrivalVerticalTolerance
                    || !GhostPerception.HasLineOfSight(transform.position + Vector3.up * _settings.GhostEyeHeight,
                        _target.transform.position + Vector3.up * _settings.TargetCenterHeight,
                        _target.transform)))
                return;
            delta.y = 0f;
            if (!CanCatchAt(_target, delta.magnitude))
                return;

            if (_target.ServerMarkDead())
            {
                Debug.Log(
                    $"[GhostPrototype] Client {_target.OwnerClientId} 를 잡았습니다. 어택은 계속됩니다.",
                    this);
            }

            _catchCooldownRemaining = _settings.CatchCooldown;
            _lastKnownPosition = transform.position;
            _trackingMemory.Clear();
            BeginSearch();
        }

        /// <summary>
        /// 진행 방향(다음 경로 코너) 앞 `DoorOpenRange` 안의 닫힌 방문을 연다(§9.4). 목적지까지의 직선이
        /// 아니라 경로를 보므로 다른 층·모퉁이 너머의 대상을 쫓을 때도 길을 막은 문을 연다.
        /// NavMesh 는 문을 장애물로 굽지 않으므로 닫힌 문은 이렇게 열어야 지나간다.
        /// </summary>
        private void TryOpenBlockingDoor()
        {
            Vector3 waypoint = _navigation.GetWaypointOr(_lastKnownPosition);
            Vector3 direction = waypoint - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f)
                direction = transform.forward;

            if (!Physics.Raycast(
                    transform.position + Vector3.up,
                    direction.normalized,
                    out RaycastHit hit,
                    _settings.DoorOpenRange,
                    GameLayers.NonGhostPrototypeRaycastMask,
                    QueryTriggerInteraction.Ignore))
            {
                return;
            }

            DoorInteractable door = hit.collider.GetComponentInParent<DoorInteractable>();
            if (door != null && !door.IsOpen)
                door.ServerForceOpen();
        }

        private void ResetPursuit()
        {
            _pursuit = Pursuit.Roam;
            _searchWandering = false;
            _target = null;
            _targetWasVisible = false;
            _witnessedHidingPlayer = null;
            _witnessedBurrowPlayer = null;
            _searchRemaining = 0f;
            _searchScanRemaining = 0f;
            _witnessedBedPlayer = null;
            _trackingMemory.Clear();
            if (_searchMemory != null)
                _searchMemory.Clear();
        }

        private bool IsInsideHouseBounds(Vector3 position)
        {
            return GhostNavigation.IsInsideHouseBounds(position, _roamCenter, _roamExtents, _restrictRoamHeight);
        }

        private void ClampToHouseBounds()
        {
            Vector3 clamped = GhostNavigation.ClampToHouseBounds(transform.position, _roamCenter, _roamExtents);
            if (clamped != transform.position)
                transform.position = clamped;
        }

        private void RebuildVisionCone()
        {
            if (_settings == null || _visionConeFilter == null)
                return;

            if (_generatedConeMesh != null)
                Destroy(_generatedConeMesh);

            // 반지름은 표시 전용 값이라 감지 거리와 다르다. 폭은 실제 시야각을 그대로 보여 준다.
            _generatedConeMesh = GhostVision.BuildConeMesh(
                _settings.VisionConeDisplayDistance,
                _highRisk.Value ? _settings.HighRiskVisionAngle : _settings.VisionAngle);
            _visionConeFilter.sharedMesh = _generatedConeMesh;
        }

        private void HandlePhaseChanged(GhostPhase previous, GhostPhase current)
        {
            ApplyPhaseVisual(current);
        }

        private void HandleHighRiskChanged(bool previous, bool current)
        {
            RebuildVisionCone();
        }

        private void HandleDebugVisibleChanged(bool previous, bool current)
        {
            ApplyPhaseVisual(_phase.Value);
        }

        private void TryBindLocalViewer()
        {
            if (!Services.TryGet(out ISanityTeamService team)
                || !team.TryGetLocalState(out SanityNetworkState viewer))
                return;

            _localViewer = viewer;
            _localViewer.AliveStateChanged += HandleLocalViewerAliveChanged;
            _localViewer.SanityChanged += HandleLocalViewerSanityChanged;
            ApplyPhaseVisual(_phase.Value);
        }

        private void HandleLocalViewerAliveChanged(bool alive)
        {
            ApplyPhaseVisual(_phase.Value);
        }

        private void HandleLocalViewerSanityChanged(int previous, int current)
        {
            ApplyBodyClarity();
        }

        /// <summary>
        /// 이 피어의 로컬 플레이어 정신력이 낮을수록 본체를 선명하게(알파↑) 그린다. 연출 전용이라
        /// 피어마다 다르고 복제하지 않는다. 정신력을 잃은 관전자는 가장 선명한 값으로 본다.
        /// </summary>
        private void ApplyBodyClarity()
        {
            if (_settings == null || _bodyRenderers == null)
                return;

            float alpha;
            if (_localViewer == null)
                alpha = _settings.BodyAlphaAtFullSanity;
            else if (!_localViewer.HasSanity)
                alpha = _settings.BodyAlphaAtZeroSanity;
            else
                alpha = _settings.BodyAlphaForSanity(
                    _localViewer.Sanity, _localViewer.MinimumSanity, _localViewer.MaximumSanity);

            _bodyBlock ??= new MaterialPropertyBlock();
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                Renderer bodyRenderer = _bodyRenderers[i];
                if (bodyRenderer == null)
                    continue;

                Material material = bodyRenderer.sharedMaterial;
                if (material == null || !material.HasProperty(BaseColorId))
                    continue;

                Color color = material.GetColor(BaseColorId);
                color.a = alpha;
                bodyRenderer.GetPropertyBlock(_bodyBlock);
                _bodyBlock.SetColor(BaseColorId, color);
                bodyRenderer.SetPropertyBlock(_bodyBlock);
            }
        }

        private void ApplyPhaseVisual(GhostPhase phase)
        {
            // 평소(배회·경고 포함)엔 본체를 숨기고 어택에만 노출한다(2026-10-29 사용자 요청). 디버그 토글은 그 위에 얹힌다.
            bool visible = phase == GhostPhase.Attack
                || _debugForceVisible.Value
                || (_localViewer != null && !_localViewer.HasSanity);

            if (_body != null)
                _body.SetActive(visible);

            if (_bodyRenderers != null)
            {
                for (int i = 0; i < _bodyRenderers.Length; i++)
                {
                    if (_bodyRenderers[i] != null)
                        _bodyRenderers[i].enabled = visible;
                }
            }
            ApplyBodyClarity();

            if (_visionConeRoot != null)
                _visionConeRoot.SetActive(phase == GhostPhase.Attack);

            ApplyEnvironmentLights(phase);
            if (_warningAudio != null)
            {
                if (phase == GhostPhase.Warning)
                {
                    if (!_warningAudio.isPlaying)
                        _warningAudio.Play();
                }
                else if (_warningAudio.isPlaying)
                {
                    _warningAudio.Stop();
                }
            }

            if (_stateLight == null)
                return;

            // 불 꺼진 집에서 몸 조명이 크면 귀신이 등불을 들고 다니는 꼴이 된다 — 반경·밝기는 설정에서 작게.
            _stateLight.range = _settings.StateLightRange;
            switch (phase)
            {
                case GhostPhase.Warning:
                    _stateLight.enabled = true;
                    _stateLight.color = new Color(1f, 0.55f, 0.12f);
                    break;

                case GhostPhase.Attack:
                    _stateLight.enabled = true;
                    _stateLight.color = new Color(1f, 0.15f, 0.12f);
                    _stateLight.intensity = _settings.AttackLightIntensity;
                    break;

                default:
                    _stateLight.enabled = false;
                    break;
            }
        }

        private void PulseWarningLight()
        {
            if (_stateLight == null || !_stateLight.enabled)
                return;

            // 심장 박동 연출(§10.3)의 시각 버전. 오디오 에셋이 나오면 소리를 얹는다.
            _stateLight.intensity = Mathf.Lerp(
                _settings.WarningLightMin,
                _settings.WarningLightMax,
                Mathf.PingPong(Time.time * 2.4f, 1f));
        }

        private void ApplyEnvironmentLights(GhostPhase phase)
        {
            IReadOnlyList<GhostAmbientLight> lights = GhostAmbientLight.Registry;
            bool warningOn = Mathf.PingPong(Time.time * 2.4f, 1f) >= 0.5f;
            bool attackFlicker = _settings != null && _settings.AttackRoomLightFlicker;
            Color attackColor = _settings != null ? _settings.AttackRoomLightColor : Color.white;
            float time = Time.time;
            for (int i = 0; i < lights.Count; i++)
            {
                GhostAmbientLight ambient = lights[i];
                if (ambient == null || ambient.Light == null)
                    continue;

                Light light = ambient.Light;
                switch (phase)
                {
                    case GhostPhase.Warning:
                        ambient.ApplyEnabled(ambient.BaseEnabled);
                        light.color = ambient.BaseColor;
                        light.intensity = warningOn ? ambient.BaseIntensity : 0f;
                        break;
                    case GhostPhase.Attack:
                        // 빨간 불 대신 일반 형광등 색(사용자 요청 2026-11-16).
                        light.color = attackColor;
                        if (attackFlicker)
                        {
                            // 어택 동안 천장등이 고장 난 형광등처럼 불규칙하게 끊긴다(사용자 요청 2026-11-14) — 꺼 둔 천장등도 켠다.
                            ambient.ApplyEnabled(true);
                            light.intensity = ambient.BaseIntensity * GhostAmbientLight.FlickerLevel(time,
                                ambient.FlickerSeed, _settings.AttackFlickerStepsPerSecond,
                                _settings.AttackFlickerOnChance, _settings.AttackFlickerMinLevel);
                        }
                        else
                        {
                            ambient.ApplyEnabled(ambient.BaseEnabled);
                            light.intensity = ambient.BaseIntensity;
                        }

                        break;
                    default:
                        // 어택이 끝나면 원래 켜짐 상태(Stage1 천장등은 기본 꺼짐)·색·밝기로 돌린다.
                        ambient.ApplyEnabled(ambient.BaseEnabled);
                        light.color = ambient.BaseColor;
                        light.intensity = ambient.BaseIntensity;
                        break;
                }
            }
        }

        private static AudioClip CreateHeartbeatClip()
        {
            const int sampleRate = 22050;
            float[] samples = new float[sampleRate];
            for (int i = 0; i < samples.Length; i++)
            {
                float time = i / (float)sampleRate;
                float first = HeartbeatPulse(time - 0.08f);
                float second = HeartbeatPulse(time - 0.36f) * 0.7f;
                samples[i] = first + second;
            }

            AudioClip clip = AudioClip.Create("GhostWarningHeartbeat", sampleRate, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float HeartbeatPulse(float time)
        {
            if (time < 0f || time > 0.18f)
                return 0f;

            return Mathf.Sin(2f * Mathf.PI * 68f * time) * Mathf.Exp(-time * 25f);
        }
    }
}
