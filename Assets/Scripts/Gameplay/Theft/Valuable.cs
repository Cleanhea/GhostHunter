using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using UnityEngine;

namespace GhostHunter.Gameplay.Theft
{
    /// <summary>
    /// 입으로 옮기는 귀중품 하나(theft-system.md). 조준하고 F를 누르면 입 안에 저장되고(모든 피어에서 숨는다), R로 뱉으면
    /// 그 자리 바닥에 놓인다. 반출 구역에 뱉어 넣으면 정산되고 사라진다(한 번만 정산된다).
    /// 네트워크 오브젝트가 아니다 — 씬 배치 <c>NetworkObject</c> 해시 문제를 피하려고 같은 씬 파일에서 모든 피어가 똑같이
    /// 계산하는 <see cref="Id"/>(씬 이름 + <b>처음</b> 위치)로 서로를 가리킨다. 뱉어서 옮겨진 뒤에도 번호는 그대로다.
    /// 물리 몸이 없어 뱉으면 서버가 정한 착지점에 바로 놓인다. 상태는 <see cref="StageTheftService"/> 가 들고, 전달은
    /// <see cref="PlayerTheft"/> RPC 가 한다.
    ///
    /// <b>[TEMP] 외형:</b> 귀중품 아트가 없어 프리팹의 <see cref="_size"/> 로 상자 메시를 코드에서 만든다(스케일 1 규칙).
    /// 가구 위가 아니라 고정된 바닥·붙박이 위에 둔다 — 가구에 얹으면 가구가 움직일 때 공중에 남는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class Valuable : MonoBehaviour
    {
        [Tooltip("가격($). 정신력 금액표와 같은 4종(TH-Q1 확정).")]
        [SerializeField] private ValuablePrice _price = ValuablePrice.Two;

        [Tooltip("[TEMP] 코드로 만드는 상자 외형·콜라이더 크기(m). 원점이 바닥 가운데다.")]
        [SerializeField] private Vector3 _size = new(0.24f, 0.1f, 0.16f);

        [Tooltip("입 안 점유 용량. 0이면 크기(부피)로 자동 계산한다 [TEMP].")]
        [SerializeField, Min(0)] private int _capacityOverride;

        [Tooltip("무게 점수. 귀중품은 기본 0점(원문 예: 시계 0점). 1점당 이동 속도 3% 감소.")]
        [SerializeField, Min(0)] private int _weight;

        [SerializeField] private MeshFilter _meshFilter;
        [SerializeField] private MeshRenderer _renderer;
        [SerializeField] private BoxCollider _collider;

        private Mesh _runtimeMesh;
        private DetectionTargetMarker _detectionMarker;
        private bool _idComputed;
        private int _id;

        public int Price => (int)_price;

        /// <summary>
        /// 내구도 0~100(2026-12-11). 밀쳐지거나 귀신에게 맞아 억지로 뱉으면 깎이고, 정산 가치는 원가 × 내구도% 다.
        /// 서버가 원본이다 — 정산을 서버만 하므로 클라이언트에는 복제하지 않는다. 0이 되어도 사라지지 않는다.
        /// </summary>
        public int Durability { get; private set; } = LootRules.FullDurability;

        /// <summary>지금 내구도로 정산하면 받는 금액.</summary>
        public int CurrentValue => LootRules.DurabilityScaledPrice(Price, Durability);

        /// <summary>서버 — 내구도를 깎는다(0 아래로는 안 내려간다). 실제로 깎인 양을 돌려준다.</summary>
        public int ApplyDamage(int amount)
        {
            if (amount <= 0 || IsDelivered)
                return 0;
            int before = Durability;
            Durability = Mathf.Max(0, before - amount);
            return before - Durability;
        }

        /// <summary>모든 피어 — 서버가 알려 준 내구도로 맞춘다(뱉어 놓을 때 함께 온다).</summary>
        public void SetDurability(int durability)
            => Durability = Mathf.Clamp(durability, 0, LootRules.FullDurability);

        /// <summary>누군가의 입 안에 있다(숨어 있다).</summary>
        public bool IsInMouth { get; private set; }

        /// <summary>반출 구역에 뱉어 넣어 정산됐다(숨어 있고 다시 물 수 없다).</summary>
        public bool IsDelivered { get; private set; }

        /// <summary>바닥에 놓여 있어 물 수 있다.</summary>
        public bool IsAvailable => !IsInMouth && !IsDelivered;
        public Collider Collider => _collider;
        public Vector3 Size => _size;

        /// <summary>
        /// 씬 안에서 귀중품을 가리키는 번호. 처음 읽을 때 씬 이름과 <b>그때의</b> 위치(mm 반올림)로 정한다 —
        /// 씬을 연 직후라 모든 피어에서 같은 값이다. 같은 자리에 두 개를 두면 겹치므로 배치 검사가 막는다.
        /// </summary>
        public int Id
        {
            get
            {
                if (!_idComputed)
                {
                    _id = ComputeId(gameObject.scene.name, transform.position);
                    _idComputed = true;
                }
                return _id;
            }
        }

        private void Awake()
        {
            _ = Id;
            if (_collider == null)
                _collider = GetComponent<BoxCollider>();
            _collider.size = _size;
            _collider.center = new Vector3(0f, _size.y * 0.5f, 0f);
            if (_meshFilter != null && _meshFilter.sharedMesh == null)
            {
                _runtimeMesh = CreateBoxMesh(_size);
                _meshFilter.sharedMesh = _runtimeMesh;
            }
            if (!TryGetComponent(out _detectionMarker))
                _detectionMarker = gameObject.AddComponent<DetectionTargetMarker>();
            _detectionMarker.SetTargetActive(IsAvailable);
        }

        private void OnDestroy()
        {
            if (_runtimeMesh != null)
                Destroy(_runtimeMesh);
        }

        /// <summary>점유 용량·무게·가치. 용량은 크기(부피)로 자동 계산한다([TEMP]).</summary>
        public int Capacity => _capacityOverride > 0 ? _capacityOverride : LootRules.CapacityFromVolume(_size.x * _size.y * _size.z, 250f, 1);

        public LootMetrics Metrics(MouthCarrySettings settings)
        {
            int capacity = _capacityOverride > 0 || settings == null
                ? Capacity
                : LootRules.CapacityFromVolume(_size.x * _size.y * _size.z, settings.CapacityPerCubicMeter, settings.MinimumCapacity);
            return new LootMetrics(capacity, _weight, Price);
        }

        /// <summary>입 안에 넣는다(모든 피어) — 숨긴다.</summary>
        public void MarkInMouth()
        {
            if (IsDelivered)
                return;
            IsInMouth = true;
            SetVisible(false);
        }

        /// <summary>뱉어진 자리(바닥 점, 방향)에 다시 놓는다(모든 피어).</summary>
        public void PlaceAt(Vector3 position, float yaw)
        {
            if (IsDelivered)
                return;
            IsInMouth = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            SetVisible(true);
        }

        /// <summary>반출 정산된 귀중품을 숨긴다(모든 피어). 다시 부르면 아무것도 하지 않는다.</summary>
        public void MarkDelivered()
        {
            if (IsDelivered)
                return;
            IsDelivered = true;
            IsInMouth = false;
            SetVisible(false);
        }

        private void SetVisible(bool visible)
        {
            if (_renderer != null)
                _renderer.enabled = visible;
            if (_collider != null)
                _collider.enabled = visible;
            if (_detectionMarker != null)
                _detectionMarker.SetTargetActive(visible && IsAvailable);
        }

        /// <summary>씬 이름과 위치(mm 반올림)의 FNV-1a 해시.</summary>
        public static int ComputeId(string sceneName, Vector3 position)
        {
            unchecked
            {
                uint hash = 2166136261u;
                foreach (char c in sceneName ?? string.Empty)
                    hash = (hash ^ c) * 16777619u;
                hash = Mix(hash, Mathf.RoundToInt(position.x * 1000f));
                hash = Mix(hash, Mathf.RoundToInt(position.y * 1000f));
                hash = Mix(hash, Mathf.RoundToInt(position.z * 1000f));
                return (int)hash;
            }
        }

        private static uint Mix(uint hash, int value)
        {
            unchecked
            {
                for (int i = 0; i < 4; i++)
                    hash = (hash ^ (uint)((value >> (i * 8)) & 0xFF)) * 16777619u;
                return hash;
            }
        }

        private static Mesh CreateBoxMesh(Vector3 size)
        {
            float x = size.x * 0.5f;
            float z = size.z * 0.5f;
            float y = size.y;
            Vector3[] corners =
            {
                new(-x, 0f, -z), new(x, 0f, -z), new(x, 0f, z), new(-x, 0f, z),
                new(-x, y, -z), new(x, y, -z), new(x, y, z), new(-x, y, z),
            };
            int[][] faces =
            {
                new[] { 4, 5, 6, 7 }, // 위
                new[] { 3, 2, 1, 0 }, // 아래
                new[] { 0, 1, 5, 4 }, // 앞(-Z)
                new[] { 2, 3, 7, 6 }, // 뒤(+Z)
                new[] { 1, 2, 6, 5 }, // 오른쪽(+X)
                new[] { 3, 0, 4, 7 }, // 왼쪽(-X)
            };
            var vertices = new Vector3[24];
            var triangles = new int[36];
            for (int f = 0; f < faces.Length; f++)
            {
                for (int v = 0; v < 4; v++)
                    vertices[f * 4 + v] = corners[faces[f][v]];
                int t = f * 6;
                int b = f * 4;
                triangles[t] = b;
                triangles[t + 1] = b + 2;
                triangles[t + 2] = b + 1;
                triangles[t + 3] = b;
                triangles[t + 4] = b + 3;
                triangles[t + 5] = b + 2;
            }
            var mesh = new Mesh { name = "ValuableTempBox", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDrawGizmos()
        {
            // 외형을 런타임에만 만들어서 Scene 뷰에서 자리가 보이도록 그린다.
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.82f, 0.2f, 0.9f);
            Gizmos.DrawCube(new Vector3(0f, _size.y * 0.5f, 0f), _size);
        }
    }
}
