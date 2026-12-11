using UnityEngine;

namespace GhostHunter.Gameplay.Ghost
{
    /// <summary>
    /// 플레이어 밀치기(맨손·야구 배트)에 맞은 귀신 — 맞은 방향으로 밀리고 잠깐 기절한다(2026-12-11 사용자 확정
    /// "잠깐 기절 + 밀림"). 기절 중에는 걷기·추격·잡기·박치기 돌진을 모두 쉬고, 상태 기계(활동·경고·어택 시간)와
    /// 현상·인커 글씨는 그대로 흐른다. 같은 귀신은 기절이 풀린 뒤 대기 시간 동안 다시 기절하지 않는다(밀리기는 한다) —
    /// 연타로 묶어 두지 못하게. 수치는 <c>MouthCarrySettings</c> 의 [TEMP] 값이다 → project/theft-system.md §4.
    /// </summary>
    public sealed partial class GhostPrototypeController
    {
        private float _stunRemaining;
        private float _stunImmuneUntil = float.NegativeInfinity;

        /// <summary>서버 — 지금 밀치기로 기절해 있는가.</summary>
        public bool IsStunnedByShove => _stunRemaining > 0f;

        /// <summary>
        /// 모든 피어 — 지금 밀치기 대상이 될 수 있는가. 본체가 보이는 어택 중(또는 디버그 표시)에만 —
        /// 안 보이는 귀신을 좌클릭으로 더듬어 찾지 못하게 한다.
        /// </summary>
        public bool CanBeShoved => IsSpawned && (Phase == GhostPhase.Attack || DebugForceVisible);

        /// <summary>
        /// 서버 — 밀치기에 맞았다. <paramref name="direction"/>(수평으로 눕힌다) 쪽으로 <paramref name="distance"/> 만큼
        /// 캐릭터 컨트롤러로 밀고(벽은 통과하지 않는다), 대기 시간이 아니면 <paramref name="stunSeconds"/> 동안 기절시킨다.
        /// 박치기 공룡이 돌진 준비·돌진 중이었으면 돌진을 취소한다. 밀었으면 참.
        /// </summary>
        public bool ServerApplyShove(Vector3 direction, float distance, float stunSeconds, float stunCooldown)
        {
            if (!IsServer || !IsSpawned || _controller == null)
                return false;

            Vector3 flat = new(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 1e-4f)
                return false;
            flat.Normalize();

            if (distance > 0f && _controller.enabled)
            {
                _controller.Move(flat * distance);
                ClampToHouseBounds();
                _navigation?.InvalidatePath();
                _navigation?.ResetStuckCheck();
            }

            float now = Time.time;
            if (stunSeconds > 0f && now >= _stunImmuneUntil)
            {
                _stunRemaining = Mathf.Max(_stunRemaining, stunSeconds);
                _stunImmuneUntil = now + _stunRemaining + Mathf.Max(0f, stunCooldown);
                // 돌진 준비·돌진은 끊는다(기절이 풀리면 추격부터 다시).
                if (DinoSettings != null)
                    DinoReset();
            }
            return true;
        }

        /// <summary>서버 — 기절 시간을 흘린다. 이번 틱을 기절로 쉬어야 하면 참(이동·잡기 판정 생략).</summary>
        private bool ServerTickShoveStun(float deltaTime)
        {
            if (_stunRemaining <= 0f)
                return false;
            _stunRemaining = Mathf.Max(0f, _stunRemaining - deltaTime);
            // 떠 있지 않게 중력만 준다.
            if (_controller != null && _controller.enabled && _settings != null)
                _controller.Move(Vector3.down * _settings.Gravity * deltaTime);
            return true;
        }
    }
}
