using System;
using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>경마 마권 종류 — 단승(1착) · 연승(2착 이내) · 쌍승(1·2착 순서대로).</summary>
    public enum HorseBetType : byte
    {
        Win = 0,
        Place = 1,
        Exacta = 2,
    }

    /// <summary>
    /// 미니어처 경마 트랙의 스타디움(직선 2 + 반원 2) 형상. 트랙 로컬 좌표: +z = 관람석(스툴)쪽 홈스트레치, x = 길이 방향.
    /// 한 바퀴 진행 비율 s: 0 = 홈스트레치 시작(x=+a), 홈스트레치에서는 -x(관람석에서 볼 때 왼쪽→오른쪽)로 달린다.
    /// 출발 게이트는 백스트레치 가운데, 결승선은 홈스트레치 가운데(x = 0)이며 경주 거리는 1.5바퀴다.
    /// </summary>
    public readonly struct RaceTrackShape
    {
        public readonly float StraightHalf;
        public readonly float InnerRadius;
        public readonly float OuterRadius;

        public RaceTrackShape(float straightHalf, float innerRadius, float outerRadius)
        {
            StraightHalf = straightHalf;
            InnerRadius = innerRadius;
            OuterRadius = outerRadius;
        }

        /// <summary>게이트(0~5)별 주로 반지름 — 1번이 안쪽 펜스 옆.</summary>
        public float LaneRadius(int gate)
            => InnerRadius + (OuterRadius - InnerRadius) * (gate + 0.75f) / (HorseRaceRules.RunnerCount + 0.5f);

        public float LapLength(float radius) => 4f * StraightHalf + 2f * Mathf.PI * radius;

        public float FinishFraction(float radius) => StraightHalf / LapLength(radius);

        public float StartFraction(float radius) => (3f * StraightHalf + Mathf.PI * radius) / LapLength(radius);

        /// <summary>경주 진행도(0 = 게이트, 1 = 결승선)를 주로 위 한 바퀴 비율로.</summary>
        public float LapFractionOfProgress(float progress, float radius)
            => StartFraction(radius) + progress * HorseRaceRules.RaceLaps;

        /// <summary>트랙 중심선 거리(안쪽·바깥 펜스 판정용).</summary>
        public float StadiumDistance(float x, float z)
        {
            float dx = Mathf.Max(Mathf.Abs(x) - StraightHalf, 0f);
            return Mathf.Sqrt(dx * dx + z * z);
        }

        public Vector3 PathPoint(float lapFraction, float radius, out Vector3 forward)
        {
            float a = StraightHalf;
            float s = lapFraction - Mathf.Floor(lapFraction);
            float d = s * LapLength(radius);
            float turn = Mathf.PI * radius;
            if (d < 2f * a)
            {
                forward = Vector3.left;
                return new Vector3(a - d, 0f, radius);
            }
            d -= 2f * a;
            if (d < turn)
            {
                float th = d / radius;
                forward = new Vector3(-Mathf.Cos(th), 0f, -Mathf.Sin(th));
                return new Vector3(-a - radius * Mathf.Sin(th), 0f, radius * Mathf.Cos(th));
            }
            d -= turn;
            if (d < 2f * a)
            {
                forward = Vector3.right;
                return new Vector3(-a + d, 0f, -radius);
            }
            d -= 2f * a;
            float t2 = Mathf.Min(d / radius, Mathf.PI);
            forward = new Vector3(Mathf.Cos(t2), 0f, Mathf.Sin(t2));
            return new Vector3(a + radius * Mathf.Sin(t2), 0f, -radius * Mathf.Cos(t2));
        }
    }

    /// <summary>한 경주에 출전하는 말 한 마리(게이트 번호 = 배열 인덱스 + 1).</summary>
    public struct HorseRunner
    {
        public byte NameIndex;
        public byte CoatIndex;
        public float WinProbability;
        public int WinOdds10;
        public int PlaceOdds10;
    }

    /// <summary>
    /// 미니어처 경마 순수 규칙 — 출전표·고정 배당(하우스 마진 반영)·착순 추첨(플래킷-루스)·정산·결정적 레이스 곡선.
    /// 배당은 10배수 정수(42 = 4.2배)로 주고받아 모든 클라이언트가 같은 값을 쓴다.
    /// </summary>
    public static class HorseRaceRules
    {
        public const int RunnerCount = 6;
        public const int MinOdds10 = 11;
        public const int MaxExactaOdds10 = 3000;
        public const int CurveSamples = 96;

        /// <summary>경주 거리 = 트랙 1.5바퀴(백스트레치 출발 → 홈스트레치 결승).</summary>
        public const float RaceLaps = 1.5f;

        public static readonly string[] HorseNames =
        {
            "번개 발굽", "한밤의 망령", "두더지 특급", "황금 갈기",
            "폭풍 질주", "유령 기수", "새벽 혜성", "붉은 질풍",
            "은빛 그림자", "철가면", "구름 사냥꾼", "행운의 편자",
            "달빛 추격자", "검은 돌풍", "꼬마 폭주", "마지막 주자",
        };

        public const int CoatCount = 6;

        public static string GateLabel(int gate) => $"{gate + 1}번";

        public static string NameOf(in HorseRunner runner)
            => HorseNames[Mathf.Clamp(runner.NameIndex, 0, HorseNames.Length - 1)];

        public static string BetTypeName(HorseBetType type) => type switch
        {
            HorseBetType.Place => "연승",
            HorseBetType.Exacta => "쌍승",
            _ => "단승",
        };

        public static string BetTypeHint(HorseBetType type) => type switch
        {
            HorseBetType.Place => "2착 안에 들면 적중",
            HorseBetType.Exacta => "1·2착을 순서대로 적중",
            _ => "1착을 맞히면 적중",
        };

        public static string FormatOdds(int odds10) => $"{odds10 / 10}.{odds10 % 10}배";

        /// <summary>
        /// 새 출전표 — 말 이름·털색은 겹치지 않게 뽑고, 실력(로그정규)으로 우승 확률을 정한 뒤
        /// 하우스 마진을 뺀 공정 배당을 0.1배 단위로 내림한다.
        /// </summary>
        public static void BuildCard(HorseRunner[] runners, System.Random rng, float houseMargin)
        {
            if (runners == null || runners.Length != RunnerCount)
                throw new ArgumentException("runners 는 6칸이어야 한다", nameof(runners));

            int[] namePool = new int[HorseNames.Length];
            for (int i = 0; i < namePool.Length; i++)
                namePool[i] = i;
            for (int i = namePool.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (namePool[i], namePool[j]) = (namePool[j], namePool[i]);
            }

            int[] coatPool = { 0, 1, 2, 3, 4, 5 };
            for (int i = coatPool.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (coatPool[i], coatPool[j]) = (coatPool[j], coatPool[i]);
            }

            var strength = new double[RunnerCount];
            double sum = 0;
            for (int i = 0; i < RunnerCount; i++)
            {
                // 박스-뮬러 정규분포 → 로그정규 실력(σ 0.55): 1강 2~3중 나머지 약체 구도가 자주 나온다.
                double u1 = 1.0 - rng.NextDouble();
                double u2 = rng.NextDouble();
                double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                strength[i] = Math.Exp(z * 0.55);
                sum += strength[i];
            }

            for (int i = 0; i < RunnerCount; i++)
            {
                runners[i].NameIndex = (byte)namePool[i];
                runners[i].CoatIndex = (byte)coatPool[i];
                runners[i].WinProbability = (float)(strength[i] / sum);
            }
            NormalizeProbabilities(runners);
            RecomputeOdds(runners, houseMargin);
        }

        /// <summary>우승 확률을 [0.03, 0.6] 로 묶은 뒤 합 1로 다시 맞춘다.</summary>
        public static void NormalizeProbabilities(HorseRunner[] runners)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                float sum = 0f;
                for (int i = 0; i < RunnerCount; i++)
                {
                    runners[i].WinProbability = Mathf.Clamp(runners[i].WinProbability, 0.03f, 0.6f);
                    sum += runners[i].WinProbability;
                }
                for (int i = 0; i < RunnerCount; i++)
                    runners[i].WinProbability /= sum;
            }
        }

        public static void RecomputeOdds(HorseRunner[] runners, float houseMargin)
        {
            for (int i = 0; i < RunnerCount; i++)
            {
                runners[i].WinOdds10 = OddsFromProbability(runners[i].WinProbability, houseMargin, MinOdds10, 999);
                runners[i].PlaceOdds10 = OddsFromProbability(PlaceProbability(runners, i), houseMargin, MinOdds10 - 1, 999);
            }
        }

        public static int OddsFromProbability(float probability, float houseMargin, int min10, int max10)
        {
            float p = Mathf.Max(1e-4f, probability);
            float fair = (1f - Mathf.Clamp(houseMargin, 0f, 0.5f)) / p;
            int odds10 = Mathf.FloorToInt(fair * 10f + 1e-4f);
            return Mathf.Clamp(odds10, min10, max10);
        }

        /// <summary>하빌 공식: i 가 2착 안에 들 확률 = p_i + Σ_j p_j · p_i / (1 - p_j).</summary>
        public static float PlaceProbability(HorseRunner[] runners, int i)
        {
            float pi = runners[i].WinProbability;
            float total = pi;
            for (int j = 0; j < RunnerCount; j++)
            {
                if (j == i)
                    continue;
                float pj = runners[j].WinProbability;
                total += pj * pi / Mathf.Max(1e-4f, 1f - pj);
            }
            return Mathf.Clamp01(total);
        }

        /// <summary>하빌 공식: first 가 1착, second 가 2착일 확률.</summary>
        public static float ExactaProbability(HorseRunner[] runners, int first, int second)
        {
            if (first == second || first < 0 || second < 0 || first >= RunnerCount || second >= RunnerCount)
                return 0f;
            float pf = runners[first].WinProbability;
            return pf * runners[second].WinProbability / Mathf.Max(1e-4f, 1f - pf);
        }

        public static int ExactaOdds10(HorseRunner[] runners, int first, int second, float houseMargin)
            => OddsFromProbability(ExactaProbability(runners, first, second), houseMargin, MinOdds10, MaxExactaOdds10);

        public static int OddsFor(HorseRunner[] runners, HorseBetType type, int a, int b, float houseMargin) => type switch
        {
            HorseBetType.Place => runners[a].PlaceOdds10,
            HorseBetType.Exacta => ExactaOdds10(runners, a, b, houseMargin),
            _ => runners[a].WinOdds10,
        };

        /// <summary>플래킷-루스 추첨: 남은 말 중 확률 비례로 1착부터 차례로 뽑는다(하빌 공식과 일치).</summary>
        public static void DrawFinishOrder(HorseRunner[] runners, System.Random rng, int[] order)
        {
            var remaining = new bool[RunnerCount];
            for (int i = 0; i < RunnerCount; i++)
                remaining[i] = true;

            for (int place = 0; place < RunnerCount; place++)
            {
                float total = 0f;
                for (int i = 0; i < RunnerCount; i++)
                {
                    if (remaining[i])
                        total += runners[i].WinProbability;
                }
                float pick = (float)rng.NextDouble() * total;
                int chosen = -1;
                for (int i = 0; i < RunnerCount; i++)
                {
                    if (!remaining[i])
                        continue;
                    chosen = i;
                    pick -= runners[i].WinProbability;
                    if (pick <= 0f)
                        break;
                }
                order[place] = chosen;
                remaining[chosen] = false;
            }
        }

        /// <summary>착순별 결승 도착 시각(초). 1착은 기준 시간 근처, 이후는 0.05~0.5초 간격 — 접전이 자주 나온다.</summary>
        public static void DrawFinishTimes(System.Random rng, float winnerSeconds, float[] finishTimesByPlace)
        {
            float t = winnerSeconds + (float)(rng.NextDouble() * 0.8 - 0.4);
            finishTimesByPlace[0] = t;
            for (int place = 1; place < RunnerCount; place++)
            {
                double r = rng.NextDouble();
                float gap = r < 0.22 ? 0.03f + (float)rng.NextDouble() * 0.05f   // 22% 코 차이 접전
                    : r < 0.75 ? 0.10f + (float)rng.NextDouble() * 0.28f
                    : 0.35f + (float)rng.NextDouble() * 0.45f;
                t += gap;
                finishTimesByPlace[place] = t;
            }
        }

        /// <summary>마권 적중 시 원금 포함 총 반환액(미적중 0). <paramref name="order"/> 는 착순별 게이트.</summary>
        public static int TotalReturn(HorseBetType type, int a, int b, int amount, int odds10, int[] order)
        {
            if (amount <= 0 || order == null || order.Length < 2)
                return 0;
            bool hit = type switch
            {
                HorseBetType.Place => order[0] == a || order[1] == a,
                HorseBetType.Exacta => order[0] == a && order[1] == b,
                _ => order[0] == a,
            };
            return hit ? (int)((long)amount * odds10 / 10) : 0;
        }

        public static bool IsValidBet(HorseBetType type, int a, int b)
        {
            if (a < 0 || a >= RunnerCount)
                return false;
            if (type == HorseBetType.Exacta)
                return b >= 0 && b < RunnerCount && b != a;
            return (byte)type <= (byte)HorseBetType.Exacta;
        }

        public static int PackSelection(HorseBetType type, int a, int b)
            => ((byte)type & 0xFF) | ((a & 0xFF) << 8) | ((Mathf.Max(0, b) & 0xFF) << 16);

        public static void UnpackSelection(int packed, out HorseBetType type, out int a, out int b)
        {
            type = (HorseBetType)(packed & 0xFF);
            a = (packed >> 8) & 0xFF;
            b = (packed >> 16) & 0xFF;
        }

        // ───────────────────────── 결정적 레이스 곡선 ─────────────────────────

        /// <summary>모든 클라이언트가 같은 결과를 내도록 System.Random 대신 쓰는 xorshift32.</summary>
        public struct DeterministicRng
        {
            private uint _state;

            public DeterministicRng(uint seed)
            {
                _state = seed == 0 ? 0x9E3779B9u : seed;
            }

            public uint NextUInt()
            {
                uint x = _state;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                _state = x;
                return x;
            }

            public float Next01() => (NextUInt() & 0xFFFFFF) / 16777216f;

            public float Range(float min, float max) => min + (max - min) * Next01();
        }

        /// <summary>
        /// 말 한 마리의 진행도 곡선(0 → 1, 결승 도착 시각 <paramref name="finishTime"/>)을 만든다.
        /// 출발 가속 + 주행 스타일(선행/추입) + 작은 물결을 더한 속도를 적분해 정확히 결승 시각에 1이 되도록 정규화한다.
        /// <paramref name="curve"/>[k] = 시각 finishTime·k/(N-1) 의 진행도.
        /// </summary>
        public static void BuildProgressCurve(uint seed, int gate, int finishPlace, float finishTime, float[] curve)
        {
            int n = curve.Length;
            var rng = new DeterministicRng(seed ^ (uint)(gate * 0x45D9F3B + 0x1F123BB5));
            rng.NextUInt();

            // 스타일: 음수 = 추입(늦게 치고 나옴), 양수 = 선행(초반 앞서다 지침).
            float style = rng.Range(-1f, 1f);
            if (finishPlace == 0 && rng.Next01() < 0.55f)
                style = rng.Range(-1f, -0.35f);       // 우승마는 절반 넘게 막판 역전 드라마
            else if (finishPlace >= 3 && rng.Next01() < 0.5f)
                style = rng.Range(0.3f, 1f);          // 하위권은 초반 선두 후 실속
            float waveA1 = rng.Range(0.04f, 0.09f);
            float waveF1 = rng.Range(1.3f, 2.6f);
            float waveP1 = rng.Range(0f, 6.2832f);
            float waveA2 = rng.Range(0.02f, 0.05f);
            float waveF2 = rng.Range(3.0f, 5.0f);
            float waveP2 = rng.Range(0f, 6.2832f);

            var speed = new float[n];
            for (int k = 0; k < n; k++)
            {
                float x = (float)k / (n - 1);
                float launch = Mathf.SmoothStep(0.25f, 1f, Mathf.Clamp01(x / 0.09f));
                float pace = 1f + style * 0.30f * (0.55f - x);
                float waves = Mathf.Sin(x * waveF1 * 6.2832f + waveP1) * waveA1
                    + Mathf.Sin(x * waveF2 * 6.2832f + waveP2) * waveA2;
                speed[k] = Mathf.Max(0.12f, launch * (pace + waves));
            }

            curve[0] = 0f;
            for (int k = 1; k < n; k++)
                curve[k] = curve[k - 1] + (speed[k - 1] + speed[k]) * 0.5f;
            float total = Mathf.Max(1e-5f, curve[n - 1]);
            for (int k = 0; k < n; k++)
                curve[k] /= total;
            curve[n - 1] = 1f;
        }

        /// <summary>곡선 표본 사이를 선형 보간한 진행도. 결승 후에는 감속하며 조금 더 달린다(최대 +0.12).</summary>
        public static float EvaluateProgress(float[] curve, float finishTime, float t)
        {
            if (curve == null || curve.Length < 2 || finishTime <= 0f)
                return 0f;
            if (t <= 0f)
                return 0f;
            if (t >= finishTime)
            {
                // 결승선 통과 속도에서 지수 감속(갤럽 아웃).
                int n = curve.Length;
                float endSpeed = (curve[n - 1] - curve[n - 2]) / (finishTime / (n - 1));
                float over = t - finishTime;
                const float tau = 1.6f;
                return 1f + Mathf.Min(0.12f, endSpeed * tau * (1f - Mathf.Exp(-over / tau)));
            }
            float f = t / finishTime * (curve.Length - 1);
            int i = Mathf.Clamp((int)f, 0, curve.Length - 2);
            return Mathf.Lerp(curve[i], curve[i + 1], f - i);
        }
    }
}
