using GhostHunter.Gameplay.Ghost;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Theft;
using NUnit.Framework;
using UnityEngine;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 2026-12-11 사용자 확정 — 재물 정산 가치 = 원가 × 내구도%(theft-system.md TH-Q9), 귀신별 공격 조건 틀(ghost-system.md G-15).
    /// </summary>
    public sealed class TheftDurabilityAndGhostTriggerTests
    {
        [TestCase(10, 100, 10)]
        [TestCase(10, 70, 7)]
        [TestCase(10, 95, 10)]   // 9.5 → 10 (0.5 에서 올림)
        [TestCase(10, 94, 9)]
        [TestCase(5, 50, 3)]     // 2.5 → 3
        [TestCase(2, 10, 0)]     // 0.2 → 0
        [TestCase(10, 0, 0)]
        [TestCase(10, 150, 10)]  // 0~100 으로 자른다
        [TestCase(10, -5, 0)]
        [TestCase(0, 100, 0)]
        public void 정산_가치는_원가에_내구도_비율을_곱한다(int price, int durability, int expected)
        {
            Assert.AreEqual(expected, LootRules.DurabilityScaledPrice(price, durability));
        }

        [Test]
        public void 귀중품_내구도는_깎이면_가치가_줄고_0_아래로_내려가지_않는다()
        {
            var go = new GameObject("Valuable");
            try
            {
                go.AddComponent<BoxCollider>();
                Valuable valuable = go.AddComponent<Valuable>();
                Assert.AreEqual(100, valuable.Durability);
                Assert.AreEqual(valuable.Price, valuable.CurrentValue);

                Assert.AreEqual(10, valuable.ApplyDamage(10));
                Assert.AreEqual(90, valuable.Durability);
                Assert.AreEqual(LootRules.DurabilityScaledPrice(valuable.Price, 90), valuable.CurrentValue);

                Assert.AreEqual(90, valuable.ApplyDamage(500));
                Assert.AreEqual(0, valuable.Durability);
                Assert.AreEqual(0, valuable.CurrentValue);
                Assert.AreEqual(0, valuable.ApplyDamage(10));

                valuable.SetDurability(40);
                Assert.AreEqual(40, valuable.Durability, "클라이언트는 서버가 알려 준 내구도로 맞춘다.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 귀신_공격_조건은_기본이_공통이다()
        {
            var settings = ScriptableObject.CreateInstance<GhostPrototypeSettings>();
            var dino = ScriptableObject.CreateInstance<GhostDinoSettings>();
            var inker = ScriptableObject.CreateInstance<GhostInkerSettings>();
            try
            {
                Assert.AreEqual(GhostAttackTriggerMode.Common, settings.AttackTriggerMode);
                Assert.AreEqual(GhostAttackTriggerMode.Common, dino.AttackTriggerMode);
                Assert.AreEqual(GhostAttackTriggerMode.Common, inker.AttackTriggerMode);
            }
            finally
            {
                Object.DestroyImmediate(settings);
                Object.DestroyImmediate(dino);
                Object.DestroyImmediate(inker);
            }
        }

        [Test]
        public void 특수_조건만_쓰는_귀신은_공통_조건으로_어택하지_않고_특수_어택은_연다()
        {
            var settings = ScriptableObject.CreateInstance<GhostPrototypeSettings>();
            try
            {
                var machine = new GhostStateMachine(settings, () => 0d) { CommonTriggersEnabled = false };
                // HP 0·청소 100%·확률 통과여도 공통 조건이 꺼져 있으면 활동에 머문다.
                Assert.AreEqual(GhostPhase.Active, machine.Tick(30f, 0, true, 100));
                Assert.IsTrue(machine.ForceSpecialAttack(), "특수 조건은 공통 조건과 상관없이 경고를 연다.");
                Assert.AreEqual(GhostPhase.Warning, machine.Phase);

                var common = new GhostStateMachine(settings, () => 0d);
                Assert.AreEqual(GhostPhase.Warning, common.Tick(0.1f, 0, true, 100), "공통 조건은 그대로 동작한다.");
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void 밀치기_귀신_기절과_억지_뱉기_내구도_손실_기본값()
        {
            var settings = ScriptableObject.CreateInstance<MouthCarrySettings>();
            try
            {
                Assert.AreEqual(10, settings.HitSpitDurabilityLoss);
                Assert.Greater(settings.GhostStunSeconds, 0f);
                Assert.Greater(settings.GhostBatStunSeconds, settings.GhostStunSeconds, "배트가 더 오래 기절시킨다.");
                Assert.Greater(settings.GhostBatShoveDistance, settings.GhostShoveDistance, "배트가 더 멀리 민다.");
                Assert.Greater(settings.GhostStunCooldown, 0f, "연타로 묶어 두지 못하게 재기절 대기가 있다.");
                Assert.Greater(settings.FurnitureShoveSpeed, 0f);
                Assert.AreEqual(100, settings.CorpseCapacity, "시체는 입을 가득 채운다.");
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }
    }
}
