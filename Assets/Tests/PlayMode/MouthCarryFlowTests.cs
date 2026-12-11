using System.Collections;
using System.Collections.Generic;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Map;
using GhostHunter.Gameplay.Player;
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
        private readonly List<GameObject> _extras = new();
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
            MouthCarryEffectRunner.DisposeInstanceForTests();
            foreach (GameObject extra in _extras)
            {
                if (extra != null)
                    Object.DestroyImmediate(extra);
            }
            _extras.Clear();
            if (_ground != null)
                Object.DestroyImmediate(_ground);
        }

        private GameObject TrackExtra(GameObject go)
        {
            _extras.Add(go);
            return go;
        }

        private CharacterController EnsureHostController()
        {
            if (!HostPlayer.TryGetComponent(out CharacterController controller))
            {
                controller = HostPlayer.gameObject.AddComponent<CharacterController>();
                controller.height = 1.3f;
                controller.radius = 0.3f;
                controller.center = new Vector3(0f, 0.65f, 0f);
            }
            return controller;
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

        /// <summary>끄는 가구의 문 점과 운반자 입 사이 거리.</summary>
        private float GripToMouth(FurnitureGrabTarget target)
        {
            Assert.AreEqual(FurnitureState.Dragged, target.State, "끄는 상태여야 한다");
            return Vector3.Distance(target.GripWorldPosition, HostMouth.MouthAnchor);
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
        public IEnumerator 밀쳐져_억지로_뱉은_재물은_내구도가_깎이고_정산_가치가_준다()
        {
            // 2026-12-11 사용자 확정: 억지로 뱉으면 내구도 손실, 정산 가치 = 원가 × 내구도%.
            FurnitureGrabTarget swallowed = Spawn(capacity: 20, mode: LootCarryMode.Mouth);
            FurnitureGrabTarget dragged = Spawn(new Vector3(1.6f, 1f, 2.5f), mode: LootCarryMode.Drag);
            yield return null;
            int loss = Settings.HitSpitDurabilityLoss;
            Assert.Greater(loss, 0);

            Assert.AreEqual(BiteDecision.Swallow, Bite(swallowed));
            HostMouth.ServerSpitFromHit(Vector3.forward);
            Assert.AreEqual(FurnitureState.Idle, swallowed.State);
            Assert.AreEqual(100 - loss, swallowed.Durability, "밀쳐져 뱉은 가구는 내구도가 깎인다");
            Assert.AreEqual(LootRules.DurabilityScaledPrice(swallowed.Metrics.Price, 100 - loss), swallowed.CurrentValue);

            Assert.AreEqual(BiteDecision.Drag, Bite(dragged));
            HostMouth.ServerSpitFromHit(Vector3.forward);
            Assert.AreEqual(FurnitureState.Idle, dragged.State, "끌던 재물은 놓친다");
            Assert.AreEqual(100 - loss, dragged.Durability, "끌던 재물도 억지로 놓치면 깎인다");

            // R 로 스스로 뱉는 것은 깎이지 않는다.
            Assert.AreEqual(BiteDecision.Swallow, Bite(swallowed));
            Assert.IsTrue(HostMouth.ServerSpitOne(Eye, Vector3.forward));
            Assert.AreEqual(100 - loss, swallowed.Durability, "R 뱉기는 내구도를 깎지 않는다");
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

        [UnityTest]
        public IEnumerator 벽에_걸려도_자동으로_놓치지_않고_플레이어가_가구에_묶여_못_벗어난다()
        {
            CharacterController controller = EnsureHostController();
            var tether = new DragTether();

            // 가구 앞(플레이어 쪽)을 가로막을 벽 — 먼저 물린 뒤 플레이어와 가구 사이에 세워 가구가 못 따라오게 막는다.
            GameObject wall = TrackExtra(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "BlockerWall";
            wall.transform.localScale = new Vector3(6f, 3f, 0.2f);
            wall.SetActive(false);

            FurnitureGrabTarget big = Spawn(new Vector3(0f, 1f, 3.1f));
            big.GetComponent<Rigidbody>().mass = 25f;
            HostPlayer.position = new Vector3(0f, 0.5f, 1.6f);
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(BiteDecision.Drag, Bite(big));
            yield return new WaitForSeconds(0.3f);

            // 가구와 플레이어 사이에 벽을 놓아 가구가 더 이상 뒤(-Z)로 오지 못하게 막는다.
            wall.transform.position = new Vector3(0f, 1.5f, big.transform.position.z - 0.65f);
            wall.SetActive(true);
            HostPlayer.position = new Vector3(0f, 0.5f, wall.transform.position.z - 0.5f);
            float startZ = HostPlayer.position.z;
            float vy = -2f;

            for (int i = 0; i < 60; i++)
            {
                float dt = Time.fixedDeltaTime;
                Vector3 disp = new(0f, vy * dt, -4f * dt); // 플레이어가 뒤(-Z)로 멀리 달아나려 한다
                tether.Apply(HostPlayer.position, HostMouth.MouthOffset, big, Settings,
                    controller.isGrounded, dt, 0f, ref disp, ref vy);
                controller.Move(disp);
                yield return new WaitForFixedUpdate();
            }

            Assert.AreEqual(FurnitureState.Dragged, big.State, "벽에 걸려 멀어지려 해도 자동으로 뱉어지면 안 된다");
            Assert.IsTrue(HostMouth.IsDragging);
            Assert.Greater(HostPlayer.position.z, startZ - 1f,
                "벽에 걸린 가구를 두고 플레이어가 멀리 달아났다 — 가구에 묶여 있어야 한다");
        }

        [UnityTest]
        public IEnumerator 가구가_물리_충격으로_밀리면_플레이어도_함께_끌려간다()
        {
            CharacterController controller = EnsureHostController();
            var tether = new DragTether();

            FurnitureGrabTarget big = Spawn(new Vector3(0f, 1f, 2.4f));
            Rigidbody body = big.GetComponent<Rigidbody>();
            body.mass = 25f;
            HostPlayer.position = new Vector3(0f, 0.5f, 1.5f);
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(BiteDecision.Drag, Bite(big));
            yield return new WaitForSeconds(0.35f);

            float startX = HostPlayer.position.x;
            float vy = -2f;
            // 외부 물리 충격(귀신 돌진·다른 가구 충돌 등)으로 가구가 +X 방향으로 강하게 밀린다.
            body.linearVelocity = new Vector3(12f, 0f, 0f);

            for (int i = 0; i < 35; i++)
            {
                float dt = Time.fixedDeltaTime;
                Vector3 disp = new(0f, vy * dt, 0f); // 플레이어 입력은 0(제자리)
                tether.Apply(HostPlayer.position, HostMouth.MouthOffset, big, Settings,
                    controller.isGrounded, dt, 0f, ref disp, ref vy);
                controller.Move(disp);
                yield return new WaitForFixedUpdate();
            }

            Assert.AreEqual(FurnitureState.Dragged, big.State, "충격으로 밀려도 자동으로 놓치지 않는다");
            Assert.Greater(HostPlayer.position.x, startX + 0.8f,
                "가구가 +X 로 밀렸는데 플레이어가 함께 끌려오지 않았다");
        }

        [UnityTest]
        public IEnumerator 가구가_난간_밖으로_떨어지면_플레이어도_딸려_떨어진다()
        {
            CharacterController controller = EnsureHostController();
            var tether = new DragTether();

            // 2층 발판(z <= 2.0, 윗면 y = 5.0) — z > 2.0 은 허공이다.
            GameObject ledge = TrackExtra(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ledge.name = "HighLedge";
            ledge.transform.position = new Vector3(0f, 4.5f, -3f);
            ledge.transform.localScale = new Vector3(10f, 1f, 10f); // z: -8 .. +2, top y: 5.0

            controller.enabled = false;
            HostPlayer.position = new Vector3(0f, 5.05f, 1.9f);
            controller.enabled = true;
            // 가구가 난간(z=2.0) 바깥 허공(z: 2.95..3.95)에서 떨어지는 상황(모서리가 난간에 걸치지 않도록 여유 확보).
            FurnitureGrabTarget big = Spawn(new Vector3(0f, 5.5f, 3.45f));
            Rigidbody bigBody = big.GetComponent<Rigidbody>();
            bigBody.mass = 25f;
            bigBody.position = new Vector3(0f, 5.5f, 3.45f);
            Physics.SyncTransforms();
            yield return null;

            Assert.AreEqual(BiteDecision.Drag, Bite(big));
            float startY = HostPlayer.position.y;
            float vy = 0f;

            for (int i = 0; i < 120; i++)
            {
                float dt = Time.fixedDeltaTime;
                vy = controller.isGrounded && vy < 0f ? -2f : vy - 20f * dt;
                Vector3 disp = new(0f, vy * dt, 0f); // 플레이어 입력 0 — 가구 낙하만으로 딸려가야 한다
                tether.Apply(HostPlayer.position, HostMouth.MouthOffset, big, Settings,
                    controller.isGrounded, dt, 0f, ref disp, ref vy);
                controller.Move(disp);
                yield return new WaitForFixedUpdate();
            }

            string diag = $"big={big.transform.position}, grip={big.GripWorldPosition}, player={HostPlayer.position}, grounded={controller.isGrounded}";
            Assert.AreEqual(FurnitureState.Dragged, big.State, $"떨어지면서도 자동으로 놓치지 않는다 ({diag})");
            Assert.Less(big.transform.position.y, 4f, $"난간 밖 가구가 중력으로 떨어지지 않고 공중에 매달렸다 ({diag})");
            Assert.Less(HostPlayer.position.y, startY - 1.5f,
                $"가구가 난간 밖으로 떨어졌는데 플레이어가 딸려 떨어지지 않았다 ({diag})");
        }

        [UnityTest]
        public IEnumerator 입에_물고_끄는_동안에는_조준돼도_외곽선_하이라이트가_꺼진다()
        {
            // FurnitureOutline 이 NetworkObject.Spawn 이전에 붙어 있어야 실제 프리팹처럼 IsSpawned 가 참이 된다.
            GameObject instance = TrackExtra(GameObject.CreatePrimitive(PrimitiveType.Cube));
            instance.name = "OutlinedTestFurniture";
            instance.SetActive(false);
            instance.transform.position = new Vector3(0f, 1f, 2.5f);

            Rigidbody body = instance.AddComponent<Rigidbody>();
            body.useGravity = true;
            body.isKinematic = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var netObj = instance.AddComponent<Unity.Netcode.NetworkObject>();
            instance.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            var physics = instance.AddComponent<FurnitureNetworkPhysics>();
            var big = instance.AddComponent<FurnitureGrabTarget>();
            var outline = instance.AddComponent<FurnitureOutline>();

            GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shell.name = "OutlineShell";
            Object.DestroyImmediate(shell.GetComponent<Collider>());
            shell.transform.SetParent(instance.transform, false);
            Renderer shellRenderer = shell.GetComponent<Renderer>();

            SetPrivateField(physics, "_definition", Definition);
            SetPrivateField(big, "_settings", Settings);
            SetPrivateField(outline, "_outlineRenderers", new[] { shellRenderer });

            AssignPrefabHash(netObj);
            instance.SetActive(true);
            netObj.Spawn();
            yield return new WaitForFixedUpdate();

            Assert.IsFalse(shellRenderer.enabled, "조준 전에는 외곽선이 꺼져 있어야 한다");

            outline.SetTargeted(true);
            Assert.IsTrue(shellRenderer.enabled, "바닥에 놓인 가구를 조준하면 외곽선이 켜져야 한다");

            Assert.AreEqual(BiteDecision.Drag, Bite(big));
            Assert.IsFalse(shellRenderer.enabled, "입에 물고 끄는 동안에는 외곽선 하이라이트가 꺼져야 한다");

            outline.SetTargeted(true);
            Assert.IsFalse(shellRenderer.enabled, "끄는 가구에 조준선이 닿아도 외곽선이 다시 켜지면 안 된다");

            Assert.IsTrue(HostMouth.ServerSpitOne(Eye, Vector3.forward));
            Assert.IsTrue(shellRenderer.enabled, "놓고 나면 조준 외곽선이 다시 켜져야 한다");
        }

        [UnityTest]
        public IEnumerator 독립_배치_가구는_가치별로_탐지되고_반출_구역에서_포장되며_비허용_가구는_제외된다()
        {
            FurnitureGrabTarget luxury = Spawn(new Vector3(0f, 1f, 3f), capacity: 30);
            SetPrivateField(luxury, "_price", 10);

            FurnitureGrabTarget nonDeliverable = Spawn(new Vector3(2f, 1f, 3f), capacity: 30);
            SetPrivateField(nonDeliverable, "_deliverable", false);
            nonDeliverable.RefreshDetectionMarker();
            yield return null;

            DetectionSkillSettings detectSettings = ScriptableObject.CreateInstance<DetectionSkillSettings>();
            GameObject zoneGo = TrackExtra(new GameObject("StandaloneDeliveryZone"));
            zoneGo.transform.position = new Vector3(0f, 1f, 3f);
            BoxCollider zoneBox = zoneGo.AddComponent<BoxCollider>();
            zoneBox.isTrigger = true;
            zoneBox.size = new Vector3(6f, 4f, 6f);
            zoneGo.AddComponent<FurnitureDeliveryZone>();

            GameObject trackerGo = TrackExtra(new GameObject("StandaloneDeliveryTracker"));
            trackerGo.SetActive(false);
            FurnitureDeliveryTracker tracker = trackerGo.AddComponent<FurnitureDeliveryTracker>();
            tracker.enabled = false;
            trackerGo.SetActive(true);
            FurnitureSpawnSettings spawnSettings = ScriptableObject.CreateInstance<FurnitureSpawnSettings>();

            try
            {
                DetectionTargetMarker luxuryMarker = luxury.GetComponent<DetectionTargetMarker>();
                Assert.IsNotNull(luxuryMarker, "독립 배치 반출 가능 가구에 탐지 마커가 자동 부착돼야 한다");
                Assert.IsTrue(luxuryMarker.IsTargetActive);

                DetectionTargetMarker nonMarker = nonDeliverable.GetComponent<DetectionTargetMarker>();
                Assert.IsTrue(nonMarker == null || !nonMarker.IsTargetActive, "반출 비허용 가구는 탐지되지 않는다");

                DetectionTargetMarker.SetAllHighlighted(true, detectSettings);
                Assert.IsTrue(luxuryMarker.IsHighlighted);
                Assert.AreEqual(DetectionValueTier.Premium, luxuryMarker.ActiveValueTier, "$10 가구는 최고가(황금)");
                Assert.AreEqual(detectSettings.PremiumValueColor, luxuryMarker.ActiveHighlightColor);

                // 입에 넣으면 탐지가 꺼지고, 다시 뱉으면 켜진다.
                Assert.AreEqual(BiteDecision.Swallow, Bite(luxury));
                Assert.IsFalse(luxuryMarker.IsHighlighted, "입 안에 넣은 가구는 탐지가 꺼져야 한다");
                Assert.IsTrue(HostMouth.ServerSpitOne(Eye, Vector3.forward));
                Assert.IsTrue(luxuryMarker.IsHighlighted, "뱉어 놓으면 다시 탐지된다");

                // 반출 구역 정지 1초 유지 → 독립 배치 가구는 포장·숨김·탐지 해제, 비허용 가구는 유지.
                Rigidbody luxuryBody = luxury.GetComponent<Rigidbody>();
                luxury.transform.position = zoneGo.transform.position;
                if (!luxuryBody.isKinematic)
                    luxuryBody.linearVelocity = Vector3.zero;
                Rigidbody nonBody = nonDeliverable.GetComponent<Rigidbody>();
                if (!nonBody.isKinematic)
                    nonBody.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();

                tracker.Step(1.1f, System.Array.Empty<RandomFurnitureItem>(), spawnSettings);

                Assert.IsTrue(luxury.IsDelivered, "독립 배치 반출 가능 가구도 포장·반출 완료된다");
                Assert.IsFalse(luxury.CanBite, "반출된 가구는 다시 물 수 없다");
                Assert.IsFalse(luxuryMarker.IsTargetActive, "반출 완료 후 탐지가 꺼진다");
                Assert.IsFalse(nonDeliverable.IsDelivered, "반출 비허용 가구는 포장되지 않는다");
                Assert.IsTrue(nonDeliverable.CanBite);
            }
            finally
            {
                DetectionTargetMarker.SetAllHighlighted(false, null);
                Object.DestroyImmediate(detectSettings);
                Object.DestroyImmediate(spawnSettings);
            }
        }

        [UnityTest]
        public IEnumerator 물고_끄는_가구는_반출_구역에_들어가면_내려놓지_않아도_자동_반출되고_입에서_풀린다()
        {
            FurnitureGrabTarget big = Spawn(new Vector3(0f, 1f, 2.5f));
            yield return null;

            Assert.AreEqual(BiteDecision.Drag, Bite(big));
            Assert.AreEqual(FurnitureState.Dragged, big.State);
            Assert.IsTrue(HostMouth.IsDragging);
            yield return null;

            GameObject zoneGo = TrackExtra(new GameObject("DraggedAutoDeliveryZone"));
            zoneGo.transform.position = big.transform.position;
            BoxCollider zoneBox = zoneGo.AddComponent<BoxCollider>();
            zoneBox.isTrigger = true;
            zoneBox.size = new Vector3(6f, 4f, 6f);
            zoneGo.AddComponent<FurnitureDeliveryZone>();

            GameObject trackerGo = TrackExtra(new GameObject("DraggedAutoDeliveryTracker"));
            trackerGo.SetActive(false);
            FurnitureDeliveryTracker tracker = trackerGo.AddComponent<FurnitureDeliveryTracker>();
            tracker.enabled = false;
            trackerGo.SetActive(true);
            FurnitureSpawnSettings spawnSettings = ScriptableObject.CreateInstance<FurnitureSpawnSettings>();

            try
            {
                // 끌고 걸어 들어가는 중(속도 > PackMaxSpeed)에도 내려놓지 않고 0.2초 뒤 자동 반출된다.
                Rigidbody body = big.GetComponent<Rigidbody>();
                if (!body.isKinematic)
                    body.linearVelocity = new Vector3(0f, 0f, 1.8f);
                Physics.SyncTransforms();

                tracker.Step(0.1f, System.Array.Empty<RandomFurnitureItem>(), spawnSettings);
                Assert.IsFalse(big.IsDelivered, "0.1초에는 아직 자동 반출 전이어야 한다");
                Assert.IsTrue(HostMouth.IsDragging);

                tracker.Step(0.15f, System.Array.Empty<RandomFurnitureItem>(), spawnSettings);
                Assert.IsTrue(big.IsDelivered, "물고 끌고 구역에 들어가면 내려놓지 않아도 자동 반출돼야 한다");
                Assert.AreEqual(FurnitureState.Idle, big.State);
                Assert.IsFalse(HostMouth.IsDragging, "자동 반출되면 플레이어 입에서 자동으로 풀려야 한다");
                Assert.AreEqual(0, HostMouth.TotalWeight);

                yield return null;
                Assert.Greater(MouthCarryEffectRunner.ActiveBurstCount, 0, "자동 반출 완료 시 포장 버스트 이펙트가 재생돼야 한다");
            }
            finally
            {
                Object.DestroyImmediate(spawnSettings);
            }
        }

        [UnityTest]
        public IEnumerator 물고_끌면_1인칭_주둥이_뷰모델과_물기_이펙트_바닥_먼지가_켜지고_놓으면_꺼진다()
        {
            GameObject camGo = TrackExtra(new GameObject("TestMouthCamera"));
            camGo.transform.SetParent(HostPlayer, false);
            camGo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            SetPrivateField(HostMouth, "_camera", cam);

            FurnitureGrabTarget big = Spawn(new Vector3(0f, 1f, 2.5f));
            yield return null;

            Assert.IsFalse(HostMouth.IsMouthViewmodelVisible, "평소에는 1인칭 주둥이 뷰모델이 숨겨져 있어야 한다");

            Assert.AreEqual(BiteDecision.Drag, Bite(big));
            yield return null;
            Assert.IsTrue(HostMouth.IsMouthViewmodelVisible, "큰 가구를 물고 끄는 동안 1인칭 두더지 주둥이·앞니가 표시돼야 한다");
            Assert.Greater(MouthCarryEffectRunner.ActiveBurstCount, 0, "물기 순간 3D 임팩트 버스트가 재생돼야 한다");

            // 뒤로 끌며 이동하면 바닥 마찰 먼지가 피어오른다.
            for (int i = 0; i < 20; i++)
            {
                HostPlayer.position += Vector3.back * 0.08f;
                yield return new WaitForFixedUpdate();
            }
            yield return null;
            Assert.Greater(MouthCarryEffectRunner.ActiveDustCount, 0, "가구를 바닥에 끌면 바닥 마찰 먼지가 생성돼야 한다");

            // 놓으면 짧은 릴리즈 모션 뒤 1인칭 주둥이 뷰모델이 깔끔하게 숨는다.
            Assert.IsTrue(HostMouth.ServerSpitOne(Eye, Vector3.forward));
            yield return new WaitForSeconds(0.35f);
            Assert.IsFalse(HostMouth.IsMouthViewmodelVisible, "놓기 모션이 끝나면 1인칭 주둥이 뷰모델이 다시 숨어야 한다");
        }
    }
}
