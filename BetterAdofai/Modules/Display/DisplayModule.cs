using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Display
{
    public sealed class DisplayModule : ModModule<DisplaySettings>
    {
        public override string DisplayName => "Display";
        public override string Description => Loc.T("display.desc");
        public override ModuleCategory Category => ModuleCategory.Visual;

        private static readonly TextAnchor[] AnchorChoices =
        {
            TextAnchor.UpperLeft,
            TextAnchor.UpperCenter,
            TextAnchor.UpperRight,
            TextAnchor.MiddleLeft,
            TextAnchor.MiddleCenter,
            TextAnchor.MiddleRight,
            TextAnchor.LowerLeft,
            TextAnchor.LowerCenter,
            TextAnchor.LowerRight
        };

        private sealed class DisplayView
        {
            public DisplayItem Item;
            public GameObject GameObject;
            public RectTransform Rect;
            public TextMeshProUGUI Text;
            public Material CustomMaterial;
            public Image EditBox;
            public Image ResizeHandle;
            public string LastText;
        }

        private struct EditSnapshot
        {
            public Vector2 Offset;
            public int FontSize;
        }

        private readonly DisplayDataProvider _data = new DisplayDataProvider();
        private readonly List<DisplayView> _views = new List<DisplayView>();
        private readonly HashSet<int> _expandedIndices = new HashSet<int>();
        private readonly Dictionary<DisplayItem, EditSnapshot> _editBackupStates = new Dictionary<DisplayItem, EditSnapshot>();

        private bool _viewsDirty = true;
        private bool _showPlaceholders;
        private bool _showFontSettings;
        private bool _isEditingPositions;
        private int _fontPickerIndex = -1;
        private string _fontSearch = string.Empty;
        private Vector2 _fontScrollPos;

        private GameObject _editOverlayObject;
        private RectTransform _editSaveButtonRect;
        private RectTransform _editCancelButtonRect;
        private TextMeshProUGUI _editStatusText;
        private DisplayView _draggingView;
        private bool _isResizing;
        private Vector2 _dragStartLocalMouse;
        private Vector2 _dragStartOffset;
        private int _dragStartFontSize;

        public override void OnOverlayInit(RectTransform root)
        {
            Settings.EnsureDefaultPresets();
            _viewsDirty = true;
            RebuildViews();
        }

        public override void OnOverlayDestroy()
        {
            ExitPositionEditMode(false);
            ClearViews();
        }

        public override void OnUpdate(float deltaTime)
        {
            if (OverlayRoot == null)
            {
                return;
            }

            if (_viewsDirty)
            {
                RebuildViews();
            }

            _data.Update(deltaTime);

            bool shouldShowOverlay = _isEditingPositions || !Settings.OnlyInGame || _data.IsInGame;
            if (OverlayRoot.gameObject.activeSelf != shouldShowOverlay)
            {
                OverlayRoot.gameObject.SetActive(shouldShowOverlay);
            }

            if (!shouldShowOverlay)
            {
                return;
            }

            for (int i = 0; i < _views.Count; i++)
            {
                var view = _views[i];
                bool itemActive = view.Item.Enabled;
                if (view.GameObject.activeSelf != itemActive)
                {
                    view.GameObject.SetActive(itemActive);
                }

                if (!itemActive)
                {
                    continue;
                }

                string rendered = _data.Format(view.Item.Template);
                if (view.LastText != rendered)
                {
                    view.LastText = rendered;
                    view.Text.text = rendered;
                }
            }

            if (_isEditingPositions)
            {
                UpdatePositionEditMode();
            }
        }

        public override void OnSettingsGUI()
        {
            Settings.EnsureDefaultPresets();

            bool onlyInGame = GUILayout.Toggle(Settings.OnlyInGame, Loc.T("display.only_in_game"));
            if (onlyInGame != Settings.OnlyInGame)
            {
                Settings.OnlyInGame = onlyInGame;
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("프리셋 추가:", GUILayout.Width(80f));
            if (GUILayout.Button("곡 시간", GUILayout.ExpandWidth(false))) AddItem(DisplaySettings.CreateTimePreset());
            if (GUILayout.Button("타일", GUILayout.ExpandWidth(false))) AddItem(DisplaySettings.CreateTilePreset());
            if (GUILayout.Button("BPM", GUILayout.ExpandWidth(false))) AddItem(DisplaySettings.CreateBpmPreset());
            if (GUILayout.Button("FPS", GUILayout.ExpandWidth(false))) AddItem(DisplaySettings.CreateFpsPreset());
            if (GUILayout.Button("정확도", GUILayout.ExpandWidth(false))) AddItem(DisplaySettings.CreateAccuracyPreset());
            if (GUILayout.Button("커스텀", GUILayout.ExpandWidth(false))) AddItem(DisplaySettings.CreateCustomPreset());
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_isEditingPositions ? Loc.T("display.edit_pos_close") : Loc.T("display.edit_pos_open"), GUILayout.ExpandWidth(false)))
            {
                if (_isEditingPositions)
                {
                    ExitPositionEditMode(true);
                }
                else
                {
                    EnterPositionEditMode();
                }
            }
            if (GUILayout.Button(_showFontSettings ? Loc.T("display.font_window_close") : Loc.T("display.font_window_open"), GUILayout.ExpandWidth(false)))
            {
                _showFontSettings = !_showFontSettings;
                _fontPickerIndex = -1;
                if (_showFontSettings)
                {
                    FontManager.RefreshInstalledFonts();
                }
            }
            if (GUILayout.Button(_showPlaceholders ? Loc.T("display.placeholders_hide") : Loc.T("display.placeholders_show"), GUILayout.ExpandWidth(false)))
            {
                _showPlaceholders = !_showPlaceholders;
            }
            if (GUILayout.Button(Loc.T("display.reset_presets"), GUILayout.ExpandWidth(false)))
            {
                Settings.ResetToDefaultPresets();
                _expandedIndices.Clear();
                _fontPickerIndex = -1;
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();

            if (_showFontSettings)
            {
                DrawFontSettingsWindow();
            }

            if (_showPlaceholders)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("시간: {time} (00:00), {time_ms} (00:00.00), {length}, {remain_time}");
                GUILayout.Label("타일: {tile}, {tiles}, {remain} ({remain_tiles}), {progress}");
                GUILayout.Label("속도/BPM: {bpm}, {tilebpm} ({tile_bpm}), {speed}");
                GUILayout.Label("기타: {fps}, {acc}, {xacc}");
                GUILayout.EndVertical();
            }

            GUILayout.Space(6f);

            int removeIndex = -1;
            int moveFrom = -1;
            int moveTo = -1;

            for (int i = 0; i < Settings.Items.Count; i++)
            {
                var item = Settings.Items[i];
                bool expanded = _expandedIndices.Contains(i);

                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.BeginHorizontal();

                bool enabled = GUILayout.Toggle(item.Enabled, string.Empty, GUILayout.Width(20f));
                if (enabled != item.Enabled)
                {
                    item.Enabled = enabled;
                }

                string arrow = expanded ? "▼" : "▶";
                if (GUILayout.Button($"{arrow} {item.Name}", GUI.skin.label, GUILayout.ExpandWidth(true)))
                {
                    if (expanded) _expandedIndices.Remove(i);
                    else _expandedIndices.Add(i);
                }

                GUI.enabled = i > 0;
                if (GUILayout.Button("↑", GUILayout.Width(26f)))
                {
                    moveFrom = i;
                    moveTo = i - 1;
                }
                GUI.enabled = i < Settings.Items.Count - 1;
                if (GUILayout.Button("↓", GUILayout.Width(26f)))
                {
                    moveFrom = i;
                    moveTo = i + 1;
                }
                GUI.enabled = true;

                if (GUILayout.Button("삭제", GUILayout.Width(48f)))
                {
                    removeIndex = i;
                }

                GUILayout.EndHorizontal();

                if (expanded)
                {
                    DrawItemEditor(i, item);
                }

                GUILayout.EndVertical();
            }

            if (removeIndex >= 0)
            {
                Settings.Items.RemoveAt(removeIndex);
                _expandedIndices.Clear();
                _fontPickerIndex = -1;
                _viewsDirty = true;
            }
            else if (moveFrom >= 0 && moveTo >= 0)
            {
                var moved = Settings.Items[moveFrom];
                Settings.Items[moveFrom] = Settings.Items[moveTo];
                Settings.Items[moveTo] = moved;
                _expandedIndices.Clear();
                _fontPickerIndex = -1;
                _viewsDirty = true;
            }
        }

        private void DrawItemEditor(int index, DisplayItem item)
        {
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            GUILayout.Label("이름", GUILayout.Width(70f));
            string name = GUILayout.TextField(item.Name ?? string.Empty);
            if (name != item.Name)
            {
                item.Name = name;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("텍스트", GUILayout.Width(70f));
            string template = GUILayout.TextField(item.Template ?? string.Empty);
            if (template != item.Template)
            {
                item.Template = template;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("기준 위치", GUILayout.Width(70f));
            if (GUILayout.Button(GetAnchorLabel(item.Anchor), GUILayout.Width(120f)))
            {
                int idx = Array.IndexOf(AnchorChoices, item.Anchor);
                item.Anchor = AnchorChoices[(idx + 1) % AnchorChoices.Length];
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();

            float offsetX = DrawFloatField("X 위치", item.OffsetX, -960f, 960f);
            if (!Mathf.Approximately(offsetX, item.OffsetX))
            {
                item.OffsetX = offsetX;
                _viewsDirty = true;
            }

            float offsetY = DrawFloatField("Y 위치", item.OffsetY, -540f, 540f);
            if (!Mathf.Approximately(offsetY, item.OffsetY))
            {
                item.OffsetY = offsetY;
                _viewsDirty = true;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("폰트", GUILayout.Width(70f));
            string currentFont = string.IsNullOrEmpty(item.FontName) ? Settings.DefaultFontName : item.FontName;
            string editedFont = GUILayout.TextField(currentFont, GUILayout.Width(160f));
            if (editedFont != currentFont)
            {
                item.FontName = editedFont;
                _viewsDirty = true;
            }
            if (GUILayout.Button(_fontPickerIndex == index ? "닫기" : "선택", GUILayout.Width(48f)))
            {
                _showFontSettings = true;
                _fontPickerIndex = _fontPickerIndex == index ? -1 : index;
                FontManager.RefreshInstalledFonts();
            }
            if (GUILayout.Button("기본", GUILayout.Width(48f)))
            {
                item.FontName = Settings.DefaultFontName;
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("글자 크기", GUILayout.Width(70f));
            int newSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(item.FontSize, 10f, 96f, GUILayout.Width(180f)));
            GUILayout.Label(newSize.ToString(), GUILayout.Width(32f));
            if (newSize != item.FontSize)
            {
                item.FontSize = newSize;
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("색상 (Hex)", GUILayout.Width(70f));
            string hex = GUILayout.TextField(item.ColorHex ?? "#FFFFFF", GUILayout.Width(100f));
            if (hex != item.ColorHex)
            {
                item.ColorHex = hex;
                _viewsDirty = true;
            }

            bool outline = GUILayout.Toggle(item.Outline, " 외곽선", GUILayout.Width(70f));
            if (outline != item.Outline)
            {
                item.Outline = outline;
                _viewsDirty = true;
            }

            bool shadow = GUILayout.Toggle(item.Shadow, " 그림자", GUILayout.Width(70f));
            if (shadow != item.Shadow)
            {
                item.Shadow = shadow;
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();
        }

        private static float DrawFloatField(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(70f));
            float slider = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(180f));
            string input = GUILayout.TextField(Mathf.RoundToInt(slider).ToString(), GUILayout.Width(64f));
            GUILayout.EndHorizontal();

            if (float.TryParse(input, out float parsed))
            {
                return parsed;
            }

            return slider;
        }

        private void DrawFontSettingsWindow()
        {
            DisplayItem targetItem = _fontPickerIndex >= 0 && _fontPickerIndex < Settings.Items.Count
                ? Settings.Items[_fontPickerIndex]
                : null;

            string targetLabel = targetItem != null ? $"항목: {targetItem.Name}" : "기본 폰트 (전체)";
            string activeFont = targetItem != null
                ? (string.IsNullOrEmpty(targetItem.FontName) ? Settings.DefaultFontName : targetItem.FontName)
                : (string.IsNullOrEmpty(Settings.DefaultFontName) ? FontManager.DefaultFontId : Settings.DefaultFontName);

            GUILayout.BeginVertical(GUI.skin.window);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<b>폰트 설정창</b>  ({targetLabel})");
            if (GUILayout.Button("닫기", GUILayout.Width(52f)))
            {
                _showFontSettings = false;
                _fontPickerIndex = -1;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"현재 선택: {activeFont}");
            if (GUILayout.Button("카페24 써라운드", GUILayout.Width(120f)))
            {
                ApplyFontSelection(targetItem, FontManager.DefaultFontId);
            }
            if (targetItem == null && GUILayout.Button("모든 항목에 적용", GUILayout.Width(120f)))
            {
                ApplyFontToAll(activeFont);
            }
            if (targetItem != null && GUILayout.Button("기본 폰트 대상으로 전환", GUILayout.Width(150f)))
            {
                _fontPickerIndex = -1;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("검색", GUILayout.Width(40f));
            _fontSearch = GUILayout.TextField(_fontSearch ?? string.Empty);
            if (GUILayout.Button("새로고침", GUILayout.Width(72f)))
            {
                FontManager.RefreshInstalledFonts();
            }
            GUILayout.EndHorizontal();

            string[] fonts = FontManager.GetInstalledFontNames();
            GUILayout.Label($"설치된 폰트: {fonts.Length}개");

            _fontScrollPos = GUILayout.BeginScrollView(_fontScrollPos, GUILayout.Height(220f));
            for (int i = 0; i < fonts.Length; i++)
            {
                string fontName = fonts[i];
                if (!string.IsNullOrEmpty(_fontSearch) &&
                    fontName.IndexOf(_fontSearch, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                bool isSelected = string.Equals(fontName, activeFont, StringComparison.OrdinalIgnoreCase);
                string label = isSelected ? $"● {fontName}" : fontName;
                if (GUILayout.Button(label, GUI.skin.button, GUILayout.ExpandWidth(true)))
                {
                    ApplyFontSelection(targetItem, fontName);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.Space(6f);
        }

        private void ApplyFontSelection(DisplayItem targetItem, string fontName)
        {
            if (targetItem != null)
            {
                targetItem.FontName = fontName;
            }
            else
            {
                Settings.DefaultFontName = fontName;
                ApplyFontToAll(fontName);
            }

            _viewsDirty = true;
        }

        private void ApplyFontToAll(string fontName)
        {
            for (int i = 0; i < Settings.Items.Count; i++)
            {
                Settings.Items[i].FontName = fontName;
            }

            _viewsDirty = true;
        }

        private void AddItem(DisplayItem item)
        {
            if (string.IsNullOrEmpty(item.FontName))
            {
                item.FontName = Settings.DefaultFontName;
            }
            Settings.Items.Add(item);
            _expandedIndices.Add(Settings.Items.Count - 1);
            _viewsDirty = true;
        }

        private void RebuildViews()
        {
            ClearViews();
            _viewsDirty = false;

            if (OverlayRoot == null)
            {
                return;
            }

            for (int i = 0; i < Settings.Items.Count; i++)
            {
                var item = Settings.Items[i];
                var go = new GameObject($"DisplayItem_{i}", typeof(RectTransform), typeof(TextMeshProUGUI));
                go.transform.SetParent(OverlayRoot, false);

                var rect = go.GetComponent<RectTransform>();
                Vector2 anchor = GetAnchorVector(item.Anchor);
                rect.anchorMin = anchor;
                rect.anchorMax = anchor;
                rect.pivot = anchor;
                rect.anchoredPosition = new Vector2(item.OffsetX, item.OffsetY);
                rect.sizeDelta = new Vector2(960f, 120f);

                var text = go.GetComponent<TextMeshProUGUI>();
                text.font = FontManager.GetTmpFont(item.FontName);
                text.fontSize = Mathf.Clamp(item.FontSize, 8, 128);
                text.alignment = ToTmpAlignment(item.Anchor);
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.overflowMode = TextOverflowModes.Overflow;
                text.raycastTarget = false;
                text.color = ParseColor(item.ColorHex);

                Material customMat = ApplyTmpEffects(text, item.Outline, item.Shadow);

                string initialText = _data.Format(item.Template);
                text.text = initialText;
                go.SetActive(item.Enabled);

                var view = new DisplayView
                {
                    Item = item,
                    GameObject = go,
                    Rect = rect,
                    Text = text,
                    CustomMaterial = customMat,
                    LastText = initialText
                };

                if (_isEditingPositions)
                {
                    AttachEditBox(view);
                }

                _views.Add(view);
            }

            if (_isEditingPositions && _editOverlayObject != null)
            {
                _editOverlayObject.transform.SetAsFirstSibling();
            }
        }

        private void EnterPositionEditMode()
        {
            if (_isEditingPositions || OverlayRoot == null)
            {
                return;
            }

            _editBackupStates.Clear();
            for (int i = 0; i < Settings.Items.Count; i++)
            {
                var item = Settings.Items[i];
                _editBackupStates[item] = new EditSnapshot
                {
                    Offset = new Vector2(item.OffsetX, item.OffsetY),
                    FontSize = item.FontSize
                };
            }

            _isEditingPositions = true;
            _draggingView = null;
            _isResizing = false;
            OverlayRoot.gameObject.SetActive(true);
            CreateEditOverlayUI();

            for (int i = 0; i < _views.Count; i++)
            {
                AttachEditBox(_views[i]);
            }
        }

        private void ExitPositionEditMode(bool save)
        {
            if (!_isEditingPositions)
            {
                return;
            }

            if (!save)
            {
                foreach (var pair in _editBackupStates)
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

            _editBackupStates.Clear();
            _draggingView = null;
            _isResizing = false;
            _isEditingPositions = false;

            for (int i = 0; i < _views.Count; i++)
            {
                if (_views[i].EditBox != null)
                {
                    UnityEngine.Object.Destroy(_views[i].EditBox.gameObject);
                    _views[i].EditBox = null;
                    _views[i].ResizeHandle = null;
                }
            }

            if (_editOverlayObject != null)
            {
                UnityEngine.Object.Destroy(_editOverlayObject);
                _editOverlayObject = null;
                _editSaveButtonRect = null;
                _editCancelButtonRect = null;
                _editStatusText = null;
            }

            _viewsDirty = true;
        }

        private void CreateEditOverlayUI()
        {
            if (_editOverlayObject != null)
            {
                UnityEngine.Object.Destroy(_editOverlayObject);
            }

            TMP_FontAsset uiFont = FontManager.GetTmpFont(FontManager.DefaultFontId);

            _editOverlayObject = new GameObject("Display_PositionEditOverlay", typeof(RectTransform), typeof(Image));
            _editOverlayObject.transform.SetParent(OverlayRoot, false);
            _editOverlayObject.transform.SetAsFirstSibling();

            var bgRect = _editOverlayObject.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            var bgImage = _editOverlayObject.GetComponent<Image>();
            bgImage.color = new Color(0f, 0f, 0f, 0.35f);
            bgImage.raycastTarget = false;

            var bar = new GameObject("Toolbar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(_editOverlayObject.transform, false);
            var barRect = bar.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0.5f, 1f);
            barRect.anchorMax = new Vector2(0.5f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = new Vector2(0f, -20f);
            barRect.sizeDelta = new Vector2(880f, 56f);

            var barImage = bar.GetComponent<Image>();
            barImage.color = new Color(0.08f, 0.08f, 0.1f, 0.9f);
            barImage.raycastTarget = false;

            var labelObj = new GameObject("StatusLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObj.transform.SetParent(bar.transform, false);
            var labelRect = labelObj.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(18f, 0f);
            labelRect.offsetMax = new Vector2(-248f, 0f);

            _editStatusText = labelObj.GetComponent<TextMeshProUGUI>();
            _editStatusText.font = uiFont;
            _editStatusText.fontSize = 18;
            _editStatusText.alignment = TextAlignmentOptions.MidlineLeft;
            _editStatusText.textWrappingMode = TextWrappingModes.NoWrap;
            _editStatusText.color = Color.white;
            _editStatusText.raycastTarget = false;
            _editStatusText.text = Loc.T("display.edit_hint");

            _editSaveButtonRect = CreateToolbarButton(bar.transform, Loc.T("display.edit_save"), new Vector2(-128f, 0f),
                new Color(0.18f, 0.56f, 0.34f, 1f), uiFont);
            _editCancelButtonRect = CreateToolbarButton(bar.transform, Loc.T("display.edit_cancel"), new Vector2(-16f, 0f),
                new Color(0.58f, 0.2f, 0.2f, 1f), uiFont);
        }

        private static RectTransform CreateToolbarButton(Transform parent, string label, Vector2 anchoredPos, Color bgColor, TMP_FontAsset font)
        {
            var btnObj = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image));
            btnObj.transform.SetParent(parent, false);
            var rect = btnObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(104f, 36f);

            var img = btnObj.GetComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = false;

            var txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtObj.transform.SetParent(btnObj.transform, false);
            var txtRect = txtObj.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;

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

        private void AttachEditBox(DisplayView view)
        {
            if (view.EditBox != null)
            {
                return;
            }

            var boxObj = new GameObject("EditBox", typeof(RectTransform), typeof(Image));
            boxObj.transform.SetParent(view.Rect, false);
            boxObj.transform.SetAsFirstSibling();

            var boxRect = boxObj.GetComponent<RectTransform>();
            Vector2 anchor = GetAnchorVector(view.Item.Anchor);
            boxRect.anchorMin = anchor;
            boxRect.anchorMax = anchor;
            boxRect.pivot = anchor;
            boxRect.anchoredPosition = Vector2.zero;
            boxRect.sizeDelta = GetViewHitSize(view);

            var img = boxObj.GetComponent<Image>();
            img.color = new Color(0.25f, 0.6f, 1f, 0.25f);
            img.raycastTarget = false;

            var handleObj = new GameObject("ResizeHandle", typeof(RectTransform), typeof(Image));
            handleObj.transform.SetParent(boxObj.transform, false);
            var handleRect = handleObj.GetComponent<RectTransform>();
            handleRect.anchorMin = new Vector2(1f, 0f);
            handleRect.anchorMax = new Vector2(1f, 0f);
            handleRect.pivot = new Vector2(1f, 0f);
            handleRect.anchoredPosition = Vector2.zero;
            handleRect.sizeDelta = new Vector2(18f, 18f);

            var handleImg = handleObj.GetComponent<Image>();
            handleImg.color = new Color(0.49f, 0.55f, 1f, 0.9f);
            handleImg.raycastTarget = false;

            view.EditBox = img;
            view.ResizeHandle = handleImg;
        }

        private static Vector2 GetViewHitSize(DisplayView view)
        {
            float width = Mathf.Max(140f, view.Text.preferredWidth + 28f);
            float height = Mathf.Max(40f, view.Text.preferredHeight + 16f);
            return new Vector2(width, height);
        }

        private void UpdatePositionEditMode()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ExitPositionEditMode(true);
                return;
            }

            for (int i = 0; i < _views.Count; i++)
            {
                var view = _views[i];
                if (view.EditBox != null && view.GameObject.activeSelf)
                {
                    view.EditBox.rectTransform.sizeDelta = GetViewHitSize(view);
                }
            }

            Vector2 screenPos = Input.mousePosition;

            // 마우스 휠로 호버 중인 항목의 크기를 미세 조절
            float scrollY = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scrollY) > 0.01f && _draggingView == null)
            {
                for (int i = _views.Count - 1; i >= 0; i--)
                {
                    var view = _views[i];
                    if (!view.GameObject.activeSelf || view.EditBox == null)
                    {
                        continue;
                    }

                    if (RectTransformUtility.RectangleContainsScreenPoint(view.EditBox.rectTransform, screenPos, null))
                    {
                        int step = scrollY > 0f ? 2 : -2;
                        ApplyItemFontSize(view, view.Item.FontSize + step);
                        if (_editStatusText != null)
                        {
                            _editStatusText.text = Loc.F("display.edit_resizing", view.Item.Name, view.Item.FontSize);
                        }
                        break;
                    }
                }
            }

            if (Input.GetMouseButtonDown(0))
            {
                if (_editSaveButtonRect != null && RectTransformUtility.RectangleContainsScreenPoint(_editSaveButtonRect, screenPos, null))
                {
                    ExitPositionEditMode(true);
                    return;
                }

                if (_editCancelButtonRect != null && RectTransformUtility.RectangleContainsScreenPoint(_editCancelButtonRect, screenPos, null))
                {
                    ExitPositionEditMode(false);
                    return;
                }

                // 리사이즈 핸들을 본체 박스보다 먼저 검사해 모서리 드래그가 우선 잡히도록 함
                for (int i = _views.Count - 1; i >= 0; i--)
                {
                    var view = _views[i];
                    if (!view.GameObject.activeSelf || view.EditBox == null)
                    {
                        continue;
                    }

                    if (view.ResizeHandle != null &&
                        RectTransformUtility.RectangleContainsScreenPoint(view.ResizeHandle.rectTransform, screenPos, null))
                    {
                        _draggingView = view;
                        _isResizing = true;
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(OverlayRoot, screenPos, null, out _dragStartLocalMouse);
                        _dragStartFontSize = view.Item.FontSize;
                        view.ResizeHandle.color = new Color(0.25f, 0.9f, 0.55f, 1f);
                        view.EditBox.color = new Color(0.25f, 0.85f, 0.55f, 0.32f);
                        break;
                    }

                    if (RectTransformUtility.RectangleContainsScreenPoint(view.EditBox.rectTransform, screenPos, null))
                    {
                        _draggingView = view;
                        _isResizing = false;
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(OverlayRoot, screenPos, null, out _dragStartLocalMouse);
                        _dragStartOffset = new Vector2(view.Item.OffsetX, view.Item.OffsetY);
                        view.EditBox.color = new Color(0.25f, 0.85f, 0.55f, 0.42f);
                        break;
                    }
                }
            }

            if (_draggingView != null && Input.GetMouseButton(0))
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(OverlayRoot, screenPos, null, out Vector2 currentLocalMouse);
                Vector2 delta = currentLocalMouse - _dragStartLocalMouse;

                if (_isResizing)
                {
                    // 오른쪽(+X) 또는 아래(-Y)로 당기면 커지고, 반대 방향이면 작아짐
                    int nextSize = _dragStartFontSize + Mathf.RoundToInt((delta.x - delta.y) * 0.25f);
                    ApplyItemFontSize(_draggingView, nextSize);

                    if (_editStatusText != null)
                    {
                        _editStatusText.text = Loc.F("display.edit_resizing", _draggingView.Item.Name, _draggingView.Item.FontSize);
                    }
                }
                else
                {
                    Vector2 newOffset = _dragStartOffset + delta;
                    _draggingView.Item.OffsetX = Mathf.Round(newOffset.x);
                    _draggingView.Item.OffsetY = Mathf.Round(newOffset.y);
                    _draggingView.Rect.anchoredPosition = new Vector2(_draggingView.Item.OffsetX, _draggingView.Item.OffsetY);

                    if (_editStatusText != null)
                    {
                        _editStatusText.text = Loc.F("display.edit_moving", _draggingView.Item.Name, _draggingView.Item.OffsetX, _draggingView.Item.OffsetY);
                    }
                }
            }

            if (_draggingView != null && Input.GetMouseButtonUp(0))
            {
                if (_draggingView.EditBox != null)
                {
                    _draggingView.EditBox.color = new Color(0.25f, 0.6f, 1f, 0.25f);
                }

                if (_draggingView.ResizeHandle != null)
                {
                    _draggingView.ResizeHandle.color = new Color(0.49f, 0.55f, 1f, 0.9f);
                }

                _draggingView = null;
                _isResizing = false;
                if (_editStatusText != null)
                {
                    _editStatusText.text = Loc.T("display.edit_hint");
                }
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

        private void ClearViews()
        {
            for (int i = 0; i < _views.Count; i++)
            {
                if (_views[i].CustomMaterial != null)
                {
                    UnityEngine.Object.Destroy(_views[i].CustomMaterial);
                }

                if (_views[i].GameObject != null)
                {
                    UnityEngine.Object.Destroy(_views[i].GameObject);
                }
            }

            _views.Clear();
        }

        private static Material ApplyTmpEffects(TextMeshProUGUI text, bool outline, bool shadow)
        {
            if ((!outline && !shadow) || text.fontSharedMaterial == null)
            {
                return null;
            }

            ShaderUtilities.GetShaderPropertyIDs();
            var mat = new Material(text.fontSharedMaterial)
            {
                hideFlags = HideFlags.DontSave
            };

            if (outline)
            {
                mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.18f);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.85f));
            }

            if (shadow)
            {
                mat.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.65f));
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.5f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.5f);
                mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.2f);
            }

            text.fontSharedMaterial = mat;
            text.UpdateMeshPadding();
            return mat;
        }

        private static TextAlignmentOptions ToTmpAlignment(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.TopLeft;
            }
        }

        private static Color ParseColor(string hex)
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex, out Color color))
            {
                return color;
            }

            return Color.white;
        }

        private static Vector2 GetAnchorVector(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return new Vector2(0f, 1f);
                case TextAnchor.UpperCenter: return new Vector2(0.5f, 1f);
                case TextAnchor.UpperRight: return new Vector2(1f, 1f);
                case TextAnchor.MiddleLeft: return new Vector2(0f, 0.5f);
                case TextAnchor.MiddleCenter: return new Vector2(0.5f, 0.5f);
                case TextAnchor.MiddleRight: return new Vector2(1f, 0.5f);
                case TextAnchor.LowerLeft: return new Vector2(0f, 0f);
                case TextAnchor.LowerCenter: return new Vector2(0.5f, 0f);
                case TextAnchor.LowerRight: return new Vector2(1f, 0f);
                default: return new Vector2(0f, 1f);
            }
        }

        private static string GetAnchorLabel(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return "좌측 상단";
                case TextAnchor.UpperCenter: return "중앙 상단";
                case TextAnchor.UpperRight: return "우측 상단";
                case TextAnchor.MiddleLeft: return "좌측 중앙";
                case TextAnchor.MiddleCenter: return "정중앙";
                case TextAnchor.MiddleRight: return "우측 중앙";
                case TextAnchor.LowerLeft: return "좌측 하단";
                case TextAnchor.LowerCenter: return "중앙 하단";
                case TextAnchor.LowerRight: return "우측 하단";
                default: return anchor.ToString();
            }
        }
    }
}
