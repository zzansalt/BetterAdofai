using System;
using System.Collections.Generic;
using System.Globalization;
using BetterAdofai.Core;
using BetterAdofai.UI;
using UnityEngine;

namespace BetterAdofai.Modules.Replay
{
    public sealed class ReplayDivergencePoint
    {
        public int SeqId;
        public float OffsetA;
        public float OffsetB;
        public HitMargin MarginA;
        public HitMargin MarginB;
        public float Score;
    }

    public sealed class ReplayComparisonReport
    {
        public ReplayData A;
        public ReplayData B;
        public float ProgressDelta;
        public float AccDelta;
        public float XAccDelta;
        public float MeanOffsetDeltaMs;
        public float StdDevDeltaMs;
        public int[] JudgementDeltas = new int[9];
        public List<ReplayDivergencePoint> TopDivergences = new List<ReplayDivergencePoint>();
    }

    /// <summary>
    /// 두 리플레이 기록을 비교해 요약 지표, 9종 판정 분포, 타이밍 오차 그래프(Texture2D),
    /// 주요 차이 구간 Top 5(해당 구간 바로 재생 버튼 포함)를 렌더링합니다.
    /// </summary>
    internal sealed class ReplayCompareView : IDisposable
    {
        private static readonly Color ColorA = new Color(0.345f, 0.651f, 1.0f, 1f); // 얼음 파랑 #58A6FF
        private static readonly Color ColorB = new Color(0.941f, 0.392f, 0.286f, 1f); // 불꽃 주황 #F06449
        private static readonly Color ColorGood = new Color(0.298f, 0.765f, 0.541f, 1f);
        private static readonly Color ColorBad = new Color(0.95f, 0.45f, 0.48f, 1f);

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

        private ReplayComparisonReport _report;
        private Texture2D _chartTexture;
        private Vector2 _scrollPos;

        public bool HasReport => _report != null;

        public static ReplayComparisonReport BuildReport(ReplayData a, ReplayData b)
        {
            if (a == null || b == null)
            {
                return null;
            }

            var ha = a.Header;
            var hb = b.Header;
            var report = new ReplayComparisonReport
            {
                A = a,
                B = b,
                ProgressDelta = ha.ProgressPercent - hb.ProgressPercent,
                AccDelta = ha.AccuracyPercent - hb.AccuracyPercent,
                XAccDelta = ha.XAccuracyPercent - hb.XAccuracyPercent,
                MeanOffsetDeltaMs = ha.MeanOffsetMs - hb.MeanOffsetMs,
                StdDevDeltaMs = ha.StdDevOffsetMs - hb.StdDevOffsetMs
            };

            for (int i = 0; i < 9; i++)
            {
                int ca = ha.JudgementCounts != null && i < ha.JudgementCounts.Length ? ha.JudgementCounts[i] : 0;
                int cb = hb.JudgementCounts != null && i < hb.JudgementCounts.Length ? hb.JudgementCounts[i] : 0;
                report.JudgementDeltas[i] = ca - cb;
            }

            var mapA = BuildTileEventMap(a.Body != null ? a.Body.Events : null);
            var mapB = BuildTileEventMap(b.Body != null ? b.Body.Events : null);

            var allSeqs = new HashSet<int>(mapA.Keys);
            foreach (int seq in mapB.Keys)
            {
                allSeqs.Add(seq);
            }

            var points = new List<ReplayDivergencePoint>(allSeqs.Count);
            foreach (int seq in allSeqs)
            {
                bool hasA = mapA.TryGetValue(seq, out ReplayEvent evA);
                bool hasB = mapB.TryGetValue(seq, out ReplayEvent evB);
                if (!hasA || !hasB)
                {
                    continue;
                }

                int sevA = MarginSeverity((HitMargin)evA.HitMargin);
                int sevB = MarginSeverity((HitMargin)evB.HitMargin);
                float offsetDiff = Math.Abs(evA.OffsetMs - evB.OffsetMs);
                float score = Math.Abs(sevA - sevB) * 25f + offsetDiff;
                if (score < 5f)
                {
                    continue;
                }

                points.Add(new ReplayDivergencePoint
                {
                    SeqId = seq,
                    OffsetA = evA.OffsetMs,
                    OffsetB = evB.OffsetMs,
                    MarginA = (HitMargin)evA.HitMargin,
                    MarginB = (HitMargin)evB.HitMargin,
                    Score = score
                });
            }

            points.Sort((x, y) => y.Score.CompareTo(x.Score));
            int take = Math.Min(5, points.Count);
            for (int i = 0; i < take; i++)
            {
                report.TopDivergences.Add(points[i]);
            }

            return report;
        }

        public void SetComparison(ReplayData a, ReplayData b)
        {
            ClearChart();
            _report = BuildReport(a, b);
            _scrollPos = Vector2.zero;
            if (_report != null)
            {
                _chartTexture = BuildOffsetChartTexture(_report.A, _report.B, 680, 170);
            }
        }

        public void Draw(SettingsTheme theme, Action<ReplayData, ReplayData, int> onPlayWithGhostAtTile, Action onBack)
        {
            if (_report == null)
            {
                return;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("replay.compare.title"), theme.SectionLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("replay.compare.play_overlay"), theme.ButtonOn))
            {
                onPlayWithGhostAtTile?.Invoke(_report.A, _report.B, 0);
            }
            if (GUILayout.Button(Loc.T("replay.compare.back"), theme.Button))
            {
                onBack?.Invoke();
            }
            GUILayout.EndHorizontal();

            _scrollPos = GUILayout.BeginScrollView(_scrollPos);

            // 요약 비교 헤더
            var ha = _report.A.Header;
            var hb = _report.B.Header;

            GUILayout.BeginVertical(theme.Section);
            GUILayout.BeginHorizontal();
            DrawHeaderLegend(theme, "A", ha.GetDisplayTitle(), ha.RecordedAtUtc, ColorA);
            GUILayout.Space(12f);
            DrawHeaderLegend(theme, "B", hb.GetDisplayTitle(), hb.RecordedAtUtc, ColorB);
            GUILayout.EndHorizontal();

            GUILayout.Box(GUIContent.none, theme.Divider, GUILayout.ExpandWidth(true));

            DrawMetricCompareRow(theme, Loc.T("display.preset.progress"),
                $"{ha.ProgressPercent:0.00}%", $"{hb.ProgressPercent:0.00}%",
                FormatDelta(_report.ProgressDelta, "%"), _report.ProgressDelta >= 0f);
            DrawMetricCompareRow(theme, Loc.T("display.preset.acc"),
                $"{ha.AccuracyPercent:0.00}%", $"{hb.AccuracyPercent:0.00}%",
                FormatDelta(_report.AccDelta, "%"), _report.AccDelta >= 0f);
            DrawMetricCompareRow(theme, Loc.T("display.preset.xacc"),
                $"{ha.XAccuracyPercent:0.00}%", $"{hb.XAccuracyPercent:0.00}%",
                FormatDelta(_report.XAccDelta, "%"), _report.XAccDelta >= 0f);
            DrawMetricCompareRow(theme, Loc.T("replay.compare.mean_offset"),
                $"{ha.MeanOffsetMs:+0.0;-0.0;0.0} ms", $"{hb.MeanOffsetMs:+0.0;-0.0;0.0} ms",
                FormatDelta(_report.MeanOffsetDeltaMs, " ms"), Math.Abs(ha.MeanOffsetMs) <= Math.Abs(hb.MeanOffsetMs));
            DrawMetricCompareRow(theme, Loc.T("replay.compare.stability"),
                $"{ha.StdDevOffsetMs:0.0} ms", $"{hb.StdDevOffsetMs:0.0} ms",
                FormatDelta(_report.StdDevDeltaMs, " ms"), ha.StdDevOffsetMs <= hb.StdDevOffsetMs);
            GUILayout.EndVertical();

            // 오차 타임라인 차트
            if (_chartTexture != null)
            {
                GUILayout.BeginVertical(theme.Section);
                GUILayout.Label(Loc.T("replay.compare.offset_chart"), theme.SectionLabel);
                GUILayout.Space(4f);
                Rect chartRect = GUILayoutUtility.GetRect(680f, 170f, GUILayout.ExpandWidth(true), GUILayout.Height(170f));
                GUI.DrawTexture(chartRect, _chartTexture, ScaleMode.StretchToFill);
                GUILayout.EndVertical();
            }

            // 9종 판정 분포 비교
            GUILayout.BeginVertical(theme.Section);
            GUILayout.Label(Loc.T("replay.compare.judgements"), theme.SectionLabel);
            for (int i = 0; i < 9; i++)
            {
                int ca = ha.JudgementCounts[i];
                int cb = hb.JudgementCounts[i];
                int diff = _report.JudgementDeltas[i];
                bool goodIsHigher = i == 4; // Perfect(4)은 높을수록 좋음
                bool isGood = diff == 0 || (goodIsHigher ? diff > 0 : diff < 0);
                DrawMetricCompareRow(theme, Loc.T(JudgementLabelKeys[i]),
                    ca.ToString(CultureInfo.InvariantCulture),
                    cb.ToString(CultureInfo.InvariantCulture),
                    diff == 0 ? "0" : (diff > 0 ? "+" + diff : diff.ToString(CultureInfo.InvariantCulture)),
                    isGood);
            }
            GUILayout.EndVertical();

            // 주요 차이 구간 Top 5
            if (_report.TopDivergences.Count > 0)
            {
                GUILayout.BeginVertical(theme.Section);
                GUILayout.Label(Loc.T("replay.compare.top_diff"), theme.SectionLabel);
                for (int i = 0; i < _report.TopDivergences.Count; i++)
                {
                    var pt = _report.TopDivergences[i];
                    GUILayout.BeginHorizontal(theme.ItemCard);
                    GUILayout.Label($"#{pt.SeqId}", theme.RowName, GUILayout.Width(64f));
                    GUILayout.Label($"A: {pt.MarginA} ({pt.OffsetA:+0.0;-0.0;0.0}ms)", theme.RowDesc, GUILayout.Width(200f));
                    GUILayout.Label($"B: {pt.MarginB} ({pt.OffsetB:+0.0;-0.0;0.0}ms)", theme.RowDesc, GUILayout.Width(200f));
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(Loc.T("replay.compare.jump_play"), theme.Button))
                    {
                        int jumpSeq = Math.Max(0, pt.SeqId - 8);
                        onPlayWithGhostAtTile?.Invoke(_report.A, _report.B, jumpSeq);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();
        }

        private static void DrawHeaderLegend(SettingsTheme theme, string tag, string title, string recordedUtc, Color accent)
        {
            GUILayout.BeginVertical(theme.ItemCard, GUILayout.ExpandWidth(true));
            Color prev = GUI.contentColor;
            GUI.contentColor = accent;
            GUILayout.Label($"[{tag}] {title}", theme.RowName);
            GUI.contentColor = prev;
            string dateText = recordedUtc ?? string.Empty;
            if (DateTime.TryParse(recordedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dt))
            {
                dateText = dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            }
            GUILayout.Label(dateText, theme.RowDesc);
            GUILayout.EndVertical();
        }

        private static void DrawMetricCompareRow(SettingsTheme theme, string label, string valA, string valB, string delta, bool good)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, theme.RowName, GUILayout.Width(140f));
            GUILayout.Label(valA, theme.Value, GUILayout.Width(120f));
            GUILayout.Label(valB, theme.Value, GUILayout.Width(120f));
            Color prev = GUI.contentColor;
            GUI.contentColor = delta == "0" || delta == "0.00%" || delta == "0.0 ms" ? new Color(0.6f, 0.63f, 0.7f, 1f) : (good ? ColorGood : ColorBad);
            GUILayout.Label(delta, theme.Value, GUILayout.Width(100f));
            GUI.contentColor = prev;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private static Texture2D BuildOffsetChartTexture(ReplayData a, ReplayData b, int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };

            var bg = new Color32(15, 17, 22, 255);
            var grid = new Color32(42, 46, 56, 255);
            var zeroLine = new Color32(82, 88, 104, 255);
            var pixels = new Color32[width * height];

            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = bg;
            }

            int midY = height / 2;
            int quarter = height / 4;
            for (int x = 0; x < width; x++)
            {
                pixels[midY * width + x] = zeroLine;
                pixels[(midY + quarter) * width + x] = grid;
                pixels[(midY - quarter) * width + x] = grid;
            }

            int maxTile = Math.Max(1, Math.Max(a.Header.TotalTiles, b.Header.TotalTiles));
            PlotEvents(pixels, width, height, a.Body != null ? a.Body.Events : null, maxTile, ColorA);
            PlotEvents(pixels, width, height, b.Body != null ? b.Body.Events : null, maxTile, ColorB);

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static void PlotEvents(Color32[] pixels, int width, int height, List<ReplayEvent> events, int maxTile, Color color)
        {
            if (events == null || events.Count == 0)
            {
                return;
            }

            Color32 c = color;
            float maxOffsetMs = 120f;
            int midY = height / 2;

            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                if (ev.EventType != ReplayEventType.Hit && ev.EventType != ReplayEventType.Miss)
                {
                    continue;
                }

                int px = Mathf.Clamp(Mathf.RoundToInt((float)ev.SeqId / maxTile * (width - 8)) + 4, 2, width - 3);
                float normY = Mathf.Clamp(ev.OffsetMs / maxOffsetMs, -1f, 1f);
                int py = Mathf.Clamp(midY + Mathf.RoundToInt(normY * (midY - 8)), 2, height - 3);

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        pixels[(py + dy) * width + (px + dx)] = c;
                    }
                }
            }
        }

        private static Dictionary<int, ReplayEvent> BuildTileEventMap(List<ReplayEvent> events)
        {
            var map = new Dictionary<int, ReplayEvent>();
            if (events == null)
            {
                return map;
            }

            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                if (ev.EventType == ReplayEventType.Hit ||
                    ev.EventType == ReplayEventType.Miss ||
                    ev.EventType == ReplayEventType.Overload)
                {
                    map[ev.SeqId] = ev;
                }
            }

            return map;
        }

        private static int MarginSeverity(HitMargin margin)
        {
            switch (margin)
            {
                case HitMargin.XPerfect:
                case HitMargin.PerfectMinus:
                case HitMargin.PerfectPlus: return 0;
                case HitMargin.EarlyPerfect:
                case HitMargin.LatePerfect: return 1;
                case HitMargin.VeryEarly:
                case HitMargin.VeryLate: return 2;
                case HitMargin.TooEarly:
                case HitMargin.TooLate: return 3;
                default: return 4;
            }
        }

        private static string FormatDelta(float value, string suffix)
        {
            if (Math.Abs(value) < 0.005f)
            {
                return "0" + suffix;
            }

            return string.Format(CultureInfo.InvariantCulture, "{0:+0.00;-0.00}{1}", value, suffix);
        }

        private void ClearChart()
        {
            if (_chartTexture != null)
            {
                UnityEngine.Object.Destroy(_chartTexture);
                _chartTexture = null;
            }
        }

        public void Dispose()
        {
            ClearChart();
            _report = null;
        }
    }
}
