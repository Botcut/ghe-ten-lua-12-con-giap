using UnityEngine;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Presentation
{
    public class BaseView : MonoBehaviour
    {
        private BaseEntity _baseEntity;
        private SpriteRenderer _spriteRenderer;
        private Transform _healthBarFill;
        private TextMesh _hpText;
        private TextMesh _titleText;

        public void Initialize(BaseEntity baseEntity)
        {
            _baseEntity = baseEntity;
            name = $"{baseEntity.Team}Base_View";
            transform.position = new Vector3(baseEntity.Position.x, baseEntity.Position.y, 0f);

            _spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            _spriteRenderer.sprite = SpriteFactory.GetBaseSprite(baseEntity.Team);
            _spriteRenderer.sortingOrder = 2;
            transform.localScale = new Vector3(2.5f, 2.5f, 1f);

            // Overhead UI container
            GameObject uiObj = new GameObject("BaseUI");
            uiObj.transform.SetParent(transform, false);
            uiObj.transform.localPosition = new Vector3(0f, 1.3f, 0f);
            uiObj.transform.localScale = new Vector3(0.4f, 0.4f, 1f);

            // Title
            GameObject titleObj = new GameObject("Title");
            titleObj.transform.SetParent(uiObj.transform, false);
            titleObj.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            _titleText = titleObj.AddComponent<TextMesh>();
            _titleText.text = $"{baseEntity.Team} Base";
            _titleText.fontSize = 24;
            _titleText.characterSize = 0.08f;
            _titleText.alignment = TextAlignment.Center;
            _titleText.anchor = TextAnchor.MiddleCenter;
            _titleText.color = baseEntity.Team == TeamId.Red ? new Color(1f, 0.4f, 0.4f) : new Color(0.4f, 0.7f, 1f);
            titleObj.GetComponent<MeshRenderer>().sortingOrder = 15;

            // Health bar bg
            GameObject hbBg = new GameObject("HbBg");
            hbBg.transform.SetParent(uiObj.transform, false);
            var bgR = hbBg.AddComponent<SpriteRenderer>();
            bgR.sprite = CreateBarSprite(new Color(0.1f, 0.1f, 0.1f, 0.8f));
            bgR.sortingOrder = 14;
            hbBg.transform.localScale = new Vector3(4.0f, 0.4f, 1f);

            // Health bar fill
            GameObject hbFill = new GameObject("HbFill");
            hbFill.transform.SetParent(uiObj.transform, false);
            var fillR = hbFill.AddComponent<SpriteRenderer>();
            Color teamCol = baseEntity.Team == TeamId.Red ? new Color(0.9f, 0.2f, 0.2f) : new Color(0.2f, 0.5f, 0.95f);
            fillR.sprite = CreateBarSprite(teamCol);
            fillR.sortingOrder = 15;
            hbFill.transform.localScale = new Vector3(3.9f, 0.3f, 1f);
            _healthBarFill = hbFill.transform;

            // HP text
            GameObject hpTextObj = new GameObject("HpText");
            hpTextObj.transform.SetParent(uiObj.transform, false);
            hpTextObj.transform.localPosition = new Vector3(0f, 0f, 0f);
            _hpText = hpTextObj.AddComponent<TextMesh>();
            _hpText.text = $"{baseEntity.CurrentHp:F0}/{baseEntity.MaxHp:F0}";
            _hpText.fontSize = 18;
            _hpText.characterSize = 0.06f;
            _hpText.alignment = TextAlignment.Center;
            _hpText.anchor = TextAnchor.MiddleCenter;
            _hpText.color = Color.white;
            hpTextObj.GetComponent<MeshRenderer>().sortingOrder = 16;
        }

        private void Update()
        {
            if (_baseEntity == null) return;

            float hpPercent = Mathf.Clamp01(_baseEntity.CurrentHp / Mathf.Max(1f, _baseEntity.MaxHp));
            if (_healthBarFill != null)
            {
                _healthBarFill.localScale = new Vector3(3.9f * hpPercent, 0.3f, 1f);
            }

            if (_hpText != null)
            {
                _hpText.text = $"{_baseEntity.CurrentHp:F0}/{_baseEntity.MaxHp:F0}";
            }

            if (!_baseEntity.IsAlive)
            {
                _spriteRenderer.color = new Color(0.3f, 0.3f, 0.3f, 0.7f);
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
