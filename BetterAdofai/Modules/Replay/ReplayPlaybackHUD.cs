using System;
using System.Globalization;
using BetterAdofai.Core;
using BetterAdofai.UI;
using UnityEngine;

namespace BetterAdofai.Modules.Replay
{
    /// <summary>
    /// 리플레이 재생 중 하단 컨트롤 바(좌: 배속 드롭다운 / 중: << · < · 재생/일시정지 · > · >> / 우: 지표·판정·고스트 토글),
    /// 상단 고스트 델타·저장 토스트를 그립니다.
    /// </summary>
    internal sealed class ReplayPlaybackHUD
    {
        private static readonly float[] SpeedPresets = { 0.25f, 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f };

        private Texture2D _solidTex;
        private bool _draggingTimeline;
        private bool _resumeAfterTimelineDrag;
        private int _lastDragSeekSeq = -1;
        private bool _speedMenuOpen;
        private Rect _barRect;
        private Rect _speedMenuRect;
        private Rect _speedButtonScreenRect;

        public static bool IsPointerOverHud { get; private set; }

        public void Draw(SettingsTheme theme)
        {
            EnsureTexture();
            IsPointerOverHud = false;

            // 녹화/저장 토스트는 일반 플레이 중에도 표시합니다.
            string toast = ReplayRecorder.ActiveToast;
            if (!string.IsNullOrEmpty(toast) && !ReplayVideoExporter.IsExporting)
            {
                DrawToast(theme, toast);
            }

            if (!ReplayPlayer.IsPlaying)
            {
                _speedMenuOpen = false;
                return;
            }

            if (ReplayVideoExporter.ShowProgressBarOverlay)
            {
                DrawVideoProgressBar(ReplayVideoExporter.Progress01);
            }

            if (ReplayVideoExporter.IsExporting || ReplayPlayer.HideHud)
            {
                _speedMenuOpen = false;
                return;
            }

            if (ReplayPlayer.IsLoadingYouTubeStream)
            {
                DrawYouTubeStreamLoadingBadge(theme);
            }

            DrawGhostBadge(theme);
            DrawBottomControlBar(theme);

            if (_speedMenuOpen)
            {
                DrawSpeedDropdownPopup(theme);
            }

            UpdatePointerHoverState();
        }

        private void DrawBottomControlBar(SettingsTheme theme)
        {
            float barWidth = Mathf.Min(Screen.width - 40f, 1080f);
            float barHeight = 110f;
            float x = (Screen.width - barWidth) * 0.5f;
            float y = Screen.height - barHeight - 16f;

            _barRect = new Rect(x, y, barWidth, barHeight);
            GUILayout.BeginArea(_barRect, theme.Section);

            // 1행: 좌측 곡 제목 · 중앙 시간/타일(또는 자동 복귀 안내) · 우측 유틸 버튼
            GUILayout.BeginHorizontal();
            string title = ReplayPlayer.CurrentReplay != null ? ReplayPlayer.CurrentReplay.Header.GetDisplayTitle() : "Replay";
            GUILayout.Label(title, theme.RowName, GUILayout.MaxWidth(barWidth * 0.34f));

            GUILayout.FlexibleSpace();

            int curTile = ReplayPlayer.GetLiveCurrentTile();
            int totalTiles = ReplayPlayer.GetLiveTotalTiles();
            int startTile = ReplayPlayer.GetRecordedStartTile();
            int endTile = ReplayPlayer.GetRecordedEndTile();
            string cpPrefix = startTile > 0 ? $"CP {startTile}  ·  " : string.Empty;
            string tileRangeInfo = endTile < totalTiles
                ? $"{curTile}/{endTile} ({totalTiles})"
                : $"{curTile}/{totalTiles}";
            string centerInfo = ReplayPlayer.HasReachedEnd
                ? $"{Loc.T("replay.hud.ended")}  ·  {cpPrefix}{FormatTime(ReplayPlayer.CurrentSongPos)} / {FormatTime(ReplayPlayer.TotalDuration)}  ·  {tileRangeInfo}"
                : $"{cpPrefix}{FormatTime(ReplayPlayer.CurrentSongPos)} / {FormatTime(ReplayPlayer.TotalDuration)}  ·  {tileRangeInfo}";
            GUILayout.Label(centerInfo, theme.RowDesc);

            GUILayout.FlexibleSpace();

            if (ReplayPlayer.IsFreeCameraActive)
            {
                if (GUILayout.Button(Loc.T("replay.hud.reset_cam"), theme.Button))
                {
                    ReplayPlayer.ResetFreeCamera();
                }
            }
            if (GUILayout.Button(Loc.T("replay.hud.hide"), theme.Button))
            {
                ReplayPlayer.ToggleHudHidden();
            }
            if (GUILayout.Button(Loc.T("replay.hud.restart"), theme.Button))
            {
                ReplayPlayer.RestartReplay();
            }
            if (GUILayout.Button(Loc.T("replay.hud.exit"), theme.DangerButton))
            {
                ReplayPlayer.ExitToHub();
            }
            GUILayout.EndHorizontal();

            // 2행: 타임라인 시크 바 (체크포인트 기록은 녹화 구간 startTile..endTile 기준으로 매핑)
            Rect trackRect = GUILayoutUtility.GetRect(barWidth - 32f, 20f, GUILayout.ExpandWidth(true), GUILayout.Height(20f));
            DrawTimelineTrack(trackRect, curTile, startTile, endTile);

            GUILayout.Space(4f);

            // 3행: 좌측 배속 드롭다운 · 중앙(<< / < / 재생·일시정지 / > / >>) · 우측 오버레이 토글
            GUILayout.BeginHorizontal();

            string speedLabel = string.Format(
                CultureInfo.InvariantCulture,
                "{0} {1:0.##}x {2}",
                Loc.T("replay.hud.speed"),
                ReplayPlayer.PlaybackSpeed,
                _speedMenuOpen ? "▲" : "▾");
            if (GUILayout.Button(speedLabel, _speedMenuOpen ? theme.SegOn : theme.Button, GUILayout.MinWidth(96f)))
            {
                _speedMenuOpen = !_speedMenuOpen;
            }
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                Rect localBtn = GUILayoutUtility.GetLastRect();
                _speedButtonScreenRect = new Rect(_barRect.x + localBtn.x, _barRect.y + localBtn.y, localBtn.width, localBtn.height);
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button("<<", theme.Button, GUILayout.MinWidth(42f)))
            {
                ReplayPlayer.SeekToStart();
            }
            GUILayout.Space(4f);
            if (GUILayout.Button("<", theme.Button, GUILayout.MinWidth(40f)))
            {
                ReplayPlayer.StepTile(-1);
            }
            GUILayout.Space(4f);
            if (GUILayout.Button(ReplayPlayer.IsPaused ? Loc.T("replay.hud.play") : Loc.T("replay.hud.pause"), theme.ButtonOn, GUILayout.MinWidth(84f)))
            {
                ReplayPlayer.TogglePause();
            }
            GUILayout.Space(4f);
            if (GUILayout.Button(">", theme.Button, GUILayout.MinWidth(40f)))
            {
                ReplayPlayer.StepTile(1);
            }
            GUILayout.Space(4f);
            if (GUILayout.Button(">>", theme.Button, GUILayout.MinWidth(42f)))
            {
                ReplayPlayer.SeekToEnd();
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button(
                Loc.T("replay.hud.display_metrics"),
                ReplayPlayer.ShowDisplayMetrics ? theme.PillOn : theme.PillOff))
            {
                ReplayPlayer.ToggleDisplayMetrics();
            }

            if (GUILayout.Button(
                Loc.T("replay.hud.judgement"),
                ReplayPlayer.ShowJudgementCounter ? theme.PillOn : theme.PillOff))
            {
                ReplayPlayer.ToggleJudgementCounter();
            }

            if (GUILayout.Button(
                Loc.T("replay.hud.combo"),
                ReplayPlayer.ShowComboCounter ? theme.PillOn : theme.PillOff))
            {
                ReplayPlayer.ToggleComboCounter();
            }

            if (GUILayout.Button(
                Loc.T("replay.hud.progress_bar"),
                ReplayPlayer.ShowProgressBar ? theme.PillOn : theme.PillOff))
            {
                ReplayPlayer.ToggleProgressBar();
            }

            if (ReplayPlayer.Ghost.HasGhost)
            {
                if (GUILayout.Button(
                    Loc.T("replay.hud.ghost"),
                    ReplayPlayer.Ghost.Enabled ? theme.PillOn : theme.PillOff))
                {
                    ReplayPlayer.ToggleGhost();
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        private void DrawSpeedDropdownPopup(SettingsTheme theme)
        {
            float popupWidth = Mathf.Max(108f, _speedButtonScreenRect.width);
            float rowHeight = 28f;
            float popupHeight = SpeedPresets.Length * (rowHeight + 2f) + 18f;
            float x = _speedButtonScreenRect.x > 0f ? _speedButtonScreenRect.x : _barRect.x + 16f;
            float y = _barRect.y - popupHeight - 6f;

            _speedMenuRect = new Rect(x, y, popupWidth, popupHeight);
            GUILayout.BeginArea(_speedMenuRect, theme.Section);

            for (int i = 0; i < SpeedPresets.Length; i++)
            {
                float spd = SpeedPresets[i];
                bool active = Mathf.Abs(ReplayPlayer.PlaybackSpeed - spd) < 0.02f;
                string label = string.Format(CultureInfo.InvariantCulture, "{0:0.##}x", spd);
                if (GUILayout.Button(label, active ? theme.ListOn : theme.ListOff, GUILayout.Height(rowHeight), GUILayout.ExpandWidth(true)))
                {
                    ReplayPlayer.SetSpeed(spd);
                    _speedMenuOpen = false;
                }
            }

            GUILayout.EndArea();

            // 팝업 바깥 클릭 시 드롭다운 닫기
            Event e = Event.current;
            if (e != null && e.type == EventType.MouseDown &&
                !_speedMenuRect.Contains(e.mousePosition) &&
                !_speedButtonScreenRect.Contains(e.mousePosition))
            {
                _speedMenuOpen = false;
            }
        }

        private void UpdatePointerHoverState()
        {
            Vector2 guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            IsPointerOverHud = _draggingTimeline ||
                _barRect.Contains(guiMouse) ||
                (_speedMenuOpen && _speedMenuRect.Contains(guiMouse));
        }

        private void DrawTimelineTrack(Rect rect, int curTile, int startTile, int endTile)
        {
            float barY = rect.y + (rect.height - 6f) * 0.5f;
            var bgRect = new Rect(rect.x, barY, rect.width, 6f);
            int span = Math.Max(1, endTile - startTile);

            Color prev = GUI.color;
            GUI.color = new Color(0.18f, 0.20f, 0.26f, 1f);
            GUI.DrawTexture(bgRect, _solidTex);

            float ratio = Mathf.Clamp01((float)(curTile - startTile) / span);
            var fillRect = new Rect(rect.x, barY, rect.width * ratio, 6f);
            GUI.color = new Color(0.49f, 0.55f, 1.0f, 1f);
            GUI.DrawTexture(fillRect, _solidTex);

            // 미스/실패 마커 표시
            var replay = ReplayPlayer.CurrentReplay;
            if (replay != null && replay.Body != null && replay.Body.Events != null)
            {
                var events = replay.Body.Events;
                GUI.color = new Color(0.95f, 0.35f, 0.38f, 0.9f);
                for (int i = 0; i < events.Count; i++)
                {
                    var ev = events[i];
                    if (ev.EventType == ReplayEventType.Miss ||
                        ev.EventType == ReplayEventType.Overload ||
                        ev.EventType == ReplayEventType.Fail)
                    {
                        float mx = rect.x + Mathf.Clamp01((float)(ev.SeqId - startTile) / span) * rect.width;
                        GUI.DrawTexture(new Rect(mx - 1f, barY - 3f, 2f, 12f), _solidTex);
                    }
                }
            }

            // 플레이헤드 핸들
            float handleX = rect.x + rect.width * ratio;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(handleX - 3f, barY - 4f, 6f, 14f), _solidTex);
            GUI.color = prev;

            Event e = Event.current;
            if (e != null)
            {
                if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
                {
                    _draggingTimeline = true;
                    _resumeAfterTimelineDrag = !ReplayPlayer.IsPaused;
                    if (_resumeAfterTimelineDrag)
                    {
                        ReplayPlayer.SetPaused(true);
                    }
                    _lastDragSeekSeq = -1;
                    float norm = Mathf.Clamp01((e.mousePosition.x - rect.x) / Math.Max(1f, rect.width));
                    int targetSeq = Mathf.Clamp(startTile + Mathf.RoundToInt(norm * span), startTile, endTile);
                    _lastDragSeekSeq = targetSeq;
                    ReplayPlayer.SeekToTile(targetSeq);
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && _draggingTimeline)
                {
                    float norm = Mathf.Clamp01((e.mousePosition.x - rect.x) / Math.Max(1f, rect.width));
                    int targetSeq = Mathf.Clamp(startTile + Mathf.RoundToInt(norm * span), startTile, endTile);
                    if (targetSeq != _lastDragSeekSeq)
                    {
                        _lastDragSeekSeq = targetSeq;
                        ReplayPlayer.SeekToTile(targetSeq);
                    }
                    e.Use();
                }
                else if (e.type == EventType.MouseUp && _draggingTimeline)
                {
                    FinishTimelineDrag();
                    e.Use();
                }
            }

            if (_draggingTimeline && !Input.GetMouseButton(0))
            {
                FinishTimelineDrag();
            }
        }

        private void FinishTimelineDrag()
        {
            _draggingTimeline = false;
            _lastDragSeekSeq = -1;
            if (_resumeAfterTimelineDrag)
            {
                _resumeAfterTimelineDrag = false;
                ReplayPlayer.SetPaused(false);
            }
        }

        private static void DrawYouTubeStreamLoadingBadge(SettingsTheme theme)
        {
            float width = Mathf.Min(420f, Screen.width - 40f);
            var rect = new Rect((Screen.width - width) * 0.5f, 20f, width, 42f);
            GUILayout.BeginArea(rect, theme.UpdateBanner);
            GUILayout.Label(Loc.T("replay.hud.loading_youtubestream"), theme.RowName);
            GUILayout.EndArea();
        }

        private static void DrawGhostBadge(SettingsTheme theme)
        {
            var ghost = ReplayPlayer.Ghost;
            if (!ghost.HasGhost || !ghost.Enabled)
            {
                return;
            }

            var rect = new Rect(Screen.width - 310f, 16f, 294f, 54f);
            GUILayout.BeginArea(rect, theme.Section);
            int tileDelta = ReplayPlayer.GetLiveCurrentTile() - ghost.CurrentGhostSeqId;
            string status = ghost.GhostFinished
                ? Loc.T("replay.ghost.finished")
                : string.Format(CultureInfo.InvariantCulture, "Tile {0:+0;-0;0}  |  X-ACC {1:0.00}%", tileDelta, ghost.CurrentGhostXAcc);
            GUILayout.Label($"Ghost · {ghost.GhostData.Header.GetDisplayTitle()}", theme.RowName);
            GUILayout.Label(status, theme.RowDesc);
            GUILayout.EndArea();
        }

        private static void DrawToast(SettingsTheme theme, string message)
        {
            float width = Mathf.Min(480f, Screen.width - 40f);
            var rect = new Rect(Screen.width - width - 20f, 20f, width, 42f);
            GUILayout.BeginArea(rect, theme.UpdateBanner);
            GUILayout.Label(message, theme.RowName);
            GUILayout.EndArea();
        }

        private void DrawVideoProgressBar(float progress)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, 6f), _solidTex);
            GUI.color = new Color(0.49f, 0.55f, 1.0f, 0.95f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width * Mathf.Clamp01(progress), 6f), _solidTex);
            GUI.color = prev;
        }

        private static string FormatTime(double seconds)
        {
            if (seconds < 0d || double.IsNaN(seconds)) seconds = 0d;
            int total = (int)seconds;
            return $"{total / 60}:{total % 60:00}";
        }

        private void EnsureTexture()
        {
            if (_solidTex != null) return;
            _solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            _solidTex.SetPixel(0, 0, Color.white);
            _solidTex.Apply(false, false);
        }

        public void Dispose()
        {
            if (_solidTex != null)
            {
                UnityEngine.Object.Destroy(_solidTex);
                _solidTex = null;
            }
        }
    }
}
