using System;
using UnityEngine;

namespace GhostHunter.Gameplay.Recovery
{
    /// <summary>
    /// NGO 서버를 다시 시작할 때 필요한, Steam 로비의 한 스테이지에 속한 상태.
    /// 씬 오브젝트는 배열 인덱스/씬 경로, 플레이어는 Steam ID로 식별한다.
    /// </summary>
    [Serializable]
    public sealed class StageRecoverySnapshot
    {
        public string StageId;
        public uint Sequence;
        public PlayerState[] Players = Array.Empty<PlayerState>();
        public FurnitureState[] Furniture = Array.Empty<FurnitureState>();
        public PoolFurnitureState[] PoolFurniture = Array.Empty<PoolFurnitureState>();
        public StainState[] Stains = Array.Empty<StainState>();
        public DoorState[] Doors = Array.Empty<DoorState>();
        public GhostState Ghost;
        public int FurnitureSeed;
        public bool HasBatteryPack;
        /// <summary>훔쳐진 귀중품 번호(theft-system.md). 옛 스냅샷이면 비어 있다.</summary>
        public int[] StolenValuables = Array.Empty<int>();
        /// <summary>반출 완료된 독립 배치 가구의 씬 경로 목록. 옛 스냅샷이면 비어 있다.</summary>
        public string[] DeliveredStandaloneFurniture = Array.Empty<string>();
        public int StolenMoney;
        public float BatteryPackRemaining;
        public bool FurnitureReady;
        public uint StainRevision;

        [Serializable]
        public struct PlayerState
        {
            public ulong SteamId;
            public Vector3 Position;
            public Quaternion Rotation;
            public int Sanity;
            public bool Alive;
            public ulong[] WitnessedCorpses;
            public Vector3 CorpsePosition;
            public Quaternion CorpseRotation;
            public Vector3 CorpseVelocity;
            public Vector3 CorpseAngularVelocity;
            public ulong CorpseWitnessId;
            public bool Crouching;
            public bool Prone;
            public int BurrowPhase;
            public float BurrowTimer;
            public float BurrowCooldown;
            public bool HeadlampOn;
            /// <summary>쓴 배터리 양. 남은 양이 아니라서 이 필드가 없는 스냅샷은 가득 찬 배터리로 복원된다.</summary>
            public float HeadlampDrained;
            /// <summary>쓴 라이터 연료. 헤드라이트와 같은 이유로 남은 양이 아니라 쓴 양이다.</summary>
            public float LighterDrained;
            public int DriverDurability;
        }

        [Serializable]
        public struct FurnitureState
        {
            public byte Placement;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 LinearVelocity;
            public Vector3 AngularVelocity;
            public int Durability;
            public bool HasLaunched;
        }

        [Serializable]
        public struct PoolFurnitureState
        {
            public string Path;
            public string PoolKey;
            public bool Active;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 LinearVelocity;
            public Vector3 AngularVelocity;
            public int Durability;
            public bool Bundled;
            /// <summary>목표 가구·반출 완료 플래그. 이 필드가 없는 스냅샷은 목표가 아닌 가구로 복원된다.</summary>
            public byte WorkState;
        }

        [Serializable]
        public struct StainState
        {
            public Vector3 Position;
            public float Yaw;
            public uint Revision;
            public bool Placed;
            public bool Cleaned;
        }

        [Serializable]
        public struct DoorState
        {
            public string Path;
            public bool Open;
        }

        [Serializable]
        public struct GhostState
        {
            public bool Exists;
            // 스포너 귀신 종류 목록의 인덱스(Stage1 은 시작할 때 무작위로 고른다). 예전 스냅샷에는 없어 0 으로 읽힌다.
            public int TypeIndex;
            public Vector3 Position;
            public Quaternion Rotation;
            public int Phase;
            public float PhaseElapsed;
            public float NextRoll;
            public bool CleaningThresholdReached;
            public bool HighRiskAttack;
            public bool AttackStartedBelowRecoveryThreshold;
            public int LastTeamSanity;
            // 청소 40% 일회성 강제 어택(원문 0.3). 예전 스냅샷에는 없어 둘 다 false 로 읽힌다 — 이미 40%를 넘긴 판이면 다시 발동하지 않는다.
            public bool CleaningAttackPending;
            public bool CleaningAttackFired;
            public float PhenomenonCooldown;
            public int LastPhenomenon;
            public uint PhenomenaPoolMask;
            public int CleaningProgress;
            public int Pursuit;
            public ulong TargetSteamId;
            public ulong WitnessedHidingSteamId;
            public ulong WitnessedBurrowSteamId;
            public bool TargetWasVisible;
            public Vector3 LastKnownPosition;
            public Vector3 RoamDestination;
            public float RoamGiveUpRemaining;
            public float SearchRemaining;
            public float TargetSelectionRemaining;
            public float RepathRemaining;
            public float PathRebuildRemaining;
            public float CatchCooldownRemaining;
            public GhostTrackedPlayerState[] TrackedPlayers;
        }

        [Serializable]
        public struct GhostTrackedPlayerState
        {
            public ulong SteamId;
            public float BodyWitnessRemaining;
            public float BedConcealTimer;
            public bool BedGranted;
            public bool WasBurrowed;
            public bool BurrowExposed;
        }
    }

    /// <summary>새 서버가 스냅샷을 적용할 때 자동 랜덤 생성과 AI 틱을 중지한다.</summary>
    public static class StageRecoveryGate
    {
        public static bool Restoring { get; set; }
    }
}
