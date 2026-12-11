namespace GhostHunter.Gameplay.Ghost
{
    /// <summary>
    /// 귀신마다 다른 <b>어택 시작 조건</b>(2026-12-11 사용자 요청 "귀신마다 공격 조건을 설정" — 틀만, 조건 내용은 미정 G-15).
    /// 설정 에셋의 <see cref="GhostPrototypeSettings.AttackTriggerMode"/> 가 <see cref="GhostAttackTriggerMode.Common"/> 이 아니면
    /// 서버가 활동(Active) 중 매 틱 여기 판정을 부르고, 참이면 공통 확률과 무관하게 경고 → 어택을 시작한다.
    /// 조건이 정해지면 해당 귀신 함수만 채운다 — 상태 기계·경고·어택 시간·종료 규칙은 공통 그대로다.
    /// </summary>
    public sealed partial class GhostPrototypeController
    {
        /// <summary>서버 — 이 귀신의 특수 어택 조건이 지금 맞는가.</summary>
        private bool ServerEvaluateSpecialAttackTrigger(int playerCount)
        {
            if (_settings is GhostDinoSettings)
                return DinoSpecialAttackTrigger(playerCount);
            if (_settings is GhostInkerSettings)
                return InkerSpecialAttackTrigger(playerCount);
            return BaseSpecialAttackTrigger(playerCount);
        }

        /// <summary>베이스 귀신(튜토리얼) 특수 어택 조건 — 미정(ghost-base.md). 지금은 없음.</summary>
        private bool BaseSpecialAttackTrigger(int playerCount) => false;

        /// <summary>박치기 공룡 특수 어택 조건 — 미정(ghost-dino.md). 지금은 없음.</summary>
        private bool DinoSpecialAttackTrigger(int playerCount) => false;

        /// <summary>명령(인커) 특수 어택 조건 — 미정(ghost-inker.md). 지금은 없음.</summary>
        private bool InkerSpecialAttackTrigger(int playerCount) => false;
    }
}
