namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 탐지(Q) 시 재물(가구·귀중품)의 대략적 가치 등급.
    /// 정확한 금액 대신 색상으로 직관적인 가치 구간(초록 → 하늘 → 보라 → 황금)을 구분한다.
    /// </summary>
    public enum DetectionValueTier
    {
        /// <summary>저가 재물 (기본 ≤ $2) — 초록.</summary>
        Low = 0,

        /// <summary>일반 재물 (기본 $3 ~ $4) — 하늘.</summary>
        Medium = 1,

        /// <summary>고가 재물 (기본 $5 ~ $9) — 보라.</summary>
        High = 2,

        /// <summary>최고가 재물 (기본 ≥ $10) — 황금(강조 발광).</summary>
        Premium = 3,
    }
}
