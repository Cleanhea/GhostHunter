using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 맨손 플레이어 밀치기의 순수 계산(방향·속도·넉백 감속·서버 거리 허용치) → docs/architecture/throw-system.md §6.
    /// 네트워크와 무관해 EditMode 테스트로 덮는다.
    /// </summary>
    public static class PlayerShoveRules
    {
        /// <summary>
        /// 밀려나는 수평 방향. 밀친 사람의 조준 방향을 수평으로 눕힌 것이고, 거의 수직으로 보고 있으면
        /// (수평 성분이 거의 없으면) 밀친 사람 → 대상 방향으로 대신한다. 둘 다 없으면 0.
        /// </summary>
        public static Vector3 ResolveDirection(Vector3 aimDirection, Vector3 shoverToTarget)
        {
            Vector3 flat = new(aimDirection.x, 0f, aimDirection.z);
            if (flat.sqrMagnitude < 0.0025f)
                flat = new Vector3(shoverToTarget.x, 0f, shoverToTarget.z);

            return flat.sqrMagnitude < 1e-6f ? Vector3.zero : flat.normalized;
        }

        /// <summary>
        /// 슬롯머신 등 벽면 기기 앞에 앉은 플레이어를 뒤에서 기기 쪽으로 밀쳤을 때
        /// 기기 앞면에 막혀 제자리에 멈추지 않도록 기기 바깥(<paramref name="openDirection"/>) 쪽으로
        /// 반사·비켜 튕겨 나가는 수평 방향을 계산한다.
        /// 이미 기기 바깥·옆쪽으로 밀친 경우(<c>dot &gt;= -0.25</c>)는 원래 방향을 그대로 유지한다.
        /// </summary>
        public static Vector3 DeflectFromFrontBlocker(Vector3 flatDirection, Vector3 openDirection)
        {
            Vector3 dir = new(flatDirection.x, 0f, flatDirection.z);
            if (dir.sqrMagnitude < 1e-6f)
                return Vector3.zero;
            dir.Normalize();

            Vector3 open = new(openDirection.x, 0f, openDirection.z);
            if (open.sqrMagnitude < 1e-6f)
                return dir;
            open.Normalize();

            float dot = Vector3.Dot(dir, open);
            if (dot >= -0.25f)
                return dir;

            // 기기 앞면 법선(open) 기준으로 반사해 바깥 통로로 튕겨 보낸다.
            // 정면 직각(측면 성분 거의 0)으로 때렸으면 가해자와 정면으로 겹치지 않게 측면 성분을 섞는다.
            Vector3 lateral = dir - open * dot;
            if (lateral.sqrMagnitude < 0.04f)
            {
                Vector3 side = Vector3.Cross(Vector3.up, open).normalized;
                return (open * 0.78f + side * 0.62f).normalized;
            }

            Vector3 reflected = Vector3.Reflect(dir, open);
            reflected.y = 0f;
            return reflected.sqrMagnitude < 1e-6f ? open : reflected.normalized;
        }

        /// <summary>대상이 받는 속도: 수평 <c>direction × maxSpeed × ratio</c> + 위 <c>upwardSpeed × ratio</c>.</summary>
        public static Vector3 KnockbackVelocity(Vector3 direction, float forceRatio, float maxSpeed, float upwardSpeed)
        {
            float ratio = Mathf.Clamp01(forceRatio);
            return direction * (maxSpeed * ratio) + Vector3.up * (upwardSpeed * ratio);
        }

        /// <summary>수평 넉백 속도를 <c>deceleration × dt</c> 만큼 0 쪽으로 줄인다.</summary>
        public static Vector3 DecayKnockback(Vector3 knockback, float deceleration, float deltaTime)
        {
            return Vector3.MoveTowards(knockback, Vector3.zero, Mathf.Max(0f, deceleration) * deltaTime);
        }

        /// <summary>
        /// 서버가 밀치기를 받아들이는 두 몸 사이 수평 거리 상한. 클라이언트는 눈 → 몸 표면 거리로 재므로
        /// 몸 반지름 둘(<paramref name="bodyPadding"/>)과 지연 여유(×1.2)를 더한다.
        /// </summary>
        public static float ServerReach(float shoveMaxDistance, float bodyPadding = 0.8f)
        {
            return shoveMaxDistance * 1.2f + bodyPadding;
        }

        public static bool IsFinite(Vector3 value)
        {
            return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
        }

        /// <summary>
        /// 밀치기 충돌 이펙트가 터질 월드 지점. 미는 사람과 대상 사이의 가슴 높이(약 58% 지점)로 잡아
        /// 1인칭 시야를 가리지 않으면서 양쪽과 관전자 모두에게 타격 지점이 또렷하게 보이게 한다.
        /// </summary>
        public static Vector3 ComputeImpactPoint(Vector3 shoverPosition, Vector3 targetPosition, float chestHeight = 0.95f)
        {
            return Vector3.Lerp(shoverPosition, targetPosition, 0.58f) + Vector3.up * chestHeight;
        }
    }
}
