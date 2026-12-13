using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 룰렛 레이아웃 펠트·휠 번호 띠·경마 트랙 상판·안장 번호천 텍스처(SDF 안티앨리어싱 절차 생성).
    /// 모두 "착석자 시선 기준"으로 그린다: 텍스처 오른쪽 = 화면 오른쪽(테이블 로컬 -x), 텍스처 위 = 딜러/먼 쪽(로컬 -z).
    /// </summary>
    public sealed partial class CasinoArtGenerator
    {
        private Texture2D _rouletteLayoutTexture;
        private Texture2D _rouletteWheelStripTexture;
        private Texture2D _raceTrackTopTexture;
        private readonly Texture2D[] _saddleClothTextures = new Texture2D[HorseRaceRules.RunnerCount];

        public const int RouletteWheelCellPx = 64;
        public const int RouletteWheelStripHeight = 160;

        /// <summary>휠 띠에서 포켓 바닥이 차지하는 아래쪽 비율(나머지 위쪽이 번호 띠).</summary>
        public const float RouletteWheelPocketV = 0.375f;

        // ───────────────────────── 룰렛 레이아웃 펠트 ─────────────────────────

        /// <summary>
        /// 룰렛 테이블 펠트 전체(로컬 x ∈ [-1.20, 1.20], z ∈ [-0.55, 0.55])를 덮는 레이아웃 텍스처.
        /// 휠 자리는 알파 0 구멍으로 비워 3D 휠이 들어앉는다. 0번은 휠 옆(화면 오른쪽), 번호는 왼쪽으로 커진다(좌우 대칭 레이아웃).
        /// </summary>
        public Texture2D GetRouletteLayoutTexture()
        {
            if (_rouletteLayoutTexture != null)
                return _rouletteLayoutTexture;

            const int w = 2048;
            const int h = 940;
            float minX = CasinoRouletteTable.FeltMinX, maxX = CasinoRouletteTable.FeltMaxX;
            float minZ = CasinoRouletteTable.FeltMinZ, maxZ = CasinoRouletteTable.FeltMaxZ;
            float ppmX = w / (maxX - minX);
            float ppmZ = h / (maxZ - minZ);
            var buf = new Color[w * h];

            Color feltCenter = new(0.050f, 0.36f, 0.20f, 1f);
            Color feltEdge = new(0.020f, 0.19f, 0.105f, 1f);
            Vector2 wheel = new(CasinoRouletteTable.WheelCenterX, 0f);

            for (int y = 0; y < h; y++)
            {
                float lz = maxZ - (y + 0.5f) / ppmZ;
                for (int x = 0; x < w; x++)
                {
                    float lx = maxX - (x + 0.5f) / ppmX;
                    // 모서리 사선 컷 + 휠 구멍은 알파 클립.
                    float corner = (Mathf.Abs(lx) - 1.10f) + (Mathf.Abs(lz) - 0.45f);
                    float wheelD = Vector2.Distance(new Vector2(lx, lz), wheel);
                    if (corner > 0f || wheelD < CasinoRouletteTable.WheelHoleRadius)
                        continue;

                    int hash = (x * 73856093) ^ (y * 19349663);
                    float grain = ((hash & 255) / 255f - 0.5f) * 0.022f;
                    float rad = Mathf.Clamp01(new Vector2((lx - 0.40f) / 1.0f, lz / 0.62f).magnitude);
                    Color col = Color.Lerp(feltCenter, feltEdge, Mathf.SmoothStep(0.35f, 1.05f, rad));
                    // 휠 둘레 어두운 그림자 링.
                    col *= Mathf.Lerp(0.70f, 1f, Mathf.Clamp01((wheelD - CasinoRouletteTable.WheelHoleRadius) / 0.06f));
                    col.r += grain;
                    col.g += grain;
                    col.b += grain;
                    col.a = 1f;
                    buf[y * w + x] = col;
                }
            }

            Vector2 Px(float u, float v)
            {
                float lx = CasinoRouletteTable.LayoutOriginX + (u + 1f) * CasinoRouletteTable.CellWidth;
                float lz = CasinoRouletteTable.LayoutOriginZ + v * CasinoRouletteTable.CellDepth;
                return new Vector2((maxX - lx) * ppmX, (maxZ - lz) * ppmZ);
            }

            Color white = new(0.95f, 0.94f, 0.88f, 1f);
            Color gold = new(0.92f, 0.76f, 0.36f, 1f);
            Color red = new(0.74f, 0.07f, 0.09f, 1f);
            Color black = new(0.07f, 0.07f, 0.08f, 1f);
            Color green = new(0.03f, 0.47f, 0.24f, 1f);
            float cellPxW = CasinoRouletteTable.CellWidth * ppmX;
            float cellPxH = CasinoRouletteTable.CellDepth * ppmZ;
            float line = 2.4f;

            void FillCell(float u0, float v0, float u1, float v1, Color c, float inset)
            {
                Vector2 a = Px(u0, v0);
                Vector2 b = Px(u1, v1);
                Vector2 center = (a + b) * 0.5f;
                Vector2 half = new(Mathf.Abs(b.x - a.x) * 0.5f - inset, Mathf.Abs(b.y - a.y) * 0.5f - inset);
                DrawFilledRoundedBox(buf, w, h, center, half, 2.5f, c);
            }

            void Frame(float u0, float v0, float u1, float v1, Color c, float thick)
            {
                Vector2 a = Px(u0, v0);
                Vector2 b = Px(u1, v1);
                Vector2 center = (a + b) * 0.5f;
                Vector2 half = new(Mathf.Abs(b.x - a.x) * 0.5f, Mathf.Abs(b.y - a.y) * 0.5f);
                DrawStrokeRoundedBox(buf, w, h, center, half, 1f, thick, c);
            }

            void Label(string text, float u, float v, float heightPx, Color c)
            {
                Vector2 p = Px(u, v);
                if (text.Length <= 2 && char.IsDigit(text[0]))
                {
                    DrawNumberText(buf, w, h, text, p.x, p.y, heightPx, c);
                    return;
                }
                DrawSimpleWord(buf, w, h, text, p.x, p.y, heightPx, c);
            }

            // 1) 번호 36칸 — 레드/블랙 칩 받침 + 흰 숫자.
            for (int n = 1; n <= 36; n++)
            {
                RouletteRules.TryGetNumberCell(n, out int c, out int r);
                Color fill = RouletteRules.ColorOf(n) == RouletteColor.Red ? red : black;
                FillCell(c, r, c + 1, r + 1, fill, line + 3.5f);
                Label(n.ToString(), c + 0.5f, r + 0.5f, cellPxH * 0.40f, white);
            }

            // 2) 0번 — 휠을 가리키는 오각형 그린 칸.
            {
                Vector2 tip = Px(-1f, 1.5f);
                Vector2 topR = Px(-0.45f, 0f);
                Vector2 botR = Px(-0.45f, 3f);
                Vector2 topL = Px(0f, 0f);
                Vector2 botL = Px(0f, 3f);
                FillPolygon(buf, w, h, new[] { topL, topR, tip, botR, botL }, green, inset: line + 3f);
                DrawPolyline(buf, w, h, new[] { topL, topR, tip, botR, botL }, line, white);
                Label("0", -0.42f, 1.5f, cellPxH * 0.46f, white);
            }

            // 3) 격자 선(번호 영역 + 2:1 + 더즌 + 이븐 머니).
            for (int c = 0; c <= RouletteRules.GridColumns; c++)
                DrawSegment(buf, w, h, Px(c, 0f), Px(c, 3f), line * 0.5f, white);
            for (int c = 0; c <= RouletteRules.GridColumns; c += 2)
                DrawSegment(buf, w, h, Px(c, RouletteRules.EvenMoneyRowV), Px(c, RouletteRules.LayoutDepthV), line * 0.5f, white);
            DrawSegment(buf, w, h, Px(13f, 0f), Px(13f, 3f), line * 0.5f, white);
            for (int r = 0; r <= 3; r++)
                DrawSegment(buf, w, h, Px(0f, r), Px(13f, r), line * 0.5f, white);
            DrawSegment(buf, w, h, Px(0f, RouletteRules.EvenMoneyRowV), Px(12f, RouletteRules.EvenMoneyRowV), line * 0.5f, white);
            DrawSegment(buf, w, h, Px(0f, RouletteRules.LayoutDepthV), Px(12f, RouletteRules.LayoutDepthV), line * 0.5f, white);
            for (int k = 0; k <= 3; k++)
                DrawSegment(buf, w, h, Px(k * 4f, 3f), Px(k * 4f, RouletteRules.EvenMoneyRowV), line * 0.5f, white);
            Frame(-1.02f, -0.06f, 13.06f, 3.06f, gold, 1.6f);

            // 4) 2:1 컬럼 · 더즌 · 이븐 머니 글자.
            for (int r = 0; r < 3; r++)
                Label("2:1", 12.5f, r + 0.5f, cellPxH * 0.30f, white);
            Label("1-12", 2f, 3.4f, cellPxH * 0.34f, white);
            Label("13-24", 6f, 3.4f, cellPxH * 0.34f, white);
            Label("25-36", 10f, 3.4f, cellPxH * 0.34f, white);
            Label("1-18", 1f, 4.2f, cellPxH * 0.32f, white);
            Label("EVEN", 3f, 4.2f, cellPxH * 0.30f, white);
            Label("ODD", 9f, 4.2f, cellPxH * 0.30f, white);
            Label("19-36", 11f, 4.2f, cellPxH * 0.32f, white);
            {
                Vector2 rc = Px(5f, 4.2f);
                Vector2 bc = Px(7f, 4.2f);
                Vector2 dsz = new(cellPxW * 0.62f, cellPxH * 0.30f);
                DrawDiamondFill(buf, w, h, rc, dsz, red, white);
                DrawDiamondFill(buf, w, h, bc, dsz, black, white);
            }

            // 5) 딜러쪽 골드 장식 라인 + 플레이어쪽 칩 놓는 자리 표시선.
            {
                Vector2 a = Px(-1f, -0.45f);
                Vector2 b = Px(13f, -0.45f);
                DrawSegment(buf, w, h, a, b, 1.1f, new Color(gold.r, gold.g, gold.b, 0.55f));
                Vector2 c = Px(-1f, RouletteRules.LayoutDepthV + 0.45f);
                Vector2 d = Px(13f, RouletteRules.LayoutDepthV + 0.45f);
                DrawSegment(buf, w, h, c, d, 1.1f, new Color(gold.r, gold.g, gold.b, 0.45f));
            }

            _rouletteLayoutTexture = CreateTexture("T_Casino_RouletteLayout", w, h, ToColor32(buf), TextureWrapMode.Clamp);
            return _rouletteLayoutTexture;
        }

        /// <summary>
        /// 휠 회전판 띠 텍스처: 가로 37칸(휠 시계 방향 순서), 아래 37.5% = 포켓 바닥, 위 = 번호 띠(숫자 윗부분이 바깥쪽).
        /// </summary>
        public Texture2D GetRouletteWheelStripTexture()
        {
            if (_rouletteWheelStripTexture != null)
                return _rouletteWheelStripTexture;

            int cell = RouletteWheelCellPx;
            int w = cell * RouletteRules.PocketCount;
            int h = RouletteWheelStripHeight;
            int pocketH = Mathf.RoundToInt(h * RouletteWheelPocketV);
            var buf = new Color[w * h];
            Color red = new(0.72f, 0.06f, 0.08f, 1f);
            Color black = new(0.06f, 0.06f, 0.07f, 1f);
            Color green = new(0.02f, 0.46f, 0.22f, 1f);
            Color gold = new(0.95f, 0.80f, 0.40f, 1f);
            Color white = new(0.97f, 0.96f, 0.92f, 1f);

            for (int k = 0; k < RouletteRules.PocketCount; k++)
            {
                int number = RouletteRules.WheelOrder[k];
                RouletteColor rc = RouletteRules.ColorOf(number);
                Color baseCol = rc == RouletteColor.Red ? red : rc == RouletteColor.Black ? black : green;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        Color c;
                        if (y < pocketH)
                        {
                            // 포켓 바닥: 깊이감 그라데이션(안쪽 어둡게).
                            float depth = (float)y / pocketH;
                            c = Color.Lerp(baseCol * 0.45f, baseCol * 0.85f, depth);
                        }
                        else
                        {
                            float t = (float)(y - pocketH) / (h - pocketH);
                            c = Color.Lerp(baseCol * 1.05f, baseCol * 0.85f, t);
                        }
                        c.a = 1f;
                        buf[y * w + k * cell + x] = c;
                    }
                }
                float cx = k * cell + cell * 0.5f;
                float cy = pocketH + (h - pocketH) * 0.52f;
                DrawNumberText(buf, w, h, number.ToString(), cx, cy, (h - pocketH) * 0.50f, white);
                // 칸 경계 골드 선.
                DrawSegment(buf, w, h, new Vector2(k * cell, pocketH), new Vector2(k * cell, h - 1), 1.2f, gold);
            }
            // 포켓/번호 띠 경계 + 바깥 테두리 골드 선.
            DrawSegment(buf, w, h, new Vector2(0, pocketH), new Vector2(w - 1, pocketH), 1.4f, gold);
            DrawSegment(buf, w, h, new Vector2(0, h - 2), new Vector2(w - 1, h - 2), 1.6f, gold);

            _rouletteWheelStripTexture = CreateTexture("T_Casino_RouletteWheelStrip", w, h, ToColor32(buf), TextureWrapMode.Repeat);
            return _rouletteWheelStripTexture;
        }

        // ───────────────────────── 경마 트랙 상판 · 안장 번호천 ─────────────────────────

        /// <summary>
        /// 경마 기계 상판(로컬 x ∈ ±halfLength, z ∈ ±halfDepth) 전체 텍스처 — 바깥 잔디, 흙 주로(써레 결),
        /// 안쪽 잔디(잔디깎기 줄무늬)·연못·화단, 결승선(홈스트레치 x=0), 출발선(백스트레치 x=0), "DERBY" 글자.
        /// </summary>
        public Texture2D GetRaceTrackTopTexture(RaceTrackShape shape, float halfLength, float halfDepth)
        {
            if (_raceTrackTopTexture != null)
                return _raceTrackTopTexture;

            const int w = 2048;
            int h = Mathf.Clamp(Mathf.RoundToInt(w * halfDepth / halfLength), 256, 2048);
            float ppmX = w / (halfLength * 2f);
            float ppmZ = h / (halfDepth * 2f);
            var buf = new Color[w * h];

            Color lawnA = new(0.10f, 0.30f, 0.12f, 1f);
            Color lawnB = new(0.12f, 0.34f, 0.14f, 1f);
            Color turfA = new(0.20f, 0.52f, 0.20f, 1f);
            Color turfB = new(0.25f, 0.60f, 0.24f, 1f);
            Color dirt = new(0.58f, 0.40f, 0.24f, 1f);
            Color dirtDark = new(0.45f, 0.30f, 0.17f, 1f);
            Color water = new(0.16f, 0.42f, 0.62f, 1f);

            float rIn = shape.InnerRadius;
            float rOut = shape.OuterRadius;
            for (int y = 0; y < h; y++)
            {
                float lz = halfDepth - (y + 0.5f) / ppmZ;
                for (int x = 0; x < w; x++)
                {
                    float lx = halfLength - (x + 0.5f) / ppmX;
                    float d = shape.StadiumDistance(lx, lz);
                    int hash = (x * 73856093) ^ (y * 19349663);
                    float grain = ((hash & 255) / 255f - 0.5f);
                    Color c;
                    if (d > rOut)
                    {
                        bool stripe = Mathf.FloorToInt((lx + lz * 0.3f) / 0.09f) % 2 == 0;
                        c = stripe ? lawnA : lawnB;
                        c *= 1f + grain * 0.03f;
                    }
                    else if (d >= rIn)
                    {
                        // 흙 주로 + 써레 결(트랙과 평행한 미세 줄) + 펜스 쪽 짙은 테두리.
                        float rel = (d - rIn) / (rOut - rIn);
                        float harrow = Mathf.Sin(rel * 92f) * 0.5f + 0.5f;
                        c = Color.Lerp(dirt, dirtDark, harrow * 0.22f + Mathf.Pow(Mathf.Abs(rel - 0.5f) * 2f, 6f) * 0.35f);
                        c *= 1f + grain * 0.08f;
                    }
                    else
                    {
                        float stripes = Mathf.Repeat((lx - lz * 0.55f) / 0.16f, 1f);
                        c = stripes < 0.5f ? turfA : turfB;
                        c *= 1f + grain * 0.035f;
                        // 연못·화단.
                        float pond = new Vector2((lx + 0.30f) / 0.34f, (lz + 0.02f) / 0.13f).magnitude;
                        if (pond < 1f)
                            c = Color.Lerp(water * 1.12f, water * 0.85f, pond);
                        else if (pond < 1.12f)
                            c = Color.Lerp(c, new Color(0.62f, 0.58f, 0.46f, 1f), 0.8f);
                        float bed = new Vector2((lx - 0.45f) / 0.20f, (lz - 0.02f) / 0.09f).magnitude;
                        if (bed < 1f)
                        {
                            bool petal = ((hash >> 3) & 7) == 0;
                            c = petal ? new Color(0.95f, 0.30f + ((hash >> 7) & 1) * 0.55f, 0.35f, 1f) : new Color(0.12f, 0.36f, 0.14f, 1f);
                        }
                    }
                    c.a = 1f;
                    buf[y * w + x] = c;
                }
            }

            Vector2 Px(float lx, float lz) => new((halfLength - lx) * ppmX, (halfDepth - lz) * ppmZ);
            Color white = new(0.97f, 0.97f, 0.94f, 1f);

            // 안쪽·바깥 펜스 하얀 바닥선.
            const int ringSamples = 220;
            for (int i = 0; i < ringSamples; i++)
            {
                float s0 = (float)i / ringSamples;
                float s1 = (float)(i + 1) / ringSamples;
                Vector3 a0 = shape.PathPoint(s0, rIn, out _);
                Vector3 a1 = shape.PathPoint(s1, rIn, out _);
                Vector3 b0 = shape.PathPoint(s0, rOut, out _);
                Vector3 b1 = shape.PathPoint(s1, rOut, out _);
                DrawSegment(buf, w, h, Px(a0.x, a0.z), Px(a1.x, a1.z), 1.6f, white);
                DrawSegment(buf, w, h, Px(b0.x, b0.z), Px(b1.x, b1.z), 1.6f, white);
            }

            // 결승선(홈스트레치 x = 0): 흰 띠 + 가운데 붉은 선.
            DrawSegment(buf, w, h, Px(0f, rIn), Px(0f, rOut), 3.4f, white);
            DrawSegment(buf, w, h, Px(0f, rIn), Px(0f, rOut), 1.0f, new Color(0.85f, 0.12f, 0.12f, 1f));
            // 출발선(백스트레치 x = 0).
            DrawSegment(buf, w, h, Px(0f, -rIn), Px(0f, -rOut), 2.2f, new Color(1f, 1f, 1f, 0.85f));

            // 안쪽 잔디 "DERBY" 글자(관람석에서 읽힌다).
            Vector2 tp = Px(0.02f, 0.20f);
            DrawSimpleWord(buf, w, h, "DERBY", tp.x, tp.y, ppmZ * 0.075f, new Color(0.96f, 0.92f, 0.78f, 0.85f));

            _raceTrackTopTexture = CreateTexture("T_Casino_RaceTrackTop", w, h, ToColor32(buf), TextureWrapMode.Clamp);
            return _raceTrackTopTexture;
        }

        /// <summary>게이트 번호 색(1 빨강 · 2 흰색 · 3 파랑 · 4 노랑 · 5 초록 · 6 검정).</summary>
        public static Color GateColor(int gate) => gate switch
        {
            0 => new Color(0.82f, 0.10f, 0.12f, 1f),
            1 => new Color(0.95f, 0.95f, 0.93f, 1f),
            2 => new Color(0.12f, 0.32f, 0.80f, 1f),
            3 => new Color(0.98f, 0.82f, 0.14f, 1f),
            4 => new Color(0.10f, 0.58f, 0.26f, 1f),
            _ => new Color(0.08f, 0.08f, 0.10f, 1f),
        };

        public static Color GateNumberColor(int gate) => gate switch
        {
            1 or 3 => new Color(0.07f, 0.07f, 0.09f, 1f),
            5 => new Color(0.98f, 0.82f, 0.20f, 1f),
            _ => new Color(0.98f, 0.98f, 0.96f, 1f),
        };

        /// <summary>말 털색(갈색·밤색·흑마·회색·팔로미노·짙은 갈색).</summary>
        public static Color CoatColor(int coat) => coat switch
        {
            0 => new Color(0.42f, 0.22f, 0.10f, 1f),
            1 => new Color(0.62f, 0.30f, 0.12f, 1f),
            2 => new Color(0.09f, 0.08f, 0.08f, 1f),
            3 => new Color(0.70f, 0.70f, 0.68f, 1f),
            4 => new Color(0.86f, 0.66f, 0.36f, 1f),
            _ => new Color(0.25f, 0.14f, 0.08f, 1f),
        };

        /// <summary>안장 번호천(가로 128 × 세로 96) — 게이트 색 바탕 + 큰 번호.</summary>
        public Texture2D GetSaddleClothTexture(int gate)
        {
            gate = Mathf.Clamp(gate, 0, HorseRaceRules.RunnerCount - 1);
            if (_saddleClothTextures[gate] != null)
                return _saddleClothTextures[gate];

            const int w = 128;
            const int h = 96;
            var buf = new Color[w * h];
            Color bg = GateColor(gate);
            Color num = GateNumberColor(gate);
            for (int i = 0; i < buf.Length; i++)
                buf[i] = bg;
            DrawStrokeRoundedBox(buf, w, h, new Vector2(w * 0.5f, h * 0.5f), new Vector2(w * 0.5f - 5f, h * 0.5f - 5f), 6f, 3f, num * 0.85f);
            DrawNumberText(buf, w, h, (gate + 1).ToString(), w * 0.5f, h * 0.5f, h * 0.62f, num);
            _saddleClothTextures[gate] = CreateTexture($"T_Casino_SaddleCloth_{gate + 1}", w, h, ToColor32(buf), TextureWrapMode.Clamp);
            return _saddleClothTextures[gate];
        }

        // ───────────────────────── 공용 그리기 보조 ─────────────────────────

        private static Color32[] ToColor32(Color[] buf)
        {
            var px = new Color32[buf.Length];
            for (int i = 0; i < buf.Length; i++)
                px[i] = buf[i];
            return px;
        }

        /// <summary>1~2자리 숫자를 가운데 정렬로 그린다(두 자리는 좁은 자간).</summary>
        private static void DrawNumberText(Color[] buf, int w, int h, string text, float cx, float cy, float height, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;
            if (text.Length == 1)
            {
                DrawGlyph(buf, w, h, text[0], cx, cy, height * 0.60f, height, color, false);
                return;
            }
            float step = height * 0.62f;
            float startX = cx - (text.Length - 1) * 0.5f * step;
            for (int i = 0; i < text.Length; i++)
                DrawGlyph(buf, w, h, text[i], startX + i * step, cy, height * 0.50f, height, color, false);
        }

        private static void DrawDiamondFill(Color[] buf, int w, int h, Vector2 c, Vector2 half, Color fill, Color edge)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - half.x - 3f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(c.x + half.x + 3f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - half.y - 3f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(c.y + half.y + 3f));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = Mathf.Abs(x - c.x) / half.x + Mathf.Abs(y - c.y) / half.y - 1f;
                    float scale = Mathf.Min(half.x, half.y);
                    float inside = SmoothEdge(-d * scale, 1.2f);
                    if (inside <= 0.001f)
                        continue;
                    float rim = SmoothEdge(2.2f - Mathf.Abs(d * scale), 1.0f);
                    BlendPixel(buf, y * w + x, Color.Lerp(fill, edge, rim), inside);
                }
            }
        }

        private static void DrawPolyline(Color[] buf, int w, int h, Vector2[] pts, float radius, Color color)
        {
            for (int i = 0; i < pts.Length - 1; i++)
                DrawSegment(buf, w, h, pts[i], pts[i + 1], radius * 0.5f, color);
        }

        /// <summary>볼록 다각형 채우기(가장자리에서 inset 픽셀 안쪽).</summary>
        private static void FillPolygon(Color[] buf, int w, int h, Vector2[] pts, Color color, float inset)
        {
            float minXf = float.MaxValue, maxXf = float.MinValue, minYf = float.MaxValue, maxYf = float.MinValue;
            for (int i = 0; i < pts.Length; i++)
            {
                minXf = Mathf.Min(minXf, pts[i].x);
                maxXf = Mathf.Max(maxXf, pts[i].x);
                minYf = Mathf.Min(minYf, pts[i].y);
                maxYf = Mathf.Max(maxYf, pts[i].y);
            }
            // 다각형 방향(부호 면적)으로 안쪽 판정 부호를 맞춘다.
            float area = 0f;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[(i + 1) % pts.Length];
                area += a.x * b.y - b.x * a.y;
            }
            float sign = area >= 0f ? 1f : -1f;

            int x0 = Mathf.Max(0, Mathf.FloorToInt(minXf));
            int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(maxXf));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(minYf));
            int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(maxYf));
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float minDist = float.MaxValue;
                    bool inside = true;
                    for (int i = 0; i < pts.Length; i++)
                    {
                        Vector2 a = pts[i];
                        Vector2 b = pts[(i + 1) % pts.Length];
                        Vector2 e = b - a;
                        float len = e.magnitude;
                        if (len < 1e-4f)
                            continue;
                        float dist = sign * ((e.x * (y - a.y) - e.y * (x - a.x)) / len);
                        if (dist < 0f)
                            inside = false;
                        minDist = Mathf.Min(minDist, dist);
                    }
                    if (!inside)
                        continue;
                    float alpha = SmoothEdge(minDist - inset, 1.2f);
                    if (alpha > 0.001f)
                        BlendPixel(buf, y * w + x, color, alpha);
                }
            }
        }

        private void DisposeRouletteRaceArt()
        {
            _rouletteLayoutTexture = null;
            _rouletteWheelStripTexture = null;
            _raceTrackTopTexture = null;
            for (int i = 0; i < _saddleClothTextures.Length; i++)
                _saddleClothTextures[i] = null;
        }
    }
}
