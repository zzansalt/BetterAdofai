using System;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace BetterAdofai.Modules.Replay
{
    /// <summary>
    /// 영상 제작 및 분석용 데이터 내보내기 (JSON 텔레메트리, CSV 판정/프레임 로그, ASS 자막 오버레이).
    /// </summary>
    public static class ReplayExporter
    {
        private static readonly UTF8Encoding Utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static string GetExportDirectory(ReplaySettings settings)
        {
            string baseDir = ReplayStorage.ResolveDirectory(settings);
            string exportDir = Path.Combine(baseDir, "Exports");
            Directory.CreateDirectory(exportDir);
            return exportDir;
        }

        public static string ExportJson(ReplayData data, string exportDir)
        {
            Validate(data, exportDir);
            Directory.CreateDirectory(exportDir);

            string baseName = BuildBaseName(data.Header);
            string path = Path.Combine(exportDir, baseName + "_telemetry.json");
            var payload = new
            {
                header = data.Header,
                events = data.Body.Events,
                frames = data.Body.Frames
            };

            string json = JsonConvert.SerializeObject(payload, Formatting.Indented);
            File.WriteAllText(path, json, Utf8NoBom);
            return path;
        }

        public static string ExportCsv(ReplayData data, string exportDir)
        {
            Validate(data, exportDir);
            Directory.CreateDirectory(exportDir);

            string baseName = BuildBaseName(data.Header);
            string hitsPath = Path.Combine(exportDir, baseName + "_hits.csv");
            string framesPath = Path.Combine(exportDir, baseName + "_frames.csv");

            var hitsSb = new StringBuilder(4096);
            hitsSb.AppendLine("song_pos_sec,seq_id,event_type,hit_margin,offset_ms,planet_angle,floor_angle,key_code,player_id");
            var events = data.Body.Events;
            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                hitsSb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "{0:F6},{1},{2},{3},{4:F3},{5:F6},{6:F6},{7},{8}\r\n",
                    ev.SongPos,
                    ev.SeqId,
                    ev.EventType,
                    (HitMargin)ev.HitMargin,
                    ev.OffsetMs,
                    ev.PlanetAngle,
                    ev.FloorAngle,
                    ev.KeyCode,
                    ev.PlayerId);
            }
            File.WriteAllText(hitsPath, hitsSb.ToString(), Utf8Bom);

            var framesSb = new StringBuilder(16384);
            framesSb.AppendLine("song_pos_sec,seq_id,pivot_x,pivot_y,orbit_x,orbit_y,angle,acc_pct,xacc_pct,tile_bpm,current_bpm,kps");
            var frames = data.Body.Frames;
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                framesSb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "{0:F6},{1},{2:F4},{3:F4},{4:F4},{5:F4},{6:F5},{7:F3},{8:F3},{9:F2},{10:F2},{11}\r\n",
                    f.SongPos,
                    f.SeqId,
                    f.PivotX,
                    f.PivotY,
                    f.OrbitX,
                    f.OrbitY,
                    f.Angle,
                    f.Acc,
                    f.XAcc,
                    f.TileBpm,
                    f.CurrentBpm,
                    f.Kps);
            }
            File.WriteAllText(framesPath, framesSb.ToString(), Utf8Bom);

            return hitsPath;
        }

        public static string ExportAssSubtitle(ReplayData data, string exportDir)
        {
            Validate(data, exportDir);
            Directory.CreateDirectory(exportDir);

            string baseName = BuildBaseName(data.Header);
            string path = Path.Combine(exportDir, baseName + "_overlay.ass");

            var sb = new StringBuilder(16384);
            sb.AppendLine("[Script Info]");
            sb.AppendLine("; BetterAdofai Replay Overlay Subtitle");
            sb.AppendLine("ScriptType: v4.00+");
            sb.AppendLine("PlayResX: 1920");
            sb.AppendLine("PlayResY: 1080");
            sb.AppendLine("ScaledBorderAndShadow: yes");
            sb.AppendLine();
            sb.AppendLine("[V4+ Styles]");
            sb.AppendLine("Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding");
            sb.AppendLine("Style: Metrics,Malgun Gothic,34,&H00FFFFFF,&H000000FF,&H00121418,&H90000000,-1,0,0,0,100,100,0,0,1,2.2,1.2,7,36,36,28,1");
            sb.AppendLine("Style: Judgement,Malgun Gothic,28,&H00FFFFFF,&H000000FF,&H00121418,&H90000000,-1,0,0,0,100,100,0,0,1,2.0,1.0,2,36,36,36,1");
            sb.AppendLine();
            sb.AppendLine("[Events]");
            sb.AppendLine("Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text");

            var frames = data.Body.Frames;
            var events = data.Body.Events;
            int totalTiles = Math.Max(1, data.Header.TotalTiles);
            int[] runningCounts = new int[9];
            int evCursor = 0;

            // 약 0.1초 단위로 자막 라인을 생성해 파일 크기를 적정하게 유지하면서도 부드러운 수치 갱신을 제공합니다.
            double lastEmitted = -1d;
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                if (f.SongPos < 0d)
                {
                    continue;
                }

                if (lastEmitted >= 0d && f.SongPos - lastEmitted < 0.095d && i < frames.Count - 1)
                {
                    continue;
                }

                while (evCursor < events.Count && events[evCursor].SongPos <= f.SongPos)
                {
                    int slot = ReplayJudgementHelper.ToSlotIndex((HitMargin)events[evCursor].HitMargin);
                    if (slot >= 0)
                    {
                        runningCounts[slot]++;
                    }
                    evCursor++;
                }

                double start = Math.Max(0d, f.SongPos);
                double end = i + 1 < frames.Count ? Math.Max(start + 0.05d, frames[Math.Min(frames.Count - 1, i + 6)].SongPos) : start + 1.0d;
                float pct = Math.Min(100f, Math.Max(0f, (float)f.SeqId / totalTiles * 100f));

                string startTs = FormatAssTime(start);
                string endTs = FormatAssTime(end);

                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "Dialogue: 0,{0},{1},Metrics,,0,0,0,,{2:0.0}%  |  ACC {3:0.00}%  |  X-ACC {4:0.00}%\\NTile {5}/{6}  |  TBPM {7:0}  |  CBPM {8:0}  |  KPS {9}\r\n",
                    startTs, endTs, pct, f.Acc, f.XAcc, f.SeqId, totalTiles, f.TileBpm, f.CurrentBpm, f.Kps);

                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "Dialogue: 0,{0},{1},Judgement,,0,0,0,,M:{2}  L!!:{3}  L!:{4}  L:{5}  P:{6}  E:{7}  E!:{8}  E!!:{9}  O:{10}\r\n",
                    startTs, endTs,
                    runningCounts[0], runningCounts[1], runningCounts[2], runningCounts[3], runningCounts[4],
                    runningCounts[5], runningCounts[6], runningCounts[7], runningCounts[8]);

                lastEmitted = f.SongPos;
            }

            File.WriteAllText(path, sb.ToString(), Utf8Bom);
            return path;
        }

        private static string FormatAssTime(double seconds)
        {
            if (seconds < 0d || double.IsNaN(seconds)) seconds = 0d;
            int totalCs = (int)Math.Round(seconds * 100d);
            int cs = totalCs % 100;
            int totalSec = totalCs / 100;
            int sec = totalSec % 60;
            int min = (totalSec / 60) % 60;
            int hr = totalSec / 3600;
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}.{3:00}", hr, min, sec, cs);
        }

        private static string BuildBaseName(ReplayHeader h)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string title = h != null ? h.GetDisplayTitle() : "Replay";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(title.Length);
            for (int i = 0; i < title.Length && sb.Length < 32; i++)
            {
                char c = title[i];
                sb.Append(c < 32 || Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            }
            string clean = sb.ToString().Trim(' ', '.');
            if (string.IsNullOrEmpty(clean)) clean = "Replay";
            return $"{stamp}_{clean}";
        }

        private static void Validate(ReplayData data, string exportDir)
        {
            if (data == null || data.Header == null || data.Body == null)
            {
                throw new ArgumentNullException(nameof(data));
            }
            if (string.IsNullOrWhiteSpace(exportDir))
            {
                throw new ArgumentException("Export directory is required.", nameof(exportDir));
            }
        }
    }
}
