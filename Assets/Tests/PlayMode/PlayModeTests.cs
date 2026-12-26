using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Application;
using TikTokBattleChaos.Presentation;

namespace TikTokBattleChaos.Tests.PlayMode
{
    [TestFixture]
    public class PlayModeTests
    {
        private GameObject _runnerObj;
        private SimulationRunner _runner;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _runnerObj = new GameObject("Test_SimulationRunner");
            _runner = _runnerObj.AddComponent<SimulationRunner>();
            _runner.Initialize();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_runnerObj != null)
            {
                Object.DestroyImmediate(_runnerObj);
            }
            var env = GameObject.Find("Environment");
            if (env != null) Object.DestroyImmediate(env);
            var ui = GameObject.Find("BattleUI");
            if (ui != null) Object.DestroyImmediate(ui);
            var units = GameObject.Find("UnitsContainer");
            if (units != null) Object.DestroyImmediate(units);
            var redBase = GameObject.Find("RedBaseView");
            if (redBase != null) Object.DestroyImmediate(redBase);
            var blueBase = GameObject.Find("BlueBaseView");
            if (blueBase != null) Object.DestroyImmediate(blueBase);

            yield return null;
        }

        // 1. Chạy 10 vs 10
        [UnityTest]
        public IEnumerator Test01_Run10v10Match()
        {
            _runner.StartBattle(10);
            yield return null;

            Assert.AreEqual(20, _runner.MatchManager.World.Units.Count, "10 vs 10 should have 20 units.");
            Assert.AreEqual(20, _runner.UnitViews.Count, "Should have 20 UnitViews instantiated.");

            for (int i = 0; i < 15; i++)
            {
                _runner.MatchManager.Tick(0.05f);
                yield return null;
            }

            Assert.AreEqual(MatchState.InProgress, _runner.MatchManager.World.MatchRules.State);
        }

        // 2. Chạy 15 vs 15
        [UnityTest]
        public IEnumerator Test02_Run15v15Match()
        {
            _runner.StartBattle(15);
            yield return null;

            Assert.AreEqual(30, _runner.MatchManager.World.Units.Count, "15 vs 15 should have 30 units.");
            Assert.AreEqual(30, _runner.UnitViews.Count);

            for (int i = 0; i < 15; i++)
            {
                _runner.MatchManager.Tick(0.05f);
                yield return null;
            }

            Assert.AreEqual(MatchState.InProgress, _runner.MatchManager.World.MatchRules.State);
        }

        // 3. Chạy 20 vs 20
        [UnityTest]
        public IEnumerator Test03_Run20v20Match()
        {
            _runner.StartBattle(20);
            yield return null;

            Assert.AreEqual(40, _runner.MatchManager.World.Units.Count, "20 vs 20 should have 40 units.");
            Assert.AreEqual(40, _runner.UnitViews.Count);

            for (int i = 0; i < 15; i++)
            {
                _runner.MatchManager.Tick(0.05f);
                yield return null;
            }

            Assert.AreEqual(MatchState.InProgress, _runner.MatchManager.World.MatchRules.State);
        }

        // 4. Chạy 25 vs 25 (Tổng 50 chiến binh)
        [UnityTest]
        public IEnumerator Test04_Run25v25Match()
        {
            _runner.StartBattle(25);
            yield return null;

            Assert.AreEqual(50, _runner.MatchManager.World.Units.Count, "25 vs 25 should have 50 units.");
            Assert.AreEqual(50, _runner.UnitViews.Count);

            for (int i = 0; i < 20; i++)
            {
                _runner.MatchManager.Tick(0.05f);
                yield return null;
            }

            Assert.AreEqual(MatchState.InProgress, _runner.MatchManager.World.MatchRules.State);
        }

        // 5. Kiểm tra camera
        [UnityTest]
        public IEnumerator Test05_CameraAdaptsToBounds()
        {
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera must exist.");
            Assert.IsTrue(cam.orthographic, "Camera must be Orthographic.");

            var camCtrl = cam.GetComponent<CameraController>();
            Assert.IsNotNull(camCtrl, "CameraController must be attached to MainCamera.");
            Assert.Greater(cam.orthographicSize, 5f, "Camera orthographic size must encompass arena.");
            yield return null;
        }

        // 6. Kiểm tra giao diện 16:9
        [UnityTest]
        public IEnumerator Test06_UIAdaptsTo16x9()
        {
            var cam = Camera.main;
            var camCtrl = cam.GetComponent<CameraController>();
            camCtrl.SetAspectRatioMode(ScreenAspectRatioMode.PC_16_9);
            yield return null;

            Assert.AreEqual(ScreenAspectRatioMode.PC_16_9, camCtrl.CurrentMode);
            Assert.Greater(cam.orthographicSize, 10f);
        }

        // 7. Kiểm tra giao diện 9:16
        [UnityTest]
        public IEnumerator Test07_UIAdaptsTo9x16()
        {
            var cam = Camera.main;
            var camCtrl = cam.GetComponent<CameraController>();
            camCtrl.SetAspectRatioMode(ScreenAspectRatioMode.TikTok_9_16);
            yield return null;

            Assert.AreEqual(ScreenAspectRatioMode.TikTok_9_16, camCtrl.CurrentMode);
            Assert.Greater(cam.orthographicSize, 10f);
        }

        // 8. Kiểm tra kết thúc trận
        [UnityTest]
        public IEnumerator Test08_MatchEndConditionTriggers()
        {
            _runner.StartBattle(10);
            yield return null;

            // Trigger end condition by destroying Red base
            _runner.MatchManager.World.RedBase.TakeDamage(2500f);
            _runner.MatchManager.Tick(0.05f);
            yield return null;

            Assert.AreEqual(MatchState.Finished, _runner.MatchManager.World.MatchRules.State);
            Assert.AreEqual(MatchResult.BlueVictory, _runner.MatchManager.World.MatchRules.Result);
        }

        // 9. Kiểm tra Restart
        [UnityTest]
        public IEnumerator Test09_RestartResetsPlayModeState()
        {
            _runner.StartBattle(10);
            yield return null;

            _runner.MatchManager.World.RedBase.TakeDamage(2500f);
            _runner.MatchManager.Tick(0.05f);
            yield return null;
            Assert.AreEqual(MatchState.Finished, _runner.MatchManager.World.MatchRules.State);

            _runner.RestartBattle();
            yield return null;

            Assert.AreEqual(MatchState.InProgress, _runner.MatchManager.World.MatchRules.State);
            Assert.AreEqual(MatchRules.DefaultBaseHp, _runner.MatchManager.World.RedBase.CurrentHp);
            Assert.AreEqual(20, _runner.UnitViews.Count);
        }

        // 10. Kiểm tra không còn projectile hoặc AI chạy sau khi kết thúc
        [UnityTest]
        public IEnumerator Test10_NoProjectilesOrAiRunAfterMatchEnd()
        {
            _runner.StartBattle(15);
            yield return null;

            // Destroy Blue base
            _runner.MatchManager.World.BlueBase.TakeDamage(2500f);
            _runner.MatchManager.Tick(0.05f);
            yield return null;

            Assert.AreEqual(MatchState.Finished, _runner.MatchManager.World.MatchRules.State);
            Assert.AreEqual(0, _runner.MatchManager.World.CombatSystem.ActiveProjectiles.Count, "Projectiles must be cleared when match ends.");

            for (int i = 0; i < _runner.MatchManager.World.Units.Count; i++)
            {
                var unit = _runner.MatchManager.World.Units[i];
                if (unit.IsAlive)
                {
                    Assert.AreEqual(AiState.Idle, unit.State, "Living units must stop fighting and enter Idle state.");
                    Assert.AreEqual(Vector2.zero, unit.Velocity, "Units velocity must be zero.");
                }
            }
        }
    }
}
