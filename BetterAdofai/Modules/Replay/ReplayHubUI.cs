using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using BetterAdofai.Core;
using BetterAdofai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Replay
{
    /// <summary>
    /// 메인 로비 포털 타일 및 설정창에서 여는 리플레이 허브 UI.
    /// 목록/검색/필터, 상세 통계, 고스트 선택 후 재생, 두 기록 비교, 영상(MP4/MOV)·데이터(JSON/CSV/ASS) 내보내기를 통합 제공합니다.
    /// </summary>
    internal sealed class ReplayHubUI : IDisposable
    {
        private enum HubFilter
        {
            All = 0,
            Official = 1,
            Custom = 2,
            Editor = 3,
            Cleared = 4,
            Manual = 5
        }

        private enum HubMode
        {
            Browse = 0,
            Compare = 1,
            VideoExport = 2
        }

        private static readonly string[] FilterKeys =
        {
            "replay.filter.all",
            "replay.filter.official",
            "replay.filter.custom",
            "replay.filter.editor",
            "replay.filter.cleared",
            "replay.filter.manual"
        };

        private static readonly string[] JudgementLabelKeys =
        {
            "display.judge.miss",
            "display.judge.too_late",
            "display.judge.very_late",
            "display.judge.late",
            "display.judge.perfect",
            "display.judge.early",
            "display.judge.very_early",
            "display.judge.too_early",
            "display.judge.overload"
        };

        private static readonly int[][] ResolutionPresets =
        {
            new[] { 1280, 720 },
            new[] { 1920, 1080 },
            new[] { 2560, 1440 }
        };

        private static readonly int[] FpsPresets = { 30, 60, 120 };

        private static ReplayHubUI _activeInstance;

        private readonly ReplayCompareView _compareView = new ReplayCompareView();
        private readonly List<ReplayListEntry> _allEntries = new List<ReplayListEntry>();
        private readonly List<ReplayListEntry> _filteredEntries = new List<ReplayListEntry>();

        private HubFilter _filter = HubFilter.All;
        private HubMode _mode = HubMode.Browse;
        private string _search = string.Empty;
        private Vector2 _listScroll;
        private Vector2 _detailScroll;
        private string _selectedPath;
        private string _ghostPath;
        private string _comparePathB;
        private string _relinkPathInput = string.Empty;
        private string _statusMessage;
        private Texture2D _backdropTex;
        private GUIStyle _judgeLabelStyle;
        private GUIStyle _judgeValueStyle;
        private Font _cachedJudgeFont;

        // 영상 내보내기 구간 입력 버퍼 & FFmpeg 경로 캐시
        private string _clipStartInput = "0";
        private string _clipEndInput = "0";
        private string _cachedFfmpegConfig;
        private string _cachedFfmpegResolved;
        private bool _hasFfmpegCache;

        public static bool IsOpen { get; private set; }
        internal static ReplayOriginContext CurrentOrigin { get; private set; }

        public ReplayHubUI()
        {
            _activeInstance = this;
        }

        public static void Open()
        {
            var host = ReplayOverlayHost.EnsureInstance();
            if (ReplayPlayer.IsPlaying)
            {
                // 리플레이 재생 중에 설정에서 허브를 다시 연 경우 임시 리플레이 씬이 아닌 원래 복귀 지점을 보존하고 재생을 일시정지합니다.
                CurrentOrigin = ReplayPlayer.ReturnOrigin ?? CurrentOrigin ?? ReplayOriginContext.CaptureCurrent();
                if (!ReplayPlayer.IsPaused)
                {
                    ReplayPlayer.SetPaused(true);
                }
            }
            else
            {
                CurrentOrigin = ReplayOriginContext.CaptureCurrent();
            }

            IsOpen = true;
            host.SetClickBlockerActive(true);
            if (_activeInstance != null)
            {
                _activeInstance._hasFfmpegCache = false;
                _activeInstance.RefreshList();
            }
        }

        public static void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            ReplayOverlayHost.SetBlockerIfExists(false);
            ReplayLobbyTile.OnHubClosed();
        }

        public void RefreshList()
        {
            _allEntries.Clear();
            string dir = ReplayStorage.ResolveDirectory(ReplayModule.CurrentSettings);
            _allEntries.AddRange(ReplayStorage.ScanDirectory(dir));
            ApplyFilter();

            if (!string.IsNullOrEmpty(_selectedPath) && FindEntry(_selectedPath) == null)
            {
                _selectedPath = null;
            }

            if (string.IsNullOrEmpty(_selectedPath) && _filteredEntries.Count > 0)
            {
                _selectedPath = _filteredEntries[0].FilePath;
            }

            _statusMessage = null;
        }

        public void Draw(SettingsTheme theme)
        {
            if (!IsOpen)
            {
                return;
            }

            if (Event.current != null && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                if (_mode != HubMode.Browse)
                {
                    _mode = HubMode.Browse;
                }
                else
                {
                    Close();
                }
                Event.current.Use();
                return;
            }

            EnsureBackdrop();
            Color prev = GUI.color;
            bool openedFromLobby = CurrentOrigin == null || CurrentOrigin.Kind == ReplayOriginKind.Lobby;
            GUI.color = openedFromLobby
                ? new Color(0.055f, 0.060f, 0.076f, 1.0f)
                : new Color(0.02f, 0.025f, 0.035f, 0.86f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _backdropTex);
            GUI.color = prev;

            float w = Mathf.Min(Screen.width - 64f, 1240f);
            float h = Mathf.Min(Screen.height - 64f, 760f);
            var windowRect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

            GUILayout.BeginArea(windowRect, theme.Section);
            DrawTopBar(theme);

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                GUILayout.BeginVertical(theme.UpdateBanner);
                GUILayout.Label(_statusMessage, theme.RowName);
                GUILayout.EndVertical();
            }

            switch (_mode)
            {
                case HubMode.Compare:
                    _compareView.Draw(
                        theme,
                        (a, b, startTile) => ReplayPlayer.Launch(a, b, startTile),
                        () => _mode = HubMode.Browse);
                    break;
                case HubMode.VideoExport:
                    DrawVideoExportPanel(theme);
                    break;
                default:
                    DrawBrowseSplit(theme, w);
                    break;
            }

            GUILayout.EndArea();

            // 허브 창이 열려 있는 동안 남은 마우스/키보드 이벤트를 소비해 뒤쪽 로비/게임으로 전달되지 않게 합니다.
            if (Event.current != null &&
                (Event.current.type == EventType.MouseDown ||
                 Event.current.type == EventType.MouseUp ||
                 Event.current.type == EventType.ScrollWheel))
            {
                Event.current.Use();
            }
        }

        private void DrawTopBar(SettingsTheme theme)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.F("replay.hub.title", _allEntries.Count), theme.RowName);
            GUILayout.FlexibleSpace();

            if (GUILayout.Button(Loc.T("replay.open_folder"), theme.Button))
            {
                OpenFolder(ReplayStorage.ResolveDirectory(ReplayModule.CurrentSettings));
            }
            if (GUILayout.Button(Loc.T("replay.refresh"), theme.Button))
            {
                RefreshList();
            }
            if (GUILayout.Button(Loc.T("replay.close"), theme.DangerButton))
            {
                Close();
            }
            GUILayout.EndHorizontal();

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));
        }

        private void DrawBrowseSplit(SettingsTheme theme, float totalWidth)
        {
            // 검색 + 필터 바
            GUILayout.BeginHorizontal();
            string nextSearch = GUILayout.TextField(_search ?? string.Empty, theme.InputField, GUILayout.Width(260f));
            if (nextSearch != _search)
            {
                _search = nextSearch;
                ApplyFilter();
            }

            GUILayout.Space(8f);
            for (int i = 0; i < FilterKeys.Length; i++)
            {
                bool active = (int)_filter == i;
                if (GUILayout.Button(Loc.T(FilterKeys[i]), active ? theme.SegOn : theme.SegOff))
                {
                    _filter = (HubFilter)i;
                    ApplyFilter();
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);

            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));

            // 좌측 목록
            float leftWidth = Mathf.Clamp(totalWidth * 0.44f, 340f, 520f);
            GUILayout.BeginVertical(theme.ListContainer, GUILayout.Width(leftWidth), GUILayout.ExpandHeight(true));
            _listScroll = GUILayout.BeginScrollView(_listScroll);

            if (_filteredEntries.Count == 0)
            {
                GUILayout.Label(Loc.T("replay.hub.empty"), theme.RowDesc);
            }
            else
            {
                for (int i = 0; i < _filteredEntries.Count; i++)
                {
                    DrawListRow(theme, _filteredEntries[i]);
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(12f);

            // 우측 상세 패널
            GUILayout.BeginVertical(theme.ListContainer, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            _detailScroll = GUILayout.BeginScrollView(_detailScroll);
            var selected = FindEntry(_selectedPath);
            if (selected == null)
            {
                GUILayout.Label(Loc.T("replay.hub.select_hint"), theme.RowDesc);
            }
            else
            {
                DrawDetailPanel(theme, selected);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private void DrawListRow(SettingsTheme theme, ReplayListEntry entry)
        {
            var h = entry.Header;
            bool isSelected = string.Equals(entry.FilePath, _selectedPath, StringComparison.OrdinalIgnoreCase);

            GUILayout.BeginVertical(isSelected ? theme.SubTabPanel : theme.ItemCard);
            GUILayout.BeginHorizontal();
            string title = h.GetFormattedDisplayName(entry.RecordedAtLocal);
            if (GUILayout.Button(title, isSelected ? theme.ListOn : theme.ListOff, GUILayout.ExpandWidth(true)))
            {
                _selectedPath = entry.FilePath;
                _relinkPathInput = h.LevelPath ?? string.Empty;
                _statusMessage = null;
            }
            GUILayout.EndHorizontal();

            string resultTag = h.Result == ReplayResult.Cleared
                ? "CLEAR"
                : (h.Result == ReplayResult.Aborted
                    ? string.Format(CultureInfo.InvariantCulture, "ABORT {0:0.0}%", h.ProgressPercent)
                    : string.Format(CultureInfo.InvariantCulture, "FAIL {0:0.0}%", h.ProgressPercent));
            string meta = string.Format(
                CultureInfo.InvariantCulture,
                "{0}  ·  {1}  ·  X-ACC {2:0.00}%  ·  {3:0.##}x",
                FormatSource(h.SourceType),
                resultTag,
                h.XAccuracyPercent,
                h.SpeedMultiplier);
            GUILayout.Label(meta, theme.RowDesc);
            GUILayout.EndVertical();
        }

        private void DrawDetailPanel(SettingsTheme theme, ReplayListEntry entry)
        {
            var h = entry.Header;

            GUILayout.Label(h.GetDisplayTitle(), theme.RowName);
            string sub = string.Format(
                CultureInfo.InvariantCulture,
                "{0}  ·  {1}  ·  {2:0.##}x  ·  {3:yyyy-MM-dd HH:mm:ss}  ·  {4:0.0} KB",
                FormatSource(h.SourceType),
                (Difficulty)h.Difficulty,
                h.SpeedMultiplier,
                entry.RecordedAtLocal,
                entry.FileSizeBytes / 1024f);
            GUILayout.Label(sub, theme.RowDesc);

            GUILayout.Space(8f);

            // 핵심 지표 카드
            GUILayout.BeginHorizontal();
            DrawStatChip(theme, Loc.T("display.preset.progress"), $"{h.ProgressPercent:0.00}%");
            DrawStatChip(theme, Loc.T("display.preset.acc"), $"{h.AccuracyPercent:0.00}%");
            DrawStatChip(theme, Loc.T("display.preset.xacc"), $"{h.XAccuracyPercent:0.00}%");
            DrawStatChip(theme, Loc.T("replay.compare.mean_offset"), $"{h.MeanOffsetMs:+0.0;-0.0;0.0}ms");
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);

            // 9종 판정 분포 (라벨과 수치를 동일한 중앙 정렬 컬럼으로 배치)
            EnsureJudgementStyles(theme);
            GUILayout.BeginVertical(theme.ItemCard);
            GUILayout.Label(Loc.T("replay.compare.judgements"), theme.SectionLabel);
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < 9; i++)
            {
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GUILayout.Label(Loc.T(JudgementLabelKeys[i]), _judgeLabelStyle, GUILayout.ExpandWidth(true));
                GUILayout.Label(h.JudgementCounts[i].ToString(CultureInfo.InvariantCulture), _judgeValueStyle, GUILayout.ExpandWidth(true));
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(8f);

            // 커스텀 맵 파일 누락 시 경로 재지정
            bool needsRelink = h.SourceType != ReplaySourceType.Official &&
                !h.HasEmbeddedLevelJson &&
                (string.IsNullOrWhiteSpace(h.LevelPath) || !File.Exists(h.LevelPath));

            if (needsRelink)
            {
                GUILayout.BeginVertical(theme.WarningBanner);
                GUILayout.Label(Loc.T("replay.error.missing_level_file"), theme.WarningTitle);
                GUILayout.BeginHorizontal();
                _relinkPathInput = GUILayout.TextField(_relinkPathInput ?? string.Empty, theme.InputField, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(Loc.T("replay.relink"), theme.Button))
                {
                    if (File.Exists(_relinkPathInput) && ReplayStorage.UpdateLevelPath(entry.FilePath, _relinkPathInput))
                    {
                        RefreshList();
                        _statusMessage = Loc.T("replay.relink_ok");
                    }
                    else
                    {
                        _statusMessage = Loc.T("replay.relink_failed");
                    }
                }
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
                GUILayout.Space(6f);
            }

            // 동일 맵의 다른 기록 (고스트 겹쳐보기 / 비교 대상 선택)
            List<ReplayListEntry> siblings = FindSameMapSiblings(entry);
            if (siblings.Count > 0)
            {
                GUILayout.BeginVertical(theme.ItemCard);
                GUILayout.Label(Loc.F("replay.same_map_runs", siblings.Count), theme.SectionLabel);

                for (int i = 0; i < Math.Min(6, siblings.Count); i++)
                {
                    var other = siblings[i];
                    bool isGhost = string.Equals(_ghostPath, other.FilePath, StringComparison.OrdinalIgnoreCase);
                    GUILayout.BeginHorizontal();
                    string otherLabel = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:MM-dd HH:mm} · {1:0.0}% · X-ACC {2:0.00}%",
                        other.RecordedAtLocal,
                        other.Header.ProgressPercent,
                        other.Header.XAccuracyPercent);
                    GUILayout.Label(otherLabel, theme.RowDesc, GUILayout.ExpandWidth(true));

                    if (GUILayout.Button(isGhost ? Loc.T("replay.ghost.selected") : Loc.T("replay.ghost.pick"), isGhost ? theme.PillOn : theme.Button))
                    {
                        _ghostPath = isGhost ? null : other.FilePath;
                    }

                    if (GUILayout.Button(Loc.T("replay.compare.btn"), theme.Button))
                    {
                        OpenComparison(entry.FilePath, other.FilePath);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
                GUILayout.Space(8f);
            }

            // 주요 액션 버튼
            GUILayout.BeginHorizontal();
            GUI.enabled = !needsRelink;
            if (GUILayout.Button(
                string.IsNullOrEmpty(_ghostPath) ? Loc.T("replay.play") : Loc.T("replay.play_with_ghost"),
                theme.ButtonOn))
            {
                LaunchSelected(entry.FilePath, _ghostPath);
            }
            if (GUILayout.Button(Loc.T("replay.export_video"), theme.Button))
            {
                _clipStartInput = "0";
                _clipEndInput = h.TotalTiles.ToString(CultureInfo.InvariantCulture);
                _mode = HubMode.VideoExport;
            }
            GUI.enabled = true;

            if (GUILayout.Button(Loc.T("replay.compare.pick_any"), theme.Button))
            {
                string otherPath = !string.IsNullOrEmpty(_comparePathB) && _comparePathB != entry.FilePath
                    ? _comparePathB
                    : (siblings.Count > 0 ? siblings[0].FilePath : FindAnyOtherPath(entry.FilePath));
                if (!string.IsNullOrEmpty(otherPath))
                {
                    OpenComparison(entry.FilePath, otherPath);
                }
                else
                {
                    _statusMessage = Loc.T("replay.compare.need_two");
                }
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("common.delete"), theme.DangerButton))
            {
                if (ReplayStorage.Delete(entry.FilePath))
                {
                    if (_ghostPath == entry.FilePath) _ghostPath = null;
                    _selectedPath = null;
                    RefreshList();
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // 영상 제작용 데이터 내보내기 버튼 (JSON / CSV / ASS)
            GUILayout.BeginVertical(theme.ItemCard);
            GUILayout.Label(Loc.T("replay.export_data.title"), theme.SectionLabel);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("JSON", theme.Button))
            {
                RunDataExport(entry.FilePath, "json");
            }
            if (GUILayout.Button("CSV (Hits+Frames)", theme.Button))
            {
                RunDataExport(entry.FilePath, "csv");
            }
            if (GUILayout.Button("ASS Subtitle", theme.Button))
            {
                RunDataExport(entry.FilePath, "ass");
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("replay.open_export_folder"), theme.Button))
            {
                OpenFolder(ReplayExporter.GetExportDirectory(ReplayModule.CurrentSettings));
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private void DrawVideoExportPanel(SettingsTheme theme)
        {
            var entry = FindEntry(_selectedPath);
            var settings = ReplayModule.CurrentSettings;
            if (entry == null || settings == null)
            {
                _mode = HubMode.Browse;
                return;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.F("replay.video.panel_title", entry.Header.GetDisplayTitle()), theme.SectionLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("replay.compare.back"), theme.Button))
            {
                _mode = HubMode.Browse;
            }
            GUILayout.EndHorizontal();

            string cfgPath = settings.FfmpegPath ?? string.Empty;
            if (!_hasFfmpegCache || !string.Equals(_cachedFfmpegConfig, cfgPath, StringComparison.Ordinal))
            {
                _cachedFfmpegConfig = cfgPath;
                _cachedFfmpegResolved = ReplayVideoExporter.FindFfmpegExecutable(cfgPath);
                _hasFfmpegCache = true;
            }
            string detectedFfmpeg = _cachedFfmpegResolved;
            if (string.IsNullOrEmpty(detectedFfmpeg))
            {
                GUILayout.BeginVertical(theme.WarningBanner);
                GUILayout.Label(Loc.T("replay.video.ffmpeg_missing"), theme.WarningTitle);
                GUILayout.Label(Loc.T("replay.video.ffmpeg_hint"), theme.RowDesc);
                GUILayout.EndVertical();
            }
            else
            {
                GUILayout.Label($"FFmpeg: {detectedFfmpeg}", theme.RowDesc);
            }

            GUILayout.Space(6f);
            GUILayout.BeginVertical(theme.ItemCard);

            // 포맷 선택 (MP4 / MOV H.264 / MOV ProRes / MOV 투명 오버레이)
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("replay.video.format"), theme.RowName, GUILayout.Width(120f));
            DrawFormatButton(theme, settings, ReplayVideoFormat.Mp4H264, "MP4 (H.264)");
            DrawFormatButton(theme, settings, ReplayVideoFormat.MovH264, "MOV (H.264)");
            DrawFormatButton(theme, settings, ReplayVideoFormat.MovProRes, "MOV (ProRes)");
            DrawFormatButton(theme, settings, ReplayVideoFormat.MovOverlayAlpha, "MOV (Alpha Overlay)");
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // 해상도 프리셋
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("replay.video.resolution"), theme.RowName, GUILayout.Width(120f));
            for (int i = 0; i < ResolutionPresets.Length; i++)
            {
                int rw = ResolutionPresets[i][0];
                int rh = ResolutionPresets[i][1];
                bool active = settings.VideoWidth == rw && settings.VideoHeight == rh;
                if (GUILayout.Button($"{rw}x{rh}", active ? theme.SegOn : theme.SegOff))
                {
                    settings.VideoWidth = rw;
                    settings.VideoHeight = rh;
                }
            }
            if (GUILayout.Button(Loc.T("replay.video.match_screen"), settings.VideoWidth == Screen.width && settings.VideoHeight == Screen.height ? theme.SegOn : theme.SegOff))
            {
                settings.VideoWidth = Screen.width;
                settings.VideoHeight = Screen.height;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // FPS & 품질
            GUILayout.BeginHorizontal();
            GUILayout.Label("FPS", theme.RowName, GUILayout.Width(120f));
            for (int i = 0; i < FpsPresets.Length; i++)
            {
                int fps = FpsPresets[i];
                if (GUILayout.Button(fps + " FPS", settings.VideoFps == fps ? theme.SegOn : theme.SegOff))
                {
                    settings.VideoFps = fps;
                }
            }

            GUILayout.Space(16f);
            GUILayout.Label(Loc.T("replay.video.quality"), theme.RowName, GUILayout.Width(72f));
            DrawQualityButton(theme, settings, ReplayVideoQuality.High, Loc.T("replay.video.quality_high"));
            DrawQualityButton(theme, settings, ReplayVideoQuality.Standard, Loc.T("replay.video.quality_std"));
            DrawQualityButton(theme, settings, ReplayVideoQuality.Compact, Loc.T("replay.video.quality_compact"));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // 포함할 오버레이 및 오디오 옵션
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("replay.video.overlays"), theme.RowName, GUILayout.Width(120f));
            settings.VideoIncludeAudio = DrawToggleChip(theme, Loc.T("replay.video.audio"), settings.VideoIncludeAudio);
            settings.VideoShowDisplay = DrawToggleChip(theme, Loc.T("replay.hud.display_metrics"), settings.VideoShowDisplay);
            settings.VideoShowJudgement = DrawToggleChip(theme, Loc.T("replay.hud.judgement"), settings.VideoShowJudgement);
            settings.VideoShowGhost = DrawToggleChip(theme, Loc.T("replay.hud.ghost"), settings.VideoShowGhost);
            settings.VideoShowProgressBar = DrawToggleChip(theme, Loc.T("replay.video.progress_bar"), settings.VideoShowProgressBar);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // 구간 자르기 (클립/쇼츠용 시작~끝 타일) & 종료 여유 시간
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("replay.video.clip_range"), theme.RowName, GUILayout.Width(120f));
            _clipStartInput = GUILayout.TextField(_clipStartInput ?? "0", theme.InputField, GUILayout.Width(72f));
            GUILayout.Label("~", theme.RowDesc, GUILayout.Width(16f));
            _clipEndInput = GUILayout.TextField(_clipEndInput ?? "0", theme.InputField, GUILayout.Width(72f));
            GUILayout.Space(16f);
            GUILayout.Label(Loc.T("replay.video.padding"), theme.RowName, GUILayout.Width(96f));
            settings.VideoPaddingSeconds = Mathf.Round(GUILayout.HorizontalSlider(settings.VideoPaddingSeconds, 0f, 3f, GUILayout.Width(120f)) * 2f) * 0.5f;
            GUILayout.Label($"{settings.VideoPaddingSeconds:0.0}s", theme.Value, GUILayout.Width(40f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();

            GUILayout.Space(10f);
            GUILayout.BeginHorizontal();
            GUI.enabled = !string.IsNullOrEmpty(detectedFfmpeg);
            if (GUILayout.Button(Loc.T("replay.video.start_render"), theme.ButtonOn))
            {
                int.TryParse(_clipStartInput, out int startTile);
                int.TryParse(_clipEndInput, out int endTile);
                StartVideoRender(entry.FilePath, settings, Math.Max(0, startTile), Math.Max(0, endTile));
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("replay.open_export_folder"), theme.Button))
            {
                OpenFolder(ReplayExporter.GetExportDirectory(settings));
            }
            GUILayout.EndHorizontal();
        }

        private void StartVideoRender(string filePath, ReplaySettings settings, int startSeqId, int endSeqId)
        {
            ReplayData primary = ReplayStorage.Load(filePath);
            if (primary == null)
            {
                _statusMessage = Loc.T("replay.error.load_failed");
                return;
            }

            ReplayData ghost = settings.VideoShowGhost && !string.IsNullOrEmpty(_ghostPath)
                ? ReplayStorage.Load(_ghostPath)
                : null;

            var job = new ReplayVideoExportJob
            {
                Format = settings.VideoFormat,
                Quality = settings.VideoQuality,
                Width = settings.VideoWidth,
                Height = settings.VideoHeight,
                Fps = settings.VideoFps,
                IncludeAudio = settings.VideoIncludeAudio,
                ShowDisplay = settings.VideoShowDisplay,
                ShowJudgement = settings.VideoShowJudgement,
                ShowGhost = settings.VideoShowGhost,
                ShowProgressBar = settings.VideoShowProgressBar,
                StartSeqId = startSeqId,
                EndSeqId = endSeqId > startSeqId ? endSeqId : 0,
                PaddingSeconds = settings.VideoPaddingSeconds,
                OutputDirectory = ReplayExporter.GetExportDirectory(settings),
                FfmpegPath = settings.FfmpegPath
            };

            Main.Modules?.SaveAllSettings();
            _mode = HubMode.Browse;
            ReplayPlayer.Launch(primary, ghost, startSeqId, job);
        }

        private void LaunchSelected(string primaryPath, string ghostPath)
        {
            ReplayData primary = ReplayStorage.Load(primaryPath);
            if (primary == null)
            {
                _statusMessage = Loc.T("replay.error.load_failed");
                return;
            }

            ReplayData ghost = !string.IsNullOrEmpty(ghostPath) ? ReplayStorage.Load(ghostPath) : null;
            if (!ReplayPlayer.Launch(primary, ghost))
            {
                _statusMessage = Loc.T("replay.error.launch_failed");
            }
        }

        private void OpenComparison(string pathA, string pathB)
        {
            ReplayData a = ReplayStorage.Load(pathA);
            ReplayData b = ReplayStorage.Load(pathB);
            if (a == null || b == null)
            {
                _statusMessage = Loc.T("replay.error.load_failed");
                return;
            }

            _comparePathB = pathB;
            _compareView.SetComparison(a, b);
            _mode = HubMode.Compare;
        }

        private void RunDataExport(string filePath, string kind)
        {
            try
            {
                ReplayData data = ReplayStorage.Load(filePath);
                if (data == null)
                {
                    _statusMessage = Loc.T("replay.error.load_failed");
                    return;
                }

                string dir = ReplayExporter.GetExportDirectory(ReplayModule.CurrentSettings);
                string outPath;
                if (kind == "json") outPath = ReplayExporter.ExportJson(data, dir);
                else if (kind == "csv") outPath = ReplayExporter.ExportCsv(data, dir);
                else outPath = ReplayExporter.ExportAssSubtitle(data, dir);

                _statusMessage = Loc.F("replay.export_data.done", Path.GetFileName(outPath));
            }
            catch (Exception ex)
            {
                _statusMessage = Loc.F("replay.export_data.failed", ex.Message);
            }
        }

        private void ApplyFilter()
        {
            _filteredEntries.Clear();
            string query = (_search ?? string.Empty).Trim();

            for (int i = 0; i < _allEntries.Count; i++)
            {
                var e = _allEntries[i];
                var h = e.Header;
                if (!MatchesFilter(h))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(query) && !MatchesQuery(h, query))
                {
                    continue;
                }

                _filteredEntries.Add(e);
            }
        }

        private bool MatchesFilter(ReplayHeader h)
        {
            switch (_filter)
            {
                case HubFilter.Official: return h.SourceType == ReplaySourceType.Official;
                case HubFilter.Custom: return h.SourceType == ReplaySourceType.Custom;
                case HubFilter.Editor: return h.SourceType == ReplaySourceType.Editor;
                case HubFilter.Cleared: return h.Result == ReplayResult.Cleared;
                case HubFilter.Manual: return h.IsManualSave;
                default: return true;
            }
        }

        private static bool MatchesQuery(ReplayHeader h, string query)
        {
            return ContainsIgnoreCase(h.Song, query) ||
                   ContainsIgnoreCase(h.Artist, query) ||
                   ContainsIgnoreCase(h.Author, query) ||
                   ContainsIgnoreCase(h.WorldString, query) ||
                   ContainsIgnoreCase(h.LevelPath, query);
        }

        private static bool ContainsIgnoreCase(string source, string query)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private List<ReplayListEntry> FindSameMapSiblings(ReplayListEntry target)
        {
            var list = new List<ReplayListEntry>();
            string key = target.Header.MapKey;
            if (string.IsNullOrEmpty(key))
            {
                return list;
            }

            for (int i = 0; i < _allEntries.Count; i++)
            {
                var other = _allEntries[i];
                if (other.FilePath == target.FilePath)
                {
                    continue;
                }

                if (string.Equals(other.Header.MapKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(other);
                }
            }

            return list;
        }

        private string FindAnyOtherPath(string excludePath)
        {
            for (int i = 0; i < _allEntries.Count; i++)
            {
                if (!string.Equals(_allEntries[i].FilePath, excludePath, StringComparison.OrdinalIgnoreCase))
                {
                    return _allEntries[i].FilePath;
                }
            }
            return null;
        }

        private ReplayListEntry FindEntry(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return null;
            for (int i = 0; i < _allEntries.Count; i++)
            {
                if (string.Equals(_allEntries[i].FilePath, filePath, StringComparison.OrdinalIgnoreCase))
                {
                    return _allEntries[i];
                }
            }
            return null;
        }

        private static void DrawStatChip(SettingsTheme theme, string label, string value)
        {
            GUILayout.BeginVertical(theme.ItemCard, GUILayout.ExpandWidth(true));
            GUILayout.Label(label, theme.RowDesc);
            GUILayout.Label(value, theme.Value);
            GUILayout.EndVertical();
        }

        private static void DrawFormatButton(SettingsTheme theme, ReplaySettings settings, ReplayVideoFormat format, string label)
        {
            if (GUILayout.Button(label, settings.VideoFormat == format ? theme.SegOn : theme.SegOff))
            {
                settings.VideoFormat = format;
            }
        }

        private static void DrawQualityButton(SettingsTheme theme, ReplaySettings settings, ReplayVideoQuality quality, string label)
        {
            if (GUILayout.Button(label, settings.VideoQuality == quality ? theme.SegOn : theme.SegOff))
            {
                settings.VideoQuality = quality;
            }
        }

        private static bool DrawToggleChip(SettingsTheme theme, string label, bool value)
        {
            if (GUILayout.Button(label, value ? theme.PillOn : theme.PillOff))
            {
                return !value;
            }
            return value;
        }

        private static string FormatSource(ReplaySourceType type)
        {
            switch (type)
            {
                case ReplaySourceType.Official: return Loc.T("replay.filter.official");
                case ReplaySourceType.Custom: return Loc.T("replay.filter.custom");
                default: return Loc.T("replay.filter.editor");
            }
        }

        private static void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch
            {
                // Ignore shell launch error.
            }
        }

        private void EnsureJudgementStyles(SettingsTheme theme)
        {
            if (_judgeLabelStyle != null && _judgeValueStyle != null && _cachedJudgeFont == theme.RowDesc.font &&
                _judgeLabelStyle.fontSize == theme.RowDesc.fontSize && _judgeValueStyle.fontSize == theme.Value.fontSize)
            {
                return;
            }

            _cachedJudgeFont = theme.RowDesc.font;
            _judgeLabelStyle = new GUIStyle(theme.RowDesc)
            {
                alignment = TextAnchor.MiddleCenter
            };
            _judgeValueStyle = new GUIStyle(theme.Value)
            {
                alignment = TextAnchor.MiddleCenter
            };
        }

        private void EnsureBackdrop()
        {
            if (_backdropTex != null) return;
            _backdropTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            _backdropTex.SetPixel(0, 0, Color.white);
            _backdropTex.Apply(false, false);
        }

        public void Dispose()
        {
            _compareView.Dispose();
            if (_backdropTex != null)
            {
                UnityEngine.Object.Destroy(_backdropTex);
                _backdropTex = null;
            }
            if (_activeInstance == this)
            {
                _activeInstance = null;
            }
            IsOpen = false;
        }
    }

    /// <summary>
    /// UMM 설정창과 독립적으로 리플레이 허브 UI, 재생 컨트롤 HUD, 오프라인 영상 캡처 코루틴을 구동하는 호스트.
    /// </summary>
    internal sealed class ReplayOverlayHost : MonoBehaviour
    {
        private static ReplayOverlayHost _instance;

        private readonly SettingsTheme _theme = new SettingsTheme();
        private readonly ReplayHubUI _hub = new ReplayHubUI();
        private readonly ReplayPlaybackHUD _hud = new ReplayPlaybackHUD();
        private GameObject _uguiClickBlocker;

        public static ReplayOverlayHost EnsureInstance()
        {
            if (_instance != null)
            {
                return _instance;
            }

            var go = new GameObject("BetterAdofai_ReplayOverlayHost");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ReplayOverlayHost>();
            _instance.CreateUguiClickBlocker();
            return _instance;
        }

        public static void DestroyInstance()
        {
            if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
        }

        private void CreateUguiClickBlocker()
        {
            // IMGUI Event.Use()만으로는 뒤쪽 UGUI(EventSystem / 에디터 UI / 일시정지 메뉴) 클릭을 막지 못하므로
            // 최상위 투명 UGUI Canvas를 띄워 허브가 열려 있는 동안 모든 뒤쪽 클릭을 완전히 차단합니다.
            _uguiClickBlocker = new GameObject("BetterAdofai_ReplayClickBlocker");
            _uguiClickBlocker.transform.SetParent(transform, false);

            var canvas = _uguiClickBlocker.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31500;
            _uguiClickBlocker.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("BlockerImage", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(_uguiClickBlocker.transform, false);
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var img = panel.GetComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0f);
            img.raycastTarget = true;

            _uguiClickBlocker.SetActive(false);
        }

        public void SetClickBlockerActive(bool active)
        {
            if (_uguiClickBlocker != null && _uguiClickBlocker.activeSelf != active)
            {
                _uguiClickBlocker.SetActive(active);
            }
        }

        public static void SetBlockerIfExists(bool active)
        {
            if (_instance != null)
            {
                _instance.SetClickBlockerActive(active);
            }
        }

        private void Update()
        {
            SetClickBlockerActive(ReplayModule.IsModuleActive && ReplayHubUI.IsOpen);
        }

        private void OnGUI()
        {
            if (!ReplayModule.IsModuleActive)
            {
                return;
            }

            if (!ReplayHubUI.IsOpen && !ReplayPlayer.IsPlaying && string.IsNullOrEmpty(ReplayRecorder.ActiveToast))
            {
                return;
            }

            var general = Main.General;
            string accent = general != null ? general.AccentHex : "#7C8CFF";
            string font = general != null ? general.FontName : FontManager.DefaultFontId;
            int size = general != null ? general.FontSize : 14;
            _theme.EnsureReady(accent, font, size);

            try
            {
                _hub.Draw(_theme);
            }
            catch (ArgumentException)
            {
                // Ignore transient IMGUI Layout/Repaint control-count mismatch on dynamic state transitions.
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Error($"[ReplayHubUI] OnGUI error: {ex.Message}");
            }

            try
            {
                _hud.Draw(_theme);
            }
            catch (ArgumentException)
            {
                // Ignore transient IMGUI Layout/Repaint control-count mismatch.
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Error($"[ReplayPlaybackHUD] OnGUI error: {ex.Message}");
            }
        }

        private void OnDestroy()
        {
            _hub.Dispose();
            _hud.Dispose();
            _theme.Dispose();
            if (_instance == this)
            {
                _instance = null;
            }
        }
    }
}
