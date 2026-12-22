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
        public int FontSize { get; set; } = 28;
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
            Items.Add(CreateTimePreset());
            Items.Add(CreateBpmPreset());
            Items.Add(CreatePerformancePreset());
            PresetsInitialized = true;
        }

        public static DisplayItem CreateProgressPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = "진행도 / 최고 기록",
                Template = "{progress}% (최고 {best}%)",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -24f,
                FontSize = 26,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreateAccuracyPreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = "정확도 / 절대 정확도",
                Template = "정확도 {acc}% | 절대 {xacc}%",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -60f,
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
                Name = "절대 정확도",
                Template = "절대 정확도 {xacc}%",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -92f,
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
                Name = "최고 기록",
                Template = "최고 {best}%",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -124f,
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
                Name = "노래 시간",
                Template = "{time} / {length}",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -96f,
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
                Name = "타일 / 남은 타일",
                Template = "타일 {tile} / {tiles} (남은 {remain})",
                Anchor = TextAnchor.UpperLeft,
                OffsetX = 24f,
                OffsetY = -132f,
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
                Name = "CBPM / TBPM",
                Template = "CBPM {cbpm} | TBPM {tbpm}",
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -24f,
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
                Name = "KPS",
                Template = "KPS {kps}",
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -60f,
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
                OffsetY = -96f,
                FontSize = 24,
                ColorHex = "#FFFFFF",
                Outline = true
            };
        }

        public static DisplayItem CreatePerformancePreset()
        {
            return new DisplayItem
            {
                Enabled = true,
                Name = "KPS / FPS",
                Template = "KPS {kps} | FPS {fps}",
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -60f,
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
                Name = "시도 횟수",
                Template = "시도 {attempt} / 전체 {full_attempt}",
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -132f,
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
                Name = "전체 시도 횟수",
                Template = "전체 시도 {full_attempt}",
                Anchor = TextAnchor.UpperRight,
                OffsetX = -24f,
                OffsetY = -168f,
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
