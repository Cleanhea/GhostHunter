using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Loot;
using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 입에 문 큰 가구와 플레이어(<see cref="CharacterController"/>) 사이의 양방향 물리 구속.
    /// 서버 가구 강체(ADR-0010)와 소유자 이동(ADR-0008)이 서로를 당긴다 — 가구가 벽에 걸리면 플레이어가 더 멀어지지 못하고,
    /// 가구가 떨어지거나 충격으로 밀리면 플레이어도 문 점에 딸려 이동한다. 새 네트워크 상태 없이 기존 복제 값만 읽는다.
    /// </summary>
    internal sealed class DragTether
    {
        internal const float MaxTetherPullSpeed = 30f;
        private const float MaxNetworkLeadDistance = 0.6f;
        private const float MaxNetworkSlackBonus = 0.25f;
        private const float ClientVelocitySmoothTime = 0.05f;
        private const float CarriedGroundDeceleration = 10f;
        private const float CarriedAirDeceleration = 2f;

        private ulong _trackedId = PlayerMouth.NoObject;
        private float _elapsed;
        private float _initialHorizontalGap;
        private float _upAllowance;
        private float _downAllowance;
        private Vector3 _carriedPlanarVelocity;
        private Vector3 _lastClientGrip;
        private Vector3 _clientGripVelocity;
        private bool _hasLastClientGrip;

        /// <summary>끌기가 끝나거나 텔레포트·잠금으로 기준을 버릴 때 초기화한다.</summary>
        public void Reset()
        {
            _trackedId = PlayerMouth.NoObject;
            _elapsed = 0f;
            _initialHorizontalGap = 0f;
            _upAllowance = 0f;
            _downAllowance = 0f;
            _carriedPlanarVelocity = Vector3.zero;
            _clientGripVelocity = Vector3.zero;
            _hasLastClientGrip = false;
        }

        /// <summary>
        /// 이번 프레임의 플레이어 이동 변위와 수직 속도에 끌고 있는 가구의 구속·물리 반응을 적용한다.
        /// </summary>
        public void Apply(
            Vector3 playerFeet,
            Vector3 mouthOffset,
            FurnitureGrabTarget dragged,
            MouthCarrySettings settings,
            bool grounded,
            float deltaTime,
            float networkLeadSeconds,
            ref Vector3 displacement,
            ref float verticalVelocity)
        {
            if (dragged == null || settings == null || deltaTime <= 1e-6f)
            {
                Reset();
                return;
            }

            Vector3 currentMouth = playerFeet + mouthOffset;
            Vector3 grip = dragged.GripWorldPosition;
            bool canPivot = dragged.CanPivot;
            ulong furnitureId = dragged.NetworkObjectId;

            if (_trackedId != furnitureId)
            {
                _trackedId = furnitureId;
                _elapsed = 0f;
                Vector3 initialDelta = grip - currentMouth;
                initialDelta.y = 0f;
                _initialHorizontalGap = initialDelta.magnitude;
                _upAllowance = Mathf.Max(settings.DragVerticalUpSlack, grip.y - currentMouth.y);
                _downAllowance = canPivot
                    ? Mathf.Max(settings.DragVerticalDownSlack, currentMouth.y - grip.y)
                    : Mathf.Max(mouthOffset.y + settings.DragVerticalDownSlack, currentMouth.y - grip.y);
                _carriedPlanarVelocity = Vector3.zero;
                _lastClientGrip = grip;
                _clientGripVelocity = Vector3.zero;
                _hasLastClientGrip = true;
            }
            else
            {
                _elapsed += deltaTime;
            }

            Vector3 gripVelocity = ResolveGripVelocity(dragged, grip, deltaTime);

            // 문 점이 입 높이로 올라오거나 내려오면 초기 높이 여유를 기준 여유까지 단조로 좁힌다.
            float currentDy = grip.y - currentMouth.y;
            _upAllowance = currentDy > 0f
                ? Mathf.Min(_upAllowance, Mathf.Max(settings.DragVerticalUpSlack, currentDy))
                : settings.DragVerticalUpSlack;
            if (canPivot)
            {
                _downAllowance = currentDy < 0f
                    ? Mathf.Min(_downAllowance, Mathf.Max(settings.DragVerticalDownSlack, -currentDy))
                    : settings.DragVerticalDownSlack;
            }

            float clampedLead = Mathf.Clamp(networkLeadSeconds, 0f, 0.2f);
            float slackBonus = Mathf.Min(clampedLead * 1.5f, MaxNetworkSlackBonus);
            float baseMaxDist = settings.DragTetherMaxDistance + slackBonus;
            float allowedHorizontal = AllowedHorizontalDistance(
                _initialHorizontalGap, baseMaxDist, settings.DragSnapSeconds, _elapsed);
            float baseSlack = settings.DragTetherSlack + slackBonus * 0.5f;
            float activeSlack = Mathf.Max(baseSlack, allowedHorizontal - Mathf.Max(0f, baseMaxDist - baseSlack));
            Vector3 effectiveGrip = grip + Vector3.ClampMagnitude(gripVelocity * clampedLead, MaxNetworkLeadDistance);

            // 외부 물리 충격·관성으로 가구가 플레이어를 끌고 가면 그 수평 운동량이 프레임 사이에 끊기지 않게 이어 준다.
            displacement += _carriedPlanarVelocity * deltaTime;
            Vector3 beforePlanar = new(displacement.x, 0f, displacement.z);

            ApplyConstraint(
                playerFeet,
                mouthOffset,
                effectiveGrip,
                gripVelocity,
                dragged.PhysicsMass,
                settings.DragPlayerMass,
                activeSlack,
                allowedHorizontal,
                settings.DragPlayerPullStiffness,
                _upAllowance,
                _downAllowance,
                grounded,
                deltaTime,
                ref displacement,
                ref verticalVelocity);

            UpdateCarriedMomentum(
                beforePlanar,
                new Vector3(displacement.x, 0f, displacement.z),
                gripVelocity,
                MassRatio(dragged.PhysicsMass, settings.DragPlayerMass),
                grounded,
                deltaTime);
        }

        private void UpdateCarriedMomentum(
            Vector3 beforePlanar,
            Vector3 afterPlanar,
            Vector3 gripVelocity,
            float massRatio,
            bool grounded,
            float deltaTime)
        {
            Vector3 gripPlanar = new(gripVelocity.x, 0f, gripVelocity.z);
            Vector3 pullDelta = afterPlanar - beforePlanar;
            float decel = grounded ? CarriedGroundDeceleration : CarriedAirDeceleration;
            _carriedPlanarVelocity = Vector3.MoveTowards(_carriedPlanarVelocity, Vector3.zero, decel * deltaTime);

            // 가구가 실제로 움직이며 플레이어를 끌어당긴 방향의 속도만 운동량으로 이어받는다(정지한 벽 막힘은 누적하지 않는다).
            if (pullDelta.sqrMagnitude > 1e-8f && gripPlanar.sqrMagnitude > 0.25f)
            {
                Vector3 pullDir = pullDelta.normalized;
                float gripAlongPull = Vector3.Dot(gripPlanar, pullDir);
                if (gripAlongPull > 0.5f)
                {
                    Vector3 targetCarry = pullDir * (gripAlongPull * massRatio);
                    float blend = 1f - Mathf.Exp(-deltaTime * 18f);
                    _carriedPlanarVelocity = Vector3.Lerp(_carriedPlanarVelocity, targetCarry, blend);
                }
            }
            else if (gripPlanar.sqrMagnitude < 0.04f)
            {
                _carriedPlanarVelocity = Vector3.MoveTowards(_carriedPlanarVelocity, Vector3.zero, decel * 2f * deltaTime);
            }
        }

        /// <summary>물린 직후 초기 간격에서 최대 구속 거리까지 부드럽게(smoothstep) 좁힌다.</summary>
        internal static float AllowedHorizontalDistance(
            float initialGap, float maxDistance, float snapSeconds, float elapsed)
        {
            float target = Mathf.Max(0.01f, maxDistance);
            if (initialGap <= target || snapSeconds <= 0f)
                return target;
            float t = Mathf.Clamp01(elapsed / snapSeconds);
            return Mathf.Lerp(initialGap, target, Mathf.SmoothStep(0f, 1f, t));
        }

        /// <summary>가구 질량 대비 플레이어 반작용 비중(0~1). 가구가 무거울수록 플레이어가 더 강하게 끌린다.</summary>
        internal static float MassRatio(float furnitureMass, float playerMass)
        {
            float mFurniture = Mathf.Max(0.1f, furnitureMass);
            float mPlayer = Mathf.Max(0.1f, playerMass);
            return mFurniture / (mPlayer + mFurniture);
        }

        /// <summary>
        /// 순수 양방향 구속 계산(EditMode 테스트 가능).
        /// 수평: 여유 밖에서 질량비 비례 탄성 당김·가구 속도 전달, 최대 거리 밖은 구속 클램프.
        /// 가구가 발 아래로 떨어지면(난간·계단 낙하) 몸 중심까지 가구 쪽으로 당겨 함께 떨어지게 한다.
        /// 수직: 가구가 위로 끌면(리프트·충격·발밑 추락) 매달려 올라가고, 공중·점프 중 아래로 당기면 높이 뜨지 못한다.
        /// </summary>
        internal static void ApplyConstraint(
            Vector3 playerFeet,
            Vector3 mouthOffset,
            Vector3 effectiveGrip,
            Vector3 gripVelocity,
            float furnitureMass,
            float playerMass,
            float slack,
            float allowedHorizontal,
            float pullStiffness,
            float upAllowance,
            float downAllowance,
            bool grounded,
            float deltaTime,
            ref Vector3 displacement,
            ref float verticalVelocity)
        {
            if (deltaTime <= 1e-6f)
                return;

            float massRatio = MassRatio(furnitureMass, playerMass);
            // 가구 문 점이 발 아래로 떨어지거나 입 아래에서 낙하 중이면 입 오프셋만큼 뒤에 남지 않고 몸 중심까지 끌려 나가게 한다.
            float belowFeet = playerFeet.y - effectiveGrip.y;
            float belowMouth = (playerFeet.y + mouthOffset.y) - effectiveGrip.y;
            float centerPull = belowFeet > 0.15f ? Mathf.Clamp01((belowFeet - 0.15f) / 0.5f) : 0f;
            if (belowMouth > 0.35f && gripVelocity.y < -0.5f)
                centerPull = Mathf.Max(centerPull, Mathf.Clamp01((belowMouth - 0.35f) / 0.5f));
            Vector3 horizontalAnchorOffset = new Vector3(mouthOffset.x, 0f, mouthOffset.z) * (1f - centerPull);
            Vector3 horizontalAnchor = new Vector3(playerFeet.x, 0f, playerFeet.z) + horizontalAnchorOffset;

            Vector3 horizontalDisp = new(displacement.x, 0f, displacement.z);
            Vector3 nextAnchor = horizontalAnchor + horizontalDisp;
            Vector3 toGrip = effectiveGrip - nextAnchor;
            toGrip.y = 0f;
            float dist = toGrip.magnitude;

            if (dist > slack && dist > 1e-5f)
            {
                Vector3 dir = toGrip / dist;
                float excess = dist - slack;
                Vector3 playerPlanarVel = horizontalDisp / deltaTime;
                Vector3 gripPlanarVel = new(gripVelocity.x, 0f, gripVelocity.z);

                float pullSpeed = excess * Mathf.Max(0f, pullStiffness) * massRatio;
                float gripAwaySpeed = Vector3.Dot(gripPlanarVel, dir);
                if (gripAwaySpeed > 0f)
                    pullSpeed += gripAwaySpeed * massRatio;

                float relAwaySpeed = Vector3.Dot(gripPlanarVel - playerPlanarVel, dir);
                if (relAwaySpeed > 0f)
                {
                    float stretchRange = Mathf.Max(0.01f, allowedHorizontal - slack);
                    float stretchRatio = Mathf.Clamp01(excess / stretchRange);
                    pullSpeed += relAwaySpeed * stretchRatio * massRatio;
                }

                // 여유 경계를 넘어 진동하지 않게 excess 이하로 제한한다.
                float pullStep = Mathf.Min(pullSpeed * deltaTime, excess);
                horizontalDisp += dir * pullStep;
            }

            Vector3 postToGrip = effectiveGrip - (horizontalAnchor + horizontalDisp);
            postToGrip.y = 0f;
            float postDist = postToGrip.magnitude;
            if (postDist > allowedHorizontal && postDist > 1e-5f)
            {
                float overshoot = postDist - allowedHorizontal;
                float maxStep = MaxTetherPullSpeed * deltaTime;
                horizontalDisp += (postToGrip / postDist) * Mathf.Min(overshoot, maxStep);
            }

            float currentMouthY = playerFeet.y + mouthOffset.y;
            float verticalDisp = displacement.y;
            float nextMouthY = currentMouthY + verticalDisp;
            float dy = effectiveGrip.y - nextMouthY;
            if (dy > upAllowance)
            {
                float lift = Mathf.Min(dy - upAllowance, MaxTetherPullSpeed * deltaTime);
                verticalDisp += lift;
                verticalVelocity = Mathf.Max(verticalVelocity, gripVelocity.y);
            }
            else if (dy < -downAllowance && (!grounded || verticalVelocity > 0f))
            {
                float drop = Mathf.Min(-dy - downAllowance, MaxTetherPullSpeed * deltaTime);
                verticalDisp -= drop;
                verticalVelocity = Mathf.Min(verticalVelocity, gripVelocity.y);
            }

            displacement = new Vector3(horizontalDisp.x, verticalDisp, horizontalDisp.z);
        }

        private Vector3 ResolveGripVelocity(FurnitureGrabTarget dragged, Vector3 grip, float deltaTime)
        {
            if (dragged.IsServer)
                return dragged.ServerGripWorldVelocity;

            if (!_hasLastClientGrip)
            {
                _lastClientGrip = grip;
                _hasLastClientGrip = true;
                _clientGripVelocity = Vector3.zero;
                return Vector3.zero;
            }

            Vector3 raw = Vector3.ClampMagnitude((grip - _lastClientGrip) / deltaTime, MaxTetherPullSpeed);
            _lastClientGrip = grip;
            float alpha = 1f - Mathf.Exp(-deltaTime / ClientVelocitySmoothTime);
            _clientGripVelocity = Vector3.Lerp(_clientGripVelocity, raw, alpha);
            return _clientGripVelocity;
        }
    }
}
