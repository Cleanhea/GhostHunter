using System;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Recovery;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Sanity
{
    /// <summary>
    /// 플레이어 개인 HP(0~100)와 생존 상태(Alive/Dead)를 서버에서 확정하고 모든 클라이언트에 복제한다
    /// (docs/project/death-system.md 0.2). 기존 Player 프리팹 GUID 호환을 위해 클래스명을 유지한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class SanityNetworkState : NetworkBehaviour
    {
        [SerializeField] private SanitySystemSettings _settings;

        private readonly NetworkVariable<int> _sanity = new(
            100,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> _isAlive = new(
            true,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private SanityState _serverState;
        private ISanityTeamService _teamService;
        private PlayerMotor _playerMotor;
        private MoleBurrowController _burrowController;
        private PlayerHeadlamp _headlamp;
        private PlayerLighter _lighter;

        public SanitySystemSettings Settings => _settings;
        public bool IsLocalOwner => IsSpawned && IsOwner;

        // HP 프로퍼티.
        public int Health => _sanity.Value;
        public int MinimumHealth => _settings != null ? _settings.MinimumHealth : 0;
        public int MaximumHealth => _settings != null ? _settings.MaximumHealth : 100;
        public bool IsAlive => _isAlive.Value;
        public float HealthRatio => MaximumHealth > MinimumHealth
            ? Mathf.Clamp01((float)(Health - MinimumHealth) / (MaximumHealth - MinimumHealth))
            : 0f;

        // 기존 호출부 호환 프로퍼티(HP와 생존 상태를 그대로 노출한다).
        public int Sanity => _sanity.Value;
        public int MinimumSanity => MinimumHealth;
        public int MaximumSanity => MaximumHealth;
        public bool HasSanity => _isAlive.Value;
        public bool IsCrouching => _playerMotor != null && _playerMotor.IsCrouching;

        /// <summary>
        /// 엎드려 있는지(player-controller.md). 귀신은 이 값을 <see cref="IsCrouching"/> 과 같이
        /// 소리 탐지 제외에 쓰고, 침대 밑 은신(<c>BedHideEvaluator</c>) 후보 판정에도 읽는다.
        /// </summary>
        public bool IsProne => _playerMotor != null && _playerMotor.IsProne;

        /// <summary>
        /// 굴착 스킬로 땅속에 <b>숨어</b> 있는지(두더지 스킬 시스템 기획서 §5.2). 귀신의 탐지 판정이
        /// 이 값을 보고 완전히 건너뛴다 — <see cref="IsCrouching"/> 과 같은 Owner-authoritative
        /// 패턴이라 서버에서도 신뢰할 수 있다.
        ///
        /// <para>땅굴 안에서 헤드라이트나 라이터를 켜 두면 숨은 것이 아니다(§5.2.1 ②, 라이터는 lighter-system.md) — 이 값이 false 가 되어 귀신은
        /// 땅 위에 서 있는 플레이어처럼 탐지·포획한다. 몸 숨기기·이름표처럼 "땅속에 있는가" 자체가 필요한 곳은
        /// <see cref="MoleBurrowController.IsBurrowed"/> 를 직접 읽는다.</para>
        /// </summary>
        public bool IsBurrowed => _burrowController != null && _burrowController.IsBurrowed
            && (_headlamp == null || !_headlamp.IsOn)
            && (_lighter == null || !_lighter.IsLit);

        /// <summary>HP 값이 바뀔 때 (previous, current)를 알린다.</summary>
        public event Action<int, int> HealthChanged;

        /// <summary>기존 호출부 호환 이벤트 — <see cref="HealthChanged"/>와 함께 발생한다.</summary>
        public event Action<int, int> SanityChanged;

        /// <summary>
        /// 생존 여부가 바뀔 때마다(사망·부활) 알린다. 관전 시스템(spectator-system.md)과 시체 생성(PlayerVisuals)이
        /// 이 이벤트로 진입·복귀를 판단한다.
        /// </summary>
        public event Action<bool> AliveStateChanged;

        /// <summary>
        /// 서버 전용 — 귀신 공격 판정이 성립해 생존한 채 피격됐다. 입 안 재물을 하나 뱉는다(theft-system.md §3.4).
        /// death-system.md §2.5에 따라 3초 무적 시간은 HP 감소에만 적용되므로, 새 공격 판정이 무적에 막혀도
        /// 이 이벤트는 호출한다. 사망(HP 0) 시에는 <see cref="AliveStateChanged"/>에서 전부 쏟는다.
        /// </summary>
        public event Action ServerGhostHit;

        private ILocalPlayerContext _localPlayer;

        private void Awake()
        {
            _playerMotor = GetComponent<PlayerMotor>();
            _burrowController = GetComponent<MoleBurrowController>();
            _headlamp = GetComponent<PlayerHeadlamp>();
            _lighter = GetComponent<PlayerLighter>();

            if (_settings != null)
                return;

            Debug.LogError($"{nameof(SanityNetworkState)}: HP 시스템 설정 에셋이 필요합니다.", this);
            enabled = false;
        }

        public override void OnNetworkSpawn()
        {
            _sanity.OnValueChanged += HandleHealthChanged;
            _isAlive.OnValueChanged += HandleAliveChanged;

            _teamService = Services.Get<ISanityTeamService>();

            if (IsServer)
            {
                _serverState = new SanityState(_settings);
                PublishServerState();
            }

            _teamService.Register(this);

            if (IsOwner)
            {
                _localPlayer = Services.Get<ILocalPlayerContext>();
                _localPlayer.Register(this);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_teamService != null)
                _teamService.Unregister(this);

            _localPlayer?.Unregister(this);
            _localPlayer = null;

            _sanity.OnValueChanged -= HandleHealthChanged;
            _isAlive.OnValueChanged -= HandleAliveChanged;
            _teamService = null;
            _serverState = null;
        }

        /// <summary>스테이지 시작 시 HP(100)·생존·무적 기록을 초기화한다.</summary>
        public bool ServerResetForStage()
        {
            if (!CanMutateOnServer() || (_teamService != null && _teamService.IsTeamWiped))
                return false;

            _serverState.ResetForStage();
            PublishServerState();
            return true;
        }

        /// <summary>
        /// 서버 전용 — 귀신 공격 등급(<see cref="GhostAttackTier"/>)에 따라 HP를 감소시킨다(death-system.md §2.2~§3).
        /// HP가 0이 되면 즉시 Dead 상태로 전환(죽음 처리 1번)하고 전멸을 평가한다.
        /// </summary>
        public HealthDamageResult ServerApplyAttackDamage(
            GhostAttackTier tier,
            ulong attackInstanceId = 0,
            float attackAnimationDuration = 0f)
        {
            if (!CanMutateOnServer() || _settings == null)
                return HealthDamageResult.Ignored;

            return ServerApplyDamage(_settings.GetAttackDamage(tier), attackInstanceId, attackAnimationDuration);
        }

        /// <summary>
        /// 서버 전용 — 지정 피해량만큼 HP를 감소시킨다(death-system.md §2.2~§3).
        /// 중복 공격 판정 ID·공격 애니메이션 중·종료 후 3초 무적(및 부활 보호)을 검사한다.
        /// </summary>
        public HealthDamageResult ServerApplyDamage(
            int damage,
            ulong attackInstanceId = 0,
            float attackAnimationDuration = 0f)
        {
            if (!CanMutateOnServer())
                return HealthDamageResult.Ignored;

            HealthDamageResult result = _serverState.ApplyAttackDamage(
                damage,
                Time.timeAsDouble,
                attackInstanceId,
                attackAnimationDuration);

            switch (result)
            {
                case HealthDamageResult.Damaged:
                    _sanity.Value = _serverState.Value;
                    ServerGhostHit?.Invoke();
                    break;

                case HealthDamageResult.Killed:
                    // death-system.md §4 1번: 사망 판정 즉시 Dead 상태 전환 후 전멸 평가.
                    PublishServerState();
                    _teamService?.ServerEvaluateTeamWipe();
                    break;

                case HealthDamageResult.BlockedImmune:
                    // death-system.md §2.5: 무적 시간은 HP 감소에만 적용된다.
                    ServerGhostHit?.Invoke();
                    break;
            }

            return result;
        }

        /// <summary>
        /// 서버 전용 — 지정된 HP 회복 수단을 통해 회복한다(death-system.md §2.4).
        /// Dead 상태에서는 회복 불가이며 최대 HP(100)를 초과하지 않는다.
        /// </summary>
        public bool ServerHeal(int amount)
        {
            if (!CanMutateOnServer() || !_serverState.Heal(amount))
                return false;

            _sanity.Value = _serverState.Value;
            return true;
        }

        /// <summary>기존 호출부 호환 별칭 — <see cref="ServerHeal"/>과 동일하다.</summary>
        public bool ServerRestoreSanity(int amount) => ServerHeal(amount);

        /// <summary>디버그 HUD 슬라이더 전용: 생존 플레이어의 HP를 지정 값으로 즉시 맞춘다(0이면 사망 처리).</summary>
        public bool ServerSetHealth(int value)
        {
            if (!CanMutateOnServer() || !_serverState.SetTo(value))
                return false;

            bool died = !_serverState.IsAlive;
            PublishServerState();
            if (died)
                _teamService?.ServerEvaluateTeamWipe();
            return true;
        }

        /// <summary>기존 호출부 호환 별칭 — <see cref="ServerSetHealth"/>와 동일하다.</summary>
        public bool ServerSetSanity(int value) => ServerSetHealth(value);

        /// <summary>서버 전용 — 현재 HP 피해 무적(공격 종료 후 3초 무적·공격 애니 중·부활 3초 보호) 중인가.</summary>
        public bool IsServerDamageImmune => _serverState != null && _serverState.IsDamageImmune(Time.timeAsDouble);

        /// <summary>기존 호출부 호환 별칭 — <see cref="IsServerDamageImmune"/>와 동일하다.</summary>
        public bool IsServerProtected => IsServerDamageImmune;

        /// <summary>서버 전용 — 남은 무적 시간(초).</summary>
        public float ServerRemainingImmunitySeconds =>
            _serverState != null ? _serverState.RemainingImmunitySeconds(Time.timeAsDouble) : 0f;

        /// <summary>부활 의식 직후 보호(revival-system.md §8 — 3초). 이 동안 HP 피해와 강제 사망을 차단한다.</summary>
        public void ServerGrantProtection(float seconds)
        {
            if (CanMutateOnServer())
                _serverState.GrantProtection(Time.timeAsDouble, seconds);
        }

        /// <summary>서버 전용 — 강제 사망(디버그 등). 보호 중이면 거절하고, 아니면 HP 0 + Dead 상태로 전환한다.</summary>
        public bool ServerMarkDead()
        {
            if (!CanMutateOnServer() || IsServerDamageImmune || !_serverState.MarkDead())
                return false;

            PublishServerState();
            _teamService?.ServerEvaluateTeamWipe();
            return true;
        }

        /// <summary>사망한 플레이어를 시작 HP(100)로 부활시킨다.</summary>
        public bool ServerRevive()
        {
            int restore = _settings != null ? _settings.StartingHealth : 100;
            return ServerRevive(restore);
        }

        /// <summary>사망한 플레이어를 지정된 HP(정상 100 / 폐급 50)로 부활시킨다.</summary>
        public bool ServerRevive(int restoreHealth)
        {
            if (!CanMutateOnServer()
                || (_teamService != null && _teamService.IsTeamWiped)
                || !_serverState.Revive(restoreHealth))
                return false;

            PublishServerState();
            return true;
        }

        /// <summary>서버 전용 — 호스트 이전 스냅샷의 HP와 생존 상태를 복원한다.</summary>
        public void ServerRestoreStageState(StageRecoverySnapshot.PlayerState snapshot)
        {
            if (!CanMutateOnServer())
                return;
            _serverState.RestoreSnapshot(new SanityState.Snapshot(snapshot.Sanity, snapshot.Alive));
            PublishServerState();
        }

        public void CaptureStageState(ref StageRecoverySnapshot.PlayerState snapshot)
        {
            if (IsServer && _serverState != null)
            {
                SanityState.Snapshot state = _serverState.CaptureSnapshot();
                snapshot.Sanity = state.Value;
                snapshot.Alive = state.IsAlive;
                snapshot.WitnessedCorpses = state.WitnessedCorpses;
            }
            else
            {
                snapshot.Sanity = _sanity.Value;
                snapshot.Alive = _isAlive.Value;
            }
        }

        /// <summary>Result 씬을 열기 전에 모든 피어에 전멸 집계를 보낸다.</summary>
        public void ServerBroadcastStageFailure(int deadCount)
        {
            if (IsSpawned && IsServer)
                RecordStageFailureRpc(deadCount);
        }

        /// <summary>정상 종료 결과를 Result 씬 전환 전에 모든 피어에 전달한다.</summary>
        public void ServerBroadcastStageSettlement(StageSettlementRecord record)
        {
            if (IsSpawned && IsServer)
                RecordStageSettlementRpc(record.DeliveredFurniture, record.TargetFurniture,
                    record.CleaningPercent, record.Survivors, record.Missing, record.Dead,
                    record.TeamWiped, record.StolenMoney);
        }

        [Rpc(SendTo.Everyone)]
        private void RecordStageSettlementRpc(int deliveredFurniture, int targetFurniture,
            int cleaningPercent, int survivors, int missing, int dead, bool teamWiped, int stolenMoney)
        {
            if (Services.TryGet(out ISceneFlow sceneFlow))
                sceneFlow.RecordStageSettlement(new StageSettlementRecord(deliveredFurniture,
                    targetFurniture, cleaningPercent, survivors, missing, dead, teamWiped, stolenMoney));
        }

        [Rpc(SendTo.Everyone)]
        private void RecordStageFailureRpc(int deadCount)
        {
            if (Services.TryGet(out ISceneFlow sceneFlow))
                sceneFlow.RecordStageFailure(deadCount);
        }

        private bool CanMutateOnServer()
        {
            return IsSpawned && IsServer && _serverState != null;
        }

        private void PublishServerState()
        {
            _sanity.Value = _serverState.Value;
            _isAlive.Value = _serverState.IsAlive;
        }

        private void HandleHealthChanged(int previous, int current)
        {
            HealthChanged?.Invoke(previous, current);
            SanityChanged?.Invoke(previous, current);
        }

        private void HandleAliveChanged(bool previous, bool current)
        {
            if (previous != current)
                AliveStateChanged?.Invoke(current);
        }
    }
}
