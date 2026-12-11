using System;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Loot
{
    /// <summary>
    /// 입에 넣는 것의 종류. 가구는 네트워크 오브젝트, 귀중품은 씬 번호, 시체는 그 플레이어의 네트워크 오브젝트로 가리킨다.
    /// 시체는 재물이 아니다(가치 0) — 부활 소환진까지 나르려고 문다(2026-12-11).
    /// </summary>
    public enum LootKind : byte
    {
        Furniture,
        Valuable,
        Corpse,
    }

    /// <summary>
    /// 재물 하나의 운반 방식 — 가구마다 직접 지정한다(사용자 결정 2026-11-27). <see cref="Auto"/> 는 크기로 판정한다
    /// (점유 용량이 최대 용량을 넘으면 끌기). theft-system.md §3.1·§5.
    /// </summary>
    public enum LootCarryMode : byte
    {
        /// <summary>지정 없음 — 점유 용량이 최대 용량(100) 이하면 입에, 넘으면 끌기.</summary>
        Auto,

        /// <summary>항상 입 안에 저장한다(점유 용량은 최대 용량을 넘지 않게 자른다).</summary>
        Mouth,

        /// <summary>항상 한쪽을 입 밖에 물고 끈다(입 안 용량을 쓰지 않는다).</summary>
        Drag,
    }

    /// <summary>F를 눌렀을 때 서버(와 미리보기 UI)가 내리는 판정 — theft-system.md §3.2 표.</summary>
    public enum BiteDecision : byte
    {
        /// <summary>재물 크기 ≤ 남은 용량 — 입 안에 저장한다.</summary>
        Swallow,

        /// <summary>남은 용량 &lt; 재물 크기 ≤ 최대 용량 — "입 안 공간 부족", 재물은 제자리에 남는다.</summary>
        NoSpace,

        /// <summary>재물 크기 &gt; 최대 용량 — 입 밖에 물고 바닥에 끈다.</summary>
        Drag,

        /// <summary>이미 큰 재물을 끄는 중 — 새 재물을 물 수 없다.</summary>
        BusyDragging,
    }

    /// <summary>입 안에 저장한 재물 하나. 서버가 쓰고 모든 피어가 읽는다(용량 게이지·볼 단계·이동 속도).</summary>
    public struct MouthItem : INetworkSerializeByMemcpy, IEquatable<MouthItem>
    {
        public LootKind Kind;
        public ulong Id;
        public byte Capacity;
        public byte Weight;
        public byte Price;

        public bool Equals(MouthItem other)
            => Kind == other.Kind && Id == other.Id && Capacity == other.Capacity
               && Weight == other.Weight && Price == other.Price;

        public override bool Equals(object obj) => obj is MouthItem other && Equals(other);

        public override int GetHashCode() => HashCode.Combine((byte)Kind, Id, Capacity, Weight, Price);
    }

    /// <summary>재물 하나의 크기·무게·가치와 끌기 강제 여부. 가구는 직접 지정한 값, 없으면 콜라이더 정의로 계산한다.</summary>
    public readonly struct LootMetrics
    {
        public readonly int Capacity;
        public readonly int Weight;
        public readonly int Price;

        /// <summary>운반 방식이 <see cref="LootCarryMode.Drag"/> 로 지정돼 크기와 상관없이 끈다.</summary>
        public readonly bool MustDrag;

        public LootMetrics(int capacity, int weight, int price, bool mustDrag = false)
        {
            Capacity = capacity;
            Weight = weight;
            Price = price;
            MustDrag = mustDrag;
        }
    }

    /// <summary>
    /// 입 운반의 순수 규칙 — 서버 판정과 소유자 미리보기(안내 문구)가 같은 함수를 쓴다.
    /// 원문 규칙은 docs/project/theft-system.md §3, 자동 계산 [TEMP] 규칙은 같은 문서 §5.
    /// </summary>
    public static class LootRules
    {
        /// <summary>정신력 금액표와 같은 4종 가격($). 가구 자동 가격도 이 안에서 고른다(TH-Q1).</summary>
        public static readonly int[] Prices = { 2, 3, 5, 10 };

        public static BiteDecision DecideBite(int itemCapacity, int usedCapacity, int maxCapacity, bool dragging,
            bool mustDrag = false)
        {
            if (dragging)
                return BiteDecision.BusyDragging;
            if (mustDrag || itemCapacity > maxCapacity)
                return BiteDecision.Drag;
            return itemCapacity <= maxCapacity - usedCapacity ? BiteDecision.Swallow : BiteDecision.NoSpace;
        }

        /// <summary>총 무게 1점당 <paramref name="perWeight"/> 감소, 상한 <paramref name="maxPenalty"/>. 결과는 이동 속도 배율.</summary>
        public static float SpeedMultiplier(int totalWeight, float perWeight, float maxPenalty)
        {
            float penalty = Mathf.Min(Mathf.Max(0, totalWeight) * perWeight, maxPenalty);
            return 1f - Mathf.Clamp01(penalty);
        }

        /// <summary>볼 부풂 단계 0~3 — 30 미만 0, 30~60 오른쪽 볼, 60~90 양쪽 볼, 90 이상 입이 잘 안 다물림.</summary>
        public static int CheekStage(int usedCapacity, int stage1, int stage2, int stage3)
        {
            if (usedCapacity >= stage3)
                return 3;
            if (usedCapacity >= stage2)
                return 2;
            return usedCapacity >= stage1 ? 1 : 0;
        }

        /// <summary>[TEMP] 경계 상자 부피(㎥) → 점유 용량.</summary>
        public static int CapacityFromVolume(float volume, float perCubicMeter, int minimum)
            => Mathf.Max(Mathf.Max(1, minimum), Mathf.RoundToInt(Mathf.Max(0f, volume) * perCubicMeter));

        /// <summary>[TEMP] 질량(kg) → 무게 점수.</summary>
        public static int WeightFromMass(float mass, float perKilogram)
            => Mathf.Max(0, Mathf.RoundToInt(Mathf.Max(0f, mass) * perKilogram));

        /// <summary>
        /// 가구 하나의 크기·무게·가치를 정한다 — 직접 지정한 값이 먼저이고, 없는 것만 자동 값을 쓴다.
        /// <paramref name="capacityOverride"/> 0·<paramref name="weightOverride"/> −1·<paramref name="priceOverride"/> 0 이 '지정 없음'.
        /// </summary>
        public static LootMetrics ResolveFurniture(LootCarryMode mode, int capacityOverride, int weightOverride, int priceOverride,
            int autoCapacity, int autoWeight, int mouthCapacity, int twoMax, int threeMax)
        {
            int capacity = capacityOverride > 0 ? capacityOverride : autoCapacity;
            bool mustDrag = mode == LootCarryMode.Drag;
            if (mode == LootCarryMode.Mouth)
                capacity = Mathf.Clamp(capacity, 1, Mathf.Max(1, mouthCapacity));
            int weight = weightOverride >= 0 ? weightOverride : autoWeight;
            int price = priceOverride > 0
                ? priceOverride
                : mustDrag ? 10 : FurniturePrice(capacity, twoMax, threeMax, mouthCapacity);
            return new LootMetrics(capacity, weight, price, mustDrag);
        }

        /// <summary>[TEMP] 가구 점유 용량 → 가격. 작을수록 싸고, 입에 안 들어가는(끄는) 가구가 가장 비싸다.</summary>
        public static int FurniturePrice(int capacity, int twoMax, int threeMax, int mouthCapacity)
        {
            if (capacity <= twoMax)
                return 2;
            if (capacity <= threeMax)
                return 3;
            return capacity <= mouthCapacity ? 5 : 10;
        }

        /// <summary>재물 내구도 최댓값. 가구 내구도(<c>FurnitureNetworkPhysics.FullDurability</c>)와 같다.</summary>
        public const int FullDurability = 100;

        /// <summary>
        /// 정산 가치 = 원가 × 내구도% (2026-12-11 사용자 확정, theft-system.md TH-Q9). 반올림은 0.5 에서 올린다.
        /// 내구도는 0~100 으로 자른다 — 0이면 0원이지만 재물은 사라지지 않는다.
        /// </summary>
        public static int DurabilityScaledPrice(int price, int durability)
        {
            if (price <= 0)
                return 0;
            int clamped = Mathf.Clamp(durability, 0, FullDurability);
            return (int)Math.Round(price * (double)clamped / FullDurability, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// 루트 로컬 공간에서 콜라이더들의 정의(꺼져 있어도 된다)를 감싸는 상자의 부피(㎥). 루트 스케일까지 반영한다.
        /// 모든 피어가 같은 프리팹·씬에서 같은 값을 얻는다 — 소유자 안내 문구와 서버 판정이 어긋나지 않는다.
        /// </summary>
        public static float MeasureVolume(Transform root, Collider[] colliders)
        {
            if (root == null || colliders == null)
                return 0f;

            bool any = false;
            Vector3 min = Vector3.zero;
            Vector3 max = Vector3.zero;
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            foreach (Collider collider in colliders)
            {
                if (collider == null || collider.isTrigger || !TryGetLocalBounds(collider, out Bounds local))
                    continue;

                Matrix4x4 toRootSpace = toRoot * collider.transform.localToWorldMatrix;
                Vector3 c = local.center;
                Vector3 e = local.extents;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = c + new Vector3(
                        (i & 1) == 0 ? -e.x : e.x,
                        (i & 2) == 0 ? -e.y : e.y,
                        (i & 4) == 0 ? -e.z : e.z);
                    Vector3 p = toRootSpace.MultiplyPoint3x4(corner);
                    if (!any)
                    {
                        min = max = p;
                        any = true;
                    }
                    else
                    {
                        min = Vector3.Min(min, p);
                        max = Vector3.Max(max, p);
                    }
                }
            }

            if (!any)
                return 0f;
            Vector3 size = Vector3.Scale(max - min, Abs(root.lossyScale));
            return size.x * size.y * size.z;
        }

        private static bool TryGetLocalBounds(Collider collider, out Bounds bounds)
        {
            switch (collider)
            {
                case BoxCollider box:
                    bounds = new Bounds(box.center, box.size);
                    return true;
                case SphereCollider sphere:
                    bounds = new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f));
                    return true;
                case CapsuleCollider capsule:
                {
                    float d = capsule.radius * 2f;
                    Vector3 size = new(d, d, d);
                    size[capsule.direction] = Mathf.Max(d, capsule.height);
                    bounds = new Bounds(capsule.center, size);
                    return true;
                }
                case MeshCollider mesh when mesh.sharedMesh != null:
                    bounds = mesh.sharedMesh.bounds;
                    return true;
                default:
                    bounds = default;
                    return false;
            }
        }

        private static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
