using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.EventSystems;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Application;
using TikTokBattleChaos.Presentation;
using Debug = UnityEngine.Debug;

namespace TikTokBattleChaos.Editor
{
    public static class SceneBuilderHelper
    {
        [MenuItem("TikTokBattleChaos/Setup Battle Scene")]
        public static void SetupBattleScene()
        {
            Debug.Log("[SceneBuilder] Creating BattleScene...");

            // Create new empty scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Main Camera
            var camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.position = new Vector3(0f, 0f, -10f);
            var cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 12f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 1f);
            camObj.AddComponent<AudioListener>();
            var camController = camObj.AddComponent<CameraController>();

            // 2. Event System for UI interactions
            var eventSystemObj = new GameObject("EventSystem");
            eventSystemObj.AddComponent<EventSystem>();
            eventSystemObj.AddComponent<StandaloneInputModule>();

            // 3. Battle UI Manager
            var uiObj = new GameObject("BattleUIManager");
            var uiManager = uiObj.AddComponent<BattleUIManager>();

            // 4. Simulation Runner
            var runnerObj = new GameObject("SimulationRunner");
            var runner = runnerObj.AddComponent<SimulationRunner>();

            // Link references via SerializedObject
            var serializedRunner = new SerializedObject(runner);
            var camProp = serializedRunner.FindProperty("_cameraController");
            if (camProp != null) camProp.objectReferenceValue = camController;
            var uiProp = serializedRunner.FindProperty("_uiManager");
            if (uiProp != null) uiProp.objectReferenceValue = uiManager;
            serializedRunner.ApplyModifiedProperties();

            // Save Scene
            string scenePath = "Assets/Scenes/BattleScene.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log($"[SceneBuilder] Successfully saved scene to {scenePath}");

            // Configure EditorBuildSettings
            var scenes = new EditorBuildSettingsScene[]
            {
                new EditorBuildSettingsScene(scenePath, true)
            };
            EditorBuildSettings.scenes = scenes;
            Debug.Log($"[SceneBuilder] EditorBuildSettings updated with {scenePath}");
        }

        [MenuItem("TikTokBattleChaos/Run Performance Benchmark 50 Units")]
        public static void RunPerformanceBenchmark50Units()
        {
            Debug.Log("=== STARTING 50-UNIT (25 VS 25) PERFORMANCE BENCHMARK ===");

            int teamSize = 25; // 25 vs 25 = 50 units
            int seed = 42;
            float dt = 0.05f; // 20 ticks per second
            float benchmarkDuration = 60.0f; // 60 seconds
            int totalTicks = Mathf.RoundToInt(benchmarkDuration / dt); // 1200 ticks

            var match = new MatchManager(teamSize, seed, dt);
            match.StartMatch(teamSize);

            long startMem = GC.GetTotalMemory(true);
            var sw = Stopwatch.StartNew();

            int totalDamageEvents = 0;
            int totalBaseDamageEvents = 0;

            match.World.DamageResolver.OnDamageDealt += (attacker, target, damage, isAoE) => totalDamageEvents++;
            match.World.DamageResolver.OnDamageToBaseDealt += (attacker, targetBase, damage) => totalBaseDamageEvents++;

            for (int tick = 0; tick < totalTicks; tick++)
            {
                if (match.World.MatchRules.State != MatchState.InProgress)
                {
                    Debug.Log($"[Benchmark] Match concluded early at tick {tick} ({tick * dt:F1}s)");
                    break;
                }

                match.Tick(dt);
            }

            sw.Stop();
            long endMem = GC.GetTotalMemory(false);
            long memDiff = endMem - startMem;

            double totalSeconds = sw.Elapsed.TotalSeconds;
            double avgTickMs = (sw.Elapsed.TotalMilliseconds) / totalTicks;
            double simSpeedupRatio = benchmarkDuration / totalSeconds;
            double equivalentFps = 1000.0 / avgTickMs;

            Debug.Log("=== 50-UNIT BENCHMARK RESULTS ===");
            Debug.Log($"Total Units: {match.World.Units.Count} (25 Red vs 25 Blue)");
            Debug.Log($"Simulated Time: {benchmarkDuration:F1} seconds ({totalTicks} ticks @ dt={dt}s)");
            Debug.Log($"Execution Time (Wall-clock): {sw.ElapsedMilliseconds} ms ({totalSeconds:F3}s)");
            Debug.Log($"Simulation Speedup: {simSpeedupRatio:F1}x faster than real-time");
            Debug.Log($"Average Tick Duration: {avgTickMs:F4} ms per tick");
            Debug.Log($"Theoretical Max Simulation FPS: {equivalentFps:F0} TPS");
            Debug.Log($"Total Unit Damage Events: {totalDamageEvents}");
            Debug.Log($"Total Base Damage Events: {totalBaseDamageEvents}");
            Debug.Log($"Red Team Remaining: {match.World.GetTeamAliveCount(TeamId.Red)} | Kills: {match.World.GetTeamKills(TeamId.Red)} | Base HP: {match.World.RedBase.CurrentHp}");
            Debug.Log($"Blue Team Remaining: {match.World.GetTeamAliveCount(TeamId.Blue)} | Kills: {match.World.GetTeamKills(TeamId.Blue)} | Base HP: {match.World.BlueBase.CurrentHp}");
            Debug.Log($"Match State: {match.World.MatchRules.State}");
            Debug.Log($"Net Memory Allocation during 1200 ticks: {memDiff / 1024.0:F2} KB ({(memDiff / (double)totalTicks):F2} bytes/tick)");
            Debug.Log("=================================");
        }
    }
}
