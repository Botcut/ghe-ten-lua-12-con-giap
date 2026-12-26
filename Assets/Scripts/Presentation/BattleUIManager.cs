using System;
using UnityEngine;
using UnityEngine.UI;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Application;

namespace TikTokBattleChaos.Presentation
{
    public class BattleUIManager : MonoBehaviour
    {
        private Canvas _canvas;
        private CanvasScaler _scaler;

        // Main Menu
        private GameObject _mainMenuPanel;
        private Text _selectedSizeText;
        private Text _selectedAspectText;

        // Battle HUD
        private GameObject _hudPanel;
        private Text _redHudText;
        private Text _blueHudText;
        private Text _timerText;
        private Text _stateText;

        // Result Screen
        private GameObject _resultPanel;
        private Text _winnerText;
        private Text _resultStatsText;
        private Text _mvpText;

        // State callbacks
        public event Action<int> OnStartBattleRequested;
        public event Action OnRestartRequested;
        public event Action OnMainMenuRequested;
        public event Action<ScreenAspectRatioMode> OnAspectRatioChanged;

        private int _currentSelectedTeamSize = 15;
        private ScreenAspectRatioMode _currentAspectMode = ScreenAspectRatioMode.PC_16_9;

        public void Initialize()
        {
            SetupCanvas();
            BuildMainMenu();
            BuildHUD();
            BuildResultScreen();

            ShowMainMenu();
        }

        private void SetupCanvas()
        {
            _canvas = gameObject.GetComponent<Canvas>();
            if (_canvas == null) _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            _scaler = gameObject.GetComponent<CanvasScaler>();
            if (_scaler == null) _scaler = gameObject.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1920, 1080);
            _scaler.matchWidthOrHeight = 0.5f;

            if (gameObject.GetComponent<GraphicRaycaster>() == null)
            {
                gameObject.AddComponent<GraphicRaycaster>();
            }
        }

        private void BuildMainMenu()
        {
            _mainMenuPanel = CreatePanel("MainMenuPanel", new Color(0.08f, 0.08f, 0.12f, 0.95f));

            // Title
            CreateText(_mainMenuPanel.transform, "Title", "TIKTOK BATTLE CHAOS\nRED VS BLUE", 48, new Vector2(0f, 260f), Color.yellow, TextAnchor.MiddleCenter);

            // Subtitle
            CreateText(_mainMenuPanel.transform, "Subtitle", "Chế độ chiến đấu tự động 2 phe AI", 24, new Vector2(0f, 180f), Color.white, TextAnchor.MiddleCenter);

            // Team size section
            CreateText(_mainMenuPanel.transform, "SizeLabel", "Chọn số lượng chiến binh mỗi phe:", 26, new Vector2(0f, 100f), Color.cyan, TextAnchor.MiddleCenter);

            int[] sizes = new[] { 10, 15, 20, 25 };
            float startX = -270f;
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                var btn = CreateButton(_mainMenuPanel.transform, $"Btn_Size_{s}", $"{s} vs {s}", new Vector2(startX + i * 180f, 30f), new Vector2(150f, 55f), () =>
                {
                    _currentSelectedTeamSize = s;
                    UpdateSelectionTexts();
                });
            }

            _selectedSizeText = CreateText(_mainMenuPanel.transform, "SelectedSize", "Đã chọn: 15 vs 15 (Tổng 30)", 22, new Vector2(0f, -40f), Color.green, TextAnchor.MiddleCenter);

            // Aspect Ratio toggle
            CreateText(_mainMenuPanel.transform, "AspectLabel", "Tỷ lệ khung hình hiển thị:", 24, new Vector2(0f, -100f), Color.cyan, TextAnchor.MiddleCenter);
            CreateButton(_mainMenuPanel.transform, "Btn_16_9", "16:9 (PC)", new Vector2(-120f, -160f), new Vector2(180f, 50f), () =>
            {
                _currentAspectMode = ScreenAspectRatioMode.PC_16_9;
                OnAspectRatioChanged?.Invoke(_currentAspectMode);
                UpdateSelectionTexts();
            });
            CreateButton(_mainMenuPanel.transform, "Btn_9_16", "9:16 (TikTok LIVE)", new Vector2(120f, -160f), new Vector2(180f, 50f), () =>
            {
                _currentAspectMode = ScreenAspectRatioMode.TikTok_9_16;
                OnAspectRatioChanged?.Invoke(_currentAspectMode);
                UpdateSelectionTexts();
            });

            _selectedAspectText = CreateText(_mainMenuPanel.transform, "SelectedAspect", "Khung hình: 16:9 PC", 20, new Vector2(0f, -220f), Color.white, TextAnchor.MiddleCenter);

            // Start Battle Button
            var startBtn = CreateButton(_mainMenuPanel.transform, "Btn_Start", "START BATTLE", new Vector2(0f, -300f), new Vector2(280f, 75f), () =>
            {
                OnStartBattleRequested?.Invoke(_currentSelectedTeamSize);
            });
            startBtn.GetComponent<Image>().color = new Color(0.9f, 0.2f, 0.2f);
            startBtn.GetComponentInChildren<Text>().fontSize = 28;

            // Exit Button
            CreateButton(_mainMenuPanel.transform, "Btn_Exit", "Exit Game", new Vector2(0f, -380f), new Vector2(160f, 45f), () =>
            {
                #if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
                #else
                UnityEngine.Application.Quit();
                #endif
            });
        }

        private void BuildHUD()
        {
            _hudPanel = CreatePanel("HUDPanel", new Color(0f, 0f, 0f, 0f));

            // Top HUD Bar
            GameObject topBar = CreatePanel("TopBar", new Color(0.1f, 0.1f, 0.15f, 0.85f));
            topBar.transform.SetParent(_hudPanel.transform, false);
            RectTransform rt = topBar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(0f, 90f);

            // Red Team Info (Left)
            _redHudText = CreateText(topBar.transform, "RedText", "PHE ĐỎ\nBase HP: 2500 | Sống: 15 | Kills: 0", 22, new Vector2(300f, -45f), new Color(1f, 0.4f, 0.4f), TextAnchor.MiddleLeft);

            // Blue Team Info (Right)
            _blueHudText = CreateText(topBar.transform, "BlueText", "PHE XANH\nBase HP: 2500 | Sống: 15 | Kills: 0", 22, new Vector2(-300f, -45f), new Color(0.4f, 0.7f, 1f), TextAnchor.MiddleRight);

            // Center Timer & State
            _timerText = CreateText(topBar.transform, "TimerText", "03:00", 36, new Vector2(0f, -30f), Color.yellow, TextAnchor.MiddleCenter);
            _stateText = CreateText(topBar.transform, "StateText", "ĐANG GIAO TRANH", 18, new Vector2(0f, -65f), Color.white, TextAnchor.MiddleCenter);
        }

        private void BuildResultScreen()
        {
            _resultPanel = CreatePanel("ResultPanel", new Color(0.05f, 0.05f, 0.08f, 0.94f));

            _winnerText = CreateText(_resultPanel.transform, "WinnerText", "RED TEAM VICTORY!", 52, new Vector2(0f, 220f), Color.yellow, TextAnchor.MiddleCenter);

            _resultStatsText = CreateText(_resultPanel.transform, "StatsText", "Thống kê trận đấu", 26, new Vector2(0f, 60f), Color.white, TextAnchor.MiddleCenter);

            _mvpText = CreateText(_resultPanel.transform, "MvpText", "MVP: Red_War_01 (Kills: 6)", 28, new Vector2(0f, -100f), Color.green, TextAnchor.MiddleCenter);

            // Restart Button
            var restartBtn = CreateButton(_resultPanel.transform, "Btn_Restart", "CHƠI LẠI (RESTART)", new Vector2(-160f, -220f), new Vector2(260f, 65f), () =>
            {
                OnRestartRequested?.Invoke();
            });
            restartBtn.GetComponent<Image>().color = new Color(0.2f, 0.7f, 0.3f);

            // Main Menu Button
            var menuBtn = CreateButton(_resultPanel.transform, "Btn_Menu", "VỀ MAIN MENU", new Vector2(160f, -220f), new Vector2(260f, 65f), () =>
            {
                OnMainMenuRequested?.Invoke();
            });
            menuBtn.GetComponent<Image>().color = new Color(0.3f, 0.4f, 0.8f);
        }

        private void UpdateSelectionTexts()
        {
            if (_selectedSizeText != null)
            {
                _selectedSizeText.text = $"Đã chọn: {_currentSelectedTeamSize} vs {_currentSelectedTeamSize} (Tổng {_currentSelectedTeamSize * 2})";
            }
            if (_selectedAspectText != null)
            {
                _selectedAspectText.text = $"Khung hình: {(_currentAspectMode == ScreenAspectRatioMode.PC_16_9 ? "16:9 PC" : "9:16 TikTok LIVE")}";
            }
        }

        public void ShowMainMenu()
        {
            if (_mainMenuPanel != null) _mainMenuPanel.SetActive(true);
            if (_hudPanel != null) _hudPanel.SetActive(false);
            if (_resultPanel != null) _resultPanel.SetActive(false);
            UpdateSelectionTexts();
        }

        public void ShowHUD()
        {
            if (_mainMenuPanel != null) _mainMenuPanel.SetActive(false);
            if (_hudPanel != null) _hudPanel.SetActive(true);
            if (_resultPanel != null) _resultPanel.SetActive(false);
        }

        public void ShowResultScreen(MatchStatistics stats)
        {
            if (_mainMenuPanel != null) _mainMenuPanel.SetActive(false);
            if (_hudPanel != null) _hudPanel.SetActive(false);
            if (_resultPanel != null) _resultPanel.SetActive(true);

            if (stats == null) return;

            string winMsg = "TRẬN ĐẤU KẾT THÚC";
            Color winColor = Color.yellow;
            if (stats.Winner == MatchResult.RedVictory)
            {
                winMsg = "PHE ĐỎ CHIẾN THẮNG!";
                winColor = new Color(1f, 0.3f, 0.3f);
            }
            else if (stats.Winner == MatchResult.BlueVictory)
            {
                winMsg = "PHE XANH CHIẾN THẮNG!";
                winColor = new Color(0.3f, 0.6f, 1f);
            }
            else if (stats.Winner == MatchResult.Draw)
            {
                winMsg = "HAI PHE HÒA NHAU!";
                winColor = Color.yellow;
            }

            _winnerText.text = winMsg;
            _winnerText.color = winColor;

            _resultStatsText.text =
                $"[Phe Đỏ]  Hạ gục: {stats.RedKills} | Còn sống: {stats.RedAlive} | Máu Căn Cứ: {stats.RedBaseHp:F0}\n\n" +
                $"[Phe Xanh]  Hạ gục: {stats.BlueKills} | Còn sống: {stats.BlueAlive} | Máu Căn Cứ: {stats.BlueBaseHp:F0}\n\n" +
                $"Thời gian giao tranh: {stats.MatchDurationElapsed:F1}s";

            if (stats.MVP != null)
            {
                _mvpText.text = $"★ MVP TRẬN ĐẤU: {stats.MVP.DisplayName} ({stats.MVP.Class}) - {stats.MVP.Kills} KILLS ★";
            }
            else
            {
                _mvpText.text = "MVP: Không có";
            }
        }

        public void UpdateHUD(float timeRemaining, float redBaseHp, float blueBaseHp, int redAlive, int blueAlive, int redKills, int blueKills, MatchState state)
        {
            if (_hudPanel == null || !_hudPanel.activeSelf) return;

            int minutes = Mathf.FloorToInt(timeRemaining / 60f);
            int seconds = Mathf.FloorToInt(timeRemaining % 60f);
            _timerText.text = $"{minutes:D2}:{seconds:D2}";

            _redHudText.text = $"PHE ĐỎ\nCăn cứ: {redBaseHp:F0} | Sống: {redAlive} | Kills: {redKills}";
            _blueHudText.text = $"PHE XANH\nCăn cứ: {blueBaseHp:F0} | Sống: {blueAlive} | Kills: {blueKills}";

            _stateText.text = state == MatchState.InProgress ? "ĐANG GIAO TRANH" : "KẾT THÚC";
        }

        private GameObject CreatePanel(string name, Color color)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(_canvas.transform, false);

            RectTransform rt = panel.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.sizeDelta = Vector2.zero;

            var img = panel.AddComponent<Image>();
            img.color = color;
            return panel;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, Vector2 anchoredPos, Color color, TextAnchor alignment)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);

            RectTransform rt = obj.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(800f, 100f);

            Text text = obj.AddComponent<Text>();
            text.font = UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            return text;
        }

        private GameObject CreateButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Action onClick)
        {
            GameObject btnObj = new GameObject(name);
            btnObj.transform.SetParent(parent, false);

            RectTransform rt = btnObj.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = btnObj.AddComponent<Image>();
            img.color = new Color(0.25f, 0.28f, 0.35f);

            var btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            GameObject textObj = new GameObject("Text");
            textObj.transform.SetParent(btnObj.transform, false);
            RectTransform trt = textObj.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.sizeDelta = Vector2.zero;

            Text txt = textObj.AddComponent<Text>();
            txt.font = UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.text = label;
            txt.fontSize = 20;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleCenter;

            return btnObj;
        }
    }
}
