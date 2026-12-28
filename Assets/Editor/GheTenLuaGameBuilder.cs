using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Presentation;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TikTokBattleChaos.Editor
{
    public static class GheTenLuaGameBuilder
    {
        private const string ScenePath = "Assets/Scenes/GheTenLuaGame.unity";

        [MenuItem("Bài Nhân Phẩm/Open Full Playable Game")]
        public static void OpenGameScene()
        {
            Scene scene = BuildScene(out _);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[GheTenLua] Saved & opened {ScenePath}");
        }

        [MenuItem("Bài Nhân Phẩm/Build Windows Test (.exe)")]
        public static void BuildWindowsTest()
        {
            // 1. Rebuild and save GheTenLuaGame.unity cleanly
            Scene scene = BuildScene(out _);
            EditorSceneManager.SaveScene(scene, ScenePath);

            // 2. Ensure custom Rocket Cat splash & icons + shaders are ALWAYS applied before build!
            SplashBrandingPostProcessor.ApplyCustomSplashAndIcons();
            EnsureShadersIncluded("Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "GheTenLua/PlushVelvetFur");

            // 3. Configure convenient windowed test player settings
            PlayerSettings.productName = "Bài Nhân Phẩm";
            PlayerSettings.bundleVersion = RocketUpdateLogic.CurrentAppVersion;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            string buildDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Builds", "GheTenLua_Test"));
            Directory.CreateDirectory(buildDir);
            string exePath = Path.Combine(buildDir, "GheTenLua.exe");

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            Debug.Log($"[GheTenLua] Starting Windows64 v2.0 build -> {exePath}");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[GheTenLua] BUILD FAILED: {summary.result} ({summary.totalErrors} errors)");
                if (UnityEngine.Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            double mb = summary.totalSize / (1024.0 * 1024.0);
            Debug.Log($"[GheTenLua] BUILD SUCCEEDED! Path={exePath} | Size={mb:F1} MB | Time={summary.totalTime.TotalSeconds:F1}s | Warnings={summary.totalWarnings}");
        }

        [MenuItem("Bài Nhân Phẩm/Build Android Mobile (.apk)")]
        public static void BuildAndroidApk()
        {
            Scene scene = BuildScene(out _);
            EditorSceneManager.SaveScene(scene, ScenePath);

            SplashBrandingPostProcessor.ApplyCustomSplashAndIcons();
            EnsureShadersIncluded("Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "GheTenLua/PlushVelvetFur");

            PlayerSettings.companyName = "GheTenLuaStudio";
            PlayerSettings.productName = "Bài Nhân Phẩm";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.ghetenlua.zodiacrocket");
            PlayerSettings.bundleVersion = RocketUpdateLogic.CurrentAppVersion;
            PlayerSettings.Android.bundleVersionCode = RocketUpdateLogic.CurrentAndroidVersionCode;

            // Mobile landscape ergonomic orientation + modern Android ARM64 support + Internet for Online/LAN!
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.Android, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetAdditionalIl2CppArgs("--jobs=2");
            EditorUserBuildSettings.buildAppBundle = false;

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            string buildDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Builds"));
            Directory.CreateDirectory(buildDir);
            string apkPath = Path.Combine(buildDir, "GheTenLua_Mobile.apk");

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            Debug.Log($"[GheTenLua] Starting Android ARM64 APK build -> {apkPath}");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[GheTenLua] ANDROID BUILD FAILED: {summary.result} ({summary.totalErrors} errors)");
                if (UnityEngine.Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            double mb = summary.totalSize / (1024.0 * 1024.0);
            Debug.Log($"[GheTenLua] ANDROID APK SUCCEEDED! Path={apkPath} | Size={mb:F1} MB | Time={summary.totalTime.TotalSeconds:F1}s | Warnings={summary.totalWarnings}");
        }

        [MenuItem("Bài Nhân Phẩm/Render Mobile & Desktop UI Previews")]
        public static void RenderMobileAndDesktopUiPreviews()
        {
            string outDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "mobile_ui"));
            Directory.CreateDirectory(outDir);

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;

            void CaptureAt(string file, int w, int h)
            {
                RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
                Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                cam.aspect = (float)w / h;
                Warmup(cam);
                CaptureJpg(cam, rt, tex, Path.Combine(outDir, file));
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            // 1. Home screen (Desktop 16:9 + Android Phone 20:9 + 10-Player selected!)
            view.ShowHome();
            view.SelectPlayerCount(10);
            CaptureAt("ui_home_desktop.jpg", 1280, 720);
            CaptureAt("ui_home_phone.jpg", 1600, 720);

            // 1b. Player Naming Modal + Auto-Update Modal on 20:9 Phone!
            view.OpenNameModal(allowCancel: true);
            CaptureAt("ui_name_modal_phone.jpg", 1600, 720);
            view.ShowUpdateModalForPreview();
            CaptureAt("ui_update_modal_phone.jpg", 1600, 720);

            // 2. Active 4-Player Gameplay Match (showing custom player name & 3D nameplates!)
            view.StartOfflineMatch("Mèo Tên Lửa", 3, 3, seed: 42);
            CaptureAt("ui_game_desktop.jpg", 1280, 720);
            CaptureAt("ui_game_phone.jpg", 1600, 720);

            // 2b. Active FULL 10-PLAYER Gameplay Match (9 plush opponents around expanded table + top opponent strip!)
            view.StartOfflineMatch("Mèo Tên Lửa", 3, 9, seed: 99);
            CaptureAt("ui_game_10p_desktop.jpg", 1280, 720);
            CaptureAt("ui_game_10p_phone.jpg", 1600, 720);

            // 3. 28-Animation Showcase on 20:9 Phone!
            view.ShowAnimationShowcase();
            CaptureAt("ui_showcase_phone.jpg", 1600, 720);

            Debug.Log($"[GheTenLua] Rendered Desktop 16:9 + Phone 20:9 UI previews to {outDir}");
        }

        private static void EnsureShadersIncluded(params string[] shaderNames)
        {
            const string resDir = "Assets/Resources/GheTenLuaShaders";
            Directory.CreateDirectory(resDir);

            foreach (string name in shaderNames)
            {
                Shader sh = Shader.Find(name);
                if (sh == null)
                {
                    Debug.LogWarning($"[GheTenLua] Shader not found: {name}");
                    continue;
                }
                string safeName = name.Replace('/', '_').Replace(' ', '_');
                string matPath = $"{resDir}/{safeName}.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(matPath) == null)
                {
                    Material mat = new Material(sh);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
            }
            AssetDatabase.SaveAssets();

            var gfxAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (gfxAssets == null || gfxAssets.Length == 0) return;

            SerializedObject gfx = new SerializedObject(gfxAssets[0]);
            SerializedProperty arr = gfx.FindProperty("m_AlwaysIncludedShaders");
            if (arr == null) return;

            bool changed = false;
            foreach (string name in shaderNames)
            {
                Shader sh = Shader.Find(name);
                if (sh == null) continue;
                bool exists = false;
                for (int i = 0; i < arr.arraySize; i++)
                {
                    if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) { exists = true; break; }
                }
                if (!exists)
                {
                    int idx = arr.arraySize;
                    arr.InsertArrayElementAtIndex(idx);
                    arr.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                    changed = true;
                    Debug.Log($"[GheTenLua] Added Always Included Shader: {name}");
                }
            }

            if (changed)
            {
                gfx.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>Batchmode entry point: saves GheTenLuaGame.unity and captures v2.0 integrated screenshots.</summary>
        public static void RenderFullGamePreview()
        {
            Scene scene = BuildScene(out GheTenLuaGameView view);
            EditorSceneManager.SaveScene(scene, ScenePath);

            Camera cam = Camera.main;
            string outDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews"));
            Directory.CreateDirectory(outDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);

            RenderMode origMode = canvas.renderMode;
            Camera origCam = canvas.worldCamera;
            float origPlaneDist = canvas.planeDistance;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;

            Warmup(cam);

            // 1. Home screen v2.0 with 6x2 12 Con Giáp grid + Online / LAN / Offline controls!
            view.ShowHome();
            Capture(cam, 1600, 900, Path.Combine(outDir, "v2_01_home_online.png"));

            // 2. Gameplay Table v2.0: 96-card deck, opponent status pills, Fuse 2, Fuse 1, Oiled chair, & iconic STOP + v2 cards in hand!
            view.StartOfflineMatch("Minh", 3, 3, seed: 42);
            var eng = view.HostEngine;
            eng.Players[0].Hand.Clear();
            eng.Players[0].Hand.Add(new RocketCard(901, RocketCardType.DapLua));
            eng.Players[0].Hand.Add(new RocketCard(902, RocketCardType.TamXaPhong));
            eng.Players[0].Hand.Add(new RocketCard(903, RocketCardType.ChanDon, 3)); // Iconic STOP sign!
            eng.Players[0].Hand.Add(new RocketCard(904, RocketCardType.PhanDon, 0)); // Hoán đổi thân phận
            eng.Players[0].Hand.Add(new RocketCard(905, RocketCardType.PhatSungBatNgo));
            eng.Players[0].Hand.Add(new RocketCard(906, RocketCardType.MuonTho));
            eng.Players[0].Hand.Add(new RocketCard(907, RocketCardType.HoiChieuTroiMua));
            eng.Players[1].FuseTurns = 2;
            eng.Players[2].FuseTurns = 1;
            eng.Players[2].MaxFuseMemory = 1;
            eng.Players[3].IsOiled = true;
            view.RefreshFromHostPublic();
            Capture(cam, 1600, 900, Path.Combine(outDir, "v2_02_table_gameplay.png"));

            // 3. VFX Preview: Frosted-Glass Shower Booth ("Tắm Xà Phòng") + Soap Bubbles!
            view.CardVfx.ShowInstantPreview(RocketCardType.TamXaPhong, view.GetChair(0), view.GetChair(1), new Vector3(-1.35f, 0.9f, -0.1f));
            Capture(cam, 1600, 900, Path.Combine(outDir, "v2_03_vfx_shower_booth.png"));

            // 4. VFX Preview: Vintage Standing Fan ("Quạt Gió") + Fire Flare behind burning chair!
            view.CardVfx.ShowInstantPreview(RocketCardType.QuatGio, view.GetChair(0), view.GetChair(1), new Vector3(-1.35f, 0.9f, -0.1f));
            Capture(cam, 1600, 900, Path.Combine(outDir, "v2_04_vfx_standing_fan.png"));

            // 5. VFX Preview: Rain Umbrellas + Lightning Strike ("Hồi chiều trời mưa")!
            view.CardVfx.ShowInstantPreview(RocketCardType.HoiChieuTroiMua, view.GetChair(0), view.GetChair(1), new Vector3(-1.35f, 0.9f, -0.1f));
            Capture(cam, 1600, 900, Path.Combine(outDir, "v2_05_vfx_rain_lightning.png"));

            // 6. Built-in 28-Animation Showcase Studio Screen!
            view.ShowAnimationShowcase();
            Capture(cam, 1600, 900, Path.Combine(outDir, "v2_06_animation_showcase_ui.png"));

            // Restore clean Overlay mode on saved scene
            canvas.renderMode = origMode;
            canvas.worldCamera = origCam;
            canvas.planeDistance = origPlaneDist;
            EditorSceneManager.SaveScene(scene, ScenePath);

            Debug.Log($"[GheTenLua] Rendered 6 v2.0 integrated previews to {outDir}");
        }

        /// <summary>
        /// Steps the REAL 3D RocketCardVfx3D coroutines frame-by-frame at 20 FPS, capturing live frames +
        /// exact millisecond YouTube audio cue timestamps so ffmpeg encodes a synced MP4 showcase reel!
        /// </summary>
        public static void RenderAnimationDemoReel()
        {
            const int fps = 20;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "reel_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;

            view.ShowAnimationShowcase();
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            var cues = new List<string>();
            int frameIdx = 0;

            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            Text statusText = null;
            foreach (Text t in view.GetComponentsInChildren<Text>(true))
                if (t.name == "CapTxt") { statusText = t; break; }

            var deckPos = new Vector3(-1.35f, 0.90f, -0.1f);
            var demoEvents = new[]
            {
                MakeReelEv(RocketAnimEventKind.DotLuaIgnite, RocketCardType.DotLua, 0, 1, "1. ĐỐT LỬA — Camera quay sau tên lửa & dây ngòi bùng cháy!"),
                MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.TamXaPhong, 0, 0, "2. TẮM XÀ PHÒNG — Nhà tắm kính mờ rơi RẦM, bóng tắm + vòi sen + bong bóng!"),
                MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.QuatGio, 0, 1, "3. QUẠT GIÓ — Túi Doraemon móc quạt đứng cũ bật CẠCH kêu rè, lửa bùng to!", extra: new[]{1, 2}),
                MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.DapLua, 0, 0, "4. DẬP LỬA — Dội xô nước ướt nhẹp, xèo hơi, lắc người & quạt tay!"),
                MakeReelEv(RocketAnimEventKind.CancelMeme, RocketCardType.ChanDon, 0, 1, "5. STOP! — Đóng biển báo đỏ STOP + 2 ngón tàn hình!", variant: 3),
                MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.PhatSungBatNgo, 0, 2, "6. PHÁT SÚNG BẤT NGỜ — Laser đỏ -> Cam xạ thủ lên đạn PẰNG bắn 2 lá!", count: 2),
                MakeReelEv(RocketAnimEventKind.ElectricShockStart, RocketCardType.ChichDien, 0, 1, "7. CHÍCH ĐIỆN — 2 bóng đen đứng 2 bên chích TẸT TẸT nhấp nháy bộ xương!"),
                MakeReelEv(RocketAnimEventKind.RainLightningStrike, RocketCardType.HoiChieuTroiMua, 0, 2, "8. HỒI CHIỀU TRỜI MƯA — Cả bàn bật ô -> Sét ĐOÀNG bắt bốc 5 lá!", extra: new[]{0, 1, 2, 3}, count: 5),
                MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.MuonTho, 0, 3, "9. MƯỢN THỌ — Găng Vô Cực 5 viên đá búng tay TÁCH & tua ngược thời gian!"),
                MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.DaoChieu, 0, 0, "10. ĐẢO CHIỀU — Mặt đất biến thành mặt gương/nước lật 180° đổi vòng đánh!"),
                MakeReelEv(RocketAnimEventKind.DeckRefillTrapdoor, RocketCardType.XaoTronTuongLai, 0, -1, "11. HẾT BÀI THỤT LỖ BÀN — Mở lỗ tròn đẩy lên bộ bài 96 lá mới tinh!")
            };

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketCardVfx3D.OverrideDeltaTime = dt;

            try
            {
                foreach (RocketAnimEvent ev in demoEvents)
                {
                    if (statusText != null) statusText.text = ev.Summary;
                    RocketChair3D actor = view.GetChair(ev.ActorId);
                    RocketChair3D target = view.GetChair(ev.TargetId);
                    var extrasList = new List<RocketChair3D>();
                    if (ev.ExtraTargetIds != null)
                        foreach (int id in ev.ExtraTargetIds) { var c = view.GetChair(id); if (c != null) extrasList.Add(c); }

                    IEnumerator root = view.CardVfx.CreateEventEnumerator(ev, actor, target, extrasList.ToArray(), cam, deckPos, audio, view.StageRoot);
                    var stack = new Stack<IEnumerator>();
                    stack.Push(root);

                    int guard = 0;
                    while (stack.Count > 0 && guard++ < 220)
                    {
                        IEnumerator top = stack.Peek();
                        if (top.MoveNext())
                        {
                            if (top.Current is IEnumerator nested)
                                stack.Push(nested);
                            else
                            {
                                CaptureJpg(cam, rt, tex, Path.Combine(frameDir, $"frame_{frameIdx:D5}.jpg"));
                                frameIdx++;
                            }
                        }
                        else
                        {
                            stack.Pop();
                        }
                    }

                    // Brief 6-frame hold between animations
                    for (int h = 0; h < 6; h++)
                    {
                        CaptureJpg(cam, rt, tex, Path.Combine(frameDir, $"frame_{frameIdx:D5}.jpg"));
                        frameIdx++;
                    }
                }
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded {frameIdx} real 3D animation frames & {cues.Count} YouTube audio cues -> {frameDir}");
        }

        /// <summary>Captures a focused MP4 clip of just the upgraded DaoChieu mirror/water ground 360° flip.</summary>
        public static void RenderDaoChieuOnly()
        {
            const int fps = 20;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "daochieu_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            var cues = new List<string>();
            int frameIdx = 0;
            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            Text statusText = null;
            foreach (Text t in view.GetComponentsInChildren<Text>(true))
                if (t.name == "CapTxt") { statusText = t; break; }

            var ev = MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.DaoChieu, 0, 0,
                "ĐẢO CHIỀU — Mặt đất biến thành mặt gương/nước rồi lật đúng 180° đổi vòng đánh!");
            if (statusText != null) statusText.text = ev.Summary;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketCardVfx3D.OverrideDeltaTime = dt;
            try
            {
                IEnumerator root = view.CardVfx.CreateEventEnumerator(ev, view.GetChair(0), null, null, cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot);
                var stack = new Stack<IEnumerator>();
                stack.Push(root);
                int guard = 0;
                while (stack.Count > 0 && guard++ < 150)
                {
                    IEnumerator top = stack.Peek();
                    if (top.MoveNext())
                    {
                        if (top.Current is IEnumerator nested) stack.Push(nested);
                        else { CaptureJpg(cam, rt, tex, Path.Combine(frameDir, $"frame_{frameIdx:D5}.jpg")); frameIdx++; }
                    }
                    else stack.Pop();
                }
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded DaoChieu clip: {frameIdx} frames, {cues.Count} cues");
        }

        /// <summary>Captures focused high-FPS preview of the upgraded Quạt Gió and Dập Lửa animations.</summary>
        public static void RenderQuatGioDapLuaOnly()
        {
            const int fps = 24;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "quatgio_daplua_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            var cues = new List<string>();
            int frameIdx = 0;
            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            Text statusText = null;
            foreach (Text t in view.GetComponentsInChildren<Text>(true))
                if (t.name == "CapTxt") { statusText = t; break; }

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketCardVfx3D.OverrideDeltaTime = dt;
            try
            {
                // 1) QUẠT GIÓ — Actor 0 runs behind burning seats 1 & 2, pulls vintage standing fans from Doraemon pocket, roars flames!
                view.GetChair(1)?.ApplyGameplayStatus(2, 2, false);
                view.GetChair(2)?.ApplyGameplayStatus(2, 2, false);
                var evQuat = MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.QuatGio, 0, 1,
                    "QUẠT GIÓ (Nâng cấp) — Chạy ra sau ghế cháy, móc quạt đứng rè từ túi Doraemon, bật CẠCH thổi bùng lửa!", extra: new[] { 1, 2 });
                if (statusText != null) statusText.text = evQuat.Summary;

                StepRoutine(view.CardVfx.CreateEventEnumerator(evQuat, view.GetChair(0), view.GetChair(1),
                    new[] { view.GetChair(1), view.GetChair(2) }, cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot),
                    cam, rt, tex, frameDir, ref frameIdx, 260);
                view.CardVfx.ClearVfx();

                // Brief clean reset pause
                view.GetChair(1)?.ApplyGameplayStatus(0, 2, false);
                view.GetChair(2)?.ApplyGameplayStatus(0, 2, false);
                view.GetChair(0)?.ApplyGameplayStatus(1, 2, false);
                for (int p = 0; p < 8; p++) { CaptureJpg(cam, rt, tex, Path.Combine(frameDir, $"frame_{frameIdx:D5}.jpg")); frameIdx++; }

                // 2) DẬP LỬA — Overhead galvanized bucket pours real waterfall, sizzling steam, 360° wet-dog shake, ornate folding fan dries self & rocket!
                var evDap = MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.DapLua, 0, 0,
                    "DẬP LỬA (Nâng cấp) — Xô nước dội thác ướt nhẹp, xèo hơi tắt lửa, lắc người bắn giọt 360°, quạt xếp sấy khô!");
                if (statusText != null) statusText.text = evDap.Summary;

                StepRoutine(view.CardVfx.CreateEventEnumerator(evDap, view.GetChair(0), view.GetChair(0),
                    System.Array.Empty<RocketChair3D>(), cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot),
                    cam, rt, tex, frameDir, ref frameIdx, 220);
                view.CardVfx.ClearVfx();
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded QuatGio+DapLua clip: {frameIdx} frames, {cues.Count} cues");
        }

        /// <summary>Captures focused 24 FPS preview of the upgraded Dù Cứu Sinh 4-shot cinematic.</summary>
        public static void RenderParachuteOnly()
        {
            const int fps = 24;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "parachute_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            // Hide showcase panel during full-screen cinematic just like runtime gameplay!
            Transform showPanel = canvas.transform.Find("ShowcasePanel");
            if (showPanel != null) showPanel.gameObject.SetActive(false);
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            RocketLaunchCinematic cine = view.GetComponent<RocketLaunchCinematic>();
            var cues = new List<string>();
            int frameIdx = 0;
            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketLaunchCinematic.OverrideDeltaTime = dt;
            try
            {
                RocketChair3D victim = view.GetChair(1);
                RocketChair3D watcher = view.GetChair(0);
                RocketChair3D[] survivors = { view.GetChair(0), view.GetChair(2), view.GetChair(3) };
                victim.ApplyGameplayStatus(1, 2, false);

                IEnumerator root = cine.CreateParachuteEnumerator(victim, victim.transform.position, watcher, survivors);
                StepRoutine(root, cam, rt, tex, frameDir, ref frameIdx, 260);
            }
            finally
            {
                RocketLaunchCinematic.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded Parachute clip: {frameIdx} frames, {cues.Count} cues");
        }

        /// <summary>Captures 24 FPS preview of the upgraded Không pé ơi true alpha-fade meme animation.</summary>
        public static void RenderCancelMemeOnly()
        {
            const int fps = 24;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "khongpeoi_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            var cues = new List<string>();
            int frameIdx = 0;
            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            Text statusText = null;
            foreach (Text t in view.GetComponentsInChildren<Text>(true))
                if (t.name == "CapTxt") { statusText = t; break; }

            var ev = MakeReelEv(RocketAnimEventKind.CancelMeme, RocketCardType.ChanDon, 0, 0,
                "KHÔNG PÉ ƠI (Nâng cấp) — Nhìn trái, nhìn phải, giơ ✌️ rồi tàn hình mờ dần 100% nguyên kích thước!", variant: 0);
            if (statusText != null) statusText.text = ev.Summary;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketCardVfx3D.OverrideDeltaTime = dt;
            try
            {
                StepRoutine(view.CardVfx.CreateEventEnumerator(ev, view.GetChair(0), view.GetChair(0),
                    System.Array.Empty<RocketChair3D>(), cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot),
                    cam, rt, tex, frameDir, ref frameIdx, 180);
                view.CardVfx.ClearVfx();
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded KhongPeOi clip: {frameIdx} frames, {cues.Count} cues");
        }

        /// <summary>Captures 24 FPS preview of the upgraded Niềm Vui Nhân Đôi gift box explosion & charred soot face.</summary>
        public static void RenderGiftBoomOnly()
        {
            const int fps = 24;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "giftboom_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            var cues = new List<string>();
            int frameIdx = 0;
            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            Text statusText = null;
            foreach (Text t in view.GetComponentsInChildren<Text>(true))
                if (t.name == "CapTxt") { statusText = t; break; }

            var ev = MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.NiemVuiNhanDoi, 0, 1,
                "NIỀM VUI NHÂN ĐÔI (Nâng cấp) — Bật nắp lộ bom đỏ rực, nổ cầu lửa + sóng xung kích + mảnh vỡ, mặt đen thui ho khói!", count: 2);
            if (statusText != null) statusText.text = ev.Summary;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketCardVfx3D.OverrideDeltaTime = dt;
            try
            {
                StepRoutine(view.CardVfx.CreateEventEnumerator(ev, view.GetChair(0), view.GetChair(1),
                    System.Array.Empty<RocketChair3D>(), cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot),
                    cam, rt, tex, frameDir, ref frameIdx, 180);
                view.CardVfx.ClearVfx();
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded GiftBoom clip: {frameIdx} frames, {cues.Count} cues");
        }

        /// <summary>Captures 24 FPS preview of the upgraded Phát Súng Bất Ngờ sniper action animation.</summary>
        public static void RenderSniperOnly()
        {
            const int fps = 24;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "sniper_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            var cues = new List<string>();
            int frameIdx = 0;
            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            Text statusText = null;
            foreach (Text t in view.GetComponentsInChildren<Text>(true))
                if (t.name == "CapTxt") { statusText = t; break; }

            var ev = MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.PhatSungBatNgo, 0, 2,
                "PHÁT SÚNG BẤT NGỜ (Nâng cấp) — Chỉ tay, khóa tâm ngắm đỏ, xạ thủ bắn tỉa giật nòng văng vỏ đạn, 2 lá bài siêu thanh đập giật ngửa!", count: 2);
            if (statusText != null) statusText.text = ev.Summary;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketCardVfx3D.OverrideDeltaTime = dt;
            try
            {
                StepRoutine(view.CardVfx.CreateEventEnumerator(ev, view.GetChair(0), view.GetChair(2),
                    System.Array.Empty<RocketChair3D>(), cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot),
                    cam, rt, tex, frameDir, ref frameIdx, 180);
                view.CardVfx.ClearVfx();
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded Sniper clip: {frameIdx} frames, {cues.Count} cues");
        }

        /// <summary>Captures 24 FPS preview of the upgraded Chích Điện high-voltage electric shock animation.</summary>
        public static void RenderElectricShockOnly()
        {
            const int fps = 24;
            const float dt = 1f / fps;
            const int width = 960;
            const int height = 540;

            Scene scene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            string frameDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "electric_frames"));
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            Warmup(cam);

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            var cues = new List<string>();
            int frameIdx = 0;
            audio.OnClipTriggered = (clip, vol) =>
            {
                float tSec = frameIdx * dt;
                cues.Add($"{{\"time\":{tSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},\"clip\":\"{clip}\",\"vol\":{vol.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}");
            };

            Text statusText = null;
            foreach (Text t in view.GetComponentsInChildren<Text>(true))
                if (t.name == "CapTxt") { statusText = t; break; }

            var ev = MakeReelEv(RocketAnimEventKind.ElectricShockStart, RocketCardType.ChichDien, 0, 1,
                "CHÍCH ĐIỆN (Nâng cấp) — 2 bóng đen bước tới dí dùi cui điện, 6 tia sét cao áp phóng thật, nhấp nháy X-quang bộ xương + tia lửa!");
            if (statusText != null) statusText.text = ev.Summary;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RocketCardVfx3D.OverrideDeltaTime = dt;
            try
            {
                StepRoutine(view.CardVfx.CreateEventEnumerator(ev, view.GetChair(0), view.GetChair(1),
                    System.Array.Empty<RocketChair3D>(), cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot),
                    cam, rt, tex, frameDir, ref frameIdx, 180);
                view.CardVfx.ClearVfx();
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                audio.OnClipTriggered = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            string json = "{\"fps\":" + fps + ",\"frames\":" + frameIdx + ",\"cues\":[" + string.Join(",", cues) + "]}";
            File.WriteAllText(Path.Combine(frameDir, "audio_cues.json"), json, Encoding.UTF8);
            Debug.Log($"[GheTenLua] Recorded Electric clip: {frameIdx} frames, {cues.Count} cues");
        }

        /// <summary>
        /// Renders: (1) Close-up showcase of all 12 fluffy plush Zodiac characters,
        /// (2) Chest-POV table gameplay view with fluffy characters,
        /// (3) Representative peak keyframes of the newly upgraded animations.
        /// </summary>
        public static void RenderPlushAndUpgradedAnims()
        {
            string outDir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Tools", "FullGamePreviews", "plush_upgrade"));
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);

            // Ensure custom PlushVelvetFur shader is imported & linked into Resources material!
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureShadersIncluded("Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "GheTenLua/PlushVelvetFur");

            // 1. Render all 12 fluffy plush Zodiac characters in a crisp 4x3 studio portrait lineup!
            Scene studio = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject camGo = new GameObject("StudioCam");
            camGo.tag = "MainCamera";
            Camera studioCam = camGo.AddComponent<Camera>();
            studioCam.clearFlags = CameraClearFlags.SolidColor;
            studioCam.backgroundColor = new Color(0.11f, 0.13f, 0.20f);
            studioCam.fieldOfView = 34f;
            studioCam.transform.position = new Vector3(0f, 3.1f, 11.4f);
            studioCam.transform.LookAt(new Vector3(0f, 2.75f, 0f));

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.42f, 0.48f);
            GameObject kl = new GameObject("KeyLight");
            kl.transform.rotation = Quaternion.Euler(32f, 148f, 0f);
            Light l = kl.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = new Color(1f, 0.96f, 0.88f);
            l.intensity = 1.45f;

            var builder = new ZodiacCharacter3DBuilder();
            ZodiacPose[] studioPoses =
            {
                ZodiacPose.PeaceSign, ZodiacPose.Pointing, ZodiacPose.PanicFuse1, ZodiacPose.Begging,
                ZodiacPose.CastingMagic, ZodiacPose.PhoneWhistle, ZodiacPose.HappyJump, ZodiacPose.GoofyDance,
                ZodiacPose.HoldUmbrella, ZodiacPose.LookLeft, ZodiacPose.FanningSelf, ZodiacPose.ButtThudDizzy
            };
            for (int i = 0; i < 12; i++)
            {
                int col = i % 4;
                int row = i / 4;
                GameObject ch = builder.BuildCharacter(i);
                ch.transform.position = new Vector3((col - 1.5f) * 2.45f, (2 - row) * 2.15f + 0.1f, 0f);
                ch.transform.rotation = Quaternion.Euler(0f, (col - 1.5f) * -6f, 0f);
                ZodiacPlushAnimator pa = ch.GetComponent<ZodiacPlushAnimator>();
                if (pa != null)
                {
                    pa.SetPose(studioPoses[i], 1f, true);
                    for (int s = 0; s < 22; s++) pa.Step(1f / 30f);
                }
            }

            RenderTexture rt12 = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            Texture2D tex12 = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            Warmup(studioCam);
            CaptureJpg(studioCam, rt12, tex12, Path.Combine(outDir, "plush_12_zodiac.jpg"));
            studioCam.targetTexture = null;
            rt12.Release();
            Object.DestroyImmediate(rt12);
            Object.DestroyImmediate(tex12);
            builder.Dispose();

            // 2. Render Chest-POV Gameplay Table + Peak Keyframes of natural articulated card animations!
            Scene gameScene = BuildScene(out GheTenLuaGameView view);
            Camera cam = Camera.main;
            view.InitializeAll();
            Canvas canvas = view.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.0f;
            view.ShowAnimationShowcase();
            Warmup(cam);

            RenderTexture rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Texture2D tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            CaptureJpg(cam, rt, tex, Path.Combine(outDir, "table_chest_plush.jpg"));

            RocketAudioManager audio = view.GetComponent<RocketAudioManager>();
            RocketCardVfx3D.OverrideDeltaTime = 1f / 20f;
            try
            {
                var demos = new (string name, RocketAnimEvent ev, int targetFrame, RocketChair3D[] extras)[]
                {
                    ("cancel_look", MakeReelEv(RocketAnimEventKind.CancelMeme, RocketCardType.ChanDon, 1, 1, "KHÔNG PÉ ƠI"), 12, System.Array.Empty<RocketChair3D>()),
                    ("cancel_peace", MakeReelEv(RocketAnimEventKind.CancelMeme, RocketCardType.ChanDon, 1, 1, "KHÔNG PÉ ƠI"), 36, System.Array.Empty<RocketChair3D>()),
                    ("dap_lua_fan", MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.DapLua, 1, 1, "DẬP LỬA"), 68, System.Array.Empty<RocketChair3D>()),
                    ("ai_biet_phone", MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.AiBietGiDau, 1, 1, "AI BIẾT GÌ ĐÂU"), 26, System.Array.Empty<RocketChair3D>()),
                    ("an_may_beg", MakeReelEv(RocketAnimEventKind.CardEffect, RocketCardType.AnMay, 1, 2, "ĂN MÀY"), 14, System.Array.Empty<RocketChair3D>()),
                    ("rain_umbrella", MakeReelEv(RocketAnimEventKind.RainLightningStrike, RocketCardType.HoiChieuTroiMua, 0, 1, "HỒI CHIỀU TRỜI MƯA"), 24, new[]{view.GetChair(0), view.GetChair(1), view.GetChair(2), view.GetChair(3)})
                };

                foreach (var d in demos)
                {
                    IEnumerator root = view.CardVfx.CreateEventEnumerator(d.ev, view.GetChair(d.ev.ActorId), view.GetChair(d.ev.TargetId),
                        d.extras, cam, new Vector3(-1.35f, 0.90f, -0.1f), audio, view.StageRoot);
                    var stack = new Stack<IEnumerator>();
                    stack.Push(root);
                    int f = 0;
                    while (stack.Count > 0 && f <= d.targetFrame + 2)
                    {
                        IEnumerator top = stack.Peek();
                        if (top.MoveNext())
                        {
                            if (top.Current is IEnumerator nested) stack.Push(nested);
                            else
                            {
                                if (f == d.targetFrame)
                                    CaptureJpg(cam, rt, tex, Path.Combine(outDir, $"anim_{d.name}.jpg"));
                                f++;
                            }
                        }
                        else stack.Pop();
                    }
                    view.CardVfx.ClearVfx();
                }
            }
            finally
            {
                RocketCardVfx3D.OverrideDeltaTime = -1f;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }
            Debug.Log($"[GheTenLua] Rendered plush 12-Zodiac showcase + 6 upgraded animation frames to {outDir}");
        }

        private static void StepRoutine(IEnumerator root, Camera cam, RenderTexture rt, Texture2D tex, string frameDir, ref int frameIdx, int maxFrames)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(root);
            int guard = 0;
            while (stack.Count > 0 && guard++ < maxFrames)
            {
                IEnumerator top = stack.Peek();
                if (top.MoveNext())
                {
                    if (top.Current is IEnumerator nested) stack.Push(nested);
                    else { CaptureJpg(cam, rt, tex, Path.Combine(frameDir, $"frame_{frameIdx:D5}.jpg")); frameIdx++; }
                }
                else stack.Pop();
            }
        }

        private static RocketAnimEvent MakeReelEv(RocketAnimEventKind kind, RocketCardType card, int actor, int target, string summary,
            int variant = 0, int count = 0, int[] extra = null)
        {
            return new RocketAnimEvent
            {
                SeqId = 1,
                Kind = (int)kind,
                CardType = (int)card,
                CardVariant = variant,
                ActorId = actor,
                TargetId = target,
                ExtraTargetIds = extra ?? System.Array.Empty<int>(),
                CountValue = count,
                Summary = summary
            };
        }

        private static void CaptureJpg(Camera cam, RenderTexture rt, Texture2D tex, string path)
        {
            Canvas.ForceUpdateCanvases();
            RenderTexture prev = RenderTexture.active;
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            cam.Render();
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToJPG(88));
        }

        private static Scene BuildScene(out GheTenLuaGameView view)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.055f, 0.075f, 0.135f);
            camGo.transform.position = new Vector3(0f, 8.6f, -13.4f);
            camGo.transform.LookAt(new Vector3(0f, 0.7f, 0.35f));
            camGo.AddComponent<AudioListener>();

            GameObject controller = new GameObject("GheTenLuaGame");
            view = controller.AddComponent<GheTenLuaGameView>();
            return scene;
        }

        private static void Warmup(Camera cam)
        {
            RenderTexture rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        private static void Capture(Camera cam, int w, int h, string path)
        {
            Canvas.ForceUpdateCanvases();
            RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            RenderTexture prev = RenderTexture.active;
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            cam.Render();

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();

            cam.targetTexture = null;
            RenderTexture.active = prev;

            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
