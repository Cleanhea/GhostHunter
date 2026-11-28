using GhostHunter.Gameplay.Sanity;
using NUnit.Framework;
using UnityEngine;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 플레이어 HP 시스템(docs/project/death-system.md 0.2)의 범위, 공격 등급별 피해량,
    /// 중복 피해 방지·3초 무적, 회복, 사망·부활, 팀 평균 반올림을 검증한다.
    /// </summary>
    public sealed class SanityStateTests
    {
        private SanitySystemSettings _settings;
        private SanityState _state;

        [SetUp]
        public void SetUp()
        {
            _settings = ScriptableObject.CreateInstance<SanitySystemSettings>();
            _state = new SanityState(_settings);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_settings);
            _settings = null;
            _state = null;
        }

        [Test]
        public void 스테이지_시작_HP는_100이고_생존_상태다()
        {
            Assert.AreEqual(100, _state.Value);
            Assert.IsTrue(_state.IsAlive);
            Assert.IsFalse(_state.IsDamageImmune(0d));
        }

        [TestCase(GhostAttackTier.Weak, 20)]
        [TestCase(GhostAttackTier.Normal, 35)]
        [TestCase(GhostAttackTier.Strong, 50)]
        [TestCase(GhostAttackTier.Lethal, 75)]
        public void 공격_등급별_피해량이_기획표와_일치한다(GhostAttackTier tier, int expectedDamage)
        {
            Assert.AreEqual(expectedDamage, _settings.GetAttackDamage(tier));

            HealthDamageResult result = _state.ApplyAttack(tier, 10d, attackInstanceId: 1);
            Assert.AreEqual(HealthDamageResult.Damaged, result);
            Assert.AreEqual(100 - expectedDamage, _state.Value);
            Assert.IsTrue(_state.IsAlive);
        }

        [Test]
        public void 일반_공격_3회_피격_시_사망하고_초과_피해는_0으로_처리한다()
        {
            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Normal, 10d, 1));
            Assert.AreEqual(65, _state.Value);
            Assert.IsTrue(_state.IsAlive);

            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Normal, 14d, 2));
            Assert.AreEqual(30, _state.Value);
            Assert.IsTrue(_state.IsAlive);

            Assert.AreEqual(HealthDamageResult.Killed, _state.ApplyAttack(GhostAttackTier.Normal, 18d, 3));
            Assert.AreEqual(0, _state.Value);
            Assert.IsFalse(_state.IsAlive);
        }

        [Test]
        public void 강한_공격_2회_피격_시_사망한다()
        {
            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Strong, 10d, 1));
            Assert.AreEqual(50, _state.Value);
            Assert.IsTrue(_state.IsAlive);

            Assert.AreEqual(HealthDamageResult.Killed, _state.ApplyAttack(GhostAttackTier.Strong, 14d, 2));
            Assert.AreEqual(0, _state.Value);
            Assert.IsFalse(_state.IsAlive);
        }

        [Test]
        public void 치명적_공격은_75_감소하고_남은_HP보다_크면_0으로_사망한다()
        {
            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Lethal, 10d, 1));
            Assert.AreEqual(25, _state.Value);
            Assert.IsTrue(_state.IsAlive);

            Assert.AreEqual(HealthDamageResult.Killed, _state.ApplyAttack(GhostAttackTier.Lethal, 14d, 2));
            Assert.AreEqual(0, _state.Value);
            Assert.IsFalse(_state.IsAlive);
        }

        [Test]
        public void 같은_공격_판정_ID는_무적이_끝나도_1회만_적용된다()
        {
            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Normal, 10d, 42));
            Assert.AreEqual(65, _state.Value);

            // 무적 시간(3초)이 한참 지난 뒤 같은 판정 ID가 다시 들어와도 무시한다.
            Assert.AreEqual(HealthDamageResult.BlockedDuplicate, _state.ApplyAttack(GhostAttackTier.Normal, 25d, 42));
            Assert.AreEqual(65, _state.Value);
        }

        [Test]
        public void 공격_애니메이션_중과_종료_후_3초간_HP_피해_무적이_적용된다()
        {
            // t=10s에 애니메이션 0.5초짜리 공격 → 10.5s까지 애니메이션, 13.5s까지 3초 무적.
            Assert.AreEqual(
                HealthDamageResult.Damaged,
                _state.ApplyAttack(GhostAttackTier.Weak, 10d, attackInstanceId: 1, attackAnimationDuration: 0.5f));
            Assert.AreEqual(80, _state.Value);
            Assert.IsTrue(_state.IsDamageImmune(10.2d));
            Assert.IsTrue(_state.IsDamageImmune(13.49d));
            Assert.AreEqual(HealthDamageResult.BlockedImmune, _state.ApplyAttack(GhostAttackTier.Normal, 10.2d, 2));
            Assert.AreEqual(HealthDamageResult.BlockedImmune, _state.ApplyAttack(GhostAttackTier.Normal, 13.49d, 3));
            Assert.AreEqual(80, _state.Value);

            // 13.5s 이후에는 새 공격 피해가 다시 적용된다.
            Assert.IsFalse(_state.IsDamageImmune(13.5d));
            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Weak, 13.5d, 4));
            Assert.AreEqual(60, _state.Value);
        }

        [Test]
        public void 부활_보호_시간_동안_HP_피해가_차단된다()
        {
            _state.GrantProtection(20d, 3f);
            Assert.IsTrue(_state.IsDamageImmune(22.9d));
            Assert.AreEqual(HealthDamageResult.BlockedImmune, _state.ApplyAttack(GhostAttackTier.Lethal, 22.9d, 1));
            Assert.AreEqual(100, _state.Value);

            Assert.IsFalse(_state.IsDamageImmune(23.0d));
            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Weak, 23.0d, 2));
            Assert.AreEqual(80, _state.Value);
        }

        [Test]
        public void HP_회복은_100을_초과하지_않고_사망_중에는_불가하다()
        {
            _state.ApplyAttack(GhostAttackTier.Normal, 10d, 1); // 65
            Assert.IsTrue(_state.Heal(20));
            Assert.AreEqual(85, _state.Value);

            Assert.IsTrue(_state.Heal(50));
            Assert.AreEqual(100, _state.Value);
            Assert.IsFalse(_state.Heal(10));

            Assert.IsTrue(_state.MarkDead());
            Assert.AreEqual(0, _state.Value);
            Assert.IsFalse(_state.Heal(50));
            Assert.AreEqual(0, _state.Value);
        }

        [Test]
        public void 디버그_HP_설정은_범위를_Clamp하고_0이면_사망_처리한다()
        {
            Assert.IsTrue(_state.SetTo(42));
            Assert.AreEqual(42, _state.Value);
            Assert.IsTrue(_state.IsAlive);

            Assert.IsTrue(_state.SetTo(999));
            Assert.AreEqual(_settings.MaximumHealth, _state.Value);

            Assert.IsTrue(_state.SetTo(-5));
            Assert.AreEqual(0, _state.Value);
            Assert.IsFalse(_state.IsAlive);

            Assert.IsFalse(_state.SetTo(90), "사망 상태에서는 디버그 HP 설정을 무시한다.");
            Assert.AreEqual(0, _state.Value);
        }

        [Test]
        public void 사망_시_HP는_0이_되고_추가_공격은_무시된다()
        {
            Assert.IsTrue(_state.MarkDead());
            Assert.AreEqual(0, _state.Value);
            Assert.IsFalse(_state.IsAlive);

            Assert.AreEqual(HealthDamageResult.IgnoredDead, _state.ApplyAttack(GhostAttackTier.Lethal, 10d, 1));
            Assert.IsFalse(_state.MarkDead());
        }

        [Test]
        public void 부활은_사망_상태에서만_적용되며_지정_HP로_회복한다()
        {
            Assert.IsFalse(_state.Revive(100), "생존 중에는 부활이 적용되지 않는다.");

            Assert.IsTrue(_state.MarkDead());
            Assert.IsTrue(_state.Revive(50));
            Assert.IsTrue(_state.IsAlive);
            Assert.AreEqual(50, _state.Value);
            Assert.IsFalse(_state.Revive(100), "이미 생존 상태면 다시 부활하지 않는다.");

            Assert.IsTrue(_state.MarkDead());
            Assert.IsTrue(_state.Revive(100));
            Assert.AreEqual(100, _state.Value);
        }

        [Test]
        public void 스냅샷은_HP와_생존_상태를_보존한다()
        {
            _state.ApplyAttack(GhostAttackTier.Normal, 10d, 1); // 65
            SanityState.Snapshot aliveSnapshot = _state.CaptureSnapshot();

            var restoredAlive = new SanityState(_settings);
            restoredAlive.RestoreSnapshot(aliveSnapshot);
            Assert.AreEqual(65, restoredAlive.Value);
            Assert.IsTrue(restoredAlive.IsAlive);

            _state.MarkDead();
            SanityState.Snapshot deadSnapshot = _state.CaptureSnapshot();
            var restoredDead = new SanityState(_settings);
            restoredDead.RestoreSnapshot(deadSnapshot);
            Assert.AreEqual(0, restoredDead.Value);
            Assert.IsFalse(restoredDead.IsAlive);
        }

        [Test]
        public void 스테이지_리셋은_HP_100과_생존과_무적과_판정_기록을_초기화한다()
        {
            _state.ApplyAttack(GhostAttackTier.Normal, 10d, 7);
            _state.MarkDead();

            _state.ResetForStage();
            Assert.AreEqual(100, _state.Value);
            Assert.IsTrue(_state.IsAlive);
            Assert.IsFalse(_state.IsDamageImmune(10d));
            Assert.AreEqual(HealthDamageResult.Damaged, _state.ApplyAttack(GhostAttackTier.Weak, 10d, 7));
            Assert.AreEqual(80, _state.Value);
        }

        [TestCase(199, 2, 100)]
        [TestCase(201, 4, 50)]
        [TestCase(202, 4, 51)]
        public void 팀_평균은_소수점_첫째_자리에서_일반_반올림한다(
            int total,
            int livingPlayers,
            int expected)
        {
            Assert.AreEqual(
                expected,
                SanityMath.RoundTeamAverage(total, livingPlayers));
        }
    }
}
