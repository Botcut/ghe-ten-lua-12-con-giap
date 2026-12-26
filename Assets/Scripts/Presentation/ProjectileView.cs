using UnityEngine;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Presentation
{
    public class ProjectileView : MonoBehaviour
    {
        private Projectile _projectile;
        private SpriteRenderer _spriteRenderer;

        public Projectile Projectile => _projectile;

        public void Initialize(Projectile projectile)
        {
            _projectile = projectile;
            name = $"Proj_{projectile.Id}";
            transform.position = new Vector3(projectile.Position.x, projectile.Position.y, 0f);

            _spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            _spriteRenderer.sprite = projectile.IsAoE ? SpriteFactory.GetMagicOrbSprite() : SpriteFactory.GetArrowSprite();
            _spriteRenderer.sortingOrder = 20;

            if (projectile.IsAoE)
            {
                transform.localScale = new Vector3(1.5f, 1.5f, 1f);
            }
            else
            {
                transform.localScale = Vector3.one;
            }

            UpdateRotation();
        }

        public void Refresh()
        {
            if (_projectile == null || !_projectile.IsActive)
            {
                gameObject.SetActive(false);
                return;
            }

            transform.position = new Vector3(_projectile.Position.x, _projectile.Position.y, 0f);
            UpdateRotation();
        }

        private void UpdateRotation()
        {
            Vector2 dir = _projectile.TargetPosition - _projectile.Position;
            if (dir.sqrMagnitude > 0.001f)
            {
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
        }
    }
}
