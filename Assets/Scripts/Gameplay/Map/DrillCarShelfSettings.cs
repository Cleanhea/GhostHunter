using GhostHunter.Core.Steam;
using UnityEngine;

namespace GhostHunter.Gameplay.Map
{
    /// <summary>
    /// 드릴카 선반 진열(<see cref="DrillCarItemShelf"/>)의 보이기 설정 — 외곽선·조준 강조·상자 앞면 라벨(2026-12-13 사용자 요청
    /// "아이템이 잘 안 보인다 — 외곽선이든 좋은 효과든"). 드릴카 프리팹의 <c>DrillCarSafeZone</c> 이 들고 있다. 게임 밸런스와 무관하다.
    /// </summary>
    [CreateAssetMenu(fileName = "DrillCarShelfSettings_Default", menuName = "GhostHunter/Map/Drill Car Shelf Settings")]
    public sealed class DrillCarShelfSettings : ScriptableObject
    {
        [Header("외곽선")]
        [Tooltip("반전 껍데기 외곽선 재질(GhostHunter/FurnitureOutline). 품목마다 복사해 색·두께를 바꾼다.")]
        [SerializeField] private Material _outlineMaterial;

        [Tooltip("평소 외곽선 색. 알파가 숨쉬듯 오르내린다.")]
        [SerializeField] private Color _outlineColor = new(1f, 0.78f, 0.36f, 0.95f);

        [Tooltip("조준한 품목(꺼낼 수 있음)의 외곽선 색.")]
        [SerializeField] private Color _aimedOutlineColor = new(1f, 1f, 1f, 1f);

        [Tooltip("평소 외곽선 두께(m).")]
        [SerializeField, Range(0.001f, 0.03f)] private float _outlineWidth = 0.006f;

        [Tooltip("조준했을 때 외곽선 두께(m).")]
        [SerializeField, Range(0.001f, 0.04f)] private float _aimedOutlineWidth = 0.014f;

        [Tooltip("평소 외곽선 알파가 내려가는 정도(0 = 깜빡임 없음).")]
        [SerializeField, Range(0f, 1f)] private float _pulseDepth = 0.45f;

        [Tooltip("숨쉬기 한 주기(초).")]
        [SerializeField, Min(0.1f)] private float _pulseSeconds = 2.4f;

        [Header("상자 앞면 라벨")]
        [SerializeField] private Sprite _driverIcon;
        [SerializeField] private Sprite _lighterIcon;
        [SerializeField] private Sprite _candleIcon;

        [Tooltip("라벨 바탕색(빛을 받지 않는 unlit — 어두운 실내에서도 보인다).")]
        [SerializeField] private Color _labelPlateColor = new(0.06f, 0.07f, 0.1f, 1f);

        [Tooltip("라벨 테두리 색.")]
        [SerializeField] private Color _labelBorderColor = new(1f, 0.77f, 0.34f, 1f);

        [Tooltip("라벨 아이콘 색.")]
        [SerializeField] private Color _labelIconColor = Color.white;

        [Header("상자")]
        [Tooltip("상자 색에 더하는 자체 발광 비율 — 어두운 칸에서도 색이 죽지 않게.")]
        [SerializeField, Range(0f, 1f)] private float _boxEmission = 0.22f;

        public Material OutlineMaterial => _outlineMaterial;
        public Color OutlineColor => _outlineColor;
        public Color AimedOutlineColor => _aimedOutlineColor;
        public float OutlineWidth => _outlineWidth;
        public float AimedOutlineWidth => _aimedOutlineWidth;
        public float PulseDepth => _pulseDepth;
        public float PulseSeconds => _pulseSeconds;
        public Color LabelPlateColor => _labelPlateColor;
        public Color LabelBorderColor => _labelBorderColor;
        public Color LabelIconColor => _labelIconColor;
        public float BoxEmission => _boxEmission;

        /// <summary>상자 앞면 라벨 아이콘. 배트처럼 모양 자체가 보이는 품목은 null.</summary>
        public Sprite IconOf(ShopItem item) => item switch
        {
            ShopItem.IronDriver => _driverIcon,
            ShopItem.IronLighter => _lighterIcon,
            ShopItem.CandleSet => _candleIcon,
            _ => null,
        };
    }
}
