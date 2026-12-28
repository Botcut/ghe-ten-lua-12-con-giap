using System.Collections.Generic;
using TikTokBattleChaos.Core;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Loads and caches the 24 custom illustrated card artworks from Resources/CardArt/
    /// for all 22 RocketCardType cards, the iconic STOP variant, and the Rocket Chair CardBack.
    /// </summary>
    public static class CardArtCatalog
    {
        private const string ResourceRoot = "CardArt/";

        private static readonly Dictionary<string, Texture2D> TextureCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();
        private static Sprite _blurredMysterySprite;

        /// <summary>
        /// Heavily out-of-focus foggy bokeh texture used when the player is hit by
        /// "Ngủ 8 tiếng trong 1 tiếng" so no card artwork can possibly be recognized!
        /// </summary>
        public static Sprite GetBlurredMysterySprite()
        {
            if (_blurredMysterySprite != null) return _blurredMysterySprite;
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "CardArt_SleepBlurHaze"
            };
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    float b1 = Mathf.Exp(-((nx + 0.35f) * (nx + 0.35f) + (ny - 0.25f) * (ny - 0.25f)) * 2.4f);
                    float b2 = Mathf.Exp(-((nx - 0.30f) * (nx - 0.30f) + (ny + 0.30f) * (ny + 0.30f)) * 2.2f);
                    float b3 = Mathf.Exp(-(nx * nx + ny * ny) * 1.4f);
                    float r = Mathf.Clamp01(0.24f + b1 * 0.24f + b2 * 0.14f + b3 * 0.12f);
                    float g = Mathf.Clamp01(0.22f + b1 * 0.18f + b2 * 0.22f + b3 * 0.14f);
                    float b = Mathf.Clamp01(0.36f + b1 * 0.26f + b2 * 0.24f + b3 * 0.18f);
                    px[y * size + x] = new Color32(
                        (byte)Mathf.RoundToInt(r * 255f),
                        (byte)Mathf.RoundToInt(g * 255f),
                        (byte)Mathf.RoundToInt(b * 255f),
                        255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _blurredMysterySprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _blurredMysterySprite.name = tex.name;
            return _blurredMysterySprite;
        }

        public static string ResourceKey(RocketCardType type, int variant = 0)
        {
            if (type == RocketCardType.ChanDon && (((variant % 5) + 5) % 5) == 3)
                return "ChanDon_Stop";
            if (type == RocketCardType.LaThuong)
                return "LaThuong_" + (((variant % 4) + 4) % 4);
            return type.ToString();
        }

        public static Texture2D GetTexture(RocketCard card)
            => card == null ? GetCardBackTexture() : GetTexture(card.Type, card.Variant);

        public static Texture2D GetTexture(RocketCardType type, int variant = 0)
            => LoadTextureByKey(ResourceKey(type, variant));

        public static Texture2D GetCardBackTexture()
            => LoadTextureByKey("CardBack");

        public static Sprite GetSprite(RocketCard card)
            => card == null ? GetCardBackSprite() : GetSprite(card.Type, card.Variant);

        public static Sprite GetSprite(RocketCardType type, int variant = 0)
            => LoadSpriteByKey(ResourceKey(type, variant));

        public static Sprite GetCardBackSprite()
            => LoadSpriteByKey("CardBack");

        private static Texture2D LoadTextureByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (TextureCache.TryGetValue(key, out Texture2D cached) && cached != null)
                return cached;

            Texture2D tex = Resources.Load<Texture2D>(ResourceRoot + key);
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
            }
            TextureCache[key] = tex;
            return tex;
        }

        private static Sprite LoadSpriteByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (SpriteCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            // Try direct Sprite resource first, otherwise build crisp Sprite from Texture2D!
            Sprite sp = Resources.Load<Sprite>(ResourceRoot + key);
            if (sp == null)
            {
                Texture2D tex = LoadTextureByKey(key);
                if (tex != null)
                {
                    sp = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f);
                    sp.name = "CardArt_" + key;
                }
            }

            SpriteCache[key] = sp;
            return sp;
        }
    }
}
