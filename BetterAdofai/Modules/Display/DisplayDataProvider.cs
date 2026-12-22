using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace BetterAdofai.Modules.Display
{
    public sealed class DisplayDataProvider
    {
        private static readonly KeyCode[] TrackedKeys = BuildTrackedKeys();

        private readonly StringBuilder _buffer = new StringBuilder(128);
        private readonly Queue<float> _keyPressTimes = new Queue<float>(64);
        private readonly Dictionary<string, float> _sessionBestByLevel =
            new Dictionary<string, float>(StringComparer.Ordinal);

        private float _smoothedDeltaTime = 1f / 60f;
        private string _lastLevelKey;
        private float _savedBestProgress;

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
        public float BestProgressPercent { get; private set; }

        public double SongBpm { get; private set; }
        public double CurrentBpm { get; private set; }
        public double TileBpm { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;

        public int Kps { get; private set; }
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

            UpdateKps();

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
                    ProgressPercent = Mathf.Clamp(ctrl.percentComplete * 100f, 0f, 100f);
                }
                catch
                {
                    ProgressPercent = TotalTiles > 0 ? Mathf.Clamp((float)CurrentTile / TotalTiles * 100f, 0f, 100f) : 0f;
                }

                UpdateBestProgress();

                scrFloor floor = null;
                try
                {
                    floor = ctrl.currFloor;
                }
                catch
                {
                    floor = null;
                }

                double floorSpeed = floor != null ? floor.speed : 1d;
                CurrentBpm = SongBpm * floorSpeed * SpeedMultiplier;
                TileBpm = ComputeTileBpm(floor, CurrentBpm);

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
                BestProgressPercent = 0f;
                CurrentBpm = SongBpm * SpeedMultiplier;
                TileBpm = CurrentBpm;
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

        private void UpdateKps()
        {
            float now = Time.unscaledTime;

            if (Input.anyKeyDown)
            {
                for (int i = 0; i < TrackedKeys.Length; i++)
                {
                    if (Input.GetKeyDown(TrackedKeys[i]))
                    {
                        _keyPressTimes.Enqueue(now);
                    }
                }
            }

            float cutoff = now - 1f;
            while (_keyPressTimes.Count > 0 && _keyPressTimes.Peek() < cutoff)
            {
                _keyPressTimes.Dequeue();
            }

            Kps = _keyPressTimes.Count;
        }

        private void UpdateBestProgress()
        {
            string levelKey = GetLevelKey();
            if (!string.Equals(levelKey, _lastLevelKey, StringComparison.Ordinal))
            {
                _lastLevelKey = levelKey;
                _savedBestProgress = LoadSavedBestProgress();
            }

            _sessionBestByLevel.TryGetValue(levelKey, out float sessionBest);
            float best = Mathf.Max(_savedBestProgress, Mathf.Max(sessionBest, ProgressPercent));
            if (best > sessionBest)
            {
                _sessionBestByLevel[levelKey] = best;
            }

            BestProgressPercent = Mathf.Clamp(best, 0f, 100f);
        }

        private static string GetLevelKey()
        {
            var game = scnGame.instance;
            if (game != null && !string.IsNullOrEmpty(game.levelPath))
            {
                return "custom:" + game.levelPath;
            }

            return "world:" + (scrController.currentWorldString ?? scrController.currentWorld.ToString());
        }

        private static float LoadSavedBestProgress()
        {
            try
            {
                var game = scnGame.instance;
                if (game != null && !string.IsNullOrEmpty(game.levelPath))
                {
                    float customPct = Persistence.GetCustomWorldCompletion(ComputeMd5Hex(game.levelPath));
                    return NormalizePercent(customPct);
                }

                if (scrController.currentWorld >= 0)
                {
                    float worldPct = Persistence.GetPercentCompletion(scrController.currentWorld);
                    return NormalizePercent(worldPct);
                }
            }
            catch
            {
                // Fallback to session tracking when level persistence is unavailable.
            }

            return 0f;
        }

        private static string ComputeMd5Hex(string input)
        {
            using (var md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static float NormalizePercent(float raw)
        {
            if (raw <= 0f || float.IsNaN(raw))
            {
                return 0f;
            }

            return raw <= 1f ? raw * 100f : raw;
        }

        private static double ComputeTileBpm(scrFloor floor, double fallbackCbpm)
        {
            if (floor == null)
            {
                return fallbackCbpm;
            }

            try
            {
                if (floor.nextfloor != null)
                {
                    double delta = floor.nextfloor.entryTimePitchAdj - floor.entryTimePitchAdj;
                    if (delta > 0.0005d && delta < 60d)
                    {
                        return 60d / delta;
                    }
                }

                if (floor.prevfloor != null)
                {
                    double delta = floor.entryTimePitchAdj - floor.prevfloor.entryTimePitchAdj;
                    if (delta > 0.0005d && delta < 60d)
                    {
                        return 60d / delta;
                    }
                }

                if (floor.angleLength > 0.001d)
                {
                    return fallbackCbpm * (Math.PI / floor.angleLength);
                }
            }
            catch
            {
                // Fall back to CBPM if floor timing fields are unavailable.
            }

            return fallbackCbpm;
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
                case "best":
                case "best_progress":
                    value = BestProgressPercent.ToString("0.0");
                    return true;
                case "bpm":
                    value = FormatBpm(SongBpm);
                    return true;
                case "cbpm":
                    value = FormatBpm(CurrentBpm);
                    return true;
                case "tbpm":
                case "tilebpm":
                case "tile_bpm":
                    value = FormatBpm(TileBpm);
                    return true;
                case "speed":
                    value = SpeedMultiplier.ToString("0.##");
                    return true;
                case "kps":
                    value = Kps.ToString();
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

        private static KeyCode[] BuildTrackedKeys()
        {
            var keys = new List<KeyCode>(96);
            for (KeyCode k = KeyCode.A; k <= KeyCode.Z; k++) keys.Add(k);
            for (KeyCode k = KeyCode.Alpha0; k <= KeyCode.Alpha9; k++) keys.Add(k);
            for (KeyCode k = KeyCode.Keypad0; k <= KeyCode.Keypad9; k++) keys.Add(k);

            keys.AddRange(new[]
            {
                KeyCode.Space, KeyCode.Return, KeyCode.Tab, KeyCode.Backspace,
                KeyCode.LeftShift, KeyCode.RightShift,
                KeyCode.LeftControl, KeyCode.RightControl,
                KeyCode.LeftAlt, KeyCode.RightAlt,
                KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
                KeyCode.Comma, KeyCode.Period, KeyCode.Slash, KeyCode.Semicolon,
                KeyCode.Quote, KeyCode.LeftBracket, KeyCode.RightBracket,
                KeyCode.Minus, KeyCode.Equals, KeyCode.BackQuote, KeyCode.Backslash,
                KeyCode.Mouse0, KeyCode.Mouse1, KeyCode.Mouse2
            });

            return keys.ToArray();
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
