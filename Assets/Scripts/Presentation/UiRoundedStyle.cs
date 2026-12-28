using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Procedural 9-sliced rounded UI sprite & styling helpers for clean, modern mobile + desktop UI.
    /// Zero external texture dependencies — crisp anti-aliased rounded corners, glow borders, and soft gradients.
    /// </summary>
    public static class UiRoundedStyle
    {
        private static readonly Dictionary<int, Sprite> RoundedCache = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> OutlineCache = new Dictionary<int, Sprite>();
        private static Sprite _bottomGradientSprite;
        private static Sprite _topGradientSprite;
        private static Sprite _circleSprite;

        public static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UiCircle_128"
            };
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float r = half - 1.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = (y + 0.5f) - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - dist) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _circleSprite.name = tex.name;
            return _circleSprite;
        }

        public static Sprite GetRoundedSprite(int radius = 20)
        {
            radius = Mathf.Clamp(radius, 6, 44);
            if (RoundedCache.TryGetValue(radius, out Sprite cached) && cached != null)
                return cached;

            const int size = 96;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = $"UiRounded_{radius}"
            };

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - radius - 1f;

            for (int y = 0; y < size; y++)
            {
                float py = Mathf.Abs((y + 0.5f) - half);
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs((x + 0.5f) - half);
                    float dx = Mathf.Max(0f, px - inner);
                    float dy = Mathf.Max(0f, py - inner);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            int b = radius + 2;
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            sp.name = tex.name;
            RoundedCache[radius] = sp;
            return sp;
        }

        public static Sprite GetOutlineSprite(int radius = 20, int thickness = 4)
        {
            int key = radius * 100 + thickness;
            if (OutlineCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            const int size = 96;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = $"UiOutline_{radius}_{thickness}"
            };

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - radius - 1f;

            for (int y = 0; y < size; y++)
            {
                float py = Mathf.Abs((y + 0.5f) - half);
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs((x + 0.5f) - half);
                    float dx = Mathf.Max(0f, px - inner);
                    float dy = Mathf.Max(0f, py - inner);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    float outerA = Mathf.Clamp01(0.5f - dist);
                    float innerA = Mathf.Clamp01(0.5f - (dist + thickness));
                    float ringA = Mathf.Clamp01(outerA - innerA);
                    byte a = (byte)Mathf.RoundToInt(ringA * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            int b = radius + thickness + 2;
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            sp.name = tex.name;
            OutlineCache[key] = sp;
            return sp;
        }

        public static Sprite GetVerticalGradientSprite(bool solidAtBottom)
        {
            if (solidAtBottom && _bottomGradientSprite != null) return _bottomGradientSprite;
            if (!solidAtBottom && _topGradientSprite != null) return _topGradientSprite;

            const int h = 64;
            Texture2D tex = new Texture2D(2, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color32[] pixels = new Color32[2 * h];
            for (int y = 0; y < h; y++)
            {
                float u = y / (float)(h - 1);
                float a = solidAtBottom ? Mathf.Pow(1f - u, 0.72f) : Mathf.Pow(u, 0.72f);
                byte ab = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f);
                pixels[y * 2] = new Color32(255, 255, 255, ab);
                pixels[y * 2 + 1] = new Color32(255, 255, 255, ab);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 2, h), new Vector2(0.5f, 0.5f));
            if (solidAtBottom) _bottomGradientSprite = sp;
            else _topGradientSprite = sp;
            return sp;
        }

        public static void ApplyRounded(Image img, Color color, int radius = 20)
        {
            if (img == null) return;
            img.sprite = GetRoundedSprite(radius);
            img.type = Image.Type.Sliced;
            img.color = color;
        }

        public static Image AddBorder(Transform parent, Color borderColor, int radius = 20, int thickness = 3)
        {
            GameObject go = new GameObject("Border");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.AddComponent<Image>();
            img.sprite = GetOutlineSprite(radius, thickness);
            img.type = Image.Type.Sliced;
            img.color = borderColor;
            img.raycastTarget = false;
            return img;
        }
    }

    /// <summary>
    /// Dynamically conforms a UI container to Screen.safeArea so notch / punch-hole cameras and
    /// mobile home gesture bars never overlap HUD controls or cards.
    /// </summary>
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rt;
        private Rect _lastSafe;
        private Vector2Int _lastScreen;

        private void Awake()
        {
            _rt = GetComponent<RectTransform>();
            Apply();
        }

        private void OnEnable() => Apply();

        private void Update()
        {
            if (_lastSafe != Screen.safeArea || _lastScreen.x != Screen.width || _lastScreen.y != Screen.height)
                Apply();
        }

        public void Apply()
        {
            if (_rt == null) _rt = GetComponent<RectTransform>();
            if (_rt == null || Screen.width <= 0 || Screen.height <= 0) return;

            Rect safe = Screen.safeArea;
            _lastSafe = safe;
            _lastScreen = new Vector2Int(Screen.width, Screen.height);

            // In EditMode or desktop previews where safeArea matches full screen, keep exact (0,0)-(1,1)
            Vector2 min = safe.position;
            Vector2 max = safe.position + safe.size;
            min.x = Mathf.Clamp01(min.x / Screen.width);
            min.y = Mathf.Clamp01(min.y / Screen.height);
            max.x = Mathf.Clamp01(max.x / Screen.width);
            max.y = Mathf.Clamp01(max.y / Screen.height);

            _rt.anchorMin = min;
            _rt.anchorMax = max;
            _rt.offsetMin = Vector2.zero;
            _rt.offsetMax = Vector2.zero;
        }
    }
}
