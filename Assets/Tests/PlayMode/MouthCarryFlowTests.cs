using System.Collections;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Loot;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 호스트 세션에서 입 운반(물기·뱉기·끌기)을 서버 판정 그대로 검사한다 → docs/project/theft-system.md §3.
    /// 토대의 가구는 1m 정육면체라 자동 용량(250)이 최대 용량(100)을 넘어 끌기 대상이다. 입에 넣는 경우는 그 가구에
    /// 점유 용량·운반 방식을 직접 지정해 만든다(가구마다 지정, 사용자 결정 2026-11-27).
    /// </summary>
    public sealed class MouthCarryFlowTests : NetworkFurnitureFixture
    {
        private GameObject _ground;

        [UnitySetUp]
        public IEnumerator SetUpGround()
        {
            _ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _ground.name = "TestGround";
            _ground.transform.position = new Vector3(0f, 0f, 0f);
            _ground.transform.localScale = new Vector3(40f, 1f, 40f);
            HostPlayer.position = new Vector3(0f, 0.5f, 1.5f);
            yield return null;
        }

        [TearDown]
        public void TearDownGround()
        {
            if (_ground != null)
                Object.DestroyImmediate(_ground);
        }

        private Vector3 Eye => HostPlayer.position + Vector3.up * 1.2f;

        /// <summary>가구 하나를 스폰하고 이 가구에만 운반 방식·용량·무게를 지정한다.</summary>
        private FurnitureGrabTarget Spawn(Vector3? position = null, int capacity = 0, int weight = -1,
            LootCarryMode mode = LootCarryMode.Auto)
        {
            FurnitureGrabTarget target = SpawnFurniture();
            if (position.HasValue)
                target.transform.position = position.Value;
            SetPrivateField(target, "_mouthCapacity", capacity);
            SetPrivateField(target, "_weight", weight);
            SetPrivateField(target, "_carryMode", mode);
            return target;
        }

        /// <summary>끄는 가구의 문 점(서버 관절 앵커)과 운반자 입 사이 거리.</summary>
        private float GripToMouth(FurnitureGrabTarget target)
        {
            var joint = target.GetComponent<ConfigurableJoint>();
            Assert.IsNotNull(joint, "끄는 동안 입에 매다는 관절이 있어야 한다");
            return Vector3.Distance(target.transform.TransformPoint(joint.anchor), HostMouth.MouthAnchor);
        }

        private BiteDecision? Bite(FurnitureGrabTarget target)
            => HostMouth.ServerTryBite(LootKind.Furniture, target.NetworkObjectId, Eye,
                (target.transform.position - Eye).normalized);

        [UnityTest]
        public IEnumerator 작은_가구는_입_안에_들어가_숨고_용량과_무게가_쌓인다()
        {
            FurnitureGrabTarget target = Spawn(capacity: 20, weight: 5);
            yield return null;

            Assert.AreEqual(BiteDecision.Swallow, Bite(target));
            Assert.AreEqual(FurnitureState.InMouth, target.State);
            Assert.AreEqual(HostClientId, target.Carrier);
            Assert.IsTrue(target.GetComponent<Renderer>().forceRenderingOff, "입 안 가구는 숨는다");
            Assert.IsFalse(target.GetComponent<Collider>().enabled);
            Assert.AreEqual(20, HostMouth.UsedCapacity);
            Assert.AreEqual(5, HostMouth.TotalWeight);
            Assert.AreEqual(0.85f, HostMouth.SpeedMultiplier, 0.0001f, "무게 5점 → 15% 감속");
            Assert.AreEqual(0, HostMouth.CheekStage);
            Assert.IsTrue(target.HasBeenCarried);
            Assert.IsNull(Bite(target), "입 안 가구는 다시 물 수 없다");
        }

        [UnityTest]
        public IEnumerator 남은_용량이_모자라면_공간_부족이고_재물은_제자리에_남는다()
        {
            FurnitureGrabTarget first = Spawn(capacity: 60);
            FurnitureGrabTarget second = Spawn(new Vector3(1.6f, 1f, 2.5f), capacity: 60);
            yield return null;

            Assert.AreEqual(BiteDecision.Swallow, Bite(first));
            Assert.AreEqual(2, HostMouth.CheekStage, "60 → 양쪽 볼");
            Assert.AreEqual(BiteDecision.NoSpace, Bite(second));
            Assert.AreEqual(FurnitureState.Idle, second.State, "공간이 모자라면 끌기로 바뀌지 않고 제자리에 남는다");
            Assert.AreEqual(60, HostMouth.UsedCapacity);
        }

        [UnityTest]
        public IEnumerator 뱉으면_눈앞에_나와_바닥_가구로_돌아간다()
        {
            FurnitureGrabTarget target = Spawn(capacity: 20);
            yield return null;
            Assert.AreEqual(BiteDecision.Swallow, Bite(target));

            Assert.IsTrue(HostMouth.ServerSpitOne(Eye, Vector3.forward));
            Assert.AreEqual(FurnitureState.Idle, target.State);
            Assert.AreEqual(0, HostMouth.ItemCount);
            Assert.IsFalse(target.GetComponent<Renderer>().forceRenderingOff);
            Assert.IsTrue(target.GetComponent<Collider>().enabled);
            Rigidbody body = target.GetComponent<Rigidbody>();
            Assert.IsFalse(body.isKinematic);
            Assert.Greater(body.linearVelocity.z, 0f, "앞으로 뱉어야 한다");
            Assert.AreEqual(HostClientId, target.LastCarrierClientId, "반출 정산을 받을 사람");
            Assert.IsFalse(HostMouth.ServerSpitOne(Eye, Vector3.forward), "빈 입은 뱉을 게 없다");
            yield return null;
        }

        [UnityTest]
        public IEnumerator 큰_가구는_물고_끌며_끄는_동안은_새로_물_수_없고_R은_끄는_것부터_놓는다()
        {
            FurnitureGrabTarget big = Spawn();
            yield return null;
            Assert.Greater(big.Metrics.Capacity, Settings.MouthCapacity, "지정이 없으면 크기로 판정한다");

            Assert.AreEqual(BiteDecision.Drag, Bite(big));
            Assert.AreEqual(FurnitureState.Dragged, big.State);
            Assert.IsTrue(HostMouth.IsDragging);
            Assert.AreEqual(0, HostMouth.UsedCapacity, "끄는 재물은 입 안 용량에 들어가지 않는다");
            Assert.Greater(HostMouth.TotalWeight, 0, "끄는 재물의 무게는 감속에 들어간다");

            FurnitureGrabTarget small = Spawn(new Vector3(1.6f, 1f, 2.5f), capacity: 10);
            yield return null;
            Assert.AreEqual(BiteDecision.BusyDragging, Bite(small), "끄는 동안에는 새 재물을 물 수 없다");

            // 문 점이 입에 매달린다 — 초능력처럼 떨어져서 끌려오면 안 된다.
            yield return new WaitForSeconds(0.6f);
            Assert.Less(GripToMouth(big), 0.2f, "물린 점이 입에 붙어 있어야 한다");

            // 뒤로 물러나면 입에 매달린 채 끌려온다.
            Vector3 start = big.transform.position;
            for (int i = 0; i < 40; i++)
            {
                HostPlayer.position += Vector3.back * 0.05f;
                yield return new WaitForFixedUpdate();
                Assert.Less(GripToMouth(big), 0.5f, "끄는 도중 문 점이 입에서 떨어졌다");
            }
            yield return new WaitForSeconds(0.5f);
            Assert.Less(big.transform.position.z, start.z - 1f, "물고 물러났는데 따라오지 않았다");
            Assert.Less(GripToMouth(big), 0.2f);

            Assert.IsTrue(HostMouth.ServerSpitOne(Eye, Vector3.forward));
            Assert.AreEqual(FurnitureState.Idle, big.State, "R 은 끄는 재물부터 놓는다");
            Assert.IsFalse(HostMouth.IsDragging);
            Assert.AreEqual(0, HostMouth.TotalWeight);
        }

        [UnityTest]
        public IEnumerator 밀쳐지면_하나를_뱉고_죽으면_전부_쏟는다()
        {
            FurnitureGrabTarget a = Spawn(capacity: 20);
            FurnitureGrabTarget b = Spawn(new Vector3(1.6f, 1f, 2.5f), capacity: 20);
            FurnitureGrabTarget c = Spawn(new Vector3(-1.6f, 1f, 2.5f), capacity: 20);
            yield return null;
            Assert.AreEqual(BiteDecision.Swallow, Bite(a));
            Assert.AreEqual(BiteDecision.Swallow, Bite(b));
            Assert.AreEqual(BiteDecision.Swallow, Bite(c));
            Assert.AreEqual(3, HostMouth.ItemCount);

            HostMouth.ServerSpitFromHit(Vector3.forward);
            Assert.AreEqual(2, HostMouth.ItemCount, "피격 1회 당 하나");

            HostMouth.ServerDropAll();
            Assert.AreEqual(0, HostMouth.ItemCount);
            Assert.AreEqual(FurnitureState.Idle, a.State);
            Assert.AreEqual(FurnitureState.Idle, b.State);
            Assert.AreEqual(FurnitureState.Idle, c.State);
        }

        [UnityTest]
        public IEnumerator 입_안_가구가_풀로_돌아가면_입_기록에서도_빠진다()
        {
            FurnitureGrabTarget target = Spawn(capacity: 20);
            yield return null;
            Assert.AreEqual(BiteDecision.Swallow, Bite(target));

            target.ServerResetForPool();
            Assert.AreEqual(FurnitureState.Idle, target.State);
            Assert.AreEqual(0, HostMouth.ItemCount);
        }

        [UnityTest]
        public IEnumerator 가구마다_지정한_운반_방식이_크기보다_먼저다()
        {
            // 1m 정육면체(자동 250 → 끌기)라도 '입' 으로 지정하면 입에 들어간다. 용량은 최대를 넘지 않게 잘린다.
            FurnitureGrabTarget forcedMouth = Spawn(mode: LootCarryMode.Mouth);
            // 용량 5 로 작아도 '끌기' 로 지정하면 끈다.
            FurnitureGrabTarget forcedDrag = Spawn(new Vector3(1.6f, 1f, 2.5f), capacity: 5, mode: LootCarryMode.Drag);
            yield return null;

            Assert.AreEqual(Settings.MouthCapacity, forcedMouth.Metrics.Capacity);
            Assert.IsTrue(forcedDrag.Metrics.MustDrag);
            Assert.AreEqual(BiteDecision.Drag, Bite(forcedDrag));
            Assert.AreEqual(FurnitureState.Dragged, forcedDrag.State);
            Assert.AreEqual(0, HostMouth.UsedCapacity, "끄는 재물은 입 안 용량을 쓰지 않는다");
            Assert.IsTrue(HostMouth.ServerSpitOne(Eye, Vector3.forward), "R 로 끄는 재물을 놓는다");

            Assert.AreEqual(BiteDecision.Swallow, Bite(forcedMouth));
            Assert.AreEqual(FurnitureState.InMouth, forcedMouth.State);
            Assert.AreEqual(100, HostMouth.UsedCapacity);
        }
    }
}
