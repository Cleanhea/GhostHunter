using System;
using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Settings;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GhostHunter.Gameplay.Casino
{
    public enum CasinoSfx : byte
    {
        LeverPull = 0,
        ReelTick = 1,
        ReelStopLow = 2,
        ReelStopMid = 3,
        ReelStopHigh = 4,
        Anticipation = 5,
        SlotWinSmall = 6,
        SlotWinBig = 7,
        SlotJackpot = 8,
        CoinClink = 9,
        CardSlide = 10,
        CardFlip = 11,
        ChipClack = 12,
        BustThud = 13,
        BlackjackFanfare = 14,
        ImpactBass = 15,
        Heartbeat = 16,
        JackpotSiren = 17,
        CashBurst = 18,
        CardSlap = 19,
        RouletteBallLaunch = 20,
        RouletteBallRoll = 21,
        RouletteBallBounce = 22,
        RouletteBallSettle = 23,
        RouletteCroupierBell = 24,
        RaceBugle = 25,
        RaceGateClang = 26,
        RaceGallopLoop = 27,
        RaceCrowdRoar = 28,
        RaceFinishBell = 29,
    }

    /// <summary>
    /// 카지노 전용 절차 합성 효과음 뱅크(레버·릴 틱/정지·서스펜스·잭팟 팡파르·코인·카드 슬라이드/플립/슬랩·세라믹 칩·서브베이스 임팩트·심박·사이렌).
    /// 오디오 파일 없이 런타임 PCM 합성으로 3D 공간 재생하며 사용자 SFX 볼륨(<see cref="IUserSettings.SfxVolume"/>)을 따른다.
    /// </summary>
    public sealed partial class CasinoSoundBank : IDisposable
    {
        private const int SampleRate = 44100;
        private const int VoicePoolSize = 24;

        private const int ClipCount = 30;

        private readonly AudioClip[] _clips = new AudioClip[ClipCount];
        private readonly List<AudioSource> _voices = new();
        private readonly Transform _poolRoot;
        private readonly IUserSettings _userSettings;
        private int _nextVoice;
        private bool _disposed;

        public CasinoSoundBank(Transform parent)
        {
            Services.TryGet(out _userSettings);
            var go = new GameObject("CasinoAudioPool");
            if (parent != null)
                go.transform.SetParent(parent, false);
            _poolRoot = go.transform;

            for (int i = 0; i < VoicePoolSize; i++)
            {
                var voiceObj = new GameObject($"CasinoVoice_{i}");
                voiceObj.transform.SetParent(_poolRoot, false);
                AudioSource src = voiceObj.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 2.5f;
                src.maxDistance = 20f;
                src.dopplerLevel = 0f;
                _voices.Add(src);
            }

            BuildClips();
        }

        public void PlayAt(CasinoSfx sfx, Vector3 worldPosition, float volume = 0.75f, float pitch = 1f, float spatialBlend = 0.85f)
        {
            if (_disposed || _voices.Count == 0)
                return;
            int idx = (int)sfx;
            if (idx < 0 || idx >= _clips.Length || _clips[idx] == null)
                return;

            float sfxScale = _userSettings != null ? _userSettings.SfxVolume : 1f;
            float finalVol = Mathf.Clamp01(volume * sfxScale);
            if (finalVol <= 0.001f)
                return;

            AudioSource src = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Count;
            if (src == null)
                return;

            src.transform.position = worldPosition;
            src.spatialBlend = Mathf.Clamp01(spatialBlend);
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            src.volume = finalVol;
            src.clip = _clips[idx];
            src.Play();
        }

        /// <summary>루프 재생처럼 소품이 직접 AudioSource 를 쓰는 경우를 위한 원본 클립(없으면 null).</summary>
        public AudioClip GetClip(CasinoSfx sfx)
        {
            int idx = (int)sfx;
            return !_disposed && idx >= 0 && idx < _clips.Length ? _clips[idx] : null;
        }

        /// <summary>사용자 효과음 볼륨 배율(0~1).</summary>
        public float SfxVolumeScale => _userSettings != null ? _userSettings.SfxVolume : 1f;

        /// <summary>로컬 플레이어 전용 2D 전면 타격음(공간 감쇠 없이 최대 펀치).</summary>
        public void Play2D(CasinoSfx sfx, float volume = 0.82f, float pitch = 1f)
        {
            PlayAt(sfx, _poolRoot != null ? _poolRoot.position : Vector3.zero, volume, pitch, 0f);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            for (int i = 0; i < _clips.Length; i++)
            {
                if (_clips[i] != null)
                {
                    if (Application.isPlaying)
                        Object.Destroy(_clips[i]);
                    else
                        Object.DestroyImmediate(_clips[i]);
                    _clips[i] = null;
                }
            }
            if (_poolRoot != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(_poolRoot.gameObject);
                else
                    Object.DestroyImmediate(_poolRoot.gameObject);
            }
            _voices.Clear();
        }

        private void BuildClips()
        {
            _clips[(int)CasinoSfx.LeverPull] = BuildLeverPull();
            _clips[(int)CasinoSfx.ReelTick] = BuildReelTick();
            _clips[(int)CasinoSfx.ReelStopLow] = BuildReelStop(138f, 440f, 0.85f);
            _clips[(int)CasinoSfx.ReelStopMid] = BuildReelStop(168f, 523.25f, 0.92f);
            _clips[(int)CasinoSfx.ReelStopHigh] = BuildReelStop(198f, 659.25f, 1.0f);
            _clips[(int)CasinoSfx.Anticipation] = BuildAnticipation();
            _clips[(int)CasinoSfx.SlotWinSmall] = BuildChordArp("SFX_Casino_WinSmall", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.068f, 0.30f, 0.48f, subKick: true);
            _clips[(int)CasinoSfx.SlotWinBig] = BuildChordArp("SFX_Casino_WinBig", new[] { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f, 1567.98f, 2093f }, 0.062f, 0.42f, 0.54f, subKick: true);
            _clips[(int)CasinoSfx.SlotJackpot] = BuildJackpotFanfare();
            _clips[(int)CasinoSfx.CoinClink] = BuildCoinClink();
            _clips[(int)CasinoSfx.CardSlide] = BuildCardSlide();
            _clips[(int)CasinoSfx.CardFlip] = BuildCardFlip();
            _clips[(int)CasinoSfx.ChipClack] = BuildChipClack();
            _clips[(int)CasinoSfx.BustThud] = BuildBustThud();
            _clips[(int)CasinoSfx.BlackjackFanfare] = BuildChordArp("SFX_Casino_Blackjack", new[] { 440f, 554.37f, 659.25f, 880f, 1108.73f, 1318.5f, 1760f }, 0.058f, 0.52f, 0.56f, subKick: true);
            _clips[(int)CasinoSfx.ImpactBass] = BuildImpactBass();
            _clips[(int)CasinoSfx.Heartbeat] = BuildHeartbeat();
            _clips[(int)CasinoSfx.JackpotSiren] = BuildJackpotSiren();
            _clips[(int)CasinoSfx.CashBurst] = BuildCashBurst();
            _clips[(int)CasinoSfx.CardSlap] = BuildCardSlap();
            _clips[(int)CasinoSfx.RouletteBallLaunch] = BuildBallLaunch();
            _clips[(int)CasinoSfx.RouletteBallRoll] = BuildBallRoll();
            _clips[(int)CasinoSfx.RouletteBallBounce] = BuildBallBounce(1);
            _clips[(int)CasinoSfx.RouletteBallSettle] = BuildBallSettle();
            _clips[(int)CasinoSfx.RouletteCroupierBell] = BuildCroupierBell();
            _clips[(int)CasinoSfx.RaceBugle] = BuildRaceBugle();
            _clips[(int)CasinoSfx.RaceGateClang] = BuildGateClang();
            _clips[(int)CasinoSfx.RaceGallopLoop] = BuildGallopLoop();
            _clips[(int)CasinoSfx.RaceCrowdRoar] = BuildCrowdRoar();
            _clips[(int)CasinoSfx.RaceFinishBell] = BuildFinishBell();
        }

        private static AudioClip CreateClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float SoftClip(float x) => (float)Math.Tanh(x);

        private static AudioClip BuildLeverPull()
        {
            int n = (int)(SampleRate * 0.26f);
            var s = new float[n];
            var rng = new System.Random(101);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float ratchet = 0f;
                for (int k = 0; k < 3; k++)
                {
                    float dt = t - k * 0.042f;
                    if (dt >= 0f && dt < 0.025f)
                        ratchet += Mathf.Sin(dt * 2f * Mathf.PI * (820f + k * 110f)) * Mathf.Exp(-dt * 150f) * 0.42f;
                }
                float clunkT = t - 0.13f;
                float clunk = clunkT >= 0f
                    ? (Mathf.Sin(clunkT * 2f * Mathf.PI * Mathf.Max(42f, 155f - clunkT * 360f)) * 0.68f
                       + ((float)rng.NextDouble() * 2f - 1f) * 0.18f) * Mathf.Exp(-clunkT * 24f)
                    : 0f;
                s[i] = SoftClip((ratchet + clunk) * 1.15f) * 0.92f;
            }
            return CreateClip("SFX_Casino_LeverPull", s);
        }

        private static AudioClip BuildReelTick()
        {
            int n = (int)(SampleRate * 0.030f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 195f);
                s[i] = (Mathf.Sin(t * 2f * Mathf.PI * 1420f) * 0.48f + Mathf.Sin(t * 2f * Mathf.PI * 2840f) * 0.28f) * env * 0.50f;
            }
            return CreateClip("SFX_Casino_ReelTick", s);
        }

        private static AudioClip BuildReelStop(float thudFreq, float chimeFreq, float punch)
        {
            int n = (int)(SampleRate * 0.22f);
            var s = new float[n];
            var rng = new System.Random((int)thudFreq + 404);
            float subPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                // 묵직한 기계식 래치 서브-슬램 + 금속 벨 공명.
                float subFreq = Mathf.Lerp(thudFreq, 46f, Mathf.Clamp01(t / 0.085f));
                subPhase += subFreq * 2f * Mathf.PI / SampleRate;
                float sub = Mathf.Sin(subPhase) * Mathf.Exp(-t * 26f) * 0.72f * punch;
                float click = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 260f) * 0.45f * punch;
                float ping = (Mathf.Sin(t * 2f * Mathf.PI * chimeFreq) * 0.34f
                    + Mathf.Sin(t * 2f * Mathf.PI * chimeFreq * 2.0f) * 0.14f
                    + Mathf.Sin(t * 2f * Mathf.PI * chimeFreq * 3.01f) * 0.06f)
                    * Mathf.Exp(-t * 18f);
                s[i] = SoftClip((sub + click + ping) * 1.25f) * 0.94f;
            }
            return CreateClip($"SFX_Casino_ReelStop_{thudFreq}", s);
        }

        private static AudioClip BuildAnticipation()
        {
            int n = (int)(SampleRate * 0.88f);
            var s = new float[n];
            float phase = 0f;
            float subPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float prog = t / 0.88f;
                float freq = Mathf.Lerp(340f, 1480f, prog * prog);
                phase += freq * 2f * Mathf.PI / SampleRate;
                float subFreq = Mathf.Lerp(62f, 128f, prog);
                subPhase += subFreq * 2f * Mathf.PI / SampleRate;
                float pulse = 0.55f + 0.45f * Mathf.Sin(t * 2f * Mathf.PI * (9f + prog * 18f));
                float env = Mathf.Sin(Mathf.Clamp01(prog) * Mathf.PI * 0.92f) * (0.28f + 0.24f * prog);
                float tone = Mathf.Sin(phase) * 0.55f + Mathf.Sin(phase * 1.5f) * 0.30f + Mathf.Sin(phase * 2.02f) * 0.15f;
                float rumble = Mathf.Sin(subPhase) * 0.34f * prog;
                s[i] = SoftClip((tone * pulse + rumble) * env * 1.4f) * 0.90f;
            }
            return CreateClip("SFX_Casino_Anticipation", s);
        }

        private static AudioClip BuildChordArp(string name, float[] notes, float stepSec, float noteDur, float gain, bool subKick)
        {
            float totalSec = notes.Length * stepSec + noteDur;
            int n = (int)(SampleRate * totalSec);
            var s = new float[n];
            float subPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                if (!subKick)
                    break;
                float t = (float)i / SampleRate;
                if (t > 0.32f)
                    break;
                float f = Mathf.Lerp(118f, 38f, Mathf.Clamp01(t / 0.14f));
                subPhase += f * 2f * Mathf.PI / SampleRate;
                s[i] += Mathf.Sin(subPhase) * Mathf.Exp(-t * 11f) * 0.52f;
            }

            for (int k = 0; k < notes.Length; k++)
            {
                float start = k * stepSec;
                int i0 = (int)(start * SampleRate);
                int i1 = Mathf.Min(n, (int)((start + noteDur) * SampleRate));
                float f = notes[k];
                for (int i = i0; i < i1; i++)
                {
                    float dt = (float)(i - i0) / SampleRate;
                    float attack = Mathf.Clamp01(dt / 0.005f);
                    float env = attack * Mathf.Exp(-dt * 7.2f);
                    float tone = Mathf.Sin(dt * 2f * Mathf.PI * f) * 0.62f
                        + Mathf.Sin(dt * 2f * Mathf.PI * f * 2f) * 0.26f
                        + Mathf.Sin(dt * 2f * Mathf.PI * f * 3f) * 0.12f;
                    s[i] += tone * env * gain;
                }
            }
            for (int i = 0; i < n; i++)
                s[i] = SoftClip(s[i] * 1.12f) * 0.94f;
            return CreateClip(name, s);
        }

        private static AudioClip BuildJackpotFanfare()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f, 783.99f, 1046.5f, 1318.5f, 1567.98f, 2093f, 2637f };
            float totalSec = 2.05f;
            int n = (int)(SampleRate * totalSec);
            var s = new float[n];
            float subPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                // 3단 서브-베이스 드롭(0s, 0.44s, 0.88s)으로 가슴 울리는 잭팟 타격감.
                float beatT = t < 0.44f ? t : (t < 0.88f ? t - 0.44f : (t < 1.50f ? t - 0.88f : 10f));
                if (beatT < 0.40f)
                {
                    float sf = Mathf.Lerp(125f, 36f, Mathf.Clamp01(beatT / 0.14f));
                    subPhase += sf * 2f * Mathf.PI / SampleRate;
                    s[i] += Mathf.Sin(subPhase) * Mathf.Exp(-beatT * 9.5f) * 0.56f;
                }
            }

            for (int k = 0; k < notes.Length; k++)
            {
                float start = k * 0.105f;
                float dur = k >= notes.Length - 2 ? 0.82f : 0.38f;
                int i0 = (int)(start * SampleRate);
                int i1 = Mathf.Min(n, (int)((start + dur) * SampleRate));
                float f = notes[k];
                for (int i = i0; i < i1; i++)
                {
                    float dt = (float)(i - i0) / SampleRate;
                    float env = Mathf.Clamp01(dt / 0.004f) * Mathf.Exp(-dt * (k >= notes.Length - 2 ? 3.4f : 6.8f));
                    float shimmer = 0.85f + 0.15f * Mathf.Sin(dt * 2f * Mathf.PI * 16f);
                    float bell = Mathf.Sin(dt * 2f * Mathf.PI * f) * 0.56f
                        + Mathf.Sin(dt * 2f * Mathf.PI * f * 2.0f) * 0.28f
                        + Mathf.Sin(dt * 2f * Mathf.PI * f * 2.76f) * 0.16f;
                    s[i] += bell * shimmer * env * 0.48f;
                }
            }
            for (int i = 0; i < n; i++)
                s[i] = SoftClip(s[i] * 1.18f) * 0.95f;
            return CreateClip("SFX_Casino_Jackpot", s);
        }

        private static AudioClip BuildCoinClink()
        {
            int n = (int)(SampleRate * 0.18f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 25f);
                float tone = Mathf.Sin(t * 2f * Mathf.PI * 3150f) * 0.48f
                    + Mathf.Sin(t * 2f * Mathf.PI * 4890f) * 0.34f
                    + Mathf.Sin(t * 2f * Mathf.PI * 6820f) * 0.20f;
                s[i] = tone * env * 0.46f;
            }
            return CreateClip("SFX_Casino_CoinClink", s);
        }

        private static AudioClip BuildCardSlide()
        {
            int n = (int)(SampleRate * 0.13f);
            var s = new float[n];
            var rng = new System.Random(202);
            float lp = 0f;
            float hp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.13f) * Mathf.PI);
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp = lp * 0.72f + noise * 0.28f;
                float bp = lp - hp;
                hp = hp * 0.92f + lp * 0.08f;
                s[i] = Mathf.Clamp(bp * env * 0.68f, -0.9f, 0.9f);
            }
            return CreateClip("SFX_Casino_CardSlide", s);
        }

        private static AudioClip BuildCardFlip()
        {
            int n = (int)(SampleRate * 0.11f);
            var s = new float[n];
            var rng = new System.Random(303);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 48f);
                float snap = Mathf.Sin(t * 2f * Mathf.PI * 960f) * Mathf.Exp(-t * 88f) * 0.42f;
                float punch = Mathf.Sin(t * 2f * Mathf.PI * 155f) * Mathf.Exp(-t * 55f) * 0.40f;
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp = lp * 0.52f + noise * 0.48f;
                s[i] = SoftClip((snap + punch + lp * env * 0.52f) * 1.15f) * 0.94f;
            }
            return CreateClip("SFX_Casino_CardFlip", s);
        }

        private static AudioClip BuildChipClack()
        {
            int n = (int)(SampleRate * 0.095f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float c1 = (Mathf.Sin(t * 2f * Mathf.PI * 2450f) * 0.5f + Mathf.Sin(t * 2f * Mathf.PI * 5180f) * 0.35f) * Mathf.Exp(-t * 95f);
                float t2 = t - 0.022f;
                float c2 = t2 >= 0f
                    ? (Mathf.Sin(t2 * 2f * Mathf.PI * 2680f) * 0.42f + Mathf.Sin(t2 * 2f * Mathf.PI * 5420f) * 0.28f) * Mathf.Exp(-t2 * 110f)
                    : 0f;
                s[i] = Mathf.Clamp((c1 + c2) * 0.58f, -0.95f, 0.95f);
            }
            return CreateClip("SFX_Casino_ChipClack", s);
        }

        private static AudioClip BuildBustThud()
        {
            int n = (int)(SampleRate * 0.48f);
            var s = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float dropF = Mathf.Lerp(155f, 44f, Mathf.Clamp01(t / 0.26f));
                phase += dropF * 2f * Mathf.PI / SampleRate;
                float sub = Mathf.Sin(phase) * Mathf.Exp(-t * 6.5f) * 0.65f;
                float n1 = Mathf.Sin(t * 2f * Mathf.PI * 233.08f) * Mathf.Exp(-t * 8.5f) * 0.36f;
                float t2 = t - 0.12f;
                float n2 = t2 >= 0f ? Mathf.Sin(t2 * 2f * Mathf.PI * 164.81f) * Mathf.Exp(-t2 * 6.5f) * 0.44f : 0f;
                s[i] = SoftClip((sub + n1 + n2) * 1.2f) * 0.94f;
            }
            return CreateClip("SFX_Casino_BustThud", s);
        }

        private static AudioClip BuildImpactBass()
        {
            int n = (int)(SampleRate * 0.44f);
            var s = new float[n];
            var rng = new System.Random(505);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float freq = Mathf.Lerp(132f, 34f, Mathf.Pow(Mathf.Clamp01(t / 0.18f), 0.65f));
                phase += freq * 2f * Mathf.PI / SampleRate;
                float body = Mathf.Sin(phase) * Mathf.Exp(-t * 7.5f) * 0.92f;
                float overtone = Mathf.Sin(phase * 2f) * Mathf.Exp(-t * 18f) * 0.32f;
                float snap = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 210f) * 0.62f;
                s[i] = SoftClip((body + overtone + snap) * 1.45f) * 0.96f;
            }
            return CreateClip("SFX_Casino_ImpactBass", s);
        }

        private static AudioClip BuildHeartbeat()
        {
            int n = (int)(SampleRate * 0.28f);
            var s = new float[n];
            float p1 = 0f;
            float p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                // lub (0.00s) + dub (0.105s) 저역 심박 2연타.
                float lub = 0f;
                if (t < 0.11f)
                {
                    float f1 = Mathf.Lerp(82f, 44f, t / 0.11f);
                    p1 += f1 * 2f * Mathf.PI / SampleRate;
                    lub = Mathf.Sin(p1) * Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 28f) * 0.85f;
                }
                float dub = 0f;
                float dt2 = t - 0.105f;
                if (dt2 >= 0f && dt2 < 0.16f)
                {
                    float f2 = Mathf.Lerp(68f, 38f, dt2 / 0.16f);
                    p2 += f2 * 2f * Mathf.PI / SampleRate;
                    dub = Mathf.Sin(p2) * Mathf.Clamp01(dt2 / 0.008f) * Mathf.Exp(-dt2 * 24f) * 0.68f;
                }
                s[i] = SoftClip((lub + dub) * 1.35f) * 0.94f;
            }
            return CreateClip("SFX_Casino_Heartbeat", s);
        }

        private static AudioClip BuildJackpotSiren()
        {
            int n = (int)(SampleRate * 1.35f);
            var s = new float[n];
            float p1 = 0f;
            float p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float sweep = 0.5f + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * 5.5f);
                float f1 = Mathf.Lerp(880f, 1760f, sweep);
                float f2 = Mathf.Lerp(1318.5f, 2637f, 1f - sweep);
                p1 += f1 * 2f * Mathf.PI / SampleRate;
                p2 += f2 * 2f * Mathf.PI / SampleRate;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((1.35f - t) / 0.25f);
                float gate = 0.65f + 0.35f * Mathf.Sin(t * 2f * Mathf.PI * 22f);
                float bell = (Mathf.Sin(p1) * 0.45f + Mathf.Sin(p2) * 0.32f + Mathf.Sin(p1 * 2f) * 0.14f);
                s[i] = SoftClip(bell * gate * env * 0.72f) * 0.86f;
            }
            return CreateClip("SFX_Casino_JackpotSiren", s);
        }

        private static AudioClip BuildCashBurst()
        {
            int n = (int)(SampleRate * 0.55f);
            var s = new float[n];
            var rng = new System.Random(707);
            float[] pings = { 2637f, 3136f, 3520f, 4186f, 5274f, 6272f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                // 초반 팡 터지는 콘페티 스냅 + 6연속 하이 메탈 코인 캐스케이드.
                float pop = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 44f) * 0.55f;
                float chimes = 0f;
                for (int k = 0; k < pings.Length; k++)
                {
                    float dt = t - k * 0.048f;
                    if (dt >= 0f && dt < 0.24f)
                        chimes += Mathf.Sin(dt * 2f * Mathf.PI * pings[k]) * Mathf.Exp(-dt * 22f) * 0.24f;
                }
                s[i] = SoftClip((pop + chimes) * 1.15f) * 0.92f;
            }
            return CreateClip("SFX_Casino_CashBurst", s);
        }

        private static AudioClip BuildCardSlap()
        {
            int n = (int)(SampleRate * 0.09f);
            var s = new float[n];
            var rng = new System.Random(808);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float thump = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Max(65f, 165f - t * 900f)) * Mathf.Exp(-t * 58f) * 0.58f;
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp = lp * 0.42f + noise * 0.58f;
                float crack = lp * Mathf.Exp(-t * 145f) * 0.58f;
                s[i] = SoftClip((thump + crack) * 1.25f) * 0.92f;
            }
            return CreateClip("SFX_Casino_CardSlap", s);
        }
    }
}
