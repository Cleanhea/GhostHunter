using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 퀵슬롯에 올 수 있는 항목 목록(카탈로그). 순서 번호(카탈로그 번호)가 장착 요청 RPC 의 인자다 — 화면의 칸 번호와는
    /// 다르다. 화면 칸 배치는 플레이어가 정하며 <see cref="QuickSlotInventory"/> 가 관리한다(2026-12-13 개편).
    /// 빈 항목(null)은 고를 수 없다.
    /// </summary>
    [CreateAssetMenu(fileName = "QuickSlotLoadout_", menuName = "GhostHunter/QuickSlot/Loadout")]
    public sealed class QuickSlotLoadout : ScriptableObject
    {
        [SerializeField] private QuickSlotItemDefinition[] _slots = new QuickSlotItemDefinition[4];

        public int SlotCount => _slots.Length;

        public QuickSlotItemDefinition GetSlot(int index)
        {
            if (index < 0 || index >= _slots.Length)
                return null;

            return _slots[index];
        }

        /// <summary>맨손 항목의 카탈로그 번호. 없으면 -1.</summary>
        public int BareHandsIndex
        {
            get
            {
                for (int i = 0; i < _slots.Length; i++)
                    if (_slots[i] != null && _slots[i].IsBareHands)
                        return i;
                return -1;
            }
        }

        /// <summary>고유 키로 카탈로그 번호를 찾는다. 없으면 -1.</summary>
        public int IndexOfId(string id)
        {
            if (string.IsNullOrEmpty(id))
                return -1;
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i] != null && _slots[i].Id == id)
                    return i;
            return -1;
        }
    }
}
