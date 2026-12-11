using System.Collections.Generic;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Map;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Recovery;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace GhostHunter.Gameplay.FurnitureDriver
{
    /// <summary>
    /// 가구용 멀티 드라이버가 다루는 씬 배치 오브젝트 하나 — 분해 가능한 큰 가구 인스턴스이거나
    /// 분해로 나오는 작은 부품 인스턴스다. 둘 다 같은 방식(활성/비활성 토글 + 재배치)으로 다룬다:
    /// <c>GhostHunter.Gameplay.Map.RandomFurnitureItem</c>이 쓰는 "런타임 스폰 없이 씬 풀을
    /// 서버가 재배치" 패턴을 그대로 따른다 → ADR-0009, docs/architecture/furniture-multidriver.md.
    ///
    /// <para><see cref="PoolKey"/>는 역할에 따라 두 가지 의미를 가진다 — 큰 가구 인스턴스면
    /// <see cref="FurnitureDisassemblyRecipe.LargeFurnitureId"/>, 부품 인스턴스면 부품 ID
    /// (<see cref="FurniturePartRequirement.PartId"/>). 어느 쪽이든 씬에 미리 배치되어 있고,
    /// 서버가 활성화(<see cref="ServerActivate"/>)·비활성화(<see cref="ServerDeactivate"/>)만
    /// 한다 — 새로 스폰하지 않는다.</para>
    ///
    /// <para><b>목표 가구</b>(MD-3, 2026-11-03 사용자 확정) — 분해 가능한 큰 가구는 스테이지 시작 때
    /// <see cref="FurnitureSpawnController"/>가 집 안의 것 중 설정 개수만큼 골라 목표로 지정한다.
    /// 짐더미든 온전한 모양이든 반출 구역에 들어오면 반출 완료다. 플래그는 <see cref="RandomFurnitureItem"/>과 같은 뜻이다.</para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(Rigidbody))]
    [RequireComponent(typeof(FurnitureNetworkPhysics))]
    public sealed class FurnitureDriverPoolItem : NetworkBehaviour
    {
        private const byte TargetFlag = 1;
        private const byte DeliveredFlag = 2;

        private static readonly List<FurnitureDriverPoolItem> Registry = new();

        [SerializeField] private string _poolKey = "";

        [Tooltip("이미 방에 배치되어 처음부터 보이고 사용 가능해야 하는 실제 가구면 켠다. " +
            "분해로 나중에 활성화될 부품/조립 대기용 사본은 꺼둔 채로 둔다.")]
        [SerializeField] private bool _startActive;

        private readonly NetworkVariable<bool> _active = new(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<byte> _workState = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private FurnitureNetworkPhysics _physics;
        private DetectionTargetMarker _detectionMarker;

        private NetworkTransform _networkTransform;
        private Rigidbody _body;
        private FurnitureGrabTarget _grabTarget;
        private FurnitureBundle _bundle;
        private Renderer[] _renderers;
        private Collider[] _colliders;
        private bool[] _rendererEnabled;
        private bool[] _colliderEnabled;

        public string PoolKey => _poolKey;
        public bool IsActive => IsSpawned && _active.Value && !IsBroken;
        public bool IsBroken => _physics != null && _physics.IsBroken;
        public int Durability => _physics != null ? _physics.Durability : FurnitureNetworkPhysics.FullDurability;

        /// <summary>분해되어 짐더미 형태인가(§4.1). 짐더미는 다시 분해할 수 없다.</summary>
        public bool IsBundled => _bundle != null && _bundle.IsBundled;

        /// <summary>짐더미 형태를 가진 큰 가구인가 — 분해 대상이 될 수 있는 조건.</summary>
        public bool CanBundle => _bundle != null && _bundle.IsReady;

        /// <summary>등록된 전체 인스턴스(서버·클라이언트 모두 스폰된 것). 여러 씬의 것이 섞일 수 있다.</summary>
        public static IReadOnlyList<FurnitureDriverPoolItem> All => Registry;

        /// <summary>이번 스테이지의 목표 가구로 지정됐는가. 배치 메타데이터를 유지한다.</summary>
        public bool IsAssignedWorkTarget => IsSpawned && (_workState.Value & TargetFlag) != 0;
        /// <summary>반출 구역에서 포장 완료됐는가.</summary>
        public bool IsDelivered => IsSpawned && (_workState.Value & DeliveredFlag) != 0;
        /// <summary>분해 가능한 큰 가구 중 맵에 배치됐거나 이미 반출된 가구인가(부품·비활성 예비본·부활방 보관 제외).</summary>
        public bool IsDeliverable => IsSpawned && CanBundle && (_active.Value || IsDelivered)
            && (IsDelivered || _physics == null || !_physics.IsStowed)
            && (_grabTarget == null || _grabTarget.IsConfiguredDeliverable);
        /// <summary>아직 반출할 수 있는 활성 가구인가(맵에 있고 파손·반출 전).</summary>
        public bool IsWorkTarget => IsDeliverable && !IsDelivered && IsActive;

        private void Awake()
        {
            _physics = GetComponent<FurnitureNetworkPhysics>();
            _bundle = GetComponent<FurnitureBundle>();
        }

        /// <summary>
        /// 서버 전용 — 큰 가구를 짐더미로 바꾼다(§4.1). 짐더미는 이 오브젝트가 모양만 바꾼 것이라
        /// 무게·명칭(<see cref="PoolKey"/>)·내구도가 그대로다.
        /// </summary>
        public bool ServerConvertToBundle(float dropHeight) =>
            IsServer && IsSpawned && IsActive && _bundle != null && _bundle.ServerConvert(dropHeight);

        /// <summary>서버 전용 — 맵에 놓인 큰 가구를 이번 스테이지의 목표 가구로 지정한다.</summary>
        public bool ServerAssignWorkTarget()
        {
            if (!IsServer || !IsActive || !CanBundle || IsAssignedWorkTarget)
                return false;
            _workState.Value = TargetFlag;
            RefreshTargetVisibility();
            return true;
        }

        /// <summary>
        /// 서버 전용 — 반출 구역에 들어온 목표 가구를 한 번만 완료 처리한다. 짐더미든 온전한 모양이든 같다.
        /// 잡고 있던 플레이어를 놓게 하고 숨긴다. 정산 집계를 위해 목표 플래그는 남긴다.
        /// </summary>
        public bool ServerCompleteDelivery()
        {
            if (!IsServer || !IsWorkTarget || !FurnitureDeliveryZone.Contains(transform.position))
                return false;
            _workState.Value |= DeliveredFlag;
            ServerDeactivate();
            return true;
        }

        public override void OnNetworkSpawn()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
            _rendererEnabled = new bool[_renderers.Length];
            _colliderEnabled = new bool[_colliders.Length];
            for (int i = 0; i < _renderers.Length; i++)
                _rendererEnabled[i] = _renderers[i].enabled;
            for (int i = 0; i < _colliders.Length; i++)
                _colliderEnabled[i] = _colliders[i].enabled;

            _networkTransform = GetComponent<NetworkTransform>();
            _body = GetComponent<Rigidbody>();
            _grabTarget = GetComponent<FurnitureGrabTarget>();

            _active.OnValueChanged += HandleActiveChanged;
            _workState.OnValueChanged += HandleWorkStateChanged;
            if (IsServer && !StageRecoveryGate.Restoring)
            {
                _active.Value = _startActive;
                _workState.Value = 0;
            }
            ApplyPresentation(_active.Value);
            RefreshTargetVisibility();
            Registry.Add(this);
        }

        public override void OnNetworkDespawn()
        {
            _active.OnValueChanged -= HandleActiveChanged;
            _workState.OnValueChanged -= HandleWorkStateChanged;
            Registry.Remove(this);
            if (_detectionMarker != null)
                _detectionMarker.SetTargetActive(false);
        }

        /// <summary>
        /// 서버 전용 — 지정한 풀 키의 비활성(대기 중) 인스턴스를 하나 찾는다. 분해가 부품을 꺼내거나
        /// 조립이 완성된 큰 가구를 꺼낼 때 쓴다. 어떤 개체인지는 규칙 2에 따라 구분하지 않으므로
        /// 먼저 찾은 것을 그대로 쓴다. 반출된 목표 가구는 숨겨져 있어도 다시 꺼내지 않는다.
        /// </summary>
        public static bool TryFindInactive(string poolKey, out FurnitureDriverPoolItem item)
        {
            foreach (FurnitureDriverPoolItem candidate in Registry)
            {
                if (candidate != null && candidate.IsSpawned && candidate.PoolKey == poolKey
                    && !candidate.IsActive && !candidate.IsBroken && !candidate.IsDelivered)
                {
                    item = candidate;
                    return true;
                }
            }
            item = null;
            return false;
        }

        /// <summary>에디터 설치 도구가 풀 키(큰 가구 종류 또는 부품 ID)를 지정한다.</summary>
        public void Configure(string poolKey) => _poolKey = poolKey;

        public StageRecoverySnapshot.PoolFurnitureState CaptureStageState(string path)
        {
            return new StageRecoverySnapshot.PoolFurnitureState
            {
                Path = path,
                PoolKey = _poolKey,
                Active = _active.Value,
                Position = transform.position,
                Rotation = transform.rotation,
                LinearVelocity = _body != null ? _body.linearVelocity : Vector3.zero,
                AngularVelocity = _body != null ? _body.angularVelocity : Vector3.zero,
                Durability = Durability,
                Bundled = IsBundled,
                WorkState = _workState.Value,
            };
        }

        public bool ServerRestoreStageState(StageRecoverySnapshot.PoolFurnitureState state)
        {
            if (!IsServer || !IsSpawned || _networkTransform == null
                || !_networkTransform.IsSpawned || state.PoolKey != _poolKey)
                return false;
            _grabTarget?.ServerResetForPool();
            _networkTransform.Teleport(state.Position, state.Rotation, transform.localScale);
            RoomPreset.TeleportBody(_body, state.Position, state.Rotation);
            _active.Value = state.Active;
            _workState.Value = state.WorkState;
            _bundle?.ServerSetBundled(state.Bundled);
            _physics.ServerRestoreStageDurability(state.Durability);
            ApplyPresentation(state.Active);
            if (state.Active && !_body.isKinematic)
            {
                _body.linearVelocity = state.LinearVelocity;
                _body.angularVelocity = state.AngularVelocity;
                _physics.ServerProtectPlacement();
            }
            return true;
        }

        /// <summary>서버에서 지정한 위치에 나타나 물리적으로 낙하한다(§6.2·§6.3).</summary>
        public bool ServerActivate(Vector3 dropPosition, Quaternion rotation, int durability)
        {
            if (!IsServer || !IsSpawned || _networkTransform == null || !_networkTransform.IsSpawned
                || IsDelivered)
                return false;
            if (_physics == null || !_physics.ServerSetDurability(durability))
                return false;
            _networkTransform.Teleport(dropPosition, rotation, transform.localScale);
            // 보간 바디는 트랜스폼만 옮기면 다음 물리 스텝에 이전 자세(풀 보관 위치)로 되돌아간다.
            RoomPreset.TeleportBody(_body, dropPosition, rotation);
            // 다시 꺼내는 큰 가구는 온전한 모양이다 — 짐더미 상태로 숨겨졌더라도 되돌린다.
            _bundle?.ServerSetBundled(false);
            _active.Value = true;
            ApplyPresentation(true);
            // 대기 중에는 kinematic이므로 활성화 후 속도를 초기화한다.
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _physics.ServerProtectPlacement();
            return true;
        }

        /// <summary>서버에서 이 오브젝트를 숨기고 물리 시뮬레이션을 멈춘다.</summary>
        public void ServerDeactivate()
        {
            if (!IsServer || !IsSpawned)
                return;
            if (_grabTarget != null)
                _grabTarget.ServerResetForPool();
            _active.Value = false;
            ApplyPresentation(false);
        }

        private void HandleActiveChanged(bool previous, bool current) => ApplyPresentation(current);

        private void HandleWorkStateChanged(byte previous, byte current) => RefreshTargetVisibility();

        /// <summary>
        /// 탐지 스킬 마커를 반출 가능 여부에 맞춘다. 모든 접속자에서 부른다 — 파손·활성 변화는
        /// <see cref="FurnitureNetworkPhysics.RefreshPresentation"/>를 거쳐 들어온다.
        /// </summary>
        public void RefreshTargetVisibility()
        {
            bool target = IsWorkTarget && (_grabTarget == null || !_grabTarget.IsInMouth);
            if (target && _detectionMarker == null)
            {
                // 짐더미 메시는 처음 짐더미가 될 때 만든다. 마커가 렌더러를 모을 때 메시가 있어야 짐더미도 빛난다.
                if (_bundle != null && _bundle.IsReady)
                    _bundle.EnsureMesh();
                if (!TryGetComponent(out _detectionMarker))
                    _detectionMarker = gameObject.AddComponent<DetectionTargetMarker>();
            }
            if (_detectionMarker != null)
                _detectionMarker.SetTargetActive(target);
            if (_grabTarget != null)
                _grabTarget.RefreshDetectionMarker();
        }

        private void ApplyPresentation(bool active)
        {
            if (_renderers == null)
                return;
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null)
                    _renderers[i].enabled = active && _rendererEnabled[i];
            for (int i = 0; i < _colliders.Length; i++)
                if (_colliders[i] != null)
                    _colliders[i].enabled = active && _colliderEnabled[i];
            if (_body != null)
            {
                _body.isKinematic = !active || !IsServer;
                _body.detectCollisions = active;
                _body.useGravity = active;
            }
            if (_physics != null)
                _physics.RefreshPresentation();
        }
    }
}
