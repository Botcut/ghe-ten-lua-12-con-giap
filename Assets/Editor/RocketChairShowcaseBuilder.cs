using System.IO;
using TikTokBattleChaos.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TikTokBattleChaos.Editor
{
    public static class RocketChairShowcaseBuilder
    {
        private const string ScenePath = "Assets/Scenes/RocketChairShowcase3D.unity";

        [MenuItem("Bài Nhân Phẩm/Open Rocket Chair 3D Showcase")]
        public static void OpenShowcaseScene()
        {
            Scene scene = BuildSceneInternal(out _);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[RocketChairShowcase] Saved and opened {ScenePath}");
        }

        /// <summary>Batchmode entry point: saves scene and renders 5 PNG shots of every Rocket Chair state.</summary>
        public static void RenderRocketShowcase()
        {
            Scene scene = BuildSceneInternal(out RocketChairShowcaseHost host);
            EditorSceneManager.SaveScene(scene, ScenePath);

            Camera cam = Camera.main;
            string outDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "RocketChairPreviews"));
            Directory.CreateDirectory(outDir);

            // Warm up URP renderer
            WarmupRender(cam, new Vector3(0f, 3.0f, 8.8f), new Vector3(0f, 1.35f, -0.6f), 40f);

            // 1. All 4 states side-by-side: Safe | Ngòi 2 | Ngòi 1 | Pre-launch
            host.SetStagePose();
            RenderView(cam, host, new Vector3(0f, 2.85f, 8.8f), new Vector3(0f, 1.45f, -0.6f), 38f,
                1920, 1080, Path.Combine(outDir, "rocket_01_states_lineup.png"));

            // 2. Hero front 3/4 close-up of Mão strapped into the Rocket Chair (Safe)
            host.SetAllSafe();
            RenderView(cam, host, new Vector3(2.1f, 2.0f, 2.95f), new Vector3(3.75f, 1.25f, -0.65f), 38f,
                1280, 1080, Path.Combine(outDir, "rocket_02_front34_closeup.png"));

            // 3. Rear/side 3/4 close-up showing rocket, steel clamps, fins, nozzle, curved fuse & straps
            host.SetStagePose();
            RenderView(cam, host, new Vector3(4.2f, 2.15f, -3.55f), new Vector3(1.25f, 1.15f, -0.65f), 40f,
                1280, 1080, Path.Combine(outDir, "rocket_03_rear34_closeup.png"));

            // 4. Mid-launch shot (Thìn blasting straight up with huge exhaust cone & thick smoke column!)
            host.SetMidLaunchPose(2, 1.42f);
            RenderView(cam, host, new Vector3(0f, 3.8f, 11.4f), new Vector3(-0.6f, 2.85f, -0.6f), 44f,
                1920, 1080, Path.Combine(outDir, "rocket_04_launching.png"));

            // 5. Sky fireworks explosion & completely EMPTY seat beneath!
            host.SetFireworksPose(2, 2.22f);
            RenderView(cam, host, new Vector3(0f, 5.2f, 14.5f), new Vector3(-0.5f, 5.0f, -0.6f), 48f,
                1920, 1080, Path.Combine(outDir, "rocket_05_fireworks_gone.png"));

            // Restore clean default 4-state lineup in saved scene
            host.SetStagePose();
            cam.fieldOfView = 38f;
            cam.transform.position = new Vector3(0f, 2.85f, 8.8f);
            cam.transform.LookAt(new Vector3(0f, 1.45f, -0.6f));
            host.FaceAllBadgesToward(cam);
            EditorSceneManager.SaveScene(scene, ScenePath);

            Debug.Log($"[RocketChairShowcase] Rendered all 5 previews to {outDir}");
        }

        /// <summary>Renders animated extreme-pose close-ups (BellyAche, Pointing, GoofyDance, BlownBack) to verify zero strap/chair clipping.</summary>
        public static void RenderStrapPoseAudit()
        {
            Scene scene = BuildSceneInternal(out RocketChairShowcaseHost host);
            Camera cam = Camera.main;
            string outDir = @"C:\Users\phamd\.gemini\antigravity\brain\8df0db19-a955-46c9-a873-5695b193e71b\scratch";
            Directory.CreateDirectory(outDir);

            WarmupRender(cam, new Vector3(0f, 2.4f, 7.6f), new Vector3(0f, 1.25f, -0.5f), 38f);
            host.SetAllSafe();

            // Rebuild chairs with widest/trickiest animals (Mão, Hợi chubby pig, Tỵ snake, Sửu buffalo) in aggressive animations!
            var chairs = host.GetAllChairs();
            int[] zodiacs = { 3, 11, 5, 1 };
            ZodiacPose[] poses = { ZodiacPose.Pointing, ZodiacPose.BellyAche, ZodiacPose.GoofyDance, ZodiacPose.BlownBack };
            var shared = new ZodiacCharacter3DBuilder();
            for (int i = 0; i < chairs.Length && i < 4; i++)
            {
                chairs[i].Build(zodiacs[i], RocketChairState.Safe, shared);
                chairs[i].SetPoseOverride(poses[i], 1f, true);
                for (int step = 0; step < 30; step++)
                    chairs[i].StepPlushAnimator(0.025f);
            }

            // Shot A: Front 3/4 wide lineup of all 4 animated chairs
            RenderView(cam, host, new Vector3(0.4f, 2.35f, 7.6f), new Vector3(0f, 1.25f, -0.5f), 36f,
                1600, 900, Path.Combine(outDir, "strap_audit_front.png"));

            // Shot B: Side-3/4 close-up on chubby Pig (BellyAche) & Cat (Pointing)
            Vector3 pigPos = chairs[1].transform.position;
            RenderView(cam, host, pigPos + new Vector3(2.2f, 1.65f, 2.3f), pigPos + new Vector3(0f, 1.15f, 0f), 36f,
                1200, 900, Path.Combine(outDir, "strap_audit_closeup_pig.png"));

            // Shot C: Side-3/4 close-up on Buffalo (BlownBack) & Snake (GoofyDance)
            Vector3 bufPos = chairs[3].transform.position;
            RenderView(cam, host, bufPos + new Vector3(-2.3f, 1.65f, 2.2f), bufPos + new Vector3(0f, 1.15f, 0f), 36f,
                1200, 900, Path.Combine(outDir, "strap_audit_closeup_buf.png"));

            shared.Dispose();
            Debug.Log($"[RocketChairShowcase] Rendered strap pose audit shots to {outDir}");
        }

        /// <summary>Batchmode entry point: renders all 4 shots of the Rocket Launch Cinematic + 12-zodiac firework gallery.</summary>
        public static void RenderCinematicShowcase()
        {
            Scene scene = BuildSceneInternal(out RocketChairShowcaseHost host);
            EditorSceneManager.SaveScene(scene, ScenePath);

            Camera cam = Camera.main;
            string outDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "CinematicPreviews"));
            Directory.CreateDirectory(outDir);

            // Warm up URP renderer
            WarmupRender(cam, new Vector3(0f, 3.0f, 8.8f), new Vector3(0f, 1.35f, -0.6f), 42f);

            host.SetAllSafe();
            RocketLaunchCinematic cine = host.EnsureCinematic();
            RocketChair3D victim = host.GetChair(2); // Thìn (Rồng)
            RocketChair3D watcher = host.GetChair(1); // Dần (Hổ) watches from ground!
            cine.PrepareContext(victim, victim.transform.position, watcher, host.GetAllChairs());

            // Shot 1: Hero Liftoff!
            cine.EvaluateAt(1.02f);
            CaptureCamera(cam, 1920, 1080, Path.Combine(outDir, "cinematic_01_liftoff.png"));

            // Shot 2a: Watcher looking up as victim shrinks into the sky
            cine.EvaluateAt(1.88f);
            CaptureCamera(cam, 1920, 1080, Path.Combine(outDir, "cinematic_02a_watcher_soaring.png"));

            // Shot 2b: Twinkle *PING* right as victim disappears!
            cine.EvaluateAt(2.40f);
            CaptureCamera(cam, 1920, 1080, Path.Combine(outDir, "cinematic_02b_watcher_twinkle.png"));

            // Shot 3: Chair-mounted cam looking straight DOWN at shrinking Planet Earth!
            cine.EvaluateAt(3.25f);
            CaptureCamera(cam, 1920, 1080, Path.Combine(outDir, "cinematic_03_earth_chair_cam.png"));

            // Shot 4: Ground-level wide shot — ALL remaining players + victim seat EMPTY + DRAGON FIREWORK!
            cine.EvaluateAt(4.82f);
            CaptureCamera(cam, 1920, 1080, Path.Combine(outDir, "cinematic_04_ground_firework_dragon.png"));

            cine.Stop();
            cine.RestoreCamera();

            // Bonus Gallery: ALL 12 ZODIAC FIREWORK SHAPES on a crisp night sky 4x3 grid!
            RenderAll12FireworkGallery(Path.Combine(outDir, "cinematic_05_all12_firework_shapes.png"));

            Debug.Log($"[RocketChairShowcase] Rendered full 4-shot cinematic + 12 firework shapes to {outDir}");
        }

        private static void RenderAll12FireworkGallery(string filePath)
        {
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject camGo = new GameObject("GalleryCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.04f, 0.09f);
            cam.orthographic = true;
            cam.orthographicSize = 5.4f;
            cam.transform.position = new Vector3(0f, 0f, -15f);
            cam.transform.LookAt(Vector3.zero);

            GameObject root = new GameObject("FireworkGallery");
            const float colSpace = 4.2f;
            const float rowSpace = 3.4f;
            for (int id = 0; id < ZodiacCharacterCatalog.Count; id++)
            {
                int row = id / 4; // 0 top, 2 bottom
                int col = id % 4;
                Vector3 center = new Vector3((col - 1.5f) * colSpace, (1 - row) * rowSpace + 0.15f, 0f);

                var dots = ZodiacFireworkShapes.GetShape(id);
                foreach (FireworkDot d in dots)
                {
                    GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    s.transform.SetParent(root.transform, false);
                    s.transform.localPosition = center + new Vector3(d.Position.x * 1.25f, d.Position.y * 1.25f, 0f);
                    s.transform.localScale = Vector3.one * (0.095f * d.Size);
                    Material m = new Material(unlit) { color = d.Color };
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", d.Color);
                    s.GetComponent<Renderer>().sharedMaterial = m;
                    Object.DestroyImmediate(s.GetComponent<Collider>());
                }

                GameObject lblGo = new GameObject("Lbl_" + id);
                lblGo.transform.SetParent(root.transform, false);
                lblGo.transform.localPosition = center + new Vector3(0f, -1.28f, 0f);
                TextMesh tm = lblGo.AddComponent<TextMesh>();
                tm.font = font;
                tm.text = ZodiacCharacterCatalog.AnimalLabel(id);
                tm.fontSize = 44;
                tm.characterSize = 0.048f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.fontStyle = FontStyle.Bold;
                tm.color = new Color(1f, 0.94f, 0.80f);
            }

            CaptureCamera(cam, 1920, 1080, filePath);
            // Re-open nothing; we do not overwrite RocketChairShowcase3D.unity!
            Object.DestroyImmediate(root);
        }

        private static void CaptureCamera(Camera cam, int width, int height, string filePath)
        {
            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            RenderTexture prev = RenderTexture.active;
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            cam.Render();

            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            cam.targetTexture = null;
            RenderTexture.active = prev;

            File.WriteAllBytes(filePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        private static Scene BuildSceneInternal(out RocketChairShowcaseHost host)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.34f, 0.44f);

            GameObject keyGo = new GameObject("KeyLight");
            Light key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.93f, 0.82f);
            key.intensity = 1.6f;
            key.shadows = LightShadows.Soft;
            keyGo.transform.rotation = Quaternion.Euler(36f, 148f, 0f);

            GameObject fillGo = new GameObject("FillLight");
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.68f, 0.82f, 1f);
            fill.intensity = 0.48f;
            fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(16f, -142f, 0f);

            GameObject rimGo = new GameObject("RimLight");
            Light rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.color = new Color(1f, 0.86f, 0.72f);
            rim.intensity = 0.65f;
            rim.shadows = LightShadows.None;
            rimGo.transform.rotation = Quaternion.Euler(24f, 18f, 0f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.08f, 0.14f); // twilight sky so fireworks pop!
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 90f;
            cam.fieldOfView = 38f;
            camGo.transform.position = new Vector3(0f, 2.85f, 8.8f);
            camGo.transform.LookAt(new Vector3(0f, 1.45f, -0.6f));

            GameObject hostGo = new GameObject("RocketChairShowcase");
            host = hostGo.AddComponent<RocketChairShowcaseHost>();
            host.RebuildDefaultLineup();
            host.FaceAllBadgesToward(cam);
            return scene;
        }

        private static void WarmupRender(Camera cam, Vector3 pos, Vector3 target, float fov)
        {
            cam.fieldOfView = fov;
            cam.transform.position = pos;
            cam.transform.LookAt(target);
            RenderTexture rt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        private static void RenderView(Camera cam, RocketChairShowcaseHost host,
            Vector3 pos, Vector3 target, float fov, int width, int height, string filePath)
        {
            cam.fieldOfView = fov;
            cam.transform.position = pos;
            cam.transform.LookAt(target);
            host.FaceAllBadgesToward(cam);

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            RenderTexture prev = RenderTexture.active;
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            cam.Render();

            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            cam.targetTexture = null;
            RenderTexture.active = prev;

            File.WriteAllBytes(filePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
