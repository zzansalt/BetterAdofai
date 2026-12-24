using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using BetterAdofai.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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

    // 공식 맵 체크포인트 재진입 시 바닐라 LoadCheckpointProgress가 playerHitMarginCount·xScore 복구와
    // 정확도 재계산을 누락하는 문제를 보정합니다.
    [ModulePatch(typeof(DisplayModule))]
    [HarmonyPatch(typeof(scrMistakesManager), "LoadCheckpointProgress")]
    internal static class CheckpointAccuracyRestorePatch
    {
        private static void Postfix()
        {
            var trackers = scrMistakesManager.marginTrackers;
            if (trackers == null)
            {
                return;
            }

            for (int i = 0; i < trackers.Length; i++)
            {
                SyncTrackerCounters(trackers[i], recalculate: true);
            }
        }

        internal static void SyncTrackerCounters(scrMarginTracker tracker, bool recalculate)
        {
            if (tracker == null || tracker.hitMargins == null)
            {
                return;
            }

            int totalCount = tracker.hitMargins.Count;
            int checkpointLimit = Math.Min(tracker.lastHitMarginsSize, totalCount);
            int playerCount = 0;
            int xScore = 0;
            int checkpointPlayerCount = 0;
            int checkpointXScore = 0;

            for (int j = 0; j < totalCount; j++)
            {
                HitMargin hm = tracker.hitMargins[j];
                if (HitMarginHelper.IsPlayerHitMargin(hm))
                {
                    playerCount++;
                    if (j < checkpointLimit)
                    {
                        checkpointPlayerCount++;
                    }
                }

                int score = HitMarginHelper.ToXScore(hm);
                xScore += score;
                if (j < checkpointLimit)
                {
                    checkpointXScore += score;
                }
            }

            tracker.playerHitMarginCount = playerCount;
            tracker.lastPlayerHitMarginCount = checkpointPlayerCount;
            tracker.xScore = xScore;
            tracker.lastXScore = checkpointXScore;

            if (recalculate && totalCount > 0)
            {
                try
                {
                    tracker.CalculatePercentAcc();
                }
                catch
                {
                    // Awake 시점에 scrLevelMaker가 아직 준비되지 않았다면 RevertToLastCheckpoint에서 재계산됩니다.
                }
            }
        }
    }

    [ModulePatch(typeof(DisplayModule))]
    [HarmonyPatch(typeof(scrMarginTracker), "RevertToLastCheckpoint")]
    internal static class CheckpointAccuracyRevertPatch
    {
        private static void Postfix(scrMarginTracker __instance)
        {
            if (__instance == null || __instance.hitMargins == null || __instance.hitMargins.Count == 0)
            {
                return;
            }

            if (__instance.playerHitMarginCount == 0)
            {
                CheckpointAccuracyRestorePatch.SyncTrackerCounters(__instance, recalculate: false);
            }

            try
            {
                __instance.CalculatePercentAcc();
            }
            catch
            {
                // Ignore if level maker is not initialized yet.
            }
        }
    }

    internal sealed class DisplayView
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

    public sealed class DisplayModule : ModModule<DisplaySettings>
    {
        private const int PresetFirstRowCount = 7;

        private readonly struct AnchorMeta
        {
            public readonly TextAnchor Anchor;
            public readonly Vector2 Vector;
            public readonly TextAlignmentOptions TmpAlignment;
            public readonly string LabelKey;

            public AnchorMeta(TextAnchor anchor, float ax, float ay, TextAlignmentOptions tmpAlignment, string labelKey)
            {
                Anchor = anchor;
                Vector = new Vector2(ax, ay);
                TmpAlignment = tmpAlignment;
                LabelKey = labelKey;
            }
        }

        private static readonly AnchorMeta[] Anchors =
        {
            new AnchorMeta(TextAnchor.UpperLeft, 0f, 1f, TextAlignmentOptions.TopLeft, "display.anchor.ul"),
            new AnchorMeta(TextAnchor.UpperCenter, 0.5f, 1f, TextAlignmentOptions.Top, "display.anchor.uc"),
            new AnchorMeta(TextAnchor.UpperRight, 1f, 1f, TextAlignmentOptions.TopRight, "display.anchor.ur"),
            new AnchorMeta(TextAnchor.MiddleLeft, 0f, 0.5f, TextAlignmentOptions.Left, "display.anchor.ml"),
            new AnchorMeta(TextAnchor.MiddleCenter, 0.5f, 0.5f, TextAlignmentOptions.Center, "display.anchor.mc"),
            new AnchorMeta(TextAnchor.MiddleRight, 1f, 0.5f, TextAlignmentOptions.Right, "display.anchor.mr"),
            new AnchorMeta(TextAnchor.LowerLeft, 0f, 0f, TextAlignmentOptions.BottomLeft, "display.anchor.ll"),
            new AnchorMeta(TextAnchor.LowerCenter, 0.5f, 0f, TextAlignmentOptions.Bottom, "display.anchor.lc"),
            new AnchorMeta(TextAnchor.LowerRight, 1f, 0f, TextAlignmentOptions.BottomRight, "display.anchor.lr")
        };

        private static readonly string[] PlaceholderKeys =
        {
            "display.ph.progress",
            "display.ph.acc",
            "display.ph.time",
            "display.ph.bpm",
            "display.ph.perf",
            "display.ph.decimals"
        };

        private static readonly string[] SubTabKeys =
        {
            "display.subtab.metrics",
            "display.subtab.judgement"
        };

        public static bool IsEditingOverlay { get; internal set; }
        public override string DisplayName => Loc.T("display.name");
        public override string Description => Loc.T("display.desc");
        public override ModuleCategory Category => ModuleCategory.Visual;

        private readonly DisplayDataProvider _data = new DisplayDataProvider();
        private readonly DisplayLayoutEditor _editor = new DisplayLayoutEditor();
        private readonly JudgementCounterView _judgementCounter = new JudgementCounterView();
        private readonly List<DisplayView> _views = new List<DisplayView>();
        private readonly HashSet<int> _expandedIndices = new HashSet<int>();

        private int _subTab;
        private bool _viewsDirty = true;
        private bool _showPlaceholders;

        public override void OnFontChanged()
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
            _editor.Exit(false, OverlayRoot, _views, MarkViewsDirty);
            _judgementCounter.Destroy();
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

            bool shouldShowOverlay = _editor.IsEditing || !Settings.OnlyInGame || _data.IsInGame;
            if (OverlayRoot.gameObject.activeSelf != shouldShowOverlay)
            {
                OverlayRoot.gameObject.SetActive(shouldShowOverlay);
            }

            if (!shouldShowOverlay)
            {
                return;
            }

            bool showMetrics = Settings.MetricsEnabled || _editor.IsEditing;
            for (int i = 0; i < _views.Count; i++)
            {
                var view = _views[i];
                bool itemActive = showMetrics && view.Item.Enabled;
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

            _judgementCounter.Update(Settings.JudgementCounter, _data.IsInGame);

            if (_editor.IsEditing)
            {
                _editor.Update(OverlayRoot, _views, MarkViewsDirty);
            }
        }

        public override void OnSettingsGUI()
        {
            Settings.EnsureDefaultPresets();

            var ui = Main.SettingsUI;
            var theme = ui.Theme;

            // 공통 표시 조건 (중첩 카드 없이 상단 헤더 바로 아래 배치)
            GUILayout.Space(2f);
            bool onlyInGame = Settings.OnlyInGame;
            if (ui.ToggleRow(Loc.T("display.only_in_game"), Loc.T("display.only_in_game_desc"), ref onlyInGame))
            {
                Settings.OnlyInGame = onlyInGame;
            }

            // 하위 기능 세그먼트 컨트롤 (균등 분할)
            GUILayout.BeginHorizontal(theme.SubTabBar);
            for (int i = 0; i < SubTabKeys.Length; i++)
            {
                if (GUILayout.Button(
                    Loc.T(SubTabKeys[i]),
                    _subTab == i ? theme.SubTabOn : theme.SubTabOff,
                    GUILayout.ExpandWidth(true)))
                {
                    _subTab = i;
                }
            }
            GUILayout.EndHorizontal();

            // 활성 세그먼트 본문 패널
            GUILayout.BeginVertical(theme.SubTabPanel);
            if (_subTab == 0)
            {
                DrawMetricsTab(ui, theme);
            }
            else
            {
                DrawJudgementCounterTab(ui, theme);
            }
            GUILayout.EndVertical();
        }

        private void DrawMetricsTab(SettingsWindow ui, SettingsTheme theme)
        {
            bool metricsEnabled = Settings.MetricsEnabled;
            if (ui.ToggleRow(Loc.T("display.metrics_enabled"), Loc.T("display.metrics_enabled_desc"), ref metricsEnabled))
            {
                Settings.MetricsEnabled = metricsEnabled;
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(
                _editor.IsEditing ? Loc.T("display.edit_pos_close") : Loc.T("display.edit_pos_open"),
                theme.ButtonOn))
            {
                if (_editor.IsEditing)
                {
                    _editor.Exit(true, OverlayRoot, _views, MarkViewsDirty);
                }
                else
                {
                    _editor.Enter(OverlayRoot, Settings.Items, _views, FontManager.GetTmpFont(GetGlobalFontId()));
                }
            }

            if (GUILayout.Button(
                _showPlaceholders ? Loc.T("display.placeholders_hide") : Loc.T("display.placeholders_show"),
                _showPlaceholders ? theme.SegOn : theme.Button))
            {
                _showPlaceholders = !_showPlaceholders;
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button(Loc.T("display.reset_presets"), theme.DangerButton))
            {
                Settings.ResetToDefaultPresets();
                _expandedIndices.Clear();
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();

            if (_showPlaceholders)
            {
                GUILayout.Space(8f);
                GUILayout.BeginVertical(theme.ListContainer);
                for (int i = 0; i < PlaceholderKeys.Length; i++)
                {
                    GUILayout.Label(Loc.T(PlaceholderKeys[i]), theme.RowDesc);
                }
                GUILayout.EndVertical();
            }

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));

            // 프리셋 추가 영역
            GUILayout.Label(Loc.T("display.preset_add"), theme.SectionLabel);
            GUILayout.Space(4f);
            DrawPresetButtonRow(theme, 0, PresetFirstRowCount);
            GUILayout.Space(4f);
            DrawPresetButtonRow(theme, PresetFirstRowCount, DisplaySettings.Presets.Length);

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.F("display.items_header", Settings.Items.Count), theme.SectionLabel);

            DrawItemsList(ui, theme);
        }

        private void DrawJudgementCounterTab(SettingsWindow ui, SettingsTheme theme)
        {
            var jc = Settings.JudgementCounter;

            bool enabled = jc.Enabled;
            if (ui.ToggleRow(Loc.T("display.judge.enabled"), Loc.T("display.judge.enabled_desc"), ref enabled))
            {
                jc.Enabled = enabled;
                _viewsDirty = true;
            }

            bool showLabels = jc.ShowLabels;
            if (ui.ToggleRow(Loc.T("display.judge.show_labels"), Loc.T("display.judge.show_labels_desc"), ref showLabels))
            {
                jc.ShowLabels = showLabels;
                _viewsDirty = true;
            }

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));

            float offsetX = DrawFloatField(theme, Loc.T("display.item.offset_x"), jc.OffsetX, -960f, 960f);
            if (!Mathf.Approximately(offsetX, jc.OffsetX))
            {
                jc.OffsetX = offsetX;
                _viewsDirty = true;
            }

            float offsetY = DrawFloatField(theme, Loc.T("display.item.offset_y"), jc.OffsetY, -40f, 540f);
            if (!Mathf.Approximately(offsetY, jc.OffsetY))
            {
                jc.OffsetY = offsetY;
                _viewsDirty = true;
            }

            float spacing = DrawFloatField(theme, Loc.T("display.judge.spacing"), jc.Spacing, 2f, 80f);
            if (!Mathf.Approximately(spacing, jc.Spacing))
            {
                jc.Spacing = Mathf.Clamp(spacing, 2f, 80f);
                _viewsDirty = true;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.font_size"), theme.RowName, GUILayout.Width(88f));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            int newSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(jc.FontSize, 10f, 48f, GUILayout.Width(180f)));
            GUILayout.EndVertical();
            GUILayout.Label(newSize + "px", theme.Value, GUILayout.Width(48f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (newSize != jc.FontSize)
            {
                jc.FontSize = newSize;
                _viewsDirty = true;
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.outline"), theme.RowName, GUILayout.Width(88f));
            bool outline = ui.Pill(jc.Outline);
            if (outline != jc.Outline)
            {
                jc.Outline = outline;
                _viewsDirty = true;
            }

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.item.shadow"), theme.RowName, GUILayout.ExpandWidth(false));
            bool shadow = ui.Pill(jc.Shadow);
            if (shadow != jc.Shadow)
            {
                jc.Shadow = shadow;
                _viewsDirty = true;
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button(Loc.T("common.default"), theme.Button))
            {
                jc.ResetDefaults();
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawPresetButtonRow(SettingsTheme theme, int start, int endExclusive)
        {
            GUILayout.BeginHorizontal();
            for (int i = start; i < endExclusive && i < DisplaySettings.Presets.Length; i++)
            {
                var preset = DisplaySettings.Presets[i];
                bool isCustom = string.IsNullOrEmpty(preset.TemplateKey);
                if (GUILayout.Button(Loc.T(preset.NameKey), isCustom ? theme.SegOn : theme.Button))
                {
                    AddItem(preset.CreateItem());
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private void DrawItemsList(SettingsWindow ui, SettingsTheme theme)
        {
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

                if (GUILayout.Button(Loc.T("common.delete"), theme.DangerButton))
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
            string name = DrawTextField(theme, Loc.T("display.item.name"), item.Name);
            if (name != item.Name)
            {
                item.Name = name;
            }

            string template = DrawTextField(theme, Loc.T("display.item.template"), item.Template);
            if (template != item.Template)
            {
                item.Template = template;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.anchor"), theme.RowName, GUILayout.Width(88f));
            int anchorIdx = FindAnchorIndex(item.Anchor);
            if (GUILayout.Button(Loc.T(Anchors[anchorIdx].LabelKey), theme.Button, GUILayout.MinWidth(112f)))
            {
                item.Anchor = Anchors[(anchorIdx + 1) % Anchors.Length].Anchor;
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
            GUILayout.Label(Loc.T("display.item.font_size"), theme.RowName, GUILayout.Width(88f));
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
            GUILayout.Label(Loc.T("display.item.color"), theme.RowName, GUILayout.Width(88f));
            ui.ColorSwatch(ParseColor(item.ColorHex), 20f);
            GUILayout.Space(4f);
            string hex = GUILayout.TextField(item.ColorHex ?? "#FFFFFF", theme.InputField, GUILayout.Width(96f));
            if (hex != item.ColorHex)
            {
                item.ColorHex = hex;
                _viewsDirty = true;
            }

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.item.outline"), theme.RowName, GUILayout.ExpandWidth(false));
            bool outline = ui.Pill(item.Outline);
            if (outline != item.Outline)
            {
                item.Outline = outline;
                _viewsDirty = true;
            }

            GUILayout.Space(12f);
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

        private static string DrawTextField(SettingsTheme theme, string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, theme.RowName, GUILayout.Width(88f));
            string result = GUILayout.TextField(value ?? string.Empty, theme.InputField);
            GUILayout.EndHorizontal();
            return result;
        }

        private static float DrawFloatField(SettingsTheme theme, string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, theme.RowName, GUILayout.Width(88f));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            float slider = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(180f));
            GUILayout.EndVertical();
            string input = GUILayout.TextField(Mathf.RoundToInt(slider).ToString(), theme.InputField, GUILayout.Width(72f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            return float.TryParse(input, out float parsed) ? parsed : slider;
        }

        private void AddItem(DisplayItem item)
        {
            Settings.Items.Add(item);
            _expandedIndices.Add(Settings.Items.Count - 1);
            _viewsDirty = true;
        }

        private void MarkViewsDirty()
        {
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
                var meta = Anchors[FindAnchorIndex(item.Anchor)];

                var go = new GameObject($"DisplayItem_{i}", typeof(RectTransform), typeof(TextMeshProUGUI));
                go.transform.SetParent(OverlayRoot, false);

                var rect = go.GetComponent<RectTransform>();
                rect.anchorMin = meta.Vector;
                rect.anchorMax = meta.Vector;
                rect.pivot = meta.Vector;
                rect.anchoredPosition = new Vector2(item.OffsetX, item.OffsetY);
                rect.sizeDelta = new Vector2(960f, 120f);

                var text = go.GetComponent<TextMeshProUGUI>();
                text.font = globalFont;
                text.fontSize = Mathf.Clamp(item.FontSize, 8, 128);
                text.alignment = meta.TmpAlignment;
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

                if (_editor.IsEditing)
                {
                    _editor.AttachEditBox(view);
                }

                _views.Add(view);
            }

            _judgementCounter.Rebuild(OverlayRoot, Settings.JudgementCounter, globalFont);
            _editor.OnViewsRebuilt();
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

        internal static Material CreateTmpEffectMaterial(Material baseMaterial, bool outline, bool shadow)
        {
            if ((!outline && !shadow) || baseMaterial == null)
            {
                return null;
            }

            ShaderUtilities.GetShaderPropertyIDs();
            var mat = new Material(baseMaterial)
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

            return mat;
        }

        private static Material ApplyTmpEffects(TextMeshProUGUI text, bool outline, bool shadow)
        {
            Material mat = CreateTmpEffectMaterial(text.fontSharedMaterial, outline, shadow);
            if (mat == null)
            {
                return null;
            }

            text.fontSharedMaterial = mat;
            text.UpdateMeshPadding();
            return mat;
        }

        private static Color ParseColor(string hex)
        {
            return !string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex, out Color color)
                ? color
                : Color.white;
        }

        internal static Vector2 GetAnchorVector(TextAnchor anchor)
        {
            return Anchors[FindAnchorIndex(anchor)].Vector;
        }

        private static int FindAnchorIndex(TextAnchor anchor)
        {
            for (int i = 0; i < Anchors.Length; i++)
            {
                if (Anchors[i].Anchor == anchor)
                {
                    return i;
                }
            }

            return 0;
        }
    }
}
