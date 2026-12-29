using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using BetterAdofai.UI;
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
        private static readonly Color ScrimColor = new Color(0.03f, 0.035f, 0.05f, 0.50f);
        private static readonly Color ToolbarColor = new Color(0.085f, 0.090f, 0.110f, 0.96f);
        private static readonly Color SaveNormalColor = new Color(0.17f, 0.43f, 0.31f, 1f);
        private static readonly Color SaveHoverColor = new Color(0.22f, 0.52f, 0.38f, 1f);
        private static readonly Color CancelNormalColor = new Color(0.16f, 0.17f, 0.205f, 1f);
        private static readonly Color CancelHoverColor = new Color(0.22f, 0.235f, 0.28f, 1f);

        private static readonly Color BoxNormalColor = new Color(0.35f, 0.65f, 1f, 0.80f);
        private static readonly Color BoxDragColor = new Color(0.30f, 0.80f, 0.56f, 0.95f);
        private static readonly Color BoxResizeColor = new Color(0.30f, 0.80f, 0.56f, 0.90f);
        private static readonly Color HandleNormalColor = new Color(0.35f, 0.65f, 1f, 0.92f);
        private static readonly Color HandleActiveColor = new Color(0.30f, 0.84f, 0.58f, 1f);
        private static readonly Color SnapLineColor = new Color(0.35f, 0.82f, 1f, 0.85f);

        private struct EditSnapshot
        {
            public Vector2 Offset;
            public int FontSize;
        }

        private readonly Dictionary<DisplayItem, EditSnapshot> _backups = new Dictionary<DisplayItem, EditSnapshot>();

        private ComboCounterSettings _comboSettings;
        private ComboCounterView _comboView;
        private EditSnapshot _comboBackup;
        private bool _hasComboBackup;

        private JudgementCounterSettings _judgeSettings;
        private JudgementCounterView _judgeView;
        private EditSnapshot _judgeBackup;
        private bool _hasJudgeBackup;

        private ProgressBarSettings _pbarSettings;
        private ProgressBarView _pbarView;
        private Vector2 _pbarBackupOffset;
        private float _pbarBackupWidth;
        private float _pbarBackupHeight;
        private bool _hasPbarBackup;

        private bool _wasUmmOpen;
        private GameObject _overlayObject;
        private Image _saveButtonImage;
        private Image _cancelButtonImage;
        private RectTransform _saveButtonRect;
        private RectTransform _cancelButtonRect;
        private RectTransform _snapLineV;
        private RectTransform _snapLineH;
        private TextMeshProUGUI _statusText;
        private Sprite _roundedFillSprite;
        private Sprite _roundedFrameSprite;
        private Texture2D _roundedFillTex;
        private Texture2D _roundedFrameTex;

        private DisplayView _draggingView;
        private bool _draggingCombo;
        private bool _draggingJudge;
        private bool _draggingPbar;
        private bool _isResizing;
        private Vector2 _dragStartLocalMouse;
        private Vector2 _dragStartOffset;
        private int _dragStartFontSize;
        private float _dragStartPbarWidth;
        private float _dragStartPbarHeight;

        public bool IsEditing { get; private set; }

        public void Enter(
            RectTransform overlayRoot,
            List<DisplayItem> items,
            List<DisplayView> views,
            TMP_FontAsset uiFont,
            ComboCounterSettings comboSettings = null,
            ComboCounterView comboView = null,
            JudgementCounterSettings judgeSettings = null,
            JudgementCounterView judgeView = null,
            ProgressBarSettings pbarSettings = null,
            ProgressBarView pbarView = null)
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

            _comboSettings = comboSettings;
            _comboView = comboView;
            _hasComboBackup = comboSettings != null;
            if (_hasComboBackup)
            {
                _comboBackup = new EditSnapshot
                {
                    Offset = new Vector2(comboSettings.OffsetX, comboSettings.OffsetY),
                    FontSize = comboSettings.FontSize
                };
            }

            _judgeSettings = judgeSettings;
            _judgeView = judgeView;
            _hasJudgeBackup = judgeSettings != null;
            if (_hasJudgeBackup)
            {
                _judgeBackup = new EditSnapshot
                {
                    Offset = new Vector2(judgeSettings.OffsetX, judgeSettings.OffsetY),
                    FontSize = judgeSettings.FontSize
                };
            }

            _pbarSettings = pbarSettings;
            _pbarView = pbarView;
            _hasPbarBackup = pbarSettings != null;
            if (_hasPbarBackup)
            {
                _pbarBackupOffset = new Vector2(pbarSettings.OffsetX, pbarSettings.OffsetY);
                _pbarBackupWidth = pbarSettings.Width;
                _pbarBackupHeight = pbarSettings.Height;
            }

            IsEditing = true;
            DisplayModule.IsEditingOverlay = true;
            _draggingView = null;
            _draggingCombo = false;
            _draggingJudge = false;
            _draggingPbar = false;
            _isResizing = false;

            overlayRoot.gameObject.SetActive(true);
            SetOverlayRaycastBlocking(overlayRoot, true);
            CreateOverlayUI(overlayRoot, uiFont);

            for (int i = 0; i < views.Count; i++)
            {
                AttachEditBox(views[i]);
            }

            AttachComboEditBox();
            AttachJudgeEditBox();
            AttachPbarEditBox();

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

                if (_hasComboBackup && _comboSettings != null)
                {
                    _comboSettings.OffsetX = _comboBackup.Offset.x;
                    _comboSettings.OffsetY = _comboBackup.Offset.y;
                    _comboSettings.FontSize = _comboBackup.FontSize;
                }

                if (_hasJudgeBackup && _judgeSettings != null)
                {
                    _judgeSettings.OffsetX = _judgeBackup.Offset.x;
                    _judgeSettings.OffsetY = _judgeBackup.Offset.y;
                    _judgeSettings.FontSize = _judgeBackup.FontSize;
                }

                if (_hasPbarBackup && _pbarSettings != null)
                {
                    _pbarSettings.OffsetX = _pbarBackupOffset.x;
                    _pbarSettings.OffsetY = _pbarBackupOffset.y;
                    _pbarSettings.Width = _pbarBackupWidth;
                    _pbarSettings.Height = _pbarBackupHeight;
                }
            }
            else
            {
                Main.Modules?.SaveAllSettings();
            }

            _backups.Clear();
            _draggingView = null;
            _draggingCombo = false;
            _draggingJudge = false;
            _draggingPbar = false;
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

            if (_comboView != null && _comboView.EditBox != null)
            {
                UnityEngine.Object.Destroy(_comboView.EditBox.gameObject);
                _comboView.EditBox = null;
                _comboView.ResizeHandle = null;
            }

            if (_judgeView != null && _judgeView.EditBox != null)
            {
                UnityEngine.Object.Destroy(_judgeView.EditBox.gameObject);
                _judgeView.EditBox = null;
                _judgeView.ResizeHandle = null;
            }

            if (_pbarView != null && _pbarView.EditBox != null)
            {
                UnityEngine.Object.Destroy(_pbarView.EditBox.gameObject);
                _pbarView.EditBox = null;
                _pbarView.ResizeHandle = null;
            }

            _comboSettings = null;
            _comboView = null;
            _hasComboBackup = false;
            _judgeSettings = null;
            _judgeView = null;
            _hasJudgeBackup = false;
            _pbarSettings = null;
            _pbarView = null;
            _hasPbarBackup = false;

            if (_overlayObject != null)
            {
                UnityEngine.Object.Destroy(_overlayObject);
                _overlayObject = null;
                _saveButtonImage = null;
                _cancelButtonImage = null;
                _saveButtonRect = null;
                _cancelButtonRect = null;
                _snapLineV = null;
                _snapLineH = null;
                _statusText = null;
            }

            ReleaseSprites();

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
                AttachComboEditBox();
                AttachJudgeEditBox();
                AttachPbarEditBox();
            }
        }

        public void AttachPbarEditBox()
        {
            if (_pbarView == null || _pbarSettings == null || !_pbarSettings.Enabled || _pbarSettings.FullWidth ||
                _pbarView.RootRect == null || _pbarView.EditBox != null)
            {
                return;
            }

            EnsureSprites();

            bool isBottom = _pbarSettings.Position == ProgressBarPosition.Bottom;
            Image boxImg = CreatePanel(_pbarView.RootRect, "EditBox", BoxNormalColor, sprite: _roundedFrameSprite);
            boxImg.transform.SetAsFirstSibling();

            RectTransform boxRect = boxImg.rectTransform;
            Vector2 anchor = new Vector2(0.5f, isBottom ? 0f : 1f);
            boxRect.anchorMin = anchor;
            boxRect.anchorMax = anchor;
            boxRect.pivot = anchor;
            boxRect.anchoredPosition = new Vector2(0f, isBottom ? -8f : 8f);
            boxRect.sizeDelta = _pbarView.GetEditHitSize();

            Image handleImg = CreatePanel(boxRect, "ResizeHandle", HandleNormalColor, sprite: _roundedFillSprite);
            RectTransform handleRect = handleImg.rectTransform;
            handleRect.anchorMin = new Vector2(1f, 0f);
            handleRect.anchorMax = new Vector2(1f, 0f);
            handleRect.pivot = new Vector2(1f, 0f);
            handleRect.anchoredPosition = new Vector2(-2f, 2f);
            handleRect.sizeDelta = new Vector2(16f, 16f);

            _pbarView.EditBox = boxImg;
            _pbarView.ResizeHandle = handleImg;
        }

        public void AttachJudgeEditBox()
        {
            if (_judgeView == null || _judgeSettings == null || !_judgeSettings.Enabled ||
                _judgeView.RootRect == null || _judgeView.EditBox != null)
            {
                return;
            }

            EnsureSprites();

            Image boxImg = CreatePanel(_judgeView.RootRect, "EditBox", BoxNormalColor, sprite: _roundedFrameSprite);
            boxImg.transform.SetAsFirstSibling();

            RectTransform boxRect = boxImg.rectTransform;
            Vector2 anchor = new Vector2(0.5f, 0f);
            boxRect.anchorMin = anchor;
            boxRect.anchorMax = anchor;
            boxRect.pivot = anchor;
            boxRect.anchoredPosition = Vector2.zero;
            boxRect.sizeDelta = _judgeView.GetEditHitSize();

            Image handleImg = CreatePanel(boxRect, "ResizeHandle", HandleNormalColor, sprite: _roundedFillSprite);
            RectTransform handleRect = handleImg.rectTransform;
            handleRect.anchorMin = new Vector2(1f, 0f);
            handleRect.anchorMax = new Vector2(1f, 0f);
            handleRect.pivot = new Vector2(1f, 0f);
            handleRect.anchoredPosition = new Vector2(-2f, 2f);
            handleRect.sizeDelta = new Vector2(16f, 16f);

            _judgeView.EditBox = boxImg;
            _judgeView.ResizeHandle = handleImg;
        }

        public void AttachComboEditBox()
        {
            if (_comboView == null || _comboSettings == null || !_comboSettings.Enabled ||
                _comboView.RootRect == null || _comboView.EditBox != null)
            {
                return;
            }

            EnsureSprites();

            Image boxImg = CreatePanel(_comboView.RootRect, "EditBox", BoxNormalColor, sprite: _roundedFrameSprite);
            boxImg.transform.SetAsFirstSibling();

            RectTransform boxRect = boxImg.rectTransform;
            Vector2 anchor = new Vector2(0.5f, 1f);
            boxRect.anchorMin = anchor;
            boxRect.anchorMax = anchor;
            boxRect.pivot = anchor;
            boxRect.anchoredPosition = Vector2.zero;
            boxRect.sizeDelta = _comboView.GetEditHitSize();

            Image handleImg = CreatePanel(boxRect, "ResizeHandle", HandleNormalColor, sprite: _roundedFillSprite);
            RectTransform handleRect = handleImg.rectTransform;
            handleRect.anchorMin = new Vector2(1f, 0f);
            handleRect.anchorMax = new Vector2(1f, 0f);
            handleRect.pivot = new Vector2(1f, 0f);
            handleRect.anchoredPosition = new Vector2(-2f, 2f);
            handleRect.sizeDelta = new Vector2(16f, 16f);

            _comboView.EditBox = boxImg;
            _comboView.ResizeHandle = handleImg;
        }

        public void AttachEditBox(DisplayView view)
        {
            if (view.EditBox != null)
            {
                return;
            }

            EnsureSprites();

            Image boxImg = CreatePanel(view.Rect, "EditBox", BoxNormalColor, sprite: _roundedFrameSprite);
            boxImg.transform.SetAsFirstSibling();

            RectTransform boxRect = boxImg.rectTransform;
            Vector2 anchor = DisplayModule.GetAnchorVector(view.Item.Anchor);
            boxRect.anchorMin = anchor;
            boxRect.anchorMax = anchor;
            boxRect.pivot = anchor;
            boxRect.anchoredPosition = Vector2.zero;
            boxRect.sizeDelta = GetViewHitSize(view);

            Image handleImg = CreatePanel(boxRect, "ResizeHandle", HandleNormalColor, sprite: _roundedFillSprite);
            RectTransform handleRect = handleImg.rectTransform;
            handleRect.anchorMin = new Vector2(1f, 0f);
            handleRect.anchorMax = new Vector2(1f, 0f);
            handleRect.pivot = new Vector2(1f, 0f);
            handleRect.anchoredPosition = new Vector2(-2f, 2f);
            handleRect.sizeDelta = new Vector2(16f, 16f);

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

            // 편집 중 UMM 창을 다시 연 경우 뒤쪽 오버레이가 클릭·휠을 가로채지 않게 일시 정지합니다.
            if (UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened)
            {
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

            if (IsComboEditable())
            {
                _comboView.EditBox.rectTransform.sizeDelta = _comboView.GetEditHitSize();
            }

            if (IsJudgeEditable())
            {
                _judgeView.EditBox.rectTransform.sizeDelta = _judgeView.GetEditHitSize();
            }

            if (IsPbarEditable())
            {
                _pbarView.EditBox.rectTransform.sizeDelta = _pbarView.GetEditHitSize();
            }

            Vector2 screenPos = Input.mousePosition;

            UpdateToolbarHover(screenPos);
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

            if (HasActiveDrag() && Input.GetMouseButton(0))
            {
                ContinueDrag(overlayRoot, views, screenPos);
            }

            if (HasActiveDrag() && Input.GetMouseButtonUp(0))
            {
                EndDrag();
            }
        }

        private bool HasActiveDrag()
        {
            return _draggingView != null || _draggingCombo || _draggingJudge || _draggingPbar;
        }

        private bool IsComboEditable()
        {
            return _comboSettings != null && _comboSettings.Enabled &&
                   _comboView != null && _comboView.RootObject != null &&
                   _comboView.RootObject.activeSelf && _comboView.EditBox != null;
        }

        private bool IsJudgeEditable()
        {
            return _judgeSettings != null && _judgeSettings.Enabled &&
                   _judgeView != null && _judgeView.RootObject != null &&
                   _judgeView.RootObject.activeSelf && _judgeView.EditBox != null;
        }

        private bool IsPbarEditable()
        {
            return _pbarSettings != null && _pbarSettings.Enabled && !_pbarSettings.FullWidth &&
                   _pbarView != null && _pbarView.RootObject != null &&
                   _pbarView.RootObject.activeSelf && _pbarView.EditBox != null;
        }

        private void HandleScrollResize(List<DisplayView> views, Vector2 screenPos)
        {
            float scrollY = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scrollY) <= 0.01f || HasActiveDrag())
            {
                return;
            }

            if (IsComboEditable() &&
                RectTransformUtility.RectangleContainsScreenPoint(_comboView.EditBox.rectTransform, screenPos, null))
            {
                _comboView.ApplyLiveFontSize(_comboSettings, _comboSettings.FontSize + (scrollY > 0f ? 2 : -2));
                _comboView.EditBox.rectTransform.sizeDelta = _comboView.GetEditHitSize();
                SetStatus(Loc.F("display.edit_resizing", Loc.T("display.subtab.combo"), _comboSettings.FontSize));
                return;
            }

            if (IsJudgeEditable() &&
                RectTransformUtility.RectangleContainsScreenPoint(_judgeView.EditBox.rectTransform, screenPos, null))
            {
                _judgeView.ApplyLiveFontSize(_judgeSettings, _judgeSettings.FontSize + (scrollY > 0f ? 2 : -2));
                _judgeView.EditBox.rectTransform.sizeDelta = _judgeView.GetEditHitSize();
                SetStatus(Loc.F("display.edit_resizing", Loc.T("display.subtab.judgement"), _judgeSettings.FontSize));
                return;
            }

            if (IsPbarEditable() &&
                RectTransformUtility.RectangleContainsScreenPoint(_pbarView.EditBox.rectTransform, screenPos, null))
            {
                _pbarView.ApplyLiveSize(_pbarSettings, _pbarSettings.Width, _pbarSettings.Height + (scrollY > 0f ? 1f : -1f));
                _pbarView.EditBox.rectTransform.sizeDelta = _pbarView.GetEditHitSize();
                SetStatus(Loc.F("display.edit_resizing", Loc.T("display.subtab.progress_bar"), Mathf.RoundToInt(_pbarSettings.Height)));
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
            if (IsComboEditable())
            {
                if (_comboView.ResizeHandle != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(_comboView.ResizeHandle.rectTransform, screenPos, null))
                {
                    _draggingCombo = true;
                    _isResizing = true;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartFontSize = _comboSettings.FontSize;
                    _comboView.ResizeHandle.color = HandleActiveColor;
                    _comboView.EditBox.color = BoxResizeColor;
                    return;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(_comboView.EditBox.rectTransform, screenPos, null))
                {
                    _draggingCombo = true;
                    _isResizing = false;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartOffset = new Vector2(_comboSettings.OffsetX, _comboSettings.OffsetY);
                    _comboView.EditBox.color = BoxDragColor;
                    return;
                }
            }

            if (IsJudgeEditable())
            {
                if (_judgeView.ResizeHandle != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(_judgeView.ResizeHandle.rectTransform, screenPos, null))
                {
                    _draggingJudge = true;
                    _isResizing = true;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartFontSize = _judgeSettings.FontSize;
                    _judgeView.ResizeHandle.color = HandleActiveColor;
                    _judgeView.EditBox.color = BoxResizeColor;
                    return;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(_judgeView.EditBox.rectTransform, screenPos, null))
                {
                    _draggingJudge = true;
                    _isResizing = false;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartOffset = new Vector2(_judgeSettings.OffsetX, _judgeSettings.OffsetY);
                    _judgeView.EditBox.color = BoxDragColor;
                    return;
                }
            }

            if (IsPbarEditable())
            {
                if (_pbarView.ResizeHandle != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(_pbarView.ResizeHandle.rectTransform, screenPos, null))
                {
                    _draggingPbar = true;
                    _isResizing = true;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartPbarWidth = _pbarSettings.Width;
                    _dragStartPbarHeight = _pbarSettings.Height;
                    _pbarView.ResizeHandle.color = HandleActiveColor;
                    _pbarView.EditBox.color = BoxResizeColor;
                    return;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(_pbarView.EditBox.rectTransform, screenPos, null))
                {
                    _draggingPbar = true;
                    _isResizing = false;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRoot, screenPos, null, out _dragStartLocalMouse);
                    _dragStartOffset = new Vector2(_pbarSettings.OffsetX, _pbarSettings.OffsetY);
                    _pbarView.EditBox.color = BoxDragColor;
                    return;
                }
            }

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

            if (_draggingCombo && _comboSettings != null && _comboView != null)
            {
                if (_isResizing)
                {
                    int nextSize = _dragStartFontSize + Mathf.RoundToInt((delta.x - delta.y) * 0.25f);
                    _comboView.ApplyLiveFontSize(_comboSettings, nextSize);
                    if (_comboView.EditBox != null)
                    {
                        _comboView.EditBox.rectTransform.sizeDelta = _comboView.GetEditHitSize();
                    }
                    SetStatus(Loc.F("display.edit_resizing", Loc.T("display.subtab.combo"), _comboSettings.FontSize));
                    return;
                }

                Vector2 comboOffset = _dragStartOffset + delta;
                bool noSnap = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if (!noSnap)
                {
                    comboOffset = ApplyAlignmentSnapForBounds(
                        overlayRoot,
                        views,
                        movingView: null,
                        movingCombo: true,
                        movingJudge: false,
                        movingPbar: false,
                        candidateOffset: comboOffset,
                        anchor: new Vector2(0.5f, 1f),
                        size: _comboView.GetEditHitSize(),
                        out float? sx,
                        out float? sy);
                    UpdateSnapGuideLines(sx, sy);
                }
                else
                {
                    UpdateSnapGuideLines(null, null);
                }

                _comboSettings.OffsetX = Mathf.Round(comboOffset.x);
                _comboSettings.OffsetY = Mathf.Round(comboOffset.y);
                _comboView.RootRect.anchoredPosition = new Vector2(_comboSettings.OffsetX, _comboSettings.OffsetY);
                SetStatus(Loc.F("display.edit_moving", Loc.T("display.subtab.combo"), _comboSettings.OffsetX, _comboSettings.OffsetY));
                return;
            }

            if (_draggingJudge && _judgeSettings != null && _judgeView != null)
            {
                if (_isResizing)
                {
                    int nextSize = _dragStartFontSize + Mathf.RoundToInt((delta.x - delta.y) * 0.25f);
                    _judgeView.ApplyLiveFontSize(_judgeSettings, nextSize);
                    if (_judgeView.EditBox != null)
                    {
                        _judgeView.EditBox.rectTransform.sizeDelta = _judgeView.GetEditHitSize();
                    }
                    SetStatus(Loc.F("display.edit_resizing", Loc.T("display.subtab.judgement"), _judgeSettings.FontSize));
                    return;
                }

                Vector2 judgeOffset = _dragStartOffset + delta;
                bool noSnap = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if (!noSnap)
                {
                    judgeOffset = ApplyAlignmentSnapForBounds(
                        overlayRoot,
                        views,
                        movingView: null,
                        movingCombo: false,
                        movingJudge: true,
                        movingPbar: false,
                        candidateOffset: judgeOffset,
                        anchor: new Vector2(0.5f, 0f),
                        size: _judgeView.GetEditHitSize(),
                        out float? sx,
                        out float? sy);
                    UpdateSnapGuideLines(sx, sy);
                }
                else
                {
                    UpdateSnapGuideLines(null, null);
                }

                _judgeSettings.OffsetX = Mathf.Round(judgeOffset.x);
                _judgeSettings.OffsetY = Mathf.Round(judgeOffset.y);
                _judgeView.RootRect.anchoredPosition = new Vector2(_judgeSettings.OffsetX, _judgeSettings.OffsetY);
                SetStatus(Loc.F("display.edit_moving", Loc.T("display.subtab.judgement"), _judgeSettings.OffsetX, _judgeSettings.OffsetY));
                return;
            }

            if (_draggingPbar && _pbarSettings != null && _pbarView != null)
            {
                if (_isResizing)
                {
                    float nextW = _dragStartPbarWidth + delta.x * 2f;
                    float nextH = _dragStartPbarHeight - delta.y * 0.25f;
                    _pbarView.ApplyLiveSize(_pbarSettings, nextW, nextH);
                    if (_pbarView.EditBox != null)
                    {
                        _pbarView.EditBox.rectTransform.sizeDelta = _pbarView.GetEditHitSize();
                    }
                    SetStatus(Loc.F("display.edit_resizing", Loc.T("display.subtab.progress_bar"), Mathf.RoundToInt(_pbarSettings.Width)));
                    return;
                }

                bool isBottom = _pbarSettings.Position == ProgressBarPosition.Bottom;
                Vector2 pbarAnchor = new Vector2(0.5f, isBottom ? 0f : 1f);
                Vector2 pbarOffset = _dragStartOffset + delta;
                bool noSnap = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if (!noSnap)
                {
                    pbarOffset = ApplyAlignmentSnapForBounds(
                        overlayRoot,
                        views,
                        movingView: null,
                        movingCombo: false,
                        movingJudge: false,
                        movingPbar: true,
                        candidateOffset: pbarOffset,
                        anchor: pbarAnchor,
                        size: _pbarView.GetEditHitSize(),
                        out float? sx,
                        out float? sy);
                    UpdateSnapGuideLines(sx, sy);
                }
                else
                {
                    UpdateSnapGuideLines(null, null);
                }

                _pbarSettings.OffsetX = Mathf.Round(pbarOffset.x);
                _pbarSettings.OffsetY = isBottom
                    ? Mathf.Max(0f, Mathf.Round(pbarOffset.y))
                    : Mathf.Min(0f, Mathf.Round(pbarOffset.y));
                _pbarView.RootRect.anchoredPosition = new Vector2(_pbarSettings.OffsetX, _pbarSettings.OffsetY);
                SetStatus(Loc.F("display.edit_moving", Loc.T("display.subtab.progress_bar"), _pbarSettings.OffsetX, _pbarSettings.OffsetY));
                return;
            }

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
                newOffset = ApplyAlignmentSnapForBounds(
                    overlayRoot,
                    views,
                    movingView: _draggingView,
                    movingCombo: false,
                    movingJudge: false,
                    movingPbar: false,
                    candidateOffset: newOffset,
                    anchor: DisplayModule.GetAnchorVector(_draggingView.Item.Anchor),
                    size: GetViewHitSize(_draggingView),
                    out float? snappedX,
                    out float? snappedY);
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
            if (_draggingView != null)
            {
                if (_draggingView.EditBox != null) _draggingView.EditBox.color = BoxNormalColor;
                if (_draggingView.ResizeHandle != null) _draggingView.ResizeHandle.color = HandleNormalColor;
            }

            if (_draggingCombo && _comboView != null)
            {
                if (_comboView.EditBox != null) _comboView.EditBox.color = BoxNormalColor;
                if (_comboView.ResizeHandle != null) _comboView.ResizeHandle.color = HandleNormalColor;
            }

            if (_draggingJudge && _judgeView != null)
            {
                if (_judgeView.EditBox != null) _judgeView.EditBox.color = BoxNormalColor;
                if (_judgeView.ResizeHandle != null) _judgeView.ResizeHandle.color = HandleNormalColor;
            }

            if (_draggingPbar && _pbarView != null)
            {
                if (_pbarView.EditBox != null) _pbarView.EditBox.color = BoxNormalColor;
                if (_pbarView.ResizeHandle != null) _pbarView.ResizeHandle.color = HandleNormalColor;
            }

            UpdateSnapGuideLines(null, null);
            _draggingView = null;
            _draggingCombo = false;
            _draggingJudge = false;
            _draggingPbar = false;
            _isResizing = false;
            SetStatus(Loc.T("display.edit_hint"));
        }

        private void CreateOverlayUI(RectTransform overlayRoot, TMP_FontAsset uiFont)
        {
            if (_overlayObject != null)
            {
                UnityEngine.Object.Destroy(_overlayObject);
            }

            EnsureSprites();

            // 전체 화면 레이캐스트를 가로채 아래 게임 UI(버튼·메뉴)가 눌리지 않게 차단합니다.
            Image bgImage = CreatePanel(overlayRoot, "Display_PositionEditOverlay", ScrimColor, raycast: true);
            _overlayObject = bgImage.gameObject;
            _overlayObject.transform.SetAsFirstSibling();
            StretchFull(bgImage.rectTransform);

            Image barImage = CreatePanel(_overlayObject.transform, "Toolbar", ToolbarColor, raycast: true, sprite: _roundedFillSprite);
            RectTransform barRect = barImage.rectTransform;
            barRect.anchorMin = new Vector2(0.5f, 1f);
            barRect.anchorMax = new Vector2(0.5f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = new Vector2(0f, -20f);
            barRect.sizeDelta = new Vector2(960f, 56f);

            var labelObj = new GameObject("StatusLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObj.transform.SetParent(barRect, false);
            var labelRect = labelObj.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(20f, 0f);
            labelRect.offsetMax = new Vector2(-260f, 0f);

            _statusText = labelObj.GetComponent<TextMeshProUGUI>();
            _statusText.font = uiFont;
            _statusText.fontSize = 17;
            _statusText.alignment = TextAlignmentOptions.MidlineLeft;
            _statusText.textWrappingMode = TextWrappingModes.NoWrap;
            _statusText.color = new Color(0.93f, 0.94f, 0.96f, 1f);
            _statusText.raycastTarget = false;
            _statusText.text = Loc.T("display.edit_hint");

            _saveButtonImage = CreateToolbarButton(barRect, Loc.T("display.edit_save"), new Vector2(-116f, 0f), 132f, SaveNormalColor, uiFont, _roundedFillSprite);
            _saveButtonRect = _saveButtonImage.rectTransform;
            _cancelButtonImage = CreateToolbarButton(barRect, Loc.T("display.edit_cancel"), new Vector2(-16f, 0f), 92f, CancelNormalColor, uiFont, _roundedFillSprite);
            _cancelButtonRect = _cancelButtonImage.rectTransform;

            _snapLineV = CreateSnapGuideLine(_overlayObject.transform, "SnapLineV", true);
            _snapLineH = CreateSnapGuideLine(_overlayObject.transform, "SnapLineH", false);
        }

        private void UpdateToolbarHover(Vector2 screenPos)
        {
            bool dragging = HasActiveDrag();
            if (_saveButtonImage != null && _saveButtonRect != null)
            {
                bool hovered = !dragging && RectTransformUtility.RectangleContainsScreenPoint(_saveButtonRect, screenPos, null);
                _saveButtonImage.color = hovered ? SaveHoverColor : SaveNormalColor;
            }

            if (_cancelButtonImage != null && _cancelButtonRect != null)
            {
                bool hovered = !dragging && RectTransformUtility.RectangleContainsScreenPoint(_cancelButtonRect, screenPos, null);
                _cancelButtonImage.color = hovered ? CancelHoverColor : CancelNormalColor;
            }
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

        private static Image CreateToolbarButton(Transform parent, string label, Vector2 anchoredPos, float width, Color bgColor, TMP_FontAsset font, Sprite sprite)
        {
            Image img = CreatePanel(parent, $"Btn_{label}", bgColor, sprite: sprite);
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
            txt.fontSize = 15;
            txt.alignment = TextAlignmentOptions.Center;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            txt.color = Color.white;
            txt.raycastTarget = false;
            txt.text = label;

            return img;
        }

        private Vector2 ApplyAlignmentSnapForBounds(
            RectTransform overlayRoot,
            List<DisplayView> views,
            DisplayView movingView,
            bool movingCombo,
            bool movingJudge,
            bool movingPbar,
            Vector2 candidateOffset,
            Vector2 anchor,
            Vector2 size,
            out float? snappedX,
            out float? snappedY)
        {
            const float snapThreshold = 10f;
            snappedX = null;
            snappedY = null;

            Rect movingRect = ComputeLocalBounds(overlayRoot, anchor, size, candidateOffset);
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
                if (other == movingView || !other.GameObject.activeSelf)
                {
                    continue;
                }

                Rect otherRect = ComputeLocalBounds(
                    overlayRoot,
                    DisplayModule.GetAnchorVector(other.Item.Anchor),
                    GetViewHitSize(other),
                    new Vector2(other.Item.OffsetX, other.Item.OffsetY));
                CheckSnapRect(movingXs, movingYs, otherRect, ref bestDx, ref bestDy, ref snappedX, ref snappedY);
            }

            if (!movingCombo && IsComboEditable())
            {
                Rect comboRect = ComputeLocalBounds(
                    overlayRoot,
                    new Vector2(0.5f, 1f),
                    _comboView.GetEditHitSize(),
                    new Vector2(_comboSettings.OffsetX, _comboSettings.OffsetY));
                CheckSnapRect(movingXs, movingYs, comboRect, ref bestDx, ref bestDy, ref snappedX, ref snappedY);
            }

            if (!movingJudge && IsJudgeEditable())
            {
                Rect judgeRect = ComputeLocalBounds(
                    overlayRoot,
                    new Vector2(0.5f, 0f),
                    _judgeView.GetEditHitSize(),
                    new Vector2(_judgeSettings.OffsetX, _judgeSettings.OffsetY));
                CheckSnapRect(movingXs, movingYs, judgeRect, ref bestDx, ref bestDy, ref snappedX, ref snappedY);
            }

            if (!movingPbar && IsPbarEditable())
            {
                Vector2 pbarAnchor = new Vector2(0.5f, _pbarSettings.Position == ProgressBarPosition.Bottom ? 0f : 1f);
                Rect pbarRect = ComputeLocalBounds(
                    overlayRoot,
                    pbarAnchor,
                    _pbarView.GetEditHitSize(),
                    new Vector2(_pbarSettings.OffsetX, _pbarSettings.OffsetY));
                CheckSnapRect(movingXs, movingYs, pbarRect, ref bestDx, ref bestDy, ref snappedX, ref snappedY);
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

        private static void CheckSnapRect(
            float[] movingXs,
            float[] movingYs,
            Rect otherRect,
            ref float bestDx,
            ref float bestDy,
            ref float? snappedX,
            ref float? snappedY)
        {
            CheckSnapAxis(movingXs, otherRect.xMin, ref bestDx, ref snappedX);
            CheckSnapAxis(movingXs, otherRect.center.x, ref bestDx, ref snappedX);
            CheckSnapAxis(movingXs, otherRect.xMax, ref bestDx, ref snappedX);

            CheckSnapAxis(movingYs, otherRect.yMin, ref bestDy, ref snappedY);
            CheckSnapAxis(movingYs, otherRect.center.y, ref bestDy, ref snappedY);
            CheckSnapAxis(movingYs, otherRect.yMax, ref bestDy, ref snappedY);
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

        private static Rect ComputeLocalBounds(RectTransform overlayRoot, Vector2 anchor, Vector2 size, Vector2 offset)
        {
            Rect canvasRect = overlayRoot.rect;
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

        private static Image CreatePanel(Transform parent, string name, Color color, bool raycast = false, Sprite sprite = null)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            var img = obj.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = Image.Type.Sliced;
            }
            return img;
        }

        private void EnsureSprites()
        {
            if (_roundedFillSprite == null)
            {
                _roundedFillTex = SettingsTheme.CreateRoundedTexture(Color.white, 6);
                _roundedFillSprite = CreateSlicedSprite(_roundedFillTex, 6);
            }

            if (_roundedFrameSprite == null)
            {
                _roundedFrameTex = SettingsTheme.CreateRoundedTexture(
                    new Color(1f, 1f, 1f, 0.14f),
                    6,
                    new Color(1f, 1f, 1f, 0.92f),
                    1.6f);
                _roundedFrameSprite = CreateSlicedSprite(_roundedFrameTex, 8);
            }
        }

        private void ReleaseSprites()
        {
            if (_roundedFillSprite != null) UnityEngine.Object.Destroy(_roundedFillSprite);
            if (_roundedFrameSprite != null) UnityEngine.Object.Destroy(_roundedFrameSprite);
            if (_roundedFillTex != null) UnityEngine.Object.Destroy(_roundedFillTex);
            if (_roundedFrameTex != null) UnityEngine.Object.Destroy(_roundedFrameTex);
            _roundedFillSprite = null;
            _roundedFrameSprite = null;
            _roundedFillTex = null;
            _roundedFrameTex = null;
        }

        private static Sprite CreateSlicedSprite(Texture2D tex, int slice)
        {
            var sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(slice, slice, slice, slice));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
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
