using System;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Native Android haptic feedback (VibrationEffect on API 26+ with legacy fallback)
    /// and safe zero-overhead no-op on Windows/Editor. Persists user toggle via PlayerPrefs.
    /// </summary>
    public static class RocketHaptics
    {
        private const string PrefHapticsEnabled = "gtl_haptics_enabled_v1";
        private static bool _loaded;
        private static bool _enabled = true;
        public static int TriggerCount { get; private set; }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject _vibrator;
        private static AndroidJavaClass _vibrationEffectClass;
        private static int _sdkInt = -1;
        private static bool _androidInitAttempted;
#endif

        public static bool IsEnabled
        {
            get
            {
                EnsureLoaded();
                return _enabled;
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            if (UnityEngine.Application.isPlaying)
                _enabled = PlayerPrefs.GetInt(PrefHapticsEnabled, 1) != 0;
            else
                _enabled = true;
        }

        public static void SetEnabled(bool enabled)
        {
            EnsureLoaded();
            _enabled = enabled;
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetInt(PrefHapticsEnabled, _enabled ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static void ResetTriggerCountForTests() => TriggerCount = 0;

        public static void LightTap() => VibrateOneShot(14, 70);
        public static void DragTick() => VibrateOneShot(10, 55);
        public static void CardPlay() => VibrateOneShot(22, 115);
        public static void DrawSafe() => VibrateOneShot(18, 90);
        public static void EmotePop() => VibrateOneShot(16, 85);
        public static void FireIgnite() => VibratePattern(new long[] { 0, 35, 30, 55 }, new int[] { 0, 150, 0, 210 });
        public static void ShockBuzz() => VibratePattern(new long[] { 0, 25, 22, 25, 22, 45 }, new int[] { 0, 220, 0, 235, 0, 255 });
        public static void LightningRumble() => VibratePattern(new long[] { 0, 50, 35, 70 }, new int[] { 0, 200, 0, 245 });
        public static void LaunchExplosion() => VibratePattern(new long[] { 0, 65, 28, 120, 32, 80 }, new int[] { 0, 240, 0, 255, 0, 195 });
        public static void ParachuteBounce() => VibratePattern(new long[] { 0, 30, 45, 22 }, new int[] { 0, 145, 0, 95 });

        public static void VibrateOneShot(long durationMs, int amplitude)
        {
            if (!IsEnabled) return;
            TriggerCount++;
            if (!UnityEngine.Application.isPlaying) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                EnsureAndroidVibrator();
                if (_vibrator == null) return;
                if (_sdkInt >= 26 && _vibrationEffectClass != null)
                {
                    int amp = Mathf.Clamp(amplitude, 1, 255);
                    using (AndroidJavaObject effect = _vibrationEffectClass.CallStatic<AndroidJavaObject>("createOneShot", durationMs, amp))
                    {
                        if (effect != null) _vibrator.Call("vibrate", effect);
                    }
                }
                else
                {
                    _vibrator.Call("vibrate", durationMs);
                }
            }
            catch { }
#endif
        }

        public static void VibratePattern(long[] timingsMs, int[] amplitudes)
        {
            if (!IsEnabled || timingsMs == null || timingsMs.Length == 0) return;
            TriggerCount++;
            if (!UnityEngine.Application.isPlaying) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                EnsureAndroidVibrator();
                if (_vibrator == null) return;
                if (_sdkInt >= 26 && _vibrationEffectClass != null && amplitudes != null && amplitudes.Length == timingsMs.Length)
                {
                    using (AndroidJavaObject effect = _vibrationEffectClass.CallStatic<AndroidJavaObject>("createWaveform", timingsMs, amplitudes, -1))
                    {
                        if (effect != null) _vibrator.Call("vibrate", effect);
                    }
                }
                else
                {
                    _vibrator.Call("vibrate", timingsMs, -1);
                }
            }
            catch { }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static void EnsureAndroidVibrator()
        {
            if (_androidInitAttempted) return;
            _androidInitAttempted = true;
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                    _sdkInt = version.GetStatic<int>("SDK_INT");

                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity != null)
                        _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (_sdkInt >= 26)
                    _vibrationEffectClass = new AndroidJavaClass("android.os.VibrationEffect");
            }
            catch
            {
                _vibrator = null;
            }
        }
#endif
    }
}
