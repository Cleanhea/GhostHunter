using System.IO;
using GhostHunter.Gameplay.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>탐지 입력·대상 스캐폴드·설정 에셋의 파일 배선을 확인한다.</summary>
    public sealed class DetectionSkillWiringTests
    {
        private const string InputActionsPath = "Assets/InputSystem_Actions.inputactions";
        private const string ControllerPath =
            "Assets/Scripts/Gameplay/Player/DetectionSkillController.cs";
        private const string MarkerPath =
            "Assets/Scripts/Gameplay/Player/DetectionTargetMarker.cs";

        private static readonly string[] IconPaths =
        {
            "Assets/Sprite/Skill_icon/ICON_ detection_on.png",
            "Assets/Sprite/Skill_icon/ICON_ detection_off.png",
            "Assets/Sprite/Skill_icon/ICON_excavation_on.png",
            "Assets/Sprite/Skill_icon/ICON_excavation_off.png",
        };

        [Test]
        public void Player_Detect_액션은_Q키에_바인딩되어_있다()
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            Assert.IsNotNull(actions, $"{InputActionsPath} 를 찾지 못했습니다.");

            InputAction detect = actions.FindAction("Player/Detect", false);
            Assert.IsNotNull(detect, "Player/Detect 액션이 없습니다.");

            bool hasKeyboardQ = false;
            foreach (InputBinding binding in detect.bindings)
                hasKeyboardQ |= binding.path == "<Keyboard>/q";

            Assert.IsTrue(hasKeyboardQ, "Player/Detect 액션에 Q키 바인딩이 없습니다.");
        }

        [Test]
        public void 탐지_컨트롤러는_로컬_전용이고_네트워크_상태를_복제하지_않는다()
        {
            Assert.IsTrue(File.Exists(ControllerPath), $"{ControllerPath} 파일이 없습니다.");
            string source = File.ReadAllText(ControllerPath);

            Assert.IsTrue(source.Contains("IsOwner"), "탐지 컨트롤러에 소유자 게이팅이 없습니다.");
            Assert.IsFalse(source.Contains("NetworkVariable"), "탐지는 NetworkVariable을 사용하면 안 됩니다.");
            Assert.IsFalse(source.Contains("[Rpc("), "탐지는 RPC를 사용하면 안 됩니다.");
        }

        [Test]
        public void 탐지_대상은_활성_마커만_표시한다()
        {
            Assert.IsTrue(File.Exists(MarkerPath), $"{MarkerPath} 파일이 없습니다.");
            string source = File.ReadAllText(MarkerPath);

            Assert.IsTrue(source.Contains("_targetActive"), "마커 활성 상태 필드가 없습니다.");
            Assert.IsTrue(source.Contains("DetectionTargetKind"), "마커 종류 enum이 없습니다.");
            Assert.IsTrue(source.Contains("if (!_targetActive"), "비활성 마커를 건너뛰는 판정이 없습니다.");
        }

        [Test]
        public void 스킬_아이콘_4장은_Sprite_서브에셋으로_로드된다()
        {
            foreach (string path in IconPaths)
            {
                Assert.IsTrue(File.Exists(path), $"{path} 파일이 없습니다.");
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.IsNotNull(importer, $"{path} TextureImporter를 읽지 못했습니다.");
                Assert.AreEqual(
                    SpriteImportMode.Single,
                    importer.spriteImportMode,
                    $"{path} 는 SpriteImportMode.Single이어야 합니다.");

                var sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>(path);
                Assert.IsNotNull(sprite, $"{path} Sprite 서브 에셋을 읽지 못했습니다.");
            }
        }

        [Test]
        public void 탐지_설정의_기획값은_5초_표시와_10초_쿨타임이다()
        {
            var settings = ScriptableObject.CreateInstance<DetectionSkillSettings>();
            try
            {
                Assert.AreEqual(5f, settings.DisplayDurationSeconds, 0.001f);
                Assert.AreEqual(10f, settings.CooldownSeconds, 0.001f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void 재물_가치_등급은_4단계_색상으로_구분되고_최고가_강조_배율이_1보다_크다()
        {
            var settings = AssetDatabase.LoadAssetAtPath<DetectionSkillSettings>(
                "Assets/Settings/Gameplay/DetectionSkillSettings_Default.asset");
            Assert.IsNotNull(settings, "기본 DetectionSkillSettings 에셋을 찾지 못했습니다.");

            Assert.AreEqual(DetectionValueTier.Low, settings.ClassifyValueTier(1));
            Assert.AreEqual(DetectionValueTier.Low, settings.ClassifyValueTier(2));
            Assert.AreEqual(DetectionValueTier.Medium, settings.ClassifyValueTier(3));
            Assert.AreEqual(DetectionValueTier.Medium, settings.ClassifyValueTier(4));
            Assert.AreEqual(DetectionValueTier.High, settings.ClassifyValueTier(5));
            Assert.AreEqual(DetectionValueTier.High, settings.ClassifyValueTier(9));
            Assert.AreEqual(DetectionValueTier.Premium, settings.ClassifyValueTier(10));
            Assert.AreEqual(DetectionValueTier.Premium, settings.ClassifyValueTier(50));

            Color low = settings.ColorForTier(DetectionValueTier.Low);
            Color med = settings.ColorForTier(DetectionValueTier.Medium);
            Color high = settings.ColorForTier(DetectionValueTier.High);
            Color premium = settings.ColorForTier(DetectionValueTier.Premium);

            Assert.Greater(low.g, low.r, "저가($2 이하)는 초록 계열이어야 한다");
            Assert.Greater(med.b, med.r, "일반($3~$4)은 하늘/파랑 계열이어야 한다");
            Assert.Greater(high.b, high.g, "고가($5~$9)는 보라 계열이어야 한다");
            Assert.Greater(premium.r, premium.b, "최고가($10 이상)는 황금 계열이어야 한다");
            Assert.Greater(premium.g, premium.b, "최고가($10 이상)는 황금 계열이어야 한다");
            Assert.AreNotEqual(low, med);
            Assert.AreNotEqual(med, high);
            Assert.AreNotEqual(high, premium);
            Assert.Greater(settings.PremiumGlowMultiplier, 1f, "최고가 황금은 발광 강조 배율이 1보다 커야 한다");
        }

        [Test]
        public void 리프트_프리팹은_반출_비허용이고_일반_가구_프리팹은_반출_허용이다()
        {
            GameObject lift = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Map/Lift.prefab");
            Assert.IsNotNull(lift);
            var liftGrab = lift.GetComponent<GhostHunter.Gameplay.Furniture.FurnitureGrabTarget>();
            Assert.IsNotNull(liftGrab);
            var liftSerialized = new SerializedObject(liftGrab);
            Assert.IsFalse(liftSerialized.FindProperty("_deliverable").boolValue,
                "리프트 본체는 반출 비허용(_deliverable=false)이어야 한다");

            foreach (string path in new[]
            {
                "Assets/Prefabs/Furniture/Chair_0.5x0.5.prefab",
                "Assets/Prefabs/Furniture/Tutorial_Lamp.prefab",
                "Assets/Prefabs/Furniture/Stage2/Stage2_Sofa.prefab",
            })
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                var grab = prefab.GetComponent<GhostHunter.Gameplay.Furniture.FurnitureGrabTarget>();
                Assert.IsNotNull(grab, path);
                Assert.IsTrue(new SerializedObject(grab).FindProperty("_deliverable").boolValue,
                    $"{path} 는 반출 허용(_deliverable=true)이어야 한다");
            }
        }
    }
}
