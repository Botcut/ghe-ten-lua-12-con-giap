using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    public enum ScreenAspectRatioMode
    {
        PC_16_9 = 0,
        TikTok_9_16 = 1
    }

    [RequireComponent(typeof(Camera))]
    public class CameraController : MonoBehaviour
    {
        [SerializeField] private ScreenAspectRatioMode _mode = ScreenAspectRatioMode.PC_16_9;
        [SerializeField] private float _arenaWidth = 36f;
        [SerializeField] private float _arenaHeight = 20f;

        private Camera _cam;

        public ScreenAspectRatioMode CurrentMode => _mode;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            ApplyAspectRatioMode(_mode);
        }

        public void SetAspectRatioMode(ScreenAspectRatioMode mode)
        {
            _mode = mode;
            ApplyAspectRatioMode(_mode);
        }

        public void ApplyAspectRatioMode(ScreenAspectRatioMode mode)
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null) return;

            _cam.orthographic = true;
            transform.position = new Vector3(0f, 0f, -10f);

            float currentAspect = _cam.aspect;

            if (mode == ScreenAspectRatioMode.PC_16_9)
            {
                // Fit 16:9 (landscape)
                float targetAspect = 16f / 9f;
                float effectiveAspect = currentAspect > 0.01f ? currentAspect : targetAspect;

                float sizeByHeight = (_arenaHeight / 2f) + 1.5f;
                float sizeByWidth = ((_arenaWidth / 2f) + 1.5f) / effectiveAspect;
                _cam.orthographicSize = Mathf.Max(sizeByHeight, sizeByWidth);
            }
            else
            {
                // Fit 9:16 (portrait TikTok)
                float targetAspect = 9f / 16f;
                float effectiveAspect = currentAspect > 0.01f ? currentAspect : targetAspect;

                float sizeByHeight = (_arenaHeight / 2f) + 2.0f;
                float sizeByWidth = ((_arenaWidth / 2f) + 2.0f) / effectiveAspect;
                _cam.orthographicSize = Mathf.Max(sizeByHeight, sizeByWidth);
            }
        }

        private void OnValidate()
        {
            if (UnityEngine.Application.isPlaying && _cam != null)
            {
                ApplyAspectRatioMode(_mode);
            }
        }
    }
}
