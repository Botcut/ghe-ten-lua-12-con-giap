using System.Collections.Generic;
using TikTokBattleChaos.Core;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Plays real online-sourced SFX stored in Assets/Resources/RocketAudio/ (Mixkit & Freesound recordings).
    /// Covers all 22 v2.0 cards, 4-shot cinematic, Parachute rescue, and table trapdoor refill.
    /// </summary>
    public sealed class RocketAudioManager : MonoBehaviour
    {
        private const string PrefBgmVolume = "gtl_audio_bgm_vol_v1";
        private const string PrefSfxVolume = "gtl_audio_sfx_vol_v1";
        public const float DefaultBgmVolume = 0.34f;
        public const float DefaultSfxVolume = 0.90f;

        private readonly Dictionary<string, AudioClip> _cache = new Dictionary<string, AudioClip>();
        private AudioSource _sfxSource;
        private AudioSource _foleySource;
        private AudioSource _cinematicSource;
        private AudioSource _ambientSource;
        private AudioSource _bgmChillSource;
        private AudioSource _bgmTenseSource;
        private AudioClip _bgmChillClip;
        private AudioClip _bgmTenseClip;
        private bool _prefsLoaded;
        private float _bgmVolume = DefaultBgmVolume;
        private float _sfxVolume = DefaultSfxVolume;
        private bool _bgmDesiredPlaying;
        private float _bgmTargetTension;
        private float _bgmCurrentTension;
        private float _bgmFadeFactor;
        private bool _voiceMicDuckingActive;
        private bool _voiceLocalSpeakingDuck;
        private float _currentDuckFactor = 1.0f;

        public bool IsMuted { get; private set; }
        public float BgmVolume { get { LoadVolumePrefs(); return _bgmVolume; } }
        public float SfxVolume { get { LoadVolumePrefs(); return _sfxVolume; } }
        public float CurrentBgmTension => _bgmCurrentTension;
        public float CurrentVoiceDuckFactor => _currentDuckFactor;
        public bool IsBgmPlaying => _bgmDesiredPlaying && !IsMuted && _bgmVolume > 0.001f;
        public System.Action<string, float> OnClipTriggered;

        private void Awake()
        {
            LoadVolumePrefs();
            EnsureSources();
        }

        private void LoadVolumePrefs()
        {
            if (_prefsLoaded) return;
            _prefsLoaded = true;
            if (UnityEngine.Application.isPlaying)
            {
                _bgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgmVolume, DefaultBgmVolume));
                _sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfxVolume, DefaultSfxVolume));
            }
            else
            {
                _bgmVolume = DefaultBgmVolume;
                _sfxVolume = DefaultSfxVolume;
            }
        }

        public void SetBgmVolume(float volume)
        {
            LoadVolumePrefs();
            _bgmVolume = Mathf.Clamp01(volume);
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetFloat(PrefBgmVolume, _bgmVolume);
                PlayerPrefs.Save();
            }
            ApplyBgmSourceVolumes();
        }

        public void SetSfxVolume(float volume)
        {
            LoadVolumePrefs();
            _sfxVolume = Mathf.Clamp01(volume);
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetFloat(PrefSfxVolume, _sfxVolume);
                PlayerPrefs.Save();
            }
            ApplySfxSourceVolumes();
        }

        private void ApplySfxSourceVolumes()
        {
            float sfxDuck = _voiceMicDuckingActive ? (_voiceLocalSpeakingDuck ? 0.65f : 0.84f) : 1.0f;
            if (_sfxSource != null) _sfxSource.volume = 0.88f * _sfxVolume * sfxDuck;
            if (_foleySource != null) _foleySource.volume = 0.90f * _sfxVolume * sfxDuck;
            if (_cinematicSource != null) _cinematicSource.volume = 0.92f * _sfxVolume * sfxDuck;
            if (_ambientSource != null) _ambientSource.volume = 0.78f * _sfxVolume * sfxDuck;
        }

        private void ApplyBgmSourceVolumes()
        {
            float master = IsMuted ? 0f : _bgmVolume * _bgmFadeFactor * _currentDuckFactor;
            if (_bgmChillSource != null)
                _bgmChillSource.volume = master * (1f - _bgmCurrentTension) * 0.65f;
            if (_bgmTenseSource != null)
                _bgmTenseSource.volume = master * _bgmCurrentTension * 0.72f;
        }

        /// <summary>
        /// Gently ducks game BGM & SFX while the player's microphone is open so phone speaker audio
        /// never bleeds back into voice chat!
        /// </summary>
        public void SetVoiceMicDucking(bool micActive, bool localSpeaking)
        {
            _voiceMicDuckingActive = micActive;
            _voiceLocalSpeakingDuck = micActive && localSpeaking;
            if (!UnityEngine.Application.isPlaying)
            {
                _currentDuckFactor = _voiceMicDuckingActive ? (_voiceLocalSpeakingDuck ? 0.28f : 0.45f) : 1.0f;
                ApplySfxSourceVolumes();
                ApplyBgmSourceVolumes();
            }
        }

        /// <summary>
        /// Controls dynamic 2-layer party BGM (0.0 = Chill Groove, 1.0 = High-Tension Finale).
        /// Cross-fades smoothly in Update() without audio clicks.
        /// </summary>
        public void SetBgmMode(bool playing, float tension01)
        {
            LoadVolumePrefs();
            _bgmDesiredPlaying = playing;
            _bgmTargetTension = Mathf.Clamp01(tension01);
            if (!UnityEngine.Application.isPlaying)
            {
                _bgmCurrentTension = _bgmTargetTension;
                _bgmFadeFactor = playing ? 1f : 0f;
                return;
            }

            EnsureSources();
            if (playing && !IsMuted && _bgmVolume > 0.001f)
            {
                EnsureBgmClips();
                if (_bgmChillSource != null && !_bgmChillSource.isPlaying) _bgmChillSource.Play();
                if (_bgmTenseSource != null && !_bgmTenseSource.isPlaying) _bgmTenseSource.Play();
            }
            ApplyBgmSourceVolumes();
        }

        private void Update()
        {
            if (!UnityEngine.Application.isPlaying) return;
            float dt = Time.unscaledDeltaTime;
            float targetFade = (_bgmDesiredPlaying && !IsMuted && _bgmVolume > 0.001f) ? 1f : 0f;
            float targetDuck = _voiceMicDuckingActive ? (_voiceLocalSpeakingDuck ? 0.28f : 0.45f) : 1.0f;
            _currentDuckFactor = Mathf.MoveTowards(_currentDuckFactor, targetDuck, dt * 2.2f);
            _bgmFadeFactor = Mathf.MoveTowards(_bgmFadeFactor, targetFade, dt * 1.4f);
            _bgmCurrentTension = Mathf.MoveTowards(_bgmCurrentTension, _bgmTargetTension, dt * 0.85f);
            ApplySfxSourceVolumes();
            ApplyBgmSourceVolumes();

            if (_bgmFadeFactor <= 0.001f)
            {
                if (_bgmChillSource != null && _bgmChillSource.isPlaying) _bgmChillSource.Pause();
                if (_bgmTenseSource != null && _bgmTenseSource.isPlaying) _bgmTenseSource.Pause();
            }
            else if (_bgmDesiredPlaying && !IsMuted && _bgmVolume > 0.001f)
            {
                EnsureBgmClips();
                if (_bgmChillSource != null && !_bgmChillSource.isPlaying) _bgmChillSource.Play();
                if (_bgmTenseSource != null && !_bgmTenseSource.isPlaying) _bgmTenseSource.Play();
            }
        }

        public void EnsureSources()
        {
            LoadVolumePrefs();
            if (_sfxSource == null)
            {
                _sfxSource = gameObject.AddComponent<AudioSource>();
                _sfxSource.playOnAwake = false;
                _sfxSource.loop = false;
                _sfxSource.spatialBlend = 0f;
            }
            if (_foleySource == null)
            {
                _foleySource = gameObject.AddComponent<AudioSource>();
                _foleySource.playOnAwake = false;
                _foleySource.loop = false;
                _foleySource.spatialBlend = 0f;
            }
            if (_cinematicSource == null)
            {
                _cinematicSource = gameObject.AddComponent<AudioSource>();
                _cinematicSource.playOnAwake = false;
                _cinematicSource.loop = false;
                _cinematicSource.spatialBlend = 0f;
            }
            if (_ambientSource == null)
            {
                _ambientSource = gameObject.AddComponent<AudioSource>();
                _ambientSource.playOnAwake = false;
                _ambientSource.loop = false;
                _ambientSource.spatialBlend = 0f;
            }
            if (_bgmChillSource == null)
            {
                _bgmChillSource = gameObject.AddComponent<AudioSource>();
                _bgmChillSource.playOnAwake = false;
                _bgmChillSource.loop = true;
                _bgmChillSource.spatialBlend = 0f;
                _bgmChillSource.priority = 180;
                _bgmChillSource.volume = 0f;
            }
            if (_bgmTenseSource == null)
            {
                _bgmTenseSource = gameObject.AddComponent<AudioSource>();
                _bgmTenseSource.playOnAwake = false;
                _bgmTenseSource.loop = true;
                _bgmTenseSource.spatialBlend = 0f;
                _bgmTenseSource.priority = 180;
                _bgmTenseSource.volume = 0f;
            }
            ApplySfxSourceVolumes();
            ApplyBgmSourceVolumes();
        }

        private void EnsureBgmClips()
        {
            if (_bgmChillClip == null)
            {
                _bgmChillClip = BuildPartyBgmClip(tense: false);
                if (_bgmChillSource != null) _bgmChillSource.clip = _bgmChillClip;
            }
            if (_bgmTenseClip == null)
            {
                _bgmTenseClip = BuildPartyBgmClip(tense: true);
                if (_bgmTenseSource != null) _bgmTenseSource.clip = _bgmTenseClip;
            }
        }

        private static AudioClip BuildPartyBgmClip(bool tense)
        {
            const int sr = 22050;
            float bpm = tense ? 136f : 112f;
            int beats = 16; // 4 bars, seamless harmonic loop
            float duration = beats * (60f / bpm);
            int totalSamples = Mathf.RoundToInt(sr * duration);
            float[] data = new float[totalSamples];

            // Warm C-major / A-minor party progression vs D-minor tension progression
            float[] bassHz = tense
                ? new[] { 146.83f, 146.83f, 130.81f, 116.54f } // Dm -> Dm -> C -> Bb
                : new[] { 130.81f, 164.81f, 174.61f, 196.00f }; // C -> E -> F -> G
            float[] arpHz = tense
                ? new[] { 293.66f, 349.23f, 440.00f, 523.25f, 440.00f, 349.23f, 329.63f, 293.66f }
                : new[] { 261.63f, 329.63f, 392.00f, 523.25f, 392.00f, 329.63f, 293.66f, 392.00f };

            float beatLen = 60f / bpm;
            float eighthLen = beatLen * 0.5f;
            uint rng = tense ? 918273u : 412345u;

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sr;
                int bar = Mathf.Min(3, (int)(t / (beatLen * 4f)));
                float beatPos = (t % beatLen) / beatLen;
                float eighthPos = (t % eighthLen) / eighthLen;
                int eighthIdx = (int)(t / eighthLen) % arpHz.Length;

                // Soft warm bass pulse
                float bassEnv = Mathf.Exp(-beatPos * (tense ? 4.8f : 3.2f));
                float bFreq = bassHz[bar];
                float bass = (Mathf.Sin(2f * Mathf.PI * bFreq * t) * 0.72f +
                              Mathf.Sin(2f * Mathf.PI * bFreq * 2f * t) * 0.22f) * bassEnv * (tense ? 0.34f : 0.26f);

                // Playful marimba / plucky synth lead
                float noteEnv = Mathf.Exp(-eighthPos * (tense ? 7.0f : 5.5f)) * Mathf.Clamp01(eighthPos * 28f);
                float aFreq = arpHz[eighthIdx] * (tense && (bar == 3) ? 1.0595f : 1f);
                float lead = (Mathf.Sin(2f * Mathf.PI * aFreq * t) * 0.78f +
                              Mathf.Sin(2f * Mathf.PI * aFreq * 3f * t) * (tense ? 0.16f : 0.08f)) * noteEnv * (tense ? 0.20f : 0.17f);

                // Subtle soft kick on beats 0, 2 (or every beat in tense mode)
                float kick = 0f;
                int beatNum = (int)(t / beatLen);
                if (tense || (beatNum % 2 == 0))
                {
                    float kEnv = Mathf.Exp(-beatPos * 16f);
                    float kFreq = Mathf.Lerp(115f, 44f, Mathf.Clamp01(beatPos * 6f));
                    kick = Mathf.Sin(2f * Mathf.PI * kFreq * beatPos * beatLen) * kEnv * (tense ? 0.24f : 0.14f);
                }

                // Soft hi-hat tick on off-beats
                rng = rng * 1664525u + 1013904223u;
                float white = ((rng & 0xFFFF) / 32768f) - 1f;
                float hatEnv = Mathf.Exp(-eighthPos * 26f);
                float hat = white * hatEnv * (tense ? 0.055f : 0.025f);

                // Seamless loop fade at extreme edges (20ms)
                float edgeFade = 1f;
                if (i < 440) edgeFade = i / 440f;
                else if (i > totalSamples - 440) edgeFade = (totalSamples - i) / 440f;

                data[i] = Mathf.Clamp((bass + lead + kick + hat) * edgeFade, -0.85f, 0.85f);
            }

            AudioClip clip = AudioClip.Create(tense ? "PartyBgm_Tense" : "PartyBgm_Chill", totalSamples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        public void SetMuted(bool muted)
        {
            IsMuted = muted;
            if (muted)
            {
                if (_sfxSource != null) _sfxSource.Stop();
                if (_foleySource != null) _foleySource.Stop();
                if (_cinematicSource != null) _cinematicSource.Stop();
                if (_ambientSource != null) _ambientSource.Stop();
                if (_bgmChillSource != null) _bgmChillSource.Pause();
                if (_bgmTenseSource != null) _bgmTenseSource.Pause();
            }
            ApplyBgmSourceVolumes();
        }

        /// <summary>Plays a micro-detail YouTube foley layer on a dedicated channel so multi-stage SFX overlap naturally without cutting off main SFX.</summary>
        public void PlayMicro(string clipName, float volume = 0.92f, float pitch = 1f)
        {
            if (IsMuted || string.IsNullOrEmpty(clipName)) return;
            OnClipTriggered?.Invoke(clipName, Mathf.Clamp01(volume));
            if (!UnityEngine.Application.isPlaying) return;
            EnsureSources();
            AudioClip clip = LoadClip(clipName);
            if (clip == null) return;
            _foleySource.pitch = pitch;
            _foleySource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        public void Play(string clipName, float volume = 1f, float pitch = 1f, bool cinematicChannel = false)
        {
            if (IsMuted || string.IsNullOrEmpty(clipName)) return;
            OnClipTriggered?.Invoke(clipName, Mathf.Clamp01(volume));
            if (!UnityEngine.Application.isPlaying) return;
            EnsureSources();
            AudioClip clip = LoadClip(clipName);
            if (clip == null) return;

            if (cinematicChannel)
            {
                _cinematicSource.Stop();
                _cinematicSource.pitch = pitch;
                _cinematicSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
            else
            {
                _sfxSource.pitch = pitch;
                _sfxSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
        }

        public void PlayAmbient(string clipName, float volume = 0.8f)
        {
            if (IsMuted || string.IsNullOrEmpty(clipName)) return;
            OnClipTriggered?.Invoke(clipName, Mathf.Clamp01(volume));
            if (!UnityEngine.Application.isPlaying) return;
            EnsureSources();
            AudioClip clip = LoadClip(clipName);
            if (clip == null) return;
            _ambientSource.Stop();
            _ambientSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        public void StopCinematic()
        {
            if (_cinematicSource != null) _cinematicSource.Stop();
            if (_ambientSource != null) _ambientSource.Stop();
            if (_foleySource != null) _foleySource.Stop();
        }

        public void PlayCardSfx(RocketCardType type, int variant = 0, int randomVariant = 0)
        {
            switch (type)
            {
                case RocketCardType.DotLua: Play("fuse_ignite", 0.95f); break;
                case RocketCardType.DoDau: Play("oil_pour", 0.95f); break;
                case RocketCardType.QuatGio: Play("fan_rattle_start", 1.0f); break;
                case RocketCardType.DapLua: Play("water_bucket", 0.95f); break;
                case RocketCardType.TamXaPhong: Play("booth_slam", 0.95f); break;
                case RocketCardType.DuCuuSinh: Play("parachute_open", 0.95f); break;
                case RocketCardType.ChanDon: Play(variant == 3 ? "stop_horn" : "peace_fade", 0.95f); break;
                case RocketCardType.PhanDon: Play("swap_whoosh", 1.0f); break;
                case RocketCardType.NiemVuiNhanDoi: Play("gift_boom", 0.95f); break;
                case RocketCardType.PhatSungBatNgo: Play("laser_lock", 0.92f); break;
                case RocketCardType.ChichDien: Play("electric_zap", 0.95f); break;
                case RocketCardType.HoiChieuTroiMua: PlayAmbient("rain_storm", 0.85f); break;
                case RocketCardType.AiBietGiDau:
                    Play(randomVariant == 0 ? "whistle_skip" : (randomVariant == 1 ? "cartoon_run" : "goofy_boing"), 0.95f);
                    break;
                case RocketCardType.DaoChieu: Play("mirror_flip", 0.95f); break;
                case RocketCardType.XaoTronTuongLai: Play("card_shuffle", 0.95f); break;
                case RocketCardType.MoKimDayBe: Play("spider_web", 0.95f); break;
                case RocketCardType.AnMay: Play("coin_plate", 0.92f); break;
                case RocketCardType.NhamMatChonBua: Play("peek_chime", 0.92f); break;
                case RocketCardType.MuonTho: Play("finger_snap", 1.0f); break;
                case RocketCardType.ThienNhan: Play("eye_scan", 0.95f); break;
                case RocketCardType.TietLoCoDuyen: Play("magic_but", 0.95f); break;
                case RocketCardType.ChonVuiKhoBau: Play("chest_dig", 0.95f); break;
                case RocketCardType.ChayLan: Play("fuse_ignite", 0.98f); break;
                case RocketCardType.CuongPhong: Play("wind_fan", 1.0f); break;
                case RocketCardType.MayManHayXuiXeo: Play("coin_plate", 0.96f); break;
                case RocketCardType.VanCuocHoangKim: Play("coin_plate", 0.96f); break;
                case RocketCardType.ThanBip: Play("card_shuffle", 0.98f); break;
                case RocketCardType.DungThoiGian: Play("time_rewind", 0.98f); break;
                case RocketCardType.GuongNhanBan: Play("water_ripple_mirror", 0.96f); break;
                case RocketCardType.Ngu8TiengTrong1Tieng: Play("clock_tick_fast", 0.96f); break;
            }
        }

        public void PlayEmoteSfx(int emoteId)
        {
            switch (emoteId)
            {
                case 0: Play("goofy_boing", 0.85f, 1.06f); break;     // Haha / Cà khịa
                case 1: Play("whistle_skip", 0.85f, 1.02f); break;    // Tưởng thế nào / Khinh bỉ
                case 2: Play("cartoon_run", 0.88f, 1.0f); break;      // Run quá / Xin tha
                case 3: Play("electric_zap", 0.82f, 1.15f); break;    // Cay cú / Tức
                case 4: Play("peek_chime", 0.88f, 1.08f); break;      // Gáy sớm / Đỉnh cao
                default: Play("fuse_ignite", 0.82f, 1.12f); break;    // Hú hồn / Cháy quá!
            }
        }

        public void PlayClick() => Play("ui_click", 0.72f, Random.Range(0.96f, 1.04f));
        public void PlayDraw() => Play("card_draw", 0.92f, Random.Range(0.95f, 1.06f));
        public void PlayWin()
        {
            Play("win_fanfare", 0.90f);
            Play("win_cheer", 0.62f, 1f, cinematicChannel: true);
        }

        private AudioClip LoadClip(string name)
        {
            if (_cache.TryGetValue(name, out AudioClip cached)) return cached;
            AudioClip loaded = Resources.Load<AudioClip>("RocketAudio/" + name);
            _cache[name] = loaded;
            return loaded;
        }
    }
}
