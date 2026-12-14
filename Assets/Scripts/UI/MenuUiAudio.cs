using System;
using GhostHunter.Core;
using GhostHunter.Core.Settings;
using UnityEngine;

namespace GhostHunter.UI
{
    public enum MenuSoundKind
    {
        None = 0,
        Click = 1,
        Confirm = 2,
        Cancel = 3,
    }

    /// <summary>
    /// 타이틀·로비 UI용 절차적 합성 효과음(호버 틱·클릭·확인 차임·취소).
    /// 별도 오디오 에셋 없이 44.1kHz PCM을 런타임에 생성해 <see cref="IUserSettings.SfxVolume"/>을 따른다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuUiAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;

        private AudioSource _source;
        private AudioClip _hoverClip;
        private AudioClip _clickClip;
        private AudioClip _confirmClip;
        private AudioClip _cancelClip;
        private IUserSettings _settings;
        private float _lastHoverTime = -10f;

        private void Awake()
        {
            Services.TryGet(out _settings);

            _source = GetComponent<AudioSource>();
            if (_source == null)
                _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;

            _hoverClip = BuildHoverClip();
            _clickClip = BuildClickClip();
            _confirmClip = BuildConfirmClip();
            _cancelClip = BuildCancelClip();
        }

        private void OnDestroy()
        {
            DestroyClip(ref _hoverClip);
            DestroyClip(ref _clickClip);
            DestroyClip(ref _confirmClip);
            DestroyClip(ref _cancelClip);
        }

        public void PlayHover()
        {
            if (_source == null || _hoverClip == null)
                return;
            if (Time.unscaledTime - _lastHoverTime < 0.045f)
                return;
            _lastHoverTime = Time.unscaledTime;
            _source.PlayOneShot(_hoverClip, 0.24f * Volume());
        }

        public void Play(MenuSoundKind kind)
        {
            if (_source == null)
                return;
            switch (kind)
            {
                case MenuSoundKind.Click:
                    if (_clickClip != null) _source.PlayOneShot(_clickClip, 0.34f * Volume());
                    break;
                case MenuSoundKind.Confirm:
                    if (_confirmClip != null) _source.PlayOneShot(_confirmClip, 0.38f * Volume());
                    break;
                case MenuSoundKind.Cancel:
                    if (_cancelClip != null) _source.PlayOneShot(_cancelClip, 0.28f * Volume());
                    break;
            }
        }

        private float Volume()
        {
            if (_settings == null)
                Services.TryGet(out _settings);
            return _settings != null ? Mathf.Clamp01(_settings.SfxVolume) : 1f;
        }

        private static AudioClip BuildHoverClip()
        {
            const float duration = 0.036f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 115f) * Mathf.Clamp01(t / 0.002f);
                float tone = Mathf.Sin(2f * Mathf.PI * (640f + 180f * (1f - t / duration)) * t);
                float crisp = Mathf.Sin(2f * Mathf.PI * 1920f * t) * 0.22f;
                data[i] = (tone + crisp) * env * 0.45f;
            }
            return CreateClip("MenuHover", data);
        }

        private static AudioClip BuildClickClip()
        {
            const float duration = 0.072f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float envLow = Mathf.Exp(-t * 58f) * Mathf.Clamp01(t / 0.002f);
                float envSnap = Mathf.Exp(-t * 165f) * Mathf.Clamp01(t / 0.001f);
                float body = Mathf.Sin(2f * Mathf.PI * (240f * Mathf.Exp(-t * 12f) + 120f) * t);
                float snap = Mathf.Sin(2f * Mathf.PI * 1280f * t) * 0.45f;
                data[i] = (body * envLow * 0.7f + snap * envSnap * 0.4f) * 0.72f;
            }
            return CreateClip("MenuClick", data);
        }

        private static AudioClip BuildConfirmClip()
        {
            const float duration = 0.17f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env1 = Mathf.Exp(-t * 28f) * Mathf.Clamp01(t / 0.003f);
                float t2 = Mathf.Max(0f, t - 0.042f);
                float env2 = t >= 0.042f ? Mathf.Exp(-t2 * 22f) * Mathf.Clamp01(t2 / 0.004f) : 0f;
                float n1 = Mathf.Sin(2f * Mathf.PI * 523.25f * t) + Mathf.Sin(2f * Mathf.PI * 1046.5f * t) * 0.25f;
                float n2 = Mathf.Sin(2f * Mathf.PI * 659.25f * t2) + Mathf.Sin(2f * Mathf.PI * 1318.5f * t2) * 0.22f;
                data[i] = (n1 * env1 * 0.45f + n2 * env2 * 0.55f) * 0.55f;
            }
            return CreateClip("MenuConfirm", data);
        }

        private static AudioClip BuildCancelClip()
        {
            const float duration = 0.095f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 38f) * Mathf.Clamp01(t / 0.003f);
                float freq = Mathf.Lerp(340f, 195f, t / duration);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.52f;
            }
            return CreateClip("MenuCancel", data);
        }

        private static AudioClip CreateClip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip == null)
                return;
            Destroy(clip);
            clip = null;
        }
    }
}
