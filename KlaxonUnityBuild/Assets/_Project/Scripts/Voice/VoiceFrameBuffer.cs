using System;

namespace Klaxon.Voice
{
    /// <summary>
    /// Thread-safe SPSC circular float jitter buffer (capacity = 8192 samples = 512 ms @ 16 kHz).
    /// - Prebuffers 3 frames (120 ms) before starting playback to absorb Steam P2P jitter.
    /// - Drift compensation: gently bumps resample ratio by +2.5% when fill &gt; 7 frames (280 ms)
    ///   and cleanly drops excess if near-full so latency never balloons.
    /// - Packet-Loss Concealment (PLC): exponentially/smoothly decays last sample to zero over ~10 ms
    ///   on underrun so dropped UDP frames never click or pop.
    /// - Zero Unity API calls &amp; zero heap allocations — 100% safe to read from OnAudioFilterRead!
    /// </summary>
    public sealed class VoiceFrameBuffer
    {
        private readonly float[] _ring;
        private readonly int _mask;
        private readonly object _sync = new object();

        private int _readIdx;
        private int _writeIdx;
        private int _count;
        private float _readFrac;
        private float _lastSample;
        private int _plcSamplesLeft;
        private bool _primed;

        private volatile bool _isSpeaking;
        private volatile float _currentRms;
        private volatile int _bufferedSamples;

        public bool IsSpeaking => _isSpeaking;
        public float CurrentRms => _currentRms;
        public int BufferedSamples => _bufferedSamples;

        public VoiceFrameBuffer(int capacityPow2 = VoiceConstants.JitterCapacitySamples)
        {
            int cap = 1;
            while (cap < capacityPow2) cap <<= 1;
            _ring = new float[cap];
            _mask = cap - 1;
        }

        public void Clear()
        {
            lock (_sync)
            {
                _readIdx = 0;
                _writeIdx = 0;
                _count = 0;
                _readFrac = 0f;
                _lastSample = 0f;
                _plcSamplesLeft = 0;
                _primed = false;
                _isSpeaking = false;
                _currentRms = 0f;
                _bufferedSamples = 0;
            }
        }

        /// <summary>
        /// Pushes decoded 16 kHz mono PCM samples onto the ring buffer (main thread). Zero allocations.
        /// </summary>
        public void PushSamples(float[] samples, int sampleCount, float rms)
        {
            if (samples == null || sampleCount <= 0) return;
            lock (_sync)
            {
                int cap = _ring.Length;
                int free = cap - _count;
                if (sampleCount > free)
                {
                    // Drop oldest excess cleanly down to target latency so buffer never wraps unread audio
                    int targetCount = Math.Min(VoiceConstants.JitterOverflowDropTargetSamples, cap - sampleCount);
                    if (targetCount < 0) targetCount = 0;
                    int drop = _count - targetCount;
                    if (drop > 0)
                    {
                        _readIdx = (_readIdx + drop) & _mask;
                        _count -= drop;
                    }
                }

                for (int i = 0; i < sampleCount; i++)
                {
                    _ring[_writeIdx] = samples[i];
                    _writeIdx = (_writeIdx + 1) & _mask;
                }

                _count += sampleCount;
                if (_count >= VoiceConstants.JitterPrebufferSamples)
                {
                    _primed = true;
                }

                _currentRms = rms;
                _isSpeaking = _primed && _count > 0;
                _bufferedSamples = _count;
            }
        }

        /// <summary>
        /// DSP-THREAD SAFE! Reads linearly resampled mono samples (16 kHz -&gt; OutputSampleRate)
        /// and multiplies or overwrites every channel of <paramref name="data"/>.
        /// ZERO Unity API calls, ZERO allocations.
        /// </summary>
        public void ReadResampled(float[] data, int channels, float baseStep, float gain, bool multiplyIntoOutput)
        {
            if (data == null || channels <= 0) return;
            int frames = data.Length / channels;

            lock (_sync)
            {
                if (!_primed)
                {
                    if (_plcSamplesLeft > 0)
                    {
                        WritePlcFade(data, frames, channels, gain, multiplyIntoOutput);
                    }
                    else
                    {
                        WriteSilence(data, frames, channels, multiplyIntoOutput);
                        _isSpeaking = false;
                        _currentRms = 0f;
                    }

                    return;
                }

                // Drift catch-up: speed up gently (+2.5%) if buffer fill exceeds 7 frames (280 ms)
                float step = _count > VoiceConstants.JitterDriftHighSamples
                    ? baseStep * VoiceConstants.DriftCatchupRatio
                    : baseStep;

                for (int f = 0; f < frames; f++)
                {
                    float sample;
                    if (_count >= 2)
                    {
                        float s0 = _ring[_readIdx];
                        float s1 = _ring[(_readIdx + 1) & _mask];
                        sample = s0 + (s1 - s0) * _readFrac;
                        _lastSample = sample;

                        _readFrac += step;
                        while (_readFrac >= 1.0f && _count > 0)
                        {
                            _readFrac -= 1.0f;
                            _readIdx = (_readIdx + 1) & _mask;
                            _count--;
                        }
                    }
                    else if (_count == 1)
                    {
                        sample = _ring[_readIdx];
                        _lastSample = sample;
                        _readFrac += step;
                        if (_readFrac >= 1.0f)
                        {
                            _readFrac = 0f;
                            _readIdx = (_readIdx + 1) & _mask;
                            _count = 0;
                        }
                    }
                    else
                    {
                        // Underrun mid-speech: trigger smooth 10 ms fade-to-zero PLC (zero click/pop!)
                        _primed = false;
                        _isSpeaking = false;
                        _plcSamplesLeft = VoiceConstants.PlcFadeSamples;
                        _readFrac = 0f;
                        int remain = frames - f;
                        WritePlcFadeRange(data, f, remain, channels, gain, multiplyIntoOutput);
                        _bufferedSamples = 0;
                        return;
                    }

                    float outVal = sample * gain;
                    int baseIdx = f * channels;
                    if (multiplyIntoOutput)
                    {
                        for (int c = 0; c < channels; c++) data[baseIdx + c] *= outVal;
                    }
                    else
                    {
                        for (int c = 0; c < channels; c++) data[baseIdx + c] = outVal;
                    }
                }

                _bufferedSamples = _count;
                _isSpeaking = _count > 0;
            }
        }

        private void WritePlcFade(float[] data, int frames, int channels, float gain, bool multiplyIntoOutput)
        {
            WritePlcFadeRange(data, 0, frames, channels, gain, multiplyIntoOutput);
        }

        private void WritePlcFadeRange(float[] data, int startFrame, int countFrames, int channels, float gain, bool multiplyIntoOutput)
        {
            for (int i = 0; i < countFrames; i++)
            {
                float s = 0f;
                if (_plcSamplesLeft > 0)
                {
                    float frac = _plcSamplesLeft / (float)VoiceConstants.PlcFadeSamples;
                    s = _lastSample * frac * frac * gain;
                    _plcSamplesLeft--;
                    if (_plcSamplesLeft == 0) _lastSample = 0f;
                }

                int baseIdx = (startFrame + i) * channels;
                if (multiplyIntoOutput)
                {
                    for (int c = 0; c < channels; c++) data[baseIdx + c] *= s;
                }
                else
                {
                    for (int c = 0; c < channels; c++) data[baseIdx + c] = s;
                }
            }
        }

        private static void WriteSilence(float[] data, int frames, int channels, bool multiplyIntoOutput)
        {
            int total = frames * channels;
            if (multiplyIntoOutput)
            {
                for (int i = 0; i < total; i++) data[i] = 0f;
            }
            else
            {
                Array.Clear(data, 0, total);
            }
        }
    }
}
