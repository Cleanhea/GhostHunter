using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GhostHunter.Core;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Sanity;
using GhostHunter.UI;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    public sealed class DeathSystemFlowTests
    {
        private readonly List<GameObject> _objects = new();
        private SanitySystemSettings _sanitySettings;
        private SpectatorSettings _deathSettings;
        private SanityTeamService _team;
        private LocalPlayerContext _localPlayer;
        private NetworkManager _network;
        private uint _hash = 0x6F300000;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _sanitySettings = ScriptableObject.CreateInstance<SanitySystemSettings>();
            _deathSettings = ScriptableObject.CreateInstance<SpectatorSettings>();
            _team = Create("DeathTestTeam").AddComponent<SanityTeamService>();
            Services.Bind<ISanityTeamService>(_team);
            _localPlayer = new LocalPlayerContext();
            Services.Bind<ILocalPlayerContext>(_localPlayer);

            GameObject root = Create("DeathTestNetwork");
            root.SetActive(false);
            _network = root.AddComponent<NetworkManager>();
            var transport = root.AddComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1", 17784, "127.0.0.1");
            _network.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                EnableSceneManagement = false,
            };
            root.SetActive(true);
            Assert.IsTrue(_network.StartHost());
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_network != null)
            {
                _network.Shutdown();
                yield return null;
            }

            Services.Unbind<ISanityTeamService>(_team);
            Services.Unbind<ILocalPlayerContext>(_localPlayer);
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i] != null)
                    Object.DestroyImmediate(_objects[i]);
            }
            _objects.Clear();
            Object.DestroyImmediate(_sanitySettings);
            Object.DestroyImmediate(_deathSettings);
        }

        [UnityTest]
        public IEnumerator 사망_시체_생성과_부활_삭제_그리고_전멸_전_부활()
        {
            SanityNetworkState first = SpawnPlayer(999, out PlayerVisuals visuals);
            SpawnPlayer(998, out _);
            yield return null;

            Assert.IsTrue(first.ServerMarkDead());
            yield return null;
            Assert.IsTrue(visuals.HasCorpse);
            Collider corpseCollider = GameObject.Find("Corpse_999").GetComponent<Collider>();
            Assert.IsTrue(PlayerVisuals.TryGetCorpseOwner(corpseCollider, out PlayerVisuals owner));
            Assert.AreSame(visuals, owner);
            Assert.AreEqual(1, _team.DeadPlayerCount);
            Assert.IsFalse(_team.IsTeamWiped);

            Assert.IsTrue(first.ServerRevive());
            yield return null;
            Assert.IsFalse(visuals.HasCorpse);
            Assert.IsFalse(PlayerVisuals.TryGetCorpseOwner(corpseCollider, out _));
            Assert.AreEqual(0, _team.DeadPlayerCount);
        }

        [UnityTest]
        public IEnumerator 스킨_모델_시체는_본까지_복제해_캡슐_중심에_눕힌다()
        {
            SanityNetworkState player = SpawnPlayer(999, out PlayerVisuals visuals, withSkinnedModel: true);
            SpawnPlayer(998, out _);
            yield return null;

            var liveSkin = ((Renderer[])GetField(visuals, "_bodyRenderers"))[0] as SkinnedMeshRenderer;
            Assert.IsNotNull(liveSkin);
            Assert.IsTrue(liveSkin.enabled, "원격 플레이어의 살아 있는 몸은 보인다");

            Assert.IsTrue(player.ServerMarkDead());
            yield return null;

            GameObject corpse = GameObject.Find("Corpse_999");
            Assert.IsNotNull(corpse);
            var collider = corpse.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(collider, "콜라이더는 목격·운반 판정이 쓰는 시체 루트에 붙는다");
            Assert.AreEqual(_deathSettings.CorpseHeight, collider.height, 0.0001f);
            Assert.AreEqual(_deathSettings.CorpseRadius, collider.radius, 0.0001f);
            Assert.IsTrue(PlayerVisuals.TryGetCorpseOwner(collider, out PlayerVisuals owner));
            Assert.AreSame(visuals, owner);

            Transform model = corpse.transform.Find("Character");
            Assert.IsNotNull(model, "모델 루트째 복제한다");
            Assert.AreEqual(-_deathSettings.CorpseHeight * 0.5f, model.localPosition.y, 0.0001f,
                "발밑 피벗 모델은 캡슐 중심에서 절반 높이만큼 내려간다");

            var corpseSkin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.IsTrue(corpseSkin.enabled);
            Assert.IsTrue(corpseSkin.bones[0].IsChildOf(corpse.transform),
                "본이 원래 플레이어에 남아 있으면 시체 메시가 시체 자리에 그려지지 않는다");
            Assert.IsFalse(model.GetComponent<Animator>().enabled, "시체 자세는 멈춘다");
            Assert.IsFalse(liveSkin.enabled, "죽은 플레이어의 살아 있는 몸은 숨긴다");
        }

        [UnityTest]
        public IEnumerator 시체는_물리_몸으로_남아_바닥에_가라앉고_밀면_움직인다()
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _objects.Add(ground);
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);

            SanityNetworkState player = SpawnPlayer(999, out PlayerVisuals visuals);
            SpawnPlayer(998, out _);
            yield return null;

            Assert.IsTrue(player.ServerMarkDead());
            yield return null;
            GameObject corpse = GameObject.Find("Corpse_999");
            Assert.IsNotNull(corpse);
            Assert.AreEqual(GameLayers.Furniture, corpse.layer, "시체는 가구와 같은 레이어에서 판정받는다");

            // 떠올랐다 떨어지는 연출(kinematic)이 끝나고 바닥에 가라앉을 때까지.
            float deadline = Time.realtimeSinceStartup + 6f;
            Rigidbody body = corpse.GetComponent<Rigidbody>();
            while ((body.isKinematic || body.linearVelocity.sqrMagnitude > 0.01f)
                   && Time.realtimeSinceStartup < deadline)
                yield return new WaitForFixedUpdate();
            Assert.IsFalse(body.isKinematic, "연출이 끝나면 물리 시체가 되어야 한다");

            // 시체 잡기는 없앴다(2026-11-27 입 운반 개편) — 물리 몸이라 부딪히면 밀린다.
            Vector3 before = corpse.transform.position;
            body.AddForce(Vector3.forward * 4f, ForceMode.VelocityChange);
            for (int i = 0; i < 25; i++)
                yield return new WaitForFixedUpdate();

            Assert.Greater((corpse.transform.position - before).magnitude, 0.2f,
                $"밀었는데 시체가 움직이지 않았다 (before {before}, after {corpse.transform.position})");
        }

        [UnityTest]
        public IEnumerator 시체를_입에_물면_숨고_옮겨서_뱉으면_그_자리에_다시_나타난다()
        {
            // 2026-12-11 사용자 요청 "시체를 부활 지점까지 물고 와서 뱉기".
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _objects.Add(ground);
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);

            SanityNetworkState dead = SpawnPlayer(999, out PlayerVisuals visuals);
            SpawnPlayer(998, out _);
            PlayerMouth carrier = SpawnCarrier(new Vector3(0f, 0f, -1.2f), out MouthCarrySettings mouthSettings);
            yield return null;

            Assert.IsTrue(dead.ServerMarkDead());
            yield return null;
            GameObject corpse = GameObject.Find("Corpse_999");
            Assert.IsNotNull(corpse);
            Collider corpseCollider = corpse.GetComponent<Collider>();

            Vector3 eye = carrier.transform.position + Vector3.up * 1.2f;
            Vector3 aim = (corpse.transform.position - eye).normalized;
            Assert.AreEqual(BiteDecision.Swallow, carrier.ServerTryBite(LootKind.Corpse, visuals.NetworkObjectId, eye, aim));
            Assert.IsTrue(visuals.IsCorpseCarried);
            Assert.AreEqual(carrier.OwnerClientId, visuals.CorpseCarrier);
            Assert.IsTrue(carrier.IsCarryingCorpse);
            Assert.AreEqual(mouthSettings.CorpseCapacity, carrier.UsedCapacity);
            Assert.AreEqual(mouthSettings.CorpseWeight, carrier.TotalWeight, "시체 무게만큼 느려진다");
            Assert.IsFalse(corpseCollider.enabled, "입 안 시체는 충돌하지 않는다");
            foreach (Renderer renderer in corpse.GetComponentsInChildren<Renderer>(true))
                Assert.IsFalse(renderer.enabled, "입 안 시체는 숨는다");
            Assert.IsFalse(PlayerVisuals.TryGetCorpseOwner(corpseCollider, out _) && visuals.CanBiteCorpse,
                "입 안 시체는 다시 물 수 없다");
            Assert.IsNull(carrier.ServerTryBite(LootKind.Corpse, visuals.NetworkObjectId, eye, aim));

            // 멀리 옮겨서 뱉는다.
            carrier.transform.position = new Vector3(6f, 0f, 6f);
            // 방금 만든 바닥이 물리 단계 전이라 아직 원점의 1m 상자다 — 바닥 레이가 맞도록 동기화한다.
            Physics.SyncTransforms();
            Vector3 spitEye = carrier.transform.position + Vector3.up * 1.2f;
            Assert.IsTrue(carrier.ServerSpitOne(spitEye, Vector3.forward));
            Assert.IsFalse(visuals.IsCorpseCarried);
            Assert.AreEqual(0, carrier.ItemCount);
            Assert.IsTrue(corpseCollider.enabled);
            Assert.IsTrue(visuals.HasCorpse);
            Vector3 flat = visuals.CorpsePosition - carrier.transform.position;
            flat.y = 0f;
            Assert.That(flat.z, Is.InRange(0.5f, 2.5f), $"눈앞 바닥에 뱉는다 ({visuals.CorpsePosition})");
            Assert.Less(Mathf.Abs(flat.x), 0.5f);

            // 뱉은 시체는 물리로 바닥에 내려앉는다.
            Rigidbody body = corpse.GetComponent<Rigidbody>();
            Assert.IsFalse(body.isKinematic);
            for (int i = 0; i < 30; i++)
                yield return new WaitForFixedUpdate();
            Assert.Less(visuals.CorpsePosition.y, 1f, "공중에 떠 있지 않다");

            // 운반자가 죽으면 입 안 시체도 쏟는다.
            Assert.AreEqual(BiteDecision.Swallow, carrier.ServerTryBite(LootKind.Corpse, visuals.NetworkObjectId,
                spitEye, (visuals.CorpsePosition - spitEye).normalized));
            carrier.ServerDropAll();
            Assert.IsFalse(visuals.IsCorpseCarried);
            Object.DestroyImmediate(mouthSettings);
        }

        private PlayerMouth SpawnCarrier(Vector3 position, out MouthCarrySettings settings)
        {
            settings = ScriptableObject.CreateInstance<MouthCarrySettings>();
            GameObject root = Create("DeathTestCarrier");
            root.SetActive(false);
            root.transform.position = position;
            NetworkObject identity = root.AddComponent<NetworkObject>();
            typeof(NetworkObject).GetField("GlobalObjectIdHash",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(identity, ++_hash);
            PlayerMouth mouth = root.AddComponent<PlayerMouth>();
            Set(mouth, "_settings", settings);
            root.SetActive(true);
            identity.SpawnWithOwnership(_network.LocalClientId);
            return mouth;
        }

        [UnityTest]
        public IEnumerator 마지막_생존자_사망은_전멸을_한번만_확정하고_부활을_막는다()
        {
            SanityNetworkState first = SpawnPlayer(999, out _);
            SanityNetworkState second = SpawnPlayer(998, out _);
            int wipeEvents = 0;
            _team.TeamWiped += () => wipeEvents++;
            yield return null;

            Assert.IsTrue(first.ServerMarkDead());
            Assert.IsFalse(_team.IsTeamWiped);
            Assert.IsTrue(second.ServerMarkDead());
            yield return null;

            Assert.IsTrue(_team.IsTeamWiped);
            Assert.AreEqual(2, _team.DeadPlayerCount);
            Assert.AreEqual(1, wipeEvents);
            Assert.IsFalse(first.ServerRevive());
            Assert.IsFalse(second.ServerResetForStage());
            Assert.IsFalse(second.ServerMarkDead());
            Assert.AreEqual(1, wipeEvents);
        }

        [UnityTest]
        public IEnumerator 공격_피해로_HP가_0이_되면_즉시_사망하고_시체가_생성된다()
        {
            SanityNetworkState victim = SpawnPlayer(999, out PlayerVisuals visuals);
            SpawnPlayer(998, out _);
            yield return null;

            Assert.AreEqual(100, victim.Health);
            Assert.IsTrue(victim.ServerSetHealth(20));
            Assert.AreEqual(HealthDamageResult.Killed, victim.ServerApplyAttackDamage(GhostAttackTier.Normal, 1));
            yield return null;

            Assert.AreEqual(0, victim.Health);
            Assert.IsFalse(victim.IsAlive);
            Assert.IsTrue(visuals.HasCorpse, "HP 0 사망 즉시 시체가 생성되어야 한다");
            Assert.AreEqual(1, _team.DeadPlayerCount);
        }

        [UnityTest]
        public IEnumerator 공격_후_3초_무적은_HP_감소만_차단하고_피격_이벤트는_전달한다()
        {
            SanityNetworkState victim = SpawnPlayer(999, out _);
            SpawnPlayer(998, out _);
            int ghostHits = 0;
            victim.ServerGhostHit += () => ghostHits++;
            yield return null;

            Assert.AreEqual(HealthDamageResult.Damaged, victim.ServerApplyAttackDamage(GhostAttackTier.Normal, 10));
            Assert.AreEqual(65, victim.Health);
            Assert.AreEqual(1, ghostHits);
            Assert.IsTrue(victim.IsServerDamageImmune);

            Assert.AreEqual(HealthDamageResult.BlockedDuplicate, victim.ServerApplyAttackDamage(GhostAttackTier.Normal, 10));
            Assert.AreEqual(65, victim.Health);
            Assert.AreEqual(1, ghostHits, "같은 공격 판정 중복은 피격 이벤트도 다시 쏘지 않는다");

            Assert.AreEqual(HealthDamageResult.BlockedImmune, victim.ServerApplyAttackDamage(GhostAttackTier.Strong, 11));
            Assert.AreEqual(65, victim.Health, "3초 무적 중에는 HP가 줄지 않는다");
            Assert.AreEqual(2, ghostHits, "무적 시간은 HP 감소에만 적용된다(death-system.md §2.5)");

            yield return new WaitForSeconds(3.1f);
            Assert.IsFalse(victim.IsServerDamageImmune);
            Assert.AreEqual(HealthDamageResult.Damaged, victim.ServerApplyAttackDamage(GhostAttackTier.Weak, 12));
            Assert.AreEqual(45, victim.Health);
            Assert.AreEqual(3, ghostHits);
        }

        [UnityTest]
        public IEnumerator HP_회복과_정상_폐급_부활_HP와_부활_보호가_규칙대로_적용된다()
        {
            SanityNetworkState player = SpawnPlayer(999, out _);
            SpawnPlayer(998, out _);
            yield return null;

            Assert.IsTrue(player.ServerSetHealth(60));
            Assert.IsTrue(player.ServerHeal(25));
            Assert.AreEqual(85, player.Health);
            Assert.IsTrue(player.ServerHeal(50));
            Assert.AreEqual(100, player.Health, "최대 HP(100)를 초과하지 않는다");
            Assert.IsFalse(player.ServerHeal(10));

            Assert.IsTrue(player.ServerMarkDead());
            Assert.AreEqual(0, player.Health);
            Assert.IsFalse(player.ServerHeal(50), "Dead 상태에서는 일반 회복 불가");

            Assert.IsTrue(player.ServerRevive(50));
            Assert.IsTrue(player.IsAlive);
            Assert.AreEqual(50, player.Health, "폐급 부활은 50 HP");

            Assert.IsTrue(player.ServerMarkDead());
            Assert.IsTrue(player.ServerRevive(100));
            player.ServerGrantProtection(3f);
            Assert.AreEqual(100, player.Health, "정상 부활은 100 HP");
            Assert.AreEqual(HealthDamageResult.BlockedImmune, player.ServerApplyAttackDamage(GhostAttackTier.Lethal, 99));
            Assert.AreEqual(100, player.Health, "부활 3초 보호 동안 HP 피해 차단");
        }

        [UnityTest]
        public IEnumerator 개인_HP_HUD는_로컬_생존_중에만_보이고_피해와_사망과_부활을_반영한다()
        {
            SanityNetworkState local = SpawnHealthHudPlayer(_network.LocalClientId, out HealthHud localHud);
            SanityNetworkState remote = SpawnHealthHudPlayer(998, out HealthHud remoteHud);
            yield return null;

            Assert.IsTrue(localHud.IsVisible, "로컬 생존 플레이어는 개인 HP 바를 본다");
            Assert.AreEqual("HP 100 / 100", localHud.HealthText);
            Assert.AreEqual(1f, localHud.FillRatio, 0.001f);
            Assert.IsFalse(remoteHud.IsVisible, "원격 플레이어의 개인 HP 바는 표시하지 않는다");

            Assert.AreEqual(HealthDamageResult.Damaged, local.ServerApplyAttackDamage(GhostAttackTier.Normal, 1));
            yield return null;
            Assert.AreEqual("HP 65 / 100", localHud.HealthText);
            Assert.AreEqual(0.65f, localHud.FillRatio, 0.001f);

            Assert.IsTrue(local.ServerSetHealth(0));
            yield return null;
            Assert.IsFalse(local.IsAlive);
            Assert.IsFalse(localHud.IsVisible, "사망(관전) 상태에서는 개인 HP 바를 숨긴다");

            Assert.IsTrue(local.ServerRevive(50));
            yield return null;
            Assert.IsTrue(localHud.IsVisible, "부활하면 개인 HP 바를 다시 표시한다");
            Assert.AreEqual("HP 50 / 100", localHud.HealthText);
            Assert.AreEqual(0.5f, localHud.FillRatio, 0.001f);
        }

        private SanityNetworkState SpawnHealthHudPlayer(ulong ownerId, out HealthHud hud)
        {
            GameObject root = Create($"HealthHudTestPlayer_{ownerId}");
            root.SetActive(false);
            NetworkObject identity = root.AddComponent<NetworkObject>();
            typeof(NetworkObject).GetField("GlobalObjectIdHash",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(identity, ++_hash);

            SanityNetworkState sanity = root.AddComponent<SanityNetworkState>();
            Set(sanity, "_settings", _sanitySettings);
            hud = root.AddComponent<HealthHud>();
            Set(hud, "_health", sanity);

            root.SetActive(true);
            identity.SpawnWithOwnership(ownerId);
            return sanity;
        }

        private SanityNetworkState SpawnPlayer(ulong ownerId, out PlayerVisuals visuals,
            bool withSkinnedModel = false)
        {
            GameObject root = Create($"DeathTestPlayer_{ownerId}");
            root.SetActive(false);
            NetworkObject identity = root.AddComponent<NetworkObject>();
            typeof(NetworkObject).GetField("GlobalObjectIdHash",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(identity, ++_hash);

            root.AddComponent<CharacterController>();
            SanityNetworkState sanity = root.AddComponent<SanityNetworkState>();
            Set(sanity, "_settings", _sanitySettings);
            var spectator = root.AddComponent<SpectatorController>();
            Set(spectator, "_settings", _deathSettings);

            visuals = root.AddComponent<PlayerVisuals>();
            if (withSkinnedModel)
                AttachSkinnedModel(root.transform, visuals);
            else
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "RemoteBody";
                body.transform.SetParent(root.transform, false);
                Object.DestroyImmediate(body.GetComponent<Collider>());
                Set(visuals, "_bodyRenderers", new[] { body.GetComponent<Renderer>() });
            }

            root.SetActive(true);
            identity.SpawnWithOwnership(ownerId);
            return sanity;
        }

        /// <summary>Player 프리팹과 같은 모양: RemoteBody(빈 컨테이너) / Character(Animator, 발밑 피벗) / 본·스킨 메시.</summary>
        private static void AttachSkinnedModel(Transform root, PlayerVisuals visuals)
        {
            var body = new GameObject("RemoteBody");
            body.transform.SetParent(root, false);
            var model = new GameObject("Character");
            model.transform.SetParent(body.transform, false);
            model.AddComponent<Animator>();
            var hips = new GameObject("Hips");
            hips.transform.SetParent(model.transform, false);
            hips.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            var mesh = new GameObject("Mesh");
            mesh.transform.SetParent(model.transform, false);
            var skin = mesh.AddComponent<SkinnedMeshRenderer>();
            skin.bones = new[] { hips.transform };
            skin.rootBone = hips.transform;

            Set(visuals, "_bodyRenderers", new Renderer[] { skin });
            Set(visuals, "_corpseModel", model.transform);
        }

        private GameObject Create(string name)
        {
            var value = new GameObject(name);
            _objects.Add(value);
            return value;
        }

        private static void Set(object target, string fieldName, object value)
        {
            target.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static object GetField(object target, string fieldName)
        {
            return target.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }
    }
}
