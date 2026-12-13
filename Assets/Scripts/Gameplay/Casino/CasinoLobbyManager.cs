using System;
using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 인게임 로비 카지노(슬롯머신 16대 · 블랙잭 테이블 2대 · 룰렛 테이블 2대 · 경마 기계 1대)의 서버 권위 중앙 조정자.
    /// 씬에 새 <see cref="NetworkObject"/> 를 추가하지 않고(GlobalObjectIdHash 함정 회피)
    /// <see cref="CustomMessagingManager"/> 명명 메시지로 Local UTP 와 Steam P2P 모두에서
    /// 슬롯 추첨·6덱 블랙잭 슈·공동 자금 정산을 서버에서만 확정하고 전원에게 브로드캐스트한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class CasinoLobbyManager : MonoBehaviour
    {
        private const string RequestMsg = "gh_casino_req";
        private const string SlotStateMsg = "gh_casino_slot";
        private const string BlackjackStateMsg = "gh_casino_bj";
        private const string NoticeMsg = "gh_casino_notice";
        private const string ForceEjectNotice = "__FORCE_EJECT__";

        // 착석 몸체가 스툴(높이 0.72m)·카지노 의자(1.0m)·블랙잭 테이블(0.9m) 콜라이더에 걸리지 않고
        // 위로 튕겨 나오도록 이탈 시 발을 띄우는 최소 높이(기계·테이블 바닥 기준).
        private const float SlotEjectClearanceY = 0.80f;
        private const float BlackjackEjectClearanceY = 1.06f;
        private const float PlayerCapsuleHeight = 1.3f;

        private enum RequestOp : byte
        {
            SlotOccupy = 1,
            SlotVacate = 2,
            SlotSpin = 3,
            BjSit = 10,
            BjLeave = 11,
            BjSetBet = 12,
            BjDeal = 13,
            BjInsurance = 14,
            BjHit = 15,
            BjStand = 16,
            BjDouble = 17,
            BjSplit = 18,
            BjSurrender = 19,
            BjNewRound = 20,
            SyncAll = 30,
            RlSit = 40,
            RlLeave = 41,
            RlPlace = 42,
            RlRemove = 43,
            RlUndo = 44,
            RlClear = 45,
            RlRebet = 46,
            RlDouble = 47,
            RlReady = 48,
            RaceSit = 60,
            RaceLeave = 61,
            RaceBet = 62,
            RaceCancel = 63,
            RaceCancelAll = 64,
            RaceReady = 65,
        }

        private sealed class PendingSlotPayout
        {
            public int MachineId;
            public float PayAtTime;
            public int Payout;
            public bool Settled;
        }

        private sealed class ServerBlackjackRuntime
        {
            public readonly List<PlayingCard> Shoe = new(312);
            // 초기 배분 대상 큐(-1 = 딜러, 0..MaxSeats-1 = 해당 좌석).
            public readonly Queue<int> DealQueue = new(10);
            public float NextDealActionAt;
            public float NextDealerActionAt;
            public float SettledAt;
        }

        [SerializeField] private CasinoSettings _settings;

        private readonly List<CasinoSlotMachine> _slots = new();
        private readonly List<CasinoBlackjackTable> _tables = new();
        private readonly List<PendingSlotPayout> _pendingSlotPayouts = new();
        private readonly List<ServerBlackjackRuntime> _bjRuntimes = new();
        private readonly System.Random _serverRng = new();

        private IStageShopService _shop;
        private ISceneFlow _sceneFlow;
        private NetworkManager _network;
        private bool _registered;
        private uint _nextSpinSequence = 1;

        // 3D 인월드 착석·카메라 포커스 및 직접 클릭 상태.
        private PlayerMotor _seatedMotor;
        private PlayerLook _seatedLook;
        private Camera _seatedCamera;
        private Vector3 _savedBodyPos;
        private Quaternion _savedBodyRot;
        private float _savedPitch;
        private Vector3 _savedCamLocalPos;
        private Quaternion _savedCamLocalRot;
        private float _savedCamFov = 60f;
        private Vector3 _camFromPos;
        private Quaternion _camFromRot;
        private float _camBlend;
        private float _freeLookYaw;
        private float _freeLookPitch;
        private bool _isSeated;
        private bool _focusInit;
        private Vector3 _focusPos;
        private Quaternion _focusRot = Quaternion.identity;
        private bool _flushedForSceneExit;
        private int _selectedSlotBetIndex;
        private bool _slotAutoSpin;
        private float _slotAutoNextAt;
        private bool _wasActiveSlotSpinning;
        private uint _trackedActiveSlotSeq;
        private int _sessionSlotSpins;
        private int _lastSlotWin;

        public CasinoSettings Settings => _settings;
        public CasinoArtGenerator Art { get; private set; }
        public CasinoSoundBank Sound { get; private set; }
        public CasinoJuiceDirector Juice { get; private set; }
        public IReadOnlyList<CasinoSlotMachine> SlotMachines => _slots;
        public IReadOnlyList<CasinoBlackjackTable> BlackjackTables => _tables;

        /// <summary>로컬 플레이어가 현재 이용 중인 슬롯머신(없으면 null).</summary>
        public CasinoSlotMachine ActiveSlot { get; private set; }

        /// <summary>로컬 플레이어가 현재 착석한 블랙잭 테이블(없으면 null).</summary>
        public CasinoBlackjackTable ActiveBlackjack { get; private set; }

        /// <summary>로컬 플레이어가 어느 카지노 게임이든 이용 중인지.</summary>
        public bool HasAnyLocalGame => ActiveSlot != null || ActiveBlackjack != null || ActiveRoulette != null || ActiveHorseRace != null;

        /// <summary>플레이어가 3D 기기/테이블에 착석해 1인칭 포커스 카메라를 사용 중인지.</summary>
        public bool IsSeatedInWorld => _isSeated;

        /// <summary>현재 마우스가 3D 레버·버튼·칩 위에 있을 때의 안내 문구.</summary>
        public string HoverHint { get; private set; } = string.Empty;

        /// <summary>HUD 계층이 매 프레임 갱신 — 포인터가 하단 도크 버튼 위에 있으면 3D 클릭을 건너뛴다.</summary>
        public bool IsPointerOverHud { get; set; }

        public int SelectedSlotBetIndex => _selectedSlotBetIndex;
        public int SelectedSlotBet
        {
            get
            {
                if (ActiveSlot == null || _settings == null)
                    return 1;
                int[] bets = _settings.GetSlotBets(ActiveSlot.Tier);
                return bets[Mathf.Clamp(_selectedSlotBetIndex, 0, bets.Length - 1)];
            }
        }
        public bool SlotAutoSpin => _slotAutoSpin;
        public int SessionSlotSpins => _sessionSlotSpins;
        public int LastSlotWin => _lastSlotWin;

        public ulong LocalClientId => _network != null && _network.IsListening ? _network.LocalClientId : 0UL;
        public bool IsServer => _network != null && _network.IsListening && _network.IsServer;
        public int SharedBalance => _shop != null && _shop.IsAvailable ? _shop.Balance : 0;
        public bool IsSessionAvailable => _shop != null && _shop.IsAvailable && _network != null && _network.IsListening;

        /// <summary>슬롯머신이 회전을 마치고 미정산 배당도 없어 즉시 다음 스핀이 가능한지.</summary>
        public bool IsMachineReadyForSpin(CasinoSlotMachine slot)
            => slot != null && !slot.IsSpinning && !HasPendingSlotPayout(slot.MachineId);

        public event Action<CasinoSlotMachine> LocalSlotOpened;
        public event Action<CasinoBlackjackTable> LocalBlackjackOpened;
        public event Action LocalCasinoClosed;
        public event Action<string> LocalNoticeReceived;
        public event Action BalanceChanged;

        private void Awake()
        {
            Services.TryGet(out _shop);
            Services.TryGet(out _sceneFlow);
            if (_shop != null)
                _shop.Changed += HandleShopChanged;

            if (_settings == null)
                _settings = ScriptableObject.CreateInstance<CasinoSettings>();

            Art = new CasinoArtGenerator();
            Sound = new CasinoSoundBank(transform);
            Juice = new CasinoJuiceDirector(transform, Sound);
            DiscoverMachinesAndTables();
            DiscoverRouletteTables();
            DiscoverHorseRace();
            PlayerShoveController.ServerBeforePlayerKnockback += HandleServerBeforePlayerKnockback;
            PlayerMotor.LocalKnockbackIncoming += HandleLocalKnockbackIncoming;
        }

        private void Update()
        {
            EnsureNetworkRegistered();

            // 스테이지 출발로 씬 전환이 시작되면 미지급 배당을 즉시 정산하고 로컬 창을 닫는다.
            if (_sceneFlow != null && _sceneFlow.IsLoading)
            {
                if (IsServer)
                    FlushServerStateForExit();
                if (HasAnyLocalGame)
                    CloseLocalSession();
                return;
            }
            _flushedForSceneExit = false;

            if (IsServer)
                TickServerTimers();

            TickLocalSlotAutoSpin();
            Juice?.Tick(Time.unscaledDeltaTime, _isSeated);
        }

        private void LateUpdate()
        {
            if (_isSeated)
                TickSeatedCameraAnd3DControls();
        }

        private void OnDestroy()
        {
            PlayerShoveController.ServerBeforePlayerKnockback -= HandleServerBeforePlayerKnockback;
            PlayerMotor.LocalKnockbackIncoming -= HandleLocalKnockbackIncoming;
            if (_isSeated)
                ExitInWorldSeat(restoreBody: false);
            if (IsServer)
                FlushServerStateForExit();
            if (_shop != null)
                _shop.Changed -= HandleShopChanged;
            UnregisterNetwork();
            Juice?.Dispose();
            Art?.Dispose();
            Sound?.Dispose();
        }

        private void HandleShopChanged() => BalanceChanged?.Invoke();

        /// <summary>씬 전환·파괴 시 한 번만: 슬롯 미지급 배당 지급, 룰렛·경마 베팅 환불 또는 즉시 정산.</summary>
        private void FlushServerStateForExit()
        {
            FlushAllPendingSlotPayouts();
            if (_flushedForSceneExit)
                return;
            _flushedForSceneExit = true;
            FlushRouletteForExit();
            FlushRaceForExit();
        }

        // ───────────────────────── 로컬 UI 요청 진입점 ─────────────────────────

        public void RequestOpenSlot(CasinoSlotMachine machine)
        {
            if (machine == null || !IsSessionAvailable)
                return;
            if (ActiveBlackjack != null || ActiveRoulette != null || ActiveHorseRace != null)
                CloseLocalSession();
            if (ActiveSlot == machine)
                return;
            if (ActiveSlot != null)
                SendRequest(RequestOp.SlotVacate, ActiveSlot.MachineId, 0, 0);

            SendRequest(RequestOp.SlotOccupy, machine.MachineId, 0, 0);
        }

        public void RequestOpenBlackjack(CasinoBlackjackTable table)
        {
            if (table == null || !IsSessionAvailable)
                return;
            if (ActiveSlot != null || ActiveRoulette != null || ActiveHorseRace != null)
                CloseLocalSession();
            if (ActiveBlackjack == table)
                return;
            if (ActiveBlackjack != null)
                SendRequest(RequestOp.BjLeave, ActiveBlackjack.TableId, 0, 0);

            SendRequest(RequestOp.BjSit, table.TableId, 0, 0);
        }

        public void CloseLocalSession()
        {
            _slotAutoSpin = false;
            HoverHint = string.Empty;
            if (ActiveSlot != null)
            {
                ActiveSlot.SetInteractiveFeedback(Slot3DControlKind.None, -1, 0, false);
                int id = ActiveSlot.MachineId;
                ActiveSlot = null;
                SendRequest(RequestOp.SlotVacate, id, 0, 0);
            }
            if (ActiveBlackjack != null)
            {
                ActiveBlackjack.SetHoveredChip(-1);
                ActiveBlackjack.SetLocalSeatedIndex(-1);
                int id = ActiveBlackjack.TableId;
                ActiveBlackjack = null;
                SendRequest(RequestOp.BjLeave, id, 0, 0);
            }
            if (ActiveRoulette != null)
            {
                CasinoRouletteTable rl = ActiveRoulette;
                ActiveRoulette = null;
                rl.SetHoveredSpot(-1, 0);
                rl.SetLocalSeatedIndex(-1);
                SendRequest(RequestOp.RlLeave, rl.TableId, 0, 0);
            }
            if (ActiveHorseRace != null)
            {
                CasinoHorseRaceTrack track = ActiveHorseRace;
                ActiveHorseRace = null;
                track.SetSelectionHighlight(-1, -1);
                track.SetLocalStationIndex(-1);
                SendRequest(RequestOp.RaceLeave, 0, 0, 0);
            }
            if (_isSeated)
                ExitInWorldSeat(restoreBody: true);
            LocalCasinoClosed?.Invoke();
        }

        public void SetSelectedSlotBetIndex(int index)
        {
            if (ActiveSlot == null || _settings == null)
                return;
            int[] bets = _settings.GetSlotBets(ActiveSlot.Tier);
            _selectedSlotBetIndex = Mathf.Clamp(index, 0, bets.Length - 1);
            ActiveSlot.TriggerButtonPressVisual(Slot3DControlKind.BetButton, _selectedSlotBetIndex);
        }

        public void SelectMaxSlotBet()
        {
            if (ActiveSlot == null || _settings == null)
                return;
            int[] bets = _settings.GetSlotBets(ActiveSlot.Tier);
            int bestIdx = 0;
            for (int i = 0; i < bets.Length; i++)
            {
                if (bets[i] <= SharedBalance)
                    bestIdx = i;
            }
            SetSelectedSlotBetIndex(bestIdx);
        }

        public void ToggleSlotAutoSpin()
        {
            if (ActiveSlot == null)
                return;
            _slotAutoSpin = !_slotAutoSpin;
            _slotAutoNextAt = Time.unscaledTime;
            ActiveSlot.TriggerButtonPressVisual(Slot3DControlKind.AutoButton, 0);
        }

        public void TriggerSelectedSlotSpin()
        {
            if (ActiveSlot == null)
                return;
            ActiveSlot.TriggerButtonPressVisual(Slot3DControlKind.SpinButton, 0);
            RequestSlotSpin(SelectedSlotBet);
        }

        public void AdjustLocalBlackjackBet(int delta)
        {
            if (ActiveBlackjack == null || _settings == null)
                return;
            int seatIdx = ActiveBlackjack.FindSeatOf(LocalClientId);
            if (seatIdx < 0)
                return;
            BlackjackSeatState seat = ActiveBlackjack.Seats[seatIdx];
            int cur = ActiveBlackjack.Phase == BlackjackPhase.Settled ? seat.LastBet : seat.StagedBet;
            int cap = Math.Min(_settings.BlackjackMaxBet, SharedBalance);
            int next = Mathf.Clamp(cur + delta, 0, Math.Max(0, cap));
            RequestBjSetBet(next);
        }

        public void RequestSlotSpin(int bet)
        {
            if (ActiveSlot == null)
                return;
            SendRequest(RequestOp.SlotSpin, ActiveSlot.MachineId, bet, 0);
        }

        public void RequestBjSetBet(int bet)
        {
            if (ActiveBlackjack == null)
                return;
            SendRequest(RequestOp.BjSetBet, ActiveBlackjack.TableId, bet, 0);
        }

        public void RequestBjDeal()
        {
            if (ActiveBlackjack == null)
                return;
            Juice?.SoftClearCelebration();
            SendRequest(RequestOp.BjDeal, ActiveBlackjack.TableId, 0, 0);
        }

        public void RequestBjInsurance(bool take)
        {
            if (ActiveBlackjack == null)
                return;
            SendRequest(RequestOp.BjInsurance, ActiveBlackjack.TableId, take ? 1 : 0, 0);
        }

        public void RequestBjHit()
        {
            if (ActiveBlackjack == null)
                return;
            SendRequest(RequestOp.BjHit, ActiveBlackjack.TableId, 0, 0);
        }

        public void RequestBjStand()
        {
            if (ActiveBlackjack == null)
                return;
            SendRequest(RequestOp.BjStand, ActiveBlackjack.TableId, 0, 0);
        }

        public void RequestBjDouble()
        {
            if (ActiveBlackjack == null)
                return;
            SendRequest(RequestOp.BjDouble, ActiveBlackjack.TableId, 0, 0);
        }

        public void RequestBjSplit()
        {
            if (ActiveBlackjack == null)
                return;
            SendRequest(RequestOp.BjSplit, ActiveBlackjack.TableId, 0, 0);
        }

        public void RequestBjSurrender()
        {
            if (ActiveBlackjack == null)
                return;
            SendRequest(RequestOp.BjSurrender, ActiveBlackjack.TableId, 0, 0);
        }

        public void RequestBjNewRound()
        {
            if (ActiveBlackjack == null)
                return;
            Juice?.SoftClearCelebration();
            SendRequest(RequestOp.BjNewRound, ActiveBlackjack.TableId, 0, 0);
        }

        // ───────────────────────── 씬 검색 · 네트워크 등록 ─────────────────────────

        private void DiscoverMachinesAndTables()
        {
            _slots.Clear();
            _tables.Clear();
            _bjRuntimes.Clear();

            CasinoSlotMachine[] foundSlots = FindObjectsByType<CasinoSlotMachine>(FindObjectsSortMode.None);
            Array.Sort(foundSlots, CompareTransforms);
            for (int i = 0; i < foundSlots.Length; i++)
            {
                if (foundSlots[i].gameObject.scene != gameObject.scene)
                    continue;
                int id = _slots.Count;
                _slots.Add(foundSlots[i]);
                foundSlots[i].AttachManager(this, id, Art, Sound);
            }

            CasinoBlackjackTable[] foundTables = FindObjectsByType<CasinoBlackjackTable>(FindObjectsSortMode.None);
            Array.Sort(foundTables, CompareTransforms);
            for (int i = 0; i < foundTables.Length; i++)
            {
                if (foundTables[i].gameObject.scene != gameObject.scene)
                    continue;
                int id = _tables.Count;
                _tables.Add(foundTables[i]);
                foundTables[i].AttachManager(this, id, Art, Sound);
                var rt = new ServerBlackjackRuntime();
                BlackjackRules.BuildShuffledShoe(rt.Shoe, _settings.BlackjackDeckCount, _serverRng);
                foundTables[i].ShoeRemaining = rt.Shoe.Count;
                _bjRuntimes.Add(rt);
            }
        }

        private static int CompareTransforms(Component a, Component b)
        {
            Vector3 pa = a.transform.position;
            Vector3 pb = b.transform.position;
            int c = pa.x.CompareTo(pb.x);
            if (c != 0) return c;
            c = pa.z.CompareTo(pb.z);
            if (c != 0) return c;
            return string.CompareOrdinal(a.gameObject.name, b.gameObject.name);
        }

        private void EnsureNetworkRegistered()
        {
            if (_network == null)
                _network = NetworkManager.Singleton;
            if (_network == null)
                return;

            bool listening = _network.IsListening && _network.CustomMessagingManager != null;
            if (listening && !_registered)
            {
                _registered = true;
                _network.CustomMessagingManager.RegisterNamedMessageHandler(RequestMsg, OnServerReceiveRequest);
                _network.CustomMessagingManager.RegisterNamedMessageHandler(SlotStateMsg, OnClientReceiveSlotState);
                _network.CustomMessagingManager.RegisterNamedMessageHandler(BlackjackStateMsg, OnClientReceiveBlackjackState);
                _network.CustomMessagingManager.RegisterNamedMessageHandler(NoticeMsg, OnClientReceiveNotice);
                _network.CustomMessagingManager.RegisterNamedMessageHandler(RouletteStateMsg, OnClientReceiveRouletteState);
                _network.CustomMessagingManager.RegisterNamedMessageHandler(RaceStateMsg, OnClientReceiveRaceState);
                _network.OnClientDisconnectCallback += HandleClientDisconnected;

                if (!_network.IsServer)
                    SendRequest(RequestOp.SyncAll, 0, 0, 0);
            }
            else if (!listening && _registered)
            {
                UnregisterNetwork();
            }
        }

        private void UnregisterNetwork()
        {
            if (!_registered)
                return;
            _registered = false;
            if (_network != null)
            {
                _network.OnClientDisconnectCallback -= HandleClientDisconnected;
                if (_network.CustomMessagingManager != null)
                {
                    _network.CustomMessagingManager.UnregisterNamedMessageHandler(RequestMsg);
                    _network.CustomMessagingManager.UnregisterNamedMessageHandler(SlotStateMsg);
                    _network.CustomMessagingManager.UnregisterNamedMessageHandler(BlackjackStateMsg);
                    _network.CustomMessagingManager.UnregisterNamedMessageHandler(NoticeMsg);
                    _network.CustomMessagingManager.UnregisterNamedMessageHandler(RouletteStateMsg);
                    _network.CustomMessagingManager.UnregisterNamedMessageHandler(RaceStateMsg);
                }
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (!IsServer)
                return;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].OccupantClientId == clientId)
                {
                    _slots[i].ApplyOccupant(CasinoSlotMachine.NoOccupant, string.Empty);
                    BroadcastSlotState(i, isNewSpin: false);
                }
            }
            for (int i = 0; i < _tables.Count; i++)
            {
                if (_tables[i].FindSeatOf(clientId) >= 0)
                    ServerHandleBjLeave(clientId, i);
            }
            ServerEjectFromRoulette(clientId);
            ServerEjectFromRace(clientId);
        }

        private void SendRequest(RequestOp op, int targetId, int arg0, int arg1)
        {
            if (_network == null || !_network.IsListening)
                return;
            if (_network.IsServer)
            {
                ProcessServerRequest(_network.LocalClientId, op, targetId, arg0, arg1);
                return;
            }
            if (_network.CustomMessagingManager == null)
                return;

            using var writer = new FastBufferWriter(32, Allocator.Temp);
            writer.WriteValueSafe((byte)op);
            writer.WriteValueSafe(targetId);
            writer.WriteValueSafe(arg0);
            writer.WriteValueSafe(arg1);
            _network.CustomMessagingManager.SendNamedMessage(
                RequestMsg, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        private void OnServerReceiveRequest(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer)
                return;
            reader.ReadValueSafe(out byte opByte);
            reader.ReadValueSafe(out int targetId);
            reader.ReadValueSafe(out int arg0);
            reader.ReadValueSafe(out int arg1);
            ProcessServerRequest(senderClientId, (RequestOp)opByte, targetId, arg0, arg1);
        }

        // ───────────────────────── 서버 권위 처리 ─────────────────────────

        private void ProcessServerRequest(ulong sender, RequestOp op, int targetId, int arg0, int arg1)
        {
            if (!IsServer || _shop == null || !_shop.IsAvailable)
                return;
            if (_sceneFlow != null && (_sceneFlow.IsLoading || _sceneFlow.Current != SceneId.InGameLobby))
                return;

            switch (op)
            {
                case RequestOp.SyncAll:
                    for (int i = 0; i < _slots.Count; i++)
                        BroadcastSlotState(i, false, sender);
                    for (int i = 0; i < _tables.Count; i++)
                        BroadcastBlackjackState(i, false, sender);
                    for (int i = 0; i < _roulettes.Count; i++)
                        BroadcastRouletteState(i, false, sender);
                    BroadcastRaceState(false, sender);
                    break;
                case RequestOp.SlotOccupy:
                    ServerHandleSlotOccupy(sender, targetId);
                    break;
                case RequestOp.SlotVacate:
                    ServerHandleSlotVacate(sender, targetId);
                    break;
                case RequestOp.SlotSpin:
                    ServerHandleSlotSpin(sender, targetId, arg0);
                    break;
                case RequestOp.BjSit:
                    ServerHandleBjSit(sender, targetId);
                    break;
                case RequestOp.BjLeave:
                    ServerHandleBjLeave(sender, targetId);
                    break;
                case RequestOp.BjSetBet:
                    ServerHandleBjSetBet(sender, targetId, arg0);
                    break;
                case RequestOp.BjDeal:
                    ServerHandleBjDeal(sender, targetId);
                    break;
                case RequestOp.BjInsurance:
                    ServerHandleBjInsurance(sender, targetId, arg0 != 0);
                    break;
                case RequestOp.BjHit:
                    ServerHandleBjAction(sender, targetId, RequestOp.BjHit);
                    break;
                case RequestOp.BjStand:
                    ServerHandleBjAction(sender, targetId, RequestOp.BjStand);
                    break;
                case RequestOp.BjDouble:
                    ServerHandleBjAction(sender, targetId, RequestOp.BjDouble);
                    break;
                case RequestOp.BjSplit:
                    ServerHandleBjAction(sender, targetId, RequestOp.BjSplit);
                    break;
                case RequestOp.BjSurrender:
                    ServerHandleBjAction(sender, targetId, RequestOp.BjSurrender);
                    break;
                case RequestOp.BjNewRound:
                    ServerHandleBjNewRound(sender, targetId);
                    break;
                case RequestOp.RlSit:
                case RequestOp.RlLeave:
                case RequestOp.RlPlace:
                case RequestOp.RlRemove:
                case RequestOp.RlUndo:
                case RequestOp.RlClear:
                case RequestOp.RlRebet:
                case RequestOp.RlDouble:
                case RequestOp.RlReady:
                    ServerHandleRouletteRequest(sender, op, targetId, arg0, arg1);
                    break;
                case RequestOp.RaceSit:
                case RequestOp.RaceLeave:
                case RequestOp.RaceBet:
                case RequestOp.RaceCancel:
                case RequestOp.RaceCancelAll:
                case RequestOp.RaceReady:
                    ServerHandleRaceRequest(sender, op, arg0, arg1);
                    break;
            }
        }

        private bool IsWithinRange(ulong clientId, Vector3 targetPos)
        {
            if (_network == null || !_network.ConnectedClients.TryGetValue(clientId, out NetworkClient client)
                || client.PlayerObject == null)
                return false;
            Vector3 delta = client.PlayerObject.transform.position - targetPos;
            delta.y = 0f;
            float maxRange = _settings != null ? _settings.ServerInteractRange : 4.5f;
            return delta.sqrMagnitude <= maxRange * maxRange;
        }

        private string DisplayNameOf(ulong clientId)
        {
            if (_network != null && _network.ConnectedClients.TryGetValue(clientId, out NetworkClient client)
                && client.PlayerObject != null)
            {
                PlayerNameTag tag = client.PlayerObject.GetComponent<PlayerNameTag>();
                if (tag != null && !string.IsNullOrEmpty(tag.DisplayName))
                    return tag.DisplayName;
            }
            return clientId == NetworkManager.ServerClientId ? "호스트" : $"플레이어 {clientId}";
        }

        // ── 슬롯머신 서버 로직 ──

        private void ServerHandleSlotOccupy(ulong sender, int machineId)
        {
            if (machineId < 0 || machineId >= _slots.Count)
                return;
            CasinoSlotMachine slot = _slots[machineId];
            if (!IsWithinRange(sender, slot.transform.position))
            {
                SendNotice(sender, "기계 가까이에서 이용해 주세요.");
                return;
            }
            if (slot.OccupantClientId != CasinoSlotMachine.NoOccupant && slot.OccupantClientId != sender)
            {
                SendNotice(sender, $"{slot.OccupantName} 님이 사용 중인 슬롯머신입니다.");
                return;
            }

            slot.ApplyOccupant(sender, DisplayNameOf(sender));
            BroadcastSlotState(machineId, isNewSpin: false);

            if (sender == LocalClientId)
            {
                EnterLocalSlot(slot);
            }
            else
            {
                SendNotice(sender, $"__OPEN_SLOT__:{machineId}");
            }
        }

        private void ServerHandleSlotVacate(ulong sender, int machineId)
        {
            if (machineId < 0 || machineId >= _slots.Count)
                return;
            CasinoSlotMachine slot = _slots[machineId];
            if (slot.OccupantClientId != sender)
                return;
            slot.ApplyOccupant(CasinoSlotMachine.NoOccupant, string.Empty);
            BroadcastSlotState(machineId, isNewSpin: false);
        }

        private void ServerHandleSlotSpin(ulong sender, int machineId, int bet)
        {
            if (machineId < 0 || machineId >= _slots.Count)
                return;
            CasinoSlotMachine slot = _slots[machineId];
            if (slot.OccupantClientId != sender || !IsWithinRange(sender, slot.transform.position))
                return;
            if (slot.IsSpinning || HasPendingSlotPayout(machineId))
                return;
            if (!_settings.IsValidSlotBet(slot.Tier, bet))
            {
                SendNotice(sender, "올바르지 않은 베팅 금액입니다.");
                return;
            }
            if (!_shop.ServerTryAdjustBalance(-bet))
            {
                SendNotice(sender, $"공동 자금이 부족합니다 (필요 ${bet} · 잔액 ${_shop.Balance}).");
                return;
            }

            SlotSpinOutcome outcome = SlotMachineRules.RollSpin(slot.Tier, bet, _serverRng);
            uint seq = _nextSpinSequence++;
            slot.ApplySpinBroadcast(seq, sender, DisplayNameOf(sender), bet, outcome);

            if (outcome.Payout > 0)
            {
                float settleDelay = _settings.Reel3StopSeconds
                    + (outcome.HasAnticipation ? _settings.AnticipationExtraSeconds : 0f);
                _pendingSlotPayouts.Add(new PendingSlotPayout
                {
                    MachineId = machineId,
                    PayAtTime = Time.time + settleDelay,
                    Payout = outcome.Payout,
                    Settled = false,
                });
            }

            BroadcastSlotState(machineId, isNewSpin: true);
        }

        private bool HasPendingSlotPayout(int machineId)
        {
            for (int i = 0; i < _pendingSlotPayouts.Count; i++)
            {
                if (!_pendingSlotPayouts[i].Settled && _pendingSlotPayouts[i].MachineId == machineId)
                    return true;
            }
            return false;
        }

        private void FlushAllPendingSlotPayouts()
        {
            for (int i = 0; i < _pendingSlotPayouts.Count; i++)
            {
                PendingSlotPayout p = _pendingSlotPayouts[i];
                if (!p.Settled && p.Payout > 0 && _shop != null)
                {
                    p.Settled = true;
                    _shop.ServerTryAdjustBalance(p.Payout);
                }
            }
            _pendingSlotPayouts.Clear();
        }

        // ── 블랙잭 서버 로직 ──

        private void ServerHandleBjSit(ulong sender, int tableId)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];
            if (!IsWithinRange(sender, table.transform.position))
            {
                SendNotice(sender, "테이블 가까이에서 이용해 주세요.");
                return;
            }

            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0)
            {
                for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
                {
                    if (!table.Seats[i].IsOccupied)
                    {
                        seatIndex = i;
                        break;
                    }
                }
                if (seatIndex < 0)
                {
                    SendNotice(sender, "블랙잭 테이블 좌석이 모두 찼습니다.");
                    return;
                }
                BlackjackSeatState seat = table.Seats[seatIndex];
                seat.OccupantClientId = sender;
                seat.OccupantName = DisplayNameOf(sender);
                seat.StagedBet = Mathf.Clamp(_settings.BlackjackDefaultBet, _settings.BlackjackMinBet,
                    Mathf.Max(_settings.BlackjackMinBet, Math.Min(_settings.BlackjackMaxBet, Math.Max(1, _shop.Balance))));
                seat.LastBet = seat.StagedBet;
                seat.ClearRound();
            }

            BroadcastBlackjackState(tableId, playChipSound: false);
            if (sender == LocalClientId)
            {
                EnterLocalBlackjack(table);
            }
            else
            {
                SendNotice(sender, $"__OPEN_BJ__:{tableId}");
            }
        }

        private void ServerHandleBjLeave(ulong sender, int tableId)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];
            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0)
                return;

            BlackjackSeatState seat = table.Seats[seatIndex];
            // 진행 중인 핸드가 있으면 자동 스탠드 처리해 다른 착석자가 멈추지 않게 한다.
            if (table.Phase == BlackjackPhase.Dealing)
            {
                seat.Hands[0].IsStanding = true;
            }
            else if (table.Phase == BlackjackPhase.Insurance)
            {
                seat.InsuranceDecided = true;
                CheckInsuranceComplete(tableId);
            }
            else if (table.Phase == BlackjackPhase.PlayerTurn && table.ActiveSeatIndex == seatIndex)
            {
                seat.Hands[0].IsStanding = true;
                seat.Hands[1].IsStanding = true;
                AdvanceBlackjackTurn(tableId);
            }

            seat.OccupantClientId = BlackjackSeatState.EmptyOccupant;
            seat.OccupantName = string.Empty;
            if (table.Phase == BlackjackPhase.Betting || table.OccupiedSeatCount == 0)
            {
                seat.ClearRound();
                if (table.OccupiedSeatCount == 0)
                {
                    _bjRuntimes[tableId].DealQueue.Clear();
                    table.Phase = BlackjackPhase.Betting;
                    table.DealerCards.Clear();
                    table.DealerHoleRevealed = false;
                    table.ActiveSeatIndex = -1;
                    table.StatusBanner = string.Empty;
                }
            }

            BroadcastBlackjackState(tableId, playChipSound: false);
        }

        private void ServerHandleBjSetBet(ulong sender, int tableId, int bet)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];
            if (table.Phase != BlackjackPhase.Betting && table.Phase != BlackjackPhase.Settled)
                return;
            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0)
                return;

            if (table.Phase == BlackjackPhase.Settled)
                ResetTableToBetting(table, _bjRuntimes[tableId]);

            int clamped = Mathf.Clamp(bet, 0, _settings.BlackjackMaxBet);
            table.Seats[seatIndex].StagedBet = clamped;
            if (clamped > 0)
                table.Seats[seatIndex].LastBet = clamped;
            BroadcastBlackjackState(tableId, playChipSound: true);
        }

        private void ServerHandleBjNewRound(ulong sender, int tableId)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];
            if (table.Phase != BlackjackPhase.Settled || table.FindSeatOf(sender) < 0)
                return;
            ResetTableToBetting(table, _bjRuntimes[tableId]);
            BroadcastBlackjackState(tableId, playChipSound: false);
        }

        private void ServerHandleBjDeal(ulong sender, int tableId)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];
            if (table.FindSeatOf(sender) < 0)
                return;
            if (table.Phase == BlackjackPhase.Settled)
                ResetTableToBetting(table, _bjRuntimes[tableId]);
            if (table.Phase != BlackjackPhase.Betting)
                return;

            // 베팅 합계 검증 및 원자적 차감.
            int totalBet = 0;
            int bettingSeats = 0;
            for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
            {
                BlackjackSeatState seat = table.Seats[i];
                if (!seat.IsOccupied || seat.StagedBet < _settings.BlackjackMinBet)
                    continue;
                totalBet += seat.StagedBet;
                bettingSeats++;
            }

            if (bettingSeats == 0)
            {
                SendNotice(sender, "최소 $1 이상 베팅해 주세요.");
                return;
            }
            if (!_shop.ServerTryAdjustBalance(-totalBet))
            {
                SendNotice(sender, $"공동 자금이 부족합니다 (필요 ${totalBet} · 잔액 ${_shop.Balance}).");
                return;
            }

            ServerBlackjackRuntime rt = _bjRuntimes[tableId];
            if (rt.Shoe.Count < _settings.BlackjackReshuffleThreshold)
                BlackjackRules.BuildShuffledShoe(rt.Shoe, _settings.BlackjackDeckCount, _serverRng);

            table.RoundNumber++;
            table.DealerCards.Clear();
            table.DealerHoleRevealed = false;
            table.StatusBanner = string.Empty;

            for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
            {
                BlackjackSeatState seat = table.Seats[i];
                seat.ClearRound();
                if (!seat.IsOccupied || seat.StagedBet < _settings.BlackjackMinBet)
                    continue;
                seat.Hands[0].Bet = seat.StagedBet;
                seat.LastBet = seat.StagedBet;
            }

            // 카지노 표준 순차 딜 큐: 1패스(좌석 1장씩 → 딜러 오픈 카드) → 2패스(좌석 2번째 1장씩 → 딜러 홀카드).
            rt.DealQueue.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
                {
                    if (table.Seats[i].Hands[0].Bet > 0)
                        rt.DealQueue.Enqueue(i);
                }
                rt.DealQueue.Enqueue(-1);
            }

            table.Phase = BlackjackPhase.Dealing;
            table.ActiveSeatIndex = -1;
            table.ActiveHandIndex = 0;
            table.StatusBanner = "카드 배분 중...";

            // 첫 장은 즉시 배분해 입력 즉각성을 유지하고, 나머지 카드는 간격을 두고 한 장씩 뽑는다.
            DealNextInitialCard(tableId, playChipSound: true);
        }

        private void DealNextInitialCard(int tableId, bool playChipSound)
        {
            CasinoBlackjackTable table = _tables[tableId];
            ServerBlackjackRuntime rt = _bjRuntimes[tableId];
            if (rt.DealQueue.Count == 0)
            {
                FinishInitialDeal(tableId);
                return;
            }

            int target = rt.DealQueue.Dequeue();
            PlayingCard drawn = DrawCard(rt);
            table.ShoeRemaining = rt.Shoe.Count;

            if (target < 0)
            {
                table.DealerCards.Add(drawn);
                table.StatusBanner = table.DealerCards.Count == 1
                    ? "딜러 오픈 카드 배분..."
                    : "딜러 히든 카드 배분...";
            }
            else
            {
                BlackjackSeatState seat = table.Seats[target];
                seat.Hands[0].Cards.Add(drawn);
                HandEvaluation eval = BlackjackRules.EvaluateHand(seat.Hands[0].Cards);
                table.StatusBanner = eval.IsNaturalBlackjack
                    ? $"{seat.OccupantName} · BLACKJACK 21!"
                    : $"{seat.OccupantName} 카드 배분 중...";
            }

            rt.NextDealActionAt = Time.time + (rt.DealQueue.Count > 0
                ? _settings.BlackjackDealCardInterval
                : _settings.BlackjackDealCompleteHold);
            BroadcastBlackjackState(tableId, playChipSound);
        }

        private void FinishInitialDeal(int tableId)
        {
            CasinoBlackjackTable table = _tables[tableId];
            if (table.DealerCards.Count >= 1 && table.DealerCards[0].Rank == CardRank.Ace)
            {
                table.Phase = BlackjackPhase.Insurance;
                table.StatusBanner = "딜러 에이스 — 인슈어런스(2:1)를 선택하세요";
                for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
                    table.Seats[i].InsuranceDecided = table.Seats[i].Hands[0].Bet <= 0;
                BroadcastBlackjackState(tableId, playChipSound: false);
                return;
            }

            ProceedAfterInsurance(tableId);
        }

        private void ServerHandleBjInsurance(ulong sender, int tableId, bool take)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];
            if (table.Phase != BlackjackPhase.Insurance)
                return;
            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0)
                return;

            BlackjackSeatState seat = table.Seats[seatIndex];
            if (seat.InsuranceDecided || seat.Hands[0].Bet <= 0)
                return;

            if (take)
            {
                int cost = BlackjackRules.InsuranceCost(seat.Hands[0].Bet);
                if (!_shop.ServerTryAdjustBalance(-cost))
                {
                    SendNotice(sender, $"인슈어런스 자금이 부족합니다 (${cost}).");
                    return;
                }
                seat.InsuranceBet = cost;
            }
            seat.InsuranceDecided = true;
            CheckInsuranceComplete(tableId);
        }

        private void CheckInsuranceComplete(int tableId)
        {
            CasinoBlackjackTable table = _tables[tableId];
            for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
            {
                if (table.Seats[i].Hands[0].Bet > 0 && !table.Seats[i].InsuranceDecided)
                {
                    BroadcastBlackjackState(tableId, playChipSound: true);
                    return;
                }
            }
            ProceedAfterInsurance(tableId);
        }

        private void ProceedAfterInsurance(int tableId)
        {
            CasinoBlackjackTable table = _tables[tableId];
            HandEvaluation dealerEval = BlackjackRules.EvaluateHand(table.DealerCards);

            // 딜러 내추럴 블랙잭 → 홀카드 먼저 공개해 플레이어가 확인한 뒤 정산.
            if (dealerEval.IsNaturalBlackjack)
            {
                table.DealerHoleRevealed = true;
                table.Phase = BlackjackPhase.DealerTurn;
                table.StatusBanner = "딜러 홀카드 공개...";
                _bjRuntimes[tableId].NextDealerActionAt = Time.time + _settings.DealerDrawInterval;
                BroadcastBlackjackState(tableId, playChipSound: false);
                return;
            }

            // 플레이어 내추럴 블랙잭은 자동 스탠드.
            for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
            {
                BlackjackHandState h = table.Seats[i].Hands[0];
                if (h.Bet > 0 && BlackjackRules.EvaluateHand(h.Cards).IsNaturalBlackjack)
                    h.IsStanding = true;
            }

            table.Phase = BlackjackPhase.PlayerTurn;
            table.ActiveSeatIndex = -1;
            table.ActiveHandIndex = 0;
            AdvanceBlackjackTurn(tableId);
        }

        private void ServerHandleBjAction(ulong sender, int tableId, RequestOp op)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];
            if (table.Phase != BlackjackPhase.PlayerTurn)
                return;
            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0 || seatIndex != table.ActiveSeatIndex)
                return;

            BlackjackSeatState seat = table.Seats[seatIndex];
            BlackjackHandState hand = seat.Hands[table.ActiveHandIndex];
            ServerBlackjackRuntime rt = _bjRuntimes[tableId];
            bool chipSound = false;

            switch (op)
            {
                case RequestOp.BjHit:
                {
                    hand.Cards.Add(DrawCard(rt));
                    table.ShoeRemaining = rt.Shoe.Count;
                    HandEvaluation eval = BlackjackRules.EvaluateHand(hand.Cards, seat.HasSplit);
                    if (eval.IsBust || eval.Total == 21)
                    {
                        hand.IsStanding = true;
                        AdvanceBlackjackTurn(tableId);
                        return;
                    }
                    break;
                }
                case RequestOp.BjStand:
                {
                    hand.IsStanding = true;
                    AdvanceBlackjackTurn(tableId);
                    return;
                }
                case RequestOp.BjDouble:
                {
                    if (!BlackjackRules.CanDoubleDown(hand.Cards, hand.Bet, _shop.Balance))
                    {
                        SendNotice(sender, "더블 다운 조건 또는 공동 잔액이 부족합니다.");
                        return;
                    }
                    if (!_shop.ServerTryAdjustBalance(-hand.Bet))
                        return;
                    hand.Bet *= 2;
                    hand.IsDoubled = true;
                    hand.Cards.Add(DrawCard(rt));
                    table.ShoeRemaining = rt.Shoe.Count;
                    hand.IsStanding = true;
                    AdvanceBlackjackTurn(tableId);
                    return;
                }
                case RequestOp.BjSplit:
                {
                    if (!BlackjackRules.CanSplit(hand.Cards, seat.HasSplit, hand.Bet, _shop.Balance))
                    {
                        SendNotice(sender, "스플릿 조건 또는 공동 잔액이 부족합니다.");
                        return;
                    }
                    if (!_shop.ServerTryAdjustBalance(-hand.Bet))
                        return;
                    seat.HasSplit = true;
                    PlayingCard moved = hand.Cards[1];
                    hand.Cards.RemoveAt(1);
                    seat.Hands[1].Bet = hand.Bet;
                    seat.Hands[1].Cards.Add(moved);
                    // 두 핸드에 각각 2번째 카드 지급.
                    seat.Hands[0].Cards.Add(DrawCard(rt));
                    seat.Hands[1].Cards.Add(DrawCard(rt));
                    table.ShoeRemaining = rt.Shoe.Count;
                    chipSound = true;
                    // 첫 핸드가 21이면 바로 다음 핸드로.
                    if (BlackjackRules.EvaluateHand(seat.Hands[0].Cards, isSplitHand: true).Total == 21)
                    {
                        seat.Hands[0].IsStanding = true;
                        AdvanceBlackjackTurn(tableId);
                        return;
                    }
                    break;
                }
                case RequestOp.BjSurrender:
                {
                    if (!BlackjackRules.CanSurrender(hand.Cards, seat.HasSplit, hand.Bet))
                        return;
                    hand.IsSurrendered = true;
                    hand.IsStanding = true;
                    AdvanceBlackjackTurn(tableId);
                    return;
                }
            }

            BroadcastBlackjackState(tableId, chipSound);
        }

        private void AdvanceBlackjackTurn(int tableId)
        {
            CasinoBlackjackTable table = _tables[tableId];
            int startSeat = Math.Max(0, table.ActiveSeatIndex);
            for (int s = startSeat; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState seat = table.Seats[s];
                int hStart = s == table.ActiveSeatIndex ? table.ActiveHandIndex : 0;
                for (int h = hStart; h < seat.ActiveHandCount; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    if (hand.Bet <= 0 || hand.IsStanding)
                        continue;
                    HandEvaluation eval = BlackjackRules.EvaluateHand(hand.Cards, seat.HasSplit);
                    if (eval.IsBust || eval.Total == 21)
                    {
                        hand.IsStanding = true;
                        continue;
                    }
                    table.ActiveSeatIndex = s;
                    table.ActiveHandIndex = h;
                    table.StatusBanner = $"{seat.OccupantName} 차례" + (seat.HasSplit ? $" (핸드 {h + 1})" : string.Empty);
                    BroadcastBlackjackState(tableId, playChipSound: false);
                    return;
                }
            }

            // 모든 좌석 종료 → 딜러 턴 진입.
            table.ActiveSeatIndex = -1;
            table.ActiveHandIndex = 0;
            table.DealerHoleRevealed = true;

            bool anyNonBustHand = false;
            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState seat = table.Seats[s];
                for (int h = 0; h < seat.ActiveHandCount; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    if (hand.Bet > 0 && !hand.IsSurrendered)
                    {
                        HandEvaluation eval = BlackjackRules.EvaluateHand(hand.Cards, seat.HasSplit);
                        if (!eval.IsBust)
                            anyNonBustHand = true;
                    }
                }
            }

            // 전원 버스트 또는 포기라면 딜러 홀카드 대기 없이 즉시 정산한다.
            if (!anyNonBustHand)
            {
                SettleBlackjackTable(tableId);
                return;
            }

            // 내추럴 블랙잭이나 일반 스탠드 핸드가 있으면 딜러 홀카드 뒤집기를 먼저 보여준 뒤 드로우·정산한다.
            table.Phase = BlackjackPhase.DealerTurn;
            table.StatusBanner = "딜러 홀카드 공개...";
            _bjRuntimes[tableId].NextDealerActionAt = Time.time + _settings.DealerDrawInterval;
            BroadcastBlackjackState(tableId, playChipSound: false);
        }

        private void SettleBlackjackTable(int tableId)
        {
            CasinoBlackjackTable table = _tables[tableId];
            HandEvaluation dealerEval = BlackjackRules.EvaluateHand(table.DealerCards);
            int totalPayout = 0;
            int totalWagered = 0;

            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState seat = table.Seats[s];
                if (seat.InsuranceBet > 0)
                {
                    totalWagered += seat.InsuranceBet;
                    seat.InsurancePayout = BlackjackRules.InsurancePayout(seat.InsuranceBet, dealerEval.IsNaturalBlackjack);
                    totalPayout += seat.InsurancePayout;
                }

                for (int h = 0; h < seat.ActiveHandCount; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    if (hand.Bet <= 0)
                        continue;
                    totalWagered += hand.Bet;
                    (BlackjackHandOutcome outcome, int payout) = BlackjackRules.SettleHand(
                        hand.Cards, hand.Bet, seat.HasSplit, hand.IsSurrendered, table.DealerCards);
                    hand.Outcome = outcome;
                    hand.Payout = payout;
                    totalPayout += payout;
                }
            }

            if (totalPayout > 0)
                _shop.ServerTryAdjustBalance(totalPayout);

            table.Phase = BlackjackPhase.Settled;
            int net = totalPayout - totalWagered;
            table.StatusBanner = dealerEval.IsNaturalBlackjack ? "딜러 블랙잭!"
                : dealerEval.IsBust ? $"딜러 버스트! (총 반환 ${totalPayout})"
                : net > 0 ? $"라운드 승리! (+${net})"
                : net == 0 ? "무승부 (PUSH)"
                : $"딜러 승리 ({dealerEval.Total})";
            _bjRuntimes[tableId].SettledAt = Time.time;

            BroadcastBlackjackState(tableId, playChipSound: totalPayout > 0);
        }

        private static void ResetTableToBetting(CasinoBlackjackTable table, ServerBlackjackRuntime rt = null)
        {
            rt?.DealQueue.Clear();
            table.Phase = BlackjackPhase.Betting;
            table.DealerCards.Clear();
            table.DealerHoleRevealed = false;
            table.ActiveSeatIndex = -1;
            table.ActiveHandIndex = 0;
            table.StatusBanner = string.Empty;
            for (int i = 0; i < CasinoBlackjackTable.MaxSeats; i++)
            {
                table.Seats[i].ClearRound();
                if (table.Seats[i].IsOccupied)
                    table.Seats[i].StagedBet = table.Seats[i].LastBet;
            }
        }

        private static bool HasAnyLivePlayerHand(CasinoBlackjackTable table)
        {
            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState seat = table.Seats[s];
                for (int h = 0; h < seat.ActiveHandCount; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    if (hand.Bet > 0 && !hand.IsSurrendered)
                    {
                        HandEvaluation eval = BlackjackRules.EvaluateHand(hand.Cards, seat.HasSplit);
                        if (!eval.IsBust && !eval.IsNaturalBlackjack)
                            return true;
                    }
                }
            }
            return false;
        }

        private PlayingCard DrawCard(ServerBlackjackRuntime rt)
        {
            if (rt.Shoe.Count == 0)
                BlackjackRules.BuildShuffledShoe(rt.Shoe, _settings.BlackjackDeckCount, _serverRng);
            int last = rt.Shoe.Count - 1;
            PlayingCard card = rt.Shoe[last];
            rt.Shoe.RemoveAt(last);
            return card;
        }

        private void TickServerTimers()
        {
            float now = Time.time;
            TickRouletteServer(now);
            TickRaceServer(now);

            // 1) 슬롯 3번 릴 정지 시점 배당 지급.
            for (int i = _pendingSlotPayouts.Count - 1; i >= 0; i--)
            {
                PendingSlotPayout p = _pendingSlotPayouts[i];
                if (p.Settled || now < p.PayAtTime)
                    continue;
                p.Settled = true;
                if (p.Payout > 0)
                    _shop.ServerTryAdjustBalance(p.Payout);
                _pendingSlotPayouts.RemoveAt(i);
            }

            // 2) 블랙잭 초기 카드 순차 배분 + 딜러 순차 드로우.
            for (int t = 0; t < _tables.Count; t++)
            {
                CasinoBlackjackTable table = _tables[t];
                ServerBlackjackRuntime rt = _bjRuntimes[t];

                if (table.Phase == BlackjackPhase.Dealing)
                {
                    if (now < rt.NextDealActionAt)
                        continue;
                    if (rt.DealQueue.Count > 0)
                        DealNextInitialCard(t, playChipSound: false);
                    else
                        FinishInitialDeal(t);
                    continue;
                }

                if (table.Phase != BlackjackPhase.DealerTurn)
                    continue;
                if (now < rt.NextDealerActionAt)
                    continue;

                if (HasAnyLivePlayerHand(table) && BlackjackRules.DealerMustHit(table.DealerCards))
                {
                    table.DealerCards.Add(DrawCard(rt));
                    table.ShoeRemaining = rt.Shoe.Count;
                    table.StatusBanner = "딜러 카드 드로우...";
                    rt.NextDealerActionAt = now + _settings.DealerDrawInterval;
                    BroadcastBlackjackState(t, playChipSound: false);
                }
                else
                {
                    SettleBlackjackTable(t);
                }
            }
        }

        // ───────────────────────── 상태 브로드캐스트 · 수신 ─────────────────────────

        private void BroadcastSlotState(int machineId, bool isNewSpin, ulong? singleTarget = null)
        {
            if (_network == null || _network.CustomMessagingManager == null || machineId < 0 || machineId >= _slots.Count)
                return;

            CasinoSlotMachine slot = _slots[machineId];
            using var writer = new FastBufferWriter(128, Allocator.Temp);
            writer.WriteValueSafe(machineId);
            writer.WriteValueSafe(isNewSpin);
            writer.WriteValueSafe(slot.SpinSequence);
            writer.WriteValueSafe(slot.OccupantClientId);
            writer.WriteValueSafe(slot.OccupantName ?? string.Empty);
            writer.WriteValueSafe(slot.CurrentBet);
            SlotSpinOutcome o = slot.LastOutcome;
            writer.WriteValueSafe((byte)o.Reel0);
            writer.WriteValueSafe((byte)o.Reel1);
            writer.WriteValueSafe((byte)o.Reel2);
            writer.WriteValueSafe(o.Multiplier);
            writer.WriteValueSafe(o.Payout);
            writer.WriteValueSafe((byte)o.WinTier);
            writer.WriteValueSafe(o.HasAnticipation);
            writer.WriteValueSafe((byte)o.MatchedSymbol);
            writer.WriteValueSafe(o.IsTwoCherry);

            if (singleTarget.HasValue)
            {
                if (singleTarget.Value != _network.LocalClientId)
                    _network.CustomMessagingManager.SendNamedMessage(SlotStateMsg, singleTarget.Value, writer, NetworkDelivery.ReliableSequenced);
            }
            else
            {
                _network.CustomMessagingManager.SendNamedMessageToAll(SlotStateMsg, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void OnClientReceiveSlotState(ulong sender, FastBufferReader reader)
        {
            if (IsServer || sender != NetworkManager.ServerClientId)
                return;
            reader.ReadValueSafe(out int machineId);
            if (machineId < 0 || machineId >= _slots.Count)
                return;

            reader.ReadValueSafe(out bool isNewSpin);
            reader.ReadValueSafe(out uint seq);
            reader.ReadValueSafe(out ulong occupantId);
            reader.ReadValueSafe(out string occupantName);
            reader.ReadValueSafe(out int bet);
            reader.ReadValueSafe(out byte r0);
            reader.ReadValueSafe(out byte r1);
            reader.ReadValueSafe(out byte r2);
            reader.ReadValueSafe(out int mult);
            reader.ReadValueSafe(out int payout);
            reader.ReadValueSafe(out byte winTier);
            reader.ReadValueSafe(out bool anticipation);
            reader.ReadValueSafe(out byte matched);
            reader.ReadValueSafe(out bool twoCherry);

            CasinoSlotMachine slot = _slots[machineId];
            if (isNewSpin)
            {
                var outcome = new SlotSpinOutcome(
                    (SlotSymbol)r0, (SlotSymbol)r1, (SlotSymbol)r2,
                    mult, payout, (SlotWinTier)winTier, anticipation, (SlotSymbol)matched, twoCherry);
                slot.ApplySpinBroadcast(seq, occupantId, occupantName, bet, outcome);
            }
            else
            {
                slot.ApplyOccupant(occupantId, occupantName);
            }
        }

        private void BroadcastBlackjackState(int tableId, bool playChipSound, ulong? singleTarget = null)
        {
            if (tableId < 0 || tableId >= _tables.Count)
                return;
            CasinoBlackjackTable table = _tables[tableId];

            // 호스트(서버) 자신은 로컬 테이블 3D·UI·사운드를 즉시 갱신한다.
            if (!singleTarget.HasValue)
            {
                table.NotifyStateChanged(playChipSound);
                if (table.Phase == BlackjackPhase.Settled)
                    PlayLocalBlackjackOutcomeSfx(table);
            }

            if (_network == null || _network.CustomMessagingManager == null)
                return;

            using var writer = new FastBufferWriter(512, Allocator.Temp, 4096);
            writer.WriteValueSafe(tableId);
            writer.WriteValueSafe(playChipSound);
            writer.WriteValueSafe((byte)table.Phase);
            writer.WriteValueSafe(table.ShoeRemaining);
            writer.WriteValueSafe(table.ActiveSeatIndex);
            writer.WriteValueSafe(table.ActiveHandIndex);
            writer.WriteValueSafe(table.DealerHoleRevealed);
            writer.WriteValueSafe(table.RoundNumber);
            writer.WriteValueSafe(table.StatusBanner ?? string.Empty);

            writer.WriteValueSafe((byte)table.DealerCards.Count);
            for (int i = 0; i < table.DealerCards.Count; i++)
            {
                // 비공개 홀카드는 원격 클라이언트에 실제 값을 보내지 않아 패킷 엿보기를 막는다.
                byte code = (i == 1 && !table.DealerHoleRevealed) ? (byte)0 : table.DealerCards[i].ToByte();
                writer.WriteValueSafe(code);
            }

            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState seat = table.Seats[s];
                writer.WriteValueSafe(seat.OccupantClientId);
                writer.WriteValueSafe(seat.OccupantName ?? string.Empty);
                writer.WriteValueSafe(seat.StagedBet);
                writer.WriteValueSafe(seat.LastBet);
                writer.WriteValueSafe(seat.HasSplit);
                writer.WriteValueSafe(seat.InsuranceDecided);
                writer.WriteValueSafe(seat.InsuranceBet);
                writer.WriteValueSafe(seat.InsurancePayout);

                for (int h = 0; h < 2; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    writer.WriteValueSafe(hand.Bet);
                    writer.WriteValueSafe(hand.IsStanding);
                    writer.WriteValueSafe(hand.IsDoubled);
                    writer.WriteValueSafe(hand.IsSurrendered);
                    writer.WriteValueSafe((byte)hand.Outcome);
                    writer.WriteValueSafe(hand.Payout);
                    writer.WriteValueSafe((byte)hand.Cards.Count);
                    for (int c = 0; c < hand.Cards.Count; c++)
                        writer.WriteValueSafe(hand.Cards[c].ToByte());
                }
            }

            if (singleTarget.HasValue)
            {
                if (singleTarget.Value != _network.LocalClientId)
                    _network.CustomMessagingManager.SendNamedMessage(BlackjackStateMsg, singleTarget.Value, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
            else
            {
                _network.CustomMessagingManager.SendNamedMessageToAll(BlackjackStateMsg, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private void OnClientReceiveBlackjackState(ulong sender, FastBufferReader reader)
        {
            if (IsServer || sender != NetworkManager.ServerClientId)
                return;
            reader.ReadValueSafe(out int tableId);
            if (tableId < 0 || tableId >= _tables.Count)
                return;

            CasinoBlackjackTable table = _tables[tableId];
            BlackjackPhase prevPhase = table.Phase;

            reader.ReadValueSafe(out bool playChipSound);
            reader.ReadValueSafe(out byte phaseByte);
            reader.ReadValueSafe(out int shoeRem);
            reader.ReadValueSafe(out int activeSeat);
            reader.ReadValueSafe(out int activeHand);
            reader.ReadValueSafe(out bool holeRevealed);
            reader.ReadValueSafe(out int roundNum);
            reader.ReadValueSafe(out string banner);

            table.Phase = (BlackjackPhase)phaseByte;
            table.ShoeRemaining = shoeRem;
            table.ActiveSeatIndex = activeSeat;
            table.ActiveHandIndex = activeHand;
            table.DealerHoleRevealed = holeRevealed;
            table.RoundNumber = roundNum;
            table.StatusBanner = banner;

            table.DealerCards.Clear();
            reader.ReadValueSafe(out byte dealerCount);
            for (int i = 0; i < dealerCount; i++)
            {
                reader.ReadValueSafe(out byte code);
                table.DealerCards.Add(PlayingCard.FromByte(code));
            }

            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState seat = table.Seats[s];
                reader.ReadValueSafe(out seat.OccupantClientId);
                reader.ReadValueSafe(out seat.OccupantName);
                reader.ReadValueSafe(out seat.StagedBet);
                reader.ReadValueSafe(out seat.LastBet);
                reader.ReadValueSafe(out seat.HasSplit);
                reader.ReadValueSafe(out seat.InsuranceDecided);
                reader.ReadValueSafe(out seat.InsuranceBet);
                reader.ReadValueSafe(out seat.InsurancePayout);

                for (int h = 0; h < 2; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    hand.Cards.Clear();
                    reader.ReadValueSafe(out hand.Bet);
                    reader.ReadValueSafe(out hand.IsStanding);
                    reader.ReadValueSafe(out hand.IsDoubled);
                    reader.ReadValueSafe(out hand.IsSurrendered);
                    reader.ReadValueSafe(out byte outcomeByte);
                    hand.Outcome = (BlackjackHandOutcome)outcomeByte;
                    reader.ReadValueSafe(out hand.Payout);
                    reader.ReadValueSafe(out byte cardCount);
                    for (int c = 0; c < cardCount; c++)
                    {
                        reader.ReadValueSafe(out byte code);
                        hand.Cards.Add(PlayingCard.FromByte(code));
                    }
                }
            }

            table.NotifyStateChanged(playChipSound);
            if (prevPhase != BlackjackPhase.Settled && table.Phase == BlackjackPhase.Settled)
                PlayLocalBlackjackOutcomeSfx(table);
        }

        private void PlayLocalBlackjackOutcomeSfx(CasinoBlackjackTable table)
        {
            if (table == null || !table.TryConsumeRoundCelebration())
                return;

            BlackjackHandOutcome bestTable = BlackjackHandOutcome.None;
            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState st = table.Seats[s];
                bestTable = BestOutcome(bestTable, st.Hands[0].Outcome);
                if (st.HasSplit)
                    bestTable = BestOutcome(bestTable, st.Hands[1].Outcome);
            }

            int seatIdx = table.FindSeatOf(LocalClientId);
            BlackjackHandOutcome bestLocal = BlackjackHandOutcome.None;
            int localPayout = 0;
            int localBet = 0;
            bool localDoubled = false;
            if (seatIdx >= 0)
            {
                BlackjackSeatState seat = table.Seats[seatIdx];
                localPayout += seat.InsurancePayout;
                for (int h = 0; h < seat.ActiveHandCount; h++)
                {
                    BlackjackHandState hand = seat.Hands[h];
                    bestLocal = BestOutcome(bestLocal, hand.Outcome);
                    localPayout += hand.Payout;
                    localBet += hand.Bet;
                    if (hand.IsDoubled)
                        localDoubled = true;
                }
            }

            BlackjackHandOutcome sfxOutcome = bestLocal != BlackjackHandOutcome.None ? bestLocal : bestTable;
            if (sfxOutcome != BlackjackHandOutcome.None)
                table.PlayOutcomeSfx(sfxOutcome);

            // 테이블 위 3D 골드 코인·불꽃 분수는 로비의 모든 관전자에게 보인다!
            if (bestTable != BlackjackHandOutcome.None)
                table.TriggerTableCelebration(bestTable);

            // 착석한 로컬 플레이어에게 극한 포스트프로세싱·화면 뒤집기·컷인 폭주 발동!
            if (ActiveBlackjack == table && Juice != null && bestLocal != BlackjackHandOutcome.None)
            {
                bool dealerBust = BlackjackRules.EvaluateHand(table.DealerCards).IsBust;
                int net = localPayout - localBet;
                switch (bestLocal)
                {
                    case BlackjackHandOutcome.Blackjack:
                        Sound?.Play2D(CasinoSfx.ImpactBass, 0.96f, 0.95f);
                        Sound?.Play2D(CasinoSfx.JackpotSiren, 0.72f, 1.05f);
                        Sound?.Play2D(CasinoSfx.CashBurst, 0.88f, 1.0f);
                        Juice.TriggerWinCelebration(
                            CasinoWinIntensity.Jackpot,
                            "★ BLACKJACK 3:2!! ★",
                            "내추럴 블랙잭 · 1.5배 대박!!",
                            localPayout);
                        break;

                    case BlackjackHandOutcome.Win:
                    {
                        bool isBig = localDoubled || localPayout >= 40 || net >= 25;
                        Sound?.Play2D(CasinoSfx.ImpactBass, isBig ? 0.92f : 0.80f, 1.0f);
                        Sound?.Play2D(CasinoSfx.CashBurst, isBig ? 0.86f : 0.72f, 1.02f);
                        if (isBig)
                            Sound?.Play2D(CasinoSfx.JackpotSiren, 0.56f, 1.08f);

                        string head = localDoubled ? "★ DOUBLE DOWN WIN!! ★"
                            : dealerBust ? (isBig ? "★ DEALER BUST! BIG WIN!! ★" : "DEALER BUST! WIN!!")
                            : isBig ? "★ BIG WIN!! ★" : "YOU WIN!!";
                        string sub = localDoubled ? "더블다운 대승 · 화면 반전!!"
                            : dealerBust ? "딜러 버스트 · 전액 배당 획득!"
                            : "테이블 승리!";
                        Juice.TriggerWinCelebration(
                            isBig ? CasinoWinIntensity.Big : CasinoWinIntensity.Medium,
                            head,
                            sub,
                            localPayout);
                        break;
                    }

                    case BlackjackHandOutcome.Push:
                        Juice.TriggerImpact(0.28f, -2.5f, 3.5f, 0.9f, 0.16f);
                        break;

                    case BlackjackHandOutcome.Bust:
                        Sound?.Play2D(CasinoSfx.ImpactBass, 0.82f, 0.76f);
                        Juice.TriggerLossSlam("BUST!!", "21 초과 · 베팅 몰수");
                        break;

                    case BlackjackHandOutcome.Lose:
                        Sound?.Play2D(CasinoSfx.ImpactBass, 0.76f, 0.80f);
                        Juice.TriggerLossSlam("DEALER WIN", "딜러 승리 · 다음 판에 설욕!");
                        break;
                }
            }
        }

        private static BlackjackHandOutcome BestOutcome(BlackjackHandOutcome a, BlackjackHandOutcome b)
        {
            static int Rank(BlackjackHandOutcome o) => o switch
            {
                BlackjackHandOutcome.Blackjack => 6,
                BlackjackHandOutcome.Win => 5,
                BlackjackHandOutcome.Push => 4,
                BlackjackHandOutcome.Surrender => 3,
                BlackjackHandOutcome.Lose => 2,
                BlackjackHandOutcome.Bust => 1,
                _ => 0,
            };
            return Rank(a) >= Rank(b) ? a : b;
        }

        private void SendNotice(ulong clientId, string message)
        {
            if (clientId == LocalClientId)
            {
                HandleNoticeLocal(message);
                return;
            }
            if (_network == null || _network.CustomMessagingManager == null)
                return;

            using var writer = new FastBufferWriter(128, Allocator.Temp);
            writer.WriteValueSafe(message ?? string.Empty);
            _network.CustomMessagingManager.SendNamedMessage(NoticeMsg, clientId, writer, NetworkDelivery.ReliableSequenced);
        }

        private void OnClientReceiveNotice(ulong sender, FastBufferReader reader)
        {
            if (IsServer || sender != NetworkManager.ServerClientId)
                return;
            reader.ReadValueSafe(out string msg);
            HandleNoticeLocal(msg);
        }

        private void HandleNoticeLocal(string msg)
        {
            if (string.IsNullOrEmpty(msg))
                return;
            if (string.Equals(msg, ForceEjectNotice, StringComparison.Ordinal))
            {
                ForceEjectLocalForKnockback(notifyServer: false);
                return;
            }
            if (msg.StartsWith("__OPEN_SLOT__:", StringComparison.Ordinal)
                && int.TryParse(msg.Substring("__OPEN_SLOT__:".Length), out int slotId)
                && slotId >= 0 && slotId < _slots.Count)
            {
                EnterLocalSlot(_slots[slotId]);
                return;
            }
            if (msg.StartsWith("__OPEN_BJ__:", StringComparison.Ordinal)
                && int.TryParse(msg.Substring("__OPEN_BJ__:".Length), out int bjId)
                && bjId >= 0 && bjId < _tables.Count)
            {
                EnterLocalBlackjack(_tables[bjId]);
                return;
            }
            if (msg.StartsWith("__OPEN_RL__:", StringComparison.Ordinal)
                && int.TryParse(msg.Substring("__OPEN_RL__:".Length), out int rlId)
                && rlId >= 0 && rlId < _roulettes.Count)
            {
                EnterLocalRoulette(_roulettes[rlId]);
                return;
            }
            if (string.Equals(msg, "__OPEN_RACE__", StringComparison.Ordinal) && _race != null)
            {
                EnterLocalHorseRace(_race);
                return;
            }
            LocalNoticeReceived?.Invoke(msg);
        }

        // ───────────────────────── 3D 인월드 착석 · 시점 전환 · 직접 클릭 ─────────────────────────

        private void EnterLocalSlot(CasinoSlotMachine slot)
        {
            ActiveSlot = slot;
            _selectedSlotBetIndex = 0;
            _slotAutoSpin = false;
            _wasActiveSlotSpinning = slot.IsSpinning;
            _trackedActiveSlotSeq = slot.SpinSequence;
            _lastSlotWin = 0;
            HoverHint = string.Empty;

            BeginInWorldSeat(slot.GetPlayerBodyPose());
            LocalSlotOpened?.Invoke(slot);
        }

        private void EnterLocalBlackjack(CasinoBlackjackTable table)
        {
            ActiveBlackjack = table;
            HoverHint = string.Empty;
            int seatIdx = Math.Max(0, table.FindSeatOf(LocalClientId));
            table.SetLocalSeatedIndex(seatIdx);

            BeginInWorldSeat(table.GetSeatBodyPose(seatIdx));
            LocalBlackjackOpened?.Invoke(table);
        }

        private void BeginInWorldSeat(Pose bodyPose)
        {
            NetworkObject localObj = _network != null && _network.IsListening && _network.LocalClient != null
                ? _network.LocalClient.PlayerObject
                : null;
            if (localObj == null)
                return;

            PlayerMotor motor = localObj.GetComponent<PlayerMotor>();
            PlayerLook look = localObj.GetComponent<PlayerLook>();
            Camera cam = look != null ? look.PlayerCamera : null;

            if (!_isSeated)
            {
                _seatedMotor = motor;
                _seatedLook = look;
                _seatedCamera = cam;
                _savedBodyPos = localObj.transform.position;
                _savedBodyRot = localObj.transform.rotation;
                _savedPitch = look != null ? look.Pitch : 0f;
                if (cam != null)
                {
                    _savedCamLocalPos = cam.transform.localPosition;
                    _savedCamLocalRot = cam.transform.localRotation;
                    _savedCamFov = cam.fieldOfView > 1f ? cam.fieldOfView : 60f;
                    _camFromPos = cam.transform.position;
                    _camFromRot = cam.transform.rotation;
                }
            }
            else if (_seatedCamera != null)
            {
                _camFromPos = _seatedCamera.transform.position;
                _camFromRot = _seatedCamera.transform.rotation;
            }

            _isSeated = true;
            _camBlend = 0f;
            _freeLookYaw = 0f;
            _freeLookPitch = 0f;
            _focusInit = false;
            Juice?.ResetImmediate();

            if (_seatedMotor != null)
            {
                _seatedMotor.MovementLocked = true;
                _seatedMotor.Teleport(bodyPose.position, bodyPose.rotation);
            }
            if (_seatedLook != null)
                _seatedLook.LookLocked = true;
        }

        private void ExitInWorldSeat(bool restoreBody)
        {
            _isSeated = false;
            _camBlend = 0f;
            _freeLookYaw = 0f;
            _freeLookPitch = 0f;
            Juice?.ResetImmediate();

            if (_seatedCamera != null)
            {
                _seatedCamera.transform.localPosition = _savedCamLocalPos;
                _seatedCamera.transform.localRotation = _savedCamLocalRot;
                _seatedCamera.fieldOfView = _savedCamFov;
            }
            if (_seatedLook != null)
            {
                _seatedLook.LookLocked = false;
                _seatedLook.SetPitchImmediate(_savedPitch);
            }
            if (_seatedMotor != null)
            {
                _seatedMotor.MovementLocked = false;
                if (restoreBody)
                    _seatedMotor.Teleport(_savedBodyPos, _savedBodyRot);
            }

            _seatedMotor = null;
            _seatedLook = null;
            _seatedCamera = null;
        }

        private void HandleServerBeforePlayerKnockback(
            ulong targetClientId,
            ref Vector3 direction,
            ref bool ejectedFromSeat)
        {
            if (!IsServer)
                return;

            bool ejected = false;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].OccupantClientId != targetClientId)
                    continue;

                direction = PlayerShoveRules.DeflectFromFrontBlocker(direction, _slots[i].transform.forward);
                ServerHandleSlotVacate(targetClientId, i);
                ejected = true;
            }

            for (int i = 0; i < _tables.Count; i++)
            {
                if (_tables[i].FindSeatOf(targetClientId) < 0)
                    continue;

                ServerHandleBjLeave(targetClientId, i);
                ejected = true;
            }

            if (ServerEjectFromRoulette(targetClientId))
                ejected = true;

            if (_race != null && _race.FindStationOf(targetClientId) >= 0)
            {
                // 스툴 앞은 경마 캐비닛이 막고 있으니 통로 쪽으로 튕겨 나오게 보정한다.
                direction = PlayerShoveRules.DeflectFromFrontBlocker(direction, _race.transform.forward);
                ServerEjectFromRace(targetClientId);
                ejected = true;
            }

            if (!ejected)
                return;

            ejectedFromSeat = true;
            SendNotice(targetClientId, ForceEjectNotice);
        }

        private void HandleLocalKnockbackIncoming(PlayerMotor motor)
        {
            if (!_isSeated || motor == null || _seatedMotor != motor)
                return;
            ForceEjectLocalForKnockback(notifyServer: true);
        }

        private void ForceEjectLocalForKnockback(bool notifyServer)
        {
            if (!_isSeated && !HasAnyLocalGame)
                return;

            float floorY = _savedBodyPos.y;
            float clearanceY = SlotEjectClearanceY;
            if (ActiveBlackjack != null)
            {
                floorY = ActiveBlackjack.transform.position.y;
                clearanceY = BlackjackEjectClearanceY;
            }
            else if (ActiveRoulette != null)
            {
                floorY = ActiveRoulette.transform.position.y;
                clearanceY = RouletteEjectClearanceY;
            }
            else if (ActiveHorseRace != null)
            {
                floorY = ActiveHorseRace.transform.position.y;
                clearanceY = RaceEjectClearanceY;
            }
            else if (ActiveSlot != null)
            {
                floorY = ActiveSlot.transform.position.y;
                clearanceY = SlotEjectClearanceY;
            }

            _slotAutoSpin = false;
            HoverHint = string.Empty;
            if (ActiveSlot != null)
            {
                ActiveSlot.SetInteractiveFeedback(Slot3DControlKind.None, -1, 0, false);
                int id = ActiveSlot.MachineId;
                ActiveSlot = null;
                if (notifyServer)
                    SendRequest(RequestOp.SlotVacate, id, 0, 0);
            }
            if (ActiveBlackjack != null)
            {
                ActiveBlackjack.SetHoveredChip(-1);
                ActiveBlackjack.SetLocalSeatedIndex(-1);
                int id = ActiveBlackjack.TableId;
                ActiveBlackjack = null;
                if (notifyServer)
                    SendRequest(RequestOp.BjLeave, id, 0, 0);
            }
            if (ActiveRoulette != null)
            {
                CasinoRouletteTable rl = ActiveRoulette;
                ActiveRoulette = null;
                rl.SetHoveredSpot(-1, 0);
                rl.SetLocalSeatedIndex(-1);
                if (notifyServer)
                    SendRequest(RequestOp.RlLeave, rl.TableId, 0, 0);
            }
            if (ActiveHorseRace != null)
            {
                CasinoHorseRaceTrack track = ActiveHorseRace;
                ActiveHorseRace = null;
                track.SetSelectionHighlight(-1, -1);
                track.SetLocalStationIndex(-1);
                if (notifyServer)
                    SendRequest(RequestOp.RaceLeave, 0, 0, 0);
            }

            if (_isSeated)
                ExitInWorldSeatForKnockback(floorY, clearanceY);

            LocalCasinoClosed?.Invoke();
        }

        private void ExitInWorldSeatForKnockback(float floorY, float clearanceY)
        {
            PlayerMotor motor = _seatedMotor;
            ExitInWorldSeat(restoreBody: false);
            if (motor == null)
                return;

            Vector3 cur = motor.transform.position;
            float targetY = Mathf.Max(cur.y, floorY + clearanceY);
            Vector3 ceilingOrigin = new(cur.x, floorY + PlayerCapsuleHeight, cur.z);
            if (Physics.Raycast(ceilingOrigin, Vector3.up, out RaycastHit ceilHit, 1.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                targetY = Mathf.Min(targetY, Mathf.Max(cur.y, ceilHit.point.y - PlayerCapsuleHeight - 0.05f));
            }

            motor.Teleport(new Vector3(cur.x, targetY, cur.z), motor.transform.rotation);
        }

        private void TickLocalSlotAutoSpin()
        {
            if (ActiveSlot == null)
                return;

            if (ActiveSlot.SpinSequence != _trackedActiveSlotSeq)
            {
                _trackedActiveSlotSeq = ActiveSlot.SpinSequence;
                _sessionSlotSpins++;
            }

            if (_wasActiveSlotSpinning && !ActiveSlot.IsSpinning)
            {
                SlotSpinOutcome o = ActiveSlot.LastOutcome;
                if (o.Payout > 0)
                {
                    _lastSlotWin = o.Payout;
                    if (o.WinTier == SlotWinTier.Jackpot && _slotAutoSpin)
                        _slotAutoSpin = false;
                    _slotAutoNextAt = Time.unscaledTime + 0.85f;
                }
                else
                {
                    _slotAutoNextAt = Time.unscaledTime + 0.55f;
                }
            }
            _wasActiveSlotSpinning = ActiveSlot.IsSpinning;

            if (_slotAutoSpin && IsMachineReadyForSpin(ActiveSlot) && !ActiveSlot.IsCelebrating
                && Time.unscaledTime >= _slotAutoNextAt)
            {
                if (SharedBalance >= SelectedSlotBet)
                {
                    TriggerSelectedSlotSpin();
                }
                else
                {
                    _slotAutoSpin = false;
                    LocalNoticeReceived?.Invoke("공동 자금이 부족하여 AUTO 스핀이 중지되었습니다.");
                }
            }
        }

        private void TickSeatedCameraAnd3DControls()
        {
            if (_seatedCamera == null)
                return;

            Pose targetPose;
            float gameFov = 0f;
            if (ActiveSlot != null)
                targetPose = ActiveSlot.GetCameraFocusPose();
            else if (ActiveBlackjack != null)
                targetPose = ActiveBlackjack.GetSeatCameraPose(Math.Max(0, ActiveBlackjack.FindSeatOf(LocalClientId)));
            else if (ActiveRoulette != null)
                targetPose = ActiveRoulette.GetSeatCameraPose(Math.Max(0, ActiveRoulette.FindSeatOf(LocalClientId)));
            else if (ActiveHorseRace != null)
            {
                targetPose = ActiveHorseRace.GetStationCameraPose(Math.Max(0, ActiveHorseRace.FindStationOf(LocalClientId)));
                gameFov = ActiveHorseRace.CameraFovOffset;
            }
            else
                return;

            float dt = Time.unscaledDeltaTime;

            // 같은 게임 안에서 시점이 바뀌면(룰렛 휠 근접·경마 중계) 부드럽게 따라간다.
            if (!_focusInit)
            {
                _focusInit = true;
                _focusPos = targetPose.position;
                _focusRot = targetPose.rotation;
            }
            else
            {
                float follow = 1f - Mathf.Exp(-dt * 3.4f);
                _focusPos = Vector3.Lerp(_focusPos, targetPose.position, follow);
                _focusRot = Quaternion.Slerp(_focusRot, targetPose.rotation, follow);
            }
            targetPose = new Pose(_focusPos, _focusRot);
            _camBlend = Mathf.Min(1f, _camBlend + dt * 3.1f);
            float eased = 1f - Mathf.Pow(1f - _camBlend, 3f);

            // 우클릭 드래그로 주변 동료·카지노 홀 자유롭게 둘러보기, 놓으면 자연 복귀.
            Mouse mouse = Mouse.current;
            bool freeLooking = mouse != null && mouse.rightButton.isPressed && Cursor.lockState == CursorLockMode.None;
            if (freeLooking)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _freeLookYaw = Mathf.Clamp(_freeLookYaw + delta.x * 0.22f, -68f, 68f);
                _freeLookPitch = Mathf.Clamp(_freeLookPitch - delta.y * 0.18f, -22f, 36f);
            }
            else
            {
                _freeLookYaw = Mathf.Lerp(_freeLookYaw, 0f, 1f - Mathf.Exp(-8f * dt));
                _freeLookPitch = Mathf.Lerp(_freeLookPitch, 0f, 1f - Mathf.Exp(-8f * dt));
            }

            // 마우스 위치에 따른 미세 입체 시차(±2.2°).
            float parallaxYaw = 0f;
            float parallaxPitch = 0f;
            if (!freeLooking && mouse != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 mp = mouse.position.ReadValue();
                float nx = Mathf.Clamp((mp.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((mp.y / Screen.height) * 2f - 1f, -1f, 1f);
                parallaxYaw = nx * 2.2f;
                parallaxPitch = -ny * 1.4f;
            }

            Quaternion lookOffset = Quaternion.Euler(_freeLookPitch + parallaxPitch, _freeLookYaw + parallaxYaw, 0f);
            Vector3 desiredPos = Vector3.Lerp(_camFromPos, targetPose.position, eased);
            Quaternion desiredRot = Quaternion.Slerp(_camFromRot, targetPose.rotation * lookOffset, eased);
            if (Juice != null)
            {
                desiredPos += desiredRot * Juice.CameraPosOffset;
                desiredRot *= Juice.CameraRotOffset;
                _seatedCamera.fieldOfView = Mathf.Clamp(_savedCamFov + Juice.FovOffset + gameFov, 30f, 95f);
            }
            else
            {
                _seatedCamera.fieldOfView = Mathf.Clamp(_savedCamFov + gameFov, 30f, 95f);
            }
            _seatedCamera.transform.SetPositionAndRotation(desiredPos, desiredRot);

            // 3D 직접 클릭 레이캐스트(HUD 버튼 위에 커서가 있을 때는 건너뛴다).
            HoverHint = string.Empty;
            bool rightTapped = false;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    _rightPressTime = Time.unscaledTime;
                    _rightPressPos = mouse.position.ReadValue();
                }
                else if (mouse.rightButton.wasReleasedThisFrame)
                {
                    rightTapped = Time.unscaledTime - _rightPressTime < 0.28f
                        && (mouse.position.ReadValue() - _rightPressPos).sqrMagnitude < 64f;
                }
            }
            if (mouse == null || freeLooking || IsPointerOverHud || Cursor.lockState != CursorLockMode.None)
            {
                if (ActiveSlot != null)
                    ActiveSlot.SetInteractiveFeedback(Slot3DControlKind.None, -1, _selectedSlotBetIndex, _slotAutoSpin);
                if (ActiveBlackjack != null)
                    ActiveBlackjack.SetHoveredChip(-1);
                if (ActiveRoulette != null)
                    ActiveRoulette.SetHoveredSpot(-1, 0);
                return;
            }

            Ray ray = _seatedCamera.ScreenPointToRay(mouse.position.ReadValue());
            bool clicked = mouse.leftButton.wasPressedThisFrame;

            if (ActiveRoulette != null)
            {
                TickRoulette3DControls(ray, clicked, rightTapped, mouse.scroll.ReadValue().y);
                return;
            }
            if (ActiveHorseRace != null)
            {
                TickHorseRace3DControls(ray, clicked);
                return;
            }

            if (ActiveSlot != null)
            {
                ActiveSlot.TryRaycastControl(ray, out Slot3DControlKind kind, out int idx, out string hint);
                ActiveSlot.SetInteractiveFeedback(kind, idx, _selectedSlotBetIndex, _slotAutoSpin);
                HoverHint = hint;

                if (clicked && kind != Slot3DControlKind.None)
                {
                    switch (kind)
                    {
                        case Slot3DControlKind.Lever:
                        case Slot3DControlKind.SpinButton:
                            if (IsMachineReadyForSpin(ActiveSlot))
                                TriggerSelectedSlotSpin();
                            break;
                        case Slot3DControlKind.BetButton:
                            if (IsMachineReadyForSpin(ActiveSlot))
                                SetSelectedSlotBetIndex(idx);
                            break;
                        case Slot3DControlKind.AutoButton:
                            ToggleSlotAutoSpin();
                            break;
                    }
                }
            }
            else if (ActiveBlackjack != null)
            {
                bool hitChip = ActiveBlackjack.TryRaycastBettingChip(ray, out int denom, out string hint);
                ActiveBlackjack.SetHoveredChip(hitChip ? denom : -1);
                HoverHint = hint;

                if (clicked && hitChip && denom > 0)
                    AdjustLocalBlackjackBet(denom);
            }
        }
    }
}
