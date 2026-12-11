using GhostHunter.Gameplay.Ghost;
using UnityEngine;

namespace GhostHunter.Gameplay.Map
{
    /// <summary>
    /// 재물 반출(정산) 구역 = <b>드릴카 실내 짐칸</b>(2026-12-11 사용자 확정 "모든 재물은 드릴카 안에 실어야 정산").
    /// 2026-10-04 부터 드릴카 밖 오른쪽 땅에 있던 구역을 실내로 되돌렸다 — 대신 드릴카를 키우고 실내 소품을 비워
    /// 큰 가구도 뒷문·램프로 끌고 들어갈 수 있게 했다(stage-system.md §2.1). 가구는 포장 규칙으로, 귀중품은 이 안에 뱉으면 정산된다.
    /// 드릴카 모델 프리팹은 구역을 저장해 두고, 임시 상자(ProtoTypeGame)에서는 <see cref="CreateInsideDrillCar"/> 가
    /// 상자 안에 런타임으로 만든다. 플레이어에게는 <see cref="FurnitureDeliveryZoneView"/> 가 짐칸 바닥에 칠한 주황 페인트와
    /// 빛나는 외곽선·중앙의 가구 내려놓기 심볼로 구역을 보여 준다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FurnitureDeliveryZone : MonoBehaviour
    {
        // 임시 상자 안에 만들 때 바닥 아래로 내리는 깊이(m) — 바닥에 놓인 가구 원점이 들어가게. 드릴카 모델 프리팹은 저장된 값을 쓴다.
        private const float BelowFloor = 0.3f;
        private static readonly Vector3 DefaultSize = new(4f, 3.5f, 4f);

        private static FurnitureDeliveryZone _active;

        [Tooltip("반출 구역 상자 크기(m). 오브젝트 위치가 상자 중심이다. 바닥에 놓인 가구의 원점이 들어가도록 땅보다 조금 아래까지 덮는다.")]
        [SerializeField] private Vector3 _size = DefaultSize;

        [Tooltip("바닥에 칠한 주황 페인트(#C65A20)·흰 외곽선(#FFFFFF)·중앙 가구 내려놓기 심볼·주황 조명으로 구역을 꾸민다(FurnitureDeliveryZoneView, 아래로 땅을 찾아 그 높이에). " +
            "필드 이름은 예전 바닥 표시판 때의 것을 직렬화 호환을 위해 그대로 둔다.")]
        [SerializeField] private bool _showFloorMarker = true;

        /// <summary>구역 상자 크기(m, 로컬). 중심은 오브젝트 위치다.</summary>
        public Vector3 Size => _size;

        /// <summary>지금 판정에 쓰는 구역. 씬에 없으면 null.</summary>
        public static FurnitureDeliveryZone Current => _active;

        /// <summary>월드 → 구역 로컬 변환. 가구가 구역에 얼마나 들어 있는지 셀 때 쓴다(<see cref="FurniturePackingRule"/>).</summary>
        internal Matrix4x4 WorldToLocal => transform.worldToLocalMatrix;

        public static bool Contains(Vector3 position)
        {
            if (_active == null)
                return false;
            Vector3 local = _active.transform.InverseTransformPoint(position);
            Vector3 half = _active._size * 0.5f;
            return Mathf.Abs(local.x) <= half.x
                && Mathf.Abs(local.y) <= half.y
                && Mathf.Abs(local.z) <= half.z;
        }

        /// <summary>
        /// 씬에 반출 구역이 없으면 임시 드릴카 상자(안전 구역) 안 전체에 만든다. 드릴카 모델에는 이미 들어 있다.
        /// 상자를 스폰 줄 뒤로 옮긴 <b>다음에</b> 불러야 한다(상자 크기가 그때 정해진다).
        /// </summary>
        public static void CreateInsideDrillCar()
        {
            // 설치자가 씬 오브젝트의 OnEnable 보다 먼저 불릴 수 있어 _active 만으로는 모른다.
            if (_active != null || FindFirstObjectByType<FurnitureDeliveryZone>() != null)
                return;
            DrillCarSafeZone car = FindFirstObjectByType<DrillCarSafeZone>();
            if (car == null)
                return;

            GameObject root = new("FurnitureDeliveryZone");
            root.transform.SetParent(car.transform, false);
            // 안전 구역과 같은 상자를 바닥 아래로 조금 늘린다(바닥에 놓인 가구 원점이 들어가게).
            Vector3 size = car.Size + new Vector3(0f, BelowFloor, 0f);
            root.transform.localPosition = new Vector3(0f, -BelowFloor * 0.5f, 0f);
            FurnitureDeliveryZone zone = root.AddComponent<FurnitureDeliveryZone>();
            zone._size = size;
            zone._showFloorMarker = true;
        }

        private void OnEnable()
        {
            if (_active == null)
                _active = this;
        }

        private void Start()
        {
            if (_showFloorMarker && GetComponent<FurnitureDeliveryZoneView>() == null)
                gameObject.AddComponent<FurnitureDeliveryZoneView>();
        }

        private void OnDisable()
        {
            if (_active == this)
                _active = null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.9f);
            Gizmos.DrawWireCube(Vector3.zero, _size);
        }
    }
}
