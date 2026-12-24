using UnityEngine;

namespace Klaxon.Voice
{
    /// <summary>
    /// Single source of truth for KLAXON 3D proximity VOIP DSP, compression, jitter buffer,
    /// distance attenuation, occlusion cutoffs, and AcousticBus voice thresholds.
    /// </summary>
    public static class VoiceConstants
    {
        // Capture & Codec (IMA ADPCM 4:1 -> 324 bytes/frame @ 25 fps = 8.1 KB/s per active speaker)
        public const int SampleRate = 16000;
        public const int FrameSamples = 640;           // 40 ms @ 16 kHz
        public const int HeaderBytes = 4;              // short predictor + byte stepIndex + byte pad
        public const int AdpcmPayloadBytes = 320;      // 640 samples * 4 bits / 8
        public const int EncodedFrameBytes = HeaderBytes + AdpcmPayloadBytes; // 324 bytes
        public const int PacketsPerSec = 25;
        public const float FrameDurationSec = FrameSamples / (float)SampleRate; // 0.04s
        public const int MaxServerPacketsPerSec = 35;  // anti-flood / corrupt-clock cap
        public const int MicClipLengthSec = 1;

        // Pre-processing DSP
        public const float DcBlockCoeff = 0.968f;      // ~80 Hz 1-pole high-pass @ 16 kHz
        public const float DefaultInputGain = 1.00f;
        public const float MinInputGain = 0.00f;
        public const float MaxInputGain = 2.00f;
        public const float DefaultNoiseGate = 0.025f;
        public const float MinNoiseGate = 0.000f;
        public const float MaxNoiseGate = 0.180f;
        public const float NoiseGateCloseRatio = 0.65f;
        public const int NoiseGateHoldFrames = 7;      // 0.28s hold prevents clipped consonants

        // Jitter Buffer & PLC
        public const int JitterCapacitySamples = 8192; // 512 ms @ 16 kHz
        public const int JitterPrebufferFrames = 3;    // 120 ms target prebuffer
        public const int JitterPrebufferSamples = JitterPrebufferFrames * FrameSamples; // 1920
        public const int JitterDriftHighFrames = 7;    // 280 ms triggers gentle catch-up
        public const int JitterDriftHighSamples = JitterDriftHighFrames * FrameSamples; // 4480
        public const int JitterOverflowDropTargetSamples = 4 * FrameSamples;            // 2560
        public const float DriftCatchupRatio = 1.025f; // +2.5% playback speed catch-up
        public const int PlcFadeSamples = 160;         // 10 ms fade-to-zero on underrun (no clicks!)

        // Sequence Wrap Guard
        public const int StaleSequenceWindow = 20;

        // Spatial Distance Curves & Server Filtering
        public const float ServerRelayMaxDistM = 36.0f;
        public const float ServerRelayMaxDistSqr = ServerRelayMaxDistM * ServerRelayMaxDistM; // 1296
        public const float SpatialMinDistM = 2.0f;
        public const float SpatialMaxDistM = 30.0f;
        public const float EmitterHeightOffsetM = 1.38f; // chunky 1.60m EOD-7 helmet/throat height

        // Occlusion & Suit Resonance
        public const float OcclusionProbeIntervalSec = 0.11f;
        public const float OcclusionMaxDistM = 32.0f;
        public const float OcclusionEarOffsetM = 0.28f;
        public const float OcclusionSmoothSpeed = 10.0f;
        public const float OpenCutoffHz = 22000f;
        public const float WallCutoffHz = 1150f;
        public const float WallVolMult = 0.56f;
        public const float DoorCutoffHz = 900f;
        public const float DoorVolMult = 0.62f;
        public const float HelmetHighPassHz = 160f;

        // AcousticBus -> Geiger Hunter Detection (rate-limited!)
        public const float AcousticEmitIntervalSec = 0.45f;
        public const float AcousticRmsSmoothAlpha = 0.35f;
        public const float WhisperMinRms = 0.06f;
        public const float TalkMinRms = 0.14f;
        public const float YellMinRms = 0.32f;
        public const float ScreamMinRms = 0.58f;
        public const float WhisperRadiusM = 3.5f;
        public const float TalkRadiusM = 12.0f;
        public const float YellRadiusM = 22.0f;
        public const float ScreamRadiusM = 30.0f;

        // Quartermaster Reaction (StagingLobby)
        public const float QuartermasterYellRms = 0.38f;
        public const float QuartermasterYellDistM = 4.5f;
        public const float QuartermasterYellCooldownSec = 8.0f;

        // Default Push-to-Talk key (explicitly NOT 'V' to avoid crew ritual clash!)
        public const string DefaultPttKey = "t";

        // macOS permission description
        public const string MacMicrophoneUsageDescription = "KLAXON uses your microphone for proximity voice chat with your crew.";

        /// <summary>
        /// Builds the KLAXON proximity rolloff curve:
        /// 1.0 @ 0-2m, 0.65 @ 6m, 0.32 @ 14m, 0.10 @ 22m, 0.0 @ 30m.
        /// </summary>
        public static AnimationCurve BuildProximityRolloffCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.0f / SpatialMaxDistM, 1.00f, 0f, 0f),
                new Keyframe(2.0f / SpatialMaxDistM, 1.00f, 0f, -0.09f),
                new Keyframe(6.0f / SpatialMaxDistM, 0.65f, -0.06f, -0.05f),
                new Keyframe(14.0f / SpatialMaxDistM, 0.32f, -0.032f, -0.028f),
                new Keyframe(22.0f / SpatialMaxDistM, 0.10f, -0.020f, -0.015f),
                new Keyframe(1.0f, 0.00f, 0f, 0f));
        }

        public static void MapVoiceRmsToAcoustic(float smoothedRms, out float radiusM, out int priority)
        {
            if (smoothedRms >= ScreamMinRms)
            {
                radiusM = ScreamRadiusM;
                priority = 1;
            }
            else if (smoothedRms >= YellMinRms)
            {
                radiusM = YellRadiusM;
                priority = 1;
            }
            else if (smoothedRms >= TalkMinRms)
            {
                radiusM = TalkRadiusM;
                priority = 0;
            }
            else if (smoothedRms >= WhisperMinRms)
            {
                radiusM = WhisperRadiusM;
                priority = 0;
            }
            else
            {
                radiusM = 0f;
                priority = 0;
            }
        }
    }
}
