using UnityEngine;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Presentation
{
    public class UnitView : MonoBehaviour
    {
        private UnitState _state;
        private SpriteRenderer _spriteRenderer;
        private Transform _healthBarRoot;
        private Transform _healthBarFill;
        private TextMesh _nameText;
        private TextMesh _stateText;

        private float _hitFlashTimer = 0f;
        private Color _originalColor;
        private bool _isInitialized = false;

        public UnitState State => _state;

        public void Initialize(UnitState state)
        {
            _state = state;
            name = $"View_{state.DisplayName}";
            transform.position = new Vector3(state.Position.x, state.Position.y, 0f);

            // Sprite Renderer
            _spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            _spriteRenderer.sprite = SpriteFactory.GetUnitSprite(state.Team, state.Class);
            _spriteRenderer.sortingOrder = 5;
            _originalColor = _spriteRenderer.color;

            // Health bar container
            GameObject hbObj = new GameObject("HealthBar");
            hbObj.transform.SetParent(transform, false);
            hbObj.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            _healthBarRoot = hbObj.transform;

            // Health bar background
            GameObject hbBg = new GameObject("Bg");
            hbBg.transform.SetParent(_healthBarRoot, false);
            var bgRenderer = hbBg.AddComponent<SpriteRenderer>();
            bgRenderer.sprite = CreateBarSprite(Color.black);
            bgRenderer.sortingOrder = 10;
            hbBg.transform.localScale = new Vector3(0.9f, 0.12f, 1f);

            // Health bar fill
            GameObject hbFill = new GameObject("Fill");
            hbFill.transform.SetParent(_healthBarRoot, false);
            var fillRenderer = hbFill.AddComponent<SpriteRenderer>();
            Color teamBarColor = state.Team == TeamId.Red ? new Color(0.95f, 0.25f, 0.25f) : new Color(0.25f, 0.55f, 0.95f);
            fillRenderer.sprite = CreateBarSprite(teamBarColor);
            fillRenderer.sortingOrder = 11;
            hbFill.transform.localScale = new Vector3(0.86f, 0.08f, 1f);
            _healthBarFill = hbFill.transform;

            // Display Name text
            GameObject nameObj = new GameObject("NameText");
            nameObj.transform.SetParent(transform, false);
            nameObj.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            _nameText = nameObj.AddComponent<TextMesh>();
            _nameText.text = state.DisplayName;
            _nameText.fontSize = 20;
            _nameText.characterSize = 0.045f;
            _nameText.alignment = TextAlignment.Center;
            _nameText.anchor = TextAnchor.MiddleCenter;
            _nameText.color = Color.white;
            var textMeshRenderer = nameObj.GetComponent<MeshRenderer>();
            textMeshRenderer.sortingOrder = 12;

            // State text (debug/spectator visual feedback)
            GameObject stateObj = new GameObject("StateText");
            stateObj.transform.SetParent(transform, false);
            stateObj.transform.localPosition = new Vector3(0f, -0.6f, 0f);
            _stateText = stateObj.AddComponent<TextMesh>();
            _stateText.text = state.Class.ToString();
            _stateText.fontSize = 16;
            _stateText.characterSize = 0.035f;
            _stateText.alignment = TextAlignment.Center;
            _stateText.anchor = TextAnchor.MiddleCenter;
            _stateText.color = new Color(0.8f, 0.8f, 0.8f, 0.8f);
            var stateMeshRenderer = stateObj.GetComponent<MeshRenderer>();
            stateMeshRenderer.sortingOrder = 12;

            _state.OnDamaged += HandleDamaged;
            _state.OnDied += HandleDied;

            _isInitialized = true;
        }

        private void HandleDamaged(UnitState unit, float dmg)
        {
            _hitFlashTimer = 0.1f;
        }

        private void HandleDied(UnitState unit)
        {
            if (_healthBarRoot != null) _healthBarRoot.gameObject.SetActive(false);
            if (_nameText != null) _nameText.gameObject.SetActive(false);
            if (_stateText != null) _stateText.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!_isInitialized || _state == null) return;

            if (_state.IsAlive)
            {
                // Smooth position
                Vector3 targetPos = new Vector3(_state.Position.x, _state.Position.y, 0f);
                transform.position = Vector3.Lerp(transform.position, targetPos, Time.deltaTime * 20f);

                // Flip X based on velocity or team facing
                if (Mathf.Abs(_state.Velocity.x) > 0.05f)
                {
                    _spriteRenderer.flipX = _state.Velocity.x < 0;
                }
                else
                {
                    _spriteRenderer.flipX = _state.Team == TeamId.Blue;
                }

                // Update health bar fill
                float hpPercent = Mathf.Clamp01(_state.CurrentHp / Mathf.Max(1f, _state.MaxHp));
                _healthBarFill.localScale = new Vector3(0.86f * hpPercent, 0.08f, 1f);

                // Update state text
                _stateText.text = _state.State.ToString();

                // Hit flash feedback
                if (_hitFlashTimer > 0f)
                {
                    _hitFlashTimer -= Time.deltaTime;
                    _spriteRenderer.color = Color.white;
                }
                else
                {
                    _spriteRenderer.color = _originalColor;
                }

                // Dynamic sorting order based on Y
                _spriteRenderer.sortingOrder = Mathf.RoundToInt(-transform.position.y * 10f);
            }
            else
            {
                // Dead: fade out and sink
                Color c = _spriteRenderer.color;
                c.a = Mathf.Max(0f, c.a - Time.deltaTime * 1.5f);
                _spriteRenderer.color = c;

                if (c.a <= 0.05f)
                {
                    gameObject.SetActive(false);
                }
            }
        }

        private void OnDestroy()
        {
            if (_state != null)
            {
                _state.OnDamaged -= HandleDamaged;
                _state.OnDied -= HandleDied;
            }
        }

        private static Sprite CreateBarSprite(Color color)
        {
            Texture2D tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        }
    }
}
