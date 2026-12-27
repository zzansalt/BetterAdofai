using System;
using System.Globalization;
using BetterAdofai.Core;
using BetterAdofai.UI;
using UnityEngine;

namespace BetterAdofai.Modules.Replay
{
    /// <summary>
    /// 리플레이 재생 중 하단 컨트롤 바(재생/일시정지, 프레임 단위 이동, 타임라인 시크 바, 배속,
    /// 고스트/지표/판정 카운터 토글, HUD 숨기기) 및 상단 고스트 델타·저장 토스트를 그립니다.
    /// </summary>
    internal sealed class ReplayPlaybackHUD
    {
        private static readonly float[] SpeedPresets = { 0.25f, 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f };

        private Texture2D _solidTex;
        private bool _draggingTimeline;

        public void Draw(SettingsTheme theme)
        {
            EnsureTexture();

            // 녹화/저장 토스트는 일반 플레이 중에도 표시합니다.
            string toast = ReplayRecorder.ActiveToast;
            if (!string.IsNullOrEmpty(toast) && !ReplayVideoExporter.IsExporting)
            {
                DrawToast(theme, toast);
            }

            if (!ReplayPlayer.IsPlaying)
            {
                return;
            }

            // 영상 내보내기 중 진행도 바 오버레이 옵션이 켜져 있으면 화면 상단에 깔끔한 진행도 바를 그립니다.
            if (ReplayVideoExporter.ShowProgressBarOverlay)
            {
                DrawVideoProgressBar(ReplayVideoExporter.Progress01);
            }

            if (ReplayVideoExporter.IsExporting || ReplayPlayer.HideHud)
            {
                return;
            }

            DrawGhostBadge(theme);
            DrawBottomControlBar(theme);
        }

        private void DrawBottomControlBar(SettingsTheme theme)
        {
            float barWidth = Mathf.Min(Screen.width - 40f, 1080f);
            float barHeight = 112f;
            float x = (Screen.width - barWidth) * 0.5f;
            float y = Screen.height - barHeight - 20f;

            var rect = new Rect(x, y, barWidth, barHeight);
            GUILayout.BeginArea(rect, theme.Section);

            // 1행: 곡 제목 + 현재 타일/시간 + 배속 + 나가기
            GUILayout.BeginHorizontal();
            string title = ReplayPlayer.CurrentReplay != null ? ReplayPlayer.CurrentReplay.Header.GetDisplayTitle() : "Replay";
            GUILayout.Label(title, theme.RowName, GUILayout.MaxWidth(barWidth * 0.38f));

            int curTile = ReplayPlayer.GetLiveCurrentTile();
            int totalTiles = ReplayPlayer.GetLiveTotalTiles();
            string timeText = $"{FormatTime(ReplayPlayer.CurrentSongPos)} / {FormatTime(ReplayPlayer.TotalDuration)}  ·  {curTile}/{totalTiles}";
            GUILayout.Label(timeText, theme.RowDesc);

            GUILayout.FlexibleSpace();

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

            // 2행: 타임라인 시크 바 (실패/미스 마커 포함)
            Rect trackRect = GUILayoutUtility.GetRect(barWidth - 32f, 20f, GUILayout.ExpandWidth(true), GUILayout.Height(20f));
            DrawTimelineTrack(trackRect, curTile, totalTiles);

            GUILayout.Space(4f);

            // 3행: 재생·프레임 이동·배속·지표/판정/고스트 토글
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ReplayPlayer.IsPaused ? Loc.T("replay.hud.play") : Loc.T("replay.hud.pause"), theme.ButtonOn, GUILayout.MinWidth(64f)))
            {
                ReplayPlayer.TogglePause();
            }
            if (GUILayout.Button("◀ -1f", theme.Button))
            {
                ReplayPlayer.StepFrame(-1);
            }
            if (GUILayout.Button("+1f ▶", theme.Button))
            {
                ReplayPlayer.StepFrame(1);
            }

            GUILayout.Space(8f);
            for (int i = 0; i < SpeedPresets.Length; i++)
            {
                float spd = SpeedPresets[i];
                bool active = Mathf.Abs(ReplayPlayer.PlaybackSpeed - spd) < 0.02f;
                string label = string.Format(CultureInfo.InvariantCulture, "{0:0.##}x", spd);
                if (GUILayout.Button(label, active ? theme.SegOn : theme.SegOff))
                {
                    ReplayPlayer.SetSpeed(spd);
                }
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

        private void DrawTimelineTrack(Rect rect, int curTile, int totalTiles)
        {
            float barY = rect.y + (rect.height - 6f) * 0.5f;
            var bgRect = new Rect(rect.x, barY, rect.width, 6f);

            Color prev = GUI.color;
            GUI.color = new Color(0.18f, 0.20f, 0.26f, 1f);
            GUI.DrawTexture(bgRect, _solidTex);

            float ratio = totalTiles > 0 ? Mathf.Clamp01((float)curTile / totalTiles) : 0f;
            var fillRect = new Rect(rect.x, barY, rect.width * ratio, 6f);
            GUI.color = new Color(0.49f, 0.55f, 1.0f, 1f);
            GUI.DrawTexture(fillRect, _solidTex);

            // 미스/실패 마커 표시
            var replay = ReplayPlayer.CurrentReplay;
            if (replay != null && replay.Body != null && replay.Body.Events != null && totalTiles > 0)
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
                        float mx = rect.x + Mathf.Clamp01((float)ev.SeqId / totalTiles) * rect.width;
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
                    float norm = Mathf.Clamp01((e.mousePosition.x - rect.x) / Mathf.Max(1f, rect.width));
                    ReplayPlayer.SeekToNormalized(norm);
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && _draggingTimeline)
                {
                    float norm = Mathf.Clamp01((e.mousePosition.x - rect.x) / Mathf.Max(1f, rect.width));
                    ReplayPlayer.SeekToNormalized(norm);
                    e.Use();
                }
                else if (e.type == EventType.MouseUp && _draggingTimeline)
                {
                    _draggingTimeline = false;
                    e.Use();
                }
            }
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
