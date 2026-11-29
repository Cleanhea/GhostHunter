using UnityEngine;

namespace GhostHunter.Gameplay.Sanity
{
    /// <summary>
    /// 플레이어 HP 시스템(docs/project/death-system.md 0.2)의 기본 범위, 귀신 공격 등급별 피해량,
    /// 중복 피해 방지 무적 시간, 개인 HP 바 HUD 표시 수치를 보관한다.
    /// (기존 <c>SanitySystemSettings_Default.asset</c> GUID 호환을 위해 클래스명과 파일명을 유지한다.)
    /// </summary>
    [CreateAssetMenu(
        menuName = "GhostHunter/Gameplay/Sanity System Settings",
        fileName = "SanitySystemSettings")]
    public sealed class SanitySystemSettings : ScriptableObject
    {
        [Header("HP range and stage start (death-system.md §2.1)")]
        [Tooltip("최소 HP. 도달 시 즉시 사망 상태가 된다. 기획 0.")]
        [SerializeField] private int _minimumSanity;
        [Tooltip("최대 HP. 초과 회복 불가. 기획 100.")]
        [SerializeField] private int _maximumSanity = 100;
        [Tooltip("스테이지 시작 HP. 자연 회복 없음. 기획 100.")]
        [SerializeField] private int _startingSanity = 100;

        [Header("Attack damage by tier (death-system.md §2.3)")]
        [Tooltip("약한 공격 HP 감소량 — 특수 기믹 및 보조 공격 (인커 명령 위반 등). 기획 20.")]
        [SerializeField, Min(1)] private int _weakAttackDamage = 20;
        [Tooltip("일반 공격 HP 감소량 — 3회 피격 시 사망하도록 설계 (기본·베이스 귀신 어택). 기획 35.")]
        [SerializeField, Min(1)] private int _normalAttackDamage = 35;
        [Tooltip("강한 공격 HP 감소량 — 2회 피격 시 사망하도록 설계 (목격된 은신처·침대·땅굴). 기획 50.")]
        [SerializeField, Min(1)] private int _strongAttackDamage = 50;
        [Tooltip("치명적인 공격 HP 감소량 — 명확한 사전 경고와 회피 방법이 있을 때 사용 (박치기 공룡 돌진). 기획 75.")]
        [SerializeField, Min(1)] private int _lethalAttackDamage = 75;

        [Header("Duplicate damage prevention (death-system.md §2.5)")]
        [Tooltip("공격 종료 후 추가 피해를 받지 않는 무적 시간(초). HP 감소에만 적용된다. 기획 3초.")]
        [SerializeField, Min(0f)] private float _postAttackInvulnerabilitySeconds = 3f;

        [Header("Player HP HUD (좌측 하단 개인 HP 바 · 2026-11-29 확정)")]
        [Tooltip("HP 바 가로 폭(px, 1920×1080 기준).")]
        [SerializeField, Min(40f)] private float _hudBarWidth = 244f;
        [Tooltip("HP 바 세로 높이(px).")]
        [SerializeField, Min(6f)] private float _hudBarHeight = 14f;
        [Tooltip("화면 왼쪽 가장자리 여백(px).")]
        [SerializeField, Min(0f)] private float _hudLeftMargin = 32f;
        [Tooltip("화면 아래쪽 가장자리 여백(px).")]
        [SerializeField, Min(0f)] private float _hudBottomMargin = 28f;
        [Tooltip("HP 수치 텍스트 크기(px).")]
        [SerializeField, Range(10, 40)] private int _hudFontSize = 17;
        [Tooltip("평소 HP 바 색.")]
        [SerializeField] private Color _hudFillColor = new(0.88f, 0.23f, 0.26f, 1f);
        [Tooltip("저체력 구간 HP 바 색.")]
        [SerializeField] private Color _hudLowHealthColor = new(1f, 0.18f, 0.20f, 1f);
        [Tooltip("저체력 경고 색상·맥동이 시작되는 비율(0~1).")]
        [SerializeField, Range(0f, 1f)] private float _hudLowHealthRatio = 0.35f;
        [Tooltip("피격 시 뒤따라 줄어드는 잔상 바 색.")]
        [SerializeField] private Color _hudTrailColor = new(0.98f, 0.77f, 0.34f, 0.92f);
        [Tooltip("피격 후 잔상 바가 줄어들기 시작할 때까지 대기(초).")]
        [SerializeField, Min(0f)] private float _hudTrailDelaySeconds = 0.25f;
        [Tooltip("잔상 바가 현재 HP까지 줄어드는 속도(비율/초).")]
        [SerializeField, Min(0.1f)] private float _hudTrailSpeed = 1.4f;
        [Tooltip("피격 직후 바가 번쩍이는 시간(초).")]
        [SerializeField, Min(0f)] private float _hudDamageFlashSeconds = 0.22f;
        [Tooltip("HP 카드 배경 색.")]
        [SerializeField] private Color _hudBackgroundColor = new(0.055f, 0.068f, 0.098f, 0.86f);
        [Tooltip("HUD 기준 해상도.")]
        [SerializeField] private Vector2 _hudReferenceResolution = new(1920f, 1080f);

        public int MinimumHealth => _minimumSanity;
        public int MaximumHealth => _maximumSanity;
        public int StartingHealth => _startingSanity;

        // 기존 호출부 호환 별칭.
        public int MinimumSanity => _minimumSanity;
        public int MaximumSanity => _maximumSanity;
        public int StartingSanity => _startingSanity;

        public int WeakAttackDamage => _weakAttackDamage;
        public int NormalAttackDamage => _normalAttackDamage;
        public int StrongAttackDamage => _strongAttackDamage;
        public int LethalAttackDamage => _lethalAttackDamage;
        public float PostAttackInvulnerabilitySeconds => _postAttackInvulnerabilitySeconds;

        public float HudBarWidth => _hudBarWidth;
        public float HudBarHeight => _hudBarHeight;
        public float HudLeftMargin => _hudLeftMargin;
        public float HudBottomMargin => _hudBottomMargin;
        public int HudFontSize => _hudFontSize;
        public Color HudFillColor => _hudFillColor;
        public Color HudLowHealthColor => _hudLowHealthColor;
        public float HudLowHealthRatio => _hudLowHealthRatio;
        public Color HudTrailColor => _hudTrailColor;
        public float HudTrailDelaySeconds => _hudTrailDelaySeconds;
        public float HudTrailSpeed => _hudTrailSpeed;
        public float HudDamageFlashSeconds => _hudDamageFlashSeconds;
        public Color HudBackgroundColor => _hudBackgroundColor;
        public Vector2 HudReferenceResolution => _hudReferenceResolution;

        /// <summary>공격 등급에 대응하는 HP 감소량(양수).</summary>
        public int GetAttackDamage(GhostAttackTier tier) => tier switch
        {
            GhostAttackTier.Weak => _weakAttackDamage,
            GhostAttackTier.Normal => _normalAttackDamage,
            GhostAttackTier.Strong => _strongAttackDamage,
            GhostAttackTier.Lethal => _lethalAttackDamage,
            _ => _normalAttackDamage,
        };

        private void OnValidate()
        {
            _minimumSanity = Mathf.Max(0, _minimumSanity);
            _maximumSanity = Mathf.Max(_minimumSanity + 1, _maximumSanity);
            _startingSanity = Mathf.Clamp(_startingSanity, _minimumSanity + 1, _maximumSanity);

            _weakAttackDamage = Mathf.Max(1, _weakAttackDamage);
            _normalAttackDamage = Mathf.Max(1, _normalAttackDamage);
            _strongAttackDamage = Mathf.Max(1, _strongAttackDamage);
            _lethalAttackDamage = Mathf.Max(1, _lethalAttackDamage);
            _postAttackInvulnerabilitySeconds = Mathf.Max(0f, _postAttackInvulnerabilitySeconds);

            _hudBarWidth = Mathf.Max(40f, _hudBarWidth);
            _hudBarHeight = Mathf.Max(6f, _hudBarHeight);
            _hudLeftMargin = Mathf.Max(0f, _hudLeftMargin);
            _hudBottomMargin = Mathf.Max(0f, _hudBottomMargin);
            _hudFontSize = Mathf.Clamp(_hudFontSize, 10, 40);
            _hudLowHealthRatio = Mathf.Clamp01(_hudLowHealthRatio);
            _hudTrailDelaySeconds = Mathf.Max(0f, _hudTrailDelaySeconds);
            _hudTrailSpeed = Mathf.Max(0.1f, _hudTrailSpeed);
            _hudDamageFlashSeconds = Mathf.Max(0f, _hudDamageFlashSeconds);
            _hudReferenceResolution = new Vector2(
                Mathf.Max(320f, _hudReferenceResolution.x),
                Mathf.Max(240f, _hudReferenceResolution.y));
        }
    }
}
