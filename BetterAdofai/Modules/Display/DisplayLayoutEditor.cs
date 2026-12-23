using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityModManagerNet;

namespace BetterAdofai.Modules.Display
{
    /// <summary>
    /// 인게임 Display 항목의 드래그 이동, 핸들/휠 크기 조절, 스마트 정렬 스냅을 처리하는 오버레이 편집기.
    /// </summary>
    internal sealed class DisplayLayoutEditor
    {
        private static readonly Color BoxNormalColor = new Color(0.25f, 0.6f, 1f, 0.25f);
        private static readonly Color BoxDragColor = new Color(0.25f, 0.85f, 0.55f, 0.42f);
        private static readonly Color BoxResizeColor = new Color(0.25f, 0.85f, 0.55f, 0.32f);
        private static readonly Color HandleNormalColor = new Color(0.49f, 0.55f, 1f, 0.9f);
        private static readonly Color HandleActiveColor = new Color(0.25f, 0.9f, 0.55f, 1f);
        private static readonly Color SnapLineColor = new Color(0.35f, 0.88f, 1f, 0.85f);

        private struct EditSnapshot
        {
            public Vector2 Offset;
            public int FontSize;
        }

        private readonly Dictionary<DisplayItem, EditSnapshot> _backups = new Dictionary<DisplayItem, EditSnapshot>();

        private bool _wasUmmOpen;
        private GameObject _overlayObject;
        private RectTransform _saveButtonRect;
        private RectTransform _cancelButtonRect;
        private RectTransform _snapLineV;
        private RectTransform _snapLineH;
        private TextMeshProUGUI _statusText;

        private DisplayView _draggingView;
        private bool _isResizing;
        private Vector2 _dragStartLocalMouse;
        private Vector2 _dragStartOffset;
        private int _dragStartFontSize;

        public bool IsEditing { get; private set; }

        public void Enter(RectTransform overlayRoot, List<DisplayItem> items, List<DisplayView> views, TMP_FontAsset uiFont)
        {
            if (IsEditing || overlayRoot == null)
            {
                return;
            }

            _backups.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                _backups[item] = new EditSnapshot
                {
                    Offset = new Vector2(item.OffsetX, item.OffsetY),
                    FontSize = item.FontSize
                };
            }

            IsEditing = true;
            DisplayModule.IsEditingOverlay = true;
            _draggingView = null;
            _isResizing = false;

            overlayRoot.gameObject.SetActive(true);
            SetOverlayRaycastBlocking(overlayRoot, true);
            CreateOverlayUI(overlayRoot, uiFont);

            for (int i = 0; i < views.Count; i++)
            {
                AttachEditBox(views[i]);
            }

            // 편집 중 UMM 창이 클릭을 가로채지 않도록 숨기고 종료 시 복원합니다.
            _wasUmmOpen = UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened;
            if (_wasUmmOpen)
            {
                UnityModManager.UI.Instance.ToggleWindow(false);
            }
        }

        public void Exit(bool save, RectTransform overlayRoot, List<DisplayView> views, Action onExited)
        {
            if (!IsEditing)
            {
                return;
            }

            if (!save)
            {
                foreach (var pair in _backups)
                {
                    pair.Key.OffsetX = pair.Value.Offset.x;
                    pair.Key.OffsetY = pair.Value.Offset.y;
                    pair.Key.FontSize = pair.Value.FontSize;
                }
            }
            else
            {
                Main.Modules?.SaveAllSettings();
            }

            _backups.Clear();
            _draggingView = null;
            _isResizing = false;
            IsEditing = false;
            DisplayModule.IsEditingOverlay = false;
            SetOverlayRaycastBlocking(overlayRoot, false);

            for (int i = 0; i < views.Count; i++)
            {
                if (views[i].EditBox != null)
                {
                    UnityEngine.Object.Destroy(views[i].EditBox.gameObject);
                    views[i].EditBox = null;
                    views[i].ResizeHandle = null;
                }
            }

            if (_overlayObject != null)
            {
                UnityEngine.Object.Destroy(_overlayObject);
                _overlayObject = null;
                _saveButtonRect = null;
                _cancelButtonRect = null;
                _snapLineV = null;
                _snapLineH = null;
                _statusText = null;
            }

            onExited?.Invoke();

            if (_wasUmmOpen && UnityModManager.UI.Instance != null && !UnityModManager.UI.Instance.Opened)
            {
                _wasUmmOpen = false;
                UnityModManager.UI.Instance.ToggleWindow(true);
            }
        }

        public void OnViewsRebuilt()
        {
            if (IsEditing && _overlayObject != null)
            {
                _overlayObject.transform.SetAsFirstSibling();
            }
        }

        public void AttachEditBox(DisplayView view)
        {
            if (view.EditBox != null)
            {
                return;
            }

            Image boxImg = CreatePanel(view.Rect, "EditBox", BoxNormalColor);
            boxImg.transform.SetAsFirstSibling();

            RectTransform boxRect = boxImg.rectTransform;
            Vector2 anchor = DisplayModule.GetAnchorVector(view.Item.Anchor);
            boxRect.anchorMin = anchor;
            boxRect.anchorMax = anchor;
            boxRect.pivot = anchor;
            boxRect.anchoredPosition = Vector2.zero;
            boxRect.sizeDelta = GetViewHitSize(view);

            Image handleImg = CreatePanel(boxRect, "ResizeHandle", HandleNormalColor);
            RectTransform handleRect = handleImg.rectTransform;
            handleRect.anchorMin = new Vector2(1f, 0f);
            handleRect.anchorMax = new Vector2(1f, 0f);
            handleRect.pivot = new Vector2(1f, 0f);
            handleRect.anchoredPosition = Vector2.zero;
            handleRect.sizeDelta = new Vector2(18f, 18f);

            view.EditBox = boxImg;
            view.ResizeHandle = handleImg;
        }

        public void Update(RectTransform overlayRoot, List<DisplayView> views, Action onExited)
        {
            if (!IsEditing || overlayRoot == null)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Exit(true, overlayRoot, views, onExited);
                return;
            }

            for (int i = 0; i < views.Count; i++)
            {
                var view = views[i];
                if (view.EditBox != null && view.GameObject.activeSelf)
                {
                    view.EditBox.rectTransform.sizeDelta = GetViewHitSize(view);
                }
            }

            Vector2 screenPos = Input.mousePosition;

            HandleScrollResize(views, screenPos);

            if (Input.GetMouseButtonDown(0))
            {
                if (_saveButtonRect != null && RectTransformUtility.RectangleContainsScreenPoint(_saveButtonRect, screenPos, null))
                {
                    Exit(true, overlayRoot, views, onExited);
                    return;
                }

                if (_cancelButtonRect != null && RectTransformUtility.RectangleContainsScreenPoint(_cancelButtonRect, screenPos, null))
                {
                    Exit(false, overlayRoot, views, onExited);
                    return;
                }

                TryBeginDrag(overlayRoot, views, screenPos);
            }

            if (_draggingView != null && Input.GetMouseButton(0))
            {
                ContinueDrag(overlayRoot, views, screenPos);
            }

            if (_draggingView != null && Input.GetMouseButtonUp(0))
            {
                EndDrag();
            }
        }

        private void HandleScrollResize(List<DisplayView> views, Vector2 screenPos)
        {
            float scrollY = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scrollY) <= 0.01f || _draggingView != null)
            {
                return;
            }

            for (int i = views.Count - 1; i >= 0; i--)
            {
                var view = views[i];
                if (!view.GameObject.activeSelf || view.EditBox == null)
                {
                    continue;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(view.EditBox.rectTransform, screenPos, null))
                {
                    ApplyItemFontSize(view, view.Item.FontSize + (scrollY > 0f ? 2 : -2));
                    SetStatus(Loc.F("display.edit_resizing", view.Item.Name, view.Item.FontSize));
                    break;
                }
            }
        }

        private void TryBeginDrag(RectTransform overlayRoot, List<DisplayView> views, Vector2 screenPos)
        {
            for (int i = views.Count - 1; i >= 0; i--)
            {
                var view = views[i];
                if (!view.GameObject.activeSelf || view.EditBox == null)
                {
                    continue;
                }

                if (view.ResizeHandle != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(view.ResizeHandle.rectTransform, screenPos, null))
                {
                    _draggingView = view;
                    _isResizing = true;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartFontSize = view.Item.FontSize;
                    view.ResizeHandle.color = HandleActiveColor;
                    view.EditBox.color = BoxResizeColor;
                    return;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(view.EditBox.rectTransform, screenPos, null))
                {
                    _draggingView = view;
                    _isResizing = false;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartOffset = new Vector2(view.Item.OffsetX, view.Item.OffsetY);
                    view.EditBox.color = BoxDragColor;
                    return;
                }
            }
        }

        private void ContinueDrag(RectTransform overlayRoot, List<DisplayView> views, Vector2 screenPos)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out Vector2 currentLocalMouse);
            Vector2 delta = currentLocalMouse - _dragStartLocalMouse;

            if (_isResizing)
            {
                int nextSize = _dragStartFontSize + Mathf.RoundToInt((delta.x - delta.y) * 0.25f);
                ApplyItemFontSize(_draggingView, nextSize);
                SetStatus(Loc.F("display.edit_resizing", _draggingView.Item.Name, _draggingView.Item.FontSize));
                return;
            }

            Vector2 newOffset = _dragStartOffset + delta;
            bool disableSnap = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (!disableSnap)
            {
                newOffset = ApplyAlignmentSnap(overlayRoot, views, _draggingView, newOffset, out float? snappedX, out float? snappedY);
                UpdateSnapGuideLines(snappedX, snappedY);
            }
            else
            {
                UpdateSnapGuideLines(null, null);
            }

            _draggingView.Item.OffsetX = Mathf.Round(newOffset.x);
            _draggingView.Item.OffsetY = Mathf.Round(newOffset.y);
            _draggingView.Rect.anchoredPosition = new Vector2(_draggingView.Item.OffsetX, _draggingView.Item.OffsetY);
            SetStatus(Loc.F("display.edit_moving", _draggingView.Item.Name, _draggingView.Item.OffsetX, _draggingView.Item.OffsetY));
        }

        private void EndDrag()
        {
            if (_draggingView.EditBox != null)
            {
                _draggingView.EditBox.color = BoxNormalColor;
            }

            if (_draggingView.ResizeHandle != null)
            {
                _draggingView.ResizeHandle.color = HandleNormalColor;
            }

            UpdateSnapGuideLines(null, null);
            _draggingView = null;
            _isResizing = false;
            SetStatus(Loc.T("display.edit_hint"));
        }

        private void CreateOverlayUI(RectTransform overlayRoot, TMP_FontAsset uiFont)
        {
            if (_overlayObject != null)
            {
                UnityEngine.Object.Destroy(_overlayObject);
            }

            // 전체 화면 레이캐스트를 가로채 아래 게임 UI(버튼·메뉴)가 눌리지 않게 차단합니다.
            Image bgImage = CreatePanel(overlayRoot, "Display_PositionEditOverlay", new Color(0f, 0f, 0f, 0.42f), raycast: true);
            _overlayObject = bgImage.gameObject;
            _overlayObject.transform.SetAsFirstSibling();
            StretchFull(bgImage.rectTransform);

            Image barImage = CreatePanel(_overlayObject.transform, "Toolbar", new Color(0.08f, 0.08f, 0.1f, 0.92f), raycast: true);
            RectTransform barRect = barImage.rectTransform;
            barRect.anchorMin = new Vector2(0.5f, 1f);
            barRect.anchorMax = new Vector2(0.5f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = new Vector2(0f, -20f);
            barRect.sizeDelta = new Vector2(940f, 56f);

            var labelObj = new GameObject("StatusLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObj.transform.SetParent(barRect, false);
            var labelRect = labelObj.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(18f, 0f);
            labelRect.offsetMax = new Vector2(-252f, 0f);

            _statusText = labelObj.GetComponent<TextMeshProUGUI>();
            _statusText.font = uiFont;
            _statusText.fontSize = 18;
            _statusText.alignment = TextAlignmentOptions.MidlineLeft;
            _statusText.textWrappingMode = TextWrappingModes.NoWrap;
            _statusText.color = Color.white;
            _statusText.raycastTarget = false;
            _statusText.text = Loc.T("display.edit_hint");

            _saveButtonRect = CreateToolbarButton(barRect, Loc.T("display.edit_save"), new Vector2(-114f, 0f), 128f,
                new Color(0.18f, 0.56f, 0.34f, 1f), uiFont);
            _cancelButtonRect = CreateToolbarButton(barRect, Loc.T("display.edit_cancel"), new Vector2(-16f, 0f), 88f,
                new Color(0.58f, 0.2f, 0.2f, 1f), uiFont);

            _snapLineV = CreateSnapGuideLine(_overlayObject.transform, "SnapLineV", true);
            _snapLineH = CreateSnapGuideLine(_overlayObject.transform, "SnapLineH", false);
        }

        private static RectTransform CreateSnapGuideLine(Transform parent, string name, bool vertical)
        {
            Image img = CreatePanel(parent, name, SnapLineColor);
            RectTransform rect = img.rectTransform;
            if (vertical)
            {
                rect.anchorMin = new Vector2(0.5f, 0f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.sizeDelta = new Vector2(2f, 0f);
            }
            else
            {
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(1f, 0.5f);
                rect.sizeDelta = new Vector2(0f, 2f);
            }

            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            img.gameObject.SetActive(false);
            return rect;
        }

        private static RectTransform CreateToolbarButton(Transform parent, string label, Vector2 anchoredPos, float width, Color bgColor, TMP_FontAsset font)
        {
            Image img = CreatePanel(parent, $"Btn_{label}", bgColor);
            RectTransform rect = img.rectTransform;
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(width, 36f);

            var txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtObj.transform.SetParent(rect, false);
            StretchFull(txtObj.GetComponent<RectTransform>());

            var txt = txtObj.GetComponent<TextMeshProUGUI>();
            txt.font = font;
            txt.fontSize = 16;
            txt.alignment = TextAlignmentOptions.Center;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            txt.color = Color.white;
            txt.raycastTarget = false;
            txt.text = label;

            return rect;
        }

        private static Vector2 ApplyAlignmentSnap(
            RectTransform overlayRoot,
            List<DisplayView> views,
            DisplayView moving,
            Vector2 candidateOffset,
            out float? snappedX,
            out float? snappedY)
        {
            const float snapThreshold = 10f;
            snappedX = null;
            snappedY = null;

            Rect movingRect = GetLocalBounds(overlayRoot, moving, candidateOffset);
            float[] movingXs = { movingRect.xMin, movingRect.center.x, movingRect.xMax };
            float[] movingYs = { movingRect.yMin, movingRect.center.y, movingRect.yMax };

            float bestDx = snapThreshold + 1f;
            float bestDy = snapThreshold + 1f;

            // 화면 정중앙 (X=0, Y=0) 스냅 후보
            CheckSnapAxis(movingXs, 0f, ref bestDx, ref snappedX);
            CheckSnapAxis(movingYs, 0f, ref bestDy, ref snappedY);

            // 다른 활성 항목들의 좌/중앙/우 및 상/중앙/하 스냅 후보
            for (int i = 0; i < views.Count; i++)
            {
                var other = views[i];
                if (other == moving || !other.GameObject.activeSelf)
                {
                    continue;
                }

                Rect otherRect = GetLocalBounds(overlayRoot, other, new Vector2(other.Item.OffsetX, other.Item.OffsetY));
                CheckSnapAxis(movingXs, otherRect.xMin, ref bestDx, ref snappedX);
                CheckSnapAxis(movingXs, otherRect.center.x, ref bestDx, ref snappedX);
                CheckSnapAxis(movingXs, otherRect.xMax, ref bestDx, ref snappedX);

                CheckSnapAxis(movingYs, otherRect.yMin, ref bestDy, ref snappedY);
                CheckSnapAxis(movingYs, otherRect.center.y, ref bestDy, ref snappedY);
                CheckSnapAxis(movingYs, otherRect.yMax, ref bestDy, ref snappedY);
            }

            if (snappedX.HasValue)
            {
                candidateOffset.x += bestDx;
            }

            if (snappedY.HasValue)
            {
                candidateOffset.y += bestDy;
            }

            return candidateOffset;
        }

        private static void CheckSnapAxis(float[] movingPoints, float target, ref float bestDelta, ref float? snappedTarget)
        {
            for (int i = 0; i < movingPoints.Length; i++)
            {
                float delta = target - movingPoints[i];
                if (Mathf.Abs(delta) < Mathf.Abs(bestDelta))
                {
                    bestDelta = delta;
                    snappedTarget = target;
                }
            }
        }

        private static Rect GetLocalBounds(RectTransform overlayRoot, DisplayView view, Vector2 offset)
        {
            Rect canvasRect = overlayRoot.rect;
            Vector2 anchor = DisplayModule.GetAnchorVector(view.Item.Anchor);
            Vector2 size = GetViewHitSize(view);

            float pivotX = canvasRect.xMin + canvasRect.width * anchor.x + offset.x;
            float pivotY = canvasRect.yMin + canvasRect.height * anchor.y + offset.y;

            return new Rect(pivotX - size.x * anchor.x, pivotY - size.y * anchor.y, size.x, size.y);
        }

        private void UpdateSnapGuideLines(float? x, float? y)
        {
            SetGuideLine(_snapLineV, x.HasValue, x.HasValue ? new Vector2(x.Value, 0f) : Vector2.zero);
            SetGuideLine(_snapLineH, y.HasValue, y.HasValue ? new Vector2(0f, y.Value) : Vector2.zero);
        }

        private static void SetGuideLine(RectTransform line, bool visible, Vector2 pos)
        {
            if (line == null)
            {
                return;
            }

            if (line.gameObject.activeSelf != visible)
            {
                line.gameObject.SetActive(visible);
            }

            if (visible)
            {
                line.anchoredPosition = pos;
            }
        }

        private void SetStatus(string text)
        {
            if (_statusText != null)
            {
                _statusText.text = text;
            }
        }

        private static void SetOverlayRaycastBlocking(RectTransform overlayRoot, bool enabled)
        {
            var raycaster = overlayRoot != null ? overlayRoot.GetComponentInParent<GraphicRaycaster>() : null;
            if (raycaster != null)
            {
                raycaster.enabled = enabled;
            }
        }

        private static void ApplyItemFontSize(DisplayView view, int size)
        {
            int clamped = Mathf.Clamp(size, 10, 128);
            if (view.Item.FontSize == clamped && Mathf.Approximately(view.Text.fontSize, clamped))
            {
                return;
            }

            view.Item.FontSize = clamped;
            view.Text.fontSize = clamped;
            if (view.EditBox != null)
            {
                view.EditBox.rectTransform.sizeDelta = GetViewHitSize(view);
            }
        }

        private static Vector2 GetViewHitSize(DisplayView view)
        {
            return new Vector2(
                Mathf.Max(140f, view.Text.preferredWidth + 28f),
                Mathf.Max(40f, view.Text.preferredHeight + 16f));
        }

        private static Image CreatePanel(Transform parent, string name, Color color, bool raycast = false)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            var img = obj.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
