using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>경마 진행 단계.</summary>
    public enum HorseRacePhase : byte
    {
        /// <summary>출전표 공개 · 마권 판매(첫 마권이 팔리면 카운트다운).</summary>
        Open = 0,
        Countdown = 1,
        /// <summary>마감 · 게이트 입장 · 출발 나팔.</summary>
        Post = 2,
        Racing = 3,
        Result = 4,
    }

    /// <summary>마권 1장(고정 배당 — 산 시점의 배당이 확정된다).</summary>
    public sealed class HorseRaceTicket
    {
        public HorseBetType Type;
        public int A;
        public int B;
        public int Amount;
        public int Odds10;
        public int Return;
    }

    /// <summary>경마 기계 앞 스툴 좌석 1개.</summary>
    public sealed class HorseRaceStation
    {
        public const ulong EmptyOccupant = ulong.MaxValue;

        public ulong OccupantClientId = EmptyOccupant;
        public string OccupantName = string.Empty;
        public bool Ready;
        public readonly List<HorseRaceTicket> Tickets = new(16);
        public int LastWagered;
        public int LastReturn;

        public bool IsOccupied => OccupantClientId != EmptyOccupant;

        public int TotalBet
        {
            get
            {
                int t = 0;
                for (int i = 0; i < Tickets.Count; i++)
                    t += Tickets[i].Amount;
                return t;
            }
        }
    }

    /// <summary>
    /// 카지노 홀 북동쪽의 미니어처 경마 기계(6두 · 스툴 4석). 캐비닛·흙 주로·펜스·출발 게이트·결승 기둥·관중석·
    /// 전구 장식·말 6마리(관절 갤럽 애니메이션)를 런타임에 짓고, 서버가 보낸 착순·결승 시각·시드로
    /// 모든 클라이언트가 같은 레이스를 재생한다. 서버 판정은 <see cref="CasinoLobbyManager"/> 가 맡는다.
    /// 트랙 로컬 +z 가 스툴(관람석) 쪽이다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CasinoHorseRaceTrack : MonoBehaviour
    {
        public const int MaxStations = 4;
        public const int HistoryLength = 8;
        public const float CabinetHalfLength = 1.50f;
        public const float CabinetHalfDepth = 0.86f;
        public const float CabinetTopY = 0.846f;
        public const float StationZ = 1.36f;

        public static readonly RaceTrackShape Shape = new(0.70f, 0.38f, 0.68f);

        private static readonly float[] StationX = { 0.975f, 0.325f, -0.325f, -0.975f };

        // 전구 발광은 블룸 임계를 살짝만 넘게(눈부심 방지).
        private static readonly Color BulbOn = new(1.35f, 1.10f, 0.62f);
        private static readonly Color BulbOff = new(0.20f, 0.14f, 0.06f);

        /// <summary>회전 갤럽 다리 위상(앞왼·앞오·뒤왼·뒤오).</summary>
        private static readonly float[] GaitLegOffsets = { 0f, 0.12f, 0.55f, 0.67f };
        private const float TopHalfLength = 1.47f;
        private const float TopHalfDepth = 0.83f;

        [Tooltip("벽면 전광판(경주 현황) 중심 — 트랙 로컬 좌표. 기본값은 북쪽 벽 JACKPOT 화면 위치.")]
        [SerializeField] private Vector3 _toteBoardLocalPosition = new(0.05f, 2.35f, -0.925f);
        [Tooltip("벽면 전광판 크기(m).")]
        [SerializeField] private Vector2 _toteBoardSize = new(1.96f, 1.10f);

        private sealed class HorseVisual
        {
            public int Gate;
            public Transform Root;
            public Transform Body;
            public Transform Neck;
            public Transform Tail;
            public Transform Jockey;
            public readonly Transform[] LegUpper = new Transform[4];
            public readonly Transform[] LegLower = new Transform[4];
            public float LapS;
            public float Speed;
            public float GaitPhase;
            public bool Returning;
            public Vector3 LastPos;
            public float DirtTimer;
            public Material CoatMaterial;
        }

        private enum CameraMode
        {
            Overview,
            Tracking,
            FinishHold,
        }

        private CasinoLobbyManager _manager;
        private CasinoArtGenerator _art;
        private CasinoSoundBank _sound;

        // ── 동기화 상태 ──
        public HorseRacePhase Phase { get; internal set; } = HorseRacePhase.Open;
        public int RaceNumber { get; internal set; } = 1;
        public float PhaseEndsAt { get; internal set; }
        public float RaceStartedAt { get; internal set; }
        public uint RaceSeed { get; internal set; }
        public bool PhotoFinish { get; internal set; }
        public bool HasRaceData { get; internal set; }
        public readonly HorseRunner[] Runners = new HorseRunner[HorseRaceRules.RunnerCount];
        public readonly HorseRaceStation[] Stations = { new(), new(), new(), new() };
        public readonly int[] FinishOrder = new int[HorseRaceRules.RunnerCount];
        public readonly float[] FinishTimeOfGate = new float[HorseRaceRules.RunnerCount];
        public readonly List<int> HistoryWinners = new(HistoryLength);
        public readonly List<int> HistoryOdds10 = new(HistoryLength);

        public float PhaseRemaining => PhaseEndsAt > 0f ? Mathf.Max(0f, PhaseEndsAt - Time.time) : 0f;
        public float RaceElapsed => Phase == HorseRacePhase.Racing || Phase == HorseRacePhase.Result ? Time.time - RaceStartedAt : 0f;
        public bool IsBettingOpen => Phase == HorseRacePhase.Open || Phase == HorseRacePhase.Countdown;
        public Pose ToteBoardPose => new(transform.TransformPoint(_toteBoardLocalPosition), transform.rotation * Quaternion.Euler(0f, 180f, 0f));
        public Vector2 ToteBoardSize => _toteBoardSize;

        // ── 비주얼 ──
        private GameObject _visualRoot;
        private readonly List<Object> _ownedAssets = new();
        private readonly HorseVisual[] _horses = new HorseVisual[HorseRaceRules.RunnerCount];
        private readonly float[][] _curves = new float[HorseRaceRules.RunnerCount][];
        private Transform _gate;
        private readonly Transform[] _gateDoors = new Transform[HorseRaceRules.RunnerCount];
        private readonly List<Transform> _crowd = new();
        private readonly List<float> _crowdPhase = new();
        private Material _bulbMatA;
        private Material _bulbMatB;
        private readonly Transform[] _dirt = new Transform[40];
        private readonly Vector3[] _dirtVel = new Vector3[40];
        private readonly float[] _dirtLife = new float[40];
        private readonly Transform[] _selectRings = new Transform[2];
        private Material _selectMatA;
        private Material _selectMatB;
        private AudioSource _gallopSource;
        private CasinoTableFx _fx;
        private Light _trackLight;

        private int _curvesForRace = -1;
        private int _celebratedRace = -1;
        private int _bugleForRace = -1;
        private int _gateClangForRace = -1;
        private int _winnerBellForRace = -1;
        private int _crowdForRace = -1;
        private float _gateLift;
        private Vector3 _camLook = new(0f, 0.84f, 0f);
        private float _camFov;
        private int _localStationIndex = -1;
        private readonly int[] _liveOrder = new int[HorseRaceRules.RunnerCount];
        private readonly float[] _liveProgress = new float[HorseRaceRules.RunnerCount];

        public event Action StateUpdated;

        private bool IsLocalSeated => _manager != null && _manager.ActiveHorseRace == this;

        public string InteractionPrompt
        {
            get
            {
                string status = Phase switch
                {
                    HorseRacePhase.Countdown => $"출발 {Mathf.CeilToInt(PhaseRemaining)}초 전",
                    HorseRacePhase.Post => "게이트 입장",
                    HorseRacePhase.Racing => "경주 중",
                    HorseRacePhase.Result => "결과 발표",
                    _ => "마권 판매 중",
                };
                return $"E: 경마 베팅석 착석 ({OccupiedStationCount}/{MaxStations} · {RaceNumber}경주 {status})";
            }
        }

        public int OccupiedStationCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < MaxStations; i++)
                {
                    if (Stations[i].IsOccupied)
                        c++;
                }
                return c;
            }
        }

        public int FindStationOf(ulong clientId)
        {
            for (int i = 0; i < MaxStations; i++)
            {
                if (Stations[i].IsOccupied && Stations[i].OccupantClientId == clientId)
                    return i;
            }
            return -1;
        }

        // ───────────────────────── 포즈 · 조준 ─────────────────────────

        public Pose GetStationBodyPose(int stationIndex)
        {
            int i = Mathf.Clamp(stationIndex, 0, MaxStations - 1);
            Vector3 pos = transform.TransformPoint(new Vector3(StationX[i], 0.02f, StationZ));
            Vector3 target = transform.TransformPoint(new Vector3(StationX[i] * 0.5f, 0.02f, 0f));
            Vector3 flat = target - pos;
            flat.y = 0f;
            return new Pose(pos, flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : transform.rotation);
        }

        /// <summary>
        /// 착석 카메라 — 베팅 중엔 트랙 전경, 경주 중엔 선두권을 따라가는 중계 시점(결승 직선 줌인),
        /// 결승 직후엔 결승선 고정.
        /// </summary>
        public Pose GetStationCameraPose(int stationIndex)
        {
            int i = Mathf.Clamp(stationIndex, 0, MaxStations - 1);
            CameraMode mode = CurrentCameraMode();
            Vector3 pos;
            Vector3 look;
            switch (mode)
            {
                case CameraMode.Tracking:
                    look = _camLook;
                    pos = new Vector3(Mathf.Clamp(look.x * 0.55f, -0.75f, 0.75f) + StationX[i] * 0.08f, 1.52f, 1.32f);
                    break;
                case CameraMode.FinishHold:
                    look = new Vector3(-0.04f, CabinetTopY + 0.05f, Shape.InnerRadius + 0.12f);
                    pos = new Vector3(0.30f + StationX[i] * 0.06f, 1.34f, 1.22f);
                    break;
                default:
                    look = new Vector3(StationX[i] * 0.05f, 0.80f, -0.20f);
                    pos = new Vector3(StationX[i] * 0.20f, 1.76f, 1.42f);
                    break;
            }
            Vector3 wp = transform.TransformPoint(pos);
            Vector3 wl = transform.TransformPoint(look);
            return new Pose(wp, Quaternion.LookRotation((wl - wp).normalized, Vector3.up));
        }

        /// <summary>중계 줌(음수 = 줌인) — 결승 직선에서 FOV 를 좁힌다.</summary>
        public float CameraFovOffset => _camFov;

        private CameraMode CurrentCameraMode()
        {
            if (Phase == HorseRacePhase.Racing)
                return CameraMode.Tracking;
            if (Phase == HorseRacePhase.Result && RaceElapsed < MaxFinishTime() + 2.6f)
                return CameraMode.FinishHold;
            return CameraMode.Overview;
        }

        public Vector3 GetHorseWorldPosition(int gate)
        {
            HorseVisual h = gate >= 0 && gate < _horses.Length ? _horses[gate] : null;
            return h != null && h.Root != null ? h.Root.position : transform.position;
        }

        public bool TryRaycastHorse(Ray ray, out int gate)
        {
            gate = -1;
            float best = 0.06f;
            for (int g = 0; g < _horses.Length; g++)
            {
                HorseVisual h = _horses[g];
                if (h == null || h.Root == null)
                    continue;
                Vector3 c = h.Root.position + h.Root.up * 0.07f;
                Vector3 toC = c - ray.origin;
                float along = Vector3.Dot(toC, ray.direction);
                if (along <= 0f)
                    continue;
                float dist = (toC - ray.direction * along).magnitude;
                if (dist < best)
                {
                    best = dist;
                    gate = g;
                }
            }
            return gate >= 0;
        }

        public void SetLocalStationIndex(int index) => _localStationIndex = index;

        /// <summary>HUD 에서 고른 말(1착 후보 a, 쌍승 2착 후보 b)을 발밑 링으로 강조한다. -1 = 없음.</summary>
        public void SetSelectionHighlight(int a, int b)
        {
            PlaceRing(0, a);
            PlaceRing(1, b);
        }

        private void PlaceRing(int slot, int gate)
        {
            Transform ring = _selectRings[slot];
            if (ring == null)
                return;
            bool show = gate >= 0 && gate < _horses.Length && _horses[gate] != null && IsLocalSeated;
            ring.gameObject.SetActive(show);
            if (show && ring.parent != _horses[gate].Root)
            {
                ring.SetParent(_horses[gate].Root, false);
                ring.localPosition = new Vector3(0f, 0.002f, 0f);
            }
        }

        /// <summary>현재 진행도 기준 순위(게이트 배열, 1위부터).</summary>
        public int[] GetLiveOrder()
        {
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                _liveOrder[g] = g;
                _liveProgress[g] = CurrentProgress(g);
            }
            // 6마리 삽입 정렬(할당 없음): 진행도 내림차순, 같으면 결승 시각이 빠른 말 먼저.
            for (int i = 1; i < _liveOrder.Length; i++)
            {
                int key = _liveOrder[i];
                int j = i - 1;
                while (j >= 0 && Ahead(key, _liveOrder[j]))
                {
                    _liveOrder[j + 1] = _liveOrder[j];
                    j--;
                }
                _liveOrder[j + 1] = key;
            }
            return _liveOrder;
        }

        private bool Ahead(int a, int b)
        {
            if (_liveProgress[a] > _liveProgress[b] + 1e-5f)
                return true;
            if (_liveProgress[a] < _liveProgress[b] - 1e-5f)
                return false;
            return FinishTimeOfGate[a] < FinishTimeOfGate[b];
        }

        public float CurrentProgress(int gate)
        {
            if (!HasRaceData || _curves[gate] == null)
                return 0f;
            if (Phase != HorseRacePhase.Racing && Phase != HorseRacePhase.Result)
                return 0f;
            return HorseRaceRules.EvaluateProgress(_curves[gate], FinishTimeOfGate[gate], RaceElapsed);
        }

        public float MaxFinishTime()
        {
            float m = 0f;
            for (int g = 0; g < FinishTimeOfGate.Length; g++)
                m = Mathf.Max(m, FinishTimeOfGate[g]);
            return m;
        }

        // ───────────────────────── 매니저 연결 ─────────────────────────

        internal void AttachManager(CasinoLobbyManager manager, CasinoArtGenerator art, CasinoSoundBank sound)
        {
            _manager = manager;
            _art = art;
            _sound = sound;
            BuildVisuals();
        }

        public void RequestInteract()
        {
            if (_manager != null)
                _manager.RequestOpenHorseRace(this);
        }

        internal void NotifyStateChanged(bool chipSound)
        {
            if (chipSound)
                PlayAt(CasinoSfx.ChipClack, new Vector3(0f, CabinetTopY + 0.1f, 1.0f), 0.6f, 1.02f);

            if (HasRaceData && _curvesForRace != RaceNumber)
                RebuildCurves();

            if (Phase == HorseRacePhase.Post && _bugleForRace != RaceNumber)
            {
                _bugleForRace = RaceNumber;
                PlayAt(CasinoSfx.RaceBugle, new Vector3(0f, 1.4f, 0f), 0.9f, 1f);
                SnapHorsesToGate();
            }
            StateUpdated?.Invoke();
        }

        internal bool TryConsumeRaceCelebration()
        {
            if (_celebratedRace == RaceNumber)
                return false;
            _celebratedRace = RaceNumber;
            return true;
        }

        internal void TriggerTrackCelebration(bool anyWin, bool bigWin)
        {
            if (_fx == null)
                return;
            if (!anyWin)
                _fx.LossFlash();
            else if (bigWin)
                _fx.Burst(28, 22, 3.2f, Color.white, Color.white, rainbow: true);
            else
                _fx.Burst(18, 12, 2.0f, new Color(0.28f, 1f, 0.68f), new Color(1f, 0.86f, 0.22f));
        }

        private void RebuildCurves()
        {
            _curvesForRace = RaceNumber;
            for (int place = 0; place < HorseRaceRules.RunnerCount; place++)
            {
                int gate = FinishOrder[place];
                if (gate < 0 || gate >= HorseRaceRules.RunnerCount)
                    continue;
                _curves[gate] ??= new float[HorseRaceRules.CurveSamples];
                HorseRaceRules.BuildProgressCurve(RaceSeed, gate, place, FinishTimeOfGate[gate], _curves[gate]);
            }
        }

        // ───────────────────────── 매 프레임 ─────────────────────────

        private void Update()
        {
            if (_visualRoot == null)
                return;
            float dt = Time.deltaTime;
            float now = Time.time;

            TickGate(dt);
            TickHorses(dt);
            TickRaceAudio();
            TickCamera(dt);
            TickCrowdAndBulbs(now);
            TickDirt(dt);
            TickLocalTension();
            for (int i = 0; i < _selectRings.Length; i++)
            {
                if (_selectRings[i] != null && _selectRings[i].gameObject.activeSelf)
                    _selectRings[i].localRotation = Quaternion.Euler(0f, now * 90f, 0f);
            }
            if (_selectMatA != null)
                _selectMatA.SetColor("_EmissionColor", new Color(1.0f, 0.8f, 0.3f) * (0.8f + 0.2f * Mathf.Sin(now * 6f)));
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

        private void TickGate(float dt)
        {
            if (_gate == null)
                return;
            bool open = Phase == HorseRacePhase.Racing || Phase == HorseRacePhase.Result;
            float raceT = RaceElapsed;
            float doorTarget = open ? 1f : 0f;
            float liftTarget = open && raceT > 1.1f ? 1f : 0f;
            _gateLift = Mathf.MoveTowards(_gateLift, liftTarget, dt * (liftTarget > _gateLift ? 0.9f : 0.6f));
            _gate.localPosition = new Vector3(0.02f, CabinetTopY + Mathf.SmoothStep(0f, 1f, _gateLift) * 0.34f, -Shape.InnerRadius);
            _gate.gameObject.SetActive(_gateLift < 0.999f || !open);
            for (int i = 0; i < _gateDoors.Length; i++)
            {
                if (_gateDoors[i] == null)
                    continue;
                float cur = _gateDoors[i].localEulerAngles.y;
                float target = doorTarget * -100f;
                float next = Mathf.MoveTowardsAngle(cur, target, dt * 600f);
                _gateDoors[i].localRotation = Quaternion.Euler(0f, next, 0f);
            }

            if (open && _gateClangForRace != RaceNumber && raceT >= 0f)
            {
                _gateClangForRace = RaceNumber;
                PlayAt(CasinoSfx.RaceGateClang, new Vector3(0f, CabinetTopY + 0.1f, -Shape.InnerRadius), 0.9f, 1f);
            }
        }

        private void TickHorses(float dt)
        {
            bool racing = (Phase == HorseRacePhase.Racing || Phase == HorseRacePhase.Result) && HasRaceData && _curvesForRace == RaceNumber;
            float raceT = RaceElapsed;
            for (int g = 0; g < _horses.Length; g++)
            {
                HorseVisual h = _horses[g];
                if (h == null)
                    continue;
                float laneR = Shape.LaneRadius(g);
                float lapLen = Shape.LapLength(laneR);

                if (racing && _curves[g] != null && raceT < FinishTimeOfGate[g] + 3.2f)
                {
                    float p = HorseRaceRules.EvaluateProgress(_curves[g], FinishTimeOfGate[g], raceT);
                    h.LapS = Shape.LapFractionOfProgress(p, laneR);
                    h.Returning = false;
                }
                else if (racing || Phase == HorseRacePhase.Open || Phase == HorseRacePhase.Countdown)
                {
                    // 결승 후 천천히 게이트로 되돌아간다.
                    float gateS = Shape.StartFraction(laneR);
                    float remaining = Mathf.Repeat(gateS - h.LapS, 1f) * lapLen;
                    if (remaining > 0.004f && remaining < lapLen - 0.01f)
                    {
                        h.Returning = true;
                        float speed = Mathf.Lerp(0.12f, 0.46f, Mathf.Clamp01(remaining / 0.8f));
                        float step = Mathf.Min(remaining, speed * dt);
                        h.LapS += step / lapLen;
                    }
                    else
                    {
                        h.LapS = gateS;
                        h.Returning = false;
                    }
                }
                else
                {
                    h.LapS = Shape.StartFraction(laneR);
                }

                Vector3 pos = Shape.PathPoint(h.LapS, laneR, out Vector3 fwd);
                pos.y = CabinetTopY;
                Vector3 prev = h.LastPos;
                float inst = dt > 1e-4f ? Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(prev.x, 0f, prev.z)) / dt : 0f;
                if (inst > 3f)
                    inst = 0f; // 순간이동(게이트 스냅) 무시
                h.Speed = Mathf.Lerp(h.Speed, inst, 1f - Mathf.Exp(-dt * 10f));
                h.LastPos = pos;

                // 커브에서 안쪽으로 살짝 기울인다.
                bool inTurn = Mathf.Abs(pos.x) > Shape.StraightHalf + 0.01f;
                float lean = inTurn ? -6f * Mathf.Clamp01(h.Speed / 0.5f) : 0f;
                h.Root.localPosition = pos;
                h.Root.localRotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, lean);
                AnimateGait(h, dt);

                if (racing && h.Speed > 0.25f)
                {
                    h.DirtTimer -= dt;
                    if (h.DirtTimer <= 0f)
                    {
                        h.DirtTimer = 0.07f + (g * 0.013f);
                        SpawnDirt(pos - fwd * 0.05f, -fwd * h.Speed * 0.6f);
                    }
                }
            }
        }

        private void AnimateGait(HorseVisual h, float dt)
        {
            float speed = h.Speed;
            float gallop = Mathf.Clamp01(speed / 0.28f);
            float freq = Mathf.Lerp(1.4f, 1.2f + speed * 4.8f, gallop);
            h.GaitPhase += freq * dt;
            float ph = h.GaitPhase * Mathf.PI * 2f;
            float amp = Mathf.Lerp(speed > 0.03f ? 16f : 0f, 34f, gallop);

            for (int l = 0; l < 4; l++)
            {
                float a = ph - GaitLegOffsets[l] * Mathf.PI * 2f;
                float swing = Mathf.Sin(a) * amp;
                float bend = Mathf.Max(0f, Mathf.Sin(a + Mathf.PI * 0.5f)) * Mathf.Lerp(speed > 0.03f ? 22f : 0f, 62f, gallop);
                bool hind = l >= 2;
                if (h.LegUpper[l] != null)
                    h.LegUpper[l].localRotation = Quaternion.Euler(swing, 0f, 0f);
                if (h.LegLower[l] != null)
                    h.LegLower[l].localRotation = Quaternion.Euler(hind ? -bend : bend, 0f, 0f);
            }

            float bob = Mathf.Sin(ph * 2f) * 0.0042f * gallop + Mathf.Sin(Time.time * 1.7f + h.Gate) * 0.0006f;
            float pitch = Mathf.Sin(ph + 1f) * 3.2f * gallop;
            h.Body.localPosition = new Vector3(0f, bob, 0f);
            h.Body.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            h.Neck.localRotation = Quaternion.Euler(-50f + Mathf.Sin(ph + 0.6f) * 7f * gallop + Mathf.Sin(Time.time * 1.3f + h.Gate * 2f) * 2.5f * (1f - gallop), 0f, 0f);
            h.Tail.localRotation = Quaternion.Euler(-40f + Mathf.Sin(ph) * 9f * gallop + 25f * gallop,
                Mathf.Sin(Time.time * (gallop > 0.1f ? 9f : 2.2f) + h.Gate) * (gallop > 0.1f ? 8f : 14f), 0f);
            if (h.Jockey != null)
                h.Jockey.localPosition = new Vector3(0f, -bob * 0.6f, 0f);
        }

        private void TickRaceAudio()
        {
            if (_gallopSource == null || _sound == null)
                return;
            float activity = 0f;
            for (int g = 0; g < _horses.Length; g++)
            {
                if (_horses[g] != null)
                    activity = Mathf.Max(activity, Mathf.Clamp01(_horses[g].Speed / 0.45f));
            }
            float targetVol = activity * 0.55f * _sound.SfxVolumeScale;
            _gallopSource.volume = Mathf.MoveTowards(_gallopSource.volume, targetVol, Time.deltaTime * 1.5f);
            _gallopSource.pitch = Mathf.Lerp(0.85f, 1.12f, activity);
            if (_gallopSource.volume > 0.01f && !_gallopSource.isPlaying)
                _gallopSource.Play();
            else if (_gallopSource.volume <= 0.01f && _gallopSource.isPlaying)
                _gallopSource.Stop();

            if (Phase == HorseRacePhase.Racing && HasRaceData)
            {
                float t = RaceElapsed;
                float first = FinishTimeOfGate[FinishOrder[0]];
                if (_crowdForRace != RaceNumber && t > first - 3.4f)
                {
                    _crowdForRace = RaceNumber;
                    PlayAt(CasinoSfx.RaceCrowdRoar, new Vector3(0f, 1.2f, -0.6f), 0.8f, 1f);
                }
                if (_winnerBellForRace != RaceNumber && t >= first)
                {
                    _winnerBellForRace = RaceNumber;
                    PlayAt(CasinoSfx.RaceFinishBell, new Vector3(0f, 1.1f, Shape.InnerRadius), 0.85f, 1f);
                    if (IsLocalSeated && _manager.Juice != null)
                        _manager.Juice.TriggerImpact(0.45f, -4.5f, 0f, 1.6f, 0.3f, Color.white, 0.18f);
                }
            }
        }

        private void TickCamera(float dt)
        {
            CameraMode mode = CurrentCameraMode();
            float targetFov = 0f;
            if (mode == CameraMode.Tracking && HasRaceData)
            {
                int[] order = GetLiveOrder();
                Vector3 sum = Vector3.zero;
                int n = Mathf.Min(3, order.Length);
                for (int i = 0; i < n; i++)
                    sum += _horses[order[i]] != null ? _horses[order[i]].Root.localPosition : Vector3.zero;
                Vector3 target = sum / Mathf.Max(1, n);
                target.y = CabinetTopY + 0.05f;
                _camLook = Vector3.Lerp(_camLook, target, 1f - Mathf.Exp(-dt * 3.2f));
                float leaderP = CurrentProgress(order[0]);
                // 무리가 관람석에서 멀수록(백스트레치) 더 당겨 보고, 마지막 직선에서도 줌인한다.
                float farZoom = Mathf.Lerp(0f, -13f, Mathf.InverseLerp(0.25f, -0.6f, _camLook.z));
                float finalZoom = leaderP > 0.78f ? -9f : leaderP > 0.6f ? -4f : 0f;
                targetFov = Mathf.Min(farZoom, finalZoom);
            }
            else
            {
                _camLook = Vector3.Lerp(_camLook, new Vector3(0f, 0.84f, 0f), 1f - Mathf.Exp(-dt * 2f));
                if (mode == CameraMode.FinishHold)
                    targetFov = -6f;
            }
            _camFov = Mathf.Lerp(_camFov, targetFov, 1f - Mathf.Exp(-dt * 2.5f));
        }

        private void TickCrowdAndBulbs(float now)
        {
            bool hype = Phase == HorseRacePhase.Racing && HasRaceData && RaceElapsed > FinishTimeOfGate[FinishOrder[0]] - 3.5f;
            bool cheer = hype || (Phase == HorseRacePhase.Result && RaceElapsed < MaxFinishTime() + 4f);
            for (int i = 0; i < _crowd.Count; i++)
            {
                Transform c = _crowd[i];
                float jump = cheer ? Mathf.Max(0f, Mathf.Sin(now * (9f + (i % 5)) + _crowdPhase[i])) * 0.012f : Mathf.Max(0f, Mathf.Sin(now * 1.3f + _crowdPhase[i])) * 0.0015f;
                Vector3 p = c.localPosition;
                p.y = _crowdBaseY[i] + jump;
                c.localPosition = p;
            }

            if (_bulbMatA != null && _bulbMatB != null)
            {
                float speed = Phase == HorseRacePhase.Racing ? 9f : Phase == HorseRacePhase.Countdown ? 4f : 1.6f;
                bool phaseA = Mathf.Repeat(now * speed, 2f) < 1f;
                Color on = Phase == HorseRacePhase.Result ? Color.HSVToRGB(now * 0.8f % 1f, 0.55f, 1f) * 1.3f : BulbOn;
                Color off = BulbOff;
                _bulbMatA.SetColor("_EmissionColor", phaseA ? on : off);
                _bulbMatB.SetColor("_EmissionColor", phaseA ? off : on);
            }
            if (_trackLight != null)
                _trackLight.intensity = Phase == HorseRacePhase.Racing ? 2.6f : 2.0f;
        }

        private readonly List<float> _crowdBaseY = new();

        private void TickLocalTension()
        {
            if (!IsLocalSeated || _manager.Juice == null || Phase != HorseRacePhase.Racing || !HasRaceData)
                return;
            int st = FindStationOf(_manager.LocalClientId);
            if (st < 0 || Stations[st].Tickets.Count == 0)
                return;
            int[] order = GetLiveOrder();
            float leaderP = CurrentProgress(order[0]);
            if (leaderP < 0.55f)
                return;
            bool contention = false;
            List<HorseRaceTicket> tickets = Stations[st].Tickets;
            for (int t = 0; t < tickets.Count; t++)
            {
                int a = tickets[t].A;
                if (order[0] == a || order[1] == a || order[2] == a)
                    contention = true;
            }
            if (contention)
            {
                float level = Mathf.Lerp(0.35f, 0.98f, Mathf.InverseLerp(0.55f, 1f, leaderP));
                _manager.Juice.SetTension(level, leaderP > 0.82f ? "마지막 직선!! 결승까지 전력 질주!!" : "내 말이 선두권!!");
                _fx?.SetTension(level * 0.7f);
            }
        }

        private void SnapHorsesToGate()
        {
            for (int g = 0; g < _horses.Length; g++)
            {
                if (_horses[g] == null)
                    continue;
                _horses[g].LapS = Shape.StartFraction(Shape.LaneRadius(g));
                _horses[g].Returning = false;
            }
        }

        private void SpawnDirt(Vector3 localPos, Vector3 vel)
        {
            for (int i = 0; i < _dirt.Length; i++)
            {
                if (_dirtLife[i] > 0f || _dirt[i] == null)
                    continue;
                _dirt[i].gameObject.SetActive(true);
                _dirt[i].localPosition = localPos + new Vector3(UnityEngine.Random.Range(-0.01f, 0.01f), 0.005f, UnityEngine.Random.Range(-0.01f, 0.01f));
                _dirtVel[i] = vel + new Vector3(UnityEngine.Random.Range(-0.08f, 0.08f), UnityEngine.Random.Range(0.25f, 0.5f), UnityEngine.Random.Range(-0.08f, 0.08f));
                _dirtLife[i] = UnityEngine.Random.Range(0.3f, 0.55f);
                return;
            }
        }

        private void TickDirt(float dt)
        {
            for (int i = 0; i < _dirt.Length; i++)
            {
                if (_dirtLife[i] <= 0f || _dirt[i] == null)
                    continue;
                _dirtLife[i] -= dt;
                if (_dirtLife[i] <= 0f)
                {
                    _dirt[i].gameObject.SetActive(false);
                    continue;
                }
                _dirtVel[i].y -= 3.2f * dt;
                Vector3 p = _dirt[i].localPosition + _dirtVel[i] * dt;
                if (p.y < CabinetTopY + 0.002f)
                {
                    p.y = CabinetTopY + 0.002f;
                    _dirtVel[i] = Vector3.zero;
                }
                _dirt[i].localPosition = p;
            }
        }

        // ───────────────────────── 3D 구성 ─────────────────────────

        private T Own<T>(T asset) where T : Object
        {
            if (asset != null)
                _ownedAssets.Add(asset);
            return asset;
        }

        private void BuildVisuals()
        {
            if (_visualRoot != null || _art == null || Shader.Find("Universal Render Pipeline/Lit") == null)
                return;

            _visualRoot = new GameObject("HorseRaceLiveVisuals");
            _visualRoot.transform.SetParent(transform, false);

            for (int i = 0; i < Runners.Length; i++)
            {
                Runners[i].NameIndex = (byte)i;
                Runners[i].CoatIndex = (byte)i;
                Runners[i].WinProbability = 1f / HorseRaceRules.RunnerCount;
                Runners[i].WinOdds10 = 57;
                Runners[i].PlaceOdds10 = 28;
            }

            BuildCabinet();
            BuildRailsAndProps();
            BuildGrandstand();
            BuildGate();
            BuildHorses();
            BuildDirtAndRings();

            var lightGo = new GameObject("TrackSpot");
            lightGo.transform.SetParent(_visualRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.75f, 0.15f);
            lightGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _trackLight = lightGo.AddComponent<Light>();
            _trackLight.type = LightType.Spot;
            _trackLight.spotAngle = 82f;
            _trackLight.innerSpotAngle = 50f;
            _trackLight.range = 4.2f;
            _trackLight.intensity = 2.0f;
            _trackLight.color = new Color(1f, 0.93f, 0.80f);
            // 그림자는 끈다 — 추가 광원 그림자 맵이 5장이 되면 URP 가 기존 테이블 스포트 그림자 해상도를 절반으로 깎는다.
            _trackLight.shadows = LightShadows.None;

            var audioGo = new GameObject("GallopAudio");
            audioGo.transform.SetParent(_visualRoot.transform, false);
            audioGo.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            _gallopSource = audioGo.AddComponent<AudioSource>();
            _gallopSource.clip = _sound != null ? _sound.GetClip(CasinoSfx.RaceGallopLoop) : null;
            _gallopSource.loop = true;
            _gallopSource.playOnAwake = false;
            _gallopSource.spatialBlend = 0.75f;
            _gallopSource.rolloffMode = AudioRolloffMode.Logarithmic;
            _gallopSource.minDistance = 2.5f;
            _gallopSource.maxDistance = 22f;
            _gallopSource.dopplerLevel = 0f;
            _gallopSource.volume = 0f;

            _fx = new CasinoTableFx(_visualRoot.transform, new Vector3(0f, 0f, Shape.InnerRadius + 0.15f), CabinetTopY, new Vector2(0.55f, 0.12f), _sound);
        }

        private void BuildCabinet()
        {
            Material wood = Own(CasinoMeshKit.Lit("RaceCabinetWood", new Color(0.20f, 0.08f, 0.04f), 0.55f));
            Material panel = Own(CasinoMeshKit.Lit("RaceCabinetPanel", new Color(0.42f, 0.05f, 0.07f), 0.62f, 0.05f));
            Material gold = Own(CasinoMeshKit.Lit("RaceCabinetGold", new Color(0.95f, 0.78f, 0.38f), 0.55f, 0.85f));
            Material black = Own(CasinoMeshKit.Lit("RaceCabinetBlack", new Color(0.04f, 0.04f, 0.05f), 0.45f));

            var kit = new CasinoMeshKit(4);
            float hl = CabinetHalfLength;
            float hd = CabinetHalfDepth;
            kit.Box(3, new Vector3(0f, 0.04f, 0f), new Vector3(hl * 2f - 0.06f, 0.08f, hd * 2f - 0.06f));
            kit.Box(0, new Vector3(0f, 0.46f, 0f), new Vector3(hl * 2f, 0.76f, hd * 2f));
            // 앞·뒤·옆 붉은 래커 패널 + 금 몰딩.
            kit.Box(1, new Vector3(0f, 0.46f, hd + 0.004f), new Vector3(hl * 2f - 0.16f, 0.56f, 0.01f));
            kit.Box(1, new Vector3(0f, 0.46f, -hd - 0.004f), new Vector3(hl * 2f - 0.16f, 0.56f, 0.01f));
            kit.Box(1, new Vector3(hl + 0.004f, 0.46f, 0f), new Vector3(0.01f, 0.56f, hd * 2f - 0.16f));
            kit.Box(1, new Vector3(-hl - 0.004f, 0.46f, 0f), new Vector3(0.01f, 0.56f, hd * 2f - 0.16f));
            kit.Box(2, new Vector3(0f, 0.825f, 0f), new Vector3(hl * 2f + 0.03f, 0.022f, hd * 2f + 0.03f));
            kit.Box(2, new Vector3(0f, 0.105f, 0f), new Vector3(hl * 2f + 0.012f, 0.018f, hd * 2f + 0.012f));
            // 상판 테두리(트랙 둘레 나무 림).
            float rimY = CabinetTopY + 0.008f;
            kit.Box(0, new Vector3(0f, rimY, hd - 0.0175f), new Vector3(hl * 2f, 0.028f, 0.035f));
            kit.Box(0, new Vector3(0f, rimY, -hd + 0.0175f), new Vector3(hl * 2f, 0.028f, 0.035f));
            kit.Box(0, new Vector3(hl - 0.0175f, rimY, 0f), new Vector3(0.035f, 0.028f, hd * 2f - 0.07f));
            kit.Box(0, new Vector3(-hl + 0.0175f, rimY, 0f), new Vector3(0.035f, 0.028f, hd * 2f - 0.07f));
            kit.Box(2, new Vector3(0f, rimY + 0.0145f, hd - 0.0175f), new Vector3(hl * 2f, 0.003f, 0.012f));
            CasinoMeshKit.Spawn("Cabinet", _visualRoot.transform, Own(kit.Build("RaceCabinet")), wood, panel, gold, black);

            // 상판 트랙 텍스처.
            var top = new CasinoMeshKit();
            float x0 = -TopHalfLength, x1 = TopHalfLength, z0 = -TopHalfDepth, z1 = TopHalfDepth;
            Vector2 Uv(float x, float z) => new((TopHalfLength - x) / (TopHalfLength * 2f), (TopHalfDepth - z) / (TopHalfDepth * 2f));
            top.Quad(0, new Vector3(x0, CabinetTopY, z0), new Vector3(x0, CabinetTopY, z1), new Vector3(x1, CabinetTopY, z1), new Vector3(x1, CabinetTopY, z0),
                Uv(x0, z0), Uv(x0, z1), Uv(x1, z1), Uv(x1, z0));
            Texture2D topTex = _art.GetRaceTrackTopTexture(Shape, TopHalfLength, TopHalfDepth);
            Material topMat = Own(CasinoMeshKit.Lit("RaceTrackTop", Color.white, 0.18f, 0f, null, topTex));
            CasinoMeshKit.Spawn("TrackTop", _visualRoot.transform, Own(top.Build("RaceTrackTop")), topMat);

            // 앞면 전구 장식(교대로 깜빡이는 두 무리).
            _bulbMatA = Own(CasinoMeshKit.Lit("BulbA", new Color(1f, 0.92f, 0.7f), 0.5f, 0f, BulbOn));
            _bulbMatB = Own(CasinoMeshKit.Lit("BulbB", new Color(1f, 0.92f, 0.7f), 0.5f, 0f, BulbOff));
            var bulbsA = new CasinoMeshKit();
            var bulbsB = new CasinoMeshKit();
            int bulbCount = 26;
            for (int i = 0; i < bulbCount; i++)
            {
                float x = Mathf.Lerp(-hl + 0.1f, hl - 0.1f, (float)i / (bulbCount - 1));
                CasinoMeshKit target = (i & 1) == 0 ? bulbsA : bulbsB;
                target.Frustum(0, new Vector3(x, 0.775f, hd + 0.012f), 0.010f, -0.008f, 0.010f, 0.008f, 8, capTop: true);
                target.Frustum(0, new Vector3(x, 0.775f, -hd - 0.012f), 0.010f, -0.008f, 0.010f, 0.008f, 8, capTop: true);
            }
            CasinoMeshKit.Spawn("BulbsA", _visualRoot.transform, Own(bulbsA.Build("RaceBulbsA")), _bulbMatA);
            CasinoMeshKit.Spawn("BulbsB", _visualRoot.transform, Own(bulbsB.Build("RaceBulbsB")), _bulbMatB);
        }

        private void BuildRailsAndProps()
        {
            Material white = Own(CasinoMeshKit.Lit("RaceRailWhite", new Color(0.95f, 0.95f, 0.92f), 0.55f));
            Material red = Own(CasinoMeshKit.Lit("RaceRailRed", new Color(0.85f, 0.10f, 0.10f), 0.5f));
            var kit = new CasinoMeshKit(2);
            float y0 = CabinetTopY;
            float railH = 0.034f;
            float[] radii = { Shape.InnerRadius - 0.006f, Shape.OuterRadius + 0.006f };
            for (int r = 0; r < radii.Length; r++)
            {
                float rad = radii[r];
                float lap = Shape.LapLength(rad);
                int segs = Mathf.CeilToInt(lap / 0.045f);
                Vector3 prev = Shape.PathPoint(0f, rad, out _);
                for (int i = 1; i <= segs; i++)
                {
                    Vector3 p = Shape.PathPoint((float)i / segs, rad, out _);
                    kit.Strut(0, prev + Vector3.up * (y0 + railH), p + Vector3.up * (y0 + railH), 0.0045f);
                    if (i % 2 == 0)
                        kit.Box(0, p + Vector3.up * (y0 + railH * 0.5f), new Vector3(0.0035f, railH, 0.0035f));
                    prev = p;
                }
            }

            // 결승 기둥(안쪽 펜스) + 사진 판독 기둥(바깥 펜스).
            float fz0 = Shape.InnerRadius - 0.03f;
            kit.Frustum(0, new Vector3(0f, y0, fz0), 0.006f, 0f, 0.005f, 0.17f, 10, capTop: false);
            kit.Frustum(1, new Vector3(0f, y0 + 0.17f, fz0), 0.026f, 0f, 0.026f, 0.008f, 16, capTop: true);
            kit.Frustum(1, new Vector3(0f, y0 + 0.17f, fz0), 0.026f, -0.004f, 0.026f, 0f, 16, capTop: false);
            float fz1 = Shape.OuterRadius + 0.03f;
            kit.Frustum(0, new Vector3(0f, y0, fz1), 0.006f, 0f, 0.005f, 0.14f, 10, capTop: true);
            kit.Box(1, new Vector3(0f, y0 + 0.15f, fz1), new Vector3(0.03f, 0.03f, 0.006f));

            // 거리 표지(백스트레치 · 홈스트레치 양끝).
            float[] poleX = { -Shape.StraightHalf, Shape.StraightHalf };
            foreach (float px in poleX)
            {
                kit.Frustum(1, new Vector3(px, y0, Shape.InnerRadius - 0.02f), 0.004f, 0f, 0.004f, 0.07f, 8, capTop: true);
                kit.Frustum(1, new Vector3(px, y0, -Shape.InnerRadius + 0.02f), 0.004f, 0f, 0.004f, 0.07f, 8, capTop: true);
            }
            CasinoMeshKit.Spawn("RailsAndPoles", _visualRoot.transform, Own(kit.Build("RaceRails")), white, red);
        }

        private void BuildGrandstand()
        {
            Material stand = Own(CasinoMeshKit.Lit("StandConcrete", new Color(0.62f, 0.58f, 0.52f), 0.35f));
            Material roof = Own(CasinoMeshKit.Lit("StandRoof", new Color(0.12f, 0.30f, 0.18f), 0.5f));
            Material gold = Own(CasinoMeshKit.Lit("StandTrim", new Color(0.92f, 0.76f, 0.36f), 0.55f, 0.85f));
            var kit = new CasinoMeshKit(3);
            float zBack = -TopHalfDepth + 0.02f;
            float zFront = -Shape.OuterRadius - 0.035f;
            float depth = zFront - zBack;
            float y0 = CabinetTopY;
            for (int tier = 0; tier < 3; tier++)
            {
                float h = 0.022f * (tier + 1);
                kit.Box(0, new Vector3(0f, y0 + h * 0.5f, zBack + depth * (1f - tier * 0.33f) * 0.5f), new Vector3(1.7f - tier * 0.06f, h, depth * (1f - tier * 0.33f)));
            }
            kit.Box(1, new Vector3(0f, y0 + 0.125f, zBack + depth * 0.35f), new Vector3(1.78f, 0.008f, depth * 0.95f), Quaternion.Euler(-8f, 0f, 0f));
            for (int i = 0; i < 7; i++)
            {
                float x = Mathf.Lerp(-0.85f, 0.85f, i / 6f);
                kit.Box(2, new Vector3(x, y0 + 0.062f, zBack + 0.006f), new Vector3(0.006f, 0.124f, 0.006f));
            }
            CasinoMeshKit.Spawn("Grandstand", _visualRoot.transform, Own(kit.Build("RaceGrandstand")), stand, roof, gold);

            // 관중(작은 각기둥들 — 결승 직선에서 뛰며 환호).
            var personKit = new CasinoMeshKit(2);
            personKit.Box(0, new Vector3(0f, 0.009f, 0f), new Vector3(0.010f, 0.018f, 0.008f));
            personKit.Box(1, new Vector3(0f, 0.022f, 0f), new Vector3(0.008f, 0.008f, 0.008f));
            Mesh personMesh = Own(personKit.Build("RaceCrowdPerson"));
            Material skin = Own(CasinoMeshKit.Lit("CrowdSkin", new Color(0.88f, 0.70f, 0.55f), 0.4f));
            Color[] shirts =
            {
                new(0.85f, 0.15f, 0.18f), new(0.15f, 0.35f, 0.85f), new(0.95f, 0.85f, 0.25f),
                new(0.2f, 0.65f, 0.35f), new(0.92f, 0.92f, 0.92f), new(0.55f, 0.25f, 0.75f),
            };
            var shirtMats = new Material[shirts.Length];
            for (int i = 0; i < shirts.Length; i++)
                shirtMats[i] = Own(CasinoMeshKit.Lit($"CrowdShirt_{i}", shirts[i], 0.35f));
            var rng = new HorseRaceRules.DeterministicRng(4242);
            for (int i = 0; i < 54; i++)
            {
                int tier = i % 3;
                float x = Mathf.Lerp(-0.8f, 0.8f, rng.Next01());
                float h = 0.022f * (tier + 1);
                float z = zBack + depth * (1f - tier * 0.33f) * 0.5f + rng.Range(-0.01f, 0.01f);
                GameObject p = CasinoMeshKit.Spawn($"Fan_{i}", _visualRoot.transform, personMesh, shirtMats[(int)(rng.Next01() * shirtMats.Length) % shirtMats.Length], skin);
                p.transform.localPosition = new Vector3(x, y0 + h, z);
                p.transform.localRotation = Quaternion.Euler(0f, 180f + rng.Range(-20f, 20f), 0f);
                _crowd.Add(p.transform);
                _crowdBaseY.Add(y0 + h);
                _crowdPhase.Add(rng.Range(0f, 6.28f));
            }
        }

        private void BuildGate()
        {
            Material green = Own(CasinoMeshKit.Lit("GateGreen", new Color(0.10f, 0.42f, 0.22f), 0.55f, 0.1f));
            Material white = Own(CasinoMeshKit.Lit("GateWhite", new Color(0.94f, 0.94f, 0.90f), 0.55f));
            var gateGo = new GameObject("StartingGate");
            gateGo.transform.SetParent(_visualRoot.transform, false);
            _gate = gateGo.transform;
            _gate.localPosition = new Vector3(0.02f, CabinetTopY, -Shape.InnerRadius);

            // 게이트 로컬: x = 진행 방향(백스트레치에서 +x), z = 바깥쪽(-z 방향으로 레인이 늘어난다).
            var kit = new CasinoMeshKit(2);
            float width = Shape.OuterRadius - Shape.InnerRadius;
            float len = 0.15f;
            float h = 0.085f;
            for (int i = 0; i <= HorseRaceRules.RunnerCount; i++)
            {
                float z = -Mathf.Lerp(0.004f, width - 0.004f, (float)i / HorseRaceRules.RunnerCount);
                kit.Box(0, new Vector3(0f, h * 0.5f, z), new Vector3(len, h, 0.005f));
            }
            kit.Box(0, new Vector3(0f, h + 0.008f, -width * 0.5f), new Vector3(len + 0.01f, 0.016f, width + 0.02f));
            kit.Box(1, new Vector3(len * 0.5f, h + 0.008f, -width * 0.5f), new Vector3(0.006f, 0.018f, width + 0.022f));
            kit.Box(0, new Vector3(-len * 0.5f, h * 0.5f, 0.012f), new Vector3(0.02f, h + 0.02f, 0.012f));
            kit.Box(0, new Vector3(-len * 0.5f, h * 0.5f, -width - 0.012f), new Vector3(0.02f, h + 0.02f, 0.012f));
            CasinoMeshKit.Spawn("GateFrame", _gate, Own(kit.Build("RaceGateFrame")), green, white);

            var doorKit = new CasinoMeshKit();
            float laneW = width / HorseRaceRules.RunnerCount;
            doorKit.Box(0, new Vector3(0f, h * 0.45f, -laneW * 0.47f), new Vector3(0.004f, h * 0.8f, laneW * 0.88f));
            Mesh doorMesh = Own(doorKit.Build("RaceGateDoor"));
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                // 칸 안쪽(+z) 모서리 경첩에서 바깥(-z)으로 칸 전체를 막고, 열릴 때 진행 방향(+x)으로 젖혀진다.
                float edgeZ = -Mathf.Lerp(0.004f, width - 0.004f, (float)g / HorseRaceRules.RunnerCount) - 0.003f;
                var hinge = new GameObject($"DoorHinge_{g + 1}");
                hinge.transform.SetParent(_gate, false);
                hinge.transform.localPosition = new Vector3(len * 0.5f + 0.003f, 0f, edgeZ);
                CasinoMeshKit.Spawn("Door", hinge.transform, doorMesh, white);
                _gateDoors[g] = hinge.transform;
            }
        }

        private void BuildHorses()
        {
            Material dark = Own(CasinoMeshKit.Lit("HorseDark", new Color(0.06f, 0.05f, 0.05f), 0.4f));
            Material white = Own(CasinoMeshKit.Lit("JockeyWhite", new Color(0.95f, 0.94f, 0.90f), 0.4f));
            Material skin = Own(CasinoMeshKit.Lit("JockeySkin", new Color(0.88f, 0.68f, 0.52f), 0.35f));

            Mesh barrel = Own(BuildBarrelMesh());
            Mesh neckHead = Own(BuildNeckHeadMesh());
            Mesh tail = Own(BuildTailMesh());
            Mesh upperFront = Own(BuildLegUpperMesh(0.030f));
            Mesh upperHind = Own(BuildLegUpperMesh(0.034f));
            Mesh lower = Own(BuildLegLowerMesh());
            Mesh jockey = Own(BuildJockeyMesh());
            Mesh cloth = Own(BuildSaddleClothMesh());

            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                var h = new HorseVisual { Gate = g };
                var root = new GameObject($"Horse_{g + 1}");
                root.transform.SetParent(_visualRoot.transform, false);
                h.Root = root.transform;

                Material coat = Own(CasinoMeshKit.Lit($"HorseCoat_{g}", CasinoArtGenerator.CoatColor(g), 0.45f));
                Material silk = Own(CasinoMeshKit.Lit($"JockeySilk_{g}", CasinoArtGenerator.GateColor(g), 0.6f, 0.05f));
                Material clothMat = Own(CasinoMeshKit.Lit($"SaddleCloth_{g}", Color.white, 0.3f, 0f, new Color(0.15f, 0.15f, 0.15f), _art.GetSaddleClothTexture(g)));
                h.CoatMaterial = coat;

                var body = new GameObject("Body");
                body.transform.SetParent(h.Root, false);
                h.Body = body.transform;
                CasinoMeshKit.Spawn("Barrel", h.Body, barrel, coat, dark);
                CasinoMeshKit.Spawn("Cloth", h.Body, cloth, clothMat);

                var neck = new GameObject("NeckPivot");
                neck.transform.SetParent(h.Body, false);
                neck.transform.localPosition = new Vector3(0f, 0.092f, 0.048f);
                h.Neck = neck.transform;
                CasinoMeshKit.Spawn("NeckHead", h.Neck, neckHead, coat, dark);

                var tailPivot = new GameObject("TailPivot");
                tailPivot.transform.SetParent(h.Body, false);
                tailPivot.transform.localPosition = new Vector3(0f, 0.094f, -0.058f);
                h.Tail = tailPivot.transform;
                CasinoMeshKit.Spawn("Tail", h.Tail, tail, dark);

                Vector3[] hips =
                {
                    new(0.011f, 0.062f, 0.038f), new(-0.011f, 0.062f, 0.038f),
                    new(0.011f, 0.068f, -0.040f), new(-0.011f, 0.068f, -0.040f),
                };
                for (int l = 0; l < 4; l++)
                {
                    bool hind = l >= 2;
                    var upperPivot = new GameObject($"Leg{l}");
                    upperPivot.transform.SetParent(h.Body, false);
                    upperPivot.transform.localPosition = hips[l];
                    CasinoMeshKit.Spawn("Upper", upperPivot.transform, hind ? upperHind : upperFront, coat);
                    var knee = new GameObject("Knee");
                    knee.transform.SetParent(upperPivot.transform, false);
                    knee.transform.localPosition = new Vector3(0f, hind ? -0.034f : -0.030f, 0f);
                    CasinoMeshKit.Spawn("Lower", knee.transform, lower, coat, dark);
                    h.LegUpper[l] = upperPivot.transform;
                    h.LegLower[l] = knee.transform;
                }

                var jockeyGo = new GameObject("Jockey");
                jockeyGo.transform.SetParent(h.Body, false);
                h.Jockey = jockeyGo.transform;
                CasinoMeshKit.Spawn("JockeyMesh", h.Jockey, jockey, silk, white, skin);

                float laneR = Shape.LaneRadius(g);
                h.LapS = Shape.StartFraction(laneR);
                h.LastPos = Shape.PathPoint(h.LapS, laneR, out _);
                h.GaitPhase = g * 0.17f;
                _horses[g] = h;
            }
        }

        private void BuildDirtAndRings()
        {
            Material dirt = Own(CasinoMeshKit.Lit("DirtClod", new Color(0.45f, 0.30f, 0.17f), 0.2f));
            var kit = new CasinoMeshKit();
            kit.Box(0, Vector3.zero, new Vector3(0.006f, 0.005f, 0.006f));
            Mesh m = Own(kit.Build("DirtClod"));
            for (int i = 0; i < _dirt.Length; i++)
            {
                GameObject d = CasinoMeshKit.Spawn($"Dirt_{i}", _visualRoot.transform, m, dirt);
                d.SetActive(false);
                _dirt[i] = d.transform;
            }

            _selectMatA = Own(CasinoMeshKit.Lit("SelectRingA", new Color(1f, 0.85f, 0.35f), 0.4f, 0f, new Color(1.0f, 0.8f, 0.3f)));
            _selectMatB = Own(CasinoMeshKit.Lit("SelectRingB", new Color(0.35f, 0.9f, 1f), 0.4f, 0f, new Color(0.28f, 0.75f, 1.0f)));
            var ring = new CasinoMeshKit();
            ring.Annulus(0, Vector3.zero, 0.052f, 0.062f, 0f, 0f, 28);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                ring.Box(0, new Vector3(Mathf.Cos(a) * 0.07f, 0.002f, Mathf.Sin(a) * 0.07f), new Vector3(0.012f, 0.003f, 0.012f), Quaternion.Euler(0f, 45f, 0f));
            }
            Mesh ringMesh = Own(ring.Build("RaceSelectRing"));
            _selectRings[0] = CasinoMeshKit.Spawn("SelectRing_1st", _visualRoot.transform, ringMesh, _selectMatA).transform;
            _selectRings[1] = CasinoMeshKit.Spawn("SelectRing_2nd", _visualRoot.transform, ringMesh, _selectMatB).transform;
            _selectRings[0].gameObject.SetActive(false);
            _selectRings[1].gameObject.SetActive(false);
        }

        // ── 말 부위 메시(서브메시 0 = 털색, 1 = 어두운 갈기·발굽) ──

        private static Mesh BuildBarrelMesh()
        {
            var k = new CasinoMeshKit(2);
            k.TaperedBox(0, new Vector3(0f, 0.076f, 0f), Quaternion.identity, 0.086f, new Vector2(0.036f, 0.040f), new Vector2(0.034f, 0.044f), 0.002f);
            k.Box(0, new Vector3(0f, 0.082f, -0.040f), new Vector3(0.040f, 0.042f, 0.034f));
            k.Box(0, new Vector3(0f, 0.072f, 0.042f), new Vector3(0.034f, 0.046f, 0.026f));
            k.Box(0, new Vector3(0f, 0.100f, -0.046f), new Vector3(0.034f, 0.012f, 0.026f));
            return k.Build("HorseBarrel");
        }

        private static Mesh BuildNeckHeadMesh()
        {
            // 목 피벗 로컬: +z = 목 방향(피벗 회전 -50°로 앞위를 향함).
            var k = new CasinoMeshKit(2);
            k.TaperedBox(0, new Vector3(0f, 0f, 0.026f), Quaternion.identity, 0.058f, new Vector2(0.026f, 0.036f), new Vector2(0.018f, 0.026f));
            Quaternion headRot = Quaternion.Euler(92f, 0f, 0f);
            k.TaperedBox(0, new Vector3(0f, -0.016f, 0.060f), headRot, 0.046f, new Vector2(0.022f, 0.027f), new Vector2(0.015f, 0.018f));
            k.Box(1, new Vector3(0f, -0.038f, 0.062f), new Vector3(0.014f, 0.006f, 0.014f), headRot);
            k.Box(1, new Vector3(0f, 0.018f, 0.024f), new Vector3(0.006f, 0.008f, 0.056f));
            k.Box(1, new Vector3(0.006f, 0.010f, 0.058f), new Vector3(0.004f, 0.012f, 0.004f), Quaternion.Euler(-20f, 0f, 10f));
            k.Box(1, new Vector3(-0.006f, 0.010f, 0.058f), new Vector3(0.004f, 0.012f, 0.004f), Quaternion.Euler(-20f, 0f, -10f));
            return k.Build("HorseNeckHead");
        }

        private static Mesh BuildTailMesh()
        {
            var k = new CasinoMeshKit();
            k.TaperedBox(0, new Vector3(0f, 0f, -0.026f), Quaternion.identity, 0.054f, new Vector2(0.010f, 0.012f), new Vector2(0.014f, 0.006f));
            return k.Build("HorseTail");
        }

        private static Mesh BuildLegUpperMesh(float length)
        {
            var k = new CasinoMeshKit();
            k.TaperedBox(0, new Vector3(0f, -length * 0.5f, 0f), Quaternion.Euler(90f, 0f, 0f), length, new Vector2(0.014f, 0.017f), new Vector2(0.009f, 0.011f));
            return k.Build("HorseLegUpper");
        }

        private static Mesh BuildLegLowerMesh()
        {
            var k = new CasinoMeshKit(2);
            k.TaperedBox(0, new Vector3(0f, -0.013f, 0f), Quaternion.Euler(90f, 0f, 0f), 0.026f, new Vector2(0.0078f, 0.0088f), new Vector2(0.0066f, 0.0072f));
            k.Box(1, new Vector3(0f, -0.029f, 0.0015f), new Vector3(0.0092f, 0.006f, 0.011f));
            return k.Build("HorseLegLower");
        }

        private static Mesh BuildJockeyMesh()
        {
            // 서브메시 0 = 실크(게이트 색), 1 = 흰 바지, 2 = 피부.
            var k = new CasinoMeshKit(3);
            k.TaperedBox(0, new Vector3(0f, 0.118f, 0.004f), Quaternion.Euler(-12f, 0f, 0f), 0.030f, new Vector2(0.022f, 0.018f), new Vector2(0.020f, 0.020f));
            k.Box(0, new Vector3(0f, 0.131f, 0.027f), new Vector3(0.015f, 0.013f, 0.015f));
            k.Box(0, new Vector3(0f, 0.126f, 0.036f), new Vector3(0.015f, 0.003f, 0.008f));
            k.Box(2, new Vector3(0f, 0.124f, 0.033f), new Vector3(0.010f, 0.007f, 0.004f));
            k.Strut(0, new Vector3(0.011f, 0.122f, 0.018f), new Vector3(0.006f, 0.104f, 0.050f), 0.005f);
            k.Strut(0, new Vector3(-0.011f, 0.122f, 0.018f), new Vector3(-0.006f, 0.104f, 0.050f), 0.005f);
            k.Strut(1, new Vector3(0.010f, 0.108f, -0.008f), new Vector3(0.019f, 0.102f, 0.016f), 0.0065f);
            k.Strut(1, new Vector3(-0.010f, 0.108f, -0.008f), new Vector3(-0.019f, 0.102f, 0.016f), 0.0065f);
            k.Strut(1, new Vector3(0.019f, 0.102f, 0.016f), new Vector3(0.019f, 0.086f, 0.004f), 0.0055f);
            k.Strut(1, new Vector3(-0.019f, 0.102f, 0.016f), new Vector3(-0.019f, 0.086f, 0.004f), 0.0055f);
            return k.Build("HorseJockey");
        }

        private static Mesh BuildSaddleClothMesh()
        {
            // 몸통 양옆 번호천(안장 번호 텍스처가 바깥에서 바로 읽힌다).
            var k = new CasinoMeshKit();
            float x = 0.0195f;
            float y0 = 0.072f, y1 = 0.098f;
            float z0 = -0.024f, z1 = 0.014f;
            // 오른쪽(+x) 면: 바깥(+x)에서 볼 때 앞(+z)이 오른쪽.
            k.Quad(0, new Vector3(x, y0, z0), new Vector3(x, y1, z0), new Vector3(x, y1, z1), new Vector3(x, y0, z1),
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
            // 왼쪽(-x) 면.
            k.Quad(0, new Vector3(-x, y0, z0), new Vector3(-x, y1, z0), new Vector3(-x, y1, z1), new Vector3(-x, y0, z1),
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
            // 등 위 안장 깔개.
            k.Quad(0, new Vector3(-x, y1 + 0.001f, z0), new Vector3(-x, y1 + 0.001f, z1), new Vector3(x, y1 + 0.001f, z1), new Vector3(x, y1 + 0.001f, z0),
                new Vector2(0.02f, 0.9f), new Vector2(0.02f, 0.98f), new Vector2(0.1f, 0.98f), new Vector2(0.1f, 0.9f));
            return k.Build("HorseSaddleCloth");
        }

        // ───────────────────────── 사운드 ─────────────────────────

        private void PlayAt(CasinoSfx sfx, Vector3 localPos, float volume, float pitch)
            => _sound?.PlayAt(sfx, transform.TransformPoint(localPos), volume, pitch, IsLocalSeated ? 0.35f : 0.88f);

        internal void PlayOutcomeSfx(bool anyWin, bool bigWin)
        {
            Vector3 p = new(0f, CabinetTopY + 0.2f, Shape.InnerRadius);
            if (anyWin)
                PlayAt(bigWin ? CasinoSfx.SlotJackpot : CasinoSfx.SlotWinBig, p, 0.85f, 1f);
            else
                PlayAt(CasinoSfx.BustThud, p, 0.55f, 1.05f);
        }
    }
}
