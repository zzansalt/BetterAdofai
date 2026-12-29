using System;
using System.Diagnostics;
using System.IO;
using BetterAdofai.Core;
using UnityEngine;
using UnityModManagerNet;

namespace BetterAdofai.Modules.Replay
{
    /// <summary>
    /// 공식 맵·커스텀 레벨·레벨 에디터 플레이 리플레이 녹화, 로비 포털 허브, 재생/비교/영상 내보내기 모듈.
    /// 기본 상태는 비활성화(Enabled = false)입니다.
    /// </summary>
    public sealed class ReplayModule : ModModule<ReplaySettings>
    {
        private bool _capturingManualSaveKey;
        private string _minTilesBuffer;
        private string _storageDirBuffer;
        private string _ffmpegPathBuffer;

        internal static bool IsModuleActive { get; private set; }
        internal static ReplaySettings CurrentSettings { get; private set; }

        public override string DisplayName => Loc.T("replay.name");
        public override string Description => Loc.T("replay.desc");
        public override string Badge => "BETA";
        public override ModuleCategory Category => ModuleCategory.Gameplay;
        public override int Priority => 10;

        public override void OnEnable()
        {
            CurrentSettings = Settings;
            IsModuleActive = true;
            ReplayOverlayHost.EnsureInstance();
            ReplayLobbyTile.RefreshVisibility();
        }

        public override void OnDisable()
        {
            IsModuleActive = false;
            _capturingManualSaveKey = false;
            ReplayPlayer.StopOnDisable();
            ReplayRecorder.Reset();
            ReplayHubUI.Close();
            ReplayLobbyTile.DestroyExisting();
            ReplayOverlayHost.DestroyInstance();
        }

        public override void OnUpdate(float deltaTime)
        {
            if (!IsModuleActive)
            {
                return;
            }

            if (_capturingManualSaveKey && (UnityModManager.UI.Instance == null || !UnityModManager.UI.Instance.Opened))
            {
                _capturingManualSaveKey = false;
            }

            ReplayPlayer.OnUpdate(deltaTime);
            ReplayRecorder.OnUpdate(deltaTime, Settings);
        }

        public override void OnSettingsGUI()
        {
            CurrentSettings = Settings;
            var ui = Main.SettingsUI;
            var theme = ui.Theme;

            HandleKeyCapture();

            // 리플레이 허브 바로 열기 (클릭 시 UMM 설정창 자동 닫기)
            GUILayout.BeginVertical(theme.Section);
            ui.BeginRow(Loc.T("replay.hub.shortcut"), Loc.T("replay.hub.shortcut_desc"));
            if (GUILayout.Button(Loc.T("replay.hub.open_btn"), theme.ButtonOn))
            {
                if (UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened)
                {
                    UnityModManager.UI.Instance.ToggleWindow(false);
                }
                ReplayHubUI.Open();
            }
            ui.EndRow();

            bool showLobbyTile = Settings.ShowLobbyTile;
            if (ui.ToggleRow(Loc.T("replay.lobby_tile_toggle"), Loc.T("replay.lobby_tile_toggle_desc"), ref showLobbyTile))
            {
                Settings.ShowLobbyTile = showLobbyTile;
                ReplayLobbyTile.RefreshVisibility();
            }
            GUILayout.EndVertical();

            // 녹화 및 저장 설정
            GUILayout.BeginVertical(theme.Section);
            bool autoSave = Settings.AutoSave;
            if (ui.ToggleRow(Loc.T("replay.auto_save"), Loc.T("replay.auto_save_desc"), ref autoSave))
            {
                Settings.AutoSave = autoSave;
            }

            // 자동 저장 최소 타일 수 (기본 100, 0 이상 변경 가능)
            if (_minTilesBuffer == null)
            {
                _minTilesBuffer = Settings.MinTilesToAutoSave.ToString();
            }

            ui.BeginRow(Loc.T("replay.min_tiles"), Loc.T("replay.min_tiles_desc"));
            string nextMinTiles = GUILayout.TextField(_minTilesBuffer, theme.InputField, GUILayout.Width(80f));
            if (nextMinTiles != _minTilesBuffer)
            {
                _minTilesBuffer = nextMinTiles;
                if (int.TryParse(nextMinTiles, out int parsed))
                {
                    Settings.MinTilesToAutoSave = Math.Max(0, parsed);
                }
            }
            if (GUILayout.Button(Loc.T("common.default"), theme.Button))
            {
                Settings.MinTilesToAutoSave = 100;
                _minTilesBuffer = "100";
            }
            ui.EndRow();

            // 수동 저장 단축키
            ui.BeginRow(Loc.T("replay.manual_save_key"), Loc.T("replay.manual_save_key_desc"));
            string keyLabel = _capturingManualSaveKey
                ? Loc.T("gameplay.key_listening")
                : FormatKeyName(Settings.ManualSaveKey);
            if (GUILayout.Button(keyLabel, _capturingManualSaveKey ? theme.ButtonOn : theme.Button))
            {
                _capturingManualSaveKey = !_capturingManualSaveKey;
            }
            if (GUILayout.Button(Loc.T("common.default"), theme.Button))
            {
                Settings.ManualSaveKey = KeyCode.F2;
                _capturingManualSaveKey = false;
            }
            ui.EndRow();
            GUILayout.EndVertical();

            // 저장 위치 지정
            GUILayout.BeginVertical(theme.Section);
            string resolvedDir = ReplayStorage.ResolveDirectory(Settings);
            if (_storageDirBuffer == null)
            {
                _storageDirBuffer = Settings.StorageDirectory ?? string.Empty;
            }

            GUILayout.Label(Loc.T("replay.storage_path"), theme.RowName);
            GUILayout.Label(resolvedDir, theme.RowDesc);
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _storageDirBuffer = GUILayout.TextField(_storageDirBuffer, theme.InputField, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(Loc.T("replay.apply"), theme.ButtonOn))
            {
                Settings.StorageDirectory = (_storageDirBuffer ?? string.Empty).Trim();
                ReplayStorage.ResolveDirectory(Settings);
            }
            if (GUILayout.Button(Loc.T("common.default"), theme.Button))
            {
                Settings.StorageDirectory = string.Empty;
                _storageDirBuffer = string.Empty;
            }
            if (GUILayout.Button(Loc.T("replay.open_folder"), theme.Button))
            {
                OpenFolder(ReplayStorage.ResolveDirectory(Settings));
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            // 리플레이 중 기본 디스플레이 표시 & FFmpeg 경로
            GUILayout.BeginVertical(theme.Section);
            bool showDisp = Settings.DefaultShowDisplayInReplay;
            if (ui.ToggleRow(Loc.T("replay.default_display"), Loc.T("replay.default_display_desc"), ref showDisp))
            {
                Settings.DefaultShowDisplayInReplay = showDisp;
            }

            bool showJudge = Settings.DefaultShowJudgementInReplay;
            if (ui.ToggleRow(Loc.T("replay.default_judgement"), Loc.T("replay.default_judgement_desc"), ref showJudge))
            {
                Settings.DefaultShowJudgementInReplay = showJudge;
            }

            bool showCombo = Settings.DefaultShowComboInReplay;
            if (ui.ToggleRow(Loc.T("replay.default_combo"), Loc.T("replay.default_combo_desc"), ref showCombo))
            {
                Settings.DefaultShowComboInReplay = showCombo;
            }

            bool showPbar = Settings.DefaultShowProgressBarInReplay;
            if (ui.ToggleRow(Loc.T("replay.default_progress_bar"), Loc.T("replay.default_progress_bar_desc"), ref showPbar))
            {
                Settings.DefaultShowProgressBarInReplay = showPbar;
            }

            if (_ffmpegPathBuffer == null)
            {
                _ffmpegPathBuffer = Settings.FfmpegPath ?? string.Empty;
            }

            string foundFfmpeg = ReplayVideoExporter.FindFfmpegExecutable(Settings.FfmpegPath);
            string ffDesc = !string.IsNullOrEmpty(foundFfmpeg)
                ? Loc.F("replay.ffmpeg_detected", foundFfmpeg)
                : Loc.T("replay.video.ffmpeg_missing");
            GUILayout.Space(4f);
            GUILayout.Label(Loc.T("replay.ffmpeg_path"), theme.RowName);
            GUILayout.Label(ffDesc, theme.RowDesc);
            GUILayout.BeginHorizontal();
            _ffmpegPathBuffer = GUILayout.TextField(_ffmpegPathBuffer, theme.InputField, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(Loc.T("replay.apply"), theme.Button))
            {
                Settings.FfmpegPath = (_ffmpegPathBuffer ?? string.Empty).Trim();
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private void HandleKeyCapture()
        {
            if (!_capturingManualSaveKey)
            {
                return;
            }

            Event e = Event.current;
            if (e == null || e.type != EventType.KeyDown)
            {
                return;
            }

            if (e.keyCode == KeyCode.Escape)
            {
                _capturingManualSaveKey = false;
                e.Use();
                return;
            }

            if (e.keyCode != KeyCode.None)
            {
                Settings.ManualSaveKey = e.keyCode;
                _capturingManualSaveKey = false;
                e.Use();
            }
        }

        private static string FormatKeyName(KeyCode key)
        {
            if (key == KeyCode.None) return "-";
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return ((int)(key - KeyCode.Alpha0)).ToString();
            return key.ToString();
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
    }
}
