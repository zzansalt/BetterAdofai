using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.Modules.Display
{
    public sealed class DisplayItem
    {
        public bool Enabled { get; set; } = true;
        public string Name { get; set; } = "새 디스플레이";
        public string Template { get; set; } = "{time}";
        public TextAnchor Anchor { get; set; } = TextAnchor.UpperLeft;
        public float OffsetX { get; set; } = 24f;
        public float OffsetY { get; set; } = -24f;
        public string FontName { get; set; } = FontManager.DefaultFontName;
        public int FontSize { get; set; } = 28;
        public string ColorHex { get; set; } = "#FFFFFF";
        public bool Outline { get; set; } = true;
        public bool Shadow { get; set; } = false;
    }

    public sealed class DisplaySettings : ModuleSettings
    {
        public bool PresetsInitialized { get; set; }
        public bool OnlyInGame { get; set; } = true;
        public string DefaultFontName { get; set; } = FontManager.DefaultFontName;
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
            Items.Add(CreateTimePreset());
            Items.Add(CreateTilePreset());
            Items.Add(CreateBpmPreset());
            Items.Add(CreateFpsPreset());
            PresetsInitialized = true;
        }

        public static DisplayItem CreateTimePreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = "곡 시간",
                Template = "{time} / {length}",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -24f,
                FontSize = 28,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateTilePreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = "타일 / 남은 타일",
                Template = "타일 {tile} / {tiles} (남은 타일 {remain})",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -62f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateBpmPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = "BPM",
                Template = "곡 {bpm} BPM | 타일 {tilebpm} BPM",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -96f,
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
                Name = "FPS",
                Template = "FPS {fps}",
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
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
                Name = "정확도",
                Template = "정확도 {acc}% (X {xacc}%)",
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -60f,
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
                Name = "커스텀 텍스트",
                Template = "진행률 {progress}% | 배속 {speed}x",
                Anchor = TextAnchor.LowerLeft,
                OffsetX = 24f,
                OffsetY = 24f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }
    }
}
