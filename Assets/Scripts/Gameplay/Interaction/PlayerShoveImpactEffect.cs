using System;
using GhostHunter.Core;
using GhostHunter.Core.Audio;
using GhostHunter.Core.Settings;
using GhostHunter.Gameplay.Loot;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostHunter.Gameplay.Interaction
{
    /// <summary>
    /// 플레이어 밀치기(Shove) 순간의 3D 월드 타격 연출(이중 충격파 링 · 전방 풍압 줄기 8갈래 ·
    /// 중심 임팩트 플래시 · 흩어지는 먼지/공기 퍼프 · 순간 점광원 · 3D 타격/풍압 효과음)을 풀링해 재생한다.
    /// <para>
    /// 항상 포함 셰이더(<c>Sprites/Default</c>)와 절차 메시·텍스처·PCM 클립으로 동작하므로
    /// 별도 에셋·프리팹 배선 없이 인게임 로비(카지노)와 모든 스테이지, 독립 빌드에서 동일하게 보인다.
    /// 활성 씬에 생성되어 씬 언로드 시 모든 런타임 리소스를 정리한다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerShoveImpactEffect : MonoBehaviour
    {
        private const int PoolSize = 4;
        private const int StreakCount = 8;
        private const int PuffCount = 6;
        private const int AudioVoiceCount = 4;
        private const int SfxSampleRate = 44100;
        private const float SfxDurationSeconds = 0.24f;
        private const float BatHitSfxDurationSeconds = 0.34f;
        private const float BatSwingSfxDurationSeconds = 0.20f;
        private const float BurstDurationSeconds = 0.38f;
        private const string ShaderName = "Sprites/Default";

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color CoreFlashColor = new(1f, 0.96f, 0.84f, 0.96f);
        private static readonly Color PrimaryRingColor = new(1f, 0.86f, 0.56f, 0.92f);
        private static readonly Color WindRingColor = new(0.84f, 0.96f, 1f, 0.72f);
        private static readonly Color StreakColor = new(1f, 0.94f, 0.76f, 0.92f);
        private static readonly Color PuffColor = new(0.94f, 0.93f, 0.89f, 0.52f);
        private static readonly Color FlashLightColor = new(1f, 0.88f, 0.66f, 1f);

        private static readonly Color BatCoreFlashColor = new(1f, 0.97f, 0.82f, 1f);
        private static readonly Color BatPrimaryRingColor = new(1f, 0.52f, 0.24f, 0.98f);
        private static readonly Color BatWindRingColor = new(1f, 0.88f, 0.44f, 0.86f);
        private static readonly Color BatStreakColor = new(1f, 0.74f, 0.30f, 0.98f);
        private static readonly Color BatFlashLightColor = new(1f, 0.70f, 0.36f, 1f);

        private static PlayerShoveImpactEffect _instance;
        private static Camera[] _cameraBuffer = new Camera[4];

        private sealed class BurstSlot
        {
            public GameObject Root;
            public Transform CoreTransform;
            public MeshRenderer CoreRenderer;
            public Transform PrimaryRingTransform;
            public MeshRenderer PrimaryRingRenderer;
            public Transform WindRingTransform;
            public MeshRenderer WindRingRenderer;
            public Transform[] StreakTransforms;
            public MeshRenderer[] StreakRenderers;
            public Vector3[] StreakDirections;
            public float[] StreakSpeeds;
            public float[] StreakLengths;
            public Transform[] PuffTransforms;
            public MeshRenderer[] PuffRenderers;
            public Vector3[] PuffVelocities;
            public float[] PuffScales;
            public Light FlashLight;

            public bool Active;
            public bool IsBatHit;
            public float Elapsed;
            public float Scale;
            public Vector3 Origin;
            public Vector3 Direction;
            public Quaternion Facing;
        }

        private BurstSlot[] _slots;
        private AudioSource[] _audioVoices;
        private int _nextSlot;
        private int _nextAudioVoice;

        private Mesh _ringMesh;
        private Mesh _streakMesh;
        private Mesh _quadMesh;
        private Texture2D _glowTexture;
        private Texture2D _ringTexture;
        private Material _glowMaterial;
        private Material _ringMaterial;
        private AudioClip _shoveSfxClip;
        private AudioClip _batHitSfxClip;
        private AudioClip _batSwingSfxClip;
        private MaterialPropertyBlock _propertyBlock;
        private IUserSettings _userSettings;
        private IAudioService _audioService;
        private bool _initialized;

        /// <summary>테스트·진단용 — 현재 재생 중인 3D 밀치기 임팩트 버스트 수.</summary>
        public static int ActiveBurstCount
        {
            get
            {
                if (_instance == null || _instance._slots == null)
                    return 0;

                int count = 0;
                for (int i = 0; i < _instance._slots.Length; i++)
                {
                    if (_instance._slots[i] != null && _instance._slots[i].Active)
                        count++;
                }

                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        /// <summary>
        /// 지정 월드 위치·방향으로 3D 밀치기(또는 야구 배트 강타) 타격 이펙트와 3D 효과음을 재생한다.
        /// </summary>
        public static void Play(
            Vector3 impactPoint,
            Vector3 direction,
            MouthCarrySettings settings,
            bool isLocalParticipant,
            bool isBatHit = false)
        {
            Vector3 flatDir = new(direction.x, 0f, direction.z);
            Vector3 normalizedDir = flatDir.sqrMagnitude > 1e-6f ? flatDir.normalized : Vector3.forward;

            PlayerShoveImpactEffect runner = EnsureInstance();
            if (runner == null)
                return;

            float baseScale = settings != null ? Mathf.Clamp(settings.ShoveEffectScale, 0.25f, 2.5f) : 1f;
            float scale = isBatHit ? baseScale * 1.45f : baseScale;
            float sfxVolume = settings != null ? Mathf.Clamp01(settings.ShoveSfxVolume) : 0.85f;
            SoundCue customCue = !isBatHit && settings != null ? settings.ShoveImpactCue : null;

            runner.SpawnBurst(impactPoint, normalizedDir, scale, isBatHit);
            runner.PlaySound(impactPoint, isBatHit ? Mathf.Clamp01(sfxVolume * 1.15f) : sfxVolume,
                customCue, isLocalParticipant, isBatHit ? runner._batHitSfxClip : runner._shoveSfxClip);
        }

        /// <summary>야구 배트를 공중에 휘두를 때의 3D 풍압 효과음을 재생한다.</summary>
        public static void PlayBatSwingWhoosh(
            Vector3 origin,
            MouthCarrySettings settings,
            bool isLocalParticipant)
        {
            PlayerShoveImpactEffect runner = EnsureInstance();
            if (runner == null)
                return;

            float sfxVolume = settings != null ? Mathf.Clamp01(settings.ShoveSfxVolume) : 0.85f;
            runner.PlaySound(origin, sfxVolume * 0.58f, customCue: null, isLocalParticipant, runner._batSwingSfxClip);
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

        /// <summary>
        /// 밀치기 타격·풍압 효과음 PCM 표본(44.1kHz, 모노, [-1, 1])을 합성한다.
        /// 순수 계산이라 EditMode 테스트로 무음·클리핑 여부를 직접 검증한다.
        /// </summary>
        public static float[] BuildShoveSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = SfxDurationSeconds)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noiseState = 0x5A17C3E9u;
            float lowpass = 0f;
            float whooshFilter = 0f;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;

                // 1) 몸통 저음 임팩트 펀치 (175Hz -> 44Hz 급강하)
                float bodyFreq = 44f + 131f * Mathf.Exp(-t * 36f);
                phase += (2f * Mathf.PI * bodyFreq) / sampleRate;
                float bodyAttack = Mathf.Min(1f, t / 0.0025f);
                float bodyEnv = bodyAttack * Mathf.Exp(-t * 21f);
                float body = Mathf.Sin(phase) * bodyEnv * 0.72f;

                // Xorshift 난수(할당 없는 결정적 화이트 노이즈)
                noiseState ^= noiseState << 13;
                noiseState ^= noiseState >> 17;
                noiseState ^= noiseState << 5;
                float white = (noiseState & 0xFFFFu) / 32767.5f - 1f;

                // 2) 접촉 순간 손바닥/옷깃 타격 슬랩(0~28ms)
                lowpass += (white - lowpass) * 0.38f;
                float slapEnv = Mathf.Min(1f, t / 0.0015f) * Mathf.Exp(-t * 95f);
                float crack = Mathf.Sin(2f * Mathf.PI * 480f * t) * Mathf.Exp(-t * 110f) * 0.25f;
                float slap = ((white - lowpass * 0.45f) * 0.58f + crack) * slapEnv;

                // 3) 전방 풍압 휘두름 소리(15~210ms)
                float whooshAlpha = Mathf.Clamp(0.06f + 0.14f * Mathf.Exp(-t * 14f), 0.03f, 0.25f);
                whooshFilter += (white - whooshFilter) * whooshAlpha;
                float whooshEnv = Mathf.Clamp01(t / 0.022f) * Mathf.Exp(-Mathf.Max(0f, t - 0.018f) * 16f);
                float whoosh = whooshFilter * whooshEnv * 0.48f;

                // 소프트 클리핑으로 따뜻한 펀치감 유지
                float mixed = body + slap + whoosh;
                samples[i] = Mathf.Clamp((float)Math.Tanh(mixed * 1.35f), -1f, 1f);
            }

            return samples;
        }

        /// <summary>
        /// 야구 배트 홈런 타격음(날카로운 목재 크랙 공명 + 묵직한 서브베이스 충격 + 강한 풍압) PCM 표본을 합성한다.
        /// </summary>
        public static float[] BuildBatHitSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = BatHitSfxDurationSeconds)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noiseState = 0x71E4B29Du;
            float whooshFilter = 0f;
            float subPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;

                // 1) 목재 배트 특유의 날카로운 크랙 공명(1320Hz + 2480Hz + 760Hz 하모닉)
                float crackAttack = Mathf.Min(1f, t / 0.0012f);
                float woodCrack = crackAttack * (
                    Mathf.Sin(2f * Mathf.PI * 1320f * t) * Mathf.Exp(-t * 48f) * 0.62f
                    + Mathf.Sin(2f * Mathf.PI * 2480f * t) * Mathf.Exp(-t * 68f) * 0.42f
                    + Mathf.Sin(2f * Mathf.PI * 760f * t) * Mathf.Exp(-t * 36f) * 0.36f);

                // 2) 홈런 묵직한 서브베이스 펀치(155Hz -> 36Hz)
                float subFreq = 36f + 119f * Mathf.Exp(-t * 28f);
                subPhase += (2f * Mathf.PI * subFreq) / sampleRate;
                float subEnv = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-t * 14f);
                float subBoom = Mathf.Sin(subPhase) * subEnv * 0.85f;

                noiseState ^= noiseState << 13;
                noiseState ^= noiseState >> 17;
                noiseState ^= noiseState << 5;
                float white = (noiseState & 0xFFFFu) / 32767.5f - 1f;

                // 3) 접촉 순간 날카로운 파열 트랜지언트 + 날아가는 풍압
                float snap = white * Mathf.Exp(-t * 135f) * 0.68f;
                float whooshAlpha = Mathf.Clamp(0.05f + 0.16f * Mathf.Exp(-t * 9f), 0.03f, 0.24f);
                whooshFilter += (white - whooshFilter) * whooshAlpha;
                float whooshEnv = Mathf.Clamp01(t / 0.025f) * Mathf.Exp(-Mathf.Max(0f, t - 0.025f) * 11f);
                float whoosh = whooshFilter * whooshEnv * 0.56f;

                float mixed = woodCrack + subBoom + snap + whoosh;
                samples[i] = Mathf.Clamp((float)Math.Tanh(mixed * 1.45f), -1f, 1f);
            }

            return samples;
        }

        /// <summary>야구 배트를 힘껏 휘두를 때의 바람 가르는 소리(Whoosh) PCM 표본을 합성한다.</summary>
        public static float[] BuildBatSwingSfxSamples(int sampleRate = SfxSampleRate, float durationSeconds = BatSwingSfxDurationSeconds)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] samples = new float[count];
            uint noiseState = 0x3D92A715u;
            float lp1 = 0f;
            float lp2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float norm = t / Mathf.Max(0.01f, durationSeconds);

                noiseState ^= noiseState << 13;
                noiseState ^= noiseState >> 17;
                noiseState ^= noiseState << 5;
                float white = (noiseState & 0xFFFFu) / 32767.5f - 1f;

                float bell = Mathf.Sin(norm * Mathf.PI);
                float env = bell * bell * Mathf.Exp(-Mathf.Max(0f, norm - 0.45f) * 3.8f);
                float sweep = Mathf.Clamp(0.05f + 0.20f * bell, 0.04f, 0.26f);
                lp1 += (white - lp1) * sweep;
                lp2 += (lp1 - lp2) * (sweep * 0.65f);
                float band = (lp1 - lp2 * 0.55f) * 1.9f;

                samples[i] = Mathf.Clamp((float)Math.Tanh(band * env * 1.4f), -1f, 1f);
            }

            return samples;
        }

        private static PlayerShoveImpactEffect EnsureInstance()
        {
            if (_instance != null)
                return _instance;

            var root = new GameObject(nameof(PlayerShoveImpactEffect));
            _instance = root.AddComponent<PlayerShoveImpactEffect>();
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

            BuildAudioPool();
            BuildVisualPool();
        }

        private void BuildAudioPool()
        {
            float[] samples = BuildShoveSfxSamples();
            _shoveSfxClip = AudioClip.Create("ShoveImpactSfxRuntime", samples.Length, 1, SfxSampleRate, false);
            _shoveSfxClip.SetData(samples, 0);

            float[] batHitSamples = BuildBatHitSfxSamples();
            _batHitSfxClip = AudioClip.Create("BatHitSfxRuntime", batHitSamples.Length, 1, SfxSampleRate, false);
            _batHitSfxClip.SetData(batHitSamples, 0);

            float[] batSwingSamples = BuildBatSwingSfxSamples();
            _batSwingSfxClip = AudioClip.Create("BatSwingSfxRuntime", batSwingSamples.Length, 1, SfxSampleRate, false);
            _batSwingSfxClip.SetData(batSwingSamples, 0);

            _audioVoices = new AudioSource[AudioVoiceCount];
            for (int i = 0; i < AudioVoiceCount; i++)
            {
                var voiceObj = new GameObject($"ShoveVoice_{i}");
                voiceObj.transform.SetParent(transform, false);
                AudioSource source = voiceObj.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = 2f;
                source.maxDistance = 18f;
                source.dopplerLevel = 0f;
                _audioVoices[i] = source;
            }
        }

        private void BuildVisualPool()
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
                return;

            _ringMesh = CreateRingMesh(36, 0.64f, 1f);
            _streakMesh = CreateStreakMesh();
            _quadMesh = CreateQuadMesh();
            _glowTexture = CreateSoftGlowTexture(64);
            _ringTexture = CreateRingBandTexture(64);

            _glowMaterial = new Material(shader) { name = "ShoveGlowRuntimeMat" };
            _glowMaterial.mainTexture = _glowTexture;

            _ringMaterial = new Material(shader) { name = "ShoveRingRuntimeMat" };
            _ringMaterial.mainTexture = _ringTexture;

            _slots = new BurstSlot[PoolSize];
            for (int i = 0; i < PoolSize; i++)
                _slots[i] = CreateBurstSlot(i);
        }

        private BurstSlot CreateBurstSlot(int index)
        {
            var root = new GameObject($"ShoveBurst_{index}");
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

            slot.CoreRenderer = CreateMeshChild("CoreFlash", root.transform, _quadMesh, _glowMaterial, out slot.CoreTransform);
            slot.PrimaryRingRenderer = CreateMeshChild("PrimaryRing", root.transform, _ringMesh, _ringMaterial, out slot.PrimaryRingTransform);
            slot.WindRingRenderer = CreateMeshChild("WindRing", root.transform, _ringMesh, _ringMaterial, out slot.WindRingTransform);

            for (int i = 0; i < StreakCount; i++)
            {
                slot.StreakRenderers[i] = CreateMeshChild(
                    $"Streak_{i}", root.transform, _streakMesh, _glowMaterial, out slot.StreakTransforms[i]);
            }

            for (int i = 0; i < PuffCount; i++)
            {
                slot.PuffRenderers[i] = CreateMeshChild(
                    $"Puff_{i}", root.transform, _quadMesh, _glowMaterial, out slot.PuffTransforms[i]);
            }

            var lightObj = new GameObject("ImpactLight");
            lightObj.transform.SetParent(root.transform, false);
            Light light = lightObj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = FlashLightColor;
            light.range = 3.8f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            slot.FlashLight = light;

            return slot;
        }

        private static MeshRenderer CreateMeshChild(
            string name, Transform parent, Mesh mesh, Material material, out Transform childTransform)
        {
            var go = new GameObject(name);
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

        private void SpawnBurst(Vector3 impactPoint, Vector3 direction, float scale, bool isBatHit)
        {
            if (_slots == null || _slots.Length == 0)
                return;

            BurstSlot slot = _slots[_nextSlot];
            _nextSlot = (_nextSlot + 1) % _slots.Length;

            slot.Active = true;
            slot.IsBatHit = isBatHit;
            slot.Elapsed = 0f;
            slot.Scale = scale;
            slot.Origin = impactPoint;
            slot.Direction = direction;
            slot.Facing = Quaternion.LookRotation(direction, Vector3.up);

            Vector3 right = slot.Facing * Vector3.right;
            Vector3 up = slot.Facing * Vector3.up;

            // 전방 원뿔형 풍압 줄기 8갈래 (방사 균등 + 미세 편차로 자연스러운 임팩트)
            float baseTwist = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            for (int i = 0; i < StreakCount; i++)
            {
                float angle = baseTwist + (i * Mathf.PI * 2f / StreakCount) + UnityEngine.Random.Range(-0.18f, 0.18f);
                float spread = (i % 2 == 0 ? 0.58f : 0.92f) + UnityEngine.Random.Range(-0.08f, 0.08f);
                Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                slot.StreakDirections[i] = (direction + radial * spread).normalized;
                slot.StreakSpeeds[i] = UnityEngine.Random.Range(4.8f, 7.6f) * scale;
                slot.StreakLengths[i] = UnityEngine.Random.Range(0.42f, 0.72f) * scale;
            }

            // 흩어지는 공기/먼지 퍼프 6개
            for (int i = 0; i < PuffCount; i++)
            {
                float angle = baseTwist * 0.5f + (i * Mathf.PI * 2f / PuffCount) + UnityEngine.Random.Range(-0.25f, 0.25f);
                Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                slot.PuffVelocities[i] = (direction * UnityEngine.Random.Range(1.4f, 3.2f)
                    + radial * UnityEngine.Random.Range(1.5f, 2.8f)
                    + Vector3.up * UnityEngine.Random.Range(0.2f, 0.9f)) * scale;
                slot.PuffScales[i] = UnityEngine.Random.Range(0.24f, 0.42f) * scale;
            }

            slot.Root.SetActive(true);
            slot.FlashLight.transform.position = impactPoint + direction * (0.12f * scale);
            slot.FlashLight.color = isBatHit ? BatFlashLightColor : FlashLightColor;
            slot.FlashLight.range = (isBatHit ? 5.2f : 3.8f) * scale;
            slot.FlashLight.enabled = true;

            UpdateSlot(slot, FindScreenCamera());
        }

        private void PlaySound(
            Vector3 impactPoint,
            float sfxVolume,
            SoundCue customCue,
            bool isLocalParticipant,
            AudioClip clip)
        {
            if (sfxVolume <= 0.001f)
                return;

            if (customCue != null && _audioService != null)
            {
                _audioService.Play(customCue, impactPoint, sfxVolume);
                return;
            }

            if (_audioVoices == null || _audioVoices.Length == 0 || clip == null)
                return;

            float userScale = _userSettings != null ? _userSettings.SfxVolume : 1f;
            float volume = Mathf.Clamp01(sfxVolume * userScale);
            if (volume <= 0.001f)
                return;

            AudioSource source = _audioVoices[_nextAudioVoice];
            _nextAudioVoice = (_nextAudioVoice + 1) % _audioVoices.Length;
            if (source == null)
                return;

            source.transform.position = impactPoint;
            source.spatialBlend = isLocalParticipant ? 0.25f : 0.88f;
            source.pitch = UnityEngine.Random.Range(0.94f, 1.07f);
            source.volume = volume;
            source.clip = clip;
            source.Play();
        }

        private void Update()
        {
            if (_slots == null)
                return;

            Camera viewer = null;
            bool viewerResolved = false;
            float dt = Time.deltaTime;

            for (int i = 0; i < _slots.Length; i++)
            {
                BurstSlot slot = _slots[i];
                if (slot == null || !slot.Active)
                    continue;

                slot.Elapsed += dt;
                if (slot.Elapsed >= BurstDurationSeconds)
                {
                    slot.Active = false;
                    slot.FlashLight.enabled = false;
                    slot.Root.SetActive(false);
                    continue;
                }

                if (!viewerResolved)
                {
                    viewer = FindScreenCamera();
                    viewerResolved = true;
                }

                UpdateSlot(slot, viewer);
            }
        }

        private void UpdateSlot(BurstSlot slot, Camera viewer)
        {
            float elapsed = slot.Elapsed;
            float scale = slot.Scale;
            bool isBat = slot.IsBatHit;
            Quaternion billboard = viewer != null ? viewer.transform.rotation : slot.Facing;

            // 1) 중심 임팩트 플래시 (0.095초 동안 강하게 터지고 급소멸)
            float coreT = Mathf.Clamp01(elapsed / 0.095f);
            bool coreVisible = coreT < 1f;
            slot.CoreRenderer.enabled = coreVisible;
            if (coreVisible)
            {
                float coreSize = Mathf.Lerp(0.56f, 0.06f, coreT * coreT) * scale;
                slot.CoreTransform.SetPositionAndRotation(slot.Origin, billboard);
                slot.CoreTransform.localScale = new Vector3(coreSize, coreSize, 1f);
                ApplyColor(slot.CoreRenderer, isBat ? BatCoreFlashColor : CoreFlashColor, (1f - coreT) * (1f - coreT));
            }

            // 2) 메인 충격파 링 (0.26초 동안 빠르게 퍼지며 전진)
            float ringT = Mathf.Clamp01(elapsed / 0.26f);
            bool ringVisible = ringT < 1f;
            slot.PrimaryRingRenderer.enabled = ringVisible;
            if (ringVisible)
            {
                float ease = EaseOutCubic(ringT);
                float radius = Mathf.Lerp(0.16f, 1.08f, ease) * scale;
                Vector3 pos = slot.Origin + slot.Direction * (0.40f * ease * scale);
                slot.PrimaryRingTransform.SetPositionAndRotation(pos, slot.Facing);
                slot.PrimaryRingTransform.localScale = new Vector3(radius, radius, 1f);
                ApplyColor(slot.PrimaryRingRenderer, isBat ? BatPrimaryRingColor : PrimaryRingColor, 1f - ringT * ringT);
            }

            // 3) 2차 풍압 파동 링 (0.03초 지연, 더 넓고 빠르게 전방 확산)
            float windElapsed = elapsed - 0.03f;
            float windT = Mathf.Clamp01(windElapsed / 0.29f);
            bool windVisible = windElapsed >= 0f && windT < 1f;
            slot.WindRingRenderer.enabled = windVisible;
            if (windVisible)
            {
                float ease = EaseOutCubic(windT);
                float radius = Mathf.Lerp(0.20f, 1.38f, ease) * scale;
                Vector3 pos = slot.Origin + slot.Direction * (0.68f * ease * scale);
                slot.WindRingTransform.SetPositionAndRotation(pos, slot.Facing);
                slot.WindRingTransform.localScale = new Vector3(radius, radius, 1f);
                ApplyColor(slot.WindRingRenderer, isBat ? BatWindRingColor : WindRingColor, (1f - windT) * (1f - windT));
            }

            // 4) 전방 원뿔형 풍압/타격 줄기 8갈래 (0.22초)
            float streakT = Mathf.Clamp01(elapsed / 0.22f);
            bool streakVisible = streakT < 1f;
            float streakEase = EaseOutCubic(streakT);
            float streakAlpha = 1f - streakT * streakT;
            Color streakColor = isBat ? BatStreakColor : StreakColor;
            for (int i = 0; i < StreakCount; i++)
            {
                slot.StreakRenderers[i].enabled = streakVisible;
                if (!streakVisible)
                    continue;

                Vector3 dir = slot.StreakDirections[i];
                float travel = slot.StreakSpeeds[i] * 0.16f * streakEase;
                float length = slot.StreakLengths[i] * Mathf.Lerp(1.35f, 0.30f, streakT);
                float width = 0.085f * scale * (1f - streakT * 0.65f);

                Transform st = slot.StreakTransforms[i];
                st.SetPositionAndRotation(slot.Origin + dir * travel, Quaternion.LookRotation(dir, Vector3.up));
                st.localScale = new Vector3(width, width, length);
                ApplyColor(slot.StreakRenderers[i], streakColor, streakAlpha);
            }

            // 5) 흩어지는 공기/먼지 퍼프 6개 (0.36초, 지수 감속)
            float puffT = Mathf.Clamp01(elapsed / 0.36f);
            bool puffVisible = puffT < 1f;
            float dragFactor = (1f - Mathf.Exp(-6.5f * elapsed)) / 6.5f;
            float puffAlpha = Mathf.Sin(Mathf.Min(1f, puffT * 3.5f) * Mathf.PI * 0.5f) * (1f - puffT) * (1f - puffT);
            for (int i = 0; i < PuffCount; i++)
            {
                slot.PuffRenderers[i].enabled = puffVisible;
                if (!puffVisible)
                    continue;

                Vector3 pos = slot.Origin + slot.PuffVelocities[i] * dragFactor;
                float size = slot.PuffScales[i] * Mathf.Lerp(0.65f, 1.85f, EaseOutCubic(puffT));
                Transform pt = slot.PuffTransforms[i];
                pt.SetPositionAndRotation(pos, billboard);
                pt.localScale = new Vector3(size, size, 1f);
                ApplyColor(slot.PuffRenderers[i], PuffColor, puffAlpha);
            }

            // 6) 어두운 실내에서도 타격이 읽히는 짧은 점광원 플래시 (0.10초)
            float lightT = Mathf.Clamp01(elapsed / (isBat ? 0.14f : 0.10f));
            bool lightOn = lightT < 1f;
            slot.FlashLight.enabled = lightOn;
            if (lightOn)
                slot.FlashLight.intensity = (isBat ? 6.2f : 2.8f) * (1f - lightT) * (1f - lightT);
        }

        private void ApplyColor(MeshRenderer renderer, Color baseColor, float alphaScale)
        {
            Color color = baseColor;
            color.a = Mathf.Clamp01(baseColor.a * alphaScale);
            _propertyBlock.SetColor(ColorId, color);
            renderer.SetPropertyBlock(_propertyBlock);
        }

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
            DestroyAsset(ref _shoveSfxClip);
            DestroyAsset(ref _batHitSfxClip);
            DestroyAsset(ref _batSwingSfxClip);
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
            var mesh = new Mesh { name = "ShoveRingRuntimeMesh" };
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

        /// <summary>원점에서 +Z로 뻗는 십자 교차 2면 테이퍼드 줄기 — 어느 각도에서도 납작해지지 않는다.</summary>
        private static Mesh CreateStreakMesh()
        {
            var mesh = new Mesh { name = "ShoveStreakRuntimeMesh" };
            var vertices = new[]
            {
                // 수평 리본 (XZ)
                new Vector3(0f, 0f, 0f),
                new Vector3(-0.5f, 0f, 0.35f),
                new Vector3(0.5f, 0f, 0.35f),
                new Vector3(0f, 0f, 1f),
                // 수직 리본 (YZ)
                new Vector3(0f, 0f, 0f),
                new Vector3(0f, -0.5f, 0.35f),
                new Vector3(0f, 0.5f, 0.35f),
                new Vector3(0f, 0f, 1f),
            };
            var uvs = new[]
            {
                new Vector2(0.5f, 0.1f), new Vector2(0.15f, 0.5f), new Vector2(0.85f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.1f), new Vector2(0.15f, 0.5f), new Vector2(0.85f, 0.5f), new Vector2(0.5f, 0.5f),
            };
            var triangles = new[]
            {
                0, 1, 2, 1, 3, 2,
                4, 5, 6, 5, 7, 6,
            };

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateQuadMesh()
        {
            var mesh = new Mesh { name = "ShoveQuadRuntimeMesh" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Texture2D CreateSoftGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ShoveGlowRuntimeTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float falloff = Mathf.Clamp01(1f - dist);
                    float alpha = falloff * falloff * (3f - 2f * falloff);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateRingBandTexture(int size)
        {
            var tex = new Texture2D(4, size, TextureFormat.RGBA32, false)
            {
                name = "ShoveRingRuntimeTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color32[4 * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float v = y * inv; // 0 = 안쪽 테두리, 1 = 바깥쪽 테두리
                // 바깥쪽에 가까운 날카로운 코어 + 안쪽으로 부드럽게 번지는 충격파 단면
                float core = Mathf.Exp(-Mathf.Pow((v - 0.72f) / 0.16f, 2f));
                float edgeFade = Mathf.Clamp01(v * 3.5f) * Mathf.Clamp01((1f - v) * 6f);
                float alpha = Mathf.Clamp01(core * 0.95f + edgeFade * 0.30f) * edgeFade;
                byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                for (int x = 0; x < 4; x++)
                    pixels[y * 4 + x] = new Color32(255, 255, 255, a);
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
