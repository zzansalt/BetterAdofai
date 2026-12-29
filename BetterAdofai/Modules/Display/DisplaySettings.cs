using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.Modules.Display
{
    public enum DisplayConditionMetric
    {
        Accuracy = 0,
        XAccuracy = 1,
        Progress = 2,
        Kps = 3,
        Tps = 4,
        CurrentBpm = 5,
        TileBpm = 6,
        Fps = 7,
        Combo = 8,
        RemainingTiles = 9,
        NewBest = 10,
        Failed = 11,
        Cleared = 12
    }

    public enum DisplayConditionOp
    {
        GreaterOrEqual = 0,
        Greater = 1,
        Equal = 2,
        LessOrEqual = 3,
        Less = 4
    }

    public sealed class DisplayColorRule
    {
        public DisplayConditionMetric Metric { get; set; } = DisplayConditionMetric.Accuracy;
        public DisplayConditionOp Operator { get; set; } = DisplayConditionOp.GreaterOrEqual;
        public float Threshold { get; set; } = 99f;
        public string ColorHex { get; set; } = "#4CC38A";
        /// <summary>
        /// 비어 있으면 항목 전체 색상을 변경하고, 문자열을 지정하면 템플릿에서 해당 부분만 조건부 색상을 적용합니다.
        /// </summary>
        public string TargetText { get; set; } = string.Empty;

        public DisplayColorRule() { }

        public DisplayColorRule(DisplayConditionMetric metric, DisplayConditionOp op, float threshold, string colorHex, string targetText = "")
        {
            Metric = metric;
            Operator = op;
            Threshold = threshold;
            ColorHex = colorHex;
            TargetText = targetText ?? string.Empty;
        }

        public static bool IsEventMetric(DisplayConditionMetric metric)
        {
            return metric == DisplayConditionMetric.NewBest ||
                   metric == DisplayConditionMetric.Failed ||
                   metric == DisplayConditionMetric.Cleared;
        }
    }

    public sealed class DisplayItem
    {
        public bool Enabled { get; set; } = true;
        public string Name { get; set; } = string.Empty;
        public string Template { get; set; } = string.Empty;
        public TextAnchor Anchor { get; set; } = TextAnchor.UpperLeft;
        public float OffsetX { get; set; } = 24f;
        public float OffsetY { get; set; } = -24f;
        public int FontSize { get; set; } = 24;
        public string ColorHex { get; set; } = "#FFFFFF";
        public bool Outline { get; set; } = true;
        public bool Shadow { get; set; } = false;
        public List<DisplayColorRule> ColorRules { get; set; } = new List<DisplayColorRule>();
    }

    internal readonly struct DisplayPreset
    {
        public readonly string NameKey;
        public readonly string TemplateKey;
        public readonly TextAnchor Anchor;
        public readonly float OffsetX;
        public readonly float OffsetY;
        public readonly bool IsDefault;

        public DisplayPreset(string nameKey, string templateKey, TextAnchor anchor, float offsetX, float offsetY, bool isDefault)
        {
            NameKey = nameKey;
            TemplateKey = templateKey;
            Anchor = anchor;
            OffsetX = offsetX;
            OffsetY = offsetY;
            IsDefault = isDefault;
        }

        public DisplayItem CreateItem()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T(NameKey),
                Template = string.IsNullOrEmpty(TemplateKey) ? string.Empty : Loc.T(TemplateKey),
                Anchor = Anchor,
                OffsetX = OffsetX,
                OffsetY = OffsetY,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }
    }

    public sealed class JudgementCounterSettings
    {
        public bool Enabled { get; set; }
        public bool ShowLabels { get; set; }
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }
        public int FontSize { get; set; } = 16;
        public float Spacing { get; set; } = 12f;
        public bool Outline { get; set; } = true;
        public bool Shadow { get; set; }

        // 표시 바 방향(좌: 빠름, 우: 느림) 기준 개별 판정 표시 토글
        public bool ShowOverload { get; set; } = true;
        public bool ShowTooEarly { get; set; } = true;
        public bool ShowVeryEarly { get; set; } = true;
        public bool ShowEarly { get; set; } = true;
        public bool ShowPerfectMinus { get; set; } = true;
        public bool ShowPerfect { get; set; } = true;
        public bool ShowXPerfect { get; set; }
        public bool ShowPerfectPlus { get; set; } = true;
        public bool ShowLate { get; set; } = true;
        public bool ShowVeryLate { get; set; } = true;
        public bool ShowTooLate { get; set; } = true;
        public bool ShowMiss { get; set; } = true;

        // 판정별 커스텀 색상 (비어 있으면 ADOFAI 기본 판정 색상 사용)
        public string ColorOverloadHex { get; set; } = string.Empty;
        public string ColorTooEarlyHex { get; set; } = string.Empty;
        public string ColorVeryEarlyHex { get; set; } = string.Empty;
        public string ColorEarlyHex { get; set; } = string.Empty;
        public string ColorPerfectMinusHex { get; set; } = string.Empty;
        public string ColorPerfectHex { get; set; } = string.Empty;
        public string ColorXPerfectHex { get; set; } = string.Empty;
        public string ColorPerfectPlusHex { get; set; } = string.Empty;
        public string ColorLateHex { get; set; } = string.Empty;
        public string ColorVeryLateHex { get; set; } = string.Empty;
        public string ColorTooLateHex { get; set; } = string.Empty;
        public string ColorMissHex { get; set; } = string.Empty;

        public string GetSlotColorHex(int slotIndex, bool showXPerfect)
        {
            switch (slotIndex)
            {
                case 0: return ColorOverloadHex;
                case 1: return ColorTooEarlyHex;
                case 2: return ColorVeryEarlyHex;
                case 3: return ColorEarlyHex;
                case 4: return ColorPerfectMinusHex;
                case 5: return showXPerfect ? ColorXPerfectHex : ColorPerfectHex;
                case 6: return ColorPerfectPlusHex;
                case 7: return ColorLateHex;
                case 8: return ColorVeryLateHex;
                case 9: return ColorTooLateHex;
                case 10: return ColorMissHex;
                default: return string.Empty;
            }
        }

        public void SetSlotColorHex(int slotIndex, bool showXPerfect, string hex)
        {
            string value = hex ?? string.Empty;
            switch (slotIndex)
            {
                case 0: ColorOverloadHex = value; break;
                case 1: ColorTooEarlyHex = value; break;
                case 2: ColorVeryEarlyHex = value; break;
                case 3: ColorEarlyHex = value; break;
                case 4: ColorPerfectMinusHex = value; break;
                case 5:
                    if (showXPerfect) ColorXPerfectHex = value;
                    else ColorPerfectHex = value;
                    break;
                case 6: ColorPerfectPlusHex = value; break;
                case 7: ColorLateHex = value; break;
                case 8: ColorVeryLateHex = value; break;
                case 9: ColorTooLateHex = value; break;
                case 10: ColorMissHex = value; break;
            }
        }

        public bool HasAnyCustomColor()
        {
            return !string.IsNullOrWhiteSpace(ColorOverloadHex) ||
                   !string.IsNullOrWhiteSpace(ColorTooEarlyHex) ||
                   !string.IsNullOrWhiteSpace(ColorVeryEarlyHex) ||
                   !string.IsNullOrWhiteSpace(ColorEarlyHex) ||
                   !string.IsNullOrWhiteSpace(ColorPerfectMinusHex) ||
                   !string.IsNullOrWhiteSpace(ColorPerfectHex) ||
                   !string.IsNullOrWhiteSpace(ColorXPerfectHex) ||
                   !string.IsNullOrWhiteSpace(ColorPerfectPlusHex) ||
                   !string.IsNullOrWhiteSpace(ColorLateHex) ||
                   !string.IsNullOrWhiteSpace(ColorVeryLateHex) ||
                   !string.IsNullOrWhiteSpace(ColorTooLateHex) ||
                   !string.IsNullOrWhiteSpace(ColorMissHex);
        }

        public void ResetColors()
        {
            ColorOverloadHex = string.Empty;
            ColorTooEarlyHex = string.Empty;
            ColorVeryEarlyHex = string.Empty;
            ColorEarlyHex = string.Empty;
            ColorPerfectMinusHex = string.Empty;
            ColorPerfectHex = string.Empty;
            ColorXPerfectHex = string.Empty;
            ColorPerfectPlusHex = string.Empty;
            ColorLateHex = string.Empty;
            ColorVeryLateHex = string.Empty;
            ColorTooLateHex = string.Empty;
            ColorMissHex = string.Empty;
        }

        public bool IsSlotVisible(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return ShowOverload;
                case 1: return ShowTooEarly;
                case 2: return ShowVeryEarly;
                case 3: return ShowEarly;
                case 4: return ShowXPerfect && ShowPerfectMinus;
                case 5: return ShowXPerfect || ShowPerfect;
                case 6: return ShowXPerfect && ShowPerfectPlus;
                case 7: return ShowLate;
                case 8: return ShowVeryLate;
                case 9: return ShowTooLate;
                case 10: return ShowMiss;
                default: return false;
            }
        }

        public void SetSlotVisible(int slotIndex, bool visible)
        {
            switch (slotIndex)
            {
                case 0: ShowOverload = visible; break;
                case 1: ShowTooEarly = visible; break;
                case 2: ShowVeryEarly = visible; break;
                case 3: ShowEarly = visible; break;
                case 4: ShowPerfectMinus = visible; break;
                case 5:
                    if (ShowXPerfect) ShowXPerfect = visible;
                    else ShowPerfect = visible;
                    break;
                case 6: ShowPerfectPlus = visible; break;
                case 7: ShowLate = visible; break;
                case 8: ShowVeryLate = visible; break;
                case 9: ShowTooLate = visible; break;
                case 10: ShowMiss = visible; break;
            }
        }

        public void ResetDefaults()
        {
            ShowLabels = false;
            OffsetX = 0f;
            OffsetY = 0f;
            FontSize = 16;
            Spacing = 12f;
            Outline = true;
            Shadow = false;
            ShowOverload = true;
            ShowTooEarly = true;
            ShowVeryEarly = true;
            ShowEarly = true;
            ShowPerfectMinus = true;
            ShowPerfect = true;
            ShowXPerfect = false;
            ShowPerfectPlus = true;
            ShowLate = true;
            ShowVeryLate = true;
            ShowTooLate = true;
            ShowMiss = true;
            ResetColors();
        }
    }

    public enum ComboMode
    {
        Perfect,
        XPerfect
    }

    public sealed class ComboGradientStop
    {
        public float Percent { get; set; }
        public string ColorHex { get; set; } = "#FFFFFF";

        public ComboGradientStop() { }

        public ComboGradientStop(float percent, string colorHex)
        {
            Percent = Mathf.Clamp(percent, 0f, 100f);
            ColorHex = string.IsNullOrWhiteSpace(colorHex) ? "#FFFFFF" : colorHex.Trim();
        }
    }

    public sealed class ComboCounterSettings
    {
        public const int MaxGradientStops = 8;

        public bool Enabled { get; set; }
        public ComboMode Mode { get; set; } = ComboMode.Perfect;
        public bool AnimationEnabled { get; set; } = true;
        public bool ShowLabel { get; set; } = true;
        public string LabelText { get; set; } = "COMBO";
        public bool GradientEnabled { get; set; } = true;
        public string StartColorHex { get; set; } = "#FFFFFF";
        public string MidColorHex { get; set; } = "#58A6FF";
        public string EndColorHex { get; set; } = "#F06449";
        public List<ComboGradientStop> GradientStops { get; set; } = new List<ComboGradientStop>();
        public float OffsetX { get; set; }
        public float OffsetY { get; set; } = -56f;
        public int FontSize { get; set; } = 60;
        public bool Outline { get; set; } = true;
        public bool Shadow { get; set; } = true;

        public void EnsureGradientStops()
        {
            if (GradientStops == null)
            {
                GradientStops = new List<ComboGradientStop>();
            }

            if (GradientStops.Count == 0)
            {
                GradientStops.Add(new ComboGradientStop(0f, StartColorHex ?? "#FFFFFF"));
                GradientStops.Add(new ComboGradientStop(50f, MidColorHex ?? "#58A6FF"));
                GradientStops.Add(new ComboGradientStop(100f, EndColorHex ?? "#F06449"));
            }
        }

        public void SetGradientPreset(string startHex, string midHex, string endHex)
        {
            StartColorHex = startHex;
            MidColorHex = midHex;
            EndColorHex = endHex;
            if (GradientStops == null)
            {
                GradientStops = new List<ComboGradientStop>();
            }
            GradientStops.Clear();
            GradientStops.Add(new ComboGradientStop(0f, startHex));
            GradientStops.Add(new ComboGradientStop(50f, midHex));
            GradientStops.Add(new ComboGradientStop(100f, endHex));
        }

        public void ResetDefaults()
        {
            Mode = ComboMode.Perfect;
            AnimationEnabled = true;
            ShowLabel = true;
            LabelText = "COMBO";
            GradientEnabled = true;
            SetGradientPreset("#FFFFFF", "#58A6FF", "#F06449");
            OffsetX = 0f;
            OffsetY = -56f;
            FontSize = 60;
            Outline = true;
            Shadow = true;
        }
    }

    public enum ProgressBarMode
    {
        Tile,
        SongTime
    }

    public enum ProgressBarPosition
    {
        Top,
        Bottom
    }

    public sealed class ProgressBarSettings
    {
        public bool Enabled { get; set; }
        public ProgressBarMode Mode { get; set; } = ProgressBarMode.Tile;
        public ProgressBarPosition Position { get; set; } = ProgressBarPosition.Top;
        public bool FullWidth { get; set; } = true;
        public float Width { get; set; } = 720f;
        public float Height { get; set; } = 6f;
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }
        public bool GradientEnabled { get; set; } = true;
        public string FillColorHex { get; set; } = "#58A6FF";
        public string EndColorHex { get; set; } = "#F06449";
        public string BackgroundColorHex { get; set; } = "#14161D";
        public float BackgroundAlpha { get; set; } = 0.72f;
        public bool ShowPercentText { get; set; }
        public bool ShowCheckpointMarkers { get; set; } = true;
        public string CheckpointColorHex { get; set; } = "#7CE8FF";
        public bool ShowBestMarker { get; set; } = true;
        public string BestPinColorHex { get; set; } = "#F5C451";

        public void ResetDefaults()
        {
            Mode = ProgressBarMode.Tile;
            Position = ProgressBarPosition.Top;
            FullWidth = true;
            Width = 720f;
            Height = 6f;
            OffsetX = 0f;
            OffsetY = 0f;
            GradientEnabled = true;
            FillColorHex = "#58A6FF";
            EndColorHex = "#F06449";
            BackgroundColorHex = "#14161D";
            BackgroundAlpha = 0.72f;
            ShowPercentText = false;
            ShowCheckpointMarkers = true;
            CheckpointColorHex = "#7CE8FF";
            ShowBestMarker = true;
            BestPinColorHex = "#F5C451";
        }
    }

    public sealed class DisplaySettings : ModuleSettings
    {
        internal static readonly DisplayPreset[] Presets =
        {
            new DisplayPreset("display.preset.progress", "display.tpl.progress", TextAnchor.UpperLeft, 24f, -24f, true),
            new DisplayPreset("display.preset.acc", "display.tpl.acc", TextAnchor.UpperLeft, 24f, -58f, true),
            new DisplayPreset("display.preset.xacc", "display.tpl.xacc", TextAnchor.UpperLeft, 24f, -92f, true),
            new DisplayPreset("display.preset.time", "display.tpl.time", TextAnchor.UpperLeft, 24f, -126f, true),
            new DisplayPreset("display.preset.best", "display.tpl.best", TextAnchor.UpperLeft, 24f, -160f, true),
            new DisplayPreset("display.preset.attempt", "display.tpl.attempt", TextAnchor.UpperRight, -24f, -24f, false),
            new DisplayPreset("display.preset.full_attempt", "display.tpl.full_attempt", TextAnchor.UpperRight, -24f, -58f, false),
            new DisplayPreset("display.preset.tbpm", "display.tpl.tbpm", TextAnchor.UpperRight, -24f, -92f, true),
            new DisplayPreset("display.preset.cbpm", "display.tpl.cbpm", TextAnchor.UpperRight, -24f, -126f, true),
            new DisplayPreset("display.preset.kps", "display.tpl.kps", TextAnchor.UpperRight, -24f, -160f, true),
            new DisplayPreset("display.preset.tps", "display.tpl.tps", TextAnchor.UpperRight, -24f, -262f, false),
            new DisplayPreset("display.preset.fps", "display.tpl.fps", TextAnchor.UpperRight, -24f, -194f, true),
            new DisplayPreset("display.preset.tile", "display.tpl.tile", TextAnchor.UpperRight, -24f, -228f, false),
            new DisplayPreset("display.preset.custom", null, TextAnchor.UpperLeft, 24f, -24f, false)
        };

        public bool PresetsInitialized { get; set; }
        public bool OnlyInGame { get; set; } = true;
        public bool MetricsEnabled { get; set; } = true;
        public List<DisplayItem> Items { get; set; } = new List<DisplayItem>();
        public JudgementCounterSettings JudgementCounter { get; set; } = new JudgementCounterSettings();
        public ComboCounterSettings ComboCounter { get; set; } = new ComboCounterSettings();
        public ProgressBarSettings ProgressBar { get; set; } = new ProgressBarSettings();

        public void EnsureDefaultPresets()
        {
            if (JudgementCounter == null)
            {
                JudgementCounter = new JudgementCounterSettings();
            }

            if (ComboCounter == null)
            {
                ComboCounter = new ComboCounterSettings();
            }
            ComboCounter.EnsureGradientStops();

            if (ProgressBar == null)
            {
                ProgressBar = new ProgressBarSettings();
            }

            if (PresetsInitialized)
            {
                return;
            }

            PresetsInitialized = true;
            if (Items.Count == 0)
            {
                ResetToDefaultPresets();
            }
        }

        public void ResetToDefaultPresets()
        {
            Items.Clear();
            for (int i = 0; i < Presets.Length; i++)
            {
                if (Presets[i].IsDefault)
                {
                    Items.Add(Presets[i].CreateItem());
                }
            }

            PresetsInitialized = true;
        }
    }
}
