using System;
using System.Text;
using UnityEngine;

namespace BetterAdofai.Modules.Display
{
    public sealed class DisplayDataProvider
    {
        private readonly StringBuilder _buffer = new StringBuilder(128);
        private float _smoothedDeltaTime = 1f / 60f;

        public bool IsInGame
        {
            get
            {
                var ctrl = scrController.instance;
                var conductor = scrConductor.instance;
                var lm = scrLevelMaker.instance;

                if (ctrl == null || conductor == null || lm == null || lm.listFloors == null || lm.listFloors.Count == 0)
                {
                    return false;
                }

                // 메뉴/월드 선택 화면(gameworld == false)에서는 숨기고 실제 플레이/진행 중인 레벨에서만 표시합니다.
                if (!ctrl.gameworld)
                {
                    return false;
                }

                if (ADOBase.isLevelSelect || ADOBase.isCLS)
                {
                    return false;
                }

                if (scnEditor.instance != null && !scnEditor.instance.playMode)
                {
                    return false;
                }

                return true;
            }
        }

        public double SongTime { get; private set; }
        public double SongLength { get; private set; }
        public double RemainingTime { get; private set; }

        public int CurrentTile { get; private set; }
        public int TotalTiles { get; private set; }
        public int RemainingTiles { get; private set; }
        public float ProgressPercent { get; private set; }

        public double SongBpm { get; private set; }
        public double TileBpm { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;

        public int Fps { get; private set; }
        public float AccuracyPercent { get; private set; }
        public float XAccuracyPercent { get; private set; }

        public void Update(float deltaTime)
        {
            float dt = deltaTime > 0f ? deltaTime : Time.unscaledDeltaTime;
            if (dt > 0f && dt < 1f)
            {
                _smoothedDeltaTime += (dt - _smoothedDeltaTime) * 0.1f;
                Fps = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, _smoothedDeltaTime));
            }

            SpeedMultiplier = GCS.currentSpeedTrial > 0f ? GCS.currentSpeedTrial : 1f;

            bool inGame = IsInGame;

            var conductor = scrConductor.instance;
            var ctrl = scrController.instance;
            var lm = scrLevelMaker.instance;

            if (inGame && conductor != null)
            {
                try
                {
                    double rawTime = conductor.songposition_minusi;
                    SongTime = rawTime > 0d ? rawTime : 0d;
                }
                catch
                {
                    SongTime = 0d;
                }

                double length = 0d;
                if (conductor.song != null && conductor.song.clip != null)
                {
                    length = conductor.song.clip.length;
                }

                SongLength = length;
                RemainingTime = length > 0d ? Math.Max(0d, length - SongTime) : 0d;
                SongBpm = conductor.bpm;
            }
            else
            {
                SongTime = 0d;
                SongLength = 0d;
                RemainingTime = 0d;
                SongBpm = 0d;
            }

            if (inGame && lm != null && lm.listFloors != null && lm.listFloors.Count > 0)
            {
                TotalTiles = Math.Max(0, lm.listFloors.Count - 1);
            }
            else
            {
                TotalTiles = 0;
            }

            if (inGame && ctrl != null)
            {
                CurrentTile = Math.Max(0, ctrl.currentSeqID);
                RemainingTiles = Math.Max(0, TotalTiles - CurrentTile);

                try
                {
                    ProgressPercent = ctrl.percentComplete * 100f;
                }
                catch
                {
                    ProgressPercent = TotalTiles > 0 ? (float)CurrentTile / TotalTiles * 100f : 0f;
                }

                double floorSpeed = 1d;
                try
                {
                    var floor = ctrl.currFloor;
                    if (floor != null)
                    {
                        floorSpeed = floor.speed;
                    }
                }
                catch
                {
                    floorSpeed = 1d;
                }
                TileBpm = SongBpm * floorSpeed * SpeedMultiplier;

                var mm = ctrl.mistakesManager;
                if (mm != null)
                {
                    try
                    {
                        AccuracyPercent = mm.percentAcc * 100f;
                        XAccuracyPercent = mm.percentXAcc * 100f;
                    }
                    catch
                    {
                        AccuracyPercent = 0f;
                        XAccuracyPercent = 0f;
                    }
                }
                else
                {
                    AccuracyPercent = 0f;
                    XAccuracyPercent = 0f;
                }
            }
            else
            {
                CurrentTile = 0;
                RemainingTiles = 0;
                ProgressPercent = 0f;
                TileBpm = SongBpm * SpeedMultiplier;
                AccuracyPercent = 0f;
                XAccuracyPercent = 0f;
            }
        }

        public string Format(string template)
        {
            if (string.IsNullOrEmpty(template))
            {
                return string.Empty;
            }

            _buffer.Clear();
            int i = 0;
            while (i < template.Length)
            {
                char ch = template[i];
                if (ch == '{')
                {
                    int close = template.IndexOf('}', i + 1);
                    if (close > i + 1)
                    {
                        string token = template.Substring(i + 1, close - i - 1);
                        if (TryResolveToken(token, out string value))
                        {
                            _buffer.Append(value);
                            i = close + 1;
                            continue;
                        }
                    }
                }

                _buffer.Append(ch);
                i++;
            }

            return _buffer.ToString();
        }

        private bool TryResolveToken(string token, out string value)
        {
            switch (token.Trim().ToLowerInvariant())
            {
                case "time":
                    value = FormatTime(SongTime, false);
                    return true;
                case "time_ms":
                    value = FormatTime(SongTime, true);
                    return true;
                case "length":
                    value = FormatTime(SongLength, false);
                    return true;
                case "remain_time":
                    value = FormatTime(RemainingTime, false);
                    return true;
                case "tile":
                    value = CurrentTile.ToString();
                    return true;
                case "tiles":
                case "total_tiles":
                    value = TotalTiles.ToString();
                    return true;
                case "remain":
                case "remain_tiles":
                    value = RemainingTiles.ToString();
                    return true;
                case "progress":
                    value = ProgressPercent.ToString("0.0");
                    return true;
                case "bpm":
                    value = FormatBpm(SongBpm);
                    return true;
                case "tilebpm":
                case "tile_bpm":
                    value = FormatBpm(TileBpm);
                    return true;
                case "speed":
                    value = SpeedMultiplier.ToString("0.##");
                    return true;
                case "fps":
                    value = Fps.ToString();
                    return true;
                case "acc":
                    value = AccuracyPercent.ToString("0.00");
                    return true;
                case "xacc":
                    value = XAccuracyPercent.ToString("0.00");
                    return true;
                default:
                    value = null;
                    return false;
            }
        }

        private static string FormatTime(double seconds, bool includeCentiseconds)
        {
            if (seconds < 0d) seconds = 0d;
            int totalSeconds = (int)seconds;
            int minutes = totalSeconds / 60;
            int secs = totalSeconds % 60;

            if (!includeCentiseconds)
            {
                return $"{minutes:00}:{secs:00}";
            }

            int centis = (int)((seconds - totalSeconds) * 100d);
            if (centis < 0) centis = 0;
            if (centis > 99) centis = 99;
            return $"{minutes:00}:{secs:00}.{centis:00}";
        }

        private static string FormatBpm(double bpm)
        {
            return Math.Round(bpm, 2).ToString("0.##");
        }
    }
}
