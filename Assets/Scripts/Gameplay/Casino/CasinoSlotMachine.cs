using System.Collections.Generic;
using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>3D 슬롯머신 위에서 직접 마우스로 호버·클릭할 수 있는 물리 조작부 종류.</summary>
    public enum Slot3DControlKind : byte
    {
        None = 0,
        Lever = 1,
        BetButton = 2,
        AutoButton = 3,
        SpinButton = 4,
    }

    /// <summary>
    /// 카지노 홀에 배치된 3D 슬롯머신 한 대(빨강 Classic · 파랑 VIP).
    /// 런타임에 3D 회전 릴 드럼·우측 3D 클릭 가능 레버·전면 데크 3D 물리 버튼(베팅 4종·AUTO·SPIN)·
    /// 잭팟 점멸등·3D 골드 코인 분수를 올려 별도 팝업 없이 3D 월드 내부에서 직접 플레이할 수 있게 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CasinoSlotMachine : MonoBehaviour
    {
        public const ulong NoOccupant = ulong.MaxValue;
        private const int CoinPoolSize = 44;
        private const int SparkPoolSize = 28;
        private const float VisibleSymbolWindow = 1.38f;
        private const float ReelSpinSpeed = 3.1f;

        private sealed class DeckButtonVisual
        {
            public Slot3DControlKind Kind;
            public int Index;
            public Transform Cap;
            public Collider Hitbox;
            public Material Mat;
            public Color BaseColor;
            public Vector3 RestLocalPos;
            public float PressAnim;
        }

        [SerializeField] private SlotMachineTier _tier = SlotMachineTier.Classic;

        private CasinoLobbyManager _manager;
        private CasinoArtGenerator _art;
        private CasinoSoundBank _sound;

        // 3D 런타임 비주얼(프리팹에 저장하지 않아 에디터 구조 검사를 건드리지 않는다).
        private GameObject _visualRoot;
        private Material[] _reelMaterials;
        private Transform _leverPivot;
        private Collider _leverHitbox;
        private Renderer _paylineRenderer;
        private Material _paylineMaterial;
        private Light _winLight;
        private Transform[] _coins;
        private Vector3[] _coinVelocities;
        private float[] _coinLife;
        private Material _coinMaterial;
        private Transform[] _sparks;
        private Vector3[] _sparkVelocities;
        private float[] _sparkLife;
        private Material[] _sparkMaterials;
        private Material _leverChromeMat;
        private Material _leverKnobMat;
        private Color _leverKnobBaseColor;
        private readonly List<Mesh> _runtimeMeshes = new();
        private readonly List<DeckButtonVisual> _deckButtons = new();
        private float _cabinetJolt;

        // 호버/선택 시각 상태.
        private Slot3DControlKind _hoveredKind;
        private int _hoveredIndex = -1;
        private int _selectedBetIndex;
        private bool _autoActive;

        // 동기화 상태.
        private uint _spinSequence;
        private bool _spinning;
        private float _spinElapsed;
        private float[] _stopTimes = { 1.05f, 1.55f, 2.05f };
        private readonly float[] _reelScroll = { 0f, 2f / 7f, 4f / 7f };
        private readonly float[] _reelStartScroll = new float[3];
        private readonly float[] _reelTargetScroll = new float[3];
        private readonly bool[] _reelStopped = { true, true, true };
        private readonly float[] _reelStopElapsed = new float[3];
        private readonly int[] _lastTickBucket = new int[3];
        private bool _anticipationPlayed;
        private bool _celebrationTriggered;
        private float _celebrationRemaining;
        private float _leverAnim;
        private int _pendingCoins;
        private float _nextCoinAt;
        private int _pendingSparks;
        private float _nextSparkAt;

        private bool IsLocalSeated => _manager != null && _manager.ActiveSlot == this;

        public int MachineId { get; private set; } = -1;
        public SlotMachineTier Tier => _tier;
        public ulong OccupantClientId { get; private set; } = NoOccupant;
        public string OccupantName { get; private set; } = string.Empty;
        public int CurrentBet { get; private set; }
        public bool IsSpinning => _spinning;
        public bool IsAnticipating => _spinning && _reelStopped[1] && !_reelStopped[2] && LastOutcome.HasAnticipation;
        public bool IsCelebrating => _celebrationRemaining > 0f && LastOutcome.WinTier != SlotWinTier.None;
        public SlotSpinOutcome LastOutcome { get; private set; }
        public uint SpinSequence => _spinSequence;
        public float CelebrationProgress => _celebrationRemaining;

        public float GetReelNormalizedScroll(int reelIndex)
            => reelIndex is >= 0 and < 3 ? _reelScroll[reelIndex] : 0f;

        /// <summary>정지 탄성 바운스까지 포함한 실제 표시 스크롤.</summary>
        public float GetReelDisplayScroll(int reelIndex)
        {
            if (reelIndex < 0 || reelIndex >= 3)
                return 0f;
            float bounce = 0f;
            if (_reelStopped[reelIndex] && _reelStopElapsed[reelIndex] < 0.24f)
            {
                float t = _reelStopElapsed[reelIndex];
                bounce = Mathf.Sin(t * 28f) * Mathf.Exp(-t * 16f) * (0.16f / SlotMachineRules.SymbolCount);
            }
            return _reelScroll[reelIndex] + bounce;
        }

        public bool IsReelStopped(int reelIndex)
            => reelIndex is >= 0 and < 3 && _reelStopped[reelIndex];

        public string InteractionPrompt
        {
            get
            {
                if (OccupantClientId != NoOccupant && (_manager == null || OccupantClientId != _manager.LocalClientId))
                    return $"사용 중 ({OccupantName})";
                return _tier == SlotMachineTier.Vip
                    ? "E: VIP 슬롯머신 참여 ($5~$50 · 최대 100×)"
                    : "E: 슬롯머신 참여 ($1~$25 · 최대 77×)";
            }
        }

        /// <summary>플레이어 몸체가 앉는 실제 스툴(SlotStool, 로컬 +Z 0.78m) 자세.</summary>
        public Pose GetPlayerBodyPose()
        {
            Vector3 pos = transform.TransformPoint(new Vector3(0f, 0.02f, 0.78f));
            Quaternion rot = Quaternion.LookRotation(-transform.forward, Vector3.up);
            return new Pose(pos, rot);
        }

        /// <summary>1인칭 착석 카메라가 3D 릴·LED 디스플레이·우측 레버·전면 데크 버튼을 한눈에 담는 시점.</summary>
        public Pose GetCameraFocusPose()
        {
            Vector3 pos = transform.TransformPoint(new Vector3(-0.04f, 1.24f, 1.06f));
            Vector3 lookAt = transform.TransformPoint(new Vector3(-0.04f, 1.13f, 0.28f));
            return new Pose(pos, Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up));
        }

        /// <summary>3D 머신 전면 상단 베젤에 부착되는 World-Space LED 마키 앵커.</summary>
        public Pose GetLedDisplayPose()
        {
            Vector3 pos = transform.TransformPoint(new Vector3(0f, 1.445f, 0.296f));
            Quaternion rot = transform.rotation * Quaternion.Euler(0f, 180f, 0f);
            return new Pose(pos, rot);
        }

        /// <summary>3D 머신 전면 데크 버튼 라벨의 월드 포즈.</summary>
        public bool TryGetDeckButtonPose(Slot3DControlKind kind, int index, out Vector3 worldPos, out Quaternion worldRot)
        {
            for (int i = 0; i < _deckButtons.Count; i++)
            {
                DeckButtonVisual btn = _deckButtons[i];
                if (btn.Kind == kind && btn.Index == index && btn.Cap != null)
                {
                    worldPos = btn.Cap.position + transform.up * 0.017f;
                    worldRot = transform.rotation * Quaternion.Euler(78f, 180f, 0f);
                    return true;
                }
            }
            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            return false;
        }

        internal void AttachManager(CasinoLobbyManager manager, int machineId, CasinoArtGenerator art, CasinoSoundBank sound)
        {
            _manager = manager;
            MachineId = machineId;
            _art = art;
            _sound = sound;
            CurrentBet = manager != null && manager.Settings != null
                ? manager.Settings.GetSlotBets(_tier)[0]
                : (_tier == SlotMachineTier.Vip ? 5 : 1);

            for (int i = 0; i < 3; i++)
            {
                int sym = (machineId * 2 + i * 2) % SlotMachineRules.SymbolCount;
                _reelScroll[i] = SymbolCenterUv(sym);
            }

            Build3DVisuals();
            ApplyReelUvs();
        }

        public void RequestInteract()
        {
            if (_manager != null)
                _manager.RequestOpenSlot(this);
        }

        /// <summary>착석 중 마우스 레이캐스트로 3D 레버·데크 버튼 호버 대상을 판별한다.</summary>
        public bool TryRaycastControl(Ray ray, out Slot3DControlKind kind, out int index, out string hint)
        {
            kind = Slot3DControlKind.None;
            index = -1;
            hint = string.Empty;

            float bestDist = 4.5f;
            if (_leverHitbox != null && _leverHitbox.Raycast(ray, out RaycastHit leverHit, bestDist))
            {
                bestDist = leverHit.distance;
                kind = Slot3DControlKind.Lever;
                hint = "좌클릭: 레버 당기기 (SPIN)";
            }

            int[] bets = _manager != null && _manager.Settings != null
                ? _manager.Settings.GetSlotBets(_tier)
                : (_tier == SlotMachineTier.Vip ? new[] { 5, 10, 25, 50 } : new[] { 1, 5, 10, 25 });

            for (int i = 0; i < _deckButtons.Count; i++)
            {
                DeckButtonVisual btn = _deckButtons[i];
                if (btn.Hitbox == null || !btn.Hitbox.Raycast(ray, out RaycastHit hit, bestDist))
                    continue;
                bestDist = hit.distance;
                kind = btn.Kind;
                index = btn.Index;
                hint = btn.Kind switch
                {
                    Slot3DControlKind.SpinButton => "좌클릭: SPIN [SPACE]",
                    Slot3DControlKind.AutoButton => _autoActive ? "좌클릭: AUTO 중지" : "좌클릭: AUTO 자동 스핀",
                    Slot3DControlKind.BetButton => btn.Index >= 0 && btn.Index < bets.Length
                        ? $"좌클릭: 베팅 ${bets[btn.Index]} 선택"
                        : "베팅 선택",
                    _ => string.Empty,
                };
            }

            return kind != Slot3DControlKind.None;
        }

        public void SetInteractiveFeedback(Slot3DControlKind hoveredKind, int hoveredIndex, int selectedBetIndex, bool autoActive)
        {
            _hoveredKind = hoveredKind;
            _hoveredIndex = hoveredIndex;
            _selectedBetIndex = selectedBetIndex;
            _autoActive = autoActive;
        }

        public void TriggerButtonPressVisual(Slot3DControlKind kind, int index)
        {
            for (int i = 0; i < _deckButtons.Count; i++)
            {
                if (_deckButtons[i].Kind == kind && _deckButtons[i].Index == index)
                    _deckButtons[i].PressAnim = 1f;
            }
        }

        internal void ApplyOccupant(ulong clientId, string displayName)
        {
            OccupantClientId = clientId;
            OccupantName = displayName ?? string.Empty;
        }

        internal void ApplySpinBroadcast(
            uint sequence,
            ulong spinnerClientId,
            string spinnerName,
            int bet,
            SlotSpinOutcome outcome)
        {
            if (sequence == _spinSequence && _spinSequence != 0)
                return;

            _spinSequence = sequence;
            OccupantClientId = spinnerClientId;
            OccupantName = spinnerName ?? string.Empty;
            CurrentBet = bet;
            LastOutcome = outcome;

            CasinoSettings cfg = _manager != null ? _manager.Settings : null;
            float s1 = cfg != null ? cfg.Reel1StopSeconds : 1.05f;
            float s2 = cfg != null ? cfg.Reel2StopSeconds : 1.55f;
            float s3 = (cfg != null ? cfg.Reel3StopSeconds : 2.05f)
                + (outcome.HasAnticipation ? (cfg != null ? cfg.AnticipationExtraSeconds : 0.85f) : 0f);
            _stopTimes = new[] { s1, s2, s3 };

            SlotSymbol[] targets = { outcome.Reel0, outcome.Reel1, outcome.Reel2 };
            for (int i = 0; i < 3; i++)
            {
                _reelStartScroll[i] = _reelScroll[i];
                float targetFrac = SymbolCenterUv((int)targets[i]);
                float minLoops = Mathf.Ceil(_stopTimes[i] * ReelSpinSpeed) + i;
                float currentFloor = Mathf.Floor(_reelScroll[i]);
                float target = currentFloor + minLoops + targetFrac;
                if (target < _reelScroll[i] + 2f)
                    target += 1f;
                _reelTargetScroll[i] = target;
                _reelStopped[i] = false;
                _reelStopElapsed[i] = 0f;
                _lastTickBucket[i] = Mathf.FloorToInt(_reelScroll[i] * SlotMachineRules.SymbolCount);
            }

            _spinning = true;
            _spinElapsed = 0f;
            _anticipationPlayed = false;
            _celebrationTriggered = false;
            _celebrationRemaining = 0f;
            _leverAnim = 1f;
            _cabinetJolt = 0.45f;

            PlaySound(CasinoSfx.LeverPull, 0.85f, 0.96f + Random.Range(0f, 0.08f));
            if (IsLocalSeated && _manager.Juice != null)
            {
                _manager.Juice.SoftClearCelebration();
                _manager.Juice.TriggerImpact(0.32f, -3.5f, -3.8f, 0.85f, 0.14f);
            }
        }

        private void Update()
        {
            if (_visualRoot == null)
                return;

            float dt = Time.deltaTime;
            UpdateLever(dt);
            UpdateDeckButtons(dt);
            UpdateReels(dt);
            UpdateEffects(dt);
            UpdateCoins(dt);
            UpdateSparks(dt);
        }

        private void OnDestroy()
        {
            if (_reelMaterials != null)
            {
                for (int i = 0; i < _reelMaterials.Length; i++)
                    DestroyRuntime(_reelMaterials[i]);
            }
            if (_sparkMaterials != null)
            {
                for (int i = 0; i < _sparkMaterials.Length; i++)
                    DestroyRuntime(_sparkMaterials[i]);
            }
            for (int i = 0; i < _deckButtons.Count; i++)
                DestroyRuntime(_deckButtons[i].Mat);
            _deckButtons.Clear();
            DestroyRuntime(_paylineMaterial);
            DestroyRuntime(_coinMaterial);
            DestroyRuntime(_leverChromeMat);
            DestroyRuntime(_leverKnobMat);
            for (int i = 0; i < _runtimeMeshes.Count; i++)
                DestroyRuntime(_runtimeMeshes[i]);
            _runtimeMeshes.Clear();
            DestroyRuntime(_visualRoot);
        }

        private void UpdateLever(float dt)
        {
            if (_leverPivot == null)
                return;

            if (_leverAnim > 0f)
            {
                _leverAnim = Mathf.Max(0f, _leverAnim - dt * 2.4f);
                float angle = _leverAnim > 0.55f
                    ? Mathf.SmoothStep(0f, 62f, 1f - (_leverAnim - 0.55f) / 0.45f)
                    : Mathf.SmoothStep(0f, 62f, _leverAnim / 0.55f);
                _leverPivot.localRotation = Quaternion.Euler(angle, 0f, 0f);
            }

            if (_leverKnobMat != null)
            {
                bool hovered = _hoveredKind == Slot3DControlKind.Lever;
                float glow = hovered ? 1.15f + 0.35f * Mathf.Sin(Time.time * 10f) : 0.35f;
                _leverKnobMat.SetColor("_EmissionColor", (hovered ? new Color(1f, 0.82f, 0.25f) : _leverKnobBaseColor) * glow);
            }
        }

        private void UpdateDeckButtons(float dt)
        {
            for (int i = 0; i < _deckButtons.Count; i++)
            {
                DeckButtonVisual btn = _deckButtons[i];
                if (btn.Cap == null || btn.Mat == null)
                    continue;

                if (btn.PressAnim > 0f)
                    btn.PressAnim = Mathf.Max(0f, btn.PressAnim - dt * 6f);
                float depress = Mathf.Sin(btn.PressAnim * Mathf.PI) * 0.011f;
                btn.Cap.localPosition = btn.RestLocalPos - new Vector3(0f, depress, 0f);

                bool hovered = _hoveredKind == btn.Kind && _hoveredIndex == btn.Index;
                bool selected = (btn.Kind == Slot3DControlKind.BetButton && btn.Index == _selectedBetIndex)
                    || (btn.Kind == Slot3DControlKind.AutoButton && _autoActive);
                bool readySpin = btn.Kind == Slot3DControlKind.SpinButton && !_spinning;

                Color emColor = hovered ? new Color(1f, 0.90f, 0.45f)
                    : selected ? new Color(0.95f, 0.78f, 0.28f)
                    : btn.BaseColor;
                float emStrength = hovered ? 1.05f
                    : selected ? 0.78f
                    : readySpin ? 0.48f + 0.22f * Mathf.Sin(Time.time * 4.5f)
                    : 0.16f;
                btn.Mat.SetColor("_EmissionColor", emColor * emStrength);
            }
        }

        private void UpdateReels(float dt)
        {
            if (!_spinning)
            {
                bool anyBounce = false;
                for (int i = 0; i < 3; i++)
                {
                    if (_reelStopElapsed[i] < 0.25f)
                    {
                        _reelStopElapsed[i] += dt;
                        anyBounce = true;
                    }
                }
                if (anyBounce)
                    ApplyReelUvs();
                return;
            }

            _spinElapsed += dt;

            for (int i = 0; i < 3; i++)
            {
                if (_reelStopped[i])
                {
                    _reelStopElapsed[i] += dt;
                    continue;
                }

                float stopAt = _stopTimes[i];
                float t = Mathf.Clamp01(_spinElapsed / Mathf.Max(0.1f, stopAt));

                if (i == 2 && _reelStopped[1] && LastOutcome.HasAnticipation && !_anticipationPlayed)
                {
                    _anticipationPlayed = true;
                    PlaySound(CasinoSfx.Anticipation, 0.85f, 1f);
                }

                float eased = EaseSpin(t, i == 2 && LastOutcome.HasAnticipation);
                _reelScroll[i] = Mathf.Lerp(_reelStartScroll[i], _reelTargetScroll[i], eased);

                int bucket = Mathf.FloorToInt(_reelScroll[i] * SlotMachineRules.SymbolCount);
                if (bucket != _lastTickBucket[i])
                {
                    _lastTickBucket[i] = bucket;
                    if (i == 0 || _reelStopped[i - 1])
                        PlaySound(CasinoSfx.ReelTick, 0.28f, 0.92f + i * 0.1f);
                }

                if (_spinElapsed >= stopAt)
                {
                    _reelScroll[i] = _reelTargetScroll[i];
                    _reelStopped[i] = true;
                    _reelStopElapsed[i] = 0f;
                    _cabinetJolt = Mathf.Max(_cabinetJolt, 0.45f + i * 0.28f);

                    CasinoSfx stopSfx = i == 0 ? CasinoSfx.ReelStopLow
                        : i == 1 ? CasinoSfx.ReelStopMid
                        : CasinoSfx.ReelStopHigh;
                    PlaySound(stopSfx, 0.86f, 1f);

                    if (IsLocalSeated && _manager.Juice != null)
                    {
                        if (i == 0)
                        {
                            _manager.Juice.TriggerImpact(0.28f, -2.8f, 2.5f, 0.90f, 0.16f);
                        }
                        else if (i == 1)
                        {
                            if (LastOutcome.HasAnticipation)
                            {
                                PlaySound(CasinoSfx.ImpactBass, 0.80f, 1.06f);
                                _manager.Juice.TriggerImpact(0.62f, -5.8f, -5.8f, 2.6f, 0.48f,
                                    new Color(1f, 0.72f, 0.18f, 1f), 0.26f);
                            }
                            else
                            {
                                _manager.Juice.TriggerImpact(0.40f, -3.8f, -3.2f, 1.25f, 0.22f);
                            }
                        }
                        else if (i == 2 && LastOutcome.WinTier == SlotWinTier.None)
                        {
                            if (LastOutcome.HasAnticipation)
                            {
                                PlaySound(CasinoSfx.ImpactBass, 0.82f, 0.78f);
                                PlaySound(CasinoSfx.BustThud, 0.80f, 0.95f);
                                string missDetail = SlotMachineRules.TryGetAnticipationTarget(LastOutcome.Reel0, LastOutcome.Reel1, out SlotSymbol target)
                                    && target != SlotSymbol.Seven
                                    ? $"한 끗 차이로 {SlotMachineRules.SymbolName(target)} ×3을 놓쳤다!"
                                    : "한 끗 차이로 럭키 7 잭팟을 놓쳤다!";
                                _manager.Juice.TriggerLossSlam("아깝다...!", missDetail);
                            }
                            else
                            {
                                _manager.Juice.TriggerImpact(0.42f, -3.5f, 2.8f, 1.0f, 0.18f);
                            }
                        }
                    }
                }
            }

            if (IsAnticipating && IsLocalSeated && _manager.Juice != null)
            {
                float span = Mathf.Max(0.15f, _stopTimes[2] - _stopTimes[1]);
                float prog = Mathf.Clamp01((_spinElapsed - _stopTimes[1]) / span);
                string tensionText = SlotMachineRules.TryGetAnticipationTarget(LastOutcome.Reel0, LastOutcome.Reel1, out SlotSymbol target)
                    && target != SlotSymbol.Seven
                    ? $"3RD REEL · {SlotMachineRules.SymbolName(target)} ×3 CHANCE!!"
                    : "3RD REEL · JACKPOT CHANCE!!";
                _manager.Juice.SetTension(Mathf.Lerp(0.38f, 1.0f, prog), tensionText);
            }

            ApplyReelUvs();

            if (_reelStopped[0] && _reelStopped[1] && _reelStopped[2])
            {
                _spinning = false;
                TriggerWinCelebration();
            }
        }

        private void TriggerWinCelebration()
        {
            if (_celebrationTriggered)
                return;
            _celebrationTriggered = true;

            if (LastOutcome.WinTier == SlotWinTier.None)
                return;

            CasinoSettings cfg = _manager != null ? _manager.Settings : null;
            float baseDur = cfg != null ? cfg.WinCelebrationSeconds : 1.6f;
            _celebrationRemaining = LastOutcome.WinTier switch
            {
                SlotWinTier.Jackpot => baseDur * 2.5f,
                SlotWinTier.Big => baseDur * 1.8f,
                SlotWinTier.Medium => baseDur * 1.3f,
                _ => baseDur * 0.95f,
            };
            _cabinetJolt = LastOutcome.WinTier >= SlotWinTier.Big ? 1.4f : 0.85f;

            CasinoSfx sfx = LastOutcome.WinTier switch
            {
                SlotWinTier.Jackpot => CasinoSfx.SlotJackpot,
                SlotWinTier.Big => CasinoSfx.SlotWinBig,
                _ => CasinoSfx.SlotWinSmall,
            };
            PlaySound(sfx, LastOutcome.WinTier >= SlotWinTier.Big ? 0.98f : 0.84f, 1f);
            if (LastOutcome.WinTier >= SlotWinTier.Medium)
            {
                PlaySound(CasinoSfx.ImpactBass, LastOutcome.WinTier == SlotWinTier.Jackpot ? 0.98f : 0.86f, 0.96f);
                PlaySound(CasinoSfx.CashBurst, 0.88f, 1.02f);
            }
            if (LastOutcome.WinTier >= SlotWinTier.Big)
                PlaySound(CasinoSfx.JackpotSiren, LastOutcome.WinTier == SlotWinTier.Jackpot ? 0.82f : 0.58f, 1f);

            _pendingCoins = LastOutcome.WinTier switch
            {
                SlotWinTier.Jackpot => 54,
                SlotWinTier.Big => 36,
                SlotWinTier.Medium => 22,
                _ => 10,
            };
            _pendingSparks = LastOutcome.WinTier switch
            {
                SlotWinTier.Jackpot => 40,
                SlotWinTier.Big => 28,
                SlotWinTier.Medium => 16,
                _ => 8,
            };
            _nextCoinAt = 0f;
            _nextSparkAt = 0f;

            if (IsLocalSeated && _manager.Juice != null)
            {
                CasinoWinIntensity intensity = LastOutcome.WinTier switch
                {
                    SlotWinTier.Jackpot => CasinoWinIntensity.Jackpot,
                    SlotWinTier.Big => CasinoWinIntensity.Big,
                    SlotWinTier.Medium => CasinoWinIntensity.Medium,
                    _ => CasinoWinIntensity.Small,
                };
                string symName = SlotMachineRules.SymbolName(LastOutcome.MatchedSymbol);
                string headline = LastOutcome.WinTier switch
                {
                    SlotWinTier.Jackpot => "★★★ JACKPOT 777!! ★★★",
                    SlotWinTier.Big => "★ MEGA BIG WIN!! ★",
                    SlotWinTier.Medium => $"{symName} TRIPLE WIN!!",
                    _ => LastOutcome.IsTwoCherry ? "CHERRY ×2!" : $"{symName} WIN!",
                };
                string subtitle = LastOutcome.WinTier switch
                {
                    SlotWinTier.Jackpot => $"{LastOutcome.Multiplier}× 잭팟 폭주 · 완전 화면 반전!!",
                    SlotWinTier.Big => $"{LastOutcome.Multiplier}× 대박 당첨 · 화면 뒤집기!!",
                    SlotWinTier.Medium => $"{LastOutcome.Multiplier}× 트리플 매치!!",
                    _ => $"{LastOutcome.Multiplier}× 소당첨",
                };
                _manager.Juice.TriggerWinCelebration(intensity, headline, subtitle, LastOutcome.Payout, LastOutcome.Multiplier);
            }
        }

        private void UpdateEffects(float dt)
        {
            if (_celebrationRemaining > 0f)
                _celebrationRemaining = Mathf.Max(0f, _celebrationRemaining - dt);

            if (_cabinetJolt > 0f && _visualRoot != null)
            {
                _cabinetJolt = Mathf.Max(0f, _cabinetJolt - dt * 5.2f);
                float amp = _cabinetJolt * _cabinetJolt * 0.008f;
                _visualRoot.transform.localPosition = new Vector3(
                    Mathf.Sin(Time.time * 75f) * amp,
                    Mathf.Cos(Time.time * 63f) * amp,
                    -amp * 0.6f);
            }
            else if (_visualRoot != null && _visualRoot.transform.localPosition.sqrMagnitude > 0f)
            {
                _visualRoot.transform.localPosition = Vector3.zero;
            }

            bool showAnticipation = IsAnticipating;
            bool showWin = _celebrationRemaining > 0f && LastOutcome.WinTier != SlotWinTier.None;

            if (_winLight != null)
            {
                _winLight.enabled = showAnticipation || showWin;
                if (showWin)
                {
                    float speed = LastOutcome.WinTier == SlotWinTier.Jackpot ? 28f : 16f;
                    float flash = 0.5f + 0.5f * Mathf.Sin(Time.time * speed);
                    _winLight.color = LastOutcome.WinTier >= SlotWinTier.Big
                        ? Color.HSVToRGB((Time.time * (LastOutcome.WinTier == SlotWinTier.Jackpot ? 1.8f : 0.9f)) % 1f, 0.85f, 1f)
                        : Color.Lerp(new Color(0.35f, 1f, 0.72f), new Color(1f, 0.86f, 0.22f), flash);
                    _winLight.range = LastOutcome.WinTier >= SlotWinTier.Big ? 8.5f : 5.5f;
                    _winLight.intensity = (LastOutcome.WinTier == SlotWinTier.Jackpot ? 9.5f : LastOutcome.WinTier == SlotWinTier.Big ? 6.8f : 3.6f)
                        * (0.45f + flash * 0.75f);
                }
                else if (showAnticipation)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 22f);
                    _winLight.color = Color.Lerp(new Color(1f, 0.62f, 0.12f), new Color(1f, 0.18f, 0.12f), pulse);
                    _winLight.range = 6.5f;
                    _winLight.intensity = 2.4f + pulse * 3.8f;
                }
            }

            if (_paylineRenderer != null && _paylineMaterial != null)
            {
                _paylineRenderer.enabled = showWin || showAnticipation;
                if (_paylineRenderer.enabled)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 24f);
                    Color glow = showWin
                        ? (LastOutcome.WinTier == SlotWinTier.Jackpot
                            ? Color.HSVToRGB((Time.time * 1.5f) % 1f, 0.75f, 1f)
                            : LastOutcome.WinTier == SlotWinTier.Big
                                ? new Color(1f, 0.86f, 0.18f)
                                : new Color(0.35f, 1f, 0.72f))
                        : new Color(1f, 0.45f, 0.12f);
                    float hdr = showWin
                        ? (LastOutcome.WinTier >= SlotWinTier.Big ? 4.2f + pulse * 3.8f : 2.6f + pulse * 2.2f)
                        : (2.2f + pulse * 2.6f);
                    _paylineMaterial.SetColor("_BaseColor", glow);
                    _paylineMaterial.SetColor("_EmissionColor", glow * hdr);
                }
            }
        }

        private void UpdateCoins(float dt)
        {
            if (_coins == null)
                return;

            if (_pendingCoins > 0)
            {
                _nextCoinAt -= dt;
                if (_nextCoinAt <= 0f)
                {
                    _nextCoinAt = LastOutcome.WinTier >= SlotWinTier.Big ? 0.028f : 0.044f;
                    SpawnOneCoin();
                    _pendingCoins--;
                }
            }

            for (int i = 0; i < _coins.Length; i++)
            {
                if (_coinLife[i] <= 0f)
                    continue;

                _coinLife[i] -= dt;
                if (_coinLife[i] <= 0f)
                {
                    _coins[i].gameObject.SetActive(false);
                    continue;
                }

                _coinVelocities[i].y -= 9.81f * dt;
                Vector3 localPos = _coins[i].localPosition + _coinVelocities[i] * dt;
                if (localPos.y < 0.02f)
                {
                    localPos.y = 0.02f;
                    if (_coinVelocities[i].y < -0.6f)
                    {
                        _coinVelocities[i].y = -_coinVelocities[i].y * 0.42f;
                        _coinVelocities[i].x *= 0.72f;
                        _coinVelocities[i].z *= 0.72f;
                        PlaySound(CasinoSfx.CoinClink, 0.32f, 0.92f + Random.Range(0f, 0.24f));
                    }
                    else
                    {
                        _coinVelocities[i] = Vector3.zero;
                    }
                }
                _coins[i].localPosition = localPos;
                _coins[i].Rotate(new Vector3(420f, 280f, 190f) * dt, Space.Self);
            }
        }

        private void SpawnOneCoin()
        {
            for (int i = 0; i < _coins.Length; i++)
            {
                if (_coinLife[i] > 0f)
                    continue;
                bool highFountain = LastOutcome.WinTier >= SlotWinTier.Big && (i & 1) == 0;
                _coins[i].gameObject.SetActive(true);
                _coins[i].localPosition = highFountain
                    ? new Vector3(Random.Range(-0.22f, 0.22f), 1.48f, 0.34f)
                    : new Vector3(Random.Range(-0.16f, 0.16f), 0.62f, 0.38f);
                _coins[i].localRotation = Random.rotation;
                _coinVelocities[i] = highFountain
                    ? new Vector3(Random.Range(-1.65f, 1.65f), Random.Range(2.1f, 3.6f), Random.Range(0.95f, 2.25f))
                    : new Vector3(Random.Range(-1.25f, 1.25f), Random.Range(1.6f, 2.9f), Random.Range(0.85f, 1.85f));
                _coinLife[i] = Random.Range(1.6f, 2.5f);
                if ((i % 2) == 0)
                    PlaySound(CasinoSfx.CoinClink, 0.42f, 0.92f + Random.Range(0f, 0.28f));
                return;
            }
        }

        private void UpdateSparks(float dt)
        {
            if (_sparks == null)
                return;

            if (_pendingSparks > 0)
            {
                _nextSparkAt -= dt;
                if (_nextSparkAt <= 0f)
                {
                    _nextSparkAt = 0.024f;
                    SpawnOneSpark();
                    _pendingSparks--;
                }
            }

            for (int i = 0; i < _sparks.Length; i++)
            {
                if (_sparkLife[i] <= 0f)
                    continue;
                _sparkLife[i] -= dt;
                if (_sparkLife[i] <= 0f)
                {
                    _sparks[i].gameObject.SetActive(false);
                    continue;
                }
                _sparkVelocities[i].y -= 6.2f * dt;
                _sparkVelocities[i] *= 1f - 0.85f * dt;
                _sparks[i].localPosition += _sparkVelocities[i] * dt;
                _sparks[i].Rotate(new Vector3(540f, 410f, 320f) * dt, Space.Self);
            }
        }

        private void SpawnOneSpark()
        {
            for (int i = 0; i < _sparks.Length; i++)
            {
                if (_sparkLife[i] > 0f)
                    continue;
                _sparks[i].gameObject.SetActive(true);
                _sparks[i].localPosition = new Vector3(Random.Range(-0.28f, 0.28f), Random.Range(1.18f, 1.62f), 0.34f);
                _sparks[i].localRotation = Random.rotation;
                _sparkVelocities[i] = new Vector3(Random.Range(-2.2f, 2.2f), Random.Range(1.8f, 3.8f), Random.Range(0.9f, 2.4f));
                _sparkLife[i] = Random.Range(0.85f, 1.55f);
                return;
            }
        }

        private void ApplyReelUvs()
        {
            if (_reelMaterials == null)
                return;
            float vScale = VisibleSymbolWindow / SlotMachineRules.SymbolCount;
            for (int i = 0; i < 3; i++)
            {
                if (_reelMaterials[i] == null)
                    continue;
                float scroll = GetReelDisplayScroll(i);
                float vOffset = scroll - vScale * 0.5f;
                _reelMaterials[i].SetTextureScale("_BaseMap", new Vector2(1f, vScale));
                _reelMaterials[i].SetTextureOffset("_BaseMap", new Vector2(0f, vOffset));
            }
        }

        private void Build3DVisuals()
        {
            if (_visualRoot != null || _art == null)
                return;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null)
                return;

            _visualRoot = new GameObject("SlotLiveVisuals");
            _visualRoot.transform.SetParent(transform, false);

            // 1) 3개의 3D 회전 릴 창(SM_Casino_SlotMachine 릴 평면 z=0.2825 바로 앞 z=0.289).
            // 플레이어 시선(-Z) 기준 좌측=+X, 우측=-X — 1→2→3번 릴이 왼쪽에서 오른쪽 순으로 배치·정지한다.
            Texture2D strip = _art.GetReelStripTexture();
            _reelMaterials = new Material[3];
            float[] xPositions = { 0.172f, 0f, -0.172f };
            for (int i = 0; i < 3; i++)
            {
                GameObject reel = CreateQuad($"Reel_{i}", _visualRoot.transform, 0.158f, 0.32f);
                reel.transform.localPosition = new Vector3(xPositions[i], 1.22f, 0.289f);
                reel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                Material mat = new(lit);
                mat.SetTexture("_BaseMap", strip);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Smoothness", 0.55f);
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap", strip);
                mat.SetColor("_EmissionColor", new Color(0.26f, 0.24f, 0.20f));
                reel.GetComponent<MeshRenderer>().sharedMaterial = mat;
                _reelMaterials[i] = mat;
            }

            // 2) 중앙 당첨 페이라인 글로우 바.
            GameObject payline = CreateQuad("PaylineGlow", _visualRoot.transform, 0.54f, 0.014f);
            payline.transform.localPosition = new Vector3(0f, 1.22f, 0.293f);
            payline.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _paylineMaterial = new Material(lit);
            _paylineMaterial.EnableKeyword("_EMISSION");
            _paylineRenderer = payline.GetComponent<MeshRenderer>();
            _paylineRenderer.sharedMaterial = _paylineMaterial;
            _paylineRenderer.enabled = false;

            // 3) 우측 3D 클릭 가능 가동 레버(플레이어 우측 = 로컬 -X).
            var pivotObj = new GameObject("LeverPivot");
            pivotObj.transform.SetParent(_visualRoot.transform, false);
            pivotObj.transform.localPosition = new Vector3(-0.355f, 1.08f, 0.14f);
            _leverPivot = pivotObj.transform;

            _leverChromeMat = new Material(lit);
            _leverChromeMat.SetColor("_BaseColor", new Color(0.82f, 0.84f, 0.88f));
            _leverChromeMat.SetFloat("_Metallic", 0.9f);
            _leverChromeMat.SetFloat("_Smoothness", 0.85f);

            _leverKnobBaseColor = _tier == SlotMachineTier.Vip ? new Color(0.18f, 0.62f, 1f) : new Color(0.92f, 0.16f, 0.18f);
            _leverKnobMat = new Material(lit);
            _leverKnobMat.SetColor("_BaseColor", _leverKnobBaseColor);
            _leverKnobMat.SetFloat("_Smoothness", 0.9f);
            _leverKnobMat.EnableKeyword("_EMISSION");
            _leverKnobMat.SetColor("_EmissionColor", _leverKnobBaseColor * 0.35f);

            GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = "LeverMountHub";
            DestroyCollider(hub);
            hub.transform.SetParent(_leverPivot, false);
            hub.transform.localPosition = new Vector3(-0.028f, 0f, 0f);
            hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            hub.transform.localScale = new Vector3(0.068f, 0.036f, 0.068f);
            hub.GetComponent<MeshRenderer>().sharedMaterial = _leverChromeMat;

            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.name = "LeverShaft";
            DestroyCollider(shaft);
            shaft.transform.SetParent(_leverPivot, false);
            shaft.transform.localPosition = new Vector3(-0.052f, 0.19f, 0f);
            shaft.transform.localScale = new Vector3(0.022f, 0.19f, 0.022f);
            shaft.GetComponent<MeshRenderer>().sharedMaterial = _leverChromeMat;

            GameObject knob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            knob.name = "LeverKnob";
            DestroyCollider(knob);
            knob.transform.SetParent(_leverPivot, false);
            knob.transform.localPosition = new Vector3(-0.052f, 0.39f, 0f);
            knob.transform.localScale = new Vector3(0.078f, 0.078f, 0.078f);
            knob.GetComponent<MeshRenderer>().sharedMaterial = _leverKnobMat;

            // 레버 클릭 전용 트리거 히트박스(보행 충돌 없음).
            var leverHitObj = new GameObject("LeverHitbox");
            leverHitObj.transform.SetParent(_leverPivot, false);
            leverHitObj.transform.localPosition = new Vector3(-0.052f, 0.24f, 0f);
            BoxCollider leverBox = leverHitObj.AddComponent<BoxCollider>();
            leverBox.isTrigger = true;
            leverBox.size = new Vector3(0.14f, 0.44f, 0.16f);
            _leverHitbox = leverBox;

            // 4) 전면 데크 위 콘솔 플레이트(기존 장식 버튼 깔끔히 커버) + 클릭 가능 3D 물리 버튼 6종.
            // 플레이어 시선(-Z) 기준 좌측=+X, 우측=-X.
            GameObject deckPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deckPlate.name = "ControlDeckPlate";
            DestroyCollider(deckPlate);
            deckPlate.transform.SetParent(_visualRoot.transform, false);
            deckPlate.transform.localPosition = new Vector3(0f, 0.918f, 0.422f);
            deckPlate.transform.localScale = new Vector3(0.65f, 0.026f, 0.148f);
            var plateMat = new Material(lit);
            plateMat.SetColor("_BaseColor", new Color(0.06f, 0.06f, 0.09f));
            plateMat.SetFloat("_Metallic", 0.35f);
            plateMat.SetFloat("_Smoothness", 0.72f);
            deckPlate.GetComponent<MeshRenderer>().sharedMaterial = plateMat;
            _deckButtons.Add(new DeckButtonVisual { Kind = Slot3DControlKind.None, Index = -1, Mat = plateMat });

            BuildDeckButton(lit, Slot3DControlKind.BetButton, 0, new Vector3(0.245f, 0.938f, 0.422f), new Vector3(0.082f, 0.022f, 0.068f), new Color(0.20f, 0.44f, 0.76f));
            BuildDeckButton(lit, Slot3DControlKind.BetButton, 1, new Vector3(0.152f, 0.938f, 0.422f), new Vector3(0.082f, 0.022f, 0.068f), new Color(0.20f, 0.44f, 0.76f));
            BuildDeckButton(lit, Slot3DControlKind.BetButton, 2, new Vector3(0.059f, 0.938f, 0.422f), new Vector3(0.082f, 0.022f, 0.068f), new Color(0.20f, 0.44f, 0.76f));
            BuildDeckButton(lit, Slot3DControlKind.BetButton, 3, new Vector3(-0.034f, 0.938f, 0.422f), new Vector3(0.082f, 0.022f, 0.068f), new Color(0.20f, 0.44f, 0.76f));
            BuildDeckButton(lit, Slot3DControlKind.AutoButton, 0, new Vector3(-0.132f, 0.938f, 0.422f), new Vector3(0.084f, 0.022f, 0.068f), new Color(0.12f, 0.64f, 0.74f));
            BuildDeckButton(lit, Slot3DControlKind.SpinButton, 0, new Vector3(-0.242f, 0.942f, 0.422f), new Vector3(0.114f, 0.028f, 0.078f), new Color(0.95f, 0.72f, 0.16f));

            // 5) 상단 당첨 비콘 조명(평소 꺼둠).
            var lightObj = new GameObject("WinBeaconLight");
            lightObj.transform.SetParent(_visualRoot.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 1.85f, 0.42f);
            _winLight = lightObj.AddComponent<Light>();
            _winLight.type = LightType.Point;
            _winLight.range = 4.2f;
            _winLight.intensity = 2.5f;
            _winLight.shadows = LightShadows.None;
            _winLight.enabled = false;

            // 6) 3D 골드 코인 풀(HDR 골드 발광으로 블룸과 시너지).
            _coinMaterial = new Material(lit);
            _coinMaterial.SetColor("_BaseColor", new Color(1f, 0.84f, 0.22f));
            _coinMaterial.SetFloat("_Metallic", 0.92f);
            _coinMaterial.SetFloat("_Smoothness", 0.90f);
            _coinMaterial.EnableKeyword("_EMISSION");
            _coinMaterial.SetColor("_EmissionColor", new Color(1.15f, 0.82f, 0.14f));

            _coins = new Transform[CoinPoolSize];
            _coinVelocities = new Vector3[CoinPoolSize];
            _coinLife = new float[CoinPoolSize];
            for (int i = 0; i < CoinPoolSize; i++)
            {
                GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coin.name = $"Coin_{i}";
                DestroyCollider(coin);
                coin.transform.SetParent(_visualRoot.transform, false);
                coin.transform.localScale = new Vector3(0.048f, 0.0045f, 0.048f);
                coin.GetComponent<MeshRenderer>().sharedMaterial = _coinMaterial;
                coin.SetActive(false);
                _coins[i] = coin.transform;
            }

            // 7) 3D HDR 불꽃 / 콘페티 스파크 풀(URP 블룸으로 폭죽처럼 작렬).
            Color[] sparkPalette =
            {
                new(1f, 0.86f, 0.18f),
                new(0.28f, 1f, 0.74f),
                new(1f, 0.26f, 0.72f),
                new(0.32f, 0.82f, 1f),
            };
            _sparkMaterials = new Material[sparkPalette.Length];
            for (int m = 0; m < sparkPalette.Length; m++)
            {
                var sm = new Material(lit);
                sm.SetColor("_BaseColor", sparkPalette[m]);
                sm.SetFloat("_Smoothness", 0.9f);
                sm.EnableKeyword("_EMISSION");
                sm.SetColor("_EmissionColor", sparkPalette[m] * 3.8f);
                _sparkMaterials[m] = sm;
            }

            _sparks = new Transform[SparkPoolSize];
            _sparkVelocities = new Vector3[SparkPoolSize];
            _sparkLife = new float[SparkPoolSize];
            for (int i = 0; i < SparkPoolSize; i++)
            {
                GameObject sp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sp.name = $"Spark_{i}";
                DestroyCollider(sp);
                sp.transform.SetParent(_visualRoot.transform, false);
                sp.transform.localScale = (i % 2) == 0
                    ? new Vector3(0.016f, 0.042f, 0.016f)
                    : new Vector3(0.026f, 0.026f, 0.008f);
                sp.GetComponent<MeshRenderer>().sharedMaterial = _sparkMaterials[i % _sparkMaterials.Length];
                sp.SetActive(false);
                _sparks[i] = sp.transform;
            }
        }

        private void BuildDeckButton(Shader lit, Slot3DControlKind kind, int index, Vector3 localPos, Vector3 size, Color color)
        {
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cap.name = $"DeckBtn_{kind}_{index}";
            BoxCollider col = cap.GetComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(1.18f, 2.2f, 1.35f);
            cap.transform.SetParent(_visualRoot.transform, false);
            cap.transform.localPosition = localPos;
            cap.transform.localScale = size;

            var mat = new Material(lit);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.78f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 0.28f);
            cap.GetComponent<MeshRenderer>().sharedMaterial = mat;

            _deckButtons.Add(new DeckButtonVisual
            {
                Kind = kind,
                Index = index,
                Cap = cap.transform,
                Hitbox = col,
                Mat = mat,
                BaseColor = color,
                RestLocalPos = localPos,
            });
        }

        private void PlaySound(CasinoSfx sfx, float volume, float pitch)
        {
            if (_sound == null)
                return;
            bool isLocal = _manager != null && _manager.ActiveSlot == this;
            _sound.PlayAt(sfx, transform.TransformPoint(new Vector3(0f, 1.25f, 0.35f)), volume, pitch, isLocal ? 0.3f : 0.9f);
        }

        private static float SymbolCenterUv(int symbolIndex)
            => (symbolIndex + 0.5f) / SlotMachineRules.SymbolCount;

        private static float EaseSpin(float t, bool suspense)
        {
            t = Mathf.Clamp01(t);
            if (!suspense)
                return 1f - Mathf.Pow(1f - t, 2.35f);
            return 1f - Mathf.Pow(1f - t, 3.6f);
        }

        private GameObject CreateQuad(string name, Transform parent, float width, float height)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.vertices = new[]
            {
                new Vector3(-hw, -hh, 0f),
                new Vector3(hw, -hh, 0f),
                new Vector3(hw, hh, 0f),
                new Vector3(-hw, hh, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;
            _runtimeMeshes.Add(mesh);
            return go;
        }

        private static void DestroyCollider(GameObject go)
        {
            if (go.TryGetComponent(out Collider col))
            {
                if (Application.isPlaying)
                    Destroy(col);
                else
                    DestroyImmediate(col);
            }
        }

        private static void DestroyRuntime(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
