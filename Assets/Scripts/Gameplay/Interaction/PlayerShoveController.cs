using System;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Ghost;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Sanity;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Interaction
{
    /// <summary>
    /// 좌클릭 한 번으로 조준한 플레이어를 밀친다(사용자 요청 2026-11-27 — 차징 없음). 좌클릭에 남은 유일한 행동이다
    /// (가구 잡기·투척·2인 운반·시체 잡기는 입 운반으로 대체되며 없앴다).
    /// 소유자는 대상과 조준 방향만 보내고, 서버가 생존·거리·쿨다운·야구 배트 장착 여부를 검사해 속도를 정한다.
    /// 실제 이동은 대상 소유자의 <see cref="PlayerMotor"/> 가 넉백으로 더한다(이동은 소유자 권위, ADR-0008).
    /// 밀쳐진 사람은 입 안 재물을 하나 뱉는다. 상점 야구 배트를 들고 있으면 1인칭·3인칭 배트 모델·홈런 스윙·
    /// 강화 넉백·배트 크랙 연출을 적용한다.
    /// 2026-12-11: 플레이어뿐 아니라 <b>귀신</b>(어택 중 보이는 본체 — 밀림 + 잠깐 기절)과 <b>가구</b>(길 막는 물건 치우기 —
    /// 바닥에 놓인 가구를 맞은 방향으로 민다, 서버가 힘을 준다 ADR-0010)도 칠 수 있다.
    /// 파일·클래스 GUID는 옛 GrabController 것을 이어받았다(Player 프리팹 참조 유지).
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class PlayerShoveController : NetworkBehaviour
    {
        public const ulong NoObjectId = ulong.MaxValue;

        /// <summary>
        /// 로컬 플레이어가 밀치기의 가해자(<see cref="IsShover"/> = true) 또는 피해자(false)일 때
        /// HUD(조준점 히트마커 · 피격 화면 테두리 플래시)에 전달하는 이벤트 페이로드.
        /// </summary>
        public readonly struct ShoveFeedbackEvent
        {
            public ShoveFeedbackEvent(
                ulong participantObjectId,
                bool isShover,
                Vector3 impactPoint,
                Vector3 direction,
                float intensity,
                bool isBatHit = false)
            {
                ParticipantObjectId = participantObjectId;
                IsShover = isShover;
                ImpactPoint = impactPoint;
                Direction = direction;
                Intensity = intensity;
                IsBatHit = isBatHit;
            }

            public ulong ParticipantObjectId { get; }
            public bool IsShover { get; }
            public Vector3 ImpactPoint { get; }
            public Vector3 Direction { get; }
            public float Intensity { get; }
            public bool IsBatHit { get; }
        }

        /// <summary>로컬 소유 플레이어가 밀치거나 밀쳐졌을 때 발생한다(UI 피드백 구독용).</summary>
        public static event Action<ShoveFeedbackEvent> LocalShoveFeedback;

        /// <summary>
        /// 서버가 플레이어 넉백을 보내기 직전 카지노 착석 강제 이탈·방향 보정을 수행할 때 쓰는 훅.
        /// </summary>
        public delegate void ServerPlayerKnockbackHandler(
            ulong targetClientId,
            ref Vector3 direction,
            ref bool ejectedFromSeat);

        /// <summary>서버에서 플레이어 밀치기·배트 타격이 확정된 직후 넉백 전송 전에 발생한다.</summary>
        public static event ServerPlayerKnockbackHandler ServerBeforePlayerKnockback;

        [SerializeField] private PlayerInputReader _input;
        [SerializeField] private Camera _camera;
        [SerializeField] private MouthCarrySettings _settings;

        private readonly NetworkVariable<bool> _hasBat = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> _batEquipped = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private SanityNetworkState _sanity;
        private PlayerCleaningController _cleaning;
        private PlayerFurnitureDriverController _driver;
        private PlayerLook _look;
        private PlayerMotor _motor;
        private MoleBurrowController _burrow;
        private PlayerBatVisuals _batVisuals;
        private float _serverNextShoveAt;
        private float _serverNextSwingAt;
        private float _localNextSwingAt;

        public MouthCarrySettings Settings => _settings;

        /// <summary>상점 야구 배트를 보유하고 있는가(판 사이 유지, 서버 복제).</summary>
        public bool HasBat => _hasBat.Value;

        /// <summary>현재 퀵슬롯에서 야구 배트를 손에 들고 있는가(모든 피어에서 3인칭 손/등 전환에 사용).</summary>
        public bool IsBatEquipped => _hasBat.Value && (_batEquipped.Value || (IsOwner && _cleaning != null && _cleaning.IsBatEquipped));

        /// <summary>테스트·진단용 — 1인칭 배트 뷰모델 표시 여부.</summary>
        public bool IsBatFirstPersonVisible => _batVisuals != null && _batVisuals.IsFirstPersonVisible;

        /// <summary>테스트·진단용 — 3인칭 배트 모델 표시 여부.</summary>
        public bool IsBatThirdPersonVisible => _batVisuals != null && _batVisuals.IsThirdPersonVisible;

        /// <summary>테스트·진단용 — 3인칭 배트가 등 뒤에 패용(비장착) 상태인가.</summary>
        public bool IsBatThirdPersonHolstered => _batVisuals != null && _batVisuals.IsThirdPersonHolstered;

        /// <summary>테스트·진단용 — 배트 스윙 애니메이션 재생 중인가.</summary>
        public bool IsBatSwinging => _batVisuals != null && _batVisuals.IsSwinging;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LocalShoveFeedback = null;
            ServerBeforePlayerKnockback = null;
        }

        private void Awake()
        {
            _sanity = GetComponent<SanityNetworkState>();
            _cleaning = GetComponent<PlayerCleaningController>();
            _driver = GetComponent<PlayerFurnitureDriverController>();
            _look = GetComponent<PlayerLook>();
            _motor = GetComponent<PlayerMotor>();
            _burrow = GetComponent<MoleBurrowController>();
            _batVisuals = new PlayerBatVisuals(transform, _camera, _motor, _settings);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                bool owned = PlayerGearSource.TryGetGear(OwnerClientId, out _, out _, out MemberGear gear)
                    && gear.HasBat;
                _hasBat.Value = owned;

                bool inLobby = Services.TryGet(out ISceneFlow sceneFlow) && sceneFlow.Current == SceneId.InGameLobby;
                if (owned && inLobby)
                {
                    if (_cleaning == null || !_cleaning.ServerForceEquipBat())
                        _batEquipped.Value = true;
                }
                else
                {
                    _batEquipped.Value = owned && _cleaning != null && _cleaning.ServerHasBatEquipped;
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_batVisuals != null)
                _batVisuals.HideAll();
        }

        private void OnDestroy()
        {
            if (_batVisuals != null)
            {
                _batVisuals.Dispose();
                _batVisuals = null;
            }
        }

        /// <summary>
        /// 서버 전용 — 드릴카 선반 또는 인게임 로비 상점에서 야구 배트를 수령했을 때 즉시 지급·장착한다.
        /// </summary>
        public void ServerGrantBat()
        {
            if (!IsServer || !IsSpawned)
                return;

            _hasBat.Value = true;
            if (_cleaning == null || !_cleaning.ServerForceEquipBat())
                _batEquipped.Value = true;
        }

        /// <summary>서버 전용 — 퀵슬롯 장착 변경 결과를 모든 피어 복제 상태에 반영한다.</summary>
        public void ServerSyncBatEquipped(bool equipped)
        {
            if (!IsServer || !IsSpawned)
                return;
            _batEquipped.Value = _hasBat.Value && equipped;
        }

        /// <summary>
        /// 서버 전용 — 인게임 로비 상점 창에서 특정 멤버에게 선반 배트를 꺼내 주었을 때,
        /// 현재 스폰된 해당 플레이어 오브젝트에 즉시 배트를 지급·장착한다.
        /// </summary>
        public static void ServerGrantBatToMember(ulong memberKey)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsServer || !Services.TryGet(out IStageShopService shop))
                return;

            foreach (NetworkClient client in network.ConnectedClientsList)
            {
                if (client == null || client.PlayerObject == null)
                    continue;
                if (!shop.TryGetMemberKey(client.ClientId, out ulong key) || key != memberKey)
                    continue;
                if (client.PlayerObject.TryGetComponent(out PlayerShoveController shove))
                    shove.ServerGrantBat();
            }
        }

        private void Update()
        {
            if (!IsOwner || _input == null || _camera == null || _settings == null
                || !_input.AttackPressedThisFrame || !Alive || BlockedByEquipment)
                return;

            bool usingBat = IsBatEquipped;
            if (usingBat)
            {
                if (Time.unscaledTime < _localNextSwingAt)
                    return;

                _localNextSwingAt = Time.unscaledTime + _settings.BatShoveCooldown;
                if (_batVisuals != null)
                    _batVisuals.TriggerSwing();

                if (TryFindTarget(out ulong batTargetId, _settings.BatShoveMaxDistance))
                {
                    ShoveRpc(batTargetId, _camera.transform.forward);
                }
                else
                {
                    PlayerShoveImpactEffect.PlayBatSwingWhoosh(
                        _camera.transform.position, _settings, isLocalParticipant: true);
                    RequestBatSwingRpc();
                }
                return;
            }

            if (TryFindTarget(out ulong targetId, _settings.ShoveMaxDistance))
                ShoveRpc(targetId, _camera.transform.forward);
        }

        private void LateUpdate()
        {
            if (_batVisuals == null || !IsSpawned)
                return;

            bool burrowed = _burrow != null && _burrow.IsBurrowed;
            bool lookLocked = _look != null && _look.LookLocked;
            _batVisuals.UpdateVisuals(
                isOwner: IsOwner,
                hasBat: _hasBat.Value,
                isEquipped: IsBatEquipped,
                alive: Alive,
                isBurrowed: burrowed,
                lookLocked: lookLocked,
                deltaTime: Time.deltaTime);
        }

        private bool Alive => _sanity == null || _sanity.HasSanity;

        /// <summary>걸레·드라이버를 든 동안 좌클릭은 그 장비가 쓴다.</summary>
        private bool BlockedByEquipment =>
            (_cleaning != null && _cleaning.IsMopEquipped) || (_driver != null && _driver.IsDriverEquipped);

        /// <summary>테스트용 — 현재 카메라 조준선에서 밀칠 수 있는 대상을 찾는다.</summary>
        internal bool TryFindTargetForTests(out ulong targetId, float reach) => TryFindTarget(out targetId, reach);

        /// <summary>
        /// 조준선에서 가장 가까운 것이 사거리 안의 살아 있는 다른 플레이어, 보이는 귀신, 바닥에 놓인 가구일 때만 대상이 된다.
        /// 의자·스툴처럼 작은 착석 가구 안에 플레이어가 앉아 있으면 등 뒤 조준선이 의자를 먼저 스쳐도
        /// 그 의자와 경계가 겹친 착석 플레이어를 맞힐 수 있게 허용한다.
        /// </summary>
        private bool TryFindTarget(out ulong targetId, float reach)
        {
            targetId = NoObjectId;
            Transform eye = _camera.transform;
            int count = Physics.RaycastNonAlloc(eye.position, eye.forward, _hits, reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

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

            NetworkObject owner = _hits[nearest].collider.GetComponentInParent<NetworkObject>();
            if (owner != null && owner != NetworkObject && IsShoveable(owner))
            {
                targetId = owner.NetworkObjectId;
                return true;
            }

            Collider blocker = _hits[nearest].collider;
            if (IsSmallSeatProp(blocker))
            {
                float maxSeatedDist = _hits[nearest].distance + 0.75f;
                float bestDist = float.PositiveInfinity;
                NetworkObject seatedPlayer = null;
                for (int i = 0; i < count; i++)
                {
                    if (i == nearest || _hits[i].collider.transform.IsChildOf(transform)
                        || _hits[i].distance > maxSeatedDist)
                        continue;

                    NetworkObject candidate = _hits[i].collider.GetComponentInParent<NetworkObject>();
                    if (candidate == null || candidate == NetworkObject
                        || !candidate.TryGetComponent(out PlayerMotor _)
                        || !IsShoveable(candidate))
                        continue;

                    if (_hits[i].distance < bestDist && blocker.bounds.Intersects(_hits[i].collider.bounds))
                    {
                        bestDist = _hits[i].distance;
                        seatedPlayer = candidate;
                    }
                }

                if (seatedPlayer != null)
                {
                    targetId = seatedPlayer.NetworkObjectId;
                    return true;
                }
            }

            return false;
        }

        private static bool IsSmallSeatProp(Collider col)
        {
            if (col == null)
                return false;
            Vector3 size = col.bounds.size;
            return size.x <= 1.15f && size.y <= 1.15f && size.z <= 1.15f;
        }

        /// <summary>밀칠 수 있는 대상인가(소유자 미리 판정·서버 재검사 공통).</summary>
        private static bool IsShoveable(NetworkObject target)
        {
            if (target.TryGetComponent(out PlayerMotor _))
                return target.TryGetComponent(out SanityNetworkState sanity) && sanity.HasSanity;
            if (target.TryGetComponent(out GhostPrototypeController ghost))
                return ghost.CanBeShoved;
            return target.TryGetComponent(out FurnitureGrabTarget furniture)
                && furniture.State == FurnitureState.Idle && furniture.CanBite;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ShoveRpc(ulong targetId, Vector3 aimDirection, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId == OwnerClientId)
                ServerTryShove(targetId, aimDirection);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestBatSwingRpc(RpcParams rpcParams = default)
        {
            if (!IsServer || rpcParams.Receive.SenderClientId != OwnerClientId
                || !Alive || _settings == null || !ServerUsingBat)
                return;

            float now = Time.unscaledTime;
            if (now < _serverNextSwingAt)
                return;
            _serverNextSwingAt = now + _settings.BatShoveCooldown * 0.85f;
            NotifyBatSwingRpc();
        }

        [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        private void NotifyBatSwingRpc()
        {
            // 소유자는 클릭 순간 이미 로컬 스윙·효과음을 재생했다. 원격 피어만 동기화한다.
            if (IsOwner)
                return;
            if (_batVisuals != null)
                _batVisuals.TriggerSwing();
            PlayerShoveImpactEffect.PlayBatSwingWhoosh(
                transform.position + Vector3.up * 0.9f, _settings, isLocalParticipant: false);
        }

        private bool ServerUsingBat =>
            _hasBat.Value && (_batEquipped.Value || (_cleaning != null && _cleaning.ServerHasBatEquipped));

        /// <summary>
        /// 서버 — 밀치기를 검증하고 대상 소유자에게 넉백을 보낸다. 배트를 들고 있으면 강화 사거리·홈런 속도를 적용한다.
        /// 성공하면 대상이 입 안 재물을 하나 뱉는다. 테스트가 RPC 없이 부를 수 있게 열어 두었다. 밀쳤으면 참.
        /// </summary>
        public bool ServerTryShove(ulong targetId, Vector3 aimDirection)
        {
            if (!IsServer || !Alive || _settings == null || !IsFinite(aimDirection)
                || targetId == NoObjectId || targetId == NetworkObjectId)
                return false;

            float now = Time.unscaledTime;
            if (now < _serverNextShoveAt
                || NetworkManager == null || NetworkManager.SpawnManager == null
                || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetId, out NetworkObject targetObject))
                return false;

            if (!targetObject.TryGetComponent(out PlayerMotor targetMotor))
                return ServerTryShoveObject(targetObject, aimDirection, now);

            if (!IsShoveable(targetObject)
                || !targetObject.TryGetComponent(out SanityNetworkState targetSanity) || !targetSanity.HasSanity
                || (targetObject.TryGetComponent(out MoleBurrowController burrow) && burrow.IsBurrowed))
                return false;

            bool usingBat = ServerUsingBat;
            float maxDistance = usingBat ? _settings.BatShoveMaxDistance : _settings.ShoveMaxDistance;
            Vector3 toTarget = targetMotor.transform.position - transform.position;
            Vector3 flat = new(toTarget.x, 0f, toTarget.z);
            if (flat.magnitude > PlayerShoveRules.ServerReach(maxDistance)
                || Mathf.Abs(toTarget.y) > 2.5f)
                return false;

            Vector3 direction = PlayerShoveRules.ResolveDirection(aimDirection, toTarget);
            if (direction == Vector3.zero)
                return false;

            bool ejectedFromSeat = false;
            ServerBeforePlayerKnockback?.Invoke(targetObject.OwnerClientId, ref direction, ref ejectedFromSeat);
            if (direction == Vector3.zero)
                return false;

            float speed = usingBat ? _settings.BatShoveMaxSpeed : _settings.ShoveMaxSpeed;
            float upward = usingBat ? _settings.BatShoveUpwardSpeed : _settings.ShoveUpwardSpeed;
            if (ejectedFromSeat)
                upward = Mathf.Max(upward, 3.2f);
            float cooldown = usingBat ? _settings.BatShoveCooldown : _settings.ShoveCooldown;

            _serverNextShoveAt = now + cooldown;
            targetMotor.ServerKnockback(PlayerShoveRules.KnockbackVelocity(direction, 1f, speed, upward));
            if (targetObject.TryGetComponent(out PlayerMouth mouth))
                mouth.ServerSpitFromHit(direction);

            Vector3 impactPoint = PlayerShoveRules.ComputeImpactPoint(
                transform.position, targetMotor.transform.position);
            if (IsSpawned)
                NotifyShoveImpactRpc(impactPoint, direction, targetId, usingBat);
            else
                PlayImpactEffects(impactPoint, direction, targetObject, usingBat);
            return true;
        }

        /// <summary>
        /// 서버 — 플레이어가 아닌 대상(귀신·가구)을 친다. 거리는 눈높이에서 대상 표면까지 잰다(큰 가구도 닿으면 된다).
        /// 귀신: 맞은 방향으로 밀리고 잠깐 기절(배트는 더 멀리·더 길게). 가구: 서버가 맞은 방향으로 속도를 더한다.
        /// </summary>
        private bool ServerTryShoveObject(NetworkObject targetObject, Vector3 aimDirection, float now)
        {
            if (!IsShoveable(targetObject))
                return false;

            bool usingBat = ServerUsingBat;
            float maxDistance = usingBat ? _settings.BatShoveMaxDistance : _settings.ShoveMaxDistance;
            Vector3 eye = transform.position + Vector3.up * ServerEyeHeight;
            Vector3 surface = ClosestPointOn(targetObject, eye);
            Vector3 toTarget = surface - transform.position;
            if ((surface - eye).magnitude > PlayerShoveRules.ServerReach(maxDistance))
                return false;

            Vector3 direction = PlayerShoveRules.ResolveDirection(aimDirection, toTarget);
            if (direction == Vector3.zero)
                direction = new Vector3(aimDirection.x, 0f, aimDirection.z).normalized;
            if (direction == Vector3.zero)
                return false;

            bool hit;
            if (targetObject.TryGetComponent(out GhostPrototypeController ghost))
            {
                hit = ghost.ServerApplyShove(direction,
                    usingBat ? _settings.GhostBatShoveDistance : _settings.GhostShoveDistance,
                    usingBat ? _settings.GhostBatStunSeconds : _settings.GhostStunSeconds,
                    _settings.GhostStunCooldown);
            }
            else
            {
                Rigidbody body = targetObject.GetComponent<Rigidbody>();
                hit = body != null && !body.isKinematic;
                if (hit)
                {
                    float speed = usingBat ? _settings.FurnitureBatShoveSpeed : _settings.FurnitureShoveSpeed;
                    body.WakeUp();
                    body.AddForce(direction * speed + Vector3.up * (speed * 0.15f), ForceMode.VelocityChange);
                }
            }
            if (!hit)
                return false;

            _serverNextShoveAt = now + (usingBat ? _settings.BatShoveCooldown : _settings.ShoveCooldown);
            if (IsSpawned)
                NotifyShoveImpactRpc(surface, direction, targetObject.NetworkObjectId, usingBat);
            else
                PlayImpactEffects(surface, direction, targetObject, usingBat);
            return true;
        }

        private const float ServerEyeHeight = 1.2f;

        /// <summary>대상의 켜진 충돌체(트리거 제외) 표면 중 <paramref name="point"/> 에 가장 가까운 점. 없으면 대상 위치.</summary>
        private static Vector3 ClosestPointOn(NetworkObject target, Vector3 point)
        {
            Vector3 best = target.transform.position;
            float bestSqr = float.PositiveInfinity;
            foreach (Collider part in target.GetComponentsInChildren<Collider>())
            {
                if (!part.enabled || part.isTrigger)
                    continue;
                Vector3 candidate = part is MeshCollider { convex: false } ? part.bounds.ClosestPoint(point)
                    : part.ClosestPoint(point);
                float sqr = (candidate - point).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = candidate;
                }
            }
            return best;
        }

        [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        private void NotifyShoveImpactRpc(Vector3 impactPoint, Vector3 direction, ulong targetObjectId, bool isBatHit)
        {
            if (!IsFinite(impactPoint) || !IsFinite(direction))
                return;

            NetworkObject targetObject = null;
            if (NetworkManager != null && NetworkManager.SpawnManager != null)
                NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetObjectId, out targetObject);

            PlayImpactEffects(impactPoint, direction, targetObject, isBatHit);
        }

        private void PlayImpactEffects(
            Vector3 impactPoint,
            Vector3 direction,
            NetworkObject targetObject,
            bool isBatHit)
        {
            if (isBatHit && _batVisuals != null && !_batVisuals.IsSwinging)
                _batVisuals.TriggerSwing();

            bool isShover = IsOwner;
            // 귀신·가구는 서버(호스트) 소유라 IsOwner 만으로는 호스트가 '맞은 사람'이 된다 — 플레이어만 피해자다.
            PlayerMotor targetMotor = null;
            bool hasTargetMotor = targetObject != null && targetObject.TryGetComponent(out targetMotor);
            bool isVictim = hasTargetMotor && targetObject.IsOwner;
            if (isVictim)
                targetMotor.NotifyLocalKnockbackIncoming();

            if (hasTargetMotor)
                targetMotor.TriggerShoveBodyRecoil(direction, isBatHit ? 1.55f : 1f);

            PlayerShoveImpactEffect.Play(
                impactPoint, direction, _settings, isLocalParticipant: isShover || isVictim, isBatHit: isBatHit);

            float punchScale = _settings != null ? _settings.ShoveCameraPunchScale : 1f;
            float hudIntensity = _settings != null ? Mathf.Clamp(_settings.ShoveEffectScale, 0.4f, 1.5f) : 1f;

            if (isShover)
            {
                if (_look != null)
                    _look.PlayShoveAttackPunch(punchScale * (isBatHit ? 1.38f : 1f));
                LocalShoveFeedback?.Invoke(
                    new ShoveFeedbackEvent(NetworkObjectId, true, impactPoint, direction, hudIntensity, isBatHit));
            }

            if (isVictim)
            {
                if (targetObject.TryGetComponent(out PlayerLook targetLook))
                    targetLook.PlayShoveHitPunch(direction, punchScale * (isBatHit ? 1.48f : 1f));
                LocalShoveFeedback?.Invoke(
                    new ShoveFeedbackEvent(targetObject.NetworkObjectId, false, impactPoint, direction, hudIntensity, isBatHit));
            }
        }

        private static bool IsFinite(Vector3 value)
            => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
