namespace GhostHunter.Gameplay.Sanity
{
    /// <summary>
    /// 귀신별 공격 등급과 HP 감소량 기준(docs/project/death-system.md §2.3).
    /// 실제 수치는 <see cref="SanitySystemSettings"/> 에셋에서 관리한다.
    /// </summary>
    public enum GhostAttackTier : byte
    {
        /// <summary>약한 공격 — 특수 기믹 및 보조 공격 (기본 −20 HP).</summary>
        Weak = 0,

        /// <summary>일반 공격 — 3회 피격 시 사망하도록 설계 (기본 −35 HP).</summary>
        Normal = 1,

        /// <summary>강한 공격 — 2회 피격 시 사망하도록 설계 (기본 −50 HP).</summary>
        Strong = 2,

        /// <summary>치명적인 공격 — 명확한 사전 경고와 회피 방법이 존재할 때 사용 (기본 −75 HP).</summary>
        Lethal = 3,
    }

    /// <summary>서버에서 공격 피해를 판정한 결과(death-system.md §2.2 · §2.5 · §3).</summary>
    public enum HealthDamageResult : byte
    {
        /// <summary>피해량이 0 이하이거나 서버 권한이 없어 무시됨.</summary>
        Ignored = 0,

        /// <summary>이미 사망한 상태라 피해를 받지 않음.</summary>
        IgnoredDead = 1,

        /// <summary>동일 공격 판정 ID로 이미 피해를 적용해 중복 차단됨.</summary>
        BlockedDuplicate = 2,

        /// <summary>공격 애니메이션 진행 중이거나 공격 종료 후 3초 무적(또는 부활 보호) 중이라 HP 감소만 차단됨.</summary>
        BlockedImmune = 3,

        /// <summary>HP가 감소했으나 0 초과로 생존 유지.</summary>
        Damaged = 4,

        /// <summary>HP가 0에 도달해 즉시 사망(Dead) 상태로 전환됨.</summary>
        Killed = 5,
    }
}
