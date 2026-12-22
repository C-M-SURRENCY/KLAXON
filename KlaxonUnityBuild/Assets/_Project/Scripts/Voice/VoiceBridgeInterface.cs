using System;

namespace Klaxon.Voice
{
    /// <summary>
    /// Decoupled voice ring buffer contract for future RadioImpostor (gated behind ENABLE_FULL_ROSTER).
    /// Zero dependency on Dissonance until Dissonance Voice Chat is installed.
    /// </summary>
    public interface IVoiceRingBuffer
    {
        void PushPcm(ulong speakerId, ReadOnlySpan<float> samples, int sampleRate);
        bool TryPopRandomClip(out ulong speakerId, out float[] pcm, float minSec, float maxSec);
        void Clear();
    }

    /// <summary>
    /// Decoupled voice system hook for Dissonance proximity spatial audio, bunker wall occlusion,
    /// airlock muffled radio cutoff, and detonation hard mute.
    /// </summary>
    public interface IVoiceSystem
    {
        bool IsActive { get; }
        bool IsMuted { get; }
        void SetProximityOcclusion(ulong targetPlayerId, int occludedWallCount);
        void SetRadioFilter(ulong targetPlayerId, bool muffled);
        void SetAirlockOutsideCutoff(ulong targetPlayerId, bool cutoffWithStatic);
        void SetDetonationMute(bool muted);
        void CutAllVoice();
        void RestoreVoice();
        void BindRingBuffer(IVoiceRingBuffer buffer);
    }

    /// <summary>
    /// Safe no-op implementation active before Dissonance Voice Chat is installed.
    /// </summary>
    public sealed class NullVoiceSystem : IVoiceSystem
    {
        private bool _muted;
        private IVoiceRingBuffer _ringBuffer;

        public bool IsActive => false;
        public bool IsMuted => _muted;
        public IVoiceRingBuffer BoundRingBuffer => _ringBuffer;

        public void SetProximityOcclusion(ulong targetPlayerId, int occludedWallCount) { }
        public void SetRadioFilter(ulong targetPlayerId, bool muffled) { }
        public void SetAirlockOutsideCutoff(ulong targetPlayerId, bool cutoffWithStatic) { }
        public void SetDetonationMute(bool muted) => _muted = muted;
        public void CutAllVoice() => _muted = true;
        public void RestoreVoice() => _muted = false;
        public void BindRingBuffer(IVoiceRingBuffer buffer) => _ringBuffer = buffer;
    }
}
