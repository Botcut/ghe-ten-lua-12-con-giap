using System;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>Catalog metadata for the 12 Vietnamese Zodiac characters (12 Con Giáp).</summary>
    public static class ZodiacCharacterCatalog
    {
        public const int Count = 12;

        private static readonly string[] Names =
        {
            "Tý Tí Hon", "Sửu Chăm Chỉ", "Dần Hổ Báo", "Mão Mướp",
            "Thìn Nhỏ", "Tỵ Lạnh Lùng", "Ngọ Phóng Khoáng", "Mùi Bông Xù",
            "Thân Tinh Nghịch", "Dậu Sáng Sớm", "Tuất Trung Thành", "Hợi Mũm Mĩm"
        };

        private static readonly string[] AnimalLabels =
        {
            "Tý · Chuột", "Sửu · Trâu", "Dần · Hổ", "Mão · Mèo",
            "Thìn · Rồng", "Tỵ · Rắn", "Ngọ · Ngựa", "Mùi · Dê",
            "Thân · Khỉ", "Dậu · Gà", "Tuất · Chó", "Hợi · Heo"
        };

        private static readonly string[] Descriptions =
        {
            "Nhanh nhảu, hay cười và tò mò mọi thứ.",
            "Trầm tính, chắc chắn và rất đáng tin.",
            "Năng động, tự tin, lúc nào cũng sung sức.",
            "Lém lỉnh, đáng yêu và thích nằm sưởi nắng.",
            "Oai vệ kiểu nhí, thân thiện và thích nổi bật.",
            "Điềm tĩnh, ít nói và cực kỳ ngầu.",
            "Vui vẻ, thích chạy nhảy và hay đùa giỡn.",
            "Hiền lành, nhẹ nhàng và hay mỉm cười.",
            "Tinh ranh, hay bày trò chọc cười cả bàn.",
            "Đúng giờ, lí lắc và luôn tràn năng lượng.",
            "Thân thiện, nhiệt tình và quý bạn bè.",
            "Hồn nhiên, ham vui và siêu dễ thương."
        };

        private static readonly Color[] PedestalAccents =
        {
            new Color(0.55f, 0.67f, 0.80f), // Tý
            new Color(0.76f, 0.62f, 0.40f), // Sửu
            new Color(0.95f, 0.49f, 0.22f), // Dần
            new Color(0.95f, 0.68f, 0.30f), // Mão
            new Color(0.24f, 0.78f, 0.68f), // Thìn
            new Color(0.56f, 0.84f, 0.34f), // Tỵ
            new Color(0.42f, 0.67f, 0.92f), // Ngọ
            new Color(0.92f, 0.78f, 0.82f), // Mùi
            new Color(0.94f, 0.72f, 0.36f), // Thân
            new Color(0.92f, 0.32f, 0.32f), // Dậu
            new Color(0.46f, 0.82f, 0.52f), // Tuất
            new Color(0.98f, 0.64f, 0.72f)  // Hợi
        };

        public static int Normalize(int id) => ((id % Count) + Count) % Count;
        public static string Name(int id) => Names[Normalize(id)];
        public static string AnimalLabel(int id) => AnimalLabels[Normalize(id)];
        public static string Description(int id) => Descriptions[Normalize(id)];
        public static Color PedestalAccent(int id) => PedestalAccents[Normalize(id)];
    }

    /// <summary>
    /// Builds stylized, toy-like 3D chibi meshes for all 12 Vietnamese Zodiac characters (12 Con Giáp).
    /// Pivot is at seat/ground center (0, 0, 0), facing +Z, seated pose ready for the Rocket Chair.
    /// </summary>
    public sealed class ZodiacCharacter3DBuilder : IDisposable
    {
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        private readonly Shader _litShader;
        private readonly Shader _plushShader;
        private Mesh _coneMesh;
        private Mesh _roundedConeMesh;
        private Mesh _plushSphereMesh;
        private Mesh _extraFluffyMesh;

        private static readonly Color EyeDark = new Color(0.08f, 0.07f, 0.11f);
        private static readonly Color CheekPink = new Color(0.98f, 0.56f, 0.60f);
        private static readonly Color InnerEarPink = new Color(0.95f, 0.62f, 0.65f);
        private static readonly Color SpecularWhite = new Color(1f, 0.99f, 0.97f);
        private static readonly Color Cream = new Color(0.97f, 0.92f, 0.84f);
        private static readonly Color Gold = new Color(0.96f, 0.75f, 0.22f);

        public ZodiacCharacter3DBuilder()
        {
            _litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (_litShader == null) _litShader = Shader.Find("Standard");
            _plushShader = Shader.Find("GheTenLua/PlushVelvetFur");
            if (_plushShader == null)
            {
                Material m = Resources.Load<Material>("GheTenLuaShaders/GheTenLua_PlushVelvetFur");
                if (m != null) _plushShader = m.shader;
            }
        }

        public GameObject BuildCharacter(int zodiacId, Transform parent = null)
        {
            int id = ZodiacCharacterCatalog.Normalize(zodiacId);
            GameObject root = new GameObject($"Zodiac_{id:00}_{ZodiacCharacterCatalog.Name(id)}");
            if (parent != null) root.transform.SetParent(parent, false);

            switch (id)
            {
                case 0: BuildRatTy(root.transform); break;
                case 1: BuildBuffaloSuu(root.transform); break;
                case 2: BuildTigerDan(root.transform); break;
                case 3: BuildCatMao(root.transform); break;
                case 4: BuildDragonThin(root.transform); break;
                case 5: BuildSnakeTy(root.transform); break;
                case 6: BuildHorseNgo(root.transform); break;
                case 7: BuildGoatMui(root.transform); break;
                case 8: BuildMonkeyThan(root.transform); break;
                case 9: BuildRoosterDau(root.transform); break;
                case 10: BuildDogTuat(root.transform); break;
                case 11: BuildPigHoi(root.transform); break;
            }

            AssembleArticulatedRig(root.transform);
            return root;
        }

        /// <summary>
        /// Organizes the built zodiac primitives into an articulated plush bone hierarchy
        /// (BodyPivot -> HeadPivot -> EarL/RPivot, ArmL/RPivot + HandMounts, LegL/RPivot, TailPivot)
        /// preserving 100% identical rest transforms while enabling organic breathing, blinking,
        /// spring-physics ear/head follow-through, and expressive full-body card animations!
        /// </summary>
        private static void AssembleArticulatedRig(Transform root)
        {
            var initialChildren = new List<Transform>(root.childCount);
            for (int i = 0; i < root.childCount; i++)
                initialChildren.Add(root.GetChild(i));

            Transform bodyPivot = CreateEmpty(root, "BodyPivot", new Vector3(0f, 0.34f, 0f), Quaternion.identity);
            Transform headPivot = CreateEmpty(bodyPivot, "HeadPivot", new Vector3(0f, 0.54f, 0.02f), Quaternion.identity);
            Transform armLPivot = CreateEmpty(bodyPivot, "ArmLPivot", new Vector3(-0.34f, 0.32f, 0.06f), Quaternion.identity);
            Transform armRPivot = CreateEmpty(bodyPivot, "ArmRPivot", new Vector3(0.34f, 0.32f, 0.06f), Quaternion.identity);
            Transform legLPivot = CreateEmpty(bodyPivot, "LegLPivot", new Vector3(-0.21f, -0.12f, 0.14f), Quaternion.identity);
            Transform legRPivot = CreateEmpty(bodyPivot, "LegRPivot", new Vector3(0.21f, -0.12f, 0.14f), Quaternion.identity);
            Transform tailPivot = CreateEmpty(bodyPivot, "TailPivot", new Vector3(0f, 0.00f, -0.34f), Quaternion.identity);

            Transform earLPivot = null;
            Transform earRPivot = null;
            Transform eyeL = null;
            Transform eyeR = null;

            foreach (Transform ch in initialChildren)
            {
                if (ch == null) continue;
                string n = ch.name;

                // Keep Snake's bottom coil planted solidly on the chair seat
                if (n == "CoilBottom") continue;

                // Ears get dedicated pivots right at their attachment base for plush spring flop!
                if (n == "EarL")
                {
                    Vector3 basePos = Vector3.Lerp(new Vector3(0f, 1.24f, 0f), ch.localPosition, 0.72f);
                    earLPivot = CreateEmpty(headPivot, "EarLPivot", headPivot.InverseTransformPoint(root.TransformPoint(basePos)), Quaternion.identity);
                    ch.SetParent(earLPivot, true);
                    continue;
                }
                if (n == "EarR")
                {
                    Vector3 basePos = Vector3.Lerp(new Vector3(0f, 1.24f, 0f), ch.localPosition, 0.72f);
                    earRPivot = CreateEmpty(headPivot, "EarRPivot", headPivot.InverseTransformPoint(root.TransformPoint(basePos)), Quaternion.identity);
                    ch.SetParent(earRPivot, true);
                    continue;
                }

                // Eyes cached for organic blinking & emotional expressions
                if (n == "EyeL") eyeL = ch;
                else if (n == "EyeR") eyeR = ch;

                // Arms & wings
                if (n == "ArmL" || n == "HandL" || n == "WingL")
                {
                    ch.SetParent(armLPivot, true);
                    continue;
                }
                if (n == "ArmR" || n == "HandR" || n == "WingR")
                {
                    ch.SetParent(armRPivot, true);
                    continue;
                }

                // Legs & paws
                if (n == "LegL" || n == "PawL" || n == "PawPadL")
                {
                    ch.SetParent(legLPivot, true);
                    continue;
                }
                if (n == "LegR" || n == "PawR" || n == "PawPadR")
                {
                    ch.SetParent(legRPivot, true);
                    continue;
                }

                // Tails
                if (n.StartsWith("Tail", StringComparison.Ordinal) || n == "Pigtail")
                {
                    ch.SetParent(tailPivot, true);
                    continue;
                }

                // Head & facial features / headgear / horns / manes (check names first so AddTube meshes at local (0,0,0) classify correctly!)
                if (IsHeadPartName(n) || ch.localPosition.y >= 0.89f)
                {
                    ch.SetParent(headPivot, true);
                    continue;
                }

                // Everything else (Body, Belly, ChestFluff, HipFluff, Collar, Scarf, BowTie, Bell, Tag, ShoulderWool, BellyScale, CoilMid...)
                ch.SetParent(bodyPivot, true);
            }

            // Create hand mount sockets at plush paw tips so held props (fan, phone, bowl, gauntlet, umbrella) follow arm motion naturally!
            Transform leftHandMount = CreateEmpty(armLPivot, "LeftHandMount", new Vector3(-0.10f, -0.22f, 0.28f), Quaternion.identity);
            Transform rightHandMount = CreateEmpty(armRPivot, "RightHandMount", new Vector3(0.10f, -0.22f, 0.28f), Quaternion.identity);

            ZodiacPlushAnimator anim = root.gameObject.AddComponent<ZodiacPlushAnimator>();
            anim.BodyPivot = bodyPivot;
            anim.HeadPivot = headPivot;
            anim.EarLPivot = earLPivot;
            anim.EarRPivot = earRPivot;
            anim.ArmLPivot = armLPivot;
            anim.ArmRPivot = armRPivot;
            anim.LegLPivot = legLPivot;
            anim.LegRPivot = legRPivot;
            anim.TailPivot = tailPivot;
            anim.EyeL = eyeL;
            anim.EyeR = eyeR;
            anim.LeftHandMount = leftHandMount;
            anim.RightHandMount = rightHandMount;
            anim.InitializeRig();
        }

        private static bool IsHeadPartName(string n)
        {
            return n == "Head" || n == "Muzzle" || n == "Nose" || n == "NoseRing" || n == "Snout" ||
                   n == "Nostril" || n == "Chin" || n == "Smile" || n == "Tongue" || n == "BeakTop" ||
                   n == "Goatee" || n == "FaceBrow" || n == "FaceJaw" || n == "Blaze" ||
                   n == "EyeL" || n == "EyeR" || n == "CheekL" || n == "CheekR" ||
                   n == "LensL" || n == "LensR" || n == "Bridge" || n == "Beret" || n == "BackwardsCap" ||
                   n == "Headband" || n == "BandKnot" || n == "TabbyStripe" || n == "LeafStem" ||
                   n == "LeafL" || n == "LeafR" ||
                   n.StartsWith("CheekTuft", StringComparison.Ordinal) ||
                   n.StartsWith("CrownFluff", StringComparison.Ordinal) ||
                   n.StartsWith("Whisker", StringComparison.Ordinal) ||
                   n.StartsWith("Wang", StringComparison.Ordinal) ||
                   n.StartsWith("CheekStripe", StringComparison.Ordinal) ||
                   n.StartsWith("BandTail", StringComparison.Ordinal) ||
                   n.StartsWith("Horn", StringComparison.Ordinal) ||
                   n.StartsWith("DragonHorn", StringComparison.Ordinal) ||
                   n.StartsWith("GoatHorn", StringComparison.Ordinal) ||
                   n.StartsWith("Crest", StringComparison.Ordinal) ||
                   n.StartsWith("Mane", StringComparison.Ordinal) ||
                   n.StartsWith("Hair", StringComparison.Ordinal) ||
                   n.StartsWith("Comb", StringComparison.Ordinal) ||
                   n.StartsWith("Wattle", StringComparison.Ordinal);
        }

        public void Dispose()
        {
            foreach (Material mat in _materials.Values)
                SafeDestroy(mat);
            _materials.Clear();

            foreach (Mesh mesh in _ownedMeshes)
                SafeDestroy(mesh);
            _ownedMeshes.Clear();
            _coneMesh = null;
            _roundedConeMesh = null;
            _plushSphereMesh = null;
            _extraFluffyMesh = null;
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        // ============================================================
        // 0. TÝ — CHUỘT (Tý Tí Hon)
        // ============================================================
        private void BuildRatTy(Transform root)
        {
            Color body = new Color(0.56f, 0.64f, 0.72f);
            Color shade = new Color(0.45f, 0.52f, 0.60f);
            Color beret = new Color(0.78f, 0.24f, 0.28f);

            BuildSeatedBody(root, body, Cream, shade);
            BuildNeckTrim(root, new Color(0.95f, 0.80f, 0.34f), 0.36f);
            BuildHead(root, body, 1.23f, new Vector3(0.98f, 0.88f, 0.84f));

            // Big round iconic mouse ears
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = CreateEmpty(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.44f, 1.62f, -0.02f), Quaternion.Euler(0f, s * 10f, s * -12f));
                AddSphere(ear, "Outer", Vector3.zero, new Vector3(0.46f, 0.46f, 0.14f), body, 0.24f);
                AddSphere(ear, "Inner", new Vector3(0f, 0f, 0.045f), new Vector3(0.30f, 0.30f, 0.08f), InnerEarPink, 0.2f);
            }

            // Soft cream cheek/snout mask + pointed cute mouse nose
            AddSphere(root, "Muzzle", new Vector3(0f, 1.12f, 0.39f), new Vector3(0.44f, 0.30f, 0.28f), Cream, 0.2f);
            AddSphere(root, "Nose", new Vector3(0f, 1.17f, 0.53f), new Vector3(0.11f, 0.085f, 0.09f), new Color(0.92f, 0.46f, 0.52f), 0.65f);
            AddWhiskers(root, new Vector3(0f, 1.13f, 0.48f), 0.23f, 0.20f, new Color(0.24f, 0.24f, 0.30f));

            AddEyes(root, 1.27f, 0.19f, 0.38f, 0.145f);
            AddCheeks(root, 1.14f, 0.28f, 0.35f, 0.15f);
            AddSmile(root, 1.07f, 0.49f, 0.11f, new Color(0.26f, 0.20f, 0.24f));

            // Cute tilted beret hat
            Transform hat = CreateEmpty(root, "Beret", new Vector3(0.10f, 1.65f, 0.02f), Quaternion.Euler(-6f, 10f, -18f));
            AddSphere(hat, "Cap", Vector3.zero, new Vector3(0.68f, 0.22f, 0.62f), beret, 0.14f);
            AddCylinder(hat, "Stem", new Vector3(0f, 0.12f, 0f), new Vector3(0.055f, 0.07f, 0.055f), beret, 0.14f);

            // Thin curved tail
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.34f, -0.34f),
                new Vector3(0.08f, 0.28f, -0.58f),
                new Vector3(0.24f, 0.40f, -0.72f),
                new Vector3(0.32f, 0.60f, -0.62f)
            }, new[] { 0.065f, 0.055f, 0.042f, 0.028f }, InnerEarPink, 0.25f);
        }

        // ============================================================
        // 1. SỬU — TRÂU (Sửu Chăm Chỉ)
        // ============================================================
        private void BuildBuffaloSuu(Transform root)
        {
            Color body = new Color(0.39f, 0.34f, 0.31f);
            Color shade = new Color(0.30f, 0.26f, 0.24f);
            Color muzzle = new Color(0.76f, 0.63f, 0.54f);
            Color hornColor = new Color(0.22f, 0.20f, 0.20f);
            Color scarf = new Color(0.86f, 0.64f, 0.18f);

            BuildSeatedBody(root, body, new Color(0.58f, 0.50f, 0.45f), shade);
            BuildHead(root, body, 1.24f, new Vector3(1.06f, 0.90f, 0.88f));

            // Wide curved buffalo horns
            for (int s = -1; s <= 1; s += 2)
            {
                AddTube(root, s < 0 ? "HornL" : "HornR", new[]
                {
                    new Vector3(s * 0.34f, 1.54f, 0.02f),
                    new Vector3(s * 0.62f, 1.62f, 0.06f),
                    new Vector3(s * 0.72f, 1.80f, 0.10f),
                    new Vector3(s * 0.56f, 1.94f, 0.12f)
                }, new[] { 0.11f, 0.092f, 0.065f, 0.025f }, hornColor, 0.5f);

                // Side folded buffalo ears
                AddSphere(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.53f, 1.38f, -0.02f), new Vector3(0.30f, 0.16f, 0.14f), shade, 0.22f,
                    Quaternion.Euler(0f, 0f, s * 18f));
            }

            // Broad gentle snout + nostrils + gold nose ring
            AddSphere(root, "Muzzle", new Vector3(0f, 1.07f, 0.40f), new Vector3(0.62f, 0.34f, 0.28f), muzzle, 0.22f);
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, "Nostril", new Vector3(s * 0.14f, 1.11f, 0.525f), new Vector3(0.085f, 0.06f, 0.05f), new Color(0.20f, 0.15f, 0.15f), 0.3f);

            // Shiny gold nose ring
            AddTorus(root, "NoseRing", new Vector3(0f, 1.00f, 0.53f), Quaternion.Euler(78f, 0f, 0f), 0.085f, 0.022f, Gold, 0.85f);

            AddEyes(root, 1.31f, 0.22f, 0.40f, 0.14f);
            AddCheeks(root, 1.16f, 0.34f, 0.35f, 0.14f);

            // Cozy neck scarf + fluttering ends
            AddTorus(root, "Scarf", new Vector3(0f, 0.84f, 0.02f), Quaternion.identity, 0.32f, 0.095f, scarf, 0.16f);
            AddBox(root, "ScarfEnd1", new Vector3(0.18f, 0.67f, 0.36f), new Vector3(0.15f, 0.30f, 0.06f), scarf, 0.16f,
                Quaternion.Euler(-14f, 0f, 12f));
            AddBox(root, "ScarfEnd2", new Vector3(0.27f, 0.70f, 0.32f), new Vector3(0.13f, 0.24f, 0.055f), new Color(0.72f, 0.50f, 0.12f), 0.16f,
                Quaternion.Euler(-18f, 15f, 24f));

            // Tufted tail
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.34f, -0.34f),
                new Vector3(0.06f, 0.30f, -0.56f),
                new Vector3(0.12f, 0.46f, -0.66f)
            }, new[] { 0.055f, 0.042f, 0.032f }, shade, 0.2f);
            AddSphere(root, "TailTuft", new Vector3(0.12f, 0.49f, -0.67f), new Vector3(0.12f, 0.14f, 0.12f), hornColor, 0.18f);
        }

        // ============================================================
        // 2. DẦN — HỔ (Dần Hổ Báo)
        // ============================================================
        private void BuildTigerDan(Transform root)
        {
            Color fur = new Color(0.96f, 0.54f, 0.16f);
            Color shade = new Color(0.82f, 0.41f, 0.12f);
            Color stripe = new Color(0.19f, 0.12f, 0.09f);
            Color bandRed = new Color(0.86f, 0.18f, 0.20f);

            BuildSeatedBody(root, fur, Cream, shade);
            BuildHead(root, fur, 1.24f, new Vector3(1.04f, 0.92f, 0.88f));

            // Rounded tiger ears
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = CreateEmpty(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.37f, 1.63f, 0.0f), Quaternion.Euler(0f, 0f, s * -22f));
                AddSphere(ear, "Outer", Vector3.zero, new Vector3(0.32f, 0.30f, 0.18f), fur, 0.24f);
                AddSphere(ear, "Rim", new Vector3(0f, 0.04f, -0.02f), new Vector3(0.28f, 0.26f, 0.15f), stripe, 0.24f);
                AddSphere(ear, "Inner", new Vector3(0f, -0.01f, 0.055f), new Vector3(0.18f, 0.17f, 0.08f), Cream, 0.2f);
            }

            // Iconic 王 forehead mark
            AddBox(root, "WangV", new Vector3(0f, 1.49f, 0.40f), new Vector3(0.036f, 0.16f, 0.03f), stripe, 0.2f, Quaternion.Euler(-16f, 0f, 0f));
            AddBox(root, "WangTop", new Vector3(0f, 1.56f, 0.38f), new Vector3(0.20f, 0.032f, 0.03f), stripe, 0.2f, Quaternion.Euler(-20f, 0f, 0f));
            AddBox(root, "WangMid", new Vector3(0f, 1.49f, 0.405f), new Vector3(0.15f, 0.032f, 0.03f), stripe, 0.2f, Quaternion.Euler(-16f, 0f, 0f));
            AddBox(root, "WangBot", new Vector3(0f, 1.42f, 0.42f), new Vector3(0.22f, 0.032f, 0.03f), stripe, 0.2f, Quaternion.Euler(-12f, 0f, 0f));

            // Cheek stripes
            for (int s = -1; s <= 1; s += 2)
            {
                AddBox(root, "CheekStripe1", new Vector3(s * 0.43f, 1.24f, 0.27f), new Vector3(0.16f, 0.038f, 0.04f), stripe, 0.2f,
                    Quaternion.Euler(0f, s * 38f, s * -10f));
                AddBox(root, "CheekStripe2", new Vector3(s * 0.44f, 1.15f, 0.25f), new Vector3(0.14f, 0.038f, 0.04f), stripe, 0.2f,
                    Quaternion.Euler(0f, s * 42f, s * 8f));
            }

            // Red ninja headband with knot + ribbons in back
            AddTorus(root, "Headband", new Vector3(0f, 1.54f, 0.0f), Quaternion.Euler(-8f, 0f, 0f), 0.415f, 0.046f, bandRed, 0.16f);
            AddSphere(root, "BandKnot", new Vector3(0f, 1.51f, -0.44f), new Vector3(0.12f, 0.10f, 0.10f), bandRed, 0.16f);
            AddBox(root, "BandTailL", new Vector3(-0.08f, 1.42f, -0.57f), new Vector3(0.085f, 0.28f, 0.03f), bandRed, 0.16f, Quaternion.Euler(34f, 12f, 20f));
            AddBox(root, "BandTailR", new Vector3(0.08f, 1.43f, -0.58f), new Vector3(0.085f, 0.24f, 0.03f), bandRed, 0.16f, Quaternion.Euler(40f, -12f, -18f));

            // Muzzle & nose
            AddSphere(root, "Muzzle", new Vector3(0f, 1.11f, 0.41f), new Vector3(0.46f, 0.30f, 0.24f), Cream, 0.2f);
            AddSphere(root, "Nose", new Vector3(0f, 1.17f, 0.525f), new Vector3(0.12f, 0.085f, 0.07f), stripe, 0.65f);
            AddEyes(root, 1.28f, 0.21f, 0.40f, 0.145f);
            AddCheeks(root, 1.14f, 0.31f, 0.35f, 0.135f);
            AddSmile(root, 1.07f, 0.50f, 0.12f, stripe);

            // Tiger tail
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.32f, -0.34f),
                new Vector3(0.10f, 0.32f, -0.60f),
                new Vector3(0.24f, 0.54f, -0.72f),
                new Vector3(0.22f, 0.78f, -0.66f)
            }, new[] { 0.095f, 0.09f, 0.08f, 0.065f }, fur, 0.24f);
            AddSphere(root, "TailTip", new Vector3(0.22f, 0.80f, -0.655f), new Vector3(0.13f, 0.14f, 0.13f), stripe, 0.2f);
        }

        // ============================================================
        // 3. MÃO — MÈO (Mão Mướp)
        // ============================================================
        private void BuildCatMao(Transform root)
        {
            Color fur = new Color(0.95f, 0.66f, 0.30f);
            Color shade = new Color(0.80f, 0.50f, 0.20f);
            Color stripe = new Color(0.55f, 0.31f, 0.12f);
            Color collar = new Color(0.86f, 0.22f, 0.24f);

            BuildSeatedBody(root, fur, Cream, shade);
            BuildHead(root, fur, 1.23f, new Vector3(1.02f, 0.90f, 0.86f));

            // Pointed perky cat ears
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = CreateEmpty(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.34f, 1.56f, 0.02f), Quaternion.Euler(0f, 0f, s * -18f));
                AddCone(ear, "Outer", Vector3.zero, new Vector3(0.34f, 0.42f, 0.24f), fur, true);
                AddCone(ear, "Inner", new Vector3(0f, 0.04f, 0.055f), new Vector3(0.19f, 0.28f, 0.12f), InnerEarPink, true);
            }

            // Tabby stripes on forehead
            for (int i = -1; i <= 1; i++)
                AddBox(root, "TabbyStripe", new Vector3(i * 0.11f, 1.54f, 0.35f),
                    new Vector3(0.045f, i == 0 ? 0.16f : 0.12f, 0.04f), stripe, 0.2f, Quaternion.Euler(-24f, i * 10f, i * -8f));

            AddSphere(root, "Muzzle", new Vector3(0f, 1.11f, 0.39f), new Vector3(0.44f, 0.29f, 0.24f), Cream, 0.2f);
            AddSphere(root, "Nose", new Vector3(0f, 1.17f, 0.51f), new Vector3(0.105f, 0.075f, 0.07f), new Color(0.92f, 0.44f, 0.50f), 0.65f);
            AddWhiskers(root, new Vector3(0f, 1.12f, 0.46f), 0.25f, 0.24f, new Color(0.30f, 0.20f, 0.15f));
            AddEyes(root, 1.27f, 0.20f, 0.39f, 0.15f);
            AddCheeks(root, 1.14f, 0.30f, 0.34f, 0.145f);
            AddSmile(root, 1.07f, 0.49f, 0.10f, stripe);

            // Red collar + shiny gold bell
            AddTorus(root, "Collar", new Vector3(0f, 0.85f, 0.03f), Quaternion.identity, 0.31f, 0.06f, collar, 0.25f);
            AddSphere(root, "Bell", new Vector3(0f, 0.77f, 0.36f), new Vector3(0.14f, 0.14f, 0.14f), Gold, 0.88f);
            AddSphere(root, "BellDot", new Vector3(0f, 0.75f, 0.425f), new Vector3(0.045f, 0.045f, 0.025f), new Color(0.28f, 0.20f, 0.08f), 0.3f);

            // Curving cat tail
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.32f, -0.34f),
                new Vector3(-0.08f, 0.36f, -0.58f),
                new Vector3(-0.18f, 0.62f, -0.68f),
                new Vector3(-0.10f, 0.86f, -0.58f)
            }, new[] { 0.085f, 0.078f, 0.072f, 0.058f }, fur, 0.24f);
        }

        // ============================================================
        // 4. THÌN — RỒNG (Thìn Nhỏ)
        // ============================================================
        private void BuildDragonThin(Transform root)
        {
            Color scale = new Color(0.16f, 0.72f, 0.62f);
            Color shade = new Color(0.10f, 0.54f, 0.48f);
            Color belly = new Color(0.96f, 0.86f, 0.52f);
            Color mane = new Color(0.92f, 0.32f, 0.22f);

            BuildSeatedBody(root, scale, belly, shade);
            BuildHead(root, scale, 1.24f, new Vector3(1.00f, 0.90f, 0.90f));

            // Iconic branched gold dragon horns
            for (int s = -1; s <= 1; s += 2)
            {
                AddTube(root, s < 0 ? "DragonHornL" : "DragonHornR", new[]
                {
                    new Vector3(s * 0.24f, 1.60f, -0.02f),
                    new Vector3(s * 0.36f, 1.84f, -0.10f),
                    new Vector3(s * 0.42f, 2.04f, -0.18f)
                }, new[] { 0.075f, 0.055f, 0.025f }, Gold, 0.6f);
                AddTube(root, "HornBranch", new[]
                {
                    new Vector3(s * 0.34f, 1.82f, -0.09f),
                    new Vector3(s * 0.50f, 1.92f, 0.02f)
                }, new[] { 0.042f, 0.020f }, Gold, 0.6f);

                // Long wavy golden dragon whiskers
                AddTube(root, "Whisker", new[]
                {
                    new Vector3(s * 0.24f, 1.14f, 0.44f),
                    new Vector3(s * 0.44f, 1.06f, 0.46f),
                    new Vector3(s * 0.58f, 1.18f, 0.36f),
                    new Vector3(s * 0.64f, 1.08f, 0.24f)
                }, new[] { 0.032f, 0.026f, 0.020f, 0.012f }, Gold, 0.5f);
            }

            // Red/flame dorsal crest spikes along head top
            for (int i = 0; i < 4; i++)
            {
                float t = i / 3f;
                AddCone(root, "Crest_" + i,
                    new Vector3(0f, Mathf.Lerp(1.66f, 1.24f, t), Mathf.Lerp(0.06f, -0.44f, t)),
                    new Vector3(0.16f, 0.24f - i * 0.02f, 0.16f), mane, true,
                    Quaternion.Euler(Mathf.Lerp(-12f, -68f, t), 0f, 0f));
            }

            // Dragon belly stripes + snout (hug the curved belly cleanly)
            for (int i = 0; i < 3; i++)
                AddSphere(root, "BellyScale_" + i, new Vector3(0f, 0.39f + i * 0.13f, 0.34f - i * 0.015f),
                    new Vector3(0.30f - i * 0.03f, 0.034f, 0.06f), new Color(0.84f, 0.68f, 0.30f), 0.22f);

            AddSphere(root, "Muzzle", new Vector3(0f, 1.12f, 0.42f), new Vector3(0.46f, 0.28f, 0.28f), new Color(0.28f, 0.80f, 0.70f), 0.28f);
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, "Nostril", new Vector3(s * 0.11f, 1.18f, 0.535f), new Vector3(0.065f, 0.055f, 0.045f), shade, 0.3f);

            // Cute red mane ring
            AddTorus(root, "NeckMane", new Vector3(0f, 0.85f, -0.01f), Quaternion.identity, 0.34f, 0.085f, mane, 0.18f);
            AddEyes(root, 1.30f, 0.21f, 0.40f, 0.145f);
            AddCheeks(root, 1.16f, 0.31f, 0.36f, 0.135f);
            AddSmile(root, 1.07f, 0.53f, 0.11f, shade);

            // Tail with gold flame tip
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.30f, -0.34f),
                new Vector3(0.12f, 0.26f, -0.62f),
                new Vector3(0.26f, 0.48f, -0.74f)
            }, new[] { 0.11f, 0.085f, 0.05f }, scale, 0.28f);
            AddCone(root, "TailFlame", new Vector3(0.26f, 0.50f, -0.74f), new Vector3(0.18f, 0.28f, 0.18f), mane, true);
        }

        // ============================================================
        // 5. TỴ — RẮN (Tỵ Lạnh Lùng)
        // ============================================================
        private void BuildSnakeTy(Transform root)
        {
            Color skin = new Color(0.50f, 0.80f, 0.30f);
            Color shade = new Color(0.36f, 0.62f, 0.22f);
            Color belly = new Color(0.95f, 0.94f, 0.64f);
            Color bow = new Color(0.54f, 0.32f, 0.78f);
            Color glassFrame = new Color(0.12f, 0.12f, 0.16f);
            Color glassLens = new Color(0.18f, 0.28f, 0.44f);

            // Adorable coiled chubby snake base!
            AddTorus(root, "CoilBottom", new Vector3(0f, 0.14f, 0f), Quaternion.identity, 0.40f, 0.145f, shade, 0.32f);
            AddTorus(root, "CoilMid", new Vector3(0f, 0.36f, 0f), Quaternion.identity, 0.31f, 0.135f, skin, 0.32f);
            AddCylinder(root, "TorsoNeck", new Vector3(0f, 0.64f, 0.01f), new Vector3(0.46f, 0.30f, 0.44f), skin, 0.32f);
            AddSphere(root, "BellyFront", new Vector3(0f, 0.64f, 0.19f), new Vector3(0.34f, 0.48f, 0.16f), belly, 0.25f);

            // Cute tail tip curling out from the coil
            AddTube(root, "TailTip", new[]
            {
                new Vector3(0.36f, 0.13f, -0.18f),
                new Vector3(0.54f, 0.18f, -0.32f),
                new Vector3(0.58f, 0.34f, -0.26f)
            }, new[] { 0.085f, 0.055f, 0.025f }, skin, 0.32f);

            // Smooth rounded cute snake head
            BuildHead(root, skin, 1.21f, new Vector3(0.98f, 0.80f, 0.88f));
            AddSphere(root, "Chin", new Vector3(0f, 0.98f, 0.22f), new Vector3(0.58f, 0.22f, 0.42f), belly, 0.24f);

            // Cool sunglasses!
            for (int s = -1; s <= 1; s += 2)
            {
                Transform lens = CreateEmpty(root, s < 0 ? "LensL" : "LensR",
                    new Vector3(s * 0.21f, 1.26f, 0.415f), Quaternion.Euler(-4f, s * 14f, 0f));
                AddBox(lens, "Frame", Vector3.zero, new Vector3(0.30f, 0.20f, 0.045f), glassFrame, 0.55f);
                AddBox(lens, "Glass", new Vector3(0f, 0f, 0.015f), new Vector3(0.24f, 0.14f, 0.032f), glassLens, 0.92f);
                AddBox(lens, "Shine", new Vector3(-0.04f, 0.02f, 0.034f), new Vector3(0.05f, 0.12f, 0.01f),
                    new Color(0.86f, 0.94f, 1f), 0.9f, Quaternion.Euler(0f, 0f, -24f));
            }
            AddBox(root, "Bridge", new Vector3(0f, 1.28f, 0.44f), new Vector3(0.16f, 0.038f, 0.04f), glassFrame, 0.55f);

            // Subtle smile + cute tiny forked pink tongue peeking out
            AddSmile(root, 1.09f, 0.44f, 0.11f, shade);
            AddBox(root, "Tongue", new Vector3(0.06f, 1.05f, 0.47f), new Vector3(0.038f, 0.09f, 0.02f),
                new Color(0.96f, 0.36f, 0.46f), 0.45f, Quaternion.Euler(50f, 0f, -15f));

            // Stylish purple bow tie
            BuildBowTie(root, new Vector3(0f, 0.81f, 0.25f), bow);
            AddCheeks(root, 1.13f, 0.32f, 0.34f, 0.12f);
        }

        // ============================================================
        // 6. NGỌ — NGỰA (Ngọ Phóng Khoáng)
        // ============================================================
        private void BuildHorseNgo(Transform root)
        {
            Color coat = new Color(0.68f, 0.40f, 0.22f);
            Color shade = new Color(0.50f, 0.28f, 0.15f);
            Color mane = new Color(0.28f, 0.16f, 0.10f);
            Color scarf = new Color(0.24f, 0.58f, 0.90f);

            BuildSeatedBody(root, coat, Cream, shade);
            BuildHead(root, coat, 1.25f, new Vector3(0.92f, 0.90f, 0.88f));

            // Upright cute horse ears
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = CreateEmpty(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.27f, 1.60f, -0.02f), Quaternion.Euler(4f, 0f, s * -16f));
                AddCone(ear, "Outer", Vector3.zero, new Vector3(0.23f, 0.42f, 0.18f), coat, true);
                AddCone(ear, "Inner", new Vector3(0f, 0.04f, 0.04f), new Vector3(0.12f, 0.26f, 0.09f), InnerEarPink, true);
            }

            // Sweeping spiky horse mane from forehead down neck
            for (int i = 0; i < 6; i++)
            {
                float t = i / 5f;
                AddSphere(root, "Mane_" + i,
                    new Vector3(0f, Mathf.Lerp(1.73f, 0.98f, t), Mathf.Lerp(0.14f, -0.44f, t)),
                    new Vector3(0.24f, 0.30f, 0.28f), mane, 0.18f,
                    Quaternion.Euler(Mathf.Lerp(26f, -35f, t), 0f, 0f));
            }
            // Cream forehead blaze
            AddSphere(root, "Blaze", new Vector3(0f, 1.38f, 0.40f), new Vector3(0.15f, 0.28f, 0.08f), Cream, 0.2f);

            // Slightly elongated adorable snout
            AddSphere(root, "Muzzle", new Vector3(0f, 1.09f, 0.46f), new Vector3(0.46f, 0.30f, 0.38f), Cream, 0.22f);
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, "Nostril", new Vector3(s * 0.11f, 1.13f, 0.625f), new Vector3(0.06f, 0.05f, 0.04f), mane, 0.35f);

            AddEyes(root, 1.30f, 0.22f, 0.38f, 0.14f);
            AddCheeks(root, 1.16f, 0.32f, 0.33f, 0.135f);
            AddSmile(root, 1.04f, 0.61f, 0.10f, mane);

            // Blue fluttering scarf
            AddTorus(root, "Scarf", new Vector3(0f, 0.85f, 0.02f), Quaternion.identity, 0.31f, 0.085f, scarf, 0.18f);
            AddBox(root, "ScarfTail", new Vector3(-0.22f, 0.72f, -0.34f), new Vector3(0.16f, 0.36f, 0.055f), scarf, 0.18f,
                Quaternion.Euler(34f, -20f, -18f));

            // Flowing pony tail
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.34f, -0.34f),
                new Vector3(0f, 0.44f, -0.60f),
                new Vector3(0f, 0.24f, -0.78f),
                new Vector3(0f, 0.12f, -0.72f)
            }, new[] { 0.11f, 0.13f, 0.11f, 0.055f }, mane, 0.2f);
        }

        // ============================================================
        // 7. MÙI — DÊ (Mùi Bông Xù)
        // ============================================================
        private void BuildGoatMui(Transform root)
        {
            Color wool = new Color(0.96f, 0.94f, 0.89f);
            Color skin = new Color(0.90f, 0.81f, 0.74f);
            Color shade = new Color(0.82f, 0.78f, 0.72f);
            Color horn = new Color(0.86f, 0.76f, 0.56f);

            BuildSeatedBody(root, wool, wool, shade);
            // Fluffy wool puffs around shoulders
            for (int i = 0; i < 8; i++)
            {
                float a = (i / 8f) * Mathf.PI * 2f;
                AddSphere(root, "ShoulderWool_" + i,
                    new Vector3(Mathf.Cos(a) * 0.31f, 0.79f, Mathf.Sin(a) * 0.26f),
                    new Vector3(0.24f, 0.20f, 0.22f), wool, 0.12f);
            }

            BuildHead(root, skin, 1.23f, new Vector3(0.96f, 0.88f, 0.84f));

            // Cloud-like wool crown on top of head
            AddSphere(root, "HairC", new Vector3(0f, 1.62f, 0.05f), new Vector3(0.46f, 0.30f, 0.42f), wool, 0.12f);
            AddSphere(root, "HairL", new Vector3(-0.24f, 1.56f, 0.10f), new Vector3(0.32f, 0.24f, 0.30f), wool, 0.12f);
            AddSphere(root, "HairR", new Vector3(0.24f, 1.56f, 0.10f), new Vector3(0.32f, 0.24f, 0.30f), wool, 0.12f);
            AddSphere(root, "HairB", new Vector3(0f, 1.52f, -0.22f), new Vector3(0.42f, 0.28f, 0.28f), wool, 0.12f);

            // Short curved cream goat horns
            for (int s = -1; s <= 1; s += 2)
            {
                AddTube(root, s < 0 ? "GoatHornL" : "GoatHornR", new[]
                {
                    new Vector3(s * 0.22f, 1.66f, -0.02f),
                    new Vector3(s * 0.32f, 1.82f, -0.14f),
                    new Vector3(s * 0.30f, 1.88f, -0.28f)
                }, new[] { 0.075f, 0.058f, 0.026f }, horn, 0.36f);

                // Soft drooping side ears
                AddSphere(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.49f, 1.32f, -0.02f), new Vector3(0.26f, 0.14f, 0.14f), skin, 0.22f,
                    Quaternion.Euler(0f, 0f, s * 32f));
            }

            // Cute soft goatee puff
            AddSphere(root, "Goatee", new Vector3(0f, 0.90f, 0.33f), new Vector3(0.14f, 0.16f, 0.12f), wool, 0.12f);

            AddSphere(root, "Nose", new Vector3(0f, 1.15f, 0.44f), new Vector3(0.11f, 0.08f, 0.07f), new Color(0.84f, 0.56f, 0.58f), 0.5f);
            AddEyes(root, 1.28f, 0.20f, 0.39f, 0.14f);
            AddCheeks(root, 1.15f, 0.30f, 0.34f, 0.15f);
            AddSmile(root, 1.07f, 0.42f, 0.10f, new Color(0.45f, 0.34f, 0.30f));

            // Tiny puffy tail
            AddSphere(root, "Tail", new Vector3(0f, 0.38f, -0.39f), new Vector3(0.20f, 0.20f, 0.20f), wool, 0.12f);
        }

        // ============================================================
        // 8. THÂN — KHỈ (Thân Tinh Nghịch)
        // ============================================================
        private void BuildMonkeyThan(Transform root)
        {
            Color fur = new Color(0.66f, 0.42f, 0.23f);
            Color shade = new Color(0.50f, 0.31f, 0.16f);
            Color peach = new Color(0.98f, 0.80f, 0.62f);
            Color capBlue = new Color(0.24f, 0.60f, 0.92f);

            BuildSeatedBody(root, fur, peach, shade);
            BuildHead(root, fur, 1.23f, new Vector3(0.98f, 0.90f, 0.86f));

            // Heart-shaped peach face mask
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, "FaceBrow", new Vector3(s * 0.17f, 1.32f, 0.32f), new Vector3(0.44f, 0.36f, 0.24f), peach, 0.22f);
            AddSphere(root, "FaceJaw", new Vector3(0f, 1.10f, 0.34f), new Vector3(0.66f, 0.38f, 0.26f), peach, 0.22f);

            // Big protruding round monkey ears
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = CreateEmpty(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.52f, 1.24f, -0.02f), Quaternion.Euler(0f, s * -12f, 0f));
                AddSphere(ear, "Outer", Vector3.zero, new Vector3(0.32f, 0.34f, 0.13f), fur, 0.24f);
                AddSphere(ear, "Inner", new Vector3(0f, 0f, 0.04f), new Vector3(0.21f, 0.23f, 0.08f), peach, 0.22f);
            }

            // Backwards sky-blue baseball cap!
            Transform cap = CreateEmpty(root, "BackwardsCap", new Vector3(0f, 1.56f, -0.02f), Quaternion.Euler(10f, 0f, 0f));
            AddSphere(cap, "Dome", Vector3.zero, new Vector3(0.84f, 0.42f, 0.78f), capBlue, 0.2f);
            AddBox(cap, "BrimBack", new Vector3(0f, -0.05f, -0.46f), new Vector3(0.56f, 0.055f, 0.34f), capBlue, 0.2f,
                Quaternion.Euler(12f, 0f, 0f));
            AddSphere(cap, "TopButton", new Vector3(0f, 0.195f, 0f), new Vector3(0.085f, 0.055f, 0.085f), Color.white, 0.25f);

            AddSphere(root, "Nose", new Vector3(0f, 1.19f, 0.48f), new Vector3(0.11f, 0.075f, 0.07f), shade, 0.4f);
            AddEyes(root, 1.30f, 0.18f, 0.43f, 0.14f);
            AddCheeks(root, 1.16f, 0.29f, 0.39f, 0.14f);
            AddSmile(root, 1.07f, 0.47f, 0.15f, new Color(0.32f, 0.16f, 0.10f));

            // Playful long curling monkey tail
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.30f, -0.34f),
                new Vector3(0.18f, 0.32f, -0.62f),
                new Vector3(0.36f, 0.62f, -0.68f),
                new Vector3(0.28f, 0.90f, -0.58f),
                new Vector3(0.16f, 0.84f, -0.50f)
            }, new[] { 0.075f, 0.065f, 0.055f, 0.048f, 0.040f }, fur, 0.24f);
        }

        // ============================================================
        // 9. DẬU — GÀ (Dậu Sáng Sớm)
        // ============================================================
        private void BuildRoosterDau(Transform root)
        {
            Color feather = new Color(0.98f, 0.96f, 0.90f);
            Color shade = new Color(0.86f, 0.82f, 0.74f);
            Color combRed = new Color(0.92f, 0.22f, 0.22f);
            Color beakGold = new Color(0.98f, 0.72f, 0.16f);
            Color bowTeal = new Color(0.18f, 0.68f, 0.68f);

            BuildSeatedBody(root, feather, feather, shade);
            // Tiny wing tufts replacing arms look extra bird-like
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, s < 0 ? "WingL" : "WingR",
                    new Vector3(s * 0.45f, 0.56f, 0.02f), new Vector3(0.18f, 0.38f, 0.30f), shade, 0.2f,
                    Quaternion.Euler(14f, 0f, s * 18f));

            BuildHead(root, feather, 1.24f, new Vector3(0.94f, 0.90f, 0.88f));

            // Iconic 3-lobe bright red comb on crown
            AddSphere(root, "CombF", new Vector3(0f, 1.72f, 0.14f), new Vector3(0.15f, 0.26f, 0.20f), combRed, 0.3f, Quaternion.Euler(18f, 0f, 0f));
            AddSphere(root, "CombM", new Vector3(0f, 1.76f, 0.0f), new Vector3(0.16f, 0.32f, 0.22f), combRed, 0.3f);
            AddSphere(root, "CombB", new Vector3(0f, 1.70f, -0.15f), new Vector3(0.14f, 0.24f, 0.18f), combRed, 0.3f, Quaternion.Euler(-18f, 0f, 0f));

            // Cute golden beak + tiny red wattle
            AddCone(root, "BeakTop", new Vector3(0f, 1.15f, 0.42f), new Vector3(0.24f, 0.26f, 0.20f), beakGold, true,
                Quaternion.Euler(86f, 0f, 0f));
            AddSphere(root, "WattleL", new Vector3(-0.055f, 1.04f, 0.45f), new Vector3(0.085f, 0.12f, 0.08f), combRed, 0.3f);
            AddSphere(root, "WattleR", new Vector3(0.055f, 1.04f, 0.45f), new Vector3(0.085f, 0.12f, 0.08f), combRed, 0.3f);

            AddEyes(root, 1.29f, 0.22f, 0.39f, 0.14f);
            AddCheeks(root, 1.16f, 0.31f, 0.34f, 0.135f);
            BuildBowTie(root, new Vector3(0f, 0.82f, 0.29f), bowTeal);

            // Plump colorful tail feathers
            AddSphere(root, "TailF1", new Vector3(0f, 0.46f, -0.44f), new Vector3(0.18f, 0.34f, 0.22f), combRed, 0.22f, Quaternion.Euler(-28f, 0f, 0f));
            AddSphere(root, "TailF2", new Vector3(-0.14f, 0.42f, -0.42f), new Vector3(0.16f, 0.28f, 0.18f), beakGold, 0.22f, Quaternion.Euler(-30f, -18f, 14f));
            AddSphere(root, "TailF3", new Vector3(0.14f, 0.42f, -0.42f), new Vector3(0.16f, 0.28f, 0.18f), bowTeal, 0.22f, Quaternion.Euler(-30f, 18f, -14f));
        }

        // ============================================================
        // 10. TUẤT — CHÓ (Tuất Trung Thành)
        // ============================================================
        private void BuildDogTuat(Transform root)
        {
            Color fur = new Color(0.92f, 0.72f, 0.36f);
            Color shade = new Color(0.76f, 0.56f, 0.24f);
            Color earCol = new Color(0.68f, 0.45f, 0.20f);
            Color collar = new Color(0.22f, 0.68f, 0.40f);

            BuildSeatedBody(root, fur, Cream, shade);
            BuildHead(root, fur, 1.24f, new Vector3(1.00f, 0.90f, 0.88f));

            // Soft floppy drooping dog ears
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.49f, 1.26f, -0.02f), new Vector3(0.24f, 0.52f, 0.22f), earCol, 0.22f,
                    Quaternion.Euler(6f, 0f, s * 16f));

            // Rounded puppy muzzle + dark button nose + happy tongue!
            AddSphere(root, "Muzzle", new Vector3(0f, 1.11f, 0.42f), new Vector3(0.46f, 0.32f, 0.28f), Cream, 0.22f);
            AddSphere(root, "Nose", new Vector3(0f, 1.18f, 0.55f), new Vector3(0.13f, 0.10f, 0.08f), EyeDark, 0.78f);
            AddSphere(root, "Tongue", new Vector3(0f, 0.99f, 0.50f), new Vector3(0.12f, 0.16f, 0.055f), new Color(0.98f, 0.44f, 0.52f), 0.45f,
                Quaternion.Euler(-22f, 0f, 0f));

            AddEyes(root, 1.30f, 0.21f, 0.40f, 0.145f);
            AddCheeks(root, 1.15f, 0.31f, 0.35f, 0.14f);
            AddSmile(root, 1.07f, 0.51f, 0.12f, new Color(0.30f, 0.18f, 0.10f));

            // Green collar + gold bone/round tag
            AddTorus(root, "Collar", new Vector3(0f, 0.85f, 0.03f), Quaternion.identity, 0.31f, 0.06f, collar, 0.25f);
            AddCylinder(root, "Tag", new Vector3(0f, 0.76f, 0.36f), new Vector3(0.12f, 0.025f, 0.12f), Gold, 0.82f,
                Quaternion.Euler(90f, 0f, 0f));

            // Happy wagging tail
            AddTube(root, "Tail", new[]
            {
                new Vector3(0f, 0.34f, -0.34f),
                new Vector3(0.14f, 0.52f, -0.56f),
                new Vector3(0.24f, 0.76f, -0.52f)
            }, new[] { 0.095f, 0.085f, 0.06f }, fur, 0.24f);
        }

        // ============================================================
        // 11. HỢI — HEO (Hợi Mũm Mĩm)
        // ============================================================
        private void BuildPigHoi(Transform root)
        {
            Color pink = new Color(0.99f, 0.70f, 0.74f);
            Color shade = new Color(0.88f, 0.54f, 0.60f);
            Color snout = new Color(0.96f, 0.56f, 0.64f);
            Color leaf = new Color(0.32f, 0.78f, 0.36f);

            BuildSeatedBody(root, pink, new Color(1f, 0.84f, 0.86f), shade, 1.08f);
            BuildHead(root, pink, 1.22f, new Vector3(1.06f, 0.94f, 0.90f));

            // Cute folded pig ears
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = CreateEmpty(root, s < 0 ? "EarL" : "EarR",
                    new Vector3(s * 0.38f, 1.59f, 0.06f), Quaternion.Euler(28f, s * -16f, s * -28f));
                AddCone(ear, "Outer", Vector3.zero, new Vector3(0.34f, 0.36f, 0.20f), pink, true);
                AddCone(ear, "Inner", new Vector3(0f, 0.03f, 0.045f), new Vector3(0.18f, 0.22f, 0.10f), snout, true);
            }

            // Big adorable oval pig snout + two crisp nostrils
            AddSphere(root, "Snout", new Vector3(0f, 1.13f, 0.44f), new Vector3(0.42f, 0.28f, 0.22f), snout, 0.35f);
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, "Nostril", new Vector3(s * 0.095f, 1.13f, 0.545f), new Vector3(0.065f, 0.10f, 0.04f), new Color(0.46f, 0.20f, 0.26f), 0.3f);

            // Cute green sprout leaf clip on crown!
            AddCylinder(root, "LeafStem", new Vector3(0.02f, 1.72f, 0.02f), new Vector3(0.032f, 0.08f, 0.032f), new Color(0.24f, 0.58f, 0.26f), 0.2f);
            AddSphere(root, "LeafL", new Vector3(-0.08f, 1.81f, 0.03f), new Vector3(0.20f, 0.065f, 0.12f), leaf, 0.32f, Quaternion.Euler(0f, 12f, 28f));
            AddSphere(root, "LeafR", new Vector3(0.12f, 1.80f, 0.02f), new Vector3(0.18f, 0.06f, 0.11f), leaf, 0.32f, Quaternion.Euler(0f, -12f, -22f));

            AddEyes(root, 1.30f, 0.22f, 0.41f, 0.14f);
            AddCheeks(root, 1.17f, 0.36f, 0.34f, 0.16f);
            AddSmile(root, 1.00f, 0.44f, 0.10f, new Color(0.62f, 0.28f, 0.36f));

            // Curly pigtail
            AddTube(root, "Pigtail", new[]
            {
                new Vector3(0f, 0.34f, -0.38f),
                new Vector3(0.12f, 0.40f, -0.56f),
                new Vector3(0.02f, 0.52f, -0.60f),
                new Vector3(-0.08f, 0.46f, -0.52f),
                new Vector3(0.02f, 0.40f, -0.50f)
            }, new[] { 0.055f, 0.048f, 0.042f, 0.038f, 0.030f }, snout, 0.3f);
        }

        // ============================================================
        // SHARED CHIBI PARTS
        // ============================================================
        private void BuildSeatedBody(Transform root, Color bodyColor, Color bellyColor, Color pawColor, float widthScale = 1f)
        {
            // Plump fluffy plush seated torso
            AddPlushBall(root, "Body", new Vector3(0f, 0.52f, 0f),
                new Vector3(0.80f * widthScale, 0.80f, 0.72f * widthScale), bodyColor, extraFluffy: false);
            // Cloud-soft plush belly patch + subtle chest fur ruff!
            AddPlushBall(root, "Belly", new Vector3(0f, 0.50f, 0.25f * widthScale),
                new Vector3(0.50f * widthScale, 0.52f, 0.26f), bellyColor, extraFluffy: true);
            for (int i = -2; i <= 2; i++)
            {
                float x = i * 0.11f * widthScale;
                float z = 0.28f * widthScale - Mathf.Abs(i) * 0.032f;
                AddPlushBall(root, "ChestFluff_" + (i + 2), new Vector3(x, 0.78f - Mathf.Abs(i) * 0.018f, z),
                    new Vector3(0.18f, 0.17f, 0.15f), bellyColor, extraFluffy: true);
            }
            // Fluffy hip/shoulder puffs for extra-huggable plush silhouette!
            for (int s = -1; s <= 1; s += 2)
            {
                AddPlushBall(root, s < 0 ? "HipFluffL" : "HipFluffR",
                    new Vector3(s * 0.36f * widthScale, 0.30f, -0.02f),
                    new Vector3(0.26f, 0.24f, 0.26f), bodyColor, extraFluffy: true);
                AddPlushBall(root, s < 0 ? "LegL" : "LegR",
                    new Vector3(s * 0.21f * widthScale, 0.16f, 0.24f),
                    new Vector3(0.26f, 0.26f, 0.38f), bodyColor, extraFluffy: false);
                AddPlushBall(root, s < 0 ? "PawL" : "PawR",
                    new Vector3(s * 0.21f * widthScale, 0.13f, 0.39f),
                    new Vector3(0.23f, 0.20f, 0.16f), pawColor, extraFluffy: false);
                // Adorable soft pink plush toe-bean pad on bottom-front of paws!
                AddSphere(root, s < 0 ? "PawPadL" : "PawPadR",
                    new Vector3(s * 0.21f * widthScale, 0.125f, 0.455f),
                    new Vector3(0.11f, 0.095f, 0.045f), InnerEarPink, 0.22f);
                // Stubby fluffy arms resting forward (ready to hold cards / grip chair!)
                AddPlushBall(root, s < 0 ? "ArmL" : "ArmR",
                    new Vector3(s * 0.40f * widthScale, 0.54f, 0.14f),
                    new Vector3(0.23f, 0.32f, 0.24f), bodyColor, extraFluffy: false,
                    Quaternion.Euler(26f, 0f, s * 20f));
                AddPlushBall(root, s < 0 ? "HandL" : "HandR",
                    new Vector3(s * 0.43f * widthScale, 0.44f, 0.27f),
                    new Vector3(0.18f, 0.17f, 0.18f), pawColor, extraFluffy: false);
            }
        }

        private void BuildNeckTrim(Transform root, Color color, float radius)
        {
            AddTorus(root, "NeckTrim", new Vector3(0f, 0.85f, 0.02f), Quaternion.identity, radius * 0.86f, 0.062f, color, 0.14f);
        }

        private void BuildHead(Transform root, Color headColor, float centerY, Vector3 scale)
        {
            // Fluffy plush sculpted main head
            AddPlushBall(root, "Head", new Vector3(0f, centerY, 0.02f), scale * 1.03f, headColor, extraFluffy: false);

            // Soft fuzzy cheek tufts flanking both sides of the face for unmistakable plush silhouette!
            float cheekX = scale.x * 0.46f;
            for (int s = -1; s <= 1; s += 2)
            {
                AddPlushBall(root, s < 0 ? "CheekTuftL1" : "CheekTuftR1",
                    new Vector3(s * cheekX, centerY - 0.12f, 0.08f),
                    new Vector3(0.24f, 0.20f, 0.22f), headColor, extraFluffy: true,
                    Quaternion.Euler(0f, s * 14f, s * -16f));
                AddPlushBall(root, s < 0 ? "CheekTuftL2" : "CheekTuftR2",
                    new Vector3(s * (cheekX - 0.04f), centerY - 0.22f, 0.14f),
                    new Vector3(0.19f, 0.16f, 0.18f), headColor, extraFluffy: true,
                    Quaternion.Euler(0f, s * 20f, s * -28f));
            }
            // Cute tiny fluffy crown tuft right on top of the head!
            AddPlushBall(root, "CrownFluffA", new Vector3(-0.04f, centerY + scale.y * 0.48f, 0.05f),
                new Vector3(0.22f, 0.18f, 0.20f), headColor, extraFluffy: true, Quaternion.Euler(10f, 0f, 16f));
            AddPlushBall(root, "CrownFluffB", new Vector3(0.06f, centerY + scale.y * 0.47f, 0.02f),
                new Vector3(0.18f, 0.15f, 0.18f), headColor, extraFluffy: true, Quaternion.Euler(-8f, 0f, -18f));
        }

        private void BuildBowTie(Transform root, Vector3 pos, Color color)
        {
            Transform bow = CreateEmpty(root, "BowTie", pos, Quaternion.Euler(-10f, 0f, 0f));
            AddSphere(bow, "Knot", Vector3.zero, new Vector3(0.09f, 0.09f, 0.075f), color, 0.28f);
            AddCone(bow, "WingL", new Vector3(-0.22f, 0f, 0f), new Vector3(0.17f, 0.22f, 0.085f), color, true, Quaternion.Euler(0f, 0f, -90f));
            AddCone(bow, "WingR", new Vector3(0.22f, 0f, 0f), new Vector3(0.17f, 0.22f, 0.085f), color, true, Quaternion.Euler(0f, 0f, 90f));
        }

        private void AddEyes(Transform root, float y, float xOffset, float z, float size)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Transform eye = CreateEmpty(root, s < 0 ? "EyeL" : "EyeR",
                    new Vector3(s * xOffset, y, z), Quaternion.Euler(-4f, s * 14f, 0f));
                AddSphere(eye, "Pupil", Vector3.zero, new Vector3(size, size * 1.18f, size * 0.55f), EyeDark, 0.9f);
                AddSphere(eye, "Catch1", new Vector3(-size * 0.18f, size * 0.24f, size * 0.26f),
                    Vector3.one * (size * 0.36f), SpecularWhite, 0.95f);
                AddSphere(eye, "Catch2", new Vector3(size * 0.20f, -size * 0.16f, size * 0.25f),
                    Vector3.one * (size * 0.18f), SpecularWhite, 0.95f);
            }
        }

        private void AddCheeks(Transform root, float y, float xOffset, float z, float width)
        {
            for (int s = -1; s <= 1; s += 2)
                AddSphere(root, s < 0 ? "CheekL" : "CheekR",
                    new Vector3(s * xOffset, y, z), new Vector3(width, width * 0.56f, 0.06f), CheekPink, 0.18f,
                    Quaternion.Euler(0f, s * 28f, 0f));
        }

        private void AddSmile(Transform root, float y, float z, float halfWidth, Color color)
        {
            AddTube(root, "Smile", new[]
            {
                new Vector3(-halfWidth, y + 0.025f, z - 0.03f),
                new Vector3(0f, y - 0.015f, z + 0.015f),
                new Vector3(halfWidth, y + 0.025f, z - 0.03f)
            }, new[] { 0.020f, 0.022f, 0.020f }, color, 0.3f);
        }

        private void AddWhiskers(Transform root, Vector3 origin, float startX, float length, Color color)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                AddBox(root, "WhiskerU", origin + new Vector3(s * (startX + length * 0.35f), 0.02f, -0.04f),
                    new Vector3(length, 0.016f, 0.016f), color, 0.2f, Quaternion.Euler(0f, s * 18f, s * 8f));
                AddBox(root, "WhiskerD", origin + new Vector3(s * (startX + length * 0.35f), -0.045f, -0.04f),
                    new Vector3(length, 0.016f, 0.016f), color, 0.2f, Quaternion.Euler(0f, s * 18f, s * -10f));
            }
        }

        // ============================================================
        // PRIMITIVE & PROCEDURAL MESH HELPERS
        // ============================================================
        private static Transform CreateEmpty(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            return go.transform;
        }

        private void AddPlushBall(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool extraFluffy, Quaternion? rot = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = extraFluffy ? GetExtraFluffyMesh() : GetPlushSphereMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMaterial(color, extraFluffy ? 0.04f : 0.08f);
        }

        private void AddSphere(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, float smoothness, Quaternion? rot = null)
        {
            // Automatically give soft/fur spheres (smoothness <= 0.34) sculpted plush geometry & velvet fur shading!
            if (smoothness <= 0.34f)
            {
                AddPlushBall(parent, name, pos, scale, color, smoothness <= 0.16f, rot);
                return;
            }
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMaterial(color, smoothness);
            StripCollider(go);
        }

        private void AddBox(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, float smoothness, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMaterial(color, smoothness);
            StripCollider(go);
        }

        private void AddCylinder(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, float smoothness, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMaterial(color, smoothness);
            StripCollider(go);
        }

        private void AddCone(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool rounded, Quaternion? rot = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = rounded ? GetRoundedConeMesh() : GetConeMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMaterial(color, 0.24f);
        }

        private void AddTorus(Transform parent, string name, Vector3 pos, Quaternion rot, float majorRadius, float minorRadius, Color color, float smoothness)
        {
            Mesh mesh = CreateTorusMesh(majorRadius, minorRadius, 24, 12);
            _ownedMeshes.Add(mesh);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMaterial(color, smoothness);
        }

        private void AddTube(Transform parent, string name, Vector3[] points, float[] radii, Color color, float smoothness)
        {
            if (points == null || points.Length < 2) return;
            Mesh mesh = CreateTubeMesh(points, radii, 10, 6);
            _ownedMeshes.Add(mesh);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMaterial(color, smoothness);
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) SafeDestroy(c);
        }

        private Material GetMaterial(Color color, float smoothness)
        {
            bool usePlush = _plushShader != null && smoothness <= 0.34f;
            string key = $"{(usePlush ? "P" : "L")}_{Mathf.RoundToInt(color.r * 255)}_{Mathf.RoundToInt(color.g * 255)}_{Mathf.RoundToInt(color.b * 255)}_{Mathf.RoundToInt(smoothness * 100)}";
            if (_materials.TryGetValue(key, out Material cached) && cached != null) return cached;

            Material mat = new Material(usePlush ? _plushShader : _litShader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", usePlush ? 0.04f : smoothness);
            if (usePlush)
            {
                // Soft warm peach-fuzz backlit rim color + dense cozy micro-fleece fibers!
                Color fuzzCol = Color.Lerp(color, new Color(1f, 0.97f, 0.94f), 0.62f);
                if (mat.HasProperty("_FuzzColor")) mat.SetColor("_FuzzColor", fuzzCol);
                if (mat.HasProperty("_FuzzStrength")) mat.SetFloat("_FuzzStrength", smoothness <= 0.16f ? 0.92f : 0.76f);
                if (mat.HasProperty("_FuzzPower")) mat.SetFloat("_FuzzPower", 1.95f);
                if (mat.HasProperty("_FurScale")) mat.SetFloat("_FurScale", smoothness <= 0.16f ? 38f : 50f);
                if (mat.HasProperty("_FurGrain")) mat.SetFloat("_FurGrain", smoothness <= 0.16f ? 0.15f : 0.11f);
                if (mat.HasProperty("_Wrap")) mat.SetFloat("_Wrap", 0.62f);
            }
            else if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", smoothness > 0.8f ? 0.25f : 0.0f);
            }
            _materials[key] = mat;
            return mat;
        }

        private Mesh GetPlushSphereMesh()
        {
            if (_plushSphereMesh != null) return _plushSphereMesh;
            _plushSphereMesh = CreateFluffySphereMesh(0.036f, 6f, 24, 18, "PlushSphere");
            _ownedMeshes.Add(_plushSphereMesh);
            return _plushSphereMesh;
        }

        private Mesh GetExtraFluffyMesh()
        {
            if (_extraFluffyMesh != null) return _extraFluffyMesh;
            _extraFluffyMesh = CreateFluffySphereMesh(0.072f, 5.2f, 24, 18, "ExtraFluffyBall");
            _ownedMeshes.Add(_extraFluffyMesh);
            return _extraFluffyMesh;
        }

        /// <summary>
        /// Generates a soft, organically bumpy cotton-puff sphere mesh (diameter 1.0)
        /// whose silhouette looks genuinely fluffy & plush instead of hard CAD plastic!
        /// </summary>
        private static Mesh CreateFluffySphereMesh(float puffAmp, float freq, int lonSegs, int latSegs, string name)
        {
            var verts = new List<Vector3>((latSegs + 1) * (lonSegs + 1));
            var tris = new List<int>(latSegs * lonSegs * 6);

            for (int y = 0; y <= latSegs; y++)
            {
                float v = y / (float)latSegs;
                float phi = v * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int x = 0; x <= lonSegs; x++)
                {
                    float u = x / (float)lonSegs;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(sinPhi * Mathf.Cos(theta), cosPhi, sinPhi * Mathf.Sin(theta));

                    // Multi-octave soft trigonometric wool puffs (100% seamless across poles & meridian!)
                    float n1 = Mathf.Sin(dir.x * freq + 0.5f) * Mathf.Cos(dir.y * freq - 0.3f) * Mathf.Sin(dir.z * freq + 1.1f);
                    float n2 = Mathf.Sin((dir.x + dir.y) * (freq * 1.65f)) * Mathf.Cos((dir.z - dir.x) * (freq * 1.45f));
                    float r = 0.5f * (1f + (n1 * 0.65f + n2 * 0.35f) * puffAmp);
                    verts.Add(dir * r);
                }
            }

            int stride = lonSegs + 1;
            for (int y = 0; y < latSegs; y++)
            for (int x = 0; x < lonSegs; x++)
            {
                int a = y * stride + x;
                int b = a + 1;
                int c = a + stride;
                int d = c + 1;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private Mesh GetConeMesh()
        {
            if (_coneMesh != null) return _coneMesh;
            _coneMesh = CreateConeMesh(false);
            _ownedMeshes.Add(_coneMesh);
            return _coneMesh;
        }

        private Mesh GetRoundedConeMesh()
        {
            if (_roundedConeMesh != null) return _roundedConeMesh;
            _roundedConeMesh = CreateConeMesh(true);
            _ownedMeshes.Add(_roundedConeMesh);
            return _roundedConeMesh;
        }

        private static Mesh CreateConeMesh(bool rounded)
        {
            const int sides = 16;
            const int rings = 6;
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float radius = rounded ? 0.5f * Mathf.Pow(1f - t, 0.72f) : 0.5f * (1f - t);
                if (r == rings) radius = rounded ? 0.03f : 0f;
                for (int s = 0; s < sides; s++)
                {
                    float a = (s / (float)sides) * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, t, Mathf.Sin(a) * radius));
                }
            }

            for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                int a = r * sides + s;
                int b = r * sides + next;
                int c = (r + 1) * sides + s;
                int d = (r + 1) * sides + next;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }

            int bottomCenter = verts.Count;
            verts.Add(Vector3.zero);
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                tris.Add(bottomCenter); tris.Add(s); tris.Add(next);
            }

            int topCenter = verts.Count;
            verts.Add(new Vector3(0f, rounded ? 1.01f : 1f, 0f));
            int topStart = rings * sides;
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                tris.Add(topCenter); tris.Add(topStart + next); tris.Add(topStart + s);
            }

            Mesh m = new Mesh { name = rounded ? "ZodiacRoundedCone" : "ZodiacCone" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh CreateTorusMesh(float majorR, float minorR, int majorSeg, int minorSeg)
        {
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();
            for (int i = 0; i <= majorSeg; i++)
            {
                float u = (i / (float)majorSeg) * Mathf.PI * 2f;
                float cu = Mathf.Cos(u);
                float su = Mathf.Sin(u);
                for (int j = 0; j <= minorSeg; j++)
                {
                    float v = (j / (float)minorSeg) * Mathf.PI * 2f;
                    float cv = Mathf.Cos(v);
                    float sv = Mathf.Sin(v);
                    float r = majorR + minorR * cv;
                    verts.Add(new Vector3(cu * r, minorR * sv, su * r));
                }
            }
            int stride = minorSeg + 1;
            for (int i = 0; i < majorSeg; i++)
            for (int j = 0; j < minorSeg; j++)
            {
                int a = i * stride + j;
                int b = (i + 1) * stride + j;
                int c = a + 1;
                int d = b + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            Mesh m = new Mesh { name = "ZodiacTorus" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh CreateTubeMesh(Vector3[] controlPoints, float[] controlRadii, int radialSeg, int samplesPerSeg)
        {
            int totalSamples = (controlPoints.Length - 1) * samplesPerSeg + 1;
            Vector3[] pts = new Vector3[totalSamples];
            float[] rads = new float[totalSamples];
            for (int i = 0; i < totalSamples; i++)
            {
                float u = i / (float)(totalSamples - 1);
                pts[i] = EvaluateCatmullRom(controlPoints, u);
                rads[i] = EvaluateLinear(controlRadii, u);
            }

            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();
            Vector3 prevNormal = Vector3.up;

            for (int i = 0; i < totalSamples; i++)
            {
                Vector3 tangent = i == 0 ? (pts[1] - pts[0]) :
                    (i == totalSamples - 1 ? (pts[i] - pts[i - 1]) : (pts[i + 1] - pts[i - 1]));
                if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
                tangent.Normalize();

                Vector3 normal = Vector3.ProjectOnPlane(prevNormal, tangent);
                if (normal.sqrMagnitude < 1e-4f)
                    normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) > 0.9f ? Vector3.right : Vector3.up);
                normal.Normalize();
                Vector3 binormal = Vector3.Cross(tangent, normal).normalized;
                prevNormal = normal;

                float r = rads[i];
                for (int s = 0; s < radialSeg; s++)
                {
                    float a = (s / (float)radialSeg) * Mathf.PI * 2f;
                    verts.Add(pts[i] + (normal * Mathf.Cos(a) + binormal * Mathf.Sin(a)) * r);
                }
            }

            for (int i = 0; i < totalSamples - 1; i++)
            for (int s = 0; s < radialSeg; s++)
            {
                int next = (s + 1) % radialSeg;
                int a = i * radialSeg + s;
                int b = i * radialSeg + next;
                int c = (i + 1) * radialSeg + s;
                int d = (i + 1) * radialSeg + next;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }

            // Cap start and end
            int startCenter = verts.Count;
            verts.Add(pts[0]);
            for (int s = 0; s < radialSeg; s++)
            {
                int next = (s + 1) % radialSeg;
                tris.Add(startCenter); tris.Add(next); tris.Add(s);
            }

            int endCenter = verts.Count;
            int endStart = (totalSamples - 1) * radialSeg;
            verts.Add(pts[totalSamples - 1]);
            for (int s = 0; s < radialSeg; s++)
            {
                int next = (s + 1) % radialSeg;
                tris.Add(endCenter); tris.Add(endStart + s); tris.Add(endStart + next);
            }

            Mesh m = new Mesh { name = "ZodiacTube" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Vector3 EvaluateCatmullRom(Vector3[] pts, float u)
        {
            int n = pts.Length;
            float scaled = Mathf.Clamp01(u) * (n - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(scaled), n - 2);
            float t = scaled - idx;

            Vector3 p0 = pts[Mathf.Max(idx - 1, 0)];
            Vector3 p1 = pts[idx];
            Vector3 p2 = pts[idx + 1];
            Vector3 p3 = pts[Mathf.Min(idx + 2, n - 1)];

            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t +
                           (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                           (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static float EvaluateLinear(float[] vals, float u)
        {
            int n = vals.Length;
            float scaled = Mathf.Clamp01(u) * (n - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(scaled), n - 2);
            return Mathf.Lerp(vals[idx], vals[idx + 1], scaled - idx);
        }
    }
}
