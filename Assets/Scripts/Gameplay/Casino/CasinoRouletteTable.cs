using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>룰렛 테이블 진행 단계.</summary>
    public enum RoulettePhase : byte
    {
        /// <summary>베팅 자유. 누군가 스핀을 요청하면 마감 카운트다운으로 넘어간다.</summary>
        Betting = 0,
        /// <summary>베팅은 계속 가능, 마감 시각이 정해진 상태(전원 준비 시 즉시 마감).</summary>
        Closing = 1,
        /// <summary>"노 모어 벳" — 베팅 잠금, 공 발사 직전.</summary>
        NoMoreBets = 2,
        Spinning = 3,
        Result = 4,
    }

    /// <summary>룰렛 좌석 1개(테이블당 3석 · 실제 의자 배치와 1:1).</summary>
    public sealed class RouletteSeatState
    {
        public const ulong EmptyOccupant = ulong.MaxValue;

        public ulong OccupantClientId = EmptyOccupant;
        public string OccupantName = string.Empty;
        public bool Ready;
        public readonly int[] Bets = new int[RouletteRules.SpotCount];
        public int TotalBet;
        public int LastWagered;
        public int LastReturn;

        public bool IsOccupied => OccupantClientId != EmptyOccupant;

        public void ClearBets()
        {
            Array.Clear(Bets, 0, Bets.Length);
            TotalBet = 0;
        }

        public void RecalculateTotal()
        {
            int total = 0;
            for (int i = 0; i < Bets.Length; i++)
                total += Bets[i];
            TotalBet = total;
        }
    }

    /// <summary>
    /// 카지노 홀 서쪽의 3D 룰렛 테이블(유럽식 싱글 제로 · 3석). 기존 장식 메시 위에
    /// 실제 회전하는 3D 휠(37포켓·칸막이·터렛)·공·레이아웃 펠트·칩 스택·돌리·당첨 연출을 런타임에 짓고,
    /// 착석자는 레이아웃을 직접 클릭해 157개 위치에 칩을 놓는다. 서버 판정은 <see cref="CasinoLobbyManager"/> 가 맡는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CasinoRouletteTable : MonoBehaviour
    {
        public const int MaxSeats = 3;
        public const int HistoryLength = 14;

        // ── 테이블 로컬 기하(장식 메시 SM_Casino_RouletteTable 실측) ──
        public const float FeltMinX = -1.20f;
        public const float FeltMaxX = 1.20f;
        public const float FeltMinZ = -0.55f;
        public const float FeltMaxZ = 0.55f;
        public const float FeltY = 0.878f;
        public const float WheelCenterX = -0.74f;
        public const float WheelHoleRadius = 0.428f;
        public const float LayoutOriginX = -0.20f;
        public const float CellWidth = 0.0929f;
        public const float LayoutOriginZ = -0.30f;
        public const float CellDepth = 0.100f;

        private const float SeatZ = 1.12f;
        private static readonly Vector3 HistoryBoardLocal = new(-1.50f, 1.48f, -0.55f);
        private const float ChipRadius = 0.0185f;
        private const float ChipHeight = 0.0034f;
        private const int MaxChipsPerStack = 8;

        // 휠 기하(테이블 로컬 높이).
        private const float RimRadius = 0.43f;
        private const float RimY = 0.985f;
        private const float TrackOuterR = 0.405f;
        private const float TrackOuterY = 0.982f;
        private const float TrackInnerR = 0.335f;
        private const float TrackInnerY = 0.958f;
        private const float NumberOuterR = 0.33f;
        private const float NumberInnerR = 0.25f;
        private const float PocketInnerR = 0.19f;
        private const float PocketFloorY = 0.946f;
        private const float PocketBallR = 0.222f;
        private const float BallRadius = 0.0105f;

        /// <summary>좌석 0 = 가운데 의자, 1 = 레이아웃 끝 의자, 2 = 휠 옆 의자(로컬 x).</summary>
        private static readonly float[] SeatX = { 0.30f, 0.95f, -0.35f };
        private static readonly Vector3[] SeatChipOffsets =
        {
            new(0f, 0f, 0f),
            new(-0.010f, 0f, -0.009f),
            new(0.010f, 0f, -0.009f),
        };
        public static readonly Color[] SeatColors =
        {
            new(0.33f, 0.84f, 0.68f, 1f),
            new(0.96f, 0.75f, 0.30f, 1f),
            new(0.72f, 0.50f, 0.98f, 1f),
        };

        private sealed class StackVisual
        {
            public readonly List<GameObject> Chips = new();
            public GameObject Marker;
            public Vector3 BasePos;
            public bool Losing;
            public bool Winning;
        }

        private struct SpinAnimation
        {
            public bool Active;
            public bool Settled;
            public float StartTime;
            public float Duration;
            public float Psi0;
            public float Travel;
            public float PocketAngle;
            public int WinningNumber;
            public int HopCount;
            public int LastHopIndex;
            public bool SettleSfxPlayed;
            public uint Seed;
        }

        private CasinoLobbyManager _manager;
        private CasinoArtGenerator _art;
        private CasinoSoundBank _sound;

        // ── 동기화 상태 ──
        public int TableId { get; private set; } = -1;
        public RoulettePhase Phase { get; internal set; } = RoulettePhase.Betting;
        public int RoundNumber { get; internal set; }
        /// <summary>현재 단계가 끝나는 로컬 시각(Time.time). 카운트다운이 없으면 0.</summary>
        public float PhaseEndsAt { get; internal set; }
        public float PhaseStartedAt { get; internal set; }
        public int WinningNumber { get; internal set; } = -1;
        public uint SpinSeed { get; internal set; }
        public string StatusBanner { get; internal set; } = string.Empty;
        public readonly RouletteSeatState[] Seats = { new(), new(), new() };
        public readonly List<int> History = new(HistoryLength);

        public float PhaseRemaining => PhaseEndsAt > 0f ? Mathf.Max(0f, PhaseEndsAt - Time.time) : 0f;

        // ── 3D 비주얼 ──
        private GameObject _visualRoot;
        private Transform _rotor;
        private Transform _ball;
        private Transform _dolly;
        private Transform _ghostChip;
        private MeshRenderer _ghostChipRenderer;
        private readonly List<Object> _ownedAssets = new();
        private readonly Dictionary<int, Material[]> _chipMats = new();
        private readonly Material[] _seatMarkerMats = new Material[MaxSeats];
        private Material _highlightMat;
        private Material _winHighlightMat;
        private Mesh _chipMesh;
        private Mesh _markerMesh;
        private Mesh _frameBarMesh;
        private readonly List<GameObject> _chipPool = new();
        private int _chipPoolUsed;
        private readonly List<GameObject> _markerPool = new();
        private int _markerPoolUsed;
        private readonly List<StackVisual> _stacks = new();
        private readonly List<Transform> _hoverBars = new();
        private readonly List<Transform> _winBars = new();
        private CasinoTableFx _fx;

        private float _rotorAngle;
        private float _rotorSpeed = 0.35f;
        private SpinAnimation _spin;
        private int _animatedRound = -1;
        private int _celebratedRound = -1;
        private int _hoverSpot = -1;
        private float _resultRevealAt;
        private float _sweepStartedAt = -1f;
        private int _localSeatIndex = -1;
        private readonly List<int> _scratchNumbers = new(18);

        public event Action StateUpdated;

        /// <summary>공이 포켓에 안착한 순간(로컬 연출 기준) 한 번 발생 — 결과 공개 컷인 타이밍.</summary>
        public event Action<int> LocalBallSettled;

        private bool IsLocalSeated => _manager != null && _manager.ActiveRoulette == this;

        public int OccupiedSeatCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < MaxSeats; i++)
                {
                    if (Seats[i].IsOccupied)
                        c++;
                }
                return c;
            }
        }

        public string InteractionPrompt
        {
            get
            {
                string status = Phase switch
                {
                    RoulettePhase.Spinning => "회전 중",
                    RoulettePhase.Result => "결과 발표",
                    RoulettePhase.NoMoreBets => "베팅 마감",
                    RoulettePhase.Closing => "마감 임박",
                    _ => "베팅 중",
                };
                return $"E: 룰렛 테이블 착석 ({OccupiedSeatCount}/{MaxSeats} · {status})";
            }
        }

        public bool IsBettingOpen => Phase == RoulettePhase.Betting || Phase == RoulettePhase.Closing;

        /// <summary>공이 아직 굴러가는 중인지(로컬 애니메이션 기준).</summary>
        public bool IsBallRolling => _spin.Active && !_spin.Settled;

        /// <summary>결과가 화면에 공개됐는지(공 안착 이후).</summary>
        public bool IsResultRevealed => Phase == RoulettePhase.Result && (!_spin.Active || _spin.Settled);

        public int FindSeatOf(ulong clientId)
        {
            for (int i = 0; i < MaxSeats; i++)
            {
                if (Seats[i].IsOccupied && Seats[i].OccupantClientId == clientId)
                    return i;
            }
            return -1;
        }

        public int LastResult => History.Count > 0 ? History[0] : -1;

        // ───────────────────────── 포즈 ─────────────────────────

        public Pose GetSeatBodyPose(int seatIndex)
        {
            int i = Mathf.Clamp(seatIndex, 0, MaxSeats - 1);
            Vector3 pos = transform.TransformPoint(new Vector3(SeatX[i], 0.02f, SeatZ));
            Vector3 target = transform.TransformPoint(new Vector3(SeatX[i] * 0.6f, 0.02f, -0.2f));
            Vector3 flat = target - pos;
            flat.y = 0f;
            return new Pose(pos, flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : transform.rotation);
        }

        /// <summary>착석 카메라. 공이 도는 동안과 결과 직후에는 휠 근접 시점, 그 외에는 레이아웃 전경.</summary>
        public Pose GetSeatCameraPose(int seatIndex)
        {
            int i = Mathf.Clamp(seatIndex, 0, MaxSeats - 1);
            bool wheelFocus = Phase == RoulettePhase.Spinning
                || Phase == RoulettePhase.NoMoreBets
                || (Phase == RoulettePhase.Result && Time.time < _resultRevealAt + 1.6f);
            Vector3 pos;
            Vector3 look;
            if (wheelFocus)
            {
                pos = new Vector3(WheelCenterX + 0.30f + SeatX[i] * 0.12f, 1.40f, 0.62f);
                look = new Vector3(WheelCenterX - 0.02f, 0.94f, -0.04f);
            }
            else
            {
                // 레이아웃(2:1 ~ 0번) 전체가 화면 가운데를 채우도록 레이아웃 중심 위로 몸을 기울인 시점.
                pos = new Vector3(0.45f + (SeatX[i] - 0.30f) * 0.30f, 1.33f, 0.68f);
                look = new Vector3(0.45f + (SeatX[i] - 0.30f) * 0.15f, 0.86f, -0.08f);
            }
            Vector3 wp = transform.TransformPoint(pos);
            Vector3 wl = transform.TransformPoint(look);
            return new Pose(wp, Quaternion.LookRotation((wl - wp).normalized, Vector3.up));
        }

        /// <summary>휠 끝 기둥의 전광 이력판 포즈(앞면이 착석자 쪽).</summary>
        public Pose GetHistoryBoardPose()
        {
            Vector3 p = transform.TransformPoint(HistoryBoardLocal);
            Quaternion r = transform.rotation * Quaternion.Euler(0f, 180f + 32f, 0f);
            return new Pose(p, r);
        }

        /// <summary>레이아웃 위 상태 콜아웃(착석자 시선으로 기울임).</summary>
        public Pose GetCalloutPose()
        {
            Vector3 p = transform.TransformPoint(new Vector3(0.45f, FeltY + 0.11f, -0.44f));
            Quaternion r = transform.rotation * Quaternion.Euler(28f, 180f, 0f);
            return new Pose(p, r);
        }

        public Vector3 GetSeatLabelWorldPos(int seatIndex)
        {
            int i = Mathf.Clamp(seatIndex, 0, MaxSeats - 1);
            return transform.TransformPoint(new Vector3(SeatX[i], FeltY + 0.004f, 0.30f));
        }

        public Quaternion GetFlatLabelRotation()
            => transform.rotation * Quaternion.Euler(90f, 180f, 0f);

        public Vector3 SpotWorldPosition(int spotIndex)
        {
            if (!RouletteRules.TryGetSpot(spotIndex, out RouletteSpot s))
                return transform.position;
            return transform.TransformPoint(LayoutToLocal(s.ChipPoint.x, s.ChipPoint.y, FeltY));
        }

        public static Vector3 LayoutToLocal(float u, float v, float y)
            => new(LayoutOriginX + (u + 1f) * CellWidth, y, LayoutOriginZ + v * CellDepth);

        /// <summary>마우스 레이를 펠트 평면과 교차시켜 베팅 위치를 찾는다.</summary>
        public bool TryRaycastLayout(Ray ray, out int spotIndex)
        {
            spotIndex = -1;
            Vector3 o = transform.InverseTransformPoint(ray.origin);
            Vector3 d = transform.InverseTransformDirection(ray.direction);
            if (Mathf.Abs(d.y) < 1e-5f)
                return false;
            float t = (FeltY - o.y) / d.y;
            if (t <= 0f || t > 6f)
                return false;
            Vector3 hit = o + d * t;
            float u = (hit.x - LayoutOriginX) / CellWidth - 1f;
            float v = (hit.z - LayoutOriginZ) / CellDepth;
            spotIndex = RouletteRules.HitTest(u, v);
            return spotIndex >= 0;
        }

        public void SetLocalSeatedIndex(int seatIndex) => _localSeatIndex = seatIndex;

        public void SetHoveredSpot(int spotIndex, int ghostChipValue)
        {
            _hoverSpot = spotIndex;
            if (_ghostChip == null)
                return;
            bool show = spotIndex >= 0 && ghostChipValue > 0 && IsBettingOpen && IsLocalSeated;
            _ghostChip.gameObject.SetActive(show);
            if (show)
            {
                RouletteRules.TryGetSpot(spotIndex, out RouletteSpot s);
                int seat = Mathf.Max(0, _localSeatIndex);
                int existing = seat < MaxSeats ? Seats[seat].Bets[spotIndex] : 0;
                int stackCount = Mathf.Min(MaxChipsPerStack, ChipBreakdownCount(existing));
                Vector3 p = LayoutToLocal(s.ChipPoint.x, s.ChipPoint.y, FeltY + 0.0015f + stackCount * ChipHeight)
                    + SeatChipOffsets[seat];
                _ghostChip.localPosition = p + Vector3.up * (0.006f + 0.003f * Mathf.Sin(Time.time * 7f));
                _ghostChipRenderer.sharedMaterials = GetChipMaterials(ghostChipValue);
            }
        }

        // ───────────────────────── 매니저 연결 ─────────────────────────

        internal void AttachManager(CasinoLobbyManager manager, int tableId, CasinoArtGenerator art, CasinoSoundBank sound)
        {
            _manager = manager;
            TableId = tableId;
            _art = art;
            _sound = sound;
            BuildVisuals();
        }

        public void RequestInteract()
        {
            if (_manager != null)
                _manager.RequestOpenRoulette(this);
        }

        /// <summary>네트워크 스냅샷 적용 직후 칩 스택·돌리·스핀 애니메이션을 갱신한다.</summary>
        internal void NotifyStateChanged(float spinElapsed, bool chipSound)
        {
            if (chipSound)
                PlayAtLayout(CasinoSfx.ChipClack, 0.62f, 0.95f + UnityEngine.Random.Range(0f, 0.1f));

            if ((Phase == RoulettePhase.Spinning || Phase == RoulettePhase.Result) && WinningNumber >= 0
                && _animatedRound != RoundNumber)
            {
                _animatedRound = RoundNumber;
                // 결과 단계에 처음 들어온(늦게 합류한) 클라이언트는 공을 바로 포켓에 둔다.
                float elapsed = Phase == RoulettePhase.Result ? 999f : Mathf.Max(0f, spinElapsed);
                BeginSpinAnimation(elapsed);
            }

            SyncChipStacks();
            UpdateDolly();
            StateUpdated?.Invoke();
        }

        internal bool TryConsumeRoundCelebration()
        {
            if (RoundNumber <= 0 || _celebratedRound == RoundNumber)
                return false;
            _celebratedRound = RoundNumber;
            return true;
        }

        internal void TriggerTableCelebration(int bestRatio, bool anyWin)
        {
            if (_fx == null)
                return;
            if (!anyWin)
            {
                _fx.LossFlash();
                return;
            }
            if (bestRatio >= 35)
                _fx.Burst(28, 22, 3.4f, Color.white, Color.white, rainbow: true);
            else if (bestRatio >= 8)
                _fx.Burst(22, 16, 2.4f, new Color(1f, 0.86f, 0.22f), new Color(0.3f, 1f, 0.7f));
            else
                _fx.Burst(12, 8, 1.6f, new Color(0.28f, 1f, 0.68f), new Color(1f, 0.86f, 0.22f));
        }

        // ───────────────────────── 매 프레임 ─────────────────────────

        private void Update()
        {
            if (_visualRoot == null)
                return;

            float dt = Time.deltaTime;
            float now = Time.time;

            // 회전판: 평소 느리게 돌다가 스핀 순간 가속 후 서서히 원래 속도로.
            _rotorSpeed = Mathf.Lerp(_rotorSpeed, 0.35f, 1f - Mathf.Exp(-dt * 0.22f));
            _rotorAngle += _rotorSpeed * dt;
            if (_rotorAngle > Mathf.PI * 2f)
                _rotorAngle -= Mathf.PI * 2f;
            if (_rotor != null)
                _rotor.localRotation = Quaternion.Euler(0f, -_rotorAngle * Mathf.Rad2Deg, 0f);

            TickBall(now);
            TickHoverBars(now);
            TickWinBars(now);
            TickChipSweep(now);
            TickLocalTension();
            _fx?.Tick(dt);
        }

        private void OnDestroy()
        {
            _fx?.Dispose();
            _fx = null;
            for (int i = 0; i < _ownedAssets.Count; i++)
                CasinoMeshKit.DestroyRuntime(_ownedAssets[i]);
            _ownedAssets.Clear();
            CasinoMeshKit.DestroyRuntime(_visualRoot);
        }

        // ───────────────────────── 스핀 애니메이션 ─────────────────────────

        private static float PocketAngle(int wheelIndex)
            => Mathf.PI * 2f * (1f - (wheelIndex + 0.5f) / RouletteRules.PocketCount);

        private void BeginSpinAnimation(float elapsed)
        {
            float duration = _manager != null && _manager.Settings != null ? _manager.Settings.RouletteSpinSeconds : 7.2f;
            _rotorSpeed = 1.55f;
            float launchWorld = -Mathf.PI * 0.5f; // 딜러쪽(-z)에서 던진다.
            float psi0 = launchWorld - _rotorAngle;
            float pocket = PocketAngle(RouletteRules.WheelIndexOf(WinningNumber));
            const int baseTurns = 9;
            float delta = Mathf.Repeat(psi0 - baseTurns * Mathf.PI * 2f - pocket, Mathf.PI * 2f);
            var rng = new HorseRaceRules.DeterministicRng(SpinSeed == 0 ? 7u : SpinSeed);

            _spin = new SpinAnimation
            {
                Active = true,
                Settled = false,
                StartTime = Time.time - elapsed,
                Duration = duration,
                Psi0 = psi0,
                Travel = baseTurns * Mathf.PI * 2f + delta,
                PocketAngle = pocket,
                WinningNumber = WinningNumber,
                HopCount = 3 + (int)(rng.Next01() * 3f),
                LastHopIndex = -1,
                SettleSfxPlayed = false,
                Seed = SpinSeed,
            };
            if (elapsed < 0.3f)
            {
                PlayAtWheel(CasinoSfx.RouletteBallLaunch, 0.78f, 1f);
                float pitch = CasinoSoundBank.BallRollClipSeconds / Mathf.Max(1f, duration);
                PlayAtWheel(CasinoSfx.RouletteBallRoll, 0.62f, Mathf.Clamp(pitch, 0.7f, 1.5f));
            }
            if (_ball != null)
                _ball.gameObject.SetActive(true);
            if (elapsed >= duration)
                _spin.Settled = true;
        }

        private void TickBall(float now)
        {
            if (_ball == null || !_spin.Active)
                return;

            float x = Mathf.Clamp01((now - _spin.StartTime) / Mathf.Max(0.1f, _spin.Duration));
            float g = 1f - Mathf.Pow(1f - x, 2.35f);
            float psi = _spin.Psi0 - _spin.Travel * g;
            float r;
            float y;
            const float spiralStart = 0.50f;
            const float pocketZone = 0.70f;
            const float settleAt = 0.985f;

            if (x >= settleAt || _spin.Settled)
            {
                psi = _spin.PocketAngle;
                r = PocketBallR;
                y = PocketFloorY + BallRadius;
                if (!_spin.Settled)
                {
                    _spin.Settled = true;
                    _resultRevealAt = now;
                    LocalBallSettled?.Invoke(_spin.WinningNumber);
                    UpdateDolly();
                    StateUpdated?.Invoke();
                }
            }
            else if (x < spiralStart)
            {
                r = TrackOuterR - BallRadius - 0.001f + 0.0015f * Mathf.Sin(now * 31f);
                y = TrackY(r) + BallRadius;
            }
            else if (x < pocketZone)
            {
                float k = Mathf.SmoothStep(0f, 1f, (x - spiralStart) / (pocketZone - spiralStart));
                r = Mathf.Lerp(TrackOuterR - BallRadius - 0.001f, TrackInnerR - 0.002f, k);
                y = TrackY(Mathf.Max(TrackInnerR, r)) + BallRadius;
                // 디플렉터(다이아몬드)에 부딪혀 살짝 튀어 오른다.
                float hopPhase = Mathf.Repeat((x - spiralStart) / (pocketZone - spiralStart) * 2.2f, 1f);
                y += Mathf.Max(0f, Mathf.Sin(hopPhase * Mathf.PI)) * 0.006f * (1f - k);
            }
            else
            {
                // 포켓 칸막이 위를 튕기며 이동.
                float z = (x - pocketZone) / (settleAt - pocketZone);
                int hops = Mathf.Max(1, _spin.HopCount);
                float hf = z * hops;
                int hopIndex = Mathf.Min(hops - 1, (int)hf);
                float hp = hf - hopIndex;
                float amp = Mathf.Lerp(0.024f, 0.004f, (float)hopIndex / hops);
                float rFrom = hopIndex == 0 ? TrackInnerR - 0.004f : Mathf.Lerp(0.300f, 0.236f, (float)hopIndex / hops);
                float rTo = Mathf.Lerp(0.300f, PocketBallR, (float)(hopIndex + 1) / hops);
                r = Mathf.Lerp(rFrom, rTo, hp);
                float floor = Mathf.Lerp(NumberSurfaceY(rFrom), PocketFloorY, Mathf.Clamp01((NumberInnerR + 0.01f - r) / 0.03f));
                y = floor + BallRadius + Mathf.Sin(hp * Mathf.PI) * amp;
                if (hopIndex != _spin.LastHopIndex)
                {
                    _spin.LastHopIndex = hopIndex;
                    PlayAtWheel(CasinoSfx.RouletteBallBounce, Mathf.Lerp(0.75f, 0.35f, (float)hopIndex / hops),
                        0.92f + 0.1f * hopIndex);
                    if (IsLocalSeated && _manager.Juice != null)
                        _manager.Juice.TriggerImpact(0.16f, -1.4f, UnityEngine.Random.Range(-1.5f, 1.5f), 0.45f, 0.06f);
                }
                if (!_spin.SettleSfxPlayed && z > 0.82f)
                {
                    _spin.SettleSfxPlayed = true;
                    PlayAtWheel(CasinoSfx.RouletteBallSettle, 0.72f, 1f);
                }
            }

            float worldAngle = _rotorAngle + psi;
            _ball.localPosition = new Vector3(
                WheelCenterX + Mathf.Cos(worldAngle) * r,
                y,
                Mathf.Sin(worldAngle) * r);
        }

        private static float TrackY(float r)
            => Mathf.Lerp(TrackInnerY, TrackOuterY, Mathf.InverseLerp(TrackInnerR, TrackOuterR, r));

        private static float NumberSurfaceY(float r)
            => r >= NumberInnerR ? Mathf.Lerp(0.957f, 0.953f, Mathf.InverseLerp(NumberInnerR, NumberOuterR, r)) + 0.004f : PocketFloorY;

        private void TickLocalTension()
        {
            if (!IsLocalSeated || _manager.Juice == null)
                return;
            int seat = FindSeatOf(_manager.LocalClientId);
            if (seat < 0 || Seats[seat].TotalBet <= 0)
                return;

            if (Phase == RoulettePhase.Spinning && _spin.Active && !_spin.Settled)
            {
                float x = Mathf.Clamp01((Time.time - _spin.StartTime) / Mathf.Max(0.1f, _spin.Duration));
                if (x > 0.45f)
                {
                    float level = Mathf.Lerp(0.30f, 0.95f, Mathf.InverseLerp(0.45f, 0.97f, x));
                    _manager.Juice.SetTension(level, x > 0.7f ? "볼이 떨어진다!!" : "NO MORE BETS · 볼 회전 중");
                    _fx?.SetTension(level * 0.8f);
                }
            }
        }

        // ───────────────────────── 칩 스택 ─────────────────────────

        private void SyncChipStacks()
        {
            if (_visualRoot == null)
                return;

            _chipPoolUsed = 0;
            _markerPoolUsed = 0;
            _stacks.Clear();

            bool resultShown = Phase == RoulettePhase.Result && WinningNumber >= 0;
            for (int s = 0; s < MaxSeats; s++)
            {
                RouletteSeatState seat = Seats[s];
                for (int spot = 0; spot < seat.Bets.Length; spot++)
                {
                    int amount = seat.Bets[spot];
                    if (amount <= 0)
                        continue;
                    RouletteRules.TryGetSpot(spot, out RouletteSpot rs);
                    Vector3 basePos = LayoutToLocal(rs.ChipPoint.x, rs.ChipPoint.y, FeltY + 0.0015f) + SeatChipOffsets[s];
                    var stack = new StackVisual
                    {
                        BasePos = basePos,
                        Winning = resultShown && rs.Covers(WinningNumber),
                        Losing = resultShown && !rs.Covers(WinningNumber),
                    };
                    BuildStack(stack, amount, s);
                    _stacks.Add(stack);
                }
            }

            for (int i = _chipPoolUsed; i < _chipPool.Count; i++)
                _chipPool[i].SetActive(false);
            for (int i = _markerPoolUsed; i < _markerPool.Count; i++)
                _markerPool[i].SetActive(false);

            if (!resultShown)
                _sweepStartedAt = -1f;
        }

        private void BuildStack(StackVisual stack, int amount, int seat)
        {
            int[] denoms = DenominationsDescending();
            int remaining = amount;
            int count = 0;
            for (int d = 0; d < denoms.Length && count < MaxChipsPerStack; d++)
            {
                while (remaining >= denoms[d] && count < MaxChipsPerStack)
                {
                    remaining -= denoms[d];
                    GameObject chip = TakeChip();
                    chip.transform.localPosition = stack.BasePos + new Vector3(
                        ((count * 37) % 5 - 2) * 0.0005f, count * ChipHeight, ((count * 53) % 5 - 2) * 0.0005f);
                    chip.transform.localRotation = Quaternion.Euler(0f, count * 47f, 0f);
                    chip.GetComponent<MeshRenderer>().sharedMaterials = GetChipMaterials(denoms[d]);
                    stack.Chips.Add(chip);
                    count++;
                }
            }
            if (remaining > 0 && count < MaxChipsPerStack)
            {
                GameObject chip = TakeChip();
                chip.transform.localPosition = stack.BasePos + new Vector3(0f, count * ChipHeight, 0f);
                chip.GetComponent<MeshRenderer>().sharedMaterials = GetChipMaterials(denoms[denoms.Length - 1]);
                stack.Chips.Add(chip);
                count++;
            }

            GameObject marker = TakeMarker();
            marker.transform.localPosition = stack.BasePos + new Vector3(0f, count * ChipHeight + 0.0004f, 0f);
            marker.GetComponent<MeshRenderer>().sharedMaterial = _seatMarkerMats[Mathf.Clamp(seat, 0, MaxSeats - 1)];
            stack.Marker = marker;
        }

        private int[] _denomCache;

        private int[] DenominationsDescending()
        {
            if (_denomCache != null)
                return _denomCache;
            int[] chips = _manager != null && _manager.Settings != null ? _manager.Settings.RouletteChipValues : new[] { 1, 5, 10, 25, 50 };
            var list = new List<int>(chips);
            list.Sort((a, b) => b.CompareTo(a));
            _denomCache = list.ToArray();
            return _denomCache;
        }

        private int ChipBreakdownCount(int amount)
        {
            if (amount <= 0)
                return 0;
            int[] denoms = DenominationsDescending();
            int count = 0;
            int rem = amount;
            for (int d = 0; d < denoms.Length; d++)
            {
                while (rem >= denoms[d] && count < MaxChipsPerStack)
                {
                    rem -= denoms[d];
                    count++;
                }
            }
            return rem > 0 ? Mathf.Min(MaxChipsPerStack, count + 1) : count;
        }

        private GameObject TakeChip()
        {
            if (_chipPoolUsed >= _chipPool.Count)
            {
                GameObject go = CasinoMeshKit.Spawn("BetChip", _visualRoot.transform, _chipMesh, GetChipMaterials(1));
                _chipPool.Add(go);
            }
            GameObject chip = _chipPool[_chipPoolUsed++];
            chip.SetActive(true);
            chip.transform.localScale = Vector3.one;
            return chip;
        }

        private GameObject TakeMarker()
        {
            if (_markerPoolUsed >= _markerPool.Count)
            {
                GameObject go = CasinoMeshKit.Spawn("SeatMarker", _visualRoot.transform, _markerMesh, _seatMarkerMats[0]);
                _markerPool.Add(go);
            }
            GameObject m = _markerPool[_markerPoolUsed++];
            m.SetActive(true);
            m.transform.localScale = Vector3.one;
            return m;
        }

        private Material[] GetChipMaterials(int denomination)
        {
            if (_chipMats.TryGetValue(denomination, out Material[] mats))
                return mats;
            (Color outer, Color stripe, _) = CasinoArtGenerator.ChipColors(denomination);
            Material body = CasinoMeshKit.Lit($"Chip_{denomination}", outer, 0.62f, denomination >= 100 ? 0.6f : 0.12f);
            Material edge = CasinoMeshKit.Lit($"ChipStripe_{denomination}", stripe, 0.55f, 0.05f);
            _ownedAssets.Add(body);
            _ownedAssets.Add(edge);
            mats = new[] { body, edge };
            _chipMats[denomination] = mats;
            return mats;
        }

        /// <summary>결과 공개 후 진 칩은 딜러쪽으로 쓸려 가고, 이긴 칩은 들썩인다.</summary>
        private void TickChipSweep(float now)
        {
            if (!IsResultRevealed)
                return;
            if (_sweepStartedAt < 0f)
                _sweepStartedAt = now + 0.9f;
            float t = now - _sweepStartedAt;
            for (int i = 0; i < _stacks.Count; i++)
            {
                StackVisual st = _stacks[i];
                if (st.Losing && t > 0f)
                {
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.75f));
                    Vector3 target = new(0.35f, FeltY + 0.0015f, -0.50f);
                    Vector3 offset = Vector3.Lerp(Vector3.zero, target - st.BasePos, k);
                    for (int c = 0; c < st.Chips.Count; c++)
                    {
                        Transform ct = st.Chips[c].transform;
                        ct.localPosition = st.BasePos + offset + new Vector3(0f, c * ChipHeight * (1f - k), 0f);
                        ct.localScale = Vector3.one * Mathf.Lerp(1f, 0.2f, k);
                        if (k >= 1f)
                            st.Chips[c].SetActive(false);
                    }
                    if (st.Marker != null)
                        st.Marker.SetActive(k < 0.5f);
                }
                else if (st.Winning)
                {
                    float bob = Mathf.Abs(Mathf.Sin((now - _resultRevealAt) * 6f)) * 0.006f * Mathf.Exp(-(now - _resultRevealAt) * 0.6f);
                    for (int c = 0; c < st.Chips.Count; c++)
                        st.Chips[c].transform.localPosition = st.BasePos + new Vector3(0f, c * ChipHeight * 1.0f + bob * (c + 1) * 0.35f, 0f);
                }
            }
        }

        // ───────────────────────── 하이라이트 · 돌리 ─────────────────────────

        private void TickHoverBars(float now)
        {
            int used = 0;
            if (_hoverSpot >= 0 && IsLocalSeated && IsBettingOpen && RouletteRules.TryGetSpot(_hoverSpot, out RouletteSpot s))
            {
                if (RouletteRules.TryGetOutsideBox(s, out Rect box))
                {
                    used = FrameRect(_hoverBars, used, box, 0.004f, _highlightMat);
                }
                else
                {
                    RouletteRules.CollectNumbers(s.Mask, _scratchNumbers);
                    for (int i = 0; i < _scratchNumbers.Count; i++)
                        used = FrameRect(_hoverBars, used, RouletteRules.NumberCellRect(_scratchNumbers[i]), 0.004f, _highlightMat);
                }
            }
            for (int i = used; i < _hoverBars.Count; i++)
                _hoverBars[i].gameObject.SetActive(false);
            if (_highlightMat != null)
                _highlightMat.SetColor("_EmissionColor", new Color(1.2f, 0.95f, 0.45f) * (0.75f + 0.25f * Mathf.Sin(now * 8f)));
        }

        private void TickWinBars(float now)
        {
            int used = 0;
            if (IsResultRevealed && WinningNumber >= 0)
                used = FrameRect(_winBars, used, RouletteRules.NumberCellRect(WinningNumber), 0.006f, _winHighlightMat);
            for (int i = used; i < _winBars.Count; i++)
                _winBars[i].gameObject.SetActive(false);
            if (_winHighlightMat != null)
                _winHighlightMat.SetColor("_EmissionColor", Color.white * (0.9f + 0.5f * Mathf.Abs(Mathf.Sin(now * 5f))));
        }

        /// <summary>레이아웃 사각형 둘레에 발광 막대 4개를 세운다. 반환값 = 사용한 막대 수.</summary>
        private int FrameRect(List<Transform> pool, int used, Rect cell, float thickness, Material mat)
        {
            Vector3 a = LayoutToLocal(cell.xMin, cell.yMin, FeltY + 0.0012f);
            Vector3 b = LayoutToLocal(cell.xMax, cell.yMax, FeltY + 0.0012f);
            float minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
            float minZ = Mathf.Min(a.z, b.z), maxZ = Mathf.Max(a.z, b.z);
            float y = FeltY + 0.0012f;
            used = PlaceBar(pool, used, new Vector3((minX + maxX) * 0.5f, y, minZ), new Vector3(maxX - minX + thickness, 0.0016f, thickness), mat);
            used = PlaceBar(pool, used, new Vector3((minX + maxX) * 0.5f, y, maxZ), new Vector3(maxX - minX + thickness, 0.0016f, thickness), mat);
            used = PlaceBar(pool, used, new Vector3(minX, y, (minZ + maxZ) * 0.5f), new Vector3(thickness, 0.0016f, maxZ - minZ), mat);
            used = PlaceBar(pool, used, new Vector3(maxX, y, (minZ + maxZ) * 0.5f), new Vector3(thickness, 0.0016f, maxZ - minZ), mat);
            return used;
        }

        private int PlaceBar(List<Transform> pool, int used, Vector3 center, Vector3 size, Material mat)
        {
            if (used >= pool.Count)
            {
                GameObject go = CasinoMeshKit.Spawn("HighlightBar", _visualRoot.transform, _frameBarMesh, mat);
                pool.Add(go.transform);
            }
            Transform t = pool[used];
            t.gameObject.SetActive(true);
            t.localPosition = center;
            t.localScale = size;
            return used + 1;
        }

        private void UpdateDolly()
        {
            if (_dolly == null)
                return;
            bool show = WinningNumber >= 0 && IsResultRevealed;
            _dolly.gameObject.SetActive(show);
            if (!show)
                return;
            Rect cell = RouletteRules.NumberCellRect(WinningNumber);
            Vector2 c = WinningNumber == 0 ? new Vector2(-0.42f, 1.5f) : cell.center;
            _dolly.localPosition = LayoutToLocal(c.x, c.y, FeltY);
        }

        // ───────────────────────── 3D 구성 ─────────────────────────

        private void BuildVisuals()
        {
            if (_visualRoot != null || _art == null)
                return;
            if (Shader.Find("Universal Render Pipeline/Lit") == null)
                return;

            _visualRoot = new GameObject("RouletteLiveVisuals");
            _visualRoot.transform.SetParent(transform, false);

            DullDecorativeGold();
            BuildFeltOverlay();
            BuildWheel();
            BuildBallAndDolly();
            BuildHistoryStand();
            BuildChipAssets();

            // 휠 바로 위 보조 점광원은 두지 않는다 — 매끈한 금속 터렛에 HDR 하이라이트가 맺혀 블룸이 크게 번진다(2026-12-14 사용자 제보).
            // 휠은 테이블 스포트(TableSpot_W*)와 펜던트 조명만 받는다.

            _fx = new CasinoTableFx(_visualRoot.transform, new Vector3(0.45f, 0f, -0.05f), FeltY, new Vector2(0.45f, 0.2f), _sound);
        }

        private T Own<T>(T asset) where T : Object
        {
            if (asset != null)
                _ownedAssets.Add(asset);
            return asset;
        }

        /// <summary>
        /// 장식 메시(SM_Casino_RouletteTable)의 금 재질 슬롯을 이 테이블 전용 무광 금으로 바꾼다.
        /// 휠 자리의 금 링·터렛이 거울처럼 하이라이트를 되쏘아 블룸이 번지는 것을 막는다(테이블 테두리 금 몰딩도 같은 슬롯).
        /// </summary>
        private void DullDecorativeGold()
        {
            if (!TryGetComponent(out MeshRenderer decor))
                return;
            Material[] mats = decor.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null || !m.name.Contains("Gold") || !m.HasProperty("_Smoothness"))
                    continue;
                var dull = new Material(m) { name = m.name + "_RouletteDull" };
                dull.SetFloat("_Smoothness", Mathf.Min(m.GetFloat("_Smoothness"), 0.45f));
                _ownedAssets.Add(dull);
                mats[i] = dull;
                changed = true;
            }
            if (changed)
                decor.sharedMaterials = mats;
        }

        private void BuildFeltOverlay()
        {
            var kit = new CasinoMeshKit();
            float w = FeltMaxX - FeltMinX;
            float d = FeltMaxZ - FeltMinZ;
            Vector2 Uv(float x, float z) => new((FeltMaxX - x) / w, (FeltMaxZ - z) / d);
            Vector3 a = new(FeltMinX, FeltY, FeltMinZ);
            Vector3 b = new(FeltMinX, FeltY, FeltMaxZ);
            Vector3 c = new(FeltMaxX, FeltY, FeltMaxZ);
            Vector3 e = new(FeltMaxX, FeltY, FeltMinZ);
            kit.Quad(0, a, b, c, e, Uv(a.x, a.z), Uv(b.x, b.z), Uv(c.x, c.z), Uv(e.x, e.z));
            Mesh mesh = Own(kit.Build("RouletteLayoutFelt"));

            Texture2D tex = _art.GetRouletteLayoutTexture();
            Material mat = Own(CasinoMeshKit.Lit("RouletteFelt", Color.white, 0.12f, 0f, new Color(0.06f, 0.06f, 0.06f), tex));
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.4f);
            mat.EnableKeyword("_ALPHATEST_ON");
            CasinoMeshKit.Spawn("LayoutFelt", _visualRoot.transform, mesh, mat);
        }

        private void BuildWheel()
        {
            Vector3 center = new(WheelCenterX, 0f, 0f);
            // 금속·광택 값은 로비 기존 재질(M_Casino_Gold 매끈도 0.62)보다 낮게 — 작은 터렛 면의 스페큘러 폭주 방지.
            Material wood = Own(CasinoMeshKit.Lit("WheelWood", new Color(0.30f, 0.12f, 0.05f), 0.50f));
            Material trackWood = Own(CasinoMeshKit.Lit("WheelTrack", new Color(0.13f, 0.06f, 0.03f), 0.55f));
            Material gold = Own(CasinoMeshKit.Lit("WheelGold", new Color(0.96f, 0.78f, 0.38f), 0.55f, 0.85f));
            Texture2D strip = _art.GetRouletteWheelStripTexture();
            Material numbers = Own(CasinoMeshKit.Lit("WheelNumbers", Color.white, 0.55f, 0f, new Color(0.10f, 0.10f, 0.10f), strip));
            Material dark = Own(CasinoMeshKit.Lit("WheelPocketWall", new Color(0.05f, 0.04f, 0.04f), 0.5f));

            // 고정 볼(외곽 에이프런 · 림 · 공 트랙 · 디플렉터 · 경계 링).
            var bowl = new CasinoMeshKit(3);
            bowl.CylinderWall(0, center, RimRadius, 0.862f, RimY, 48);
            bowl.Annulus(0, center, TrackOuterR, RimRadius, RimY, RimY, 48);
            bowl.Annulus(1, center, TrackInnerR, TrackOuterR, TrackInnerY, TrackOuterY, 64);
            bowl.CylinderWall(0, center, TrackOuterR, TrackOuterY, RimY, 48, inward: true);
            bowl.Annulus(2, center, RimRadius - 0.006f, RimRadius, RimY + 0.0008f, RimY + 0.0008f, 48);
            bowl.Annulus(2, center, NumberOuterR, TrackInnerR + 0.001f, TrackInnerY - 0.0005f, TrackInnerY - 0.0005f, 64);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f + Mathf.PI / 8f;
                float rr = 0.372f;
                Vector3 p = center + new Vector3(Mathf.Cos(a) * rr, TrackY(rr) + 0.004f, Mathf.Sin(a) * rr);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f) * Quaternion.Euler(0f, (i & 1) == 0 ? 45f : 0f, 0f);
                bowl.Box(2, p, (i & 1) == 0 ? new Vector3(0.016f, 0.006f, 0.016f) : new Vector3(0.028f, 0.005f, 0.010f), rot);
            }
            CasinoMeshKit.Spawn("WheelBowl", _visualRoot.transform, Own(bowl.Build("RouletteBowl")), wood, trackWood, gold);

            // 회전판(번호 띠 · 포켓 · 칸막이 · 원뿔 · 터렛).
            var rotorGo = new GameObject("WheelRotor");
            rotorGo.transform.SetParent(_visualRoot.transform, false);
            rotorGo.transform.localPosition = center;
            _rotor = rotorGo.transform;

            var rotor = new CasinoMeshKit(4);
            Vector3 o = Vector3.zero;
            float pv = CasinoArtGenerator.RouletteWheelPocketV;
            rotor.Annulus(0, o, NumberInnerR, NumberOuterR, 0.957f, 0.953f, 74, pv, 1f, 1f, 0f);
            rotor.Annulus(0, o, PocketInnerR, NumberInnerR, PocketFloorY, PocketFloorY, 74, 0.02f, pv - 0.02f, 1f, 0f);
            rotor.CylinderWall(3, o, NumberInnerR, PocketFloorY, 0.957f, 74, inward: true);
            rotor.CylinderWall(2, o, PocketInnerR, PocketFloorY, 0.957f, 48);
            for (int k = 0; k < RouletteRules.PocketCount; k++)
            {
                float a = Mathf.PI * 2f * (1f - (float)k / RouletteRules.PocketCount);
                float rm = (PocketInnerR + NumberInnerR) * 0.5f;
                Vector3 p = new(Mathf.Cos(a) * rm, PocketFloorY + 0.0055f, Mathf.Sin(a) * rm);
                Quaternion rot = Quaternion.Euler(0f, 90f - a * Mathf.Rad2Deg, 0f);
                rotor.Box(1, p, new Vector3(0.0035f, 0.011f, NumberInnerR - PocketInnerR), rot);
            }
            rotor.Frustum(2, o, PocketInnerR, 0.957f, 0.062f, 0.984f, 48, capTop: true);
            // 터렛 몸통은 장식 메시의 금색 팔면체(반지름 0.028, y 0.967~1.023)를 완전히 덮는다 — 겹쳐 삐져나온 면이 번쩍이지 않게.
            rotor.Frustum(1, o, 0.035f, 0.984f, 0.031f, 1.028f, 16, capTop: false);
            rotor.Frustum(1, new Vector3(0f, 1.028f, 0f), 0.031f, 0f, 0.012f, 0.016f, 16, capTop: true);
            rotor.Frustum(1, new Vector3(0f, 1.044f, 0f), 0.010f, 0f, 0.004f, 0.012f, 12, capTop: true);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                rotor.Strut(1, new Vector3(0f, 1.006f, 0f), dir * 0.078f + new Vector3(0f, 1.006f, 0f), 0.007f);
                rotor.Box(1, dir * 0.082f + new Vector3(0f, 1.006f, 0f), new Vector3(0.013f, 0.013f, 0.013f));
            }
            CasinoMeshKit.Spawn("RotorMesh", _rotor, Own(rotor.Build("RouletteRotor")), numbers, gold, wood, dark);
        }

        private void BuildBallAndDolly()
        {
            Material ivory = Own(CasinoMeshKit.Lit("RouletteBall", new Color(0.97f, 0.96f, 0.92f), 0.6f, 0f, new Color(0.10f, 0.10f, 0.09f)));
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "RouletteBall";
            if (ball.TryGetComponent(out Collider col))
                DestroyImmediateSafe(col);
            ball.transform.SetParent(_visualRoot.transform, false);
            ball.transform.localScale = Vector3.one * (BallRadius * 2f);
            ball.GetComponent<MeshRenderer>().sharedMaterial = ivory;
            ball.transform.localPosition = new Vector3(WheelCenterX, PocketFloorY + BallRadius, PocketBallR);
            _ball = ball.transform;
            _ball.gameObject.SetActive(false);

            Material gold = Own(CasinoMeshKit.Lit("DollyGold", new Color(0.96f, 0.80f, 0.40f), 0.55f, 0.85f));
            Material crystal = Own(CasinoMeshKit.Lit("DollyCrystal", new Color(0.95f, 0.98f, 1f), 0.6f, 0f, new Color(0.35f, 0.38f, 0.45f)));
            var kit = new CasinoMeshKit(2);
            kit.Frustum(0, Vector3.zero, 0.016f, 0f, 0.013f, 0.010f, 16, capTop: true);
            kit.Frustum(1, new Vector3(0f, 0.010f, 0f), 0.009f, 0f, 0.0065f, 0.034f, 12, capTop: true);
            kit.Frustum(0, new Vector3(0f, 0.044f, 0f), 0.0085f, 0f, 0.0035f, 0.010f, 12, capTop: true);
            GameObject dolly = CasinoMeshKit.Spawn("WinDolly", _visualRoot.transform, Own(kit.Build("RouletteDolly")), gold, crystal);
            _dolly = dolly.transform;
            _dolly.gameObject.SetActive(false);
        }

        private void BuildHistoryStand()
        {
            Material black = Own(CasinoMeshKit.Lit("BoardFrame", new Color(0.04f, 0.04f, 0.05f), 0.55f, 0.3f));
            Material gold = Own(CasinoMeshKit.Lit("BoardTrim", new Color(0.92f, 0.74f, 0.34f), 0.55f, 0.85f));
            var kit = new CasinoMeshKit(2);
            Vector3 boardCenter = HistoryBoardLocal;
            Quaternion boardRot = Quaternion.Euler(0f, 32f, 0f);
            kit.Box(0, boardCenter + boardRot * new Vector3(0f, 0f, -0.018f), new Vector3(0.40f, 0.60f, 0.03f), boardRot);
            kit.Box(1, boardCenter + boardRot * new Vector3(0f, 0.305f, -0.018f), new Vector3(0.41f, 0.012f, 0.034f), boardRot);
            kit.Box(1, boardCenter + boardRot * new Vector3(0f, -0.305f, -0.018f), new Vector3(0.41f, 0.012f, 0.034f), boardRot);
            Vector3 poleTop = boardCenter + boardRot * new Vector3(0f, -0.30f, -0.03f);
            kit.Frustum(0, new Vector3(poleTop.x, 0f, poleTop.z), 0.022f, 0f, 0.016f, poleTop.y, 12, capTop: false);
            kit.Frustum(1, new Vector3(poleTop.x, 0f, poleTop.z), 0.09f, 0f, 0.07f, 0.03f, 16, capTop: true);
            CasinoMeshKit.Spawn("HistoryStand", _visualRoot.transform, Own(kit.Build("RouletteHistoryStand")), black, gold);
        }

        private void BuildChipAssets()
        {
            var kit = new CasinoMeshKit(2);
            kit.Frustum(0, Vector3.zero, ChipRadius, 0f, ChipRadius, ChipHeight * 0.92f, 18, capTop: true);
            kit.Annulus(1, new Vector3(0f, ChipHeight * 0.92f + 0.0002f, 0f), ChipRadius * 0.62f, ChipRadius * 0.74f, 0f, 0f, 18);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                Vector3 p = new(Mathf.Cos(a) * (ChipRadius + 0.0002f), ChipHeight * 0.46f, Mathf.Sin(a) * (ChipRadius + 0.0002f));
                kit.Box(1, p, new Vector3(0.0003f, ChipHeight * 0.80f, 0.0065f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
            }
            _chipMesh = Own(kit.Build("RouletteChip"));

            var mk = new CasinoMeshKit();
            mk.Frustum(0, Vector3.zero, 0.0075f, 0f, 0.0065f, 0.0018f, 12, capTop: true);
            _markerMesh = Own(mk.Build("RouletteSeatMarker"));

            var bar = new CasinoMeshKit();
            bar.Box(0, Vector3.zero, Vector3.one);
            _frameBarMesh = Own(bar.Build("HighlightBar"));

            for (int s = 0; s < MaxSeats; s++)
                _seatMarkerMats[s] = Own(CasinoMeshKit.Lit($"SeatMarker_{s}", SeatColors[s], 0.6f, 0f, SeatColors[s] * 1.4f));
            _highlightMat = Own(CasinoMeshKit.Lit("SpotHover", new Color(1f, 0.85f, 0.4f), 0.5f, 0f, new Color(1.2f, 0.95f, 0.45f)));
            _winHighlightMat = Own(CasinoMeshKit.Lit("SpotWin", Color.white, 0.5f, 0f, Color.white * 1.2f));

            GameObject ghost = CasinoMeshKit.Spawn("GhostChip", _visualRoot.transform, _chipMesh, GetChipMaterials(1));
            _ghostChip = ghost.transform;
            _ghostChipRenderer = ghost.GetComponent<MeshRenderer>();
            ghost.SetActive(false);
        }

        // ───────────────────────── 사운드 ─────────────────────────

        private float SpatialBlendForLocal => IsLocalSeated ? 0.3f : 0.88f;

        private void PlayAtWheel(CasinoSfx sfx, float volume, float pitch)
            => _sound?.PlayAt(sfx, transform.TransformPoint(new Vector3(WheelCenterX, 1.0f, 0f)), volume, pitch, SpatialBlendForLocal);

        private void PlayAtLayout(CasinoSfx sfx, float volume, float pitch)
            => _sound?.PlayAt(sfx, transform.TransformPoint(new Vector3(0.45f, FeltY + 0.1f, -0.05f)), volume, pitch, SpatialBlendForLocal);

        internal void PlayOutcomeSfx(bool anyWin, int bestRatio)
        {
            if (anyWin)
                PlayAtLayout(bestRatio >= 35 ? CasinoSfx.SlotJackpot : bestRatio >= 8 ? CasinoSfx.SlotWinBig : CasinoSfx.SlotWinSmall, 0.82f, 1f);
            else
                PlayAtLayout(CasinoSfx.BustThud, 0.6f, 1.05f);
        }

        internal void PlayNoMoreBets() => PlayAtLayout(CasinoSfx.RouletteCroupierBell, 0.8f, 1f);

        private static void DestroyImmediateSafe(Object obj)
        {
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
