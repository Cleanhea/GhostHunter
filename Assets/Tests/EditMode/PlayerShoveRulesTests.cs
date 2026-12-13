using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>맨손 플레이어 밀치기(throw-system.md §6)의 방향·속도·넉백 감속·서버 거리 허용치를 검증한다.</summary>
    public sealed class PlayerShoveRulesTests
    {
        [Test]
        public void ResolveDirection_조준_방향을_수평으로_눕힌다()
        {
            Vector3 direction = PlayerShoveRules.ResolveDirection(new Vector3(0f, -0.6f, 0.8f), Vector3.right);

            Assert.AreEqual(0f, direction.y, 0.0001f);
            Assert.AreEqual(1f, direction.magnitude, 0.0001f);
            Assert.AreEqual(1f, direction.z, 0.0001f);
        }

        [Test]
        public void ResolveDirection_거의_수직으로_보면_대상_방향을_쓴다()
        {
            Vector3 direction = PlayerShoveRules.ResolveDirection(Vector3.down, new Vector3(2f, 1f, 0f));

            Assert.AreEqual(Vector3.right, direction);
        }

        [Test]
        public void ResolveDirection_둘_다_수평_성분이_없으면_영벡터다()
        {
            Assert.AreEqual(Vector3.zero, PlayerShoveRules.ResolveDirection(Vector3.up, Vector3.up));
        }

        [Test]
        public void DeflectFromFrontBlocker_옆이나_바깥으로_밀치면_원래_방향을_유지한다()
        {
            Vector3 open = Vector3.right;

            Vector3 side = PlayerShoveRules.DeflectFromFrontBlocker(Vector3.forward, open);
            Assert.AreEqual(Vector3.forward.x, side.x, 0.0001f);
            Assert.AreEqual(Vector3.forward.z, side.z, 0.0001f);

            Vector3 outward = PlayerShoveRules.DeflectFromFrontBlocker(Vector3.right, open);
            Assert.AreEqual(Vector3.right.x, outward.x, 0.0001f);
            Assert.AreEqual(Vector3.right.z, outward.z, 0.0001f);
        }

        [Test]
        public void DeflectFromFrontBlocker_기기_정면으로_밀치면_바깥_통로로_반사된다()
        {
            Vector3 open = Vector3.right;

            // 대각선으로 기기 쪽(-X, +Z) 밀치기 → (+X, +Z) 로 반사.
            Vector3 diag = PlayerShoveRules.DeflectFromFrontBlocker(new Vector3(-1f, 0f, 1f), open);
            Assert.Greater(diag.x, 0.5f, "기기 바깥(+X) 방향으로 반사돼야 한다");
            Assert.Greater(diag.z, 0.5f, "측면(+Z) 성분은 유지돼야 한다");
            Assert.AreEqual(0f, diag.y, 0.0001f);
            Assert.AreEqual(1f, diag.magnitude, 0.0001f);

            // 정면 직각(-X) 밀치기 → 바깥(+X) + 측면 성분으로 가해자를 비켜 튕겨 나간다.
            Vector3 straight = PlayerShoveRules.DeflectFromFrontBlocker(Vector3.left, open);
            Assert.Greater(Vector3.Dot(straight, open), 0.5f, "기기 바깥(+X)으로 튕겨 나와야 한다");
            Assert.Greater(Mathf.Abs(straight.z), 0.3f, "가해자와 정면 충돌을 피하도록 측면 성분이 섞여야 한다");
            Assert.AreEqual(0f, straight.y, 0.0001f);
            Assert.AreEqual(1f, straight.magnitude, 0.0001f);

            Assert.AreEqual(Vector3.zero, PlayerShoveRules.DeflectFromFrontBlocker(Vector3.zero, open));
        }

        [Test]
        public void KnockbackVelocity_힘_비율만큼_수평과_위_속도를_낸다()
        {
            Vector3 velocity = PlayerShoveRules.KnockbackVelocity(Vector3.forward, 0.5f, 10f, 2f);

            Assert.AreEqual(5f, velocity.z, 0.0001f);
            Assert.AreEqual(1f, velocity.y, 0.0001f);
            Assert.AreEqual(0f, velocity.x, 0.0001f);
        }

        [Test]
        public void KnockbackVelocity_비율은_0과_1로_자른다()
        {
            Assert.AreEqual(10f, PlayerShoveRules.KnockbackVelocity(Vector3.forward, 3f, 10f, 0f).z, 0.0001f);
            Assert.AreEqual(Vector3.zero, PlayerShoveRules.KnockbackVelocity(Vector3.forward, -1f, 10f, 2f));
        }

        [Test]
        public void DecayKnockback_감속만큼_줄고_0_아래로_뒤집히지_않는다()
        {
            Vector3 after = PlayerShoveRules.DecayKnockback(new Vector3(0f, 0f, 9f), 18f, 0.1f);
            Assert.AreEqual(7.2f, after.z, 0.0001f);

            Assert.AreEqual(Vector3.zero, PlayerShoveRules.DecayKnockback(new Vector3(0f, 0f, 1f), 18f, 1f));
        }

        [Test]
        public void ServerReach_지연_여유와_몸_반지름을_더한다()
        {
            Assert.AreEqual(2f * 1.2f + 0.8f, PlayerShoveRules.ServerReach(2f), 0.0001f);
        }

        [Test]
        public void 밀치기는_차징_없이_한_번에_최대_속도로_민다()
        {
            var settings = ScriptableObject.CreateInstance<MouthCarrySettings>();
            try
            {
                Vector3 velocity = PlayerShoveRules.KnockbackVelocity(
                    Vector3.forward, 1f, settings.ShoveMaxSpeed, settings.ShoveUpwardSpeed);
                Assert.AreEqual(settings.ShoveMaxSpeed, new Vector3(velocity.x, 0f, velocity.z).magnitude, 0.0001f);
                Assert.AreEqual(settings.ShoveUpwardSpeed, velocity.y, 0.0001f);
                string source = System.IO.File.ReadAllText(
                    "Assets/Scripts/Gameplay/Interaction/PlayerShoveController.cs");
                Assert.IsTrue(source.Contains("AttackPressedThisFrame"), "누르는 순간 민다");
                Assert.IsFalse(source.Contains("AttackReleasedThisFrame"), "떼기를 기다리는 차징이 남아 있다");
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void ComputeImpactPoint_밀치는_사람과_대상_사이_가슴_높이를_반환한다()
        {
            Vector3 impact = PlayerShoveRules.ComputeImpactPoint(
                new Vector3(1f, 0f, 0f),
                new Vector3(1f, 0f, 2f));

            Assert.AreEqual(1f, impact.x, 0.0001f);
            Assert.AreEqual(0.95f, impact.y, 0.0001f);
            Assert.AreEqual(1.16f, impact.z, 0.0001f);

            Vector3 custom = PlayerShoveRules.ComputeImpactPoint(Vector3.zero, new Vector3(4f, 2f, 0f), 1.1f);
            Assert.AreEqual(2.32f, custom.x, 0.0001f);
            Assert.AreEqual(1.16f + 1.1f, custom.y, 0.0001f);
        }

        [Test]
        public void MouthCarrySettings_기본_에셋의_밀치기_이펙트_값이_유효하다()
        {
            MouthCarrySettings asset = AssetDatabase.LoadAssetAtPath<MouthCarrySettings>(
                "Assets/Settings/Gameplay/MouthCarrySettings_Default.asset");
            Assert.IsNotNull(asset, "기본 MouthCarrySettings 에셋을 찾을 수 없습니다.");
            Assert.Greater(asset.ShoveEffectScale, 0f);
            Assert.Greater(asset.ShoveCameraPunchScale, 0f);
            Assert.Greater(asset.ShoveSfxVolume, 0f);
            Assert.LessOrEqual(asset.ShoveSfxVolume, 1f);
        }

        [Test]
        public void BuildShoveSfxSamples_유한하고_무음이_아니며_클리핑이_없다()
        {
            float[] samples = PlayerShoveImpactEffect.BuildShoveSfxSamples();
            Assert.Greater(samples.Length, 4000, "효과음 길이가 너무 짧다");

            float peak = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float s = samples[i];
                Assert.IsTrue(float.IsFinite(s), $"샘플 {i} 가 유한하지 않다");
                float abs = Mathf.Abs(s);
                Assert.LessOrEqual(abs, 1f, $"샘플 {i} 클리핑: {s}");
                if (abs > peak)
                    peak = abs;
            }

            Assert.Greater(peak, 0.35f, "밀치기 효과음이 지나치게 작거나 무음이다");

            int tailStart = Mathf.FloorToInt(samples.Length * 0.95f);
            float tailPeak = 0f;
            for (int i = tailStart; i < samples.Length; i++)
            {
                float abs = Mathf.Abs(samples[i]);
                if (abs > tailPeak)
                    tailPeak = abs;
            }

            Assert.Less(tailPeak, peak * 0.25f, "효과음 끝부분이 자연스럽게 감쇠해야 한다");
        }

        [Test]
        public void 야구배트_설정과_직접제작_메시_머티리얼_퀵슬롯이_모두_배선되어_있다()
        {
            MouthCarrySettings settings = AssetDatabase.LoadAssetAtPath<MouthCarrySettings>(
                "Assets/Settings/Gameplay/MouthCarrySettings_Default.asset");
            Assert.IsNotNull(settings);
            Assert.Greater(settings.BatShoveMaxSpeed, settings.ShoveMaxSpeed * 2f,
                "배트는 맨손보다 2배 이상 강하게 밀어야 한다");
            Assert.Greater(settings.BatShoveUpwardSpeed, settings.ShoveUpwardSpeed * 2f,
                "배트는 맨손보다 훨씬 높게 띄워야 한다");
            Assert.Greater(settings.BatShoveMaxDistance, settings.ShoveMaxDistance);

            Mesh batMesh = settings.BatMesh;
            Assert.IsNotNull(batMesh, "SM_BaseballBat 메시가 배선돼야 한다");
            Assert.AreEqual(BaseballBatMeshBuilder.SubmeshCount, batMesh.subMeshCount, "우드·그립·크림슨·골드 4서브메시");
            Assert.Greater(batMesh.vertexCount, 400);
            Assert.AreEqual(BaseballBatMeshBuilder.StandardLength, batMesh.bounds.size.y, 0.03f, "배트 길이 ~0.78m");

            // 닫힌 메시의 부호 있는 부피가 양수여야 모든 면이 바깥쪽으로 감겨 있다.
            Vector3[] verts = batMesh.vertices;
            float signedVolume = 0f;
            for (int s = 0; s < batMesh.subMeshCount; s++)
            {
                int[] tris = batMesh.GetTriangles(s);
                Assert.Greater(tris.Length, 0, $"서브메시 {s} 삼각형이 비어 있다");
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]];
                    Vector3 b = verts[tris[i + 1]];
                    Vector3 c = verts[tris[i + 2]];
                    signedVolume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6f;
                }
            }
            Assert.Greater(signedVolume, 0.001f, "배트 메시의 감기 방향이 바깥쪽(양의 부피)이어야 한다");

            Material[] mats = settings.BatMaterials;
            Assert.IsNotNull(mats);
            Assert.AreEqual(BaseballBatMeshBuilder.SubmeshCount, mats.Length);
            for (int i = 0; i < mats.Length; i++)
            {
                Assert.IsNotNull(mats[i], $"배트 머티리얼 슬롯 {i} 가 비어 있다");
                Assert.AreEqual("Universal Render Pipeline/Lit", mats[i].shader.name,
                    $"배트 머티리얼 {mats[i].name} 은 URP Lit 셰이더여야 한다");
            }

            QuickSlotLoadout loadout = AssetDatabase.LoadAssetAtPath<QuickSlotLoadout>(
                "Assets/Settings/Gameplay/QuickSlotLoadout_Default.asset");
            Assert.IsNotNull(loadout);
            bool hasBatSlot = false;
            for (int i = 0; i < loadout.SlotCount; i++)
                hasBatSlot |= loadout.GetSlot(i) != null && loadout.GetSlot(i).IsBat;
            Assert.IsTrue(hasBatSlot, "기본 퀵슬롯 로드아웃에 야구 배트가 포함돼야 한다");
        }

        [Test]
        public void 배트_타격음과_스윙음_PCM이_유한하고_무음이_아니며_클리핑이_없다()
        {
            foreach (float[] samples in new[]
            {
                PlayerShoveImpactEffect.BuildBatHitSfxSamples(),
                PlayerShoveImpactEffect.BuildBatSwingSfxSamples(),
            })
            {
                Assert.Greater(samples.Length, 4000);
                float peak = 0f;
                for (int i = 0; i < samples.Length; i++)
                {
                    float s = samples[i];
                    Assert.IsTrue(float.IsFinite(s));
                    float abs = Mathf.Abs(s);
                    Assert.LessOrEqual(abs, 1f);
                    if (abs > peak)
                        peak = abs;
                }
                Assert.Greater(peak, 0.25f);
            }
        }
    }
}
