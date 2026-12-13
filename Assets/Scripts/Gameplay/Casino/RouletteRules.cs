using System;
using System.Collections.Generic;
using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    public enum RouletteColor : byte
    {
        Green = 0,
        Red = 1,
        Black = 2,
    }

    /// <summary>유럽식 싱글 제로 룰렛의 베팅 종류(인사이드 7종 · 아웃사이드 8종).</summary>
    public enum RouletteBetKind : byte
    {
        Straight = 0,
        Split = 1,
        Street = 2,
        Trio = 3,
        Corner = 4,
        FirstFour = 5,
        SixLine = 6,
        Column = 7,
        Dozen = 8,
        Red = 9,
        Black = 10,
        Even = 11,
        Odd = 12,
        Low = 13,
        High = 14,
    }

    /// <summary>
    /// 레이아웃 위 베팅 위치 하나. <see cref="Mask"/> 는 0~36 번호 비트 집합이며,
    /// 배당은 표준 공식 <c>36 / 번호 수 - 1</c> 로 모든 위치의 기대 환수율이 정확히 36/37 이 된다.
    /// <see cref="ChipPoint"/> 는 레이아웃 셀 좌표(u: 0번 바깥 -1 → 2:1 끝 13, v: 딜러쪽 0 → 플레이어쪽 4.6)다.
    /// </summary>
    public readonly struct RouletteSpot
    {
        public readonly int Index;
        public readonly RouletteBetKind Kind;
        public readonly ulong Mask;
        public readonly int NumberCount;
        public readonly Vector2 ChipPoint;
        public readonly string Label;

        public RouletteSpot(int index, RouletteBetKind kind, ulong mask, Vector2 chipPoint, string label)
        {
            Index = index;
            Kind = kind;
            Mask = mask;
            NumberCount = CountBits(mask);
            ChipPoint = chipPoint;
            Label = label ?? string.Empty;
        }

        public bool IsInside => Kind <= RouletteBetKind.SixLine;

        /// <summary>순수 배당 비율(예: 스트레이트 35 → 35:1).</summary>
        public int PayoutRatio => NumberCount > 0 ? 36 / NumberCount - 1 : 0;

        public bool Covers(int number) => number >= 0 && number < RouletteRules.PocketCount && (Mask & (1UL << number)) != 0;

        private static int CountBits(ulong v)
        {
            int c = 0;
            while (v != 0)
            {
                v &= v - 1;
                c++;
            }
            return c;
        }
    }

    /// <summary>
    /// 유럽식 싱글 제로 룰렛(37칸) 순수 규칙 — 휠 순서·색, 157개 베팅 위치, 레이아웃 히트 테스트, 정산.
    /// 레이아웃 좌표계: 번호 n(1~36)은 열 <c>(n-1)/3</c>(0~11), 행 <c>2-(n-1)%3</c>(0 = 딜러쪽 3·6…36 줄, 2 = 플레이어쪽 1·4…34 줄).
    /// 0번은 u ∈ [-1, 0), 2:1 컬럼 칸은 u ∈ [12, 13), 더즌 줄은 v ∈ [3, 3.8), 이븐 머니 줄은 v ∈ [3.8, 4.6).
    /// </summary>
    public static class RouletteRules
    {
        public const int PocketCount = 37;
        public const int GridColumns = 12;
        public const float LayoutMinU = -1f;
        public const float LayoutMaxU = 13f;
        public const float DozenRowV = 3f;
        public const float EvenMoneyRowV = 3.8f;
        public const float LayoutDepthV = 4.6f;

        /// <summary>셀 가장자리에서 이 비율 안쪽을 누르면 경계 베팅(스플릿·코너·스트리트…)으로 판정한다.</summary>
        public const float EdgeFraction = 0.24f;

        /// <summary>유럽식 휠의 시계 방향 포켓 순서(위에서 볼 때).</summary>
        public static readonly int[] WheelOrder =
        {
            0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10,
            5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26,
        };

        private static readonly int[] RedNumbers = { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

        private static readonly RouletteColor[] Colors = BuildColors();
        private static readonly int[] WheelIndexByNumber = BuildWheelIndex();
        private static readonly List<RouletteSpot> AllSpots = new(160);

        private static readonly int[] StraightSpot = new int[PocketCount];
        private static readonly int[,] HSplitSpot = new int[GridColumns - 1, 3];
        private static readonly int[,] VSplitSpot = new int[GridColumns, 2];
        private static readonly int[] ZeroSplitSpot = new int[3];
        private static readonly int[] StreetSpot = new int[GridColumns];
        private static readonly int[,] CornerSpot = new int[GridColumns - 1, 2];
        private static readonly int[] SixLineSpot = new int[GridColumns - 1];
        private static readonly int[] ColumnSpot = new int[3];
        private static readonly int[] DozenSpot = new int[3];
        private static readonly int[] EvenMoneySpot = new int[6];
        private static int _trio012;
        private static int _trio023;
        private static int _firstFour;

        static RouletteRules()
        {
            BuildSpots();
        }

        public static IReadOnlyList<RouletteSpot> Spots => AllSpots;
        public static int SpotCount => AllSpots.Count;

        public static RouletteColor ColorOf(int number)
            => number >= 0 && number < PocketCount ? Colors[number] : RouletteColor.Green;

        /// <summary>휠 위 포켓 인덱스(<see cref="WheelOrder"/> 기준).</summary>
        public static int WheelIndexOf(int number)
            => number >= 0 && number < PocketCount ? WheelIndexByNumber[number] : 0;

        public static bool TryGetSpot(int index, out RouletteSpot spot)
        {
            if (index >= 0 && index < AllSpots.Count)
            {
                spot = AllSpots[index];
                return true;
            }
            spot = default;
            return false;
        }

        public static int StraightSpotOf(int number)
            => number >= 0 && number < PocketCount ? StraightSpot[number] : -1;

        /// <summary>번호 n(1~36)의 레이아웃 열(0~11)·행(0~2). 0번은 false.</summary>
        public static bool TryGetNumberCell(int number, out int column, out int row)
        {
            if (number < 1 || number > 36)
            {
                column = -1;
                row = -1;
                return false;
            }
            column = (number - 1) / 3;
            row = 2 - (number - 1) % 3;
            return true;
        }

        public static int NumberAt(int column, int row) => column * 3 + (3 - row);

        /// <summary>당첨 시 원금 포함 총 반환액(미적중 0).</summary>
        public static int TotalReturn(in RouletteSpot spot, int amount, int winningNumber)
            => amount > 0 && spot.Covers(winningNumber) ? amount * (spot.PayoutRatio + 1) : 0;

        public static int TotalReturn(int spotIndex, int amount, int winningNumber)
            => TryGetSpot(spotIndex, out RouletteSpot s) ? TotalReturn(s, amount, winningNumber) : 0;

        public static int RollWinningNumber(System.Random rng) => rng.Next(PocketCount);

        public static string ColorName(RouletteColor color) => color switch
        {
            RouletteColor.Red => "레드",
            RouletteColor.Black => "블랙",
            _ => "그린",
        };

        public static string ResultLabel(int number)
        {
            if (number == 0)
                return "0 그린";
            string parity = number % 2 == 0 ? "짝" : "홀";
            return $"{number} {ColorName(ColorOf(number))} · {parity}";
        }

        /// <summary>
        /// 레이아웃 셀 좌표 (u, v)를 베팅 위치 인덱스로 바꾼다. 레이아웃 밖이면 -1.
        /// 셀 가장자리 24% 안쪽은 이웃 번호와 묶는 경계 베팅이며, 맨 아래(플레이어쪽) 줄 가장자리는 스트리트·식스 라인이다.
        /// </summary>
        public static int HitTest(float u, float v)
        {
            const float e = EdgeFraction;
            if (float.IsNaN(u) || float.IsNaN(v) || v < 0f || v > LayoutDepthV || u < LayoutMinU || u > LayoutMaxU)
                return -1;

            if (v >= EvenMoneyRowV)
            {
                if (u < 0f || u >= GridColumns)
                    return -1;
                return EvenMoneySpot[Mathf.Clamp((int)(u / 2f), 0, 5)];
            }
            if (v >= DozenRowV)
            {
                if (u < 0f || u >= GridColumns)
                    return -1;
                return DozenSpot[Mathf.Clamp((int)(u / 4f), 0, 2)];
            }
            if (u >= GridColumns)
                return ColumnSpot[Mathf.Clamp((int)v, 0, 2)];
            if (u < -e)
                return StraightSpot[0];
            if (u < 0f)
                u = 0f;

            int col = Mathf.Clamp((int)u, 0, GridColumns - 1);
            int row = Mathf.Clamp((int)v, 0, 2);
            float fu = u - col;
            float fv = v - row;
            bool left = fu < e;
            bool right = fu > 1f - e && col < GridColumns - 1;
            bool up = fv < e && row > 0;
            bool down = fv > 1f - e && row < 2;

            // 플레이어쪽 맨 아래 줄 경계 = 스트리트(3개) · 식스 라인(6개) · 퍼스트 포(0~3).
            if (row == 2 && fv > 1f - e)
            {
                if (left)
                    return col == 0 ? _firstFour : SixLineSpot[col - 1];
                if (right)
                    return SixLineSpot[col];
                return StreetSpot[col];
            }

            int rowBoundary = up ? row - 1 : down ? row : -1;
            if (left || right)
            {
                int colBoundary = left ? col - 1 : col; // -1 = 0번과의 경계
                if (rowBoundary >= 0)
                {
                    if (colBoundary < 0)
                        return rowBoundary == 0 ? _trio023 : _trio012;
                    return CornerSpot[colBoundary, rowBoundary];
                }
                if (colBoundary < 0)
                    return ZeroSplitSpot[row];
                return HSplitSpot[colBoundary, row];
            }
            if (rowBoundary >= 0)
                return VSplitSpot[col, rowBoundary];
            return StraightSpot[NumberAt(col, row)];
        }

        // ───────────────────────── 테이블 구성 ─────────────────────────

        private static RouletteColor[] BuildColors()
        {
            var colors = new RouletteColor[PocketCount];
            for (int n = 1; n < PocketCount; n++)
                colors[n] = RouletteColor.Black;
            for (int i = 0; i < RedNumbers.Length; i++)
                colors[RedNumbers[i]] = RouletteColor.Red;
            colors[0] = RouletteColor.Green;
            return colors;
        }

        private static int[] BuildWheelIndex()
        {
            var idx = new int[PocketCount];
            for (int i = 0; i < WheelOrder.Length; i++)
                idx[WheelOrder[i]] = i;
            return idx;
        }

        private static ulong Bits(params int[] numbers)
        {
            ulong m = 0;
            for (int i = 0; i < numbers.Length; i++)
                m |= 1UL << numbers[i];
            return m;
        }

        private static int Add(RouletteBetKind kind, ulong mask, Vector2 chipPoint, string label)
        {
            int index = AllSpots.Count;
            AllSpots.Add(new RouletteSpot(index, kind, mask, chipPoint, label));
            return index;
        }

        private static void BuildSpots()
        {
            AllSpots.Clear();

            // 1) 스트레이트 0~36.
            StraightSpot[0] = Add(RouletteBetKind.Straight, Bits(0), new Vector2(-0.5f, 1.5f), "스트레이트 0");
            for (int n = 1; n <= 36; n++)
            {
                TryGetNumberCell(n, out int c, out int r);
                StraightSpot[n] = Add(RouletteBetKind.Straight, Bits(n), new Vector2(c + 0.5f, r + 0.5f), $"스트레이트 {n}");
            }

            // 2) 스플릿 — 가로(열 경계) 33 · 세로(행 경계) 24 · 0번 3.
            for (int c = 0; c < GridColumns - 1; c++)
            {
                for (int r = 0; r < 3; r++)
                {
                    int a = NumberAt(c, r);
                    int b = NumberAt(c + 1, r);
                    HSplitSpot[c, r] = Add(RouletteBetKind.Split, Bits(a, b), new Vector2(c + 1f, r + 0.5f), $"스플릿 {a}·{b}");
                }
            }
            for (int c = 0; c < GridColumns; c++)
            {
                for (int r = 0; r < 2; r++)
                {
                    int a = NumberAt(c, r + 1);
                    int b = NumberAt(c, r);
                    VSplitSpot[c, r] = Add(RouletteBetKind.Split, Bits(a, b), new Vector2(c + 0.5f, r + 1f), $"스플릿 {a}·{b}");
                }
            }
            for (int r = 0; r < 3; r++)
            {
                int n = NumberAt(0, r);
                ZeroSplitSpot[r] = Add(RouletteBetKind.Split, Bits(0, n), new Vector2(0f, r + 0.5f), $"스플릿 0·{n}");
            }

            // 3) 스트리트 12 · 트리오 2.
            for (int c = 0; c < GridColumns; c++)
            {
                int a = c * 3 + 1;
                StreetSpot[c] = Add(RouletteBetKind.Street, Bits(a, a + 1, a + 2), new Vector2(c + 0.5f, 3f), $"스트리트 {a}~{a + 2}");
            }
            _trio023 = Add(RouletteBetKind.Trio, Bits(0, 2, 3), new Vector2(0f, 1f), "트리오 0·2·3");
            _trio012 = Add(RouletteBetKind.Trio, Bits(0, 1, 2), new Vector2(0f, 2f), "트리오 0·1·2");

            // 4) 코너 22 · 퍼스트 포 1.
            for (int c = 0; c < GridColumns - 1; c++)
            {
                for (int r = 0; r < 2; r++)
                {
                    int a = NumberAt(c, r + 1);
                    int b = NumberAt(c, r);
                    int d = NumberAt(c + 1, r + 1);
                    int e = NumberAt(c + 1, r);
                    CornerSpot[c, r] = Add(RouletteBetKind.Corner, Bits(a, b, d, e), new Vector2(c + 1f, r + 1f), $"코너 {a}·{b}·{d}·{e}");
                }
            }
            _firstFour = Add(RouletteBetKind.FirstFour, Bits(0, 1, 2, 3), new Vector2(0f, 3f), "퍼스트 포 0~3");

            // 5) 식스 라인 11.
            for (int c = 0; c < GridColumns - 1; c++)
            {
                int a = c * 3 + 1;
                SixLineSpot[c] = Add(RouletteBetKind.SixLine, Bits(a, a + 1, a + 2, a + 3, a + 4, a + 5),
                    new Vector2(c + 1f, 3f), $"식스 라인 {a}~{a + 5}");
            }

            // 6) 아웃사이드 — 컬럼 3 · 더즌 3 · 이븐 머니 6.
            for (int r = 0; r < 3; r++)
            {
                ulong m = 0;
                for (int c = 0; c < GridColumns; c++)
                    m |= 1UL << NumberAt(c, r);
                int first = NumberAt(0, r);
                ColumnSpot[r] = Add(RouletteBetKind.Column, m, new Vector2(12.5f, r + 0.5f), $"컬럼 {first}·{first + 3}…{NumberAt(11, r)}");
            }
            for (int k = 0; k < 3; k++)
            {
                ulong m = 0;
                for (int n = k * 12 + 1; n <= k * 12 + 12; n++)
                    m |= 1UL << n;
                DozenSpot[k] = Add(RouletteBetKind.Dozen, m, new Vector2(k * 4f + 2f, 3.4f), $"더즌 {k * 12 + 1}~{k * 12 + 12}");
            }

            ulong low = 0, high = 0, even = 0, odd = 0, red = 0, black = 0;
            for (int n = 1; n <= 36; n++)
            {
                if (n <= 18) low |= 1UL << n; else high |= 1UL << n;
                if (n % 2 == 0) even |= 1UL << n; else odd |= 1UL << n;
                if (Colors[n] == RouletteColor.Red) red |= 1UL << n; else black |= 1UL << n;
            }
            EvenMoneySpot[0] = Add(RouletteBetKind.Low, low, new Vector2(1f, 4.2f), "1~18 (로우)");
            EvenMoneySpot[1] = Add(RouletteBetKind.Even, even, new Vector2(3f, 4.2f), "짝수");
            EvenMoneySpot[2] = Add(RouletteBetKind.Red, red, new Vector2(5f, 4.2f), "레드");
            EvenMoneySpot[3] = Add(RouletteBetKind.Black, black, new Vector2(7f, 4.2f), "블랙");
            EvenMoneySpot[4] = Add(RouletteBetKind.Odd, odd, new Vector2(9f, 4.2f), "홀수");
            EvenMoneySpot[5] = Add(RouletteBetKind.High, high, new Vector2(11f, 4.2f), "19~36 (하이)");
        }

        /// <summary>아웃사이드 칸(컬럼·더즌·이븐 머니)의 레이아웃 사각형(u0, v0, u1, v1). 인사이드는 false.</summary>
        public static bool TryGetOutsideBox(in RouletteSpot spot, out Rect box)
        {
            switch (spot.Kind)
            {
                case RouletteBetKind.Column:
                    box = new Rect(12f, Mathf.Floor(spot.ChipPoint.y), 1f, 1f);
                    return true;
                case RouletteBetKind.Dozen:
                    box = new Rect(spot.ChipPoint.x - 2f, DozenRowV, 4f, EvenMoneyRowV - DozenRowV);
                    return true;
                case RouletteBetKind.Low:
                case RouletteBetKind.Even:
                case RouletteBetKind.Red:
                case RouletteBetKind.Black:
                case RouletteBetKind.Odd:
                case RouletteBetKind.High:
                    box = new Rect(spot.ChipPoint.x - 1f, EvenMoneyRowV, 2f, LayoutDepthV - EvenMoneyRowV);
                    return true;
                default:
                    box = default;
                    return false;
            }
        }

        /// <summary>번호 셀의 레이아웃 사각형(0번은 u ∈ [-1, 0) 세 줄 전체).</summary>
        public static Rect NumberCellRect(int number)
        {
            if (number == 0)
                return new Rect(-1f, 0f, 1f, 3f);
            TryGetNumberCell(number, out int c, out int r);
            return new Rect(c, r, 1f, 1f);
        }

        public static int BetKindSortWeight(RouletteBetKind kind) => (int)kind;

        public static bool IsValidSpotIndex(int index) => index >= 0 && index < AllSpots.Count;

        /// <summary>마스크에 포함된 번호 목록(하이라이트·테스트용).</summary>
        public static void CollectNumbers(ulong mask, List<int> into)
        {
            into.Clear();
            for (int n = 0; n < PocketCount; n++)
            {
                if ((mask & (1UL << n)) != 0)
                    into.Add(n);
            }
        }

        public static ulong NumberBit(int number) => number >= 0 && number < PocketCount ? 1UL << number : 0UL;

        public static void ThrowIfInvalid(int spotIndex)
        {
            if (!IsValidSpotIndex(spotIndex))
                throw new ArgumentOutOfRangeException(nameof(spotIndex));
        }
    }
}
