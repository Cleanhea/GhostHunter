using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>블랙잭 한 핸드(스플릿 시 좌석당 최대 2핸드) 상태.</summary>
    public sealed class BlackjackHandState
    {
        public readonly List<PlayingCard> Cards = new(8);
        public int Bet;
        public bool IsStanding;
        public bool IsDoubled;
        public bool IsSurrendered;
        public BlackjackHandOutcome Outcome;
        public int Payout;

        public void Clear()
        {
            Cards.Clear();
            Bet = 0;
            IsStanding = false;
            IsDoubled = false;
            IsSurrendered = false;
            Outcome = BlackjackHandOutcome.None;
            Payout = 0;
        }
    }

    /// <summary>블랙잭 테이블 좌석 1개(최대 4인 동시 착석).</summary>
    public sealed class BlackjackSeatState
    {
        public const ulong EmptyOccupant = ulong.MaxValue;

        public ulong OccupantClientId = EmptyOccupant;
        public string OccupantName = string.Empty;
        public int StagedBet = 10;
        public int LastBet = 10;
        public bool HasSplit;
        public bool InsuranceDecided;
        public int InsuranceBet;
        public int InsurancePayout;
        public readonly BlackjackHandState[] Hands = { new(), new() };

        public bool IsOccupied => OccupantClientId != EmptyOccupant;
        public int ActiveHandCount => HasSplit ? 2 : 1;

        public void ClearRound()
        {
            HasSplit = false;
            InsuranceDecided = false;
            InsuranceBet = 0;
            InsurancePayout = 0;
            Hands[0].Clear();
            Hands[1].Clear();
        }
    }

    /// <summary>
    /// 카지노 홀에 배치된 3D 블랙잭 테이블(최대 4인 동시 착석 · 실제 의자 배치와 1:1 정렬).
    /// 녹색 벨벳 펠트 매트 위에 실제 크기의 3D 트럼프 카드(슈 슬라이드 + 3D 홀카드 뒤집기),
    /// 액면별 3D 포커 칩 스택, 클릭 가능한 3D 베팅 칩 랙을 배치해 별도 팝업 없이 3D 테이블에서 직접 플레이한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CasinoBlackjackTable : MonoBehaviour
    {
        public const int MaxSeats = 4;
        private const int CelebrationCoinPoolSize = 32;
        private const int CelebrationSparkPoolSize = 24;
        private const float FeltMatY = 0.834f;
        private const float FeltY = 0.838f;
        private const float CardWidth = 0.138f;
        private const float CardLength = 0.192f;

        private static readonly int[] RackDenominations = { 1, 5, 10, 25, 50 };
        private static readonly Vector3 ShoeLocalPos = new(-0.62f, FeltY + 0.03f, -0.24f);

        // 실제 InGameLobby 의자 배치와 1:1 대응:
        // Seat 0 = 중앙(Chair_06), Seat 1 = 좌측(Chair_05), Seat 2 = 우측(Chair_07), Seat 3 = 좌측 끝(Chair_04).
        private static readonly Vector3[] SeatCardAnchors =
        {
            new(0.00f, FeltY + 0.022f, 0.125f),
            new(0.42f, FeltY + 0.022f, 0.065f),
            new(-0.42f, FeltY + 0.022f, 0.065f),
            new(0.62f, FeltY + 0.022f, -0.075f),
        };
        private static readonly Vector3[] SeatChipAnchors =
        {
            new(0.00f, FeltY, 0.255f),
            new(0.43f, FeltY, 0.195f),
            new(-0.43f, FeltY, 0.195f),
            new(0.67f, FeltY, 0.020f),
        };
        private static readonly Vector3[] SeatChairBodyPos =
        {
            new(0.00f, 0.02f, 1.05f),
            new(0.75f, 0.02f, 0.85f),
            new(-0.75f, 0.02f, 0.85f),
            new(1.28f, 0.02f, 0.30f),
        };
        private static readonly Vector3[] SeatCameraPos =
        {
            new(0.00f, 1.32f, 0.66f),
            new(0.48f, 1.32f, 0.56f),
            new(-0.48f, 1.32f, 0.56f),
            new(0.82f, 1.32f, 0.18f),
        };
        private static readonly Vector3[] SeatCameraLookAt =
        {
            new(0.00f, 0.85f, -0.02f),
            new(0.06f, 0.85f, -0.03f),
            new(-0.06f, 0.85f, -0.03f),
            new(0.12f, 0.85f, -0.05f),
        };
        private static readonly float[] SeatYawAngles = { 0f, -24f, 24f, -48f };

        private sealed class CardVisual
        {
            public GameObject Root;
            public MeshRenderer FrontRenderer;
            public Material FrontMaterial;
            public Vector3 StartPos;
            public Vector3 TargetPos;
            public Quaternion TargetRot;
            public float SlideElapsed;
            public float FlipCurrent;
            public float FlipTarget;
            public PlayingCard Card;
        }

        private sealed class ClickableChipStack
        {
            public int Denomination;
            public Transform Root;
            public Collider Hitbox;
            public Vector3 BaseLocalPos;
            public float HoverLift;
        }

        private CasinoLobbyManager _manager;
        private CasinoArtGenerator _art;
        private CasinoSoundBank _sound;

        // 동기화된 테이블 상태.
        public int TableId { get; private set; } = -1;
        public BlackjackPhase Phase { get; internal set; } = BlackjackPhase.Betting;
        public int ShoeRemaining { get; internal set; } = 312;
        public int ActiveSeatIndex { get; internal set; } = -1;
        public int ActiveHandIndex { get; internal set; }
        public bool DealerHoleRevealed { get; internal set; }
        public int RoundNumber { get; internal set; }
        public string StatusBanner { get; internal set; } = string.Empty;
        public readonly List<PlayingCard> DealerCards = new(8);
        public readonly BlackjackSeatState[] Seats = { new(), new(), new(), new() };

        // 3D 펠트 연출 오브젝트.
        private GameObject _visualRoot;
        private Mesh _feltMesh;
        private Material _feltMat;
        private Material _cardBackMat;
        private Mesh _cardFrontMesh;
        private Mesh _cardBackMesh;
        private Transform _activeHandRing;
        private Material _activeHandRingMat;
        private readonly Dictionary<int, Material> _chipMaterials = new();
        private readonly List<CardVisual> _dealerVisuals = new();
        private readonly List<CardVisual>[,] _seatVisuals = new List<CardVisual>[MaxSeats, 2];
        private readonly List<GameObject> _chipObjects = new();
        private GameObject _rackRoot;
        private readonly List<ClickableChipStack> _rackStacks = new();
        private Light _activeSeatLight;
        private Light _celebrationLight;
        private Transform[] _fxCoins;
        private Vector3[] _fxCoinVel;
        private float[] _fxCoinLife;
        private Material _fxCoinMat;
        private Transform[] _fxSparks;
        private Vector3[] _fxSparkVel;
        private float[] _fxSparkLife;
        private Material[] _fxSparkMats;
        private int _pendingFxCoins;
        private float _nextFxCoinAt;
        private int _pendingFxSparks;
        private float _nextFxSparkAt;
        private float _tableStrobeRemaining;
        private BlackjackHandOutcome _tableStrobeOutcome;
        private int _lastCelebratedRound = -1;
        private bool _lastLocalDoubled;
        private bool _lastLocalNaturalBj;
        private int _localSeatedIndex = -1;
        private int _hoveredChipDenom = -1;
        private int _lastCardCountSound;
        private bool _lastHoleRevealed;

        private bool IsLocalSeated => _manager != null && _manager.ActiveBlackjack == this;

        public event Action StateUpdated;

        public int OccupiedSeatCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxSeats; i++)
                {
                    if (Seats[i].IsOccupied)
                        count++;
                }
                return count;
            }
        }

        public string InteractionPrompt
        {
            get
            {
                int seated = OccupiedSeatCount;
                string status = Phase == BlackjackPhase.Betting ? "베팅 대기" : "진행 중";
                return $"E: 블랙잭 테이블 착석 ({seated}/{MaxSeats} · {status})";
            }
        }

        public int FindSeatOf(ulong clientId)
        {
            for (int i = 0; i < MaxSeats; i++)
            {
                if (Seats[i].IsOccupied && Seats[i].OccupantClientId == clientId)
                    return i;
            }
            return -1;
        }

        /// <summary>좌석 인덱스에 대응하는 실제 카지노 의자(Chair_04~07) 위치와 테이블 방향 회전.</summary>
        public Pose GetSeatBodyPose(int seatIndex)
        {
            int idx = Mathf.Clamp(seatIndex, 0, MaxSeats - 1);
            Vector3 pos = transform.TransformPoint(SeatChairBodyPos[idx]);
            Vector3 target = transform.TransformPoint(new Vector3(0f, 0.02f, -0.10f));
            Vector3 flat = target - pos;
            flat.y = 0f;
            Quaternion rot = flat.sqrMagnitude > 0.001f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : transform.rotation;
            return new Pose(pos, rot);
        }

        /// <summary>좌석 착석 시 3D 펠트·카드·칩·동료 좌석을 자연스럽게 내려다보는 1인칭 시점 포즈.</summary>
        public Pose GetSeatCameraPose(int seatIndex)
        {
            int idx = Mathf.Clamp(seatIndex, 0, MaxSeats - 1);
            Vector3 pos = transform.TransformPoint(SeatCameraPos[idx]);
            Vector3 lookAt = transform.TransformPoint(SeatCameraLookAt[idx]);
            return new Pose(pos, Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up));
        }

        public Vector3 GetDealerBadgeWorldPos()
            => transform.TransformPoint(new Vector3(0.32f, FeltY + 0.055f, -0.195f));

        public Vector3 GetShoeBadgeWorldPos()
            => transform.TransformPoint(new Vector3(-0.62f, FeltY + 0.140f, -0.24f));

        public Vector3 GetBannerWorldPos()
            => transform.TransformPoint(new Vector3(0f, FeltY + 0.065f, -0.035f));

        public Vector3 GetSeatBadgeWorldPos(int seatIndex)
        {
            int idx = Mathf.Clamp(seatIndex, 0, MaxSeats - 1);
            Vector3 c = SeatCardAnchors[idx];
            Quaternion rot = Quaternion.Euler(0f, SeatYawAngles[idx], 0f);
            // 카드 묶음 왼쪽(+right)으로 충분한 여백을 띄워 2~3장 펼쳐져도 절대 겹치지 않는다.
            Vector3 side = c + (rot * Vector3.right) * 0.295f;
            return transform.TransformPoint(new Vector3(side.x, FeltY + 0.048f, side.z + 0.01f));
        }

        public void SetLocalSeatedIndex(int seatIndex)
        {
            _localSeatedIndex = seatIndex;
            RebuildBettingChipRack();
        }

        /// <summary>베팅 단계에서 펠트 앞쪽의 클릭 가능한 3D 포커 칩 스택을 레이캐스트한다.</summary>
        public bool TryRaycastBettingChip(Ray ray, out int denomination, out string hint)
        {
            denomination = 0;
            hint = string.Empty;
            if (_rackRoot == null || !_rackRoot.activeSelf)
                return false;

            float bestDist = 4f;
            for (int i = 0; i < _rackStacks.Count; i++)
            {
                ClickableChipStack s = _rackStacks[i];
                if (s.Hitbox != null && s.Hitbox.Raycast(ray, out RaycastHit hit, bestDist))
                {
                    bestDist = hit.distance;
                    denomination = s.Denomination;
                    hint = $"좌클릭: +${s.Denomination} 칩 베팅 추가";
                }
            }
            return denomination > 0;
        }

        public void SetHoveredChip(int denomination) => _hoveredChipDenom = denomination;

        internal void AttachManager(CasinoLobbyManager manager, int tableId, CasinoArtGenerator art, CasinoSoundBank sound)
        {
            _manager = manager;
            TableId = tableId;
            _art = art;
            _sound = sound;
            for (int s = 0; s < MaxSeats; s++)
            {
                _seatVisuals[s, 0] = new List<CardVisual>();
                _seatVisuals[s, 1] = new List<CardVisual>();
                Seats[s].StagedBet = manager != null && manager.Settings != null ? manager.Settings.BlackjackDefaultBet : 10;
                Seats[s].LastBet = Seats[s].StagedBet;
            }
            BuildVisualRoot();
        }

        public void RequestInteract()
        {
            if (_manager != null)
                _manager.RequestOpenBlackjack(this);
        }

        /// <summary>네트워크 스냅샷 적용 직후 3D 펠트 카드·칩·효과음을 갱신하고 World-Space UI 에 알린다.</summary>
        internal void NotifyStateChanged(bool playChipSound = false)
        {
            if (playChipSound)
                PlaySound(CasinoSfx.ChipClack, 0.72f, 0.96f + UnityEngine.Random.Range(0f, 0.08f));

            Sync3DTableVisuals();
            UpdateRackVisibility();
            StateUpdated?.Invoke();
        }

        /// <summary>같은 라운드 정산 연출이 중복 발동되지 않도록 1회만 소비한다.</summary>
        internal bool TryConsumeRoundCelebration()
        {
            if (RoundNumber <= 0 || _lastCelebratedRound == RoundNumber)
                return false;
            _lastCelebratedRound = RoundNumber;
            return true;
        }

        /// <summary>승리·블랙잭·버스트 시 3D 벨벳 펠트 위에서 골드 코인·HDR 불꽃 분수와 스트로브 조명을 터뜨린다.</summary>
        internal void TriggerTableCelebration(BlackjackHandOutcome bestOutcome)
        {
            _tableStrobeOutcome = bestOutcome;
            switch (bestOutcome)
            {
                case BlackjackHandOutcome.Blackjack:
                    _tableStrobeRemaining = 3.2f;
                    _pendingFxCoins = 32;
                    _pendingFxSparks = 24;
                    _nextFxCoinAt = 0f;
                    _nextFxSparkAt = 0f;
                    break;
                case BlackjackHandOutcome.Win:
                    _tableStrobeRemaining = 2.1f;
                    _pendingFxCoins = 20;
                    _pendingFxSparks = 16;
                    _nextFxCoinAt = 0f;
                    _nextFxSparkAt = 0f;
                    break;
                case BlackjackHandOutcome.Bust:
                case BlackjackHandOutcome.Lose:
                    _tableStrobeRemaining = 0.95f;
                    break;
            }
        }

        private void Update()
        {
            if (_visualRoot == null)
                return;

            float dt = Time.deltaTime;
            AnimateCardList(_dealerVisuals, dt);
            for (int s = 0; s < MaxSeats; s++)
            {
                AnimateCardList(_seatVisuals[s, 0], dt);
                AnimateCardList(_seatVisuals[s, 1], dt);
            }

            // 3D 클릭 가능 베팅 칩 호버 팝업 애니메이션.
            for (int i = 0; i < _rackStacks.Count; i++)
            {
                ClickableChipStack st = _rackStacks[i];
                if (st.Root == null)
                    continue;
                float target = st.Denomination == _hoveredChipDenom ? 0.018f : 0f;
                st.HoverLift = Mathf.MoveTowards(st.HoverLift, target, dt * 0.14f);
                st.Root.localPosition = st.BaseLocalPos + new Vector3(0f, st.HoverLift, 0f);
            }

            bool showTurn = Phase == BlackjackPhase.PlayerTurn && ActiveSeatIndex is >= 0 and < MaxSeats;
            if (_activeSeatLight != null)
            {
                _activeSeatLight.enabled = showTurn;
                if (showTurn)
                {
                    Vector3 anchor = ActiveHandLocalPosition(ActiveSeatIndex, ActiveHandIndex);
                    _activeSeatLight.transform.localPosition = new Vector3(anchor.x, FeltY + 0.36f, anchor.z);
                    _activeSeatLight.intensity = 0.48f + 0.16f * Mathf.Sin(Time.time * 5.5f);
                }
            }

            if (_activeHandRing != null)
                _activeHandRing.gameObject.SetActive(false);

            UpdateTableFireworks(dt);
            UpdateLocalTension();
        }

        private void OnDestroy()
        {
            ClearAllCardVisuals();
            ClearChips();
            foreach (KeyValuePair<int, Material> pair in _chipMaterials)
                DestroyRuntime(pair.Value);
            _chipMaterials.Clear();
            if (_fxSparkMats != null)
            {
                for (int i = 0; i < _fxSparkMats.Length; i++)
                    DestroyRuntime(_fxSparkMats[i]);
            }
            DestroyRuntime(_fxCoinMat);
            DestroyRuntime(_feltMat);
            DestroyRuntime(_feltMesh);
            DestroyRuntime(_activeHandRingMat);
            DestroyRuntime(_cardBackMat);
            DestroyRuntime(_cardFrontMesh);
            DestroyRuntime(_cardBackMesh);
            DestroyRuntime(_visualRoot);
        }

        private Vector3 ActiveHandLocalPosition(int seatIdx, int handIdx)
        {
            Vector3 basePos = SeatCardAnchors[seatIdx];
            if (!Seats[seatIdx].HasSplit)
                return basePos;
            Quaternion rot = Quaternion.Euler(0f, SeatYawAngles[seatIdx], 0f);
            Vector3 right = rot * Vector3.right;
            return handIdx == 0 ? basePos + right * 0.088f : basePos - right * 0.088f;
        }

        private void Sync3DTableVisuals()
        {
            if (_visualRoot == null || _art == null)
                return;

            int totalCardsNow = DealerCards.Count;
            for (int s = 0; s < MaxSeats; s++)
            {
                totalCardsNow += Seats[s].Hands[0].Cards.Count;
                totalCardsNow += Seats[s].Hands[1].Cards.Count;
            }

            bool localDoubledNow = false;
            bool localNaturalBjNow = false;
            if (_localSeatedIndex is >= 0 and < MaxSeats)
            {
                BlackjackSeatState ls = Seats[_localSeatedIndex];
                localDoubledNow = ls.Hands[0].IsDoubled || (ls.HasSplit && ls.Hands[1].IsDoubled);
                localNaturalBjNow = ls.Hands[0].Bet > 0 && !ls.HasSplit
                    && BlackjackRules.EvaluateHand(ls.Hands[0].Cards).IsNaturalBlackjack;
            }

            if (totalCardsNow > _lastCardCountSound)
            {
                PlaySound(CasinoSfx.CardSlide, 0.65f, 0.95f + UnityEngine.Random.Range(0f, 0.12f));
                PlaySound(CasinoSfx.CardSlap, 0.62f, 0.94f + UnityEngine.Random.Range(0f, 0.14f));
                if (IsLocalSeated && _manager.Juice != null)
                {
                    if (Phase == BlackjackPhase.Dealing)
                        _manager.Juice.TriggerImpact(0.14f, -1.2f, UnityEngine.Random.Range(-1.2f, 1.2f), 0.35f, 0.06f);
                    else
                        _manager.Juice.TriggerImpact(0.24f, -2.4f, UnityEngine.Random.Range(-2.6f, 2.6f), 0.70f, 0.12f);
                }
            }
            if (localNaturalBjNow && !_lastLocalNaturalBj && Phase == BlackjackPhase.Dealing)
            {
                PlaySound(CasinoSfx.CardFlip, 0.85f, 1.18f);
                if (IsLocalSeated && _manager.Juice != null)
                {
                    _manager.Juice.TriggerImpact(0.32f, -3.2f, 0f, 1.2f, 0.16f,
                        new Color(1f, 0.86f, 0.32f, 1f), 0.20f);
                }
            }
            if (localDoubledNow && !_lastLocalDoubled && IsLocalSeated && _manager.Juice != null)
            {
                PlaySound(CasinoSfx.ImpactBass, 0.88f, 1.08f);
                _manager.Juice.TriggerImpact(0.72f, -7.8f, -7.5f, 3.0f, 0.58f, new Color(1f, 0.78f, 0.22f, 1f), 0.32f);
                _manager.Juice.TriggerActionCallout("DOUBLE DOWN!!", "베팅 2배 · 단 한 장의 승부!!", new Color(1f, 0.80f, 0.24f, 1f), 0.95f);
            }
            if (DealerHoleRevealed && !_lastHoleRevealed && DealerCards.Count >= 2)
            {
                PlaySound(CasinoSfx.CardFlip, 0.86f, 1f);
                if (IsLocalSeated && _manager.Juice != null)
                {
                    PlaySound(CasinoSfx.ImpactBass, 0.72f, 1.02f);
                    _manager.Juice.TriggerImpact(0.56f, -5.8f, 5.0f, 2.5f, 0.45f, Color.white, 0.22f);
                }
            }

            _lastCardCountSound = totalCardsNow;
            _lastHoleRevealed = DealerHoleRevealed;
            _lastLocalDoubled = localDoubledNow;
            _lastLocalNaturalBj = localNaturalBjNow;

            // 1) 딜러 카드 3D 동기화(착석자 시선으로 12° 살짝 세워 원근 찌그러짐 제거).
            SyncCardRow(_dealerVisuals, DealerCards, new Vector3(0f, FeltY + 0.018f, -0.195f), 0f, isDealer: true);

            // 2) 좌석별 핸드(스플릿 포함) 3D 동기화.
            for (int s = 0; s < MaxSeats; s++)
            {
                BlackjackSeatState seat = Seats[s];
                Vector3 basePos = SeatCardAnchors[s];
                float yaw = SeatYawAngles[s];
                Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
                Vector3 right = rot * Vector3.right;

                if (seat.HasSplit)
                {
                    SyncCardRow(_seatVisuals[s, 0], seat.Hands[0].Cards, basePos + right * 0.135f, yaw, false);
                    SyncCardRow(_seatVisuals[s, 1], seat.Hands[1].Cards, basePos - right * 0.135f, yaw, false);
                }
                else
                {
                    SyncCardRow(_seatVisuals[s, 0], seat.Hands[0].Cards, basePos, yaw, false);
                    SyncCardRow(_seatVisuals[s, 1], null, basePos, yaw, false);
                }
            }

            // 3) 3D 칩 스택 동기화.
            Rebuild3DChips();
        }

        private void SyncCardRow(List<CardVisual> visuals, List<PlayingCard> cards, Vector3 origin, float yawDeg, bool isDealer)
        {
            int targetCount = cards != null ? cards.Count : 0;
            while (visuals.Count > targetCount)
            {
                int last = visuals.Count - 1;
                DestroyCardVisual(visuals[last]);
                visuals.RemoveAt(last);
            }

            // 플레이어 시선(+Z→-Z) 기준 왼쪽(+X)에서 오른쪽(-X)으로 펼쳐야 앞 카드가 뒷 카드 좌상단 숫자를 절대 가리지 않는다!
            float tiltDeg = isDealer ? 11f : 17f;
            Quaternion baseRot = Quaternion.Euler(0f, yawDeg, 0f) * Quaternion.Euler(tiltDeg, 0f, 0f);
            Quaternion yawRot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 screenRight = -(yawRot * Vector3.right); // 플레이어 화면 기준 오른쪽(-X)

            float spacing = isDealer
                ? (targetCount <= 3 ? 0.146f : 0.108f)
                : (targetCount <= 2 ? 0.118f : targetCount == 3 ? 0.094f : 0.072f);

            for (int i = 0; i < targetCount; i++)
            {
                PlayingCard card = cards[i];
                bool faceDown = isDealer && i == 1 && !DealerHoleRevealed;
                Vector3 offset = screenRight * ((i - (targetCount - 1) * 0.5f) * spacing);
                Vector3 targetPos = origin + offset + Vector3.up * (0.004f + i * 0.0045f);

                if (i >= visuals.Count)
                {
                    CardVisual cv = CreateCardVisual(card, faceDown);
                    cv.StartPos = ShoeLocalPos;
                    cv.TargetPos = targetPos;
                    cv.TargetRot = baseRot;
                    cv.SlideElapsed = 0f;
                    // 슈에서 나올 때는 뒷면(180°)으로 출발해 펠트에 착지하며 앞면(0°)으로 뒤집힌다.
                    cv.FlipCurrent = 180f;
                    cv.FlipTarget = faceDown ? 180f : 0f;
                    cv.Root.transform.localPosition = ShoeLocalPos;
                    visuals.Add(cv);
                }
                else
                {
                    CardVisual cv = visuals[i];
                    cv.TargetPos = targetPos;
                    cv.TargetRot = baseRot;
                    cv.FlipTarget = faceDown ? 180f : 0f;
                    if (!cv.Card.Equals(card))
                    {
                        cv.Card = card;
                        Texture2D tex = _art.GetCardTexture(card);
                        cv.FrontMaterial.SetTexture("_BaseMap", tex);
                        cv.FrontMaterial.SetTexture("_EmissionMap", tex);
                    }
                }
            }
        }

        private CardVisual CreateCardVisual(PlayingCard card, bool faceDown)
        {
            var root = new GameObject($"Card_{card.Suit}_{card.Rank}");
            root.transform.SetParent(_visualRoot.transform, false);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var frontObj = new GameObject("Front");
            frontObj.transform.SetParent(root.transform, false);
            frontObj.AddComponent<MeshFilter>().sharedMesh = _cardFrontMesh;
            MeshRenderer frontRenderer = frontObj.AddComponent<MeshRenderer>();
            Texture2D frontTex = _art.GetCardTexture(card);
            var frontMat = new Material(lit);
            frontMat.SetTexture("_BaseMap", frontTex);
            frontMat.SetColor("_BaseColor", Color.white);
            frontMat.SetFloat("_Smoothness", 0.06f);
            frontMat.SetFloat("_Metallic", 0f);
            frontMat.EnableKeyword("_EMISSION");
            frontMat.SetTexture("_EmissionMap", frontTex);
            frontMat.SetColor("_EmissionColor", new Color(0.08f, 0.08f, 0.08f));
            frontRenderer.sharedMaterial = frontMat;

            var backObj = new GameObject("Back");
            backObj.transform.SetParent(root.transform, false);
            backObj.AddComponent<MeshFilter>().sharedMesh = _cardBackMesh;
            backObj.AddComponent<MeshRenderer>().sharedMaterial = _cardBackMat;

            return new CardVisual
            {
                Root = root,
                FrontRenderer = frontRenderer,
                FrontMaterial = frontMat,
                Card = card,
                FlipCurrent = faceDown ? 180f : 0f,
                FlipTarget = faceDown ? 180f : 0f,
            };
        }

        private static void AnimateCardList(List<CardVisual> visuals, float dt)
        {
            for (int i = 0; i < visuals.Count; i++)
            {
                CardVisual cv = visuals[i];
                if (cv.Root == null)
                    continue;

                cv.SlideElapsed = Mathf.Min(1f, cv.SlideElapsed + dt * 3.8f);
                float eased = 1f - Mathf.Pow(1f - cv.SlideElapsed, 3f);
                Vector3 pos = Vector3.Lerp(cv.StartPos, cv.TargetPos, eased);
                pos.y += Mathf.Sin(eased * Mathf.PI) * 0.048f;

                cv.FlipCurrent = Mathf.MoveTowards(cv.FlipCurrent, cv.FlipTarget, dt * 700f);
                float flipLift = Mathf.Sin(cv.FlipCurrent * Mathf.Deg2Rad) * 0.05f;
                pos.y += flipLift;

                cv.Root.transform.localPosition = pos;
                cv.Root.transform.localRotation = cv.TargetRot * Quaternion.Euler(0f, 0f, cv.FlipCurrent);
            }
        }

        private void Rebuild3DChips()
        {
            ClearChips();
            int[] denoms = { 100, 50, 25, 10, 5, 1 };

            for (int s = 0; s < MaxSeats; s++)
            {
                BlackjackSeatState seat = Seats[s];
                if (!seat.IsOccupied)
                    continue;

                int shownBet = Phase == BlackjackPhase.Betting
                    ? seat.StagedBet
                    : seat.Hands[0].Bet + seat.Hands[1].Bet + seat.InsuranceBet;
                if (shownBet <= 0)
                    continue;

                Vector3 chipPos = SeatChipAnchors[s];
                int remaining = shownBet;
                int stackCount = 0;
                for (int d = 0; d < denoms.Length && stackCount < 14; d++)
                {
                    int val = denoms[d];
                    while (remaining >= val && stackCount < 14)
                    {
                        remaining -= val;
                        GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        chip.name = $"Chip_{s}_{stackCount}";
                        DestroyCollider(chip);
                        chip.transform.SetParent(_visualRoot.transform, false);
                        float jitterX = ((stackCount * 37) % 5 - 2) * 0.0012f;
                        float jitterZ = ((stackCount * 53) % 5 - 2) * 0.0012f;
                        chip.transform.localPosition = new Vector3(
                            chipPos.x + jitterX,
                            FeltY + 0.003f + stackCount * 0.0046f,
                            chipPos.z + jitterZ);
                        chip.transform.localScale = new Vector3(0.048f, 0.0022f, 0.048f);
                        chip.GetComponent<MeshRenderer>().sharedMaterial = GetChipMaterial(val);
                        _chipObjects.Add(chip);
                        stackCount++;
                    }
                }
            }
        }

        /// <summary>착석한 로컬 플레이어 앞 펠트 가장자리에 직접 클릭할 수 있는 3D 베팅 칩 5종을 세운다.</summary>
        private void RebuildBettingChipRack()
        {
            if (_rackRoot != null)
            {
                DestroyRuntime(_rackRoot);
                _rackRoot = null;
            }
            _rackStacks.Clear();

            if (_visualRoot == null || _localSeatedIndex < 0 || _localSeatedIndex >= MaxSeats)
                return;

            _rackRoot = new GameObject("LocalClickableChipRack");
            _rackRoot.transform.SetParent(_visualRoot.transform, false);

            Vector3 seatSpot = SeatChipAnchors[_localSeatedIndex];
            Quaternion rot = Quaternion.Euler(0f, SeatYawAngles[_localSeatedIndex], 0f);
            Vector3 right = rot * Vector3.right;
            Vector3 forward = rot * Vector3.forward;
            // 내 베팅 서클 옆쪽(테이블 안쪽 펠트)에 5종 칩 스택 나열.
            Vector3 rackCenter = seatSpot + forward * 0.078f - right * 0.21f;
            if (_localSeatedIndex == 3)
                rackCenter = seatSpot - right * 0.22f;

            for (int i = 0; i < RackDenominations.Length; i++)
            {
                int denom = RackDenominations[i];
                var stackObj = new GameObject($"RackChip_{denom}");
                stackObj.transform.SetParent(_rackRoot.transform, false);
                Vector3 basePos = rackCenter + right * ((i - 2) * 0.056f);
                basePos.y = FeltY;
                stackObj.transform.localPosition = basePos;

                Material mat = GetChipMaterial(denom);
                for (int c = 0; c < 3; c++)
                {
                    GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    disc.name = $"Disc_{c}";
                    DestroyCollider(disc);
                    disc.transform.SetParent(stackObj.transform, false);
                    disc.transform.localPosition = new Vector3(0f, 0.003f + c * 0.0045f, 0f);
                    disc.transform.localScale = new Vector3(0.044f, 0.0021f, 0.044f);
                    disc.GetComponent<MeshRenderer>().sharedMaterial = mat;
                }

                BoxCollider hit = stackObj.AddComponent<BoxCollider>();
                hit.isTrigger = true;
                hit.center = new Vector3(0f, 0.014f, 0f);
                hit.size = new Vector3(0.050f, 0.032f, 0.050f);

                _rackStacks.Add(new ClickableChipStack
                {
                    Denomination = denom,
                    Root = stackObj.transform,
                    Hitbox = hit,
                    BaseLocalPos = basePos,
                });
            }

            UpdateRackVisibility();
        }

        private void UpdateRackVisibility()
        {
            if (_rackRoot == null)
                return;
            bool show = _localSeatedIndex >= 0 && (Phase == BlackjackPhase.Betting || Phase == BlackjackPhase.Settled);
            _rackRoot.SetActive(show);
        }

        private Material GetChipMaterial(int denomination)
        {
            if (_chipMaterials.TryGetValue(denomination, out Material mat) && mat != null)
                return mat;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            (Color outer, _, _) = CasinoArtGenerator.ChipColors(denomination);
            mat = new Material(lit);
            mat.SetColor("_BaseColor", outer);
            mat.SetFloat("_Smoothness", 0.65f);
            mat.SetFloat("_Metallic", denomination >= 100 ? 0.65f : 0.15f);
            _chipMaterials[denomination] = mat;
            return mat;
        }

        private void BuildVisualRoot()
        {
            if (_visualRoot != null || _art == null)
                return;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null)
                return;

            _visualRoot = new GameObject("BlackjackLiveVisuals");
            _visualRoot.transform.SetParent(transform, false);

            // 1) D형 에메랄드 벨벳 펠트 매트(구형 장식용 흰 카드들을 깔끔히 덮고 4좌석 골드 베팅 서클을 표시).
            var feltObj = new GameObject("VelvetFeltMat");
            feltObj.transform.SetParent(_visualRoot.transform, false);
            _feltMesh = BuildFeltMatMesh();
            feltObj.AddComponent<MeshFilter>().sharedMesh = _feltMesh;
            Texture2D feltTex = _art.GetBlackjackFeltTexture();
            _feltMat = new Material(lit);
            _feltMat.SetFloat("_Surface", 0f); // Opaque + AlphaClip (스포트라이트·그림자 정상 수신)
            _feltMat.SetFloat("_AlphaClip", 1f);
            _feltMat.SetFloat("_Cutoff", 0.35f);
            _feltMat.EnableKeyword("_ALPHATEST_ON");
            _feltMat.SetTexture("_BaseMap", feltTex);
            _feltMat.SetColor("_BaseColor", Color.white);
            _feltMat.SetFloat("_Smoothness", 0.14f);
            _feltMat.SetFloat("_Metallic", 0f);
            feltObj.AddComponent<MeshRenderer>().sharedMaterial = _feltMat;

            // 2) 3D 카드 앞·뒷면 공용 메시 + 뒷면 머티리얼.
            _cardFrontMesh = BuildCardFaceMesh(CardWidth, CardLength, faceUp: true);
            _cardBackMesh = BuildCardFaceMesh(CardWidth, CardLength, faceUp: false);

            Texture2D backTex = _art.GetCardBackTexture();
            _cardBackMat = new Material(lit);
            _cardBackMat.SetTexture("_BaseMap", backTex);
            _cardBackMat.SetColor("_BaseColor", Color.white);
            _cardBackMat.SetFloat("_Smoothness", 0.45f);
            _cardBackMat.EnableKeyword("_EMISSION");
            _cardBackMat.SetTexture("_EmissionMap", backTex);
            _cardBackMat.SetColor("_EmissionColor", new Color(0.08f, 0.04f, 0.05f));

            // 3) 활성 핸드 은은한 다크-에메랄드/골드 포커스 패드.
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "ActiveHandRing";
            DestroyCollider(ring);
            ring.transform.SetParent(_visualRoot.transform, false);
            ring.transform.localScale = new Vector3(0.22f, 0.0008f, 0.22f);
            _activeHandRingMat = new Material(lit);
            _activeHandRingMat.SetColor("_BaseColor", new Color(0.18f, 0.30f, 0.16f));
            _activeHandRingMat.EnableKeyword("_EMISSION");
            _activeHandRingMat.SetColor("_EmissionColor", new Color(0.40f, 0.32f, 0.08f));
            ring.GetComponent<MeshRenderer>().sharedMaterial = _activeHandRingMat;
            ring.SetActive(false);
            _activeHandRing = ring.transform;

            // 4) 활성 좌석 은은한 스포트 조명.
            var lightObj = new GameObject("ActiveSeatGlow");
            lightObj.transform.SetParent(_visualRoot.transform, false);
            _activeSeatLight = lightObj.AddComponent<Light>();
            _activeSeatLight.type = LightType.Point;
            _activeSeatLight.color = new Color(1f, 0.85f, 0.42f);
            _activeSeatLight.range = 1.5f;
            _activeSeatLight.intensity = 0.55f;
            _activeSeatLight.shadows = LightShadows.None;
            _activeSeatLight.enabled = false;

            // 5) 승리·블랙잭·서스펜스용 상단 스트로브 조명(평소 꺼둠).
            var strobeObj = new GameObject("TableStrobeLight");
            strobeObj.transform.SetParent(_visualRoot.transform, false);
            strobeObj.transform.localPosition = new Vector3(0f, FeltY + 0.95f, 0.02f);
            _celebrationLight = strobeObj.AddComponent<Light>();
            _celebrationLight.type = LightType.Point;
            _celebrationLight.range = 6.5f;
            _celebrationLight.intensity = 4f;
            _celebrationLight.shadows = LightShadows.None;
            _celebrationLight.enabled = false;

            // 6) 테이블 위 3D 골드 코인 + HDR 불꽃 스파크 풀.
            _fxCoinMat = new Material(lit);
            _fxCoinMat.SetColor("_BaseColor", new Color(1f, 0.84f, 0.22f));
            _fxCoinMat.SetFloat("_Metallic", 0.92f);
            _fxCoinMat.SetFloat("_Smoothness", 0.90f);
            _fxCoinMat.EnableKeyword("_EMISSION");
            _fxCoinMat.SetColor("_EmissionColor", new Color(1.15f, 0.82f, 0.14f));

            _fxCoins = new Transform[CelebrationCoinPoolSize];
            _fxCoinVel = new Vector3[CelebrationCoinPoolSize];
            _fxCoinLife = new float[CelebrationCoinPoolSize];
            for (int i = 0; i < CelebrationCoinPoolSize; i++)
            {
                GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coin.name = $"BjFxCoin_{i}";
                DestroyCollider(coin);
                coin.transform.SetParent(_visualRoot.transform, false);
                coin.transform.localScale = new Vector3(0.044f, 0.0042f, 0.044f);
                coin.GetComponent<MeshRenderer>().sharedMaterial = _fxCoinMat;
                coin.SetActive(false);
                _fxCoins[i] = coin.transform;
            }

            Color[] sparkPalette =
            {
                new(0.32f, 1f, 0.72f),
                new(1f, 0.86f, 0.18f),
                new(1f, 0.28f, 0.72f),
                new(0.35f, 0.85f, 1f),
            };
            _fxSparkMats = new Material[sparkPalette.Length];
            for (int m = 0; m < sparkPalette.Length; m++)
            {
                var sm = new Material(lit);
                sm.SetColor("_BaseColor", sparkPalette[m]);
                sm.SetFloat("_Smoothness", 0.9f);
                sm.EnableKeyword("_EMISSION");
                sm.SetColor("_EmissionColor", sparkPalette[m] * 3.8f);
                _fxSparkMats[m] = sm;
            }

            _fxSparks = new Transform[CelebrationSparkPoolSize];
            _fxSparkVel = new Vector3[CelebrationSparkPoolSize];
            _fxSparkLife = new float[CelebrationSparkPoolSize];
            for (int i = 0; i < CelebrationSparkPoolSize; i++)
            {
                GameObject sp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sp.name = $"BjFxSpark_{i}";
                DestroyCollider(sp);
                sp.transform.SetParent(_visualRoot.transform, false);
                sp.transform.localScale = (i & 1) == 0
                    ? new Vector3(0.015f, 0.038f, 0.015f)
                    : new Vector3(0.024f, 0.024f, 0.007f);
                sp.GetComponent<MeshRenderer>().sharedMaterial = _fxSparkMats[i % _fxSparkMats.Length];
                sp.SetActive(false);
                _fxSparks[i] = sp.transform;
            }
        }

        private void UpdateTableFireworks(float dt)
        {
            if (_tableStrobeRemaining > 0f)
                _tableStrobeRemaining = Mathf.Max(0f, _tableStrobeRemaining - dt);

            if (_celebrationLight != null)
            {
                bool dealerTension = Phase == BlackjackPhase.DealerTurn;
                bool active = _tableStrobeRemaining > 0f || dealerTension;
                _celebrationLight.enabled = active;
                if (_tableStrobeRemaining > 0f)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (_tableStrobeOutcome == BlackjackHandOutcome.Blackjack ? 26f : 16f));
                    if (_tableStrobeOutcome == BlackjackHandOutcome.Blackjack)
                    {
                        _celebrationLight.color = Color.HSVToRGB((Time.time * 1.6f) % 1f, 0.85f, 1f);
                        _celebrationLight.intensity = 4.5f + pulse * 5.0f;
                    }
                    else if (_tableStrobeOutcome == BlackjackHandOutcome.Win)
                    {
                        _celebrationLight.color = Color.Lerp(new Color(0.28f, 1f, 0.68f), new Color(1f, 0.86f, 0.22f), pulse);
                        _celebrationLight.intensity = 3.0f + pulse * 3.8f;
                    }
                    else
                    {
                        _celebrationLight.color = new Color(1f, 0.14f, 0.14f);
                        _celebrationLight.intensity = 2.6f * (_tableStrobeRemaining / 0.95f);
                    }
                }
                else if (dealerTension)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
                    _celebrationLight.color = Color.Lerp(new Color(1f, 0.55f, 0.14f), new Color(1f, 0.18f, 0.14f), pulse);
                    _celebrationLight.intensity = 1.6f + pulse * 2.4f;
                }
            }

            if (_fxCoins != null)
            {
                if (_pendingFxCoins > 0)
                {
                    _nextFxCoinAt -= dt;
                    if (_nextFxCoinAt <= 0f)
                    {
                        _nextFxCoinAt = 0.032f;
                        SpawnTableFxCoin();
                        _pendingFxCoins--;
                    }
                }
                for (int i = 0; i < _fxCoins.Length; i++)
                {
                    if (_fxCoinLife[i] <= 0f)
                        continue;
                    _fxCoinLife[i] -= dt;
                    if (_fxCoinLife[i] <= 0f)
                    {
                        _fxCoins[i].gameObject.SetActive(false);
                        continue;
                    }
                    _fxCoinVel[i].y -= 9.81f * dt;
                    Vector3 p = _fxCoins[i].localPosition + _fxCoinVel[i] * dt;
                    if (p.y < FeltY + 0.008f)
                    {
                        p.y = FeltY + 0.008f;
                        if (_fxCoinVel[i].y < -0.55f)
                        {
                            _fxCoinVel[i].y = -_fxCoinVel[i].y * 0.42f;
                            _fxCoinVel[i].x *= 0.72f;
                            _fxCoinVel[i].z *= 0.72f;
                        }
                        else
                        {
                            _fxCoinVel[i] = Vector3.zero;
                        }
                    }
                    _fxCoins[i].localPosition = p;
                    _fxCoins[i].Rotate(new Vector3(440f, 310f, 220f) * dt, Space.Self);
                }
            }

            if (_fxSparks != null)
            {
                if (_pendingFxSparks > 0)
                {
                    _nextFxSparkAt -= dt;
                    if (_nextFxSparkAt <= 0f)
                    {
                        _nextFxSparkAt = 0.026f;
                        SpawnTableFxSpark();
                        _pendingFxSparks--;
                    }
                }
                for (int i = 0; i < _fxSparks.Length; i++)
                {
                    if (_fxSparkLife[i] <= 0f)
                        continue;
                    _fxSparkLife[i] -= dt;
                    if (_fxSparkLife[i] <= 0f)
                    {
                        _fxSparks[i].gameObject.SetActive(false);
                        continue;
                    }
                    _fxSparkVel[i].y -= 5.8f * dt;
                    _fxSparkVel[i] *= 1f - 0.85f * dt;
                    _fxSparks[i].localPosition += _fxSparkVel[i] * dt;
                    _fxSparks[i].Rotate(new Vector3(520f, 400f, 300f) * dt, Space.Self);
                }
            }
        }

        private void SpawnTableFxCoin()
        {
            for (int i = 0; i < _fxCoins.Length; i++)
            {
                if (_fxCoinLife[i] > 0f)
                    continue;
                _fxCoins[i].gameObject.SetActive(true);
                _fxCoins[i].localPosition = new Vector3(UnityEngine.Random.Range(-0.24f, 0.24f), FeltY + 0.04f, UnityEngine.Random.Range(-0.14f, 0.14f));
                _fxCoins[i].localRotation = UnityEngine.Random.rotation;
                _fxCoinVel[i] = new Vector3(UnityEngine.Random.Range(-1.35f, 1.35f), UnityEngine.Random.Range(1.8f, 3.2f), UnityEngine.Random.Range(-1.15f, 1.35f));
                _fxCoinLife[i] = UnityEngine.Random.Range(1.35f, 2.2f);
                if ((i & 1) == 0)
                    PlaySound(CasinoSfx.CoinClink, 0.36f, 0.94f + UnityEngine.Random.Range(0f, 0.24f));
                return;
            }
        }

        private void SpawnTableFxSpark()
        {
            for (int i = 0; i < _fxSparks.Length; i++)
            {
                if (_fxSparkLife[i] > 0f)
                    continue;
                _fxSparks[i].gameObject.SetActive(true);
                _fxSparks[i].localPosition = new Vector3(UnityEngine.Random.Range(-0.32f, 0.32f), FeltY + 0.06f, UnityEngine.Random.Range(-0.16f, 0.16f));
                _fxSparks[i].localRotation = UnityEngine.Random.rotation;
                _fxSparkVel[i] = new Vector3(UnityEngine.Random.Range(-1.8f, 1.8f), UnityEngine.Random.Range(1.6f, 3.3f), UnityEngine.Random.Range(-1.4f, 1.6f));
                _fxSparkLife[i] = UnityEngine.Random.Range(0.85f, 1.5f);
                return;
            }
        }

        private void UpdateLocalTension()
        {
            if (!IsLocalSeated || _manager.Juice == null || _localSeatedIndex < 0 || _localSeatedIndex >= MaxSeats)
                return;

            BlackjackSeatState seat = Seats[_localSeatedIndex];
            if (Phase == BlackjackPhase.DealerTurn)
            {
                bool hasLive = false;
                bool hasNaturalBj = false;
                for (int h = 0; h < seat.ActiveHandCount; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    if (hand.Bet > 0 && !hand.IsSurrendered)
                    {
                        HandEvaluation eval = BlackjackRules.EvaluateHand(hand.Cards, seat.HasSplit);
                        if (!eval.IsBust)
                            hasLive = true;
                        if (eval.IsNaturalBlackjack)
                            hasNaturalBj = true;
                    }
                }
                if (hasLive)
                {
                    float level = hasNaturalBj
                        ? 0.42f
                        : Mathf.Clamp01(0.62f + Mathf.Max(0, DealerCards.Count - 2) * 0.16f);
                    string label = hasNaturalBj
                        ? "BLACKJACK 21 · 딜러 카드 확인 중!!"
                        : "DEALER DRAW · 승부 갈림길!!";
                    _manager.Juice.SetTension(level, label);
                }
            }
            else if (Phase == BlackjackPhase.Insurance && !seat.InsuranceDecided && seat.Hands[0].Bet > 0)
            {
                _manager.Juice.SetTension(0.54f, "DEALER ACE · 인슈어런스!!");
            }
            else if (Phase == BlackjackPhase.PlayerTurn && ActiveSeatIndex == _localSeatedIndex)
            {
                BlackjackHandState hand = seat.Hands[Mathf.Clamp(ActiveHandIndex, 0, 1)];
                if (hand.Bet > 0 && hand.Cards.Count >= 2)
                {
                    HandEvaluation eval = BlackjackRules.EvaluateHand(hand.Cards, seat.HasSplit);
                    if (eval.Total >= 16 && eval.Total <= 20)
                        _manager.Juice.SetTension(0.28f, string.Empty);
                }
            }
        }

        private void PlaySound(CasinoSfx sfx, float volume, float pitch)
        {
            if (_sound == null)
                return;
            bool isLocal = _manager != null && _manager.ActiveBlackjack == this;
            _sound.PlayAt(sfx, transform.TransformPoint(new Vector3(0f, FeltY + 0.15f, 0f)), volume, pitch, isLocal ? 0.25f : 0.88f);
        }

        internal void PlayOutcomeSfx(BlackjackHandOutcome bestOutcome)
        {
            switch (bestOutcome)
            {
                case BlackjackHandOutcome.Blackjack:
                    PlaySound(CasinoSfx.BlackjackFanfare, 0.9f, 1f);
                    break;
                case BlackjackHandOutcome.Win:
                    PlaySound(CasinoSfx.SlotWinSmall, 0.78f, 1f);
                    break;
                case BlackjackHandOutcome.Bust:
                case BlackjackHandOutcome.Lose:
                    PlaySound(CasinoSfx.BustThud, 0.7f, 1f);
                    break;
                case BlackjackHandOutcome.Push:
                case BlackjackHandOutcome.Surrender:
                    PlaySound(CasinoSfx.ChipClack, 0.65f, 0.9f);
                    break;
            }
        }

        private void ClearAllCardVisuals()
        {
            for (int i = 0; i < _dealerVisuals.Count; i++)
                DestroyCardVisual(_dealerVisuals[i]);
            _dealerVisuals.Clear();
            for (int s = 0; s < MaxSeats; s++)
            {
                for (int h = 0; h < 2; h++)
                {
                    List<CardVisual> list = _seatVisuals[s, h];
                    if (list == null)
                        continue;
                    for (int i = 0; i < list.Count; i++)
                        DestroyCardVisual(list[i]);
                    list.Clear();
                }
            }
        }

        private void ClearChips()
        {
            for (int i = 0; i < _chipObjects.Count; i++)
                DestroyRuntime(_chipObjects[i]);
            _chipObjects.Clear();
        }

        private static void DestroyCardVisual(CardVisual cv)
        {
            if (cv == null)
                return;
            DestroyRuntime(cv.FrontMaterial);
            DestroyRuntime(cv.Root);
        }

        private static Mesh BuildFeltMatMesh()
        {
            var mesh = new Mesh { name = "BlackjackFeltMatMesh" };
            // x ∈ [-0.88, +0.88], z ∈ [-0.36, +0.40], 노멀 +Y.
            mesh.vertices = new[]
            {
                new Vector3(0.88f, FeltMatY, -0.36f),
                new Vector3(-0.88f, FeltMatY, -0.36f),
                new Vector3(-0.88f, FeltMatY, 0.40f),
                new Vector3(0.88f, FeltMatY, 0.40f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildCardFaceMesh(float width, float length, bool faceUp)
        {
            float hw = width * 0.5f;
            float hl = length * 0.5f;
            float y = faceUp ? 0.001f : -0.001f;
            var mesh = new Mesh { name = faceUp ? "CardFront" : "CardBack" };
            mesh.vertices = new[]
            {
                new Vector3(-hw, y, -hl),
                new Vector3(hw, y, -hl),
                new Vector3(hw, y, hl),
                new Vector3(-hw, y, hl),
            };
            // 플레이어가 +Z 에서 -Z 방향을 바라볼 때 좌측=+X, 우측=-X, 위=-Z, 아래=+Z.
            // 따라서 앞면(faceUp)은 (+hw, -hl) 가 카드 좌상단 (u=0, v=1) 이 되도록 매핑한다.
            mesh.uv = faceUp
                ? new[] { new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) }
                : new[] { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f) };
            mesh.triangles = faceUp ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }

        private static void DestroyCollider(GameObject go)
        {
            if (go.TryGetComponent(out Collider col))
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
        }

        private static void DestroyRuntime(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
