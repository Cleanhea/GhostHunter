using System;
using System.Collections.Generic;

namespace GhostHunter.Gameplay.Casino
{
    public enum CardSuit : byte
    {
        Spades = 0,
        Hearts = 1,
        Diamonds = 2,
        Clubs = 3,
    }

    public enum CardRank : byte
    {
        Ace = 1,
        Two = 2,
        Three = 3,
        Four = 4,
        Five = 5,
        Six = 6,
        Seven = 7,
        Eight = 8,
        Nine = 9,
        Ten = 10,
        Jack = 11,
        Queen = 12,
        King = 13,
    }

    /// <summary>표준 트럼프 카드 1장(1바이트 0..51 직렬화 가능).</summary>
    public readonly struct PlayingCard : IEquatable<PlayingCard>
    {
        public readonly CardSuit Suit;
        public readonly CardRank Rank;

        public PlayingCard(CardSuit suit, CardRank rank)
        {
            Suit = suit;
            Rank = rank;
        }

        public bool IsRed => Suit == CardSuit.Hearts || Suit == CardSuit.Diamonds;

        /// <summary>블랙잭 기본 점수(A=11, 2..10=액면, J/Q/K=10).</summary>
        public int BlackjackValue => Rank switch
        {
            CardRank.Ace => 11,
            CardRank.Jack or CardRank.Queen or CardRank.King => 10,
            _ => (int)Rank,
        };

        public byte ToByte() => (byte)((int)Suit * 13 + ((int)Rank - 1));

        public static PlayingCard FromByte(byte code)
        {
            int clamped = Math.Clamp((int)code, 0, 51);
            return new PlayingCard((CardSuit)(clamped / 13), (CardRank)(clamped % 13 + 1));
        }

        public string RankLabel => Rank switch
        {
            CardRank.Ace => "A",
            CardRank.Jack => "J",
            CardRank.Queen => "Q",
            CardRank.King => "K",
            _ => ((int)Rank).ToString(),
        };

        public string SuitSymbol => Suit switch
        {
            CardSuit.Spades => "\u2660",
            CardSuit.Hearts => "\u2665",
            CardSuit.Diamonds => "\u2666",
            CardSuit.Clubs => "\u2663",
            _ => "?",
        };

        public bool Equals(PlayingCard other) => Suit == other.Suit && Rank == other.Rank;
        public override bool Equals(object obj) => obj is PlayingCard other && Equals(other);
        public override int GetHashCode() => HashCode.Combine((byte)Suit, (byte)Rank);
        public override string ToString() => $"{RankLabel}{SuitSymbol}";
    }

    public readonly struct HandEvaluation
    {
        public readonly int Total;
        public readonly bool IsSoft;
        public readonly bool IsBust;
        public readonly bool IsNaturalBlackjack;

        public HandEvaluation(int total, bool isSoft, bool isBust, bool isNaturalBlackjack)
        {
            Total = total;
            IsSoft = isSoft;
            IsBust = isBust;
            IsNaturalBlackjack = isNaturalBlackjack;
        }

        /// <summary>소프트 에이스(예: A+6)는 "7 / 17" 로, 그 외에는 확정 숫자로 표기한다.</summary>
        public string DisplayLabel => IsNaturalBlackjack ? "BJ 21"
            : IsBust ? $"BUST ({Total})"
            : IsSoft && Total < 21 ? $"{Total - 10} / {Total}"
            : Total.ToString();
    }

    public enum BlackjackPhase : byte
    {
        Betting = 0,
        Insurance = 1,
        PlayerTurn = 2,
        DealerTurn = 3,
        Settled = 4,
        Dealing = 5,
    }

    public enum BlackjackHandOutcome : byte
    {
        None = 0,
        Blackjack = 1,
        Win = 2,
        Push = 3,
        Lose = 4,
        Bust = 5,
        Surrender = 6,
    }

    /// <summary>
    /// 카지노 6덱 블랙잭 순수 규칙(EditMode 단위 테스트 대상).
    /// 3:2 내추럴 블랙잭 · 딜러 S17 · 더블 다운 · 스플릿 · 인슈어런스(2:1) · 레이트 서렌더.
    /// </summary>
    public static class BlackjackRules
    {
        public static HandEvaluation EvaluateHand(IReadOnlyList<PlayingCard> cards, bool isSplitHand = false)
        {
            if (cards == null || cards.Count == 0)
                return new HandEvaluation(0, false, false, false);

            int total = 0;
            int acesAsEleven = 0;
            for (int i = 0; i < cards.Count; i++)
            {
                PlayingCard card = cards[i];
                if (card.Rank == CardRank.Ace)
                {
                    total += 11;
                    acesAsEleven++;
                }
                else
                {
                    total += card.BlackjackValue;
                }
            }

            while (total > 21 && acesAsEleven > 0)
            {
                total -= 10;
                acesAsEleven--;
            }

            bool isSoft = acesAsEleven > 0;
            bool isBust = total > 21;
            bool isNatural = !isSplitHand && cards.Count == 2 && total == 21;
            return new HandEvaluation(total, isSoft, isBust, isNatural);
        }

        /// <summary>딜러 S17 규칙 — 17 미만이면 반드시 히트, 소프트 17 포함 17 이상이면 스탠드.</summary>
        public static bool DealerMustHit(IReadOnlyList<PlayingCard> dealerCards)
            => EvaluateHand(dealerCards).Total < 17;

        /// <summary>더블 다운 가능 여부 — 정확히 2장이고 팀 잔액이 현재 핸드 베팅 이상일 때.</summary>
        public static bool CanDoubleDown(IReadOnlyList<PlayingCard> cards, int handBet, int sharedBalance)
            => cards != null && cards.Count == 2 && handBet > 0 && sharedBalance >= handBet;

        /// <summary>스플릿 가능 여부 — 미분할 2장이고 두 카드의 블랙잭 점수가 같으며 잔액이 베팅 이상일 때.</summary>
        public static bool CanSplit(IReadOnlyList<PlayingCard> cards, bool alreadySplit, int handBet, int sharedBalance)
            => !alreadySplit && cards != null && cards.Count == 2
               && cards[0].BlackjackValue == cards[1].BlackjackValue
               && handBet > 0 && sharedBalance >= handBet;

        /// <summary>레이트 서렌더 가능 여부 — 미분할 초기 2장이고 베팅이 $2 이상일 때(절반 반환).</summary>
        public static bool CanSurrender(IReadOnlyList<PlayingCard> cards, bool alreadySplit, int handBet)
            => !alreadySplit && cards != null && cards.Count == 2 && handBet >= 2;

        /// <summary>인슈어런스 비용 — 원 베팅의 절반(최소 $1).</summary>
        public static int InsuranceCost(int bet) => bet >= 2 ? bet / 2 : 1;

        /// <summary>인슈어런스 적중(딜러 블랙잭) 시 총 반환액 — 원금 + 2:1 배당 = 3배.</summary>
        public static int InsurancePayout(int insuranceBet, bool dealerNaturalBlackjack)
            => dealerNaturalBlackjack && insuranceBet > 0 ? insuranceBet * 3 : 0;

        /// <summary>
        /// 플레이어 핸드 1개와 딜러 핸드를 정산해 (결과, 총 반환액)을 돌려준다.
        /// 총 반환액은 베팅 시 이미 차감한 원금을 포함한 금액이다(승리 2배, 내추럴 BJ 2.5배, 푸시 1배, 패배 0).
        /// </summary>
        public static (BlackjackHandOutcome Outcome, int Payout) SettleHand(
            IReadOnlyList<PlayingCard> playerCards,
            int bet,
            bool isSplitHand,
            bool surrendered,
            IReadOnlyList<PlayingCard> dealerCards)
        {
            if (bet <= 0)
                return (BlackjackHandOutcome.None, 0);

            if (surrendered)
                return (BlackjackHandOutcome.Surrender, bet / 2);

            HandEvaluation player = EvaluateHand(playerCards, isSplitHand);
            if (player.IsBust)
                return (BlackjackHandOutcome.Bust, 0);

            HandEvaluation dealer = EvaluateHand(dealerCards, false);

            if (player.IsNaturalBlackjack)
            {
                if (dealer.IsNaturalBlackjack)
                    return (BlackjackHandOutcome.Push, bet);
                // 3:2 배당 (원금 + 1.5× 베팅). 홀수 베팅은 소수점 버림으로 표준 카지노 규칙 준수.
                int payout = bet + (bet * 3) / 2;
                return (BlackjackHandOutcome.Blackjack, payout);
            }

            if (dealer.IsNaturalBlackjack)
                return (BlackjackHandOutcome.Lose, 0);

            if (dealer.IsBust || player.Total > dealer.Total)
                return (BlackjackHandOutcome.Win, bet * 2);

            if (player.Total == dealer.Total)
                return (BlackjackHandOutcome.Push, bet);

            return (BlackjackHandOutcome.Lose, 0);
        }

        /// <summary>다중 덱 슈를 채우고 Fisher-Yates 로 셔플한다.</summary>
        public static void BuildShuffledShoe(List<PlayingCard> shoe, int deckCount, System.Random rng)
        {
            if (shoe == null)
                throw new ArgumentNullException(nameof(shoe));
            if (rng == null)
                throw new ArgumentNullException(nameof(rng));

            shoe.Clear();
            int decks = Math.Max(1, deckCount);
            for (int d = 0; d < decks; d++)
            {
                for (int code = 0; code < 52; code++)
                    shoe.Add(PlayingCard.FromByte((byte)code));
            }

            for (int i = shoe.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (shoe[i], shoe[j]) = (shoe[j], shoe[i]);
            }
        }
    }
}
