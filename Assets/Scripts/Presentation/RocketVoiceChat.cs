using System;
using System.Collections;
using System.Collections.Generic;
using TikTokBattleChaos.Core;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Built-in cross-platform real-time Voice Chat engine (Windows PC + Android Mobile)
    /// running directly over Netcode / Unity Relay / LAN with ZERO external Vivox setup needed!
    /// Uses 12kHz IMA ADPCM (~6 KB/s while speaking, 0 KB/s when silent via VAD)
    /// and per-speaker jitter-buffered streaming AudioClips.
    /// </summary>
    public sealed class RocketVoiceChat : MonoBehaviour
    {
        private const int SampleRate = RocketVoiceCodec.SampleRate;
        private const int FrameSamples = RocketVoiceCodec.FrameSamples;
        private const int MicClipLengthSec = 2;
        private const int PlaybackRingSec = 2;
        private const int PlaybackRingSamples = SampleRate * PlaybackRingSec;
        private const int JitterLeadSamples = FrameSamples * 2; // 120ms smooth jitter buffer
        private const float VadThresholdRms = 0.011f;
        private const float VadHangoverSeconds = 0.34f;
        private const float RemoteIdleStopSeconds = 0.85f;

        private sealed class RemoteSpeaker
        {
            public int SpeakerId;
            public string Name;
            public GameObject Obj;
            public AudioSource Source;
            public AudioClip Clip;
            public int WritePos;
            public int LastClearPos;
            public float LastPacketTime;
            public float LastVoiceTime;
        }

        public event Action<byte[]> EncodedFrameReady;
        public event Action<bool, string> MicStateChanged;
        public event Action<bool, string> SpeakingStateChanged; // (localSpeaking, activeSpeakerLabel)

        public bool IsMicEnabled => _micActive;
        public bool IsLocalSpeaking => _localSpeaking;
        public string ActiveSpeakerLabel => _activeSpeakerLabel;

        private AudioClip _micClip;
        private string _micDevice;
        private int _micLastReadPos;
        private bool _micActive;
        private bool _awaitingPermission;
        private float _vadHangoverTimer;
        private bool _localSpeaking;
        private float _dcOffset;
        private string _activeSpeakerLabel = string.Empty;
        private readonly float[] _readBuf = new float[FrameSamples];
        private readonly float[] _zeroBuf = new float[2048];
        private readonly Dictionary<int, RemoteSpeaker> _speakers = new Dictionary<int, RemoteSpeaker>();

        public void ToggleMic()
        {
            if (_micActive || _awaitingPermission)
                StopMic("Mic: TẮT");
            else
                StartMic();
        }

        public void StartMic()
        {
            if (_micActive || _awaitingPermission) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                _awaitingPermission = true;
                MicStateChanged?.Invoke(false, "Đang xin quyền Micro trên Android...");
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                StartCoroutine(WaitForAndroidMicPermissionRoutine());
                return;
            }
#endif
            BeginMicrophoneCapture();
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private IEnumerator WaitForAndroidMicPermissionRoutine()
        {
            float elapsed = 0f;
            while (_awaitingPermission && elapsed < 15f)
            {
                if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
                {
                    _awaitingPermission = false;
                    BeginMicrophoneCapture();
                    yield break;
                }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (_awaitingPermission)
            {
                _awaitingPermission = false;
                MicStateChanged?.Invoke(false, "Chưa cấp quyền Micro! Hãy bật quyền Mic trong Cài đặt ứng dụng.");
            }
        }
#endif

        private void BeginMicrophoneCapture()
        {
            string[] devices = Microphone.devices;
            if (devices == null || devices.Length == 0)
            {
                MicStateChanged?.Invoke(false, "Không tìm thấy Micro trên thiết bị!");
                return;
            }

            _micDevice = devices[0];
            try
            {
                _micClip = Microphone.Start(_micDevice, true, MicClipLengthSec, SampleRate);
                if (_micClip == null)
                {
                    MicStateChanged?.Invoke(false, "Không mở được Micro (" + _micDevice + ").");
                    return;
                }
                _micLastReadPos = 0;
                _vadHangoverTimer = 0f;
                _dcOffset = 0f;
                _micActive = true;
                MicStateChanged?.Invoke(true, "Mic: BẬT (đang sẵn sàng nói)");
            }
            catch (Exception ex)
            {
                Debug.LogError("[GheTenLua Voice] Microphone.Start failed: " + ex);
                _micActive = false;
                MicStateChanged?.Invoke(false, "Lỗi mở Micro: " + ex.Message);
            }
        }

        public void StopMic(string reason = "Mic: TẮT")
        {
            _awaitingPermission = false;
            bool wasActive = _micActive;
            _micActive = false;
            _localSpeaking = false;
            _vadHangoverTimer = 0f;
            try
            {
                if (!string.IsNullOrEmpty(_micDevice) && Microphone.IsRecording(_micDevice))
                    Microphone.End(_micDevice);
            }
            catch { }
            if (_micClip != null)
            {
                Destroy(_micClip);
                _micClip = null;
            }
            if (wasActive || !string.IsNullOrEmpty(reason))
                MicStateChanged?.Invoke(false, reason);
            RefreshSpeakerLabel();
        }

        public void ReceiveRemoteVoice(int speakerId, string speakerName, byte[] encodedAdpcm)
        {
            if (encodedAdpcm == null || encodedAdpcm.Length < 6) return;
            float[] pcm = RocketVoiceCodec.Decode(encodedAdpcm);
            if (pcm == null || pcm.Length == 0) return;

            RemoteSpeaker sp = GetOrCreateSpeaker(speakerId, speakerName);
            sp.Name = string.IsNullOrWhiteSpace(speakerName) ? $"Người chơi {speakerId + 1}" : speakerName;

            float now = Time.unscaledTime;
            bool freshBurst = !sp.Source.isPlaying || (now - sp.LastPacketTime) > 0.28f;
            sp.LastPacketTime = now;
            sp.LastVoiceTime = now;

            if (freshBurst)
            {
                // Reset clip silence & seed write head 120ms ahead of playback head for butter-smooth jitter tolerance!
                ClearWholeClip(sp.Clip);
                sp.Source.Stop();
                sp.Source.timeSamples = 0;
                sp.LastClearPos = 0;
                sp.WritePos = JitterLeadSamples % PlaybackRingSamples;
                WriteRingSamples(sp, pcm);
                sp.Source.Play();
            }
            else
            {
                // Guard against drift if network burst arrived late or early
                int playPos = sp.Source.timeSamples;
                int lead = (sp.WritePos - playPos + PlaybackRingSamples) % PlaybackRingSamples;
                if (lead > PlaybackRingSamples / 2 || lead < 120)
                    sp.WritePos = (playPos + JitterLeadSamples) % PlaybackRingSamples;
                WriteRingSamples(sp, pcm);
            }

            RefreshSpeakerLabel();
        }

        public void ClearAllRemoteSpeakers()
        {
            foreach (var kv in _speakers)
            {
                if (kv.Value.Source != null) kv.Value.Source.Stop();
                if (kv.Value.Clip != null) Destroy(kv.Value.Clip);
                if (kv.Value.Obj != null) Destroy(kv.Value.Obj);
            }
            _speakers.Clear();
            RefreshSpeakerLabel();
        }

        private void Update()
        {
            if (_micActive && _micClip != null)
                PumpMicrophoneFrames();

            PumpRemoteSpeakerCleanup();
        }

        private void PumpMicrophoneFrames()
        {
            int micPos = Microphone.GetPosition(_micDevice);
            if (micPos < 0) return;

            int clipLen = _micClip.samples;
            int available = (micPos - _micLastReadPos + clipLen) % clipLen;

            // Avoid backlog spikes after app resume
            if (available > FrameSamples * 6)
            {
                _micLastReadPos = (micPos - FrameSamples * 2 + clipLen) % clipLen;
                available = FrameSamples * 2;
            }

            bool spokeThisUpdate = false;
            while (available >= FrameSamples)
            {
                ReadCircularMic(_micClip, _micLastReadPos, _readBuf, FrameSamples);
                _micLastReadPos = (_micLastReadPos + FrameSamples) % clipLen;
                available -= FrameSamples;

                // Gentle DC filter + soft boost for mobile/laptop mics
                for (int i = 0; i < FrameSamples; i++)
                {
                    float s = _readBuf[i];
                    _dcOffset = _dcOffset * 0.995f + s * 0.005f;
                    float centered = (s - _dcOffset) * 1.45f;
                    // Soft tanh-like clip so loud voices never crackle
                    _readBuf[i] = Mathf.Clamp(centered, -0.96f, 0.96f);
                }

                float rms = RocketVoiceCodec.ComputeRms(_readBuf, 0, FrameSamples);
                if (rms >= VadThresholdRms)
                {
                    _vadHangoverTimer = VadHangoverSeconds;
                    spokeThisUpdate = true;
                }

                if (_vadHangoverTimer > 0f)
                {
                    byte[] encoded = RocketVoiceCodec.Encode(_readBuf, 0, FrameSamples);
                    EncodedFrameReady?.Invoke(encoded);
                }
            }

            if (_vadHangoverTimer > 0f)
                _vadHangoverTimer = Mathf.Max(0f, _vadHangoverTimer - Time.unscaledDeltaTime);

            bool nowSpeaking = spokeThisUpdate || _vadHangoverTimer > 0f;
            if (nowSpeaking != _localSpeaking)
            {
                _localSpeaking = nowSpeaking;
                RefreshSpeakerLabel();
            }
        }

        private void PumpRemoteSpeakerCleanup()
        {
            if (_speakers.Count == 0) return;
            float now = Time.unscaledTime;
            bool labelDirty = false;

            foreach (var kv in _speakers)
            {
                RemoteSpeaker sp = kv.Value;
                if (sp.Source == null || !sp.Source.isPlaying) continue;

                // Zero out samples right behind the playhead so silence NEVER replays old voice audio!
                int playPos = sp.Source.timeSamples;
                int behind = (playPos - sp.LastClearPos + PlaybackRingSamples) % PlaybackRingSamples;
                if (behind > 256 && behind < PlaybackRingSamples - 256)
                {
                    ZeroRingRange(sp.Clip, sp.LastClearPos, behind);
                    sp.LastClearPos = playPos;
                }

                if (now - sp.LastPacketTime > RemoteIdleStopSeconds)
                {
                    sp.Source.Stop();
                    labelDirty = true;
                }
            }

            if (labelDirty) RefreshSpeakerLabel();
        }

        private void RefreshSpeakerLabel()
        {
            float now = Time.unscaledTime;
            string talking = string.Empty;
            if (_localSpeaking)
            {
                talking = "Bạn đang nói...";
            }
            else
            {
                foreach (var kv in _speakers)
                {
                    if (kv.Value.Source != null && kv.Value.Source.isPlaying && (now - kv.Value.LastVoiceTime) < 0.65f)
                    {
                        talking = $"{kv.Value.Name} đang nói...";
                        break;
                    }
                }
            }

            if (talking != _activeSpeakerLabel)
            {
                _activeSpeakerLabel = talking;
                SpeakingStateChanged?.Invoke(_localSpeaking, _activeSpeakerLabel);
            }
        }

        private RemoteSpeaker GetOrCreateSpeaker(int speakerId, string name)
        {
            if (_speakers.TryGetValue(speakerId, out RemoteSpeaker existing) && existing.Source != null)
                return existing;

            GameObject go = new GameObject("VoiceSpeaker_" + speakerId);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f; // Clear 2D party voice chat!
            src.volume = 1f;
            src.priority = 32;

            AudioClip clip = AudioClip.Create("VoiceClip_" + speakerId, PlaybackRingSamples, 1, SampleRate, false);
            ClearWholeClip(clip);
            src.clip = clip;

            var sp = new RemoteSpeaker
            {
                SpeakerId = speakerId,
                Name = name,
                Obj = go,
                Source = src,
                Clip = clip,
                WritePos = 0,
                LastClearPos = 0
            };
            _speakers[speakerId] = sp;
            return sp;
        }

        private static void ReadCircularMic(AudioClip clip, int startPos, float[] dst, int count)
        {
            int clipLen = clip.samples;
            if (startPos + count <= clipLen)
            {
                clip.GetData(dst, startPos);
            }
            else
            {
                int first = clipLen - startPos;
                float[] tmp1 = new float[first];
                float[] tmp2 = new float[count - first];
                clip.GetData(tmp1, startPos);
                clip.GetData(tmp2, 0);
                Array.Copy(tmp1, 0, dst, 0, first);
                Array.Copy(tmp2, 0, dst, first, count - first);
            }
        }

        private void WriteRingSamples(RemoteSpeaker sp, float[] samples)
        {
            int len = samples.Length;
            int tail = PlaybackRingSamples - sp.WritePos;
            if (len <= tail)
            {
                sp.Clip.SetData(samples, sp.WritePos);
            }
            else
            {
                float[] part1 = new float[tail];
                float[] part2 = new float[len - tail];
                Array.Copy(samples, 0, part1, 0, tail);
                Array.Copy(samples, tail, part2, 0, len - tail);
                sp.Clip.SetData(part1, sp.WritePos);
                sp.Clip.SetData(part2, 0);
            }
            sp.WritePos = (sp.WritePos + len) % PlaybackRingSamples;
        }

        private void ZeroRingRange(AudioClip clip, int start, int count)
        {
            int pos = start;
            int rem = count;
            while (rem > 0)
            {
                int chunk = Math.Min(rem, Math.Min(_zeroBuf.Length, PlaybackRingSamples - pos));
                if (chunk == _zeroBuf.Length)
                    clip.SetData(_zeroBuf, pos);
                else
                    clip.SetData(new float[chunk], pos);
                pos = (pos + chunk) % PlaybackRingSamples;
                rem -= chunk;
            }
        }

        private void ClearWholeClip(AudioClip clip) => ZeroRingRange(clip, 0, PlaybackRingSamples);

        private void OnDestroy()
        {
            StopMic(string.Empty);
            ClearAllRemoteSpeakers();
        }
    }
}
