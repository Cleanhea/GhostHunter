using System;
using GhostHunter.Core;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Sanity;
using GhostHunter.Gameplay.Theft;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Loot
{
    /// <summary>
    /// 플레이어의 입 — 재물(가구·귀중품)을 물고(F) 뱉는다(R) → docs/project/theft-system.md §3.
    /// 커비처럼 작은 재물은 입 안에 저장해 여러 개를 한 번에 나르고(최대 용량 100), 입에 안 들어가는 큰 재물은 한쪽을 물고
    /// 바닥에 끈다. 소유자는 의도만 보내고 서버가 생존·거리·용량을 다시 검사해 확정한다(서버 권위, ADR-0010).
    /// 입 안 목록·끄는 재물은 모든 피어에 복제된다 — 용량 게이지·볼 단계·이동 속도 감소가 같은 값을 본다.
    /// 수입은 무는 순간이 아니라 반출 구역에 뱉어 넣었을 때 생긴다(귀중품은 <see cref="PlayerTheft"/>, 가구는 반출 판정).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerMouth : NetworkBehaviour
    {
        public const ulong NoObject = ulong.MaxValue;

        /// <summary>조준한 재물에 대한 우측 하단 안내.</summary>
        public enum Prompt : byte
        {
            None,

            /// <summary>"F 입에 넣기"</summary>
            Swallow,

            /// <summary>"F 물고 끌기" — 최대 용량보다 큰 재물.</summary>
            Drag,

            /// <summary>"입 안 공간 부족"</summary>
            NoSpace,
        }

        private const float AimOriginMaxOffset = 3f;
        private const float ReachSlack = 1.2f;
        private const float StalePurgeInterval = 0.5f;
        private const float DefaultEyeHeight = 1.2f;

        [SerializeField] private MouthCarrySettings _settings;
        [SerializeField] private PlayerInputReader _input;
        [SerializeField] private Camera _camera;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private SanityNetworkState _sanity;
        [SerializeField] private PlayerTheft _theft;

        private readonly NetworkList<MouthItem> _contents = new();
        private readonly NetworkVariable<ulong> _draggedId = new(NoObject);
        private readonly NetworkVariable<byte> _draggedWeight = new(0);
        private readonly RaycastHit[] _hits = new RaycastHit[8];

        private PlayerCleaningController _cleaning;
        private PlayerFurnitureDriverController _driver;
        private PlayerLook _look;
        private MoleBurrowController _burrow;
        private PlayerMouthVisuals _visuals;
        private ILocalPlayerContext _localPlayer;
        private int _aimMask;
        private bool _spitHolding;
        private float _nextSpitAt;
        private float _serverLastSpitAt = float.NegativeInfinity;
        private float _nextPurgeAt;

        /// <summary>소유자 — 서버가 "입 안 공간 부족"으로 거절했다(안내가 잠깐 깜박인다).</summary>
        public event Action LocalBiteRejected;

        public MouthCarrySettings Settings => _settings;

        /// <summary>입 안에 저장한 재물들(모든 피어).</summary>
        public NetworkList<MouthItem> Contents => _contents;

        public int MaxCapacity => _settings != null ? _settings.MouthCapacity : 100;

        /// <summary>입 안 재물 용량 합계 — 게이지가 연속으로 보여 준다. 끄는 재물은 포함하지 않는다.</summary>
        public int UsedCapacity
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < _contents.Count; i++)
                    sum += _contents[i].Capacity;
                return sum;
            }
        }

        /// <summary>입 안 재물과 입 밖에 문 재물의 무게 합계 — 이동 속도 감소에 쓴다.</summary>
        public int TotalWeight
        {
            get
            {
                int sum = _draggedWeight.Value;
                for (int i = 0; i < _contents.Count; i++)
                    sum += _contents[i].Weight;
                return sum;
            }
        }

        public bool IsDragging => _draggedId.Value != NoObject;
        public ulong DraggedFurnitureId => _draggedId.Value;
        public int ItemCount => _contents.Count;

        /// <summary>테스트·진단용 — 1인칭 두더지 주둥이·앞니 뷰모델이 표시 중인가.</summary>
        public bool IsMouthViewmodelVisible => _visuals != null && _visuals.IsFirstPersonVisible;

        /// <summary>테스트·진단용 — 현재 끌기 연출 장력(0~1).</summary>
        public float DragVisualTension => _visuals != null ? _visuals.CurrentTension : 0f;

        /// <summary>테스트·진단용 — 3인칭 고개 숙여 물기 자세 가중치(0~1).</summary>
        public float ThirdPersonBitePoseWeight => _visuals != null ? _visuals.ThirdPersonPoseWeight : 0f;

        /// <summary>볼 부풂 단계 0~3(원문 표). 캐릭터 모델에 볼 블렌드셰이프가 생기면 이 값을 쓴다.</summary>
        public int CheekStage => _settings == null ? 0
            : LootRules.CheekStage(UsedCapacity, _settings.CheekStage1, _settings.CheekStage2, _settings.CheekStage3);

        /// <summary>지금 이동 속도 배율(무게 감소 반영).</summary>
        public float SpeedMultiplier => _settings == null ? 1f
            : LootRules.SpeedMultiplier(TotalWeight, _settings.SpeedPenaltyPerWeight, _settings.MaxSpeedPenalty);

        /// <summary>소유자 — 조준한 재물에 대한 안내(HUD 가 읽는다).</summary>
        public Prompt CurrentPrompt { get; private set; }

        /// <summary>소유자 — 조준한 가구(없으면 null).</summary>
        public FurnitureGrabTarget TargetFurniture { get; private set; }

        /// <summary>소유자 — 조준한 귀중품(없으면 null).</summary>
        public Valuable TargetValuable { get; private set; }

        /// <summary>소유자 — 조준한 시체의 주인(없으면 null). 시체를 물어 부활 소환진까지 옮긴다(2026-12-11).</summary>
        public PlayerVisuals TargetCorpse { get; private set; }

        /// <summary>입 안에 시체가 있는가(모든 피어).</summary>
        public bool IsCarryingCorpse
        {
            get
            {
                for (int i = 0; i < _contents.Count; i++)
                {
                    if (_contents[i].Kind == LootKind.Corpse)
                        return true;
                }
                return false;
            }
        }

        private LootMetrics CorpseMetrics => new(
            _settings != null ? _settings.CorpseCapacity : 100,
            _settings != null ? _settings.CorpseWeight : 10,
            0);

        /// <summary>발(루트)에서 입 고정점까지의 월드 오프셋. 눈높이(자세 반영) 살짝 아래, 몸 앞쪽.</summary>
        public Vector3 MouthOffset
        {
            get
            {
                Vector3 forward = FlatForward;
                float eyeHeight = _motor != null && _motor.CameraLocalHeight > 0.01f
                    ? _motor.CameraLocalHeight
                    : DefaultEyeHeight;
                float belowEyes = _settings != null ? _settings.MouthBelowEyes : 0.24f;
                float minHeight = _settings != null ? _settings.MouthMinHeight : 0.15f;
                float height = Mathf.Max(minHeight, eyeHeight - belowEyes);
                float ahead = _settings != null ? _settings.MouthForward : 0.38f;
                return Vector3.up * height + forward * ahead;
            }
        }

        /// <summary>끌기 기준이 되는 입 위치(서버 끌림 물리·플레이어 구속 공통). 시야 살짝 아래, 몸 앞쪽.</summary>
        public Vector3 MouthAnchor => transform.position + MouthOffset;

        /// <summary>지금 입 밖에 물고 끌고 있는 가구(모든 피어). 끌고 있지 않거나 아직 스폰되지 않았으면 false.</summary>
        public bool TryGetDraggedFurniture(out FurnitureGrabTarget target)
        {
            target = null;
            return IsDragging
                && TryResolveFurniture(_draggedId.Value, out target)
                && target.IsDragged
                && target.Carrier == OwnerClientId;
        }

        private void Awake()
        {
            _cleaning = GetComponent<PlayerCleaningController>();
            _driver = GetComponent<PlayerFurnitureDriverController>();
            _look = GetComponent<PlayerLook>();
            _burrow = GetComponent<MoleBurrowController>();
            _visuals = new PlayerMouthVisuals(transform, _camera, _look);
            _aimMask = GameLayers.Player >= 0 ? ~(1 << GameLayers.Player) : Physics.DefaultRaycastLayers;
            // 정신력·도둑질은 Player 프리팹에서 배선한다(EditMode 배선 검사). 없으면 생존으로 보고 귀중품만 못 다룬다.
            if (_settings == null)
                Debug.LogError($"{nameof(PlayerMouth)}: 입 운반 설정이 배선되지 않았습니다.", this);
        }

        public override void OnNetworkSpawn()
        {
            if (_sanity != null)
            {
                _sanity.AliveStateChanged += HandleAliveStateChanged;
                _sanity.ServerGhostHit += HandleGhostHit;
            }

            if (IsOwner && Services.TryGet(out _localPlayer))
                _localPlayer.Register(this);

            _visuals?.SyncInitialState(_draggedId.Value, _contents.Count);
        }

        public override void OnNetworkDespawn()
        {
            if (_sanity != null)
            {
                _sanity.AliveStateChanged -= HandleAliveStateChanged;
                _sanity.ServerGhostHit -= HandleGhostHit;
            }

            // 나간 플레이어의 입 안 재물은 그 자리에 쏟는다(서버). 종료 중이면 재물도 함께 사라지므로 하지 않는다.
            if (IsServer && NetworkManager != null && !NetworkManager.ShutdownInProgress)
                ServerDropAll();

            _visuals?.HideAll(IsOwner);
            if (_motor != null)
                _motor.ClearSpeedModifier(SpeedModifierSource.MouthLoad);
            _localPlayer?.Unregister(this);
            _localPlayer = null;
            CurrentPrompt = Prompt.None;
            TargetFurniture = null;
            TargetValuable = null;
            TargetCorpse = null;
            _spitHolding = false;
        }

        public override void OnDestroy()
        {
            _visuals?.Dispose();
            _visuals = null;
            base.OnDestroy();
        }

        private void Update()
        {
            if (IsServer && Time.unscaledTime >= _nextPurgeAt)
            {
                _nextPurgeAt = Time.unscaledTime + StalePurgeInterval;
                ServerPurgeStale();
            }

            if (!IsOwner || _settings == null)
                return;

            if (_motor != null)
                _motor.SetSpeedModifier(SpeedModifierSource.MouthLoad, SpeedMultiplier);

            if (_input == null || _camera == null)
                return;

            UpdateTarget();
            HandleBiteInput();
            HandleSpitInput();
        }

        private void LateUpdate()
        {
            if (!IsSpawned || _visuals == null)
                return;

            bool burrowed = _burrow != null && _burrow.IsBurrowed;
            bool lookLocked = _look != null && _look.LookLocked;
            bool hasDragged = TryGetDraggedFurniture(out FurnitureGrabTarget dragged);

            _visuals.Tick(
                isOwner: IsOwner,
                alive: Alive,
                isBurrowed: burrowed,
                lookLocked: lookLocked,
                currentDraggedId: _draggedId.Value,
                currentContentCount: _contents.Count,
                hasDraggedTarget: hasDragged,
                draggedTarget: dragged,
                mouthAnchor: MouthAnchor,
                flatForward: FlatForward,
                settings: _settings,
                deltaTime: Time.deltaTime,
                cameraOverride: _camera);
        }

        // ── 소유자: 조준·입력 ──

        private bool Alive => _sanity == null || _sanity.HasSanity;

        /// <summary>걸레·드라이버를 든 동안은 물 수 없다(손 대신 장비를 쓰는 중). 뱉기는 된다.</summary>
        private bool BlockedByEquipment =>
            (_cleaning != null && _cleaning.IsMopEquipped) || (_driver != null && _driver.IsDriverEquipped);

        private void UpdateTarget()
        {
            TargetFurniture = null;
            TargetValuable = null;
            TargetCorpse = null;
            CurrentPrompt = Prompt.None;
            if (!Alive || _input.IsDeathInputLocked || _input.IsGameplayInputLocked || _input.IsSkillInputLocked)
                return;

            Transform eye = _camera.transform;
            if (!TryFindLoot(eye.position, eye.forward, out FurnitureGrabTarget furniture, out Valuable valuable,
                    out PlayerVisuals corpse))
                return;

            TargetFurniture = furniture;
            TargetValuable = valuable;
            TargetCorpse = corpse;
            if (BlockedByEquipment)
                return;

            LootMetrics metrics = furniture != null ? furniture.Metrics
                : valuable != null ? valuable.Metrics(_settings) : CorpseMetrics;
            BiteDecision decision = LootRules.DecideBite(metrics.Capacity, UsedCapacity, MaxCapacity, IsDragging,
                metrics.MustDrag);
            // 귀중품·시체는 끌 수 없다 — 최대 용량보다 크면 공간 부족으로 친다.
            if (furniture == null && decision == BiteDecision.Drag)
                decision = BiteDecision.NoSpace;
            CurrentPrompt = decision switch
            {
                BiteDecision.Swallow => Prompt.Swallow,
                BiteDecision.Drag => Prompt.Drag,
                BiteDecision.NoSpace => Prompt.NoSpace,
                _ => Prompt.None,
            };
        }

        /// <summary>조준선에서 가장 가까운 것이 물 수 있는 재물·시체면 돌려준다(벽·문 너머는 안 된다).</summary>
        private bool TryFindLoot(Vector3 origin, Vector3 direction,
            out FurnitureGrabTarget furniture, out Valuable valuable, out PlayerVisuals corpse)
        {
            furniture = null;
            valuable = null;
            corpse = null;
            int count = Physics.RaycastNonAlloc(origin, direction, _hits, _settings.BiteRange, _aimMask,
                QueryTriggerInteraction.Ignore);
            int nearest = -1;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider.transform.IsChildOf(transform))
                    continue;
                if (nearest < 0 || _hits[i].distance < _hits[nearest].distance)
                    nearest = i;
            }
            if (nearest < 0)
                return false;

            Collider hit = _hits[nearest].collider;
            if (PlayerVisuals.TryGetCorpseOwner(hit, out PlayerVisuals corpseOwner))
            {
                if (corpseOwner.CanBiteCorpse && corpseOwner.NetworkObject != NetworkObject)
                    corpse = corpseOwner;
                return corpse != null;
            }

            valuable = hit.GetComponentInParent<Valuable>();
            if (valuable != null)
            {
                if (!valuable.IsAvailable)
                    valuable = null;
                return valuable != null;
            }

            furniture = hit.GetComponentInParent<FurnitureGrabTarget>();
            if (furniture != null && !furniture.CanBite)
                furniture = null;
            return furniture != null;
        }

        private void HandleBiteInput()
        {
            if (!_input.BitePressedThisFrame || !Alive || BlockedByEquipment)
                return;

            Transform eye = _camera.transform;
            if (CurrentPrompt == Prompt.NoSpace)
            {
                LocalBiteRejected?.Invoke();
                return;
            }
            if (CurrentPrompt is not (Prompt.Swallow or Prompt.Drag))
                return;

            if (TargetCorpse != null)
                BiteRpc(LootKind.Corpse, TargetCorpse.NetworkObjectId, eye.position, eye.forward);
            else if (TargetValuable != null)
                BiteRpc(LootKind.Valuable, (ulong)(uint)TargetValuable.Id, eye.position, eye.forward);
            else if (TargetFurniture != null)
                BiteRpc(LootKind.Furniture, TargetFurniture.NetworkObjectId, eye.position, eye.forward);
        }

        /// <summary>
        /// R 짧게 — 한 개를 뱉는다. R 길게 — 처음 한 개를 뱉고 누르고 있는 동안 2초마다 하나씩 더 뱉는다.
        /// 끄는 재물이 있으면 첫 입력은 그것을 놓고, 계속 누르고 있으면 다음부터 입 안 재물을 뱉는다(서버가 순서를 정한다).
        /// </summary>
        private void HandleSpitInput()
        {
            if (!Alive)
            {
                _spitHolding = false;
                return;
            }

            if (_input.SpitPressedThisFrame)
            {
                RequestSpit();
                _spitHolding = true;
                _nextSpitAt = Time.unscaledTime + _settings.SpitRepeatInterval;
                return;
            }

            if (!_spitHolding)
                return;
            if (!_input.SpitHeld)
            {
                _spitHolding = false;
                return;
            }
            if (Time.unscaledTime < _nextSpitAt)
                return;

            _nextSpitAt += _settings.SpitRepeatInterval;
            // 입 안이 비면 즉시 멈춘다.
            if (_contents.Count == 0 && !IsDragging)
            {
                _spitHolding = false;
                return;
            }
            RequestSpit();
        }

        private void RequestSpit()
        {
            if (_contents.Count == 0 && !IsDragging)
                return;
            Transform eye = _camera.transform;
            SpitRpc(eye.position, eye.forward);
        }

        // ── 서버: 물기 ──

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void BiteRpc(LootKind kind, ulong id, Vector3 origin, Vector3 direction, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId)
                return;
            BiteDecision? result = ServerTryBite(kind, id, origin, direction);
            if (result == BiteDecision.NoSpace)
                BiteRejectedRpc();
        }

        /// <summary>
        /// 서버 — 물기를 검사하고 확정한다. 확정되거나 판정된 결과를 돌려주고, 검사에서 걸러지면 null.
        /// 테스트가 RPC 없이 부를 수 있게 열어 두었다.
        /// </summary>
        public BiteDecision? ServerTryBite(LootKind kind, ulong id, Vector3 origin, Vector3 direction)
        {
            if (!IsServer || _settings == null || !Alive || ServerBlockedByEquipment
                || !IsValidAim(origin, direction)
                || Vector3.Distance(transform.position, origin) > AimOriginMaxOffset)
                return null;

            float reach = _settings.BiteRange * ReachSlack;
            if (kind == LootKind.Furniture)
            {
                if (!TryResolveFurniture(id, out FurnitureGrabTarget target) || !target.CanBite
                    || target.DistanceToSurface(origin) > reach)
                    return null;

                LootMetrics metrics = target.Metrics;
                BiteDecision decision = LootRules.DecideBite(metrics.Capacity, UsedCapacity, MaxCapacity, IsDragging,
                    metrics.MustDrag);
                switch (decision)
                {
                    case BiteDecision.Swallow:
                        if (!target.ServerEnterMouth(OwnerClientId))
                            return null;
                        _contents.Add(ToItem(LootKind.Furniture, id, metrics));
                        break;
                    case BiteDecision.Drag:
                        if (!target.ServerBeginDrag(OwnerClientId, AimedGripPoint(target, origin, direction), this))
                            return null;
                        _draggedId.Value = id;
                        _draggedWeight.Value = (byte)Mathf.Clamp(metrics.Weight, 0, 255);
                        break;
                }
                return decision;
            }

            if (kind == LootKind.Corpse)
                return ServerTryBiteCorpse(id, origin, reach);

            if (_theft == null || !Services.TryGet(out IStageTheftService theft)
                || !theft.TryGetValuable((int)(uint)id, out Valuable valuable) || !valuable.IsAvailable)
                return null;
            Vector3 closest = valuable.Collider != null && valuable.Collider.enabled
                ? valuable.Collider.ClosestPoint(origin) : valuable.transform.position;
            if (Vector3.Distance(origin, closest) > reach)
                return null;

            LootMetrics valuableMetrics = valuable.Metrics(_settings);
            BiteDecision valuableDecision = LootRules.DecideBite(
                valuableMetrics.Capacity, UsedCapacity, MaxCapacity, IsDragging);
            // 귀중품은 물리 몸이 없어 끌 수 없다 — 최대 용량보다 크면 공간 부족으로 친다.
            if (valuableDecision == BiteDecision.Drag)
                valuableDecision = BiteDecision.NoSpace;
            if (valuableDecision == BiteDecision.Swallow)
            {
                if (!_theft.ServerTakeValuable(valuable.Id))
                    return null;
                _contents.Add(ToItem(LootKind.Valuable, id, valuableMetrics));
            }
            return valuableDecision;
        }

        /// <summary>서버 — 시체(그 플레이어의 네트워크 오브젝트 번호)를 입 안에 넣는다. 끌 수는 없다.</summary>
        private BiteDecision? ServerTryBiteCorpse(ulong ownerObjectId, Vector3 origin, float reach)
        {
            if (ownerObjectId == NetworkObjectId || !TryResolveCorpse(ownerObjectId, out PlayerVisuals corpse)
                || !corpse.CanBiteCorpse
                || Vector3.Distance(origin, corpse.ClosestCorpsePoint(origin)) > reach)
                return null;

            LootMetrics metrics = CorpseMetrics;
            BiteDecision decision = LootRules.DecideBite(metrics.Capacity, UsedCapacity, MaxCapacity, IsDragging);
            if (decision == BiteDecision.Drag)
                decision = BiteDecision.NoSpace;
            if (decision == BiteDecision.Swallow)
            {
                if (!corpse.ServerPickUpCorpse(OwnerClientId))
                    return null;
                _contents.Add(ToItem(LootKind.Corpse, ownerObjectId, metrics));
            }
            return decision;
        }

        private bool TryResolveCorpse(ulong ownerObjectId, out PlayerVisuals corpse)
        {
            corpse = null;
            return ownerObjectId != NoObject
                && NetworkManager != null && NetworkManager.SpawnManager != null
                && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(ownerObjectId, out NetworkObject networkObject)
                && networkObject.TryGetComponent(out corpse);
        }

        private bool ServerBlockedByEquipment =>
            (_cleaning != null && _cleaning.ServerHasMop) || (_driver != null && _driver.ServerHasDriver);

        private static MouthItem ToItem(LootKind kind, ulong id, LootMetrics metrics) => new()
        {
            Kind = kind,
            Id = id,
            Capacity = (byte)Mathf.Clamp(metrics.Capacity, 0, 255),
            Weight = (byte)Mathf.Clamp(metrics.Weight, 0, 255),
            Price = (byte)Mathf.Clamp(metrics.Price, 0, 255),
        };

        /// <summary>조준선이 닿은 가구 표면 점 — 거기를 문다. 안 닿으면 눈에서 가장 가까운 표면 점.</summary>
        private static Vector3 AimedGripPoint(FurnitureGrabTarget target, Vector3 origin, Vector3 direction)
        {
            foreach (Collider part in target.GetComponentsInChildren<Collider>())
            {
                if (part.enabled && !part.isTrigger
                    && part.Raycast(new Ray(origin, direction.normalized), out RaycastHit hit, 10f))
                    return hit.point;
            }
            return target.ClosestSurfacePoint(origin);
        }

        [Rpc(SendTo.Owner)]
        private void BiteRejectedRpc() => LocalBiteRejected?.Invoke();

        // ── 서버: 뱉기 ──

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SpitRpc(Vector3 origin, Vector3 direction, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || !Alive || !IsValidAim(origin, direction)
                || Vector3.Distance(transform.position, origin) > AimOriginMaxOffset
                || Time.unscaledTime < _serverLastSpitAt + (_settings != null ? _settings.SpitServerMinInterval : 0f))
                return;

            _serverLastSpitAt = Time.unscaledTime;
            ServerSpitOne(origin, direction.normalized);
        }

        /// <summary>
        /// 서버 — 끄는 재물이 있으면 그것을 놓고, 없으면 입 안 재물 중 무작위 하나를 <paramref name="direction"/> 쪽으로 뱉는다.
        /// 뭔가 했으면 참.
        /// </summary>
        public bool ServerSpitOne(Vector3 origin, Vector3 direction)
        {
            if (!IsServer)
                return false;

            if (IsDragging)
            {
                ServerReleaseDragged();
                return true;
            }

            if (_contents.Count == 0)
                return false;

            int index = UnityEngine.Random.Range(0, _contents.Count);
            MouthItem item = _contents[index];
            _contents.RemoveAt(index);
            Eject(item, origin, direction, _settings != null ? _settings.SpitForwardSpeed : 3f);
            return true;
        }

        /// <summary>
        /// 서버 — 다른 플레이어에게 밀쳐졌거나 귀신에게 맞았다(원문: R 입력 없이도 즉시 하나 뱉는다). 피격 한 번에 한 개.
        /// 끄던 재물이 있으면 놓친다. 이렇게 억지로 뱉은 재물(끌던 것 포함)은 내구도가
        /// <see cref="MouthCarrySettings.HitSpitDurabilityLoss"/> 만큼 깎인다(2026-12-11).
        /// </summary>
        public void ServerSpitFromHit(Vector3 pushDirection)
        {
            if (!IsServer)
                return;
            int loss = _settings != null ? _settings.HitSpitDurabilityLoss : 0;
            if (IsDragging)
            {
                bool hasDragged = TryResolveFurniture(_draggedId.Value, out FurnitureGrabTarget dragged);
                ServerReleaseDragged();
                if (hasDragged)
                    dragged.ServerApplyDurabilityLoss(loss);
            }
            if (_contents.Count == 0)
                return;

            Vector3 direction = pushDirection.sqrMagnitude > 1e-4f ? pushDirection.normalized : transform.forward;
            int index = UnityEngine.Random.Range(0, _contents.Count);
            MouthItem item = _contents[index];
            _contents.RemoveAt(index);
            Eject(item, EyePosition, direction, _settings != null ? _settings.SpitForwardSpeed : 3f, loss);
        }

        /// <summary>서버 — 죽거나 나갔을 때 입 안 재물을 전부 쏟고 끄던 재물을 놓는다.</summary>
        public void ServerDropAll()
        {
            if (!IsServer)
                return;
            if (IsDragging)
                ServerReleaseDragged();

            Vector3 origin = EyePosition;
            int total = _contents.Count;
            for (int i = 0; total > 0 && _contents.Count > 0; i++)
            {
                MouthItem item = _contents[_contents.Count - 1];
                _contents.RemoveAt(_contents.Count - 1);
                // 같은 자리에 겹치지 않게 둘레로 흩는다.
                Vector3 direction = Quaternion.Euler(0f, i * (360f / total), 0f) * transform.forward;
                Eject(item, origin, direction, 1f);
            }
        }

        /// <summary>서버 — 가구가 다른 경로(반출·보관·리셋)로 입 밖으로 나갔다. 목록에서만 뺀다.</summary>
        public void ServerForget(LootKind kind, ulong id)
        {
            if (!IsServer)
                return;
            for (int i = _contents.Count - 1; i >= 0; i--)
            {
                if (_contents[i].Kind == kind && _contents[i].Id == id)
                    _contents.RemoveAt(i);
            }
        }

        /// <summary>서버 — 끌던 가구가 놓였다(R·놓침·리셋). 끄는 기록을 지운다.</summary>
        public void ServerNotifyDragEnded(ulong furnitureId)
        {
            if (!IsServer || _draggedId.Value != furnitureId)
                return;
            _draggedId.Value = NoObject;
            _draggedWeight.Value = 0;
        }

        private void ServerReleaseDragged()
        {
            ulong id = _draggedId.Value;
            if (TryResolveFurniture(id, out FurnitureGrabTarget target) && target.IsDragged
                && target.Carrier == OwnerClientId)
                target.ServerReleaseDrag();
            ServerNotifyDragEnded(id);
        }

        private Vector3 EyePosition => transform.position + Vector3.up * 1.2f;

        private void Eject(MouthItem item, Vector3 origin, Vector3 direction, float forwardSpeed, int durabilityLoss = 0)
        {
            Vector3 flat = new(direction.x, 0f, direction.z);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : FlatForward;

            if (item.Kind == LootKind.Furniture)
            {
                if (!TryResolveFurniture(item.Id, out FurnitureGrabTarget target) || !target.IsInMouth)
                    return;

                float radius = EstimateRadius(target);
                Vector3 aim = new Vector3(flat.x, Mathf.Clamp(direction.y, -0.3f, 0.5f), flat.z).normalized;
                float distance = (_settings != null ? _settings.SpitDistance : 0.5f) + radius;
                if (Physics.Raycast(origin, aim, out RaycastHit wall, distance, _aimMask, QueryTriggerInteraction.Ignore))
                    distance = Mathf.Max(0f, wall.distance - radius);
                Vector3 position = origin + aim * distance;
                Vector3 velocity = flat * forwardSpeed + Vector3.up * (_settings != null ? _settings.SpitUpwardSpeed : 1.5f);
                target.ServerSpitOut(position, target.transform.rotation, velocity, OwnerClientId);
                // 입 안 가구는 내구도 판정에서 빠져 있어서 뱉어 꺼낸 다음에 깎는다.
                target.ServerApplyDurabilityLoss(durabilityLoss);
                return;
            }

            if (item.Kind == LootKind.Corpse)
            {
                EjectCorpse(item.Id, origin, flat);
                return;
            }

            if (_theft == null)
                return;
            float drop = _settings != null ? _settings.ValuableSpitDistance : 1f;
            Vector3 ahead = origin;
            if (Physics.Raycast(origin, flat, out RaycastHit block, drop, _aimMask, QueryTriggerInteraction.Ignore))
                ahead += flat * Mathf.Max(0f, block.distance - 0.15f);
            else
                ahead += flat * drop;
            Vector3 landing = Physics.Raycast(ahead + Vector3.up * 0.2f, Vector3.down, out RaycastHit ground, 8f,
                _aimMask, QueryTriggerInteraction.Ignore)
                ? ground.point
                : transform.position;
            float yaw = Quaternion.LookRotation(flat).eulerAngles.y;
            _theft.ServerDropValuable((int)(uint)item.Id, landing, yaw, durabilityLoss);
        }

        /// <summary>
        /// 시체를 앞쪽 바닥에 뱉는다. 시체 루트는 캡슐 중심이라 바닥에서 조금 띄워 놓고 물리로 눕게 한다.
        /// 벽 앞이면 벽 바로 앞에 놓는다.
        /// </summary>
        private void EjectCorpse(ulong ownerObjectId, Vector3 origin, Vector3 flat)
        {
            if (!TryResolveCorpse(ownerObjectId, out PlayerVisuals corpse) || !corpse.IsCorpseCarried
                || corpse.CorpseCarrier != OwnerClientId)
                return;

            const float CorpseClearance = 0.45f;
            float drop = (_settings != null ? _settings.ValuableSpitDistance : 1f) + CorpseClearance;
            Vector3 ahead = origin;
            if (Physics.Raycast(origin, flat, out RaycastHit block, drop, _aimMask, QueryTriggerInteraction.Ignore))
                ahead += flat * Mathf.Max(0f, block.distance - CorpseClearance);
            else
                ahead += flat * drop;
            Vector3 ground = Physics.Raycast(ahead + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 8f,
                _aimMask, QueryTriggerInteraction.Ignore)
                ? hit.point
                : transform.position;
            corpse.ServerDropCorpse(ground + Vector3.up * CorpseClearance, flat * 1f);
        }

        private Vector3 FlatForward
        {
            get
            {
                Vector3 f = transform.forward;
                f.y = 0f;
                return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            }
        }

        private static float EstimateRadius(FurnitureGrabTarget target)
        {
            Collider[] parts = target.GetComponentsInChildren<Collider>(true);
            float volume = LootRules.MeasureVolume(target.transform, parts);
            // 정육면체로 보고 반 변 길이를 쓴다 — 입에 들어가는 가구는 작아서 충분하다.
            return Mathf.Max(0.1f, Mathf.Pow(Mathf.Max(volume, 1e-4f), 1f / 3f) * 0.5f);
        }

        // ── 서버: 사망·피격·정리 ──

        private void HandleAliveStateChanged(bool alive)
        {
            if (!alive && IsServer)
                ServerDropAll();
            if (!alive)
                _spitHolding = false;
        }

        private void HandleGhostHit()
        {
            if (IsServer)
                ServerSpitFromHit(-transform.forward);
        }

        /// <summary>스테이지가 바뀌어 사라진 재물(가구 디스폰·귀중품 씬 언로드)을 입 기록에서 지운다.</summary>
        private void ServerPurgeStale()
        {
            if (IsDragging && (!TryResolveFurniture(_draggedId.Value, out FurnitureGrabTarget dragged)
                               || !dragged.IsDragged || dragged.Carrier != OwnerClientId))
                ServerNotifyDragEnded(_draggedId.Value);

            if (_contents.Count == 0)
                return;
            bool hasTheft = Services.TryGet(out IStageTheftService theft);
            for (int i = _contents.Count - 1; i >= 0; i--)
            {
                MouthItem item = _contents[i];
                bool valid = item.Kind switch
                {
                    LootKind.Furniture => TryResolveFurniture(item.Id, out FurnitureGrabTarget furniture)
                        && furniture.IsInMouth && furniture.Carrier == OwnerClientId,
                    // 시체 주인이 나갔거나 다른 경로로 부활해 시체가 사라졌으면 기록만 지운다.
                    LootKind.Corpse => TryResolveCorpse(item.Id, out PlayerVisuals corpse)
                        && corpse.HasCorpse && corpse.CorpseCarrier == OwnerClientId,
                    _ => hasTheft && theft.TryGetValuable((int)(uint)item.Id, out Valuable valuable) && valuable.IsInMouth,
                };
                if (!valid)
                    _contents.RemoveAt(i);
            }
        }

        // ── 도우미 ──

        /// <summary>서버 — 접속한 플레이어(client id)의 입. 없으면 null.</summary>
        public static PlayerMouth ServerFind(NetworkManager network, ulong clientId)
        {
            if (network == null || clientId == NoObject
                || !network.ConnectedClients.TryGetValue(clientId, out NetworkClient client)
                || client.PlayerObject == null)
                return null;
            return client.PlayerObject.GetComponent<PlayerMouth>();
        }

        private bool TryResolveFurniture(ulong objectId, out FurnitureGrabTarget target)
        {
            target = null;
            return objectId != NoObject
                && NetworkManager != null && NetworkManager.SpawnManager != null
                && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(objectId, out NetworkObject networkObject)
                && networkObject.TryGetComponent(out target);
        }

        private static bool IsValidAim(Vector3 origin, Vector3 direction)
            => IsFinite(origin) && IsFinite(direction) && direction.sqrMagnitude > 0.25f;

        private static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}
