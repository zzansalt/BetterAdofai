using System;
using System.Collections.Generic;
using System.Globalization;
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
        private readonly Dictionary<string, int> _sessionAttemptsByLevel =
            new Dictionary<string, int>(StringComparer.Ordinal);

        private float _smoothedDeltaTime = 1f / 60f;
        private string _lastLevelKey;
        private float _savedBestProgress;
        private float _bestBeforeCurrentRun;
        private int _lastObservedFullAttempt;
        private bool _hadStartedRun;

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
        public int Attempt { get; private set; }
        public int FullAttempt { get; private set; }

        public double SongBpm { get; private set; }
        public double CurrentBpm { get; private set; }
        public double TileBpm { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;

        public int Kps { get; private set; }
        public double KpsSmoothed { get; private set; }
        public double Tps { get; private set; }
        public int Fps { get; private set; }
        public double FpsExact { get; private set; }
        public float AccuracyPercent { get; private set; } = 100f;
        public float XAccuracyPercent { get; private set; } = 100f;
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public bool IsNewBest { get; private set; }
        public bool IsFailed { get; private set; }
        public bool IsCleared { get; private set; }

        public void SetComboValues(int combo, int maxCombo)
        {
            Combo = combo;
            MaxCombo = maxCombo;
        }

        /// <summary>
        /// 항목의 전체 대상(TargetText가 비어 있는) 조건부 색상 규칙을 위에서부터 평가해
        /// 첫 번째로 일치하는 규칙의 색상을 반환합니다. 일치하는 규칙이 없으면 null을 반환합니다.
        /// </summary>
        public string EvaluateColorRules(List<DisplayColorRule> rules)
        {
            if (rules == null || rules.Count == 0 || !IsInGame)
            {
                return null;
            }

            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (rule != null && string.IsNullOrEmpty(rule.TargetText) && IsRuleMatched(rule))
                {
                    return rule.ColorHex;
                }
            }

            return null;
        }

        /// <summary>
        /// 특정 위치 텍스트(TargetText)를 지정한 조건부 색상 규칙을 템플릿에 주입한 뒤 포맷합니다.
        /// 원본 템플릿을 좌→우 1회 스캔하므로 이미 삽입된 {#HEX} 태그를 덮어쓰지 않습니다.
        /// </summary>
        public string FormatWithRules(string template, List<DisplayColorRule> rules, bool applyRules)
        {
            if (string.IsNullOrEmpty(template))
            {
                return string.Empty;
            }

            if (!applyRules || !IsInGame || rules == null || rules.Count == 0)
            {
                return Format(template);
            }

            string effectiveTemplate = InjectTargetedRuleColors(template, rules);
            return Format(effectiveTemplate);
        }

        internal string InjectTargetedRuleColors(string template, List<DisplayColorRule> rules)
        {
            if (string.IsNullOrEmpty(template) || rules == null || rules.Count == 0)
            {
                return template;
            }

            // 일치하는 부분 대상 규칙만 우선순위 순으로 수집 (동일 TargetText는 먼저 일치한 규칙 우선)
            List<DisplayColorRule> activeTargeted = null;
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (rule == null || string.IsNullOrEmpty(rule.TargetText) || string.IsNullOrWhiteSpace(rule.ColorHex))
                {
                    continue;
                }

                string hex = rule.ColorHex.Trim();
                if (!IsValidColorHexToken(hex) || !IsRuleMatched(rule))
                {
                    continue;
                }

                if (activeTargeted == null)
                {
                    activeTargeted = new List<DisplayColorRule>(4);
                }

                bool duplicateTarget = false;
                for (int j = 0; j < activeTargeted.Count; j++)
                {
                    if (string.Equals(activeTargeted[j].TargetText, rule.TargetText, StringComparison.Ordinal))
                    {
                        duplicateTarget = true;
                        break;
                    }
                }

                if (!duplicateTarget)
                {
                    activeTargeted.Add(rule);
                }
            }

            if (activeTargeted == null || activeTargeted.Count == 0)
            {
                return template;
            }

            var sb = new StringBuilder(template.Length + activeTargeted.Count * 14);
            int idx = 0;
            while (idx < template.Length)
            {
                // 기존 인라인 색상 태그({#...}, {/})는 건드리지 않고 그대로 통과시킵니다.
                if (template[idx] == '{')
                {
                    int close = template.IndexOf('}', idx + 1);
                    if (close > idx + 1)
                    {
                        string token = template.Substring(idx + 1, close - idx - 1).Trim();
                        if (token == "/" || token.Equals("/color", StringComparison.OrdinalIgnoreCase) || IsValidColorHexToken(token))
                        {
                            sb.Append(template, idx, close - idx + 1);
                            idx = close + 1;
                            continue;
                        }
                    }
                }

                DisplayColorRule matched = null;
                for (int r = 0; r < activeTargeted.Count; r++)
                {
                    string target = activeTargeted[r].TargetText;
                    if (idx + target.Length <= template.Length &&
                        string.Compare(template, idx, target, 0, target.Length, StringComparison.Ordinal) == 0)
                    {
                        matched = activeTargeted[r];
                        break;
                    }
                }

                if (matched != null)
                {
                    sb.Append('{').Append(matched.ColorHex.Trim()).Append('}')
                      .Append(matched.TargetText)
                      .Append("{/}");
                    idx += matched.TargetText.Length;
                }
                else
                {
                    sb.Append(template[idx]);
                    idx++;
                }
            }

            return sb.ToString();
        }

        public bool IsRuleMatched(DisplayColorRule rule)
        {
            if (rule == null)
            {
                return false;
            }

            switch (rule.Metric)
            {
                case DisplayConditionMetric.NewBest: return IsNewBest;
                case DisplayConditionMetric.Failed: return IsFailed;
                case DisplayConditionMetric.Cleared: return IsCleared;
            }

            double val = GetMetricNumericValue(rule.Metric);
            double threshold = rule.Threshold;
            switch (rule.Operator)
            {
                case DisplayConditionOp.GreaterOrEqual: return val >= threshold - 0.0001d;
                case DisplayConditionOp.Greater: return val > threshold + 0.0001d;
                case DisplayConditionOp.Equal: return Math.Abs(Math.Round(val, 2) - Math.Round(threshold, 2)) < 0.0001d;
                case DisplayConditionOp.LessOrEqual: return val <= threshold + 0.0001d;
                case DisplayConditionOp.Less: return val < threshold - 0.0001d;
                default: return false;
            }
        }

        private double GetMetricNumericValue(DisplayConditionMetric metric)
        {
            switch (metric)
            {
                case DisplayConditionMetric.Accuracy: return AccuracyPercent;
                case DisplayConditionMetric.XAccuracy: return XAccuracyPercent;
                case DisplayConditionMetric.Progress: return ProgressPercent;
                case DisplayConditionMetric.Kps: return Kps;
                case DisplayConditionMetric.Tps: return Tps;
                case DisplayConditionMetric.CurrentBpm: return CurrentBpm;
                case DisplayConditionMetric.TileBpm: return TileBpm;
                case DisplayConditionMetric.Fps: return Fps;
                case DisplayConditionMetric.Combo: return Combo;
                case DisplayConditionMetric.RemainingTiles: return RemainingTiles;
                default: return 0d;
            }
        }

        public void Update(float deltaTime)
        {
            float dt = deltaTime > 0f ? deltaTime : Time.unscaledDeltaTime;
            if (dt > 0f && dt < 1f)
            {
                _smoothedDeltaTime += (dt - _smoothedDeltaTime) * 0.1f;
                FpsExact = 1d / Math.Max(0.0001d, _smoothedDeltaTime);
                Fps = Mathf.RoundToInt((float)FpsExact);
            }

            UpdateKps(dt);

            SpeedMultiplier = GCS.currentSpeedTrial > 0f ? GCS.currentSpeedTrial : 1f;

            bool inGame = IsInGame;

            var conductor = scrConductor.instance;
            var ctrl = scrController.instance;
            var lm = scrLevelMaker.instance;

            if (inGame && conductor != null)
            {
                UpdateSongTiming(conductor, ctrl);
            }
            else
            {
                SongTime = 0d;
                SongLength = 0d;
                RemainingTime = 0d;
                SongBpm = 0d;
            }

            TotalTiles = inGame && lm != null && lm.listFloors != null && lm.listFloors.Count > 0
                ? Math.Max(0, lm.listFloors.Count - 1)
                : 0;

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

                UpdateLevelStats(conductor);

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
                TileBpm = SongBpm * floorSpeed * SpeedMultiplier;
                CurrentBpm = ComputeCurrentBpm(floor, TileBpm);
                Tps = CurrentBpm / 60d;

                AccuracyPercent = 100f;
                XAccuracyPercent = 100f;
                var mm = ctrl.mistakesManager;
                if (mm != null)
                {
                    ReadAccuracy(mm);
                }

                IsFailed = ctrl.state == States.Fail || ctrl.state == States.Fail2;
                IsCleared = ctrl.state == States.Won;
                IsNewBest = CurrentTile > 0 && _bestBeforeCurrentRun > 0.1f && ProgressPercent > _bestBeforeCurrentRun;
            }
            else
            {
                CurrentTile = 0;
                RemainingTiles = 0;
                ProgressPercent = 0f;
                BestProgressPercent = 0f;
                Attempt = 0;
                FullAttempt = 0;
                _hadStartedRun = false;
                _bestBeforeCurrentRun = 0f;
                TileBpm = SongBpm * SpeedMultiplier;
                CurrentBpm = TileBpm;
                Tps = CurrentBpm / 60d;
                AccuracyPercent = 100f;
                XAccuracyPercent = 100f;
                IsNewBest = false;
                IsFailed = false;
                IsCleared = false;
            }
        }

        private void UpdateSongTiming(scrConductor conductor, scrController ctrl)
        {
            if (Replay.ReplayPlayer.IsPlaying)
            {
                SongLength = Replay.ReplayPlayer.TotalDuration;
                SongBpm = conductor.bpm;
                SongTime = Replay.ReplayPlayer.CurrentSongPos;
                RemainingTime = SongLength > 0d ? Math.Max(0d, SongLength - SongTime) : 0d;
                return;
            }

            double length = conductor.song != null && conductor.song.clip != null
                ? conductor.song.clip.length
                : 0d;

            SongLength = length;
            SongBpm = conductor.bpm;

            bool isFrozen = ctrl != null && (
                ctrl.paused ||
                ctrl.audioPaused ||
                ctrl.state == States.Fail ||
                ctrl.state == States.Fail2 ||
                ctrl.state == States.Won);

            if (!isFrozen)
            {
                double nextTime = SongTime;
                if (conductor.song != null && conductor.song.clip != null && conductor.song.isPlaying)
                {
                    nextTime = conductor.song.time;
                }
                else if (ctrl != null && (
                    ctrl.state == States.Start ||
                    ctrl.state == States.Countdown ||
                    ctrl.state == States.Checkpoint))
                {
                    if (ctrl.currentSeqID <= 0)
                    {
                        nextTime = 0d;
                    }
                    else
                    {
                        try
                        {
                            var floor = ctrl.currFloor;
                            nextTime = floor != null && floor.entryTime > 0d ? floor.entryTime : 0d;
                        }
                        catch
                        {
                            nextTime = 0d;
                        }
                    }
                }
                else if (!conductor.hasSongStarted)
                {
                    nextTime = 0d;
                }

                if (nextTime < 0d || double.IsNaN(nextTime) || double.IsInfinity(nextTime))
                {
                    nextTime = 0d;
                }

                if (length > 0d && nextTime > length)
                {
                    nextTime = length;
                }

                SongTime = nextTime;
            }

            RemainingTime = length > 0d ? Math.Max(0d, length - SongTime) : 0d;
        }

        public string Format(string template)
        {
            if (string.IsNullOrEmpty(template))
            {
                return string.Empty;
            }

            _buffer.Clear();
            int openColorTags = 0;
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
                        if (TryResolveColorTag(token, ref openColorTags, out string colorTag))
                        {
                            _buffer.Append(colorTag);
                            i = close + 1;
                            continue;
                        }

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

            while (openColorTags > 0)
            {
                _buffer.Append("</color>");
                openColorTags--;
            }

            return _buffer.ToString();
        }

        /// <summary>
        /// 템플릿에서 인라인 색상 태그({#RRGGBB}, {#RGB}, {/})를 제거한 순수 문자열을 반환합니다.
        /// </summary>
        public static string StripColorTags(string template)
        {
            if (string.IsNullOrEmpty(template))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(template.Length);
            int i = 0;
            while (i < template.Length)
            {
                if (template[i] == '{')
                {
                    int close = template.IndexOf('}', i + 1);
                    if (close > i + 1)
                    {
                        string token = template.Substring(i + 1, close - i - 1).Trim();
                        if (token == "/" || token.Equals("/color", StringComparison.OrdinalIgnoreCase) || IsValidColorHexToken(token))
                        {
                            i = close + 1;
                            continue;
                        }
                    }
                }

                sb.Append(template[i]);
                i++;
            }

            return sb.ToString();
        }

        private static bool TryResolveColorTag(string token, ref int openColorTags, out string tag)
        {
            string trimmed = token.Trim();
            if (trimmed == "/" || trimmed.Equals("/color", StringComparison.OrdinalIgnoreCase))
            {
                if (openColorTags > 0)
                {
                    openColorTags--;
                    tag = "</color>";
                }
                else
                {
                    tag = string.Empty;
                }
                return true;
            }

            if (IsValidColorHexToken(trimmed))
            {
                string hex = trimmed.StartsWith("#", StringComparison.Ordinal)
                    ? trimmed
                    : trimmed.Substring(6).Trim();
                openColorTags++;
                tag = "<color=" + hex + ">";
                return true;
            }

            tag = null;
            return false;
        }

        private static bool IsValidColorHexToken(string trimmed)
        {
            string hex = trimmed;
            if (trimmed.StartsWith("color:", StringComparison.OrdinalIgnoreCase))
            {
                hex = trimmed.Substring(6).Trim();
            }

            if (string.IsNullOrEmpty(hex) || hex[0] != '#')
            {
                return false;
            }

            if (hex.Length != 4 && hex.Length != 7 && hex.Length != 9)
            {
                return false;
            }

            for (int i = 1; i < hex.Length; i++)
            {
                char c = hex[i];
                bool isHex = (c >= '0' && c <= '9') ||
                             (c >= 'a' && c <= 'f') ||
                             (c >= 'A' && c <= 'F');
                if (!isHex)
                {
                    return false;
                }
            }

            return true;
        }

        private void UpdateKps(float dt)
        {
            if (Replay.ReplayPlayer.IsPlaying)
            {
                _keyPressTimes.Clear();
                Kps = Replay.ReplayPlayer.GetRecordedKpsAt(Replay.ReplayPlayer.CurrentSongPos);
                double replayAlpha = dt > 0f && dt < 1f ? Math.Min(1d, dt * 10d) : 0.15d;
                KpsSmoothed += (Kps - KpsSmoothed) * replayAlpha;
                if (Kps == 0 && KpsSmoothed < 0.005d)
                {
                    KpsSmoothed = 0d;
                }
                return;
            }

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

            double alpha = dt > 0f && dt < 1f ? Math.Min(1d, dt * 10d) : 0.15d;
            KpsSmoothed += (Kps - KpsSmoothed) * alpha;
            if (Kps == 0 && KpsSmoothed < 0.005d)
            {
                KpsSmoothed = 0d;
            }
        }

        private void UpdateLevelStats(scrConductor conductor)
        {
            string levelKey = GetLevelKey();
            int persistedFull = LoadSavedAttempts();

            if (!string.Equals(levelKey, _lastLevelKey, StringComparison.Ordinal))
            {
                _lastLevelKey = levelKey;
                _savedBestProgress = LoadSavedBestProgress();
                _sessionBestByLevel.TryGetValue(levelKey, out float prevSessionBest);
                _bestBeforeCurrentRun = Mathf.Max(_savedBestProgress, prevSessionBest);
                _lastObservedFullAttempt = persistedFull;
                _hadStartedRun = false;

                if (!_sessionAttemptsByLevel.ContainsKey(levelKey))
                {
                    _sessionAttemptsByLevel[levelKey] = 1;
                }
            }
            else if (persistedFull > _lastObservedFullAttempt)
            {
                _sessionAttemptsByLevel.TryGetValue(levelKey, out int cur);
                _sessionAttemptsByLevel[levelKey] = Math.Max(1, cur) + (persistedFull - _lastObservedFullAttempt);
                _lastObservedFullAttempt = persistedFull;
                _hadStartedRun = false;
                _sessionBestByLevel.TryGetValue(levelKey, out float prevSessionBest);
                _bestBeforeCurrentRun = Mathf.Max(_savedBestProgress, prevSessionBest);
            }
            else
            {
                // 에디터 플레이테스트 등 Persistence가 증가하지 않는 재시작 감지
                bool isRunning = CurrentTile > 0 || (conductor != null && conductor.hasSongStarted);
                if (isRunning)
                {
                    _hadStartedRun = true;
                }
                else if (_hadStartedRun && CurrentTile == 0)
                {
                    _hadStartedRun = false;
                    _sessionAttemptsByLevel.TryGetValue(levelKey, out int cur);
                    _sessionAttemptsByLevel[levelKey] = Math.Max(1, cur) + 1;
                    _sessionBestByLevel.TryGetValue(levelKey, out float prevSessionBest);
                    _bestBeforeCurrentRun = Mathf.Max(_savedBestProgress, prevSessionBest);
                }
            }

            _sessionAttemptsByLevel.TryGetValue(levelKey, out int sessionAttempts);
            Attempt = Math.Max(1, sessionAttempts);
            FullAttempt = Math.Max(persistedFull, Attempt);

            _sessionBestByLevel.TryGetValue(levelKey, out float sessionBest);
            float best = Mathf.Max(_savedBestProgress, Mathf.Max(sessionBest, ProgressPercent));
            if (best > sessionBest)
            {
                _sessionBestByLevel[levelKey] = best;
            }

            BestProgressPercent = Mathf.Clamp(best, 0f, 100f);
        }

        private static string GetCustomLevelHash()
        {
            if (ADOBase.isLevelEditor)
            {
                return null;
            }

            try
            {
                var game = scnGame.instance;
                if (game != null && game.levelData != null)
                {
                    if (string.IsNullOrEmpty(game.levelData.author) &&
                        string.IsNullOrEmpty(game.levelData.artist) &&
                        string.IsNullOrEmpty(game.levelData.song))
                    {
                        return null;
                    }

                    string hash = game.levelData.Hash;
                    if (!string.IsNullOrEmpty(hash))
                    {
                        return hash;
                    }
                }
            }
            catch
            {
                // Ignore uninitialized or unsaved levelData hash errors.
            }

            return null;
        }

        private static string GetLevelKey()
        {
            var game = scnGame.instance;
            if (ADOBase.isLevelEditor)
            {
                return "editor:" + (game != null && !string.IsNullOrEmpty(game.levelPath) ? game.levelPath : "unsaved");
            }

            string customHash = GetCustomLevelHash();
            if (!string.IsNullOrEmpty(customHash))
            {
                return "custom:" + customHash;
            }

            if (game != null && !string.IsNullOrEmpty(game.levelPath))
            {
                return "custompath:" + game.levelPath;
            }

            return "world:" + (scrController.currentWorldString ?? scrController.currentWorld.ToString());
        }

        private static float LoadSavedBestProgress()
        {
            try
            {
                string customHash = GetCustomLevelHash();
                if (!string.IsNullOrEmpty(customHash))
                {
                    float customPct = Persistence.GetCustomWorldCompletion(customHash);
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

        private static int LoadSavedAttempts()
        {
            try
            {
                string customHash = GetCustomLevelHash();
                if (!string.IsNullOrEmpty(customHash))
                {
                    return Math.Max(0, Persistence.GetCustomWorldAttempts(customHash));
                }

                if (scrController.currentWorld >= 0)
                {
                    return Math.Max(0, Persistence.GetWorldAttempts(scrController.currentWorld));
                }
            }
            catch
            {
                // Ignore if persistence is unavailable on current scene.
            }

            return 0;
        }

        private void ReadAccuracy(scrMistakesManager mm)
        {
            try
            {
                var trackers = scrMistakesManager.marginTrackers;
                if (trackers != null && trackers.Length > 0)
                {
                    int totalPlayerHits = 0;
                    for (int i = 0; i < trackers.Length; i++)
                    {
                        if (trackers[i] != null)
                        {
                            totalPlayerHits += trackers[i].GetHits(HitMarginHelper.PlayerHitMarginTypes);
                        }
                    }

                    // 첫 타일 판정 전에는 Reset()이 percentAcc/XAcc를 초기화하지 않으므로 100%로 표시합니다.
                    if (totalPlayerHits == 0)
                    {
                        AccuracyPercent = 100f;
                        XAccuracyPercent = 100f;
                        return;
                    }
                }

                float rawAcc = mm.percentAcc;
                float rawXAcc = mm.percentXAcc;

                // 바닐라 공식 맵 체크포인트 재진입 버그(playerHitMarginCount 누락 또는 미계산 0%) 시
                // 게임 내부 상태를 수정하지 않고 표시용 정확도만 읽기 전용으로 계산합니다.
                if (trackers != null && trackers.Length == 1 && trackers[0] != null)
                {
                    var tracker = trackers[0];
                    int actualPlayerHits = tracker.GetHits(HitMarginHelper.PlayerHitMarginTypes);
                    bool needsReadOnlyFix = actualPlayerHits > 0 &&
                        (tracker.playerHitMarginCount < actualPlayerHits || (rawAcc == 0f && rawXAcc == 0f));

                    if (needsReadOnlyFix)
                    {
                        int perfectHits = tracker.GetHits(HitMarginHelper.PerfectHitMargins);
                        int semiPerfectHits = tracker.GetHits(HitMarginHelper.SemiPerfectHitMargins);
                        int failedFloors = tracker.GetHits(HitMargin.FailedFloor);
                        int hitCount = tracker.hitMargins != null ? tracker.hitMargins.Count : actualPlayerHits;
                        int denom = hitCount + tracker.GetDeaths();

                        double acc = (denom > 0 ? (double)(perfectHits + semiPerfectHits) / denom : 1d)
                            + (perfectHits - failedFloors) * 0.0001d;
                        double weighted = tracker.GetHitsWithWeights(HitMarginHelper.PlayerHitMarginTypes);
                        double xAcc = (weighted / actualPlayerHits) * Math.Pow(0.9875d, scrController.checkpointsUsed);

                        AccuracyPercent = SanitizeAccuracy((float)(acc * 100d), clampTo100: false);
                        XAccuracyPercent = SanitizeAccuracy((float)(xAcc * 100d), clampTo100: true);
                        return;
                    }
                }

                AccuracyPercent = SanitizeAccuracy(rawAcc * 100f, clampTo100: false);
                XAccuracyPercent = SanitizeAccuracy(rawXAcc * 100f, clampTo100: true);
            }
            catch
            {
                // Keep 100% fallback when mistakesManager state is not ready.
            }
        }

        private static float SanitizeAccuracy(float rawPercent, bool clampTo100)
        {
            if (float.IsNaN(rawPercent) || float.IsInfinity(rawPercent))
            {
                return 100f;
            }

            return clampTo100 ? Mathf.Clamp(rawPercent, 0f, 100f) : Mathf.Max(0f, rawPercent);
        }

        private static float NormalizePercent(float raw)
        {
            if (raw <= 0f || float.IsNaN(raw))
            {
                return 0f;
            }

            return raw <= 1f ? raw * 100f : raw;
        }

        private static double ComputeCurrentBpm(scrFloor floor, double fallbackTbpm)
        {
            if (floor == null)
            {
                return fallbackTbpm;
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
                    return fallbackTbpm * (Math.PI / floor.angleLength);
                }
            }
            catch
            {
                // Fall back to TBPM if floor timing fields are unavailable.
            }

            return fallbackTbpm;
        }

        private bool TryResolveToken(string token, out string value)
        {
            string trimmed = token.Trim();
            int? decimals = null;
            int dotIndex = trimmed.IndexOf("..", StringComparison.Ordinal);

            if (dotIndex > 0)
            {
                string decPart = trimmed.Substring(dotIndex + 2).Trim();
                if (int.TryParse(decPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedDec))
                {
                    decimals = Mathf.Clamp(parsedDec, 0, 5);
                    trimmed = trimmed.Substring(0, dotIndex).Trim();
                }
                else
                {
                    value = null;
                    return false;
                }
            }

            switch (trimmed.ToLowerInvariant())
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
                    value = CurrentTile.ToString(CultureInfo.InvariantCulture);
                    return true;
                case "tiles":
                case "total_tiles":
                    value = TotalTiles.ToString(CultureInfo.InvariantCulture);
                    return true;
                case "remain":
                case "remain_tiles":
                    value = RemainingTiles.ToString(CultureInfo.InvariantCulture);
                    return true;
                case "progress":
                    value = FormatNumber(ProgressPercent, decimals, "0.0");
                    return true;
                case "best":
                case "best_progress":
                    value = FormatNumber(BestProgressPercent, decimals, "0.0");
                    return true;
                case "attempt":
                case "attempts":
                    value = Attempt.ToString(CultureInfo.InvariantCulture);
                    return true;
                case "full_attempt":
                case "full_attempts":
                case "total_attempts":
                    value = FullAttempt.ToString(CultureInfo.InvariantCulture);
                    return true;
                case "bpm":
                    value = FormatNumber(SongBpm, decimals, "0");
                    return true;
                case "cbpm":
                    value = FormatNumber(CurrentBpm, decimals, "0");
                    return true;
                case "tbpm":
                case "tilebpm":
                case "tile_bpm":
                    value = FormatNumber(TileBpm, decimals, "0");
                    return true;
                case "speed":
                    value = FormatNumber(SpeedMultiplier, decimals, "0.##");
                    return true;
                case "kps":
                    value = decimals.HasValue && decimals.Value > 0
                        ? FormatNumber(KpsSmoothed, decimals, "0.00")
                        : FormatNumber(Kps, decimals, "0");
                    return true;
                case "tps":
                    value = FormatNumber(Tps, decimals, "0");
                    return true;
                case "fps":
                    value = decimals.HasValue && decimals.Value > 0
                        ? FormatNumber(FpsExact, decimals, "0.0")
                        : FormatNumber(Fps, decimals, "0");
                    return true;
                case "acc":
                    value = FormatNumber(AccuracyPercent, decimals, "0.00");
                    return true;
                case "xacc":
                    value = FormatNumber(XAccuracyPercent, decimals, "0.00");
                    return true;
                case "combo":
                    value = Combo.ToString(CultureInfo.InvariantCulture);
                    return true;
                case "max_combo":
                    value = MaxCombo.ToString(CultureInfo.InvariantCulture);
                    return true;
                default:
                    value = null;
                    return false;
            }
        }

        private static string FormatNumber(double number, int? decimals, string defaultFormat)
        {
            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                number = 0d;
            }

            if (decimals.HasValue)
            {
                return Math.Round(number, decimals.Value).ToString("F" + decimals.Value, CultureInfo.InvariantCulture);
            }

            return Math.Round(number, 2).ToString(defaultFormat, CultureInfo.InvariantCulture);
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
            if (seconds < 0d || double.IsNaN(seconds) || double.IsInfinity(seconds))
            {
                seconds = 0d;
            }

            int totalSeconds = (int)seconds;
            int minutes = totalSeconds / 60;
            int secs = totalSeconds % 60;

            if (!includeCentiseconds)
            {
                return $"{minutes}:{secs:00}";
            }

            int centis = (int)((seconds - totalSeconds) * 100d);
            if (centis < 0) centis = 0;
            if (centis > 99) centis = 99;
            return $"{minutes}:{secs:00}.{centis:00}";
        }
    }
}
