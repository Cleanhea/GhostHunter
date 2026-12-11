using System.Collections.Generic;
using UnityEngine;

namespace GhostHunter.Gameplay.Theft
{
    /// <summary>
    /// <see cref="IStageTheftService"/> 구현. <c>GameInstaller</c> 가 스테이지 씬의 설치 오브젝트에 붙이고 등록한다 —
    /// 씬이 바뀌면 함께 사라지므로 판마다 새로 시작한다. 귀중품 목록은 처음 쓸 때 <b>자기 씬 안에서만</b> 찾는다
    /// (Bootstrap 은 늘 함께 열려 있다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageTheftService : MonoBehaviour, IStageTheftService
    {
        private readonly Dictionary<int, Valuable> _valuables = new();
        private readonly List<int> _stolenIds = new();
        private readonly HashSet<int> _inMouth = new();
        private readonly Dictionary<int, ValuablePlacement> _placements = new();
        private bool _indexed;

        public int StolenMoney { get; private set; }

        public IReadOnlyList<int> StolenIds => _stolenIds;
        public IReadOnlyCollection<int> InMouthIds => _inMouth;
        public IReadOnlyCollection<ValuablePlacement> Placements => _placements.Values;

        public bool TryGetValuable(int id, out Valuable valuable)
        {
            EnsureIndexed();
            return _valuables.TryGetValue(id, out valuable) && valuable != null;
        }

        public bool ServerTake(int id)
        {
            if (!TryGetValuable(id, out Valuable valuable) || !valuable.IsAvailable)
                return false;
            ApplyTaken(id);
            return true;
        }

        public void ApplyTaken(int id)
        {
            if (!TryGetValuable(id, out Valuable valuable) || valuable.IsDelivered)
                return;
            valuable.MarkInMouth();
            _inMouth.Add(id);
            _placements.Remove(id);
        }

        public void ApplyPlaced(int id, Vector3 position, float yaw, int durability)
        {
            if (!TryGetValuable(id, out Valuable valuable) || valuable.IsDelivered)
                return;
            valuable.SetDurability(durability);
            valuable.PlaceAt(position, yaw);
            _inMouth.Remove(id);
            _placements[id] = new ValuablePlacement
                { Id = id, Position = position, Yaw = yaw, Durability = valuable.Durability };
        }

        public bool ServerDeliver(int id)
        {
            if (!TryGetValuable(id, out Valuable valuable) || valuable.IsDelivered)
                return false;
            ApplyDelivered(id);
            return true;
        }

        public void ApplyDelivered(int id)
        {
            if (!TryGetValuable(id, out Valuable valuable) || valuable.IsDelivered)
                return;
            valuable.MarkDelivered();
            _inMouth.Remove(id);
            _placements.Remove(id);
            _stolenIds.Add(id);
        }

        public void ServerAddLootMoney(int price)
        {
            if (price > 0)
                StolenMoney += price;
        }

        public void ServerRestore(IReadOnlyList<int> stolenIds, int stolenMoney)
        {
            if (stolenIds != null)
                foreach (int id in stolenIds)
                    ApplyDelivered(id);
            StolenMoney = Mathf.Max(StolenMoney, stolenMoney);
        }

        private void EnsureIndexed()
        {
            if (_indexed)
                return;
            _indexed = true;
            Valuable[] all = FindObjectsByType<Valuable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (Valuable valuable in all)
            {
                if (valuable.gameObject.scene != gameObject.scene)
                    continue;
                if (_valuables.TryGetValue(valuable.Id, out Valuable other) && other != null)
                {
                    Debug.LogError($"귀중품 '{valuable.name}' 이 '{other.name}' 과 같은 자리라 번호가 겹칩니다 — 하나는 물 수 없습니다.",
                        valuable);
                    continue;
                }
                _valuables[valuable.Id] = valuable;
            }
        }
    }
}
