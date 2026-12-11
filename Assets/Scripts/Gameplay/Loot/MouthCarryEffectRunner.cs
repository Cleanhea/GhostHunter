using System;
using GhostHunter.Core;
using GhostHunter.Core.Audio;
using GhostHunter.Core.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostHunter.Gameplay.Loot
{
    /// <summary>
    /// 입 운반(물기·삼키기·뱉기·바닥 끌림 마찰 먼지·자동 반출 포장)의 3D 월드 이펙트와 합성 3D 효과음을 풀링해 재생한다.
    /// <para>
    /// 항상 포함 셰이더(<c>Sprites/Default</c>)와 절차 메시·텍스처·PCM 클립으로 동작하므로
    /// 프리팹·씬 배선 없이 전 스테이지와 독립 빌드에서 동일하게 작동한다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MouthCarryEffectRunner : MonoBehaviour
    {
        private const int BurstPoolSize = 6;
        private const int StreakCount = 6;
        private const int PuffCount = 5;
        private const int DustPoolSize = 18;
        private const int OneShotVoiceCount = 6;
        private const int ScrapeVoiceCount = 4;
        private const int SfxSampleRate = 44100;
        private const string ShaderName = "Sprites/Default";

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static readonly Color BiteRingColor = new(1f, 0.96f, 0.84f, 0.94f);
        private static readonly Color BiteStreakColor = new(1f, 0.92f, 0.72f, 0.95f);
        private static readonly Color BitePuffColor = new(0.88f, 0.82f, 0.70f, 0.54f);

        private static readonly Color SwallowRingColor = new(0.76f, 0.98f, 0.88f, 0.86f);
        private static readonly Color SwallowStreakColor = new(0.88f, 1f, 0.94f, 0.88f);

        private static readonly Color SpitRingColor = new(0.88f, 0.95f, 1f, 0.72f);
        private static readonly Color SpitPuffColor = new(0.92f, 0.95f, 0.98f, 0.46f);

        private static readonly Color DeliveryRingColor = new(0.36f, 0.92f, 0.72f, 0.96f);
        private static readonly Color DeliveryStreakColor = new(1f, 0.86f, 0.34f, 0.96f);
        private static readonly Color DeliveryPuffColor = new(0.76f, 1f, 0.88f, 0.58f);

        private static readonly Color DragDustColor = new(0.78f, 0.73f, 0.64f, 0.44f);

        private static MouthCarryEffectRunner _instance;
        private static Camera[] _cameraBuffer = new Camera[4];

        private enum BurstStyle : byte
        {
            BiteDrag,
            BiteSwallow,
            SpitRelease,
            DeliveryPop,
        }

        private sealed class BurstSlot
        {
            public GameObject Root;
            public Transform RingTransform;
            public MeshRenderer RingRenderer;
            public Transform[] StreakTransforms;
            public MeshRenderer[] StreakRenderers;
            public Vector3[] StreakDirections;
            public float[] StreakSpeeds;
            public float[] StreakLengths;
            public Transform[] PuffTransforms;
            public MeshRenderer[] PuffRenderers;
            public Vector3[] PuffVelocities;
            public float[] PuffScales;

            public bool Active;
            public BurstStyle Style;
            public float Elapsed;
            public float Duration;
            public float Scale;
            public Vector3 Origin;
            public Vector3 Direction;
            public Quaternion Facing;
        }

        private sealed class DustSlot
        {
            public GameObject Root;
            public Transform Transform;
            public MeshRenderer Renderer;
            public bool Active;
            public float Elapsed;
            public float Duration;
            public float BaseScale;
            public Vector3 Origin;
            public Vector3 Velocity;
        }

        private BurstSlot[] _bursts;
        private DustSlot[] _dusts;
        private AudioSource[] _oneShotVoices;
        private AudioSource[] _scrapeVoices;
        private bool[] _scrapeInUse;
        private int _nextBurst;
        private int _nextDust;
        private int _nextOneShot;

        private Mesh _ringMesh;
        private Mesh _streakMesh;
        private Mesh _quadMesh;
        private Texture2D _glowTexture;
        private Texture2D _ringTexture;
        private Material _glowMaterial;
        private Material _ringMaterial;
        private MaterialPropertyBlock _propertyBlock;

        private AudioClip _biteDragClip;
        private AudioClip _biteSwallowClip;
        private AudioClip _spitClip;
        private AudioClip _releaseClip;
        private AudioClip _deliveryChimeClip;
        private AudioClip _scrapeLoopClip;

        private IUserSettings _userSettings;
        private IAudioService _audioService;
        private bool _initialized;

        /// <summary>테스트·진단용 — 현재 재생 중인 3D 입 운반 임팩트 버스트 수.</summary>
        public static int ActiveBurstCount
        {
            get
            {
                if (_instance == null || _instance._bursts == null)
                    return 0;
                int count = 0;
                for (int i = 0; i < _instance._bursts.Length; i++)
                {
                    if (_instance._bursts[i] != null && _instance._bursts[i].Active)
                        count++;
                }
                return count;
            }
        }

        /// <summary>테스트·진단용 — 현재 재생 중인 바닥 끌림 먼지 퍼프 수.</summary>
        public static int ActiveDustCount
        {
            get
            {
                if (_instance == null || _instance._dusts == null)
                    return 0;
                int count = 0;
                for (int i = 0; i < _instance._dusts.Length; i++)
                {
                    if (_instance._dusts[i] != null && _instance._dusts[i].Active)
                        count++;
                }
                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        /// <summary>큰 가구 물고 끌기 시작 순간 — 문 지점에 "콱!" 이빨 클램프 임팩트 버스트와 물기음을 재생한다.</summary>
        public static void PlayBiteDrag(
            Vector3 gripPoint,
            Vector3 faceForward,
            MouthCarrySettings settings,
            bool isLocal)
        {
            MouthCarryEffectRunner runner = EnsureInstance();
            if (runner == null)
                return;

            float scale = settings != null ? Mathf.Clamp(settings.BiteEffectScale, 0.25f, 2f) : 1f;
            float volume = settings != null ? Mathf.Clamp01(settings.BiteSfxVolume) : 0.85f;
            SoundCue cue = settings != null ? settings.BiteDragCue : null;

            runner.SpawnBurst(gripPoint, NormalizeDir(faceForward), scale, BurstStyle.BiteDrag, 0.28f);
            runner.PlayOneShot(gripPoint, volume, cue, isLocal, runner._biteDragClip, pitchMin: 0.92f, pitchMax: 1.06f);
        }

        /// <summary>작은 재물을 입에 삼킨 순간 — 짧은 흡입 링 버스트와 삼키기음을 재생한다.</summary>
        public static void PlayBiteSwallow(
            Vector3 mouthPoint,
            Vector3 faceForward,
            MouthCarrySettings settings,
            bool isLocal)
        {
            MouthCarryEffectRunner runner = EnsureInstance();
            if (runner == null)
                return;

            float scale = (settings != null ? Mathf.Clamp(settings.BiteEffectScale, 0.25f, 2f) : 1f) * 0.78f;
            float volume = (settings != null ? Mathf.Clamp01(settings.BiteSfxVolume) : 0.85f) * 0.88f;
            SoundCue cue = settings != null ? settings.BiteSwallowCue : null;

            runner.SpawnBurst(mouthPoint, NormalizeDir(faceForward), scale, BurstStyle.BiteSwallow, 0.22f);
            runner.PlayOneShot(mouthPoint, volume, cue, isLocal, runner._biteSwallowClip, pitchMin: 0.96f, pitchMax: 1.10f);
        }

        /// <summary>재물을 뱉거나 끌던 가구를 놓은 순간 — 입 앞 공기 퍼프와 뱉기/놓기음을 재생한다.</summary>
        public static void PlaySpitOrRelease(
            Vector3 mouthPoint,
            Vector3 faceForward,
            bool wasDrag,
            MouthCarrySettings settings,
            bool isLocal)
        {
            MouthCarryEffectRunner runner = EnsureInstance();
            if (runner == null)
                return;

            float scale = (settings != null ? Mathf.Clamp(settings.BiteEffectScale, 0.25f, 2f) : 1f)
                * (wasDrag ? 0.72f : 0.85f);
            float volume = (settings != null ? Mathf.Clamp01(settings.BiteSfxVolume) : 0.85f)
                * (wasDrag ? 0.78f : 0.92f);
            SoundCue cue = settings != null ? settings.SpitCue : null;

            runner.SpawnBurst(mouthPoint, NormalizeDir(faceForward), scale, BurstStyle.SpitRelease, 0.22f);
            runner.PlayOneShot(mouthPoint, volume, cue, isLocal,
                wasDrag ? runner._releaseClip : runner._spitClip, pitchMin: 0.94f, pitchMax: 1.08f);
        }

        /// <summary>물고 끌던 가구가 반출 구역에서 자동 반출 완료된 순간 — 포장 완료 버스트와 경쾌한 정산음을 재생한다.</summary>
        public static void PlayDeliveryPop(
            Vector3 worldPoint,
            MouthCarrySettings settings,
            bool isLocal)
        {
            MouthCarryEffectRunner runner = EnsureInstance();
            if (runner == null)
                return;

            float scale = (settings != null ? Mathf.Clamp(settings.BiteEffectScale, 0.25f, 2f) : 1f) * 1.25f;
            float volume = settings != null ? Mathf.Clamp01(settings.BiteSfxVolume) : 0.85f;

            runner.SpawnBurst(worldPoint, Vector3.up, scale, BurstStyle.DeliveryPop, 0.42f);
            runner.PlayOneShot(worldPoint, volume, customCue: null, isLocal,
                runner._deliveryChimeClip, pitchMin: 0.98f, pitchMax: 1.04f);
        }

        /// <summary>바닥에 끌리는 가구 하단에서 피어오르는 마찰 먼지 퍼프 하나를 생성한다.</summary>
        public static void SpawnDragDust(Vector3 floorPoint, Vector3 dragVelocity, float scale = 1f)
        {
            MouthCarryEffectRunner runner = EnsureInstance();
            if (runner == null)
                return;

            runner.SpawnDustInternal(floorPoint, dragVelocity, Mathf.Clamp(scale, 0.25f, 2f));
        }

        /// <summary>바닥 끌림 마찰음 루프 보이스 하나를 빌린다(실패 시 -1).</summary>
        public static int AcquireScrapeVoice()
        {
            MouthCarryEffectRunner runner = EnsureInstance();
            return runner != null ? runner.AcquireScrapeInternal() : -1;
        }

        /// <summary>바닥 끌림 마찰음의 위치·음량·피치를 가구 속도와 질량에 맞춰 갱신한다.</summary>
        public static void UpdateScrapeVoice(
            int handle,
            Vector3 worldPoint,
            float planarSpeed,
            float mass,
            MouthCarrySettings settings,
            bool isLocal)
        {
            if (_instance == null || handle < 0)
                return;

            _instance.UpdateScrapeInternal(handle, worldPoint, planarSpeed, mass, settings, isLocal);
        }

        /// <summary>빌린 바닥 끌림 마찰음 루프 보이스를 정지하고 반납한다.</summary>
        public static void ReleaseScrapeVoice(int handle)
        {
            if (_instance == null || handle < 0)
                return;

            _instance.ReleaseScrapeInternal(handle);
        }

        /// <summary>테스트 정리용 — 실행 중인 이펙트 러너와 런타임 자원을 즉시 해제한다.</summary>
        public static void DisposeInstanceForTests()
        {
            if (_instance == null)
                return;

            GameObject go = _instance.gameObject;
            _instance = null;
            if (Application.isPlaying)
                Destroy(go);
            else
                DestroyImmediate(go);
        }

        // ───────────────────────── 합성 PCM 효과음 ─────────────────────────

        /// <summary>큰 가구 물기("앙! 콱!") — 이빨 맞물림 클릭 + 턱 임팩트 저음 + 짧은 씹힘 그립.</summary>
        public static float[] BuildBiteDragSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = 0.20f)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noise = 0x9E3779B9u;
            float lp = 0f;
            float jawPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float white = NextNoise(ref noise);

                // 1) 앞니가 가구 모서리에 콱 박히는 딱딱한 치아 클랙(0~35ms)
                float clackAttack = Mathf.Min(1f, t / 0.0014f);
                float clack = clackAttack * (
                    Mathf.Sin(2f * Mathf.PI * 1080f * t) * Mathf.Exp(-t * 82f) * 0.52f
                    + Mathf.Sin(2f * Mathf.PI * 2120f * t) * Mathf.Exp(-t * 110f) * 0.34f);

                // 2) 턱이 닫히며 울리는 묵직한 저음 덤프(165Hz → 58Hz)
                float jawFreq = 58f + 107f * Mathf.Exp(-t * 38f);
                jawPhase += (2f * Mathf.PI * jawFreq) / sampleRate;
                float jawEnv = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * 24f);
                float jawThump = Mathf.Sin(jawPhase) * jawEnv * 0.72f;

                // 3) 짧은 목재/천 맞물림 마찰 크런치(12~120ms)
                lp += (white - lp) * 0.26f;
                float crunchEnv = Mathf.Clamp01((t - 0.008f) / 0.012f) * Mathf.Exp(-Mathf.Max(0f, t - 0.016f) * 32f);
                float crunch = (white - lp * 0.5f) * crunchEnv * 0.38f;

                samples[i] = Mathf.Clamp((float)Math.Tanh((clack + jawThump + crunch) * 1.35f), -1f, 1f);
            }

            return samples;
        }

        /// <summary>작은 재물 입에 삼키기("앙! 꿀꺽!") — 탄력 있는 흡입 팝 + 짧은 삼킴.</summary>
        public static float[] BuildBiteSwallowSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = 0.21f)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noise = 0x4A21C58Du;
            float lp = 0f;
            float popPhase = 0f;
            float gulpPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float white = NextNoise(ref noise);

                // 1) 빨아들이는 상승 팝(180Hz → 560Hz, 0~85ms)
                float popFreq = 180f + 380f * Mathf.Clamp01(t / 0.075f);
                popPhase += (2f * Mathf.PI * popFreq) / sampleRate;
                float popEnv = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 28f);
                float pop = Mathf.Sin(popPhase) * popEnv * 0.65f;

                // 2) 뒤따르는 귀여운 "꿀꺽"(75~195ms, 340Hz → 150Hz)
                float gt = Mathf.Max(0f, t - 0.072f);
                float gulpFreq = 150f + 190f * Mathf.Exp(-gt * 22f);
                gulpPhase += (2f * Mathf.PI * gulpFreq) / sampleRate;
                float gulpEnv = t >= 0.072f
                    ? Mathf.Min(1f, gt / 0.008f) * Mathf.Exp(-gt * 24f)
                    : 0f;
                float gulp = Mathf.Sin(gulpPhase) * gulpEnv * 0.54f;

                // 3) 짧은 공기 흡입 숨소리
                lp += (white - lp) * 0.16f;
                float airEnv = Mathf.Min(1f, t / 0.01f) * Mathf.Exp(-t * 36f);
                float air = lp * airEnv * 0.34f;

                samples[i] = Mathf.Clamp((float)Math.Tanh((pop + gulp + air) * 1.3f), -1f, 1f);
            }

            return samples;
        }

        /// <summary>입 안 재물 뱉기("퉤!/뻥!") — 경쾌한 입술 팝 + 전방 공기 뿜음.</summary>
        public static float[] BuildSpitSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = 0.18f)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noise = 0x62C91B47u;
            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float white = NextNoise(ref noise);

                // 입술이 터지며 튀어나가는 하강 팝(460Hz → 130Hz)
                float freq = 130f + 330f * Mathf.Exp(-t * 42f);
                phase += (2f * Mathf.PI * freq) / sampleRate;
                float popEnv = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-t * 30f);
                float pop = Mathf.Sin(phase) * popEnv * 0.72f;

                // 짧은 "퉤" 공기 파열
                lp += (white - lp) * 0.24f;
                float puffEnv = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * 34f);
                float puff = (white - lp * 0.35f) * puffEnv * 0.56f;

                samples[i] = Mathf.Clamp((float)Math.Tanh((pop + puff) * 1.35f), -1f, 1f);
            }

            return samples;
        }

        /// <summary>끌던 가구 입에서 놓기("툭!") — 턱 풀림 클릭 + 가벼운 내려놓음.</summary>
        public static float[] BuildReleaseSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = 0.14f)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noise = 0x2F54A893u;
            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float white = NextNoise(ref noise);

                float freq = 95f + 165f * Mathf.Exp(-t * 46f);
                phase += (2f * Mathf.PI * freq) / sampleRate;
                float env = Mathf.Min(1f, t / 0.0025f) * Mathf.Exp(-t * 34f);
                float thud = Mathf.Sin(phase) * env * 0.62f;

                lp += (white - lp) * 0.22f;
                float click = (white - lp * 0.4f) * Mathf.Exp(-t * 85f) * 0.32f;

                samples[i] = Mathf.Clamp((float)Math.Tanh((thud + click) * 1.25f), -1f, 1f);
            }

            return samples;
        }

        /// <summary>물고 끌던 가구가 반출 구역에서 자동 반출될 때의 경쾌한 2음 포장 완료음.</summary>
        public static float[] BuildDeliveryChimeSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = 0.36f)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noise = 0x817C5E2Bu;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float white = NextNoise(ref noise);

                // 첫 음 C6(1046.5Hz) + 배음
                float n1Env = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * 14f);
                float note1 = (Mathf.Sin(2f * Mathf.PI * 1046.5f * t) * 0.56f
                    + Mathf.Sin(2f * Mathf.PI * 2093f * t) * 0.22f) * n1Env;

                // 둘째 음 G6(1568Hz, 0.075초 뒤)
                float t2 = Mathf.Max(0f, t - 0.075f);
                float n2Env = t >= 0.075f ? Mathf.Min(1f, t2 / 0.003f) * Mathf.Exp(-t2 * 10.5f) : 0f;
                float note2 = (Mathf.Sin(2f * Mathf.PI * 1568f * t2) * 0.58f
                    + Mathf.Sin(2f * Mathf.PI * 3136f * t2) * 0.18f) * n2Env;

                // 짧은 상자 포장 풍압
                lp += (white - lp) * 0.18f;
                float whoosh = lp * Mathf.Min(1f, t / 0.012f) * Mathf.Exp(-t * 22f) * 0.28f;

                samples[i] = Mathf.Clamp((float)Math.Tanh((note1 + note2 + whoosh) * 1.15f), -1f, 1f);
            }

            return samples;
        }

        /// <summary>바닥에 무거운 가구를 질질 끌 때의 연속 루프 마찰음(드르륵) — 이음새 없는 순환 클립.</summary>
        public static float[] BuildDragScrapeLoopSamples(int sampleRate = SfxSampleRate, float durationSeconds = 1.2f)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noise = 0xD4B719A5u;
            float low1 = 0f;
            float low2 = 0f;
            float grainLp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float phaseNorm = (float)i / count;
                float white = NextNoise(ref noise);

                // 저역 바닥 진동(드르륵) + 중고역 목재/바닥 마찰 결
                low1 += (white - low1) * 0.032f;
                low2 += (low1 - low2) * 0.028f;
                grainLp += (white - grainLp) * 0.19f;

                // 루프 끝과 시작이 매끄럽게 이어지도록 정수 주기 진폭 변조(7Hz + 13Hz 결)
                float flutter = 0.72f
                    + 0.18f * Mathf.Sin(phaseNorm * Mathf.PI * 2f * 7f)
                    + 0.10f * Mathf.Sin(phaseNorm * Mathf.PI * 2f * 13f);
                float rumble = low2 * 4.4f;
                float scrape = (grainLp - low1) * 1.15f;
                float woodRes = Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.06f * flutter;

                samples[i] = Mathf.Clamp((float)Math.Tanh((rumble + scrape + woodRes) * flutter * 1.1f), -1f, 1f);
            }

            // 루프 경계 크로스페이드(30ms)로 딸깍임 완전 제거
            int fadeSamples = Mathf.Min(count / 8, Mathf.RoundToInt(sampleRate * 0.03f));
            for (int i = 0; i < fadeSamples; i++)
            {
                float alpha = (float)i / fadeSamples;
                int tail = count - fadeSamples + i;
                float blended = Mathf.Lerp(samples[tail], samples[i], alpha);
                samples[i] = blended;
            }

            return samples;
        }

        private static float NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 32767.5f - 1f;
        }

        // ───────────────────────── 초기화 · 풀링 ─────────────────────────

        private static MouthCarryEffectRunner EnsureInstance()
        {
            if (_instance != null)
                return _instance;

            var root = new GameObject(nameof(MouthCarryEffectRunner));
            _instance = root.AddComponent<MouthCarryEffectRunner>();
            _instance.Initialize();
            return _instance;
        }

        private void Initialize()
        {
            if (_initialized)
                return;
            _initialized = true;

            Services.TryGet(out _userSettings);
            Services.TryGet(out _audioService);
            _propertyBlock = new MaterialPropertyBlock();

            BuildAudioPools();
            BuildVisualPools();
        }

        private void BuildAudioPools()
        {
            _biteDragClip = CreateClip("MouthBiteDragSfx", BuildBiteDragSfxSamples());
            _biteSwallowClip = CreateClip("MouthBiteSwallowSfx", BuildBiteSwallowSfxSamples());
            _spitClip = CreateClip("MouthSpitSfx", BuildSpitSfxSamples());
            _releaseClip = CreateClip("MouthReleaseSfx", BuildReleaseSfxSamples());
            _deliveryChimeClip = CreateClip("MouthDeliveryChimeSfx", BuildDeliveryChimeSfxSamples());
            _scrapeLoopClip = CreateClip("MouthDragScrapeLoopSfx", BuildDragScrapeLoopSamples());

            _oneShotVoices = new AudioSource[OneShotVoiceCount];
            for (int i = 0; i < OneShotVoiceCount; i++)
                _oneShotVoices[i] = CreateAudioVoice($"MouthVoice_{i}", loop: false, maxDistance: 16f);

            _scrapeVoices = new AudioSource[ScrapeVoiceCount];
            _scrapeInUse = new bool[ScrapeVoiceCount];
            for (int i = 0; i < ScrapeVoiceCount; i++)
            {
                AudioSource voice = CreateAudioVoice($"DragScrapeVoice_{i}", loop: true, maxDistance: 14f);
                voice.clip = _scrapeLoopClip;
                voice.volume = 0f;
                _scrapeVoices[i] = voice;
            }
        }

        private AudioSource CreateAudioVoice(string voiceName, bool loop, float maxDistance)
        {
            var go = new GameObject(voiceName);
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 1.6f;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            return source;
        }

        private static AudioClip CreateClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SfxSampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void BuildVisualPools()
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
                return;

            _ringMesh = CreateRingMesh(28, 0.62f, 1f);
            _streakMesh = CreateStreakMesh();
            _quadMesh = CreateQuadMesh();
            _glowTexture = CreateSoftGlowTexture(64);
            _ringTexture = CreateRingBandTexture(64);

            _glowMaterial = new Material(shader) { name = "MouthGlowRuntimeMat" };
            _glowMaterial.mainTexture = _glowTexture;

            _ringMaterial = new Material(shader) { name = "MouthRingRuntimeMat" };
            _ringMaterial.mainTexture = _ringTexture;

            _bursts = new BurstSlot[BurstPoolSize];
            for (int i = 0; i < BurstPoolSize; i++)
                _bursts[i] = CreateBurstSlot(i);

            _dusts = new DustSlot[DustPoolSize];
            for (int i = 0; i < DustPoolSize; i++)
                _dusts[i] = CreateDustSlot(i);
        }

        private BurstSlot CreateBurstSlot(int index)
        {
            var root = new GameObject($"MouthBurst_{index}");
            root.transform.SetParent(transform, false);
            root.SetActive(false);

            var slot = new BurstSlot
            {
                Root = root,
                StreakTransforms = new Transform[StreakCount],
                StreakRenderers = new MeshRenderer[StreakCount],
                StreakDirections = new Vector3[StreakCount],
                StreakSpeeds = new float[StreakCount],
                StreakLengths = new float[StreakCount],
                PuffTransforms = new Transform[PuffCount],
                PuffRenderers = new MeshRenderer[PuffCount],
                PuffVelocities = new Vector3[PuffCount],
                PuffScales = new float[PuffCount],
            };

            slot.RingRenderer = CreateMeshChild("Ring", root.transform, _ringMesh, _ringMaterial, out slot.RingTransform);
            for (int i = 0; i < StreakCount; i++)
            {
                slot.StreakRenderers[i] = CreateMeshChild(
                    $"Spark_{i}", root.transform, _streakMesh, _glowMaterial, out slot.StreakTransforms[i]);
            }
            for (int i = 0; i < PuffCount; i++)
            {
                slot.PuffRenderers[i] = CreateMeshChild(
                    $"Puff_{i}", root.transform, _quadMesh, _glowMaterial, out slot.PuffTransforms[i]);
            }
            return slot;
        }

        private DustSlot CreateDustSlot(int index)
        {
            MeshRenderer renderer = CreateMeshChild($"DragDust_{index}", transform, _quadMesh, _glowMaterial, out Transform tr);
            tr.gameObject.SetActive(false);
            return new DustSlot
            {
                Root = tr.gameObject,
                Transform = tr,
                Renderer = renderer,
            };
        }

        private static MeshRenderer CreateMeshChild(
            string childName, Transform parent, Mesh mesh, Material material, out Transform childTransform)
        {
            var go = new GameObject(childName);
            childTransform = go.transform;
            childTransform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        private void SpawnBurst(Vector3 origin, Vector3 direction, float scale, BurstStyle style, float duration)
        {
            if (_bursts == null || _bursts.Length == 0)
                return;

            BurstSlot slot = _bursts[_nextBurst];
            _nextBurst = (_nextBurst + 1) % _bursts.Length;

            slot.Active = true;
            slot.Style = style;
            slot.Elapsed = 0f;
            slot.Duration = duration;
            slot.Scale = scale;
            slot.Origin = origin;
            slot.Direction = direction;

            Vector3 upRef = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
            slot.Facing = Quaternion.LookRotation(direction, upRef);
            Vector3 right = slot.Facing * Vector3.right;
            Vector3 up = slot.Facing * Vector3.up;

            float baseAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            for (int i = 0; i < StreakCount; i++)
            {
                float angle = baseAngle + i * (Mathf.PI * 2f / StreakCount) + UnityEngine.Random.Range(-0.22f, 0.22f);
                Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                Vector3 sparkDir = style switch
                {
                    BurstStyle.DeliveryPop => (Vector3.up * 0.85f + radial * 0.72f).normalized,
                    BurstStyle.SpitRelease => (direction * 1.15f + radial * 0.45f).normalized,
                    _ => (radial * 0.88f - direction * 0.35f).normalized,
                };
                slot.StreakDirections[i] = sparkDir;
                slot.StreakSpeeds[i] = UnityEngine.Random.Range(2.2f, 3.8f) * scale;
                slot.StreakLengths[i] = UnityEngine.Random.Range(0.16f, 0.28f) * scale;
            }

            for (int i = 0; i < PuffCount; i++)
            {
                float angle = baseAngle * 0.7f + i * (Mathf.PI * 2f / PuffCount) + UnityEngine.Random.Range(-0.25f, 0.25f);
                Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                slot.PuffVelocities[i] = style switch
                {
                    BurstStyle.DeliveryPop => (Vector3.up * UnityEngine.Random.Range(1.2f, 2.2f)
                        + radial * UnityEngine.Random.Range(0.7f, 1.5f)) * scale,
                    BurstStyle.SpitRelease => (direction * UnityEngine.Random.Range(1.4f, 2.4f)
                        + radial * UnityEngine.Random.Range(0.5f, 1.1f)) * scale,
                    _ => (radial * UnityEngine.Random.Range(0.8f, 1.6f)
                        + Vector3.up * UnityEngine.Random.Range(0.25f, 0.85f)) * scale,
                };
                slot.PuffScales[i] = UnityEngine.Random.Range(0.14f, 0.24f) * scale;
            }

            slot.Root.SetActive(true);
            UpdateBurst(slot, FindScreenCamera());
        }

        private void SpawnDustInternal(Vector3 floorPoint, Vector3 dragVelocity, float scale)
        {
            if (_dusts == null || _dusts.Length == 0)
                return;

            DustSlot slot = _dusts[_nextDust];
            _nextDust = (_nextDust + 1) % _dusts.Length;

            Vector3 flatVel = new(dragVelocity.x, 0f, dragVelocity.z);
            Vector3 trailDir = flatVel.sqrMagnitude > 0.04f ? -flatVel.normalized : Vector3.back;
            Vector3 side = Vector3.Cross(Vector3.up, trailDir);

            slot.Active = true;
            slot.Elapsed = 0f;
            slot.Duration = UnityEngine.Random.Range(0.42f, 0.62f);
            slot.BaseScale = UnityEngine.Random.Range(0.20f, 0.34f) * scale;
            slot.Origin = floorPoint + side * UnityEngine.Random.Range(-0.22f, 0.22f) + Vector3.up * 0.04f;
            slot.Velocity = (trailDir * UnityEngine.Random.Range(0.45f, 1.05f)
                + side * UnityEngine.Random.Range(-0.45f, 0.45f)
                + Vector3.up * UnityEngine.Random.Range(0.32f, 0.68f)) * scale;

            slot.Root.SetActive(true);
            UpdateDust(slot, FindScreenCamera());
        }

        private void PlayOneShot(
            Vector3 position,
            float sfxVolume,
            SoundCue customCue,
            bool isLocal,
            AudioClip clip,
            float pitchMin,
            float pitchMax)
        {
            if (sfxVolume <= 0.001f)
                return;

            if (customCue != null && _audioService != null)
            {
                _audioService.Play(customCue, position, sfxVolume);
                return;
            }

            if (_oneShotVoices == null || _oneShotVoices.Length == 0 || clip == null)
                return;

            float userScale = _userSettings != null ? _userSettings.SfxVolume : 1f;
            float volume = Mathf.Clamp01(sfxVolume * userScale);
            if (volume <= 0.001f)
                return;

            AudioSource voice = _oneShotVoices[_nextOneShot];
            _nextOneShot = (_nextOneShot + 1) % _oneShotVoices.Length;
            if (voice == null)
                return;

            voice.transform.position = position;
            voice.spatialBlend = isLocal ? 0.22f : 0.88f;
            voice.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
            voice.volume = volume;
            voice.clip = clip;
            voice.Play();
        }

        private int AcquireScrapeInternal()
        {
            if (_scrapeVoices == null || _scrapeInUse == null)
                return -1;

            for (int i = 0; i < _scrapeInUse.Length; i++)
            {
                if (!_scrapeInUse[i])
                {
                    _scrapeInUse[i] = true;
                    return i;
                }
            }
            return -1;
        }

        private void UpdateScrapeInternal(
            int handle,
            Vector3 worldPoint,
            float planarSpeed,
            float mass,
            MouthCarrySettings settings,
            bool isLocal)
        {
            if (_scrapeVoices == null || handle < 0 || handle >= _scrapeVoices.Length)
                return;

            AudioSource voice = _scrapeVoices[handle];
            if (voice == null || _scrapeLoopClip == null)
                return;

            float maxVol = settings != null ? Mathf.Clamp01(settings.DragScrapeVolume) : 0.55f;
            float userScale = _userSettings != null ? _userSettings.SfxVolume : 1f;
            float speedFactor = Mathf.InverseLerp(0.32f, 3.2f, planarSpeed);
            float massFactor = Mathf.Lerp(0.75f, 1.15f, Mathf.Clamp01(mass / 45f));
            float targetVol = Mathf.Clamp01(maxVol * userScale * speedFactor * massFactor);

            voice.transform.position = worldPoint;
            voice.spatialBlend = isLocal ? 0.35f : 0.90f;
            float targetPitch = Mathf.Lerp(1.06f, 0.78f, Mathf.Clamp01(mass / 55f))
                + Mathf.Clamp01(planarSpeed / 5f) * 0.16f;
            voice.pitch = Mathf.Lerp(voice.pitch, targetPitch, 1f - Mathf.Exp(-10f * Time.deltaTime));
            voice.volume = Mathf.Lerp(voice.volume, targetVol, 1f - Mathf.Exp(-12f * Time.deltaTime));

            if (voice.volume > 0.008f)
            {
                if (!voice.isPlaying)
                    voice.Play();
            }
            else if (voice.isPlaying)
            {
                voice.Stop();
            }
        }

        private void ReleaseScrapeInternal(int handle)
        {
            if (_scrapeVoices == null || _scrapeInUse == null || handle < 0 || handle >= _scrapeVoices.Length)
                return;

            _scrapeInUse[handle] = false;
            AudioSource voice = _scrapeVoices[handle];
            if (voice != null)
            {
                voice.volume = 0f;
                if (voice.isPlaying)
                    voice.Stop();
            }
        }

        // ───────────────────────── 업데이트 ─────────────────────────

        private void Update()
        {
            float dt = Time.deltaTime;
            Camera viewer = null;
            bool viewerResolved = false;

            if (_bursts != null)
            {
                for (int i = 0; i < _bursts.Length; i++)
                {
                    BurstSlot slot = _bursts[i];
                    if (slot == null || !slot.Active)
                        continue;

                    slot.Elapsed += dt;
                    if (slot.Elapsed >= slot.Duration)
                    {
                        slot.Active = false;
                        slot.Root.SetActive(false);
                        continue;
                    }

                    if (!viewerResolved)
                    {
                        viewer = FindScreenCamera();
                        viewerResolved = true;
                    }
                    UpdateBurst(slot, viewer);
                }
            }

            if (_dusts != null)
            {
                for (int i = 0; i < _dusts.Length; i++)
                {
                    DustSlot slot = _dusts[i];
                    if (slot == null || !slot.Active)
                        continue;

                    slot.Elapsed += dt;
                    if (slot.Elapsed >= slot.Duration)
                    {
                        slot.Active = false;
                        slot.Root.SetActive(false);
                        continue;
                    }

                    if (!viewerResolved)
                    {
                        viewer = FindScreenCamera();
                        viewerResolved = true;
                    }
                    UpdateDust(slot, viewer);
                }
            }
        }

        private void UpdateBurst(BurstSlot slot, Camera viewer)
        {
            float t = Mathf.Clamp01(slot.Elapsed / Mathf.Max(0.01f, slot.Duration));
            float ease = EaseOutCubic(t);
            float scale = slot.Scale;
            Quaternion billboard = viewer != null ? viewer.transform.rotation : slot.Facing;

            Color ringColor = slot.Style switch
            {
                BurstStyle.BiteSwallow => SwallowRingColor,
                BurstStyle.SpitRelease => SpitRingColor,
                BurstStyle.DeliveryPop => DeliveryRingColor,
                _ => BiteRingColor,
            };
            Color streakColor = slot.Style switch
            {
                BurstStyle.BiteSwallow => SwallowStreakColor,
                BurstStyle.SpitRelease => SpitRingColor,
                BurstStyle.DeliveryPop => DeliveryStreakColor,
                _ => BiteStreakColor,
            };
            Color puffColor = slot.Style switch
            {
                BurstStyle.SpitRelease => SpitPuffColor,
                BurstStyle.DeliveryPop => DeliveryPuffColor,
                _ => BitePuffColor,
            };

            // 1) 중심 링
            float ringT = Mathf.Clamp01(t * 1.25f);
            bool ringVisible = ringT < 1f;
            slot.RingRenderer.enabled = ringVisible;
            if (ringVisible)
            {
                float ringEase = EaseOutCubic(ringT);
                float maxRadius = slot.Style == BurstStyle.DeliveryPop ? 0.95f : 0.36f;
                float radius = Mathf.Lerp(0.07f, maxRadius, ringEase) * scale;
                Vector3 ringPos = slot.Style == BurstStyle.DeliveryPop
                    ? slot.Origin + Vector3.up * (0.28f * ringEase * scale)
                    : slot.Origin;
                Quaternion ringRot = slot.Style == BurstStyle.DeliveryPop
                    ? Quaternion.Euler(90f, 0f, 0f)
                    : billboard;
                slot.RingTransform.SetPositionAndRotation(ringPos, ringRot);
                slot.RingTransform.localScale = new Vector3(radius, radius, 1f);
                ApplyColor(slot.RingRenderer, ringColor, (1f - ringT) * (1f - ringT));
            }

            // 2) 방사형 이빨/포장 스파크
            bool showStreaks = slot.Style != BurstStyle.SpitRelease && t < 0.82f;
            float streakT = Mathf.Clamp01(t / 0.82f);
            float streakEase = EaseOutCubic(streakT);
            float streakAlpha = 1f - streakT * streakT;
            for (int i = 0; i < StreakCount; i++)
            {
                slot.StreakRenderers[i].enabled = showStreaks;
                if (!showStreaks)
                    continue;

                Vector3 dir = slot.StreakDirections[i];
                float travel = slot.StreakSpeeds[i] * 0.12f * streakEase;
                float len = slot.StreakLengths[i] * Mathf.Lerp(1.25f, 0.25f, streakT);
                float width = 0.045f * scale * (1f - streakT * 0.6f);

                Transform st = slot.StreakTransforms[i];
                st.SetPositionAndRotation(slot.Origin + dir * travel, Quaternion.LookRotation(dir, Vector3.up));
                st.localScale = new Vector3(width, width, len);
                ApplyColor(slot.StreakRenderers[i], streakColor, streakAlpha);
            }

            // 3) 흩어지는 먼지·침방울 퍼프
            float drag = (1f - Mathf.Exp(-5.5f * slot.Elapsed)) / 5.5f;
            float puffAlpha = Mathf.Sin(Mathf.Min(1f, t * 3.5f) * Mathf.PI * 0.5f) * (1f - t) * (1f - t);
            for (int i = 0; i < PuffCount; i++)
            {
                Vector3 pos = slot.Origin + slot.PuffVelocities[i] * drag;
                float size = slot.PuffScales[i] * Mathf.Lerp(0.65f, 1.85f, ease);
                Transform pt = slot.PuffTransforms[i];
                pt.SetPositionAndRotation(pos, billboard);
                pt.localScale = new Vector3(size, size, 1f);
                ApplyColor(slot.PuffRenderers[i], puffColor, puffAlpha);
            }
        }

        private void UpdateDust(DustSlot slot, Camera viewer)
        {
            float t = Mathf.Clamp01(slot.Elapsed / Mathf.Max(0.01f, slot.Duration));
            float drag = (1f - Mathf.Exp(-3.6f * slot.Elapsed)) / 3.6f;
            Vector3 pos = slot.Origin + slot.Velocity * drag;
            float size = slot.BaseScale * Mathf.Lerp(0.75f, 2.15f, EaseOutCubic(t));
            float alpha = Mathf.Sin(Mathf.Min(1f, t * 4f) * Mathf.PI * 0.5f) * (1f - t) * (1f - t);

            Quaternion rot = viewer != null ? viewer.transform.rotation : Quaternion.identity;
            slot.Transform.SetPositionAndRotation(pos, rot);
            slot.Transform.localScale = new Vector3(size, size, 1f);
            ApplyColor(slot.Renderer, DragDustColor, alpha);
        }

        private void ApplyColor(MeshRenderer renderer, Color baseColor, float alphaScale)
        {
            Color color = baseColor;
            color.a = Mathf.Clamp01(baseColor.a * alphaScale);
            _propertyBlock.SetColor(ColorId, color);
            renderer.SetPropertyBlock(_propertyBlock);
        }

        private static Vector3 NormalizeDir(Vector3 dir)
            => dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        private static Camera FindScreenCamera()
        {
            if (_cameraBuffer.Length < Camera.allCamerasCount)
                _cameraBuffer = new Camera[Camera.allCamerasCount];

            int count = Camera.GetAllCameras(_cameraBuffer);
            Camera best = null;
            for (int i = 0; i < count; i++)
            {
                Camera camera = _cameraBuffer[i];
                if (camera.cameraType != CameraType.Game || camera.targetTexture != null)
                    continue;
                if (best == null || camera.depth > best.depth)
                    best = camera;
            }
            Array.Clear(_cameraBuffer, 0, count);
            return best;
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;

            DestroyAsset(ref _ringMesh);
            DestroyAsset(ref _streakMesh);
            DestroyAsset(ref _quadMesh);
            DestroyAsset(ref _glowTexture);
            DestroyAsset(ref _ringTexture);
            DestroyAsset(ref _glowMaterial);
            DestroyAsset(ref _ringMaterial);
            DestroyAsset(ref _biteDragClip);
            DestroyAsset(ref _biteSwallowClip);
            DestroyAsset(ref _spitClip);
            DestroyAsset(ref _releaseClip);
            DestroyAsset(ref _deliveryChimeClip);
            DestroyAsset(ref _scrapeLoopClip);
        }

        private static void DestroyAsset<T>(ref T asset) where T : UnityEngine.Object
        {
            if (asset == null)
                return;
            if (Application.isPlaying)
                Destroy(asset);
            else
                DestroyImmediate(asset);
            asset = null;
        }

        // ───────────────────────── 절차 메시 · 텍스처 ─────────────────────────

        private static Mesh CreateRingMesh(int segments, float innerRadius, float outerRadius)
        {
            var mesh = new Mesh { name = "MouthRingRuntimeMesh" };
            int vertCount = (segments + 1) * 2;
            var vertices = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float rad = u * Mathf.PI * 2f;
                float cos = Mathf.Cos(rad);
                float sin = Mathf.Sin(rad);
                int v = i * 2;
                vertices[v] = new Vector3(cos * innerRadius, sin * innerRadius, 0f);
                vertices[v + 1] = new Vector3(cos * outerRadius, sin * outerRadius, 0f);
                uvs[v] = new Vector2(u, 0f);
                uvs[v + 1] = new Vector2(u, 1f);
            }

            for (int i = 0; i < segments; i++)
            {
                int v = i * 2;
                int t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2;
                triangles[t + 4] = v + 1;
                triangles[t + 5] = v + 3;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateStreakMesh()
        {
            var mesh = new Mesh { name = "MouthStreakRuntimeMesh" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(-0.5f, 0f, 0.35f),
                new Vector3(0.5f, 0f, 0.35f),
                new Vector3(0f, 0f, 1f),
                new Vector3(0f, 0f, 0f),
                new Vector3(0f, -0.5f, 0.35f),
                new Vector3(0f, 0.5f, 0.35f),
                new Vector3(0f, 0f, 1f),
            };
            mesh.uv = new[]
            {
                new Vector2(0.5f, 0.1f), new Vector2(0.15f, 0.5f), new Vector2(0.85f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.1f), new Vector2(0.15f, 0.5f), new Vector2(0.85f, 0.5f), new Vector2(0.5f, 0.5f),
            };
            mesh.triangles = new[]
            {
                0, 1, 2, 1, 3, 2,
                0, 2, 1, 1, 2, 3,
                4, 5, 6, 5, 7, 6,
                4, 6, 5, 5, 6, 7,
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateQuadMesh()
        {
            var mesh = new Mesh { name = "MouthQuadRuntimeMesh" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Texture2D CreateSoftGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MouthGlowRuntimeTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float falloff = Mathf.Clamp01(1f - dist);
                    byte alpha = (byte)Mathf.RoundToInt(falloff * falloff * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateRingBandTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MouthRingRuntimeTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                float band = Mathf.Sin(v * Mathf.PI);
                byte alpha = (byte)Mathf.RoundToInt(band * band * 255f);
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }
    }
}
