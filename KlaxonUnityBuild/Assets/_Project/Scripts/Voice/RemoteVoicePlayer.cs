using System;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Voice
{
    /// <summary>
    /// Spatialized 3D VOIP playback emitter mounted on each remote NetworkPlayer's helmet (y = 1.24m).
    /// Uses the classic Unity silent-constant-1.0f looping AudioClip + OnAudioFilterRead multiplication trick
    /// so Unity ALWAYS engages full 3D attenuation, AudioLowPassFilter, AudioHighPassFilter, and KlaxonMixer (VOIP)!
    /// CRITICAL: OnAudioFilterRead runs on the audio DSP thread — ZERO Unity API calls &amp; ZERO GC allocations.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class RemoteVoicePlayer : MonoBehaviour
    {
        private AudioSource _audioSource;
        private AudioLowPassFilter _lowPass;
        private AudioHighPassFilter _highPass;
        private AudioClip _carrierClip;
        private VoiceFrameBuffer _buffer;

        // Cached plain primitives safely read from audio DSP thread
        private float _cachedBaseStep = VoiceConstants.SampleRate / 48000f;
        private volatile float _volumeMult = 1.0f;
        private volatile bool _isMuted;
        private volatile bool _useCarrierMultiply = true;
        private bool _configured;

        public VoiceFrameBuffer Buffer => _buffer;
        public AudioSource Source => _audioSource;
        public AudioLowPassFilter LowPass => _lowPass;
        public bool IsSpeaking => _buffer != null && _buffer.IsSpeaking && !_isMuted;
        public float CurrentRms => (_buffer != null && !_isMuted) ? _buffer.CurrentRms : 0f;

        private void Awake()
        {
            Initialize(isSpatial3D: true);
        }

        private void OnDestroy()
        {
            if (_audioSource != null && _audioSource.isPlaying)
            {
                _audioSource.Stop();
            }

            if (_carrierClip != null)
            {
                Destroy(_carrierClip);
                _carrierClip = null;
            }
        }

        public void Initialize(bool isSpatial3D)
        {
            if (_configured) return;
            _configured = true;

            _buffer = new VoiceFrameBuffer(VoiceConstants.JitterCapacitySamples);

            int outputRate = AudioSettings.outputSampleRate;
            if (outputRate <= 0) outputRate = 48000;
            _cachedBaseStep = VoiceConstants.SampleRate / (float)outputRate;

            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null) _audioSource = gameObject.AddComponent<AudioSource>();

            // Dummy constant 1.0f looping clip forces Unity to run spatializer + LPF/HPF + Mixer group cleanly!
            const int carrierLen = 1024;
            _carrierClip = AudioClip.Create("Klaxon_VoiceCarrier", carrierLen, 1, outputRate, false);
            float[] ones = new float[carrierLen];
            for (int i = 0; i < carrierLen; i++) ones[i] = 1.0f;
            _carrierClip.SetData(ones, 0);

            _audioSource.clip = _carrierClip;
            _audioSource.loop = true;
            _audioSource.playOnAwake = false;
            _audioSource.ignoreListenerPause = true;
            _audioSource.volume = 1.0f;
            _audioSource.pitch = 1.0f;
            _audioSource.dopplerLevel = 0.0f;
            _audioSource.spread = isSpatial3D ? 18f : 0f;
            _audioSource.spatialBlend = isSpatial3D ? 1.0f : 0.0f;
            _audioSource.minDistance = VoiceConstants.SpatialMinDistM;
            _audioSource.maxDistance = VoiceConstants.SpatialMaxDistM;
            if (isSpatial3D)
            {
                _audioSource.rolloffMode = AudioRolloffMode.Custom;
                _audioSource.SetCustomCurve(AudioSourceCurveType.CustomRolloff, VoiceConstants.BuildProximityRolloffCurve());
            }

            KlaxonAudioGroups.Route(_audioSource, KlaxonAudioChannel.VOIP);

            _lowPass = GetComponent<AudioLowPassFilter>();
            if (_lowPass == null) _lowPass = gameObject.AddComponent<AudioLowPassFilter>();
            _lowPass.cutoffFrequency = VoiceConstants.OpenCutoffHz;
            _lowPass.lowpassResonanceQ = 1.0f;

            // Subtle EOD helmet high-pass (removes muddy rumble, keeps voices 100% intelligible!)
            if (isSpatial3D)
            {
                _highPass = GetComponent<AudioHighPassFilter>();
                if (_highPass == null) _highPass = gameObject.AddComponent<AudioHighPassFilter>();
                _highPass.cutoffFrequency = VoiceConstants.HelmetHighPassHz;
                _highPass.highpassResonanceQ = 1.0f;
            }

            _useCarrierMultiply = true;
            if (!_audioSource.isPlaying)
            {
                _audioSource.Play();
            }
        }

        public void SetSpatialMode(bool isSpatial3D)
        {
            if (!_configured) Initialize(isSpatial3D);
            if (_audioSource == null) return;
            _audioSource.spatialBlend = isSpatial3D ? 1.0f : 0.0f;
            _audioSource.spread = isSpatial3D ? 18f : 0f;
        }

        public void SetMuted(bool muted)
        {
            _isMuted = muted;
            if (muted && _buffer != null)
            {
                _buffer.Clear();
            }
        }

        public void SetVolumeMultiplier(float mult)
        {
            _volumeMult = Mathf.Clamp(mult, 0f, 1.5f);
        }

        public void PushDecodedFrame(float[] pcm16k, int sampleCount, float rms)
        {
            if (_isMuted || _buffer == null) return;
            _buffer.PushSamples(pcm16k, sampleCount, rms);
        }

        public void ClearBuffer()
        {
            _buffer?.Clear();
        }

        // DSP THREAD ONLY: ZERO Unity API calls, ZERO allocations!
        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (_buffer == null || _isMuted)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }

            _buffer.ReadResampled(data, channels, _cachedBaseStep, _volumeMult, _useCarrierMultiply);
        }
    }
}
