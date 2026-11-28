using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>카지노 당첨·연출 강도 단계(소당첨 → 일반 승리 180° 뒤집기 → 대승 폭주 → 잭팟/내추럴 블랙잭 갓모드).</summary>
    public enum CasinoWinIntensity : byte
    {
        None = 0,
        Small = 1,
        Medium = 2,
        Big = 3,
        Jackpot = 4,
    }

    /// <summary>화면 컷인 타이포그래피·스피드 슬래시 오버레이에 전달되는 1회성 연출 페이로드.</summary>
    public readonly struct CasinoCutInData
    {
        public readonly CasinoWinIntensity Intensity;
        public readonly string Headline;
        public readonly string Subtitle;
        public readonly int Payout;
        public readonly int Multiplier;
        public readonly Color AccentColor;
        public readonly float Duration;
        public readonly bool IsLoss;

        public CasinoCutInData(
            CasinoWinIntensity intensity,
            string headline,
            string subtitle,
            int payout,
            int multiplier,
            Color accentColor,
            float duration,
            bool isLoss = false)
        {
            Intensity = intensity;
            Headline = headline ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            Payout = payout;
            Multiplier = multiplier;
            AccentColor = accentColor;
            Duration = duration;
            IsLoss = isLoss;
        }
    }

    /// <summary>
    /// 카지노(슬롯머신·블랙잭) 전용 극한 도파민 연출 디렉터.
    /// <para>
    /// 1) 씬의 <c>PP_CasinoLobby</c> 에셋을 절대 변조하지 않고 런타임 전용 글로벌 URP <see cref="Volume"/>(priority 50)으로
    ///    서스펜스·당첨·버스트 순간마다 <see cref="Bloom"/>·<see cref="ChromaticAberration"/>·<see cref="LensDistortion"/>·
    ///    <see cref="Vignette"/>·<see cref="ColorAdjustments"/> 를 과감하게 폭주시킨다.
    /// 2) 1인칭 착석 카메라에 타격감 펀치(FOV 킥·트라우마 쉐이크·히트프리즈)와 함께
    ///    당첨 시 실제 <b>180° 완전 화면 뒤집기 / 360°~1080° 배럴롤</b>을 구동한다.
    /// 3) 멀티플레이어 안전을 위해 <c>Time.timeScale</c> 은 절대 변경하지 않고 로컬 시각 연출만 처리한다.
    /// </para>
    /// </summary>
    public sealed class CasinoJuiceDirector : IDisposable
    {
        private const float VolumePriority = 50f;

        private readonly CasinoSoundBank _sound;
        private readonly GameObject _volumeObject;
        private readonly Volume _volume;
        private readonly VolumeProfile _profile;
        private readonly Bloom _bloom;
        private readonly Vignette _vignette;
        private readonly ChromaticAberration _chromatic;
        private readonly LensDistortion _lens;
        private readonly ColorAdjustments _colorAdj;

        private bool _disposed;

        // ── 타격감 쉐이크 · 임팩트 · 스프링 상태 ──
        private float _trauma;
        private float _shakeSeed;
        private float _impactPitch;
        private float _impactPitchVel;
        private float _impactYaw;
        private float _impactYawVel;
        private float _impactRoll;
        private float _impactRollVel;
        private float _impactFov;
        private float _impactFovVel;
        private Vector3 _impactPos;
        private Vector3 _impactPosVel;
        private float _impactBloom;
        private float _impactChromatic;
        private float _impactExposure;
        private float _impactLens;
        private float _hitFreezeRemaining;

        // ── 서스펜스 / 긴장감 상태 ──
        private float _tensionInput;
        private float _tensionSmooth;
        private string _tensionLabel = string.Empty;
        private float _heartbeatCooldown;
        private float _heartbeatPulse;

        // ── 승리 / 잭팟 폭주 상태 ──
        private bool _celebActive;
        private CasinoWinIntensity _celebTier;
        private float _celebElapsed;
        private float _celebDuration;
        private float _celebNextWaveAt;
        private Color _celebAccent = new(1f, 0.82f, 0.22f, 1f);

        // ── 패배 / 버스트 / 아깝다 슬램 상태 ──
        private float _lossRemaining;
        private float _lossDuration;

        // ── 화면 플래시 · 테두리 스트로브 ──
        private Color _flashColor = Color.white;
        private float _flashAlpha;

        public Vector3 CameraPosOffset { get; private set; }
        public Quaternion CameraRotOffset { get; private set; } = Quaternion.identity;
        public float CurrentRollDegrees { get; private set; }
        public float FovOffset { get; private set; }
        public bool IsScreenFlipped => Mathf.Abs(Mathf.DeltaAngle(CurrentRollDegrees, 180f)) < 75f;
        public float Trauma => _trauma;
        public float TensionLevel => _tensionSmooth;
        public string TensionLabel => _tensionSmooth > 0.08f ? _tensionLabel : string.Empty;
        public float HeartbeatPulse => _heartbeatPulse;
        public Color ScreenFlashColor => _flashColor;
        public float ScreenFlashAlpha => _flashAlpha;
        public Color EdgeStrobeColor { get; private set; } = Color.clear;
        public float EdgeStrobeAlpha { get; private set; }
        public bool IsCelebrating => _celebActive;
        public CasinoWinIntensity ActiveCelebrationTier => _celebActive ? _celebTier : CasinoWinIntensity.None;
        public bool IsVisualFrozen => _hitFreezeRemaining > 0f;
        public float VolumeWeight => _volume != null && _volume.enabled ? _volume.weight : 0f;
        public float ActiveBloomIntensity => _bloom != null ? _bloom.intensity.value : 0f;

        public event Action<CasinoCutInData> CutInTriggered;
        public event Action<int, Color> ConfettiBurstRequested;

        public CasinoJuiceDirector(Transform parent, CasinoSoundBank sound)
        {
            _sound = sound;
            _shakeSeed = UnityEngine.Random.Range(1f, 100f);

            _volumeObject = new GameObject("CasinoJuicePostVolume");
            if (parent != null)
                _volumeObject.transform.SetParent(parent, false);

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "CasinoJuiceRuntimeProfile";

            _bloom = _profile.Add<Bloom>(false);
            _bloom.active = true;
            _bloom.threshold.overrideState = true;
            _bloom.intensity.overrideState = true;
            _bloom.scatter.overrideState = true;
            _bloom.clamp.overrideState = true;
            _bloom.tint.overrideState = true;
            _bloom.threshold.value = 1f;
            _bloom.intensity.value = 0.75f;
            _bloom.scatter.value = 0.62f;
            _bloom.clamp.value = 6f;
            _bloom.tint.value = new Color(1f, 0.90f, 0.80f, 1f);

            _vignette = _profile.Add<Vignette>(false);
            _vignette.active = true;
            _vignette.color.overrideState = true;
            _vignette.intensity.overrideState = true;
            _vignette.smoothness.overrideState = true;
            _vignette.color.value = new Color(0.05f, 0.01f, 0.01f, 1f);
            _vignette.intensity.value = 0.24f;
            _vignette.smoothness.value = 0.45f;

            _chromatic = _profile.Add<ChromaticAberration>(false);
            _chromatic.active = true;
            _chromatic.intensity.overrideState = true;
            _chromatic.intensity.value = 0f;

            _lens = _profile.Add<LensDistortion>(false);
            _lens.active = true;
            _lens.intensity.overrideState = true;
            _lens.scale.overrideState = true;
            _lens.intensity.value = 0f;
            _lens.scale.value = 1f;

            _colorAdj = _profile.Add<ColorAdjustments>(false);
            _colorAdj.active = true;
            _colorAdj.postExposure.overrideState = true;
            _colorAdj.contrast.overrideState = true;
            _colorAdj.saturation.overrideState = true;
            _colorAdj.hueShift.overrideState = true;
            _colorAdj.colorFilter.overrideState = true;
            _colorAdj.postExposure.value = 0f;
            _colorAdj.contrast.value = 0f;
            _colorAdj.saturation.value = 0f;
            _colorAdj.hueShift.value = 0f;
            _colorAdj.colorFilter.value = Color.white;

            _volume = _volumeObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = VolumePriority;
            _volume.sharedProfile = _profile;
            _volume.weight = 0f;
            _volume.enabled = false;
        }

        /// <summary>레버 당김·릴 정지·카드 슬랩·더블다운 등 즉각적 타격감 펀치를 발동한다.</summary>
        public void TriggerImpact(
            float strength,
            float fovKick = -3.2f,
            float rollKick = 0f,
            float bloomKick = 0.9f,
            float chromaticKick = 0.18f,
            Color? flashColor = null,
            float flashAlpha = 0f,
            float pitchKick = 0f)
        {
            if (_disposed)
                return;

            float s = Mathf.Clamp01(strength);
            _trauma = Mathf.Clamp01(_trauma + s * 0.62f);
            _impactFovVel += fovKick * 15f;
            _impactRollVel += rollKick * 18f;
            _impactPitchVel += (pitchKick != 0f ? pitchKick : -s * 2.8f) * 18f;
            _impactYawVel += UnityEngine.Random.Range(-1f, 1f) * s * 28f;
            _impactPosVel += new Vector3(
                UnityEngine.Random.Range(-0.015f, 0.015f) * s,
                -0.018f * s,
                -0.055f * s) * 14f;

            _impactBloom = Mathf.Max(_impactBloom, bloomKick);
            _impactChromatic = Mathf.Max(_impactChromatic, chromaticKick);
            _impactLens = Mathf.Abs(fovKick) > 4f ? Mathf.Clamp(-s * 0.22f, -0.32f, 0.32f) : _impactLens;
            _impactExposure = Mathf.Max(_impactExposure, s * 0.45f);

            if (flashColor.HasValue && flashAlpha > 0.01f)
                TriggerFlash(flashColor.Value, flashAlpha);
        }

        /// <summary>
        /// 슬롯 3번 릴 서스펜스·블랙잭 딜러 드로우 등 긴장되는 순간 매 프레임 호출한다.
        /// 호출이 끊기면 다음 프레임부터 자연 감쇠한다.
        /// </summary>
        public void SetTension(float level, string label = null)
        {
            if (_disposed)
                return;
            float clamped = Mathf.Clamp01(level);
            if (clamped > _tensionInput)
                _tensionInput = clamped;
            if (!string.IsNullOrEmpty(label))
                _tensionLabel = label;
        }

        /// <summary>소당첨 ~ 잭팟/내추럴 블랙잭의 극한 화면 뒤집기·블룸·색수차·컷인 폭주를 발동한다.</summary>
        public void TriggerWinCelebration(
            CasinoWinIntensity intensity,
            string headline,
            string subtitle,
            int payout,
            int multiplier = 0)
        {
            if (_disposed || intensity == CasinoWinIntensity.None)
                return;

            _tensionInput = 0f;
            _tensionSmooth = 0f;
            _lossRemaining = 0f;

            _celebActive = true;
            _celebTier = intensity;
            _celebElapsed = 0f;

            switch (intensity)
            {
                case CasinoWinIntensity.Small:
                    _celebDuration = 1.15f;
                    _celebAccent = new Color(0.33f, 0.92f, 0.72f, 1f);
                    _trauma = Mathf.Clamp01(_trauma + 0.55f);
                    _impactFovVel += -85f;
                    _impactBloom = 1.5f;
                    _impactChromatic = 0.45f;
                    _impactExposure = 0.32f;
                    TriggerFlash(new Color(0.75f, 1f, 0.90f, 1f), 0.24f);
                    ConfettiBurstRequested?.Invoke(14, _celebAccent);
                    _celebNextWaveAt = 99f;
                    break;

                case CasinoWinIntensity.Medium:
                    _celebDuration = 1.95f;
                    _celebAccent = new Color(0.36f, 0.96f, 0.74f, 1f);
                    _hitFreezeRemaining = 0.055f;
                    _trauma = Mathf.Clamp01(_trauma + 0.85f);
                    _impactFovVel += -135f;
                    _impactBloom = 2.4f;
                    _impactChromatic = 0.78f;
                    _impactExposure = 0.55f;
                    _impactLens = -0.30f;
                    TriggerFlash(new Color(0.88f, 1f, 0.82f, 1f), 0.42f);
                    ConfettiBurstRequested?.Invoke(24, _celebAccent);
                    _celebNextWaveAt = 0.55f;
                    break;

                case CasinoWinIntensity.Big:
                    _celebDuration = 2.75f;
                    _celebAccent = new Color(1f, 0.80f, 0.22f, 1f);
                    _hitFreezeRemaining = 0.085f;
                    _trauma = 1f;
                    _impactFovVel += -175f;
                    _impactBloom = 3.2f;
                    _impactChromatic = 0.92f;
                    _impactExposure = 0.72f;
                    _impactLens = -0.36f;
                    TriggerFlash(new Color(1f, 0.95f, 0.72f, 1f), 0.56f);
                    ConfettiBurstRequested?.Invoke(32, _celebAccent);
                    _celebNextWaveAt = 0.48f;
                    break;

                case CasinoWinIntensity.Jackpot:
                    _celebDuration = 3.85f;
                    _celebAccent = new Color(1f, 0.86f, 0.18f, 1f);
                    _hitFreezeRemaining = 0.115f;
                    _trauma = 1f;
                    _impactFovVel += -215f;
                    _impactBloom = 4.0f;
                    _impactChromatic = 1f;
                    _impactExposure = 0.90f;
                    _impactLens = -0.42f;
                    TriggerFlash(Color.white, 0.68f);
                    ConfettiBurstRequested?.Invoke(36, _celebAccent);
                    _celebNextWaveAt = 0.42f;
                    break;
            }

            CutInTriggered?.Invoke(new CasinoCutInData(
                intensity, headline, subtitle, payout, multiplier, _celebAccent, _celebDuration, isLoss: false));
        }

        /// <summary>버스트·패배·서스펜스 빗나감 시 묵직한 크림슨 비네트 + 탈색 + 하향 슬램을 발동한다.</summary>
        public void TriggerLossSlam(string headline, string subtitle = "")
        {
            if (_disposed)
                return;

            _tensionInput = 0f;
            _tensionSmooth = 0f;
            _celebActive = false;

            _lossDuration = 1.15f;
            _lossRemaining = _lossDuration;
            _trauma = Mathf.Clamp01(_trauma + 0.72f);
            _impactPitchVel += 125f;
            _impactRollVel += -135f;
            _impactFovVel += 95f;
            _impactChromatic = 0.72f;
            _impactLens = -0.24f;
            _impactExposure = -0.35f;
            TriggerFlash(new Color(0.95f, 0.12f, 0.14f, 1f), 0.42f);

            CutInTriggered?.Invoke(new CasinoCutInData(
                CasinoWinIntensity.None,
                headline,
                subtitle,
                0,
                0,
                new Color(0.95f, 0.28f, 0.28f, 1f),
                _lossDuration,
                isLoss: true));
        }

        /// <summary>짧은 액션 강조 컷인(예: DOUBLE DOWN!!)을 승리 폭주 없이 표시한다.</summary>
        public void TriggerActionCallout(string headline, string subtitle, Color accentColor, float duration = 0.9f)
        {
            if (_disposed)
                return;
            CutInTriggered?.Invoke(new CasinoCutInData(
                CasinoWinIntensity.Small, headline, subtitle, 0, 0, accentColor, duration, isLoss: false));
        }

        /// <summary>새 스핀/새 라운드 시작 시 잔여 축하 뒤집기만 빠르게 정리한다.</summary>
        public void SoftClearCelebration()
        {
            _celebActive = false;
            _lossRemaining = 0f;
            _hitFreezeRemaining = 0f;
            _tensionInput = 0f;
        }

        /// <summary>자리 이탈·세션 종료 시 카메라 롤·FOV·URP Volume 을 즉시 0으로 복구한다.</summary>
        public void ResetImmediate()
        {
            _trauma = 0f;
            _impactPitch = 0f;
            _impactPitchVel = 0f;
            _impactYaw = 0f;
            _impactYawVel = 0f;
            _impactRoll = 0f;
            _impactRollVel = 0f;
            _impactFov = 0f;
            _impactFovVel = 0f;
            _impactPos = Vector3.zero;
            _impactPosVel = Vector3.zero;
            _impactBloom = 0f;
            _impactChromatic = 0f;
            _impactExposure = 0f;
            _impactLens = 0f;
            _hitFreezeRemaining = 0f;

            _tensionInput = 0f;
            _tensionSmooth = 0f;
            _tensionLabel = string.Empty;
            _heartbeatCooldown = 0f;
            _heartbeatPulse = 0f;

            _celebActive = false;
            _celebElapsed = 0f;
            _celebDuration = 0f;
            _lossRemaining = 0f;
            _flashAlpha = 0f;

            CameraPosOffset = Vector3.zero;
            CameraRotOffset = Quaternion.identity;
            CurrentRollDegrees = 0f;
            FovOffset = 0f;
            EdgeStrobeColor = Color.clear;
            EdgeStrobeAlpha = 0f;

            if (_volume != null)
            {
                _volume.weight = 0f;
                _volume.enabled = false;
            }
        }

        public void Tick(float dt, bool isSeated)
        {
            if (_disposed)
                return;

            if (!isSeated)
            {
                if (_volume != null && _volume.enabled)
                    ResetImmediate();
                return;
            }

            dt = Mathf.Clamp(dt, 0f, 0.05f);
            float now = Time.unscaledTime;

            // 1) 로컬 히트-프리즈(Time.timeScale 무변경 · 멀티플레이어 100% 안전).
            if (_hitFreezeRemaining > 0f)
            {
                _hitFreezeRemaining = Mathf.Max(0f, _hitFreezeRemaining - dt);
                _flashAlpha = Mathf.Max(0f, _flashAlpha - dt * 1.4f);
                ApplyFrozenVisuals();
                _tensionInput = 0f;
                return;
            }

            // 2) 서스펜스 긴장감 스무딩 + 심박 가속 펄스.
            float targetTension = _celebActive ? 0f : _tensionInput;
            _tensionInput = 0f;
            float tensionRate = targetTension > _tensionSmooth ? 5.5f : 7.5f;
            _tensionSmooth = Mathf.MoveTowards(_tensionSmooth, targetTension, dt * tensionRate);
            _heartbeatPulse = Mathf.MoveTowards(_heartbeatPulse, 0f, dt * 4.8f);

            if (_tensionSmooth > 0.18f)
            {
                _heartbeatCooldown -= dt;
                if (_heartbeatCooldown <= 0f)
                {
                    _heartbeatCooldown = Mathf.Lerp(0.50f, 0.21f, _tensionSmooth);
                    _heartbeatPulse = 1f;
                    _impactFovVel += -26f * (0.45f + _tensionSmooth * 0.75f);
                    _trauma = Mathf.Clamp01(_trauma + 0.14f * _tensionSmooth);
                    _sound?.Play2D(CasinoSfx.Heartbeat, 0.42f + 0.45f * _tensionSmooth, 0.92f + _tensionSmooth * 0.24f);
                }
            }
            else
            {
                _heartbeatCooldown = 0.08f;
            }

            // 3) 승리 / 잭팟 폭주 타임라인 진행.
            float celebRoll = 0f;
            float celebFov = 0f;
            float celebIntensity = 0f;
            float celebStrobe = 0f;
            if (_celebActive)
            {
                _celebElapsed += dt;
                if (_celebElapsed >= _celebDuration)
                {
                    _celebActive = false;
                }
                else
                {
                    float norm = Mathf.Clamp01(_celebElapsed / Mathf.Max(0.01f, _celebDuration));
                    celebIntensity = ComputeCelebrationEnvelope(_celebTier, norm);
                    celebRoll = ComputeCelebrationRoll(_celebTier, _celebElapsed, _celebDuration);
                    celebFov = ComputeCelebrationFov(_celebTier, _celebElapsed, _celebDuration);

                    float strobeHz = _celebTier == CasinoWinIntensity.Jackpot ? 18f
                        : _celebTier == CasinoWinIntensity.Big ? 13f : 9f;
                    celebStrobe = 0.5f + 0.5f * Mathf.Sin(_celebElapsed * strobeHz);

                    // Big / Jackpot 도중 추가 콘페티·비트 트라우마 웨이브 발사!
                    if (_celebElapsed >= _celebNextWaveAt && norm < 0.74f)
                    {
                        float interval = _celebTier == CasinoWinIntensity.Jackpot ? 0.44f : 0.58f;
                        _celebNextWaveAt = _celebElapsed + interval;
                        int count = _celebTier == CasinoWinIntensity.Jackpot ? 24 : 16;
                        Color waveCol = _celebTier == CasinoWinIntensity.Jackpot
                            ? Color.HSVToRGB((now * 0.85f) % 1f, 0.82f, 1f)
                            : _celebAccent;
                        ConfettiBurstRequested?.Invoke(count, waveCol);
                        _trauma = Mathf.Clamp01(_trauma + (_celebTier == CasinoWinIntensity.Jackpot ? 0.52f : 0.34f));
                        _impactFovVel += _celebTier == CasinoWinIntensity.Jackpot ? -75f : -45f;
                        TriggerFlash(waveCol, _celebTier == CasinoWinIntensity.Jackpot ? 0.34f : 0.20f);
                    }
                }
            }

            // 4) 패배 / 버스트 잔여 감쇠.
            float lossIntensity = 0f;
            if (_lossRemaining > 0f)
            {
                _lossRemaining = Mathf.Max(0f, _lossRemaining - dt);
                lossIntensity = _lossDuration > 0.001f ? _lossRemaining / _lossDuration : 0f;
            }

            // 5) 스프링 감쇠 · 트라우마 쉐이크 갱신.
            StepSpring(ref _impactPitch, ref _impactPitchVel, 145f, 15f, dt);
            StepSpring(ref _impactYaw, ref _impactYawVel, 145f, 15f, dt);
            StepSpring(ref _impactRoll, ref _impactRollVel, 125f, 13f, dt);
            StepSpring(ref _impactFov, ref _impactFovVel, 130f, 14f, dt);
            StepSpring(ref _impactPos, ref _impactPosVel, 165f, 16f, dt);

            _trauma = Mathf.Max(0f, _trauma - dt * (_celebActive ? 0.85f : 1.75f));
            _impactBloom = Mathf.Max(0f, _impactBloom - dt * 5.2f);
            _impactChromatic = Mathf.Max(0f, _impactChromatic - dt * 2.4f);
            _impactExposure = Mathf.MoveTowards(_impactExposure, 0f, dt * 4.5f);
            _impactLens = Mathf.MoveTowards(_impactLens, 0f, dt * 2.1f);
            _flashAlpha = Mathf.Max(0f, _flashAlpha - dt * 3.1f);

            // 6) 최종 카메라 위치·회전(화면 뒤집기 포함)·FOV 합성.
            float shakeMag = _trauma * _trauma;
            float tensionJitter = _tensionSmooth * _tensionSmooth * 0.28f;
            float totalShake = Mathf.Clamp01(shakeMag + tensionJitter);
            float tNoise = now * 31f + _shakeSeed;

            float sx = (Mathf.PerlinNoise(tNoise, 1.3f) * 2f - 1f) * totalShake;
            float sy = (Mathf.PerlinNoise(2.7f, tNoise) * 2f - 1f) * totalShake;
            float sr = (Mathf.PerlinNoise(tNoise * 0.85f, 7.1f) * 2f - 1f) * totalShake;

            float tensionTilt = _tensionSmooth > 0.05f
                ? Mathf.Sin(now * (4.5f + _tensionSmooth * 6f)) * (3.6f * _tensionSmooth)
                : 0f;
            float tensionFov = -_tensionSmooth * 8.5f - _heartbeatPulse * 1.4f;

            float finalPitch = _impactPitch + sy * 4.2f + (lossIntensity > 0f ? lossIntensity * 4.5f : 0f);
            float finalYaw = _impactYaw + sx * 4.2f;
            float finalRoll = celebRoll + _impactRoll + tensionTilt + sr * 5.2f;

            CurrentRollDegrees = finalRoll;
            CameraPosOffset = _impactPos + new Vector3(sx * 0.028f, sy * 0.024f, -totalShake * 0.022f);
            CameraRotOffset = Quaternion.Euler(finalPitch, finalYaw, finalRoll);
            FovOffset = Mathf.Clamp(_impactFov + tensionFov + celebFov, -18f, 18f);

            // 7) URP 포스트프로세싱(Bloom · ChromaticAberration · LensDistortion · Vignette · ColorAdjustments) 합성.
            UpdatePostProcessing(now, celebIntensity, celebStrobe, lossIntensity);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            ResetImmediate();
            DestroyRuntime(_profile);
            DestroyRuntime(_volumeObject);
        }

        private void TriggerFlash(Color color, float alpha)
        {
            _flashColor = color;
            _flashAlpha = Mathf.Max(_flashAlpha, Mathf.Clamp01(alpha));
        }

        private void ApplyFrozenVisuals()
        {
            float freezeRoll = _celebTier == CasinoWinIntensity.Jackpot ? -11f : -6.5f;
            CurrentRollDegrees = freezeRoll;
            CameraPosOffset = new Vector3(0f, 0f, -0.04f);
            CameraRotOffset = Quaternion.Euler(-3f, 0f, freezeRoll);
            FovOffset = _celebTier == CasinoWinIntensity.Jackpot ? -13f : -8.5f;

            UpdatePostProcessing(Time.unscaledTime, 1f, 1f, 0f);
        }

        private void UpdatePostProcessing(float now, float celebIntensity, float celebStrobe, float lossIntensity)
        {
            if (_volume == null || _bloom == null || _vignette == null || _chromatic == null || _lens == null || _colorAdj == null)
                return;

            float impactEnergy = Mathf.Clamp01(Mathf.Max(
                _impactBloom * 0.35f,
                Mathf.Max(_impactChromatic, Mathf.Abs(_impactExposure))));
            float desiredWeight = Mathf.Clamp01(Mathf.Max(
                Mathf.Max(_tensionSmooth * 1.15f, celebIntensity),
                Mathf.Max(lossIntensity, impactEnergy)));

            if (desiredWeight <= 0.004f)
            {
                _volume.weight = 0f;
                _volume.enabled = false;
                EdgeStrobeAlpha = 0f;
                EdgeStrobeColor = Color.clear;
                return;
            }

            _volume.enabled = true;
            _volume.weight = desiredWeight;

            // ── Bloom (톤매핑 없는 URP 파이프라인에 맞춰 threshold ≥ 0.62 · clamp 6 으로 하이라이트만 강렬하게 폭발!) ──
            float targetBloom = 0.75f + _impactBloom * 0.65f;
            float targetThreshold = 0.98f;
            float targetScatter = 0.62f;
            Color targetBloomTint = new(1f, 0.90f, 0.80f, 1f);

            if (_tensionSmooth > 0.01f)
            {
                targetBloom = Mathf.Max(targetBloom, 0.75f + _tensionSmooth * 2.15f + _heartbeatPulse * 0.85f);
                targetThreshold = Mathf.Min(targetThreshold, Mathf.Lerp(0.95f, 0.70f, _tensionSmooth));
                targetScatter = Mathf.Max(targetScatter, Mathf.Lerp(0.62f, 0.78f, _tensionSmooth));
                targetBloomTint = Color.Lerp(targetBloomTint, new Color(1f, 0.56f, 0.22f, 1f), _tensionSmooth);
            }

            if (celebIntensity > 0.01f)
            {
                float peakBloom = _celebTier switch
                {
                    CasinoWinIntensity.Jackpot => 4.2f,
                    CasinoWinIntensity.Big => 3.4f,
                    CasinoWinIntensity.Medium => 2.6f,
                    _ => 1.9f,
                };
                float peakThresh = _celebTier switch
                {
                    CasinoWinIntensity.Jackpot => 0.62f,
                    CasinoWinIntensity.Big => 0.68f,
                    CasinoWinIntensity.Medium => 0.74f,
                    _ => 0.80f,
                };
                targetBloom = Mathf.Max(targetBloom, Mathf.Lerp(0.75f, peakBloom * (0.78f + 0.26f * celebStrobe), celebIntensity));
                targetThreshold = Mathf.Min(targetThreshold, Mathf.Lerp(0.96f, peakThresh, celebIntensity));
                targetScatter = Mathf.Max(targetScatter, Mathf.Lerp(0.62f, 0.80f, celebIntensity));
                Color feverTint = _celebTier == CasinoWinIntensity.Jackpot
                    ? Color.HSVToRGB((now * 0.65f) % 1f, 0.36f, 1f)
                    : Color.Lerp(new Color(1f, 0.90f, 0.52f, 1f), _celebAccent, celebStrobe * 0.45f);
                targetBloomTint = Color.Lerp(targetBloomTint, feverTint, celebIntensity);
            }

            _bloom.threshold.value = targetThreshold;
            _bloom.intensity.value = targetBloom;
            _bloom.scatter.value = targetScatter;
            _bloom.tint.value = targetBloomTint;

            // ── Vignette (어두운 고채도 톤으로 화면 가장자리를 죄어 블룸 대비를 극대화) ──
            float vigIntensity = 0.24f;
            Color vigColor = new(0.05f, 0.01f, 0.01f, 1f);
            if (_tensionSmooth > 0.01f)
            {
                vigIntensity = Mathf.Max(vigIntensity, Mathf.Lerp(0.24f, 0.56f, _tensionSmooth) + _heartbeatPulse * 0.08f);
                vigColor = Color.Lerp(vigColor, new Color(0.24f, 0.03f, 0.02f, 1f), _tensionSmooth);
            }
            if (celebIntensity > 0.01f)
            {
                float cVig = 0.26f + celebIntensity * (0.18f + 0.10f * celebStrobe);
                vigIntensity = Mathf.Max(vigIntensity, cVig);
                Color cCol = _celebTier == CasinoWinIntensity.Jackpot
                    ? Color.HSVToRGB((now * 0.85f + 0.12f) % 1f, 0.88f, 0.22f)
                    : new Color(_celebAccent.r * 0.18f, _celebAccent.g * 0.18f, _celebAccent.b * 0.18f, 1f);
                cCol.a = 1f;
                vigColor = Color.Lerp(vigColor, cCol, celebIntensity);
            }
            if (lossIntensity > 0.01f)
            {
                vigIntensity = Mathf.Max(vigIntensity, Mathf.Lerp(0.24f, 0.66f, lossIntensity));
                vigColor = Color.Lerp(vigColor, new Color(0.38f, 0.02f, 0.02f, 1f), lossIntensity);
            }
            _vignette.intensity.value = Mathf.Clamp01(vigIntensity);
            _vignette.color.value = vigColor;
            _vignette.smoothness.value = Mathf.Lerp(0.45f, 0.34f, Mathf.Max(_tensionSmooth, lossIntensity));

            // ── Chromatic Aberration ──
            float chroma = _impactChromatic;
            if (_tensionSmooth > 0.01f)
                chroma = Mathf.Max(chroma, _tensionSmooth * 0.44f + _heartbeatPulse * 0.22f);
            if (celebIntensity > 0.01f)
            {
                float peakCa = _celebTier >= CasinoWinIntensity.Big ? 0.96f : (_celebTier == CasinoWinIntensity.Medium ? 0.78f : 0.42f);
                chroma = Mathf.Max(chroma, peakCa * celebIntensity * (0.55f + 0.45f * celebStrobe));
            }
            if (lossIntensity > 0.01f)
                chroma = Mathf.Max(chroma, lossIntensity * 0.65f);
            _chromatic.intensity.value = Mathf.Clamp01(chroma);

            // ── Lens Distortion ──
            float lensVal = _impactLens;
            if (_tensionSmooth > 0.01f)
                lensVal += -_tensionSmooth * 0.24f - _heartbeatPulse * 0.07f;
            if (celebIntensity > 0.01f)
            {
                float wave = Mathf.Sin(_celebElapsed * (_celebTier == CasinoWinIntensity.Jackpot ? 16f : 11f));
                float amp = _celebTier == CasinoWinIntensity.Jackpot ? 0.30f
                    : _celebTier == CasinoWinIntensity.Big ? 0.24f
                    : _celebTier == CasinoWinIntensity.Medium ? 0.18f : 0.10f;
                lensVal += wave * amp * celebIntensity;
            }
            if (lossIntensity > 0.01f)
                lensVal -= lossIntensity * 0.18f;
            lensVal = Mathf.Clamp(lensVal, -0.42f, 0.34f);
            _lens.intensity.value = lensVal;
            _lens.scale.value = 1f + Mathf.Abs(lensVal) * 0.24f;

            // ── Color Adjustments ──
            float exposure = _impactExposure;
            float contrast = 0f;
            float saturation = 0f;
            float hue = 0f;
            Color filter = Color.white;

            if (_tensionSmooth > 0.01f)
            {
                exposure += _tensionSmooth * 0.08f + _heartbeatPulse * 0.14f;
                contrast += _tensionSmooth * 24f;
                saturation += _tensionSmooth * 24f;
                filter = Color.Lerp(filter, new Color(1f, 0.90f, 0.80f, 1f), _tensionSmooth * 0.48f);
            }
            if (celebIntensity > 0.01f)
            {
                float peakSat = _celebTier == CasinoWinIntensity.Jackpot ? 54f
                    : _celebTier == CasinoWinIntensity.Big ? 42f
                    : _celebTier == CasinoWinIntensity.Medium ? 30f : 18f;
                exposure += celebIntensity * (0.10f + 0.16f * celebStrobe);
                contrast += celebIntensity * 28f;
                saturation += celebIntensity * peakSat;
                if (_celebTier == CasinoWinIntensity.Jackpot)
                    hue = Mathf.Sin(now * 12f) * 18f * celebIntensity;
                else if (_celebTier == CasinoWinIntensity.Big)
                    hue = Mathf.Sin(now * 8f) * 8f * celebIntensity;
                Color tintFilter = Color.Lerp(Color.white, new Color(1f, 0.97f, 0.88f, 1f), celebStrobe * 0.45f);
                filter = Color.Lerp(filter, tintFilter, celebIntensity);
            }
            if (lossIntensity > 0.01f)
            {
                exposure -= lossIntensity * 0.32f;
                contrast += lossIntensity * 26f;
                saturation -= lossIntensity * 68f;
                filter = Color.Lerp(filter, new Color(1f, 0.72f, 0.72f, 1f), lossIntensity);
            }

            _colorAdj.postExposure.value = Mathf.Clamp(exposure, -1.2f, 1.05f);
            _colorAdj.contrast.value = Mathf.Clamp(contrast, -30f, 45f);
            _colorAdj.saturation.value = Mathf.Clamp(saturation, -80f, 65f);
            _colorAdj.hueShift.value = Mathf.Clamp(hue, -32f, 32f);
            _colorAdj.colorFilter.value = filter;

            // ── 화면 테두리 스트로브 정보(UI 오버레이용) ──
            if (celebIntensity > 0.01f)
            {
                EdgeStrobeColor = _celebTier == CasinoWinIntensity.Jackpot
                    ? Color.HSVToRGB((now * 1.15f) % 1f, 0.85f, 1f)
                    : _celebAccent;
                EdgeStrobeAlpha = celebIntensity * (0.42f + 0.58f * celebStrobe);
            }
            else if (lossIntensity > 0.01f)
            {
                EdgeStrobeColor = new Color(0.95f, 0.16f, 0.18f, 1f);
                EdgeStrobeAlpha = lossIntensity * 0.78f;
            }
            else if (_tensionSmooth > 0.05f)
            {
                EdgeStrobeColor = Color.Lerp(new Color(1f, 0.62f, 0.16f, 1f), new Color(1f, 0.24f, 0.16f, 1f), _tensionSmooth);
                EdgeStrobeAlpha = _tensionSmooth * (0.35f + 0.50f * _heartbeatPulse);
            }
            else
            {
                EdgeStrobeAlpha = 0f;
                EdgeStrobeColor = Color.clear;
            }
        }

        private static float ComputeCelebrationEnvelope(CasinoWinIntensity tier, float norm)
        {
            float fadeStart = tier >= CasinoWinIntensity.Big ? 0.76f : 0.70f;
            if (norm <= fadeStart)
                return 1f;
            float u = Mathf.Clamp01((norm - fadeStart) / Mathf.Max(0.01f, 1f - fadeStart));
            return 1f - u * u;
        }

        /// <summary>
        /// 당첨 단계별 카메라 Z축 롤(완전 180° 화면 뒤집기 · 배럴롤 폭주 · 탄성 복귀) 각도를 계산한다.
        /// </summary>
        private static float ComputeCelebrationRoll(CasinoWinIntensity tier, float t, float dur)
        {
            switch (tier)
            {
                case CasinoWinIntensity.Small:
                    return Mathf.Sin(t * 23f) * Mathf.Exp(-t * 3.6f) * 18f;

                case CasinoWinIntensity.Medium:
                {
                    // 0.00~0.24s: 0° → 180° 완전 뒤집힘!
                    // 0.24~0.92s: 180° 거꾸로 유지 + 도파민 요동!
                    // 0.92~1.38s: 180° → 360° 배럴롤 복귀!
                    // 1.38~1.95s: 탄성 바운스 안착.
                    if (t < 0.24f)
                        return EaseOutBack(t / 0.24f) * 180f;
                    if (t < 0.92f)
                        return 180f + Mathf.Sin((t - 0.24f) * 22f) * 11f;
                    if (t < 1.38f)
                        return Mathf.Lerp(180f, 360f, SmoothInOut((t - 0.92f) / 0.46f));
                    float rt = t - 1.38f;
                    return 360f + Mathf.Sin(rt * 26f) * Mathf.Exp(-rt * 7.5f) * 16f;
                }

                case CasinoWinIntensity.Big:
                {
                    // 0.00~0.30s: 0° → 180° 강렬한 화면 뒤집기!
                    // 0.30~1.55s: 180° 완전 거꾸로 상태에서 비트 헤드뱅잉!
                    // 1.55~2.15s: 180° → 720°(1.5바퀴 고속 토네이도 복귀!)
                    // 2.15~2.75s: 묵직한 탄성 착지.
                    if (t < 0.30f)
                        return EaseOutBack(t / 0.30f) * 180f;
                    if (t < 1.55f)
                        return 180f + Mathf.Sin((t - 0.30f) * 20f) * 16f;
                    if (t < 2.15f)
                        return Mathf.Lerp(180f, 720f, SmoothInOut((t - 1.55f) / 0.60f));
                    float rt = t - 2.15f;
                    return 720f + Mathf.Sin(rt * 25f) * Mathf.Exp(-rt * 6.5f) * 20f;
                }

                case CasinoWinIntensity.Jackpot:
                {
                    // 0.00~0.42s: 0° → 540°(1.5회전으로 단숨에 화면 완전 뒤집기!!)
                    // 0.42~2.28s: 540°(=180° 반전!) 상태에서 광기의 레이브 헤드뱅잉!
                    // 2.28~3.05s: 540° → 1080°(다시 1.5회전 배럴롤로 정위치 복귀!!)
                    // 3.05~3.85s: 대형 탄성 바운스 안착.
                    if (t < 0.42f)
                        return EaseOutBack(t / 0.42f) * 540f;
                    if (t < 2.28f)
                        return 540f + Mathf.Sin((t - 0.42f) * 19f) * 22f;
                    if (t < 3.05f)
                        return Mathf.Lerp(540f, 1080f, SmoothInOut((t - 2.28f) / 0.77f));
                    float rt = t - 3.05f;
                    return 1080f + Mathf.Sin(rt * 22f) * Mathf.Exp(-rt * 5.2f) * 24f;
                }

                default:
                    return 0f;
            }
        }

        private static float ComputeCelebrationFov(CasinoWinIntensity tier, float t, float dur)
        {
            float norm = Mathf.Clamp01(t / Mathf.Max(0.01f, dur));
            float env = 1f - norm * norm;
            return tier switch
            {
                CasinoWinIntensity.Jackpot => (Mathf.Sin(t * 17f) * 6.5f - 4.5f) * env,
                CasinoWinIntensity.Big => (Mathf.Sin(t * 14f) * 5.0f - 3.2f) * env,
                CasinoWinIntensity.Medium => (Mathf.Sin(t * 12f) * 3.8f - 2.0f) * env,
                _ => -2.2f * env,
            };
        }

        private static float EaseOutBack(float x)
        {
            x = Mathf.Clamp01(x);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = x - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        private static float SmoothInOut(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static void StepSpring(ref float value, ref float velocity, float stiffness, float damping, float dt)
        {
            float accel = -stiffness * value - damping * velocity;
            velocity += accel * dt;
            value += velocity * dt;
        }

        private static void StepSpring(ref Vector3 value, ref Vector3 velocity, float stiffness, float damping, float dt)
        {
            Vector3 accel = -stiffness * value - damping * velocity;
            velocity += accel * dt;
            value += velocity * dt;
        }

        private static void DestroyRuntime(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }
    }
}
