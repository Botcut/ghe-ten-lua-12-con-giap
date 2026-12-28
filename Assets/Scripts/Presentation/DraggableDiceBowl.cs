using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Interactive "Nặn Bát" (Draggable Dice Bowl) controller for PC Mouse & Mobile Touch.
    /// Allows the player to freely drag the porcelain bowl in ANY direction over the 3 dice,
    /// peek slowly at each die, pull it back, or drag it completely off to trigger reveal!
    /// </summary>
    public sealed class DraggableDiceBowl : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerUpHandler
    {
        private RectTransform _bowlRt;
        private RectTransform _boundsParent;
        private float _maxDragRadius = 250f;
        private float _openThreshold = 175f;
        private bool _isDragging;
        private bool _isLockedOpen;
        private Vector2 _dragOffset;
        private Action<float> _onRevealProgressChanged;
        private Action _onFullyOpened;

        public bool IsLockedOpen => _isLockedOpen;
        public float RevealProgress => _bowlRt == null ? 0f : Mathf.Clamp01(_bowlRt.anchoredPosition.magnitude / Mathf.Max(1f, _openThreshold));

        public void Configure(
            RectTransform boundsParent,
            float maxDragRadius,
            float openThreshold,
            Action<float> onRevealProgressChanged,
            Action onFullyOpened)
        {
            _bowlRt = transform as RectTransform;
            _boundsParent = boundsParent;
            _maxDragRadius = Mathf.Max(80f, maxDragRadius);
            _openThreshold = Mathf.Clamp(openThreshold, 40f, _maxDragRadius);
            _onRevealProgressChanged = onRevealProgressChanged;
            _onFullyOpened = onFullyOpened;
            ResetToCenter();
        }

        public void ResetToCenter()
        {
            _isDragging = false;
            _isLockedOpen = false;
            if (_bowlRt == null) _bowlRt = transform as RectTransform;
            if (_bowlRt != null)
            {
                _bowlRt.anchoredPosition = Vector2.zero;
                _bowlRt.localScale = Vector3.one;
            }
            _onRevealProgressChanged?.Invoke(0f);
        }

        public void ForceOpenNow()
        {
            if (_isLockedOpen) return;
            _isLockedOpen = true;
            _isDragging = false;
            if (_bowlRt != null)
            {
                Vector2 dir = _bowlRt.anchoredPosition.sqrMagnitude > 4f
                    ? _bowlRt.anchoredPosition.normalized
                    : new Vector2(0.70f, 0.72f).normalized;
                _bowlRt.anchoredPosition = dir * _maxDragRadius;
                _bowlRt.localScale = Vector3.one * 0.92f;
            }
            _onRevealProgressChanged?.Invoke(1f);
            _onFullyOpened?.Invoke();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_isLockedOpen || _bowlRt == null || _boundsParent == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _boundsParent, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            {
                _dragOffset = _bowlRt.anchoredPosition - localPt;
            }
            _bowlRt.localScale = Vector3.one * 1.03f;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_isLockedOpen) return;
            _isDragging = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_isLockedOpen || _bowlRt == null || _boundsParent == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _boundsParent, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
                return;

            Vector2 nextPos = localPt + _dragOffset;
            if (nextPos.magnitude > _maxDragRadius)
                nextPos = nextPos.normalized * _maxDragRadius;

            _bowlRt.anchoredPosition = nextPos;
            float progress = Mathf.Clamp01(nextPos.magnitude / Mathf.Max(1f, _openThreshold));
            _onRevealProgressChanged?.Invoke(progress);

            if (nextPos.magnitude >= _openThreshold)
            {
                _isLockedOpen = true;
                _isDragging = false;
                _bowlRt.localScale = Vector3.one * 0.94f;
                _onFullyOpened?.Invoke();
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _isDragging = false;
            if (!_isLockedOpen && _bowlRt != null)
                _bowlRt.localScale = Vector3.one;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_isDragging && !_isLockedOpen && _bowlRt != null)
                _bowlRt.localScale = Vector3.one;
        }
    }
}
