using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 퀵슬롯 휠·획득 알림의 크기·입력 감도·색·연출 시간을 보관하는 설정 에셋 → docs/architecture/quick-slot.md §4.2.
    /// 게임 밸런스와 무관한 표시 수치만 둔다.
    /// </summary>
    [CreateAssetMenu(fileName = "QuickSlotUiSettings_Default", menuName = "GhostHunter/QuickSlot/UI Settings")]
    public sealed class QuickSlotUiSettings : ScriptableObject
    {
        [Header("휠 크기")]
        [Tooltip("휠 칸(부채꼴)의 바깥 반지름(px, 기준 해상도).")]
        [SerializeField, Min(64f)] private float _outerRadius = 250f;

        [Tooltip("휠 칸의 안쪽 반지름(px). 가운데 정보 패널이 이 안에 들어간다.")]
        [SerializeField, Min(32f)] private float _innerRadius = 132f;

        [Tooltip("이웃 칸 사이 틈(px).")]
        [SerializeField, Range(0f, 24f)] private float _wedgeGap = 7f;

        [Tooltip("칸 모서리 둥글기(px).")]
        [SerializeField, Range(0f, 24f)] private float _wedgeCornerRadius = 10f;

        [Tooltip("가리킨 칸이 바깥으로 튀어나오는 거리(px).")]
        [SerializeField, Range(0f, 40f)] private float _hoverPop = 12f;

        [Tooltip("휠 칸 안 아이콘 크기(px).")]
        [SerializeField, Min(16f)] private float _wheelIconSize = 68f;

        [Header("입력")]
        [Tooltip("마우스 델타(px)에 곱하는 감도. 1이면 원시 델타를 그대로 누적한다.")]
        [SerializeField, Min(0.01f)] private float _sensitivity = 1.5f;

        [Tooltip("이 길이(px) 미만으로 누적되면 선택 없음으로 본다.")]
        [SerializeField, Min(0f)] private float _deadZoneRadius = 24f;

        [Header("색")]
        [Tooltip("가리킨 칸·장착 표시·획득 연출의 강조색.")]
        [SerializeField] private Color _accentColor = new(1f, 0.77f, 0.34f, 1f);

        [Tooltip("휠이 열린 동안 화면 가장자리에 까는 로컬 디밍 알파(QS-8, 시간 감속 없음). 가운데는 조금 옅다.")]
        [SerializeField, Range(0f, 1f)] private float _backgroundDimAlpha = 0.72f;

        [Header("연출")]
        [Tooltip("휠이 열리고 닫히는 시간(초).")]
        [SerializeField, Range(0.01f, 0.6f)] private float _openSeconds = 0.14f;

        [Tooltip("가리킴·장착 강조가 따라오는 빠르기(1/초). 클수록 즉각적이다.")]
        [SerializeField, Range(1f, 60f)] private float _hoverResponse = 18f;

        [Tooltip("새 장비 획득 알림이 떠 있는 시간(초).")]
        [SerializeField, Range(0.5f, 8f)] private float _pickupToastSeconds = 3f;

        [Header("획득 알림")]
        [Tooltip("새 장비 획득 알림 카드의 화면 오른쪽·아래 여백(px). 아래는 HP·용량 카드 기준선(28px)과 맞춘다.")]
        [SerializeField] private Vector2 _toastMargin = new(32f, 28f);

        [Header("텍스트")]
        [SerializeField, Min(1)] private int _titleFontSize = 26;
        [SerializeField, Min(1)] private int _descriptionFontSize = 14;

        [Header("런타임 텍스처")]
        [Tooltip("휠 칸 도형 텍스처 해상도. UI 모양만 만들며 게임 밸런스와 무관하다.")]
        [SerializeField, Range(128, 1024)] private int _textureResolution = 512;

        [SerializeField] private Vector2 _referenceResolution = new(1920f, 1080f);

        public float OuterRadius => _outerRadius;
        public float InnerRadius => Mathf.Min(_innerRadius, _outerRadius - 24f);
        public float WedgeGap => _wedgeGap;
        public float WedgeCornerRadius => _wedgeCornerRadius;
        public float HoverPop => _hoverPop;
        public float WheelIconSize => _wheelIconSize;
        public float Sensitivity => _sensitivity;
        public float DeadZoneRadius => _deadZoneRadius;
        public Color AccentColor => _accentColor;
        public float BackgroundDimAlpha => _backgroundDimAlpha;
        public float OpenSeconds => _openSeconds;
        public float HoverResponse => _hoverResponse;
        public float PickupToastSeconds => _pickupToastSeconds;
        public Vector2 ToastMargin => _toastMargin;
        public int TitleFontSize => _titleFontSize;
        public int DescriptionFontSize => _descriptionFontSize;
        public int TextureResolution => _textureResolution;
        public Vector2 ReferenceResolution => _referenceResolution;

        private void OnValidate()
        {
            _outerRadius = Mathf.Max(64f, _outerRadius);
            _innerRadius = Mathf.Clamp(_innerRadius, 32f, _outerRadius - 24f);
            _sensitivity = Mathf.Max(0.01f, _sensitivity);
            _deadZoneRadius = Mathf.Max(0f, _deadZoneRadius);
            _backgroundDimAlpha = Mathf.Clamp01(_backgroundDimAlpha);
            _titleFontSize = Mathf.Max(1, _titleFontSize);
            _descriptionFontSize = Mathf.Max(1, _descriptionFontSize);
            _textureResolution = Mathf.Clamp(_textureResolution, 128, 1024);
            _referenceResolution.x = Mathf.Max(1f, _referenceResolution.x);
            _referenceResolution.y = Mathf.Max(1f, _referenceResolution.y);
        }
    }
}
