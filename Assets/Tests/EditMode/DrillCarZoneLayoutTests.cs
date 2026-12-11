using System.Collections.Generic;
using System.Linq;
using GhostHunter.Gameplay.FurnitureDriver;
using GhostHunter.Gameplay.Ghost;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Map;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 드릴카 배치(stage-system.md §2.1). 2026-12-11 사용자 확정 "드릴카 내부 싹 비우고 스케일 키우기 → 모든 재물은 여기로 실어야 정산,
    /// 아이템은 드릴카 외부 짐칸": 드릴카를 1.6배(임포트 1.26 → 2.016) 키우고 반출 구역을 <b>실내</b>로 옮겼으며, 실내 선반은
    /// 차 <b>밖 왼쪽</b>(로컬 −X) 땅으로 옮겼다. 조립 영역은 그대로 차 밖 오른쪽(+X) 땅이다.
    /// 커진 차체가 주변과 겹치지 않고, 큰 가구가 뒷문으로 들어갈 만큼 넓으며, 반출 구역이 실내 바닥을 덮는지 본다.
    /// </summary>
    public sealed class DrillCarZoneLayoutTests
    {
        private const float Scale = 1.6f;
        private const float GroundTolerance = 0.05f;
        // 주차선처럼 땅에 붙은 얇은 장식은 장애물로 치지 않는다.
        private const float ObstacleClearance = 0.2f;
        private const float MinimumInteriorWidth = 5.8f;
        // 가장 큰 운반 가구(침대 폭 1.5m·옷장 높이 2.1m)가 여유 있게 지나가는 뒷문 크기.
        private const float MinimumDoorWidth = 2.2f;
        private const float MinimumDoorHeight = 3f;

        [TestCase("Assets/Scenes/Stage1.unity")]
        [TestCase("Assets/Scenes/Tutorial.unity")]
        [TestCase("Assets/Scenes/Stage2.unity")]
        public void 반출_구역은_실내_짐칸이고_조립_영역은_드릴카_밖_땅에_있다(string scenePath)
        {
            WithScene(scenePath, scene => AssertLayout(scene, scenePath));
        }

        [TestCase("Assets/Scenes/Stage1.unity")]
        [TestCase("Assets/Scenes/Tutorial.unity")]
        [TestCase("Assets/Scenes/Stage2.unity")]
        public void 뒷문은_큰_가구가_지나갈_만큼_넓다(string scenePath)
        {
            WithScene(scenePath, scene =>
            {
                Transform car = Find<DrillCarSafeZone>(scene).transform.root;
                float floor = InteriorFloorHeight(car);
                // 뒷문 밖(차 로컬 z −12)에서 +Z 로 쏜 레이가 뒷벽(차 로컬 z 약 −6.5)을 지나 실내 깊숙이 들어가면 열린 곳이다.
                float backWall = -4.03f * Scale;
                for (float x = -MinimumDoorWidth * 0.5f; x <= MinimumDoorWidth * 0.5f + 0.001f; x += 0.2f)
                {
                    for (float y = floor + 0.2f; y <= floor + MinimumDoorHeight + 0.001f; y += 0.4f)
                    {
                        Vector3 origin = car.TransformPoint(new Vector3(x, y, -12f));
                        bool hit = Physics.Raycast(origin, car.forward, out RaycastHit h, 30f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        float reached = hit ? car.InverseTransformPoint(h.point).z : float.PositiveInfinity;
                        Assert.Greater(reached, backWall + 0.5f,
                            $"뒷문 (x {x:F1}, 바닥 위 {y - floor:F1}m) 이 {(hit ? h.collider.name : "-")} 에 막혀 있습니다.");
                    }
                }
            });
        }

        [TestCase("Assets/Scenes/Stage1.unity")]
        [TestCase("Assets/Scenes/Tutorial.unity")]
        [TestCase("Assets/Scenes/Stage2.unity")]
        public void 아이템_선반은_드릴카_밖_땅에_서_있다(string scenePath)
        {
            WithScene(scenePath, scene =>
            {
                DrillCarSafeZone safe = Find<DrillCarSafeZone>(scene);
                Transform car = safe.transform.root;
                Transform anchor = safe.ItemShelfAnchor;
                Assert.IsNotNull(anchor, "선반 앵커가 없습니다.");
                Assert.IsFalse(OrientedBoxBounds(safe.transform, safe.Size).Contains(anchor.position),
                    "선반 앵커가 아직 실내 안전 구역 안에 있습니다.");
                Assert.Less(car.InverseTransformPoint(anchor.position).x, -4.3f, "선반이 차 왼쪽(−X) 궤도 바깥에 있지 않습니다.");

                Assert.IsTrue(Physics.Raycast(anchor.position, -anchor.up, out RaycastHit top, 1f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "선반 앵커 아래에 선반 윗면이 없습니다.");
                Assert.AreEqual("DrillCar_Shelf", top.collider.name, "선반 앵커 아래가 선반이 아닙니다.");

                // 선반 밑은 땅이다(공중에 뜨거나 땅에 묻히지 않았다).
                Bounds shelf = top.collider.bounds;
                Assert.AreEqual(car.position.y, shelf.min.y, 0.1f, "선반이 땅에 서 있지 않습니다.");
                // 선반 앞(바깥쪽)에 플레이어가 설 땅이 있다.
                Vector3 front = car.TransformPoint(new Vector3(-6.4f, 0f, car.InverseTransformPoint(shelf.center).z));
                AssertGroundBelow(front, car.position.y, "선반 앞");
            });
        }

        /// <summary>
        /// 2026-11-12: 드릴 메시 콜라이더는 윗면이 단면이라 위에서 보면 없는 셈이었다 — 위에서 드릴 쪽으로 떨어진 플레이어가
        /// 드릴 속 나선 홈에 빠져 나오지 못했다. 드릴 콜라이더를 Convex(솔리드 외피)로 두고, 윗면 위에서 떨어뜨린 플레이어 캡슐이
        /// 홈 없이 윗면에 앉는지 본다(2026-12-11 1.6배 확대에 맞춰 범위·높이를 같은 비율로 키웠다).
        /// </summary>
        [TestCase("Assets/Scenes/Stage1.unity")]
        [TestCase("Assets/Scenes/Tutorial.unity")]
        public void 드릴_윗면은_홈_없이_솔리드라_위에서_떨어져도_빠지지_않는다(string scenePath)
        {
            WithScene(scenePath, scene =>
            {
                Transform car = Find<DrillCarSafeZone>(scene).transform.root;
                MeshCollider drill = car.GetComponentsInChildren<MeshCollider>(true).FirstOrDefault(c => c.name == "DrillCar_Drill");
                Assert.IsNotNull(drill, "드릴 콜라이더가 없습니다.");
                Assert.IsTrue(drill.convex, "드릴 콜라이더는 Convex 여야 합니다(단면 메시라 위에서 빠진다).");

                const float radius = 0.3f;
                const float height = 1.3f;
                float previous = float.NaN;
                for (float z = 4.4f * Scale; z <= 6.0f * Scale; z += 0.1f * Scale)
                {
                    for (float x = -0.4f * Scale; x <= 0.41f * Scale; x += 0.1f * Scale)
                    {
                        Vector3 feet = car.TransformPoint(new Vector3(x, 12f, z));
                        Assert.IsTrue(Physics.CapsuleCast(feet + car.up * radius, feet + car.up * (height - radius), radius,
                            -car.up, out RaycastHit hit, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore),
                            $"드릴 위 ({x:F1}, {z:F1}) 에 착지할 면이 없습니다.");
                        float landed = car.InverseTransformPoint(feet - car.up * hit.distance).y;
                        Assert.GreaterOrEqual(landed, 2.3f * Scale, $"드릴 위 ({x:F1}, {z:F1}) 에서 {landed:F2}m 까지 가라앉습니다 — 홈이 있습니다.");
                        if (!float.IsNaN(previous))
                            Assert.LessOrEqual(Mathf.Abs(landed - previous), 0.15f * Scale, $"드릴 위 ({x:F1}, {z:F1}) 에 가파른 홈 벽이 있습니다.");
                        previous = landed;
                    }
                    previous = float.NaN;
                }
            });
        }

        private static void AssertLayout(Scene scene, string scenePath)
        {
            DrillCarSafeZone safe = Find<DrillCarSafeZone>(scene);
            Assert.IsNotNull(safe, $"{scenePath} 에 드릴카 안전 구역이 없습니다.");
            Transform car = safe.transform.root;
            float ground = car.position.y;
            Bounds carBounds = UnionOfRenderers(car);
            Bounds interior = OrientedBoxBounds(safe.transform, safe.Size);

            FurnitureDeliveryZone delivery = Find<FurnitureDeliveryZone>(scene);
            FurnitureAssemblyZone assembly = Find<FurnitureAssemblyZone>(scene);
            Assert.IsNotNull(delivery, "반출 구역이 없습니다.");
            Assert.IsNotNull(assembly, "조립 영역이 없습니다.");
            Assert.AreEqual(1, scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FurnitureDeliveryZone>(true)).Count(),
                "반출 구역은 하나여야 합니다(옛 바깥 구역이 남아 있으면 안 된다).");
            Bounds deliveryBounds = OrientedBoxBounds(delivery.transform, delivery.Size);
            Bounds assemblyBounds = assembly.TriggerBounds;

            // 반출 구역 = 실내 짐칸. 실내 안전 구역을 거의 그대로 덮고, 차체 밖으로 크게 나가지 않는다.
            Assert.IsTrue(interior.Contains(delivery.transform.position), "반출 구역 중심이 드릴카 실내에 없습니다.");
            Assert.LessOrEqual(Vector3.Distance(deliveryBounds.min, interior.min), 0.3f, "반출 구역이 실내와 어긋납니다(아래·뒤 모서리).");
            Assert.LessOrEqual(Vector3.Distance(deliveryBounds.max, interior.max), 0.3f, "반출 구역이 실내와 어긋납니다(위·앞 모서리).");
            // 실내 바닥에 놓인 가구·귀중품 원점이 구역에 든다.
            Vector3 floorProbe = delivery.transform.position;
            Assert.IsTrue(Physics.Raycast(floorProbe, Vector3.down, out RaycastHit floor, delivery.Size.y,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "반출 구역 아래에 실내 바닥이 없습니다.");
            Assert.IsTrue(floor.collider.transform.IsChildOf(car), "반출 구역 아래 바닥이 드릴카 모델이어야 합니다.");
            Assert.IsTrue(deliveryBounds.Contains(floor.point + Vector3.up * 0.02f), "실내 바닥에 놓인 재물이 반출 구역에서 빠집니다.");

            // 조립 영역은 여전히 차 밖 오른쪽(+X) 땅.
            Assert.Greater(car.InverseTransformPoint(assembly.transform.position).x, 0f, "조립 영역이 드릴카 기준 오른쪽(+X)에 없습니다.");
            Assert.IsFalse(assemblyBounds.Intersects(carBounds), $"조립 영역 {assemblyBounds} 이 드릴카 {carBounds} 와 겹칩니다.");
            Assert.IsFalse(assemblyBounds.Intersects(interior), "조립 영역이 실내 안전 구역과 겹칩니다.");
            Assert.AreEqual(ground, assembly.FloorHeight, GroundTolerance, "조립 영역 바닥이 드릴카가 선 땅 높이가 아닙니다.");
            AssertGroundBelow(assembly.AimPoint, ground, "조립 영역");
            AssertNoObstacle(assemblyBounds, ground, "조립 영역");

            // 커진 차체가 주변과 겹치지 않고 실내가 실제로 넓다. 램프 앞 통로가 비어 있다.
            AssertNoObstacle(carBounds, ground, "드릴카", car);
            var rampFront = new Bounds(car.TransformPoint(new Vector3(0f, 1.5f, -6.5f * Scale - 2f)), new Vector3(3f, 3f, 3f));
            AssertNoObstacle(rampFront, ground, "램프 앞 통로", car);
            Assert.GreaterOrEqual(safe.Size.x, MinimumInteriorWidth, "드릴카 실내 폭이 좁습니다.");
            Vector3 probe = safe.ExitTerminalAnchor.position - safe.transform.forward * 0.8f;
            Assert.IsTrue(Physics.Raycast(probe, Vector3.down, out RaycastHit terminalFloor, 4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "종료 단말기 앞 바닥이 없습니다.");
            Assert.IsTrue(terminalFloor.collider.transform.IsChildOf(car), "종료 단말기 앞 바닥이 드릴카 모델이어야 합니다.");
            Assert.IsTrue(interior.Contains(terminalFloor.point + Vector3.up * 0.02f),
                "실제 실내 바닥에 선 플레이어 발 위치가 안전 구역에서 빠집니다.");
            Assert.IsFalse(interior.Contains(terminalFloor.point - Vector3.up * 0.2f), "차체 바닥 아래까지 안전 구역에 포함되면 안 됩니다.");
        }

        private static void WithScene(string scenePath, System.Action<Scene> body)
        {
            // 다른 물리 테스트가 원점 근처에 상자를 만들고 검사하므로, 씬은 추가로 열고 끝나면 반드시 닫는다.
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool openedHere = !scene.isLoaded;
            if (openedHere)
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                Physics.SyncTransforms();
                body(scene);
            }
            finally
            {
                if (openedHere && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                Physics.SyncTransforms();
            }
        }

        private static float InteriorFloorHeight(Transform car)
        {
            Vector3 origin = car.TransformPoint(new Vector3(0f, 0.86f * Scale + 1f, -2f * Scale));
            Assert.IsTrue(Physics.Raycast(origin, -car.up, out RaycastHit hit, 3f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), "실내 바닥을 찾지 못했습니다.");
            return car.InverseTransformPoint(hit.point).y;
        }

        private static T Find<T>(Scene scene) where T : Component
        {
            return scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true))
                .FirstOrDefault();
        }

        private static void AssertGroundBelow(Vector3 point, float ground, string label)
        {
            Assert.IsTrue(Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), $"{label} 아래에 땅이 없습니다.");
            Assert.AreEqual(ground, hit.point.y, GroundTolerance,
                $"{label} 아래 땅({hit.collider.name})이 드릴카가 선 높이가 아닙니다 — 단 위나 구덩이에 걸쳐 있습니다.");
        }

        private static void AssertNoObstacle(Bounds zone, float ground, string label, Transform ignoreRoot = null)
        {
            float bottom = ground + ObstacleClearance;
            if (zone.max.y <= bottom)
                return;

            var center = new Vector3(zone.center.x, (bottom + zone.max.y) * 0.5f, zone.center.z);
            var half = new Vector3(zone.extents.x, (zone.max.y - bottom) * 0.5f, zone.extents.z);
            List<string> blockers = Physics.OverlapBox(center, half, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(c => ignoreRoot == null || !c.transform.IsChildOf(ignoreRoot))
                // 배터리 팩(2026-10-29)은 일부러 드릴카 실내 벽 앞에 놓은 오브젝트다.
                .Where(c => c.GetComponentInParent<BatteryPack>() == null)
                .Select(c => c.name)
                .ToList();
            Assert.IsEmpty(blockers, $"{label} 안에 장애물이 있습니다: {string.Join(", ", blockers)}");
        }

        private static Bounds UnionOfRenderers(Transform root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            Assert.IsNotEmpty(renderers, "드릴카 모델 렌더러가 없습니다.");
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
                bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static Bounds OrientedBoxBounds(Transform box, Vector3 size)
        {
            var bounds = new Bounds(box.position, Vector3.zero);
            Vector3 half = size * 0.5f;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? -half.x : half.x,
                    (i & 2) == 0 ? -half.y : half.y,
                    (i & 4) == 0 ? -half.z : half.z);
                bounds.Encapsulate(box.TransformPoint(corner));
            }

            return bounds;
        }
    }
}
