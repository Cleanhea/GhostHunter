using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Furniture
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(FurnitureGrabTarget))]
    public sealed class FurnitureOutline : NetworkBehaviour
    {
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");

        [Tooltip("윤곽선 셸 렌더러들. 가구가 여러 파츠로 이뤄지므로 파츠마다 하나씩 둔다.")]
        [SerializeField] private Renderer[] _outlineRenderers;

        [SerializeField] private Color _targetableColor = Color.white;
        [SerializeField] private Color _blockedColor = Color.gray;

        private FurnitureGrabTarget _target;
        private MaterialPropertyBlock _propertyBlock;
        private bool _isTargeted;

        private void Awake()
        {
            _target = GetComponent<FurnitureGrabTarget>();
            _propertyBlock = new MaterialPropertyBlock();

            SetRenderersEnabled(false);
        }

        public override void OnNetworkSpawn()
        {
            _target.StateChanged += HandleStateChanged;
            Refresh();
        }

        public override void OnNetworkDespawn()
        {
            _target.StateChanged -= HandleStateChanged;
        }

        /// <summary>
        /// 코드로 만든 형태(짐더미)의 윤곽선 셸을 목록에 더한다. 이 컴포넌트의 <c>Awake</c>보다 먼저 불러도 된다.
        /// </summary>
        public void AddOutlineRenderer(Renderer renderer)
        {
            int length = _outlineRenderers != null ? _outlineRenderers.Length : 0;
            var extended = new Renderer[length + 1];
            for (int i = 0; i < length; i++)
                extended[i] = _outlineRenderers[i];
            extended[length] = renderer;
            _outlineRenderers = extended;
        }

        public void SetTargeted(bool targeted)
        {
            _isTargeted = targeted;
            Refresh();
        }

        private void HandleStateChanged(FurnitureState previous, FurnitureState current)
        {
            Refresh();
        }

        private void Refresh()
        {
            if (_outlineRenderers == null || _outlineRenderers.Length == 0 || !IsSpawned)
                return;

            // 입 안·물고 끄는 중인 가구는 외곽선 하이라이트를 켠 채 두지 않는다. 바닥에 놓인 가구를 조준했을 때만 켠다.
            bool show = _isTargeted && !_target.IsInMouth && !_target.IsDragged;
            Color color = _target.CanBite ? _targetableColor : _blockedColor;

            SetRenderersEnabled(show);
            if (!show)
                return;

            foreach (Renderer renderer in _outlineRenderers)
            {
                if (renderer == null)
                    continue;

                renderer.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetColor(OutlineColorId, color);
                renderer.SetPropertyBlock(_propertyBlock);
            }
        }

        private void SetRenderersEnabled(bool enabled)
        {
            if (_outlineRenderers == null)
                return;

            foreach (Renderer renderer in _outlineRenderers)
            {
                if (renderer != null)
                    renderer.enabled = enabled;
            }
        }
    }
}
