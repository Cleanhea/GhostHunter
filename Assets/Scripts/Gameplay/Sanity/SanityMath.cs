using System;
using UnityEngine;

namespace GhostHunter.Gameplay.Sanity
{
    /// <summary>팀 평균 HP 반올림을 계산한다.</summary>
    internal static class SanityMath
    {
        internal static int RoundTeamAverage(int totalHealth, int livingPlayerCount)
        {
            if (livingPlayerCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(livingPlayerCount));

            float average = (float)totalHealth / livingPlayerCount;

            // 일반적인 반올림을 보장한다. Mathf.RoundToInt의 midpoint-to-even은 쓰지 않는다.
            return Mathf.FloorToInt(average + 0.5f);
        }
    }
}
