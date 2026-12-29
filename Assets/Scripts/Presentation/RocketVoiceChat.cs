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
        private const float VadThresholdRms = 0.014f;
        private const float VadHangoverSeconds = 0.36f;
        private const float RemoteIdleStopSeconds = 0.85f;
        private const string PrefMicGain = "gtl_voice_mic_gain_v1";
        private const string PrefAutoBoost = "gtl_voice_auto_boost_v1";
        private const string PrefNoiseGate = "gtl_voice_noise_gate_v1";
        private const string PrefEchoCancel = "gtl_voice_aec_v1";
        private const int LoopbackSpeakerId = -999;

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
            public float CurrentLevel;
        }

        public event Action<byte[]> EncodedFrameReady;
        public event Action<bool, string> MicStateChanged;
        public event Action<bool, string> SpeakingStateChanged; // (localSpeaking, activeSpeakerLabel)
        public event Action VoiceSettingsChanged;
        /// <summary>
        /// Raised whenever Microphone permission was denied, revoked after being previously enabled,
        /// or blocked by OS privacy settings so the UI can show the 1-tap Re-request / Open Settings modal.
        /// Args: (bool permanentlyDeniedOrSettingsNeeded, string userMessage)
        /// </summary>
        public event Action<bool, string> MicPermissionRequired;

        // Optional hooks so EditMode tests can simulate OS permission grant/revoke/settings return cleanly
        public Func<bool> TestPermissionCheckOverride;
        public Action<Action<bool, bool>> TestPermissionRequestOverride; // callback(granted, dontAskAgain)
        public Action TestOpenSettingsOverride;

        public bool IsMicEnabled => _micActive;
        public bool IsLocalSpeaking => _localSpeaking;
        public string ActiveSpeakerLabel => _activeSpeakerLabel;
        public float MicGain => _micGain;
        public bool AutoBoostEnabled => _autoBoostEnabled;
        public float NoiseGate => _noiseGate;
        public bool EchoCancellationEnabled => _echoCancelEnabled;
        public bool IsHardwareAecActive => _hardwareAecActive;
        public bool IsHardwareNsActive => _hardwareNsActive;
        public bool MicTestLoopbackEnabled => _micTestLoopbackEnabled;
        public float LocalMicLevel => _localMicLevel;
        public bool HasMicPermission => CheckOsMicPermission();

        private AudioClip _micClip;
        private string _micDevice;
        private int _micLastReadPos;
        private bool _micActive;
        private bool _awaitingPermission;
        private bool _pendingResumeMicAfterSettings;
        private float _permissionRequestStartTime;
        private int _deniedPermissionAttempts;
        private float _vadHangoverTimer;
        private bool _localSpeaking;
        private float _dcOffset;
        private float _agcEnvelopeGain = 1.0f;
        private float _micGain = RocketVoiceCodec.DefaultMicGain;
        private bool _autoBoostEnabled = true;
        private float _noiseGate = RocketVoiceCodec.DefaultNoiseGate;
        private bool _echoCancelEnabled = true;
        private bool _hardwareAecActive;
        private bool _hardwareNsActive;
        private bool _micTestLoopbackEnabled;
        private float _localMicLevel;
        private bool _prefsLoaded;
        private string _activeSpeakerLabel = string.Empty;
        private readonly float[] _readBuf = new float[FrameSamples];
        private readonly float[] _zeroBuf = new float[2048];
        private readonly float[] _speakerDrainBuf = new float[2048];
        private readonly RocketSpeechFilterState _speechFilter = new RocketSpeechFilterState();
        private readonly RocketEchoCancellerState _echoCanceller = new RocketEchoCancellerState();
        private RocketSpeakerAudioTap _speakerTap;
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _androidAecRecorder;
        private bool _usingAndroidNativeAec;
        private int _androidCaptureRate = 16000;
        private readonly float[] _nativeRawFloatBuf = new float[4096];
        private readonly float[] _native12kAccum = new float[FrameSamples * 8];
        private int _native12kCount;
#endif
        private readonly Dictionary<int, RemoteSpeaker> _speakers = new Dictionary<int, RemoteSpeaker>();
        private readonly Dictionary<int, float> _playerVolumes = new Dictionary<int, float>();
        private readonly HashSet<int> _mutedPlayers = new HashSet<int>();

        private void Awake()
        {
            LoadAudioPreferences();
        }

        public void LoadAudioPreferences()
        {
            if (_prefsLoaded) return;
            _prefsLoaded = true;
            if (UnityEngine.Application.isPlaying)
            {
                _micGain = RocketVoiceCodec.ClampMicGain(PlayerPrefs.GetFloat(PrefMicGain, RocketVoiceCodec.DefaultMicGain));
                _autoBoostEnabled = PlayerPrefs.GetInt(PrefAutoBoost, 1) != 0;
                _noiseGate = RocketVoiceCodec.ClampNoiseGate(PlayerPrefs.GetFloat(PrefNoiseGate, RocketVoiceCodec.DefaultNoiseGate));
                _echoCancelEnabled = PlayerPrefs.GetInt(PrefEchoCancel, 1) != 0;
            }
            else
            {
                _micGain = RocketVoiceCodec.DefaultMicGain;
                _autoBoostEnabled = true;
                _noiseGate = RocketVoiceCodec.DefaultNoiseGate;
                _echoCancelEnabled = true;
            }
        }

        public void SetMicGain(float gain)
        {
            LoadAudioPreferences();
            float clamped = RocketVoiceCodec.ClampMicGain(gain);
            if (Mathf.Approximately(_micGain, clamped)) return;
            _micGain = clamped;
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetFloat(PrefMicGain, _micGain);
                PlayerPrefs.Save();
            }
            VoiceSettingsChanged?.Invoke();
        }

        public void SetAutoBoost(bool enabled)
        {
            LoadAudioPreferences();
            if (_autoBoostEnabled == enabled) return;
            _autoBoostEnabled = enabled;
            if (!enabled) _agcEnvelopeGain = 1.0f;
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetInt(PrefAutoBoost, _autoBoostEnabled ? 1 : 0);
                PlayerPrefs.Save();
            }
            VoiceSettingsChanged?.Invoke();
        }

        public void SetNoiseGate(float gate)
        {
            LoadAudioPreferences();
            float clamped = RocketVoiceCodec.ClampNoiseGate(gate);
            if (Mathf.Approximately(_noiseGate, clamped)) return;
            _noiseGate = clamped;
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetFloat(PrefNoiseGate, _noiseGate);
                PlayerPrefs.Save();
            }
            VoiceSettingsChanged?.Invoke();
        }

        public void SetEchoCancellation(bool enabled)
        {
            LoadAudioPreferences();
            if (_echoCancelEnabled == enabled) return;
            _echoCancelEnabled = enabled;
            _speechFilter.Reset();
            _echoCanceller.Reset();
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetInt(PrefEchoCancel, _echoCancelEnabled ? 1 : 0);
                PlayerPrefs.Save();
            }
            SyncSpeakerTapCaptureState();
            if (_micActive && UnityEngine.Application.isPlaying)
            {
                // Re-open capture pipeline so Android Hardware AEC & VOICE_COMMUNICATION switch cleanly!
                bool keepLoopback = _micTestLoopbackEnabled;
                StopMic(string.Empty);
                _micTestLoopbackEnabled = keepLoopback;
                StartMic();
            }
            VoiceSettingsChanged?.Invoke();
        }

        public void SetMicTestLoopback(bool enabled)
        {
            if (_micTestLoopbackEnabled == enabled) return;
            _micTestLoopbackEnabled = enabled;
            SyncSpeakerTapCaptureState();
            if (enabled)
            {
                if (!_micActive && !_awaitingPermission && UnityEngine.Application.isPlaying)
                    StartMic();
            }
            else
            {
                StopLoopbackSpeaker();
            }
            VoiceSettingsChanged?.Invoke();
        }

        private void EnsureSpeakerTap()
        {
            if (!UnityEngine.Application.isPlaying) return;
            if (_speakerTap != null) return;
            AudioListener listener = Camera.main != null ? Camera.main.GetComponent<AudioListener>() : null;
            if (listener == null) listener = FindFirstObjectByType<AudioListener>();
            if (listener != null)
                _speakerTap = listener.GetComponent<RocketSpeakerAudioTap>() ?? listener.gameObject.AddComponent<RocketSpeakerAudioTap>();
        }

        private void SyncSpeakerTapCaptureState()
        {
            if (_speakerTap != null)
                _speakerTap.IsCapturing = _micActive && _echoCancelEnabled && !_micTestLoopbackEnabled;
        }

        private void StopLoopbackSpeaker()
        {
            if (_speakers.TryGetValue(LoopbackSpeakerId, out RemoteSpeaker sp))
            {
                if (sp.Source != null) sp.Source.Stop();
            }
        }

        public float GetPlayerVolume(int speakerId)
        {
            return _playerVolumes.TryGetValue(speakerId, out float v)
                ? RocketVoiceCodec.ClampPlayerVolume(v)
                : RocketVoiceCodec.DefaultPlayerVolume;
        }

        public bool IsPlayerMuted(int speakerId) => _mutedPlayers.Contains(speakerId);

        public float GetEffectivePlayerVolume(int speakerId)
            => _mutedPlayers.Contains(speakerId) ? 0f : GetPlayerVolume(speakerId);

        public void SetPlayerVolume(int speakerId, float volume)
        {
            float clamped = RocketVoiceCodec.ClampPlayerVolume(volume);
            _playerVolumes[speakerId] = clamped;
            if (clamped > 0.001f && _mutedPlayers.Contains(speakerId))
                _mutedPlayers.Remove(speakerId);
            ApplySpeakerAudioSourceVolume(speakerId);
            VoiceSettingsChanged?.Invoke();
        }

        public void SetPlayerMuted(int speakerId, bool muted)
        {
            if (muted) _mutedPlayers.Add(speakerId);
            else _mutedPlayers.Remove(speakerId);
            ApplySpeakerAudioSourceVolume(speakerId);
            VoiceSettingsChanged?.Invoke();
        }

        public bool IsPlayerSpeaking(int speakerId)
        {
            if (_speakers.TryGetValue(speakerId, out RemoteSpeaker sp) && sp.Source != null)
                return sp.Source.isPlaying && (Time.unscaledTime - sp.LastVoiceTime) < 0.65f;
            return false;
        }

        public float GetPlayerVoiceLevel(int speakerId)
        {
            if (_speakers.TryGetValue(speakerId, out RemoteSpeaker sp))
                return IsPlayerSpeaking(speakerId) ? sp.CurrentLevel : 0f;
            return 0f;
        }

        public void ResetAllAudioSettings()
        {
            _micGain = RocketVoiceCodec.DefaultMicGain;
            _autoBoostEnabled = true;
            _noiseGate = RocketVoiceCodec.DefaultNoiseGate;
            _echoCancelEnabled = true;
            _speechFilter.Reset();
            _echoCanceller.Reset();
            _micTestLoopbackEnabled = false;
            StopLoopbackSpeaker();
            SyncSpeakerTapCaptureState();
            _agcEnvelopeGain = 1.0f;
            _playerVolumes.Clear();
            _mutedPlayers.Clear();
            foreach (var kv in _speakers)
                ApplySpeakerAudioSourceVolume(kv.Key);
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetFloat(PrefMicGain, _micGain);
                PlayerPrefs.SetInt(PrefAutoBoost, 1);
                PlayerPrefs.SetFloat(PrefNoiseGate, _noiseGate);
                PlayerPrefs.SetInt(PrefEchoCancel, 1);
                PlayerPrefs.Save();
            }
            VoiceSettingsChanged?.Invoke();
        }

        private void ApplySpeakerAudioSourceVolume(int speakerId)
        {
            if (_speakers.TryGetValue(speakerId, out RemoteSpeaker sp) && sp.Source != null)
            {
                float eff = GetEffectivePlayerVolume(speakerId);
                sp.Source.volume = Mathf.Clamp01(eff);
            }
        }

        public void ToggleMic()
        {
            if (_micActive)
            {
                // If OS revoked mic permission while mic appeared active, re-request immediately instead of silently stopping!
                if (!CheckOsMicPermission())
                {
                    StopMic(string.Empty);
                    StartMic();
                    return;
                }
                StopMic("Mic: TẮT");
            }
            else if (_awaitingPermission)
            {
                StopMic("Mic: TẮT");
            }
            else
            {
                StartMic();
            }
        }

        public void StartMic()
        {
            // Always verify live OS permission every time Mic is turned on — even if it was granted before and later revoked!
            if (_micActive)
            {
                if (CheckOsMicPermission()) return;
                StopMic(string.Empty);
            }
            if (_awaitingPermission) return;

            if (!CheckOsMicPermission())
            {
                RequestOsMicPermission();
                return;
            }

            _deniedPermissionAttempts = 0;
            _pendingResumeMicAfterSettings = false;
            BeginMicrophoneCapture();
        }

        public void RequestMicPermissionAgain()
        {
            _awaitingPermission = false;
            if (CheckOsMicPermission())
            {
                _deniedPermissionAttempts = 0;
                _pendingResumeMicAfterSettings = false;
                BeginMicrophoneCapture();
                return;
            }
            RequestOsMicPermission();
        }

        public void OpenMicPermissionSettings()
        {
            _pendingResumeMicAfterSettings = true;
            _awaitingPermission = false;
            if (TestOpenSettingsOverride != null)
            {
                TestOpenSettingsOverride.Invoke();
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                using (var uri = uriClass.CallStatic<AndroidJavaObject>("fromParts", "package", UnityEngine.Application.identifier, null))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri))
                {
                    intent.Call<AndroidJavaObject>("addFlags", 0x10000000); // FLAG_ACTIVITY_NEW_TASK
                    activity.Call("startActivity", intent);
                    MicStateChanged?.Invoke(false, "Đã mở Cài đặt ứng dụng — hãy bật quyền Micro rồi quay lại game!");
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GheTenLua Voice] Failed to open Android app settings: " + ex.Message);
            }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                UnityEngine.Application.OpenURL("ms-settings:privacy-microphone");
                MicStateChanged?.Invoke(false, "Đã mở Cài đặt quyền Micro Windows — hãy bật quyền rồi quay lại game!");
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GheTenLua Voice] Failed to open Windows mic privacy settings: " + ex.Message);
            }
#endif
            MicStateChanged?.Invoke(false, "Hãy mở Cài đặt thiết bị để cấp quyền Micro cho Bài Nhân Phẩm rồi thử bật lại!");
        }

        public void NotifyApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) return;

            // User returned from OS App Settings after granting Microphone permission -> auto-enable Mic seamlessly!
            if (_pendingResumeMicAfterSettings)
            {
                if (CheckOsMicPermission())
                {
                    _pendingResumeMicAfterSettings = false;
                    _deniedPermissionAttempts = 0;
                    BeginMicrophoneCapture();
                    return;
                }
            }

            // If user had Mic ON, went to Android/OS settings and revoked permission, detect immediately on return!
            if (_micActive && !CheckOsMicPermission())
            {
                StopMic("Quyền Micro vừa bị tắt trong Cài đặt!");
                MicPermissionRequired?.Invoke(true,
                    "Quyền Micro vừa bị tắt trên thiết bị. Hãy cấp lại quyền Micro để tiếp tục nói chuyện!");
            }
        }

        private void OnApplicationFocus(bool hasFocus) => NotifyApplicationFocus(hasFocus);

        private void OnApplicationPause(bool pauseStatus)
        {
            if (!pauseStatus) NotifyApplicationFocus(true);
        }

        private bool CheckOsMicPermission()
        {
            if (TestPermissionCheckOverride != null)
                return TestPermissionCheckOverride.Invoke();

#if UNITY_ANDROID && !UNITY_EDITOR
            return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#else
            return true;
#endif
        }

        private void RequestOsMicPermission()
        {
            _awaitingPermission = true;
            _permissionRequestStartTime = Time.unscaledTime;
            MicStateChanged?.Invoke(false, "Đang yêu cầu quyền Micro...");

            if (TestPermissionRequestOverride != null)
            {
                TestPermissionRequestOverride.Invoke(OnPermissionRequestResult);
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => OnPermissionRequestResult(granted: true, dontAskAgain: false);
                callbacks.PermissionDenied += _ =>
                {
                    // On Android 11+, if user previously revoked/denied twice, OS suppresses dialog and returns Denied instantly (<0.35s)
                    bool suppressedByOs = (Time.unscaledTime - _permissionRequestStartTime) < 0.35f || _deniedPermissionAttempts >= 1;
                    OnPermissionRequestResult(granted: false, dontAskAgain: suppressedByOs);
                };
                callbacks.PermissionDeniedAndDontAskAgain += _ => OnPermissionRequestResult(granted: false, dontAskAgain: true);
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, callbacks);
                StartCoroutine(WaitForAndroidMicPermissionFallbackRoutine());
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GheTenLua Voice] PermissionCallbacks request failed, falling back: " + ex.Message);
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                StartCoroutine(WaitForAndroidMicPermissionFallbackRoutine());
                return;
            }
#else
            // Desktop / non-Android: permission cannot be requested via Android API, open guidance modal
            OnPermissionRequestResult(granted: false, dontAskAgain: true);
#endif
        }

        private void OnPermissionRequestResult(bool granted, bool dontAskAgain)
        {
            if (!_awaitingPermission && !granted) return;
            _awaitingPermission = false;

            if (granted && CheckOsMicPermission())
            {
                _deniedPermissionAttempts = 0;
                _pendingResumeMicAfterSettings = false;
                BeginMicrophoneCapture();
                return;
            }

            _deniedPermissionAttempts++;
            bool needsSettings = dontAskAgain || _deniedPermissionAttempts >= 2;
            string msg = needsSettings
                ? "Quyền Micro đang bị tắt (hoặc đã bị thu hồi trước đó). Hãy bấm [MỞ CÀI ĐẶT MICRO] để bật lại rồi quay về game!"
                : "Bạn chưa cấp quyền Micro! Bấm [XIN LẠI QUYỀN MIC] để nói chuyện cùng bạn bè.";
            MicStateChanged?.Invoke(false, needsSettings ? "Cần bật lại quyền Micro trong Cài đặt!" : "Chưa cấp quyền Micro!");
            MicPermissionRequired?.Invoke(needsSettings, msg);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private IEnumerator WaitForAndroidMicPermissionFallbackRoutine()
        {
            float elapsed = 0f;
            while (_awaitingPermission && elapsed < 15f)
            {
                if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
                {
                    OnPermissionRequestResult(granted: true, dontAskAgain: false);
                    yield break;
                }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (_awaitingPermission)
                OnPermissionRequestResult(granted: false, dontAskAgain: true);
        }
#endif

        private void BeginMicrophoneCapture()
        {
            if (!CheckOsMicPermission())
            {
                RequestOsMicPermission();
                return;
            }

            LoadAudioPreferences();
            _vadHangoverTimer = 0f;
            _dcOffset = 0f;
            _agcEnvelopeGain = 1.0f;
            _localMicLevel = 0f;
            _hardwareAecActive = false;
            _hardwareNsActive = false;
            _speechFilter.Reset();
            _echoCanceller.Reset();
            EnsureSpeakerTap();

#if UNITY_ANDROID && !UNITY_EDITOR
            // On Android with Echo Cancellation ON: prefer native VOICE_COMMUNICATION + Hardware AEC + Hardware NS!
            if (_echoCancelEnabled && TryStartAndroidNativeAecRecorder())
            {
                _micActive = true;
                SyncSpeakerTapCaptureState();
                string aecTag = _hardwareAecActive ? "Chống vang Phần cứng + Lọc giọng" : "Chống vang + Lọc giọng";
                MicStateChanged?.Invoke(true, $"Mic: BẬT ({aecTag} · {Mathf.RoundToInt(_micGain * 100f)}%)");
                return;
            }
#endif

            string[] devices = Microphone.devices;
            if (devices == null || devices.Length == 0)
            {
                MicStateChanged?.Invoke(false, "Không tìm thấy Micro hoặc quyền Micro đang bị tắt!");
                MicPermissionRequired?.Invoke(true,
                    "Không tìm thấy Micro hoặc quyền truy cập Micro đang bị tắt trong Cài đặt hệ thống. Hãy kiểm tra quyền Micro rồi thử lại!");
                return;
            }

            _micDevice = devices[0];
            try
            {
                _micClip = Microphone.Start(_micDevice, true, MicClipLengthSec, SampleRate);
                if (_micClip == null)
                {
                    MicStateChanged?.Invoke(false, "Không mở được Micro (" + _micDevice + ") — kiểm tra quyền Micro!");
                    MicPermissionRequired?.Invoke(true,
                        $"Không mở được Micro ({_micDevice}) — rất có thể quyền Micro đã bị tắt trong Cài đặt thiết bị!");
                    return;
                }
                _micLastReadPos = 0;
                _micActive = true;
                SyncSpeakerTapCaptureState();
                string modeLabel = _echoCancelEnabled ? "Chống vang + Lọc giọng" : "Thu thô";
                MicStateChanged?.Invoke(true, $"Mic: BẬT ({modeLabel} · {Mathf.RoundToInt(_micGain * 100f)}%)");
            }
            catch (Exception ex)
            {
                Debug.LogError("[GheTenLua Voice] Microphone.Start failed: " + ex);
                _micActive = false;
                MicStateChanged?.Invoke(false, "Lỗi mở Micro: " + ex.Message);
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private bool TryStartAndroidNativeAecRecorder()
        {
            StopAndroidNativeAecRecorder();
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var context = activity?.Call<AndroidJavaObject>("getApplicationContext"))
                {
                    if (context == null) return false;
                    _androidAecRecorder = new AndroidJavaObject("com.ghetenlua.voice.RocketAndroidAecRecorder");
                    bool ok = _androidAecRecorder.Call<bool>("start", context);
                    if (!ok)
                    {
                        StopAndroidNativeAecRecorder();
                        return false;
                    }
                    _usingAndroidNativeAec = true;
                    _androidCaptureRate = Math.Max(8000, _androidAecRecorder.Call<int>("getActualSampleRate"));
                    _hardwareAecActive = _androidAecRecorder.Call<bool>("isHardwareAecEnabled");
                    _hardwareNsActive = _androidAecRecorder.Call<bool>("isHardwareNsEnabled");
                    _native12kCount = 0;
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GheTenLua Voice] Native Android AEC unavailable, falling back to Unity Microphone + Software AEC: " + ex.Message);
                StopAndroidNativeAecRecorder();
                return false;
            }
        }

        private void StopAndroidNativeAecRecorder()
        {
            _usingAndroidNativeAec = false;
            _hardwareAecActive = false;
            _hardwareNsActive = false;
            _native12kCount = 0;
            if (_androidAecRecorder != null)
            {
                try { _androidAecRecorder.Call("stop"); } catch { }
                try { _androidAecRecorder.Dispose(); } catch { }
                _androidAecRecorder = null;
            }
        }
#endif

        public void StopMic(string reason = "Mic: TẮT")
        {
            _awaitingPermission = false;
            bool wasActive = _micActive;
            _micActive = false;
            _micTestLoopbackEnabled = false;
            StopLoopbackSpeaker();
            SyncSpeakerTapCaptureState();
            _localSpeaking = false;
            _vadHangoverTimer = 0f;
            _localMicLevel = 0f;
            _hardwareAecActive = false;
            _hardwareNsActive = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            StopAndroidNativeAecRecorder();
#endif
            try
            {
                if (!string.IsNullOrEmpty(_micDevice) && Microphone.IsRecording(_micDevice))
                    Microphone.End(_micDevice);
            }
            catch { }
            if (_micClip != null)
            {
                SafeDestroy(_micClip);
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

            // Apply per-player volume (0..1 via AudioSource.volume, >1.0..2.0 via soft-limited PCM boost!)
            float effVol = GetEffectivePlayerVolume(speakerId);
            sp.Source.volume = Mathf.Clamp01(effVol);
            if (effVol > 1.001f)
                RocketVoiceCodec.ApplyPlaybackGain(pcm, effVol);

            float pktRms = RocketVoiceCodec.ComputeRms(pcm, 0, pcm.Length);
            sp.CurrentLevel = Mathf.Clamp01(pktRms * 4.2f);

            // Feed teammate speech directly into the far-end echo canceller reference (skip own loopback test!)
            if (speakerId != LoopbackSpeakerId && _echoCancelEnabled && effVol > 0.01f)
            {
                float volScale = Mathf.Clamp01(effVol);
                if (volScale < 0.99f)
                {
                    float[] scaledRef = new float[pcm.Length];
                    for (int i = 0; i < pcm.Length; i++) scaledRef[i] = pcm[i] * volScale;
                    _echoCanceller.PushSpeakerReference(scaledRef, 0, scaledRef.Length);
                }
                else
                {
                    _echoCanceller.PushSpeakerReference(pcm, 0, pcm.Length);
                }
            }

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
                if (kv.Value.Clip != null) SafeDestroy(kv.Value.Clip);
                if (kv.Value.Obj != null) SafeDestroy(kv.Value.Obj);
            }
            _speakers.Clear();
            _playerVolumes.Clear();
            _mutedPlayers.Clear();
            RefreshSpeakerLabel();
        }

        private void Update()
        {
            if (_micActive)
            {
                PumpSpeakerReferenceFromTap();
#if UNITY_ANDROID && !UNITY_EDITOR
                if (_usingAndroidNativeAec && _androidAecRecorder != null)
                    PumpAndroidNativeAecFrames();
                else if (_micClip != null)
                    PumpMicrophoneFrames();
#else
                if (_micClip != null)
                    PumpMicrophoneFrames();
#endif
            }

            PumpRemoteSpeakerCleanup();
        }

        private void PumpSpeakerReferenceFromTap()
        {
            if (!_echoCancelEnabled || _micTestLoopbackEnabled) return;
            EnsureSpeakerTap();
            if (_speakerTap != null)
            {
                int drained = _speakerTap.DrainMono12k(_speakerDrainBuf, _speakerDrainBuf.Length);
                if (drained > 0)
                    _echoCanceller.PushSpeakerReference(_speakerDrainBuf, 0, drained);
                else
                    _echoCanceller.DecaySpeakerEnvelope(0.84f);
            }
            else
            {
                _echoCanceller.DecaySpeakerEnvelope(0.84f);
            }
        }

        private bool ProcessCapturedMicFrame(float[] frameSamples)
        {
            bool echoSuppressed = false;
            bool speechValid = true;

            if (_echoCancelEnabled)
            {
                // 1. Human-Voice-Only Band-Pass Filter (280 Hz - 3,400 Hz) + Speech classifier
                speechValid = RocketVoiceCodec.ApplyHumanVoiceIsolation(
                    frameSamples, 0, FrameSamples, _speechFilter, out _, out _);

                // 2. Software NLMS + Double-Talk-Aware Residual Echo Suppressor (skips during self-loopback test)
                if (!_micTestLoopbackEnabled)
                {
                    _echoCanceller.ProcessMicFrame(frameSamples, 0, FrameSamples, _hardwareAecActive);
                    echoSuppressed = _echoCanceller.LastFrameWasEchoSuppressed;
                }
            }

            // 3. Broadcast-grade Mic Amplifier: DC removal + Noise Gate + 50%..450% gain + smooth AGC + soft tanh limiter
            float rms = RocketVoiceCodec.ApplyMicAmplifier(
                frameSamples, 0, FrameSamples, _micGain, _autoBoostEnabled, ref _dcOffset, ref _agcEnvelopeGain, _noiseGate);
            _localMicLevel = Mathf.Lerp(_localMicLevel, Mathf.Clamp01(rms * 3.8f), 0.55f);

            float effectiveVad = _echoCancelEnabled ? (VadThresholdRms + 0.004f) : VadThresholdRms;
            bool spoke = !echoSuppressed && speechValid && rms >= effectiveVad;
            if (spoke)
                _vadHangoverTimer = VadHangoverSeconds;

            if (_vadHangoverTimer > 0f && !echoSuppressed)
            {
                byte[] encoded = RocketVoiceCodec.Encode(frameSamples, 0, FrameSamples);
                EncodedFrameReady?.Invoke(encoded);
                if (_micTestLoopbackEnabled)
                    ReceiveRemoteVoice(LoopbackSpeakerId, "Nghe thử Mic", encoded);
            }

            return spoke;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void PumpAndroidNativeAecFrames()
        {
            if (!CheckOsMicPermission())
            {
                StopMic("Quyền Micro đã bị tắt!");
                MicPermissionRequired?.Invoke(true,
                    "Quyền Micro vừa bị tắt trên thiết bị. Hãy cấp lại quyền Micro để tiếp tục nói chuyện!");
                return;
            }

            bool spokeThisUpdate = false;
            byte[] pcmBytes = _androidAecRecorder.Call<byte[]>("pollPcmBytes", _nativeRawFloatBuf.Length * 2);
            if (pcmBytes != null && pcmBytes.Length >= 2)
            {
                int rawCount = Math.Min(pcmBytes.Length / 2, _nativeRawFloatBuf.Length);
                for (int i = 0; i < rawCount; i++)
                {
                    short s = (short)(pcmBytes[i * 2] | (pcmBytes[i * 2 + 1] << 8));
                    _nativeRawFloatBuf[i] = s / 32768f;
                }

                int space = _native12kAccum.Length - _native12kCount;
                int resampled = RocketVoiceCodec.ResampleMono(
                    _nativeRawFloatBuf, rawCount, _androidCaptureRate, _native12kAccum, _native12kCount, space);
                _native12kCount += resampled;

                int consumed = 0;
                while (_native12kCount - consumed >= FrameSamples)
                {
                    Array.Copy(_native12kAccum, consumed, _readBuf, 0, FrameSamples);
                    consumed += FrameSamples;
                    if (ProcessCapturedMicFrame(_readBuf)) spokeThisUpdate = true;
                }

                if (consumed > 0)
                {
                    int rem = _native12kCount - consumed;
                    if (rem > 0) Array.Copy(_native12kAccum, consumed, _native12kAccum, 0, rem);
                    _native12kCount = rem;
                }
            }

            FinishMicVadUpdate(spokeThisUpdate);
        }
#endif

        private void PumpMicrophoneFrames()
        {
            if (!CheckOsMicPermission())
            {
                StopMic("Quyền Micro đã bị tắt!");
                MicPermissionRequired?.Invoke(true,
                    "Quyền Micro vừa bị tắt trên thiết bị. Hãy cấp lại quyền Micro để tiếp tục nói chuyện!");
                return;
            }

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

                if (ProcessCapturedMicFrame(_readBuf)) spokeThisUpdate = true;
            }

            FinishMicVadUpdate(spokeThisUpdate);
        }

        private void FinishMicVadUpdate(bool spokeThisUpdate)
        {
            if (_vadHangoverTimer > 0f)
                _vadHangoverTimer = Mathf.Max(0f, _vadHangoverTimer - Time.unscaledDeltaTime);
            else
                _localMicLevel = Mathf.MoveTowards(_localMicLevel, 0f, Time.unscaledDeltaTime * 3.5f);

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
                    if (kv.Key == LoopbackSpeakerId) continue;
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
            src.volume = Mathf.Clamp01(GetEffectivePlayerVolume(speakerId));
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

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private void OnDestroy()
        {
            StopMic(string.Empty);
            ClearAllRemoteSpeakers();
        }
    }
}
