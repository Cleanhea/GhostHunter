using System;
using System.Collections.Generic;
using GhostHunter.Gameplay.FurnitureDriver;
using GhostHunter.Gameplay.Lift;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Map;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Recovery;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GhostHunter.Gameplay.Furniture
{
    /// <summary>입 운반 기준 가구 상태 → docs/project/theft-system.md §3.</summary>
    public enum FurnitureState : byte
    {
        /// <summary>바닥에 놓여 있다. 물 수 있다.</summary>
        Idle,

        /// <summary>누군가의 입 안에 저장됐다 — 모든 피어에서 숨고 콜라이더·물리가 꺼진다.</summary>
        InMouth,

        /// <summary>누군가 한쪽을 입 밖에 물고 바닥에 끌고 있다(최대 용량보다 큰 가구).</summary>
        Dragged,
    }

    /// <summary>
    /// 가구 한 점의 입 운반 상태(물기 대상). 모든 변경은 서버에서만 일어나며 상태·운반자만 복제된다.
    /// 입 안 목록·용량·무게는 운반자의 <see cref="PlayerMouth"/> 가 들고, 이 컴포넌트는 가구 쪽 표현
    /// (숨김·끌림 물리·운반자 몸과의 충돌 끄기)을 맡는다. 끌림 물리는 서버 권위다(ADR-0010).
    /// 클래스·파일 이름은 프리팹 참조(GUID)를 지키려고 옛 이름을 그대로 쓴다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class FurnitureGrabTarget : NetworkBehaviour
    {
        public const ulong NoCarrier = ulong.MaxValue;
        private const byte StandaloneDeliveredFlag = 1;
        private const byte ExcludedFromDeliveryFlag = 2;

        private static readonly List<FurnitureGrabTarget> Registry = new();

        [SerializeField] private MouthCarrySettings _settings;

        [Header("입 운반 — 가구마다 직접 지정 (theft-system.md §5)")]
        [Tooltip("반출 구역에 넣어 포장·정산할 수 있는 가구인가. 리프트 본체처럼 운반만 하고 반출하지 않는 오브젝트만 끈다.")]
        [SerializeField] private bool _deliverable = true;

        [Tooltip("Auto: 크기로 자동 판정(점유 용량이 100을 넘으면 끌기). Mouth: 항상 입 안에 넣는다. Drag: 항상 한쪽을 물고 끈다.")]
        [SerializeField] private LootCarryMode _carryMode = LootCarryMode.Auto;

        [Tooltip("입 안 점유 용량. 0이면 콜라이더 경계 상자 부피로 자동 계산한다(1㎥당 250). Mouth 면 100을 넘지 않게 자른다.")]
        [SerializeField, Min(0)] private int _mouthCapacity;

        [Tooltip("무게 점수. -1이면 질량으로 자동 계산한다(1kg당 0.25점). 1점당 이동 속도 3% 감소, 최대 60%.")]
        [SerializeField, Min(-1)] private int _weight = -1;

        [Tooltip("반출했을 때의 가치($). 0이면 자동(용량 ≤25 $2, ≤50 $3, ≤100 $5, 끄는 가구 $10). 정신력 금액표의 2·3·5·10만 정신력이 오른다.")]
        [SerializeField, Min(0)] private int _price;

        private readonly NetworkVariable<FurnitureState> _state = new(FurnitureState.Idle);
        private readonly NetworkVariable<ulong> _carrier = new(NoCarrier);
        private readonly NetworkVariable<bool> _everCarried = new(false);

        // 끄는 동안 입에 문 점(가구 로컬). 클라이언트가 화면에서 이 점을 운반자 입에 맞춰 그린다.
        private readonly NetworkVariable<Vector3> _gripLocal = new(Vector3.zero);
        private readonly NetworkVariable<byte> _deliveryFlags = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly List<Collider> _carrierColliderScratch = new();
        private readonly List<Collider> _playerColliderScratch = new();

        private Rigidbody _rigidbody;
        private Collider[] _colliders;
        private Renderer[] _renderers;
        private FurnitureCollisionIgnoreSet _carrierIgnores;
        private RandomFurnitureItem _randomItem;
        private FurnitureDriverPoolItem _driverPoolItem;
        private FurnitureNetworkPhysics _physics;
        private NetworkTransform _networkTransform;
        private DetectionTargetMarker _detectionMarker;
        private PlayerMouth _dragMouth;
        private bool _isLift;

        // 서버 — 입에 매다는 관절. 운반자 입을 따라 움직이는 키네마틱 고정점에 문 점을 붙인다.
        private GameObject _anchorObject;
        private Rigidbody _anchorBody;
        private ConfigurableJoint _joint;
        private Vector3 _snapFrom;
        private float _dragStartedAt;
        private float _savedAngularDamping;

        public FurnitureState State => _state.Value;
        public ulong Carrier => _carrier.Value;
        public bool IsInMouth => _state.Value == FurnitureState.InMouth;
        public bool IsDragged => _state.Value == FurnitureState.Dragged;

        /// <summary>현재 스폰된 모든 운반 가능 가구 목록(반출·탐지 통합 집계용).</summary>
        public static IReadOnlyList<FurnitureGrabTarget> All => Registry;

        /// <summary>프리팹 설정상 반출 가능한 가구인가(리프트 본체는 항상 제외).</summary>
        public bool IsConfiguredDeliverable => _deliverable && !_isLift;

        /// <summary>랜덤 풀·분해 풀에 속하지 않고 방에 직접 배치된 독립 가구인가.</summary>
        public bool IsStandaloneFurniture => _randomItem == null && _driverPoolItem == null;

        /// <summary>미선택 방 프리셋 전시 가구 등 이번 스테이지 반출 집계에서 제외된 가구인가.</summary>
        public bool IsExcludedFromDelivery => (_deliveryFlags.Value & ExcludedFromDeliveryFlag) != 0;

        /// <summary>이미 반출 구역에서 포장이 완료된 가구인가.</summary>
        public bool IsDelivered
        {
            get
            {
                if (_randomItem != null)
                    return _randomItem.IsDelivered;
                if (_driverPoolItem != null)
                    return _driverPoolItem.IsDelivered;
                return IsSpawned && (_deliveryFlags.Value & StandaloneDeliveredFlag) != 0;
            }
        }

        /// <summary>이번 스테이지에서 반출 대상(전체 반출 가능 가구 수 집계)에 포함되는가.</summary>
        public bool IsDeliverable
        {
            get
            {
                if (!IsSpawned || !IsConfiguredDeliverable || IsExcludedFromDelivery)
                    return false;
                if (_randomItem != null)
                    return _randomItem.IsDeliverable;
                if (_driverPoolItem != null)
                    return _driverPoolItem.IsDeliverable;
                return IsDelivered || _physics == null || !_physics.IsStowed;
            }
        }

        /// <summary>지금 맵에 놓여 있어 반출·탐지할 수 있는 상태인가(파손·보관·반출 완료 제외).</summary>
        public bool CanDeliverNow =>
            IsDeliverable
            && !IsDelivered
            && (_physics == null || (!_physics.IsBroken && !_physics.IsStowed))
            && (_randomItem == null || _randomItem.IsPresent)
            && (_driverPoolItem == null || _driverPoolItem.IsActive);

        /// <summary>끄는 동안 입에 문 점의 현재 월드 위치(보간된 트랜스폼 기준).</summary>
        public Vector3 GripWorldPosition => transform.TransformPoint(_gripLocal.Value);

        /// <summary>서버 — 문 점의 현재 물리 속도(선속도 + 회전). 클라이언트는 0.</summary>
        public Vector3 ServerGripWorldVelocity =>
            IsServer && _rigidbody != null && !_rigidbody.isKinematic
                ? _rigidbody.GetPointVelocity(GripWorldPosition)
                : Vector3.zero;

        /// <summary>물리 질량(kg). 플레이어 끌림 반작용의 질량비에 쓴다.</summary>
        public float PhysicsMass =>
            _rigidbody != null
                ? _rigidbody.mass
                : (_physics != null && _physics.Definition != null ? _physics.Definition.Mass : 1f);

        /// <summary>회전이 풀려 한쪽 끝을 들어 올려 끌 수 있는가(리프트 본체는 회전 고정이라 false).</summary>
        public bool CanPivot =>
            _rigidbody != null
            && (_rigidbody.constraints & RigidbodyConstraints.FreezeRotation) != RigidbodyConstraints.FreezeRotation;

        /// <summary>이번 스테이지에서 한 번이라도 물렸는가. 튜토리얼 안내·호스트 이전 기록이 읽는다.</summary>
        public bool HasBeenCarried => _everCarried.Value;

        /// <summary>서버 전용 — 마지막으로 이 가구를 물었던 플레이어. 반출 정산(정신력·"+ n$")을 받을 사람이다.</summary>
        public ulong LastCarrierClientId { get; private set; } = NoCarrier;

        public MouthCarrySettings Settings => _settings;

        /// <summary>이 가구에 지정된 운반 방식(Auto 면 크기로 판정).</summary>
        public LootCarryMode CarryMode => _carryMode;
        public event Action<FurnitureState, FurnitureState> StateChanged;

        /// <summary>
        /// 서버 전용 — 플레이어(client id)가 가구를 만졌다: 물기 시작 또는 드라이버 분해.
        /// 인커 명령 'DON'T TOUCH THE FURNITURE' 위반 판정이 듣는다(사용자 요청 2026-11-15).
        /// </summary>
        public static event Action<GameObject, ulong> ServerTouchedByPlayer;

        /// <summary>서버 — 플레이어가 가구를 만진 것으로 알린다(물기 외의 경로·테스트).</summary>
        internal static void ServerNotifyTouched(GameObject furniture, ulong clientId)
            => ServerTouchedByPlayer?.Invoke(furniture, clientId);

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _carrierIgnores = new FurnitureCollisionIgnoreSet(_colliders);
            _randomItem = GetComponent<RandomFurnitureItem>();
            _driverPoolItem = GetComponent<FurnitureDriverPoolItem>();
            _physics = GetComponent<FurnitureNetworkPhysics>();
            _networkTransform = GetComponent<NetworkTransform>();
            _detectionMarker = GetComponent<DetectionTargetMarker>();
            _isLift = GetComponent<LiftController>() != null;
        }

        /// <summary>
        /// 씬 풀 재배치 컴포넌트(랜덤 가구 또는 가구용 멀티 드라이버 부품/큰 가구)가 있다면
        /// 배치·활성화된 상태인지 확인한다. 둘 다 없으면 원래부터 항상 배치된 일반 가구다.
        /// </summary>
        private bool IsPlacementReady =>
            !IsDelivered
            && (_physics == null || (!_physics.IsBroken && !_physics.IsStowed))
            && (_randomItem == null || _randomItem.IsPresent)
            && (_driverPoolItem == null || _driverPoolItem.IsActive);

        public override void OnNetworkSpawn()
        {
            Registry.Add(this);
            _state.OnValueChanged += HandleStateValueChanged;
            _carrier.OnValueChanged += HandleCarrierChanged;
            _deliveryFlags.OnValueChanged += HandleDeliveryFlagsChanged;
            if (IsServer && !StageRecoveryGate.Restoring)
                _deliveryFlags.Value = 0;
            RefreshCarrierCollisionIgnore();
            ApplyStandaloneDeliveryPresentation();
            RefreshDetectionMarker();
        }

        public override void OnNetworkDespawn()
        {
            Registry.Remove(this);
            _state.OnValueChanged -= HandleStateValueChanged;
            _carrier.OnValueChanged -= HandleCarrierChanged;
            _deliveryFlags.OnValueChanged -= HandleDeliveryFlagsChanged;
            _dragMouth = null;
            DestroyDragJoint();
            _carrierIgnores.ClearImmediately();
            if (_detectionMarker != null)
                _detectionMarker.SetTargetActive(false);
        }

        public override void OnDestroy()
        {
            DestroyDragJoint();
            _carrierIgnores?.ClearImmediately();
            base.OnDestroy();
        }

        private void FixedUpdate()
        {
            // 모든 피어 — 끌기가 끝난 운반자와의 충돌을 떨어지는 대로 다시 켠다.
            if (!_carrierIgnores.IsEmpty)
                _carrierIgnores.Tick();

            if (IsServer && _state.Value == FurnitureState.Dragged)
                ServerStepDrag();
        }

        // ── 크기·무게·가치 ──

        /// <summary>
        /// 이 가구의 점유 용량·무게 점수·가치·끌기 강제 여부. 이 프리팹에 직접 지정한 값(운반 방식·용량·무게·가치)이 먼저이고,
        /// 지정하지 않은 것만 콜라이더 경계 상자 부피와 질량으로 계산한다([TEMP], theft-system.md §5).
        /// 모든 피어가 같은 값을 얻는다(콜라이더가 꺼져 있어도 정의로 잰다).
        /// </summary>
        public LootMetrics Metrics
        {
            get
            {
                FurnitureDefinition definition = _physics != null ? _physics.Definition : null;
                int mouth = _settings != null ? _settings.MouthCapacity : 100;
                int autoCapacity = _mouthCapacity > 0
                    ? _mouthCapacity
                    : LootRules.CapacityFromVolume(
                        LootRules.MeasureVolume(transform, _colliders),
                        _settings != null ? _settings.CapacityPerCubicMeter : 250f,
                        _settings != null ? _settings.MinimumCapacity : 1);
                float mass = definition != null ? definition.Mass : (_rigidbody != null ? _rigidbody.mass : 1f);
                int autoWeight = LootRules.WeightFromMass(mass, _settings != null ? _settings.WeightPerKilogram : 0.25f);
                return LootRules.ResolveFurniture(_carryMode, _mouthCapacity, _weight, _price, autoCapacity, autoWeight, mouth,
                    _settings != null ? _settings.PriceTwoMaxCapacity : 25,
                    _settings != null ? _settings.PriceThreeMaxCapacity : 50);
            }
        }

        /// <summary>가구 내구도 0~100(내구도 컴포넌트가 없으면 100). 모든 피어가 같은 값을 본다.</summary>
        public int Durability => _physics != null ? _physics.Durability : LootRules.FullDurability;

        /// <summary>지금 반출하면 받는 금액 = 원가 × 내구도%(2026-12-11 사용자 확정).</summary>
        public int CurrentValue => LootRules.DurabilityScaledPrice(Metrics.Price, Durability);

        /// <summary>서버 — 내구도를 정해진 양만큼 깎는다(피격으로 억지로 뱉음 등). 실제로 깎인 양.</summary>
        public int ServerApplyDurabilityLoss(int amount)
            => _physics != null ? _physics.ServerApplyDirectDamage(amount) : 0;

        /// <summary>
        /// 점에서 이 가구의 켜진 콜라이더 표면까지의 최단 거리(점이 콜라이더 안이면 0). 켜진 콜라이더가 없으면 바디 위치까지 잰다.
        /// 피벗이 아니라 표면 기준이라야 침대·소파·리프트처럼 큰 가구가 '눈에는 닿는데 피벗이 멀다'는 이유로 거부되지 않는다.
        /// </summary>
        public float DistanceToSurface(Vector3 point) => (ClosestSurfacePoint(point) - point).magnitude;

        /// <summary>점에서 가장 가까운 켜진 콜라이더 표면 위의 점. 켜진 콜라이더가 없으면 바디 위치.</summary>
        public Vector3 ClosestSurfacePoint(Vector3 point)
        {
            float bestSqr = float.PositiveInfinity;
            Vector3 best = _rigidbody != null ? _rigidbody.position : transform.position;
            if (_colliders != null)
            {
                foreach (Collider part in _colliders)
                {
                    if (part == null || !part.enabled || part.isTrigger)
                        continue;

                    // 볼록하지 않은 MeshCollider 는 ClosestPoint 를 지원하지 않는다 — 경계 상자로 갈음한다(관대한 쪽).
                    Vector3 closest = part is MeshCollider { convex: false }
                        ? part.bounds.ClosestPoint(point)
                        : part.ClosestPoint(point);
                    float sqr = (closest - point).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = closest;
                    }
                }
            }

            return best;
        }

        /// <summary>지금 물 수 있는가 — 배치돼 있고 아무도 물고 있지 않다.</summary>
        public bool CanBite => IsSpawned && IsPlacementReady && _state.Value == FurnitureState.Idle;

        // ── 서버 상태 전이 ──

        /// <summary>서버 — 입 안에 저장한다. 가구는 모든 피어에서 숨는다.</summary>
        public bool ServerEnterMouth(ulong clientId)
        {
            if (!IsServer || !CanBite)
                return false;

            BeginCarry(clientId, FurnitureState.InMouth);
            if (_rigidbody != null && !_rigidbody.isKinematic)
            {
                _rigidbody.linearVelocity = Vector3.zero;
                _rigidbody.angularVelocity = Vector3.zero;
            }
            _physics?.RefreshPresentation();
            return true;
        }

        /// <summary>서버 — 한쪽(<paramref name="worldGrip"/>, 보통 조준한 표면 점)을 입 밖에 물고 끌기 시작한다.</summary>
        public bool ServerBeginDrag(ulong clientId, Vector3 worldGrip, PlayerMouth mouth)
        {
            if (!IsServer || !CanBite || mouth == null)
                return false;

            _gripLocal.Value = transform.InverseTransformPoint(worldGrip);
            _dragMouth = mouth;
            BeginCarry(clientId, FurnitureState.Dragged);
            ServerCreateDragJoint(worldGrip);
            return true;
        }

        private void BeginCarry(ulong clientId, FurnitureState state)
        {
            _carrier.Value = clientId;
            _state.Value = state;
            _everCarried.Value = true;
            LastCarrierClientId = clientId;
            ServerNotifyTouched(gameObject, clientId);
        }

        /// <summary>서버 — 끌던 가구를 놓는다(R 또는 놓침). 운반자 입 기록도 함께 지운다.</summary>
        public void ServerReleaseDrag()
        {
            if (!IsServer || _state.Value != FurnitureState.Dragged)
                return;

            PlayerMouth mouth = _dragMouth;
            _dragMouth = null;
            SetIdle();
            mouth?.ServerNotifyDragEnded(NetworkObjectId);
        }

        /// <summary>
        /// 서버 — 입 안의 가구를 <paramref name="position"/> 에 꺼내 <paramref name="velocity"/> 로 내보낸다(뱉기).
        /// 입 안 목록에서 빼는 것은 부른 쪽(<see cref="PlayerMouth"/>)이 한다.
        /// </summary>
        public bool ServerSpitOut(Vector3 position, Quaternion rotation, Vector3 velocity, ulong spitterClientId)
        {
            if (!IsServer || _state.Value != FurnitureState.InMouth)
                return false;

            SetIdle();
            LastCarrierClientId = spitterClientId;
            _physics?.RefreshPresentation();
            Teleport(position, rotation);
            if (_rigidbody != null && !_rigidbody.isKinematic)
            {
                _rigidbody.linearVelocity = velocity;
                _rigidbody.angularVelocity = Vector3.zero;
                _rigidbody.WakeUp();
            }
            return true;
        }

        /// <summary>서버 — 호스트 이전 스냅샷의 '한 번이라도 물렸는가' 기록을 되살린다(튜토리얼 안내 진행).</summary>
        public void ServerRestoreCarryRecord(bool carried)
        {
            if (IsServer && IsSpawned)
                _everCarried.Value = carried;
        }

        /// <summary>서버 — 미선택 방 프리셋 전시 가구 등 이번 판 반출·탐지 대상 제외 여부를 설정한다.</summary>
        public void ServerSetExcludedFromDelivery(bool excluded)
        {
            if (!IsServer || !IsSpawned)
                return;
            byte next = excluded
                ? (byte)(_deliveryFlags.Value | ExcludedFromDeliveryFlag)
                : (byte)(_deliveryFlags.Value & ~ExcludedFromDeliveryFlag);
            if (_deliveryFlags.Value != next)
                _deliveryFlags.Value = next;
            RefreshDetectionMarker();
        }

        /// <summary>
        /// 서버 — 반출 구역에 들어온 반출 가능 가구를 한 번만 완료 처리한다(랜덤 풀·분해 풀·독립 배치 가구 통합).
        /// 물고 있던 플레이어를 해제하고 맵에서 숨긴다.
        /// </summary>
        public bool ServerCompleteDelivery()
        {
            if (_randomItem != null)
                return _randomItem.ServerCompleteDelivery();
            if (_driverPoolItem != null)
                return _driverPoolItem.ServerCompleteDelivery();

            if (!IsServer || !CanDeliverNow || !FurnitureDeliveryZone.Contains(transform.position))
                return false;

            ServerResetForPool();
            _deliveryFlags.Value |= StandaloneDeliveredFlag;
            if (_physics != null)
                _physics.ServerStow();
            else
                ApplyStandaloneDeliveryPresentation();
            RefreshDetectionMarker();
            return true;
        }

        /// <summary>서버 — 호스트 이전 스냅샷에서 이미 반출 완료된 독립 배치 가구 상태를 복원한다.</summary>
        public void ServerRestoreStandaloneDelivered()
        {
            if (!IsServer || !IsSpawned || !IsStandaloneFurniture)
                return;

            ServerResetForPool();
            _deliveryFlags.Value |= StandaloneDeliveredFlag;
            if (_physics != null)
                _physics.ServerStow();
            else
                ApplyStandaloneDeliveryPresentation();
            RefreshDetectionMarker();
        }

        /// <summary>
        /// 반출 가능 상태와 입 안 숨김 여부에 맞춰 탐지(Q) 마커를 동기화한다.
        /// 프리팹에 마커가 없어도 처음 반출 가능 상태가 될 때 자동으로 붙인다.
        /// </summary>
        public void RefreshDetectionMarker()
        {
            bool active = CanDeliverNow && !IsInMouth;
            if (active && _detectionMarker == null)
            {
                if (!TryGetComponent(out _detectionMarker))
                    _detectionMarker = gameObject.AddComponent<DetectionTargetMarker>();
            }
            if (_detectionMarker != null)
                _detectionMarker.SetTargetActive(active);
        }

        /// <summary>서버 — 운반자가 죽거나 나갔다. 끌던 가구는 놓는다(입 안 가구는 <see cref="PlayerMouth"/> 가 뱉어 낸다).</summary>
        public void ServerForceRelease(ulong clientId)
        {
            if (IsServer && _carrier.Value == clientId && _state.Value == FurnitureState.Dragged)
                ServerReleaseDrag();
        }

        /// <summary>
        /// 서버에서 풀로 돌려보내거나(반출·분해·보관) 개발 리셋하기 전에 운반 상태를 초기화한다.
        /// 누군가의 입 안이었다면 그 입 목록에서도 지운다.
        /// </summary>
        public void ServerResetForPool()
        {
            if (!IsServer || !IsSpawned || _state.Value == FurnitureState.Idle)
                return;

            ulong carrier = _carrier.Value;
            bool wasDragged = _state.Value == FurnitureState.Dragged;
            _dragMouth = null;
            SetIdle();
            PlayerMouth mouth = PlayerMouth.ServerFind(NetworkManager, carrier);
            if (mouth == null)
                return;
            if (wasDragged)
                mouth.ServerNotifyDragEnded(NetworkObjectId);
            else
                mouth.ServerForget(LootKind.Furniture, NetworkObjectId);
        }

        private void SetIdle()
        {
            DestroyDragJoint();
            _carrier.Value = NoCarrier;
            _state.Value = FurnitureState.Idle;
            _physics?.RefreshPresentation();
        }

        private void Teleport(Vector3 position, Quaternion rotation)
        {
            if (_networkTransform != null && _networkTransform.IsSpawned)
                _networkTransform.Teleport(position, rotation, transform.localScale);
            if (_rigidbody != null)
                RoomPreset.TeleportBody(_rigidbody, position, rotation);
            else
                transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// 서버 — 문 점을 입에 매다는 관절을 만든다. 운반자 입을 따라가는 키네마틱 고정점(스테이지 씬의 숨은 오브젝트)에
        /// <see cref="ConfigurableJoint"/> 로 문 점을 붙인다. 위치는 단단한 구동(질량 비례)으로 붙고 회전은 자유라, 가구는 문 점에
        /// 매달린 채 무게중심이 아래로 처지고 나머지 끝은 바닥에 끌린다. 고정점은 물린 점에서 시작해 <see cref="MouthCarrySettings.DragSnapSeconds"/>
        /// 동안 입까지 당겨 올라온다. 회전이 고정된 몸(리프트 본체)은 들어 올리지 않고 수평으로만 끈다.
        /// </summary>
        private void ServerCreateDragJoint(Vector3 worldGrip)
        {
            DestroyDragJoint();
            if (_rigidbody == null || _settings == null)
                return;

            _anchorObject = new GameObject($"MouthAnchor_{NetworkObjectId}");
            if (gameObject.scene.IsValid())
                SceneManager.MoveGameObjectToScene(_anchorObject, gameObject.scene);
            _anchorObject.transform.position = worldGrip;
            _anchorBody = _anchorObject.AddComponent<Rigidbody>();
            _anchorBody.isKinematic = true;
            _anchorBody.useGravity = false;

            float mass = _rigidbody.mass;
            float spring = _settings.DragStiffness * mass;
            float damper = 2f * Mathf.Sqrt(_settings.DragStiffness) * _settings.DragDampingRatio * mass;
            var horizontalDrive = new JointDrive
            {
                positionSpring = spring,
                positionDamper = damper,
                maximumForce = _settings.DragMaxAcceleration * mass,
            };
            // 수직 상한은 중력(9.81)보다 작게 둔다 — 바닥에 한쪽을 댄 채 문 끝만 들 수 있고, 난간 밖으로 빠지면 아래로 떨어지며 플레이어를 당긴다.
            var verticalDrive = new JointDrive
            {
                positionSpring = spring,
                positionDamper = damper,
                maximumForce = _settings.DragVerticalMaxAcceleration * mass,
            };

            // 관절을 회전하지 않는 고정점(_anchorObject, 항상 Quaternion.identity) 쪽에 달아야
            // xDrive/yDrive/zDrive 가 가구가 기울거나 뒤집혀도 항상 월드 수평/수직 축을 유지한다.
            _joint = _anchorObject.AddComponent<ConfigurableJoint>();
            _joint.autoConfigureConnectedAnchor = false;
            _joint.connectedBody = _rigidbody;
            _joint.anchor = Vector3.zero;
            _joint.connectedAnchor = _gripLocal.Value;
            _joint.enableCollision = false;
            _joint.xMotion = ConfigurableJointMotion.Free;
            _joint.yMotion = ConfigurableJointMotion.Free;
            _joint.zMotion = ConfigurableJointMotion.Free;
            _joint.angularXMotion = ConfigurableJointMotion.Free;
            _joint.angularYMotion = ConfigurableJointMotion.Free;
            _joint.angularZMotion = ConfigurableJointMotion.Free;
            _joint.xDrive = horizontalDrive;
            _joint.zDrive = horizontalDrive;
            _joint.yDrive = CanPivot ? verticalDrive : new JointDrive();

            _savedAngularDamping = _rigidbody.angularDamping;
            _rigidbody.angularDamping = Mathf.Max(_savedAngularDamping, _settings.DragAngularDamping);
            _snapFrom = worldGrip;
            _dragStartedAt = Time.time;
            _rigidbody.WakeUp();
        }

        private void DestroyDragJoint()
        {
            bool hadJoint = _joint != null;
            if (_joint != null)
                Destroy(_joint);
            if (_anchorObject != null)
                Destroy(_anchorObject);
            _joint = null;
            _anchorObject = null;
            _anchorBody = null;
            if (hadJoint && _rigidbody != null)
                _rigidbody.angularDamping = _savedAngularDamping;
        }

        /// <summary>
        /// 서버 끌기 — 고정점을 운반자 입으로 옮긴다(물린 직후에는 문 점에서 입까지 부드럽게).
        /// 거리 벌어짐으로 자동 해제하지 않는다 — 플레이어 쪽 <see cref="Player.DragTether"/> 가 가구 물리에 맞춰 플레이어를 당겨 온다.
        /// </summary>
        private void ServerStepDrag()
        {
            if (_settings == null || _rigidbody == null)
                return;

            if (_dragMouth == null || !_dragMouth.IsSpawned)
                _dragMouth = PlayerMouth.ServerFind(NetworkManager, _carrier.Value);
            if (_dragMouth == null || _joint == null || _anchorBody == null)
            {
                ServerReleaseDrag();
                return;
            }

            float snap = _settings.DragSnapSeconds;
            float t = snap > 0f ? Mathf.Clamp01((Time.time - _dragStartedAt) / snap) : 1f;
            Vector3 target = DragAnchorTarget(_snapFrom, _dragMouth.MouthAnchor, t);
            _anchorBody.MovePosition(target);
            _rigidbody.WakeUp();
        }

        /// <summary>물린 직후 고정점 위치 — 문 점에서 입까지 부드럽게(smoothstep) 당긴다. 순수 함수(테스트용).</summary>
        internal static Vector3 DragAnchorTarget(Vector3 bitePoint, Vector3 mouth, float t)
            => Vector3.Lerp(bitePoint, mouth, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));

        // ── 표현 ──

        private void HandleStateValueChanged(FurnitureState previous, FurnitureState current)
        {
            _physics?.RefreshPresentation();
            RefreshCarrierCollisionIgnore();
            RefreshDetectionMarker();
            StateChanged?.Invoke(previous, current);
        }

        private void HandleCarrierChanged(ulong previous, ulong current) => RefreshCarrierCollisionIgnore();

        private void HandleDeliveryFlagsChanged(byte previous, byte current)
        {
            ApplyStandaloneDeliveryPresentation();
            RefreshDetectionMarker();
        }

        private void ApplyStandaloneDeliveryPresentation()
        {
            if (!IsStandaloneFurniture || _physics != null || !IsDelivered)
                return;

            if (_renderers != null)
            {
                for (int i = 0; i < _renderers.Length; i++)
                    if (_renderers[i] != null)
                        _renderers[i].enabled = false;
            }
            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                    if (_colliders[i] != null)
                        _colliders[i].enabled = false;
            }
            if (_rigidbody != null)
            {
                _rigidbody.isKinematic = true;
                _rigidbody.detectCollisions = false;
            }
        }

        /// <summary>끌기 중 충돌을 끈(또는 다시 켜기를 기다리는) 운반자 콜라이더인가.</summary>
        internal bool IsIgnoringCarrierCollider(Collider other)
            => _carrierIgnores != null && _carrierIgnores.Contains(other);

        /// <summary>
        /// 끄는 동안에는 운반자 몸과 가구의 충돌을 끈다 — 입에 매달린 가구가 몸에 밀려 덜컹거리지 않고, 각 클라이언트에서
        /// 자기 캐릭터가 키네마틱 가구 사본에 막히지 않는다. 상태와 운반자가 모든 피어에 복제되므로 각 피어가 같은 판단을 한다.
        /// </summary>
        private void RefreshCarrierCollisionIgnore()
        {
            if (_carrierIgnores == null)
                return;

            _carrierColliderScratch.Clear();
            if (_state.Value == FurnitureState.Dragged)
            {
                NetworkObject player = FindPlayerObject(_carrier.Value);
                if (player != null)
                {
                    _playerColliderScratch.Clear();
                    player.GetComponentsInChildren(_playerColliderScratch);
                    foreach (Collider part in _playerColliderScratch)
                    {
                        if (!part.isTrigger)
                            _carrierColliderScratch.Add(part);
                    }
                }
            }

            for (int i = _carrierIgnores.Ignored.Count - 1; i >= 0; i--)
            {
                Collider ignored = _carrierIgnores.Ignored[i];
                if (!_carrierColliderScratch.Contains(ignored))
                    _carrierIgnores.Release(ignored);
            }

            foreach (Collider part in _carrierColliderScratch)
                _carrierIgnores.Ignore(part);
        }

        /// <summary>
        /// 운반자의 플레이어 오브젝트. 클라이언트-서버 구조에서 <c>GetPlayerNetworkObject</c>는 서버만 남의 것을 주므로
        /// 클라이언트는 스폰 목록에서 찾는다(운반자가 바뀔 때만 부른다).
        /// </summary>
        private NetworkObject FindPlayerObject(ulong clientId)
        {
            if (clientId == NoCarrier || NetworkManager == null)
                return null;

            if (IsServer)
            {
                return NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client)
                    ? client.PlayerObject
                    : null;
            }

            if (NetworkManager.SpawnManager == null)
                return null;

            foreach (NetworkObject spawned in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (spawned != null && spawned.IsPlayerObject && spawned.OwnerClientId == clientId)
                    return spawned;
            }

            return null;
        }
    }
}
