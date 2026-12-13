using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 퀵슬롯 항목의 표시 정보와 도구 종류(맨손·드라이버·라이터·야구 배트)를 정의한다 → docs/project/quick-slot-system.md.
    /// </summary>
    [CreateAssetMenu(fileName = "QuickSlotItem_", menuName = "GhostHunter/QuickSlot/Item Definition")]
    public sealed class QuickSlotItemDefinition : ScriptableObject
    {
        [Tooltip("칸 배치 저장에 쓰는 고유 키. 바꾸면 저장된 칸 배치에서 빠진다.")]
        [SerializeField] private string _id = "item";
        [SerializeField] private string _displayName = "아이템";

        [Tooltip("휠 가운데 패널의 작은 분류 표기(예: 도구 · 광원 · 근접 장비).")]
        [SerializeField] private string _category = "";

        [SerializeField, TextArea] private string _description = "";

        [Tooltip("장착 중 조작 한 줄(예: 좌클릭 · 강타 스윙). 슬롯바와 휠 가운데 패널에 뜬다.")]
        [SerializeField] private string _useHint = "";

        [SerializeField] private Sprite _icon;

        [Tooltip("항상 있는 맨손 칸. 휠 12시 고정이며 아이템 5칸에 들어가지 않는다.")]
        [SerializeField] private bool _isBareHands;

        [Tooltip("예전 시작 지급 대걸레(청소). 2026-12-13 퀵슬롯에서 삭제됐고 청소 코드만 남아 있다.")]
        [SerializeField] private bool _isMop;
        [SerializeField] private bool _isDriver;

        [Tooltip("들고 있는 동안 불이 붙는 라이터(PlayerLighter) — docs/project/lighter-system.md.")]
        [SerializeField] private bool _isLighter;

        [Tooltip("상점에서 사서 장착하는 야구 배트(PlayerShoveController) — 장착 중 좌클릭으로 강하게 날린다.")]
        [SerializeField] private bool _isBat;

        [Tooltip("아이콘 에셋이 없을 때 대신 그리는 단색 원의 색.")]
        [SerializeField] private Color _placeholderColor = Color.white;

        public string Id => _id;
        public string DisplayName => _displayName;
        public string Category => _category;
        public string Description => _description;
        public string UseHint => _useHint;
        public Sprite Icon => _icon;
        public bool IsBareHands => _isBareHands;
        public bool IsMop => _isMop;
        public bool IsDriver => _isDriver;
        public bool IsLighter => _isLighter;
        public bool IsBat => _isBat;
        public Color PlaceholderColor => _placeholderColor;
    }
}
