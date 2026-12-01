using System;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>카지노 슬롯머신 등급 — 빨강(Classic) · 파랑(VIP High Roller).</summary>
    public enum SlotMachineTier : byte
    {
        Classic = 0,
        Vip = 1,
    }

    /// <summary>슬롯 릴 7종 심볼. <see cref="Mole"/> 는 어떤 심볼도 대체하는 WILD 다.</summary>
    public enum SlotSymbol : byte
    {
        Cherry = 0,
        Clover = 1,
        Bar = 2,
        Bell = 3,
        Mole = 4,
        Diamond = 5,
        Seven = 6,
    }

    /// <summary>당첨 연출 등급.</summary>
    public enum SlotWinTier : byte
    {
        None = 0,
        Small = 1,
        Medium = 2,
        Big = 3,
        Jackpot = 4,
    }

    /// <summary>슬롯 한 판의 확정 결과.</summary>
    public readonly struct SlotSpinOutcome
    {
        public readonly SlotSymbol Reel0;
        public readonly SlotSymbol Reel1;
        public readonly SlotSymbol Reel2;
        public readonly int Multiplier;
        public readonly int Payout;
        public readonly SlotWinTier WinTier;
        public readonly bool HasAnticipation;
        public readonly SlotSymbol MatchedSymbol;
        public readonly bool IsTwoCherry;

        public SlotSpinOutcome(
            SlotSymbol reel0,
            SlotSymbol reel1,
            SlotSymbol reel2,
            int multiplier,
            int payout,
            SlotWinTier winTier,
            bool hasAnticipation,
            SlotSymbol matchedSymbol,
            bool isTwoCherry)
        {
            Reel0 = reel0;
            Reel1 = reel1;
            Reel2 = reel2;
            Multiplier = multiplier;
            Payout = payout;
            WinTier = winTier;
            HasAnticipation = hasAnticipation;
            MatchedSymbol = matchedSymbol;
            IsTwoCherry = isTwoCherry;
        }
    }

    /// <summary>
    /// 3릴 슬롯머신 순수 수학·배당·가중치 추첨 규칙(EditMode 단위 테스트 대상).
    /// Classic(빨강)은 잦은 소액 당첨과 77× 잭팟, VIP(파랑)는 높은 변동성과 100× 잭팟을 제공한다.
    /// Golden Mole(<see cref="SlotSymbol.Mole"/>)은 모든 심볼을 대체하는 WILD 다.
    /// </summary>
    public static class SlotMachineRules
    {
        public const int SymbolCount = 7;

        // 합계 100 — Classic RTP ≈ 98.3%, Hit Rate ≈ 26%
        private static readonly int[] ClassicWeights = { 28, 22, 18, 14, 9, 5, 4 };

        // 합계 100 — VIP High-Roller RTP ≈ 97.4%, 고액 심볼 비중과 배당 상승
        private static readonly int[] VipWeights = { 26, 22, 19, 14, 7, 7, 5 };

        private static readonly int[] ClassicTripleMultipliers = { 3, 5, 8, 15, 30, 40, 77 };
        private static readonly int[] VipTripleMultipliers = { 3, 5, 9, 16, 35, 50, 100 };

        public static int[] GetWeights(SlotMachineTier tier)
            => tier == SlotMachineTier.Vip ? VipWeights : ClassicWeights;

        public static int TripleMultiplier(SlotMachineTier tier, SlotSymbol symbol)
        {
            int index = (int)symbol;
            if (index < 0 || index >= SymbolCount)
                return 0;
            return tier == SlotMachineTier.Vip ? VipTripleMultipliers[index] : ClassicTripleMultipliers[index];
        }

        public static string SymbolName(SlotSymbol symbol) => symbol switch
        {
            SlotSymbol.Cherry => "체리",
            SlotSymbol.Clover => "클로버",
            SlotSymbol.Bar => "BAR",
            SlotSymbol.Bell => "골든 벨",
            SlotSymbol.Mole => "두더지 WILD",
            SlotSymbol.Diamond => "다이아",
            SlotSymbol.Seven => "럭키 7",
            _ => "?",
        };

        /// <summary>가중치 표에서 심볼 하나를 뽑는다(<paramref name="roll"/> 은 0..TotalWeight-1).</summary>
        public static SlotSymbol PickSymbol(SlotMachineTier tier, int roll)
        {
            int[] weights = GetWeights(tier);
            int total = 0;
            for (int i = 0; i < weights.Length; i++)
                total += weights[i];
            int target = ((roll % total) + total) % total;
            int acc = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                acc += weights[i];
                if (target < acc)
                    return (SlotSymbol)i;
            }
            return SlotSymbol.Cherry;
        }

        /// <summary>서버 RNG 로 3개 릴을 추첨하고 배당·서스펜스 여부를 확정한다.</summary>
        public static SlotSpinOutcome RollSpin(SlotMachineTier tier, int bet, System.Random rng)
        {
            if (rng == null)
                throw new ArgumentNullException(nameof(rng));
            int[] weights = GetWeights(tier);
            int total = 0;
            for (int i = 0; i < weights.Length; i++)
                total += weights[i];

            SlotSymbol r0 = PickSymbol(tier, rng.Next(total));
            SlotSymbol r1 = PickSymbol(tier, rng.Next(total));
            SlotSymbol r2 = PickSymbol(tier, rng.Next(total));
            return Evaluate(tier, bet, r0, r1, r2);
        }

        /// <summary>1·2번 릴이 고액 심볼(벨·두더지·다이아·7)로 일치할 때 3번 릴 서스펜스 연출을 켠다.</summary>
        public static bool ShouldTriggerAnticipation(SlotSymbol r0, SlotSymbol r1)
        {
            if (r0 == SlotSymbol.Mole && r1 == SlotSymbol.Mole)
                return true;
            if (r0 == SlotSymbol.Mole)
                return r1 >= SlotSymbol.Bell;
            if (r1 == SlotSymbol.Mole)
                return r0 >= SlotSymbol.Bell;
            return r0 == r1 && r0 >= SlotSymbol.Bell;
        }

        /// <summary>
        /// 1·2번 릴이 고액 서스펜스 조건을 만족할 때 3번 릴에서 노리는 대표 심볼을 반환한다.
        /// (두더지 WILD 2개는 무엇이 나와도 당첨이며 럭키 7 잭팟 가능성을 대표 심볼로 돌려준다.)
        /// </summary>
        public static bool TryGetAnticipationTarget(SlotSymbol r0, SlotSymbol r1, out SlotSymbol targetSymbol)
        {
            if (!ShouldTriggerAnticipation(r0, r1))
            {
                targetSymbol = default;
                return false;
            }
            if (r0 == SlotSymbol.Mole && r1 == SlotSymbol.Mole)
            {
                targetSymbol = SlotSymbol.Seven;
                return true;
            }
            targetSymbol = r0 == SlotSymbol.Mole ? r1 : r0;
            return true;
        }

        /// <summary>확정된 3릴 심볼의 배당과 연출 등급을 계산한다. <see cref="SlotSymbol.Mole"/> 는 WILD 로 동작한다.</summary>
        public static SlotSpinOutcome Evaluate(
            SlotMachineTier tier, int bet, SlotSymbol r0, SlotSymbol r1, SlotSymbol r2)
        {
            bool anticipation = ShouldTriggerAnticipation(r0, r1);
            int safeBet = Math.Max(0, bet);

            // 1) 3-of-a-kind (WILD 포함) 판정.
            if (TryResolveTriple(r0, r1, r2, out SlotSymbol matched))
            {
                int mult = TripleMultiplier(tier, matched);
                int payout = (int)Math.Min((long)safeBet * mult, int.MaxValue);
                SlotWinTier winTier = matched == SlotSymbol.Seven
                    ? SlotWinTier.Jackpot
                    : matched >= SlotSymbol.Mole
                        ? SlotWinTier.Big
                        : matched >= SlotSymbol.Bar
                            ? SlotWinTier.Medium
                            : SlotWinTier.Small;
                return new SlotSpinOutcome(r0, r1, r2, mult, payout, winTier, anticipation, matched, false);
            }

            // 2) 체리 2개 이상(와일드 불포함 체리 2개 또는 체리+와일드 1쌍은 제외하고 순수 체리 2개) → 1× 본전 반환.
            int cherries = (r0 == SlotSymbol.Cherry ? 1 : 0)
                + (r1 == SlotSymbol.Cherry ? 1 : 0)
                + (r2 == SlotSymbol.Cherry ? 1 : 0);
            if (cherries >= 2)
            {
                return new SlotSpinOutcome(r0, r1, r2, 1, safeBet, SlotWinTier.Small, anticipation, SlotSymbol.Cherry, true);
            }

            return new SlotSpinOutcome(r0, r1, r2, 0, 0, SlotWinTier.None, anticipation, SlotSymbol.Cherry, false);
        }

        private static bool TryResolveTriple(SlotSymbol r0, SlotSymbol r1, SlotSymbol r2, out SlotSymbol matched)
        {
            if (r0 == SlotSymbol.Mole && r1 == SlotSymbol.Mole && r2 == SlotSymbol.Mole)
            {
                matched = SlotSymbol.Mole;
                return true;
            }

            SlotSymbol nonWild = SlotSymbol.Mole;
            if (r0 != SlotSymbol.Mole)
                nonWild = r0;
            if (r1 != SlotSymbol.Mole)
            {
                if (nonWild != SlotSymbol.Mole && nonWild != r1)
                {
                    matched = default;
                    return false;
                }
                nonWild = r1;
            }
            if (r2 != SlotSymbol.Mole)
            {
                if (nonWild != SlotSymbol.Mole && nonWild != r2)
                {
                    matched = default;
                    return false;
                }
                nonWild = r2;
            }

            matched = nonWild;
            return true;
        }

        /// <summary>모든 7³ = 343 조합의 정확한 기대 환수율(RTP)을 계산한다(단위 테스트 검증용).</summary>
        public static double ComputeExactRtp(SlotMachineTier tier)
        {
            int[] w = GetWeights(tier);
            double total = 0;
            for (int i = 0; i < SymbolCount; i++)
                total += w[i];

            double expected = 0;
            for (int a = 0; a < SymbolCount; a++)
            {
                for (int b = 0; b < SymbolCount; b++)
                {
                    for (int c = 0; c < SymbolCount; c++)
                    {
                        double p = (w[a] / total) * (w[b] / total) * (w[c] / total);
                        SlotSpinOutcome o = Evaluate(tier, 1, (SlotSymbol)a, (SlotSymbol)b, (SlotSymbol)c);
                        expected += p * o.Multiplier;
                    }
                }
            }
            return expected;
        }
    }
}
