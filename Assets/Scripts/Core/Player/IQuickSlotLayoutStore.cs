using System.Collections.Generic;

namespace GhostHunter.Core.Player
{
    /// <summary>
    /// 로컬 플레이어가 정한 퀵슬롯 아이템 칸 배치(칸마다 아이템 고유 키)를 씬 전환 너머로 보관한다. 스테이지 씬마다 HUD 가
    /// 새로 만들어지므로 Bootstrap 이 들고 있다 → docs/architecture/quick-slot.md §5. 서버 검증과 무관한 로컬 표시 상태다.
    /// </summary>
    public interface IQuickSlotLayoutStore
    {
        /// <summary>저장된 배치. 저장한 적이 없으면 빈 목록.</summary>
        IReadOnlyList<string> Load();

        void Save(IReadOnlyList<string> itemIds);
    }

    /// <summary>앱 수명 동안 메모리에만 두는 기본 구현. 판 사이 장비 자체도 세션(로비 데이터)에만 있으므로 디스크에 쓰지 않는다.</summary>
    public sealed class QuickSlotLayoutStore : IQuickSlotLayoutStore
    {
        private string[] _ids = System.Array.Empty<string>();

        public IReadOnlyList<string> Load() => _ids;

        public void Save(IReadOnlyList<string> itemIds)
        {
            if (itemIds == null)
            {
                _ids = System.Array.Empty<string>();
                return;
            }

            var copy = new string[itemIds.Count];
            for (int i = 0; i < copy.Length; i++)
                copy[i] = itemIds[i] ?? string.Empty;
            _ids = copy;
        }
    }
}
