using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 카지노용 고해상도 2D 텍스처·스프라이트(트럼프 52장·카드 뒷면·슬롯 7종 심볼·연속 릴 스트립·포커 칩·9슬라이스 패널)를
    /// SDF 안티앨리어싱으로 절차 생성해 3D 테이블·슬롯 릴과 UGUI 오버레이가 공유한다.
    /// 생성한 모든 자원은 <see cref="Dispose"/> 에서 일괄 해제한다.
    /// </summary>
    public sealed partial class CasinoArtGenerator : IDisposable
    {
        public const int CardWidth = 256;
        public const int CardHeight = 356;
        public const int SymbolSize = 144;

        private readonly List<Object> _owned = new();
        private readonly Texture2D[] _cardTextures = new Texture2D[52];
        private readonly Sprite[] _cardSprites = new Sprite[52];
        private readonly Texture2D[] _symbolTextures = new Texture2D[SlotMachineRules.SymbolCount];
        private readonly Sprite[] _symbolSprites = new Sprite[SlotMachineRules.SymbolCount];
        private readonly Dictionary<int, Sprite> _chipSprites = new();

        private Texture2D _cardBackTexture;
        private Sprite _cardBackSprite;
        private Texture2D _reelStripTexture;
        private Texture2D _blackjackFeltTexture;
        private Sprite _roundedPanelSprite;
        private Sprite _roundedBorderSprite;
        private Sprite _circleSprite;

        public Texture2D GetCardBackTexture()
        {
            if (_cardBackTexture == null)
                BuildCardBack();
            return _cardBackTexture;
        }

        public Sprite GetCardBackSprite()
        {
            if (_cardBackSprite == null)
                BuildCardBack();
            return _cardBackSprite;
        }

        public Texture2D GetCardTexture(PlayingCard card)
        {
            int idx = card.ToByte();
            if (_cardTextures[idx] == null)
                BuildCard(card);
            return _cardTextures[idx];
        }

        public Sprite GetCardSprite(PlayingCard card)
        {
            int idx = card.ToByte();
            if (_cardSprites[idx] == null)
                BuildCard(card);
            return _cardSprites[idx];
        }

        public Texture2D GetSymbolTexture(SlotSymbol symbol)
        {
            int idx = (int)symbol;
            if (_symbolTextures[idx] == null)
                BuildSymbol(symbol);
            return _symbolTextures[idx];
        }

        public Sprite GetSymbolSprite(SlotSymbol symbol)
        {
            int idx = (int)symbol;
            if (_symbolSprites[idx] == null)
                BuildSymbol(symbol);
            return _symbolSprites[idx];
        }

        /// <summary>
        /// 7종 심볼을 세로로 이은 반복 릴 스트립(3D 릴 드럼과 2D UGUI RawImage 가 같은 텍스처를 UV 스크롤한다).
        /// 인덱스 <c>i</c> 심볼의 UV 세로 중앙은 <c>(i + 0.5f) / 7f</c> 다.
        /// </summary>
        public Texture2D GetReelStripTexture()
        {
            if (_reelStripTexture != null)
                return _reelStripTexture;

            int w = SymbolSize;
            int h = SymbolSize * SlotMachineRules.SymbolCount;
            var pixels = new Color32[w * h];
            for (int i = 0; i < SlotMachineRules.SymbolCount; i++)
            {
                Color32[] sym = RenderSymbolPixels((SlotSymbol)i, w, SymbolSize);
                Array.Copy(sym, 0, pixels, i * w * SymbolSize, w * SymbolSize);
            }

            _reelStripTexture = CreateTexture("T_Casino_ReelStrip", w, h, pixels, TextureWrapMode.Repeat);
            return _reelStripTexture;
        }

        /// <summary>카지노 칩 액면($1·$5·$10·$25·$50·$100)에 맞는 칩 스프라이트.</summary>
        public Sprite GetChipSprite(int denomination)
        {
            if (_chipSprites.TryGetValue(denomination, out Sprite cached) && cached != null)
                return cached;

            (Color outer, Color stripe, Color inner) = ChipColors(denomination);
            const int size = 96;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float rOuter = size * 0.46f;
            float rInner = size * 0.31f;
            float rRing = size * 0.35f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = SmoothEdge(rOuter - d, 1.4f);
                    if (alpha <= 0.001f)
                        continue;

                    float angle = Mathf.Atan2(dy, dx);
                    int sector = Mathf.FloorToInt(((angle + Mathf.PI) / (2f * Mathf.PI)) * 12f);
                    bool isStripe = (sector & 1) == 0 && d > rRing;
                    Color baseCol = isStripe ? stripe : outer;

                    // 입체 베벨 음영.
                    float light = 0.85f + 0.18f * (dy / Mathf.Max(1f, rOuter)) - 0.08f * (dx / Mathf.Max(1f, rOuter));
                    Color col = baseCol * light;

                    // 골드/화이트 링 테두리.
                    float ringBlend = SmoothEdge(1.9f - Mathf.Abs(d - rRing), 1.0f);
                    col = Color.Lerp(col, new Color(0.97f, 0.88f, 0.62f, 1f), ringBlend * 0.85f);

                    // 중앙 리세스 디스크.
                    float centerBlend = SmoothEdge(rInner - d, 1.3f);
                    Color centerCol = inner * (0.94f + 0.08f * (dy / Mathf.Max(1f, rInner)));
                    col = Color.Lerp(col, centerCol, centerBlend);

                    // 외곽 어두운 림.
                    float rim = SmoothEdge(d - (rOuter - 2.2f), 1.4f);
                    col = Color.Lerp(col, col * 0.55f, rim);
                    col.a = alpha;
                    pixels[y * size + x] = col;
                }
            }

            Texture2D tex = CreateTexture($"T_Casino_Chip_{denomination}", size, size, pixels, TextureWrapMode.Clamp);
            Sprite sprite = CreateSprite(tex, Vector4.zero);
            _chipSprites[denomination] = sprite;
            return sprite;
        }

        public static (Color Outer, Color Stripe, Color Inner) ChipColors(int denomination) => denomination switch
        {
            <= 1 => (new Color(0.88f, 0.87f, 0.84f), new Color(0.24f, 0.34f, 0.56f), new Color(0.95f, 0.94f, 0.91f)),
            <= 5 => (new Color(0.76f, 0.14f, 0.18f), new Color(0.95f, 0.92f, 0.84f), new Color(0.88f, 0.24f, 0.26f)),
            <= 10 => (new Color(0.12f, 0.36f, 0.72f), new Color(0.94f, 0.86f, 0.54f), new Color(0.18f, 0.45f, 0.82f)),
            <= 25 => (new Color(0.11f, 0.54f, 0.32f), new Color(0.95f, 0.89f, 0.62f), new Color(0.16f, 0.64f, 0.39f)),
            <= 50 => (new Color(0.14f, 0.14f, 0.17f), new Color(0.92f, 0.73f, 0.28f), new Color(0.22f, 0.22f, 0.26f)),
            _ => (new Color(0.82f, 0.61f, 0.16f), new Color(0.98f, 0.94f, 0.76f), new Color(0.91f, 0.72f, 0.24f)),
        };

        /// <summary>안티앨리어싱 9-슬라이스 둥근 사각형 패널 스프라이트.</summary>
        public Sprite GetRoundedPanelSprite()
        {
            if (_roundedPanelSprite != null)
                return _roundedPanelSprite;

            const int size = 64;
            const float radius = 14f;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            Vector2 boxHalf = new(half - 1.5f, half - 1.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - half, y - half), boxHalf, radius);
                    float a = SmoothEdge(-sd, 1.3f);
                    if (a > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            Texture2D tex = CreateTexture("T_Casino_RoundedPanel", size, size, pixels, TextureWrapMode.Clamp);
            _roundedPanelSprite = CreateSprite(tex, new Vector4(18f, 18f, 18f, 18f));
            return _roundedPanelSprite;
        }

        /// <summary>안티앨리어싱 9-슬라이스 둥근 테두리 프레임 스프라이트.</summary>
        public Sprite GetRoundedBorderSprite()
        {
            if (_roundedBorderSprite != null)
                return _roundedBorderSprite;

            const int size = 64;
            const float radius = 14f;
            const float thickness = 2.6f;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            Vector2 boxHalf = new(half - 1.5f, half - 1.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - half, y - half), boxHalf, radius);
                    float outer = SmoothEdge(-sd, 1.2f);
                    float inner = SmoothEdge(-(sd + thickness), 1.2f);
                    float a = Mathf.Clamp01(outer - inner);
                    if (a > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            Texture2D tex = CreateTexture("T_Casino_RoundedBorder", size, size, pixels, TextureWrapMode.Clamp);
            _roundedBorderSprite = CreateSprite(tex, new Vector4(18f, 18f, 18f, 18f));
            return _roundedBorderSprite;
        }

        public Sprite GetCircleSprite()
        {
            if (_circleSprite != null)
                return _circleSprite;
            const int size = 64;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float r = half - 1.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    float a = SmoothEdge(r - d, 1.3f);
                    if (a > 0.001f)
                        pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Texture2D tex = CreateTexture("T_Casino_Circle", size, size, pixels, TextureWrapMode.Clamp);
            _circleSprite = CreateSprite(tex, Vector4.zero);
            return _circleSprite;
        }

        /// <summary>
        /// 3D 블랙잭 반달 테이블 내부에 딱 맞게 얹히는 고해상도 D형 에메랄드 벨벳 펠트 매트 텍스처(1024×512).
        /// 구형 장식용 흰 카드들을 깔끔하게 덮고 4좌석 골드 베팅 서클과 카지노 아크 라인을 표시한다.
        /// UV 매핑: x ∈ [-0.88, +0.88], z ∈ [-0.36, +0.40] (u=0.5 → x=0, v=0 → z=-0.36 딜러쪽, v=1 → z=+0.40 플레이어쪽).
        /// </summary>
        public Texture2D GetBlackjackFeltTexture()
        {
            if (_blackjackFeltTexture != null)
                return _blackjackFeltTexture;

            const int w = 1024;
            const int h = 512;
            var buf = new Color[w * h];

            Color feltCenter = new(0.055f, 0.34f, 0.21f, 1f);
            Color feltMid = new(0.032f, 0.25f, 0.155f, 1f);
            Color feltEdge = new(0.018f, 0.16f, 0.10f, 1f);
            Color gold = new(0.92f, 0.76f, 0.35f, 0.92f);
            Color goldSoft = new(0.86f, 0.70f, 0.30f, 0.55f);

            // 반달 D형 경계: 상단(v=0, 딜러쪽 z=-0.36)은 직선, 하단(v=1, 플레이어쪽 z=+0.40)은 타원 아크.
            for (int y = 0; y < h; y++)
            {
                float v = (float)y / (h - 1);          // 0 (딜러 z=-0.36) .. 1 (플레이어 z=+0.40)
                float wz = Mathf.Lerp(-0.36f, 0.40f, v);
                for (int x = 0; x < w; x++)
                {
                    float u = (float)x / (w - 1);      // 0 (x=+0.88) .. 1 (x=-0.88)
                    float wx = Mathf.Lerp(0.88f, -0.88f, u);

                    // 타원 아크 판정: 중심 (0, -0.36), 가로 반경 0.87, 세로 반경 0.745.
                    float ex = wx / 0.87f;
                    float ez = Mathf.Max(0f, wz + 0.36f) / 0.745f;
                    float ellip = Mathf.Sqrt(ex * ex + ez * ez);
                    float edgeDist = 1f - ellip;
                    float backDist = (wz + 0.355f) / 0.04f;
                    float alpha = SmoothEdge(edgeDist * 140f, 2.2f) * SmoothEdge(backDist * 20f, 1.5f);
                    if (alpha <= 0.001f)
                        continue;

                    // 미세 벨벳 직조 노이즈 + 중앙 스포트라이트 그라데이션.
                    int hash = (x * 73856093) ^ (y * 19349663);
                    float grain = ((hash & 255) / 255f - 0.5f) * 0.025f;
                    float rad = Mathf.Clamp01(ellip);
                    Color col = Color.Lerp(feltCenter, feltMid, Mathf.SmoothStep(0f, 0.72f, rad));
                    col = Color.Lerp(col, feltEdge, Mathf.SmoothStep(0.68f, 1f, rad));
                    col.r = Mathf.Clamp01(col.r + grain);
                    col.g = Mathf.Clamp01(col.g + grain);
                    col.b = Mathf.Clamp01(col.b + grain);

                    // 외곽 안쪽 골드 테두리 라인.
                    float rimLine = SmoothEdge(0.012f - Mathf.Abs(ellip - 0.945f), 0.005f);
                    col = Color.Lerp(col, goldSoft, rimLine * 0.7f);

                    // 중앙 이중 골드 카지노 아크 (INSURANCE PAYS 2 TO 1 띠).
                    float arcR = Mathf.Sqrt((wx / 0.62f) * (wx / 0.62f) + ((wz + 0.36f) / 0.43f) * ((wz + 0.36f) / 0.43f));
                    float arcOuter = SmoothEdge(0.014f - Mathf.Abs(arcR - 0.88f), 0.006f);
                    float arcInner = SmoothEdge(0.014f - Mathf.Abs(arcR - 0.76f), 0.006f);
                    float arcBand = (arcR > 0.76f && arcR < 0.88f && wz > -0.32f) ? 0.14f : 0f;
                    col = Color.Lerp(col, new Color(0.02f, 0.16f, 0.10f, 1f), arcBand);
                    col = Color.Lerp(col, gold, Mathf.Max(arcOuter, arcInner) * 0.82f);

                    col.a = alpha;
                    buf[y * w + x] = col;
                }
            }

            // 4좌석 골드 베팅 서클 (Seat 0: 중앙, Seat 1: 좌측, Seat 2: 우측, Seat 3: 좌측 끝).
            Vector2[] betSpots =
            {
                new(0.00f, 0.255f),
                new(0.43f, 0.195f),
                new(-0.43f, 0.195f),
                new(0.67f, 0.020f),
            };
            for (int i = 0; i < betSpots.Length; i++)
            {
                float px = Mathf.InverseLerp(0.88f, -0.88f, betSpots[i].x) * (w - 1);
                float py = Mathf.InverseLerp(-0.36f, 0.40f, betSpots[i].y) * (h - 1);
                DrawCircleRing(buf, w, h, new Vector2(px, py), 34f, 4.2f, gold);
                DrawCircleRing(buf, w, h, new Vector2(px, py), 26f, 1.8f, goldSoft);
            }

            var pixels = new Color32[buf.Length];
            for (int i = 0; i < buf.Length; i++)
                pixels[i] = buf[i];

            _blackjackFeltTexture = CreateTexture("T_Casino_BlackjackFelt", w, h, pixels, TextureWrapMode.Clamp);
            return _blackjackFeltTexture;
        }

        public void Dispose()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                Object obj = _owned[i];
                if (obj == null)
                    continue;
                if (Application.isPlaying)
                    Object.Destroy(obj);
                else
                    Object.DestroyImmediate(obj);
            }
            _owned.Clear();
            Array.Clear(_cardTextures, 0, _cardTextures.Length);
            Array.Clear(_cardSprites, 0, _cardSprites.Length);
            Array.Clear(_symbolTextures, 0, _symbolTextures.Length);
            Array.Clear(_symbolSprites, 0, _symbolSprites.Length);
            _chipSprites.Clear();
            _cardBackTexture = null;
            _cardBackSprite = null;
            _reelStripTexture = null;
            _blackjackFeltTexture = null;
            _roundedPanelSprite = null;
            _roundedBorderSprite = null;
            _circleSprite = null;
            DisposeRouletteRaceArt();
        }

        // ───────────────────────── 트럼프 카드 52장 + 뒷면 ─────────────────────────

        private void BuildCardBack()
        {
            var pixels = new Color32[CardWidth * CardHeight];
            Color ivory = new(0.96f, 0.94f, 0.89f, 1f);
            Color crimson = new(0.46f, 0.06f, 0.11f, 1f);
            Color crimsonLight = new(0.64f, 0.11f, 0.18f, 1f);
            Color gold = new(0.92f, 0.76f, 0.36f, 1f);
            Color darkEdge = new(0.10f, 0.09f, 0.09f, 1f);

            float cx = (CardWidth - 1) * 0.5f;
            float cy = (CardHeight - 1) * 0.5f;

            for (int y = 0; y < CardHeight; y++)
            {
                for (int x = 0; x < CardWidth; x++)
                {
                    Vector2 p = new(x - cx, y - cy);
                    float sdOuter = SdRoundedBox(p, new Vector2(cx - 3f, cy - 3f), 18f);
                    float alpha = SmoothEdge(-sdOuter, 1.5f);
                    if (alpha <= 0.001f)
                        continue;

                    Color col = ivory;
                    float edgeBorder = SmoothEdge(sdOuter + 3.4f, 1.2f);
                    col = Color.Lerp(col, darkEdge, edgeBorder * 0.65f);

                    float sdInner = SdRoundedBox(p, new Vector2(cx - 17f, cy - 17f), 10f);
                    float inCrimson = SmoothEdge(-sdInner, 1.4f);
                    if (inCrimson > 0.001f)
                    {
                        float u = Mathf.Abs(((x + y) % 24) - 12f);
                        float v = Mathf.Abs(((x - y + 1024) % 24) - 12f);
                        float lattice = SmoothEdge(1.8f - Mathf.Min(u, v), 1.0f);
                        float radial = Mathf.Clamp01(1f - p.magnitude / (cy * 1.15f));
                        Color back = Color.Lerp(crimson, crimsonLight, radial * 0.65f);
                        back = Color.Lerp(back, gold * 0.85f, lattice * 0.32f);

                        float goldFrame = SmoothEdge(2.4f - Mathf.Abs(sdInner + 5f), 1.1f);
                        back = Color.Lerp(back, gold, goldFrame * 0.9f);

                        float dMedallion = SdDiamond(p, new Vector2(44f, 64f));
                        float mFill = SmoothEdge(-dMedallion, 1.4f);
                        float mRing = SmoothEdge(3.0f - Mathf.Abs(dMedallion), 1.2f);
                        back = Color.Lerp(back, new Color(0.30f, 0.04f, 0.08f, 1f), mFill * 0.88f);
                        back = Color.Lerp(back, gold, mRing);

                        float dInnerStar = SdDiamond(p, new Vector2(18f, 28f));
                        back = Color.Lerp(back, gold, SmoothEdge(-dInnerStar, 1.2f) * 0.95f);

                        col = Color.Lerp(col, back, inCrimson);
                    }

                    col.a = alpha;
                    pixels[y * CardWidth + x] = col;
                }
            }

            _cardBackTexture = CreateTexture("T_Casino_CardBack", CardWidth, CardHeight, pixels, TextureWrapMode.Clamp);
            _cardBackSprite = CreateSprite(_cardBackTexture, Vector4.zero);
        }

        private void BuildCard(PlayingCard card)
        {
            var buf = new Color[CardWidth * CardHeight];
            Color ivoryTop = new(0.995f, 0.99f, 0.97f, 1f);
            Color ivoryBot = new(0.95f, 0.93f, 0.89f, 1f);
            Color borderCol = new(0.22f, 0.20f, 0.18f, 1f);
            Color ink = card.IsRed ? new Color(0.84f, 0.09f, 0.14f, 1f) : new Color(0.07f, 0.08f, 0.11f, 1f);
            Color gold = new(0.84f, 0.65f, 0.22f, 1f);
            Color courtBg = card.IsRed ? new Color(0.97f, 0.91f, 0.89f, 1f) : new Color(0.91f, 0.93f, 0.97f, 1f);

            float cx = (CardWidth - 1) * 0.5f;
            float cy = (CardHeight - 1) * 0.5f;

            for (int y = 0; y < CardHeight; y++)
            {
                float t = (float)y / (CardHeight - 1);
                Color paper = Color.Lerp(ivoryBot, ivoryTop, t);
                for (int x = 0; x < CardWidth; x++)
                {
                    Vector2 p = new(x - cx, y - cy);
                    float sd = SdRoundedBox(p, new Vector2(cx - 3f, cy - 3f), 18f);
                    float alpha = SmoothEdge(-sd, 1.5f);
                    if (alpha <= 0.001f)
                        continue;

                    // 겹친 3D 카드끼리 경계가 선명히 떨어지도록 또렷한 외곽선.
                    float rim = SmoothEdge(sd + 3.6f, 1.2f);
                    Color col = Color.Lerp(paper, borderCol, rim * 0.82f);
                    col.a = alpha;
                    buf[y * CardWidth + x] = col;
                }
            }

            // 3D 테이블 시점에서 한눈에 읽히는 점보 인덱스(Jumbo-Index) 좌상단 대형 랭크 + 무늬.
            float rankX = card.Rank == CardRank.Ten ? 54f : 48f;
            DrawRankText(buf, CardWidth, CardHeight, card.RankLabel, rankX, CardHeight - 54f, 64f, ink, inverted: false);
            DrawSuitPip(buf, CardWidth, CardHeight, card.Suit, new Vector2(48f, CardHeight - 118f), 22f, ink, inverted: false);

            // 우하단 180° 보조 인덱스.
            float invX = card.Rank == CardRank.Ten ? CardWidth - 46f : CardWidth - 40f;
            DrawRankText(buf, CardWidth, CardHeight, card.RankLabel, invX, 42f, 40f, ink, inverted: true);
            DrawSuitPip(buf, CardWidth, CardHeight, card.Suit, new Vector2(CardWidth - 40f, 84f), 14f, ink, inverted: true);

            // 중앙 고시인성 아트워크(우측 중앙 영역에 크게 배치해 좌상단 점보 인덱스와 충돌하지 않음).
            Vector2 artCenter = new(cx + 16f, cy - 10f);
            if (card.Rank == CardRank.Ace)
            {
                if (card.Suit == CardSuit.Spades)
                {
                    DrawCircleRing(buf, CardWidth, CardHeight, artCenter, 72f, 4f, gold);
                    DrawCircleRing(buf, CardWidth, CardHeight, artCenter, 62f, 2f, gold * 0.85f);
                }
                else
                {
                    DrawCircleRing(buf, CardWidth, CardHeight, artCenter, 66f, 2.6f, new Color(gold.r, gold.g, gold.b, 0.45f));
                }
                DrawSuitPip(buf, CardWidth, CardHeight, card.Suit, artCenter, 54f, ink, inverted: false);
            }
            else if (card.Rank >= CardRank.Jack)
            {
                DrawFilledRoundedBox(buf, CardWidth, CardHeight, artCenter, new Vector2(64f, 102f), 10f, courtBg);
                DrawStrokeRoundedBox(buf, CardWidth, CardHeight, artCenter, new Vector2(64f, 102f), 10f, 3.6f, gold);
                DrawCrown(buf, CardWidth, CardHeight, artCenter + new Vector2(0f, 54f), 36f, gold, ink, card.Rank);
                DrawSuitPip(buf, CardWidth, CardHeight, card.Suit, artCenter - new Vector2(0f, 8f), 42f, ink, inverted: false);
            }
            else
            {
                // 숫자 카드(2~10): 중앙에 큰 무늬 + 선명한 보조 핍으로 3D 거리에서도 즉시 판독.
                DrawSuitPip(buf, CardWidth, CardHeight, card.Suit, artCenter, 50f, new Color(ink.r, ink.g, ink.b, 0.92f), inverted: false);
                DrawCircleRing(buf, CardWidth, CardHeight, artCenter, 68f, 2.2f, new Color(ink.r, ink.g, ink.b, 0.14f));
            }

            var pixels = new Color32[buf.Length];
            for (int i = 0; i < buf.Length; i++)
                pixels[i] = buf[i];

            int idx = card.ToByte();
            _cardTextures[idx] = CreateTexture($"T_Casino_Card_{card.Suit}_{card.Rank}", CardWidth, CardHeight, pixels, TextureWrapMode.Clamp);
            _cardSprites[idx] = CreateSprite(_cardTextures[idx], Vector4.zero);
        }

        // ───────────────────────── 슬롯 7종 심볼 ─────────────────────────

        private void BuildSymbol(SlotSymbol symbol)
        {
            Color32[] pixels = RenderSymbolPixels(symbol, SymbolSize, SymbolSize);
            int idx = (int)symbol;
            _symbolTextures[idx] = CreateTexture($"T_Casino_Slot_{symbol}", SymbolSize, SymbolSize, pixels, TextureWrapMode.Clamp);
            _symbolSprites[idx] = CreateSprite(_symbolTextures[idx], Vector4.zero);
        }

        private static Color32[] RenderSymbolPixels(SlotSymbol symbol, int w, int h)
        {
            var buf = new Color[w * h];
            // 크림-아이보리 드럼 바탕 + 미세한 상하 원통 명암 + 좌우 경계 라인.
            for (int y = 0; y < h; y++)
            {
                float v = (float)y / (h - 1);
                float cyl = 0.88f + 0.12f * Mathf.Sin(v * Mathf.PI);
                for (int x = 0; x < w; x++)
                {
                    Color bg = new Color(0.97f, 0.95f, 0.90f, 1f) * cyl;
                    if (y < 2 || y >= h - 2)
                        bg = Color.Lerp(bg, new Color(0.68f, 0.58f, 0.36f, 1f), 0.55f);
                    if (x < 3 || x >= w - 3)
                        bg *= 0.84f;
                    bg.a = 1f;
                    buf[y * w + x] = bg;
                }
            }

            Vector2 c = new((w - 1) * 0.5f, (h - 1) * 0.5f);
            switch (symbol)
            {
                case SlotSymbol.Cherry:
                    DrawCherrySymbol(buf, w, h, c);
                    break;
                case SlotSymbol.Clover:
                    DrawCloverSymbol(buf, w, h, c);
                    break;
                case SlotSymbol.Bar:
                    DrawBarSymbol(buf, w, h, c);
                    break;
                case SlotSymbol.Bell:
                    DrawBellSymbol(buf, w, h, c);
                    break;
                case SlotSymbol.Mole:
                    DrawMoleWildSymbol(buf, w, h, c);
                    break;
                case SlotSymbol.Diamond:
                    DrawDiamondSymbol(buf, w, h, c);
                    break;
                case SlotSymbol.Seven:
                    DrawSevenSymbol(buf, w, h, c);
                    break;
            }

            var pixels = new Color32[buf.Length];
            for (int i = 0; i < buf.Length; i++)
                pixels[i] = buf[i];
            return pixels;
        }

        private static void DrawCherrySymbol(Color[] buf, int w, int h, Vector2 c)
        {
            Color stem = new(0.18f, 0.48f, 0.16f, 1f);
            Color leaf = new(0.16f, 0.66f, 0.24f, 1f);
            Color ruby = new(0.84f, 0.08f, 0.14f, 1f);
            Color rubyDark = new(0.45f, 0.02f, 0.06f, 1f);
            Color spec = new(1f, 0.86f, 0.88f, 0.9f);

            Vector2 top = c + new Vector2(4f, 40f);
            Vector2 leftC = c + new Vector2(-22f, -20f);
            Vector2 rightC = c + new Vector2(22f, -26f);

            DrawSegment(buf, w, h, leftC + new Vector2(3f, 16f), top, 3.2f, stem);
            DrawSegment(buf, w, h, rightC + new Vector2(-2f, 16f), top, 3.2f, stem);
            DrawEllipse(buf, w, h, top + new Vector2(18f, -6f), 19f, 9f, -0.35f, leaf);

            DrawShadedSphere(buf, w, h, leftC, 22f, ruby, rubyDark, spec);
            DrawShadedSphere(buf, w, h, rightC, 22f, ruby, rubyDark, spec);
        }

        private static void DrawCloverSymbol(Color[] buf, int w, int h, Vector2 c)
        {
            Color green = new(0.10f, 0.62f, 0.26f, 1f);
            Color greenDark = new(0.04f, 0.34f, 0.14f, 1f);
            Color gold = new(0.92f, 0.78f, 0.30f, 1f);

            DrawSegment(buf, w, h, c + new Vector2(0f, -6f), c + new Vector2(-8f, -44f), 4.5f, greenDark);
            Vector2[] offsets =
            {
                new(-18f, 18f), new(18f, 18f), new(-18f, -14f), new(18f, -14f),
            };
            foreach (Vector2 off in offsets)
                DrawShadedSphere(buf, w, h, c + off, 21f, green, greenDark, new Color(0.62f, 0.98f, 0.68f, 0.65f));
            DrawShadedSphere(buf, w, h, c + new Vector2(0f, 2f), 9f, gold, new Color(0.55f, 0.40f, 0.08f, 1f), Color.white);
        }

        private static void DrawBarSymbol(Color[] buf, int w, int h, Vector2 c)
        {
            Color gold = new(0.92f, 0.72f, 0.24f, 1f);
            Color plaque = new(0.11f, 0.11f, 0.15f, 1f);
            Color brightGold = new(1f, 0.89f, 0.48f, 1f);

            // 3단 BAR 바 스택.
            for (int row = -1; row <= 1; row++)
            {
                Vector2 rc = c + new Vector2(0f, row * 32f);
                DrawFilledRoundedBox(buf, w, h, rc, new Vector2(52f, 13f), 5f, gold);
                DrawFilledRoundedBox(buf, w, h, rc, new Vector2(48f, 9.5f), 3.5f, plaque);
                DrawSimpleWord(buf, w, h, "BAR", rc.x, rc.y, 13f, brightGold);
            }
        }

        private static void DrawBellSymbol(Color[] buf, int w, int h, Vector2 c)
        {
            Color gold = new(0.96f, 0.75f, 0.18f, 1f);
            Color goldDark = new(0.58f, 0.38f, 0.04f, 1f);
            Color hi = new(1f, 0.97f, 0.76f, 0.92f);

            // 종 몸통 (상단 돔 + 하단 플레어).
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x - c.x;
                    float dy = y - c.y;
                    if (dy < -32f || dy > 36f)
                        continue;
                    float normY = (dy + 32f) / 68f; // 0 bottom .. 1 top
                    float halfW = normY > 0.7f
                        ? Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((normY - 0.7f) / 0.3f, 2f))) * 26f
                        : Mathf.Lerp(40f, 26f, Mathf.Pow(normY / 0.7f, 0.65f));
                    float a = SmoothEdge(halfW - Mathf.Abs(dx), 1.4f);
                    if (a <= 0.001f)
                        continue;

                    float nx = dx / Mathf.Max(1f, halfW);
                    float shine = Mathf.Exp(-Mathf.Pow((nx + 0.32f) * 3.5f, 2f));
                    Color col = Color.Lerp(goldDark, gold, 0.35f + 0.65f * (1f - Mathf.Abs(nx) * 0.75f));
                    col = Color.Lerp(col, hi, shine * 0.65f);
                    BlendPixel(buf, y * w + x, col, a);
                }
            }

            // 하단 림과 종추.
            DrawFilledRoundedBox(buf, w, h, c + new Vector2(0f, -31f), new Vector2(43f, 6f), 4f, gold);
            DrawShadedSphere(buf, w, h, c + new Vector2(0f, -40f), 9.5f, gold, goldDark, hi);
            DrawShadedSphere(buf, w, h, c + new Vector2(0f, 40f), 7f, gold, goldDark, hi);
        }

        private static void DrawMoleWildSymbol(Color[] buf, int w, int h, Vector2 c)
        {
            // GhostHunter 마스코트 두더지 WILD 메달 — 골드 코인 + 광부 헬멧 + 시안 헤드라이트 빛!
            Color gold = new(0.97f, 0.76f, 0.20f, 1f);
            Color goldDark = new(0.55f, 0.35f, 0.05f, 1f);
            Color fur = new(0.32f, 0.22f, 0.16f, 1f);
            Color furDark = new(0.18f, 0.11f, 0.08f, 1f);
            Color snout = new(0.95f, 0.74f, 0.64f, 1f);
            Color helmet = new(0.96f, 0.68f, 0.12f, 1f);
            Color lampCyan = new(0.45f, 0.98f, 1f, 1f);

            DrawShadedSphere(buf, w, h, c, 54f, gold, goldDark, new Color(1f, 0.96f, 0.72f, 0.65f));
            DrawShadedSphere(buf, w, h, c, 46f, new Color(0.12f, 0.18f, 0.26f, 1f), new Color(0.06f, 0.08f, 0.14f, 1f), new Color(0.3f, 0.5f, 0.7f, 0.2f));
            DrawShadedSphere(buf, w, h, c + new Vector2(0f, -4f), 27f, fur, furDark, new Color(0.55f, 0.42f, 0.32f, 0.35f));
            // 주둥이와 분홍 코.
            DrawEllipse(buf, w, h, c + new Vector2(0f, -12f), 15f, 10f, 0f, snout);
            DrawShadedSphere(buf, w, h, c + new Vector2(0f, -8f), 5.5f, new Color(0.92f, 0.35f, 0.42f, 1f), new Color(0.55f, 0.12f, 0.20f, 1f), Color.white);
            // 눈.
            DrawShadedSphere(buf, w, h, c + new Vector2(-11f, 3f), 4.2f, new Color(0.06f, 0.06f, 0.08f, 1f), Color.black, Color.white);
            DrawShadedSphere(buf, w, h, c + new Vector2(11f, 3f), 4.2f, new Color(0.06f, 0.06f, 0.08f, 1f), Color.black, Color.white);
            // 광부 헬멧 + 빛나는 헤드라이트.
            DrawEllipse(buf, w, h, c + new Vector2(0f, 22f), 26f, 13f, 0f, helmet);
            DrawFilledRoundedBox(buf, w, h, c + new Vector2(0f, 15f), new Vector2(30f, 3.5f), 2f, goldDark);
            DrawShadedSphere(buf, w, h, c + new Vector2(0f, 23f), 8.5f, lampCyan, new Color(0.08f, 0.55f, 0.75f, 1f), Color.white);
            // 하단 WILD 리본.
            DrawFilledRoundedBox(buf, w, h, c + new Vector2(0f, -38f), new Vector2(36f, 11f), 5f, new Color(0.75f, 0.10f, 0.16f, 1f));
            DrawStrokeRoundedBox(buf, w, h, c + new Vector2(0f, -38f), new Vector2(36f, 11f), 5f, 1.8f, gold);
            DrawSimpleWord(buf, w, h, "WILD", c.x, c.y - 38f, 10f, Color.white);
        }

        private static void DrawDiamondSymbol(Color[] buf, int w, int h, Vector2 c)
        {
            Color cyanLight = new(0.68f, 0.96f, 1f, 1f);
            Color cyanMid = new(0.16f, 0.72f, 0.96f, 1f);
            Color cyanDeep = new(0.05f, 0.34f, 0.68f, 1f);

            // 브릴리언트 컷 다이아몬드(위 크라운 + 아래 파빌리온).
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x - c.x;
                    float dy = y - c.y;
                    if (dy < -44f || dy > 36f)
                        continue;

                    float halfW = dy >= 12f
                        ? Mathf.Lerp(48f, 28f, (dy - 12f) / 24f)
                        : Mathf.Lerp(0f, 48f, (dy + 44f) / 56f);
                    float a = SmoothEdge(halfW - Mathf.Abs(dx), 1.3f);
                    if (a <= 0.001f)
                        continue;

                    // 패싯 면 분할.
                    Color col;
                    if (dy >= 12f)
                        col = Mathf.Abs(dx) < 16f ? cyanLight : Color.Lerp(cyanMid, cyanLight, 0.45f);
                    else
                        col = Mathf.Abs(dx) < (dy + 44f) * 0.34f ? cyanMid : (dx < 0 ? cyanLight * 0.92f : cyanDeep);

                    // 패싯 하이라이트 선.
                    float beltLine = SmoothEdge(1.3f - Mathf.Abs(dy - 12f), 0.8f);
                    col = Color.Lerp(col, Color.white, beltLine * 0.75f);
                    BlendPixel(buf, y * w + x, col, a);
                }
            }

            // 반짝임 십자 스파클.
            Vector2 sp = c + new Vector2(-22f, 26f);
            DrawSegment(buf, w, h, sp + new Vector2(-10f, 0f), sp + new Vector2(10f, 0f), 1.8f, Color.white);
            DrawSegment(buf, w, h, sp + new Vector2(0f, -10f), sp + new Vector2(0f, 10f), 1.8f, Color.white);
        }

        private static void DrawSevenSymbol(Color[] buf, int w, int h, Vector2 c)
        {
            Color gold = new(1f, 0.82f, 0.24f, 1f);
            Color crimson = new(0.88f, 0.08f, 0.14f, 1f);
            Color crimsonDeep = new(0.52f, 0.02f, 0.06f, 1f);

            // 황금 후광 링.
            DrawCircleRing(buf, w, h, c, 54f, 3.2f, new Color(gold.r, gold.g, gold.b, 0.7f));

            // 굵은 럭키 7 — 골드 외곽선 후 크림슨 채움 + 내부 광택.
            Vector2 topL = c + new Vector2(-34f, 36f);
            Vector2 topR = c + new Vector2(34f, 36f);
            Vector2 bot = c + new Vector2(-12f, -42f);
            Vector2 barL = c + new Vector2(-16f, 0f);
            Vector2 barR = c + new Vector2(20f, 0f);

            DrawSegment(buf, w, h, topL, topR, 14f, gold);
            DrawSegment(buf, w, h, topR, bot, 15f, gold);
            DrawSegment(buf, w, h, barL, barR, 9f, gold);

            DrawSegment(buf, w, h, topL + new Vector2(2f, 0f), topR + new Vector2(-2f, 0f), 9.5f, crimson);
            DrawSegment(buf, w, h, topR + new Vector2(-1f, -1f), bot + new Vector2(0f, 2f), 10.5f, crimson);
            DrawSegment(buf, w, h, topR + new Vector2(-3f, -12f), bot + new Vector2(4f, 2f), 4f, crimsonDeep);
            DrawSegment(buf, w, h, topL + new Vector2(4f, 3f), topR + new Vector2(-6f, 3f), 2.5f, new Color(1f, 0.84f, 0.72f, 0.75f));
            DrawSegment(buf, w, h, barL + new Vector2(2f, 0f), barR + new Vector2(-2f, 0f), 5.5f, crimson);
        }

        // ───────────────────────── SDF·글리프 헬퍼 ─────────────────────────

        private static void DrawSuitPip(Color[] buf, int w, int h, CardSuit suit, Vector2 center, float size, Color color, bool inverted)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - size * 1.4f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(center.x + size * 1.4f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - size * 1.4f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(center.y + size * 1.4f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = (new Vector2(x, y) - center) / size;
                    if (inverted)
                        p = -p;

                    float sd = suit switch
                    {
                        CardSuit.Diamonds => SdDiamond(p, new Vector2(0.76f, 1.0f)),
                        CardSuit.Hearts => SdHeart(p),
                        CardSuit.Spades => SdSpade(p),
                        CardSuit.Clubs => SdClub(p),
                        _ => 1f,
                    };
                    float a = SmoothEdge(-sd * size, 1.2f);
                    if (a > 0.001f)
                        BlendPixel(buf, y * w + x, color, a);
                }
            }
        }

        private static float SdDiamond(Vector2 p, Vector2 r)
        {
            float d = Mathf.Abs(p.x) / r.x + Mathf.Abs(p.y) / r.y - 1f;
            return d * Mathf.Min(r.x, r.y) * 0.707f;
        }

        private static float SdHeart(Vector2 p)
        {
            p.x = Mathf.Abs(p.x);
            p.y += 0.15f;
            // 상단 둥근 두 로브 + 하단 V 끝.
            float lobe = (p - new Vector2(0.42f, 0.38f)).magnitude - 0.46f;
            float tip = p.x * 0.78f - p.y * 0.62f - 0.56f;
            float cutTop = p.y - 0.38f;
            float bottomTri = Mathf.Max(tip, cutTop);
            float cutBot = -p.y - 0.85f;
            return Mathf.Min(lobe, Mathf.Max(bottomTri, cutBot));
        }

        private static float SdSpade(Vector2 p)
        {
            float body = SdHeart(new Vector2(p.x, -p.y - 0.10f));
            float stem = SdRoundedBox(p - new Vector2(0f, -0.78f), new Vector2(0.16f, 0.24f), 0.05f);
            float baseFoot = SdRoundedBox(p - new Vector2(0f, -0.95f), new Vector2(0.36f, 0.09f), 0.04f);
            return Mathf.Min(body, Mathf.Min(stem, baseFoot));
        }

        private static float SdClub(Vector2 p)
        {
            float top = (p - new Vector2(0f, 0.42f)).magnitude - 0.40f;
            float side = (new Vector2(Mathf.Abs(p.x), p.y) - new Vector2(0.42f, -0.06f)).magnitude - 0.38f;
            float stem = SdRoundedBox(p - new Vector2(0f, -0.64f), new Vector2(0.14f, 0.34f), 0.04f);
            float foot = SdRoundedBox(p - new Vector2(0f, -0.92f), new Vector2(0.36f, 0.09f), 0.04f);
            return Mathf.Min(Mathf.Min(top, side), Mathf.Min(stem, foot));
        }

        private static void DrawCrown(Color[] buf, int w, int h, Vector2 c, float size, Color gold, Color jewel, CardRank rank)
        {
            float halfW = size * 0.95f;
            float botY = c.y - size * 0.32f;
            float topY = c.y + size * 0.42f;
            DrawFilledRoundedBox(buf, w, h, new Vector2(c.x, botY), new Vector2(halfW, size * 0.18f), 2f, gold);
            DrawSegment(buf, w, h, new Vector2(c.x - halfW * 0.85f, botY), new Vector2(c.x - halfW * 0.95f, topY * 0.96f), 2.8f, gold);
            DrawSegment(buf, w, h, new Vector2(c.x + halfW * 0.85f, botY), new Vector2(c.x + halfW * 0.95f, topY * 0.96f), 2.8f, gold);
            DrawSegment(buf, w, h, new Vector2(c.x, botY), new Vector2(c.x, topY + (rank == CardRank.King ? 4f : 1f)), 3.2f, gold);
            DrawSegment(buf, w, h, new Vector2(c.x - halfW * 0.95f, topY * 0.96f), new Vector2(c.x - halfW * 0.4f, botY + 3f), 2.6f, gold);
            DrawSegment(buf, w, h, new Vector2(c.x + halfW * 0.95f, topY * 0.96f), new Vector2(c.x + halfW * 0.4f, botY + 3f), 2.6f, gold);
            DrawShadedSphere(buf, w, h, new Vector2(c.x, botY), size * 0.14f, jewel, jewel * 0.5f, Color.white);
        }

        private static void DrawRankText(Color[] buf, int w, int h, string text, float cx, float cy, float height, Color color, bool inverted)
        {
            if (text.Length == 1)
            {
                DrawGlyph(buf, w, h, text[0], cx, cy, height * 0.58f, height, color, inverted);
                return;
            }
            // "10" 두 글자 배치.
            float step = height * 0.44f;
            float sign = inverted ? -1f : 1f;
            DrawGlyph(buf, w, h, text[0], cx - step * 0.62f * sign, cy, height * 0.36f, height * 0.92f, color, inverted);
            DrawGlyph(buf, w, h, text[1], cx + step * 0.62f * sign, cy, height * 0.44f, height * 0.92f, color, inverted);
        }

        private static void DrawSimpleWord(Color[] buf, int w, int h, string word, float cx, float cy, float height, Color color)
        {
            float charW = height * 0.62f;
            float spacing = height * 0.82f;
            float startX = cx - (word.Length - 1) * 0.5f * spacing;
            for (int i = 0; i < word.Length; i++)
                DrawGlyph(buf, w, h, word[i], startX + i * spacing, cy, charW, height, color, false);
        }

        private static void DrawGlyph(Color[] buf, int w, int h, char ch, float cx, float cy, float gw, float gh, Color color, bool inverted)
        {
            float sx = inverted ? -gw * 0.5f : gw * 0.5f;
            float sy = inverted ? -gh * 0.5f : gh * 0.5f;
            float t = Mathf.Max(1.45f, gh * 0.105f);

            void Seg(float x0, float y0, float x1, float y1)
                => DrawSegment(buf, w, h, new Vector2(cx + x0 * sx, cy + y0 * sy), new Vector2(cx + x1 * sx, cy + y1 * sy), t, color);

            switch (ch)
            {
                case 'A':
                    Seg(-0.9f, -1f, 0f, 1f); Seg(0f, 1f, 0.9f, -1f); Seg(-0.58f, -0.32f, 0.58f, -0.32f);
                    break;
                case '2':
                    Seg(-0.8f, 0.7f, -0.2f, 1f); Seg(-0.2f, 1f, 0.6f, 0.95f); Seg(0.6f, 0.95f, 0.85f, 0.4f);
                    Seg(0.85f, 0.4f, -0.85f, -1f); Seg(-0.85f, -1f, 0.9f, -1f);
                    break;
                case '3':
                    Seg(-0.8f, 0.95f, 0.75f, 0.95f); Seg(0.75f, 0.95f, 0.1f, 0.1f);
                    Seg(0.1f, 0.1f, 0.85f, -0.35f); Seg(0.85f, -0.35f, 0.5f, -1f); Seg(0.5f, -1f, -0.8f, -0.95f);
                    break;
                case '4':
                    Seg(0.5f, -1f, 0.5f, 1f); Seg(0.5f, 1f, -0.85f, -0.25f); Seg(-0.85f, -0.25f, 0.9f, -0.25f);
                    break;
                case '5':
                    Seg(0.8f, 1f, -0.75f, 1f); Seg(-0.75f, 1f, -0.8f, 0.1f); Seg(-0.8f, 0.1f, 0.55f, 0.1f);
                    Seg(0.55f, 0.1f, 0.85f, -0.45f); Seg(0.85f, -0.45f, 0.4f, -1f); Seg(0.4f, -1f, -0.8f, -0.95f);
                    break;
                case '6':
                    Seg(0.7f, 1f, -0.4f, 0.95f); Seg(-0.4f, 0.95f, -0.85f, 0.1f); Seg(-0.85f, 0.1f, -0.7f, -0.95f);
                    Seg(-0.7f, -0.95f, 0.65f, -0.95f); Seg(0.65f, -0.95f, 0.85f, -0.25f); Seg(0.85f, -0.25f, 0.45f, 0.15f);
                    Seg(0.45f, 0.15f, -0.75f, 0.1f);
                    break;
                case '7':
                    Seg(-0.85f, 1f, 0.85f, 1f); Seg(0.85f, 1f, -0.25f, -1f);
                    break;
                case '8':
                    Seg(-0.6f, 1f, 0.6f, 1f); Seg(0.6f, 1f, 0.8f, 0.5f); Seg(0.8f, 0.5f, -0.8f, -0.45f);
                    Seg(-0.8f, -0.45f, -0.55f, -1f); Seg(-0.55f, -1f, 0.55f, -1f); Seg(0.55f, -1f, 0.8f, -0.45f);
                    Seg(0.8f, -0.45f, -0.8f, 0.5f); Seg(-0.8f, 0.5f, -0.6f, 1f);
                    break;
                case '9':
                    Seg(-0.7f, -1f, 0.45f, -0.95f); Seg(0.45f, -0.95f, 0.85f, 0.1f); Seg(0.85f, 0.1f, 0.7f, 0.95f);
                    Seg(0.7f, 0.95f, -0.65f, 0.95f); Seg(-0.65f, 0.95f, -0.85f, 0.35f); Seg(-0.85f, 0.35f, -0.45f, -0.05f);
                    Seg(-0.45f, -0.05f, 0.75f, 0.05f);
                    break;
                case '1':
                    Seg(0f, -1f, 0f, 1f); Seg(0f, 1f, -0.65f, 0.55f); Seg(-0.65f, -1f, 0.65f, -1f);
                    break;
                case '0':
                    Seg(-0.55f, 1f, 0.55f, 1f); Seg(0.55f, 1f, 0.8f, 0.55f); Seg(0.8f, 0.55f, 0.8f, -0.55f);
                    Seg(0.8f, -0.55f, 0.55f, -1f); Seg(0.55f, -1f, -0.55f, -1f); Seg(-0.55f, -1f, -0.8f, -0.55f);
                    Seg(-0.8f, -0.55f, -0.8f, 0.55f); Seg(-0.8f, 0.55f, -0.55f, 1f);
                    break;
                case 'J':
                    Seg(-0.3f, 1f, 0.8f, 1f); Seg(0.45f, 1f, 0.45f, -0.6f); Seg(0.45f, -0.6f, 0.05f, -1f);
                    Seg(0.05f, -1f, -0.65f, -0.9f); Seg(-0.65f, -0.9f, -0.8f, -0.45f);
                    break;
                case 'Q':
                    Seg(-0.55f, 1f, 0.55f, 1f); Seg(0.55f, 1f, 0.85f, 0.45f); Seg(0.85f, 0.45f, 0.85f, -0.45f);
                    Seg(0.85f, -0.45f, 0.55f, -0.95f); Seg(0.55f, -0.95f, -0.55f, -0.95f); Seg(-0.55f, -0.95f, -0.85f, -0.45f);
                    Seg(-0.85f, -0.45f, -0.85f, 0.45f); Seg(-0.85f, 0.45f, -0.55f, 1f); Seg(0.15f, -0.35f, 0.9f, -1.05f);
                    break;
                case 'K':
                    Seg(-0.75f, -1f, -0.75f, 1f); Seg(0.8f, 1f, -0.7f, -0.05f); Seg(-0.25f, 0.25f, 0.85f, -1f);
                    break;
                case 'B':
                    Seg(-0.75f, -1f, -0.75f, 1f); Seg(-0.75f, 1f, 0.45f, 1f); Seg(0.45f, 1f, 0.75f, 0.55f);
                    Seg(0.75f, 0.55f, 0.45f, 0.05f); Seg(-0.75f, 0.05f, 0.55f, 0.05f); Seg(0.55f, 0.05f, 0.82f, -0.45f);
                    Seg(0.82f, -0.45f, 0.5f, -1f); Seg(0.5f, -1f, -0.75f, -1f);
                    break;
                case 'R':
                    Seg(-0.75f, -1f, -0.75f, 1f); Seg(-0.75f, 1f, 0.5f, 1f); Seg(0.5f, 1f, 0.8f, 0.55f);
                    Seg(0.8f, 0.55f, 0.5f, 0.05f); Seg(0.5f, 0.05f, -0.75f, 0.05f); Seg(0.05f, 0.05f, 0.82f, -1f);
                    break;
                case 'W':
                    Seg(-0.95f, 1f, -0.55f, -1f); Seg(-0.55f, -1f, 0f, 0.2f); Seg(0f, 0.2f, 0.55f, -1f); Seg(0.55f, -1f, 0.95f, 1f);
                    break;
                case 'I':
                    Seg(0f, -1f, 0f, 1f); Seg(-0.55f, 1f, 0.55f, 1f); Seg(-0.55f, -1f, 0.55f, -1f);
                    break;
                case 'L':
                    Seg(-0.65f, 1f, -0.65f, -1f); Seg(-0.65f, -1f, 0.75f, -1f);
                    break;
                case 'D':
                    Seg(-0.75f, -1f, -0.75f, 1f); Seg(-0.75f, 1f, 0.35f, 1f); Seg(0.35f, 1f, 0.82f, 0.45f);
                    Seg(0.82f, 0.45f, 0.82f, -0.45f); Seg(0.82f, -0.45f, 0.35f, -1f); Seg(0.35f, -1f, -0.75f, -1f);
                    break;
                case 'O':
                    Seg(-0.55f, 1f, 0.55f, 1f); Seg(0.55f, 1f, 0.85f, 0.55f); Seg(0.85f, 0.55f, 0.85f, -0.55f);
                    Seg(0.85f, -0.55f, 0.55f, -1f); Seg(0.55f, -1f, -0.55f, -1f); Seg(-0.55f, -1f, -0.85f, -0.55f);
                    Seg(-0.85f, -0.55f, -0.85f, 0.55f); Seg(-0.85f, 0.55f, -0.55f, 1f);
                    break;
                case 'E':
                    Seg(0.8f, 1f, -0.75f, 1f); Seg(-0.75f, 1f, -0.75f, -1f); Seg(-0.75f, -1f, 0.8f, -1f);
                    Seg(-0.75f, 0.04f, 0.5f, 0.04f);
                    break;
                case 'V':
                    Seg(-0.9f, 1f, 0f, -1f); Seg(0f, -1f, 0.9f, 1f);
                    break;
                case 'N':
                    Seg(-0.75f, -1f, -0.75f, 1f); Seg(-0.75f, 1f, 0.75f, -1f); Seg(0.75f, -1f, 0.75f, 1f);
                    break;
                case 'S':
                    Seg(0.8f, 0.72f, 0.45f, 1f); Seg(0.45f, 1f, -0.5f, 1f); Seg(-0.5f, 1f, -0.82f, 0.55f);
                    Seg(-0.82f, 0.55f, -0.5f, 0.08f); Seg(-0.5f, 0.08f, 0.5f, -0.05f); Seg(0.5f, -0.05f, 0.85f, -0.5f);
                    Seg(0.85f, -0.5f, 0.5f, -1f); Seg(0.5f, -1f, -0.5f, -1f); Seg(-0.5f, -1f, -0.82f, -0.72f);
                    break;
                case 'T':
                    Seg(-0.9f, 1f, 0.9f, 1f); Seg(0f, 1f, 0f, -1f);
                    break;
                case 'H':
                    Seg(-0.75f, -1f, -0.75f, 1f); Seg(0.75f, -1f, 0.75f, 1f); Seg(-0.75f, 0.02f, 0.75f, 0.02f);
                    break;
                case 'F':
                    Seg(-0.7f, -1f, -0.7f, 1f); Seg(-0.7f, 1f, 0.8f, 1f); Seg(-0.7f, 0.06f, 0.5f, 0.06f);
                    break;
                case 'Y':
                    Seg(-0.85f, 1f, 0f, 0.05f); Seg(0.85f, 1f, 0f, 0.05f); Seg(0f, 0.05f, 0f, -1f);
                    break;
                case '-':
                    Seg(-0.62f, 0.02f, 0.62f, 0.02f);
                    break;
                case ':':
                    Seg(0f, 0.44f, 0f, 0.5f); Seg(0f, -0.5f, 0f, -0.44f);
                    break;
            }
        }

        private static void DrawSegment(Color[] buf, int w, int h, Vector2 a, Vector2 b, float radius, Color color)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 2f));
            Vector2 ab = b - a;
            float lenSq = Mathf.Max(1e-5f, Vector2.Dot(ab, ab));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 ap = new Vector2(x, y) - a;
                    float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / lenSq);
                    float d = (ap - ab * t).magnitude;
                    float alpha = SmoothEdge(radius - d, 1.2f);
                    if (alpha > 0.001f)
                        BlendPixel(buf, y * w + x, color, alpha);
                }
            }
        }

        private static void DrawShadedSphere(Color[] buf, int w, int h, Vector2 c, float r, Color lightCol, Color darkCol, Color spec)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - r - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(c.x + r + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - r - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(c.y + r + 2f));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = (x - c.x) / r;
                    float dy = (y - c.y) / r;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = SmoothEdge((1f - d) * r, 1.2f);
                    if (a <= 0.001f)
                        continue;
                    float nz = Mathf.Sqrt(Mathf.Max(0f, 1f - d * d));
                    float ndotl = Mathf.Clamp01(-dx * 0.42f + dy * 0.55f + nz * 0.72f);
                    Color col = Color.Lerp(darkCol, lightCol, ndotl);
                    float sp = Mathf.Pow(Mathf.Clamp01(-dx * 0.5f + dy * 0.6f + nz * 0.65f), 14f);
                    col = Color.Lerp(col, spec, sp * spec.a);
                    BlendPixel(buf, y * w + x, col, a);
                }
            }
        }

        private static void DrawEllipse(Color[] buf, int w, int h, Vector2 c, float rx, float ry, float angle, Color color)
        {
            float maxR = Mathf.Max(rx, ry) + 2f;
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - maxR));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(c.x + maxR));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - maxR));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(c.y + maxR));
            float cos = Mathf.Cos(-angle);
            float sin = Mathf.Sin(-angle);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = x - c.x;
                    float dy = y - c.y;
                    float ux = (dx * cos - dy * sin) / rx;
                    float uy = (dx * sin + dy * cos) / ry;
                    float d = Mathf.Sqrt(ux * ux + uy * uy);
                    float a = SmoothEdge((1f - d) * Mathf.Min(rx, ry), 1.2f);
                    if (a > 0.001f)
                        BlendPixel(buf, y * w + x, color, a);
                }
            }
        }

        private static void DrawCircleRing(Color[] buf, int w, int h, Vector2 c, float r, float thickness, Color color)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - r - thickness - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(c.x + r + thickness + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - r - thickness - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(c.y + r + thickness + 2f));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = Mathf.Sqrt((x - c.x) * (x - c.x) + (y - c.y) * (y - c.y));
                    float a = SmoothEdge(thickness * 0.5f - Mathf.Abs(d - r), 1.1f);
                    if (a > 0.001f)
                        BlendPixel(buf, y * w + x, color, a);
                }
            }
        }

        private static void DrawFilledRoundedBox(Color[] buf, int w, int h, Vector2 c, Vector2 halfSize, float radius, Color color)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - halfSize.x - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(c.x + halfSize.x + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - halfSize.y - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(c.y + halfSize.y + 2f));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - c.x, y - c.y), halfSize, radius);
                    float a = SmoothEdge(-sd, 1.2f);
                    if (a > 0.001f)
                        BlendPixel(buf, y * w + x, color, a);
                }
            }
        }

        private static void DrawStrokeRoundedBox(Color[] buf, int w, int h, Vector2 c, Vector2 halfSize, float radius, float thickness, Color color)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - halfSize.x - thickness - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(c.x + halfSize.x + thickness + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - halfSize.y - thickness - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(c.y + halfSize.y + thickness + 2f));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float sd = SdRoundedBox(new Vector2(x - c.x, y - c.y), halfSize, radius);
                    float a = SmoothEdge(thickness * 0.5f - Mathf.Abs(sd), 1.1f);
                    if (a > 0.001f)
                        BlendPixel(buf, y * w + x, color, a);
                }
            }
        }

        private static float SdRoundedBox(Vector2 p, Vector2 halfSize, float radius)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - halfSize + new Vector2(radius, radius);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f) + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - radius;
        }

        private static float SmoothEdge(float d, float feather)
            => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(0.5f + d / Mathf.Max(0.01f, feather)));

        private static void BlendPixel(Color[] buf, int index, Color src, float coverage)
        {
            float a = Mathf.Clamp01(src.a * coverage);
            Color dst = buf[index];
            float outA = a + dst.a * (1f - a);
            if (outA <= 1e-4f)
                return;
            buf[index] = new Color(
                (src.r * a + dst.r * dst.a * (1f - a)) / outA,
                (src.g * a + dst.g * dst.a * (1f - a)) / outA,
                (src.b * a + dst.b * dst.a * (1f - a)) / outA,
                outA);
        }

        private Texture2D CreateTexture(string name, int width, int height, Color32[] pixels, TextureWrapMode wrap)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = wrap,
            };
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _owned.Add(tex);
            return tex;
        }

        private Sprite CreateSprite(Texture2D tex, Vector4 border)
        {
            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, border);
            sprite.name = tex.name + "_Sprite";
            _owned.Add(sprite);
            return sprite;
        }
    }
}
