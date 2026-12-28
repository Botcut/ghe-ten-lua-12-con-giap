using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Smooth drag-and-drop card reordering component for both PC Mouse and Mobile Touch.
    /// - PC Mouse or non-overflowing card rows: drag immediately in any direction to reorder!
    /// - Overflowing touch ScrollRect (long 8+ card hand on mobile): quick flat swipe scrolls the hand,
    ///   while pulling a card upward or holding briefly (0.20s) lifts it cleanly to reorder + auto-scrolls at edges.
    /// - Suppresses accidental Button clicks right after a drag drop.
    /// </summary>
    public sealed class CardDragReorderItem : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RectTransform _layoutItem;
        private RectTransform _layoutContainer;
        private RectTransform _dragLayer;
        private ScrollRect _parentScrollRect;
        private bool _requireHoldOrLiftWhenScrollable;

        private Action _onDragStarted;
        private Action _onSlotShifted;
        private Action<int, int> _onDragFinished;
        private Action _onDragCancelled;

        private bool _isPointerDown;
        private bool _holdArmed;
        private bool _isReordering;
        private bool _forwardingToScroll;
        private float _pointerDownTime;
        private Vector2 _pointerDownScreenPos;
        private Vector2 _lastPointerScreenPos;
        private Camera _pressCamera;

        private int _fromIndex = -1;
        private int _lastSlotIndex = -1;
        private GameObject _placeholderGo;
        private CanvasGroup _canvasGroup;
        private Vector2 _dragPointerOffset;
        private Vector2 _origAnchorMin;
        private Vector2 _origAnchorMax;
        private Vector2 _origPivot;
        private Vector2 _origSizeDelta;
        private Vector3 _origLocalScale = Vector3.one;
        private Quaternion _origLocalRot = Quaternion.identity;
        private float _currentTiltZ;
        private int _suppressClickUntilFrame = -1;

        public bool IsReordering => _isReordering;

        public void Configure(
            RectTransform layoutItem,
            RectTransform layoutContainer,
            RectTransform dragLayer,
            ScrollRect parentScrollRect,
            bool requireHoldOrLiftWhenScrollable,
            Action onDragStarted,
            Action onSlotShifted,
            Action<int, int> onDragFinished,
            Action onDragCancelled)
        {
            _layoutItem = layoutItem;
            _layoutContainer = layoutContainer;
            _dragLayer = dragLayer;
            _parentScrollRect = parentScrollRect;
            _requireHoldOrLiftWhenScrollable = requireHoldOrLiftWhenScrollable;
            _onDragStarted = onDragStarted;
            _onSlotShifted = onSlotShifted;
            _onDragFinished = onDragFinished;
            _onDragCancelled = onDragCancelled;
        }

        /// <summary>
        /// Returns true if a drag just occurred and the sibling Button's onClick should be ignored.
        /// </summary>
        public bool ShouldSuppressClick()
        {
            return _isReordering || Time.frameCount <= _suppressClickUntilFrame;
        }

        public void ForceCancelDrag()
        {
            if (_isReordering)
            {
                CleanupDragVisuals(restoreIndex: _fromIndex);
                _isReordering = false;
                _isPointerDown = false;
                _holdArmed = false;
                _forwardingToScroll = false;
                _onDragCancelled?.Invoke();
            }
            else if (_holdArmed && _layoutItem != null)
            {
                _layoutItem.localScale = _origLocalScale;
                _holdArmed = false;
                _isPointerDown = false;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_layoutItem == null || _layoutContainer == null || _dragLayer == null) return;
            if (_layoutContainer.childCount < 2) return;

            _isPointerDown = true;
            _holdArmed = false;
            _forwardingToScroll = false;
            _pointerDownTime = Time.unscaledTime;
            _pointerDownScreenPos = eventData.position;
            _lastPointerScreenPos = eventData.position;
            _pressCamera = eventData.pressEventCamera;
            _origLocalScale = _layoutItem.localScale;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPointerDown = false;
            if (_holdArmed && !_isReordering && _layoutItem != null)
            {
                _layoutItem.localScale = _origLocalScale;
            }
            _holdArmed = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_layoutItem == null || _layoutContainer == null || _dragLayer == null || _layoutContainer.childCount < 2)
            {
                ForwardScrollBegin(eventData);
                return;
            }

            Vector2 delta = eventData.position - _pointerDownScreenPos;
            bool isMouse = eventData.pointerId < 0;
            bool canScroll = IsScrollableOverflow();
            bool pulledUpward = delta.y > 14f && delta.y > Mathf.Abs(delta.x) * 0.65f;

            // On touch devices with a long overflowing hand, allow normal flat horizontal swipe to scroll;
            // pulling upward or holding 0.20s enters reorder mode! On PC mouse or short rows, drag immediately!
            if (_requireHoldOrLiftWhenScrollable && canScroll && !isMouse && !_holdArmed && !pulledUpward)
            {
                ForwardScrollBegin(eventData);
                return;
            }

            StartReorderDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_forwardingToScroll)
            {
                if (_parentScrollRect != null) _parentScrollRect.OnDrag(eventData);
                return;
            }
            if (!_isReordering || _layoutItem == null || _dragLayer == null) return;

            _lastPointerScreenPos = eventData.position;
            UpdateDraggedCardTransform(eventData);
            UpdatePlaceholderSlot(eventData.position.x);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _isPointerDown = false;
            _holdArmed = false;

            if (_forwardingToScroll)
            {
                _forwardingToScroll = false;
                _suppressClickUntilFrame = Time.frameCount + 2;
                if (_parentScrollRect != null) _parentScrollRect.OnEndDrag(eventData);
                return;
            }

            if (!_isReordering) return;

            _suppressClickUntilFrame = Time.frameCount + 2;
            int fromIdx = _fromIndex;
            int toIdx = _placeholderGo != null ? _placeholderGo.transform.GetSiblingIndex() : fromIdx;

            CleanupDragVisuals(restoreIndex: toIdx);
            _isReordering = false;

            _onDragFinished?.Invoke(fromIdx, toIdx);
        }

        private void Update()
        {
            // Touch press-and-hold tactile arming on scrollable long hands (0.20s)
            if (_isPointerDown && !_isReordering && !_forwardingToScroll && !_holdArmed &&
                _requireHoldOrLiftWhenScrollable && IsScrollableOverflow() && _layoutItem != null)
            {
                if (Time.unscaledTime - _pointerDownTime >= 0.20f)
                {
                    _holdArmed = true;
                    _layoutItem.localScale = _origLocalScale * 1.05f;
                    _onSlotShifted?.Invoke();
                }
            }

            // Smooth edge auto-scrolling when dragging a card near the left/right edges of a long hand!
            if (_isReordering && _parentScrollRect != null && _parentScrollRect.viewport != null && IsScrollableOverflow())
            {
                RectTransform vp = _parentScrollRect.viewport;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(vp, _lastPointerScreenPos, _pressCamera, out Vector2 vpLocal))
                {
                    Rect r = vp.rect;
                    const float edgeZone = 95f;
                    float scrollDir = 0f;
                    if (vpLocal.x < r.xMin + edgeZone)
                        scrollDir = -Mathf.Clamp01((r.xMin + edgeZone - vpLocal.x) / edgeZone);
                    else if (vpLocal.x > r.xMax - edgeZone)
                        scrollDir = Mathf.Clamp01((vpLocal.x - (r.xMax - edgeZone)) / edgeZone);

                    if (Mathf.Abs(scrollDir) > 0.01f)
                    {
                        float overflow = Mathf.Max(1f, _layoutContainer.rect.width - r.width);
                        float speedPxPerSec = 520f * scrollDir;
                        float normDelta = (speedPxPerSec * Time.unscaledDeltaTime) / overflow;
                        _parentScrollRect.horizontalNormalizedPosition = Mathf.Clamp01(_parentScrollRect.horizontalNormalizedPosition + normDelta);
                        UpdatePlaceholderSlot(_lastPointerScreenPos.x);
                    }
                }
            }

            // Gently settle card tilt back toward upright when pointer pauses
            if (_isReordering && _layoutItem != null)
            {
                _currentTiltZ = Mathf.Lerp(_currentTiltZ, 0f, Time.unscaledDeltaTime * 11f);
                _layoutItem.localRotation = Quaternion.Euler(0f, 0f, _currentTiltZ);
            }
        }

        private void OnDisable()
        {
            if (_isReordering)
                ForceCancelDrag();
        }

        private bool IsScrollableOverflow()
        {
            if (_parentScrollRect == null || _parentScrollRect.viewport == null || _layoutContainer == null)
                return false;
            return _layoutContainer.rect.width > _parentScrollRect.viewport.rect.width + 6f;
        }

        private void ForwardScrollBegin(PointerEventData eventData)
        {
            if (_parentScrollRect == null) return;
            _forwardingToScroll = true;
            _parentScrollRect.OnBeginDrag(eventData);
        }

        private void StartReorderDrag(PointerEventData eventData)
        {
            _isReordering = true;
            _forwardingToScroll = false;
            _suppressClickUntilFrame = Time.frameCount + 2;
            _fromIndex = _layoutItem.GetSiblingIndex();
            _lastSlotIndex = _fromIndex;
            _pressCamera = eventData.pressEventCamera;
            _lastPointerScreenPos = eventData.position;
            _currentTiltZ = 0f;

            // Cache original RectTransform setup
            _origAnchorMin = _layoutItem.anchorMin;
            _origAnchorMax = _layoutItem.anchorMax;
            _origPivot = _layoutItem.pivot;
            _origSizeDelta = _layoutItem.sizeDelta;
            _origLocalRot = _layoutItem.localRotation;

            Vector2 liveSize = _layoutItem.rect.size;
            if (liveSize.x < 40f || liveSize.y < 40f) liveSize = _origSizeDelta;

            // Create glowing drop-slot placeholder right inside the HorizontalLayoutGroup
            _placeholderGo = new GameObject("CardDropPlaceholder");
            _placeholderGo.transform.SetParent(_layoutContainer, false);
            _placeholderGo.transform.SetSiblingIndex(_fromIndex);
            RectTransform prt = _placeholderGo.AddComponent<RectTransform>();
            prt.sizeDelta = liveSize;
            LayoutElement ple = _placeholderGo.AddComponent<LayoutElement>();
            LayoutElement srcLe = _layoutItem.GetComponent<LayoutElement>();
            ple.preferredWidth = srcLe != null && srcLe.preferredWidth > 0f ? srcLe.preferredWidth : liveSize.x;
            ple.preferredHeight = srcLe != null && srcLe.preferredHeight > 0f ? srcLe.preferredHeight : liveSize.y;
            Image pImg = _placeholderGo.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(pImg, new Color(1f, 0.88f, 0.34f, 0.14f), 18);
            pImg.raycastTarget = false;
            Image pBdr = UiRoundedStyle.AddBorder(_placeholderGo.transform, new Color(1f, 0.88f, 0.34f, 0.72f), 18, 3);
            pBdr.raycastTarget = false;

            // Lift card onto top-level drag layer so ScrollRect RectMask2D never clips it!
            _canvasGroup = _layoutItem.GetComponent<CanvasGroup>() ?? _layoutItem.gameObject.AddComponent<CanvasGroup>();
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.alpha = 0.96f;

            Vector3 worldPos = _layoutItem.position;
            _layoutItem.SetParent(_dragLayer, worldPositionStays: true);
            _layoutItem.SetAsLastSibling();
            _layoutItem.anchorMin = new Vector2(0.5f, 0.5f);
            _layoutItem.anchorMax = new Vector2(0.5f, 0.5f);
            _layoutItem.pivot = new Vector2(0.5f, 0.5f);
            _layoutItem.sizeDelta = liveSize;
            _layoutItem.position = worldPos;
            _layoutItem.localScale = Vector3.one * 1.09f;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_dragLayer, eventData.position, _pressCamera, out Vector2 ptrLocal))
            {
                Vector2 cardLocal = _layoutItem.localPosition;
                _dragPointerOffset = (cardLocal - ptrLocal) + new Vector2(0f, 24f);
            }
            else
            {
                _dragPointerOffset = new Vector2(0f, 24f);
            }

            _onDragStarted?.Invoke();
            UpdateDraggedCardTransform(eventData);
        }

        private void UpdateDraggedCardTransform(PointerEventData eventData)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_dragLayer, eventData.position, _pressCamera, out Vector2 ptrLocal))
            {
                _layoutItem.localPosition = ptrLocal + _dragPointerOffset;
            }
            float targetTilt = Mathf.Clamp(-eventData.delta.x * 0.42f, -11f, 11f);
            _currentTiltZ = Mathf.Lerp(_currentTiltZ, targetTilt, 0.45f);
            _layoutItem.localRotation = Quaternion.Euler(0f, 0f, _currentTiltZ);
        }

        private void UpdatePlaceholderSlot(float pointerScreenX)
        {
            if (_placeholderGo == null || _layoutContainer == null) return;

            int targetIndex = 0;
            int childCount = _layoutContainer.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform child = _layoutContainer.GetChild(i);
                if (child.gameObject == _placeholderGo) continue;
                Vector2 childScreen = RectTransformUtility.WorldToScreenPoint(_pressCamera, child.position);
                if (pointerScreenX > childScreen.x)
                    targetIndex++;
            }

            if (_placeholderGo.transform.GetSiblingIndex() != targetIndex)
            {
                _placeholderGo.transform.SetSiblingIndex(targetIndex);
                if (targetIndex != _lastSlotIndex)
                {
                    _lastSlotIndex = targetIndex;
                    _onSlotShifted?.Invoke();
                }
            }
        }

        private void CleanupDragVisuals(int restoreIndex)
        {
            if (_placeholderGo != null)
            {
                _placeholderGo.SetActive(false);
                _placeholderGo.transform.SetParent(null, false);
                if (UnityEngine.Application.isPlaying) Destroy(_placeholderGo);
                else DestroyImmediate(_placeholderGo);
                _placeholderGo = null;
            }

            if (_layoutItem != null && _layoutContainer != null)
            {
                _layoutItem.SetParent(_layoutContainer, worldPositionStays: false);
                int clamped = Mathf.Clamp(restoreIndex, 0, Math.Max(0, _layoutContainer.childCount - 1));
                _layoutItem.SetSiblingIndex(clamped);
                _layoutItem.anchorMin = _origAnchorMin;
                _layoutItem.anchorMax = _origAnchorMax;
                _layoutItem.pivot = _origPivot;
                _layoutItem.sizeDelta = _origSizeDelta;
                _layoutItem.localScale = _origLocalScale;
                _layoutItem.localRotation = _origLocalRot;
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.blocksRaycasts = true;
                _canvasGroup.alpha = 1f;
            }
        }
    }
}
