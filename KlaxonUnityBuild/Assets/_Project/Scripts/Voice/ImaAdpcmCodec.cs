using System;

namespace Klaxon.Voice
{
    /// <summary>
    /// Pure managed C# Intel/DVI IMA ADPCM 4-bit voice codec (zero allocations, zero unsafe code,
    /// 100% IL2CPP &amp; Mono safe across macOS &amp; Win64).
    /// Packet layout (324 bytes for 640 samples @ 16 kHz = 8.1 KB/s per active speaker):
    ///   [0..1] Int16 LE initial predictor
    ///   [2]    Byte stepIndex (0..88)
    ///   [3]    Byte reserved (0)
    ///   [4..323] 320 bytes of packed 4-bit ADPCM nibbles (even sample = low nibble, odd = high nibble)
    /// Every packet carries its own predictor/stepIndex so dropped UDP frames never corrupt subsequent audio!
    /// </summary>
    public static class ImaAdpcmCodec
    {
        private static readonly int[] IndexTable =
        {
            -1, -1, -1, -1, 2, 4, 6, 8,
            -1, -1, -1, -1, 2, 4, 6, 8
        };

        private static readonly int[] StepTable =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17,
            19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
            50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
            130, 143, 157, 173, 190, 209, 230, 253, 279, 307,
            337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
            876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
            2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
            5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899,
            15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
        };

        public struct State
        {
            public int Predictor;
            public int StepIndex;

            public void Reset()
            {
                Predictor = 0;
                StepIndex = 0;
            }
        }

        /// <summary>
        /// Encodes exactly <paramref name="sampleCount"/> mono floats (-1..+1) into <paramref name="dst"/>.
        /// Self-contained header guarantees dropped UDP packets never cascade corruption.
        /// Returns bytes written (HeaderBytes + sampleCount/2).
        /// </summary>
        public static int EncodeFrame(float[] src, int srcOffset, int sampleCount, byte[] dst, ref State state)
        {
            if (src == null || dst == null || sampleCount <= 0) return 0;
            int payloadBytes = sampleCount >> 1;
            int totalBytes = VoiceConstants.HeaderBytes + payloadBytes;
            if (dst.Length < totalBytes) return 0;

            // Anchor predictor directly to first sample so each packet decodes accurately even after packet loss.
            int predictor = FloatToInt16(src[srcOffset]);
            int stepIndex = ClampStepIndex(state.StepIndex);

            dst[0] = (byte)(predictor & 0xFF);
            dst[1] = (byte)((predictor >> 8) & 0xFF);
            dst[2] = (byte)stepIndex;
            dst[3] = 0;

            int outIdx = VoiceConstants.HeaderBytes;
            for (int i = 0; i < sampleCount; i += 2)
            {
                byte lo = EncodeSample(FloatToInt16(src[srcOffset + i]), ref predictor, ref stepIndex);
                byte hi = (i + 1 < sampleCount)
                    ? EncodeSample(FloatToInt16(src[srcOffset + i + 1]), ref predictor, ref stepIndex)
                    : (byte)0;
                dst[outIdx++] = (byte)(lo | (hi << 4));
            }

            state.Predictor = predictor;
            state.StepIndex = stepIndex;
            return totalBytes;
        }

        /// <summary>
        /// Decodes a self-contained IMA ADPCM frame into mono floats (-1..+1). Zero heap allocations.
        /// Returns number of decoded samples written into <paramref name="dst"/>.
        /// </summary>
        public static int DecodeFrame(ArraySegment<byte> src, float[] dst)
        {
            if (src.Array == null || dst == null || src.Count <= VoiceConstants.HeaderBytes) return 0;

            byte[] arr = src.Array;
            int off = src.Offset;
            int predictor = (short)(arr[off] | (arr[off + 1] << 8));
            int stepIndex = ClampStepIndex(arr[off + 2]);

            int payloadBytes = src.Count - VoiceConstants.HeaderBytes;
            int maxSamples = Math.Min(payloadBytes << 1, dst.Length);
            int inIdx = off + VoiceConstants.HeaderBytes;
            int outIdx = 0;

            for (int b = 0; b < payloadBytes && outIdx < maxSamples; b++)
            {
                byte packed = arr[inIdx + b];
                dst[outIdx++] = DecodeNibble(packed & 0x0F, ref predictor, ref stepIndex) * (1.0f / 32768f);
                if (outIdx < maxSamples)
                {
                    dst[outIdx++] = DecodeNibble((packed >> 4) & 0x0F, ref predictor, ref stepIndex) * (1.0f / 32768f);
                }
            }

            return outIdx;
        }

        private static byte EncodeSample(int sample, ref int predictor, ref int stepIndex)
        {
            int step = StepTable[stepIndex];
            int diff = sample - predictor;
            int code = 0;
            if (diff < 0)
            {
                code = 8;
                diff = -diff;
            }

            int vpDiff = step >> 3;
            if (diff >= step)
            {
                code |= 4;
                diff -= step;
                vpDiff += step;
            }

            step >>= 1;
            if (diff >= step)
            {
                code |= 2;
                diff -= step;
                vpDiff += step;
            }

            step >>= 1;
            if (diff >= step)
            {
                code |= 1;
                vpDiff += step;
            }

            if ((code & 8) != 0) predictor -= vpDiff;
            else predictor += vpDiff;

            if (predictor > 32767) predictor = 32767;
            else if (predictor < -32768) predictor = -32768;

            stepIndex = ClampStepIndex(stepIndex + IndexTable[code]);
            return (byte)code;
        }

        private static int DecodeNibble(int code, ref int predictor, ref int stepIndex)
        {
            int step = StepTable[stepIndex];
            int vpDiff = step >> 3;
            if ((code & 4) != 0) vpDiff += step;
            if ((code & 2) != 0) vpDiff += step >> 1;
            if ((code & 1) != 0) vpDiff += step >> 2;

            if ((code & 8) != 0) predictor -= vpDiff;
            else predictor += vpDiff;

            if (predictor > 32767) predictor = 32767;
            else if (predictor < -32768) predictor = -32768;

            stepIndex = ClampStepIndex(stepIndex + IndexTable[code & 0x0F]);
            return predictor;
        }

        private static int FloatToInt16(float sample)
        {
            if (sample >= 1.0f) return 32767;
            if (sample <= -1.0f) return -32768;
            return (int)(sample * 32767f);
        }

        private static int ClampStepIndex(int idx)
        {
            if (idx < 0) return 0;
            if (idx > 88) return 88;
            return idx;
        }
    }
}
