namespace GhostHunter.Gameplay.Sanity
{
    /// <summary>Tab 개발 HUD에서 HP·죽음 시스템 코어와 공격 등급·회복·부활을 검증하는 서비스.</summary>
    public interface ISanityDebug
    {
        bool CanControl { get; }
        string StatusSummary { get; }
        string LastStatus { get; }

        /// <summary>HP 슬라이더의 최소·최대 눈금. 설정 에셋의 범위를 그대로 노출한다.</summary>
        int SanityMinimum { get; }
        int SanityMaximum { get; }

        /// <summary>로컬 플레이어에게 지정 공격 등급의 HP 피해를 적용한다(3초 무적 규칙 포함).</summary>
        void ApplyLocalAttackDamage(GhostAttackTier tier);

        /// <summary>로컬 플레이어의 HP를 회복한다(Dead 불가, 최대 HP 제한).</summary>
        void RestoreLocalSanity();

        void MarkLocalPlayerDead();

        /// <summary>호스트가 첫 생존 원격 플레이어 한 명을 사망 처리한다. 로컬 봇 검증용.</summary>
        void MarkNextRemotePlayerDead();

        /// <summary>사망한 로컬 플레이어를 정상 HP(100)로 되살린다.</summary>
        void ReviveLocalPlayer();

        /// <summary>사망한 로컬 플레이어를 지정 HP(예: 폐급 50)로 되살린다.</summary>
        void ReviveLocalPlayerWithHealth(int health);

        /// <summary>연결된 사망 플레이어 전원을 되살린다(호스트 전용).</summary>
        void ReviveTeam();

        void ResetLocalPlayerForStage();

        /// <summary>로컬 소유 플레이어의 현재 개인 HP. 생존한 로컬 상태가 없으면 false.</summary>
        bool TryGetLocalSanity(out int health);

        /// <summary>로컬 소유 플레이어의 개인 HP를 지정 값으로 즉시 맞춘다(서버 권위, 0이면 사망).</summary>
        void SetLocalSanity(int value);

        /// <summary>생존 플레이어 팀 평균 HP의 반올림 정수. 생존자가 없으면 false.</summary>
        bool TryGetTeamSanity(out int roundedAverage);

        /// <summary>연결된 전체 플레이어의 개인 HP를 한 번에 지정 값으로 맞춘다(호스트 전용).</summary>
        void SetTeamSanity(int value);
    }
}
