using System;
using UnityEngine;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 테이블·트랙 위 3D 축하 연출(골드 코인 분수 · HDR 불꽃 · 스트로브 조명 · 서스펜스 맥동광) 풀.
    /// 로비의 모든 관전자에게 보이는 월드 연출이며, 카메라·포스트프로세싱 폭주는 <see cref="CasinoJuiceDirector"/> 가 맡는다.
    /// </summary>
    internal sealed class CasinoTableFx : IDisposable
    {
        private const int CoinPool = 28;
        private const int SparkPool = 22;

        private readonly Transform _root;
        private readonly CasinoSoundBank _sound;
        private readonly Vector3 _center;
        private readonly Vector2 _spread;
        private readonly float _surfaceY;
        private readonly Light _strobe;
        private readonly Transform[] _coins = new Transform[CoinPool];
        private readonly Vector3[] _coinVel = new Vector3[CoinPool];
        private readonly float[] _coinLife = new float[CoinPool];
        private readonly Transform[] _sparks = new Transform[SparkPool];
        private readonly Vector3[] _sparkVel = new Vector3[SparkPool];
        private readonly float[] _sparkLife = new float[SparkPool];
        private readonly Material _coinMat;
        private readonly Material[] _sparkMats;

        private int _pendingCoins;
        private int _pendingSparks;
        private float _coinTimer;
        private float _sparkTimer;
        private float _strobeRemaining;
        private float _strobeDuration;
        private Color _strobeA = Color.white;
        private Color _strobeB = Color.white;
        private bool _strobeRainbow;
        private bool _strobeLoss;
        private float _tension;
        private bool _disposed;

        public CasinoTableFx(Transform parent, Vector3 localCenter, float surfaceY, Vector2 spread, CasinoSoundBank sound)
        {
            _sound = sound;
            _center = localCenter;
            _surfaceY = surfaceY;
            _spread = spread;

            var rootGo = new GameObject("TableCelebrationFx");
            rootGo.transform.SetParent(parent, false);
            _root = rootGo.transform;

            var lightGo = new GameObject("TableStrobe");
            lightGo.transform.SetParent(_root, false);
            lightGo.transform.localPosition = new Vector3(localCenter.x, surfaceY + 1.0f, localCenter.z);
            _strobe = lightGo.AddComponent<Light>();
            _strobe.type = LightType.Point;
            _strobe.range = 6f;
            _strobe.intensity = 0f;
            _strobe.shadows = LightShadows.None;
            _strobe.enabled = false;

            _coinMat = CasinoMeshKit.Lit("FxCoin", new Color(1f, 0.84f, 0.22f), 0.9f, 0.92f, new Color(1.1f, 0.78f, 0.12f));
            Color[] palette =
            {
                new(0.32f, 1f, 0.72f),
                new(1f, 0.86f, 0.18f),
                new(1f, 0.28f, 0.72f),
                new(0.35f, 0.85f, 1f),
            };
            _sparkMats = new Material[palette.Length];
            for (int i = 0; i < palette.Length; i++)
                _sparkMats[i] = CasinoMeshKit.Lit("FxSpark", palette[i], 0.9f, 0f, palette[i] * 3.6f);

            Mesh coinMesh = BuildCoinMesh();
            for (int i = 0; i < CoinPool; i++)
            {
                GameObject c = CasinoMeshKit.Spawn($"FxCoin_{i}", _root, coinMesh, _coinMat);
                c.SetActive(false);
                _coins[i] = c.transform;
            }
            var kit = new CasinoMeshKit();
            kit.Box(0, Vector3.zero, new Vector3(0.014f, 0.032f, 0.014f));
            Mesh sparkMesh = kit.Build("FxSparkMesh");
            for (int i = 0; i < SparkPool; i++)
            {
                GameObject s = CasinoMeshKit.Spawn($"FxSpark_{i}", _root, sparkMesh, _sparkMats[i % _sparkMats.Length]);
                s.SetActive(false);
                _sparks[i] = s.transform;
            }
        }

        public bool IsStrobing => _strobeRemaining > 0f;

        /// <summary>승리 축하: 코인·불꽃 개수와 스트로브 시간·색.</summary>
        public void Burst(int coins, int sparks, float strobeSeconds, Color a, Color b, bool rainbow = false)
        {
            _pendingCoins = Mathf.Max(_pendingCoins, coins);
            _pendingSparks = Mathf.Max(_pendingSparks, sparks);
            _coinTimer = 0f;
            _sparkTimer = 0f;
            _strobeDuration = Mathf.Max(0.01f, strobeSeconds);
            _strobeRemaining = strobeSeconds;
            _strobeA = a;
            _strobeB = b;
            _strobeRainbow = rainbow;
            _strobeLoss = false;
        }

        public void LossFlash(float seconds = 0.9f)
        {
            _strobeDuration = Mathf.Max(0.01f, seconds);
            _strobeRemaining = seconds;
            _strobeA = new Color(1f, 0.14f, 0.14f);
            _strobeB = _strobeA;
            _strobeRainbow = false;
            _strobeLoss = true;
        }

        /// <summary>서스펜스 맥동광 세기(0~1, 매 프레임 갱신 — 0 이면 꺼짐).</summary>
        public void SetTension(float level) => _tension = Mathf.Clamp01(level);

        public void Tick(float dt)
        {
            if (_disposed)
                return;

            float now = Time.time;
            if (_strobeRemaining > 0f)
            {
                _strobeRemaining = Mathf.Max(0f, _strobeRemaining - dt);
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * (_strobeRainbow ? 26f : 16f));
                _strobe.enabled = true;
                if (_strobeLoss)
                {
                    _strobe.color = _strobeA;
                    _strobe.intensity = 2.6f * (_strobeRemaining / _strobeDuration);
                }
                else if (_strobeRainbow)
                {
                    _strobe.color = Color.HSVToRGB(now * 1.6f % 1f, 0.85f, 1f);
                    _strobe.intensity = 4.5f + pulse * 5f;
                }
                else
                {
                    _strobe.color = Color.Lerp(_strobeA, _strobeB, pulse);
                    _strobe.intensity = 3f + pulse * 3.6f;
                }
            }
            else if (_tension > 0.01f)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * Mathf.Lerp(8f, 20f, _tension));
                _strobe.enabled = true;
                _strobe.color = Color.Lerp(new Color(1f, 0.6f, 0.16f), new Color(1f, 0.2f, 0.14f), pulse);
                _strobe.intensity = (1.2f + pulse * 2.2f) * _tension;
            }
            else
            {
                _strobe.enabled = false;
            }
            _tension = Mathf.MoveTowards(_tension, 0f, dt * 2.5f);

            if (_pendingCoins > 0)
            {
                _coinTimer -= dt;
                if (_coinTimer <= 0f)
                {
                    _coinTimer = 0.03f;
                    SpawnCoin();
                    _pendingCoins--;
                }
            }
            for (int i = 0; i < CoinPool; i++)
            {
                if (_coinLife[i] <= 0f)
                    continue;
                _coinLife[i] -= dt;
                if (_coinLife[i] <= 0f)
                {
                    _coins[i].gameObject.SetActive(false);
                    continue;
                }
                _coinVel[i].y -= 9.81f * dt;
                Vector3 p = _coins[i].localPosition + _coinVel[i] * dt;
                if (p.y < _surfaceY + 0.006f)
                {
                    p.y = _surfaceY + 0.006f;
                    if (_coinVel[i].y < -0.55f)
                    {
                        _coinVel[i].y = -_coinVel[i].y * 0.42f;
                        _coinVel[i].x *= 0.72f;
                        _coinVel[i].z *= 0.72f;
                    }
                    else
                    {
                        _coinVel[i] = Vector3.zero;
                    }
                }
                _coins[i].localPosition = p;
                _coins[i].Rotate(new Vector3(440f, 310f, 220f) * dt, Space.Self);
            }

            if (_pendingSparks > 0)
            {
                _sparkTimer -= dt;
                if (_sparkTimer <= 0f)
                {
                    _sparkTimer = 0.025f;
                    SpawnSpark();
                    _pendingSparks--;
                }
            }
            for (int i = 0; i < SparkPool; i++)
            {
                if (_sparkLife[i] <= 0f)
                    continue;
                _sparkLife[i] -= dt;
                if (_sparkLife[i] <= 0f)
                {
                    _sparks[i].gameObject.SetActive(false);
                    continue;
                }
                _sparkVel[i].y -= 5.8f * dt;
                _sparkVel[i] *= 1f - 0.85f * dt;
                _sparks[i].localPosition += _sparkVel[i] * dt;
                _sparks[i].Rotate(new Vector3(520f, 400f, 300f) * dt, Space.Self);
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            CasinoMeshKit.DestroyRuntime(_coinMat);
            if (_sparkMats != null)
            {
                for (int i = 0; i < _sparkMats.Length; i++)
                    CasinoMeshKit.DestroyRuntime(_sparkMats[i]);
            }
            if (_root != null)
            {
                foreach (MeshFilter mf in _root.GetComponentsInChildren<MeshFilter>(true))
                    CasinoMeshKit.DestroyRuntime(mf.sharedMesh);
                CasinoMeshKit.DestroyRuntime(_root.gameObject);
            }
        }

        private void SpawnCoin()
        {
            for (int i = 0; i < CoinPool; i++)
            {
                if (_coinLife[i] > 0f)
                    continue;
                _coins[i].gameObject.SetActive(true);
                _coins[i].localPosition = new Vector3(
                    _center.x + UnityEngine.Random.Range(-_spread.x, _spread.x),
                    _surfaceY + 0.04f,
                    _center.z + UnityEngine.Random.Range(-_spread.y, _spread.y));
                _coins[i].localRotation = UnityEngine.Random.rotation;
                _coinVel[i] = new Vector3(UnityEngine.Random.Range(-1.3f, 1.3f), UnityEngine.Random.Range(1.8f, 3.1f), UnityEngine.Random.Range(-1.1f, 1.3f));
                _coinLife[i] = UnityEngine.Random.Range(1.3f, 2.1f);
                if ((i & 1) == 0)
                    _sound?.PlayAt(CasinoSfx.CoinClink, _root.TransformPoint(_coins[i].localPosition), 0.34f, 0.94f + UnityEngine.Random.Range(0f, 0.24f));
                return;
            }
        }

        private void SpawnSpark()
        {
            for (int i = 0; i < SparkPool; i++)
            {
                if (_sparkLife[i] > 0f)
                    continue;
                _sparks[i].gameObject.SetActive(true);
                _sparks[i].localPosition = new Vector3(
                    _center.x + UnityEngine.Random.Range(-_spread.x * 1.2f, _spread.x * 1.2f),
                    _surfaceY + 0.06f,
                    _center.z + UnityEngine.Random.Range(-_spread.y, _spread.y));
                _sparks[i].localRotation = UnityEngine.Random.rotation;
                _sparkVel[i] = new Vector3(UnityEngine.Random.Range(-1.8f, 1.8f), UnityEngine.Random.Range(1.6f, 3.2f), UnityEngine.Random.Range(-1.4f, 1.6f));
                _sparkLife[i] = UnityEngine.Random.Range(0.85f, 1.5f);
                return;
            }
        }

        private static Mesh BuildCoinMesh()
        {
            var kit = new CasinoMeshKit();
            kit.Frustum(0, Vector3.zero, 0.021f, -0.002f, 0.021f, 0.002f, 14, capTop: true);
            kit.Annulus(0, Vector3.zero, 0f, 0.021f, -0.002f, -0.002f, 14, faceUp: false);
            return kit.Build("FxCoinMesh");
        }
    }
}
