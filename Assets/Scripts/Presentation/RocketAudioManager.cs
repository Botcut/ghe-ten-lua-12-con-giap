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
        private readonly Dictionary<string, AudioClip> _cache = new Dictionary<string, AudioClip>();
        private AudioSource _sfxSource;
        private AudioSource _foleySource;
        private AudioSource _cinematicSource;
        private AudioSource _ambientSource;
        public bool IsMuted { get; private set; }
        public System.Action<string, float> OnClipTriggered;

        private void Awake() => EnsureSources();

        public void EnsureSources()
        {
            if (_sfxSource == null)
            {
                _sfxSource = gameObject.AddComponent<AudioSource>();
                _sfxSource.playOnAwake = false;
                _sfxSource.loop = false;
                _sfxSource.spatialBlend = 0f;
                _sfxSource.volume = 0.88f;
            }
            if (_foleySource == null)
            {
                _foleySource = gameObject.AddComponent<AudioSource>();
                _foleySource.playOnAwake = false;
                _foleySource.loop = false;
                _foleySource.spatialBlend = 0f;
                _foleySource.volume = 0.90f;
            }
            if (_cinematicSource == null)
            {
                _cinematicSource = gameObject.AddComponent<AudioSource>();
                _cinematicSource.playOnAwake = false;
                _cinematicSource.loop = false;
                _cinematicSource.spatialBlend = 0f;
                _cinematicSource.volume = 0.92f;
            }
            if (_ambientSource == null)
            {
                _ambientSource = gameObject.AddComponent<AudioSource>();
                _ambientSource.playOnAwake = false;
                _ambientSource.loop = false;
                _ambientSource.spatialBlend = 0f;
                _ambientSource.volume = 0.78f;
            }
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
            }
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
