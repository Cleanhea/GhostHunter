using GhostHunter.Core;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Interaction
{
    /// <summary>
    /// 소유자 조준선이 닿은 가구에 외곽선을 켠다(물 수 있으면 흰색, 못 물면 회색). 물기 판정 자체는
    /// <see cref="PlayerMouth"/> 가 하고, 이 컴포넌트는 표시와 크로스헤어용 현재 대상만 맡는다.
    /// </summary>
    [DefaultExecutionOrder(0)]
    [DisallowMultipleComponent]
    public sealed class FurnitureTargeter : NetworkBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private MouthCarrySettings _settings;

        private FurnitureGrabTarget _currentTarget;

        public FurnitureGrabTarget CurrentTarget => _currentTarget;
        public bool HasTarget => _currentTarget != null;

        /// <summary>소유자 조준 카메라. 개발 HUD가 월드 좌표를 화면에 투영할 때 쓴다.</summary>
        public Camera AimCamera => _camera;

        private ILocalPlayerContext _localPlayer;

        public override void OnNetworkSpawn()
        {
            if (!IsOwner)
            {
                enabled = false;
                return;
            }

            _localPlayer = Services.Get<ILocalPlayerContext>();
            _localPlayer.Register(this);
        }

        public override void OnNetworkDespawn()
        {
            _localPlayer?.Unregister(this);
            _localPlayer = null;

            SetRaycastTarget(null);
        }

        private void Update()
        {
            if (_camera == null || _settings == null)
                return;

            FurnitureGrabTarget hitTarget = null;
            Ray ray = new(_camera.transform.position, _camera.transform.forward);

            if (Physics.Raycast(
                    ray,
                    out RaycastHit hit,
                    _settings.BiteRange,
                    GameLayers.FurnitureMask,
                    QueryTriggerInteraction.Ignore))
            {
                hitTarget = hit.collider.GetComponentInParent<FurnitureGrabTarget>();
            }

            SetRaycastTarget(hitTarget);
        }

        private void SetRaycastTarget(FurnitureGrabTarget target)
        {
            if (_currentTarget == target)
                return;

            if (_currentTarget != null
                && _currentTarget.TryGetComponent(out FurnitureOutline previousOutline))
            {
                previousOutline.SetTargeted(false);
            }

            _currentTarget = target;

            if (_currentTarget != null
                && _currentTarget.TryGetComponent(out FurnitureOutline currentOutline))
            {
                currentOutline.SetTargeted(true);
            }
        }
    }
}
