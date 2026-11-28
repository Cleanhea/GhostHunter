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
    /// 소유자는 대상과 조준 방향만 보내고, 서버가 생존·거리·쿨다운을 검사해 속도를 정한다. 실제 이동은 대상 소유자의
    /// <see cref="PlayerMotor"/> 가 넉백으로 더한다(이동은 소유자 권위, ADR-0008). 밀쳐진 사람은 입 안 재물을 하나 뱉는다.
    /// 파일·클래스 GUID는 옛 GrabController 것을 이어받았다(Player 프리팹 참조 유지).
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class PlayerShoveController : NetworkBehaviour
    {
        public const ulong NoObjectId = ulong.MaxValue;

        [SerializeField] private PlayerInputReader _input;
        [SerializeField] private Camera _camera;
        [SerializeField] private MouthCarrySettings _settings;

        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private SanityNetworkState _sanity;
        private PlayerCleaningController _cleaning;
        private PlayerFurnitureDriverController _driver;
        private float _serverNextShoveAt;

        public MouthCarrySettings Settings => _settings;

        private void Awake()
        {
            _sanity = GetComponent<SanityNetworkState>();
            _cleaning = GetComponent<PlayerCleaningController>();
            _driver = GetComponent<PlayerFurnitureDriverController>();
        }

        private void Update()
        {
            if (!IsOwner || _input == null || _camera == null || _settings == null
                || !_input.AttackPressedThisFrame || !Alive || BlockedByEquipment)
                return;

            if (TryFindTarget(out ulong targetId))
                ShoveRpc(targetId, _camera.transform.forward);
        }

        private bool Alive => _sanity == null || _sanity.HasSanity;

        /// <summary>걸레·드라이버를 든 동안 좌클릭은 그 장비가 쓴다.</summary>
        private bool BlockedByEquipment =>
            (_cleaning != null && _cleaning.IsMopEquipped) || (_driver != null && _driver.IsDriverEquipped);

        /// <summary>조준선에서 가장 가까운 것이 사거리 안의 살아 있는 다른 플레이어일 때만 대상이 된다.</summary>
        private bool TryFindTarget(out ulong targetId)
        {
            targetId = NoObjectId;
            Transform eye = _camera.transform;
            float reach = _settings.ShoveMaxDistance;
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
            if (owner == null || owner == NetworkObject
                || !owner.TryGetComponent(out PlayerMotor _)
                || !owner.TryGetComponent(out SanityNetworkState sanity) || !sanity.HasSanity)
                return false;
            targetId = owner.NetworkObjectId;
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ShoveRpc(ulong targetId, Vector3 aimDirection, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId == OwnerClientId)
                ServerTryShove(targetId, aimDirection);
        }

        /// <summary>
        /// 서버 — 밀치기를 검증하고 대상 소유자에게 넉백을 보낸다. 성공하면 대상이 입 안 재물을 하나 뱉는다.
        /// 테스트가 RPC 없이 부를 수 있게 열어 두었다. 밀쳤으면 참.
        /// </summary>
        public bool ServerTryShove(ulong targetId, Vector3 aimDirection)
        {
            if (!IsServer || !Alive || _settings == null || !IsFinite(aimDirection)
                || targetId == NoObjectId || targetId == NetworkObjectId)
                return false;

            float now = Time.unscaledTime;
            if (now < _serverNextShoveAt
                || NetworkManager == null || NetworkManager.SpawnManager == null
                || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetId, out NetworkObject targetObject)
                || !targetObject.TryGetComponent(out PlayerMotor targetMotor)
                || !targetObject.TryGetComponent(out SanityNetworkState targetSanity) || !targetSanity.HasSanity
                || (targetObject.TryGetComponent(out MoleBurrowController burrow) && burrow.IsBurrowed))
                return false;

            Vector3 toTarget = targetMotor.transform.position - transform.position;
            Vector3 flat = new(toTarget.x, 0f, toTarget.z);
            if (flat.magnitude > PlayerShoveRules.ServerReach(_settings.ShoveMaxDistance)
                || Mathf.Abs(toTarget.y) > 2.5f)
                return false;

            Vector3 direction = PlayerShoveRules.ResolveDirection(aimDirection, toTarget);
            if (direction == Vector3.zero)
                return false;

            _serverNextShoveAt = now + _settings.ShoveCooldown;
            targetMotor.ServerKnockback(PlayerShoveRules.KnockbackVelocity(
                direction, 1f, _settings.ShoveMaxSpeed, _settings.ShoveUpwardSpeed));
            if (targetObject.TryGetComponent(out PlayerMouth mouth))
                mouth.ServerSpitFromHit(direction);
            return true;
        }

        private static bool IsFinite(Vector3 value)
            => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
