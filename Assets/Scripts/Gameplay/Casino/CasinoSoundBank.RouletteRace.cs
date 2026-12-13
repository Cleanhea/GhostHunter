using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>룰렛(공 발사·굴림·튕김·안착·노 모어 벳 벨)과 경마(나팔·게이트·말발굽 루프·관중 함성·결승 벨) 절차 합성음.</summary>
    public sealed partial class CasinoSoundBank
    {
        /// <summary>공 굴림 클립 길이(초) — 실제 스핀 시간에 맞춰 재생 피치로 늘이고 줄인다.</summary>
        public const float BallRollClipSeconds = 7.2f;

        private static AudioClip BuildBallLaunch()
        {
            int n = (int)(SampleRate * 0.46f);
            var s = new float[n];
            var rng = new System.Random(1101);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float noise = (float)rng.NextDouble() * 2f - 1f;
                float cut = Mathf.Lerp(0.55f, 0.12f, t / 0.46f);
                lp += (noise - lp) * cut;
                float whoosh = lp * Mathf.Sin(Mathf.Clamp01(t / 0.46f) * Mathf.PI) * 0.75f;
                float flick = Mathf.Sin(t * 2f * Mathf.PI * 2600f) * Mathf.Exp(-t * 160f) * 0.55f;
                s[i] = SoftClip((whoosh + flick) * 1.2f) * 0.9f;
            }
            return CreateClip("SFX_Casino_RouletteLaunch", s);
        }

        private static AudioClip BuildBallRoll()
        {
            float dur = BallRollClipSeconds;
            int n = (int)(SampleRate * dur);
            var s = new float[n];
            var rng = new System.Random(1202);
            float lp = 0f;
            float bp = 0f;
            float revPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float prog = t / dur;
                // 공 회전 속도: 초당 3바퀴 → 0.6바퀴로 감속, 회전마다 미세 요철 리듬.
                float revHz = Mathf.Lerp(3.1f, 0.6f, Mathf.Pow(prog, 0.8f));
                revPhase += revHz / SampleRate;
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp += (noise - lp) * 0.08f;
                bp += (lp - bp) * 0.012f;
                float rumble = (lp - bp) * (0.85f + 0.15f * Mathf.Sin(revPhase * 2f * Mathf.PI));
                float hum = Mathf.Sin(revPhase * 2f * Mathf.PI * 14f) * 0.06f * (1f - prog);
                float env = Mathf.Clamp01(t / 0.08f) * Mathf.Lerp(1f, 0.25f, prog) * Mathf.Clamp01((dur - t) / 0.4f);
                float sample = (rumble * 1.6f + hum) * env;
                // 포켓 칸막이 틱은 휠 애니메이션이 튕길 때마다 BuildBallBounce 를 따로 재생한다.
                s[i] = SoftClip(sample * 1.4f) * 0.85f;
            }
            return CreateClip("SFX_Casino_RouletteRoll", s);
        }

        private static AudioClip BuildBallBounce(int variant)
        {
            int n = (int)(SampleRate * 0.12f);
            var s = new float[n];
            var rng = new System.Random(1300 + variant);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float click = (Mathf.Sin(t * 2f * Mathf.PI * 2900f) * 0.55f + Mathf.Sin(t * 2f * Mathf.PI * 5650f) * 0.32f)
                    * Mathf.Exp(-t * 85f);
                float body = Mathf.Sin(t * 2f * Mathf.PI * 820f) * Mathf.Exp(-t * 55f) * 0.25f;
                float noise = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 300f) * 0.4f;
                s[i] = SoftClip((click + body + noise) * 1.15f) * 0.9f;
            }
            return CreateClip("SFX_Casino_RouletteBounce", s);
        }

        private static AudioClip BuildBallSettle()
        {
            int n = (int)(SampleRate * 0.62f);
            var s = new float[n];
            float[] hits = { 0f, 0.11f, 0.19f, 0.25f, 0.29f };
            float[] gains = { 1f, 0.72f, 0.5f, 0.34f, 0.22f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float v = 0f;
                for (int k = 0; k < hits.Length; k++)
                {
                    float dt = t - hits[k];
                    if (dt < 0f || dt > 0.12f)
                        continue;
                    v += (Mathf.Sin(dt * 2f * Mathf.PI * (2500f - k * 160f)) * 0.5f
                        + Mathf.Sin(dt * 2f * Mathf.PI * (4800f - k * 240f)) * 0.25f)
                        * Mathf.Exp(-dt * 90f) * gains[k];
                }
                float thudT = t - 0.30f;
                if (thudT >= 0f)
                    v += Mathf.Sin(thudT * 2f * Mathf.PI * Mathf.Lerp(220f, 120f, Mathf.Clamp01(thudT / 0.15f))) * Mathf.Exp(-thudT * 22f) * 0.35f;
                s[i] = SoftClip(v * 1.2f) * 0.9f;
            }
            return CreateClip("SFX_Casino_RouletteSettle", s);
        }

        private static AudioClip BuildCroupierBell()
        {
            int n = (int)(SampleRate * 1.1f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t / 0.003f) * Mathf.Exp(-t * 3.4f);
                float bell = Mathf.Sin(t * 2f * Mathf.PI * 1318.5f) * 0.52f
                    + Mathf.Sin(t * 2f * Mathf.PI * 2637f) * 0.18f
                    + Mathf.Sin(t * 2f * Mathf.PI * 3622f) * 0.12f * Mathf.Exp(-t * 6f)
                    + Mathf.Sin(t * 2f * Mathf.PI * 659.25f) * 0.14f;
                s[i] = SoftClip(bell * env * 1.1f) * 0.85f;
            }
            return CreateClip("SFX_Casino_CroupierBell", s);
        }

        /// <summary>경주 시작 알림 나팔(직접 만든 짧은 금관 팡파르 모티프).</summary>
        private static AudioClip BuildRaceBugle()
        {
            // (주파수, 시작, 길이)
            (float f, float start, float dur)[] notes =
            {
                (392.00f, 0.00f, 0.16f),
                (523.25f, 0.18f, 0.16f),
                (659.25f, 0.36f, 0.16f),
                (783.99f, 0.54f, 0.34f),
                (659.25f, 0.92f, 0.14f),
                (783.99f, 1.08f, 0.14f),
                (1046.50f, 1.26f, 1.05f),
            };
            float total = 2.5f;
            int n = (int)(SampleRate * total);
            var s = new float[n];
            for (int k = 0; k < notes.Length; k++)
            {
                (float f, float start, float dur) = notes[k];
                int i0 = (int)(start * SampleRate);
                int i1 = Mathf.Min(n, (int)((start + dur + 0.08f) * SampleRate));
                float phase = 0f;
                for (int i = i0; i < i1; i++)
                {
                    float dt = (float)(i - i0) / SampleRate;
                    float vib = 1f + 0.006f * Mathf.Sin(dt * 2f * Mathf.PI * 5.5f) * Mathf.Clamp01(dt / 0.2f);
                    phase += f * vib / SampleRate;
                    float attack = Mathf.Clamp01(dt / 0.025f);
                    float release = Mathf.Clamp01((dur + 0.08f - dt) / 0.08f);
                    // 금관: 홀수·짝수 배음 + 어택 순간 밝기 상승.
                    float bright = 0.6f + 0.4f * Mathf.Clamp01(dt / 0.06f);
                    float tone = Mathf.Sin(phase * 2f * Mathf.PI) * 0.50f
                        + Mathf.Sin(phase * 4f * Mathf.PI) * 0.30f * bright
                        + Mathf.Sin(phase * 6f * Mathf.PI) * 0.18f * bright
                        + Mathf.Sin(phase * 8f * Mathf.PI) * 0.10f * bright
                        + Mathf.Sin(phase * 10f * Mathf.PI) * 0.05f * bright;
                    s[i] += tone * attack * release * 0.42f;
                }
            }
            for (int i = 0; i < n; i++)
                s[i] = SoftClip(s[i] * 1.25f) * 0.88f;
            return CreateClip("SFX_Casino_RaceBugle", s);
        }

        private static AudioClip BuildGateClang()
        {
            int n = (int)(SampleRate * 0.62f);
            var s = new float[n];
            var rng = new System.Random(1407);
            float[] partials = { 520f, 1243f, 2011f, 3382f, 4710f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float v = 0f;
                for (int k = 0; k < partials.Length; k++)
                    v += Mathf.Sin(t * 2f * Mathf.PI * partials[k]) * Mathf.Exp(-t * (6f + k * 4f)) * (0.42f - k * 0.06f);
                float bang = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 70f) * 0.6f;
                float thump = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(150f, 70f, Mathf.Clamp01(t / 0.1f))) * Mathf.Exp(-t * 18f) * 0.5f;
                s[i] = SoftClip((v + bang + thump) * 1.15f) * 0.9f;
            }
            return CreateClip("SFX_Casino_RaceGateClang", s);
        }

        /// <summary>여러 마리 말발굽(4박 갤럽) 이음매 없는 0.48초 루프.</summary>
        private static AudioClip BuildGallopLoop()
        {
            const float loop = 0.48f;
            int n = (int)(SampleRate * loop);
            var s = new float[n];
            var rng = new System.Random(1509);
            // 세 무리의 말이 살짝 어긋난 리듬으로 달린다.
            float[] groupOffsets = { 0f, 0.137f, 0.291f };
            float[] beat = { 0f, 0.055f, 0.105f, 0.205f };
            float[] beatGain = { 0.75f, 0.6f, 0.9f, 1f };
            var noiseBuf = new float[n];
            for (int i = 0; i < n; i++)
                noiseBuf[i] = (float)rng.NextDouble() * 2f - 1f;

            for (int g = 0; g < groupOffsets.Length; g++)
            {
                for (int b = 0; b < beat.Length; b++)
                {
                    float start = Mathf.Repeat(groupOffsets[g] + beat[b], loop);
                    int i0 = (int)(start * SampleRate);
                    int len = (int)(0.07f * SampleRate);
                    float lp = 0f;
                    for (int j = 0; j < len; j++)
                    {
                        int i = (i0 + j) % n;
                        float t = (float)j / SampleRate;
                        float thud = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(140f, 70f, t / 0.07f)) * Mathf.Exp(-t * 55f);
                        lp += (noiseBuf[(i * 7 + g * 131) % n] - lp) * 0.35f;
                        float dirt = lp * Mathf.Exp(-t * 90f) * 0.6f;
                        s[i] += (thud * 0.7f + dirt) * beatGain[b] * (0.8f - g * 0.15f) * 0.5f;
                    }
                }
            }
            for (int i = 0; i < n; i++)
                s[i] = SoftClip(s[i] * 1.3f) * 0.9f;
            return CreateClip("SFX_Casino_RaceGallopLoop", s);
        }

        private static AudioClip BuildCrowdRoar()
        {
            float dur = 3.6f;
            int n = (int)(SampleRate * dur);
            var s = new float[n];
            var rng = new System.Random(1611);
            float lp1 = 0f, lp2 = 0f, hp = 0f;
            float f1 = 0f, f2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp1 += (noise - lp1) * 0.22f;
                lp2 += (lp1 - lp2) * 0.22f;
                hp += (lp2 - hp) * 0.02f;
                float band = lp2 - hp;
                // 함성 모음 포먼트 느낌: 느린 진폭 요동 2개.
                f1 += (2.3f + 0.7f * Mathf.Sin(t * 0.9f)) / SampleRate;
                f2 += (3.7f + 1.1f * Mathf.Sin(t * 1.3f + 1f)) / SampleRate;
                float swell = 0.75f + 0.15f * Mathf.Sin(f1 * 2f * Mathf.PI) + 0.10f * Mathf.Sin(f2 * 2f * Mathf.PI);
                float env = Mathf.SmoothStep(0f, 1f, t / 0.9f) * Mathf.Clamp01((dur - t) / 1.1f);
                s[i] = SoftClip(band * swell * env * 3.2f) * 0.82f;
            }
            return CreateClip("SFX_Casino_RaceCrowdRoar", s);
        }

        private static AudioClip BuildFinishBell()
        {
            int n = (int)(SampleRate * 1.3f);
            var s = new float[n];
            float[] strikes = { 0f, 0.22f, 0.44f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float v = 0f;
                for (int k = 0; k < strikes.Length; k++)
                {
                    float dt = t - strikes[k];
                    if (dt < 0f)
                        continue;
                    float env = Mathf.Clamp01(dt / 0.002f) * Mathf.Exp(-dt * 4.2f);
                    v += (Mathf.Sin(dt * 2f * Mathf.PI * 1568f) * 0.42f
                        + Mathf.Sin(dt * 2f * Mathf.PI * 3136f) * 0.16f
                        + Mathf.Sin(dt * 2f * Mathf.PI * 4402f) * 0.10f * Mathf.Exp(-dt * 8f)) * env;
                }
                s[i] = SoftClip(v * 1.05f) * 0.86f;
            }
            return CreateClip("SFX_Casino_RaceFinishBell", s);
        }
    }
}
