using System;
using System.Collections.Generic;

namespace BetterAdofai.Modules.Replay
{
    public enum ReplaySourceType
    {
        Official = 0,
        Custom = 1,
        Editor = 2
    }

    public enum ReplayResult
    {
        Aborted = 0,
        Failed = 1,
        Cleared = 2
    }

    public enum ReplayEventType
    {
        Hit = 0,
        HoldRelease = 1,
        Miss = 2,
        Overload = 3,
        Checkpoint = 4,
        Fail = 5,
        Win = 6
    }

    /// <summary>
    /// .bareplay 파일 앞부분에 비압축 JSON으로 저장되는 경량 헤더.
    /// 본문 압축을 풀지 않고도 수천 개의 리플레이 목록을 즉시 스캔할 수 있습니다.
    /// </summary>
    [Serializable]
    public sealed class ReplayHeader
    {
        public string Id = string.Empty;
        public int FormatVersion = 1;
        public string RecordedAtUtc = string.Empty;

        public ReplaySourceType SourceType;
        public string MapKey = string.Empty;
        public string WorldString = string.Empty;
        public int WorldIndex = -1;
        public string SceneName = string.Empty;
        public string LevelPath = string.Empty;
        public string LevelHash = string.Empty;

        public string Song = string.Empty;
        public string Artist = string.Empty;
        public string Author = string.Empty;

        public int Difficulty;
        public float SpeedMultiplier = 1f;
        public int StartCheckpoint;
        public bool NoFail;

        public ReplayResult Result;
        public int StartSeqId;
        public int EndSeqId;
        public int TotalTiles;
        public float ProgressPercent;
        public float AccuracyPercent = 100f;
        public float XAccuracyPercent = 100f;
        public double DurationSeconds;

        // 순서: 놓침, 느림!!, 느림!, 느림, 정확, 빠름, 빠름!, 빠름!!, 과부하
        public int[] JudgementCounts = new int[9];
        public float MeanOffsetMs;
        public float StdDevOffsetMs;
        public double CalibrationInputMs;

        public bool IsManualSave;
        public bool HasEmbeddedLevelJson;

        public string GetDisplayTitle()
        {
            if (!string.IsNullOrWhiteSpace(Song))
            {
                string trimmedSong = Song.Trim();
                return !string.IsNullOrWhiteSpace(Artist) ? $"{trimmedSong} - {Artist.Trim()}" : trimmedSong;
            }

            if (!string.IsNullOrWhiteSpace(WorldString))
            {
                return WorldString.Trim();
            }

            if (!string.IsNullOrWhiteSpace(LevelPath))
            {
                return System.IO.Path.GetFileNameWithoutExtension(LevelPath);
            }

            return !string.IsNullOrWhiteSpace(SceneName) ? SceneName.Trim() : "Untitled";
        }

        public string GetFormattedDisplayName(DateTime recordedLocal)
        {
            string stamp = recordedLocal != DateTime.MinValue
                ? recordedLocal.ToString("yyyyMMdd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
                : DateTime.Now.ToString("yyyyMMdd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            return $"{stamp} {GetDisplayTitle()}";
        }
    }

    [Serializable]
    public sealed class ReplayEvent
    {
        public double SongPos;
        public int SeqId;
        public ReplayEventType EventType;
        public int HitMargin;
        public float OffsetMs;
        public double PlanetAngle;
        public double FloorAngle;
        public int KeyCode;
        public int PlayerId;
    }

    [Serializable]
    public sealed class ReplayFrame
    {
        public double SongPos;
        public int SeqId;
        public float PivotX;
        public float PivotY;
        public float OrbitX;
        public float OrbitY;
        public float Angle;
        public float Acc;
        public float XAcc;
        public float TileBpm;
        public float CurrentBpm;
        public int Kps;
    }

    [Serializable]
    public sealed class ReplayBody
    {
        public List<ReplayEvent> Events = new List<ReplayEvent>();
        public List<ReplayFrame> Frames = new List<ReplayFrame>();
        public string EmbeddedLevelJson;
    }

    public sealed class ReplayData
    {
        public ReplayHeader Header = new ReplayHeader();
        public ReplayBody Body = new ReplayBody();
        public string FilePath;
    }

    public sealed class ReplayListEntry
    {
        public ReplayHeader Header;
        public string FilePath;
        public long FileSizeBytes;
        public DateTime RecordedAtLocal;
    }

    internal static class ReplayJudgementHelper
    {
        public const int SlotCount = 9;

        public static int ToSlotIndex(HitMargin margin)
        {
            switch (margin)
            {
                case HitMargin.FailMiss: return 0;
                case HitMargin.TooLate: return 1;
                case HitMargin.VeryLate: return 2;
                case HitMargin.LatePerfect: return 3;
                case HitMargin.PerfectMinus:
                case HitMargin.XPerfect:
                case HitMargin.PerfectPlus: return 4;
                case HitMargin.EarlyPerfect: return 5;
                case HitMargin.VeryEarly: return 6;
                case HitMargin.TooEarly: return 7;
                case HitMargin.FailOverload: return 8;
                default: return -1;
            }
        }

        public static void ComputeOffsetStats(List<ReplayEvent> events, out float meanMs, out float stdDevMs)
        {
            meanMs = 0f;
            stdDevMs = 0f;
            if (events == null || events.Count == 0)
            {
                return;
            }

            double sum = 0d;
            int count = 0;
            for (int i = 0; i < events.Count; i++)
            {
                ReplayEvent ev = events[i];
                if (ev.EventType != ReplayEventType.Hit)
                {
                    continue;
                }

                if (float.IsNaN(ev.OffsetMs) || float.IsInfinity(ev.OffsetMs))
                {
                    continue;
                }

                sum += ev.OffsetMs;
                count++;
            }

            if (count == 0)
            {
                return;
            }

            double mean = sum / count;
            double sqSum = 0d;
            for (int i = 0; i < events.Count; i++)
            {
                ReplayEvent ev = events[i];
                if (ev.EventType != ReplayEventType.Hit || float.IsNaN(ev.OffsetMs) || float.IsInfinity(ev.OffsetMs))
                {
                    continue;
                }

                double diff = ev.OffsetMs - mean;
                sqSum += diff * diff;
            }

            meanMs = (float)mean;
            stdDevMs = (float)Math.Sqrt(sqSum / count);
        }
    }
}
