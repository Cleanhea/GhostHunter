using GhostHunter.Core.Audio;
using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 탐지 스킬의 지속 시간·색·표시 방식을 보관하는 설정 에셋.
    /// 수치와 미결정 선택지는 코드가 아니라 이 에셋에서 조정한다.
    /// </summary>
    [CreateAssetMenu(
        fileName = "DetectionSkillSettings_Default",
        menuName = "GhostHunter/Gameplay/Detection Skill Settings")]
    public sealed class DetectionSkillSettings : ScriptableObject
    {
        [Header("지속 시간")]
        [Tooltip("Q 입력 뒤 표시가 시작되기 전 레이저 시전 연출 시간(초). [TBD: MS-14] 기본 0.5초.")]
        [SerializeField, Min(0f)] private float _castDurationSeconds = 0.5f;

        [Tooltip("탐지 표시가 유지되는 시간(초). 기획서 §4.3 확정값 5초.")]
        [SerializeField, Min(0.1f)] private float _displayDurationSeconds = 5f;

        [Tooltip("표시 종료 후 재사용 대기 시간(초). 기획서 플로우차트 확정값 10초.")]
        [SerializeField, Min(0f)] private float _cooldownSeconds = 10f;

        [Header("시전 연출")]
        [Tooltip("[TBD: MS-14] 시전 중 화면에 겹칠 파란빛 색. 레이저 포인터 애니메이션이 연결되면 교체한다.")]
        [SerializeField] private Color _castScreenColor = new Color32(64, 160, 255, 255);

        [Tooltip("[TBD: MS-14] 시전 중 파란빛의 최대 불투명도. 0이면 화면 오버레이를 끈다.")]
        [SerializeField, Range(0f, 1f)] private float _castScreenOpacity = 0.35f;

        [Header("대상 색")]
        [Tooltip("가치 정보가 없는 일반 이동 가구의 폴백 표시 색. 기획서 §4.5 기본값 #f9f871.")]
        [SerializeField] private Color _movingFurnitureColor = new Color32(249, 248, 113, 255);

        [Tooltip("닦아야 하는 얼룩의 표시 색. 기획서 §4.5 확정값 #fc84b8.")]
        [SerializeField] private Color _stainColor = new Color32(252, 132, 184, 255);

        [Header("재물 가치 등급 기준($) · 색상 (탐지 디벨롭)")]
        [Tooltip("이 금액($) 이하인 재물은 저가(초록) 등급으로 표시한다. 기본 $2.")]
        [SerializeField, Min(0)] private int _lowValueMaxPrice = 2;

        [Tooltip("저가 초과 ~ 이 금액($) 이하인 재물은 일반(하늘) 등급으로 표시한다. 기본 $4.")]
        [SerializeField, Min(0)] private int _mediumValueMaxPrice = 4;

        [Tooltip("일반 초과 ~ 이 금액($) 이하인 재물은 고가(보라), 초과하면 최고가(황금)로 표시한다. 기본 $9.")]
        [SerializeField, Min(0)] private int _highValueMaxPrice = 9;

        [Tooltip("저가 재물(≤ $2) 표시 색 — 형광 초록(#4EE07A).")]
        [SerializeField] private Color _lowValueColor = new Color32(78, 224, 122, 255);

        [Tooltip("일반 재물($3~$4) 표시 색 — 형광 하늘(#4CC3FF).")]
        [SerializeField] private Color _mediumValueColor = new Color32(76, 195, 255, 255);

        [Tooltip("고가 재물($5~$9) 표시 색 — 형광 보라(#C86BFF).")]
        [SerializeField] private Color _highValueColor = new Color32(200, 107, 255, 255);

        [Tooltip("최고가 재물(≥ $10) 표시 색 — 찬란한 황금(#FFD23F).")]
        [SerializeField] private Color _premiumValueColor = new Color32(255, 210, 63, 255);

        [Tooltip("최고가(황금) 재물의 발광·외곽선 강조 배율.")]
        [SerializeField, Range(1f, 2.5f)] private float _premiumGlowMultiplier = 1.4f;

        [Header("렌더링")]
        [Tooltip("MS-19 확정(2026-10-04): FluorescentOverlay — 원래 모습·메시 모양 유지 + 형광 테두리·은은한 발광. " +
            "벽 투시는 없다 — ZTest LEqual 로 시야에 보이는 표면만 표시한다.")]
        [SerializeField] private DetectionHighlightMode _highlightMode = DetectionHighlightMode.FluorescentOverlay;

        [Tooltip("시전·표시 중 사망하면 탐지를 즉시 취소한다(MS-20, 관전 기획서 SP-2로 확정 2026-09-12).")]
        [SerializeField] private bool _cancelOnDeath = true;

        [Header("효과음 — 비어 있으면 재생하지 않는다")]
        [Tooltip("탐지를 시전할 때(SFX_skill_detect). 쓰는 사람에게만 들린다.")]
        [SerializeField] private SoundCue _castCue;

        public SoundCue CastCue => _castCue;
        public float CastDurationSeconds => _castDurationSeconds;
        public float DisplayDurationSeconds => _displayDurationSeconds;
        public float CooldownSeconds => _cooldownSeconds;
        public Color CastScreenColor => _castScreenColor;
        public float CastScreenOpacity => _castScreenOpacity;
        public Color MovingFurnitureColor => _movingFurnitureColor;
        public Color StainColor => _stainColor;
        public int LowValueMaxPrice => _lowValueMaxPrice;
        public int MediumValueMaxPrice => Mathf.Max(_lowValueMaxPrice, _mediumValueMaxPrice);
        public int HighValueMaxPrice => Mathf.Max(MediumValueMaxPrice, _highValueMaxPrice);
        public Color LowValueColor => _lowValueColor;
        public Color MediumValueColor => _mediumValueColor;
        public Color HighValueColor => _highValueColor;
        public Color PremiumValueColor => _premiumValueColor;
        public float PremiumGlowMultiplier => _premiumGlowMultiplier;
        public DetectionHighlightMode HighlightMode => _highlightMode;
        public bool CancelOnDeath => _cancelOnDeath;

        /// <summary>재물 금액($)을 4단계 가치 등급(저가·일반·고가·최고가)으로 분류한다.</summary>
        public DetectionValueTier ClassifyValueTier(int price)
        {
            if (price <= LowValueMaxPrice)
                return DetectionValueTier.Low;
            if (price <= MediumValueMaxPrice)
                return DetectionValueTier.Medium;
            if (price <= HighValueMaxPrice)
                return DetectionValueTier.High;
            return DetectionValueTier.Premium;
        }

        /// <summary>가치 등급에 대응하는 탐지 형광 색을 돌려준다.</summary>
        public Color ColorForTier(DetectionValueTier tier) => tier switch
        {
            DetectionValueTier.Low => _lowValueColor,
            DetectionValueTier.Medium => _mediumValueColor,
            DetectionValueTier.High => _highValueColor,
            DetectionValueTier.Premium => _premiumValueColor,
            _ => _movingFurnitureColor,
        };

        /// <summary>금액($)에 해당하는 가치 등급 색을 바로 돌려준다.</summary>
        public Color ResolveValueColor(int price) => ColorForTier(ClassifyValueTier(price));

        private void OnValidate()
        {
            _castDurationSeconds = Mathf.Max(0f, _castDurationSeconds);
            _displayDurationSeconds = Mathf.Max(0.1f, _displayDurationSeconds);
            _cooldownSeconds = Mathf.Max(0f, _cooldownSeconds);
            _castScreenOpacity = Mathf.Clamp01(_castScreenOpacity);
            _lowValueMaxPrice = Mathf.Max(0, _lowValueMaxPrice);
            _mediumValueMaxPrice = Mathf.Max(_lowValueMaxPrice, _mediumValueMaxPrice);
            _highValueMaxPrice = Mathf.Max(_mediumValueMaxPrice, _highValueMaxPrice);
            _premiumGlowMultiplier = Mathf.Clamp(_premiumGlowMultiplier, 1f, 2.5f);
        }
    }
}
