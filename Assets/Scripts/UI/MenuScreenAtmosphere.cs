using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 타이틀·로비 화면의 배경 처리: 16:9 키아트를 화면 비율에 맞춰 덮고(늘이지 않음), 글자를 모은 왼쪽 단만
    /// 무채색으로 눌러 두고, 진입 때 내용을 짧게 페이드인한다. 입자·엠블럼·둥근 패널·배경 움직임은 쓰지 않는다
    /// (2026-12-14 메뉴 미니멀 개편). 모든 트랜스폼 스케일은 (1, 1, 1)을 유지한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuScreenAtmosphere : MonoBehaviour
    {
        private const float ArtAspect = 16f / 9f;

        [Tooltip("타이틀은 배경 왼쪽이 원래 어두워 암막을 옅게, 로비는 단 뒤 무늬가 비치지 않게 짙게 깐다.")]
        [SerializeField] private bool _isTitleLayout = true;

        [SerializeField] private RectTransform _backdropRect;
        [SerializeField] private Image _scrimImage;
        [SerializeField] private CanvasGroup _contentGroup;
        [SerializeField] private float _fadeInSeconds = 0.35f;

        private Sprite _scrimSprite;
        private float _elapsed;

        private void Awake()
        {
            if (_scrimImage != null)
            {
                _scrimSprite = BuildScrimSprite(_isTitleLayout);
                _scrimImage.sprite = _scrimSprite;
                _scrimImage.type = Image.Type.Simple;
                _scrimImage.color = Color.white;
            }

            if (_contentGroup != null)
                _contentGroup.alpha = 0f;
        }

        private void OnDestroy()
        {
            if (_scrimSprite == null)
                return;
            if (_scrimSprite.texture != null)
                Destroy(_scrimSprite.texture);
            Destroy(_scrimSprite);
            _scrimSprite = null;
        }

        private void Update()
        {
            _elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (_contentGroup != null && _contentGroup.alpha < 1f)
            {
                float t = _fadeInSeconds > 0.01f ? Mathf.Clamp01(_elapsed / _fadeInSeconds) : 1f;
                _contentGroup.alpha = t * t * (3f - 2f * t);
            }

            if (_backdropRect != null)
                FitBackdropCoverAspect();
        }

        /// <summary>16:9 가 아닌 화면에서도 키아트가 늘어나지 않고 화면을 덮도록 넘치는 쪽을 잘라 낸다.</summary>
        private void FitBackdropCoverAspect()
        {
            RectTransform parent = _backdropRect.parent as RectTransform;
            if (parent == null)
                return;
            Rect pr = parent.rect;
            if (pr.width <= 1f || pr.height <= 1f)
                return;

            float targetW = pr.width;
            float targetH = pr.height;
            if (targetW / targetH > ArtAspect)
                targetH = targetW / ArtAspect;
            else
                targetW = targetH * ArtAspect;

            float extraX = (targetW - pr.width) * 0.5f;
            float extraY = (targetH - pr.height) * 0.5f;
            _backdropRect.offsetMin = new Vector2(-extraX, -extraY);
            _backdropRect.offsetMax = new Vector2(extraX, extraY);
        }

        private static Sprite BuildScrimSprite(bool title)
        {
            const int w = 128;
            const int h = 72;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = title ? "MenuScrim_Title" : "MenuScrim_Lobby",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            // 눈에 보이는 밝기 배율(keep): 단 안쪽은 columnKeep, columnEnd~fadeEnd 사이에서 1 로 풀린다.
            // 타이틀 배경은 왼쪽 하늘이 원래 어둡다. 로비는 벽·선반이 밝아 단 뒤를 더 눌러야 글자가 읽힌다.
            float columnKeep = title ? 0.45f : 0.16f;
            float columnEnd = title ? 0.30f : 0.42f;
            float fadeEnd = title ? 0.62f : 0.86f;
            float bottomKeep = title ? 0.7f : 0.55f;

            // 리니어 색 공간에서는 알파가 선형 값에 걸려 0.9 를 덮어도 눈에는 35% 밝기로 남는다 → keep 을 알파로 환산한다.
            float displayGamma = QualitySettings.activeColorSpace == ColorSpace.Linear ? 2.2f : 1f;
            Color dark = new(0.012f, 0.012f, 0.013f, 1f);
            var pixels = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1);
                float bottom = Mathf.Lerp(bottomKeep, 1f, SmoothRange(0f, 0.2f, ny));

                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)(w - 1);
                    float keep = Mathf.Lerp(columnKeep, 1f, SmoothRange(columnEnd, fadeEnd, nx)) * bottom;
                    float alpha = 1f - Mathf.Pow(keep, displayGamma);
                    pixels[y * w + x] = new Color(dark.r, dark.g, dark.b, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SmoothRange(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
