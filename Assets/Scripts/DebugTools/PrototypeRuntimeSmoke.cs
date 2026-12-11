using System;
using System.Collections;
using GhostHunter.Core;
using GhostHunter.Core.Networking;
using GhostHunter.Core.Scenes;
using GhostHunter.Gameplay.Furniture;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.DebugTools
{
    /// <summary>
    /// 빌드 검증 전용. -smoke-test 인자가 있을 때 Local Host를 띄워 플레이어와 가구의
    /// 실제 네트워크 스폰을 확인한 뒤 프로세스를 종료한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeRuntimeSmoke : MonoBehaviour
    {
        private const string SmokeArgument = "-smoke-test";
        private static bool _failed;
        private IConnectionService _connection;
        private ISceneFlow _sceneFlow;

        private void Awake()
        {
            Services.TryGet(out _connection);
            Services.TryGet(out _sceneFlow);
        }

        private void Start()
        {
            if (!HasSmokeArgument())
                return;

            StartCoroutine(RunSmokeTest());
        }

        private IEnumerator RunSmokeTest()
        {
            float setupDeadline = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < setupDeadline)
            {
                if (_connection == null)
                    Services.TryGet(out _connection);
                if (_sceneFlow == null)
                    Services.TryGet(out _sceneFlow);

                bool sceneReady = _sceneFlow != null && !_sceneFlow.IsLoading
                    && (_sceneFlow.Current == SceneId.Title || _sceneFlow.Current.IsStage());
                if (_connection != null && NetworkManager.Singleton != null && sceneReady)
                    break;

                yield return null;
            }

            NetworkManager network = NetworkManager.Singleton;
            if (_connection == null || network == null || _sceneFlow == null || _sceneFlow.IsLoading)
            {
                Fail("ConnectionManager, NetworkManager 또는 SceneFlow가 준비되지 않았습니다.");
                yield break;
            }

            _connection.SetTransportMode(TransportMode.Local);
            if (_sceneFlow.Current.IsStage())
                _connection.StartHost();
            else
                _connection.StartHostInGameScene(SceneId.ProtoTypeGame);

            float spawnDeadline = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < spawnDeadline)
            {
                if (network.IsHost
                    && network.LocalClient != null
                    && network.LocalClient.PlayerObject != null
                    && CountSpawnedFurniture(network) >= 8)
                {
                    yield return VerifyMouthMechanics(network);

                    if (_failed)
                        yield break;

                    Debug.Log(
                        "[PrototypeRuntimeSmoke] PASS: Local Host, 플레이어 1명, 가구 8개 이상, " +
                        "입 운반 물기/뱉기 확인.");
                    Application.Quit(0);
                    yield break;
                }

                yield return null;
            }

            Fail(
                $"스폰 제한 시간 초과. IsHost={network.IsHost}, " +
                $"Scene={_sceneFlow.Current}, " +
                $"Player={(network.LocalClient?.PlayerObject != null)}, " +
                $"Furniture={CountSpawnedFurniture(network)}");
        }

        /// <summary>입 운반 연기 검사 — 가구 하나를 입 안에 넣었다가(숨김) 눈앞으로 뱉는다(theft-system.md).</summary>
        private static IEnumerator VerifyMouthMechanics(NetworkManager network)
        {
            FurnitureGrabTarget target = null;
            foreach (NetworkObject networkObject in network.SpawnManager.SpawnedObjects.Values)
            {
                if (networkObject != null
                    && networkObject.TryGetComponent(out FurnitureGrabTarget candidate) && candidate.CanBite)
                {
                    target = candidate;
                    break;
                }
            }

            if (target == null || network.LocalClient?.PlayerObject == null)
            {
                Fail("입 운반 검증에 필요한 플레이어 또는 가구가 없습니다.");
                yield break;
            }

            if (!target.ServerEnterMouth(network.LocalClientId))
            {
                Fail("가구를 입 안에 넣지 못했습니다.");
                yield break;
            }

            yield return new WaitForFixedUpdate();
            if (!target.IsInMouth || target.GetComponent<Rigidbody>().detectCollisions)
            {
                Fail("입 안 가구가 숨거나 충돌을 끄지 않았습니다.");
                yield break;
            }

            Transform player = network.LocalClient.PlayerObject.transform;
            Vector3 spitPoint = player.position + Vector3.up * 1.2f + player.forward * 1.2f;
            target.ServerSpitOut(spitPoint, target.transform.rotation, player.forward * 3f, network.LocalClientId);
            yield return new WaitForFixedUpdate();
            if (target.State != FurnitureState.Idle
                || target.GetComponent<Rigidbody>().linearVelocity.sqrMagnitude <= 0.01f)
            {
                Fail("뱉은 가구가 바닥 상태로 돌아오거나 날아가지 않았습니다.");
            }
        }

        private static int CountSpawnedFurniture(NetworkManager network)
        {
            if (network == null || !network.IsListening || network.SpawnManager == null)
                return 0;

            int count = 0;
            foreach (NetworkObject networkObject in network.SpawnManager.SpawnedObjects.Values)
            {
                if (networkObject != null
                    && networkObject.TryGetComponent(out FurnitureGrabTarget _))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool HasSmokeArgument()
        {
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (string.Equals(argument, SmokeArgument, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static void Fail(string reason)
        {
            _failed = true;
            Debug.LogError($"[PrototypeRuntimeSmoke] FAIL: {reason}");
            Application.Quit(2);
        }
    }
}
