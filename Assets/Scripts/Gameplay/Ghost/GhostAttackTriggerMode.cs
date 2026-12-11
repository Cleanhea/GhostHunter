namespace GhostHunter.Gameplay.Ghost
{
    /// <summary>
    /// 귀신이 어택(경고 → 어택)을 시작하는 조건을 무엇으로 볼지 — 귀신 설정 에셋마다 고른다(2026-12-11, ghost-system.md G-15).
    /// 공통 조건은 청소 40% 일회성 강제 어택과 팀 평균 HP 확률 판정(<see cref="GhostStateMachine"/>)이고,
    /// 특수 조건은 <c>GhostPrototypeController.AttackTriggers.cs</c> 에 귀신마다 둔다.
    /// </summary>
    public enum GhostAttackTriggerMode
    {
        /// <summary>공통 조건만(기본값 — 지금까지의 동작).</summary>
        Common = 0,

        /// <summary>공통 조건 또는 특수 조건 중 하나라도 맞으면 경고를 시작한다.</summary>
        CommonOrSpecial = 1,

        /// <summary>공통 조건을 끄고 특수 조건으로만 어택한다.</summary>
        SpecialOnly = 2,
    }
}
