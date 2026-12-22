namespace BetterAdofai.Core
{
    /// <summary>
    /// BetterAdofai 전역 설정 (UI/기본 폰트, 설정창 강조 색).
    /// </summary>
    public sealed class GeneralSettings : ModuleSettings
    {
        public string Language { get; set; } = "ko";
        public string FontName { get; set; } = FontManager.DefaultFontId;
        public int FontSize { get; set; } = 14;
        public string AccentHex { get; set; } = "#7C8CFF";
    }
}
