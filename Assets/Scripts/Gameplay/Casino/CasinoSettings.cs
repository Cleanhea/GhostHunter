using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 인게임 로비 카지노(슬롯머신·블랙잭)의 베팅 한도·배당·연출 시간 설정.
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
