using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.Modules.Display
{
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
        public bool ShowLabels { get; set; } = true;
        public float OffsetX { get; set; }
        public float OffsetY { get; set; } = 28f;
        public int FontSize { get; set; } = 20;
        public float Spacing { get; set; } = 68f;
        public bool Outline { get; set; } = true;
        public bool Shadow { get; set; }

        public void ResetDefaults()
        {
            ShowLabels = true;
            OffsetX = 0f;
            OffsetY = 28f;
            FontSize = 20;
            Spacing = 68f;
            Outline = true;
            Shadow = false;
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
            new DisplayPreset("display.preset.fps", "display.tpl.fps", TextAnchor.UpperRight, -24f, -194f, true),
            new DisplayPreset("display.preset.tile", "display.tpl.tile", TextAnchor.UpperRight, -24f, -228f, false),
            new DisplayPreset("display.preset.custom", null, TextAnchor.UpperLeft, 24f, -24f, false)
        };

        public bool PresetsInitialized { get; set; }
        public bool OnlyInGame { get; set; } = true;
        public bool MetricsEnabled { get; set; } = true;
        public List<DisplayItem> Items { get; set; } = new List<DisplayItem>();
        public JudgementCounterSettings JudgementCounter { get; set; } = new JudgementCounterSettings();

        public void EnsureDefaultPresets()
        {
            if (JudgementCounter == null)
            {
                JudgementCounter = new JudgementCounterSettings();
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
