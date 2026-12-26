using UnityEngine;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Presentation
{
    public static class SpriteFactory
    {
        private static Sprite _warriorRed;
        private static Sprite _warriorBlue;
        private static Sprite _archerRed;
        private static Sprite _archerBlue;
        private static Sprite _mageRed;
        private static Sprite _mageBlue;
        private static Sprite _assassinRed;
        private static Sprite _assassinBlue;

        private static Sprite _baseRed;
        private static Sprite _baseBlue;
        private static Sprite _arrowSprite;
        private static Sprite _magicOrbSprite;
        private static Sprite _obstacleSprite;
        private static Sprite _groundSprite;

        public static Sprite GetUnitSprite(TeamId team, UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.Warrior:
                    if (team == TeamId.Red) return _warriorRed ??= CreateUnitTexture(new Color(0.9f, 0.2f, 0.2f), new Color(0.4f, 0.4f, 0.5f), UnitClass.Warrior);
                    return _warriorBlue ??= CreateUnitTexture(new Color(0.2f, 0.45f, 0.95f), new Color(0.4f, 0.4f, 0.5f), UnitClass.Warrior);

                case UnitClass.Archer:
                    if (team == TeamId.Red) return _archerRed ??= CreateUnitTexture(new Color(0.9f, 0.3f, 0.2f), new Color(0.3f, 0.6f, 0.3f), UnitClass.Archer);
                    return _archerBlue ??= CreateUnitTexture(new Color(0.2f, 0.6f, 0.95f), new Color(0.3f, 0.6f, 0.3f), UnitClass.Archer);

                case UnitClass.Mage:
                    if (team == TeamId.Red) return _mageRed ??= CreateUnitTexture(new Color(0.9f, 0.2f, 0.5f), new Color(0.5f, 0.2f, 0.7f), UnitClass.Mage);
                    return _mageBlue ??= CreateUnitTexture(new Color(0.3f, 0.3f, 0.95f), new Color(0.5f, 0.2f, 0.7f), UnitClass.Mage);

                case UnitClass.Assassin:
                    if (team == TeamId.Red) return _assassinRed ??= CreateUnitTexture(new Color(0.85f, 0.1f, 0.1f), new Color(0.2f, 0.2f, 0.2f), UnitClass.Assassin);
                    return _assassinBlue ??= CreateUnitTexture(new Color(0.1f, 0.2f, 0.85f), new Color(0.2f, 0.2f, 0.2f), UnitClass.Assassin);

                default:
                    return GetBaseSprite(team);
            }
        }

        public static Sprite GetBaseSprite(TeamId team)
        {
            if (team == TeamId.Red)
            {
                return _baseRed ??= CreateBaseTexture(new Color(0.85f, 0.15f, 0.15f));
            }
            return _baseBlue ??= CreateBaseTexture(new Color(0.15f, 0.35f, 0.85f));
        }

        public static Sprite GetArrowSprite()
        {
            return _arrowSprite ??= CreateArrowTexture();
        }

        public static Sprite GetMagicOrbSprite()
        {
            return _magicOrbSprite ??= CreateOrbTexture(new Color(0.7f, 0.3f, 1.0f));
        }

        public static Sprite GetObstacleSprite()
        {
            return _obstacleSprite ??= CreateObstacleTexture();
        }

        public static Sprite GetGroundSprite()
        {
            return _groundSprite ??= CreateGroundTexture();
        }

        private static Sprite CreateUnitTexture(Color mainColor, Color secondaryColor, UnitClass unitClass)
        {
            int size = 16;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color outline = new Color(0.1f, 0.1f, 0.1f, 1f);
            Color clear = new Color(0, 0, 0, 0);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    tex.SetPixel(x, y, clear);
                }
            }

            // Body oval (x: 4..11, y: 3..12)
            for (int y = 3; y <= 12; y++)
            {
                for (int x = 4; x <= 11; x++)
                {
                    bool isBorder = (x == 4 || x == 11 || y == 3 || y == 12);
                    if (isBorder)
                    {
                        tex.SetPixel(x, y, outline);
                    }
                    else
                    {
                        tex.SetPixel(x, y, (y > 7) ? secondaryColor : mainColor);
                    }
                }
            }

            // Eyes / helmet visor
            tex.SetPixel(6, 10, outline);
            tex.SetPixel(9, 10, outline);
            tex.SetPixel(7, 10, Color.white);
            tex.SetPixel(8, 10, Color.white);

            // Class-specific weapon/symbol
            switch (unitClass)
            {
                case UnitClass.Warrior:
                    // Sword / shield
                    tex.SetPixel(12, 6, outline);
                    tex.SetPixel(12, 7, Color.gray);
                    tex.SetPixel(12, 8, Color.gray);
                    tex.SetPixel(12, 9, Color.white);
                    break;
                case UnitClass.Archer:
                    // Bow
                    tex.SetPixel(12, 5, outline);
                    tex.SetPixel(13, 7, new Color(0.6f, 0.4f, 0.2f));
                    tex.SetPixel(12, 9, outline);
                    break;
                case UnitClass.Mage:
                    // Staff gem
                    tex.SetPixel(12, 5, new Color(0.4f, 0.2f, 0.1f));
                    tex.SetPixel(12, 8, new Color(0.4f, 0.2f, 0.1f));
                    tex.SetPixel(12, 11, new Color(0.9f, 0.4f, 1f));
                    break;
                case UnitClass.Assassin:
                    // Dual daggers
                    tex.SetPixel(3, 5, Color.gray);
                    tex.SetPixel(12, 5, Color.gray);
                    break;
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
        }

        private static Sprite CreateBaseTexture(Color teamColor)
        {
            int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color darkStone = new Color(0.25f, 0.25f, 0.3f);
            Color lightStone = new Color(0.45f, 0.45f, 0.5f);
            Color outline = new Color(0.1f, 0.1f, 0.15f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (x < 2 || x >= size - 2 || y < 2 || y >= size - 2)
                    {
                        tex.SetPixel(x, y, new Color(0, 0, 0, 0));
                    }
                    else if (x == 2 || x == size - 3 || y == 2 || y == size - 3)
                    {
                        tex.SetPixel(x, y, outline);
                    }
                    else if (y > 20 && (x < 8 || x > 23 || (x >= 12 && x <= 19)))
                    {
                        // Castle battlements
                        tex.SetPixel(x, y, teamColor);
                    }
                    else if (x >= 10 && x <= 21 && y <= 14)
                    {
                        // Gate entrance
                        tex.SetPixel(x, y, outline);
                    }
                    else
                    {
                        bool isBrick = ((x / 4) + (y / 4)) % 2 == 0;
                        tex.SetPixel(x, y, isBrick ? darkStone : lightStone);
                    }
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
        }

        private static Sprite CreateArrowTexture()
        {
            int size = 12;
            Texture2D tex = new Texture2D(size, 4, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color shaft = new Color(0.6f, 0.4f, 0.2f);
            Color tip = Color.white;
            Color feather = Color.red;

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < 4; y++)
                {
                    if (y == 1 || y == 2)
                    {
                        if (x < 2) tex.SetPixel(x, y, feather);
                        else if (x >= size - 2) tex.SetPixel(x, y, tip);
                        else tex.SetPixel(x, y, shaft);
                    }
                    else
                    {
                        tex.SetPixel(x, y, new Color(0, 0, 0, 0));
                    }
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, 4), new Vector2(0.5f, 0.5f), 16f);
        }

        private static Sprite CreateOrbTexture(Color color)
        {
            int size = 10;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Vector2 center = new Vector2(4.5f, 4.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    if (d <= 4f)
                    {
                        float alpha = Mathf.Clamp01(1f - d / 4f);
                        tex.SetPixel(x, y, new Color(color.r, color.g, color.b, alpha > 0.3f ? 1f : 0f));
                    }
                    else
                    {
                        tex.SetPixel(x, y, new Color(0, 0, 0, 0));
                    }
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
        }

        private static Sprite CreateObstacleTexture()
        {
            int size = 16;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color dark = new Color(0.25f, 0.3f, 0.35f);
            Color mid = new Color(0.4f, 0.45f, 0.5f);
            Color outline = new Color(0.12f, 0.15f, 0.18f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (x == 0 || x == size - 1 || y == 0 || y == size - 1)
                    {
                        tex.SetPixel(x, y, outline);
                    }
                    else
                    {
                        bool pattern = ((x + y * 2) % 3) == 0;
                        tex.SetPixel(x, y, pattern ? dark : mid);
                    }
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
        }

        private static Sprite CreateGroundTexture()
        {
            int size = 24;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };

            Color grassBase = new Color(0.22f, 0.42f, 0.24f);
            Color grassNoise = new Color(0.19f, 0.38f, 0.21f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool noise = ((x * 7 + y * 13) % 5) == 0;
                    tex.SetPixel(x, y, noise ? grassNoise : grassBase);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
        }
    }
}
