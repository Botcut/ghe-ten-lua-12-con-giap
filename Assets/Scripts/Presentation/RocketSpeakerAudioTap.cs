using System;
using TikTokBattleChaos.Core;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Zero-allocation audio-thread tap attached to the scene's AudioListener.
    /// Captures the exact combined audio playing out of the phone/PC speaker (BGM + SFX + Teammate Voices),
    /// downsampled to 12 kHz mono, and feeds it to RocketVoiceChat's Acoustic Echo Canceller (AEC)!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RocketSpeakerAudioTap : MonoBehaviour
    {
        private const int RingCapacity = 16384; // > 1.3s @ 12kHz mono
        private readonly float[] _ring = new float[RingCapacity];
        private readonly object _lock = new object();
        private int _readPos;
        private int _writePos;
        private int _available;
        private int _outputSampleRate = 48000;
        private double _resamplePhase;
        private volatile float _instantRms;
        private volatile bool _isCapturing;

        public float InstantSpeakerRms => _instantRms;
        public bool IsCapturing
        {
            get => _isCapturing;
            set
            {
                _isCapturing = value;
                if (!value) Clear();
            }
        }

        private void Awake()
        {
            _outputSampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        }

        public void Clear()
        {
            lock (_lock)
            {
                _readPos = 0;
                _writePos = 0;
                _available = 0;
                _resamplePhase = 0.0;
            }
            _instantRms = 0f;
        }

        /// <summary>
        /// Unity DSP audio thread callback — strictly zero allocations!
        /// Never modifies `data` (pure read-only monitor of what leaves the speaker).
        /// </summary>
        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (!_isCapturing || data == null || data.Length == 0 || channels <= 0) return;

            int frameCount = data.Length / channels;
            if (frameCount <= 0) return;

            double step = (double)_outputSampleRate / RocketVoiceCodec.SampleRate;
            if (step < 1.0) step = 1.0;

            double sumSq = 0.0;
            int outSamples = 0;

            lock (_lock)
            {
                double pos = _resamplePhase;
                while (pos < frameCount)
                {
                    int frameIdx = (int)pos;
                    int baseIdx = frameIdx * channels;
                    float mono = 0f;
                    for (int c = 0; c < channels; c++)
                        mono += data[baseIdx + c];
                    mono /= channels;

                    _ring[_writePos] = mono;
                    _writePos = (_writePos + 1) % RingCapacity;
                    if (_available < RingCapacity) _available++;
                    else _readPos = (_readPos + 1) % RingCapacity;

                    sumSq += (double)mono * mono;
                    outSamples++;
                    pos += step;
                }
                _resamplePhase = pos - frameCount;
            }

            if (outSamples > 0)
                _instantRms = (float)Math.Sqrt(sumSq / outSamples);
        }

        /// <summary>Drains newly captured 12kHz mono speaker samples on the Unity main thread.</summary>
        public int DrainMono12k(float[] dst, int maxCount)
        {
            if (dst == null || maxCount <= 0) return 0;
            lock (_lock)
            {
                int count = Math.Min(_available, Math.Min(maxCount, dst.Length));
                if (count <= 0) return 0;
                for (int i = 0; i < count; i++)
                {
                    dst[i] = _ring[_readPos];
                    _readPos = (_readPos + 1) % RingCapacity;
                }
                _available -= count;
                return count;
            }
        }
    }
}
