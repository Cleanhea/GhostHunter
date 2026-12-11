using System.Linq;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>입 운반 순수 규칙·설정 원문 값·입력 바인딩 → docs/project/theft-system.md §3·§5.</summary>
    public sealed class MouthCarryRulesTests
    {
        private const string SettingsPath = "Assets/Settings/Gameplay/MouthCarrySettings_Default.asset";
        private const string InputPath = "Assets/InputSystem_Actions.inputactions";

        [TestCase(10, 0, false, BiteDecision.Swallow)]
        [TestCase(100, 0, false, BiteDecision.Swallow)]
        [TestCase(30, 70, false, BiteDecision.Swallow)]
        [TestCase(31, 70, false, BiteDecision.NoSpace)]
        [TestCase(100, 1, false, BiteDecision.NoSpace)]
        [TestCase(101, 0, false, BiteDecision.Drag)]
        [TestCase(101, 90, false, BiteDecision.Drag)]
        [TestCase(5, 0, true, BiteDecision.BusyDragging)]
        public void 물기_판정은_원문_표를_따른다(int item, int used, bool dragging, BiteDecision expected)
        {
            Assert.AreEqual(expected, LootRules.DecideBite(item, used, 100, dragging));
        }

        [Test]
        public void 끌기로_지정하면_크기와_상관없이_끈다()
        {
            Assert.AreEqual(BiteDecision.Drag, LootRules.DecideBite(1, 0, 100, false, mustDrag: true));
            Assert.AreEqual(BiteDecision.BusyDragging, LootRules.DecideBite(1, 0, 100, true, mustDrag: true));
        }

        [Test]
        public void 가구마다_지정한_값이_자동_값보다_먼저다()
        {
            // 지정 없음 → 자동 용량·무게·가격.
            LootMetrics auto = LootRules.ResolveFurniture(LootCarryMode.Auto, 0, -1, 0, 56, 2, 100, 25, 50);
            Assert.AreEqual(56, auto.Capacity);
            Assert.AreEqual(2, auto.Weight);
            Assert.AreEqual(5, auto.Price);
            Assert.IsFalse(auto.MustDrag);

            // 입으로 지정 → 자동 용량이 커도 최대 용량으로 자른다.
            LootMetrics mouth = LootRules.ResolveFurniture(LootCarryMode.Mouth, 0, -1, 0, 1042, 15, 100, 25, 50);
            Assert.AreEqual(100, mouth.Capacity);
            Assert.AreEqual(BiteDecision.Swallow, LootRules.DecideBite(mouth.Capacity, 0, 100, false, mouth.MustDrag));

            // 끌기로 지정 → 작아도 끈다. 가격은 끄는 가구 값.
            LootMetrics drag = LootRules.ResolveFurniture(LootCarryMode.Drag, 0, -1, 0, 9, 1, 100, 25, 50);
            Assert.IsTrue(drag.MustDrag);
            Assert.AreEqual(10, drag.Price);
            Assert.AreEqual(BiteDecision.Drag, LootRules.DecideBite(drag.Capacity, 0, 100, false, drag.MustDrag));

            // 직접 넣은 용량·무게·가치가 먼저.
            LootMetrics manual = LootRules.ResolveFurniture(LootCarryMode.Auto, 40, 7, 3, 999, 99, 100, 25, 50);
            Assert.AreEqual(40, manual.Capacity);
            Assert.AreEqual(7, manual.Weight);
            Assert.AreEqual(3, manual.Price);
            Assert.AreEqual(BiteDecision.Swallow, LootRules.DecideBite(manual.Capacity, 0, 100, false, manual.MustDrag));
        }

        [TestCase(0, 1f)]
        [TestCase(1, 0.97f)]
        [TestCase(10, 0.7f)]
        [TestCase(20, 0.4f)]
        [TestCase(50, 0.4f)]
        public void 무게_1점당_3퍼센트_최대_60퍼센트_감속(int weight, float expected)
        {
            Assert.AreEqual(expected, LootRules.SpeedMultiplier(weight, 0.03f, 0.6f), 0.0001f);
        }

        [TestCase(0, 0)]
        [TestCase(29, 0)]
        [TestCase(30, 1)]
        [TestCase(59, 1)]
        [TestCase(60, 2)]
        [TestCase(89, 2)]
        [TestCase(90, 3)]
        [TestCase(100, 3)]
        public void 볼은_30_60_90_단계에서만_부푼다(int used, int stage)
        {
            Assert.AreEqual(stage, LootRules.CheekStage(used, 30, 60, 90));
        }

        [Test]
        public void 자동_용량은_부피에_비례하고_최솟값이_있다()
        {
            Assert.AreEqual(1, LootRules.CapacityFromVolume(0f, 250f, 1));
            Assert.AreEqual(25, LootRules.CapacityFromVolume(0.1f, 250f, 1));
            Assert.AreEqual(250, LootRules.CapacityFromVolume(1f, 250f, 1));
            Assert.AreEqual(10, LootRules.WeightFromMass(40f, 0.25f));
        }

        [Test]
        public void 가구_가격은_정신력_금액표_안에서_고른다()
        {
            Assert.AreEqual(2, LootRules.FurniturePrice(10, 25, 50, 100));
            Assert.AreEqual(3, LootRules.FurniturePrice(40, 25, 50, 100));
            Assert.AreEqual(5, LootRules.FurniturePrice(100, 25, 50, 100));
            Assert.AreEqual(10, LootRules.FurniturePrice(300, 25, 50, 100));
            foreach (int capacity in new[] { 1, 26, 51, 101 })
                CollectionAssert.Contains(LootRules.Prices, LootRules.FurniturePrice(capacity, 25, 50, 100));
        }

        [Test]
        public void 부피는_꺼진_콜라이더도_정의로_잰다()
        {
            var root = new GameObject("VolumeProbe");
            try
            {
                var box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(0.5f, 1f, 2f);
                box.enabled = false;
                var child = new GameObject("Child").AddComponent<BoxCollider>();
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = new Vector3(0f, 1f, 0f);
                child.size = new Vector3(0.5f, 1f, 2f);
                // 두 상자를 감싸는 상자: 0.5 × 2 × 2.
                Assert.AreEqual(2f, LootRules.MeasureVolume(root.transform, root.GetComponentsInChildren<Collider>(true)), 0.0001f);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void 물린_점은_스냅_시간_동안_입까지_당겨_올라온다()
        {
            Vector3 bite = new(0f, 0.2f, 2f);
            Vector3 mouth = new(0f, 0.8f, 0.3f);
            Assert.AreEqual(bite, FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 0f));
            Assert.AreEqual(mouth, FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 1f));
            Assert.AreEqual(mouth, FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 3f), "스냅 뒤에는 입에 붙어 있다");
            Vector3 half = FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 0.5f);
            Assert.AreEqual(((bite + mouth) * 0.5f).z, half.z, 0.0001f);
        }

        [Test]
        public void 설정_에셋은_원문_값을_쓴다()
        {
            var settings = AssetDatabase.LoadAssetAtPath<MouthCarrySettings>(SettingsPath);
            Assert.IsNotNull(settings, SettingsPath);
            Assert.AreEqual(100, settings.MouthCapacity);
            Assert.AreEqual(0.03f, settings.SpeedPenaltyPerWeight, 0.0001f);
            Assert.AreEqual(0.6f, settings.MaxSpeedPenalty, 0.0001f);
            Assert.AreEqual(30, settings.CheekStage1);
            Assert.AreEqual(60, settings.CheekStage2);
            Assert.AreEqual(90, settings.CheekStage3);
            Assert.AreEqual(2f, settings.SpitRepeatInterval, 0.0001f);
            Assert.Less(settings.DragVerticalMaxAcceleration, 9.81f, "수직 구동이 중력보다 작아야 바닥에 끌리고 난간 밖에서 떨어진다");
            Assert.Greater(settings.DragTetherMaxDistance, settings.DragTetherSlack);
            Assert.IsTrue(settings.BiteViewmodelEnabled, "1인칭 두더지 주둥이·앞니 뷰모델이 기본 켜져 있어야 한다");
            Assert.Greater(settings.BiteEffectScale, 0f);
            Assert.Greater(settings.BiteSfxVolume, 0f);
            Assert.Greater(settings.DragScrapeVolume, 0f);
        }

        [Test]
        public void 끌기_구속은_여유_안_이동은_유지하고_막힌_가구를_벗어나지_못하게_잡아둔다()
        {
            Vector3 feet = Vector3.zero;
            Vector3 mouthOffset = new(0f, 0.96f, 0.38f);
            Vector3 grip = new(0f, 0.96f, 0.38f);

            // 여유(0.08m) 안의 짧은 이동은 방해하지 않는다.
            Vector3 smallDisp = new(0f, 0f, -0.04f);
            float vy = -2f;
            DragTether.ApplyConstraint(feet, mouthOffset, grip, Vector3.zero, 25f, 20f,
                0.08f, 0.25f, 28f, 0.35f, 0.25f, grounded: true, deltaTime: 0.02f, ref smallDisp, ref vy);
            Assert.AreEqual(-0.04f, smallDisp.z, 0.0001f);

            // 막힌 가구(속도 0)에서 멀리 걸어가려 하면 최대 구속 거리(0.25m) 안으로 잡아둔다.
            Vector3 awayDisp = new(0f, 0f, -0.6f);
            DragTether.ApplyConstraint(feet, mouthOffset, grip, Vector3.zero, 25f, 20f,
                0.08f, 0.25f, 28f, 0.35f, 0.25f, grounded: true, deltaTime: 0.02f, ref awayDisp, ref vy);
            float finalDist = Mathf.Abs((feet.z + mouthOffset.z + awayDisp.z) - grip.z);
            Assert.LessOrEqual(finalDist, 0.251f, "막힌 가구에서 최대 구속 거리보다 멀어졌다");
        }

        [Test]
        public void 가구가_외부_물리로_밀리거나_무거울수록_플레이어가_더_강하게_딸려간다()
        {
            Vector3 feet = Vector3.zero;
            Vector3 mouthOffset = new(0f, 0.96f, 0.38f);
            Vector3 grip = new(0.2f, 0.96f, 0.38f); // 오른쪽으로 0.2m 밀린 상태
            Vector3 gripVel = new(8f, 0f, 0f);

            Vector3 lightDisp = Vector3.zero;
            float vyLight = -2f;
            DragTether.ApplyConstraint(feet, mouthOffset, grip, gripVel, 8f, 20f,
                0.08f, 0.25f, 28f, 0.35f, 0.25f, grounded: true, deltaTime: 0.02f, ref lightDisp, ref vyLight);

            Vector3 heavyDisp = Vector3.zero;
            float vyHeavy = -2f;
            DragTether.ApplyConstraint(feet, mouthOffset, grip, gripVel, 25f, 20f,
                0.08f, 0.25f, 28f, 0.35f, 0.25f, grounded: true, deltaTime: 0.02f, ref heavyDisp, ref vyHeavy);

            Assert.Greater(lightDisp.x, 0f, "가구가 밀리는 방향으로 플레이어도 끌려야 한다");
            Assert.Greater(heavyDisp.x, lightDisp.x, "무거운 가구일수록 플레이어를 더 강하게 끌어당겨야 한다");
        }

        [Test]
        public void 끌기_수직_구속은_점프를_눌러주고_올라가는_가구에는_매달려_올라간다()
        {
            Vector3 feet = Vector3.zero;
            Vector3 mouthOffset = new(0f, 0.96f, 0.38f);

            // 바닥에 붙은 가구를 문 채 위로 뛰면 아래로 당겨 상승 속도를 꺾는다.
            Vector3 lowGrip = new(0f, 0.96f, 0.38f);
            Vector3 jumpDisp = new(0f, 0.5f, 0f);
            float jumpVy = 6f;
            DragTether.ApplyConstraint(feet, mouthOffset, lowGrip, Vector3.zero, 25f, 20f,
                0.08f, 0.25f, 28f, 0.35f, 0.25f, grounded: false, deltaTime: 0.02f, ref jumpDisp, ref jumpVy);
            Assert.LessOrEqual(jumpDisp.y, 0.251f, "무거운 가구를 문 채 높이 뛸 수 없어야 한다");
            Assert.LessOrEqual(jumpVy, 0.001f);

            // 가구가 위로 올라가면(리프트·충격) 플레이어도 위로 매달려 올라간다.
            Vector3 highGrip = new(0f, 1.8f, 0.38f);
            Vector3 riseDisp = new(0f, -0.04f, 0f);
            float riseVy = -2f;
            DragTether.ApplyConstraint(feet, mouthOffset, highGrip, new Vector3(0f, 3f, 0f), 25f, 20f,
                0.08f, 0.25f, 28f, 0.35f, 0.25f, grounded: true, deltaTime: 0.02f, ref riseDisp, ref riseVy);
            Assert.Greater(riseDisp.y, 0.3f, "올라가는 가구가 플레이어를 위로 끌어올려야 한다");
            Assert.GreaterOrEqual(riseVy, 3f);
        }

        [Test]
        public void 초기_물기_간격은_스냅_시간에_걸쳐_부드럽게_구속_거리로_좁혀진다()
        {
            Assert.AreEqual(1.4f, DragTether.AllowedHorizontalDistance(1.4f, 0.25f, 0.2f, 0f), 0.0001f);
            Assert.AreEqual(0.825f, DragTether.AllowedHorizontalDistance(1.4f, 0.25f, 0.2f, 0.1f), 0.0001f);
            Assert.AreEqual(0.25f, DragTether.AllowedHorizontalDistance(1.4f, 0.25f, 0.2f, 0.2f), 0.0001f);
            Assert.AreEqual(0.25f, DragTether.AllowedHorizontalDistance(0.1f, 0.25f, 0.2f, 0f), 0.0001f);
        }

        [Test]
        public void 물기는_F_뱉기는_R_헤드라이트는_G이고_휠_회전은_없다()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
            Assert.IsNotNull(asset, InputPath);
            InputActionMap map = asset.FindActionMap("Player", true);
            Assert.IsNull(map.FindAction("RotateFurniture"));
            Assert.IsNull(map.FindAction("RotateFurnitureMode"));
            Assert.AreEqual("<Keyboard>/f", KeyboardPath(map.FindAction("Bite", true)));
            Assert.AreEqual("<Keyboard>/r", KeyboardPath(map.FindAction("Spit", true)));
            Assert.AreEqual("<Keyboard>/g", KeyboardPath(map.FindAction("Headlamp", true)));
            foreach (InputAction action in map.actions.Where(a => a.name != "Bite"))
                Assert.IsFalse(action.bindings.Any(b => b.path == "<Keyboard>/f"), $"{action.name} 이 F 를 쓴다");
        }

        private static string KeyboardPath(InputAction action)
            => action.bindings.First(b => b.path.StartsWith("<Keyboard>")).path;

        [Test]
        public void 두더지_1인칭_주둥이_앞니_메시는_5서브메시와_외향_와인딩을_유지한다()
        {
            Mesh upper = MoleMouthMeshBuilder.BuildUpperJawMesh();
            Mesh lower = MoleMouthMeshBuilder.BuildLowerJawMesh();
            Material[] materials = MoleMouthMeshBuilder.CreateRuntimeMaterials();
            try
            {
                AssertValidOutwardMesh(upper, "UpperJaw");
                AssertValidOutwardMesh(lower, "LowerJaw");
                Assert.AreEqual(MoleMouthMeshBuilder.SubmeshCount, materials.Length);
                for (int i = 0; i < materials.Length; i++)
                    Assert.IsNotNull(materials[i], $"머티리얼 {i} 이 비어 있다");
            }
            finally
            {
                Object.DestroyImmediate(upper);
                Object.DestroyImmediate(lower);
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null)
                        Object.DestroyImmediate(materials[i]);
            }
        }

        [Test]
        public void 입_운반_합성_효과음은_모두_유한하고_무음이_아니며_클리핑이_없다()
        {
            AssertValidWaveform(MouthCarryEffectRunner.BuildBiteDragSfxSamples(), "BiteDrag");
            AssertValidWaveform(MouthCarryEffectRunner.BuildBiteSwallowSfxSamples(), "BiteSwallow");
            AssertValidWaveform(MouthCarryEffectRunner.BuildSpitSfxSamples(), "Spit");
            AssertValidWaveform(MouthCarryEffectRunner.BuildReleaseSfxSamples(), "Release");
            AssertValidWaveform(MouthCarryEffectRunner.BuildDeliveryChimeSfxSamples(), "DeliveryChime");
            AssertValidWaveform(MouthCarryEffectRunner.BuildDragScrapeLoopSamples(), "DragScrapeLoop");
        }

        [Test]
        public void 끌기_장력과_턱_물기_곡선이_예비_벌림과_콱_닫힘을_만든다()
        {
            Vector3 mouth = Vector3.zero;
            float relaxed = PlayerMouthVisuals.ComputeDragTension(mouth, new Vector3(0f, 0f, 0.02f), 0.08f, 0.25f);
            float mid = PlayerMouthVisuals.ComputeDragTension(mouth, new Vector3(0f, 0f, 0.16f), 0.08f, 0.25f);
            float strained = PlayerMouthVisuals.ComputeDragTension(mouth, new Vector3(0f, 0f, 0.35f), 0.08f, 0.25f);
            Assert.AreEqual(0f, relaxed, 0.0001f);
            Assert.Greater(mid, 0.2f);
            Assert.Less(mid, 0.9f);
            Assert.AreEqual(1f, strained, 0.0001f);

            PlayerMouthVisuals.EvaluateJawAction(PlayerMouthVisuals.JawAction.DragChomp, 0.33f,
                out float openUpper, out float openLower, out _);
            PlayerMouthVisuals.EvaluateJawAction(PlayerMouthVisuals.JawAction.DragChomp, 0.65f,
                out float clampUpper, out float clampLower, out Vector3 clampPos);
            Assert.Less(openUpper, -10f, "예비 동작에서 상악이 위로 열려야 한다");
            Assert.Greater(openLower, 20f, "예비 동작에서 하악이 아래로 벌어져야 한다");
            Assert.Greater(clampUpper, 0f, "깨무는 순간 상악 앞니가 아래로 찍혀야 한다");
            Assert.Less(clampLower, 0f, "깨무는 순간 하악이 위로 맞물려야 한다");
            Assert.Greater(clampPos.z, 0.01f, "깨무는 순간 주둥이가 앞으로 런지해야 한다");
        }

        private static void AssertValidOutwardMesh(Mesh mesh, string label)
        {
            Assert.IsNotNull(mesh, label);
            Assert.AreEqual(MoleMouthMeshBuilder.SubmeshCount, mesh.subMeshCount, $"{label} 서브메시 수");
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            Assert.Greater(verts.Length, 100, $"{label} 정점 수");
            Assert.AreEqual(verts.Length, norms.Length, $"{label} 법선 수");

            int totalTris = 0;
            int flipped = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] tris = mesh.GetTriangles(s);
                Assert.Greater(tris.Length, 0, $"{label} submesh {s} 삼각형이 비어 있다");
                for (int i = 0; i < tris.Length; i += 3)
                {
                    totalTris++;
                    Vector3 a = verts[tris[i]];
                    Vector3 b = verts[tris[i + 1]];
                    Vector3 c = verts[tris[i + 2]];
                    Vector3 face = Vector3.Cross(b - a, c - a);
                    if (face.sqrMagnitude < 1e-12f)
                        continue;
                    Vector3 avgNorm = norms[tris[i]] + norms[tris[i + 1]] + norms[tris[i + 2]];
                    if (Vector3.Dot(face.normalized, avgNorm.normalized) < -0.05f)
                        flipped++;
                }
            }

            Assert.Greater(totalTris, 100, $"{label} 총 삼각형 수");
            Assert.AreEqual(0, flipped, $"{label} 에 뒤집힌(내향) 삼각형이 {flipped}개 있다");
        }

        private static void AssertValidWaveform(float[] samples, string label)
        {
            Assert.IsNotNull(samples, label);
            Assert.Greater(samples.Length, 1000, $"{label} 표본 수");
            float peak = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float s = samples[i];
                Assert.IsTrue(float.IsFinite(s), $"{label}[{i}] 가 NaN/Infinity");
                Assert.LessOrEqual(Mathf.Abs(s), 1.0001f, $"{label}[{i}] 클리핑 초과");
                peak = Mathf.Max(peak, Mathf.Abs(s));
            }
            Assert.Greater(peak, 0.1f, $"{label} 이 무음에 가깝다 (peak={peak})");
        }
    }
}
