using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 인게임 로비 카지노(슬롯머신·블랙잭·룰렛·경마)의 베팅 한도·배당·연출 시간 설정.
    /// 밸런스 수치는 이 에셋 한곳에서 관리하며 F2 튜닝 창으로도 조정할 수 있다.
    /// </summary>
    [CreateAssetMenu(
        fileName = "CasinoSettings_Default",
        menuName = "GhostHunter/Casino Settings")]
    public sealed class CasinoSettings : ScriptableObject
    {
        [Header("공통 상호작용")]
        [Tooltip("서버가 슬롯머신·블랙잭 테이블 상호작용을 허용하는 최대 거리(m).")]
        [SerializeField, Min(1f)] private float _serverInteractRange = 4.5f;

        [Header("슬롯머신 — 베팅 단계 ($)")]
        [Tooltip("빨강(CLASSIC) 슬롯머신 베팅 단위 목록.")]
        [SerializeField] private int[] _classicSlotBets = { 1, 5, 10, 25 };

        [Tooltip("파랑(HIGH ROLLER VIP) 슬롯머신 베팅 단위 목록.")]
        [SerializeField] private int[] _vipSlotBets = { 5, 10, 25, 50 };

        [Header("슬롯머신 — 연출 시간 (초)")]
        [SerializeField, Min(0.2f)] private float _reel1StopSeconds = 1.05f;
        [SerializeField, Min(0.2f)] private float _reel2StopSeconds = 1.55f;
        [SerializeField, Min(0.2f)] private float _reel3StopSeconds = 2.05f;
        [Tooltip("1·2번 릴이 고액 심볼(벨·두더지·다이아·7)로 맞았을 때 3번 릴 서스펜스 추가 시간(초).")]
        [SerializeField, Min(0f)] private float _anticipationExtraSeconds = 0.85f;
        [SerializeField, Min(0.1f)] private float _winCelebrationSeconds = 1.6f;

        [Header("블랙잭 — 규칙 및 베팅 ($)")]
        [SerializeField, Min(1)] private int _blackjackMinBet = 1;
        [SerializeField, Min(5)] private int _blackjackMaxBet = 250;
        [SerializeField, Min(1)] private int _blackjackDefaultBet = 10;
        [Tooltip("블랙잭 슈에 넣는 카드 덱 수(표준 카지노 6덱 = 312장).")]
        [SerializeField, Range(1, 8)] private int _blackjackDeckCount = 6;
        [Tooltip("슈 잔여 카드가 이 수 미만이면 새 라운드 전 재셔플한다.")]
        [SerializeField, Min(12)] private int _blackjackReshuffleThreshold = 52;
        [Tooltip("블랙잭 초기 배분 시 카드를 한 장씩 슈에서 꺼내는 간격(초).")]
        [SerializeField, Min(0.1f)] private float _blackjackDealCardInterval = 0.36f;
        [Tooltip("초기 카드 배분 완료 후 인슈어런스·턴·홀카드 공개로 넘어가기 전 확인 여유 시간(초).")]
        [SerializeField, Min(0.15f)] private float _blackjackDealCompleteHold = 0.55f;
        [Tooltip("딜러 카드 1장씩 공개·드로우하는 간격(초).")]
        [SerializeField, Min(0.1f)] private float _dealerDrawInterval = 0.55f;
        [Tooltip("정산 결과 표시 후 베팅 단계로 자동 복귀하거나 재베팅할 수 있기까지의 최소 연출 시간(초).")]
        [SerializeField, Min(0.2f)] private float _blackjackSettleHoldSeconds = 1.2f;

        [Header("룰렛 — 베팅 ($) · 유럽식 싱글 제로(37칸)")]
        [Tooltip("룰렛 칩 액면(하단 도크 칩 순서 = 단축키 1~5).")]
        [SerializeField] private int[] _rouletteChipValues = { 1, 5, 10, 25, 50 };
        [Tooltip("인사이드 베팅(스트레이트·스플릿·스트리트·코너·식스 라인) 한 칸 최대 금액.")]
        [SerializeField, Min(1)] private int _rouletteMaxInsidePerSpot = 50;
        [Tooltip("아웃사이드 베팅(컬럼·더즌·레드/블랙·홀/짝·로우/하이) 한 칸 최대 금액.")]
        [SerializeField, Min(1)] private int _rouletteMaxOutsidePerSpot = 200;
        [Tooltip("한 좌석이 한 스핀에 걸 수 있는 총액.")]
        [SerializeField, Min(1)] private int _rouletteMaxTotalPerSeat = 500;

        [Header("룰렛 — 진행 시간 (초)")]
        [Tooltip("누군가 스핀을 요청하면 다른 착석자가 마저 베팅할 수 있도록 기다리는 최대 시간.")]
        [SerializeField, Min(3f)] private float _rouletteCloseCountdownSeconds = 12f;
        [SerializeField, Min(0.3f)] private float _rouletteNoMoreBetsSeconds = 1.1f;
        [Tooltip("공을 던져 포켓에 안착할 때까지의 시간.")]
        [SerializeField, Min(4f)] private float _rouletteSpinSeconds = 7.2f;
        [SerializeField, Min(1f)] private float _rouletteResultHoldSeconds = 4.5f;

        [Header("경마 — 베팅 ($) · 단승 · 연승 · 쌍승 고정 배당")]
        [SerializeField, Min(1)] private int _raceMinBet = 1;
        [SerializeField, Min(1)] private int _raceMaxBetPerTicket = 200;
        [SerializeField, Min(1)] private int _raceMaxTotalPerStation = 500;
        [SerializeField, Range(1, 16)] private int _raceMaxTicketsPerStation = 8;
        [Tooltip("공정 배당에서 빼는 하우스 몫(0.05 = 기대 환수율 약 95%).")]
        [SerializeField, Range(0f, 0.3f)] private float _raceHouseMargin = 0.05f;

        [Header("경마 — 진행 시간 (초)")]
        [Tooltip("첫 마권이 팔린 뒤 출발까지 기다리는 시간(전원 출발 준비 시 3초로 단축).")]
        [SerializeField, Min(5f)] private float _raceBettingSeconds = 25f;
        [Tooltip("마감 후 게이트에 들어가 출발 나팔이 울리는 시간.")]
        [SerializeField, Min(1f)] private float _racePostSeconds = 3.2f;
        [Tooltip("1착 말이 결승선에 닿는 평균 시간(±0.4초).")]
        [SerializeField, Min(6f)] private float _raceWinnerSeconds = 15f;
        [Tooltip("1·2착 차이가 0.08초 미만이면 사진 판독으로 정산을 늦추는 시간.")]
        [SerializeField, Min(0.5f)] private float _racePhotoFinishHoldSeconds = 1.6f;
        [SerializeField, Min(2f)] private float _raceResultHoldSeconds = 7f;

        public float ServerInteractRange => _serverInteractRange;
        public int[] ClassicSlotBets => _classicSlotBets != null && _classicSlotBets.Length > 0 ? _classicSlotBets : new[] { 1, 5, 10, 25 };
        public int[] VipSlotBets => _vipSlotBets != null && _vipSlotBets.Length > 0 ? _vipSlotBets : new[] { 5, 10, 25, 50 };
        public float Reel1StopSeconds => _reel1StopSeconds;
        public float Reel2StopSeconds => _reel2StopSeconds;
        public float Reel3StopSeconds => _reel3StopSeconds;
        public float AnticipationExtraSeconds => _anticipationExtraSeconds;
        public float WinCelebrationSeconds => _winCelebrationSeconds;
        public int BlackjackMinBet => _blackjackMinBet;
        public int BlackjackMaxBet => Mathf.Max(_blackjackMinBet, _blackjackMaxBet);
        public int BlackjackDefaultBet => Mathf.Clamp(_blackjackDefaultBet, _blackjackMinBet, BlackjackMaxBet);
        public int BlackjackDeckCount => _blackjackDeckCount;
        public int BlackjackReshuffleThreshold => _blackjackReshuffleThreshold;
        public float BlackjackDealCardInterval => _blackjackDealCardInterval;
        public float BlackjackDealCompleteHold => _blackjackDealCompleteHold;
        public float DealerDrawInterval => _dealerDrawInterval;
        public float BlackjackSettleHoldSeconds => _blackjackSettleHoldSeconds;

        public int[] RouletteChipValues => _rouletteChipValues != null && _rouletteChipValues.Length > 0 ? _rouletteChipValues : new[] { 1, 5, 10, 25, 50 };
        public int RouletteMaxInsidePerSpot => _rouletteMaxInsidePerSpot;
        public int RouletteMaxOutsidePerSpot => _rouletteMaxOutsidePerSpot;
        public int RouletteMaxTotalPerSeat => _rouletteMaxTotalPerSeat;
        public float RouletteCloseCountdownSeconds => _rouletteCloseCountdownSeconds;
        public float RouletteNoMoreBetsSeconds => _rouletteNoMoreBetsSeconds;
        public float RouletteSpinSeconds => _rouletteSpinSeconds;
        public float RouletteResultHoldSeconds => _rouletteResultHoldSeconds;

        public int RaceMinBet => _raceMinBet;
        public int RaceMaxBetPerTicket => Mathf.Max(_raceMinBet, _raceMaxBetPerTicket);
        public int RaceMaxTotalPerStation => _raceMaxTotalPerStation;
        public int RaceMaxTicketsPerStation => _raceMaxTicketsPerStation;
        public float RaceHouseMargin => _raceHouseMargin;
        public float RaceBettingSeconds => _raceBettingSeconds;
        public float RacePostSeconds => _racePostSeconds;
        public float RaceWinnerSeconds => _raceWinnerSeconds;
        public float RacePhotoFinishHoldSeconds => _racePhotoFinishHoldSeconds;
        public float RaceResultHoldSeconds => _raceResultHoldSeconds;

        public bool IsValidRouletteChip(int amount)
        {
            int[] chips = RouletteChipValues;
            for (int i = 0; i < chips.Length; i++)
            {
                if (chips[i] == amount)
                    return true;
            }
            return false;
        }

        public int RouletteSpotLimit(in RouletteSpot spot)
            => spot.IsInside ? _rouletteMaxInsidePerSpot : _rouletteMaxOutsidePerSpot;

        public int[] GetSlotBets(SlotMachineTier tier) => tier == SlotMachineTier.Vip ? VipSlotBets : ClassicSlotBets;

        public bool IsValidSlotBet(SlotMachineTier tier, int bet)
        {
            int[] bets = GetSlotBets(tier);
            for (int i = 0; i < bets.Length; i++)
            {
                if (bets[i] == bet)
                    return true;
            }
            return false;
        }
    }
}
