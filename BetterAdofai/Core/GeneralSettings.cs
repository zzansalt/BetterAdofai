using System;
using System.Collections.Generic;

namespace BetterAdofai.Core
{
    /// <summary>
    /// BetterAdofai 전역 설정 (UI/기본 폰트, 설정창 강조 색, 최근 사용 색상).
    /// </summary>
    public sealed class GeneralSettings : ModuleSettings
    {
        public const int MaxRecentColors = 6;

        public string Language { get; set; } = "ko";
        public string FontName { get; set; } = FontManager.DefaultFontId;
        public int FontSize { get; set; } = 14;
        public string AccentHex { get; set; } = "#7C8CFF";
        public List<string> RecentColors { get; set; } = new List<string>();

        public void RecordRecentColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return;
            }

            string normalized = hex.Trim().ToUpperInvariant();
            if (!normalized.StartsWith("#", StringComparison.Ordinal) ||
                (normalized.Length != 7 && normalized.Length != 4))
            {
                return;
            }

            if (RecentColors == null)
            {
                RecentColors = new List<string>(MaxRecentColors);
            }

            for (int i = RecentColors.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RecentColors[i], normalized, StringComparison.OrdinalIgnoreCase))
                {
                    RecentColors.RemoveAt(i);
                }
            }

            RecentColors.Insert(0, normalized);
            while (RecentColors.Count > MaxRecentColors)
            {
                RecentColors.RemoveAt(RecentColors.Count - 1);
            }
        }
    }
}
