using System;
using System.Collections.Generic;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 퀵슬롯 아이템 5칸의 배치(2026-12-13 사용자 결정 — docs/project/quick-slot-system.md §4). 맨손은 칸에 들지 않는다.
    ///
    /// <para><b>채우기</b> — 새로 가진 아이템은 첫 빈 칸에 들어간다. 칸은 그 아이템 자리로 <b>예약</b>되어, 잠깐 보유가
    /// 끊겨도(스폰 직후 복제 대기 등) 자리를 잃지 않는다. 예약만 남은 칸은 화면에 빈 칸으로 보이고, 완전히 빈 칸이 없을 때만
    /// 다른 새 아이템이 그 자리를 가져간다.</para>
    ///
    /// <para><b>옮기기</b> — 플레이어가 휠에서 끌어 다른 칸에 놓는다. 놓은 칸에 아이템이 있으면 맞바꾼다.</para>
    ///
    /// <para>로컬 표시 전용 순수 계산이다 — 장착 검증은 카탈로그 번호로 서버가 한다. 저장은 아이템 고유 키 배열로 한다.</para>
    /// </summary>
    public sealed class QuickSlotInventory
    {
        public const int ItemSlotCount = 5;
        public const int Empty = -1;

        private readonly int[] _slots = new int[ItemSlotCount];

        public QuickSlotInventory() => Clear();

        /// <summary>칸에 놓인(예약 포함) 카탈로그 번호. 비어 있으면 <see cref="Empty"/>.</summary>
        public int GetItem(int slot) => slot >= 0 && slot < ItemSlotCount ? _slots[slot] : Empty;

        /// <summary>카탈로그 번호가 놓인 칸. 없으면 -1.</summary>
        public int SlotOf(int catalogIndex)
        {
            if (catalogIndex < 0)
                return -1;
            for (int i = 0; i < ItemSlotCount; i++)
                if (_slots[i] == catalogIndex)
                    return i;
            return -1;
        }

        public void Clear()
        {
            for (int i = 0; i < ItemSlotCount; i++)
                _slots[i] = Empty;
        }

        /// <summary>
        /// 가진 아이템을 칸에 맞춘다. 아직 칸이 없는 아이템을 첫 빈 칸(없으면 예약만 남은 칸)에 넣고, 새로 넣은 칸 번호를
        /// <paramref name="addedSlots"/> 에 담는다(획득 연출용). 칸이 모자라면 남는 아이템은 넣지 않는다.
        /// </summary>
        /// <param name="ownedItems">지금 가진 아이템의 카탈로그 번호(맨손 제외). 순서대로 채운다.</param>
        /// <returns>칸 배치가 바뀌었으면 true.</returns>
        public bool Sync(IReadOnlyList<int> ownedItems, List<int> addedSlots)
        {
            if (ownedItems == null)
                return false;

            bool changed = false;
            for (int i = 0; i < ownedItems.Count; i++)
            {
                int item = ownedItems[i];
                if (item < 0 || SlotOf(item) >= 0)
                    continue;

                int slot = FindFreeSlot(ownedItems);
                if (slot < 0)
                    continue;

                _slots[slot] = item;
                addedSlots?.Add(slot);
                changed = true;
            }
            return changed;
        }

        /// <summary><paramref name="from"/> 칸의 것을 <paramref name="to"/> 칸으로 옮긴다. 그 칸에 무엇이 있으면 맞바꾼다.</summary>
        public bool Move(int from, int to)
        {
            if (from < 0 || from >= ItemSlotCount || to < 0 || to >= ItemSlotCount || from == to
                || _slots[from] == Empty)
                return false;

            (_slots[from], _slots[to]) = (_slots[to], _slots[from]);
            return true;
        }

        /// <summary>저장용 — 칸마다 아이템 고유 키(빈 칸은 빈 문자열).</summary>
        public string[] ToIds(Func<int, string> idOf)
        {
            var ids = new string[ItemSlotCount];
            for (int i = 0; i < ItemSlotCount; i++)
                ids[i] = _slots[i] == Empty || idOf == null ? string.Empty : idOf(_slots[i]) ?? string.Empty;
            return ids;
        }

        /// <summary>저장된 고유 키 배열로 칸을 되살린다. 모르는 키·중복은 빈 칸으로 둔다.</summary>
        public void Restore(IReadOnlyList<string> ids, Func<string, int> indexOf)
        {
            Clear();
            if (ids == null || indexOf == null)
                return;

            for (int i = 0; i < ItemSlotCount && i < ids.Count; i++)
            {
                int item = indexOf(ids[i]);
                if (item >= 0 && SlotOf(item) < 0)
                    _slots[i] = item;
            }
        }

        private int FindFreeSlot(IReadOnlyList<int> ownedItems)
        {
            for (int i = 0; i < ItemSlotCount; i++)
                if (_slots[i] == Empty)
                    return i;

            // 완전히 빈 칸이 없으면, 지금 갖지 않은 아이템의 예약 자리를 쓴다.
            for (int i = 0; i < ItemSlotCount; i++)
                if (!Contains(ownedItems, _slots[i]))
                    return i;
            return -1;
        }

        private static bool Contains(IReadOnlyList<int> items, int value)
        {
            for (int i = 0; i < items.Count; i++)
                if (items[i] == value)
                    return true;
            return false;
        }
    }
}
