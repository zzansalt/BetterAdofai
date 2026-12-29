using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.Modules.Replay
{
    public enum ReplayVideoFormat
    {
        Mp4H264 = 0,
        MovH264 = 1,
        MovProRes = 2,
        MovOverlayAlpha = 3
    }

    public enum ReplayVideoQuality
    {
        High = 0,
        Standard = 1,
        Compact = 2
    }

    public sealed class ReplaySettings : ModuleSettings
    {
        public bool AutoSave { get; set; } = true;
        public int MinTilesToAutoSave { get; set; } = 100;
        public KeyCode ManualSaveKey { get; set; } = KeyCode.F2;
        public string StorageDirectory { get; set; } = string.Empty;
        public bool ShowLobbyTile { get; set; } = true;

        // 리플레이 재생 시 기본 표시 상태 (일반 DisplaySettings.xml은 변경하지 않음)
        public bool DefaultShowDisplayInReplay { get; set; } = true;
        public bool DefaultShowJudgementInReplay { get; set; } = true;
        public bool DefaultShowComboInReplay { get; set; } = true;
        public bool DefaultShowProgressBarInReplay { get; set; } = true;

        // 영상 내보내기 기본 설정
        public string FfmpegPath { get; set; } = string.Empty;
        public ReplayVideoFormat VideoFormat { get; set; } = ReplayVideoFormat.Mp4H264;
        public ReplayVideoQuality VideoQuality { get; set; } = ReplayVideoQuality.High;
        public int VideoWidth { get; set; } = 1920;
        public int VideoHeight { get; set; } = 1080;
        public int VideoFps { get; set; } = 60;
        public bool VideoIncludeAudio { get; set; } = true;
        public bool VideoShowDisplay { get; set; } = true;
        public bool VideoShowJudgement { get; set; } = true;
        public bool VideoShowGhost { get; set; } = true;
        public bool VideoShowProgressBar { get; set; } = false;
        public float VideoPaddingSeconds { get; set; } = 1.0f;
    }
}
