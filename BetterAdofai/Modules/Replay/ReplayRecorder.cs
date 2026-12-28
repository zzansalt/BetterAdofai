using System;
using System.Collections.Generic;
using System.Globalization;
using BetterAdofai.Core;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityModManagerNet;

namespace BetterAdofai.Modules.Replay
{
    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "Start_Rewind")]
    internal static class ReplayStartRewindPatch
    {
        private static void Postfix(scrController __instance, int _currentSeqID)
        {
            ReplayRecorder.OnRunStarted(__instance, _currentSeqID);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "PlayerControl_Enter")]
    internal static class ReplayPlayerControlEnterPatch
    {
        private static void Postfix(scrController __instance)
        {
            ReplayRecorder.EnsureSessionActive(__instance);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrHitErrorMeter), "AddHit")]
    internal static class ReplayHitErrorMeterPatch
    {
        private static void Postfix(float angleDiff, HitMargin hitMargin, scrPlanet planet, scrFloor hitFloor)
        {
            ReplayRecorder.RecordHitError(angleDiff, hitMargin, planet, hitFloor);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrMarginTracker), "AddHit")]
    internal static class ReplayMarginTrackerPatch
    {
        private static void Postfix(HitMargin hit)
        {
            ReplayRecorder.RecordMargin(hit);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "Hit")]
    internal static class ReplayPlayerHitPatch
    {
        private static void Postfix(scrPlayer __instance, bool isAuto, bool __result)
        {
            if (__result)
            {
                ReplayRecorder.RecordPlayerHit(__instance, isAuto);
            }
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "UpdateHoldKeys")]
    internal static class ReplayPlayerHoldReleasePatch
    {
        private static readonly System.Reflection.FieldInfo ReleasedField =
            AccessTools.Field(typeof(scrPlayer), "validInputWasReleasedThisFrame");

        private static void Postfix(scrPlayer __instance)
        {
            if (__instance != null && ReleasedField != null && (bool)ReleasedField.GetValue(__instance))
            {
                ReplayRecorder.RecordHoldRelease(__instance);
            }
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "FailAction")]
    internal static class ReplayFailPatch
    {
        private static void Postfix(scrController __instance, bool overload)
        {
            if (__instance == null || __instance.noFail)
            {
                return;
            }

            ReplayRecorder.OnRunFinished(__instance, ReplayResult.Failed, overload);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "Won_Enter")]
    internal static class ReplayWonPatch
    {
        private static void Postfix(scrController __instance)
        {
            ReplayRecorder.OnRunFinished(__instance, ReplayResult.Cleared, false);
        }
    }

    /// <summary>
    /// 공식 맵·커스텀 레벨·에디터 플레이테스트의 판정/입력 이벤트와 60Hz 프레임 텔레메트리를 메모리에 버퍼링하고,
    /// 자동 저장 조건 충족 또는 실패/클리어 시 수동 저장 단축키 입력으로 .bareplay 파일을 저장합니다.
    /// </summary>
    internal static class ReplayRecorder
    {
        private const float FrameSampleInterval = 1f / 60f;

        private static readonly KeyCode[] TrackedKeys = BuildTrackedKeys();
        private static readonly Queue<float> KeyPressTimes = new Queue<float>(64);

        private static ReplayData _activeRun;
        private static ReplayData _lastCompletedRun;
        private static bool _isRecording;
        private static bool _activeRunSaved;
        private static float _frameSampleAccumulator;
        private static int _lastKeyCode;
        private static int _lastHitErrorSeqId = -1;
        private static float _lastHitErrorMs;
        private static double _lastHitErrorTime = -1d;

        private static string _toastMessage;
        private static float _toastUntil;

        public static string ActiveToast => Time.unscaledTime <= _toastUntil ? _toastMessage : null;
        public static bool HasUnsavedCompletedRun => _lastCompletedRun != null && !_activeRunSaved;

        public static void Reset()
        {
            _activeRun = null;
            _lastCompletedRun = null;
            _isRecording = false;
            _activeRunSaved = false;
            _frameSampleAccumulator = 0f;
            _lastKeyCode = 0;
            _lastHitErrorSeqId = -1;
            _lastHitErrorTime = -1d;
            KeyPressTimes.Clear();
        }

        public static void OnRunStarted(scrController ctrl, int startSeqId)
        {
            if (!CanRecord(ctrl))
            {
                _isRecording = false;
                return;
            }

            // WaitForStartCo가 키 입력 직후 Start_Rewind(-1)을 호출하므로 음수일 때는 현재 체크포인트/타일을 유지합니다.
            int resolvedStartSeq = startSeqId >= 0
                ? startSeqId
                : Math.Max(0, Math.Max(ctrl != null ? ctrl.currentSeqID : 0, GCS.checkpointNum));

            _activeRun = CreateNewRun(ctrl, resolvedStartSeq);
            _lastCompletedRun = null;
            _isRecording = true;
            _activeRunSaved = false;
            _frameSampleAccumulator = 0f;
            _lastHitErrorSeqId = -1;
            _lastHitErrorTime = -1d;
            KeyPressTimes.Clear();
        }

        public static void EnsureSessionActive(scrController ctrl)
        {
            if (!CanRecord(ctrl))
            {
                return;
            }

            if (!_isRecording || _activeRun == null)
            {
                OnRunStarted(ctrl, Math.Max(0, ctrl.currentSeqID));
                return;
            }

            // 체크포인트 부활(States.Checkpoint -> PlayerControl) 직후 실제 시작 타일이 0보다 크면 헤더를 정확히 동기화합니다.
            if (_activeRun.Body.Events.Count == 0 && ctrl.currentSeqID > _activeRun.Header.StartSeqId)
            {
                _activeRun.Header.StartSeqId = ctrl.currentSeqID;
                _activeRun.Header.StartCheckpoint = Math.Max(_activeRun.Header.StartCheckpoint, ctrl.currentSeqID);
            }
        }

        public static void RecordHitError(float angleDiff, HitMargin hitMargin, scrPlanet planet, scrFloor hitFloor)
        {
            if (!_isRecording || _activeRun == null || ReplayPlayer.IsPlaying)
            {
                return;
            }

            var conductor = scrConductor.instance;
            if (conductor == null)
            {
                return;
            }

            float offsetMs = ComputeSignedOffsetMs(conductor, hitFloor, planet, angleDiff);
            _lastHitErrorSeqId = hitFloor != null ? hitFloor.seqID : (scrController.instance != null ? scrController.instance.currentSeqID : -1);
            _lastHitErrorMs = offsetMs;
            _lastHitErrorTime = conductor.songposition_minusi;
        }

        public static void RecordMargin(HitMargin hit)
        {
            if (!_isRecording || _activeRun == null || ReplayPlayer.IsPlaying)
            {
                return;
            }

            int slot = ReplayJudgementHelper.ToSlotIndex(hit);
            if (slot >= 0)
            {
                _activeRun.Header.JudgementCounts[slot]++;
            }

            if (hit == HitMargin.FailMiss || hit == HitMargin.FailOverload ||
                hit == HitMargin.TooEarly || hit == HitMargin.TooLate ||
                hit == HitMargin.VeryEarly || hit == HitMargin.VeryLate ||
                hit == HitMargin.EarlyPerfect || hit == HitMargin.LatePerfect ||
                hit == HitMargin.PerfectMinus || hit == HitMargin.XPerfect || hit == HitMargin.PerfectPlus)
            {
                var ctrl = scrController.instance;
                var conductor = scrConductor.instance;
                if (ctrl == null || conductor == null)
                {
                    return;
                }

                int seqId = Math.Max(0, ctrl.currentSeqID);
                double songPos = conductor.songposition_minusi;
                scrPlanet planet = null;
                scrFloor floor = null;
                try
                {
                    planet = ctrl.chosenPlanet;
                    floor = ctrl.currFloor;
                }
                catch
                {
                    // Ignore transient state during transitions.
                }

                float offsetMs = 0f;
                if ((_lastHitErrorSeqId == seqId || _lastHitErrorSeqId == seqId - 1) &&
                    Math.Abs(songPos - _lastHitErrorTime) < 0.08d)
                {
                    offsetMs = _lastHitErrorMs;
                }
                else if (floor != null)
                {
                    // SwitchChosen 이후 currFloor가 다음 타일로 넘어간 상태일 수 있어 직전 타일 기준으로 계산합니다.
                    scrFloor refFloor = floor.prevfloor != null && Math.Abs(songPos - floor.prevfloor.entryTime) < Math.Abs(songPos - floor.entryTime)
                        ? floor.prevfloor
                        : floor;
                    offsetMs = ComputeSignedOffsetMs(conductor, refFloor, planet, 0f);
                }

                ReplayEventType evType = hit == HitMargin.FailMiss
                    ? ReplayEventType.Miss
                    : (hit == HitMargin.FailOverload ? ReplayEventType.Overload : ReplayEventType.Hit);

                _activeRun.Body.Events.Add(new ReplayEvent
                {
                    SongPos = songPos,
                    SeqId = seqId,
                    EventType = evType,
                    HitMargin = (int)hit,
                    OffsetMs = offsetMs,
                    PlanetAngle = planet != null ? planet.angle : 0d,
                    FloorAngle = floor != null ? floor.exitangle : 0d,
                    KeyCode = _lastKeyCode,
                    PlayerId = 0
                });
            }
        }

        public static void RecordPlayerHit(scrPlayer player, bool isAuto)
        {
            if (!_isRecording || _activeRun == null || ReplayPlayer.IsPlaying || isAuto)
            {
                return;
            }

            KeyPressTimes.Enqueue(Time.unscaledTime);
        }

        public static void RecordHoldRelease(scrPlayer player)
        {
            if (!_isRecording || _activeRun == null || ReplayPlayer.IsPlaying)
            {
                return;
            }

            var conductor = scrConductor.instance;
            var ctrl = scrController.instance;
            if (conductor == null || ctrl == null)
            {
                return;
            }

            _activeRun.Body.Events.Add(new ReplayEvent
            {
                SongPos = conductor.songposition_minusi,
                SeqId = Math.Max(0, ctrl.currentSeqID),
                EventType = ReplayEventType.HoldRelease,
                HitMargin = (int)HitMargin.XPerfect,
                PlayerId = player != null ? player.playerID : 0
            });
        }

        public static void OnRunFinished(scrController ctrl, ReplayResult result, bool overload)
        {
            if (!_isRecording || _activeRun == null || ReplayPlayer.IsPlaying)
            {
                return;
            }

            _isRecording = false;

            var conductor = scrConductor.instance;
            double songPos = conductor != null ? conductor.songposition_minusi : 0d;
            int seqId = ctrl != null ? Math.Max(0, ctrl.currentSeqID) : _activeRun.Header.EndSeqId;

            if (result == ReplayResult.Failed)
            {
                int slot = overload ? 8 : 0;
                _activeRun.Header.JudgementCounts[slot]++;
            }

            _activeRun.Body.Events.Add(new ReplayEvent
            {
                SongPos = songPos,
                SeqId = seqId,
                EventType = result == ReplayResult.Cleared ? ReplayEventType.Win : ReplayEventType.Fail,
                HitMargin = result == ReplayResult.Failed
                    ? (int)(overload ? HitMargin.FailOverload : HitMargin.FailMiss)
                    : (int)HitMargin.XPerfect
            });

            FinalizeHeaderStats(_activeRun, ctrl, result);
            _lastCompletedRun = _activeRun;

            var settings = ReplayModule.CurrentSettings;
            if (settings != null && settings.AutoSave)
            {
                int minTiles = Math.Max(0, settings.MinTilesToAutoSave);
                int progressedTiles = Math.Max(0, _activeRun.Header.EndSeqId - _activeRun.Header.StartSeqId);
                if (result == ReplayResult.Cleared || progressedTiles >= minTiles)
                {
                    TrySaveRun(_lastCompletedRun, isManual: false);
                }
            }
        }

        public static void OnUpdate(float deltaTime, ReplaySettings settings)
        {
            if (ReplayPlayer.IsPlaying)
            {
                return;
            }

            float cutoff = Time.unscaledTime - 1f;
            while (KeyPressTimes.Count > 0 && KeyPressTimes.Peek() < cutoff)
            {
                KeyPressTimes.Dequeue();
            }

            var ctrl = scrController.instance;
            bool inEditorEditMode = ADOBase.isLevelEditor && (scnEditor.instance == null || !scnEditor.instance.playMode);

            // 에디터에서 플레이테스트가 중단(ESC/실패 후 편집 복귀)되면 진행 중이던 버퍼를 수동 저장 가능 상태로 확정합니다.
            if (inEditorEditMode && _isRecording && _activeRun != null)
            {
                _isRecording = false;
                ReplayResult inferred = ctrl != null && ctrl.state == States.Won
                    ? ReplayResult.Cleared
                    : (ctrl != null && (ctrl.state == States.Fail || ctrl.state == States.Fail2)
                        ? ReplayResult.Failed
                        : ReplayResult.Aborted);
                FinalizeHeaderStats(_activeRun, ctrl, inferred);
                _lastCompletedRun = _activeRun;
            }

            // 수동 저장 단축키: 일반/에디터 실패·클리어 상태 또는 직전 완료된 기록이 있을 때 동작
            bool canTriggerManualSave =
                settings != null &&
                settings.ManualSaveKey != KeyCode.None &&
                !ReplayHubUI.IsOpen &&
                (UnityModManager.UI.Instance == null || !UnityModManager.UI.Instance.Opened) &&
                !IsTypingInUiInput() &&
                (_lastCompletedRun != null ||
                 (ctrl != null && (ctrl.state == States.Fail || ctrl.state == States.Fail2 || ctrl.state == States.Won)));

            if (canTriggerManualSave && Input.GetKeyDown(settings.ManualSaveKey))
            {
                TryManualSave(ctrl);
            }

            if (ctrl == null || !ctrl.gameworld || ADOBase.isLevelSelect || ADOBase.isCLS || inEditorEditMode)
            {
                return;
            }

            if (!_isRecording || _activeRun == null)
            {
                return;
            }

            if (Input.anyKeyDown)
            {
                CapturePressedKey();
            }

            if (ctrl.state != States.PlayerControl || ctrl.paused)
            {
                return;
            }

            _frameSampleAccumulator += deltaTime > 0f ? deltaTime : Time.unscaledDeltaTime;
            if (_frameSampleAccumulator < FrameSampleInterval)
            {
                return;
            }

            _frameSampleAccumulator %= FrameSampleInterval;
            SampleFrame(ctrl);
        }

        public static bool TryManualSave(scrController ctrl)
        {
            ReplayData target = _lastCompletedRun ?? _activeRun;
            if (target == null)
            {
                ShowToast(Loc.T("replay.toast.nothing_to_save"));
                return false;
            }

            if (_lastCompletedRun == null && ctrl != null)
            {
                ReplayResult inferred = ctrl.state == States.Won ? ReplayResult.Cleared : ReplayResult.Failed;
                FinalizeHeaderStats(target, ctrl, inferred);
                _lastCompletedRun = target;
            }

            return TrySaveRun(target, isManual: true);
        }

        private static bool TrySaveRun(ReplayData run, bool isManual)
        {
            var settings = ReplayModule.CurrentSettings;
            if (run == null || settings == null)
            {
                return false;
            }

            if (isManual)
            {
                run.Header.IsManualSave = true;
            }

            try
            {
                string dir = ReplayStorage.ResolveDirectory(settings);
                ReplayStorage.Save(run, dir);
                _activeRunSaved = true;

                if (isManual)
                {
                    ShowToast(Loc.F("replay.toast.saved_manual", run.Header.GetDisplayTitle()));
                }
                else
                {
                    ShowToast(Loc.F("replay.toast.saved_auto", run.Header.GetDisplayTitle()));
                }

                return true;
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Error($"[Replay] 저장 실패: {ex.Message}");
                ShowToast(Loc.T("replay.toast.save_failed"));
                return false;
            }
        }

        private static void SampleFrame(scrController ctrl)
        {
            var conductor = scrConductor.instance;
            if (conductor == null)
            {
                return;
            }

            scrPlanet chosen = null;
            scrPlanet other = null;
            scrFloor floor = null;
            try
            {
                chosen = ctrl.chosenPlanet;
                other = chosen != null ? chosen.other : null;
                floor = ctrl.currFloor;
            }
            catch
            {
                return;
            }

            if (chosen == null)
            {
                return;
            }

            Vector3 pivotPos = chosen.transform.position;
            Vector3 orbitPos = other != null ? other.transform.position : pivotPos;

            float speedMult = GCS.currentSpeedTrial > 0f ? GCS.currentSpeedTrial : 1f;
            float tileBpm = (float)(conductor.bpm * (floor != null ? floor.speed : 1f) * speedMult);
            float curBpm = tileBpm;
            if (floor != null && floor.nextfloor != null)
            {
                double dt = floor.nextfloor.entryTimePitchAdj - floor.entryTimePitchAdj;
                if (dt > 0.0005d && dt < 60d)
                {
                    curBpm = (float)(60d / dt);
                }
            }

            float acc = 100f;
            float xacc = 100f;
            var mm = ctrl.mistakesManager;
            if (mm != null)
            {
                if (!float.IsNaN(mm.percentAcc) && !float.IsInfinity(mm.percentAcc))
                {
                    acc = Mathf.Max(0f, mm.percentAcc * 100f);
                }
                if (!float.IsNaN(mm.percentXAcc) && !float.IsInfinity(mm.percentXAcc))
                {
                    xacc = Mathf.Clamp(mm.percentXAcc * 100f, 0f, 100f);
                }
            }

            _activeRun.Body.Frames.Add(new ReplayFrame
            {
                SongPos = conductor.songposition_minusi,
                SeqId = Math.Max(0, ctrl.currentSeqID),
                PivotX = pivotPos.x,
                PivotY = pivotPos.y,
                OrbitX = orbitPos.x,
                OrbitY = orbitPos.y,
                Angle = (float)chosen.angle,
                Acc = acc,
                XAcc = xacc,
                TileBpm = tileBpm,
                CurrentBpm = curBpm,
                Kps = KeyPressTimes.Count
            });
        }

        private static ReplayData CreateNewRun(scrController ctrl, int startSeqId)
        {
            var data = new ReplayData();
            var h = data.Header;
            h.Id = Guid.NewGuid().ToString("N");
            h.RecordedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            h.StartSeqId = Math.Max(0, startSeqId);
            h.StartCheckpoint = GCS.checkpointNum;
            h.Difficulty = (int)GCS.difficulty;
            h.SpeedMultiplier = GCS.currentSpeedTrial > 0f ? GCS.currentSpeedTrial : 1f;
            h.NoFail = ctrl != null && ctrl.noFail;
            h.SceneName = SceneManager.GetActiveScene().name;

            h.CalibrationInputMs = scrConductor.calibration_i * 1000d;

            var lm = scrLevelMaker.instance;
            if (lm != null && lm.listFloors != null && lm.listFloors.Count > 0)
            {
                h.TotalTiles = Math.Max(0, lm.listFloors.Count - 1);
            }

            var game = scnGame.instance;
            bool isOfficialCourse = !ADOBase.isLevelEditor &&
                (ADOBase.isOfficialLevel || ADOBase.isInternalLevel || !ADOBase.isScnGame);

            if (ADOBase.isLevelEditor)
            {
                h.SourceType = ReplaySourceType.Editor;
                PopulateCustomMetadata(h, data.Body, game, allowEmbedIfUnsaved: true);
                h.MapKey = BuildMapKey(h);
            }
            else if (isOfficialCourse)
            {
                h.SourceType = ReplaySourceType.Official;
                h.WorldIndex = scrController.currentWorld;
                h.WorldString = ResolveOfficialCourseId(h.SceneName);
                h.Song = ResolveOfficialCourseTitle(h.WorldString, ctrl);
                h.MapKey = BuildMapKey(h);
            }
            else
            {
                h.SourceType = ReplaySourceType.Custom;
                PopulateCustomMetadata(h, data.Body, game, allowEmbedIfUnsaved: false);
                h.MapKey = BuildMapKey(h);
            }

            return data;
        }

        private static void PopulateCustomMetadata(ReplayHeader h, ReplayBody body, scnGame game, bool allowEmbedIfUnsaved)
        {
            string resolvedPath = game != null ? game.levelPath : null;
            if (string.IsNullOrWhiteSpace(resolvedPath))
            {
                resolvedPath = ADOBase.levelPath;
            }
            if (string.IsNullOrWhiteSpace(resolvedPath) &&
                GCS.customLevelPaths != null &&
                GCS.customLevelIndex >= 0 &&
                GCS.customLevelIndex < GCS.customLevelPaths.Length)
            {
                resolvedPath = GCS.customLevelPaths[GCS.customLevelIndex];
            }

            h.LevelPath = resolvedPath ?? string.Empty;

            if (game == null)
            {
                return;
            }

            if (game.levelData != null)
            {
                h.Song = StripRichText(game.levelData.song);
                h.Artist = StripRichText(game.levelData.artist);
                h.Author = StripRichText(game.levelData.author);

                if (!string.IsNullOrEmpty(game.levelData.author) ||
                    !string.IsNullOrEmpty(game.levelData.artist) ||
                    !string.IsNullOrEmpty(game.levelData.song))
                {
                    try
                    {
                        h.LevelHash = game.levelData.Hash ?? string.Empty;
                    }
                    catch
                    {
                        h.LevelHash = string.Empty;
                    }
                }

                if (allowEmbedIfUnsaved && string.IsNullOrWhiteSpace(h.LevelPath))
                {
                    try
                    {
                        body.EmbeddedLevelJson = game.levelData.Encode();
                        h.HasEmbeddedLevelJson = !string.IsNullOrEmpty(body.EmbeddedLevelJson);
                    }
                    catch
                    {
                        body.EmbeddedLevelJson = null;
                    }
                }
            }
        }

        private static void FinalizeHeaderStats(ReplayData run, scrController ctrl, ReplayResult result)
        {
            var h = run.Header;
            h.Result = result;

            var lm = scrLevelMaker.instance;
            if (lm != null && lm.listFloors != null && lm.listFloors.Count > 0)
            {
                h.TotalTiles = Math.Max(0, lm.listFloors.Count - 1);
            }

            if (ctrl != null)
            {
                h.EndSeqId = result == ReplayResult.Cleared && h.TotalTiles > 0
                    ? h.TotalTiles
                    : Math.Max(0, ctrl.currentSeqID);

                try
                {
                    h.ProgressPercent = result == ReplayResult.Cleared
                        ? 100f
                        : Mathf.Clamp(ctrl.percentComplete * 100f, 0f, 100f);
                }
                catch
                {
                    h.ProgressPercent = h.TotalTiles > 0
                        ? Mathf.Clamp((float)h.EndSeqId / h.TotalTiles * 100f, 0f, 100f)
                        : 0f;
                }

                var mm = ctrl.mistakesManager;
                if (mm != null)
                {
                    if (!float.IsNaN(mm.percentAcc) && !float.IsInfinity(mm.percentAcc))
                    {
                        h.AccuracyPercent = Mathf.Max(0f, mm.percentAcc * 100f);
                    }
                    if (!float.IsNaN(mm.percentXAcc) && !float.IsInfinity(mm.percentXAcc))
                    {
                        h.XAccuracyPercent = Mathf.Clamp(mm.percentXAcc * 100f, 0f, 100f);
                    }
                }
            }

            var conductor = scrConductor.instance;
            if (conductor != null && conductor.song != null && conductor.song.clip != null)
            {
                h.DurationSeconds = Math.Max(0d, Math.Min(conductor.song.clip.length, conductor.songposition_minusi));
            }
            else if (run.Body.Frames.Count > 0)
            {
                h.DurationSeconds = Math.Max(0d, run.Body.Frames[run.Body.Frames.Count - 1].SongPos);
            }

            ReplayJudgementHelper.ComputeOffsetStats(run.Body.Events, out float mean, out float stdDev);
            h.MeanOffsetMs = mean;
            h.StdDevOffsetMs = stdDev;
        }

        private static float ComputeSignedOffsetMs(scrConductor conductor, scrFloor floor, scrPlanet planet, float angleDiff)
        {
            double pitch = conductor != null && conductor.song != null && conductor.song.pitch > 0.01f
                ? conductor.song.pitch
                : 1d;

            if (Math.Abs(angleDiff) > 0.00001f && conductor != null && conductor.bpm > 0f)
            {
                double speed = floor != null && floor.speed > 0.0001f
                    ? floor.speed
                    : (planet != null && planet.planetarySystem != null ? planet.planetarySystem.speed : 1d);
                double radPerSec = Math.PI * (conductor.bpm / 60d) * speed * pitch;
                if (radPerSec > 0.0001d)
                {
                    return (float)((angleDiff / radPerSec) * 1000d);
                }
            }

            if (conductor != null && floor != null)
            {
                double diffSec = (conductor.songposition_minusi - floor.entryTime) / pitch;
                if (!double.IsNaN(diffSec) && !double.IsInfinity(diffSec) && Math.Abs(diffSec) < 5d)
                {
                    return (float)(diffSec * 1000d);
                }
            }

            return 0f;
        }

        private static bool CanRecord(scrController ctrl)
        {
            if (ReplayPlayer.IsPlaying || !ReplayModule.IsModuleActive)
            {
                return false;
            }

            if (ctrl == null || !ctrl.gameworld || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                return false;
            }

            if (ADOBase.isLevelEditor && (scnEditor.instance == null || !scnEditor.instance.playMode))
            {
                return false;
            }

            return true;
        }

        private static string ResolveOfficialCourseId(string sceneName)
        {
            if (ADOBase.isInternalLevel && !string.IsNullOrWhiteSpace(GCS.internalLevelName))
            {
                return GCS.internalLevelName.Trim();
            }

            if (!string.IsNullOrWhiteSpace(sceneName) &&
                !string.Equals(sceneName, "scnGame", StringComparison.OrdinalIgnoreCase))
            {
                return sceneName.Trim();
            }

            return (scrController.currentWorldString ?? string.Empty).Trim();
        }

        private static string ResolveOfficialCourseTitle(string courseId, scrController ctrl)
        {
            if (!string.IsNullOrWhiteSpace(courseId))
            {
                try
                {
                    string localized = ADOBase.GetLocalizedLevelName(courseId);
                    if (!string.IsNullOrWhiteSpace(localized))
                    {
                        return localized.Trim();
                    }
                }
                catch
                {
                    // Fall back to controller levelName below.
                }
            }

            if (ctrl != null)
            {
                if (!string.IsNullOrWhiteSpace(ctrl.levelName))
                {
                    return StripRichText(ctrl.levelName);
                }

                if (!string.IsNullOrWhiteSpace(ctrl.originalLevelName))
                {
                    return StripRichText(ctrl.originalLevelName);
                }
            }

            return !string.IsNullOrWhiteSpace(courseId) ? courseId : "Official";
        }

        private static string BuildMapKey(ReplayHeader h)
        {
            if (h.SourceType == ReplaySourceType.Official)
            {
                string world = !string.IsNullOrEmpty(h.WorldString) ? h.WorldString : h.SceneName;
                return "official:" + world;
            }

            if (!string.IsNullOrEmpty(h.LevelHash))
            {
                return "hash:" + h.LevelHash;
            }

            if (!string.IsNullOrEmpty(h.LevelPath))
            {
                return "path:" + h.LevelPath.ToLowerInvariant();
            }

            return "editor:" + (h.Song ?? "unsaved");
        }

        private static string StripRichText(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }

            var sb = new System.Text.StringBuilder(raw.Length);
            bool insideTag = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '<')
                {
                    insideTag = true;
                    continue;
                }

                if (c == '>' && insideTag)
                {
                    insideTag = false;
                    continue;
                }

                if (!insideTag)
                {
                    sb.Append(c);
                }
            }

            return sb.ToString().Trim();
        }

        private static void CapturePressedKey()
        {
            for (int i = 0; i < TrackedKeys.Length; i++)
            {
                KeyCode key = TrackedKeys[i];
                if (Input.GetKeyDown(key))
                {
                    _lastKeyCode = (int)key;
                    return;
                }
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

        private static bool IsTypingInUiInput()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null)
            {
                return false;
            }

            GameObject selected = es.currentSelectedGameObject;
            if (selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<InputField>() != null)
            {
                return true;
            }

            return false;
        }

        public static void ShowToast(string message, float duration = 2.8f)
        {
            _toastMessage = message;
            _toastUntil = Time.unscaledTime + duration;
        }
    }
}
