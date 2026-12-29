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
            "display.ph.decimals",
            "display.ph.color"
        };

        private static readonly string[] SubTabKeys =
        {
            "display.subtab.metrics",
            "display.subtab.judgement",
            "display.subtab.combo",
            "display.subtab.progress_bar"
        };

        private static readonly string[] PartialColorSwatches =
        {
            "#FFFFFF", "#9AA2B1", "#58A6FF", "#F06449", "#4CC38A", "#F5C451"
        };

        private static readonly DisplayConditionMetric[] AllConditionMetrics =
        {
            DisplayConditionMetric.Accuracy,
            DisplayConditionMetric.XAccuracy,
            DisplayConditionMetric.Progress,
            DisplayConditionMetric.Kps,
            DisplayConditionMetric.Tps,
            DisplayConditionMetric.CurrentBpm,
            DisplayConditionMetric.TileBpm,
            DisplayConditionMetric.Fps,
            DisplayConditionMetric.Combo,
            DisplayConditionMetric.RemainingTiles,
            DisplayConditionMetric.NewBest,
            DisplayConditionMetric.Failed,
            DisplayConditionMetric.Cleared
        };

        private static readonly int[] NormalJudgeRow1 = { 0, 1, 2, 3, 5 };
        private static readonly int[] NormalJudgeRow2 = { 7, 8, 9, 10 };
        private static readonly int[] SplitJudgeRow1 = { 0, 1, 2, 3, 4 };
        private static readonly int[] SplitJudgeRow2 = { 6, 7, 8, 9, 10 };
        private static readonly int[] NormalJudgeAll = { 0, 1, 2, 3, 5, 7, 8, 9, 10 };
        private static readonly int[] SplitJudgeAll = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

        public static bool IsEditingOverlay { get; internal set; }
        public static bool? ReplayMetricsOverride { get; internal set; }
        public static bool? ReplayJudgementOverride { get; internal set; }
        public static bool? ReplayComboOverride { get; internal set; }
        public static bool? ReplayProgressBarOverride { get; internal set; }
        public override string DisplayName => Loc.T("display.name");
        public override string Description => Loc.T("display.desc");
        public override ModuleCategory Category => ModuleCategory.Visual;

        private readonly DisplayDataProvider _data = new DisplayDataProvider();
        private readonly DisplayLayoutEditor _editor = new DisplayLayoutEditor();
        private readonly JudgementCounterView _judgementCounter = new JudgementCounterView();
        private readonly ComboCounterView _comboCounter = new ComboCounterView();
        private readonly ProgressBarView _progressBar = new ProgressBarView();
        private readonly List<DisplayView> _views = new List<DisplayView>();
        private readonly HashSet<int> _expandedIndices = new HashSet<int>();
        private readonly HashSet<int> _expandedRuleIndices = new HashSet<int>();
        private readonly Dictionary<string, string> _floatInputBuffers = new Dictionary<string, string>();

        private int _subTab;
        private bool _viewsDirty = true;
        private bool _showPresets;
        private bool _showPlaceholders;
        private bool _showJudgeColors;
        private string _partialColorHex = "#58A6FF";
        private string _openRuleMetricKey;
        private string _openRuleTargetKey;
        private int _lastTemplateItemIndex = -1;
        private int _lastTemplateSelStart;
        private int _lastTemplateSelEnd;
        private int _editingStopPctIndex = -1;
        private Texture2D _comboGradientTex;
        private string _comboGradientCacheKey;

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
            _comboCounter.Destroy();
            _progressBar.Destroy();
            ReleaseComboGradientTexture();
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
            _comboCounter.Update(
                Settings.ComboCounter,
                _data.IsInGame,
                _data.TotalTiles,
                deltaTime,
                isEditing: _editor.IsEditing,
                enabledOverride: ReplayComboOverride);
            _data.SetComboValues(_comboCounter.CurrentCombo, _comboCounter.MaxCombo);

            bool shouldShowOverlay = _editor.IsEditing || !Settings.OnlyInGame || _data.IsInGame;
            if (OverlayRoot.gameObject.activeSelf != shouldShowOverlay)
            {
                OverlayRoot.gameObject.SetActive(shouldShowOverlay);
            }

            if (!shouldShowOverlay)
            {
                return;
            }

            bool showMetrics = _editor.IsEditing || (ReplayMetricsOverride ?? Settings.MetricsEnabled);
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

                string rendered = _data.FormatWithRules(view.Item.Template, view.Item.ColorRules, applyRules: !_editor.IsEditing);
                if (view.LastText != rendered)
                {
                    view.LastText = rendered;
                    view.Text.text = rendered;
                }

                // 조건부 색상 규칙 평가 (일치 규칙이 있으면 부드럽게 전환, 없으면 항목 기본 색으로 복귀)
                Color baseColor = ParseColor(view.Item.ColorHex);
                string ruleHex = _editor.IsEditing ? null : _data.EvaluateColorRules(view.Item.ColorRules);
                Color targetColor = !string.IsNullOrEmpty(ruleHex) ? ParseColor(ruleHex) : baseColor;
                if (_editor.IsEditing)
                {
                    view.Text.color = targetColor;
                }
                else
                {
                    float colorDt = deltaTime > 0f && deltaTime < 0.25f ? deltaTime : Time.unscaledDeltaTime;
                    float blend = 1f - Mathf.Exp(-14f * colorDt);
                    Color cur = view.Text.color;
                    Color next = Color.Lerp(cur, targetColor, blend);
                    if (Mathf.Abs(next.r - targetColor.r) +
                        Mathf.Abs(next.g - targetColor.g) +
                        Mathf.Abs(next.b - targetColor.b) < 0.004f)
                    {
                        next = targetColor;
                    }
                    view.Text.color = next;
                }
            }

            _judgementCounter.Update(Settings.JudgementCounter, _data.IsInGame, ReplayJudgementOverride, isEditing: _editor.IsEditing);
            _progressBar.Update(Settings.ProgressBar, _data, deltaTime, isEditing: _editor.IsEditing, enabledOverride: ReplayProgressBarOverride);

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

            // 하위 기능 세그먼트 컨트롤 (각 하위 기능 ON 상태를 한눈에 확인)
            GUILayout.BeginHorizontal(theme.SubTabBar);
            for (int i = 0; i < SubTabKeys.Length; i++)
            {
                bool tabEnabled = IsSubTabEnabled(i);
                string tabLabel = tabEnabled
                    ? Loc.T(SubTabKeys[i]) + " · ON"
                    : Loc.T(SubTabKeys[i]);
                if (GUILayout.Button(
                    tabLabel,
                    _subTab == i ? theme.SubTabOn : theme.SubTabOff,
                    GUILayout.ExpandWidth(true)))
                {
                    _subTab = i;
                }
            }
            GUILayout.EndHorizontal();

            // 활성 세그먼트 본문 패널
            GUILayout.BeginVertical(theme.SubTabPanel);
            switch (_subTab)
            {
                case 0:
                    DrawMetricsTab(ui, theme);
                    break;
                case 1:
                    DrawJudgementCounterTab(ui, theme);
                    break;
                case 2:
                    DrawComboTab(ui, theme);
                    break;
                default:
                    DrawProgressBarTab(ui, theme);
                    break;
            }
            GUILayout.EndVertical();
        }

        private bool IsSubTabEnabled(int tabIndex)
        {
            switch (tabIndex)
            {
                case 0: return Settings.MetricsEnabled;
                case 1: return Settings.JudgementCounter != null && Settings.JudgementCounter.Enabled;
                case 2: return Settings.ComboCounter != null && Settings.ComboCounter.Enabled;
                case 3: return Settings.ProgressBar != null && Settings.ProgressBar.Enabled;
                default: return false;
            }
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
            GUI.enabled = OverlayRoot != null;
            if (GUILayout.Button(
                _editor.IsEditing ? Loc.T("display.edit_pos_close") : Loc.T("display.edit_pos_open"),
                theme.ButtonOn))
            {
                ToggleLayoutEditor();
            }
            GUI.enabled = true;

            bool presetsExpanded = _showPresets || Settings.Items.Count == 0;
            if (GUILayout.Button(
                presetsExpanded ? Loc.T("display.preset_add_close") : Loc.T("display.preset_add_open"),
                presetsExpanded ? theme.SegOn : theme.Button))
            {
                _showPresets = !presetsExpanded;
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
                _expandedRuleIndices.Clear();
                _openRuleMetricKey = null;
                _openRuleTargetKey = null;
                _floatInputBuffers.Clear();
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();

            if (presetsExpanded)
            {
                GUILayout.Space(6f);
                GUILayout.BeginVertical(theme.ListContainer);
                GUILayout.Label(Loc.T("display.preset_add"), theme.SectionLabel);
                GUILayout.Space(4f);
                DrawPresetButtonRow(theme, 0, PresetFirstRowCount);
                GUILayout.Space(4f);
                DrawPresetButtonRow(theme, PresetFirstRowCount, DisplaySettings.Presets.Length);
                GUILayout.EndVertical();
            }

            if (_showPlaceholders)
            {
                GUILayout.Space(6f);
                GUILayout.BeginVertical(theme.ListContainer);
                for (int i = 0; i < PlaceholderKeys.Length; i++)
                {
                    GUILayout.Label(Loc.T(PlaceholderKeys[i]), theme.RowDesc);
                }
                GUILayout.EndVertical();
            }

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.F("display.items_header", Settings.Items.Count), theme.SectionLabel);

            DrawItemsList(ui, theme);
        }

        private void DrawJudgementCounterTab(SettingsWindow ui, SettingsTheme theme)
        {
            var jc = Settings.JudgementCounter;
            float labelWidth = GetLabelWidth();

            bool enabled = jc.Enabled;
            if (ui.ToggleRow(Loc.T("display.judge.enabled"), Loc.T("display.judge.enabled_desc"), ref enabled))
            {
                jc.Enabled = enabled;
                _viewsDirty = true;
            }

            GUILayout.Space(2f);
            GUILayout.BeginHorizontal();
            GUI.enabled = OverlayRoot != null && jc.Enabled;
            if (GUILayout.Button(
                _editor.IsEditing ? Loc.T("display.edit_pos_close") : Loc.T("display.edit_pos_open"),
                theme.ButtonOn))
            {
                ToggleLayoutEditor();
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            bool showLabels = jc.ShowLabels;
            if (ui.ToggleRow(Loc.T("display.judge.show_labels"), Loc.T("display.judge.show_labels_desc"), ref showLabels))
            {
                jc.ShowLabels = showLabels;
                _viewsDirty = true;
            }

            bool showXPerfect = jc.ShowXPerfect;
            if (ui.ToggleRow(Loc.T("display.judge.split_xperfect"), Loc.T("display.judge.split_xperfect_desc"), ref showXPerfect))
            {
                jc.ShowXPerfect = showXPerfect;
                _viewsDirty = true;
            }

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));

            // 개별 판정 표시 토글 (표시 바 방향: 좌=빠름, 우=느림)
            GUILayout.Label(Loc.T("display.judge.visible_items"), theme.SectionLabel);
            GUILayout.Space(4f);
            if (jc.ShowXPerfect)
            {
                DrawJudgementToggleSlots(theme, jc, SplitJudgeRow1);
                GUILayout.Space(4f);
                DrawJudgementToggleSlots(theme, jc, SplitJudgeRow2);
            }
            else
            {
                DrawJudgementToggleSlots(theme, jc, NormalJudgeRow1);
                GUILayout.Space(4f);
                DrawJudgementToggleSlots(theme, jc, NormalJudgeRow2);
            }

            GUILayout.Space(8f);
            DrawJudgementColorsSection(ui, theme, jc);

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.T("display.section.layout_style"), theme.SectionLabel);
            GUILayout.Space(2f);

            float offsetX = DrawFloatField(theme, "jc_x", Loc.T("display.item.offset_x"), jc.OffsetX, -960f, 960f, labelWidth);
            if (!Mathf.Approximately(offsetX, jc.OffsetX))
            {
                jc.OffsetX = offsetX;
                _viewsDirty = true;
            }

            float offsetY = DrawFloatField(theme, "jc_y", Loc.T("display.item.offset_y"), jc.OffsetY, -40f, 540f, labelWidth);
            if (!Mathf.Approximately(offsetY, jc.OffsetY))
            {
                jc.OffsetY = offsetY;
                _viewsDirty = true;
            }

            float spacing = DrawFloatField(theme, "jc_sp", Loc.T("display.judge.spacing"), jc.Spacing, 2f, 80f, labelWidth);
            if (!Mathf.Approximately(spacing, jc.Spacing))
            {
                jc.Spacing = Mathf.Clamp(spacing, 2f, 80f);
                _viewsDirty = true;
            }

            int newSize = DrawFontSizeSlider(theme, Loc.T("display.item.font_size"), jc.FontSize, 10, 48, labelWidth);
            if (newSize != jc.FontSize)
            {
                jc.FontSize = newSize;
                _viewsDirty = true;
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.outline"), theme.FieldLabel, GUILayout.Width(labelWidth));
            bool outline = ui.Pill(jc.Outline);
            if (outline != jc.Outline)
            {
                jc.Outline = outline;
                _viewsDirty = true;
            }

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.item.shadow"), theme.FieldLabel, GUILayout.ExpandWidth(false));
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
                _floatInputBuffers.Clear();
                ui.ColorPicker.Close();
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawJudgementColorsSection(SettingsWindow ui, SettingsTheme theme, JudgementCounterSettings jc)
        {
            bool hasCustom = jc.HasAnyCustomColor();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(
                Loc.T("display.judge.colors") + (_showJudgeColors ? " ∧" : " ∨"),
                _showJudgeColors || hasCustom ? theme.SegOn : theme.Button))
            {
                _showJudgeColors = !_showJudgeColors;
            }

            if (hasCustom)
            {
                GUILayout.Space(6f);
                if (GUILayout.Button(Loc.T("display.judge.colors_reset"), theme.SmallButton))
                {
                    jc.ResetColors();
                    ui.ColorPicker.Close();
                    _viewsDirty = true;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!_showJudgeColors)
            {
                return;
            }

            GUILayout.Space(4f);
            int[] activeSlots = jc.ShowXPerfect ? SplitJudgeAll : NormalJudgeAll;

            GUILayout.BeginVertical(theme.ListContainer);
            for (int i = 0; i < activeSlots.Length; i += 2)
            {
                int slotA = activeSlots[i];
                int slotB = (i + 1 < activeSlots.Length) ? activeSlots[i + 1] : -1;
                string pickerA = $"jc_color_{slotA}_{(jc.ShowXPerfect ? 1 : 0)}";
                string pickerB = slotB >= 0 ? $"jc_color_{slotB}_{(jc.ShowXPerfect ? 1 : 0)}" : null;

                GUILayout.BeginHorizontal();
                DrawSingleJudgeColorCell(ui, theme, jc, slotA, pickerA);
                GUILayout.Space(12f);
                if (slotB >= 0)
                {
                    DrawSingleJudgeColorCell(ui, theme, jc, slotB, pickerB);
                }
                else
                {
                    GUILayout.FlexibleSpace();
                }
                GUILayout.EndHorizontal();

                DrawJudgeColorPickerIfOpen(ui, theme, jc, slotA, pickerA);
                if (slotB >= 0)
                {
                    DrawJudgeColorPickerIfOpen(ui, theme, jc, slotB, pickerB);
                }
            }
            GUILayout.EndVertical();
        }

        private void DrawSingleJudgeColorCell(SettingsWindow ui, SettingsTheme theme, JudgementCounterSettings jc, int slotIndex, string pickerId)
        {
            string label = Loc.T(JudgementCounterView.GetSlotLabelKey(slotIndex, jc.ShowXPerfect));
            string savedHex = jc.GetSlotColorHex(slotIndex, jc.ShowXPerfect);
            Color resolved = JudgementCounterView.ResolveSlotColor(slotIndex, jc);
            string displayHex = string.IsNullOrWhiteSpace(savedHex)
                ? "#" + ColorUtility.ToHtmlStringRGB(resolved)
                : savedHex;

            GUILayout.Label(label, theme.InlineLabel, GUILayout.Width(68f));
            if (ui.ColorSwatch(resolved, 18f, clickable: true))
            {
                ui.ColorPicker.Toggle(pickerId, displayHex);
            }
            GUILayout.Space(4f);
            string nextHex = GUILayout.TextField(displayHex, theme.InputField, GUILayout.Width(80f));
            if (!string.Equals(nextHex, displayHex, StringComparison.Ordinal))
            {
                jc.SetSlotColorHex(slotIndex, jc.ShowXPerfect, nextHex);
                _viewsDirty = true;
            }
            GUILayout.Space(4f);
            GUI.enabled = !string.IsNullOrWhiteSpace(savedHex);
            if (GUILayout.Button("↺", theme.SmallButton, GUILayout.MinWidth(26f)))
            {
                jc.SetSlotColorHex(slotIndex, jc.ShowXPerfect, string.Empty);
                if (ui.ColorPicker.IsOpen(pickerId)) ui.ColorPicker.Close();
                _viewsDirty = true;
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
        }

        private void DrawJudgeColorPickerIfOpen(SettingsWindow ui, SettingsTheme theme, JudgementCounterSettings jc, int slotIndex, string pickerId)
        {
            if (!ui.ColorPicker.IsOpen(pickerId))
            {
                return;
            }

            Color resolved = JudgementCounterView.ResolveSlotColor(slotIndex, jc);
            string curHex = jc.GetSlotColorHex(slotIndex, jc.ShowXPerfect);
            if (string.IsNullOrWhiteSpace(curHex))
            {
                curHex = "#" + ColorUtility.ToHtmlStringRGB(resolved);
            }

            if (ui.ColorPicker.DrawIfOpen(pickerId, theme, ref curHex))
            {
                jc.SetSlotColorHex(slotIndex, jc.ShowXPerfect, curHex);
                _viewsDirty = true;
            }
        }

        private void DrawComboTab(SettingsWindow ui, SettingsTheme theme)
        {
            var cc = Settings.ComboCounter;
            float labelWidth = GetLabelWidth();

            bool enabled = cc.Enabled;
            if (ui.ToggleRow(Loc.T("display.combo.enabled"), Loc.T("display.combo.enabled_desc"), ref enabled))
            {
                cc.Enabled = enabled;
                _viewsDirty = true;
            }

            GUILayout.Space(2f);
            GUILayout.BeginHorizontal();
            GUI.enabled = OverlayRoot != null && cc.Enabled;
            if (GUILayout.Button(
                _editor.IsEditing ? Loc.T("display.edit_pos_close") : Loc.T("display.edit_pos_open"),
                theme.ButtonOn))
            {
                ToggleLayoutEditor();
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            ui.BeginRow(Loc.T("display.combo.mode"), Loc.T("display.combo.mode_desc"));
            if (GUILayout.Button(Loc.T("display.judge.perfect"), cc.Mode == ComboMode.Perfect ? theme.SegOn : theme.SegOff))
            {
                if (cc.Mode != ComboMode.Perfect)
                {
                    cc.Mode = ComboMode.Perfect;
                }
            }
            if (GUILayout.Button(Loc.T("display.judge.xperfect"), cc.Mode == ComboMode.XPerfect ? theme.SegOn : theme.SegOff))
            {
                if (cc.Mode != ComboMode.XPerfect)
                {
                    cc.Mode = ComboMode.XPerfect;
                }
            }
            ui.EndRow();

            bool anim = cc.AnimationEnabled;
            if (ui.ToggleRow(Loc.T("display.combo.animation"), Loc.T("display.combo.animation_desc"), ref anim))
            {
                cc.AnimationEnabled = anim;
            }

            bool showLabel = cc.ShowLabel;
            if (ui.ToggleRow(Loc.T("display.combo.show_label"), Loc.T("display.combo.show_label_desc"), ref showLabel))
            {
                cc.ShowLabel = showLabel;
                _viewsDirty = true;
            }

            if (cc.ShowLabel)
            {
                string nextLabel = DrawTextField(theme, Loc.T("display.combo.label_text"), cc.LabelText ?? "COMBO", labelWidth);
                if (nextLabel != cc.LabelText)
                {
                    cc.LabelText = nextLabel;
                }
                GUILayout.Space(2f);
            }

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.T("display.combo.color_section"), theme.SectionLabel);
            GUILayout.Space(2f);

            bool gradEnabled = cc.GradientEnabled;
            if (ui.ToggleRow(Loc.T("display.combo.gradient"), Loc.T("display.combo.gradient_desc"), ref gradEnabled))
            {
                cc.GradientEnabled = gradEnabled;
            }

            if (cc.GradientEnabled)
            {
                cc.EnsureGradientStops();
                DrawComboGradientPreview(theme, cc);
                GUILayout.Space(6f);

                string focusedCtrl = GUI.GetNameOfFocusedControl();
                if (_editingStopPctIndex >= 0 &&
                    !string.Equals(focusedCtrl, "BA_StopPct_" + _editingStopPctIndex, StringComparison.Ordinal))
                {
                    _editingStopPctIndex = -1;
                    if (SortGradientStopsIfNeeded(cc))
                    {
                        _floatInputBuffers.Clear();
                        ui.ColorPicker.Close();
                    }
                }

                int removeStopIndex = -1;
                bool commitSortNow = false;
                for (int s = 0; s < cc.GradientStops.Count; s++)
                {
                    var stop = cc.GradientStops[s];
                    string pctKey = "cc_stop_pct_" + s;
                    string pctControl = "BA_StopPct_" + s;
                    bool pctFocused = string.Equals(focusedCtrl, pctControl, StringComparison.Ordinal);
                    if (pctFocused)
                    {
                        _editingStopPctIndex = s;
                        if (Event.current != null && Event.current.type == EventType.KeyDown &&
                            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
                        {
                            commitSortNow = true;
                            Event.current.Use();
                        }
                    }

                    if (!_floatInputBuffers.TryGetValue(pctKey, out string pctText) || !pctFocused)
                    {
                        pctText = Mathf.RoundToInt(stop.Percent).ToString();
                        _floatInputBuffers[pctKey] = pctText;
                    }

                    string stopPickerId = "combo_stop_" + s;
                    GUILayout.BeginHorizontal();
                    GUI.SetNextControlName(pctControl);
                    string nextPctText = GUILayout.TextField(pctText, theme.InputField, GUILayout.Width(52f));
                    if (nextPctText != pctText)
                    {
                        _floatInputBuffers[pctKey] = nextPctText;
                        if (float.TryParse(nextPctText, out float parsedPct))
                        {
                            stop.Percent = Mathf.Clamp(parsedPct, 0f, 100f);
                        }
                    }

                    GUILayout.Label("%", theme.InlineLabel, GUILayout.Width(18f));
                    GUILayout.Space(6f);

                    if (ui.ColorSwatch(ParseColor(stop.ColorHex), 18f, clickable: true))
                    {
                        ui.ColorPicker.Toggle(stopPickerId, stop.ColorHex);
                    }
                    GUILayout.Space(6f);

                    string nextStopHex = GUILayout.TextField(stop.ColorHex ?? "#FFFFFF", theme.InputField, GUILayout.Width(86f));
                    if (nextStopHex != stop.ColorHex)
                    {
                        stop.ColorHex = nextStopHex;
                    }

                    GUILayout.Space(6f);
                    GUI.enabled = cc.GradientStops.Count > 2;
                    if (GUILayout.Button("×", theme.SmallButton, GUILayout.MinWidth(28f)))
                    {
                        removeStopIndex = s;
                    }
                    GUI.enabled = true;

                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();

                    string pickedStop = stop.ColorHex;
                    if (ui.ColorPicker.DrawIfOpen(stopPickerId, theme, ref pickedStop))
                    {
                        stop.ColorHex = pickedStop;
                    }
                }

                if (commitSortNow)
                {
                    GUI.FocusControl(null);
                    _editingStopPctIndex = -1;
                    if (SortGradientStopsIfNeeded(cc))
                    {
                        _floatInputBuffers.Clear();
                        ui.ColorPicker.Close();
                    }
                }

                if (removeStopIndex >= 0 && cc.GradientStops.Count > 2)
                {
                    cc.GradientStops.RemoveAt(removeStopIndex);
                    _editingStopPctIndex = -1;
                    _floatInputBuffers.Clear();
                    ui.ColorPicker.Close();
                }

                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                GUI.enabled = cc.GradientStops.Count < ComboCounterSettings.MaxGradientStops;
                if (GUILayout.Button(Loc.T("display.combo.add_stop"), theme.SmallButton))
                {
                    AddComboGradientStop(cc);
                    _floatInputBuffers.Clear();
                    ui.ColorPicker.Close();
                }
                GUI.enabled = true;

                GUILayout.Space(6f);
                if (GUILayout.Button(Loc.T("display.combo.preset_fire_ice"), theme.SmallButton))
                {
                    cc.SetGradientPreset("#FFFFFF", "#58A6FF", "#F06449");
                    _floatInputBuffers.Clear();
                    ui.ColorPicker.Close();
                }
                if (GUILayout.Button(Loc.T("display.combo.preset_gold"), theme.SmallButton))
                {
                    cc.SetGradientPreset("#FFFFFF", "#F5C451", "#FF6B4A");
                    _floatInputBuffers.Clear();
                    ui.ColorPicker.Close();
                }
                if (GUILayout.Button(Loc.T("display.combo.preset_mint"), theme.SmallButton))
                {
                    cc.SetGradientPreset("#E8FFF5", "#4CC38A", "#58A6FF");
                    _floatInputBuffers.Clear();
                    ui.ColorPicker.Close();
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T("display.item.color"), theme.FieldLabel, GUILayout.Width(labelWidth));
                if (ui.ColorSwatch(ParseColor(cc.StartColorHex), 20f, clickable: true))
                {
                    ui.ColorPicker.Toggle("combo_solid", cc.StartColorHex);
                }
                GUILayout.Space(6f);
                string solidHex = GUILayout.TextField(cc.StartColorHex ?? "#FFFFFF", theme.InputField, GUILayout.Width(96f));
                if (solidHex != cc.StartColorHex) cc.StartColorHex = solidHex;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();

                string pickedSolid = cc.StartColorHex;
                if (ui.ColorPicker.DrawIfOpen("combo_solid", theme, ref pickedSolid)) cc.StartColorHex = pickedSolid;
            }

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.T("display.section.layout_style"), theme.SectionLabel);
            GUILayout.Space(2f);

            float offsetX = DrawFloatField(theme, "cc_x", Loc.T("display.item.offset_x"), cc.OffsetX, -960f, 960f, labelWidth);
            if (!Mathf.Approximately(offsetX, cc.OffsetX))
            {
                cc.OffsetX = offsetX;
                _viewsDirty = true;
            }

            float offsetY = DrawFloatField(theme, "cc_y", Loc.T("display.item.offset_y"), cc.OffsetY, -540f, 40f, labelWidth);
            if (!Mathf.Approximately(offsetY, cc.OffsetY))
            {
                cc.OffsetY = offsetY;
                _viewsDirty = true;
            }

            int newSize = DrawFontSizeSlider(theme, Loc.T("display.item.font_size"), cc.FontSize, 14, 128, labelWidth);
            if (newSize != cc.FontSize)
            {
                cc.FontSize = newSize;
                _viewsDirty = true;
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.outline"), theme.FieldLabel, GUILayout.Width(labelWidth));
            bool outline = ui.Pill(cc.Outline);
            if (outline != cc.Outline)
            {
                cc.Outline = outline;
                _viewsDirty = true;
            }

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.item.shadow"), theme.FieldLabel, GUILayout.ExpandWidth(false));
            bool shadow = ui.Pill(cc.Shadow);
            if (shadow != cc.Shadow)
            {
                cc.Shadow = shadow;
                _viewsDirty = true;
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button(Loc.T("common.default"), theme.Button))
            {
                cc.ResetDefaults();
                _floatInputBuffers.Clear();
                ui.ColorPicker.Close();
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();
        }

        private static bool SortGradientStopsIfNeeded(ComboCounterSettings cc)
        {
            if (cc == null || cc.GradientStops == null || cc.GradientStops.Count < 2)
            {
                return false;
            }

            bool outOfOrder = false;
            for (int i = 1; i < cc.GradientStops.Count; i++)
            {
                if (cc.GradientStops[i].Percent < cc.GradientStops[i - 1].Percent)
                {
                    outOfOrder = true;
                    break;
                }
            }

            if (!outOfOrder)
            {
                return false;
            }

            cc.GradientStops.Sort((a, b) => a.Percent.CompareTo(b.Percent));
            return true;
        }

        private static void AddComboGradientStop(ComboCounterSettings cc)
        {
            cc.EnsureGradientStops();
            var sorted = new List<float>(cc.GradientStops.Count);
            for (int i = 0; i < cc.GradientStops.Count; i++)
            {
                sorted.Add(Mathf.Clamp(cc.GradientStops[i].Percent, 0f, 100f));
            }
            sorted.Sort();

            // 기존 구간 중 가장 넓은 간격의 중앙에 새 정지점을 추가합니다.
            float bestMid = 50f;
            float bestGap = -1f;

            if (sorted[0] > 0f && sorted[0] > bestGap)
            {
                bestGap = sorted[0];
                bestMid = sorted[0] * 0.5f;
            }

            for (int i = 0; i < sorted.Count - 1; i++)
            {
                float gap = sorted[i + 1] - sorted[i];
                if (gap > bestGap)
                {
                    bestGap = gap;
                    bestMid = (sorted[i] + sorted[i + 1]) * 0.5f;
                }
            }

            float tailGap = 100f - sorted[sorted.Count - 1];
            if (tailGap > bestGap)
            {
                bestMid = sorted[sorted.Count - 1] + tailGap * 0.5f;
            }

            float roundedPct = Mathf.Round(bestMid);
            Color sampled = ComboCounterView.EvaluateGradientColor(cc, roundedPct * 0.01f);
            string hex = "#" + ColorUtility.ToHtmlStringRGB(sampled);
            cc.GradientStops.Add(new ComboGradientStop(roundedPct, hex));
            cc.GradientStops.Sort((a, b) => a.Percent.CompareTo(b.Percent));
        }

        private void DrawProgressBarTab(SettingsWindow ui, SettingsTheme theme)
        {
            var pb = Settings.ProgressBar;
            float labelWidth = GetLabelWidth();

            bool enabled = pb.Enabled;
            if (ui.ToggleRow(Loc.T("display.pbar.enabled"), Loc.T("display.pbar.enabled_desc"), ref enabled))
            {
                pb.Enabled = enabled;
                _viewsDirty = true;
            }

            GUILayout.Space(2f);
            GUILayout.BeginHorizontal();
            GUI.enabled = OverlayRoot != null && pb.Enabled && !pb.FullWidth;
            if (GUILayout.Button(
                _editor.IsEditing ? Loc.T("display.edit_pos_close") : Loc.T("display.edit_pos_open"),
                theme.ButtonOn))
            {
                ToggleLayoutEditor();
            }
            GUI.enabled = true;
            if (pb.FullWidth)
            {
                GUILayout.Space(8f);
                GUILayout.Label(Loc.T("display.pbar.edit_hint_fullwidth"), theme.InlineLabel);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            ui.BeginRow(Loc.T("display.pbar.mode"), Loc.T("display.pbar.mode_desc"));
            if (GUILayout.Button(Loc.T("display.pbar.mode_tile"), pb.Mode == ProgressBarMode.Tile ? theme.SegOn : theme.SegOff))
            {
                pb.Mode = ProgressBarMode.Tile;
            }
            if (GUILayout.Button(Loc.T("display.pbar.mode_time"), pb.Mode == ProgressBarMode.SongTime ? theme.SegOn : theme.SegOff))
            {
                pb.Mode = ProgressBarMode.SongTime;
            }
            ui.EndRow();

            ui.BeginRow(Loc.T("display.pbar.position"), Loc.T("display.pbar.position_desc"));
            if (GUILayout.Button(Loc.T("display.pbar.pos_top"), pb.Position == ProgressBarPosition.Top ? theme.SegOn : theme.SegOff))
            {
                if (pb.Position != ProgressBarPosition.Top)
                {
                    pb.Position = ProgressBarPosition.Top;
                    pb.OffsetY = Mathf.Min(0f, -pb.OffsetY);
                    _floatInputBuffers.Clear();
                    _viewsDirty = true;
                }
            }
            if (GUILayout.Button(Loc.T("display.pbar.pos_bottom"), pb.Position == ProgressBarPosition.Bottom ? theme.SegOn : theme.SegOff))
            {
                if (pb.Position != ProgressBarPosition.Bottom)
                {
                    pb.Position = ProgressBarPosition.Bottom;
                    pb.OffsetY = Mathf.Max(0f, -pb.OffsetY);
                    _floatInputBuffers.Clear();
                    _viewsDirty = true;
                }
            }
            ui.EndRow();

            bool fullWidth = pb.FullWidth;
            if (ui.ToggleRow(Loc.T("display.pbar.full_width"), Loc.T("display.pbar.full_width_desc"), ref fullWidth))
            {
                pb.FullWidth = fullWidth;
                _viewsDirty = true;
            }

            bool showPct = pb.ShowPercentText;
            if (ui.ToggleRow(Loc.T("display.pbar.show_percent"), Loc.T("display.pbar.show_percent_desc"), ref showPct))
            {
                pb.ShowPercentText = showPct;
                _viewsDirty = true;
            }

            bool showCp = pb.ShowCheckpointMarkers;
            if (ui.ToggleRow(Loc.T("display.pbar.show_checkpoints"), Loc.T("display.pbar.show_checkpoints_desc"), ref showCp))
            {
                pb.ShowCheckpointMarkers = showCp;
            }

            bool showBest = pb.ShowBestMarker;
            if (ui.ToggleRow(Loc.T("display.pbar.show_best"), Loc.T("display.pbar.show_best_desc"), ref showBest))
            {
                pb.ShowBestMarker = showBest;
            }

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.T("display.combo.color_section"), theme.SectionLabel);
            GUILayout.Space(2f);

            bool gradEnabled = pb.GradientEnabled;
            if (ui.ToggleRow(Loc.T("display.pbar.gradient"), Loc.T("display.pbar.gradient_desc"), ref gradEnabled))
            {
                pb.GradientEnabled = gradEnabled;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.pbar.fill_color"), theme.FieldLabel, GUILayout.Width(labelWidth));
            if (ui.ColorSwatch(ParseColor(pb.FillColorHex), 18f, clickable: true))
            {
                ui.ColorPicker.Toggle("pbar_fill", pb.FillColorHex);
            }
            GUILayout.Space(6f);
            string fillHex = GUILayout.TextField(pb.FillColorHex ?? "#58A6FF", theme.InputField, GUILayout.Width(84f));
            if (fillHex != pb.FillColorHex) pb.FillColorHex = fillHex;

            if (pb.GradientEnabled)
            {
                GUILayout.Space(8f);
                GUILayout.Label("→", theme.InlineLabel, GUILayout.ExpandWidth(false));
                GUILayout.Space(8f);
                if (ui.ColorSwatch(ParseColor(pb.EndColorHex), 18f, clickable: true))
                {
                    ui.ColorPicker.Toggle("pbar_end", pb.EndColorHex);
                }
                GUILayout.Space(6f);
                string endHex = GUILayout.TextField(pb.EndColorHex ?? "#F06449", theme.InputField, GUILayout.Width(84f));
                if (endHex != pb.EndColorHex) pb.EndColorHex = endHex;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            string pickedFill = pb.FillColorHex;
            if (ui.ColorPicker.DrawIfOpen("pbar_fill", theme, ref pickedFill)) pb.FillColorHex = pickedFill;
            string pickedEnd = pb.EndColorHex;
            if (ui.ColorPicker.DrawIfOpen("pbar_end", theme, ref pickedEnd)) pb.EndColorHex = pickedEnd;

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.pbar.bg_color"), theme.FieldLabel, GUILayout.Width(labelWidth));
            if (ui.ColorSwatch(ParseColor(pb.BackgroundColorHex), 18f, clickable: true))
            {
                ui.ColorPicker.Toggle("pbar_bg", pb.BackgroundColorHex);
            }
            GUILayout.Space(6f);
            string bgHex = GUILayout.TextField(pb.BackgroundColorHex ?? "#14161D", theme.InputField, GUILayout.Width(84f));
            if (bgHex != pb.BackgroundColorHex) pb.BackgroundColorHex = bgHex;

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.pbar.bg_alpha"), theme.InlineLabel, GUILayout.ExpandWidth(false));
            GUILayout.Space(6f);
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            float nextAlpha = GUILayout.HorizontalSlider(Mathf.Clamp01(pb.BackgroundAlpha), 0f, 1f, GUILayout.Width(100f));
            GUILayout.EndVertical();
            GUILayout.Label(Mathf.RoundToInt(nextAlpha * 100f) + "%", theme.Value, GUILayout.Width(42f));
            if (!Mathf.Approximately(nextAlpha, pb.BackgroundAlpha))
            {
                pb.BackgroundAlpha = nextAlpha;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            string pickedBg = pb.BackgroundColorHex;
            if (ui.ColorPicker.DrawIfOpen("pbar_bg", theme, ref pickedBg)) pb.BackgroundColorHex = pickedBg;

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.pbar.marker_colors"), theme.FieldLabel, GUILayout.Width(labelWidth));
            GUILayout.Label(Loc.T("display.pbar.cp_short"), theme.InlineLabel, GUILayout.ExpandWidth(false));
            GUILayout.Space(4f);
            if (ui.ColorSwatch(ParseColor(pb.CheckpointColorHex), 18f, clickable: true))
            {
                ui.ColorPicker.Toggle("pbar_cp", pb.CheckpointColorHex);
            }
            GUILayout.Space(4f);
            string cpHex = GUILayout.TextField(pb.CheckpointColorHex ?? "#7CE8FF", theme.InputField, GUILayout.Width(80f));
            if (cpHex != pb.CheckpointColorHex) pb.CheckpointColorHex = cpHex;

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.pbar.best_short"), theme.InlineLabel, GUILayout.ExpandWidth(false));
            GUILayout.Space(4f);
            if (ui.ColorSwatch(ParseColor(pb.BestPinColorHex), 18f, clickable: true))
            {
                ui.ColorPicker.Toggle("pbar_best", pb.BestPinColorHex);
            }
            GUILayout.Space(4f);
            string bestHex = GUILayout.TextField(pb.BestPinColorHex ?? "#F5C451", theme.InputField, GUILayout.Width(80f));
            if (bestHex != pb.BestPinColorHex) pb.BestPinColorHex = bestHex;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            string pickedCp = pb.CheckpointColorHex;
            if (ui.ColorPicker.DrawIfOpen("pbar_cp", theme, ref pickedCp)) pb.CheckpointColorHex = pickedCp;
            string pickedBest = pb.BestPinColorHex;
            if (ui.ColorPicker.DrawIfOpen("pbar_best", theme, ref pickedBest)) pb.BestPinColorHex = pickedBest;

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
            GUILayout.Label(Loc.T("display.section.layout_style"), theme.SectionLabel);
            GUILayout.Space(2f);

            float nextHeight = DrawFloatField(theme, "pb_h", Loc.T("display.pbar.height"), pb.Height, 2f, 24f, labelWidth);
            if (!Mathf.Approximately(nextHeight, pb.Height))
            {
                pb.Height = Mathf.Clamp(nextHeight, 2f, 24f);
                _viewsDirty = true;
            }

            if (!pb.FullWidth)
            {
                float nextWidth = DrawFloatField(theme, "pb_w", Loc.T("display.pbar.width"), pb.Width, 160f, 1920f, labelWidth);
                if (!Mathf.Approximately(nextWidth, pb.Width))
                {
                    pb.Width = Mathf.Clamp(nextWidth, 160f, 1920f);
                    _viewsDirty = true;
                }

                float nextX = DrawFloatField(theme, "pb_x", Loc.T("display.item.offset_x"), pb.OffsetX, -960f, 960f, labelWidth);
                if (!Mathf.Approximately(nextX, pb.OffsetX))
                {
                    pb.OffsetX = nextX;
                    _viewsDirty = true;
                }
            }

            bool isBottomPos = pb.Position == ProgressBarPosition.Bottom;
            float yMin = isBottomPos ? 0f : -540f;
            float yMax = isBottomPos ? 540f : 0f;
            float nextY = DrawFloatField(theme, "pb_y", Loc.T("display.item.offset_y"), pb.OffsetY, yMin, yMax, labelWidth);
            if (!Mathf.Approximately(nextY, pb.OffsetY))
            {
                pb.OffsetY = Mathf.Clamp(nextY, yMin, yMax);
                _viewsDirty = true;
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("common.default"), theme.Button))
            {
                pb.ResetDefaults();
                _floatInputBuffers.Clear();
                ui.ColorPicker.Close();
                _viewsDirty = true;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawComboGradientPreview(SettingsTheme theme, ComboCounterSettings cc)
        {
            var sb = new System.Text.StringBuilder(96);
            if (cc.GradientStops != null)
            {
                for (int i = 0; i < cc.GradientStops.Count; i++)
                {
                    var st = cc.GradientStops[i];
                    sb.Append(Mathf.RoundToInt(st.Percent * 10f)).Append(':').Append(st.ColorHex ?? string.Empty).Append('|');
                }
            }

            string key = sb.ToString();
            if (_comboGradientTex == null || _comboGradientCacheKey != key)
            {
                ReleaseComboGradientTexture();
                _comboGradientCacheKey = key;
                const int width = 128;
                _comboGradientTex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };

                var pixels = new Color32[width];
                for (int x = 0; x < width; x++)
                {
                    float t = x / (float)(width - 1);
                    pixels[x] = ComboCounterView.EvaluateGradientColor(cc, t);
                }

                _comboGradientTex.SetPixels32(pixels);
                _comboGradientTex.Apply(false, true);
            }

            Rect barRect = GUILayoutUtility.GetRect(120f, 12f, GUILayout.ExpandWidth(true), GUILayout.Height(12f));
            GUI.DrawTexture(barRect, _comboGradientTex, ScaleMode.StretchToFill);

            GUILayout.BeginHorizontal();
            GUILayout.Label("0%", theme.RowDesc);
            GUILayout.FlexibleSpace();
            GUILayout.Label("50%", theme.RowDesc);
            GUILayout.FlexibleSpace();
            GUILayout.Label("100%", theme.RowDesc);
            GUILayout.EndHorizontal();
        }

        private void ReleaseComboGradientTexture()
        {
            if (_comboGradientTex != null)
            {
                UnityEngine.Object.Destroy(_comboGradientTex);
                _comboGradientTex = null;
                _comboGradientCacheKey = null;
            }
        }

        private void DrawJudgementToggleSlots(SettingsTheme theme, JudgementCounterSettings jc, int[] slots)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < slots.Length; i++)
            {
                int slotIdx = slots[i];
                bool visible = jc.IsSlotVisible(slotIdx);
                string label = Loc.T(JudgementCounterView.GetSlotLabelKey(slotIdx, jc.ShowXPerfect));
                if (GUILayout.Button(label, visible ? theme.SegOn : theme.SegOff, GUILayout.ExpandWidth(true)))
                {
                    jc.SetSlotVisible(slotIdx, !visible);
                    _viewsDirty = true;
                }

                if (i + 1 < slots.Length)
                {
                    GUILayout.Space(4f);
                }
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
                ui.BeginRow(item.Name ?? string.Empty, item.Template, dimmed: !item.Enabled);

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
                    DrawItemEditor(ui, theme, item, i);
                    GUILayout.EndVertical();
                }

                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();

            if (removeIndex >= 0)
            {
                Settings.Items.RemoveAt(removeIndex);
                _expandedIndices.Clear();
                _expandedRuleIndices.Clear();
                _openRuleMetricKey = null;
                _openRuleTargetKey = null;
                _floatInputBuffers.Clear();
                _viewsDirty = true;
            }
            else if (moveFrom >= 0 && moveTo >= 0)
            {
                var moved = Settings.Items[moveFrom];
                Settings.Items[moveFrom] = Settings.Items[moveTo];
                Settings.Items[moveTo] = moved;
                _expandedIndices.Clear();
                _expandedRuleIndices.Clear();
                _openRuleMetricKey = null;
                _openRuleTargetKey = null;
                _floatInputBuffers.Clear();
                _viewsDirty = true;
            }
        }

        private void DrawItemEditor(SettingsWindow ui, SettingsTheme theme, DisplayItem item, int index)
        {
            float labelWidth = GetLabelWidth();

            string name = DrawTextField(theme, Loc.T("display.item.name"), item.Name, labelWidth);
            if (name != item.Name)
            {
                item.Name = name;
            }

            string tplControlName = "BA_ItemTpl_" + index;
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.template"), theme.FieldLabel, GUILayout.Width(labelWidth));
            GUI.SetNextControlName(tplControlName);
            string template = GUILayout.TextField(item.Template ?? string.Empty, theme.InputField);
            GUILayout.EndHorizontal();
            if (template != item.Template)
            {
                item.Template = template;
            }

            // 텍스트 필드에 포커스가 있을 때 선택 구간을 기록해 색상 버튼 클릭 시 해당 글자만 감싸줍니다.
            if (string.Equals(GUI.GetNameOfFocusedControl(), tplControlName, StringComparison.Ordinal))
            {
                var editor = GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) as TextEditor;
                if (editor != null)
                {
                    _lastTemplateItemIndex = index;
                    _lastTemplateSelStart = Math.Min(editor.cursorIndex, editor.selectIndex);
                    _lastTemplateSelEnd = Math.Max(editor.cursorIndex, editor.selectIndex);
                }
            }

            // 특정 글씨만 색상을 입히는 부분 색상 도구
            string partialPickerId = $"item_{index}_partial";
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.partial_color"), theme.InlineLabel, GUILayout.Width(labelWidth));
            for (int c = 0; c < PartialColorSwatches.Length; c++)
            {
                string swatchHex = PartialColorSwatches[c];
                if (ui.ColorSwatch(ParseColor(swatchHex), 18f, clickable: true))
                {
                    _partialColorHex = swatchHex;
                    ApplyPartialColorToItem(item, index, swatchHex);
                }
                GUILayout.Space(4f);
            }

            GUILayout.Space(4f);
            if (ui.ColorSwatch(ParseColor(_partialColorHex), 18f, clickable: true))
            {
                ui.ColorPicker.Toggle(partialPickerId, _partialColorHex);
            }
            GUILayout.Space(6f);
            string nextPartialHex = GUILayout.TextField(_partialColorHex ?? "#58A6FF", theme.InputField, GUILayout.Width(76f));
            if (nextPartialHex != _partialColorHex)
            {
                _partialColorHex = nextPartialHex;
            }

            if (GUILayout.Button(Loc.T("display.item.apply_color"), theme.SmallButton))
            {
                if (ColorUtility.TryParseHtmlString(_partialColorHex, out _))
                {
                    ApplyPartialColorToItem(item, index, _partialColorHex.Trim());
                }
            }

            if (GUILayout.Button(Loc.T("display.item.clear_color"), theme.SmallButton))
            {
                item.Template = DisplayDataProvider.StripColorTags(item.Template);
                GUI.FocusControl(null);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            ui.ColorPicker.DrawIfOpen(partialPickerId, theme, ref _partialColorHex);

            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.anchor"), theme.FieldLabel, GUILayout.Width(labelWidth));
            int anchorIdx = FindAnchorIndex(item.Anchor);
            if (GUILayout.Button(Loc.T(Anchors[anchorIdx].LabelKey), theme.Button, GUILayout.MinWidth(112f)))
            {
                item.Anchor = Anchors[(anchorIdx + 1) % Anchors.Length].Anchor;
                _viewsDirty = true;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            float offsetX = DrawFloatField(theme, $"item_{index}_x", Loc.T("display.item.offset_x"), item.OffsetX, -960f, 960f, labelWidth);
            if (!Mathf.Approximately(offsetX, item.OffsetX))
            {
                item.OffsetX = offsetX;
                _viewsDirty = true;
            }

            float offsetY = DrawFloatField(theme, $"item_{index}_y", Loc.T("display.item.offset_y"), item.OffsetY, -540f, 540f, labelWidth);
            if (!Mathf.Approximately(offsetY, item.OffsetY))
            {
                item.OffsetY = offsetY;
                _viewsDirty = true;
            }

            int newSize = DrawFontSizeSlider(theme, Loc.T("display.item.font_size"), item.FontSize, 10, 96, labelWidth);
            if (newSize != item.FontSize)
            {
                item.FontSize = newSize;
                _viewsDirty = true;
            }

            string itemColorPickerId = $"item_{index}_color";
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.item.color"), theme.FieldLabel, GUILayout.Width(labelWidth));
            if (ui.ColorSwatch(ParseColor(item.ColorHex), 20f, clickable: true))
            {
                ui.ColorPicker.Toggle(itemColorPickerId, item.ColorHex);
            }
            GUILayout.Space(6f);
            string hex = GUILayout.TextField(item.ColorHex ?? "#FFFFFF", theme.InputField, GUILayout.Width(96f));
            if (hex != item.ColorHex)
            {
                item.ColorHex = hex;
                _viewsDirty = true;
            }

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.item.outline"), theme.FieldLabel, GUILayout.ExpandWidth(false));
            bool outline = ui.Pill(item.Outline);
            if (outline != item.Outline)
            {
                item.Outline = outline;
                _viewsDirty = true;
            }

            GUILayout.Space(12f);
            GUILayout.Label(Loc.T("display.item.shadow"), theme.FieldLabel, GUILayout.ExpandWidth(false));
            bool shadow = ui.Pill(item.Shadow);
            if (shadow != item.Shadow)
            {
                item.Shadow = shadow;
                _viewsDirty = true;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            string pickedItemHex = item.ColorHex;
            if (ui.ColorPicker.DrawIfOpen(itemColorPickerId, theme, ref pickedItemHex))
            {
                item.ColorHex = pickedItemHex;
                _viewsDirty = true;
            }

            GUILayout.Space(6f);
            DrawColorRulesSection(ui, theme, item, index, labelWidth);
        }

        private void DrawColorRulesSection(SettingsWindow ui, SettingsTheme theme, DisplayItem item, int itemIndex, float labelWidth)
        {
            if (item.ColorRules == null)
            {
                item.ColorRules = new List<DisplayColorRule>();
            }

            var rules = item.ColorRules;
            bool expanded = _expandedRuleIndices.Contains(itemIndex);
            string btnLabel = rules.Count > 0
                ? Loc.F("display.rule.toggle_count", rules.Count) + (expanded ? " ∧" : " ∨")
                : Loc.T("display.rule.toggle") + (expanded ? " ∧" : " ∨");

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.rule.label"), theme.FieldLabel, GUILayout.Width(labelWidth));
            if (GUILayout.Button(btnLabel, expanded || rules.Count > 0 ? theme.SegOn : theme.Button))
            {
                if (expanded) _expandedRuleIndices.Remove(itemIndex);
                else _expandedRuleIndices.Add(itemIndex);
            }
            GUILayout.Space(8f);
            GUILayout.Label(Loc.T("display.rule.hint"), theme.InlineLabel);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!expanded)
            {
                return;
            }

            GUILayout.Space(4f);
            GUILayout.BeginVertical(theme.ItemCard);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("display.rule.add"), theme.SmallButton))
            {
                rules.Add(CreateDefaultRuleForTemplate(item.Template));
                _floatInputBuffers.Clear();
            }
            GUILayout.Space(4f);
            if (GUILayout.Button(Loc.T("display.rule.auto_preset"), theme.SmallButton))
            {
                ApplyRecommendedRulesForTemplate(item.Template, rules);
                _floatInputBuffers.Clear();
                _openRuleMetricKey = null;
                _openRuleTargetKey = null;
                ui.ColorPicker.Close();
            }
            GUILayout.FlexibleSpace();
            if (rules.Count > 0 && GUILayout.Button(Loc.T("display.rule.clear_all"), theme.SmallButton))
            {
                rules.Clear();
                _floatInputBuffers.Clear();
                _openRuleMetricKey = null;
                _openRuleTargetKey = null;
                ui.ColorPicker.Close();
            }
            GUILayout.EndHorizontal();

            if (rules.Count == 0)
            {
                GUILayout.Space(4f);
                GUILayout.Label(Loc.T("display.rule.empty"), theme.RowDesc);
                GUILayout.EndVertical();
                return;
            }

            GUILayout.Space(4f);

            int removeIdx = -1;
            int moveFrom = -1;
            int moveTo = -1;

            for (int r = 0; r < rules.Count; r++)
            {
                var rule = rules[r];
                string metricKey = $"{itemIndex}_{r}";
                string pickerId = $"item_{itemIndex}_rule_{r}";
                bool isEvent = DisplayColorRule.IsEventMetric(rule.Metric);
                bool metricOpen = string.Equals(_openRuleMetricKey, metricKey, StringComparison.Ordinal);
                bool targetOpen = string.Equals(_openRuleTargetKey, metricKey, StringComparison.Ordinal);

                GUILayout.BeginHorizontal();

                if (GUILayout.Button(GetConditionMetricLabel(rule.Metric), metricOpen ? theme.SegOn : theme.SmallButton, GUILayout.Width(108f)))
                {
                    _openRuleMetricKey = metricOpen ? null : metricKey;
                    _openRuleTargetKey = null;
                }

                if (!isEvent)
                {
                    GUILayout.Space(4f);
                    if (GUILayout.Button(GetConditionOpSymbol(rule.Operator), theme.SmallButton, GUILayout.Width(32f)))
                    {
                        rule.Operator = (DisplayConditionOp)(((int)rule.Operator + 1) % 5);
                    }

                    GUILayout.Space(4f);
                    string thKey = $"rule_th_{itemIndex}_{r}";
                    string thCtrl = $"BA_RuleTh_{itemIndex}_{r}";
                    bool thFocused = string.Equals(GUI.GetNameOfFocusedControl(), thCtrl, StringComparison.Ordinal);
                    if (!_floatInputBuffers.TryGetValue(thKey, out string thText) || !thFocused)
                    {
                        thText = rule.Threshold.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                        _floatInputBuffers[thKey] = thText;
                    }

                    GUI.SetNextControlName(thCtrl);
                    string nextTh = GUILayout.TextField(thText, theme.InputField, GUILayout.Width(58f));
                    if (nextTh != thText)
                    {
                        _floatInputBuffers[thKey] = nextTh;
                        if (float.TryParse(nextTh, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedTh))
                        {
                            rule.Threshold = parsedTh;
                        }
                    }
                }

                GUILayout.Space(4f);
                string targetLabel = string.IsNullOrEmpty(rule.TargetText)
                    ? Loc.T("display.rule.target_all")
                    : TrimTargetLabel(rule.TargetText);
                if (GUILayout.Button(targetLabel, targetOpen || !string.IsNullOrEmpty(rule.TargetText) ? theme.SegOn : theme.SmallButton, GUILayout.MaxWidth(96f)))
                {
                    _openRuleTargetKey = targetOpen ? null : metricKey;
                    _openRuleMetricKey = null;
                }

                GUILayout.Space(6f);
                if (ui.ColorSwatch(ParseColor(rule.ColorHex), 18f, clickable: true))
                {
                    ui.ColorPicker.Toggle(pickerId, rule.ColorHex);
                }
                GUILayout.Space(4f);

                string nextRuleHex = GUILayout.TextField(rule.ColorHex ?? "#FFFFFF", theme.InputField, GUILayout.Width(76f));
                if (nextRuleHex != rule.ColorHex)
                {
                    rule.ColorHex = nextRuleHex;
                }

                GUILayout.FlexibleSpace();

                GUI.enabled = r > 0;
                if (GUILayout.Button("↑", theme.SmallButton, GUILayout.MinWidth(26f)))
                {
                    moveFrom = r;
                    moveTo = r - 1;
                }
                GUI.enabled = r < rules.Count - 1;
                if (GUILayout.Button("↓", theme.SmallButton, GUILayout.MinWidth(26f)))
                {
                    moveFrom = r;
                    moveTo = r + 1;
                }
                GUI.enabled = true;

                if (GUILayout.Button("×", theme.SmallButton, GUILayout.MinWidth(26f)))
                {
                    removeIdx = r;
                }

                GUILayout.EndHorizontal();

                if (metricOpen)
                {
                    DrawRuleMetricPickerGrid(theme, rule);
                }

                if (targetOpen)
                {
                    DrawRuleTargetPicker(theme, item.Template, rule);
                }

                string pickedRuleHex = rule.ColorHex;
                if (ui.ColorPicker.DrawIfOpen(pickerId, theme, ref pickedRuleHex))
                {
                    rule.ColorHex = pickedRuleHex;
                }
            }

            if (removeIdx >= 0)
            {
                rules.RemoveAt(removeIdx);
                _floatInputBuffers.Clear();
                _openRuleMetricKey = null;
                _openRuleTargetKey = null;
                ui.ColorPicker.Close();
            }
            else if (moveFrom >= 0 && moveTo >= 0)
            {
                var moved = rules[moveFrom];
                rules[moveFrom] = rules[moveTo];
                rules[moveTo] = moved;
                _floatInputBuffers.Clear();
                _openRuleMetricKey = null;
                _openRuleTargetKey = null;
                ui.ColorPicker.Close();
            }

            GUILayout.EndVertical();
        }

        private void DrawRuleTargetPicker(SettingsTheme theme, string template, DisplayColorRule rule)
        {
            var candidates = ExtractTargetCandidates(template);

            GUILayout.BeginVertical(theme.ListContainer);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.rule.target_label"), theme.InlineLabel, GUILayout.ExpandWidth(false));
            GUILayout.Space(6f);

            bool isAll = string.IsNullOrEmpty(rule.TargetText);
            if (GUILayout.Button(Loc.T("display.rule.target_all"), isAll ? theme.SegOn : theme.SmallButton))
            {
                rule.TargetText = string.Empty;
                _openRuleTargetKey = null;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                string cand = candidates[i];
                bool selected = string.Equals(rule.TargetText, cand, StringComparison.Ordinal);
                GUILayout.Space(4f);
                if (GUILayout.Button(cand, selected ? theme.SegOn : theme.SmallButton))
                {
                    rule.TargetText = cand;
                    _openRuleTargetKey = null;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("display.rule.target_custom"), theme.InlineLabel, GUILayout.ExpandWidth(false));
            GUILayout.Space(6f);
            string nextTarget = GUILayout.TextField(rule.TargetText ?? string.Empty, theme.InputField, GUILayout.ExpandWidth(true));
            if (nextTarget != rule.TargetText)
            {
                rule.TargetText = nextTarget;
            }
            GUILayout.Space(4f);
            if (GUILayout.Button(Loc.T("common.close"), theme.SmallButton))
            {
                _openRuleTargetKey = null;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        internal static List<string> ExtractTargetCandidates(string template)
        {
            var result = new List<string>(8);
            string clean = DisplayDataProvider.StripColorTags(template);
            if (string.IsNullOrWhiteSpace(clean))
            {
                return result;
            }

            string[] parts = clean.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length && result.Count < 8; i++)
            {
                string part = parts[i].Trim();
                if (part.Length == 0 || (part.Length == 1 && !char.IsLetterOrDigit(part[0])))
                {
                    continue;
                }

                if (!result.Contains(part))
                {
                    result.Add(part);
                }
            }

            return result;
        }

        private static string TrimTargetLabel(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= 11)
            {
                return text;
            }

            return text.Substring(0, 10) + "…";
        }

        private void DrawRuleMetricPickerGrid(SettingsTheme theme, DisplayColorRule rule)
        {
            const int cols = 4;
            GUILayout.BeginVertical(theme.ListContainer);
            for (int i = 0; i < AllConditionMetrics.Length; i += cols)
            {
                GUILayout.BeginHorizontal();
                for (int c = 0; c < cols; c++)
                {
                    int idx = i + c;
                    if (idx < AllConditionMetrics.Length)
                    {
                        var m = AllConditionMetrics[idx];
                        bool selected = rule.Metric == m;
                        if (GUILayout.Button(GetConditionMetricLabel(m), selected ? theme.SegOn : theme.SmallButton, GUILayout.ExpandWidth(true)))
                        {
                            rule.Metric = m;
                            if (!DisplayColorRule.IsEventMetric(m))
                            {
                                rule.Threshold = GetDefaultThresholdForMetric(m);
                            }
                            _floatInputBuffers.Clear();
                            _openRuleMetricKey = null;
                        }
                    }
                    else
                    {
                        GUILayout.FlexibleSpace();
                    }

                    if (c + 1 < cols) GUILayout.Space(4f);
                }
                GUILayout.EndHorizontal();
                if (i + cols < AllConditionMetrics.Length) GUILayout.Space(4f);
            }
            GUILayout.EndVertical();
        }

        private static string GetConditionMetricLabel(DisplayConditionMetric metric)
        {
            switch (metric)
            {
                case DisplayConditionMetric.Accuracy: return Loc.T("display.rule.m.acc");
                case DisplayConditionMetric.XAccuracy: return Loc.T("display.rule.m.xacc");
                case DisplayConditionMetric.Progress: return Loc.T("display.rule.m.progress");
                case DisplayConditionMetric.Kps: return Loc.T("display.rule.m.kps");
                case DisplayConditionMetric.Tps: return Loc.T("display.rule.m.tps");
                case DisplayConditionMetric.CurrentBpm: return Loc.T("display.rule.m.cbpm");
                case DisplayConditionMetric.TileBpm: return Loc.T("display.rule.m.tbpm");
                case DisplayConditionMetric.Fps: return Loc.T("display.rule.m.fps");
                case DisplayConditionMetric.Combo: return Loc.T("display.rule.m.combo");
                case DisplayConditionMetric.RemainingTiles: return Loc.T("display.rule.m.remain");
                case DisplayConditionMetric.NewBest: return Loc.T("display.rule.m.new_best");
                case DisplayConditionMetric.Failed: return Loc.T("display.rule.m.failed");
                case DisplayConditionMetric.Cleared: return Loc.T("display.rule.m.cleared");
                default: return metric.ToString();
            }
        }

        private static string GetConditionOpSymbol(DisplayConditionOp op)
        {
            switch (op)
            {
                case DisplayConditionOp.GreaterOrEqual: return "≥";
                case DisplayConditionOp.Greater: return ">";
                case DisplayConditionOp.Equal: return "=";
                case DisplayConditionOp.LessOrEqual: return "≤";
                case DisplayConditionOp.Less: return "<";
                default: return "≥";
            }
        }

        private static float GetDefaultThresholdForMetric(DisplayConditionMetric metric)
        {
            switch (metric)
            {
                case DisplayConditionMetric.Accuracy:
                case DisplayConditionMetric.XAccuracy: return 99f;
                case DisplayConditionMetric.Progress: return 90f;
                case DisplayConditionMetric.Kps: return 15f;
                case DisplayConditionMetric.Tps: return 10f;
                case DisplayConditionMetric.CurrentBpm:
                case DisplayConditionMetric.TileBpm: return 300f;
                case DisplayConditionMetric.Fps: return 60f;
                case DisplayConditionMetric.Combo: return 100f;
                case DisplayConditionMetric.RemainingTiles: return 20f;
                default: return 0f;
            }
        }

        private static DisplayColorRule CreateDefaultRuleForTemplate(string template)
        {
            string t = (template ?? string.Empty).ToLowerInvariant();
            if (t.Contains("{xacc")) return new DisplayColorRule(DisplayConditionMetric.XAccuracy, DisplayConditionOp.GreaterOrEqual, 99f, "#4EF2FF");
            if (t.Contains("{acc")) return new DisplayColorRule(DisplayConditionMetric.Accuracy, DisplayConditionOp.GreaterOrEqual, 99f, "#4CC38A");
            if (t.Contains("{kps")) return new DisplayColorRule(DisplayConditionMetric.Kps, DisplayConditionOp.GreaterOrEqual, 15f, "#F5C451");
            if (t.Contains("{tps")) return new DisplayColorRule(DisplayConditionMetric.Tps, DisplayConditionOp.GreaterOrEqual, 10f, "#F5C451");
            if (t.Contains("{cbpm")) return new DisplayColorRule(DisplayConditionMetric.CurrentBpm, DisplayConditionOp.GreaterOrEqual, 300f, "#F06449");
            if (t.Contains("{tbpm") || t.Contains("{tilebpm")) return new DisplayColorRule(DisplayConditionMetric.TileBpm, DisplayConditionOp.GreaterOrEqual, 300f, "#F06449");
            if (t.Contains("{fps")) return new DisplayColorRule(DisplayConditionMetric.Fps, DisplayConditionOp.Less, 60f, "#F06449");
            if (t.Contains("{progress") || t.Contains("{best")) return new DisplayColorRule(DisplayConditionMetric.NewBest, DisplayConditionOp.GreaterOrEqual, 0f, "#F5C451");
            if (t.Contains("{combo")) return new DisplayColorRule(DisplayConditionMetric.Combo, DisplayConditionOp.GreaterOrEqual, 100f, "#58A6FF");
            return new DisplayColorRule(DisplayConditionMetric.Accuracy, DisplayConditionOp.GreaterOrEqual, 99f, "#4CC38A");
        }

        internal static void ApplyRecommendedRulesForTemplate(string template, List<DisplayColorRule> rules)
        {
            rules.Clear();
            string t = (template ?? string.Empty).ToLowerInvariant();

            if (t.Contains("{xacc"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.XAccuracy, DisplayConditionOp.GreaterOrEqual, 100f, "#4EF2FF"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.XAccuracy, DisplayConditionOp.GreaterOrEqual, 98f, "#4CC38A"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.XAccuracy, DisplayConditionOp.GreaterOrEqual, 95f, "#F5C451"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.XAccuracy, DisplayConditionOp.Less, 95f, "#F06449"));
            }
            else if (t.Contains("{acc"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Accuracy, DisplayConditionOp.GreaterOrEqual, 100f, "#4EF2FF"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Accuracy, DisplayConditionOp.GreaterOrEqual, 98f, "#4CC38A"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Accuracy, DisplayConditionOp.GreaterOrEqual, 95f, "#F5C451"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Accuracy, DisplayConditionOp.Less, 95f, "#F06449"));
            }
            else if (t.Contains("{kps"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Kps, DisplayConditionOp.GreaterOrEqual, 25f, "#F06449"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Kps, DisplayConditionOp.GreaterOrEqual, 15f, "#F5C451"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Kps, DisplayConditionOp.GreaterOrEqual, 8f, "#58A6FF"));
            }
            else if (t.Contains("{tps"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Tps, DisplayConditionOp.GreaterOrEqual, 15f, "#F06449"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Tps, DisplayConditionOp.GreaterOrEqual, 10f, "#F5C451"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Tps, DisplayConditionOp.GreaterOrEqual, 5f, "#58A6FF"));
            }
            else if (t.Contains("{cbpm"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.CurrentBpm, DisplayConditionOp.GreaterOrEqual, 400f, "#F06449"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.CurrentBpm, DisplayConditionOp.GreaterOrEqual, 250f, "#F5C451"));
            }
            else if (t.Contains("{tbpm") || t.Contains("{tilebpm"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.TileBpm, DisplayConditionOp.GreaterOrEqual, 400f, "#F06449"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.TileBpm, DisplayConditionOp.GreaterOrEqual, 250f, "#F5C451"));
            }
            else if (t.Contains("{fps"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Fps, DisplayConditionOp.Less, 60f, "#F06449"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Fps, DisplayConditionOp.Less, 120f, "#F5C451"));
            }
            else if (t.Contains("{progress") || t.Contains("{best"))
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Cleared, DisplayConditionOp.GreaterOrEqual, 0f, "#4CC38A"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.NewBest, DisplayConditionOp.GreaterOrEqual, 0f, "#F5C451"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Progress, DisplayConditionOp.GreaterOrEqual, 90f, "#58A6FF"));
            }
            else
            {
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Cleared, DisplayConditionOp.GreaterOrEqual, 0f, "#4CC38A"));
                rules.Add(new DisplayColorRule(DisplayConditionMetric.Failed, DisplayConditionOp.GreaterOrEqual, 0f, "#F06449"));
            }
        }

        private void ToggleLayoutEditor()
        {
            if (_editor.IsEditing)
            {
                _editor.Exit(true, OverlayRoot, _views, MarkViewsDirty);
            }
            else
            {
                _editor.Enter(
                    OverlayRoot,
                    Settings.Items,
                    _views,
                    FontManager.GetTmpFont(GetGlobalFontId()),
                    Settings.ComboCounter,
                    _comboCounter,
                    Settings.JudgementCounter,
                    _judgementCounter,
                    Settings.ProgressBar,
                    _progressBar);
            }
        }

        private void ApplyPartialColorToItem(DisplayItem item, int index, string hex)
        {
            string tpl = item.Template ?? string.Empty;
            string openTag = "{" + hex + "}";
            const string closeTag = "{/}";

            if (_lastTemplateItemIndex == index &&
                _lastTemplateSelStart >= 0 &&
                _lastTemplateSelEnd <= tpl.Length &&
                _lastTemplateSelEnd > _lastTemplateSelStart)
            {
                string before = tpl.Substring(0, _lastTemplateSelStart);
                string selected = tpl.Substring(_lastTemplateSelStart, _lastTemplateSelEnd - _lastTemplateSelStart);
                string after = tpl.Substring(_lastTemplateSelEnd);
                item.Template = before + openTag + selected + closeTag + after;
            }
            else if (_lastTemplateItemIndex == index &&
                     _lastTemplateSelStart >= 0 &&
                     _lastTemplateSelStart <= tpl.Length)
            {
                item.Template = tpl.Insert(_lastTemplateSelStart, openTag + closeTag);
            }
            else
            {
                item.Template = tpl + openTag + closeTag;
            }

            _lastTemplateItemIndex = -1;
            GUI.FocusControl(null);
        }

        private static float GetLabelWidth()
        {
            int fontSize = Main.General != null ? Mathf.Clamp(Main.General.FontSize, 11, 22) : 14;
            return Mathf.Max(96f, fontSize * 6.8f);
        }

        private static int DrawFontSizeSlider(SettingsTheme theme, string label, int value, int min, int max, float labelWidth)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, theme.FieldLabel, GUILayout.Width(labelWidth));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            int nextSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(180f)));
            GUILayout.EndVertical();
            GUILayout.Label(nextSize + "px", theme.Value, GUILayout.Width(48f), GUILayout.Height(theme.ControlRowHeight));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            return nextSize;
        }

        private static string DrawTextField(SettingsTheme theme, string label, string value, float labelWidth)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, theme.FieldLabel, GUILayout.Width(labelWidth));
            string result = GUILayout.TextField(value ?? string.Empty, theme.InputField);
            GUILayout.EndHorizontal();
            return result;
        }

        private float DrawFloatField(SettingsTheme theme, string fieldKey, string label, float value, float min, float max, float labelWidth)
        {
            string controlName = "BA_Float_" + fieldKey;
            bool isFocused = string.Equals(GUI.GetNameOfFocusedControl(), controlName, StringComparison.Ordinal);

            if (!_floatInputBuffers.TryGetValue(fieldKey, out string text) || !isFocused)
            {
                text = Mathf.RoundToInt(value).ToString();
                _floatInputBuffers[fieldKey] = text;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(label, theme.FieldLabel, GUILayout.Width(labelWidth));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            float slider = GUILayout.HorizontalSlider(Mathf.Clamp(value, min, max), min, max, GUILayout.Width(180f));
            GUILayout.EndVertical();

            bool sliderMoved = !Mathf.Approximately(slider, Mathf.Clamp(value, min, max));
            if (sliderMoved)
            {
                float rounded = Mathf.Round(slider);
                _floatInputBuffers[fieldKey] = Mathf.RoundToInt(rounded).ToString();
                text = _floatInputBuffers[fieldKey];
                value = rounded;
            }

            GUI.SetNextControlName(controlName);
            string nextText = GUILayout.TextField(text, theme.InputField, GUILayout.Width(72f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!sliderMoved && nextText != text)
            {
                _floatInputBuffers[fieldKey] = nextText;
                if (float.TryParse(nextText, out float parsed))
                {
                    value = parsed;
                }
            }

            return value;
        }

        private void AddItem(DisplayItem item)
        {
            Settings.Items.Add(item);
            _expandedIndices.Add(Settings.Items.Count - 1);
            _viewsDirty = true;
        }

        private void MarkViewsDirty()
        {
            _floatInputBuffers.Clear();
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
                text.richText = true;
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
            _comboCounter.Rebuild(OverlayRoot, Settings.ComboCounter, globalFont);
            _progressBar.Rebuild(OverlayRoot, Settings.ProgressBar, globalFont);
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
