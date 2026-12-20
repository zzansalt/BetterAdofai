using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Display
{
    public sealed class DisplayModule : ModModule<DisplaySettings>
    {
        public override string DisplayName => "Display";
        public override string Description => "곡 시간, 타일, BPM, FPS 등을 원하는 위치에 표시합니다.";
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
            public Text Text;
            public Outline Outline;
            public Shadow Shadow;
            public string LastText;
        }

        private readonly DisplayDataProvider _data = new DisplayDataProvider();
        private readonly List<DisplayView> _views = new List<DisplayView>();
        private readonly HashSet<int> _expandedIndices = new HashSet<int>();

        private bool _viewsDirty = true;
        private bool _showPlaceholders;
        private bool _showFontSettings;
        private int _fontPickerIndex = -1;
        private string _fontSearch = string.Empty;
        private Vector2 _fontScrollPos;

        public override void OnOverlayInit(RectTransform root)
        {
            Settings.EnsureDefaultPresets();
            if (Main.ModEntry != null)
            {
                FontManager.EnsureDefaultFontInstalled(Main.ModEntry.Path);
            }
            _viewsDirty = true;
            RebuildViews();
        }

        public override void OnOverlayDestroy()
        {
            ClearViews();
        }

        public override void OnUpdate(float deltaTime)
        {
            if (OverlayRoot == null)
            {
                return;
            }

            if (FontManager.ProcessPendingUpdates())
            {
                _viewsDirty = true;
            }

            if (_viewsDirty)
            {
                RebuildViews();
            }

            _data.Update(deltaTime);

            bool shouldShowOverlay = !Settings.OnlyInGame || _data.IsInGame;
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
        }

        public override void OnSettingsGUI()
        {
            Settings.EnsureDefaultPresets();

            bool onlyInGame = GUILayout.Toggle(Settings.OnlyInGame, " 게임 플레이 중에만 표시");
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
            if (GUILayout.Button(_showFontSettings ? "폰트 설정창 닫기" : "폰트 설정창 열기", GUILayout.ExpandWidth(false)))
            {
                _showFontSettings = !_showFontSettings;
                _fontPickerIndex = -1;
                if (_showFontSettings)
                {
                    FontManager.RefreshInstalledFonts();
                }
            }
            if (GUILayout.Button(_showPlaceholders ? "플레이스홀더 목록 숨기기" : "플레이스홀더 목록 보기", GUILayout.ExpandWidth(false)))
            {
                _showPlaceholders = !_showPlaceholders;
            }
            if (GUILayout.Button("기본 프리셋으로 초기화", GUILayout.ExpandWidth(false)))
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
                : (string.IsNullOrEmpty(Settings.DefaultFontName) ? FontManager.DefaultFontName : Settings.DefaultFontName);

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
                ApplyFontSelection(targetItem, FontManager.DefaultFontName);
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
                var go = new GameObject($"DisplayItem_{i}", typeof(RectTransform), typeof(Text));
                go.transform.SetParent(OverlayRoot, false);

                var rect = go.GetComponent<RectTransform>();
                Vector2 anchor = GetAnchorVector(item.Anchor);
                rect.anchorMin = anchor;
                rect.anchorMax = anchor;
                rect.pivot = anchor;
                rect.anchoredPosition = new Vector2(item.OffsetX, item.OffsetY);
                rect.sizeDelta = new Vector2(960f, 120f);

                var text = go.GetComponent<Text>();
                text.font = FontManager.GetFont(item.FontName, Mathf.Clamp(item.FontSize, 16, 48));
                text.fontSize = Mathf.Clamp(item.FontSize, 8, 128);
                text.alignment = item.Anchor;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
                text.color = ParseColor(item.ColorHex);

                Outline outline = null;
                if (item.Outline)
                {
                    outline = go.AddComponent<Outline>();
                    outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                    outline.effectDistance = new Vector2(1.5f, -1.5f);
                }

                Shadow shadow = null;
                if (item.Shadow)
                {
                    shadow = go.AddComponent<Shadow>();
                    shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
                    shadow.effectDistance = new Vector2(2f, -2f);
                }

                string initialText = _data.Format(item.Template);
                text.text = initialText;
                go.SetActive(item.Enabled);

                _views.Add(new DisplayView
                {
                    Item = item,
                    GameObject = go,
                    Rect = rect,
                    Text = text,
                    Outline = outline,
                    Shadow = shadow,
                    LastText = initialText
                });
            }
        }

        private void ClearViews()
        {
            for (int i = 0; i < _views.Count; i++)
            {
                if (_views[i].GameObject != null)
                {
                    UnityEngine.Object.Destroy(_views[i].GameObject);
                }
            }

            _views.Clear();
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
