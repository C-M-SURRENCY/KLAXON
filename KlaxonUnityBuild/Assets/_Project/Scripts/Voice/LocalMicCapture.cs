using System;
using UnityEngine;

namespace Klaxon.Voice
{
    /// <summary>
    /// Manages Unity Microphone ring-buffer capture, automatic device-rate downsampling to 16 kHz mono,
    /// 1-pole DC blocker (~80 Hz), input gain + tanh soft limiter, RMS/peak metering,
    /// attack/hold/release hysteresis noise gate, PTT gating, and graceful missing-mic/hot-plug recovery.
    /// Zero heap allocations inside PollFrames()!
    /// </summary>
    public sealed class LocalMicCapture : IDisposable
    {
        public delegate void FrameReadyHandler(float[] pcm16k, int sampleCount, byte[] encoded, int encodedBytes, float rms, float peak);

        private string _requestedDevice = string.Empty;
        private string _activeDevice;
        private AudioClip _micClip;
        private int _captureRate = VoiceConstants.SampleRate;
        private int _clipSamples;
        private int _lastReadPos;
        private int _deviceFrameSamples = VoiceConstants.FrameSamples;
        private bool _isCapturing;
        private bool _warnedNoMic;
        private float _hotPlugCheckTimer;

        // Pre-allocated DSP scratch buffers (zero GC per frame!)
        private float[] _rawRingScratch = new float[4096];
        private readonly float[] _pcm16kFrame = new float[VoiceConstants.FrameSamples];
        private readonly byte[] _encodedFrame = new byte[VoiceConstants.EncodedFrameBytes];
        private ImaAdpcmCodec.State _encoderState;

        // 1-pole DC blocker state
        private float _dcPrevX;
        private float _dcPrevY;

        // Hysteresis noise gate state
        private bool _gateOpen;
        private int _gateHoldFramesLeft;

        // Metering (updated every frame)
        public float CurrentRms { get; private set; }
        public float CurrentPeak { get; private set; }
        public float SmoothedRms { get; private set; }
        public bool IsGateOpen => _gateOpen;
        public bool IsCapturing => _isCapturing;
        public bool HasMicrophone { get; private set; }
        public string ActiveDeviceName => _activeDevice ?? string.Empty;
        public int CaptureSampleRate => _captureRate;
        public bool IsTransmitting { get; private set; }

        public bool StartCapture(string preferredDevice)
        {
            StopCapture();
            _requestedDevice = preferredDevice ?? string.Empty;

            string[] devices = Microphone.devices;
            if (devices == null || devices.Length == 0)
            {
                HasMicrophone = false;
                IsTransmitting = false;
                if (!_warnedNoMic)
                {
                    _warnedNoMic = true;
                    Debug.LogWarning("[KLAXON Voice] NO MIC DETECTED — proximity voice capture disabled (game remains fully playable).");
                }

                return false;
            }

            _warnedNoMic = false;
            HasMicrophone = true;

            string chosen = null;
            if (!string.IsNullOrEmpty(_requestedDevice) && !string.Equals(_requestedDevice, "Default", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < devices.Length; i++)
                {
                    if (string.Equals(devices[i], _requestedDevice, StringComparison.Ordinal))
                    {
                        chosen = devices[i];
                        break;
                    }
                }
            }

            // Hot-plug fallback cleanly to first available device
            if (chosen == null)
            {
                chosen = devices[0];
            }

            int minFreq = 0;
            int maxFreq = 0;
            try
            {
                Microphone.GetDeviceCaps(chosen, out minFreq, out maxFreq);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Voice] GetDeviceCaps failed on '{chosen}': {ex.Message}");
                HasMicrophone = false;
                return false;
            }

            // Prefer 16 kHz; if unsupported (e.g., Bluetooth / Mac aggregate mic locked to 44.1/48 kHz), pick nearest & downsample!
            int targetFreq = VoiceConstants.SampleRate;
            if (minFreq == 0 && maxFreq == 0)
            {
                targetFreq = VoiceConstants.SampleRate;
            }
            else if (VoiceConstants.SampleRate >= minFreq && VoiceConstants.SampleRate <= maxFreq)
            {
                targetFreq = VoiceConstants.SampleRate;
            }
            else
            {
                targetFreq = minFreq > VoiceConstants.SampleRate ? minFreq : maxFreq;
                if (targetFreq <= 0) targetFreq = 48000;
            }

            try
            {
                _micClip = Microphone.Start(chosen, true, VoiceConstants.MicClipLengthSec, targetFreq);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Voice] Microphone.Start failed on '{chosen}': {ex.Message}");
                _micClip = null;
                HasMicrophone = false;
                return false;
            }

            if (_micClip == null)
            {
                Debug.LogWarning($"[KLAXON Voice] Microphone.Start returned null for '{chosen}' (permission denied or device busy).");
                HasMicrophone = false;
                return false;
            }

            _activeDevice = chosen;
            _captureRate = _micClip.frequency > 0 ? _micClip.frequency : targetFreq;
            _clipSamples = _micClip.samples;
            _deviceFrameSamples = Mathf.Max(
                VoiceConstants.FrameSamples,
                Mathf.RoundToInt(VoiceConstants.FrameSamples * (_captureRate / (float)VoiceConstants.SampleRate)));

            if (_rawRingScratch.Length < _deviceFrameSamples)
            {
                _rawRingScratch = new float[_deviceFrameSamples];
            }

            _lastReadPos = 0;
            _dcPrevX = 0f;
            _dcPrevY = 0f;
            _gateOpen = false;
            _gateHoldFramesLeft = 0;
            _encoderState.Reset();
            _isCapturing = true;
            return true;
        }

        public void StopCapture()
        {
            if (_isCapturing && !string.IsNullOrEmpty(_activeDevice))
            {
                try
                {
                    if (Microphone.IsRecording(_activeDevice))
                    {
                        Microphone.End(_activeDevice);
                    }
                }
                catch { /* ignore teardown race */ }
            }

            _micClip = null;
            _isCapturing = false;
            IsTransmitting = false;
            CurrentRms = 0f;
            CurrentPeak = 0f;
            SmoothedRms = 0f;
            _gateOpen = false;
            _gateHoldFramesLeft = 0;
        }

        /// <summary>
        /// Polls mic ring buffer and emits zero-alloc 640-sample 16 kHz IMA ADPCM frames whenever ready.
        /// Call once per Update() on main thread.
        /// </summary>
        public void PollFrames(
            float dt,
            float inputGain,
            float noiseGateOpen,
            bool requirePtt,
            bool isPttHeld,
            bool localMuted,
            bool loopbackBypassMute,
            FrameReadyHandler onFrameReady)
        {
            if (!_isCapturing || _micClip == null)
            {
                _hotPlugCheckTimer += dt;
                if (_hotPlugCheckTimer >= 2.5f)
                {
                    _hotPlugCheckTimer = 0f;
                    string[] devs = Microphone.devices;
                    if (devs != null && devs.Length > 0 && !string.IsNullOrEmpty(_requestedDevice))
                    {
                        StartCapture(_requestedDevice);
                    }
                }

                IsTransmitting = false;
                CurrentRms = Mathf.Lerp(CurrentRms, 0f, dt * 10f);
                SmoothedRms = Mathf.Lerp(SmoothedRms, 0f, dt * 8f);
                return;
            }

            int pos = 0;
            try
            {
                if (!Microphone.IsRecording(_activeDevice))
                {
                    // Hot-unplug detected -> attempt clean fallback restart once
                    StartCapture(_requestedDevice);
                    return;
                }

                pos = Microphone.GetPosition(_activeDevice);
            }
            catch
            {
                StopCapture();
                return;
            }

            if (pos < 0 || _clipSamples <= 0) return;

            int available = pos - _lastReadPos;
            if (available < 0) available += _clipSamples;

            // Clamp stale lag if app hitched >0.45s so capture stays live
            int maxLag = _clipSamples / 2;
            if (available > maxLag)
            {
                _lastReadPos = (pos - _deviceFrameSamples + _clipSamples) % _clipSamples;
                available = _deviceFrameSamples;
            }

            int processedFrames = 0;
            bool emittedAny = false;

            while (available >= _deviceFrameSamples && processedFrames < 4)
            {
                processedFrames++;
                int readStart = _lastReadPos;
                _lastReadPos = (_lastReadPos + _deviceFrameSamples) % _clipSamples;
                available -= _deviceFrameSamples;

                _micClip.GetData(_rawRingScratch, readStart);

                // Downsample to 16 kHz mono (exact box-average decimation prevents chipmunk pitch shift!)
                DownsampleTo16k(_rawRingScratch, _deviceFrameSamples, _pcm16kFrame, VoiceConstants.FrameSamples);

                // DC blocker + Gain + Soft Limiter (tanh) + RMS / Peak
                float sumSq = 0f;
                float peak = 0f;
                float gainClamped = Mathf.Clamp(inputGain, VoiceConstants.MinInputGain, VoiceConstants.MaxInputGain);

                for (int i = 0; i < VoiceConstants.FrameSamples; i++)
                {
                    float x = _pcm16kFrame[i];
                    float y = x - _dcPrevX + VoiceConstants.DcBlockCoeff * _dcPrevY;
                    _dcPrevX = x;
                    _dcPrevY = y;

                    float gained = y * gainClamped;
                    // Fast Math.Tanh soft limiter prevents harsh digital clipping on screams
                    float limited = (float)Math.Tanh(gained);
                    _pcm16kFrame[i] = limited;

                    sumSq += limited * limited;
                    float a = limited >= 0f ? limited : -limited;
                    if (a > peak) peak = a;
                }

                float rms = Mathf.Sqrt(sumSq / VoiceConstants.FrameSamples);
                CurrentRms = rms;
                CurrentPeak = peak;
                SmoothedRms = Mathf.Lerp(SmoothedRms, rms, VoiceConstants.AcousticRmsSmoothAlpha);

                // Noise Gate with attack/hold/release hysteresis (zero chopped syllables!)
                float openTh = Mathf.Clamp(noiseGateOpen, VoiceConstants.MinNoiseGate, VoiceConstants.MaxNoiseGate);
                float closeTh = openTh * VoiceConstants.NoiseGateCloseRatio;

                if (rms >= openTh || openTh <= 0.0005f)
                {
                    _gateOpen = true;
                    _gateHoldFramesLeft = VoiceConstants.NoiseGateHoldFrames;
                }
                else if (_gateOpen)
                {
                    if (rms >= closeTh)
                    {
                        _gateHoldFramesLeft = VoiceConstants.NoiseGateHoldFrames;
                    }
                    else if (_gateHoldFramesLeft > 0)
                    {
                        _gateHoldFramesLeft--;
                    }
                    else
                    {
                        _gateOpen = false;
                    }
                }

                bool pttAllowed = !requirePtt || isPttHeld;
                bool canTransmit = _gateOpen && pttAllowed && (!localMuted || loopbackBypassMute);
                if (canTransmit)
                {
                    emittedAny = true;
                    int encodedLen = ImaAdpcmCodec.EncodeFrame(_pcm16kFrame, 0, VoiceConstants.FrameSamples, _encodedFrame, ref _encoderState);
                    onFrameReady?.Invoke(_pcm16kFrame, VoiceConstants.FrameSamples, _encodedFrame, encodedLen, rms, peak);
                }
            }

            if (processedFrames > 0)
            {
                IsTransmitting = emittedAny;
            }
        }

        /// <summary>
        /// Allows automated tests / mic-less environments to push synthetic PCM through the exact same
        /// DC blocker + gain + limiter + noise gate + IMA ADPCM encode pipeline. Zero allocations.
        /// </summary>
        public bool ProcessSyntheticFrameForTest(
            float[] input16k,
            float inputGain,
            float noiseGateOpen,
            bool requirePtt,
            bool isPttHeld,
            out byte[] encodedBytes,
            out int encodedLength,
            out float rms,
            out float peak)
        {
            float sumSq = 0f;
            float pk = 0f;
            float gainClamped = Mathf.Clamp(inputGain, VoiceConstants.MinInputGain, VoiceConstants.MaxInputGain);
            for (int i = 0; i < VoiceConstants.FrameSamples; i++)
            {
                float x = input16k[i];
                float y = x - _dcPrevX + VoiceConstants.DcBlockCoeff * _dcPrevY;
                _dcPrevX = x;
                _dcPrevY = y;
                float limited = (float)Math.Tanh(y * gainClamped);
                _pcm16kFrame[i] = limited;
                sumSq += limited * limited;
                float a = limited >= 0f ? limited : -limited;
                if (a > pk) pk = a;
            }

            rms = Mathf.Sqrt(sumSq / VoiceConstants.FrameSamples);
            peak = pk;
            CurrentRms = rms;
            CurrentPeak = pk;
            SmoothedRms = Mathf.Lerp(SmoothedRms, rms, VoiceConstants.AcousticRmsSmoothAlpha);

            float openTh = Mathf.Clamp(noiseGateOpen, VoiceConstants.MinNoiseGate, VoiceConstants.MaxNoiseGate);
            float closeTh = openTh * VoiceConstants.NoiseGateCloseRatio;
            if (rms >= openTh || openTh <= 0.0005f)
            {
                _gateOpen = true;
                _gateHoldFramesLeft = VoiceConstants.NoiseGateHoldFrames;
            }
            else if (_gateOpen)
            {
                if (rms >= closeTh) _gateHoldFramesLeft = VoiceConstants.NoiseGateHoldFrames;
                else if (_gateHoldFramesLeft > 0) _gateHoldFramesLeft--;
                else _gateOpen = false;
            }

            bool transmit = _gateOpen && (!requirePtt || isPttHeld);
            IsTransmitting = transmit;
            if (transmit)
            {
                encodedLength = ImaAdpcmCodec.EncodeFrame(_pcm16kFrame, 0, VoiceConstants.FrameSamples, _encodedFrame, ref _encoderState);
                encodedBytes = _encodedFrame;
                return true;
            }

            encodedBytes = null;
            encodedLength = 0;
            return false;
        }

        private static void DownsampleTo16k(float[] src, int srcCount, float[] dst, int dstCount)
        {
            if (srcCount == dstCount)
            {
                Array.Copy(src, 0, dst, 0, dstCount);
                return;
            }

            float ratio = srcCount / (float)dstCount;
            for (int i = 0; i < dstCount; i++)
            {
                int start = (int)(i * ratio);
                int end = (int)((i + 1) * ratio);
                if (end <= start) end = start + 1;
                if (end > srcCount) end = srcCount;

                float sum = 0f;
                for (int j = start; j < end; j++)
                {
                    sum += src[j];
                }

                dst[i] = sum / (end - start);
            }
        }

        public void Dispose()
        {
            StopCapture();
        }
    }
}
