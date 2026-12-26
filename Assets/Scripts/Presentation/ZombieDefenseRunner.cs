using System;
using System.Collections.Generic;
using TikTokBattleChaos.Integration;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Vertical survival prototype where TikTok LIVE comments directly command the shelter defenses.
    /// Gifts repair the shelter; every fifth gift briefly boosts sentry fire rate.
    /// </summary>
    public sealed class ZombieDefenseRunner : MonoBehaviour
    {
        private const int MaxWaves = 5;
        private const int MaxWeaponLevel = 5;
        private const float MaxShelterHp = 1000f;
        private const float LiveShotGlobalCooldown = 0.65f;
        private const float LiveHealGlobalCooldown = 3f;
        private const float LiveUpgradeGlobalCooldown = 6f;
        private static readonly Color BackgroundColor = new Color(0.035f, 0.055f, 0.075f);

        private readonly List<ZombieAgent> _zombies = new List<ZombieAgent>();
        private readonly List<BulletAgent> _bullets = new List<BulletAgent>();
        private readonly List<TurretAgent> _turrets = new List<TurretAgent>();
        private readonly List<Sprite> _createdSprites = new List<Sprite>();
        private readonly List<Texture2D> _createdTextures = new List<Texture2D>();
        private readonly Dictionary<string, float> _liveCommandCooldowns = new Dictionary<string, float>();
        private readonly Dictionary<string, int> _liveDefenders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private Camera _camera;
        private TikFinityLiveEventSource _liveSource;
        private MockLiveEventSource _mockSource;
        private Canvas _canvas;
        private GameObject _titlePanel;
        private GameObject _hudPanel;
        private GameObject _resultPanel;
        private Text _waveText;
        private Text _hpText;
        private Text _connectionText;
        private Text _liveActionText;
        private Text _liveDefendersText;
        private Text _resultText;
        private Text _overdriveText;
        private Text _weaponText;
        private Text _scrapText;
        private Sprite _groundSprite;
        private Sprite _zombieSprite;
        private Sprite _turretSprite;
        private Sprite _bulletSprite;
        private Sprite _shelterSprite;

        private bool _isRunning;
        private float _shelterHp;
        private float _spawnTimer;
        private float _intermissionTimer;
        private float _overdriveTimer;
        private int _wave;
        private int _zombiesToSpawn;
        private int _spawnedThisWave;
        private int _totalKills;
        private int _supportCharge;
        private int _scrap;
        private int _weaponLevel = 1;
        private bool _waveRewardGranted;
        private float _nextLiveShotTime;
        private float _nextLiveHealTime;
        private float _nextLiveUpgradeTime;
        private string _lastLiveAction = "LIVE: !bắn · !hồi máu · !nâng cấp";

        private enum LiveCommand
        {
            None,
            Shoot,
            Heal,
            Upgrade
        }

        private sealed class ZombieAgent
        {
            public GameObject Object;
            public SpriteRenderer Renderer;
            public float Hp;
            public float Speed;
            public float BiteDamage;
            public float BiteCooldown;
        }

        private sealed class TurretAgent
        {
            public GameObject Object;
            public float FireCooldown;
        }

        private sealed class BulletAgent
        {
            public GameObject Object;
            public ZombieAgent Target;
            public float Speed;
            public float Damage;
        }

        private void Start()
        {
            ConfigureCamera();
            PrepareInputModule();
            BuildSprites();
            BuildArena();
            BuildInterface();
            InitializeEventSources();
            ShowTitle();
            RefreshConnectionText();
        }

        private void PrepareInputModule()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                GameObject eventSystemObject = new GameObject("EventSystem");
                eventSystem = eventSystemObject.AddComponent<EventSystem>();
            }

            InputSystemUIInputModule inputModule = eventSystem.GetComponent<InputSystemUIInputModule>();
            if (inputModule == null)
            {
                inputModule = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            }

            BaseInputModule[] modules = eventSystem.GetComponents<BaseInputModule>();
            for (int i = 0; i < modules.Length; i++)
            {
                if (modules[i] != inputModule) modules[i].enabled = false;
            }
        }

        private void Update()
        {
            RefreshConnectionText();
            if (!_isRunning) return;

            float dt = Time.deltaTime;
            if (_overdriveTimer > 0f) _overdriveTimer = Mathf.Max(0f, _overdriveTimer - dt);

            UpdateWaveSpawner(dt);
            UpdateZombies(dt);
            UpdateTurrets(dt);
            UpdateBullets(dt);

            if (_shelterHp <= 0f)
            {
                FinishGame(false);
                return;
            }

            if (_wave > MaxWaves)
            {
                FinishGame(true);
                return;
            }

            RefreshHud();
        }

        private void ConfigureCamera()
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                _camera = cameraObject.AddComponent<Camera>();
            }

            _camera.orthographic = true;
            _camera.orthographicSize = 9f;
            _camera.backgroundColor = BackgroundColor;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.transform.position = new Vector3(0f, 0f, -10f);

            const float targetAspect = 9f / 16f;
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : targetAspect;
            if (aspect > targetAspect)
            {
                float width = targetAspect / aspect;
                _camera.rect = new Rect((1f - width) * 0.5f, 0f, width, 1f);
            }
            else
            {
                float height = aspect / targetAspect;
                _camera.rect = new Rect(0f, (1f - height) * 0.5f, 1f, height);
            }
        }

        private void BuildSprites()
        {
            _groundSprite = CreateGroundSprite();
            _zombieSprite = CreateCharacterSprite(new Color(0.33f, 0.72f, 0.43f), true);
            _turretSprite = CreateTurretSprite();
            _bulletSprite = CreateSolidSprite(new Color(1f, 0.76f, 0.35f));
            _shelterSprite = CreateShelterSprite();
        }

        private void BuildArena()
        {
            GameObject ground = new GameObject("RuinedRoad");
            SpriteRenderer groundRenderer = ground.AddComponent<SpriteRenderer>();
            groundRenderer.sprite = _groundSprite;
            groundRenderer.drawMode = SpriteDrawMode.Tiled;
            groundRenderer.size = new Vector2(10f, 18f);
            groundRenderer.sortingOrder = -20;

            CreateStripe("RoadMarkLeft", new Vector2(-4.15f, 0f), new Vector2(0.08f, 18f), new Color(0.55f, 0.26f, 0.14f, 0.55f), -10);
            CreateStripe("RoadMarkRight", new Vector2(4.15f, 0f), new Vector2(0.08f, 18f), new Color(0.55f, 0.26f, 0.14f, 0.55f), -10);
            CreateStripe("SafeZone", new Vector2(0f, -5.1f), new Vector2(7.9f, 0.09f), new Color(0.38f, 0.78f, 0.52f, 0.5f), -5);

            CreateDecoration("Barricade_Left", new Vector2(-3.1f, 1.2f), new Vector2(1.55f, 0.62f), new Color(0.28f, 0.22f, 0.18f), 2);
            CreateDecoration("Barricade_Right", new Vector2(3.1f, 4.0f), new Vector2(1.55f, 0.62f), new Color(0.28f, 0.22f, 0.18f), 2);
            CreateDecoration("Wreck_Left", new Vector2(-3.0f, 6.1f), new Vector2(1.15f, 0.7f), new Color(0.20f, 0.27f, 0.31f), 1);
            CreateDecoration("Wreck_Right", new Vector2(3.0f, -0.8f), new Vector2(1.15f, 0.7f), new Color(0.20f, 0.27f, 0.31f), 1);

            GameObject shelter = new GameObject("LastShelter");
            shelter.transform.position = new Vector3(0f, -7.05f, 0f);
            shelter.transform.localScale = new Vector3(2.5f, 1.35f, 1f);
            SpriteRenderer shelterRenderer = shelter.AddComponent<SpriteRenderer>();
            shelterRenderer.sprite = _shelterSprite;
            shelterRenderer.sortingOrder = 8;

            float[] turretX = { -2.65f, 0f, 2.65f };
            for (int i = 0; i < turretX.Length; i++)
            {
                GameObject turret = new GameObject("Sentry_" + (i + 1));
                turret.transform.position = new Vector3(turretX[i], -4.25f, 0f);
                turret.transform.localScale = new Vector3(1.1f, 1.1f, 1f);
                SpriteRenderer turretRenderer = turret.AddComponent<SpriteRenderer>();
                turretRenderer.sprite = _turretSprite;
                turretRenderer.sortingOrder = 12;
                _turrets.Add(new TurretAgent { Object = turret, FireCooldown = 0.2f * i });
            }

        }

        private void BuildInterface()
        {
            GameObject canvasObject = new GameObject("ZombieDefenseCanvas");
            _canvas = canvasObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.worldCamera = _camera;
            _canvas.planeDistance = 5f;

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            _titlePanel = CreatePanel("TitlePanel", new Color(0.025f, 0.04f, 0.055f, 0.95f));
            CreateText(_titlePanel.transform, "GameTitle", "ĐÊM CUỐI CÙNG", 58, new Vector2(0f, 340f), new Vector2(900f, 150f), new Color(0.88f, 0.95f, 0.89f), TextAnchor.MiddleCenter);
            CreateText(_titlePanel.transform, "GameSubtitle", "Khán giả gõ !bắn, !hồi máu, !nâng cấp để cùng thủ.\nQuà LIVE tiếp tế cho đội sống sót qua 5 đợt.", 30, new Vector2(0f, 150f), new Vector2(880f, 190f), Color.white, TextAnchor.MiddleCenter);
            CreateText(_titlePanel.transform, "GiftHint", "Mỗi quà: hồi 35 máu · Mỗi 5 quà: tăng tốc súng máy", 24, new Vector2(0f, -30f), new Vector2(900f, 90f), new Color(1f, 0.79f, 0.38f), TextAnchor.MiddleCenter);
            CreateButton(_titlePanel.transform, "StartDefense", "BẮT ĐẦU PHÒNG THỦ", new Vector2(0f, -210f), new Vector2(620f, 130f), new Color(0.64f, 0.20f, 0.16f), StartGame);

            _hudPanel = CreatePanel("HudPanel", new Color(0f, 0f, 0f, 0f));
            CreatePanelChild(_hudPanel.transform, "TopBar", new Color(0.02f, 0.03f, 0.04f, 0.78f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 240f), new Vector2(0f, 0f));
            _waveText = CreateText(_hudPanel.transform, "WaveText", "ĐỢT 1/5", 38, new Vector2(0f, 845f), new Vector2(900f, 74f), new Color(0.97f, 0.76f, 0.38f), TextAnchor.MiddleCenter);
            _hpText = CreateText(_hudPanel.transform, "ShelterHpText", "HẦM TRÚ ẨN 1000 / 1000", 30, new Vector2(0f, 775f), new Vector2(900f, 62f), new Color(0.82f, 0.93f, 0.86f), TextAnchor.MiddleCenter);
            _connectionText = CreateText(_hudPanel.transform, "LiveStatusText", "ĐANG KẾT NỐI…", 20, new Vector2(0f, 718f), new Vector2(900f, 48f), new Color(0.68f, 0.79f, 0.75f), TextAnchor.MiddleCenter);
            CreateText(_hudPanel.transform, "ControlHintText", "KHÁN GIẢ LIVE CÙNG THỦ BẰNG LỆNH BÌNH LUẬN", 22, new Vector2(0f, 650f), new Vector2(980f, 52f), new Color(0.63f, 0.91f, 0.82f), TextAnchor.MiddleCenter);
            _overdriveText = CreateText(_hudPanel.transform, "OverdriveText", string.Empty, 25, new Vector2(0f, -420f), new Vector2(900f, 58f), new Color(1f, 0.79f, 0.37f), TextAnchor.MiddleCenter);
            CreateText(_hudPanel.transform, "LiveCommandHintText", "BÌNH LUẬN: !bắn · !hồi máu · !nâng cấp", 22, new Vector2(0f, 505f), new Vector2(980f, 50f), new Color(0.63f, 0.91f, 0.82f), TextAnchor.MiddleCenter);
            _liveActionText = CreateText(_hudPanel.transform, "LiveActionText", _lastLiveAction, 22, new Vector2(0f, -495f), new Vector2(980f, 68f), Color.white, TextAnchor.MiddleCenter);
            _liveDefendersText = CreateText(_hudPanel.transform, "LiveDefendersText", string.Empty, 19, new Vector2(0f, -545f), new Vector2(960f, 50f), new Color(0.72f, 0.85f, 0.79f), TextAnchor.MiddleCenter);
            _weaponText = CreateText(_hudPanel.transform, "WeaponText", string.Empty, 25, new Vector2(0f, -575f), new Vector2(620f, 58f), new Color(0.75f, 0.9f, 0.98f), TextAnchor.MiddleCenter);
            _scrapText = CreateText(_hudPanel.transform, "ScrapText", string.Empty, 22, new Vector2(0f, -625f), new Vector2(500f, 45f), new Color(0.95f, 0.78f, 0.42f), TextAnchor.MiddleCenter);
            CreateButton(_hudPanel.transform, "SimulateCommand", "THỬ LỆNH !BẮN", new Vector2(-250f, -835f), new Vector2(380f, 82f), new Color(0.19f, 0.36f, 0.34f), SimulateCommand);
            CreateButton(_hudPanel.transform, "SimulateGift", "THỬ QUÀ 🌹", new Vector2(250f, -835f), new Vector2(380f, 82f), new Color(0.46f, 0.16f, 0.27f), SimulateGift);

            _resultPanel = CreatePanel("ResultPanel", new Color(0.015f, 0.025f, 0.035f, 0.94f));
            _resultText = CreateText(_resultPanel.transform, "ResultText", string.Empty, 54, new Vector2(0f, 210f), new Vector2(940f, 280f), Color.white, TextAnchor.MiddleCenter);
            CreateButton(_resultPanel.transform, "RestartDefense", "CHƠI LẠI", new Vector2(0f, -100f), new Vector2(520f, 120f), new Color(0.20f, 0.46f, 0.30f), StartGame);

            _hudPanel.SetActive(false);
            _resultPanel.SetActive(false);
        }

        private void InitializeEventSources()
        {
            _mockSource = new MockLiveEventSource();
            _mockSource.Connect();
            _mockSource.OnEventReceived += HandleLiveEvent;

            _liveSource = GetComponent<TikFinityLiveEventSource>();
            if (_liveSource == null) _liveSource = gameObject.AddComponent<TikFinityLiveEventSource>();
            _liveSource.OnEventReceived += HandleLiveEvent;
            _liveSource.Connect();
        }

        private void StartGame()
        {
            ClearUnits();
            _shelterHp = MaxShelterHp;
            _wave = 1;
            _totalKills = 0;
            _supportCharge = 0;
            _scrap = 0;
            _weaponLevel = 1;
            _overdriveTimer = 0f;
            _isRunning = true;
            _lastLiveAction = "LIVE: !bắn · !hồi máu · !nâng cấp";
            _liveCommandCooldowns.Clear();
            _liveDefenders.Clear();
            _nextLiveShotTime = 0f;
            _nextLiveHealTime = 0f;
            _nextLiveUpgradeTime = 0f;
            BeginWave();
            _titlePanel.SetActive(false);
            _resultPanel.SetActive(false);
            _hudPanel.SetActive(true);
            RefreshHud();
            RefreshLiveDefendersText();
        }

        private void BeginWave()
        {
            _zombiesToSpawn = 6 + _wave * 2;
            _spawnedThisWave = 0;
            _waveRewardGranted = false;
            _spawnTimer = 0.5f;
            _intermissionTimer = 2.5f;
        }

        private void UpdateWaveSpawner(float dt)
        {
            if (_spawnedThisWave < _zombiesToSpawn)
            {
                _spawnTimer -= dt;
                if (_spawnTimer <= 0f)
                {
                    SpawnZombie();
                    _spawnedThisWave++;
                    _spawnTimer = Mathf.Max(0.65f, 1.0f - _wave * 0.04f);
                }
                return;
            }

            if (_zombies.Count == 0)
            {
                if (!_waveRewardGranted)
                {
                    _scrap += 4;
                    _waveRewardGranted = true;
                }

                _intermissionTimer -= dt;
                if (_intermissionTimer <= 0f)
                {
                    _wave++;
                    if (_wave <= MaxWaves) BeginWave();
                }
            }
        }

        private void SpawnZombie()
        {
            GameObject zombieObject = new GameObject("Zombie_W" + _wave + "_" + (_spawnedThisWave + 1));
            zombieObject.transform.position = new Vector3(UnityEngine.Random.Range(-3.45f, 3.45f), 8.2f, 0f);
            zombieObject.transform.localScale = new Vector3(0.8f, 0.9f, 1f);
            SpriteRenderer renderer = zombieObject.AddComponent<SpriteRenderer>();
            renderer.sprite = _zombieSprite;
            renderer.sortingOrder = 4;

            float tint = UnityEngine.Random.Range(0.85f, 1.08f);
            renderer.color = new Color(tint * 0.88f, tint, tint * 0.88f);
            _zombies.Add(new ZombieAgent
            {
                Object = zombieObject,
                Renderer = renderer,
                Hp = 75f + _wave * 18f,
                Speed = 0.42f + _wave * 0.065f,
                BiteDamage = 22f + _wave * 2.5f,
                BiteCooldown = 0.3f
            });
        }

        private void UpdateZombies(float dt)
        {
            Vector3 shelterPosition = new Vector3(0f, -7.05f, 0f);
            for (int i = _zombies.Count - 1; i >= 0; i--)
            {
                ZombieAgent zombie = _zombies[i];
                if (zombie.Object == null)
                {
                    _zombies.RemoveAt(i);
                    continue;
                }

                Vector3 position = zombie.Object.transform.position;
                float distance = Vector2.Distance(position, shelterPosition);
                if (distance > 1.0f)
                {
                    zombie.Object.transform.position = Vector3.MoveTowards(position, shelterPosition, zombie.Speed * dt);
                }
                else
                {
                    zombie.BiteCooldown -= dt;
                    if (zombie.BiteCooldown <= 0f)
                    {
                        _shelterHp = Mathf.Max(0f, _shelterHp - zombie.BiteDamage);
                        zombie.BiteCooldown = 1.2f;
                    }
                }
            }
        }

        private void UpdateTurrets(float dt)
        {
            for (int i = 0; i < _turrets.Count; i++)
            {
                TurretAgent turret = _turrets[i];
                if (turret.Object == null) continue;

                turret.FireCooldown -= dt;
                if (turret.FireCooldown > 0f) continue;

                ZombieAgent target = FindTarget(turret.Object.transform.position, 12.5f);
                if (target == null) continue;

                Vector3 origin = turret.Object.transform.position + new Vector3(0f, 0.42f, 0f);
                GameObject bulletObject = new GameObject("SentryBullet");
                bulletObject.transform.position = origin;
                bulletObject.transform.localScale = new Vector3(0.22f, 0.32f, 1f);
                SpriteRenderer renderer = bulletObject.AddComponent<SpriteRenderer>();
                renderer.sprite = _bulletSprite;
                renderer.sortingOrder = 15;
                _bullets.Add(new BulletAgent { Object = bulletObject, Target = target, Speed = 10f, Damage = 22f + _weaponLevel * 8f });
                turret.FireCooldown = _overdriveTimer > 0f ? 0.34f : 0.85f;
            }
        }

        private void UpdateBullets(float dt)
        {
            for (int i = _bullets.Count - 1; i >= 0; i--)
            {
                BulletAgent bullet = _bullets[i];
                if (bullet.Object == null || bullet.Target == null || bullet.Target.Object == null || bullet.Target.Hp <= 0f)
                {
                    RemoveBulletAt(i);
                    continue;
                }

                Vector3 current = bullet.Object.transform.position;
                Vector3 target = bullet.Target.Object.transform.position;
                if (Vector2.Distance(current, target) <= bullet.Speed * dt + 0.18f)
                {
                    bullet.Target.Hp -= bullet.Damage;
                    RemoveBulletAt(i);
                    if (bullet.Target.Hp <= 0f) KillZombie(bullet.Target);
                }
                else
                {
                    bullet.Object.transform.position = Vector3.MoveTowards(current, target, bullet.Speed * dt);
                }
            }
        }

        private ZombieAgent FindTarget(Vector3 origin, float maxRange)
        {
            ZombieAgent best = null;
            float bestDistance = maxRange;
            for (int i = 0; i < _zombies.Count; i++)
            {
                ZombieAgent zombie = _zombies[i];
                if (zombie.Object == null || zombie.Hp <= 0f) continue;
                float distance = Vector2.Distance(origin, zombie.Object.transform.position);
                if (distance < bestDistance)
                {
                    best = zombie;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private void KillZombie(ZombieAgent zombie)
        {
            if (zombie == null || zombie.Hp > 0f) return;
            _zombies.Remove(zombie);
            if (zombie.Object != null) Destroy(zombie.Object);
            _totalKills++;
            _scrap++;
        }

        private void RemoveBulletAt(int index)
        {
            if (_bullets[index].Object != null) Destroy(_bullets[index].Object);
            _bullets.RemoveAt(index);
        }

        private void HandleLiveEvent(LiveEvent liveEvent)
        {
            if (liveEvent == null) return;

            if (liveEvent.Type == LiveEventType.Gift)
            {
                ApplySupportGift(liveEvent.Username,
                    string.IsNullOrWhiteSpace(liveEvent.GiftName) ? liveEvent.GiftId : liveEvent.GiftName,
                    liveEvent.GiftCount);
            }
            else if (liveEvent.Type == LiveEventType.Comment)
            {
                HandleLiveCommand(liveEvent);
            }
        }

        private void HandleLiveCommand(LiveEvent liveEvent)
        {
            if (!_isRunning) return;

            LiveCommand command = ParseLiveCommand(liveEvent.CommentText);
            if (command == LiveCommand.None) return;

            string sender = string.IsNullOrWhiteSpace(liveEvent.Username) ? "Khán giả" : liveEvent.Username.Trim();
            switch (command)
            {
                case LiveCommand.Shoot:
                    if (Time.unscaledTime < _nextLiveShotTime) return;
                    Vector3 origin = new Vector3(0f, -3.9f, 0f);
                    ZombieAgent target = FindTarget(origin, 12.5f);
                    if (target == null)
                    {
                        _lastLiveAction = $"{sender} hô !bắn · chưa có zombie trong tầm";
                        RefreshHud();
                        return;
                    }

                    if (!CanUseLiveCommand(liveEvent, command, 2.5f)) return;
                    SpawnLiveBullet(origin, target);
                    _nextLiveShotTime = Time.unscaledTime + LiveShotGlobalCooldown;
                    RecordLiveDefender(sender);
                    _lastLiveAction = $"{sender} dùng !bắn · cả đội khai hỏa!";
                    break;

                case LiveCommand.Heal:
                    if (Time.unscaledTime < _nextLiveHealTime) return;
                    float repaired = Mathf.Min(60f, MaxShelterHp - _shelterHp);
                    if (repaired <= 0f)
                    {
                        _lastLiveAction = $"{sender} dùng !hồi máu · hầm trú ẩn đã đầy";
                        RefreshHud();
                        return;
                    }

                    if (!CanUseLiveCommand(liveEvent, command, 12f)) return;
                    _shelterHp += repaired;
                    _nextLiveHealTime = Time.unscaledTime + LiveHealGlobalCooldown;
                    RecordLiveDefender(sender);
                    _lastLiveAction = $"{sender} dùng !hồi máu · hầm +{repaired:0} HP";
                    break;

                case LiveCommand.Upgrade:
                    UpgradeWeapon(liveEvent, sender);
                    return;
            }

            RefreshHud();
        }

        private LiveCommand ParseLiveCommand(string comment)
        {
            if (string.IsNullOrWhiteSpace(comment)) return LiveCommand.None;

            string message = comment.Trim().ToLowerInvariant().TrimStart('!', '/').Trim();
            if (message.StartsWith("nâng cấp", StringComparison.Ordinal) ||
                message.StartsWith("nang cap", StringComparison.Ordinal) ||
                message.StartsWith("nangcap", StringComparison.Ordinal) ||
                message.StartsWith("nângcấp", StringComparison.Ordinal) ||
                IsCommand(message, "upgrade") || IsCommand(message, "nângsúng") || IsCommand(message, "nangsung"))
            {
                return LiveCommand.Upgrade;
            }

            if (message.StartsWith("hồi máu", StringComparison.Ordinal) ||
                message.StartsWith("hoimau", StringComparison.Ordinal) ||
                message.StartsWith("cứu", StringComparison.Ordinal) ||
                message.StartsWith("cuu", StringComparison.Ordinal) ||
                IsCommand(message, "heal"))
            {
                return LiveCommand.Heal;
            }

            int separator = message.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
            string firstWord = separator >= 0 ? message.Substring(0, separator) : message;
            firstWord = firstWord.TrimEnd('.', ',', '!', '?', ':');
            if (firstWord == "bắn" || firstWord == "ban" || firstWord == "shoot" || firstWord == "fire")
            {
                return LiveCommand.Shoot;
            }

            return LiveCommand.None;
        }

        private bool IsCommand(string message, string command)
        {
            return message == command || message.StartsWith(command + " ", StringComparison.Ordinal);
        }

        private bool CanUseLiveCommand(LiveEvent liveEvent, LiveCommand command, float cooldown)
        {
            string identity = !string.IsNullOrWhiteSpace(liveEvent.UserId) ? liveEvent.UserId : liveEvent.Username;
            if (string.IsNullOrWhiteSpace(identity)) identity = "anonymous";
            string key = identity.Trim().ToLowerInvariant() + ":" + command;
            float now = Time.unscaledTime;
            if (_liveCommandCooldowns.TryGetValue(key, out float lastUsed) && now - lastUsed < cooldown)
            {
                return false;
            }

            if (_liveCommandCooldowns.Count > 4096)
            {
                List<string> expired = new List<string>();
                foreach (KeyValuePair<string, float> cooldownEntry in _liveCommandCooldowns)
                {
                    if (now - cooldownEntry.Value > 30f) expired.Add(cooldownEntry.Key);
                }
                for (int i = 0; i < expired.Count; i++) _liveCommandCooldowns.Remove(expired[i]);
            }

            _liveCommandCooldowns[key] = now;
            return true;
        }

        private void SpawnLiveBullet(Vector3 origin, ZombieAgent target)
        {
            GameObject bulletObject = new GameObject("LiveCommandBullet");
            bulletObject.transform.position = origin;
            bulletObject.transform.localScale = new Vector3(0.22f, 0.38f, 1f);
            SpriteRenderer renderer = bulletObject.AddComponent<SpriteRenderer>();
            renderer.sprite = _bulletSprite;
            renderer.sortingOrder = 16;
            _bullets.Add(new BulletAgent
            {
                Object = bulletObject,
                Target = target,
                Speed = 15f,
                Damage = 45f + _weaponLevel * 10f
            });
        }

        private void RecordLiveDefender(string username)
        {
            if (string.IsNullOrWhiteSpace(username)) return;
            _liveDefenders.TryGetValue(username, out int actions);
            _liveDefenders[username] = actions + 1;
            RefreshLiveDefendersText();
        }

        private void RefreshLiveDefendersText()
        {
            if (_liveDefendersText == null) return;
            List<KeyValuePair<string, int>> leaders = new List<KeyValuePair<string, int>>(_liveDefenders);
            leaders.Sort((left, right) => right.Value.CompareTo(left.Value));
            List<string> visibleNames = new List<string>();
            for (int i = 0; i < leaders.Count && i < 3; i++)
            {
                visibleNames.Add($"@{leaders[i].Key} {leaders[i].Value}");
            }
            _liveDefendersText.text = _liveDefenders.Count == 0
                ? "Chưa có người tham gia · gõ !bắn để hỗ trợ"
                : $"ĐANG CÙNG THỦ: {_liveDefenders.Count} NGƯỜI · " + string.Join(" · ", visibleNames.ToArray());
        }

        private void ApplySupportGift(string username, string giftId, int giftCount)
        {
            if (!_isRunning) return;

            int count = Mathf.Clamp(giftCount, 1, 100);
            float repaired = Mathf.Min(MaxShelterHp - _shelterHp, count * 35f);
            _shelterHp = Mathf.Min(MaxShelterHp, _shelterHp + count * 35f);
            _supportCharge += count;

            while (_supportCharge >= 5)
            {
                _supportCharge -= 5;
                _overdriveTimer = Mathf.Min(24f, _overdriveTimer + 8f);
            }

            string sender = string.IsNullOrWhiteSpace(username) ? "Người xem" : username;
            string gift = string.IsNullOrWhiteSpace(giftId) ? "quà" : giftId;
            string repairText = repaired > 0f ? $"+{repaired:0} HP" : "hầm đã đầy máu";
            RecordLiveDefender(sender);
            _lastLiveAction = $"{sender} gửi {gift} ×{count} · {repairText}";
            RefreshHud();
        }

        private void SimulateCommand()
        {
            if (_mockSource == null) return;
            LiveEvent comment = new LiveEvent(LiveEventType.Comment, "demo-defender", "Khán giả thử")
            {
                CommentText = "!bắn"
            };
            _mockSource.SimulateEvent(comment);
        }

        private void SimulateGift()
        {
            if (_mockSource == null) return;
            LiveEvent gift = new LiveEvent(LiveEventType.Gift, "demo-viewer", "Khán giả thử")
            {
                GiftId = "Hoa hồng",
                GiftName = "Hoa hồng",
                GiftCount = 1
            };
            _mockSource.SimulateEvent(gift);
        }

        private void UpgradeWeapon(LiveEvent liveEvent, string sender)
        {
            if (!_isRunning) return;

            if (_weaponLevel >= MaxWeaponLevel)
            {
                _lastLiveAction = $"{sender} hô !nâng cấp · súng đã tối đa";
                RefreshHud();
                return;
            }

            if (Time.unscaledTime < _nextLiveUpgradeTime) return;

            int cost = GetWeaponUpgradeCost();
            if (_scrap < cost)
            {
                _lastLiveAction = $"{sender} hô !nâng cấp · đội cần thêm {cost - _scrap} phế liệu";
                RefreshHud();
                return;
            }

            if (!CanUseLiveCommand(liveEvent, LiveCommand.Upgrade, 8f)) return;

            _scrap -= cost;
            _weaponLevel++;
            _nextLiveUpgradeTime = Time.unscaledTime + LiveUpgradeGlobalCooldown;
            RecordLiveDefender(sender);
            _lastLiveAction = $"{sender} nâng súng chung lên cấp {_weaponLevel}!";
            RefreshHud();
        }

        private int GetWeaponUpgradeCost()
        {
            return 8 + (_weaponLevel - 1) * 7;
        }

        private void FinishGame(bool survived)
        {
            _isRunning = false;
            _hudPanel.SetActive(false);
            _resultPanel.SetActive(true);
            _resultText.text = survived
                ? $"ĐÃ SỐNG SÓT!\nHạ {_totalKills} zombie · súng cấp {_weaponLevel}"
                : $"HẦM TRÚ ẨN ĐÃ THẤT THỦ\nHạ {_totalKills} zombie · súng cấp {_weaponLevel}";
            _resultText.color = survived ? new Color(0.52f, 0.9f, 0.62f) : new Color(0.96f, 0.40f, 0.32f);
        }

        private void ShowTitle()
        {
            _titlePanel.SetActive(true);
            _hudPanel.SetActive(false);
            _resultPanel.SetActive(false);
        }

        private void RefreshHud()
        {
            if (_waveText != null)
            {
                int displayWave = Mathf.Clamp(_wave, 1, MaxWaves);
                string status = _spawnedThisWave >= _zombiesToSpawn && _zombies.Count == 0 && _wave <= MaxWaves
                    ? " · HẾT ĐỢT"
                    : string.Empty;
                _waveText.text = $"ĐỢT {displayWave}/{MaxWaves}{status}   ·   CÒN {_zombies.Count}";
            }

            if (_hpText != null) _hpText.text = $"HẦM TRÚ ẨN {_shelterHp:0} / {MaxShelterHp:0}";
            if (_weaponText != null)
            {
                _weaponText.text = _weaponLevel >= MaxWeaponLevel
                    ? $"SÚNG CHUNG CẤP TỐI ĐA {_weaponLevel}/{MaxWeaponLevel}"
                    : $"SÚNG CHUNG CẤP {_weaponLevel}/{MaxWeaponLevel} · !NÂNG CẤP: {GetWeaponUpgradeCost()} PHẾ LIỆU";
            }
            if (_scrapText != null) _scrapText.text = $"PHẾ LIỆU ĐỘI {_scrap} · hạ zombie +1 · qua đợt +4";
            if (_liveActionText != null) _liveActionText.text = _lastLiveAction;
            if (_overdriveText != null)
            {
                _overdriveText.text = _overdriveTimer > 0f
                    ? $"TIẾP TẾ TĂNG CƯỜNG · {_overdriveTimer:0}s"
                    : $"TÍCH LŨY TIẾP TẾ · {_supportCharge}/5 quà";
            }
        }

        private void RefreshConnectionText()
        {
            if (_connectionText == null) return;
            if (_liveSource != null && _liveSource.IsConnected)
            {
                _connectionText.text = "TIKFINITY · ĐÃ KẾT NỐI";
                _connectionText.color = new Color(0.45f, 0.91f, 0.59f);
            }
            else
            {
                string detail = _liveSource != null && !string.IsNullOrEmpty(_liveSource.LastError)
                    ? " · Bản demo vẫn chơi được"
                    : " · Đang chờ TikFinity";
                _connectionText.text = "LIVE CHƯA KẾT NỐI" + detail;
                _connectionText.color = new Color(0.88f, 0.71f, 0.48f);
            }
        }

        private void ClearUnits()
        {
            for (int i = 0; i < _zombies.Count; i++)
            {
                if (_zombies[i].Object != null) Destroy(_zombies[i].Object);
            }
            _zombies.Clear();

            for (int i = 0; i < _bullets.Count; i++)
            {
                if (_bullets[i].Object != null) Destroy(_bullets[i].Object);
            }
            _bullets.Clear();
        }

        private GameObject CreatePanel(string name, Color color)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(_canvas.transform, false);
            RectTransform rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = panel.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return panel;
        }

        private GameObject CreatePanelChild(Transform parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 sizeDelta, Vector2 anchoredPosition)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(parent, false);
            RectTransform rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = sizeDelta;
            rect.anchoredPosition = anchoredPosition;
            Image image = panel.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return panel;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, Vector2 position,
            Vector2 size, Color color, TextAnchor alignment)
        {
            GameObject textObject = new GameObject(name);
            textObject.transform.SetParent(parent, false);
            RectTransform rect = textObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Text text = textObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private Button CreateButton(Transform parent, string name, string label, Vector2 position, Vector2 size,
            Color color, Action onClick)
        {
            GameObject buttonObject = new GameObject(name);
            buttonObject.transform.SetParent(parent, false);
            RectTransform rect = buttonObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image image = buttonObject.AddComponent<Image>();
            image.color = color;
            Button button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick?.Invoke());

            Text labelText = CreateText(buttonObject.transform, "Label", label, 28, Vector2.zero, size - new Vector2(30f, 18f), Color.white, TextAnchor.MiddleCenter);
            labelText.fontStyle = FontStyle.Bold;
            return button;
        }

        private void CreateStripe(string name, Vector2 position, Vector2 size, Color color, int sortingOrder)
        {
            GameObject stripe = new GameObject(name);
            stripe.transform.position = position;
            SpriteRenderer renderer = stripe.AddComponent<SpriteRenderer>();
            renderer.sprite = _bulletSprite;
            renderer.color = color;
            renderer.drawMode = SpriteDrawMode.Tiled;
            renderer.size = size;
            renderer.sortingOrder = sortingOrder;
        }

        private void CreateDecoration(string name, Vector2 position, Vector2 size, Color color, int sortingOrder)
        {
            GameObject decoration = new GameObject(name);
            decoration.transform.position = position;
            SpriteRenderer renderer = decoration.AddComponent<SpriteRenderer>();
            renderer.sprite = _bulletSprite;
            renderer.color = color;
            renderer.drawMode = SpriteDrawMode.Tiled;
            renderer.size = size;
            renderer.sortingOrder = sortingOrder;
        }

        private Sprite CreateGroundSprite()
        {
            const int size = 32;
            Texture2D texture = NewTexture(size, size);
            System.Random random = new System.Random(81);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int noise = random.Next(-8, 9);
                    float value = Mathf.Clamp01(0.12f + noise / 255f);
                    Color color = new Color(value * 0.92f, value, value * 1.08f, 1f);
                    if ((x + y * 3) % 17 == 0) color = new Color(0.19f, 0.22f, 0.22f);
                    texture.SetPixel(x, y, color);
                }
            }
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Repeat;
            return RegisterSprite(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size));
        }

        private Sprite CreateCharacterSprite(Color body, bool zombie)
        {
            const int size = 32;
            Texture2D texture = NewTexture(size, size);
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color outline = new Color(0.045f, 0.07f, 0.065f, 1f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - 15.5f) / 13f;
                    float dy = (y - 15f) / 14f;
                    float distance = dx * dx + dy * dy;
                    Color color = distance <= 1f ? (distance > 0.78f ? outline : body) : clear;
                    if (y >= 18 && x >= 9 && x <= 22 && distance < 1f) color = new Color(body.r * 0.78f, body.g * 0.8f, body.b * 0.78f, 1f);
                    if (zombie && y == 18 && x >= 10 && x <= 21) color = new Color(0.24f, 0.055f, 0.04f, 1f);
                    if (y == 20 && (x == 11 || x == 20))
                    {
                        color = zombie ? new Color(0.98f, 0.3f, 0.22f, 1f) : new Color(0.95f, 0.87f, 0.58f, 1f);
                    }
                    texture.SetPixel(x, y, color);
                }
            }
            texture.Apply();
            return RegisterSprite(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size));
        }

        private Sprite CreateTurretSprite()
        {
            const int size = 32;
            Texture2D texture = NewTexture(size, size);
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color body = new Color(0.40f, 0.54f, 0.53f);
            Color outline = new Color(0.08f, 0.12f, 0.13f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool baseShape = y >= 3 && y <= 20 && x >= 5 && x <= 26;
                    bool barrel = y >= 18 && y <= 29 && x >= 13 && x <= 18;
                    Color color = baseShape || barrel ? body : clear;
                    if ((baseShape && (x == 5 || x == 26 || y == 3 || y == 20)) || (barrel && (x == 13 || x == 18 || y == 29))) color = outline;
                    if (y == 8 && x >= 10 && x <= 21) color = new Color(0.88f, 0.68f, 0.34f);
                    texture.SetPixel(x, y, color);
                }
            }
            texture.Apply();
            return RegisterSprite(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size));
        }

        private Sprite CreateShelterSprite()
        {
            const int size = 64;
            Texture2D texture = NewTexture(size, size);
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color wall = new Color(0.34f, 0.43f, 0.42f);
            Color edge = new Color(0.09f, 0.14f, 0.15f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool roof = y >= 43 && y <= 53 && x >= (12 + (53 - y) / 2) && x <= (51 - (53 - y) / 2);
                    bool body = y >= 8 && y <= 44 && x >= 8 && x <= 55;
                    Color color = roof ? new Color(0.27f, 0.38f, 0.34f) : (body ? wall : clear);
                    if (body && (x <= 10 || x >= 53 || y <= 10 || y >= 42)) color = edge;
                    if (y >= 8 && y <= 27 && x >= 27 && x <= 36) color = new Color(0.11f, 0.18f, 0.17f);
                    if (y >= 32 && y <= 38 && (x >= 15 && x <= 22 || x >= 41 && x <= 48)) color = new Color(0.75f, 0.63f, 0.37f);
                    texture.SetPixel(x, y, color);
                }
            }
            texture.Apply();
            return RegisterSprite(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size));
        }

        private Sprite CreateSolidSprite(Color color)
        {
            Texture2D texture = NewTexture(2, 2);
            texture.SetPixels(new[] { color, color, color, color });
            texture.Apply();
            return RegisterSprite(Sprite.Create(texture, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f));
        }

        private Texture2D NewTexture(int width, int height)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _createdTextures.Add(texture);
            return texture;
        }

        private Sprite RegisterSprite(Sprite sprite)
        {
            _createdSprites.Add(sprite);
            return sprite;
        }

        private void OnDestroy()
        {
            if (_liveSource != null)
            {
                _liveSource.OnEventReceived -= HandleLiveEvent;
                _liveSource.Disconnect();
            }
            if (_mockSource != null) _mockSource.OnEventReceived -= HandleLiveEvent;

            ClearUnits();
            for (int i = 0; i < _createdSprites.Count; i++)
            {
                if (_createdSprites[i] != null) Destroy(_createdSprites[i]);
            }
            for (int i = 0; i < _createdTextures.Count; i++)
            {
                if (_createdTextures[i] != null) Destroy(_createdTextures[i]);
            }
        }
    }
}
