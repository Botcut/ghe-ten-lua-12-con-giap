using System.IO;
using TikTokBattleChaos.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TikTokBattleChaos.Editor
{
    public static class ZodiacShowcaseBuilder
    {
        private const string ScenePath = "Assets/Scenes/ZodiacShowcase3D.unity";

        [MenuItem("Bài Nhân Phẩm/Open 3D Zodiac Showcase")]
        public static void OpenShowcaseScene()
        {
            Scene scene = BuildSceneInternal();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[ZodiacShowcase] Saved and opened {ScenePath}");
        }

        /// <summary>Batchmode entry point: builds ZodiacShowcase3D.unity and renders PNG previews.</summary>
        public static void RenderShowcase()
        {
            Scene scene = BuildSceneInternal();
            EditorSceneManager.SaveScene(scene, ScenePath);

            Camera cam = Camera.main;
            string outDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "Zodiac3DPreviews"));
            Directory.CreateDirectory(outDir);

            // Warm up URP renderer once before capturing PNGs so shot #1 has full lighting/materials
            WarmupRender(cam, new Vector3(0f, 5.8f, 11.4f), new Vector3(0f, 2.0f, -2.5f), 38f);

            // 1. Full 12-character studio hero view (clean left-to-right stepped pyramid)
            RenderView(cam, new Vector3(0f, 5.8f, 11.4f), new Vector3(0f, 2.0f, -2.5f), 38f,
                1920, 1080, Path.Combine(outDir, "zodiac_3d_all12.png"));

            // 2. Three wider close-up row shots so ALL 4 characters fit completely with breathing room
            RenderView(cam, new Vector3(0f, 1.85f, 6.4f), new Vector3(0f, 0.95f, 0f), 34f,
                1920, 720, Path.Combine(outDir, "zodiac_3d_row1_ty_suu_dan_mao.png"));

            RenderView(cam, new Vector3(0f, 3.10f, 3.85f), new Vector3(0f, 2.20f, -2.55f), 34f,
                1920, 720, Path.Combine(outDir, "zodiac_3d_row2_thin_ty_ngo_mui.png"));

            RenderView(cam, new Vector3(0f, 4.35f, 1.30f), new Vector3(0f, 3.45f, -5.10f), 34f,
                1920, 720, Path.Combine(outDir, "zodiac_3d_row3_than_dau_tuat_hoi.png"));

            // 3. Rear 3/4 view (no wall blocking!) so tails, headbands, backwards cap, crests show clearly
            RenderView(cam, new Vector3(7.6f, 6.2f, -13.2f), new Vector3(0f, 2.0f, -2.5f), 38f,
                1920, 1080, Path.Combine(outDir, "zodiac_3d_back34.png"));

            // Restore hero camera in saved scene
            cam.fieldOfView = 38f;
            cam.transform.position = new Vector3(0f, 5.8f, 11.4f);
            cam.transform.LookAt(new Vector3(0f, 2.0f, -2.5f));
            EditorSceneManager.SaveScene(scene, ScenePath);

            Debug.Log($"[ZodiacShowcase] Rendered all preview images to {outDir}");
        }

        private static Scene BuildSceneInternal()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.36f, 0.37f, 0.44f);

            // Warm key light from front-left-top
            GameObject keyGo = new GameObject("StudioKeyLight");
            Light key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.94f, 0.85f);
            key.intensity = 1.55f;
            key.shadows = LightShadows.Soft;
            keyGo.transform.rotation = Quaternion.Euler(38f, 148f, 0f);

            // Cool fill light from front-right
            GameObject fillGo = new GameObject("StudioFillLight");
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.72f, 0.84f, 1f);
            fill.intensity = 0.42f;
            fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(18f, -142f, 0f);

            // Soft rim light from behind to pop silhouettes
            GameObject rimGo = new GameObject("StudioRimLight");
            Light rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.color = new Color(0.95f, 0.88f, 1f);
            rim.intensity = 0.65f;
            rim.shadows = LightShadows.None;
            rimGo.transform.rotation = Quaternion.Euler(26f, 18f, 0f);

            // Camera
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.13f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 80f;
            cam.fieldOfView = 36f;
            camGo.transform.position = new Vector3(0f, 5.2f, 9.6f);
            camGo.transform.LookAt(new Vector3(0f, 1.55f, -2.1f));

            // Showcase host
            GameObject hostGo = new GameObject("ZodiacShowcase");
            ZodiacShowcaseHost host = hostGo.AddComponent<ZodiacShowcaseHost>();
            host.Rebuild();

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

        private static void RenderView(Camera cam, Vector3 pos, Vector3 target, float fov, int width, int height, string filePath)
        {
            cam.fieldOfView = fov;
            cam.transform.position = pos;
            cam.transform.LookAt(target);

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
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
