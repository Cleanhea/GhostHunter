using System;
using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Steam;
using GhostHunter.Gameplay.Map;
using GhostHunter.Gameplay.Sanity;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Theft
{
    /// <summary>
    /// 플레이어의 도둑질 정산·귀중품 상태 전파(theft-system.md). 물기·뱉기 판정은 <see cref="Loot.PlayerMouth"/> 가 하고,
    /// 이 컴포넌트는 서버가 확정한 귀중품 상태(입 안·놓인 자리·정산)를 모든 피어에 알리고, 반출 수입을 처리한다.
    /// 반출 정산: (1) 공동 잔액에 가격을 즉시 더하고(TH-Q2·TH-5), (2) 그 사람에게 "+ n$" 수입 알림을 보낸다.
    /// HP 개편(2026-11-29)으로 반출 시 HP/정신력 회복은 제거했다. 수입은 무는 순간이 아니라 반출 때만 생긴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerTheft : NetworkBehaviour
    {
        [SerializeField] private TheftSettings _settings;
        [SerializeField] private SanityNetworkState _sanity;

        /// <summary>소유자 — 서버가 내 반출을 정산했다. 인자는 가격($). HUD 가 "+ n$"·테두리 연출을 띄운다.</summary>
        public event Action<int> LocalStealConfirmed;

        public TheftSettings Settings => _settings;

        private void Awake()
        {
            if (_settings == null || _sanity == null)
                Debug.LogError($"{nameof(PlayerTheft)}: 도둑질 설정·정신력이 Player 프리팹에 배선되지 않았습니다.", this);
        }

        public override void OnNetworkSpawn()
        {
            // 서버가 귀중품의 현재 상태를 이 플레이어의 소유자에게 알려 준다(늦은 접속·호스트 이전 뒤 재접속 등).
            ServerSyncOwner();
        }

        /// <summary>서버 — 바닥의 귀중품을 입 안으로 넣고 모든 피어에서 숨긴다. 먼저 온 요청만 통과한다.</summary>
        public bool ServerTakeValuable(int valuableId)
        {
            if (!IsServer || !Services.TryGet(out IStageTheftService theft) || !theft.ServerTake(valuableId))
                return false;
            ValuableTakenRpc(valuableId);
            return true;
        }

        /// <summary>
        /// 서버 — 뱉은 귀중품을 <paramref name="position"/> 에 놓는다. 그 자리가 반출 구역 안이면 정산하고 사라지게 한다.
        /// <paramref name="durabilityLoss"/> 는 억지로 뱉었을 때(밀쳐짐·귀신 피격) 놓기 전에 깎는 내구도다.
        /// 정산 금액은 원가 × 내구도%(2026-12-11). 정산했으면 참.
        /// </summary>
        public bool ServerDropValuable(int valuableId, Vector3 position, float yaw, int durabilityLoss = 0)
        {
            if (!IsServer || !Services.TryGet(out IStageTheftService theft)
                || !theft.TryGetValuable(valuableId, out Valuable valuable) || valuable.IsDelivered)
                return false;

            valuable.ApplyDamage(durabilityLoss);
            if (FurnitureDeliveryZone.Contains(position) && theft.ServerDeliver(valuableId))
            {
                ValuableDeliveredRpc(valuableId);
                ServerPayout(valuable.CurrentValue);
                return true;
            }

            theft.ApplyPlaced(valuableId, position, yaw, valuable.Durability);
            ValuablePlacedRpc(valuableId, position, yaw, (byte)valuable.Durability);
            return false;
        }

        /// <summary>서버 — 이 플레이어가 반출한 재물 하나를 정산한다(잔액·이번 판 합계·수입 알림).</summary>
        public void ServerPayout(int price)
        {
            if (!IsServer || price <= 0)
                return;
            ServerAddMoney(price);
            StealConfirmedRpc(price);
        }

        /// <summary>
        /// 서버 — 가구 반출 정산. 마지막으로 물었던 플레이어가 접속해 있으면 그 사람이 받고(정신력·연출),
        /// 없으면 돈만 공동 잔액에 더한다.
        /// </summary>
        public static void ServerPayoutTo(NetworkManager network, ulong clientId, int price)
        {
            if (network == null || !network.IsServer || price <= 0)
                return;
            if (network.ConnectedClients.TryGetValue(clientId, out NetworkClient client) && client.PlayerObject != null
                && client.PlayerObject.TryGetComponent(out PlayerTheft theft))
            {
                theft.ServerPayout(price);
                return;
            }
            ServerAddMoney(price);
        }

        private static void ServerAddMoney(int price)
        {
            if (Services.TryGet(out IStageShopService shop) && shop.IsAvailable)
                shop.ServerAddStolenMoney(price);
            if (Services.TryGet(out IStageTheftService theft))
                theft.ServerAddLootMoney(price);
        }

        /// <summary>서버 — 귀중품의 지금 상태(정산·입 안·옮겨진 자리)를 이 플레이어의 소유자(클라이언트)에게 보낸다.</summary>
        public void ServerSyncOwner()
        {
            if (!IsServer || IsOwner || !Services.TryGet(out IStageTheftService theft))
                return;
            if (theft.StolenIds.Count == 0 && theft.InMouthIds.Count == 0 && theft.Placements.Count == 0)
                return;

            int[] delivered = new int[theft.StolenIds.Count];
            for (int i = 0; i < delivered.Length; i++)
                delivered[i] = theft.StolenIds[i];
            int[] inMouth = new List<int>(theft.InMouthIds).ToArray();
            var placements = new List<ValuablePlacement>(theft.Placements);
            int[] placedIds = new int[placements.Count];
            Vector3[] placedPositions = new Vector3[placements.Count];
            float[] placedYaws = new float[placements.Count];
            byte[] placedDurabilities = new byte[placements.Count];
            for (int i = 0; i < placements.Count; i++)
            {
                placedIds[i] = placements[i].Id;
                placedPositions[i] = placements[i].Position;
                placedYaws[i] = placements[i].Yaw;
                placedDurabilities[i] = (byte)Mathf.Clamp(placements[i].Durability, 0, 100);
            }
            SyncValuablesRpc(delivered, inMouth, placedIds, placedPositions, placedYaws, placedDurabilities);
        }

        // 서버는 확정하면서 이미 반영했다.
        [Rpc(SendTo.NotServer)]
        private void ValuableTakenRpc(int valuableId)
        {
            if (Services.TryGet(out IStageTheftService theft))
                theft.ApplyTaken(valuableId);
        }

        [Rpc(SendTo.NotServer)]
        private void ValuablePlacedRpc(int valuableId, Vector3 position, float yaw, byte durability)
        {
            if (Services.TryGet(out IStageTheftService theft))
                theft.ApplyPlaced(valuableId, position, yaw, durability);
        }

        [Rpc(SendTo.NotServer)]
        private void ValuableDeliveredRpc(int valuableId)
        {
            if (Services.TryGet(out IStageTheftService theft))
                theft.ApplyDelivered(valuableId);
        }

        [Rpc(SendTo.Owner)]
        private void SyncValuablesRpc(int[] delivered, int[] inMouth, int[] placedIds, Vector3[] placedPositions,
            float[] placedYaws, byte[] placedDurabilities)
        {
            if (!Services.TryGet(out IStageTheftService theft))
                return;
            if (delivered != null)
                foreach (int id in delivered)
                    theft.ApplyDelivered(id);
            if (inMouth != null)
                foreach (int id in inMouth)
                    theft.ApplyTaken(id);
            if (placedIds == null || placedPositions == null || placedYaws == null)
                return;
            int count = Mathf.Min(placedIds.Length, Mathf.Min(placedPositions.Length, placedYaws.Length));
            for (int i = 0; i < count; i++)
            {
                int durability = placedDurabilities != null && i < placedDurabilities.Length
                    ? placedDurabilities[i] : Loot.LootRules.FullDurability;
                theft.ApplyPlaced(placedIds[i], placedPositions[i], placedYaws[i], durability);
            }
        }

        [Rpc(SendTo.Owner)]
        private void StealConfirmedRpc(int price) => LocalStealConfirmed?.Invoke(price);
    }
}
