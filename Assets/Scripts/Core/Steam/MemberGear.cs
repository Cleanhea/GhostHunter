namespace GhostHunter.Core.Steam
{
    /// <summary>
    /// 드라이버 보유 단계. 값은 로비 데이터에 쓰이므로 바꾸지 않는다. 0 은 예전 나무 드라이버 자리였다 —
    /// 2026-12-13 사용자 결정으로 나무 드라이버 시작 지급을 없애 "없음"이 됐다(드라이버는 드릴카 선반의 철제만).
    /// </summary>
    public enum DriverTier
    {
        None = 0,
        Iron = 1,
    }

    /// <summary>
    /// 플레이어 한 명의 장비 — 판 사이에 유지된다(2026-09-29 사용자 확정: 드라이버는 플레이어별).
    /// 방장이 Steam 로비 데이터에 "등급,내구도,라이터,촛불,배트" 로 적는다. 기록이 없으면 빈손으로 시작한다
    /// (드라이버·라이터·촛불·배트 없음 — 2026-12-13 대걸레·나무 드라이버 시작 지급 삭제, 사용자 결정).
    /// 철제 드라이버·라이터·촛불·야구 배트는 드릴카 선반(<see cref="ShelfStock"/>)에서 꺼낸 사람이 갖는다(2026-11-09, 2026-12-11).
    /// </summary>
    public readonly struct MemberGear
    {
        public readonly DriverTier Driver;
        public readonly int DriverDurability;
        public readonly bool HasLighter;

        /// <summary>들고 있는 촛불 수. 부활 의식에서 촛대에 꽂을 때 하나씩 쓴다.</summary>
        public readonly int Candles;

        /// <summary>상점 야구 배트를 보유하고 있는가(판 사이 유지).</summary>
        public readonly bool HasBat;

        public MemberGear(DriverTier driver, int driverDurability, bool hasLighter, int candles = 0, bool hasBat = false)
        {
            Driver = driver;
            // 드라이버가 없으면 내구도도 없다 — 선반에서 철제를 꺼내면 최대 내구도로 생긴다.
            DriverDurability = driver == DriverTier.None ? 0 : StageShopRules.Clamp(driverDurability);
            HasLighter = hasLighter;
            Candles = candles < 0 ? 0 : candles;
            HasBat = hasBat;
        }

        /// <summary>시작 장비 — 아무것도 없다(맨손). 드라이버·라이터·촛불·배트는 드릴카 선반에서 꺼내야 생긴다.</summary>
        public static MemberGear Starting => new(DriverTier.None, 0, false);

        /// <summary>드라이버를 가졌는가 — 퀵슬롯에 드라이버 칸이 생기는 조건이다.</summary>
        public bool HasDriver => Driver != DriverTier.None;

        public MemberGear WithDurability(int durability) => new(Driver, durability, HasLighter, Candles, HasBat);

        public MemberGear WithCandles(int candles) => new(Driver, DriverDurability, HasLighter, candles, HasBat);

        public MemberGear WithBat(bool hasBat) => new(Driver, DriverDurability, HasLighter, Candles, hasBat);

        public string ToLobbyData() =>
            $"{(int)Driver},{DriverDurability},{(HasLighter ? 1 : 0)},{Candles},{(HasBat ? 1 : 0)}";

        /// <summary>"등급,내구도,라이터,촛불,배트" 를 읽는다. 촛불·배트가 없던 옛 3~4필드 형식도 호환한다.</summary>
        public static bool TryFromLobbyData(string data, out MemberGear gear)
        {
            gear = Starting;
            if (string.IsNullOrEmpty(data))
                return false;

            string[] fields = data.Split(',');
            int candles = 0;
            int bat = 0;
            if (fields.Length is < 3 or > 5
                || !int.TryParse(fields[0], out int tier) || tier is < 0 or > 1
                || !int.TryParse(fields[1], out int durability)
                || !int.TryParse(fields[2], out int lighter) || lighter is < 0 or > 1
                || (fields.Length >= 4 && (!int.TryParse(fields[3], out candles) || candles < 0))
                || (fields.Length == 5 && (!int.TryParse(fields[4], out bat) || bat is < 0 or > 1)))
            {
                return false;
            }

            gear = new MemberGear((DriverTier)tier, durability, lighter == 1, candles, bat == 1);
            return true;
        }
    }
}
