using System;
using System.Collections.Generic;
using System.Text;
using Cysharp.Threading.Tasks;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Gameplay.Cleaning;
using GhostHunter.Gameplay.Ghost;
using GhostHunter.Gameplay.Map;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Recovery;
using GhostHunter.Gameplay.Theft;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Sanity
{
    /// <summary>플레이어 HP·생존 상태를 등록하고 전멸 판정·팀 평균 HP·Tab 개발 HUD 제어를 제공한다.</summary>
    [DisallowMultipleComponent]
    public sealed class SanityTeamService : MonoBehaviour, ISanityTeamService, ISanityDebug
    {
        private const int DebugHealAmount = 25;

        private readonly List<SanityNetworkState> _states = new(4);
        private readonly StringBuilder _statusBuilder = new(256);

        private string _lastStatus = "HP · 죽음 시스템 대기";
        private ulong _nextDebugAttackId = 0xD100000000000001;
        private bool _teamWiped;
        private bool _stageEnding;

        public bool IsTeamWiped => _teamWiped;

        public int DeadPlayerCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _states.Count; i++)
                {
                    SanityNetworkState state = _states[i];
                    if (state != null && state.IsSpawned && !state.IsAlive)
                        count++;
                }

                return count;
            }
        }

        /// <summary>서버에서 마지막 생존자가 사망한 순간 한 번만 발생한다.</summary>
        public event Action TeamWiped;

        public bool CanControl
        {
            get
            {
                NetworkManager network = NetworkManager.Singleton;
                return network != null && network.IsServer && TryGetLocalState(out _);
            }
        }

        public string StatusSummary
        {
            get
            {
                BuildStatusSummary();
                return _statusBuilder.ToString();
            }
        }

        public string LastStatus => _lastStatus;

        public int SanityMinimum =>
            TryGetLocalState(out SanityNetworkState state) ? state.MinimumHealth : 0;

        public int SanityMaximum =>
            TryGetLocalState(out SanityNetworkState state) ? state.MaximumHealth : 100;

        public void Register(SanityNetworkState state)
        {
            if (state == null || _states.Contains(state))
                return;

            _states.Add(state);
        }

        public void Unregister(SanityNetworkState state)
        {
            if (state != null)
                _states.Remove(state);

            ServerEvaluateTeamWipe();
        }

        public void ServerEvaluateTeamWipe()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (_teamWiped || _stageEnding || StageRecoveryGate.Restoring
                || network == null || !network.IsServer)
                return;

            int players = 0;
            for (int i = _states.Count - 1; i >= 0; i--)
            {
                SanityNetworkState state = _states[i];
                if (state == null)
                {
                    _states.RemoveAt(i);
                    continue;
                }

                if (!state.IsSpawned)
                    continue;

                players++;
                if (state.IsAlive)
                    return;
            }

            if (players == 0)
                return;

            _teamWiped = true;
            _stageEnding = true;
            TeamWiped?.Invoke();

            if (!Services.TryGet(out ISceneFlow sceneFlow)
                || !sceneFlow.Current.IsStage() || sceneFlow.IsLoading)
                return;

            StageSettlementRecord settlement = BuildSettlement(true);
            float presentationSeconds = 0f;
            sceneFlow.RecordStageSettlement(settlement);
            for (int i = 0; i < _states.Count; i++)
            {
                SanityNetworkState state = _states[i];
                if (state == null || !state.IsSpawned)
                    continue;

                SpectatorController spectator = state.GetComponent<SpectatorController>();
                if (spectator != null && spectator.Settings != null)
                    presentationSeconds = Mathf.Max(presentationSeconds,
                        spectator.Settings.DeathSequenceSeconds);
                state.ServerBroadcastStageSettlement(settlement);
                break;
            }

            LoadFailureResultAsync(sceneFlow, presentationSeconds).Forget();
        }

        public void ServerEndStageByExit()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (_stageEnding || network == null || !network.IsServer
                || !Services.TryGet(out ISceneFlow sceneFlow)
                || !sceneFlow.Current.IsStage() || sceneFlow.IsLoading)
                return;

            _stageEnding = true;
            StageSettlementRecord settlement = BuildSettlement(false);
            sceneFlow.RecordStageSettlement(settlement);
            for (int i = 0; i < _states.Count; i++)
            {
                SanityNetworkState state = _states[i];
                if (state == null || !state.IsSpawned)
                    continue;
                state.ServerBroadcastStageSettlement(settlement);
                break;
            }
            LoadFailureResultAsync(sceneFlow, 0f).Forget();
        }

        private StageSettlementRecord BuildSettlement(bool wiped)
        {
            int survivors = 0;
            int missing = 0;
            int dead = 0;
            for (int i = 0; i < _states.Count; i++)
            {
                SanityNetworkState state = _states[i];
                if (state == null || !state.IsSpawned)
                    continue;
                if (!state.IsAlive)
                    dead++;
                else if (DrillCarSafeZone.Contains(state.transform.position))
                    survivors++;
                else
                    missing++;
            }

            int targets = 0;
            int delivered = 0;
            FurnitureSpawnController furniture = FindFirstObjectByType<FurnitureSpawnController>();
            if (furniture != null)
                furniture.CountWorkTargets(out targets, out delivered);

            CleaningController cleaning = FindFirstObjectByType<CleaningController>();
            int cleaned = cleaning != null ? cleaning.ProgressPercent : 0;
            // 반출 금액은 이미 공동 잔액에 들어갔다 — 정산은 따로 보여 주기만 한다(theft-system.md TH-Q2).
            int stolen = Services.TryGet(out IStageTheftService theft) ? theft.StolenMoney : 0;
            return new StageSettlementRecord(delivered, targets, cleaned,
                survivors, missing, dead, wiped, stolen);
        }

        private async UniTaskVoid LoadFailureResultAsync(ISceneFlow sceneFlow, float delaySeconds)
        {
            if (delaySeconds > 0f)
            {
                try
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(delaySeconds),
                        cancellationToken: destroyCancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
            else
            {
                // 정산 RPC를 씬의 NetworkObject가 언로드되기 전 네트워크 틱에 싣는다.
                try { await UniTask.NextFrame(destroyCancellationToken); }
                catch (OperationCanceledException) { return; }
            }

            if (sceneFlow.Current.IsStage() && !sceneFlow.IsLoading)
                sceneFlow.Load(SceneId.Result);
        }

        public int CopyPlayerStates(SanityNetworkState[] destination)
        {
            if (destination == null)
                throw new ArgumentNullException(nameof(destination));

            Array.Clear(destination, 0, destination.Length);
            int copiedCount = 0;

            for (int i = _states.Count - 1; i >= 0; i--)
            {
                SanityNetworkState state = _states[i];
                if (state == null)
                {
                    _states.RemoveAt(i);
                    continue;
                }

                if (!state.IsSpawned)
                    continue;

                int insertionIndex = 0;
                while (insertionIndex < copiedCount
                    && destination[insertionIndex].OwnerClientId < state.OwnerClientId)
                {
                    insertionIndex++;
                }

                if (insertionIndex >= destination.Length)
                    continue;

                int moveEnd = Mathf.Min(copiedCount, destination.Length - 1);
                for (int moveIndex = moveEnd; moveIndex > insertionIndex; moveIndex--)
                    destination[moveIndex] = destination[moveIndex - 1];

                destination[insertionIndex] = state;
                if (copiedCount < destination.Length)
                    copiedCount++;
            }

            return copiedCount;
        }

        public bool TryGetTeamAverage(
            out float exactAverage,
            out int roundedAverage,
            out int livingPlayerCount)
        {
            int totalHealth = 0;
            livingPlayerCount = 0;

            for (int i = _states.Count - 1; i >= 0; i--)
            {
                SanityNetworkState state = _states[i];
                if (state == null)
                {
                    _states.RemoveAt(i);
                    continue;
                }

                if (!state.IsSpawned || !state.IsAlive)
                    continue;

                totalHealth += state.Health;
                livingPlayerCount++;
            }

            if (livingPlayerCount == 0)
            {
                exactAverage = 0f;
                roundedAverage = 0;
                return false;
            }

            exactAverage = (float)totalHealth / livingPlayerCount;
            roundedAverage = SanityMath.RoundTeamAverage(totalHealth, livingPlayerCount);
            return true;
        }

        public void ApplyLocalAttackDamage(GhostAttackTier tier)
        {
            if (!TryGetControllableLocalState(out SanityNetworkState state))
                return;

            HealthDamageResult result = state.ServerApplyAttackDamage(tier, _nextDebugAttackId++);
            int amount = state.Settings != null ? state.Settings.GetAttackDamage(tier) : 0;
            _lastStatus = result switch
            {
                HealthDamageResult.Damaged => $"{TierLabel(tier)}(−{amount} HP) → 남은 HP {state.Health}.",
                HealthDamageResult.Killed => $"{TierLabel(tier)}(−{amount} HP) → HP 0 사망.",
                HealthDamageResult.BlockedImmune => $"무적 시간 중({state.ServerRemainingImmunitySeconds:0.0}s 남음): HP 감소 차단.",
                HealthDamageResult.IgnoredDead => "이미 사망한 상태입니다.",
                _ => "공격 피해 적용 없음.",
            };
        }

        public void RestoreLocalSanity()
        {
            if (!TryGetControllableLocalState(out SanityNetworkState state))
                return;

            _lastStatus = state.ServerHeal(DebugHealAmount)
                ? $"디버그 회복: +{DebugHealAmount} HP → {state.Health}/{state.MaximumHealth}."
                : (state.IsAlive ? "이미 최대 HP입니다." : "Dead 상태에서는 일반 회복이 불가능합니다.");
        }

        public bool TryGetLocalSanity(out int health)
        {
            if (TryGetLocalState(out SanityNetworkState state) && state.IsAlive)
            {
                health = state.Health;
                return true;
            }

            health = 0;
            return false;
        }

        public void SetLocalSanity(int value)
        {
            if (!TryGetControllableLocalState(out SanityNetworkState state))
                return;

            _lastStatus = state.ServerSetHealth(value)
                ? (state.IsAlive
                    ? $"HP를 {state.Health}/{state.MaximumHealth}로 설정했습니다."
                    : "HP를 0으로 설정해 사망 처리했습니다.")
                : "HP 설정 적용 없음 (사망 상태).";
        }

        public bool TryGetTeamSanity(out int roundedAverage)
        {
            return TryGetTeamAverage(out _, out roundedAverage, out _);
        }

        public void SetTeamSanity(int value)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsServer)
            {
                _lastStatus = "팀 HP 제어 실패: 호스트(서버)가 필요합니다.";
                return;
            }

            int appliedCount = 0;
            for (int i = _states.Count - 1; i >= 0; i--)
            {
                SanityNetworkState state = _states[i];
                if (state == null)
                {
                    _states.RemoveAt(i);
                    continue;
                }

                if (state.IsSpawned && state.ServerSetHealth(value))
                    appliedCount++;
            }

            _lastStatus = appliedCount > 0
                ? $"팀 {appliedCount}명의 HP를 {value}로 설정했습니다."
                : "팀 HP 설정 대상이 없습니다 (전원 사망·미접속).";
        }

        public void MarkLocalPlayerDead()
        {
            if (!TryGetControllableLocalState(out SanityNetworkState state))
                return;

            _lastStatus = state.ServerMarkDead()
                ? "플레이어 사망 처리: HP 0 · Dead 전환."
                : "사망 처리 적용 없음 (이미 사망 또는 무적 보호 중).";
        }

        public void MarkNextRemotePlayerDead()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsServer)
            {
                _lastStatus = "원격 사망 처리 실패: 호스트가 필요합니다.";
                return;
            }

            SanityNetworkState target = null;
            for (int i = 0; i < _states.Count; i++)
            {
                SanityNetworkState candidate = _states[i];
                if (candidate == null || !candidate.IsSpawned || !candidate.IsAlive
                    || candidate.OwnerClientId == network.LocalClientId)
                    continue;

                if (target == null || candidate.OwnerClientId < target.OwnerClientId)
                    target = candidate;
            }

            _lastStatus = target != null && target.ServerMarkDead()
                ? $"원격 플레이어 {target.OwnerClientId} 사망 처리."
                : "사망 처리할 생존 원격 플레이어가 없습니다.";
        }

        public void ReviveLocalPlayer()
        {
            if (!TryGetControllableLocalState(out SanityNetworkState state))
                return;

            _lastStatus = state.ServerRevive()
                ? $"플레이어 부활: HP {state.Health}/{state.MaximumHealth}."
                : "부활 적용 없음 (이미 생존 중 또는 전멸).";
        }

        public void ReviveLocalPlayerWithHealth(int health)
        {
            if (!TryGetControllableLocalState(out SanityNetworkState state))
                return;

            _lastStatus = state.ServerRevive(health)
                ? $"플레이어 부활: HP {state.Health}/{state.MaximumHealth}."
                : "부활 적용 없음 (이미 생존 중 또는 전멸).";
        }

        public void ReviveTeam()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsServer)
            {
                _lastStatus = "팀 부활 실패: 호스트(서버)가 필요합니다.";
                return;
            }

            int revivedCount = 0;
            for (int i = _states.Count - 1; i >= 0; i--)
            {
                SanityNetworkState state = _states[i];
                if (state == null)
                {
                    _states.RemoveAt(i);
                    continue;
                }

                if (state.IsSpawned && state.ServerRevive())
                    revivedCount++;
            }

            _lastStatus = revivedCount > 0
                ? $"팀 {revivedCount}명을 부활시켰습니다."
                : "부활 대상이 없습니다 (전원 생존 중이거나 전멸·미접속).";
        }

        public void ResetLocalPlayerForStage()
        {
            if (!TryGetControllableLocalState(out SanityNetworkState state))
                return;

            _lastStatus = state.ServerResetForStage()
                ? "스테이지 HP를 100으로 초기화했습니다."
                : "HP 초기화 실패.";
        }

        private void BuildStatusSummary()
        {
            _statusBuilder.Clear();

            if (_states.Count == 0)
            {
                _statusBuilder.Append("플레이어 HP 상태 없음");
                return;
            }

            for (int i = 0; i < _states.Count; i++)
            {
                SanityNetworkState state = _states[i];
                if (state == null || !state.IsSpawned)
                    continue;

                _statusBuilder.Append("Client ");
                _statusBuilder.Append(state.OwnerClientId);
                if (state.IsOwner)
                    _statusBuilder.Append(" (나)");
                _statusBuilder.Append(": ");

                if (state.IsAlive)
                {
                    _statusBuilder.Append(state.Health);
                    _statusBuilder.Append('/');
                    _statusBuilder.Append(state.MaximumHealth);
                    _statusBuilder.Append(" HP");
                    if (state.IsServer && state.IsServerDamageImmune)
                    {
                        _statusBuilder.Append(" (무적 ");
                        _statusBuilder.Append(state.ServerRemainingImmunitySeconds.ToString("0.0"));
                        _statusBuilder.Append("s)");
                    }
                }
                else
                {
                    _statusBuilder.Append("0 HP / 사망");
                }

                _statusBuilder.AppendLine();
            }

            if (TryGetTeamAverage(out float exact, out int rounded, out int living))
            {
                _statusBuilder.Append("팀 평균 HP ");
                _statusBuilder.Append(exact.ToString("0.00"));
                _statusBuilder.Append(" → ");
                _statusBuilder.Append(rounded);
                _statusBuilder.Append(" / 생존 ");
                _statusBuilder.Append(living);
            }
            else
            {
                _statusBuilder.Append("팀 평균 HP - / 생존 0");
            }
        }

        private bool TryGetControllableLocalState(out SanityNetworkState state)
        {
            state = null;
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsServer || !TryGetLocalState(out state))
            {
                _lastStatus = "HP 제어 실패: Local Host의 플레이어가 필요합니다.";
                return false;
            }

            return true;
        }

        public bool TryGetLocalState(out SanityNetworkState state)
        {
            for (int i = 0; i < _states.Count; i++)
            {
                SanityNetworkState candidate = _states[i];
                if (candidate != null && candidate.IsSpawned && candidate.IsOwner)
                {
                    state = candidate;
                    return true;
                }
            }

            state = null;
            return false;
        }

        private static string TierLabel(GhostAttackTier tier) => tier switch
        {
            GhostAttackTier.Weak => "약한 공격",
            GhostAttackTier.Normal => "일반 공격",
            GhostAttackTier.Strong => "강한 공격",
            GhostAttackTier.Lethal => "치명적인 공격",
            _ => tier.ToString(),
        };
    }
}
