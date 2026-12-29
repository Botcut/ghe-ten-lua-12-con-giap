using System;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    /// <summary>
    /// Stateful 2nd-order Butterworth Band-Pass filter (280 Hz - 3,400 Hz @ 12 kHz)
    /// that isolates the human vocal formant band while rejecting deep BGM bass / rocket rumble
    /// and high-frequency hiss / UI clicks.
    /// </summary>
    public sealed class RocketSpeechFilterState
    {
        // 2nd-order Butterworth High-Pass @ 280 Hz, fs = 12000 Hz
        private const float HpB0 = 0.901630f;
        private const float HpB1 = -1.803260f;
        private const float HpB2 = 0.901630f;
        private const float HpA1 = -1.793558f;
        private const float HpA2 = 0.812962f;

        // 2nd-order Butterworth Low-Pass @ 3400 Hz, fs = 12000 Hz
        private const float LpB0 = 0.351571f;
        private const float LpB1 = 0.703142f;
        private const float LpB2 = 0.351571f;
        private const float LpA1 = 0.233096f;
        private const float LpA2 = 0.173188f;

        private float _hpX1, _hpX2, _hpY1, _hpY2;
        private float _lpX1, _lpX2, _lpY1, _lpY2;

        public void Reset()
        {
            _hpX1 = _hpX2 = _hpY1 = _hpY2 = 0f;
            _lpX1 = _lpX2 = _lpY1 = _lpY2 = 0f;
        }

        public float ProcessSample(float x)
        {
            float hp = HpB0 * x + HpB1 * _hpX1 + HpB2 * _hpX2 - HpA1 * _hpY1 - HpA2 * _hpY2;
            _hpX2 = _hpX1; _hpX1 = x;
            _hpY2 = _hpY1; _hpY1 = hp;

            float lp = LpB0 * hp + LpB1 * _lpX1 + LpB2 * _lpX2 - LpA1 * _lpY1 - LpA2 * _lpY2;
            _lpX2 = _lpX1; _lpX1 = hp;
            _lpY2 = _lpY1; _lpY1 = lp;
            return lp;
        }
    }

    /// <summary>
    /// Double-talk-aware Acoustic Echo Canceller (NLMS adaptive filter + Residual Echo Suppressor)
    /// designed specifically for phone & laptop speakers playing game audio / remote teammates' voices.
    /// Zero allocations per frame!
    /// </summary>
    public sealed class RocketEchoCancellerState
    {
        public const int FilterTaps = 192; // 16ms local acoustic window at 12kHz (aligned with speaker delay)
        public const int RefHistorySize = 4096; // ~340ms far-end speaker history ring buffer

        private readonly float[] _weights = new float[FilterTaps];
        private readonly float[] _refRing = new float[RefHistorySize];
        private int _refWritePos;
        private float _speakerEnvelope;
        private float _echoCouplingEstimate = 0.52f;
        private float _suppressionGain = 1.0f;
        private int _estimatedDelaySamples = 240; // ~20ms default speaker->mic acoustic latency
        private int _delaySearchCounter;

        public float SpeakerEnvelope => _speakerEnvelope;
        public float LastSuppressionGain => _suppressionGain;
        public bool LastFrameWasEchoSuppressed { get; private set; }

        public void Reset()
        {
            Array.Clear(_weights, 0, _weights.Length);
            Array.Clear(_refRing, 0, _refRing.Length);
            _refWritePos = 0;
            _speakerEnvelope = 0f;
            _echoCouplingEstimate = 0.52f;
            _suppressionGain = 1.0f;
            _estimatedDelaySamples = 240;
            _delaySearchCounter = 0;
            LastFrameWasEchoSuppressed = false;
        }

        /// <summary>Feeds freshly played 12kHz mono speaker audio (game SFX/BGM + remote voices) into the far-end reference.</summary>
        public void PushSpeakerReference(float[] mono12k, int offset, int count)
        {
            if (mono12k == null || count <= 0) return;
            int end = Math.Min(mono12k.Length, offset + count);
            double sumSq = 0.0;
            int n = end - offset;
            for (int i = offset; i < end; i++)
            {
                float s = mono12k[i];
                _refRing[_refWritePos] = s;
                _refWritePos = (_refWritePos + 1) % RefHistorySize;
                sumSq += (double)s * s;
            }
            float rms = n > 0 ? (float)Math.Sqrt(sumSq / n) : 0f;
            // Fast attack when speaker makes sound, slow release (~260ms) to cover room reverberation tail!
            float rate = rms > _speakerEnvelope ? 0.72f : 0.16f;
            _speakerEnvelope = Mathf.Lerp(_speakerEnvelope, rms, rate);
        }

        /// <summary>Updates speaker loudness envelope when only RMS is available (e.g. remote playback burst or fallback).</summary>
        public void NotifySpeakerActivityRms(float speakerRms)
        {
            float clamped = Mathf.Clamp01(speakerRms);
            float rate = clamped > _speakerEnvelope ? 0.75f : 0.18f;
            _speakerEnvelope = Mathf.Lerp(_speakerEnvelope, clamped, rate);
        }

        /// <summary>Decays the speaker envelope cleanly during silence frames.</summary>
        public void DecaySpeakerEnvelope(float factor = 0.78f)
        {
            _speakerEnvelope *= Mathf.Clamp(factor, 0.1f, 0.99f);
            if (_speakerEnvelope < 0.0005f) _speakerEnvelope = 0f;
        }

        /// <summary>
        /// Cancels acoustic echo from a 12kHz mono microphone frame in-place:
        /// 1. Periodically aligns bulk speaker->mic delay via coarse cross-correlation (0..220ms).
        /// 2. Runs Normalized LMS (NLMS) adaptive echo subtraction when speaker reference is active.
        /// 3. Applies smooth Double-Talk-Aware Residual Echo Suppression (AES) so phone speaker playback
        ///    never leaks into voice chat while close human speech still breaks through cleanly!
        /// </summary>
        public void ProcessMicFrame(float[] micSamples, int offset, int count, bool hardwareAecActive, float speakerRmsOverride = -1f)
        {
            LastFrameWasEchoSuppressed = false;
            if (micSamples == null || count <= 0) return;
            int end = Math.Min(micSamples.Length, offset + count);
            int n = end - offset;
            if (n <= 0) return;

            if (speakerRmsOverride >= 0f)
                NotifySpeakerActivityRms(speakerRmsOverride);

            float spkEnv = _speakerEnvelope;
            if (spkEnv < 0.006f)
            {
                // Speaker is silent: smoothly restore full 1.0x pass-through
                _suppressionGain = Mathf.Lerp(_suppressionGain, 1.0f, 0.45f);
                return;
            }

            // Measure pre-AEC mic RMS
            double preSumSq = 0.0;
            for (int i = offset; i < end; i++)
            {
                double v = micSamples[i];
                preSumSq += v * v;
            }
            float micRmsPre = (float)Math.Sqrt(preSumSq / n);

            // Step 1: Coarse delay alignment every ~6 frames (0..220ms in 24-sample steps = 2ms resolution)
            if (++_delaySearchCounter >= 6)
            {
                _delaySearchCounter = 0;
                int bestDelay = _estimatedDelaySamples;
                float bestCorr = 0.02f;
                int maxDelay = Math.Min(2640, RefHistorySize - n - FilterTaps - 1);
                for (int d = 0; d <= maxDelay; d += 32)
                {
                    double dot = 0.0, eM = 1e-6, eR = 1e-6;
                    int refStart = (_refWritePos - n - d + RefHistorySize * 2) % RefHistorySize;
                    for (int i = 0; i < n; i += 4)
                    {
                        float m = micSamples[offset + i];
                        float r = _refRing[(refStart + i) % RefHistorySize];
                        dot += m * r;
                        eM += m * m;
                        eR += r * r;
                    }
                    float corr = (float)(Math.Abs(dot) / Math.Sqrt(eM * eR));
                    if (corr > bestCorr)
                    {
                        bestCorr = corr;
                        bestDelay = d;
                    }
                }
                _estimatedDelaySamples = bestDelay;
            }

            // Step 2: Sample-by-sample NLMS adaptive echo cancellation (frozen during strong double-talk)
            float echoThresholdRatio = hardwareAecActive ? 0.34f : 0.78f;
            float predictedEchoRms = spkEnv * _echoCouplingEstimate;
            bool likelyDoubleTalk = micRmsPre > predictedEchoRms * (hardwareAecActive ? 1.55f : 1.85f) + 0.022f;

            float mu = likelyDoubleTalk ? 0.02f : 0.24f;
            int baseRefIdx = (_refWritePos - n - _estimatedDelaySamples + RefHistorySize * 4) % RefHistorySize;

            double postSumSq = 0.0;
            for (int i = 0; i < n; i++)
            {
                int rHead = (baseRefIdx + i) % RefHistorySize;
                float yHat = 0f;
                float refPower = 0.002f;
                // Strided 64-tap inner loop (covers 192 samples = 16ms at 3-sample stride -> super fast on mobile!)
                for (int k = 0; k < FilterTaps; k += 3)
                {
                    int idx = (rHead - k + RefHistorySize) % RefHistorySize;
                    float rv = _refRing[idx];
                    yHat += _weights[k] * rv;
                    refPower += rv * rv;
                }

                float err = micSamples[offset + i] - yHat;
                float step = (mu * err) / refPower;
                if (step > 0.15f) step = 0.15f;
                else if (step < -0.15f) step = -0.15f;

                for (int k = 0; k < FilterTaps; k += 3)
                {
                    int idx = (rHead - k + RefHistorySize) % RefHistorySize;
                    _weights[k] = Mathf.Clamp(_weights[k] * 0.9997f + step * _refRing[idx], -1.5f, 1.5f);
                }

                micSamples[offset + i] = err;
                postSumSq += (double)err * err;
            }
            float micRmsPost = (float)Math.Sqrt(postSumSq / n);

            // Step 3: Double-Talk-Aware Residual Echo Suppressor (AES)
            // When speaker is playing and mic energy stays below the speaker-bleed ceiling, cleanly gate out echo!
            float bleedCeiling = spkEnv * echoThresholdRatio + 0.004f;
            float targetGain;
            if (micRmsPost <= bleedCeiling)
            {
                // Pure speaker echo -> hard suppress so teammates NEVER hear phone audio!
                targetGain = 0.0f;
                LastFrameWasEchoSuppressed = true;
                // Gently adapt acoustic coupling estimate from observed echo leakage
                if (spkEnv > 0.02f)
                    _echoCouplingEstimate = Mathf.Lerp(_echoCouplingEstimate, Mathf.Clamp(micRmsPre / spkEnv, 0.18f, 1.15f), 0.08f);
            }
            else if (micRmsPost < bleedCeiling * 1.65f)
            {
                // Transition knee: smooth Wiener-style partial suppression
                float t = Mathf.InverseLerp(bleedCeiling, bleedCeiling * 1.65f, micRmsPost);
                targetGain = t * t;
            }
            else
            {
                // Clear local human voice talking over speaker (double-talk!) -> pass through cleanly!
                targetGain = 1.0f;
            }

            float gainRate = targetGain < _suppressionGain ? 0.80f : 0.35f;
            _suppressionGain = Mathf.Lerp(_suppressionGain, targetGain, gainRate);
            if (_suppressionGain < 0.04f)
            {
                for (int i = offset; i < end; i++) micSamples[i] = 0f;
                LastFrameWasEchoSuppressed = true;
            }
            else if (_suppressionGain < 0.99f)
            {
                for (int i = offset; i < end; i++) micSamples[i] *= _suppressionGain;
            }
        }
    }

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
        /// Isolates human speech (280 Hz - 3,400 Hz band-pass) and classifies whether the frame matches
        /// real human vocal characteristics (speech-band energy ratio + zero-crossing rate) rather than
        /// sub-bass game explosions, BGM thumps, or broadband static hiss.
        /// Returns true if the frame passes human-voice classification (or is quiet).
        /// </summary>
        public static bool ApplyHumanVoiceIsolation(
            float[] samples,
            int offset,
            int count,
            RocketSpeechFilterState filter,
            out float speechBandRatio,
            out float zeroCrossingRate)
        {
            speechBandRatio = 1f;
            zeroCrossingRate = 0f;
            if (samples == null || count <= 0 || filter == null) return true;
            int end = Math.Min(samples.Length, offset + count);
            int n = end - offset;
            if (n <= 1) return true;

            double fullEnergy = 0.0;
            double speechEnergy = 0.0;
            int zc = 0;
            float prev = 0f;

            for (int i = offset; i < end; i++)
            {
                float raw = samples[i];
                fullEnergy += (double)raw * raw;
                float filtered = filter.ProcessSample(raw);
                samples[i] = filtered;
                speechEnergy += (double)filtered * filtered;

                if (i > offset && ((filtered >= 0f && prev < 0f) || (filtered < 0f && prev >= 0f)))
                    zc++;
                prev = filtered;
            }

            speechBandRatio = fullEnergy > 1e-9 ? (float)Math.Sqrt(speechEnergy / fullEnergy) : 0f;
            zeroCrossingRate = (float)zc / (n - 1);

            // Human voice @ 12kHz: voiced vowels ~0.03-0.18 ZCR, unvoiced fricatives up to ~0.36 ZCR;
            // Pure hiss/white noise sits > 0.44 ZCR; sub-bass explosions / kick drums have speechBandRatio < 0.28!
            bool validSpeech = speechBandRatio >= 0.28f && zeroCrossingRate >= 0.015f && zeroCrossingRate <= 0.42f;
            if (!validSpeech)
            {
                // Attenuate non-human rumble/hiss strongly so it cannot falsely trigger voice transmission
                for (int i = offset; i < end; i++)
                    samples[i] *= 0.12f;
            }
            return validSpeech;
        }

        /// <summary>
        /// High-quality linear resampler converting arbitrary hardware capture rate (e.g. 16 kHz / 48 kHz)
        /// cleanly to our 12,000 Hz ADPCM codec rate.
        /// </summary>
        public static int ResampleMono(float[] src, int srcCount, int srcRate, float[] dst, int dstOffset, int maxDstCount)
        {
            if (src == null || dst == null || srcCount <= 0 || srcRate <= 0 || maxDstCount <= 0) return 0;
            if (srcRate == SampleRate)
            {
                int copy = Math.Min(srcCount, maxDstCount);
                Array.Copy(src, 0, dst, dstOffset, copy);
                return copy;
            }

            double ratio = (double)srcRate / SampleRate;
            int outCount = Math.Min(maxDstCount, (int)Math.Floor(srcCount / ratio));
            for (int i = 0; i < outCount; i++)
            {
                double srcPos = i * ratio;
                int idx = (int)srcPos;
                float frac = (float)(srcPos - idx);
                float s0 = src[Math.Min(idx, srcCount - 1)];
                float s1 = src[Math.Min(idx + 1, srcCount - 1)];
                dst[dstOffset + i] = s0 + (s1 - s0) * frac;
            }
            return outCount;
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
