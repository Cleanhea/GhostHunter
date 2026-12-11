using System.Collections.Generic;
using UnityEngine;

namespace GhostHunter.Gameplay.Theft
{
    /// <summary>뱉어져 처음 자리에서 옮겨진 귀중품 하나의 위치(늦게 들어온 피어 동기화용).</summary>
    public struct ValuablePlacement
    {
        public int Id;
        public Vector3 Position;
        public float Yaw;
        public int Durability;
    }

    /// <summary>
    /// 스테이지 씬 하나의 귀중품 상태(theft-system.md). 모든 피어에 있다 — 서버만 물기·뱉기·반출을 확정하고 금액을 모으며,
    /// 클라이언트는 서버가 알려 준 대로 귀중품을 숨기거나 옮겨 놓기만 한다. <c>GameInstaller</c> 가 스테이지 씬마다 등록한다.
    /// </summary>
    public interface IStageTheftService
    {
        /// <summary>서버 — 이번 판에 반출해 번 금액(귀중품 + 가구)의 합. 정산(Result)에 따로 보여 준다(TH-Q2).</summary>
        int StolenMoney { get; }

        /// <summary>반출 정산된 귀중품 번호들(서버가 원본). 늦게 들어온 피어 동기화·호스트 이전 스냅샷에 쓴다.</summary>
        IReadOnlyList<int> StolenIds { get; }

        /// <summary>지금 누군가의 입 안에 있는 귀중품 번호들(서버가 원본).</summary>
        IReadOnlyCollection<int> InMouthIds { get; }

        /// <summary>뱉어져 옮겨진 귀중품의 현재 자리(서버가 원본).</summary>
        IReadOnlyCollection<ValuablePlacement> Placements { get; }

        bool TryGetValuable(int id, out Valuable valuable);

        /// <summary>서버 — 바닥에 있는 귀중품을 입 안으로 넣는다. 이미 누가 물었거나 정산됐으면 거짓(동시 입력은 먼저 온 쪽만).</summary>
        bool ServerTake(int id);

        /// <summary>모든 피어 — 서버가 알려 준 귀중품을 입 안으로(숨김).</summary>
        void ApplyTaken(int id);

        /// <summary>모든 피어 — 서버가 알려 준 자리에 귀중품을 놓는다(뱉기). 내구도도 함께 맞춘다(0~100).</summary>
        void ApplyPlaced(int id, Vector3 position, float yaw, int durability);

        /// <summary>서버 — 반출 구역에 뱉어진 귀중품을 정산된 것으로 확정한다. 금액은 <see cref="ServerAddLootMoney"/> 로 따로 더한다.</summary>
        bool ServerDeliver(int id);

        /// <summary>모든 피어 — 정산된 귀중품을 숨긴다. 모르는 번호·이미 정산된 것은 무시한다.</summary>
        void ApplyDelivered(int id);

        /// <summary>서버 — 반출로 번 금액을 이번 판 합계에 더한다(귀중품·가구 공통).</summary>
        void ServerAddLootMoney(int price);

        /// <summary>서버 — 호스트 이전 스냅샷에서 정산된 귀중품과 금액을 되살린다.</summary>
        void ServerRestore(IReadOnlyList<int> stolenIds, int stolenMoney);
    }
}
