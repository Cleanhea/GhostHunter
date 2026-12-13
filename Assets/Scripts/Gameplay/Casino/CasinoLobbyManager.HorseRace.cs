using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 경마 서버 권위 처리 — 출전표·고정 배당 공개 → 첫 마권 판매 시 카운트다운 → 마감·게이트 입장 →
    /// 서버가 착순·결승 시각·시드를 확정해 전원에게 보내고 모두 같은 레이스를 재생 → 2착 통과(사진 판독 시 지연) 시 정산.
    /// 상태는 명명 메시지 <c>gh_casino_race</c> 로 브로드캐스트한다.
    /// </summary>
    public sealed partial class CasinoLobbyManager
    {
        private const string RaceStateMsg = "gh_casino_race";
        private const float RaceEjectClearanceY = 0.80f;
        private const float PhotoFinishGapSeconds = 0.08f;

        private CasinoHorseRaceTrack _race;
        private float _raceSettleAt;
        private HorseRacePhase _lastLocalRacePhase = HorseRacePhase.Open;

        public CasinoHorseRaceTrack HorseRace => _race;

        /// <summary>로컬 플레이어가 앉은 경마 베팅석의 트랙(없으면 null).</summary>
        public CasinoHorseRaceTrack ActiveHorseRace { get; private set; }

        public event Action<CasinoHorseRaceTrack> LocalHorseRaceOpened;

        // ── 로컬 마권 작성 상태(HUD) ──
        public HorseBetType SelectedRaceBetType { get; private set; } = HorseBetType.Win;
        public int SelectedRaceFirst { get; private set; } = -1;
        public int SelectedRaceSecond { get; private set; } = -1;
        public int StagedRaceAmount { get; private set; } = 10;

        public void RequestOpenHorseRace(CasinoHorseRaceTrack track)
        {
            if (track == null || !IsSessionAvailable)
                return;
            if (ActiveHorseRace == track)
                return;
            if (HasAnyLocalGame)
                CloseLocalSession();
            SendRequest(RequestOp.RaceSit, 0, 0, 0);
        }

        public void SetRaceBetType(HorseBetType type)
        {
            SelectedRaceBetType = type;
            if (type != HorseBetType.Exacta)
                SelectedRaceSecond = -1;
            PushRaceSelectionHighlight();
        }

        public void ClearRaceSelection()
        {
            SelectedRaceFirst = -1;
            SelectedRaceSecond = -1;
            PushRaceSelectionHighlight();
        }

        public void CycleRaceBetType()
            => SetRaceBetType((HorseBetType)(((int)SelectedRaceBetType + 1) % 3));

        /// <summary>말 선택 — 쌍승은 1착 → 2착 순서로 고르고, 같은 말을 다시 누르면 해제한다.</summary>
        public void SelectRaceHorse(int gate)
        {
            if (gate < 0 || gate >= HorseRaceRules.RunnerCount)
                return;
            if (SelectedRaceBetType != HorseBetType.Exacta)
            {
                SelectedRaceFirst = SelectedRaceFirst == gate ? -1 : gate;
            }
            else if (SelectedRaceFirst == gate)
            {
                SelectedRaceFirst = SelectedRaceSecond;
                SelectedRaceSecond = -1;
            }
            else if (SelectedRaceSecond == gate)
            {
                SelectedRaceSecond = -1;
            }
            else if (SelectedRaceFirst < 0)
            {
                SelectedRaceFirst = gate;
            }
            else
            {
                SelectedRaceSecond = gate;
            }
            PushRaceSelectionHighlight();
        }

        public void AdjustStagedRaceAmount(int delta)
        {
            int max = _settings != null ? _settings.RaceMaxBetPerTicket : 200;
            int min = _settings != null ? _settings.RaceMinBet : 1;
            StagedRaceAmount = Mathf.Clamp(StagedRaceAmount + delta, min, Mathf.Max(min, Math.Min(max, Math.Max(min, SharedBalance))));
        }

        public void SetStagedRaceAmount(int amount)
        {
            int max = _settings != null ? _settings.RaceMaxBetPerTicket : 200;
            int min = _settings != null ? _settings.RaceMinBet : 1;
            StagedRaceAmount = Mathf.Clamp(amount, min, Mathf.Max(min, max));
        }

        public bool IsRaceSelectionComplete
            => SelectedRaceFirst >= 0 && (SelectedRaceBetType != HorseBetType.Exacta || SelectedRaceSecond >= 0);

        /// <summary>지금 고른 마권의 확정 배당(10배수). 선택이 덜 됐으면 0.</summary>
        public int PreviewRaceOdds10()
        {
            if (_race == null || !IsRaceSelectionComplete)
                return 0;
            return HorseRaceRules.OddsFor(_race.Runners, SelectedRaceBetType, SelectedRaceFirst, Math.Max(0, SelectedRaceSecond), RaceMargin);
        }

        public void RequestPlaceRaceBet()
        {
            if (ActiveHorseRace == null || !IsRaceSelectionComplete)
                return;
            int packed = HorseRaceRules.PackSelection(SelectedRaceBetType, SelectedRaceFirst, Math.Max(0, SelectedRaceSecond));
            SendRequest(RequestOp.RaceBet, 0, packed, StagedRaceAmount);
        }

        public void RequestCancelRaceTicket(int index)
        {
            if (ActiveHorseRace != null)
                SendRequest(RequestOp.RaceCancel, 0, index, 0);
        }

        public void RequestCancelAllRaceTickets()
        {
            if (ActiveHorseRace != null)
                SendRequest(RequestOp.RaceCancelAll, 0, 0, 0);
        }

        public void RequestRaceReady()
        {
            if (ActiveHorseRace != null)
                SendRequest(RequestOp.RaceReady, 0, 0, 0);
        }

        private float RaceMargin => _settings != null ? _settings.RaceHouseMargin : 0.05f;

        private void PushRaceSelectionHighlight()
        {
            if (ActiveHorseRace != null)
                ActiveHorseRace.SetSelectionHighlight(SelectedRaceFirst, SelectedRaceBetType == HorseBetType.Exacta ? SelectedRaceSecond : -1);
        }

        // ───────────────────────── 검색 ─────────────────────────

        private void DiscoverHorseRace()
        {
            _race = null;
            CasinoHorseRaceTrack[] found = FindObjectsByType<CasinoHorseRaceTrack>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i].gameObject.scene != gameObject.scene)
                    continue;
                _race = found[i];
                break;
            }
            if (_race == null)
                return;
            _race.AttachManager(this, Art, Sound);
            // 서버·클라이언트 모두 같은 초기 출전표를 보이다가 서버 동기화로 덮어쓴다.
            HorseRaceRules.BuildCard(_race.Runners, _serverRng, RaceMargin);
        }

        // ───────────────────────── 서버 처리 ─────────────────────────

        private void ServerHandleRaceRequest(ulong sender, RequestOp op, int arg0, int arg1)
        {
            if (_race == null)
                return;
            CasinoHorseRaceTrack track = _race;
            switch (op)
            {
                case RequestOp.RaceSit:
                    ServerHandleRaceSit(sender);
                    return;
                case RequestOp.RaceLeave:
                    ServerHandleRaceLeave(sender);
                    return;
            }

            int st = track.FindStationOf(sender);
            if (st < 0)
                return;
            HorseRaceStation station = track.Stations[st];

            switch (op)
            {
                case RequestOp.RaceBet:
                    ServerRaceBet(sender, track, station, arg0, arg1);
                    break;
                case RequestOp.RaceCancel:
                    if (!track.IsBettingOpen || arg0 < 0 || arg0 >= station.Tickets.Count)
                        return;
                    _shop.ServerTryAdjustBalance(station.Tickets[arg0].Amount);
                    station.Tickets.RemoveAt(arg0);
                    AfterRaceTicketsChanged();
                    BroadcastRaceState(chipSound: true);
                    break;
                case RequestOp.RaceCancelAll:
                    if (!track.IsBettingOpen || station.Tickets.Count == 0)
                        return;
                    RefundStation(station);
                    AfterRaceTicketsChanged();
                    BroadcastRaceState(chipSound: true);
                    break;
                case RequestOp.RaceReady:
                    if (!track.IsBettingOpen)
                        return;
                    if (station.Tickets.Count == 0)
                    {
                        SendNotice(sender, "마권을 먼저 구매해 주세요.");
                        return;
                    }
                    station.Ready = true;
                    AfterRaceTicketsChanged();
                    BroadcastRaceState(chipSound: false);
                    break;
            }
        }

        private void ServerHandleRaceSit(ulong sender)
        {
            CasinoHorseRaceTrack track = _race;
            if (!IsWithinRange(sender, track.transform.position + track.transform.forward * 1.0f))
            {
                SendNotice(sender, "경마 기계 가까이에서 이용해 주세요.");
                return;
            }
            int st = track.FindStationOf(sender);
            if (st < 0)
            {
                for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
                {
                    HorseRaceStation s = track.Stations[i];
                    if (!s.IsOccupied && s.Tickets.Count == 0)
                    {
                        st = i;
                        break;
                    }
                }
                if (st < 0)
                {
                    SendNotice(sender, "경마 베팅석이 모두 찼습니다.");
                    return;
                }
                HorseRaceStation station = track.Stations[st];
                station.OccupantClientId = sender;
                station.OccupantName = DisplayNameOf(sender);
                station.Ready = false;
                station.LastReturn = 0;
                station.LastWagered = 0;
            }
            BroadcastRaceState(chipSound: false);
            if (sender == LocalClientId)
                EnterLocalHorseRace(track);
            else
                SendNotice(sender, "__OPEN_RACE__");
        }

        private void ServerHandleRaceLeave(ulong sender)
        {
            CasinoHorseRaceTrack track = _race;
            if (track == null)
                return;
            int st = track.FindStationOf(sender);
            if (st < 0)
                return;
            HorseRaceStation station = track.Stations[st];
            if (track.IsBettingOpen)
                RefundStation(station);
            station.OccupantClientId = HorseRaceStation.EmptyOccupant;
            station.OccupantName = string.Empty;
            station.Ready = false;
            AfterRaceTicketsChanged();
            BroadcastRaceState(chipSound: false);
        }

        private void ServerRaceBet(ulong sender, CasinoHorseRaceTrack track, HorseRaceStation station, int packed, int amount)
        {
            if (!track.IsBettingOpen)
            {
                SendNotice(sender, "마권 판매가 마감됐습니다.");
                return;
            }
            HorseRaceRules.UnpackSelection(packed, out HorseBetType type, out int a, out int b);
            if (!HorseRaceRules.IsValidBet(type, a, b))
                return;
            if (amount < _settings.RaceMinBet || amount > _settings.RaceMaxBetPerTicket)
            {
                SendNotice(sender, $"마권 1장은 ${_settings.RaceMinBet}~${_settings.RaceMaxBetPerTicket} 입니다.");
                return;
            }
            if (station.Tickets.Count >= _settings.RaceMaxTicketsPerStation)
            {
                SendNotice(sender, $"한 경주에 최대 {_settings.RaceMaxTicketsPerStation}장까지 살 수 있습니다.");
                return;
            }
            if (station.TotalBet + amount > _settings.RaceMaxTotalPerStation)
            {
                SendNotice(sender, $"한 경주 최대 베팅은 ${_settings.RaceMaxTotalPerStation:N0} 입니다.");
                return;
            }
            if (!_shop.ServerTryAdjustBalance(-amount))
            {
                SendNotice(sender, $"공동 자금이 부족합니다 (필요 ${amount} · 잔액 ${_shop.Balance}).");
                return;
            }

            station.Tickets.Add(new HorseRaceTicket
            {
                Type = type,
                A = a,
                B = type == HorseBetType.Exacta ? b : 0,
                Amount = amount,
                Odds10 = HorseRaceRules.OddsFor(track.Runners, type, a, b, RaceMargin),
                Return = 0,
            });
            station.Ready = false;

            if (track.Phase == HorseRacePhase.Open)
            {
                track.Phase = HorseRacePhase.Countdown;
                track.PhaseEndsAt = Time.time + _settings.RaceBettingSeconds;
            }
            AfterRaceTicketsChanged();
            BroadcastRaceState(chipSound: true);
        }

        private void RefundStation(HorseRaceStation station)
        {
            int refund = station.TotalBet;
            station.Tickets.Clear();
            station.Ready = false;
            if (refund > 0)
                _shop.ServerTryAdjustBalance(refund);
        }

        private void AfterRaceTicketsChanged()
        {
            CasinoHorseRaceTrack track = _race;
            if (track == null || track.Phase != HorseRacePhase.Countdown)
                return;
            bool anyTickets = false;
            bool allReady = true;
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                HorseRaceStation s = track.Stations[i];
                if (s.Tickets.Count == 0)
                    continue;
                anyTickets = true;
                if (s.IsOccupied && !s.Ready)
                    allReady = false;
            }
            if (!anyTickets)
            {
                track.Phase = HorseRacePhase.Open;
                track.PhaseEndsAt = 0f;
                return;
            }
            if (allReady)
                track.PhaseEndsAt = Mathf.Min(track.PhaseEndsAt, Time.time + 3f);
        }

        private void TickRaceServer(float now)
        {
            CasinoHorseRaceTrack track = _race;
            if (track == null)
                return;
            switch (track.Phase)
            {
                case HorseRacePhase.Countdown:
                    if (now >= track.PhaseEndsAt)
                        ServerStartPost(now);
                    break;
                case HorseRacePhase.Post:
                    if (now >= track.PhaseEndsAt)
                    {
                        track.Phase = HorseRacePhase.Racing;
                        track.PhaseEndsAt = 0f;
                        BroadcastRaceState(chipSound: false);
                    }
                    break;
                case HorseRacePhase.Racing:
                    if (now >= _raceSettleAt)
                        SettleRace();
                    break;
                case HorseRacePhase.Result:
                    if (now >= track.PhaseEndsAt)
                    {
                        PrepareNextRace();
                        BroadcastRaceState(chipSound: false);
                    }
                    break;
            }
        }

        private void ServerStartPost(float now)
        {
            CasinoHorseRaceTrack track = _race;
            HorseRaceRules.DrawFinishOrder(track.Runners, _serverRng, track.FinishOrder);
            var timesByPlace = new float[HorseRaceRules.RunnerCount];
            HorseRaceRules.DrawFinishTimes(_serverRng, _settings.RaceWinnerSeconds, timesByPlace);
            for (int place = 0; place < HorseRaceRules.RunnerCount; place++)
                track.FinishTimeOfGate[track.FinishOrder[place]] = timesByPlace[place];
            track.RaceSeed = (uint)_serverRng.Next(1, int.MaxValue);
            track.PhotoFinish = timesByPlace[1] - timesByPlace[0] < PhotoFinishGapSeconds;
            track.HasRaceData = true;
            track.Phase = HorseRacePhase.Post;
            track.PhaseEndsAt = now + _settings.RacePostSeconds;
            track.RaceStartedAt = track.PhaseEndsAt;
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                HorseRaceStation s = track.Stations[i];
                s.LastWagered = s.TotalBet;
                s.LastReturn = 0;
                s.Ready = false;
            }
            float second = timesByPlace[1];
            _raceSettleAt = track.RaceStartedAt + second + 0.35f + (track.PhotoFinish ? _settings.RacePhotoFinishHoldSeconds : 0f);
            BroadcastRaceState(chipSound: false);
        }

        private void SettleRace()
        {
            CasinoHorseRaceTrack track = _race;
            int total = 0;
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                HorseRaceStation s = track.Stations[i];
                int ret = 0;
                for (int t = 0; t < s.Tickets.Count; t++)
                {
                    HorseRaceTicket tk = s.Tickets[t];
                    tk.Return = HorseRaceRules.TotalReturn(tk.Type, tk.A, tk.B, tk.Amount, tk.Odds10, track.FinishOrder);
                    ret += tk.Return;
                }
                s.LastReturn = ret;
                total += ret;
            }
            if (total > 0)
                _shop.ServerTryAdjustBalance(total);

            int winner = track.FinishOrder[0];
            track.HistoryWinners.Insert(0, winner);
            track.HistoryOdds10.Insert(0, track.Runners[winner].WinOdds10);
            while (track.HistoryWinners.Count > CasinoHorseRaceTrack.HistoryLength)
            {
                track.HistoryWinners.RemoveAt(track.HistoryWinners.Count - 1);
                track.HistoryOdds10.RemoveAt(track.HistoryOdds10.Count - 1);
            }

            float now = Time.time;
            float lastFinish = track.MaxFinishTime();
            float tail = Mathf.Max(0f, track.RaceStartedAt + lastFinish + 2.5f - now);
            track.Phase = HorseRacePhase.Result;
            track.PhaseEndsAt = now + Mathf.Max(_settings.RaceResultHoldSeconds, tail);
            BroadcastRaceState(chipSound: total > 0);
        }

        private void PrepareNextRace()
        {
            CasinoHorseRaceTrack track = _race;
            track.RaceNumber++;
            HorseRaceRules.BuildCard(track.Runners, _serverRng, RaceMargin);
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                track.Stations[i].Tickets.Clear();
                track.Stations[i].Ready = false;
            }
            track.HasRaceData = false;
            track.PhotoFinish = false;
            track.Phase = HorseRacePhase.Open;
            track.PhaseEndsAt = 0f;
        }

        /// <summary>씬 전환: 판매 중 마권은 환불, 이미 출발한 경주는 즉시 정산.</summary>
        private void FlushRaceForExit()
        {
            CasinoHorseRaceTrack track = _race;
            if (track == null)
                return;
            switch (track.Phase)
            {
                case HorseRacePhase.Open:
                case HorseRacePhase.Countdown:
                    for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
                        RefundStation(track.Stations[i]);
                    break;
                case HorseRacePhase.Post:
                case HorseRacePhase.Racing:
                    SettleRace();
                    break;
            }
            PrepareNextRace();
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                track.Stations[i].OccupantClientId = HorseRaceStation.EmptyOccupant;
                track.Stations[i].OccupantName = string.Empty;
            }
        }

        private bool ServerEjectFromRace(ulong clientId)
        {
            if (_race == null || _race.FindStationOf(clientId) < 0)
                return false;
            ServerHandleRaceLeave(clientId);
            return true;
        }

        // ───────────────────────── 브로드캐스트 · 수신 ─────────────────────────

        private void BroadcastRaceState(bool chipSound, ulong? singleTarget = null)
        {
            CasinoHorseRaceTrack track = _race;
            if (track == null)
                return;
            float now = Time.time;
            float remaining = track.PhaseEndsAt > 0f ? Mathf.Max(0f, track.PhaseEndsAt - now) : 0f;
            float raceElapsed = now - track.RaceStartedAt;

            if (!singleTarget.HasValue)
            {
                HorseRacePhase prev = _lastLocalRacePhase;
                track.NotifyStateChanged(chipSound);
                OnLocalRacePhaseChanged(track, prev);
            }

            if (_network == null || _network.CustomMessagingManager == null)
                return;

            using var writer = new FastBufferWriter(1024, Allocator.Temp, 8192);
            writer.WriteValueSafe(chipSound);
            writer.WriteValueSafe((byte)track.Phase);
            writer.WriteValueSafe(track.RaceNumber);
            writer.WriteValueSafe(remaining);
            writer.WriteValueSafe(raceElapsed);
            writer.WriteValueSafe(track.RaceSeed);
            writer.WriteValueSafe(track.PhotoFinish);
            writer.WriteValueSafe(track.HasRaceData);
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                HorseRunner r = track.Runners[g];
                writer.WriteValueSafe(r.NameIndex);
                writer.WriteValueSafe(r.CoatIndex);
                writer.WriteValueSafe(r.WinProbability);
                writer.WriteValueSafe(r.WinOdds10);
                writer.WriteValueSafe(r.PlaceOdds10);
            }
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                writer.WriteValueSafe((byte)track.FinishOrder[g]);
                writer.WriteValueSafe(track.FinishTimeOfGate[g]);
            }
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                HorseRaceStation s = track.Stations[i];
                writer.WriteValueSafe(s.OccupantClientId);
                writer.WriteValueSafe(s.OccupantName ?? string.Empty);
                writer.WriteValueSafe(s.Ready);
                writer.WriteValueSafe(s.LastWagered);
                writer.WriteValueSafe(s.LastReturn);
                writer.WriteValueSafe((byte)s.Tickets.Count);
                for (int t = 0; t < s.Tickets.Count; t++)
                {
                    HorseRaceTicket tk = s.Tickets[t];
                    writer.WriteValueSafe((byte)tk.Type);
                    writer.WriteValueSafe((byte)tk.A);
                    writer.WriteValueSafe((byte)tk.B);
                    writer.WriteValueSafe(tk.Amount);
                    writer.WriteValueSafe(tk.Odds10);
                    writer.WriteValueSafe(tk.Return);
                }
            }
            writer.WriteValueSafe((byte)track.HistoryWinners.Count);
            for (int i = 0; i < track.HistoryWinners.Count; i++)
            {
                writer.WriteValueSafe((byte)track.HistoryWinners[i]);
                writer.WriteValueSafe(track.HistoryOdds10[i]);
            }

            if (singleTarget.HasValue)
            {
                if (singleTarget.Value != _network.LocalClientId)
                    _network.CustomMessagingManager.SendNamedMessage(RaceStateMsg, singleTarget.Value, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
            else
            {
                _network.CustomMessagingManager.SendNamedMessageToAll(RaceStateMsg, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private void OnClientReceiveRaceState(ulong sender, FastBufferReader reader)
        {
            if (IsServer || sender != NetworkManager.ServerClientId || _race == null)
                return;
            CasinoHorseRaceTrack track = _race;
            HorseRacePhase prev = track.Phase;

            reader.ReadValueSafe(out bool chipSound);
            reader.ReadValueSafe(out byte phase);
            reader.ReadValueSafe(out int raceNumber);
            reader.ReadValueSafe(out float remaining);
            reader.ReadValueSafe(out float raceElapsed);
            reader.ReadValueSafe(out uint seed);
            reader.ReadValueSafe(out bool photo);
            reader.ReadValueSafe(out bool hasData);

            float now = Time.time;
            track.Phase = (HorseRacePhase)phase;
            track.RaceNumber = raceNumber;
            track.PhaseEndsAt = remaining > 0f ? now + remaining : 0f;
            track.RaceStartedAt = now - raceElapsed;
            track.RaceSeed = seed;
            track.PhotoFinish = photo;
            track.HasRaceData = hasData;

            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                reader.ReadValueSafe(out byte nameIdx);
                reader.ReadValueSafe(out byte coat);
                reader.ReadValueSafe(out float prob);
                reader.ReadValueSafe(out int win10);
                reader.ReadValueSafe(out int place10);
                track.Runners[g] = new HorseRunner
                {
                    NameIndex = nameIdx,
                    CoatIndex = coat,
                    WinProbability = prob,
                    WinOdds10 = win10,
                    PlaceOdds10 = place10,
                };
            }
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                reader.ReadValueSafe(out byte order);
                reader.ReadValueSafe(out float finish);
                track.FinishOrder[g] = order;
                track.FinishTimeOfGate[g] = finish;
            }
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                HorseRaceStation s = track.Stations[i];
                reader.ReadValueSafe(out s.OccupantClientId);
                reader.ReadValueSafe(out s.OccupantName);
                reader.ReadValueSafe(out s.Ready);
                reader.ReadValueSafe(out s.LastWagered);
                reader.ReadValueSafe(out s.LastReturn);
                reader.ReadValueSafe(out byte count);
                s.Tickets.Clear();
                for (int t = 0; t < count; t++)
                {
                    reader.ReadValueSafe(out byte type);
                    reader.ReadValueSafe(out byte a);
                    reader.ReadValueSafe(out byte b);
                    reader.ReadValueSafe(out int amount);
                    reader.ReadValueSafe(out int odds10);
                    reader.ReadValueSafe(out int ret);
                    s.Tickets.Add(new HorseRaceTicket { Type = (HorseBetType)type, A = a, B = b, Amount = amount, Odds10 = odds10, Return = ret });
                }
            }
            reader.ReadValueSafe(out byte histCount);
            track.HistoryWinners.Clear();
            track.HistoryOdds10.Clear();
            for (int i = 0; i < histCount; i++)
            {
                reader.ReadValueSafe(out byte w);
                reader.ReadValueSafe(out int o);
                track.HistoryWinners.Add(w);
                track.HistoryOdds10.Add(o);
            }

            track.NotifyStateChanged(chipSound);
            OnLocalRacePhaseChanged(track, prev);

            // 착석 알림이 상태보다 먼저 와 임시 베팅석(0)에 앉았다면 실제 스툴로 옮긴다.
            if (ActiveHorseRace == track && _isSeated)
            {
                int st = track.FindStationOf(LocalClientId);
                if (st >= 0 && st != _localRaceStation)
                {
                    _localRaceStation = st;
                    track.SetLocalStationIndex(st);
                    Pose body = track.GetStationBodyPose(st);
                    if (_seatedMotor != null)
                        _seatedMotor.Teleport(body.position, body.rotation);
                }
            }
        }

        private int _localRaceStation = -1;

        private void OnLocalRacePhaseChanged(CasinoHorseRaceTrack track, HorseRacePhase prev)
        {
            _lastLocalRacePhase = track.Phase;
            if (prev == track.Phase)
                return;

            if (track.Phase == HorseRacePhase.Open)
            {
                // 새 출전표 — 지난 선택을 비운다.
                SelectedRaceFirst = -1;
                SelectedRaceSecond = -1;
                PushRaceSelectionHighlight();
            }
            else if (track.Phase == HorseRacePhase.Post && ActiveHorseRace == track && Juice != null)
            {
                int st = track.FindStationOf(LocalClientId);
                if (st >= 0 && track.Stations[st].Tickets.Count > 0)
                    Juice.TriggerActionCallout("AND THEY'RE OFF!", $"{track.RaceNumber}경주 · 게이트 입장 완료", new Color(0.36f, 0.96f, 0.74f, 1f), 1.1f);
            }
            else if (track.Phase == HorseRacePhase.Result)
            {
                CelebrateRaceResult(track);
            }
        }

        private void CelebrateRaceResult(CasinoHorseRaceTrack track)
        {
            if (!track.TryConsumeRaceCelebration())
                return;

            bool anyTickets = false;
            bool anyWin = false;
            bool bigWin = false;
            int localWager = 0;
            int localReturn = 0;
            int bestOdds10 = 0;
            int st = track.FindStationOf(LocalClientId);
            for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
            {
                HorseRaceStation s = track.Stations[i];
                for (int t = 0; t < s.Tickets.Count; t++)
                {
                    HorseRaceTicket tk = s.Tickets[t];
                    anyTickets = true;
                    if (tk.Return > 0)
                    {
                        anyWin = true;
                        if (tk.Odds10 >= 100 || tk.Return >= 150)
                            bigWin = true;
                    }
                    if (i == st)
                    {
                        localWager += tk.Amount;
                        localReturn += tk.Return;
                        if (tk.Return > 0)
                            bestOdds10 = Math.Max(bestOdds10, tk.Odds10);
                    }
                }
            }
            if (anyTickets)
            {
                track.TriggerTrackCelebration(anyWin, bigWin);
                track.PlayOutcomeSfx(anyWin, bigWin);
            }

            if (ActiveHorseRace != track || Juice == null || localWager <= 0)
                return;

            int winner = track.FinishOrder[0];
            string winnerLabel = $"{winner + 1}번 {HorseRaceRules.NameOf(track.Runners[winner])}";
            string photo = track.PhotoFinish ? "사진 판독 끝에 " : string.Empty;
            int net = localReturn - localWager;
            if (localReturn <= 0)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.76f, 0.8f);
                Juice.TriggerLossSlam("빗나감!", $"{photo}{winnerLabel} 1착");
                return;
            }
            if (bestOdds10 >= 150)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.96f, 0.95f);
                Sound?.Play2D(CasinoSfx.JackpotSiren, 0.72f, 1.05f);
                Sound?.Play2D(CasinoSfx.CashBurst, 0.9f, 1f);
                Juice.TriggerWinCelebration(CasinoWinIntensity.Jackpot, "★ 대이변 적중!! ★", $"{photo}{winnerLabel} · {HorseRaceRules.FormatOdds(bestOdds10)}", localReturn, bestOdds10 / 10);
            }
            else if (bestOdds10 >= 50 || net >= localWager * 3)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.9f, 1f);
                Sound?.Play2D(CasinoSfx.CashBurst, 0.84f, 1.02f);
                Juice.TriggerWinCelebration(CasinoWinIntensity.Big, "★ BIG WIN!! ★", $"{photo}{winnerLabel} · {HorseRaceRules.FormatOdds(bestOdds10)}", localReturn, bestOdds10 / 10);
            }
            else if (net > 0)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.8f, 1f);
                Sound?.Play2D(CasinoSfx.CashBurst, 0.72f, 1.02f);
                Juice.TriggerWinCelebration(CasinoWinIntensity.Medium, "적중!!", $"{photo}{winnerLabel} · 순이익 +${net:N0}", localReturn, bestOdds10 / 10);
            }
            else
            {
                Juice.TriggerWinCelebration(CasinoWinIntensity.Small, "일부 적중", $"{winnerLabel} · ${localReturn:N0} 회수", localReturn, bestOdds10 / 10);
            }
        }

        // ───────────────────────── 착석 · 3D 조작 ─────────────────────────

        private void EnterLocalHorseRace(CasinoHorseRaceTrack track)
        {
            ActiveHorseRace = track;
            HoverHint = string.Empty;
            _localRaceStation = track.FindStationOf(LocalClientId);
            int st = Math.Max(0, _localRaceStation);
            track.SetLocalStationIndex(st);
            BeginInWorldSeat(track.GetStationBodyPose(st));
            PushRaceSelectionHighlight();
            LocalHorseRaceOpened?.Invoke(track);
        }

        private void TickHorseRace3DControls(Ray ray, bool leftClicked)
        {
            CasinoHorseRaceTrack track = ActiveHorseRace;
            if (!track.TryRaycastHorse(ray, out int gate))
                return;
            HorseRunner r = track.Runners[gate];
            HoverHint = $"{gate + 1}번 {HorseRaceRules.NameOf(r)} · 단승 {HorseRaceRules.FormatOdds(r.WinOdds10)} · 연승 {HorseRaceRules.FormatOdds(r.PlaceOdds10)}";
            if (leftClicked && track.IsBettingOpen)
                SelectRaceHorse(gate);
        }
    }
}
