using System;
using System.Collections.Generic;
using System.IO;
using BetterAdofai.Core;
using BetterAdofai.Modules.Display;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterAdofai.Modules.Replay
{
    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "ProcessKeyInputs")]
    internal static class ReplayBlockInputPatch
    {
        private static bool Prefix()
        {
            if (ReplayPlayer.IsPlaying && !ReplayPlayer.IsInjectingInput)
            {
                return false;
            }

            if (ReplayHubUI.IsOpen)
            {
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "TogglePauseGame")]
    internal static class ReplayBlockPauseMenuPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (ReplayPlayer.IsPlaying)
            {
                ReplayPlayer.TogglePause();
                __result = ReplayPlayer.IsPaused;
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrMistakesManager), "Save")]
    internal static class ReplayBlockSavePatch
    {
        private static bool Prefix(ref scrMistakesManager.EndLevelInfo __result)
        {
            if (ReplayPlayer.IsPlaying)
            {
                __result = default(scrMistakesManager.EndLevelInfo);
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrMistakesManager), "SaveCustom")]
    internal static class ReplayBlockSaveCustomPatch
    {
        private static bool Prefix(ref scrMistakesManager.EndLevelInfo __result)
        {
            if (ReplayPlayer.IsPlaying)
            {
                __result = default(scrMistakesManager.EndLevelInfo);
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayerManager), "AnyValidInputWasTriggered")]
    internal static class ReplayAutoStartPatch
    {
        private static void Postfix(ref bool __result)
        {
            if (!__result && ReplayPlayer.ShouldAutoStartLevel())
            {
                __result = true;
            }
        }
    }

    /// <summary>
    /// 리플레이 씬 런처 + 결정론적 이벤트 재생·구간 탐색(Scrub)·배속·프레임 단위 이동·고스트 동기화 엔진.
    /// </summary>
    internal static class ReplayPlayer
    {
        private static readonly ReplayGhostOverlay GhostOverlay = new ReplayGhostOverlay();
        private static readonly System.Reflection.FieldInfo PlayerReleasedField =
            AccessTools.Field(typeof(scrPlayer), "validInputWasReleasedThisFrame");
        private static readonly System.Reflection.FieldInfo VfxIndexField =
            AccessTools.Field(typeof(scrVfxPlus), "currentVfxIndex");
        private static readonly System.Reflection.FieldInfo BackgroundsLoadedField =
            AccessTools.Field(typeof(scnGame), "backgroundsLoaded");
        private static readonly System.Reflection.FieldInfo FloorSpritesLoadedField =
            AccessTools.Field(typeof(scnGame), "floorSpritesLoaded");

        private static ReplayData _pendingPrimary;
        private static ReplayData _pendingGhost;
        private static int _pendingStartSeqId;
        private static ReplayVideoExportJob _pendingVideoJob;
        private static string _tempEmbeddedLevelPath;

        private static ReplayData _currentReplay;
        private static int _nextEventIndex;
        private static bool _awaitingGameplayStart;
        private static float _attachStartedAt;
        private static bool _hasReachedEnd;
        private static float _basePitch = 1f;
        private static float _playbackSpeed = 1f;
        private static bool _isPaused;
        private static bool _hideHudForCapture;
        private static bool _showDisplayMetrics = true;
        private static bool _showJudgementCounter = true;
        private static float _launchTimeoutAt;
        private static double _manualPausedSongPos;

        public static bool IsPlaying { get; private set; }
        public static bool IsInjectingInput { get; private set; }
        public static bool IsPaused => _isPaused;
        public static bool HasReachedEnd => _hasReachedEnd;
        public static float PlaybackSpeed => _playbackSpeed;
        public static bool HideHud => _hideHudForCapture;
        public static bool ShowDisplayMetrics => _showDisplayMetrics;
        public static bool ShowJudgementCounter => _showJudgementCounter;
        public static ReplayData CurrentReplay => _currentReplay;
        public static ReplayGhostOverlay Ghost => GhostOverlay;

        public static double CurrentSongPos
        {
            get
            {
                if (_isPaused)
                {
                    return _manualPausedSongPos;
                }

                var conductor = scrConductor.instance;
                return conductor != null ? conductor.songposition_minusi : 0d;
            }
        }

        public static double TotalDuration
        {
            get
            {
                var conductor = scrConductor.instance;
                if (conductor != null && conductor.song != null && conductor.song.clip != null)
                {
                    return conductor.song.clip.length;
                }

                return _currentReplay != null ? Math.Max(0.1d, _currentReplay.Header.DurationSeconds) : 0.1d;
            }
        }

        public static bool CanLaunchReplay(ReplayData data, out string errorReason)
        {
            errorReason = null;
            if (data == null || data.Header == null)
            {
                errorReason = Loc.T("replay.error.load_failed");
                return false;
            }

            var h = data.Header;
            if (h.SourceType == ReplaySourceType.Official)
            {
                if (string.IsNullOrWhiteSpace(h.WorldString) && string.IsNullOrWhiteSpace(h.SceneName))
                {
                    errorReason = Loc.T("replay.error.missing_world");
                    return false;
                }
                return true;
            }

            if (!string.IsNullOrWhiteSpace(h.LevelPath) && File.Exists(h.LevelPath))
            {
                return true;
            }

            if (data.Body != null && !string.IsNullOrEmpty(data.Body.EmbeddedLevelJson))
            {
                return true;
            }

            errorReason = Loc.T("replay.error.missing_level_file");
            return false;
        }

        public static bool Launch(ReplayData primary, ReplayData ghost = null, int startSeqId = 0, ReplayVideoExportJob videoJob = null)
        {
            if (!CanLaunchReplay(primary, out string reason))
            {
                ReplayRecorder.ShowToast(reason);
                return false;
            }

            StopInternal(returnToLobby: false);

            var settings = ReplayModule.CurrentSettings;
            _showDisplayMetrics = videoJob != null ? videoJob.ShowDisplay : (settings == null || settings.DefaultShowDisplayInReplay);
            _showJudgementCounter = videoJob != null ? videoJob.ShowJudgement : (settings == null || settings.DefaultShowJudgementInReplay);
            _hideHudForCapture = videoJob != null;
            _playbackSpeed = 1f;
            _isPaused = false;
            _hasReachedEnd = false;

            _pendingPrimary = primary;
            _pendingGhost = ghost;
            _pendingStartSeqId = Math.Max(0, startSeqId);
            _pendingVideoJob = videoJob;
            _launchTimeoutAt = Time.unscaledTime + 25f;

            ReplayHubUI.Close();

            var h = primary.Header;
            GCS.difficulty = (Difficulty)h.Difficulty;
            GCS.currentSpeedTrial = h.SpeedMultiplier > 0.05f ? h.SpeedMultiplier : 1f;
            GCS.speedTrialMode = Math.Abs(GCS.currentSpeedTrial - 1f) > 0.001f;
            GCS.checkpointNum = Math.Max(0, h.StartCheckpoint);

            try
            {
                if (h.SourceType == ReplaySourceType.Official)
                {
                    string courseId = ResolveOfficialLaunchTarget(h);
                    var ctrl = scrController.instance;

                    if (ctrl != null && !string.IsNullOrWhiteSpace(courseId) && courseId.Contains("-"))
                    {
                        ctrl.EnterLevel(courseId, GCS.speedTrialMode);
                    }
                    else if (!string.IsNullOrWhiteSpace(h.SceneName) &&
                             !string.Equals(h.SceneName, "scnGame", StringComparison.OrdinalIgnoreCase))
                    {
                        SceneManager.LoadScene(h.SceneName);
                    }
                    else if (ctrl != null && !string.IsNullOrWhiteSpace(courseId))
                    {
                        ctrl.EnterLevel(courseId, GCS.speedTrialMode);
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    string levelPath = h.LevelPath;
                    if (string.IsNullOrWhiteSpace(levelPath) || !File.Exists(levelPath))
                    {
                        levelPath = WriteTempEmbeddedLevel(primary);
                    }

                    if (string.IsNullOrWhiteSpace(levelPath) || !File.Exists(levelPath))
                    {
                        ReplayRecorder.ShowToast(Loc.T("replay.error.missing_level_file"));
                        return false;
                    }

                    GCS.internalLevelName = string.Empty;
                    GCS.customLevelPaths = new[] { levelPath };
                    GCS.customLevelIndex = 0;

                    var ctrl = scrController.instance;
                    if (ctrl != null)
                    {
                        ctrl.LoadCustomLevel(levelPath, string.Empty, false);
                    }
                    else
                    {
                        SceneManager.LoadScene("scnGame");
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Error($"[Replay] 씬 로드 실패: {ex}");
                StopInternal(returnToLobby: false);
                ReplayRecorder.ShowToast(Loc.T("replay.error.launch_failed"));
                return false;
            }
        }

        public static void OnUpdate(float deltaTime)
        {
            if (_pendingPrimary != null)
            {
                TryAttachPendingReplay();
                return;
            }

            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            var ctrl = scrController.instance;
            var conductor = scrConductor.instance;
            if (ctrl == null || conductor == null || !ctrl.gameworld || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                StopInternal(returnToLobby: false);
                return;
            }

            if (ReplayVideoExporter.IsExporting)
            {
                ReplayVideoExporter.TickPlayback(ctrl, conductor);
            }

            // 레벨이 PlayerControl에 진입하면 초기 Seek / 영상 녹화 시작
            if (_awaitingGameplayStart)
            {
                if (ctrl.currentState == States.PlayerControl)
                {
                    _awaitingGameplayStart = false;
                    _basePitch = conductor.song != null && conductor.song.pitch > 0.01f
                        ? conductor.song.pitch
                        : (GCS.currentSpeedTrial > 0f ? GCS.currentSpeedTrial : 1f);

                    if (_pendingStartSeqId > 0)
                    {
                        SeekToTile(_pendingStartSeqId);
                        _pendingStartSeqId = 0;
                    }

                    if (_pendingVideoJob != null)
                    {
                        var job = _pendingVideoJob;
                        _pendingVideoJob = null;
                        ReplayVideoExporter.BeginCapture(job, _currentReplay, GhostOverlay.GhostData);
                    }
                }
                else
                {
                    return;
                }
            }

            // 단축키 처리 (영상 녹화 중이 아닐 때만)
            if (!ReplayVideoExporter.IsExporting)
            {
                HandleHotkeys();
            }

            // 종료/실패 상태 감지
            if (!_hasReachedEnd && (ctrl.currentState == States.Fail || ctrl.currentState == States.Fail2 || ctrl.currentState == States.Won))
            {
                _hasReachedEnd = true;
                if (ReplayVideoExporter.IsExporting)
                {
                    ReplayVideoExporter.NotifyReplayEnded();
                }
            }

            if (!_isPaused && ctrl.currentState == States.PlayerControl)
            {
                ApplyPlaybackSpeed(conductor);
                PumpReplayEvents(ctrl, conductor);
                _manualPausedSongPos = conductor.songposition_minusi;
            }

            GhostOverlay.Update(CurrentSongPos);
        }

        public static bool ShouldAutoStartLevel()
        {
            if (!IsPlaying || !_awaitingGameplayStart)
            {
                return false;
            }

            var ctrl = scrController.instance;
            if (ctrl == null || !ctrl.gameworld || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                return false;
            }

            if (scrUIController.instance != null && scrUIController.instance.isWipingToBlack)
            {
                return false;
            }

            var custom = ADOBase.customLevel;
            if (custom != null)
            {
                if (custom.isLoading)
                {
                    return false;
                }

                // 장식·배경·타일 스프라이트 로드가 끝날 때까지 대기(최대 6초 안전 타임아웃)해 장식/이펙트 누락을 방지합니다.
                bool bgLoaded = BackgroundsLoadedField == null || (bool)BackgroundsLoadedField.GetValue(custom);
                bool floorLoaded = FloorSpritesLoadedField == null || (bool)FloorSpritesLoadedField.GetValue(custom);
                if ((!bgLoaded || !floorLoaded) && (Time.unscaledTime - _attachStartedAt) < 6f)
                {
                    return false;
                }
            }

            return ctrl.currentState == States.Start;
        }

        public static void TogglePause()
        {
            SetPaused(!_isPaused);
        }

        public static void SetPaused(bool paused)
        {
            if (!IsPlaying || _isPaused == paused)
            {
                return;
            }

            var ctrl = scrController.instance;
            var conductor = scrConductor.instance;
            _isPaused = paused;

            if (paused)
            {
                _manualPausedSongPos = conductor != null ? conductor.songposition_minusi : _manualPausedSongPos;
                Time.timeScale = 0f;
                if (conductor != null && conductor.song != null)
                {
                    conductor.song.Pause();
                }
                if (ctrl != null)
                {
                    ctrl.audioPaused = true;
                }
            }
            else
            {
                Time.timeScale = _playbackSpeed;
                if (ctrl != null)
                {
                    ctrl.audioPaused = false;
                }
                if (conductor != null && conductor.song != null)
                {
                    conductor.song.pitch = _basePitch * _playbackSpeed;
                    conductor.song.UnPause();
                }
            }
        }

        public static void SetSpeed(float speed)
        {
            _playbackSpeed = Mathf.Clamp(speed, 0.1f, 3.0f);
            if (!IsPlaying || _isPaused)
            {
                return;
            }

            var conductor = scrConductor.instance;
            if (conductor != null)
            {
                ApplyPlaybackSpeed(conductor);
            }
        }

        public static void ToggleHudHidden()
        {
            _hideHudForCapture = !_hideHudForCapture;
        }

        public static void ToggleDisplayMetrics()
        {
            _showDisplayMetrics = !_showDisplayMetrics;
            ApplyDisplayOverrides();
        }

        public static void ToggleJudgementCounter()
        {
            _showJudgementCounter = !_showJudgementCounter;
            ApplyDisplayOverrides();
        }

        public static void ToggleGhost()
        {
            GhostOverlay.Enabled = !GhostOverlay.Enabled;
        }

        public static void SeekToNormalized(float normalized01)
        {
            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            int totalTiles = GetLiveTotalTiles();
            int targetSeq = Mathf.Clamp(Mathf.RoundToInt(normalized01 * totalTiles), 0, totalTiles);
            SeekToTile(targetSeq);
        }

        public static void SeekToTile(int targetSeqId)
        {
            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            var ctrl = scrController.instance;
            var conductor = scrConductor.instance;
            var lm = scrLevelMaker.instance;
            if (ctrl == null || conductor == null || lm == null || lm.listFloors == null || lm.listFloors.Count == 0)
            {
                return;
            }

            bool wasPaused = _isPaused;
            if (wasPaused)
            {
                SetPaused(false);
            }

            int maxTile = Math.Max(0, lm.listFloors.Count - 1);
            int clamped = Mathf.Clamp(targetSeqId, 0, maxTile);

            try
            {
                ResetDecorationsAndEffectsBeforeScrub(lm);

                ctrl.Scrub(clamped, false);
                _hasReachedEnd = false;

                scrFloor targetFloor = lm.listFloors[clamped];
                double targetTime = targetFloor != null ? targetFloor.entryTime : 0d;

                conductor.ScrubMusicToTime(targetTime);
                conductor.songposition_minusi = targetTime;
                _manualPausedSongPos = targetTime;

                RestoreDecorationsAndEffectsAtScrub(clamped, targetTime);

                ApplyPlaybackSpeed(conductor);
                RebuildMistakesUpToSeq(ctrl, clamped);
                RealignEventCursor(clamped, targetTime);
                GhostOverlay.Update(targetTime);
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 구간 이동 실패 (tile {clamped}): {ex.Message}");
            }

            if (wasPaused)
            {
                SetPaused(true);
            }
        }

        public static void StepFrame(int deltaFrames)
        {
            if (!IsPlaying || _currentReplay == null || deltaFrames == 0)
            {
                return;
            }

            if (!_isPaused)
            {
                SetPaused(true);
            }

            var ctrl = scrController.instance;
            var conductor = scrConductor.instance;
            if (ctrl == null || conductor == null)
            {
                return;
            }

            var frames = _currentReplay.Body.Frames;
            double nextSongPos;
            int targetSeq = ctrl.currentSeqID;

            if (frames != null && frames.Count > 0)
            {
                int curIdx = FindClosestFrameIndex(frames, _manualPausedSongPos);
                int nextIdx = Mathf.Clamp(curIdx + deltaFrames, 0, frames.Count - 1);
                ReplayFrame targetFrame = frames[nextIdx];
                nextSongPos = targetFrame.SongPos;
                targetSeq = targetFrame.SeqId;
            }
            else
            {
                nextSongPos = Math.Max(0d, _manualPausedSongPos + deltaFrames * (1d / 60d));
            }

            // 타일 경계를 넘으면 해당 타일로 먼저 Scrub해 트랙/카메라/행성 기준을 맞춥니다.
            if (targetSeq != ctrl.currentSeqID)
            {
                SeekToTile(targetSeq);
            }

            _manualPausedSongPos = nextSongPos;
            conductor.songposition_minusi = nextSongPos;

            if (conductor.song != null && conductor.song.clip != null)
            {
                float clampedAudio = Mathf.Clamp((float)nextSongPos, 0f, Math.Max(0f, conductor.song.clip.length - 0.01f));
                conductor.song.time = clampedAudio;
            }

            try
            {
                if (ctrl.chosenPlanet != null)
                {
                    ctrl.chosenPlanet.Update_RefreshAngles();
                    if (ctrl.chosenPlanet.other != null)
                    {
                        ctrl.chosenPlanet.other.Update_RefreshAngles();
                    }
                }
            }
            catch
            {
                // Ignore refresh error on edge tiles.
            }

            RealignEventCursor(ctrl.currentSeqID, nextSongPos);
            GhostOverlay.Update(nextSongPos);
        }

        public static void RestartReplay()
        {
            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            SetPaused(false);
            SeekToTile(_currentReplay.Header.StartSeqId);
        }

        public static void ExitToHub()
        {
            StopInternal(returnToLobby: true);
        }

        public static void StopOnDisable()
        {
            StopInternal(returnToLobby: false);
        }

        private static void StopInternal(bool returnToLobby)
        {
            if (ReplayVideoExporter.IsExporting)
            {
                ReplayVideoExporter.AbortCapture();
            }

            IsPlaying = false;
            IsInjectingInput = false;
            _awaitingGameplayStart = false;
            _hasReachedEnd = false;
            _isPaused = false;
            _hideHudForCapture = false;
            _playbackSpeed = 1f;
            _pendingPrimary = null;
            _pendingGhost = null;
            _pendingVideoJob = null;
            _currentReplay = null;
            _nextEventIndex = 0;

            Time.timeScale = 1f;
            DisplayModule.ReplayMetricsOverride = null;
            DisplayModule.ReplayJudgementOverride = null;
            GhostOverlay.Destroy();
            CleanupTempEmbeddedLevel();

            if (returnToLobby)
            {
                try
                {
                    ADOBase.GoToLevelSelect();
                }
                catch
                {
                    SceneManager.LoadScene("scnLevelSelect");
                }
            }
        }

        private static void TryAttachPendingReplay()
        {
            if (Time.unscaledTime > _launchTimeoutAt)
            {
                ReplayRecorder.ShowToast(Loc.T("replay.error.launch_failed"));
                StopInternal(returnToLobby: false);
                return;
            }

            var ctrl = scrController.instance;
            var lm = scrLevelMaker.instance;
            if (ctrl == null || !ctrl.gameworld || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                return;
            }

            if (ADOBase.customLevel != null && ADOBase.customLevel.isLoading)
            {
                return;
            }

            if (lm == null || lm.listFloors == null || lm.listFloors.Count == 0)
            {
                return;
            }

            _currentReplay = _pendingPrimary;
            _pendingPrimary = null;
            _nextEventIndex = 0;
            _awaitingGameplayStart = true;
            _attachStartedAt = Time.unscaledTime;
            _hasReachedEnd = false;
            IsPlaying = true;

            ApplyDisplayOverrides();

            if (_pendingGhost != null)
            {
                GhostOverlay.Attach(_pendingGhost);
                _pendingGhost = null;
            }
        }

        private static void PumpReplayEvents(scrController ctrl, scrConductor conductor)
        {
            var events = _currentReplay.Body.Events;
            if (events == null || events.Count == 0)
            {
                return;
            }

            double songPos = conductor.songposition_minusi;
            int safetyLimit = 16;

            while (_nextEventIndex < events.Count && safetyLimit-- > 0)
            {
                ReplayEvent ev = events[_nextEventIndex];
                if (ev.SongPos > songPos + 0.002d)
                {
                    break;
                }

                _nextEventIndex++;

                if (ev.EventType == ReplayEventType.Hit)
                {
                    InjectHit(ctrl, ev);
                }
                else if (ev.EventType == ReplayEventType.HoldRelease)
                {
                    var p = ctrl.playerOne;
                    if (p != null && PlayerReleasedField != null)
                    {
                        PlayerReleasedField.SetValue(p, true);
                    }
                }
            }
        }

        private static void InjectHit(scrController ctrl, ReplayEvent ev)
        {
            var player = ctrl.playerOne;
            if (player == null || !player.alive)
            {
                return;
            }

            try
            {
                scrPlanet chosen = player.planetarySystem != null ? player.planetarySystem.chosenPlanet : ctrl.chosenPlanet;
                if (ev.PlanetAngle != 0d && chosen != null)
                {
                    chosen.angle = ev.PlanetAngle;
                    chosen.cachedAngle = ev.PlanetAngle;
                }

                IsInjectingInput = true;
                player.Hit(null, false);
            }
            catch
            {
                // Ignore edge transition errors.
            }
            finally
            {
                IsInjectingInput = false;
            }
        }

        private static void ResetDecorationsAndEffectsBeforeScrub(scrLevelMaker lm)
        {
            try
            {
                var decManager = scrDecorationManager.instance;
                if (decManager != null)
                {
                    decManager.ResetDecorations();
                    decManager.ResetDecorationHitboxEvents();
                }

                if (lm != null && lm.listFloors != null)
                {
                    for (int i = 0; i < lm.listFloors.Count; i++)
                    {
                        var floor = lm.listFloors[i];
                        if (floor == null)
                        {
                            continue;
                        }

                        var floorEffects = floor.GetComponents<ffxPlusBase>();
                        for (int j = 0; j < floorEffects.Length; j++)
                        {
                            if (floorEffects[j] != null)
                            {
                                floorEffects[j].triggered = false;
                            }
                        }
                    }
                }

                var vfx = scrVfxPlus.instance;
                if (vfx != null && vfx.effects != null)
                {
                    for (int i = 0; i < vfx.effects.Count; i++)
                    {
                        if (vfx.effects[i] != null)
                        {
                            vfx.effects[i].triggered = false;
                        }
                    }
                }
            }
            catch
            {
                // Ignore cleanup failure on scenes without decorations/VFX.
            }
        }

        private static void RestoreDecorationsAndEffectsAtScrub(int targetSeqId, double targetTime)
        {
            try
            {
                var game = scnGame.instance;
                if (game != null)
                {
                    game.PrepVfx(targetSeqId, false);
                }

                var vfx = scrVfxPlus.instance;
                if (vfx != null)
                {
                    vfx.ScrubToTime((float)targetTime);

                    if (VfxIndexField != null && vfx.effects != null)
                    {
                        int nextIdx = 0;
                        while (nextIdx < vfx.effects.Count)
                        {
                            var fx = vfx.effects[nextIdx];
                            if (fx != null && !fx.triggered && (fx.startTime + fx.startEffectOffset) > targetTime)
                            {
                                break;
                            }
                            nextIdx++;
                        }
                        VfxIndexField.SetValue(vfx, nextIdx);
                    }

                    if (vfx.videoBG != null && vfx.videoBG.gameObject.activeSelf && vfx.videoBG.isPrepared)
                    {
                        vfx.videoBG.time = Math.Max(0d, targetTime - vfx.vidOffset);
                    }
                }
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 장식/이펙트 상태 복원 중 오류: {ex.Message}");
            }
        }

        private static void ApplyPlaybackSpeed(scrConductor conductor)
        {
            if (Math.Abs(Time.timeScale - _playbackSpeed) > 0.0001f)
            {
                Time.timeScale = _playbackSpeed;
            }
            if (conductor.song != null)
            {
                conductor.song.pitch = _basePitch * _playbackSpeed;
            }
        }

        private static void ApplyDisplayOverrides()
        {
            DisplayModule.ReplayMetricsOverride = _showDisplayMetrics;
            DisplayModule.ReplayJudgementOverride = _showJudgementCounter;
        }

        private static void RebuildMistakesUpToSeq(scrController ctrl, int seqId)
        {
            var mm = ctrl.mistakesManager;
            if (mm == null)
            {
                return;
            }

            try
            {
                mm.Reset();
                var trackers = scrMistakesManager.marginTrackers;
                if (trackers == null || trackers.Length == 0 || trackers[0] == null)
                {
                    return;
                }

                var events = _currentReplay.Body.Events;
                for (int i = 0; i < events.Count; i++)
                {
                    ReplayEvent ev = events[i];
                    if (ev.SeqId > seqId)
                    {
                        break;
                    }

                    if (ev.EventType == ReplayEventType.Hit ||
                        ev.EventType == ReplayEventType.Miss ||
                        ev.EventType == ReplayEventType.Overload)
                    {
                        trackers[0].AddHit((HitMargin)ev.HitMargin);
                    }
                }

                mm.CalculateTotalAccuracy();
            }
            catch
            {
                // Ignore if mistakes manager is uninitialized.
            }
        }

        private static void RealignEventCursor(int currentSeqId, double songPos)
        {
            var events = _currentReplay.Body.Events;
            _nextEventIndex = 0;
            if (events == null)
            {
                return;
            }

            while (_nextEventIndex < events.Count)
            {
                ReplayEvent ev = events[_nextEventIndex];
                if (ev.SeqId > currentSeqId || (ev.SeqId == currentSeqId && ev.SongPos > songPos + 0.002d))
                {
                    break;
                }
                _nextEventIndex++;
            }
        }

        private static void HandleHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Space))
            {
                TogglePause();
            }
            else if (Input.GetKeyDown(KeyCode.Comma))
            {
                StepFrame(-1);
            }
            else if (Input.GetKeyDown(KeyCode.Period))
            {
                StepFrame(1);
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                if (_isPaused) StepFrame(-1);
                else SeekToTile(Math.Max(0, GetLiveCurrentTile() - 10));
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                if (_isPaused) StepFrame(1);
                else SeekToTile(GetLiveCurrentTile() + 10);
            }
            else if (Input.GetKeyDown(KeyCode.H))
            {
                ToggleHudHidden();
            }
            else if (Input.GetKeyDown(KeyCode.Escape))
            {
                ExitToHub();
            }
        }

        public static int GetLiveCurrentTile()
        {
            var ctrl = scrController.instance;
            return ctrl != null ? Math.Max(0, ctrl.currentSeqID) : 0;
        }

        public static int GetLiveTotalTiles()
        {
            var lm = scrLevelMaker.instance;
            if (lm != null && lm.listFloors != null && lm.listFloors.Count > 0)
            {
                return Math.Max(0, lm.listFloors.Count - 1);
            }

            return _currentReplay != null ? Math.Max(1, _currentReplay.Header.TotalTiles) : 1;
        }

        private static int FindClosestFrameIndex(List<ReplayFrame> frames, double songPos)
        {
            int lo = 0;
            int hi = frames.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (frames[mid].SongPos <= songPos)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return lo;
        }

        private static string ResolveOfficialLaunchTarget(ReplayHeader h)
        {
            // 과거 저장본에서 WorldString이 "1"처럼 월드만 저장된 경우 SceneName("1-X", "1-2")을 우선 사용합니다.
            if (!string.IsNullOrWhiteSpace(h.WorldString) && h.WorldString.Contains("-"))
            {
                return h.WorldString.Trim();
            }

            if (!string.IsNullOrWhiteSpace(h.SceneName) &&
                !string.Equals(h.SceneName, "scnGame", StringComparison.OrdinalIgnoreCase))
            {
                return h.SceneName.Trim();
            }

            return (h.WorldString ?? string.Empty).Trim();
        }

        private static string WriteTempEmbeddedLevel(ReplayData data)
        {
            CleanupTempEmbeddedLevel();
            if (data == null || data.Body == null || string.IsNullOrEmpty(data.Body.EmbeddedLevelJson))
            {
                return null;
            }

            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "BetterAdofai_ReplayLevels_" + System.Diagnostics.Process.GetCurrentProcess().Id);
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "unsaved_editor_replay.adofai");
                File.WriteAllText(path, data.Body.EmbeddedLevelJson, System.Text.Encoding.UTF8);
                _tempEmbeddedLevelPath = path;
                return path;
            }
            catch
            {
                return null;
            }
        }

        private static void CleanupTempEmbeddedLevel()
        {
            if (string.IsNullOrEmpty(_tempEmbeddedLevelPath))
            {
                return;
            }

            try
            {
                string dir = Path.GetDirectoryName(_tempEmbeddedLevelPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
            catch
            {
                // Ignore temp cleanup failure.
            }

            _tempEmbeddedLevelPath = null;
        }
    }
}
