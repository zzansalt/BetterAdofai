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

    public sealed class DisplaySettings : ModuleSettings
    {
        public bool PresetsInitialized { get; set; }
        public bool OnlyInGame { get; set; } = true;
        public List<DisplayItem> Items { get; set; } = new List<DisplayItem>();

        public void EnsureDefaultPresets()
        {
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
            Items.Add(CreateProgressPreset());
            Items.Add(CreateAccuracyPreset());
            Items.Add(CreateXAccuracyPreset());
            Items.Add(CreateTimePreset());
            Items.Add(CreateBestPreset());
            Items.Add(CreateTbpmPreset());
            Items.Add(CreateCbpmPreset());
            Items.Add(CreateKpsPreset());
            Items.Add(CreateFpsPreset());
            PresetsInitialized = true;
        }

        public static DisplayItem CreateProgressPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.progress"),
                Template = Loc.T("display.tpl.progress"),
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -24f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateAccuracyPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.acc"),
                Template = Loc.T("display.tpl.acc"),
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -58f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateXAccuracyPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.xacc"),
                Template = Loc.T("display.tpl.xacc"),
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -92f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateTimePreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.time"),
                Template = Loc.T("display.tpl.time"),
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -126f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateBestPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.best"),
                Template = Loc.T("display.tpl.best"),
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -160f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateAttemptPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.attempt"),
                Template = Loc.T("display.tpl.attempt"),
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -24f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateFullAttemptPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.full_attempt"),
                Template = Loc.T("display.tpl.full_attempt"),
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -58f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateTbpmPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.tbpm"),
                Template = Loc.T("display.tpl.tbpm"),
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -92f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateCbpmPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.cbpm"),
                Template = Loc.T("display.tpl.cbpm"),
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -126f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateKpsPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.kps"),
                Template = Loc.T("display.tpl.kps"),
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -160f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateFpsPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.fps"),
                Template = Loc.T("display.tpl.fps"),
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -194f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateTilePreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.tile"),
                Template = Loc.T("display.tpl.tile"),
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -228f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateCustomPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = Loc.T("display.preset.custom"),
                Template = string.Empty,
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -24f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }
    }
}
