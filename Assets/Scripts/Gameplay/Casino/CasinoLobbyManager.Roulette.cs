using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 룰렛 서버 권위 처리 — 칩 배치 즉시 공동 자금 차감(되돌리기·비우기 시 환불), 스핀 요청 → 마감 카운트다운 →
    /// 노 모어 벳 → 서버 추첨 → 공 안착 시점 정산. 상태는 명명 메시지 <c>gh_casino_rl</c> 로 전원에게 브로드캐스트한다.
    /// </summary>
    public sealed partial class CasinoLobbyManager
    {
        private const string RouletteStateMsg = "gh_casino_rl";
        private const float RouletteEjectClearanceY = 1.06f;

        private sealed class ServerRouletteRuntime
        {
            public readonly List<int>[] PlacementSpots = { new(32), new(32), new(32) };
            public readonly List<int>[] PlacementAmounts = { new(32), new(32), new(32) };
            public readonly int[][] LastRoundBets =
            {
                new int[RouletteRules.SpotCount], new int[RouletteRules.SpotCount], new int[RouletteRules.SpotCount],
            };
        }

        private readonly List<CasinoRouletteTable> _roulettes = new();
        private readonly List<ServerRouletteRuntime> _rlRuntimes = new();
        private int _selectedRouletteChipIndex = 1;

        public IReadOnlyList<CasinoRouletteTable> RouletteTables => _roulettes;

        /// <summary>로컬 플레이어가 착석한 룰렛 테이블(없으면 null).</summary>
        public CasinoRouletteTable ActiveRoulette { get; private set; }

        public event Action<CasinoRouletteTable> LocalRouletteOpened;

        public int SelectedRouletteChipIndex => _selectedRouletteChipIndex;

        public int SelectedRouletteChip
        {
            get
            {
                int[] chips = _settings != null ? _settings.RouletteChipValues : new[] { 1, 5, 10, 25, 50 };
                return chips[Mathf.Clamp(_selectedRouletteChipIndex, 0, chips.Length - 1)];
            }
        }

        // ───────────────────────── 로컬 요청 ─────────────────────────

        public void RequestOpenRoulette(CasinoRouletteTable table)
        {
            if (table == null || !IsSessionAvailable)
                return;
            if (ActiveRoulette == table)
                return;
            if (HasAnyLocalGame)
                CloseLocalSession();
            SendRequest(RequestOp.RlSit, table.TableId, 0, 0);
        }

        public void SetSelectedRouletteChipIndex(int index)
        {
            int[] chips = _settings != null ? _settings.RouletteChipValues : new[] { 1, 5, 10, 25, 50 };
            _selectedRouletteChipIndex = Mathf.Clamp(index, 0, chips.Length - 1);
        }

        public void CycleRouletteChip(int delta)
        {
            int[] chips = _settings != null ? _settings.RouletteChipValues : new[] { 1, 5, 10, 25, 50 };
            _selectedRouletteChipIndex = (int)Mathf.Repeat(_selectedRouletteChipIndex + delta, chips.Length);
        }

        public void RequestRoulettePlace(int spotIndex)
        {
            if (ActiveRoulette == null || !RouletteRules.IsValidSpotIndex(spotIndex))
                return;
            SendRequest(RequestOp.RlPlace, ActiveRoulette.TableId, spotIndex, SelectedRouletteChip);
        }

        public void RequestRouletteRemove(int spotIndex)
        {
            if (ActiveRoulette == null || !RouletteRules.IsValidSpotIndex(spotIndex))
                return;
            SendRequest(RequestOp.RlRemove, ActiveRoulette.TableId, spotIndex, 0);
        }

        public void RequestRouletteUndo() => SendRouletteOp(RequestOp.RlUndo);
        public void RequestRouletteClear() => SendRouletteOp(RequestOp.RlClear);
        public void RequestRouletteRebet() => SendRouletteOp(RequestOp.RlRebet);
        public void RequestRouletteDouble() => SendRouletteOp(RequestOp.RlDouble);

        public void RequestRouletteSpin()
        {
            Juice?.SoftClearCelebration();
            SendRouletteOp(RequestOp.RlReady);
        }

        private void SendRouletteOp(RequestOp op)
        {
            if (ActiveRoulette == null)
                return;
            SendRequest(op, ActiveRoulette.TableId, 0, 0);
        }

        /// <summary>로컬 좌석의 해당 위치 베팅 금액.</summary>
        public int LocalRouletteBetAt(int spotIndex)
        {
            if (ActiveRoulette == null || !RouletteRules.IsValidSpotIndex(spotIndex))
                return 0;
            int seat = ActiveRoulette.FindSeatOf(LocalClientId);
            return seat >= 0 ? ActiveRoulette.Seats[seat].Bets[spotIndex] : 0;
        }

        // ───────────────────────── 검색 ─────────────────────────

        private void DiscoverRouletteTables()
        {
            _roulettes.Clear();
            _rlRuntimes.Clear();
            CasinoRouletteTable[] found = FindObjectsByType<CasinoRouletteTable>(FindObjectsSortMode.None);
            Array.Sort(found, CompareTransforms);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i].gameObject.scene != gameObject.scene)
                    continue;
                int id = _roulettes.Count;
                CasinoRouletteTable table = found[i];
                _roulettes.Add(table);
                table.AttachManager(this, id, Art, Sound);
                table.LocalBallSettled += number => HandleLocalRouletteSettled(table, number);
                _rlRuntimes.Add(new ServerRouletteRuntime());
            }
        }

        // ───────────────────────── 서버 처리 ─────────────────────────

        private bool TryGetRoulette(int tableId, out CasinoRouletteTable table, out ServerRouletteRuntime rt)
        {
            if (tableId >= 0 && tableId < _roulettes.Count)
            {
                table = _roulettes[tableId];
                rt = _rlRuntimes[tableId];
                return true;
            }
            table = null;
            rt = null;
            return false;
        }

        private void ServerHandleRouletteRequest(ulong sender, RequestOp op, int tableId, int arg0, int arg1)
        {
            if (!TryGetRoulette(tableId, out CasinoRouletteTable table, out ServerRouletteRuntime rt))
                return;
            switch (op)
            {
                case RequestOp.RlSit:
                    ServerHandleRlSit(sender, tableId, table);
                    return;
                case RequestOp.RlLeave:
                    ServerHandleRlLeave(sender, tableId);
                    return;
            }

            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0)
                return;
            RouletteSeatState seat = table.Seats[seatIndex];

            switch (op)
            {
                case RequestOp.RlPlace:
                    ServerRoulettePlace(sender, tableId, table, rt, seatIndex, arg0, arg1);
                    break;
                case RequestOp.RlRemove:
                    if (!table.IsBettingOpen)
                        return;
                    for (int i = rt.PlacementSpots[seatIndex].Count - 1; i >= 0; i--)
                    {
                        if (rt.PlacementSpots[seatIndex][i] != arg0)
                            continue;
                        RefundPlacement(table, rt, seatIndex, i);
                        AfterRouletteBetsChanged(tableId);
                        BroadcastRouletteState(tableId, chipSound: true);
                        return;
                    }
                    break;
                case RequestOp.RlUndo:
                    if (!table.IsBettingOpen || rt.PlacementSpots[seatIndex].Count == 0)
                        return;
                    RefundPlacement(table, rt, seatIndex, rt.PlacementSpots[seatIndex].Count - 1);
                    AfterRouletteBetsChanged(tableId);
                    BroadcastRouletteState(tableId, chipSound: true);
                    break;
                case RequestOp.RlClear:
                    if (!table.IsBettingOpen || seat.TotalBet <= 0)
                        return;
                    RefundSeat(table, rt, seatIndex);
                    AfterRouletteBetsChanged(tableId);
                    BroadcastRouletteState(tableId, chipSound: true);
                    break;
                case RequestOp.RlRebet:
                    ServerRouletteRebet(sender, tableId, table, rt, seatIndex);
                    break;
                case RequestOp.RlDouble:
                    ServerRouletteDouble(sender, tableId, table, rt, seatIndex);
                    break;
                case RequestOp.RlReady:
                    ServerRouletteReady(sender, tableId, table, seatIndex);
                    break;
            }
        }

        private void ServerHandleRlSit(ulong sender, int tableId, CasinoRouletteTable table)
        {
            if (!IsWithinRange(sender, table.transform.position))
            {
                SendNotice(sender, "테이블 가까이에서 이용해 주세요.");
                return;
            }
            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0)
            {
                for (int i = 0; i < CasinoRouletteTable.MaxSeats; i++)
                {
                    // 떠난 사람의 칩이 아직 도는 중인 좌석은 라운드가 끝날 때까지 비워 둔다.
                    if (!table.Seats[i].IsOccupied && table.Seats[i].TotalBet == 0)
                    {
                        seatIndex = i;
                        break;
                    }
                }
                if (seatIndex < 0)
                {
                    SendNotice(sender, "룰렛 테이블 좌석이 모두 찼습니다.");
                    return;
                }
                RouletteSeatState seat = table.Seats[seatIndex];
                seat.OccupantClientId = sender;
                seat.OccupantName = DisplayNameOf(sender);
                seat.Ready = false;
                seat.LastReturn = 0;
                seat.LastWagered = 0;
            }

            BroadcastRouletteState(tableId, chipSound: false);
            if (sender == LocalClientId)
                EnterLocalRoulette(table);
            else
                SendNotice(sender, $"__OPEN_RL__:{tableId}");
        }

        private void ServerHandleRlLeave(ulong sender, int tableId)
        {
            if (!TryGetRoulette(tableId, out CasinoRouletteTable table, out ServerRouletteRuntime rt))
                return;
            int seatIndex = table.FindSeatOf(sender);
            if (seatIndex < 0)
                return;
            RouletteSeatState seat = table.Seats[seatIndex];
            // 베팅 중에 떠나면 칩을 돌려준다. 이미 돌고 있는 칩은 그대로 정산한다(공동 자금).
            if (table.IsBettingOpen)
                RefundSeat(table, rt, seatIndex);
            seat.OccupantClientId = RouletteSeatState.EmptyOccupant;
            seat.OccupantName = string.Empty;
            seat.Ready = false;
            AfterRouletteBetsChanged(tableId);
            BroadcastRouletteState(tableId, chipSound: false);
        }

        private void ServerRoulettePlace(ulong sender, int tableId, CasinoRouletteTable table, ServerRouletteRuntime rt,
            int seatIndex, int spotIndex, int amount)
        {
            if (!table.IsBettingOpen || !RouletteRules.TryGetSpot(spotIndex, out RouletteSpot spot))
                return;
            if (!_settings.IsValidRouletteChip(amount))
            {
                SendNotice(sender, "올바르지 않은 칩입니다.");
                return;
            }
            RouletteSeatState seat = table.Seats[seatIndex];
            int limit = _settings.RouletteSpotLimit(spot);
            if (seat.Bets[spotIndex] + amount > limit)
            {
                SendNotice(sender, $"{spot.Label} 한도는 ${limit:N0} 입니다.");
                return;
            }
            if (seat.TotalBet + amount > _settings.RouletteMaxTotalPerSeat)
            {
                SendNotice(sender, $"한 스핀 최대 베팅은 ${_settings.RouletteMaxTotalPerSeat:N0} 입니다.");
                return;
            }
            if (!_shop.ServerTryAdjustBalance(-amount))
            {
                SendNotice(sender, $"공동 자금이 부족합니다 (필요 ${amount} · 잔액 ${_shop.Balance}).");
                return;
            }
            seat.Bets[spotIndex] += amount;
            seat.TotalBet += amount;
            rt.PlacementSpots[seatIndex].Add(spotIndex);
            rt.PlacementAmounts[seatIndex].Add(amount);
            BroadcastRouletteState(tableId, chipSound: true);
        }

        private void ServerRouletteRebet(ulong sender, int tableId, CasinoRouletteTable table, ServerRouletteRuntime rt, int seatIndex)
        {
            if (!table.IsBettingOpen)
                return;
            RouletteSeatState seat = table.Seats[seatIndex];
            int[] last = rt.LastRoundBets[seatIndex];
            int cost = 0;
            for (int i = 0; i < last.Length; i++)
                cost += last[i];
            if (cost <= 0)
            {
                SendNotice(sender, "재베팅할 지난 베팅이 없습니다.");
                return;
            }
            if (seat.TotalBet > 0)
            {
                SendNotice(sender, "칩을 모두 비운 뒤 재베팅하세요.");
                return;
            }
            if (!_shop.ServerTryAdjustBalance(-cost))
            {
                SendNotice(sender, $"공동 자금이 부족합니다 (필요 ${cost} · 잔액 ${_shop.Balance}).");
                return;
            }
            for (int i = 0; i < last.Length; i++)
            {
                if (last[i] <= 0)
                    continue;
                seat.Bets[i] = last[i];
                rt.PlacementSpots[seatIndex].Add(i);
                rt.PlacementAmounts[seatIndex].Add(last[i]);
            }
            seat.RecalculateTotal();
            BroadcastRouletteState(tableId, chipSound: true);
        }

        private void ServerRouletteDouble(ulong sender, int tableId, CasinoRouletteTable table, ServerRouletteRuntime rt, int seatIndex)
        {
            if (!table.IsBettingOpen)
                return;
            RouletteSeatState seat = table.Seats[seatIndex];
            int cost = seat.TotalBet;
            if (cost <= 0)
                return;
            if (cost * 2 > _settings.RouletteMaxTotalPerSeat)
            {
                SendNotice(sender, $"한 스핀 최대 베팅은 ${_settings.RouletteMaxTotalPerSeat:N0} 입니다.");
                return;
            }
            for (int i = 0; i < seat.Bets.Length; i++)
            {
                if (seat.Bets[i] <= 0)
                    continue;
                RouletteRules.TryGetSpot(i, out RouletteSpot s);
                if (seat.Bets[i] * 2 > _settings.RouletteSpotLimit(s))
                {
                    SendNotice(sender, $"{s.Label} 칸이 한도를 넘어 2배로 올릴 수 없습니다.");
                    return;
                }
            }
            if (!_shop.ServerTryAdjustBalance(-cost))
            {
                SendNotice(sender, $"공동 자금이 부족합니다 (필요 ${cost} · 잔액 ${_shop.Balance}).");
                return;
            }
            for (int i = 0; i < seat.Bets.Length; i++)
            {
                if (seat.Bets[i] <= 0)
                    continue;
                rt.PlacementSpots[seatIndex].Add(i);
                rt.PlacementAmounts[seatIndex].Add(seat.Bets[i]);
                seat.Bets[i] *= 2;
            }
            seat.RecalculateTotal();
            BroadcastRouletteState(tableId, chipSound: true);
        }

        private void ServerRouletteReady(ulong sender, int tableId, CasinoRouletteTable table, int seatIndex)
        {
            if (!table.IsBettingOpen)
                return;
            RouletteSeatState seat = table.Seats[seatIndex];
            if (seat.TotalBet <= 0)
            {
                SendNotice(sender, "레이아웃에 칩을 먼저 놓아 주세요.");
                return;
            }
            seat.Ready = true;
            if (table.Phase == RoulettePhase.Betting)
            {
                table.Phase = RoulettePhase.Closing;
                table.PhaseStartedAt = Time.time;
                table.PhaseEndsAt = Time.time + _settings.RouletteCloseCountdownSeconds;
                table.StatusBanner = $"{seat.OccupantName} 님이 스핀을 요청했습니다";
            }
            AfterRouletteBetsChanged(tableId);
            BroadcastRouletteState(tableId, chipSound: false);
        }

        private void RefundPlacement(CasinoRouletteTable table, ServerRouletteRuntime rt, int seatIndex, int placementIndex)
        {
            int spot = rt.PlacementSpots[seatIndex][placementIndex];
            int amount = rt.PlacementAmounts[seatIndex][placementIndex];
            rt.PlacementSpots[seatIndex].RemoveAt(placementIndex);
            rt.PlacementAmounts[seatIndex].RemoveAt(placementIndex);
            RouletteSeatState seat = table.Seats[seatIndex];
            int refund = Mathf.Min(amount, seat.Bets[spot]);
            seat.Bets[spot] -= refund;
            seat.RecalculateTotal();
            if (refund > 0)
                _shop.ServerTryAdjustBalance(refund);
        }

        private void RefundSeat(CasinoRouletteTable table, ServerRouletteRuntime rt, int seatIndex)
        {
            RouletteSeatState seat = table.Seats[seatIndex];
            int refund = seat.TotalBet;
            seat.ClearBets();
            rt.PlacementSpots[seatIndex].Clear();
            rt.PlacementAmounts[seatIndex].Clear();
            if (refund > 0)
                _shop.ServerTryAdjustBalance(refund);
        }

        /// <summary>마감 카운트다운 중 칩이 전부 빠지면 베팅 단계로, 칩을 건 전원이 준비되면 즉시 마감한다.</summary>
        private void AfterRouletteBetsChanged(int tableId)
        {
            CasinoRouletteTable table = _roulettes[tableId];
            if (table.Phase != RoulettePhase.Closing)
                return;
            bool anyBets = false;
            bool allReady = true;
            for (int i = 0; i < CasinoRouletteTable.MaxSeats; i++)
            {
                RouletteSeatState s = table.Seats[i];
                if (s.TotalBet <= 0)
                    continue;
                anyBets = true;
                if (s.IsOccupied && !s.Ready)
                    allReady = false;
            }
            if (!anyBets)
            {
                table.Phase = RoulettePhase.Betting;
                table.PhaseEndsAt = 0f;
                table.StatusBanner = string.Empty;
                for (int i = 0; i < CasinoRouletteTable.MaxSeats; i++)
                    table.Seats[i].Ready = false;
                return;
            }
            if (allReady)
                table.PhaseEndsAt = Mathf.Min(table.PhaseEndsAt, Time.time + 0.35f);
        }

        private void TickRouletteServer(float now)
        {
            for (int t = 0; t < _roulettes.Count; t++)
            {
                CasinoRouletteTable table = _roulettes[t];
                if (table.PhaseEndsAt <= 0f || now < table.PhaseEndsAt)
                    continue;

                switch (table.Phase)
                {
                    case RoulettePhase.Closing:
                        table.Phase = RoulettePhase.NoMoreBets;
                        table.PhaseStartedAt = now;
                        table.PhaseEndsAt = now + _settings.RouletteNoMoreBetsSeconds;
                        table.StatusBanner = "NO MORE BETS";
                        BroadcastRouletteState(t, chipSound: false);
                        break;

                    case RoulettePhase.NoMoreBets:
                    {
                        ServerRouletteRuntime rt = _rlRuntimes[t];
                        table.RoundNumber++;
                        table.WinningNumber = RouletteRules.RollWinningNumber(_serverRng);
                        table.SpinSeed = (uint)_serverRng.Next(1, int.MaxValue);
                        table.Phase = RoulettePhase.Spinning;
                        table.PhaseStartedAt = now;
                        table.PhaseEndsAt = now + _settings.RouletteSpinSeconds;
                        table.StatusBanner = "볼이 돌고 있습니다";
                        for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
                        {
                            RouletteSeatState seat = table.Seats[s];
                            seat.LastWagered = seat.TotalBet;
                            seat.LastReturn = 0;
                            if (seat.TotalBet > 0)
                                Array.Copy(seat.Bets, rt.LastRoundBets[s], seat.Bets.Length);
                        }
                        BroadcastRouletteState(t, chipSound: false);
                        break;
                    }

                    case RoulettePhase.Spinning:
                        SettleRoulette(t);
                        break;

                    case RoulettePhase.Result:
                        ResetRouletteToBetting(t);
                        BroadcastRouletteState(t, chipSound: false);
                        break;
                }
            }
        }

        private void SettleRoulette(int tableId)
        {
            CasinoRouletteTable table = _roulettes[tableId];
            int winning = table.WinningNumber;
            int totalReturn = 0;
            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
            {
                RouletteSeatState seat = table.Seats[s];
                int ret = 0;
                for (int i = 0; i < seat.Bets.Length; i++)
                {
                    if (seat.Bets[i] > 0)
                        ret += RouletteRules.TotalReturn(i, seat.Bets[i], winning);
                }
                seat.LastReturn = ret;
                totalReturn += ret;
            }
            if (totalReturn > 0)
                _shop.ServerTryAdjustBalance(totalReturn);

            table.History.Insert(0, winning);
            while (table.History.Count > CasinoRouletteTable.HistoryLength)
                table.History.RemoveAt(table.History.Count - 1);

            table.Phase = RoulettePhase.Result;
            table.PhaseStartedAt = Time.time;
            table.PhaseEndsAt = Time.time + _settings.RouletteResultHoldSeconds;
            table.StatusBanner = RouletteRules.ResultLabel(winning);
            BroadcastRouletteState(tableId, chipSound: totalReturn > 0);
        }

        private void ResetRouletteToBetting(int tableId)
        {
            CasinoRouletteTable table = _roulettes[tableId];
            ServerRouletteRuntime rt = _rlRuntimes[tableId];
            table.Phase = RoulettePhase.Betting;
            table.PhaseStartedAt = Time.time;
            table.PhaseEndsAt = 0f;
            table.StatusBanner = string.Empty;
            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
            {
                table.Seats[s].ClearBets();
                table.Seats[s].Ready = false;
                rt.PlacementSpots[s].Clear();
                rt.PlacementAmounts[s].Clear();
            }
        }

        /// <summary>씬 전환·매니저 파괴 시: 베팅 중 칩은 환불, 이미 돈 스핀은 즉시 정산.</summary>
        private void FlushRouletteForExit()
        {
            for (int t = 0; t < _roulettes.Count; t++)
            {
                CasinoRouletteTable table = _roulettes[t];
                switch (table.Phase)
                {
                    case RoulettePhase.Betting:
                    case RoulettePhase.Closing:
                    case RoulettePhase.NoMoreBets:
                        for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
                            RefundSeat(table, _rlRuntimes[t], s);
                        break;
                    case RoulettePhase.Spinning:
                        SettleRoulette(t);
                        break;
                }
                ResetRouletteToBetting(t);
                for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
                {
                    table.Seats[s].OccupantClientId = RouletteSeatState.EmptyOccupant;
                    table.Seats[s].OccupantName = string.Empty;
                }
            }
        }

        private bool ServerEjectFromRoulette(ulong clientId)
        {
            bool ejected = false;
            for (int i = 0; i < _roulettes.Count; i++)
            {
                if (_roulettes[i].FindSeatOf(clientId) < 0)
                    continue;
                ServerHandleRlLeave(clientId, i);
                ejected = true;
            }
            return ejected;
        }

        // ───────────────────────── 브로드캐스트 · 수신 ─────────────────────────

        private void BroadcastRouletteState(int tableId, bool chipSound, ulong? singleTarget = null)
        {
            if (tableId < 0 || tableId >= _roulettes.Count)
                return;
            CasinoRouletteTable table = _roulettes[tableId];
            float now = Time.time;
            float remaining = table.PhaseEndsAt > 0f ? Mathf.Max(0f, table.PhaseEndsAt - now) : 0f;
            float elapsed = Mathf.Max(0f, now - table.PhaseStartedAt);

            if (!singleTarget.HasValue)
            {
                RoulettePhase prevPhase = _lastLocalRoulettePhase.TryGetValue(tableId, out RoulettePhase p) ? p : RoulettePhase.Betting;
                table.NotifyStateChanged(elapsed, chipSound);
                OnLocalRoulettePhaseChanged(table, prevPhase);
            }

            if (_network == null || _network.CustomMessagingManager == null)
                return;

            using var writer = new FastBufferWriter(1024, Allocator.Temp, 16384);
            writer.WriteValueSafe(tableId);
            writer.WriteValueSafe(chipSound);
            writer.WriteValueSafe((byte)table.Phase);
            writer.WriteValueSafe(table.RoundNumber);
            writer.WriteValueSafe(remaining);
            writer.WriteValueSafe(elapsed);
            writer.WriteValueSafe(table.WinningNumber);
            writer.WriteValueSafe(table.SpinSeed);
            writer.WriteValueSafe(table.StatusBanner ?? string.Empty);
            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
            {
                RouletteSeatState seat = table.Seats[s];
                writer.WriteValueSafe(seat.OccupantClientId);
                writer.WriteValueSafe(seat.OccupantName ?? string.Empty);
                writer.WriteValueSafe(seat.Ready);
                writer.WriteValueSafe(seat.LastWagered);
                writer.WriteValueSafe(seat.LastReturn);
                ushort count = 0;
                for (int i = 0; i < seat.Bets.Length; i++)
                {
                    if (seat.Bets[i] > 0)
                        count++;
                }
                writer.WriteValueSafe(count);
                for (int i = 0; i < seat.Bets.Length; i++)
                {
                    if (seat.Bets[i] <= 0)
                        continue;
                    writer.WriteValueSafe((byte)i);
                    writer.WriteValueSafe(seat.Bets[i]);
                }
            }
            writer.WriteValueSafe((byte)table.History.Count);
            for (int i = 0; i < table.History.Count; i++)
                writer.WriteValueSafe((byte)table.History[i]);

            if (singleTarget.HasValue)
            {
                if (singleTarget.Value != _network.LocalClientId)
                    _network.CustomMessagingManager.SendNamedMessage(RouletteStateMsg, singleTarget.Value, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
            else
            {
                _network.CustomMessagingManager.SendNamedMessageToAll(RouletteStateMsg, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private void OnClientReceiveRouletteState(ulong sender, FastBufferReader reader)
        {
            if (IsServer || sender != NetworkManager.ServerClientId)
                return;
            reader.ReadValueSafe(out int tableId);
            if (tableId < 0 || tableId >= _roulettes.Count)
                return;
            CasinoRouletteTable table = _roulettes[tableId];
            RoulettePhase prevPhase = table.Phase;

            reader.ReadValueSafe(out bool chipSound);
            reader.ReadValueSafe(out byte phase);
            reader.ReadValueSafe(out int round);
            reader.ReadValueSafe(out float remaining);
            reader.ReadValueSafe(out float elapsed);
            reader.ReadValueSafe(out int winning);
            reader.ReadValueSafe(out uint seed);
            reader.ReadValueSafe(out string banner);

            float now = Time.time;
            table.Phase = (RoulettePhase)phase;
            table.RoundNumber = round;
            table.PhaseEndsAt = remaining > 0f ? now + remaining : 0f;
            table.PhaseStartedAt = now - elapsed;
            table.WinningNumber = winning;
            table.SpinSeed = seed;
            table.StatusBanner = banner;

            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
            {
                RouletteSeatState seat = table.Seats[s];
                reader.ReadValueSafe(out seat.OccupantClientId);
                reader.ReadValueSafe(out seat.OccupantName);
                reader.ReadValueSafe(out seat.Ready);
                reader.ReadValueSafe(out seat.LastWagered);
                reader.ReadValueSafe(out seat.LastReturn);
                reader.ReadValueSafe(out ushort count);
                Array.Clear(seat.Bets, 0, seat.Bets.Length);
                for (int i = 0; i < count; i++)
                {
                    reader.ReadValueSafe(out byte spot);
                    reader.ReadValueSafe(out int amount);
                    if (spot < seat.Bets.Length)
                        seat.Bets[spot] = amount;
                }
                seat.RecalculateTotal();
            }
            reader.ReadValueSafe(out byte histCount);
            table.History.Clear();
            for (int i = 0; i < histCount; i++)
            {
                reader.ReadValueSafe(out byte n);
                table.History.Add(n);
            }

            table.NotifyStateChanged(elapsed, chipSound);
            OnLocalRoulettePhaseChanged(table, prevPhase);

            // 착석 알림이 상태보다 먼저 와 임시 좌석(0)에 앉았다면 실제 좌석 의자로 옮긴다.
            if (ActiveRoulette == table && _isSeated)
            {
                int seat = table.FindSeatOf(LocalClientId);
                if (seat >= 0 && seat != _localRouletteSeat)
                {
                    _localRouletteSeat = seat;
                    table.SetLocalSeatedIndex(seat);
                    Pose body = table.GetSeatBodyPose(seat);
                    if (_seatedMotor != null)
                        _seatedMotor.Teleport(body.position, body.rotation);
                }
            }
        }

        private int _localRouletteSeat = -1;
        private readonly Dictionary<int, RoulettePhase> _lastLocalRoulettePhase = new();

        /// <summary>단계 전환 순간의 로컬 연출(노 모어 벳 벨·컷인). 호스트·클라이언트 공통.</summary>
        private void OnLocalRoulettePhaseChanged(CasinoRouletteTable table, RoulettePhase prev)
        {
            _lastLocalRoulettePhase[table.TableId] = table.Phase;
            if (prev == table.Phase)
                return;
            if (table.Phase == RoulettePhase.NoMoreBets)
            {
                table.PlayNoMoreBets();
                if (ActiveRoulette == table && Juice != null)
                {
                    int seat = table.FindSeatOf(LocalClientId);
                    if (seat >= 0 && table.Seats[seat].TotalBet > 0)
                        Juice.TriggerActionCallout("NO MORE BETS", "베팅 마감 · 운명의 스핀!", new Color(1f, 0.82f, 0.30f, 1f), 1.0f);
                }
            }
        }

        // ───────────────────────── 로컬 결과 연출 ─────────────────────────

        private void HandleLocalRouletteSettled(CasinoRouletteTable table, int number)
        {
            if (table == null || !table.TryConsumeRoundCelebration())
                return;

            bool anyWinTable = false;
            int bestRatioTable = 0;
            int localWager = 0;
            int localReturn = 0;
            int localBestRatio = 0;
            int localSeat = table.FindSeatOf(LocalClientId);
            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
            {
                RouletteSeatState seat = table.Seats[s];
                for (int i = 0; i < seat.Bets.Length; i++)
                {
                    int amount = seat.Bets[i];
                    if (amount <= 0)
                        continue;
                    RouletteRules.TryGetSpot(i, out RouletteSpot spot);
                    int ret = RouletteRules.TotalReturn(spot, amount, number);
                    if (ret > 0)
                    {
                        anyWinTable = true;
                        bestRatioTable = Math.Max(bestRatioTable, spot.PayoutRatio);
                    }
                    if (s == localSeat)
                    {
                        localWager += amount;
                        localReturn += ret;
                        if (ret > 0)
                            localBestRatio = Math.Max(localBestRatio, spot.PayoutRatio);
                    }
                }
            }

            bool anyBets = false;
            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
                anyBets |= table.Seats[s].TotalBet > 0;
            if (anyBets)
            {
                table.TriggerTableCelebration(bestRatioTable, anyWinTable);
                table.PlayOutcomeSfx(anyWinTable, bestRatioTable);
            }

            if (ActiveRoulette != table || Juice == null || localWager <= 0)
                return;

            string head = $"{number} {RouletteRules.ColorName(RouletteRules.ColorOf(number))}";
            int net = localReturn - localWager;
            if (localReturn <= 0)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.78f, 0.8f);
                Juice.TriggerLossSlam(head, "베팅 몰수 · 다음 스핀에 설욕!");
                return;
            }

            if (localBestRatio >= 35)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.96f, 0.95f);
                Sound?.Play2D(CasinoSfx.JackpotSiren, 0.72f, 1.05f);
                Sound?.Play2D(CasinoSfx.CashBurst, 0.9f, 1f);
                Juice.TriggerWinCelebration(CasinoWinIntensity.Jackpot, $"★ STRAIGHT UP {number}!! ★", "35배 스트레이트 적중!!", localReturn, 36);
            }
            else if (localBestRatio >= 8 || net >= localWager * 3)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.9f, 1f);
                Sound?.Play2D(CasinoSfx.CashBurst, 0.84f, 1.02f);
                Sound?.Play2D(CasinoSfx.JackpotSiren, 0.5f, 1.08f);
                Juice.TriggerWinCelebration(CasinoWinIntensity.Big, "★ BIG WIN!! ★", $"{head} · {localBestRatio}:1 적중!", localReturn, localBestRatio + 1);
            }
            else if (net > 0)
            {
                Sound?.Play2D(CasinoSfx.ImpactBass, 0.8f, 1f);
                Sound?.Play2D(CasinoSfx.CashBurst, 0.72f, 1.02f);
                Juice.TriggerWinCelebration(CasinoWinIntensity.Medium, "YOU WIN!!", $"{head} · 순이익 +${net:N0}", localReturn, localBestRatio + 1);
            }
            else
            {
                Juice.TriggerWinCelebration(CasinoWinIntensity.Small, "일부 적중", $"{head} · ${localReturn:N0} 회수", localReturn, localBestRatio + 1);
            }
        }

        // ───────────────────────── 착석 · 3D 조작 ─────────────────────────

        private void EnterLocalRoulette(CasinoRouletteTable table)
        {
            ActiveRoulette = table;
            HoverHint = string.Empty;
            _localRouletteSeat = table.FindSeatOf(LocalClientId);
            int seat = Math.Max(0, _localRouletteSeat);
            table.SetLocalSeatedIndex(seat);
            BeginInWorldSeat(table.GetSeatBodyPose(seat));
            LocalRouletteOpened?.Invoke(table);
        }

        private float _rightPressTime;
        private Vector2 _rightPressPos;

        private void TickRoulette3DControls(Ray ray, bool leftClicked, bool rightTapped, float scroll)
        {
            CasinoRouletteTable table = ActiveRoulette;
            if (scroll > 0.01f)
                CycleRouletteChip(1);
            else if (scroll < -0.01f)
                CycleRouletteChip(-1);

            if (!table.IsBettingOpen)
            {
                table.SetHoveredSpot(-1, 0);
                return;
            }
            if (!table.TryRaycastLayout(ray, out int spot) || !RouletteRules.TryGetSpot(spot, out RouletteSpot s))
            {
                table.SetHoveredSpot(-1, 0);
                return;
            }
            table.SetHoveredSpot(spot, SelectedRouletteChip);
            int mine = LocalRouletteBetAt(spot);
            HoverHint = mine > 0
                ? $"{s.Label} · {s.PayoutRatio}:1 · 내 칩 ${mine:N0}  (우클릭 회수)"
                : $"{s.Label} · {s.PayoutRatio}:1  (좌클릭 ${SelectedRouletteChip} 베팅)";
            if (leftClicked)
                RequestRoulettePlace(spot);
            else if (rightTapped && mine > 0)
                RequestRouletteRemove(spot);
        }
    }
}
