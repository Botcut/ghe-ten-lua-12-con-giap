using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    public struct FireworkDot
    {
        public Vector2 Position; // normalized roughly in [-1, 1]
        public Color Color;
        public float Size;       // relative multiplier
    }

    /// <summary>
    /// Generates unmistakable glowing firework dot constellations matching each of the 12 Vietnamese Zodiac animals.
    /// Every shape is designed in XY facing the viewer so it reads vividly against the night sky.
    /// </summary>
    public static class ZodiacFireworkShapes
    {
        private static readonly Color Gold = new Color(1f, 0.88f, 0.30f);
        private static readonly Color WarmWhite = new Color(1f, 0.97f, 0.86f);
        private static readonly Color Coral = new Color(1f, 0.34f, 0.30f);
        private static readonly Color Pink = new Color(1f, 0.62f, 0.74f);
        private static readonly Color Aqua = new Color(0.28f, 0.95f, 0.86f);
        private static readonly Color Sky = new Color(0.42f, 0.78f, 1f);
        private static readonly Color Mint = new Color(0.52f, 0.96f, 0.42f);
        private static readonly Color Orange = new Color(1f, 0.56f, 0.16f);
        private static readonly Color Violet = new Color(0.78f, 0.46f, 1f);
        private static readonly Color Cream = new Color(1f, 0.92f, 0.74f);

        public static List<FireworkDot> GetShape(int zodiacId)
        {
            List<FireworkDot> pts = new List<FireworkDot>();
            switch (ZodiacCharacterCatalog.Normalize(zodiacId))
            {
                case 0: BuildRatTy(pts); break;
                case 1: BuildBuffaloSuu(pts); break;
                case 2: BuildTigerDan(pts); break;
                case 3: BuildCatMao(pts); break;
                case 4: BuildDragonThin(pts); break;
                case 5: BuildSnakeTy(pts); break;
                case 6: BuildHorseNgo(pts); break;
                case 7: BuildGoatMui(pts); break;
                case 8: BuildMonkeyThan(pts); break;
                case 9: BuildRoosterDau(pts); break;
                case 10: BuildDogTuat(pts); break;
                case 11: BuildPigHoi(pts); break;
            }
            return pts;
        }

        // 0. TÝ — CHUỘT (Huge round ears + small round face + whiskers + pink nose)
        private static void BuildRatTy(List<FireworkDot> p)
        {
            AddEllipse(p, new Vector2(0f, -0.18f), 0.52f, 0.46f, 22, Sky, 1.0f);
            for (int s = -1; s <= 1; s += 2)
            {
                AddEllipse(p, new Vector2(s * 0.58f, 0.42f), 0.36f, 0.36f, 16, Sky, 1.0f);
                AddEllipse(p, new Vector2(s * 0.58f, 0.42f), 0.20f, 0.20f, 10, Pink, 0.85f);
                AddDot(p, new Vector2(s * 0.19f, -0.06f), WarmWhite, 1.25f);
                AddLine(p, new Vector2(s * 0.26f, -0.22f), new Vector2(s * 0.68f, -0.16f), 4, Cream, 0.72f);
                AddLine(p, new Vector2(s * 0.26f, -0.28f), new Vector2(s * 0.68f, -0.36f), 4, Cream, 0.72f);
            }
            AddDot(p, new Vector2(0f, -0.23f), Pink, 1.45f);
        }

        // 1. SỬU — TRÂU (Wide sweeping curved horns + broad head + snout + gold nose ring)
        private static void BuildBuffaloSuu(List<FireworkDot> p)
        {
            AddEllipse(p, new Vector2(0f, -0.18f), 0.48f, 0.44f, 20, Gold, 1.0f);
            for (int s = -1; s <= 1; s += 2)
            {
                AddPolyline(p, new[]
                {
                    new Vector2(s * 0.34f, 0.18f),
                    new Vector2(s * 0.74f, 0.34f),
                    new Vector2(s * 0.88f, 0.66f),
                    new Vector2(s * 0.56f, 0.84f)
                }, 4, Cream, 1.05f);
                AddDot(p, new Vector2(s * 0.19f, -0.02f), WarmWhite, 1.2f);
                AddDot(p, new Vector2(s * 0.12f, -0.30f), Orange, 0.9f);
            }
            AddEllipse(p, new Vector2(0f, -0.32f), 0.28f, 0.16f, 12, Cream, 0.85f);
            AddArc(p, new Vector2(0f, -0.50f), 0.14f, 0.14f, 190f, 350f, 7, Gold, 1.15f);
        }

        // 2. DẦN — HỔ (Round face + round ears + iconic 王 forehead mark + cheek stripes)
        private static void BuildTigerDan(List<FireworkDot> p)
        {
            AddEllipse(p, new Vector2(0f, -0.08f), 0.62f, 0.56f, 24, Orange, 1.05f);
            for (int s = -1; s <= 1; s += 2)
            {
                AddArc(p, new Vector2(s * 0.46f, 0.42f), 0.22f, 0.22f, -10f, 200f, 10, Orange, 0.95f);
                AddDot(p, new Vector2(s * 0.22f, -0.04f), WarmWhite, 1.25f);
                // Cheek stripes
                AddLine(p, new Vector2(s * 0.46f, -0.10f), new Vector2(s * 0.72f, -0.05f), 3, Gold, 0.9f);
                AddLine(p, new Vector2(s * 0.45f, -0.26f), new Vector2(s * 0.70f, -0.30f), 3, Gold, 0.9f);
            }
            // 王 forehead mark in bright Coral/Gold!
            AddLine(p, new Vector2(-0.18f, 0.34f), new Vector2(0.18f, 0.34f), 4, Coral, 0.95f);
            AddLine(p, new Vector2(-0.13f, 0.22f), new Vector2(0.13f, 0.22f), 3, Coral, 0.9f);
            AddLine(p, new Vector2(-0.20f, 0.10f), new Vector2(0.20f, 0.10f), 4, Coral, 0.95f);
            AddLine(p, new Vector2(0f, 0.34f), new Vector2(0f, 0.10f), 4, Coral, 0.95f);
            AddDot(p, new Vector2(0f, -0.22f), WarmWhite, 1.25f);
            AddArc(p, new Vector2(0f, -0.28f), 0.14f, 0.10f, 200f, 340f, 5, Cream, 0.85f);
        }

        // 3. MÃO — MÈO (Pointy tall ears + round face + whiskers + tiny pink nose)
        private static void BuildCatMao(List<FireworkDot> p)
        {
            AddEllipse(p, new Vector2(0f, -0.12f), 0.58f, 0.50f, 24, Gold, 1.0f);
            for (int s = -1; s <= 1; s += 2)
            {
                AddPolyline(p, new[]
                {
                    new Vector2(s * 0.18f, 0.34f),
                    new Vector2(s * 0.46f, 0.82f),
                    new Vector2(s * 0.56f, 0.24f)
                }, 5, Gold, 1.0f);
                AddLine(p, new Vector2(s * 0.28f, -0.16f), new Vector2(s * 0.84f, -0.04f), 4, WarmWhite, 0.8f);
                AddLine(p, new Vector2(s * 0.30f, -0.24f), new Vector2(s * 0.86f, -0.24f), 4, WarmWhite, 0.8f);
                AddLine(p, new Vector2(s * 0.28f, -0.32f), new Vector2(s * 0.82f, -0.44f), 4, WarmWhite, 0.8f);
                AddDot(p, new Vector2(s * 0.20f, -0.02f), WarmWhite, 1.3f);
            }
            AddDot(p, new Vector2(0f, -0.18f), Pink, 1.4f);
            AddArc(p, new Vector2(0f, -0.28f), 0.14f, 0.10f, 200f, 340f, 5, Cream, 0.85f);
        }

        // 4. THÌN — RỒNG (Dynamic S-curved dragon + branched horns + glowing pearl!)
        private static void BuildDragonThin(List<FireworkDot> p)
        {
            // Sinuous dragon spine from head (upper-left) to flame tail (lower-right)
            AddPolyline(p, new[]
            {
                new Vector2(-0.56f, 0.30f),
                new Vector2(-0.20f, 0.48f),
                new Vector2(0.18f, 0.16f),
                new Vector2(-0.08f, -0.24f),
                new Vector2(0.32f, -0.58f),
                new Vector2(0.74f, -0.42f),
                new Vector2(0.84f, -0.06f)
            }, 6, Aqua, 1.15f);
            // Dragon head + horns + whisker
            AddEllipse(p, new Vector2(-0.54f, 0.32f), 0.24f, 0.18f, 10, Aqua, 1.0f);
            AddLine(p, new Vector2(-0.54f, 0.50f), new Vector2(-0.72f, 0.82f), 4, Gold, 1.0f);
            AddLine(p, new Vector2(-0.42f, 0.48f), new Vector2(-0.48f, 0.84f), 4, Gold, 1.0f);
            AddLine(p, new Vector2(-0.72f, 0.26f), new Vector2(-0.92f, 0.10f), 3, Gold, 0.85f);
            AddDot(p, new Vector2(-0.56f, 0.36f), WarmWhite, 1.25f);
            // Flame tip at tail
            AddDot(p, new Vector2(0.86f, 0.04f), Coral, 1.45f);
            AddDot(p, new Vector2(0.78f, 0.12f), Orange, 1.1f);
            // Glowing dragon pearl floating near mouth!
            AddEllipse(p, new Vector2(-0.82f, 0.54f), 0.11f, 0.11f, 8, Coral, 1.15f);
            AddDot(p, new Vector2(-0.82f, 0.54f), Gold, 1.3f);
        }

        // 5. TỴ — RẮN (Cute coiled snake + sunglasses head + tiny forked tongue!)
        private static void BuildSnakeTy(List<FireworkDot> p)
        {
            // Classic coiled spiral body
            AddEllipse(p, new Vector2(0f, -0.52f), 0.66f, 0.22f, 20, Mint, 1.0f);
            AddEllipse(p, new Vector2(0f, -0.22f), 0.48f, 0.18f, 16, Mint, 1.0f);
            AddLine(p, new Vector2(0f, -0.06f), new Vector2(0f, 0.20f), 4, Mint, 1.0f);
            // Head + sunglasses
            AddEllipse(p, new Vector2(0f, 0.44f), 0.38f, 0.28f, 16, Mint, 1.05f);
            AddLine(p, new Vector2(-0.28f, 0.48f), new Vector2(-0.08f, 0.48f), 3, Violet, 1.15f);
            AddLine(p, new Vector2(0.08f, 0.48f), new Vector2(0.28f, 0.48f), 3, Violet, 1.15f);
            AddDot(p, new Vector2(0f, 0.48f), WarmWhite, 0.7f);
            // Cute forked tongue
            AddLine(p, new Vector2(0.24f, 0.28f), new Vector2(0.46f, 0.18f), 3, Coral, 0.9f);
            AddDot(p, new Vector2(0.54f, 0.22f), Coral, 0.9f);
            AddDot(p, new Vector2(0.52f, 0.10f), Coral, 0.9f);
            // Tail curl
            AddPolyline(p, new[] { new Vector2(0.62f, -0.48f), new Vector2(0.84f, -0.34f), new Vector2(0.78f, -0.14f) }, 3, Mint, 0.95f);
        }

        // 6. NGỌ — NGỰA (Iconic side-profile horse head + arched neck + flowing mane!)
        private static void BuildHorseNgo(List<FireworkDot> p)
        {
            // Head & muzzle profile facing left
            AddPolyline(p, new[]
            {
                new Vector2(0.18f, 0.52f),
                new Vector2(-0.18f, 0.48f),
                new Vector2(-0.68f, 0.08f),
                new Vector2(-0.74f, -0.12f),
                new Vector2(-0.46f, -0.22f),
                new Vector2(-0.12f, -0.02f),
                new Vector2(0.10f, -0.68f)
            }, 5, Sky, 1.08f);
            // Upright ear + back of neck
            AddPolyline(p, new[] { new Vector2(0.06f, 0.50f), new Vector2(0.14f, 0.86f), new Vector2(0.32f, 0.46f) }, 4, Sky, 1.0f);
            AddPolyline(p, new[]
            {
                new Vector2(0.32f, 0.46f),
                new Vector2(0.58f, 0.04f),
                new Vector2(0.68f, -0.68f)
            }, 5, Sky, 1.05f);
            // Flowing golden mane flares along back of neck
            for (int i = 0; i < 4; i++)
            {
                float y = 0.42f - i * 0.24f;
                AddLine(p, new Vector2(0.38f + i * 0.08f, y), new Vector2(0.78f + i * 0.04f, y + 0.06f), 3, Gold, 0.95f);
            }
            AddDot(p, new Vector2(-0.16f, 0.26f), WarmWhite, 1.3f);
            AddDot(p, new Vector2(-0.62f, -0.04f), Cream, 1.0f);
        }

        // 7. MÙI — DÊ (Fluffy scalloped cloud head + curved horns + cute goatee)
        private static void BuildGoatMui(List<FireworkDot> p)
        {
            // Fluffy wool puffs forming a cloud ring!
            for (int i = 0; i < 10; i++)
            {
                float a = (i / 10f) * Mathf.PI * 2f;
                Vector2 c = new Vector2(Mathf.Cos(a) * 0.48f, Mathf.Sin(a) * 0.42f - 0.04f);
                AddArc(p, c, 0.19f, 0.19f, (a * Mathf.Rad2Deg) - 85f, (a * Mathf.Rad2Deg) + 85f, 4, WarmWhite, 1.0f);
            }
            // Curved cream goat horns
            for (int s = -1; s <= 1; s += 2)
            {
                AddPolyline(p, new[]
                {
                    new Vector2(s * 0.24f, 0.46f),
                    new Vector2(s * 0.44f, 0.78f),
                    new Vector2(s * 0.68f, 0.70f)
                }, 4, Gold, 1.05f);
                AddDot(p, new Vector2(s * 0.18f, 0.02f), Pink, 1.25f);
            }
            // Cute little beard puff
            AddLine(p, new Vector2(-0.08f, -0.54f), new Vector2(0f, -0.78f), 3, WarmWhite, 0.9f);
            AddLine(p, new Vector2(0.08f, -0.54f), new Vector2(0f, -0.78f), 3, WarmWhite, 0.9f);
            AddDot(p, new Vector2(0f, -0.14f), Pink, 1.2f);
        }

        // 8. THÂN — KHỈ (Round head + big protruding ears + heart brow + cheeky grin)
        private static void BuildMonkeyThan(List<FireworkDot> p)
        {
            AddEllipse(p, new Vector2(0f, -0.02f), 0.54f, 0.50f, 22, Orange, 1.05f);
            for (int s = -1; s <= 1; s += 2)
            {
                AddEllipse(p, new Vector2(s * 0.68f, 0.02f), 0.22f, 0.26f, 12, Orange, 1.0f);
                AddArc(p, new Vector2(s * 0.16f, 0.14f), 0.20f, 0.20f, 10f, 175f, 6, Cream, 0.9f);
                AddDot(p, new Vector2(s * 0.17f, 0.08f), WarmWhite, 1.25f);
            }
            AddArc(p, new Vector2(0f, -0.16f), 0.26f, 0.18f, 200f, 340f, 8, Cream, 0.95f);
            // Tiny backwards cap hint on top
            AddArc(p, new Vector2(0f, 0.36f), 0.42f, 0.24f, 0f, 180f, 9, Sky, 1.0f);
            AddLine(p, new Vector2(0.38f, 0.36f), new Vector2(0.76f, 0.30f), 4, Sky, 1.0f);
        }

        // 9. DẬU — GÀ (Rooster silhouette + bright 3-lobe comb + gold beak + arched tail feathers!)
        private static void BuildRoosterDau(List<FireworkDot> p)
        {
            // Plump round body + head
            AddEllipse(p, new Vector2(-0.08f, -0.22f), 0.48f, 0.36f, 18, WarmWhite, 1.0f);
            AddEllipse(p, new Vector2(-0.34f, 0.28f), 0.26f, 0.24f, 12, WarmWhite, 1.0f);
            // 3-lobe iconic bright red comb!
            AddArc(p, new Vector2(-0.46f, 0.56f), 0.09f, 0.12f, 0f, 180f, 4, Coral, 1.15f);
            AddArc(p, new Vector2(-0.30f, 0.62f), 0.10f, 0.16f, 0f, 180f, 5, Coral, 1.2f);
            AddArc(p, new Vector2(-0.14f, 0.54f), 0.09f, 0.12f, 0f, 180f, 4, Coral, 1.15f);
            // Pointed golden beak + red wattle
            AddPolyline(p, new[] { new Vector2(-0.56f, 0.34f), new Vector2(-0.84f, 0.26f), new Vector2(-0.56f, 0.18f) }, 3, Gold, 1.1f);
            AddDot(p, new Vector2(-0.58f, 0.08f), Coral, 1.2f);
            AddDot(p, new Vector2(-0.40f, 0.32f), Sky, 1.2f);
            // Dramatic colorful arched rooster tail feathers!
            AddPolyline(p, new[] { new Vector2(0.32f, -0.06f), new Vector2(0.68f, 0.42f), new Vector2(0.92f, 0.22f) }, 5, Coral, 1.1f);
            AddPolyline(p, new[] { new Vector2(0.38f, -0.18f), new Vector2(0.76f, 0.18f), new Vector2(0.90f, -0.06f) }, 4, Gold, 1.0f);
            AddPolyline(p, new[] { new Vector2(0.38f, -0.32f), new Vector2(0.72f, -0.16f), new Vector2(0.84f, -0.34f) }, 4, Aqua, 1.0f);
        }

        // 10. TUẤT — CHÓ (Round puppy head + 2 drooping floppy ears + tongue!)
        private static void BuildDogTuat(List<FireworkDot> p)
        {
            AddEllipse(p, new Vector2(0f, 0.02f), 0.52f, 0.50f, 22, Gold, 1.0f);
            for (int s = -1; s <= 1; s += 2)
            {
                // Long floppy drooping ears
                AddEllipse(p, new Vector2(s * 0.62f, -0.10f), 0.22f, 0.44f, 14, Orange, 1.0f);
                AddDot(p, new Vector2(s * 0.20f, 0.10f), WarmWhite, 1.25f);
            }
            AddDot(p, new Vector2(0f, -0.08f), WarmWhite, 1.55f);
            AddArc(p, new Vector2(0f, -0.18f), 0.20f, 0.12f, 200f, 340f, 6, Cream, 0.9f);
            // Happy sticking-out pink tongue!
            AddArc(p, new Vector2(0f, -0.30f), 0.12f, 0.18f, 180f, 360f, 7, Pink, 1.15f);
        }

        // 11. HỢI — HEO (Round pink face + folded ears + big oval snout + 2 nostrils + green leaf sprout!)
        private static void BuildPigHoi(List<FireworkDot> p)
        {
            AddEllipse(p, new Vector2(0f, -0.10f), 0.62f, 0.54f, 24, Pink, 1.05f);
            for (int s = -1; s <= 1; s += 2)
            {
                // Folded triangle pig ears
                AddPolyline(p, new[]
                {
                    new Vector2(s * 0.24f, 0.36f),
                    new Vector2(s * 0.54f, 0.72f),
                    new Vector2(s * 0.64f, 0.24f)
                }, 4, Pink, 1.0f);
                AddDot(p, new Vector2(s * 0.24f, 0.04f), WarmWhite, 1.25f);
                AddDot(p, new Vector2(s * 0.11f, -0.20f), Coral, 1.15f);
            }
            // Big oval snout
            AddEllipse(p, new Vector2(0f, -0.20f), 0.26f, 0.17f, 14, WarmWhite, 0.95f);
            // Cute green sprout leaf clip on crown!
            AddLine(p, new Vector2(0f, 0.46f), new Vector2(0f, 0.68f), 3, Mint, 1.0f);
            AddEllipse(p, new Vector2(-0.18f, 0.74f), 0.16f, 0.08f, 8, Mint, 1.05f);
            AddEllipse(p, new Vector2(0.18f, 0.74f), 0.16f, 0.08f, 8, Mint, 1.05f);
        }

        // ============================================================
        // SHAPE SAMPLING HELPERS
        // ============================================================
        private static void AddDot(List<FireworkDot> p, Vector2 pos, Color col, float size = 1f)
            => p.Add(new FireworkDot { Position = pos, Color = col, Size = size });

        private static void AddEllipse(List<FireworkDot> p, Vector2 center, float rx, float ry, int count, Color col, float size)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f;
                AddDot(p, center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry), col, size);
            }
        }

        private static void AddArc(List<FireworkDot> p, Vector2 center, float rx, float ry, float startDeg, float endDeg,
            int count, Color col, float size)
        {
            for (int i = 0; i < count; i++)
            {
                float t = count <= 1 ? 0.5f : i / (float)(count - 1);
                float a = Mathf.Lerp(startDeg, endDeg, t) * Mathf.Deg2Rad;
                AddDot(p, center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry), col, size);
            }
        }

        private static void AddLine(List<FireworkDot> p, Vector2 a, Vector2 b, int count, Color col, float size)
        {
            for (int i = 0; i < count; i++)
            {
                float t = count <= 1 ? 0.5f : i / (float)(count - 1);
                AddDot(p, Vector2.Lerp(a, b, t), col, size);
            }
        }

        private static void AddPolyline(List<FireworkDot> p, Vector2[] corners, int dotsPerSeg, Color col, float size)
        {
            for (int s = 0; s < corners.Length - 1; s++)
            {
                int startIdx = s == 0 ? 0 : 1;
                for (int i = startIdx; i <= dotsPerSeg; i++)
                {
                    float t = i / (float)dotsPerSeg;
                    AddDot(p, Vector2.Lerp(corners[s], corners[s + 1], t), col, size);
                }
            }
        }
    }
}
