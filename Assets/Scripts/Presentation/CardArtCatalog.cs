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

        public static string ResourceKey(RocketCardType type, int variant = 0)
        {
            if (type == RocketCardType.ChanDon && (((variant % 5) + 5) % 5) == 3)
                return "ChanDon_Stop";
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
