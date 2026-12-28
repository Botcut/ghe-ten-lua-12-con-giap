using System;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    /// <summary>
    /// Stateless per-packet 4-bit IMA ADPCM speech codec (8:1 compression vs float32 PCM).
    /// At 12,000 Hz mono with 60ms frames (720 samples), each packet is only ~364 bytes (~6 KB/s),
    /// fitting inside a single Unreliable UDP datagram over Unity Relay or LAN with zero drift on packet loss.
    /// </summary>
    public static class RocketVoiceCodec
    {
        public const int SampleRate = 12000;
        public const int FrameSamples = 720; // 60ms @ 12kHz

        public const float MinMicGain = 0.5f;
        public const float MaxMicGain = 4.5f;
        public const float DefaultMicGain = 2.2f;

        public const float MinPlayerVolume = 0f;
        public const float MaxPlayerVolume = 2.0f;
        public const float DefaultPlayerVolume = 1.0f;

        public const float MinNoiseGate = 0f;
        public const float MaxNoiseGate = 1.0f;
        public const float DefaultNoiseGate = 0.18f;

        private const float AgcTargetRms = 0.24f;
        private const float AgcSpeechFloorRms = 0.005f;
        private const float AgcMaxAutoMultiplier = 2.5f;

        public static float ClampMicGain(float gain) => Mathf.Clamp(gain, MinMicGain, MaxMicGain);
        public static float ClampPlayerVolume(float volume) => Mathf.Clamp(volume, MinPlayerVolume, MaxPlayerVolume);
        public static float ClampNoiseGate(float gate) => Mathf.Clamp(gate, MinNoiseGate, MaxNoiseGate);

        /// <summary>
        /// Broadcast-style microphone preamp DSP:
        /// 1. High-pass DC offset removal (prevents DC hum/clicks at high boost).
        /// 2. Optional smooth Automatic Gain Control (AGC) that lifts quiet phone/laptop mics up to ~2.5x.
        /// 3. User-configurable Mic Gain amplifier (0.5x .. 4.5x).
        /// 4. Smooth hyperbolic-tangent (tanh) soft-knee limiter so shouting never harshly clips or crackles.
        /// Returns the post-amplification RMS level (0..1) for VAD and live level meter UI.
        /// </summary>
        public static float ApplyMicAmplifier(
            float[] samples,
            int offset,
            int count,
            float micGain,
            bool autoBoostEnabled,
            ref float dcOffset,
            ref float agcEnvelopeGain,
            float noiseGate = 0f)
        {
            if (samples == null || count <= 0) return 0f;
            int end = Math.Min(samples.Length, offset + count);
            if (end <= offset) return 0f;

            float userGain = ClampMicGain(micGain);
            float clampedGate = ClampNoiseGate(noiseGate);
            if (agcEnvelopeGain <= 0.1f || float.IsNaN(agcEnvelopeGain))
                agcEnvelopeGain = 1.0f;

            // 1. Remove DC bias first & measure raw centered speech RMS
            double rawSumSq = 0.0;
            int n = end - offset;
            for (int i = offset; i < end; i++)
            {
                float s = samples[i];
                dcOffset = dcOffset * 0.995f + s * 0.005f;
                float centered = s - dcOffset;
                samples[i] = centered;
                rawSumSq += (double)centered * centered;
            }
            float rawRms = (float)Math.Sqrt(rawSumSq / n);

            // 1b. Noise Gate: cleanly suppresses steady background fan / keyboard hum before AGC & gain!
            float gateFloor = clampedGate * 0.055f;
            float gateAttenuation = 1.0f;
            if (gateFloor > 0.0001f && rawRms < gateFloor)
            {
                if (rawRms <= gateFloor * 0.65f)
                {
                    for (int i = offset; i < end; i++)
                        samples[i] = 0f;
                    agcEnvelopeGain = Mathf.Lerp(agcEnvelopeGain, 1.0f, 0.12f);
                    return 0f;
                }
                float t = Mathf.InverseLerp(gateFloor * 0.65f, gateFloor, rawRms);
                gateAttenuation = t * t;
            }

            // 2. Smooth Automatic Gain Control (only ramps up during real speech so silence noise doesn't pump)
            float autoMult = 1.0f;
            if (autoBoostEnabled)
            {
                if (rawRms >= Math.Max(AgcSpeechFloorRms, gateFloor))
                {
                    float desiredTotal = AgcTargetRms / rawRms;
                    float desiredAuto = Mathf.Clamp(desiredTotal / userGain, 1.0f, AgcMaxAutoMultiplier);
                    // Fast attack when voice gets loud (prevents blast), gentle lift when quiet
                    float rate = desiredAuto < agcEnvelopeGain ? 0.35f : 0.18f;
                    agcEnvelopeGain = Mathf.Lerp(agcEnvelopeGain, desiredAuto, rate);
                }
                else
                {
                    // Gently relax toward neutral 1.15x during silence
                    agcEnvelopeGain = Mathf.Lerp(agcEnvelopeGain, 1.15f, 0.06f);
                }
                autoMult = Mathf.Clamp(agcEnvelopeGain, 1.0f, AgcMaxAutoMultiplier);
            }
            else
            {
                agcEnvelopeGain = 1.0f;
            }

            // Cap combined linear gain before soft-limiter so extreme quiet noise isn't overblown
            float totalGain = Mathf.Clamp(userGain * autoMult, MinMicGain, 7.5f) * gateAttenuation;

            // 3. Amplify + smooth tanh soft-knee limiter (warm broadcast loudness, zero harsh digital clipping!)
            double outSumSq = 0.0;
            for (int i = offset; i < end; i++)
            {
                float boosted = samples[i] * totalGain;
                float limited = (float)Math.Tanh(boosted * 1.12f) * 0.96f;
                samples[i] = limited;
                outSumSq += (double)limited * limited;
            }

            return (float)Math.Sqrt(outSumSq / n);
        }

        /// <summary>
        /// Applies per-player playback volume scaling.
        /// Unity's AudioSource.volume clamps at 1.0, so any boost above 100% (1.0 .. 2.0) is applied
        /// cleanly in PCM space with a smooth tanh soft limiter so quiet teammates sound up to 2x louder!
        /// </summary>
        public static void ApplyPlaybackGain(float[] samples, float digitalBoost)
        {
            if (samples == null || samples.Length == 0) return;
            if (digitalBoost <= 1.001f) return;
            float boost = Mathf.Clamp(digitalBoost, 1.0f, MaxPlayerVolume);
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = (float)Math.Tanh(samples[i] * boost) * 0.98f;
            }
        }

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

        public static float ComputeRms(float[] samples, int offset, int count)
        {
            if (samples == null || count <= 0) return 0f;
            int end = Math.Min(samples.Length, offset + count);
            double sum = 0.0;
            int n = 0;
            for (int i = offset; i < end; i++)
            {
                double v = samples[i];
                sum += v * v;
                n++;
            }
            return n > 0 ? (float)Math.Sqrt(sum / n) : 0f;
        }

        public static byte[] Encode(float[] samples, int offset, int count)
        {
            if (samples == null || count <= 0) return Array.Empty<byte>();
            count = Math.Min(count, samples.Length - offset);
            if (count <= 0) return Array.Empty<byte>();

            // Header (6 bytes): int16 firstSample, byte initIndex, byte reserved, ushort sampleCount
            int payloadNibbles = Math.Max(0, count - 1);
            int payloadBytes = (payloadNibbles + 1) / 2;
            byte[] output = new byte[6 + payloadBytes];

            int predictor = FloatToPcm16(samples[offset]);
            int stepIndex = 16; // sensible mid-low initial speech step

            output[0] = (byte)(predictor & 0xFF);
            output[1] = (byte)((predictor >> 8) & 0xFF);
            output[2] = (byte)stepIndex;
            output[3] = 0;
            output[4] = (byte)(count & 0xFF);
            output[5] = (byte)((count >> 8) & 0xFF);

            int outByteIdx = 6;
            bool highNibble = false;
            byte curByte = 0;

            for (int i = 1; i < count; i++)
            {
                int sample = FloatToPcm16(samples[offset + i]);
                int step = StepTable[stepIndex];
                int diff = sample - predictor;
                int nibble = 0;

                if (diff < 0)
                {
                    nibble = 8;
                    diff = -diff;
                }

                int delta = step >> 3;
                if (diff >= step) { nibble |= 4; diff -= step; delta += step; }
                step >>= 1;
                if (diff >= step) { nibble |= 2; diff -= step; delta += step; }
                step >>= 1;
                if (diff >= step) { nibble |= 1; delta += step; }

                if ((nibble & 8) != 0) predictor -= delta;
                else predictor += delta;

                if (predictor > 32767) predictor = 32767;
                else if (predictor < -32768) predictor = -32768;

                stepIndex += IndexTable[nibble & 0x0F];
                if (stepIndex < 0) stepIndex = 0;
                else if (stepIndex > 88) stepIndex = 88;

                if (!highNibble)
                {
                    curByte = (byte)(nibble & 0x0F);
                    highNibble = true;
                }
                else
                {
                    curByte |= (byte)((nibble & 0x0F) << 4);
                    output[outByteIdx++] = curByte;
                    highNibble = false;
                }
            }

            if (highNibble && outByteIdx < output.Length)
                output[outByteIdx] = curByte;

            return output;
        }

        public static float[] Decode(byte[] data)
        {
            if (data == null || data.Length < 6) return Array.Empty<float>();

            int predictor = (short)(data[0] | (data[1] << 8));
            int stepIndex = Math.Clamp((int)data[2], 0, 88);
            int sampleCount = data[4] | (data[5] << 8);
            if (sampleCount <= 0 || sampleCount > 16384) return Array.Empty<float>();

            float[] pcm = new float[sampleCount];
            pcm[0] = predictor / 32768f;

            int inByteIdx = 6;
            bool highNibble = false;
            byte curByte = 0;

            for (int i = 1; i < sampleCount; i++)
            {
                int nibble;
                if (!highNibble)
                {
                    if (inByteIdx >= data.Length) break;
                    curByte = data[inByteIdx++];
                    nibble = curByte & 0x0F;
                    highNibble = true;
                }
                else
                {
                    nibble = (curByte >> 4) & 0x0F;
                    highNibble = false;
                }

                int step = StepTable[stepIndex];
                int delta = step >> 3;
                if ((nibble & 4) != 0) delta += step;
                if ((nibble & 2) != 0) delta += step >> 1;
                if ((nibble & 1) != 0) delta += step >> 2;

                if ((nibble & 8) != 0) predictor -= delta;
                else predictor += delta;

                if (predictor > 32767) predictor = 32767;
                else if (predictor < -32768) predictor = -32768;

                stepIndex += IndexTable[nibble & 0x0F];
                if (stepIndex < 0) stepIndex = 0;
                else if (stepIndex > 88) stepIndex = 88;

                pcm[i] = predictor / 32768f;
            }

            return pcm;
        }

        private static int FloatToPcm16(float sample)
        {
            float clamped = Mathf.Clamp(sample, -1f, 1f);
            return Mathf.Clamp(Mathf.RoundToInt(clamped * 32767f), -32768, 32767);
        }
    }
}
