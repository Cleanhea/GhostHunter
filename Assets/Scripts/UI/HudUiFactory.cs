using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GhostHunter.UI
{
    /// <summary>
    /// HUD의 Canvas·공통 디자인 토큰·SDF 안티앨리어싱 도형/아이콘 스프라이트를 만들고
    /// 생성한 자원의 수명을 한 곳에서 관리한다.
    /// </summary>
    internal sealed class HudUiFactory : IDisposable
    {
        // GhostHunter 인게임 공통 팔레트 (SettingsUiKit · CasinoUiTheme · TheftHud 통일).
        public static readonly Color CardSurface = new(0.055f, 0.068f, 0.098f, 0.86f);
        public static readonly Color CardSurfaceStrong = new(0.045f, 0.056f, 0.084f, 0.92f);
        public static readonly Color TrackSurface = new(0.025f, 0.032f, 0.050f, 0.85f);
        public static readonly Color CardBorder = new(1f, 1f, 1f, 0.13f);
        public static readonly Color TopSheen = new(1f, 1f, 1f, 0.075f);
        public static readonly Color SoftShadow = new(0f, 0f, 0f, 0.56f);
        public static readonly Color Paper = new(0.96f, 0.95f, 0.92f, 1f);
        public static readonly Color PaperDim = new(0.68f, 0.72f, 0.78f, 0.92f);
        public static readonly Color DarkInk = new(0.07f, 0.08f, 0.11f, 1f);
        public static readonly Color CashMint = new(0x54 / 255f, 0xd6 / 255f, 0xad / 255f, 1f);
        public static readonly Color WarmAmber = new(0.98f, 0.77f, 0.34f, 1f);
        public static readonly Color HeadlampGlow = new(1f, 0.79f, 0.60f, 1f);
        public static readonly Color AlertCrimson = new(0.94f, 0.27f, 0.29f, 1f);

        private readonly List<Object> _resources = new();

        public static Font DefaultFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>지정한 정렬 순서와 기준 해상도로 화면 HUD를 만든다.</summary>
        public Canvas CreateCanvas(string name, Transform parent, int sortingOrder, Vector2 referenceResolution)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            _resources.Add(root);
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = referenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        /// <summary>부모 안에 UI 사각형을 만든다.</summary>
        public static RectTransform CreateRect(string name, Transform parent)
        {
            var root = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>사각형을 부모 전체에 맞춘다.</summary>
        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        /// <summary>부모 기준 오프셋으로 사각형을 채운다.</summary>
        public static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        /// <summary>입력을 가리지 않는 HUD 이미지를 만든다.</summary>
        public static Image CreateImage(string name, Transform parent, Sprite sprite)
        {
            RectTransform rect = CreateRect(name, parent);
            Stretch(rect);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>입력을 가리지 않는 9-슬라이스 HUD 이미지를 만든다.</summary>
        public static Image CreateSlicedImage(string name, Transform parent, Sprite sprite, Color color)
        {
            Image image = CreateImage(name, parent, sprite);
            image.type = Image.Type.Sliced;
            image.color = color;
            return image;
        }

        /// <summary>입력을 가리지 않는 HUD 텍스트를 만든다.</summary>
        public static Text CreateText(
            string name,
            Transform parent,
            Font font,
            string content,
            int fontSize,
            TextAnchor alignment,
            Color color,
            FontStyle style = FontStyle.Bold,
            bool addShadow = true)
        {
            RectTransform rect = CreateRect(name, parent);
            Stretch(rect);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            if (addShadow)
            {
                Shadow shadow = rect.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.78f);
                shadow.effectDistance = new Vector2(1.2f, -1.5f);
            }
            return text;
        }

        /// <summary>입체 3D 아이보리 키캡 배지(예: [F], [E], [Tab])를 만든다.</summary>
        public static RectTransform CreateKeycapBadge(
            string name,
            Transform parent,
            string keyLabel,
            float width,
            float height,
            int fontSize,
            Sprite roundedSprite,
            Sprite borderSprite,
            Font font,
            out Text keyText)
        {
            RectTransform root = CreateRect(name, parent);
            root.sizeDelta = new Vector2(width, height);

            // 하단 입체 립(눌림 그림자).
            Image lip = CreateSlicedImage("Lip", root, roundedSprite, new Color(0.55f, 0.54f, 0.50f, 0.95f));
            Stretch(lip.rectTransform, new Vector2(0f, -2f), new Vector2(0f, -2f));

            // 아이보리 키캡 표면.
            Image face = CreateSlicedImage("Face", root, roundedSprite, Paper);
            Stretch(face.rectTransform, new Vector2(0f, 1f), Vector2.zero);

            Image rim = CreateSlicedImage("Rim", face.transform, borderSprite, new Color(1f, 1f, 1f, 0.55f));
            Stretch(rim.rectTransform);

            keyText = CreateText("KeyText", face.transform, font, keyLabel, fontSize,
                TextAnchor.MiddleCenter, DarkInk, FontStyle.Bold, addShadow: false);
            return root;
        }

        /// <summary>SDF 안티앨리어싱으로 채워진 원을 만든다.</summary>
        public Sprite CreateCircleSprite(int resolution, float radius, string name) =>
            CreateCircularSprite(resolution, radius, -1f, name);

        /// <summary>SDF 안티앨리어싱으로 지정한 반경과 두께의 링을 만든다.</summary>
        public Sprite CreateRingSprite(int resolution, float radius, float thickness, string name)
        {
            float inner = Mathf.Max(0f, radius - thickness);
            return CreateCircularSprite(resolution, radius, inner, name);
        }

        /// <summary>화면 오버레이에 쓰는 흰색 한 픽셀을 만든다.</summary>
        public Sprite CreateWhiteSprite(string name) =>
            CreateSprite(1, 1, name, new Color32[] { Color.white }, FilterMode.Point, 1f, Vector4.zero);

        /// <summary>12시 방향을 가리키는 SDF 안티앨리어싱 삼각형을 만든다.</summary>
        public Sprite CreateArrowSprite(int resolution, string name)
        {
            var pixels = new Color32[resolution * resolution];
            float half = (resolution - 1) * 0.5f;
            Vector2 a = new(0f, half - 1.5f);
            Vector2 b = new(-half + 2f, -half + 2f);
            Vector2 c = new(half - 2f, -half + 2f);

            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float sd = SdTriangle(new Vector2(x - half, y - half), a, b, c);
                    float alpha = SmoothEdge(-sd, 1.15f);
                    if (alpha > 0.001f)
                        pixels[y * resolution + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(resolution, resolution, name, pixels);
        }

        /// <summary>9-슬라이스 SDF 안티앨리어싱 둥근 사각형 패널 스프라이트.</summary>
        public Sprite CreateRoundedRectSprite(int size, float radius, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float clampedRadius = Mathf.Min(radius, half - 2f);
            Vector2 boxHalf = new(half - 1.5f, half - 1.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - half, y - half), boxHalf, clampedRadius);
                    float alpha = SmoothEdge(-sd, 1.15f);
                    if (alpha > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            float border = Mathf.Min(Mathf.Ceil(clampedRadius + 2f), size * 0.45f);
            return CreateSprite(size, size, name, pixels, FilterMode.Bilinear, 100f,
                new Vector4(border, border, border, border));
        }

        /// <summary>
        /// 가로 게이지 바용 광택 캡슐 스프라이트. 좌우 모서리만 9-슬라이스로 보존하고 세로로는
        /// 은은한 상단 광택·하단 음영 그라데이션이 매끄럽게 늘어나 어떤 바 높이에서도 입체감을 유지한다.
        /// </summary>
        public Sprite CreateGlossBarSprite(int width, int height, float radius, string name, bool verticalGloss = true)
        {
            var pixels = new Color32[width * height];
            float hx = (width - 1) * 0.5f;
            float hy = (height - 1) * 0.5f;
            float clampedRadius = Mathf.Min(radius, Mathf.Min(hx, hy) - 1f);
            Vector2 boxHalf = new(hx - 1f, hy - 1f);

            for (int y = 0; y < height; y++)
            {
                float v = height > 1 ? (float)y / (height - 1) : 0.5f;
                float shade = verticalGloss ? Mathf.Lerp(0.84f, 1.0f, Mathf.SmoothStep(0f, 0.85f, v)) : 1f;
                float topGlow = verticalGloss ? SmoothEdge(v - 0.72f, 0.22f) * 0.16f : 0f;

                for (int x = 0; x < width; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - hx, y - hy), boxHalf, clampedRadius);
                    float alpha = SmoothEdge(-sd, 1.1f);
                    if (alpha <= 0.001f)
                        continue;

                    float lum = Mathf.Clamp01(shade + topGlow);
                    pixels[y * width + x] = new Color(lum, lum, lum, alpha);
                }
            }

            float borderX = Mathf.Min(Mathf.Ceil(clampedRadius + 2f), width * 0.42f);
            return CreateSprite(width, height, name, pixels, FilterMode.Bilinear, 100f,
                new Vector4(borderX, 0f, borderX, 0f));
        }

        /// <summary>9-슬라이스 SDF 안티앨리어싱 둥근 테두리 프레임 스프라이트.</summary>
        public Sprite CreateRoundedBorderSprite(int size, float radius, float thickness, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float clampedRadius = Mathf.Min(radius, half - 2f);
            Vector2 boxHalf = new(half - 1.5f, half - 1.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - half, y - half), boxHalf, clampedRadius);
                    float outer = SmoothEdge(-sd, 1.1f);
                    float inner = SmoothEdge(-(sd + thickness), 1.1f);
                    float alpha = Mathf.Clamp01(outer - inner);
                    if (alpha > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            float border = Mathf.Min(Mathf.Ceil(clampedRadius + thickness + 2f), size * 0.45f);
            return CreateSprite(size, size, name, pixels, FilterMode.Bilinear, 100f,
                new Vector4(border, border, border, border));
        }

        /// <summary>9-슬라이스 부드러운 외곽 드롭 섀도우 스프라이트.</summary>
        public Sprite CreateSoftShadowSprite(int size, float radius, float blur, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float inset = Mathf.Max(2f, blur);
            float clampedRadius = Mathf.Min(radius, half - inset - 1f);
            Vector2 boxHalf = new(Mathf.Max(2f, half - inset), Mathf.Max(2f, half - inset));

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - half, y - half), boxHalf, clampedRadius);
                    float alpha = sd <= 0f
                        ? 1f
                        : Mathf.Exp(-Mathf.Pow(sd / Mathf.Max(1f, blur * 0.48f), 1.85f));
                    // 텍스처 끝 픽셀은 완전히 투명하게 마감해 9-슬라이스 클램프 이음선을 없앤다.
                    float edgeFade = Mathf.Clamp01(Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y)) * 0.5f);
                    alpha *= edgeFade;
                    if (alpha > 0.002f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            float border = Mathf.Min(Mathf.Ceil(clampedRadius + inset + 1f), size * 0.46f);
            return CreateSprite(size, size, name, pixels, FilterMode.Bilinear, 100f,
                new Vector4(border, border, border, border));
        }

        /// <summary>개인 HP HUD용 SDF 하트 아이콘.</summary>
        public Sprite CreateHeartIconSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float scale = size * 0.66f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x - half, y - half) / scale + new Vector2(0f, 0.55f);
                    float sd = SdHeart(p) * scale;
                    float alpha = SmoothEdge(-sd, 1.15f);
                    if (alpha > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>3초 무적 상태 표시용 SDF 실드 아이콘.</summary>
        public Sprite CreateShieldIconSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float s = size * 0.42f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x - half, y - half) / s;
                    float ax = Mathf.Abs(p.x);
                    // 위는 완만한 아치형 어깨, 아래는 부드럽게 모이는 방패 윤곽.
                    float widthAtY = p.y >= 0f
                        ? Mathf.Lerp(0.86f, 0.78f, p.y)
                        : Mathf.Max(0f, 0.86f * Mathf.Pow(Mathf.Clamp01(1f + p.y), 0.72f));
                    float topCap = 0.84f + 0.14f * (1f - ax * ax);
                    float dSide = ax - widthAtY;
                    float dTop = p.y - topCap;
                    float dBot = -1f - p.y;
                    float sdOuter = Mathf.Max(dSide, Mathf.Max(dTop, dBot)) * s;

                    float alpha = SmoothEdge(-sdOuter, 1.2f);
                    if (alpha <= 0.001f)
                        continue;

                    // 중앙 십자 양각/음각 디테일로 가독성 강화.
                    float crossV = SdRoundedBox(p - new Vector2(0f, 0.05f), new Vector2(0.11f, 0.34f), 0.04f) * s;
                    float crossH = SdRoundedBox(p - new Vector2(0f, 0.05f), new Vector2(0.34f, 0.11f), 0.04f) * s;
                    float crossCut = SmoothEdge(-Mathf.Min(crossV, crossH), 1.0f);
                    float finalAlpha = alpha * (1f - crossCut * 0.55f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, finalAlpha);
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>스태미나 HUD용 SDF 번개 아이콘.</summary>
        public Sprite CreateBoltIconSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float s = size * 0.42f;

            // 두 삼각형으로 깔끔하고 역동적인 번개 실루엣 구성.
            Vector2 a1 = new(0.18f, 0.96f);
            Vector2 b1 = new(-0.56f, -0.06f);
            Vector2 c1 = new(0.12f, -0.06f);

            Vector2 a2 = new(-0.18f, -0.96f);
            Vector2 b2 = new(0.56f, 0.08f);
            Vector2 c2 = new(-0.12f, 0.08f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x - half, y - half) / s;
                    float sd = Mathf.Min(SdTriangle(p, a1, b1, c1), SdTriangle(p, a2, b2, c2)) * s;
                    float alpha = SmoothEdge(-sd, 1.15f);
                    if (alpha > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>입 안 용량 게이지용 SDF 전리품 파우치(주머니) 아이콘.</summary>
        public Sprite CreatePouchIconSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float s = size * 0.42f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x - half, y - half) / s;
                    // 볼록한 주머니 몸통 + 잘록한 묶음 목 + 위쪽 입구 플레어.
                    Vector2 bodyP = new(p.x, (p.y + 0.22f) * 1.15f);
                    float body = SdRoundedBox(bodyP, new Vector2(0.76f, 0.66f), 0.48f);
                    float topFlare = SdTriangle(p, new Vector2(0f, 0.30f), new Vector2(-0.46f, 0.88f), new Vector2(0.46f, 0.88f));
                    float neck = SdRoundedBox(p - new Vector2(0f, 0.42f), new Vector2(0.32f, 0.14f), 0.08f);
                    float sd = Mathf.Min(body, Mathf.Min(topFlare, neck)) * s;

                    float alpha = SmoothEdge(-sd, 1.15f);
                    if (alpha <= 0.001f)
                        continue;

                    // 묶음 매듭 가로선 음각.
                    float tie = SdRoundedBox(p - new Vector2(0f, 0.39f), new Vector2(0.42f, 0.055f), 0.03f) * s;
                    float cut = SmoothEdge(-tie, 0.9f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha * (1f - cut * 0.72f));
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>청소 진행도(얼룩 닦기)용 SDF 반짝임(4각 별) 아이콘.</summary>
        public Sprite CreateSparkleIconSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float s = size * 0.42f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x - half, y - half) / s;
                    float mainStar = SdFourPointStar(p - new Vector2(-0.10f, -0.04f), 0.78f);
                    float miniStar = SdFourPointStar(p - new Vector2(0.55f, 0.52f), 0.34f);
                    float sd = Mathf.Min(mainStar, miniStar) * s;
                    float alpha = SmoothEdge(-sd, 1.1f);
                    if (alpha > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>청소 진행도(물품 반출)용 SDF 상자 아이콘.</summary>
        public Sprite CreateCrateIconSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float s = size * 0.42f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x - half, y - half) / s;
                    float box = SdRoundedBox(p, new Vector2(0.78f, 0.70f), 0.14f) * s;
                    float alpha = SmoothEdge(-box, 1.15f);
                    if (alpha <= 0.001f)
                        continue;

                    // 상단 뚜껑 분할선 + 중앙 테이프 컷아웃.
                    float lid = SdRoundedBox(p - new Vector2(0f, 0.24f), new Vector2(0.84f, 0.055f), 0.02f) * s;
                    float handle = SdRoundedBox(p - new Vector2(0f, -0.10f), new Vector2(0.24f, 0.075f), 0.03f) * s;
                    float cut = Mathf.Max(SmoothEdge(-lid, 0.9f), SmoothEdge(-handle, 0.9f));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha * (1f - cut * 0.78f));
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>조준점 중앙 도트 — 밝은 벽과 어두운 방 모두에서 또렷하도록 어두운 헤일로를 포함한다.</summary>
        public Sprite CreateReticleDotSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float coreR = size * 0.19f;
            float haloR = size * 0.34f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    float halo = SmoothEdge(haloR - d, 1.6f) * 0.72f;
                    float core = SmoothEdge(coreR - d, 1.0f);
                    float alpha = Mathf.Max(halo, core);
                    if (alpha <= 0.001f)
                        continue;

                    float lum = core / Mathf.Max(0.001f, alpha);
                    pixels[y * size + x] = new Color(lum, lum, lum, alpha);
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>조준점 외곽 4방향 정밀 브래킷 링(타깃 조준 시 부드럽게 조여든다).</summary>
        public Sprite CreateReticleBracketsSprite(int size, string name)
        {
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float outerR = size * 0.44f;
            float innerR = size * 0.35f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Min(SmoothEdge(outerR - d, 1.1f), SmoothEdge(d - innerR, 1.1f));
                    if (ring <= 0.001f)
                        continue;

                    // 대각선 4사분면 아크만 남겨 세련된 전술 괄호 형태 생성.
                    float angle = Mathf.Abs(Mathf.Atan2(Mathf.Abs(dy), Mathf.Abs(dx)) - Mathf.PI * 0.25f);
                    float arc = SmoothEdge(0.34f - angle, 0.07f);
                    float alpha = ring * arc;
                    if (alpha > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(size, size, name, pixels);
        }

        /// <summary>
        /// 한쪽 가장자리(세로=아래, 가로=왼쪽)에서 안쪽으로 부드럽게 사라지는 알파 그라디언트 스프라이트를 만든다.
        /// 피격 방향성 화면 테두리 플래시에 쓴다.
        /// </summary>
        public Sprite CreateEdgeGradientSprite(int steps, bool vertical, string name)
        {
            int length = Mathf.Max(8, steps);
            int width = vertical ? 4 : length;
            int height = vertical ? length : 4;
            var pixels = new Color32[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float t = vertical
                        ? y / (float)(height - 1)
                        : x / (float)(width - 1);
                    float alpha = Mathf.Pow(1f - t, 1.85f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            return CreateSprite(width, height, name, pixels);
        }

        /// <summary>
        /// 라디얼 휠의 칸 하나 — 12시를 중심으로 한 둥근 모서리 부채꼴 고리. 스프라이트는 휠 전체(한 변 2×<paramref name="extent"/> px)를
        /// 덮고, 칸 i 는 이 이미지를 -i×(360/N)° 회전해 놓는다. 이웃 칸과의 틈은 반지름 방향이 아니라 일정한 폭(<paramref name="gap"/>)이다.
        /// </summary>
        /// <param name="kind">0 = 채움(안→밖 은은한 밝기 그라디언트), 1 = 테두리(<paramref name="border"/> px), 2 = 바깥 발광.</param>
        public Sprite CreateWheelWedgeSprite(int resolution, float extent, float innerRadius, float outerRadius,
            int slotCount, float gap, float cornerRadius, int kind, float border, string name)
        {
            var pixels = new Color32[resolution * resolution];
            float half = Mathf.PI / Mathf.Max(1, slotCount);
            Vector2 rightNormal = new(Mathf.Cos(half), -Mathf.Sin(half));
            Vector2 leftNormal = new(-Mathf.Cos(half), -Mathf.Sin(half));
            float pxPerTexel = 2f * extent / resolution;
            float c = Mathf.Max(0f, cornerRadius);
            float aa = 0.6f;
            float glowBlur = 14f;

            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    Vector2 p = new((x + 0.5f) * pxPerTexel - extent, (y + 0.5f) * pxPerTexel - extent);
                    float r = p.magnitude;
                    // 모서리 반경만큼 줄인 도형의 거리 → 다시 c 만큼 부풀려 둥근 모서리를 만든다.
                    float dOuter = r - (outerRadius - c);
                    float dInner = innerRadius + c - r;
                    float dRight = Vector2.Dot(p, rightNormal) + gap * 0.5f + c;
                    float dLeft = Vector2.Dot(p, leftNormal) + gap * 0.5f + c;
                    float ox = Mathf.Max(dOuter, 0f), oi = Mathf.Max(dInner, 0f);
                    float orr = Mathf.Max(dRight, 0f), ol = Mathf.Max(dLeft, 0f);
                    float outside = Mathf.Sqrt(ox * ox + oi * oi + orr * orr + ol * ol);
                    float inside = Mathf.Min(Mathf.Max(Mathf.Max(dOuter, dInner), Mathf.Max(dRight, dLeft)), 0f);
                    float sd = outside + inside - c;

                    float alpha;
                    float lum = 1f;
                    switch (kind)
                    {
                        case 0:
                            alpha = SmoothEdge(-sd, aa);
                            float t = Mathf.InverseLerp(innerRadius, outerRadius, r);
                            lum = Mathf.Lerp(0.78f, 1f, Mathf.SmoothStep(0f, 1f, t));
                            break;
                        case 1:
                            alpha = Mathf.Clamp01(SmoothEdge(-sd, aa) - SmoothEdge(-(sd + border), aa));
                            break;
                        default:
                            alpha = sd <= 0f ? 1f : Mathf.Exp(-Mathf.Pow(sd / glowBlur, 1.6f));
                            float edgeFade = Mathf.Clamp01(Mathf.Min(Mathf.Min(x, resolution - 1 - x),
                                Mathf.Min(y, resolution - 1 - y)) * 0.5f);
                            alpha *= edgeFade;
                            break;
                    }
                    if (alpha > 0.002f)
                        pixels[y * resolution + x] = new Color(lum, lum, lum, alpha);
                }
            }
            return CreateSprite(resolution, resolution, name, pixels);
        }

        /// <summary>점선 원 — 빈 칸 표시. <paramref name="dashes"/> 개의 점선이 둘레를 고르게 나눈다.</summary>
        public Sprite CreateDashedRingSprite(int resolution, float radius, float thickness, int dashes, string name)
        {
            var pixels = new Color32[resolution * resolution];
            float center = (resolution - 1) * 0.5f;
            float period = 2f * Mathf.PI * radius / Mathf.Max(1, dashes);
            float dash = period * 0.55f;
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Min(SmoothEdge(radius - d, 0.8f), SmoothEdge(d - (radius - thickness), 0.8f));
                    if (ring <= 0.001f)
                        continue;
                    float arc = (Mathf.Atan2(dy, dx) + Mathf.PI) * radius;
                    float m = Mathf.Repeat(arc, period);
                    float edge = m < dash ? Mathf.Min(m, dash - m) : -Mathf.Min(m - dash, period - m);
                    float alpha = ring * SmoothEdge(edge, 0.8f);
                    if (alpha > 0.002f)
                        pixels[y * resolution + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(resolution, resolution, name, pixels);
        }

        /// <summary>
        /// 점선 둥근 사각 테두리 — 빈 슬롯 칸 표시. 늘이면 점선 간격이 일그러지므로 9-슬라이스 없이 실제 표시 크기(px)의
        /// <paramref name="texelsPerPixel"/> 배 해상도로 만든다.
        /// </summary>
        public Sprite CreateDashedRoundedBorderSprite(float sizePx, float radiusPx, float thicknessPx, float periodPx,
            int texelsPerPixel, string name)
        {
            int k = Mathf.Max(1, texelsPerPixel);
            int size = Mathf.Max(8, Mathf.RoundToInt(sizePx * k));
            var pixels = new Color32[size * size];
            float half = sizePx * 0.5f;
            Vector2 boxHalf = new(half - 1f, half - 1f);
            float radius = Mathf.Min(radiusPx, half - 2f);
            float dash = periodPx * 0.55f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new((x + 0.5f) / k - half, (y + 0.5f) / k - half);
                    float sd = SdRoundedBox(p, boxHalf, radius);
                    float band = Mathf.Min(SmoothEdge(-sd, 0.6f), SmoothEdge(sd + thicknessPx, 0.6f));
                    if (band <= 0.001f)
                        continue;
                    // 가까운 변을 따라 잰 위치로 점선을 끊는다 — 변 가운데에서 대칭이 되도록 반 주기만큼 민다.
                    float along = Mathf.Abs(p.x) < Mathf.Abs(p.y) ? p.x : p.y;
                    float m = Mathf.Repeat(along + dash * 0.5f, periodPx);
                    float edge = m < dash ? Mathf.Min(m, dash - m) : -Mathf.Min(m - dash, periodPx - m);
                    float alpha = band * SmoothEdge(edge, 0.6f);
                    if (alpha > 0.002f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(size, size, name, pixels, FilterMode.Bilinear, 100f * k);
        }

        /// <summary>화면 전체에 늘여 까는 타원 비네트 — 가운데 <paramref name="centerAlpha"/>, 가장자리 1.</summary>
        public Sprite CreateRadialVignetteSprite(int resolution, float centerAlpha, string name)
        {
            var pixels = new Color32[resolution * resolution];
            float center = (resolution - 1) * 0.5f;
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float dx = (x - center) / center;
                    float dy = (y - center) / center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f;
                    float alpha = Mathf.Lerp(centerAlpha, 1f, Mathf.SmoothStep(0.05f, 0.95f, d));
                    pixels[y * resolution + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(resolution, resolution, name, pixels);
        }

        /// <summary>가운데가 조금 밝은 원판 — 휠 가운데 정보 패널.</summary>
        public Sprite CreateShadedDiscSprite(int resolution, string name)
        {
            var pixels = new Color32[resolution * resolution];
            float center = (resolution - 1) * 0.5f;
            float radius = center - 1f;
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = SmoothEdge(radius - d, 1.0f);
                    if (alpha <= 0.001f)
                        continue;
                    // 위쪽이 살짝 밝은 유리판 — 틴트하면 은은한 입체감이 남는다.
                    float lum = Mathf.Lerp(0.82f, 1f, Mathf.SmoothStep(-0.9f, 0.9f, dy / radius) * (1f - 0.35f * d / radius));
                    pixels[y * resolution + x] = new Color(lum, lum, lum, alpha);
                }
            }
            return CreateSprite(resolution, resolution, name, pixels);
        }

        private Sprite CreateCircularSprite(int resolution, float radius, float innerRadius, string name)
        {
            var pixels = new Color32[resolution * resolution];
            float center = (resolution - 1) * 0.5f;

            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = SmoothEdge(radius - dist, 1.15f);
                    if (innerRadius > 0f)
                        alpha = Mathf.Min(alpha, SmoothEdge(dist - innerRadius, 1.15f));
                    if (alpha > 0.001f)
                        pixels[y * resolution + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateSprite(resolution, resolution, name, pixels);
        }

        private Sprite CreateSprite(
            int width,
            int height,
            string name,
            Color32[] pixels,
            FilterMode filter = FilterMode.Bilinear,
            float pixelsPerUnit = 100f,
            Vector4 border = default)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = filter,
                wrapMode = TextureWrapMode.Clamp,
            };
            _resources.Add(texture);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f), pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            _resources.Add(sprite);
            return sprite;
        }

        private static float SmoothEdge(float signedInside, float width)
        {
            float t = Mathf.Clamp01((signedInside + width) / (2f * width));
            return t * t * (3f - 2f * t);
        }

        private static float SdRoundedBox(Vector2 p, Vector2 halfSize, float radius)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - halfSize + new Vector2(radius, radius);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f)
                + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - radius;
        }

        private static float SdTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
            Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Mathf.Max(1e-6f, Vector2.Dot(e0, e0)));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Mathf.Max(1e-6f, Vector2.Dot(e1, e1)));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Mathf.Max(1e-6f, Vector2.Dot(e2, e2)));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(
                Vector2.Min(
                    new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                    new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }

        private static float SdHeart(Vector2 p)
        {
            p.x = Mathf.Abs(p.x);
            if (p.y + p.x > 1f)
            {
                Vector2 d = p - new Vector2(0.25f, 0.75f);
                return Mathf.Sqrt(Vector2.Dot(d, d)) - 0.35355339f;
            }
            Vector2 d1 = p - new Vector2(0f, 1f);
            Vector2 d2 = p - Vector2.one * (0.5f * Mathf.Max(p.x + p.y, 0f));
            return Mathf.Sqrt(Mathf.Min(Vector2.Dot(d1, d1), Vector2.Dot(d2, d2))) * Mathf.Sign(p.x - p.y);
        }

        private static float SdFourPointStar(Vector2 p, float r)
        {
            float ax = Mathf.Abs(p.x) / Mathf.Max(0.01f, r);
            float ay = Mathf.Abs(p.y) / Mathf.Max(0.01f, r);
            float d = Mathf.Pow(ax, 0.58f) + Mathf.Pow(ay, 0.58f) - 1f;
            return d * r * 0.55f;
        }

        /// <summary>이 HUD가 만든 자원을 해제한다. 외부에서 받은 아이콘은 소유하지 않는다.</summary>
        public void Dispose()
        {
            // 스프라이트 → 텍스처 → Canvas 순서. 다른 HUD의 자원을 함께 해제하지 않는다.
            for (int i = _resources.Count - 1; i >= 0; i--)
            {
                Object resource = _resources[i];
                if (resource == null)
                    continue;
                if (Application.isPlaying)
                    Object.Destroy(resource);
                else
                    Object.DestroyImmediate(resource);
            }
            _resources.Clear();
        }
    }
}
