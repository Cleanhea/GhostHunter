using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 타이틀·로비 버튼의 호버·눌림 색 변화와 효과음을 구동한다. 면 색과 글자색만 바꾼다
    /// (테두리·강조 막대·밀림 같은 장식은 쓰지 않는다 — 2026-12-14 메뉴 미니멀 개편).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class MenuButtonPolish : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        [SerializeField] private Image _background;
        [SerializeField] private Text _label;
        [SerializeField] private MenuUiAudio _audio;
        [SerializeField] private MenuSoundKind _clickSound = MenuSoundKind.Click;

        [Header("색상 팔레트")]
        [SerializeField] private Color _normalBg = new(0.13f, 0.13f, 0.13f, 0.92f);
        [SerializeField] private Color _hoverBg = new(0.21f, 0.21f, 0.21f, 0.95f);
        [SerializeField] private Color _pressBg = new(0.09f, 0.09f, 0.09f, 0.95f);
        [SerializeField] private Color _disabledBg = new(0.1f, 0.1f, 0.1f, 0.85f);
        [SerializeField] private Color _labelColor = new(0.86f, 0.86f, 0.84f, 1f);
        [SerializeField] private Color _labelHoverColor = new(1f, 1f, 1f, 1f);
        [SerializeField] private Color _labelDisabledColor = new(0.93f, 0.92f, 0.89f, 0.3f);

        [SerializeField] private float _transitionSpeed = 14f;

        private Button _button;
        private bool _hovered;
        private bool _pressed;
        private float _hoverWeight;
        private float _pressWeight;

        private void Awake()
        {
            _button = GetComponent<Button>();
            if (_background == null)
                _background = GetComponent<Image>();

            if (_button != null)
            {
                _button.transition = Selectable.Transition.None;
                _button.navigation = new Navigation { mode = Navigation.Mode.None };
            }

            ApplyVisuals(0f, 0f, _button == null || _button.interactable);
        }

        private void OnEnable()
        {
            _hovered = false;
            _pressed = false;
            _hoverWeight = 0f;
            _pressWeight = 0f;
            ApplyVisuals(0f, 0f, _button == null || _button.interactable);
        }

        private void OnDisable()
        {
            _hovered = false;
            _pressed = false;
        }

        private void Update()
        {
            bool interactable = _button == null || _button.interactable;
            float targetHover = interactable && _hovered ? 1f : 0f;
            float targetPress = interactable && _pressed ? 1f : 0f;
            float step = 1f - Mathf.Exp(-_transitionSpeed * Time.unscaledDeltaTime);

            _hoverWeight = Mathf.Lerp(_hoverWeight, targetHover, step);
            _pressWeight = Mathf.Lerp(_pressWeight, targetPress, step);
            ApplyVisuals(_hoverWeight, _pressWeight, interactable);
        }

        /// <summary>상태에 따라 버튼 면·글자색을 바꾼다(예: 준비 전엔 흰 면, 준비 뒤엔 어두운 면).</summary>
        public void SetPalette(Color normalBg, Color hoverBg, Color pressBg, Color label, Color labelHover)
        {
            _normalBg = normalBg;
            _hoverBg = hoverBg;
            _pressBg = pressBg;
            _labelColor = label;
            _labelHoverColor = labelHover;
            ApplyVisuals(_hoverWeight, _pressWeight, _button == null || _button.interactable);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            if (_button == null || _button.interactable)
                _audio?.PlayHover();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            _pressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_button == null || _button.interactable)
                _pressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_button == null || _button.interactable)
                _audio?.Play(_clickSound);
        }

        private void ApplyVisuals(float hover, float press, bool interactable)
        {
            if (_background != null)
            {
                if (!interactable)
                {
                    _background.color = _disabledBg;
                }
                else
                {
                    Color c = Color.Lerp(_normalBg, _hoverBg, hover);
                    _background.color = Color.Lerp(c, _pressBg, press * 0.85f);
                }
            }

            if (_label != null)
                _label.color = interactable ? Color.Lerp(_labelColor, _labelHoverColor, hover) : _labelDisabledColor;
        }
    }
}
