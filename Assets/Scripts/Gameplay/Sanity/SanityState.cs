using System;
using System.Collections.Generic;
using UnityEngine;

namespace GhostHunter.Gameplay.Sanity
{
    /// <summary>
    /// 플레이어 개인 HP, 공격 피해량 적용, 중복 피해 방지(판정 1회·공격 애니메이션 중·종료 후 3초 무적),
    /// 회복 제한 및 0 도달 사망을 순수 C#으로 계산한다(docs/project/death-system.md 0.2).
    /// </summary>
    internal sealed class SanityState
    {
        internal readonly struct Snapshot
        {
            internal readonly int Value;
            internal readonly bool IsAlive;
            internal readonly ulong[] WitnessedCorpses;

            internal Snapshot(int value, bool isAlive, ulong[] witnessedCorpses = null)
            {
                Value = value;
                IsAlive = isAlive;
                WitnessedCorpses = witnessedCorpses ?? Array.Empty<ulong>();
            }
        }

        private const int MaxTrackedAttackIds = 64;

        private readonly SanitySystemSettings _settings;
        private readonly HashSet<ulong> _handledAttackIds = new();
        private readonly Queue<ulong> _handledAttackOrder = new();

        private double _attackAnimationUntil = double.NegativeInfinity;
        private double _damageImmuneUntil = double.NegativeInfinity;

        public int Value { get; private set; }
        public bool IsAlive { get; private set; }

        public SanityState(SanitySystemSettings settings)
        {
            _settings = settings != null
                ? settings
                : throw new ArgumentNullException(nameof(settings));

            ResetForStage();
        }

        public void ResetForStage()
        {
            Value = _settings.StartingHealth;
            IsAlive = true;
            ClearImmunityAndAttacks();
        }

        internal Snapshot CaptureSnapshot()
        {
            return new Snapshot(Value, IsAlive, Array.Empty<ulong>());
        }

        internal void RestoreSnapshot(Snapshot snapshot)
        {
            Value = Mathf.Clamp(snapshot.Value, _settings.MinimumHealth, _settings.MaximumHealth);
            IsAlive = snapshot.IsAlive && Value > _settings.MinimumHealth;
            if (!IsAlive)
                Value = _settings.MinimumHealth;
            ClearImmunityAndAttacks();
        }

        /// <summary>지정 시각에 HP 피해 면역(공격 애니메이션 진행 중 또는 종료 후 3초 무적·부활 보호)인지 반환한다.</summary>
        public bool IsDamageImmune(double now)
        {
            return now < _attackAnimationUntil || now < _damageImmuneUntil;
        }

        /// <summary>남은 HP 피해 무적 시간(초).</summary>
        public float RemainingImmunitySeconds(double now)
        {
            double until = Math.Max(_attackAnimationUntil, _damageImmuneUntil);
            return until > now ? (float)(until - now) : 0f;
        }

        /// <summary>부활 직후 보호 등 외부 HP 피해·사망 면역을 부여한다.</summary>
        public void GrantProtection(double now, float seconds)
        {
            if (seconds <= 0f)
                return;

            double until = now + seconds;
            if (until > _damageImmuneUntil)
                _damageImmuneUntil = until;
        }

        /// <summary>공격 등급에 따른 HP 피해를 적용한다.</summary>
        public HealthDamageResult ApplyAttack(
            GhostAttackTier tier,
            double now,
            ulong attackInstanceId = 0,
            float attackAnimationDuration = 0f)
        {
            return ApplyAttackDamage(_settings.GetAttackDamage(tier), now, attackInstanceId, attackAnimationDuration);
        }

        /// <summary>
        /// 귀신 공격 피해를 적용한다(death-system.md §2.2 · §2.5 · §3).
        /// 하나의 공격 판정당 1회만 적용하고, 공격 애니메이션 중·종료 후 무적 시간 동안은 HP 감소를 막는다.
        /// HP가 0 이하가 되면 0으로 처리하고 즉시 <see cref="IsAlive"/>를 false로 전환한다.
        /// </summary>
        public HealthDamageResult ApplyAttackDamage(
            int damage,
            double now,
            ulong attackInstanceId = 0,
            float attackAnimationDuration = 0f)
        {
            if (!IsAlive)
                return HealthDamageResult.IgnoredDead;
            if (damage <= 0)
                return HealthDamageResult.Ignored;

            if (attackInstanceId != 0 && _handledAttackIds.Contains(attackInstanceId))
                return HealthDamageResult.BlockedDuplicate;

            if (IsDamageImmune(now))
                return HealthDamageResult.BlockedImmune;

            if (attackInstanceId != 0)
                TrackAttackId(attackInstanceId);

            int next = Mathf.Clamp(Value - damage, _settings.MinimumHealth, _settings.MaximumHealth);
            Value = next;

            float anim = Mathf.Max(0f, attackAnimationDuration);
            double animEnd = now + anim;
            if (animEnd > _attackAnimationUntil)
                _attackAnimationUntil = animEnd;

            double immuneEnd = animEnd + _settings.PostAttackInvulnerabilitySeconds;
            if (immuneEnd > _damageImmuneUntil)
                _damageImmuneUntil = immuneEnd;

            if (Value <= _settings.MinimumHealth)
            {
                Value = _settings.MinimumHealth;
                IsAlive = false;
                return HealthDamageResult.Killed;
            }

            return HealthDamageResult.Damaged;
        }

        /// <summary>
        /// 지정된 회복 수단으로 HP를 회복한다(death-system.md §2.4).
        /// Dead 상태에서는 회복 불가이며 최대 HP(100)를 초과할 수 없다.
        /// </summary>
        public bool Heal(int amount)
        {
            if (!IsAlive || amount <= 0)
                return false;

            return SetValue(Value + amount);
        }

        /// <summary>기존 호출부 호환 별칭 — <see cref="Heal"/>과 동일하다.</summary>
        public bool Restore(int amount) => Heal(amount);

        /// <summary>
        /// 디버그 HUD 전용: 생존 플레이어의 HP를 지정 값으로 즉시 맞춘다(0~100 Clamp).
        /// 0으로 맞추면 death-system.md §2.1 규칙대로 즉시 사망 상태가 된다.
        /// </summary>
        public bool SetTo(int value)
        {
            if (!IsAlive)
                return false;

            int clamped = Mathf.Clamp(value, _settings.MinimumHealth, _settings.MaximumHealth);
            Value = clamped;
            if (Value <= _settings.MinimumHealth)
                IsAlive = false;
            return true;
        }

        /// <summary>강제 사망 처리(디버그 등). HP를 0으로 만들고 Dead 상태로 전환한다.</summary>
        public bool MarkDead()
        {
            if (!IsAlive)
                return false;

            Value = _settings.MinimumHealth;
            IsAlive = false;
            return true;
        }

        /// <summary>사망한 플레이어를 기본 시작 HP(100)로 부활시킨다.</summary>
        public bool Revive() => Revive(_settings.StartingHealth);

        /// <summary>
        /// 사망한 플레이어를 지정된 HP(정상 100 / 폐급 50 등)로 부활시킨다(revival-system.md · death-system.md §2.4).
        /// 부활 HP는 최소 1 이상, 최대 HP 이하로 제한한다.
        /// </summary>
        public bool Revive(int restoreHealth)
        {
            if (IsAlive)
                return false;

            int minAlive = _settings.MinimumHealth + 1;
            Value = Mathf.Clamp(restoreHealth, minAlive, _settings.MaximumHealth);
            IsAlive = true;
            ClearImmunityAndAttacks();
            return true;
        }

        private bool SetValue(int value)
        {
            int clamped = Mathf.Clamp(value, _settings.MinimumHealth, _settings.MaximumHealth);
            if (Value == clamped)
                return false;

            Value = clamped;
            return true;
        }

        private void TrackAttackId(ulong attackInstanceId)
        {
            _handledAttackIds.Add(attackInstanceId);
            _handledAttackOrder.Enqueue(attackInstanceId);
            while (_handledAttackOrder.Count > MaxTrackedAttackIds)
                _handledAttackIds.Remove(_handledAttackOrder.Dequeue());
        }

        private void ClearImmunityAndAttacks()
        {
            _attackAnimationUntil = double.NegativeInfinity;
            _damageImmuneUntil = double.NegativeInfinity;
            _handledAttackIds.Clear();
            _handledAttackOrder.Clear();
        }
    }
}
