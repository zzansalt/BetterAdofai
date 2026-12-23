using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using BetterAdofai.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityModManagerNet;

namespace BetterAdofai.Modules.Display
{
    [ModulePatch(typeof(DisplayModule))]
    [HarmonyPatch(typeof(scrController), "ProcessKeyInputs")]
    internal static class DisplayEditInputBlockPatch
    {
        private static bool Prefix()
        {
            return !DisplayModule.IsEditingOverlay;
        }
    }

    public sealed class DisplayModule : ModModule<DisplaySettings>
    {
        public static bool IsEditingOverlay { get; private set; }
        public override string DisplayName => Loc.T("display.name");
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
        private bool _isEditingPositions;
        private bool _wasUmmOpenBeforeEdit;

        private GameObject _editOverlayObject;
        private RectTransform _editSaveButtonRect;
        private RectTransform _editCancelButtonRect;
        private RectTransform _snapLineV;
        private RectTransform _snapLineH;
        private TextMeshProUGUI _editStatusText;
        private DisplayView _draggingView;
        private bool _isResizing;
        private Vector2 _dragStartLocalMouse;
        private Vector2 _dragStartOffset;
        private int _dragStartFontSize;

        public void InvalidateViews()
        {
            _viewsDirty = true;
        }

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

            var ui = Main.SettingsUI;
            var theme = ui.Theme;

            // 표시 조건 & 편집 제어 섹션
            GUILayout.BeginVertical(theme.Section);
            bool onlyInGame = Settings.OnlyInGame;
            if (ui.ToggleRow(Loc.T("display.only_in_game"), Loc.T("display.only_in_game_desc"), ref onlyInGame))
            {
                Settings.OnlyInGame = onlyInGame;
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(
                _isEditingPositions ? Loc.T("display.edit_pos_close") : Loc.T("display.edit_pos_open"),
                _isEditingPositions ? theme.ButtonOn : theme.Button))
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

            if (GUILayout.Button(
                _showPlaceholders ? Loc.T("display.placeholders_hide") : Loc.T("display.placeholders_show"),
                _showPlaceholders ? theme.ButtonOn : theme.Button))
            {
                _showPlaceholders = !_showPlaceholders;
            }

            if (GUILayout.Button(Loc.T("display.reset_presets"), theme.Button))
            {
                Settings.ResetToDefaultPresets();
                _expandedIndices.Clear();
                _viewsDirty = true;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (_showPlaceholders)
            {
                GUILayout.Space(4f);
                GUILayout.BeginVertical(theme.ListContainer);
                GUILayout.Label(Loc.T("display.ph.progress"), theme.RowDesc);
                GUILayout.Label(Loc.T("display.ph.acc"), theme.RowDesc);
                GUILayout.Label(Loc.T("display.ph.time"), theme.RowDesc);
                GUILayout.Label(Loc.T("display.ph.bpm"), theme.RowDesc);
                GUILayout.Label(Loc.T("display.ph.perf"), theme.RowDesc);
                GUILayout.Label(Loc.T("display.ph.decimals"), theme.RowDesc);
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();

            // 프리셋 추가 섹션
            GUILayout.BeginVertical(theme.Section);
            GUILayout.Label(Loc.T("display.preset_add"), theme.RowName);
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("display.preset.progress"), theme.Button)) AddItem(DisplaySettings.CreateProgressPreset());
            if (GUILayout.Button(Loc.T("display.preset.acc"), theme.Button)) AddItem(DisplaySettings.CreateAccuracyPreset());
            if (GUILayout.Button(Loc.T("display.preset.xacc"), theme.Button)) AddItem(DisplaySettings.CreateXAccuracyPreset());
            if (GUILayout.Button(Loc.T("display.preset.time"), theme.Button)) AddItem(DisplaySettings.CreateTimePreset());
            if (GUILayout.Button(Loc.T("display.preset.best"), theme.Button)) AddItem(DisplaySettings.CreateBestPreset());
            if (GUILayout.Button(Loc.T("display.preset.attempt"), theme.Button)) AddItem(DisplaySettings.CreateAttemptPreset());
            if (GUILayout.Button(Loc.T("display.preset.full_attempt"), theme.Button)) AddItem(DisplaySettings.CreateFullAttemptPreset());
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("display.preset.tbpm"), theme.Button)) AddItem(DisplaySettings.CreateTbpmPreset());
            if (GUILayout.Button(Loc.T("display.preset.cbpm"), theme.Button)) AddItem(DisplaySettings.CreateCbpmPreset());
            if (GUILayout.Button(Loc.T("display.preset.kps"), theme.Button)) AddItem(DisplaySettings.CreateKpsPreset());
            if (GUILayout.Button(Loc.T("display.preset.fps"), theme.Button)) AddItem(DisplaySettings.CreateFpsPreset());
            if (GUILayout.Button(Loc.T("display.preset.tile"), theme.Button)) AddItem(DisplaySettings.CreateTilePreset());
            if (GUILayout.Button(Loc.T("display.preset.custom"), theme.Button)) AddItem(DisplaySettings.CreateCustomPreset());
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            // 상단 설정/프리셋 영역과 하단 추가된 항목 목록을 시각적으로 분리
            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.F("display.items_header", Settings.Items.Count), theme.SectionLabel);

            int removeIndex = -1;
            int moveFrom = -1;
            int moveTo = -1;

            GUILayout.BeginVertical(theme.ListContainer);
            if (Settings.Items.Count == 0)
            {
                GUILayout.Label(Loc.T("display.items_empty"), theme.RowDesc);
            }

            for (int i = 0; i < Settings.Items.Count; i++)
            {
                var item = Settings.Items[i];
                bool expanded = _expandedIndices.Contains(i);

                GUILayout.BeginVertical(theme.ItemCard);
                ui.BeginRow(item.Name ?? string.Empty, item.Template);

                bool enabled = ui.Pill(item.Enabled);
                if (enabled != item.Enabled)
                {
                    item.Enabled = enabled;
                }

                if (GUILayout.Button(expanded ? Loc.T("common.settings_close") : Loc.T("display.item.edit"), expanded ? theme.SegOn : theme.SegOff))
                {
                    if (expanded) _expandedIndices.Remove(i);
                    else _expandedIndices.Add(i);
                }

                GUI.enabled = i > 0;
                if (GUILayout.Button("↑", theme.Button, GUILayout.MinWidth(32f)))
                {
                    moveFrom = i;
                    moveTo = i - 1;
                }
                GUI.enabled = i < Settings.Items.Count - 1;
                if (GUILayout.Button("↓", theme.Button, GUILayout.MinWidth(32f)))
                {
                    moveFrom = i;
                    moveTo = i + 1;
                }
                GUI.enabled = true;

                if (GUILayout.Button(Loc.T("common.delete"), theme.Button))
                {
                    removeIndex = i;
                }

                ui.EndRow();

                if (expanded)
                {
                    GUILayout.BeginVertical(theme.ListContainer);
                    DrawItemEditor(ui, theme, item);
                    GUILayout.EndVertical();
                }

                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();

            if (removeIndex >= 0)
            {
                Settings.Items.RemoveAt(removeIndex);
                _expandedIndices.Clear();
                _viewsDirty = true;
            }
            else if (moveFrom >= 0 && moveTo >= 0)
            {
                var moved = Settings.Items[moveFrom];
                Settings.Items[moveFrom] = Settings.Items[moveTo];
                Settings.Items[moveTo] = moved;
                _expandedIndices.Clear();
                _viewsDirty = true;
            }
        }

        private void DrawItemEditor(SettingsWindow ui, SettingsTheme theme, DisplayItem item)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.name"), theme.RowName, GUILayout.Width(84f));
            string name = GUILayout.TextField(item.Name ?? string.Empty, theme.InputField);
            if (name != item.Name)
            {
                item.Name = name;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.template"), theme.RowName, GUILayout.Width(84f));
            string template = GUILayout.TextField(item.Template ?? string.Empty, theme.InputField);
            if (template != item.Template)
            {
                item.Template = template;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.anchor"), theme.RowName, GUILayout.Width(84f));
            if (GUILayout.Button(GetAnchorLabel(item.Anchor), theme.Button, GUILayout.MinWidth(110f)))
            {
                int idx = Array.IndexOf(AnchorChoices, item.Anchor);
                item.Anchor = AnchorChoices[(idx + 1) % AnchorChoices.Length];
                _viewsDirty = true;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            float offsetX = DrawFloatField(theme, Loc.T("display.item.offset_x"), item.OffsetX, -960f, 960f);
            if (!Mathf.Approximately(offsetX, item.OffsetX))
            {
                item.OffsetX = offsetX;
                _viewsDirty = true;
            }

            float offsetY = DrawFloatField(theme, Loc.T("display.item.offset_y"), item.OffsetY, -540f, 540f);
            if (!Mathf.Approximately(offsetY, item.OffsetY))
            {
                item.OffsetY = offsetY;
                _viewsDirty = true;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.font_size"), theme.RowName, GUILayout.Width(84f));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            int newSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(item.FontSize, 10f, 96f, GUILayout.Width(180f)));
            GUILayout.EndVertical();
            GUILayout.Label(newSize + "px", theme.Value, GUILayout.Width(48f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (newSize != item.FontSize)
            {
                item.FontSize = newSize;
                _viewsDirty = true;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.color"), theme.RowName, GUILayout.Width(84f));
            string hex = GUILayout.TextField(item.ColorHex ?? "#FFFFFF", theme.InputField, GUILayout.Width(100f));
            if (hex != item.ColorHex)
            {
                item.ColorHex = hex;
                _viewsDirty = true;
            }

            GUILayout.Space(10f);
            GUILayout.Label(Loc.T("display.item.outline"), theme.RowName, GUILayout.ExpandWidth(false));
            bool outline = ui.Pill(item.Outline);
            if (outline != item.Outline)
            {
                item.Outline = outline;
                _viewsDirty = true;
            }

            GUILayout.Space(10f);
            GUILayout.Label(Loc.T("display.item.shadow"), theme.RowName, GUILayout.ExpandWidth(false));
            bool shadow = ui.Pill(item.Shadow);
            if (shadow != item.Shadow)
            {
                item.Shadow = shadow;
                _viewsDirty = true;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private static float DrawFloatField(SettingsTheme theme, string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, theme.RowName, GUILayout.Width(84f));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            float slider = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(180f));
            GUILayout.EndVertical();
            string input = GUILayout.TextField(Mathf.RoundToInt(slider).ToString(), theme.InputField, GUILayout.Width(68f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (float.TryParse(input, out float parsed))
            {
                return parsed;
            }

            return slider;
        }

        private void AddItem(DisplayItem item)
        {
            Settings.Items.Add(item);
            _expandedIndices.Add(Settings.Items.Count - 1);
            _viewsDirty = true;
        }

        private static string GetGlobalFontId()
        {
            return Main.General != null ? Main.General.FontName : FontManager.DefaultFontId;
        }

        private void RebuildViews()
        {
            ClearViews();
            _viewsDirty = false;

            if (OverlayRoot == null)
            {
                return;
            }

            TMP_FontAsset globalFont = FontManager.GetTmpFont(GetGlobalFontId());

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
                text.font = globalFont;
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
            IsEditingOverlay = true;
            _draggingView = null;
            _isResizing = false;
            OverlayRoot.gameObject.SetActive(true);
            SetOverlayRaycastBlocking(true);
            CreateEditOverlayUI();

            for (int i = 0; i < _views.Count; i++)
            {
                AttachEditBox(_views[i]);
            }

            // 편집 중 UMM 창이 클릭을 가로채지 않도록 숨기고 종료 시 복원합니다.
            _wasUmmOpenBeforeEdit = UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened;
            if (_wasUmmOpenBeforeEdit)
            {
                UnityModManager.UI.Instance.ToggleWindow(false);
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
            IsEditingOverlay = false;
            SetOverlayRaycastBlocking(false);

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
                _snapLineV = null;
                _snapLineH = null;
                _editStatusText = null;
            }

            _viewsDirty = true;

            if (_wasUmmOpenBeforeEdit && UnityModManager.UI.Instance != null && !UnityModManager.UI.Instance.Opened)
            {
                _wasUmmOpenBeforeEdit = false;
                UnityModManager.UI.Instance.ToggleWindow(true);
            }
        }

        private void SetOverlayRaycastBlocking(bool enabled)
        {
            if (OverlayRoot == null)
            {
                return;
            }

            var raycaster = OverlayRoot.GetComponentInParent<GraphicRaycaster>();
            if (raycaster != null)
            {
                raycaster.enabled = enabled;
            }
        }

        private void CreateEditOverlayUI()
        {
            if (_editOverlayObject != null)
            {
                UnityEngine.Object.Destroy(_editOverlayObject);
            }

            TMP_FontAsset uiFont = FontManager.GetTmpFont(GetGlobalFontId());

            _editOverlayObject = new GameObject("Display_PositionEditOverlay", typeof(RectTransform), typeof(Image));
            _editOverlayObject.transform.SetParent(OverlayRoot, false);
            _editOverlayObject.transform.SetAsFirstSibling();

            var bgRect = _editOverlayObject.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            var bgImage = _editOverlayObject.GetComponent<Image>();
            bgImage.color = new Color(0f, 0f, 0f, 0.42f);
            // 전체 화면 레이캐스트를 가로채 아래 게임 UI(버튼·메뉴)가 눌리지 않게 차단합니다.
            bgImage.raycastTarget = true;

            var bar = new GameObject("Toolbar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(_editOverlayObject.transform, false);
            var barRect = bar.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0.5f, 1f);
            barRect.anchorMax = new Vector2(0.5f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = new Vector2(0f, -20f);
            barRect.sizeDelta = new Vector2(940f, 56f);

            var barImage = bar.GetComponent<Image>();
            barImage.color = new Color(0.08f, 0.08f, 0.1f, 0.92f);
            barImage.raycastTarget = true;

            var labelObj = new GameObject("StatusLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObj.transform.SetParent(bar.transform, false);
            var labelRect = labelObj.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(18f, 0f);
            labelRect.offsetMax = new Vector2(-252f, 0f);

            _editStatusText = labelObj.GetComponent<TextMeshProUGUI>();
            _editStatusText.font = uiFont;
            _editStatusText.fontSize = 18;
            _editStatusText.alignment = TextAlignmentOptions.MidlineLeft;
            _editStatusText.textWrappingMode = TextWrappingModes.NoWrap;
            _editStatusText.color = Color.white;
            _editStatusText.raycastTarget = false;
            _editStatusText.text = Loc.T("display.edit_hint");

            _editSaveButtonRect = CreateToolbarButton(bar.transform, Loc.T("display.edit_save"), new Vector2(-114f, 0f), 128f,
                new Color(0.18f, 0.56f, 0.34f, 1f), uiFont);
            _editCancelButtonRect = CreateToolbarButton(bar.transform, Loc.T("display.edit_cancel"), new Vector2(-16f, 0f), 88f,
                new Color(0.58f, 0.2f, 0.2f, 1f), uiFont);

            _snapLineV = CreateSnapGuideLine(_editOverlayObject.transform, "SnapLineV", true);
            _snapLineH = CreateSnapGuideLine(_editOverlayObject.transform, "SnapLineH", false);
        }

        private static RectTransform CreateSnapGuideLine(Transform parent, string name, bool vertical)
        {
            var lineObj = new GameObject(name, typeof(RectTransform), typeof(Image));
            lineObj.transform.SetParent(parent, false);

            var rect = lineObj.GetComponent<RectTransform>();
            if (vertical)
            {
                rect.anchorMin = new Vector2(0.5f, 0f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(2f, 0f);
            }
            else
            {
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(1f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(0f, 2f);
            }

            rect.anchoredPosition = Vector2.zero;

            var img = lineObj.GetComponent<Image>();
            img.color = new Color(0.35f, 0.88f, 1f, 0.85f);
            img.raycastTarget = false;

            lineObj.SetActive(false);
            return rect;
        }

        private static RectTransform CreateToolbarButton(Transform parent, string label, Vector2 anchoredPos, float width, Color bgColor, TMP_FontAsset font)
        {
            var btnObj = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image));
            btnObj.transform.SetParent(parent, false);
            var rect = btnObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(width, 36f);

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
                    bool disableSnap = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                    if (!disableSnap)
                    {
                        newOffset = ApplyAlignmentSnap(_draggingView, newOffset, out float? snappedX, out float? snappedY);
                        UpdateSnapGuideLines(snappedX, snappedY);
                    }
                    else
                    {
                        UpdateSnapGuideLines(null, null);
                    }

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

                UpdateSnapGuideLines(null, null);
                _draggingView = null;
                _isResizing = false;
                if (_editStatusText != null)
                {
                    _editStatusText.text = Loc.T("display.edit_hint");
                }
            }
        }

        private Vector2 ApplyAlignmentSnap(DisplayView moving, Vector2 candidateOffset, out float? snappedX, out float? snappedY)
        {
            const float snapThreshold = 10f;
            snappedX = null;
            snappedY = null;

            Rect movingRect = GetLocalBounds(moving, candidateOffset);
            float[] movingXs = { movingRect.xMin, movingRect.center.x, movingRect.xMax };
            float[] movingYs = { movingRect.yMin, movingRect.center.y, movingRect.yMax };

            float bestDx = snapThreshold + 1f;
            float bestDy = snapThreshold + 1f;
            float bestSnapX = 0f;
            float bestSnapY = 0f;

            // 화면 정중앙 (X=0, Y=0) 스냅 후보
            CheckSnapAxis(movingXs, 0f, ref bestDx, ref bestSnapX, ref snappedX);
            CheckSnapAxis(movingYs, 0f, ref bestDy, ref bestSnapY, ref snappedY);

            // 다른 활성 항목들의 좌/중앙/우 및 상/중앙/하 스냅 후보
            for (int i = 0; i < _views.Count; i++)
            {
                var other = _views[i];
                if (other == moving || !other.GameObject.activeSelf)
                {
                    continue;
                }

                Rect otherRect = GetLocalBounds(other, new Vector2(other.Item.OffsetX, other.Item.OffsetY));
                CheckSnapAxis(movingXs, otherRect.xMin, ref bestDx, ref bestSnapX, ref snappedX);
                CheckSnapAxis(movingXs, otherRect.center.x, ref bestDx, ref bestSnapX, ref snappedX);
                CheckSnapAxis(movingXs, otherRect.xMax, ref bestDx, ref bestSnapX, ref snappedX);

                CheckSnapAxis(movingYs, otherRect.yMin, ref bestDy, ref bestSnapY, ref snappedY);
                CheckSnapAxis(movingYs, otherRect.center.y, ref bestDy, ref bestSnapY, ref snappedY);
                CheckSnapAxis(movingYs, otherRect.yMax, ref bestDy, ref bestSnapY, ref snappedY);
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

        private static void CheckSnapAxis(float[] movingPoints, float target, ref float bestDelta, ref float bestTarget, ref float? snappedTarget)
        {
            for (int i = 0; i < movingPoints.Length; i++)
            {
                float delta = target - movingPoints[i];
                if (Mathf.Abs(delta) < Mathf.Abs(bestDelta))
                {
                    bestDelta = delta;
                    bestTarget = target;
                    snappedTarget = target;
                }
            }
        }

        private Rect GetLocalBounds(DisplayView view, Vector2 offset)
        {
            Rect canvasRect = OverlayRoot.rect;
            Vector2 anchor = GetAnchorVector(view.Item.Anchor);
            Vector2 size = GetViewHitSize(view);

            float pivotX = canvasRect.xMin + canvasRect.width * anchor.x + offset.x;
            float pivotY = canvasRect.yMin + canvasRect.height * anchor.y + offset.y;

            float left = pivotX - size.x * anchor.x;
            float bottom = pivotY - size.y * anchor.y;
            return new Rect(left, bottom, size.x, size.y);
        }

        private void UpdateSnapGuideLines(float? x, float? y)
        {
            if (_snapLineV != null)
            {
                bool showV = x.HasValue;
                if (_snapLineV.gameObject.activeSelf != showV)
                {
                    _snapLineV.gameObject.SetActive(showV);
                }

                if (showV)
                {
                    _snapLineV.anchoredPosition = new Vector2(x.Value, 0f);
                }
            }

            if (_snapLineH != null)
            {
                bool showH = y.HasValue;
                if (_snapLineH.gameObject.activeSelf != showH)
                {
                    _snapLineH.gameObject.SetActive(showH);
                }

                if (showH)
                {
                    _snapLineH.anchoredPosition = new Vector2(0f, y.Value);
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
                case TextAnchor.UpperLeft: return Loc.T("display.anchor.ul");
                case TextAnchor.UpperCenter: return Loc.T("display.anchor.uc");
                case TextAnchor.UpperRight: return Loc.T("display.anchor.ur");
                case TextAnchor.MiddleLeft: return Loc.T("display.anchor.ml");
                case TextAnchor.MiddleCenter: return Loc.T("display.anchor.mc");
                case TextAnchor.MiddleRight: return Loc.T("display.anchor.mr");
                case TextAnchor.LowerLeft: return Loc.T("display.anchor.ll");
                case TextAnchor.LowerCenter: return Loc.T("display.anchor.lc");
                case TextAnchor.LowerRight: return Loc.T("display.anchor.lr");
                default: return anchor.ToString();
            }
        }
    }
}
