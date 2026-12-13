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
        private const float DrillShiftZ = 8.90f;
        private const float BridgeDeckY = 2.15f;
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
        public void 드릴카_원본_내부는_유지되고_앞쪽에_기차형_화물_컨테이너_칸이_연결됐다(string scenePath)
        {
            WithScene(scenePath, scene =>
            {
                Transform car = Find<DrillCarSafeZone>(scene).transform.root;
                Transform origInterior = car.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == "DrillCar_Interior");
                Assert.IsNotNull(origInterior, $"{scenePath} 의 드릴카 원본 내부(DrillCar_Interior)가 유지돼야 합니다.");
                MeshFilter intMf = origInterior.GetComponent<MeshFilter>();
                Assert.IsNotNull(intMf?.sharedMesh);
                Assert.AreEqual("SM_DrillCar_Interior_PassThrough", intMf.sharedMesh.name,
                    "드릴카 원본 내부는 앞쪽 연결 통로만 개방한 관통형 메시여야 합니다.");

                Transform drill = car.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == "DrillCar_Drill");
                Assert.IsNotNull(drill, $"{scenePath} 의 드릴(DrillCar_Drill)이 없습니다.");
                Assert.Greater(car.InverseTransformPoint(drill.position).z, 14f,
                    "드릴은 앞쪽 컨테이너 노즈(+Z)로 이동 배치돼야 합니다.");

                Transform cargo = car.Find("CargoContainerCar");
                Assert.IsNotNull(cargo, $"{scenePath} 의 드릴카 앞쪽에 CargoContainerCar 가 없습니다.");
                foreach (Transform t in cargo.GetComponentsInChildren<Transform>(true))
                    Assert.AreEqual(Vector3.one, t.localScale, $"{t.name} 스케일은 1이어야 합니다.");

                MeshFilter mf = cargo.GetComponent<MeshFilter>();
                MeshRenderer mr = cargo.GetComponent<MeshRenderer>();
                Assert.IsNotNull(mf?.sharedMesh, "화물 컨테이너 칸 메시가 연결돼야 합니다.");
                Assert.AreEqual("SM_DrillCar_CargoContainer", mf.sharedMesh.name);
                Assert.AreEqual(7, mf.sharedMesh.subMeshCount, "화물 컨테이너 칸 7개 서브메시 구성");
                Assert.AreEqual(7, mr.sharedMaterials.Length);
                foreach (Material mat in mr.sharedMaterials)
                {
                    Assert.IsNotNull(mat, "화물 컨테이너 머티리얼 슬롯이 비어 있습니다.");
                    Assert.AreEqual("Universal Render Pipeline/Lit", mat.shader.name, $"{mat.name} 은 URP Lit 셰이더여야 합니다.");
                }

                // 드릴카 원본 바닥 → 경사 브리지 통로(칼라 림 통과) → 앞쪽 컨테이너 바닥이 연속으로 이어진다.
                float floor = InteriorFloorHeight(car);
                foreach (float z in new[] { -5.0f, 0.0f, 11.15f, 14.0f })
                {
                    Vector3 p = car.TransformPoint(new Vector3(0f, floor + 1.5f, z));
                    Assert.IsTrue(Physics.Raycast(p, -car.up, out RaycastHit fh, 3f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), $"z={z:F2} 바닥이 없습니다.");
                    Assert.AreEqual(floor, car.InverseTransformPoint(fh.point).y, 0.05f,
                        $"z={z:F2} 바닥 높이가 원본 실내 바닥과 일치해야 합니다.");
                }

                Vector3 bridgeProbe = car.TransformPoint(new Vector3(0f, BridgeDeckY + 1.5f, 6.35f));
                Assert.IsTrue(Physics.Raycast(bridgeProbe, -car.up, out RaycastHit bridgeHit, 3f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "앞쪽 연결 브리지 상판이 없습니다.");
                Assert.AreEqual(BridgeDeckY, car.InverseTransformPoint(bridgeHit.point).y, 0.05f,
                    "연결 브리지 상판이 칼라 림 위 높이(2.15m)에 있어야 합니다.");

                // 드릴카 뒤쪽 실내 → 칸막이 중앙 통로 → 앞쪽 브리지 → 화물 컨테이너 앞벽까지 걸림 없이 열려 있다.
                Vector3 gangStart = car.TransformPoint(new Vector3(0f, BridgeDeckY + 1.2f, -5.0f));
                Assert.IsTrue(Physics.Raycast(gangStart, car.forward, out RaycastHit insideHit, 25f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "컨테이너 앞벽까지 통로가 이어져야 합니다.");
                Assert.Greater(car.InverseTransformPoint(insideHit.point).z, 14.0f,
                    $"드릴카 원본 실내 → 앞쪽 연결 통로 → 화물 컨테이너 사이가 막혔습니다(hit={insideHit.collider.name}).");
            });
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
                // 1) 원본 드릴카 뒷문(차 로컬 z 약 -6.45): 큰 가구가 넉넉히 지나가는 폭·높이.
                float backWall = -4.03f * Scale;
                for (float x = -MinimumDoorWidth * 0.5f; x <= MinimumDoorWidth * 0.5f + 0.001f; x += 0.2f)
                {
                    for (float y = floor + 0.2f; y <= floor + MinimumDoorHeight + 0.001f; y += 0.4f)
                    {
                        Vector3 origin = car.TransformPoint(new Vector3(x, y, -12f));
                        bool hit = Physics.Raycast(origin, car.forward, out RaycastHit h, 20f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        float reached = hit ? car.InverseTransformPoint(h.point).z : float.PositiveInfinity;
                        Assert.Greater(reached, backWall + 3f,
                            $"드릴카 뒷문 (x {x:F1}, 바닥 위 {y - floor:F1}m) 이 {(hit ? h.collider.name : "-")} 에 막혀 있습니다.");
                    }
                }

                // 2) 드릴카 본체 → 앞쪽 기차형 연결 통로 → 화물 컨테이너 진입부도 큰 가구(침대 1.5m·옷장 2.1m)가 통과한다.
                for (float x = -1.05f; x <= 1.051f; x += 0.3f)
                {
                    for (float y = BridgeDeckY + 0.2f; y <= BridgeDeckY + 2.5f + 0.001f; y += 0.4f)
                    {
                        Vector3 origin = car.TransformPoint(new Vector3(x, y, 2.0f));
                        bool hit = Physics.Raycast(origin, car.forward, out RaycastHit h, 16f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        float reached = hit ? car.InverseTransformPoint(h.point).z : float.PositiveInfinity;
                        Assert.Greater(reached, 10.0f,
                            $"앞쪽 연결 통로 (x {x:F1}, 브리지 위 {y - BridgeDeckY:F1}m) 가 {(hit ? h.collider.name : "-")} 에 막혀 있습니다.");
                    }
                }
            });
        }

        [TestCase("Assets/Scenes/Stage1.unity")]
        [TestCase("Assets/Scenes/Tutorial.unity")]
        [TestCase("Assets/Scenes/Stage2.unity")]
        public void 아이템_선반은_드릴카_실내_벽에_서_있다(string scenePath)
        {
            WithScene(scenePath, scene =>
            {
                DrillCarSafeZone safe = Find<DrillCarSafeZone>(scene);
                Transform car = safe.transform.root;
                Transform anchor = safe.ItemShelfAnchor;
                Assert.IsNotNull(anchor, "선반 앵커가 없습니다.");
                Assert.IsTrue(OrientedBoxBounds(safe.transform, safe.Size).Contains(anchor.position),
                    "선반 앵커가 드릴카 실내 안전 구역 안에 있어야 합니다.");
                float anchorLocalX = car.InverseTransformPoint(anchor.position).x;
                Assert.That(anchorLocalX, Is.InRange(-2.8f, -1.8f), "선반이 드릴카 실내 왼쪽(-X) 벽에 붙어 있어야 합니다.");

                Assert.IsTrue(Physics.Raycast(anchor.position, -anchor.up, out RaycastHit top, 1f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "선반 앵커 아래에 선반 윗면이 없습니다.");
                Assert.AreEqual("DrillCar_ItemShelf", top.collider.name, "선반 앵커 아래가 선반이 아닙니다.");

                // 선반 밑은 드릴카 실내 바닥이다(바닥에 정확히 서 있다).
                float floor = InteriorFloorHeight(car);
                Bounds shelf = top.collider.bounds;
                Assert.AreEqual(car.position.y + floor, shelf.min.y, 0.1f, "선반이 드릴카 실내 바닥 위에 서 있지 않습니다.");

                // 2026-12-13 사용자 요청 "선반이 너무 크다 — 유저 크기에 맞게": 플레이어(키 1.3m, 눈높이 1.2m)보다 크게 솟지 않고,
                // 아이템을 올리는 가운데 칸이 눈높이 아래라 서서 내려다보인다. 예전 모델 선반(높이 약 3.4m)은 꺼져 있다.
                Assert.LessOrEqual(shelf.size.y, 1.5f, "선반이 플레이어 키보다 훨씬 크다");
                Assert.LessOrEqual(Mathf.Max(shelf.size.x, shelf.size.z), 2.6f, "선반이 너무 길다");
                float anchorAboveFloor = car.InverseTransformPoint(anchor.position).y - floor;
                Assert.That(anchorAboveFloor, Is.InRange(1.2f, 1.6f), "앵커는 선반 윗판 바로 위에 있어야 한다");
                foreach (Collider collider in car.GetComponentsInChildren<Collider>(true))
                    if (collider.name == "DrillCar_Shelf")
                        Assert.IsFalse(collider.gameObject.activeInHierarchy, "예전 대형 모델 선반은 꺼 둔다");
                // 선반 앞 실내 통로 바닥이 비어 있고 안전 구역 안이다.
                float shelfCenterZ = car.InverseTransformPoint(shelf.center).z;
                Vector3 front = car.TransformPoint(new Vector3(-1.1f, floor + 1.2f, shelfCenterZ));
                Assert.IsTrue(Physics.Raycast(front, -car.up, out RaycastHit frontFloor, 2.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "선반 앞 실내 바닥이 없습니다.");
                Assert.AreEqual(floor, car.InverseTransformPoint(frontFloor.point).y, 0.05f, "선반 앞 바닥이 실내 바닥 높이가 아닙니다.");
                Assert.IsTrue(OrientedBoxBounds(safe.transform, safe.Size).Contains(frontFloor.point + Vector3.up * 0.1f),
                    "선반 앞 바닥이 안전 구역 안에 있어야 합니다.");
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
                for (float z = 4.4f * Scale + DrillShiftZ; z <= 6.0f * Scale + DrillShiftZ; z += 0.1f * Scale)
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

            // 반출 구역 = 앞쪽 기차형 화물 컨테이너 칸(+Z). 전체 안전 구역(본체+통로+컨테이너) 안에 완전히 들어간다.
            Assert.Greater(car.InverseTransformPoint(delivery.transform.position).z, 7.5f,
                "반출 구역은 드릴카 앞쪽(+Z) 화물 컨테이너 칸 안에 있어야 합니다.");
            Assert.IsTrue(interior.Contains(delivery.transform.position), "반출 구역 중심이 드릴카/컨테이너 안전 구역 안에 없습니다.");
            Assert.IsTrue(interior.Contains(deliveryBounds.min + Vector3.one * 0.05f), "반출 구역 최소 모서리가 안전 구역 밖입니다.");
            Assert.IsTrue(interior.Contains(deliveryBounds.max - Vector3.one * 0.05f), "반출 구역 최대 모서리가 안전 구역 밖입니다.");
            Assert.GreaterOrEqual(delivery.Size.x, 5.0f, "컨테이너 반출 구역 폭이 좁습니다.");
            Assert.GreaterOrEqual(delivery.Size.z, 7.0f, "컨테이너 반출 구역 길이가 좁습니다.");
            // 실내 바닥에 놓인 가구·귀중품 원점이 구역에 든다.
            Vector3 floorProbe = delivery.transform.position;
            Assert.IsTrue(Physics.Raycast(floorProbe, Vector3.down, out RaycastHit floor, delivery.Size.y,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "반출 구역 아래에 컨테이너 바닥이 없습니다.");
            Assert.IsTrue(floor.collider.transform.IsChildOf(car), "반출 구역 아래 바닥이 드릴카/컨테이너 모델이어야 합니다.");
            Assert.IsTrue(deliveryBounds.Contains(floor.point + Vector3.up * 0.02f), "컨테이너 바닥에 놓인 재물이 반출 구역에서 빠집니다.");

            // 조립 영역은 여전히 차 밖 오른쪽(+X) 땅.
            Assert.Greater(car.InverseTransformPoint(assembly.transform.position).x, 0f, "조립 영역이 드릴카 기준 오른쪽(+X)에 없습니다.");
            Assert.IsFalse(assemblyBounds.Intersects(carBounds), $"조립 영역 {assemblyBounds} 이 드릴카 {carBounds} 와 겹칩니다.");
            Assert.IsFalse(assemblyBounds.Intersects(interior), "조립 영역이 실내 안전 구역과 겹칩니다.");
            Assert.AreEqual(ground, assembly.FloorHeight, GroundTolerance, "조립 영역 바닥이 드릴카가 선 땅 높이가 아닙니다.");
            AssertGroundBelow(assembly.AimPoint, ground, "조립 영역");
            AssertNoObstacle(assemblyBounds, ground, "조립 영역");

            // 커진 차체·연결 화물 컨테이너가 주변과 겹치지 않고, 원본 드릴카 뒷문 램프 앞 통로가 비어 있다.
            AssertNoObstacle(carBounds, ground, "드릴카+컨테이너", car);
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
