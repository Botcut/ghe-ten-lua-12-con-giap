using System.Collections.Generic;
using UnityEngine;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Application;
using TikTokBattleChaos.Integration;

namespace TikTokBattleChaos.Presentation
{
    public class SimulationRunner : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private int _defaultTeamSize = 15;
        [SerializeField] private int _randomSeed = 42;
        [SerializeField] private float _fixedSimulationDt = 0.05f;

        [Header("References")]
        [SerializeField] private CameraController _cameraController;
        [SerializeField] private BattleUIManager _uiManager;

        private MatchManager _matchManager;
        private readonly List<UnitView> _unitViews = new List<UnitView>();
        private readonly List<ProjectileView> _projectileViews = new List<ProjectileView>();
        private BaseView _redBaseView;
        private BaseView _blueBaseView;
        private GameObject _environmentRoot;

        public MatchManager MatchManager => _matchManager;
        public IReadOnlyList<UnitView> UnitViews => _unitViews;

        public void Initialize()
        {
            if (_matchManager != null) return;
            EnsureDependencies();
            BuildEnvironment();
            SetupMatchManager();
            SetupUI();
        }

        private void Awake()
        {
            Initialize();
        }

        private void EnsureDependencies()
        {
            if (_cameraController == null)
            {
                var cam = Camera.main;
                if (cam == null)
                {
                    var camObj = new GameObject("Main Camera");
                    cam = camObj.AddComponent<Camera>();
                    camObj.tag = "MainCamera";
                }
                _cameraController = cam.GetComponent<CameraController>();
                if (_cameraController == null)
                {
                    _cameraController = cam.gameObject.AddComponent<CameraController>();
                }
            }

            if (_uiManager == null)
            {
                var uiObj = new GameObject("BattleUI");
                _uiManager = uiObj.AddComponent<BattleUIManager>();
                _uiManager.Initialize();
            }
        }

        private void SetupMatchManager()
        {
            _matchManager = new MatchManager(_defaultTeamSize, _randomSeed, _fixedSimulationDt);
            _matchManager.OnMatchEnded += HandleMatchEnded;
            _matchManager.World.CombatSystem.OnProjectileSpawned += HandleProjectileSpawned;
        }

        private void SetupUI()
        {
            _uiManager.OnStartBattleRequested += StartBattle;
            _uiManager.OnRestartRequested += RestartBattle;
            _uiManager.OnMainMenuRequested += ReturnToMainMenu;
            _uiManager.OnAspectRatioChanged += HandleAspectRatioChanged;
        }

        public void StartBattle(int teamSize)
        {
            if (_matchManager == null) Initialize();
            ClearBattleViews();

            _matchManager.StartMatch(teamSize);
            SpawnBaseViews();
            SpawnUnitViews();

            _uiManager.ShowHUD();
        }

        public void RestartBattle()
        {
            ClearBattleViews();

            _matchManager.RestartMatch();
            SpawnBaseViews();
            SpawnUnitViews();

            _uiManager.ShowHUD();
        }

        public void ReturnToMainMenu()
        {
            ClearBattleViews();
            _matchManager.World.Reset();
            _uiManager.ShowMainMenu();
        }

        private void HandleAspectRatioChanged(ScreenAspectRatioMode mode)
        {
            if (_cameraController != null)
            {
                _cameraController.SetAspectRatioMode(mode);
            }
        }

        private void HandleMatchEnded(MatchStatistics stats)
        {
            _uiManager.ShowResultScreen(stats);
        }

        private void HandleProjectileSpawned(Projectile projectile)
        {
            var pObj = new GameObject($"Proj_{projectile.Id}");
            var pView = pObj.AddComponent<ProjectileView>();
            pView.Initialize(projectile);
            _projectileViews.Add(pView);
        }

        private void FixedUpdate()
        {
            if (_matchManager != null && _matchManager.World.MatchRules.State == MatchState.InProgress)
            {
                _matchManager.Tick(Time.fixedDeltaTime);
            }
        }

        private void Update()
        {
            if (_matchManager == null) return;

            // Update Projectiles views
            for (int i = _projectileViews.Count - 1; i >= 0; i--)
            {
                var pv = _projectileViews[i];
                if (pv == null || !pv.gameObject.activeSelf || pv.Projectile == null || !pv.Projectile.IsActive)
                {
                    if (pv != null) Destroy(pv.gameObject);
                    _projectileViews.RemoveAt(i);
                }
                else
                {
                    pv.Refresh();
                }
            }

            // Update HUD
            var world = _matchManager.World;
            if (world.MatchRules.State == MatchState.InProgress)
            {
                _uiManager.UpdateHUD(
                    world.MatchRules.TimeRemaining,
                    world.RedBase.CurrentHp,
                    world.BlueBase.CurrentHp,
                    world.GetTeamAliveCount(TeamId.Red),
                    world.GetTeamAliveCount(TeamId.Blue),
                    world.GetTeamKills(TeamId.Red),
                    world.GetTeamKills(TeamId.Blue),
                    world.MatchRules.State
                );
            }
        }

        private void SpawnUnitViews()
        {
            _unitViews.Clear();
            var units = _matchManager.World.Units;

            var container = new GameObject("UnitsContainer");

            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                var unitObj = new GameObject(unit.DisplayName);
                unitObj.transform.SetParent(container.transform, false);

                var view = unitObj.AddComponent<UnitView>();
                view.Initialize(unit);
                _unitViews.Add(view);
            }
        }

        private void SpawnBaseViews()
        {
            if (_redBaseView == null)
            {
                var redObj = new GameObject("RedBaseView");
                _redBaseView = redObj.AddComponent<BaseView>();
                _redBaseView.Initialize(_matchManager.World.RedBase);
            }

            if (_blueBaseView == null)
            {
                var blueObj = new GameObject("BlueBaseView");
                _blueBaseView = blueObj.AddComponent<BaseView>();
                _blueBaseView.Initialize(_matchManager.World.BlueBase);
            }
        }

        private void ClearBattleViews()
        {
            for (int i = 0; i < _unitViews.Count; i++)
            {
                if (_unitViews[i] != null) Destroy(_unitViews[i].gameObject);
            }
            _unitViews.Clear();

            for (int i = 0; i < _projectileViews.Count; i++)
            {
                if (_projectileViews[i] != null) Destroy(_projectileViews[i].gameObject);
            }
            _projectileViews.Clear();

            var container = GameObject.Find("UnitsContainer");
            if (container != null) Destroy(container);
        }

        private void BuildEnvironment()
        {
            if (_environmentRoot != null) return;
            _environmentRoot = new GameObject("Environment");

            // Ground background
            var groundObj = new GameObject("Ground");
            groundObj.transform.SetParent(_environmentRoot.transform, false);
            var groundRenderer = groundObj.AddComponent<SpriteRenderer>();
            groundRenderer.sprite = SpriteFactory.GetGroundSprite();
            groundRenderer.drawMode = SpriteDrawMode.Tiled;
            groundRenderer.size = new Vector2(38f, 22f);
            groundRenderer.sortingOrder = -10;

            // Arena border
            CreateArenaBoundaryVisuals(_environmentRoot.transform);

            // Obstacles
            var obsList = _matchManager?.World?.Obstacles;
            if (obsList != null)
            {
                for (int i = 0; i < obsList.Count; i++)
                {
                    var obs = obsList[i];
                    var obsObj = new GameObject($"Obstacle_{i}");
                    obsObj.transform.SetParent(_environmentRoot.transform, false);
                    obsObj.transform.position = new Vector3(obs.center.x, obs.center.y, 0f);

                    var sr = obsObj.AddComponent<SpriteRenderer>();
                    sr.sprite = SpriteFactory.GetObstacleSprite();
                    sr.drawMode = SpriteDrawMode.Tiled;
                    sr.size = new Vector2(obs.width, obs.height);
                    sr.sortingOrder = 3;
                }
            }
        }

        private void CreateArenaBoundaryVisuals(Transform parent)
        {
            // Simple visual border lines
            GameObject border = new GameObject("ArenaBorder");
            border.transform.SetParent(parent, false);

            CreateBorderLine(border.transform, new Vector3(0f, 10.5f, 0f), new Vector2(38f, 0.4f), new Color(0.8f, 0.8f, 0.8f, 0.5f));
            CreateBorderLine(border.transform, new Vector3(0f, -10.5f, 0f), new Vector2(38f, 0.4f), new Color(0.8f, 0.8f, 0.8f, 0.5f));
            CreateBorderLine(border.transform, new Vector3(-18.5f, 0f, 0f), new Vector2(0.4f, 21.4f), new Color(0.9f, 0.3f, 0.3f, 0.5f));
            CreateBorderLine(border.transform, new Vector3(18.5f, 0f, 0f), new Vector2(0.4f, 21.4f), new Color(0.3f, 0.5f, 0.9f, 0.5f));

            // Center dividing clash line (dashed or faint)
            CreateBorderLine(border.transform, new Vector3(0f, 0f, 0f), new Vector2(0.15f, 20f), new Color(1f, 1f, 1f, 0.2f));
        }

        private void CreateBorderLine(Transform parent, Vector3 pos, Vector2 size, Color color)
        {
            var lineObj = new GameObject("Line");
            lineObj.transform.SetParent(parent, false);
            lineObj.transform.position = pos;
            var sr = lineObj.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteFactory.GetObstacleSprite();
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.size = size;
            sr.color = color;
            sr.sortingOrder = -5;
        }

        // --- Extensibility & Internal Verification Methods (Section 10) ---
        public void ApplyTestBuffToUnit(int unitId, BuffStatType statType, float multiplier, float duration)
        {
            var buff = new BuffInstance($"TestBuff_{statType}", statType, multiplier, 0f, duration);
            _matchManager.Buffs.ApplyBuffToUnit(unitId, buff);
        }

        public void ApplyTestBuffToTeam(TeamId team, BuffStatType statType, float multiplier, float duration)
        {
            var buff = new BuffInstance($"TeamBuff_{team}_{statType}", statType, multiplier, 0f, duration);
            _matchManager.Buffs.ApplyBuffToTeam(team, buff);
        }
    }
}
