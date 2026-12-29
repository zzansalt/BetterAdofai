using System;
using System.Collections.Generic;
using System.IO;
using BetterAdofai.Core;
using BetterAdofai.Modules.Display;
using DG.Tweening;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityModManagerNet;

namespace BetterAdofai.Modules.Replay
{
    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "UpdateInput")]
    internal static class ReplayBlockUpdateInputPatch
    {
        private static bool Prefix()
        {
            return !ReplayPlayer.ShouldBlockLiveInput();
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "ProcessKeyInputs")]
    internal static class ReplayBlockInputPatch
    {
        private static bool Prefix()
        {
            return !ReplayPlayer.ShouldBlockLiveInput();
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "CountValidKeysPressed")]
    internal static class ReplayBlockCountKeysPatch
    {
        private static bool Prefix(ref int __result)
        {
            if (ReplayPlayer.ShouldBlockLiveInput())
            {
                __result = 0;
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "ValidInputWasTriggered")]
    internal static class ReplayBlockValidInputPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (ReplayPlayer.ShouldBlockLiveInput())
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "ValidInputWasReleased")]
    internal static class ReplayBlockValidReleasePatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (ReplayPlayer.ShouldBlockLiveInput())
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "Hit")]
    internal static class ReplayBlockPlayerHitPatch
    {
        private static bool Prefix(bool isAuto, ref bool __result)
        {
            if (ReplayHubUI.IsOpen)
            {
                __result = false;
                return false;
            }

            if (ReplayPlayer.IsPlaying && !ReplayPlayer.IsInjectingInput && !isAuto)
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrMisc), "GetHitMarginInDeg")]
    internal static class ReplayInjectHitMarginPatch
    {
        private static void Postfix(ref HitMargin __result)
        {
            // 배속(0.25x~2x)이나 프레임 지터로 인해 판정 각도 경계가 달라져
            // 빠름!!/느림!!이 타일을 잘못 진행시키거나 반대로 누락되는 현상을 방지합니다.
            if (ReplayPlayer.IsPlaying && ReplayPlayer.IsInjectingInput && ReplayPlayer.HasInjectingHitMargin)
            {
                __result = ReplayPlayer.InjectingHitMargin;
            }
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scnLevelSelect), "JumpWithKey")]
    internal static class ReplayBlockLobbyJumpKeyPatch
    {
        private static bool Prefix()
        {
            return !ReplayHubUI.IsOpen;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scnLevelSelect), "JumpHorizontal")]
    internal static class ReplayBlockLobbyJumpHoriaPatch
    {
        private static bool Prefix()
        {
            return !ReplayHubUI.IsOpen;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scnLevelSelect), "JumpVertical")]
    internal static class ReplayBlockLobbyJumpVertPatch
    {
        private static bool Prefix()
        {
            return !ReplayHubUI.IsOpen;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "OnDamage")]
    internal static class ReplayProtectDamagePatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (ReplayPlayer.IsPlaying && !ReplayPlayer.IsTriggeringRecordedFail)
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrPlayer), "Die")]
    internal static class ReplayProtectDiePatch
    {
        private static bool Prefix()
        {
            if (ReplayPlayer.IsPlaying && !ReplayPlayer.IsTriggeringRecordedFail)
            {
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "FailAction")]
    internal static class ReplayProtectFailPatch
    {
        private static bool Prefix()
        {
            if (ReplayPlayer.IsPlaying && !ReplayPlayer.IsTriggeringRecordedFail)
            {
                return false;
            }

            return true;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(ffxCheckpoint), "StartEffect")]
    internal static class ReplayBlockCheckpointPatch
    {
        private static bool Prefix()
        {
            return !ReplayPlayer.IsPlaying;
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrConductor), "PlayHitTimes")]
    internal static class ReplayBlockHitSoundsWhenPausedPatch
    {
        private static bool Prefix()
        {
            if (ReplayPlayer.IsPlaying && (ReplayPlayer.IsPaused || ReplayPlayer.IsScrubbing || ReplayVideoExporter.IsExporting))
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
    [HarmonyPatch(typeof(scrUIController), "DifficultyArrowPressed")]
    internal static class ReplayBlockDifficultyArrowPatch
    {
        private static bool Prefix()
        {
            return !(ReplayPlayer.IsPlaying || ReplayPlayer.HasPendingLaunch);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrUIController), "ShowDifficultyContainer")]
    internal static class ReplayBlockShowDifficultyPatch
    {
        private static bool Prefix()
        {
            return !(ReplayPlayer.IsPlaying || ReplayPlayer.HasPendingLaunch);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(Persistence), "SetDefaultDifficulty")]
    internal static class ReplayBlockSaveDifficultyPatch
    {
        private static bool Prefix()
        {
            return !(ReplayPlayer.IsPlaying || ReplayPlayer.HasPendingLaunch);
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
            if (ReplayHubUI.IsOpen)
            {
                __result = false;
                return;
            }

            if (!__result && ReplayPlayer.ShouldAutoStartLevel())
            {
                __result = true;
            }
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrCamera), "LateUpdate")]
    internal static class ReplayCameraPanPatch
    {
        private static void Postfix(scrCamera __instance)
        {
            ReplayPlayer.ApplyFreeCameraLateUpdate(__instance);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scnGame), "LoadLevel")]
    internal static class ReplayEnsureYouTubeStreamPatch
    {
        private static void Prefix()
        {
            if (ReplayPlayer.HasPendingLaunch || ReplayPlayer.IsPlaying)
            {
                ReplayPlayer.EnsureYouTubeStreamSongUrlProperty();
            }
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scnGame), "LoadAndPlayLevel")]
    internal static class ReplayLoadFailGuardPatch
    {
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null && ReplayPlayer.HasPendingLaunch)
            {
                Main.ModEntry?.Logger.Error($"[Replay] 맵 로드 중 예외 발생, 이전 화면으로 복귀합니다: {__exception.Message}");
                ReplayPlayer.OnLaunchLoadFailed();
                return null;
            }

            return __exception;
        }
    }

    internal enum ReplayOriginKind
    {
        Lobby = 0,
        Official = 1,
        Custom = 2,
        Editor = 3
    }

    internal sealed class ReplayOriginContext
    {
        public ReplayOriginKind Kind = ReplayOriginKind.Lobby;
        public string SceneName = string.Empty;
        public string WorldString = string.Empty;
        public string LevelPath = string.Empty;
        public float SpeedMultiplier = 1f;
        public int Difficulty = 1;
        public int CheckpointNum;

        public static ReplayOriginContext CaptureCurrent()
        {
            var ctx = new ReplayOriginContext
            {
                SceneName = SceneManager.GetActiveScene().name ?? string.Empty,
                SpeedMultiplier = GCS.currentSpeedTrial > 0.05f ? GCS.currentSpeedTrial : 1f,
                Difficulty = (int)GCS.difficulty,
                CheckpointNum = Math.Max(0, GCS.checkpointNum)
            };

            if (ADOBase.isLevelSelect || ADOBase.isCLS ||
                string.Equals(ctx.SceneName, GCNS.sceneLevelSelect, StringComparison.OrdinalIgnoreCase))
            {
                ctx.Kind = ReplayOriginKind.Lobby;
                return ctx;
            }

            if (ADOBase.isLevelEditor)
            {
                ctx.Kind = ReplayOriginKind.Editor;
                ctx.LevelPath = ResolveCurrentLevelPath();
                return ctx;
            }

            if (ADOBase.isOfficialLevel || ADOBase.isInternalLevel || !ADOBase.isScnGame)
            {
                ctx.Kind = ReplayOriginKind.Official;
                if (ADOBase.isInternalLevel && !string.IsNullOrWhiteSpace(GCS.internalLevelName))
                {
                    ctx.WorldString = GCS.internalLevelName.Trim();
                }
                else if (!string.IsNullOrWhiteSpace(ctx.SceneName) &&
                         !string.Equals(ctx.SceneName, "scnGame", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.WorldString = ctx.SceneName;
                }
                else
                {
                    ctx.WorldString = scrController.currentWorldString ?? string.Empty;
                }
                return ctx;
            }

            ctx.Kind = ReplayOriginKind.Custom;
            ctx.LevelPath = ResolveCurrentLevelPath();
            return ctx;
        }

        private static string ResolveCurrentLevelPath()
        {
            var game = scnGame.instance;
            if (game != null && !string.IsNullOrWhiteSpace(game.levelPath))
            {
                return game.levelPath;
            }

            if (!string.IsNullOrWhiteSpace(ADOBase.levelPath))
            {
                return ADOBase.levelPath;
            }

            if (GCS.customLevelPaths != null &&
                GCS.customLevelIndex >= 0 &&
                GCS.customLevelIndex < GCS.customLevelPaths.Length)
            {
                return GCS.customLevelPaths[GCS.customLevelIndex] ?? string.Empty;
            }

            return string.Empty;
        }
    }

    /// <summary>
    /// 리플레이 씬 런처 + 입력 완전 격리·동기화 이벤트 재생·구간 이동(공+카메라+오디오+장식/VFX)·
    /// 자유 카메라 패닝/줌·배속·프레임 단위 이동·종료 시 로비 자동 복귀 엔진.
    /// </summary>
    internal static class ReplayPlayer
    {
        private struct FloorOriginalState
        {
            public Vector3 StartPos;
            public int SortingOrder;
            public bool HasSortingOrder;
        }

        private static readonly ReplayGhostOverlay GhostOverlay = new ReplayGhostOverlay();
        private static readonly Dictionary<int, FloorOriginalState> FloorSnapshots = new Dictionary<int, FloorOriginalState>();
        private static readonly System.Reflection.FieldInfo PlayerReleasedField =
            AccessTools.Field(typeof(scrPlayer), "validInputWasReleasedThisFrame");
        private static readonly System.Reflection.FieldInfo BackgroundsLoadedField =
            AccessTools.Field(typeof(scnGame), "backgroundsLoaded");
        private static readonly System.Reflection.FieldInfo FloorSpritesLoadedField =
            AccessTools.Field(typeof(scnGame), "floorSpritesLoaded");
        private static readonly System.Reflection.FieldInfo CurrentSongKeyField =
            AccessTools.Field(typeof(scnGame), "currentSongKey");
        private static readonly System.Reflection.FieldInfo IndependentUpdateField =
            AccessTools.Field(typeof(scnGame), "_isIndependentUpdateField");
        private static readonly System.Reflection.FieldInfo LastReportedPlayheadField =
            AccessTools.Field(typeof(scrConductor), "lastReportedPlayheadPosition");
        private static readonly System.Reflection.FieldInfo HitSoundsDataField =
            AccessTools.Field(typeof(scrConductor), "hitSoundsData");
        private static readonly System.Reflection.FieldInfo HoldSoundsDataField =
            AccessTools.Field(typeof(scrConductor), "holdSoundsData");
        private static readonly System.Reflection.FieldInfo NextHitSoundField =
            AccessTools.Field(typeof(scrConductor), "nextHitSoundToSchedule");
        private static readonly System.Reflection.FieldInfo NextHoldSoundField =
            AccessTools.Field(typeof(scrConductor), "nextHoldSoundToSchedule");
        private static readonly System.Reflection.FieldInfo NextExtraTickField =
            AccessTools.Field(typeof(scrConductor), "nextExtraTickToSchedule");
        private static readonly System.Reflection.FieldInfo FloorOpacityLastFrameField =
            AccessTools.Field(typeof(scrFloor), "opacityLastFrame");
        private static readonly System.Reflection.MethodInfo UpdateDifficultyUiMethod =
            AccessTools.Method(typeof(scrUIController), "UpdateDifficultyUI");

        private static ReplayData _pendingPrimary;
        private static ReplayData _pendingGhost;
        private static int _pendingStartSeqId;
        private static ReplayVideoExportJob _pendingVideoJob;
        private static string _tempEmbeddedLevelPath;
        private static ReplayOriginContext _returnOrigin;
        private static bool _pendingReturnNavigation;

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
        private static bool _showComboCounter = true;
        private static bool _showProgressBar = true;
        private static float _launchTimeoutAt;
        private static double _manualPausedSongPos;
        private static bool _isLoadingYouTubeStream;
        private static bool _notifiedYtMissing;
        private static bool _notifiedYtTimeout;
        private static bool _capturedBasePitch;
        private static bool _capturedFloorSnapshots;
        private static Color _initialBgColor = Color.black;
        private static bool _capturedInitialBgColor;

        // 자유 카메라 패닝/줌 상태
        private static Vector2 _cameraPanOffset = Vector2.zero;
        private static float _cameraZoomScale = 1f;
        private static float _origCameraUserMultiplier = 1f;
        private static bool _savedOrigCamMult;
        private static bool _isDraggingCamera;
        private static Vector3 _lastMousePos;
        private static Vector3 _cameraAnchorPos;
        private static bool _hasCameraAnchor;

        public static bool IsPlaying { get; private set; }
        public static bool HasPendingLaunch => _pendingPrimary != null;
        public static bool IsInjectingInput { get; private set; }
        public static bool HasInjectingHitMargin { get; private set; }
        public static HitMargin InjectingHitMargin { get; private set; }
        public static bool IsTriggeringRecordedFail { get; private set; }
        public static bool IsScrubbing { get; private set; }
        public static bool IsPaused => _isPaused;
        public static bool HasReachedEnd => _hasReachedEnd;
        public static bool IsLoadingYouTubeStream => _isLoadingYouTubeStream;
        public static float PlaybackSpeed => _playbackSpeed;
        public static bool HideHud => _hideHudForCapture;
        public static bool ShowDisplayMetrics => _showDisplayMetrics;
        public static bool ShowJudgementCounter => _showJudgementCounter;
        public static bool ShowComboCounter => _showComboCounter;
        public static bool ShowProgressBar => _showProgressBar;
        public static ReplayData CurrentReplay => _currentReplay;
        public static ReplayGhostOverlay Ghost => GhostOverlay;
        internal static ReplayOriginContext ReturnOrigin => _returnOrigin;
        internal static float EffectiveAudioPitch => (_basePitch > 0.01f ? _basePitch : 1f) * _playbackSpeed;
        internal static double GetLiveCountdownOffset(scrConductor conductor) => GetCountdownOffset(conductor);

        internal static void SilenceLiveAudioForExport(scrConductor conductor)
        {
            ClearScheduledHitSounds(conductor);
            if (conductor != null && conductor.song != null)
            {
                try { conductor.song.Stop(); } catch { }
            }
        }
        public static bool IsFreeCameraActive =>
            _cameraPanOffset.sqrMagnitude > 0.0004f || Math.Abs(_cameraZoomScale - 1f) > 0.01f;

        public static bool ShouldBlockLiveInput()
        {
            if (ReplayHubUI.IsOpen)
            {
                return true;
            }

            return IsPlaying && !IsInjectingInput;
        }

        public static double CurrentSongPos
        {
            get
            {
                double maxDur = TotalDuration;
                if (ReplayVideoExporter.IsExporting)
                {
                    return ClampSongPos(ReplayVideoExporter.CurrentRenderSongPos, maxDur);
                }

                if (_isPaused)
                {
                    return ClampSongPos(_manualPausedSongPos, maxDur);
                }

                var conductor = scrConductor.instance;
                var ctrl = scrController.instance;
                if (conductor == null)
                {
                    return 0d;
                }

                if (conductor.hasSongStarted)
                {
                    return ClampSongPos(conductor.songposition_minusi, maxDur);
                }

                if (ctrl != null && ctrl.currentSeqID > 0)
                {
                    try
                    {
                        var floor = ctrl.currFloor;
                        if (floor != null && floor.entryTime > 0d)
                        {
                            return ClampSongPos(floor.entryTime, maxDur);
                        }
                    }
                    catch
                    {
                        // Ignore transient floor error.
                    }
                }

                return 0d;
            }
        }

        public static double TotalDuration
        {
            get
            {
                var conductor = scrConductor.instance;
                if (conductor != null && conductor.song != null && conductor.song.clip != null && conductor.song.clip.length > 0.05f)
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

            ReplayOriginContext preservedOrigin = ReplayHubUI.CurrentOrigin ?? _returnOrigin ?? ReplayOriginContext.CaptureCurrent();
            StopInternal(navigateBack: false);

            _returnOrigin = preservedOrigin;
            var settings = ReplayModule.CurrentSettings;
            _showDisplayMetrics = videoJob != null ? videoJob.ShowDisplay : (settings == null || settings.DefaultShowDisplayInReplay);
            _showJudgementCounter = videoJob != null ? videoJob.ShowJudgement : (settings == null || settings.DefaultShowJudgementInReplay);
            _showComboCounter = videoJob != null ? videoJob.ShowDisplay : (settings == null || settings.DefaultShowComboInReplay);
            _showProgressBar = videoJob != null ? videoJob.ShowProgressBar : (settings == null || settings.DefaultShowProgressBarInReplay);
            _hideHudForCapture = videoJob != null;
            _playbackSpeed = 1f;
            _isPaused = false;
            _hasReachedEnd = false;
            _manualPausedSongPos = 0d;

            int recordedStart = ResolveRecordedStartTile(primary);
            int effectiveStartSeq = startSeqId > 0 ? Math.Max(startSeqId, recordedStart) : recordedStart;
            _pendingPrimary = primary;
            _pendingGhost = ghost;
            _pendingStartSeqId = effectiveStartSeq;
            _pendingVideoJob = videoJob;
            _launchTimeoutAt = Time.unscaledTime + 10f;

            ReplayHubUI.Close();

            // 일시정지 메뉴(PauseMenu)가 열린 상태에서 리플레이를 시작할 때도 컨트롤러가 멈춰있지 않도록 복구합니다.
            if (scrController.instance != null)
            {
                scrController.instance.paused = false;
                scrController.instance.audioPaused = false;
                scrController.instance.enabled = true;
            }

            var h = primary.Header;
            GCS.difficulty = (Difficulty)h.Difficulty;
            GCS.currentSpeedTrial = h.SpeedMultiplier > 0.05f ? h.SpeedMultiplier : 1f;
            GCS.speedTrialMode = Math.Abs(GCS.currentSpeedTrial - 1f) > 0.001f;
            // 공식/커스텀 모두 체크포인트 부활 상태(States.Checkpoint·음소거·4박자 되감기)로 빠지지 않게 0으로 띄운 뒤 SeekToTile로 정확히 진입합니다.
            GCS.checkpointNum = 0;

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

                    // ADOBase.isInternalLevel은 GCS.internalLevelName != null을 검사하므로 반드시 null로 비웁니다.
                    EnsureYouTubeStreamSongUrlProperty();
                    GCS.internalLevelName = null;
                    GCS.loadCustomFromBundle = false;
                    GCS.customLevelId = string.Empty;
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
                StopInternal(navigateBack: false);
                ReplayRecorder.ShowToast(Loc.T("replay.error.launch_failed"));
                return false;
            }
        }

        public static void OnUpdate(float deltaTime)
        {
            if (_pendingReturnNavigation)
            {
                _pendingReturnNavigation = false;
                ExecuteReturnNavigation();
                return;
            }

            if (_pendingPrimary != null)
            {
                TryAttachPendingReplay();
                return;
            }

            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            EnforceRecordedDifficulty();

            var ctrl = scrController.instance;
            var conductor = scrConductor.instance;
            if (ctrl == null || conductor == null || !ctrl.gameworld || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                StopInternal(navigateBack: false);
                return;
            }

            if (ReplayVideoExporter.IsExporting)
            {
                ReplayVideoExporter.TickPlayback(ctrl, conductor);
            }

            // 레벨이 PlayerControl에 진입하면 초기 스냅샷·Seek·영상 녹화 시작
            if (_awaitingGameplayStart)
            {
                if (_pendingStartSeqId > 0 && ctrl.state == States.Countdown)
                {
                    ctrl.forceNoCountdown = true;
                }

                if (ctrl.state == States.PlayerControl)
                {
                    _awaitingGameplayStart = false;
                    ctrl.forceNoCountdown = false;
                    EnsureBaseStateCaptured(conductor, scrLevelMaker.instance);

                    if (ctrl.playerOne != null)
                    {
                        ctrl.playerOne.responsive = true;
                    }

                    int targetStart = _pendingStartSeqId > 0 ? _pendingStartSeqId : GetRecordedStartTile();
                    _pendingStartSeqId = 0;
                    if (targetStart > 0 && ctrl.currentSeqID != targetStart)
                    {
                        SeekToTile(targetStart);
                    }
                    else if (targetStart > 0)
                    {
                        RealignEventCursorToTile(ctrl.currentSeqID);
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

            // 자유 카메라 입력 + 단축키 처리 (영상 녹화 중이 아닐 때만)
            if (!ReplayVideoExporter.IsExporting)
            {
                HandleHotkeys();
                HandleFreeCameraInput();
            }

            // 종료/실패 시 자동으로 나가지 않고 현재 위치에서 재생만 일시정지합니다.
            if (!_hasReachedEnd && (ctrl.state == States.Fail || ctrl.state == States.Fail2 || ctrl.state == States.Won))
            {
                _hasReachedEnd = true;
                if (ReplayVideoExporter.IsExporting)
                {
                    ReplayVideoExporter.NotifyReplayEnded();
                }
                else
                {
                    SetPaused(true);
                }
            }

            if (!_isPaused && ctrl.state == States.PlayerControl)
            {
                ApplyPlaybackSpeed(conductor);
                PumpReplayEvents(ctrl, conductor);
                _manualPausedSongPos = CurrentSongPos;

                // 중단(Aborted) 기록 등 종료 이벤트 없이 마지막 녹화 시점을 지나친 경우 제자리 회전 대신 깔끔히 정지합니다.
                if (!_hasReachedEnd &&
                    _currentReplay.Header.Result != ReplayResult.Cleared &&
                    _currentReplay.Body != null &&
                    _currentReplay.Body.Events != null &&
                    _currentReplay.Body.Events.Count > 0 &&
                    _nextEventIndex >= _currentReplay.Body.Events.Count)
                {
                    double lastEvPos = _currentReplay.Body.Events[_currentReplay.Body.Events.Count - 1].SongPos;
                    if (conductor.songposition_minusi > lastEvPos + 0.35d)
                    {
                        _hasReachedEnd = true;
                        if (ReplayVideoExporter.IsExporting)
                        {
                            ReplayVideoExporter.NotifyReplayEnded();
                        }
                        else
                        {
                            SetPaused(true);
                        }
                    }
                }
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

                bool bgLoaded = BackgroundsLoadedField == null || (bool)BackgroundsLoadedField.GetValue(custom);
                bool floorLoaded = FloorSpritesLoadedField == null || (bool)FloorSpritesLoadedField.GetValue(custom);
                if ((!bgLoaded || !floorLoaded) && (Time.unscaledTime - _attachStartedAt) < 6f)
                {
                    return false;
                }

                // YouTubeStream 맵은 외부 .ogg 스트리밍 다운로드가 완료될 때까지 자동 시작을 대기합니다.
                if (IsWaitingForYouTubeStream(custom))
                {
                    _isLoadingYouTubeStream = true;
                    return false;
                }
            }

            _isLoadingYouTubeStream = false;
            return ctrl.state == States.Start;
        }

        public static void EnsureYouTubeStreamSongUrlProperty()
        {
            if (!IsYouTubeStreamModActive())
            {
                return;
            }

            try
            {
                if (GCS.settingsInfo == null ||
                    !GCS.settingsInfo.TryGetValue("SongSettings", out var songSettingsInfo) ||
                    songSettingsInfo == null ||
                    songSettingsInfo.propertiesInfo == null ||
                    songSettingsInfo.propertiesInfo.ContainsKey("songURL"))
                {
                    return;
                }

                // YouTubeStream은 scnEditor.Awake에서만 songURL 프로퍼티를 등록하므로,
                // 에디터를 거치지 않고 로비에서 바로 리플레이를 열 때도 디코딩되도록 먼저 등록합니다.
                Type setupType = AccessTools.TypeByName("YouTubeStream.MainPatch.SetupProperties");
                var prefix = setupType != null ? AccessTools.Method(setupType, "Prefix") : null;
                prefix?.Invoke(null, null);
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] YouTubeStream songURL 프로퍼티 선등록 실패: {ex.Message}");
            }
        }

        private static bool IsYouTubeStreamModActive()
        {
            try
            {
                var mod = UnityModManager.FindMod("YouTubeStream");
                if (mod != null)
                {
                    return mod.Enabled && mod.Active;
                }
            }
            catch
            {
                // Fall back to reflection below.
            }

            try
            {
                Type mainType = AccessTools.TypeByName("YouTubeStream.Main");
                var enabledProp = mainType != null ? AccessTools.Property(mainType, "IsEnabled") : null;
                return enabledProp != null && (bool)enabledProp.GetValue(null, null);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetYouTubeStreamSongUrl(scnGame custom, out string songUrl)
        {
            songUrl = null;
            if (custom == null || custom.levelData == null)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(custom.levelData.songFilename))
            {
                return false;
            }

            var songSettings = custom.levelData.songSettings;
            if (songSettings == null)
            {
                return false;
            }

            if (!songSettings.TryGet("songURL", out string url) || string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            songUrl = url.Trim();
            return true;
        }

        private static bool IsWaitingForYouTubeStream(scnGame custom)
        {
            if (!TryGetYouTubeStreamSongUrl(custom, out string songUrl))
            {
                return false;
            }

            if (!IsYouTubeStreamModActive())
            {
                if (!_notifiedYtMissing)
                {
                    _notifiedYtMissing = true;
                    ReplayRecorder.ShowToast(Loc.T("replay.toast.youtubestream_missing"), 4f);
                }
                return false;
            }

            string expectedKey;
            try
            {
                expectedKey = Path.GetFileName(songUrl) + ".ogg*external";
            }
            catch
            {
                return false;
            }

            string currentKey = CurrentSongKeyField != null ? CurrentSongKeyField.GetValue(custom) as string : null;
            var conductor = scrConductor.instance;
            bool loaded = string.Equals(currentKey, expectedKey, StringComparison.Ordinal) &&
                conductor != null &&
                conductor.song != null &&
                conductor.song.clip != null;

            if (loaded)
            {
                return false;
            }

            if ((Time.unscaledTime - _attachStartedAt) >= 60f)
            {
                if (!_notifiedYtTimeout)
                {
                    _notifiedYtTimeout = true;
                    ReplayRecorder.ShowToast(Loc.T("replay.toast.youtubestream_timeout"), 4f);
                }
                return false;
            }

            return true;
        }

        public static void TogglePause()
        {
            if (_isPaused && _hasReachedEnd)
            {
                var ctrl = scrController.instance;
                if (ctrl == null || ctrl.state != States.PlayerControl || GetLiveCurrentTile() >= GetReplayEndTile())
                {
                    RestartReplay();
                    return;
                }
            }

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
                _manualPausedSongPos = CurrentSongPos;
                Time.timeScale = 0f;
                if (conductor != null && conductor.song != null)
                {
                    conductor.song.Pause();
                }
                ClearScheduledHitSounds(conductor);
                var vfx = scrVfxPlus.instance;
                if (vfx != null && vfx.videoBG != null && vfx.videoBG.isPlaying)
                {
                    vfx.videoBG.Pause();
                }
                if (ctrl != null)
                {
                    ctrl.paused = true;
                    ctrl.audioPaused = true;
                }
            }
            else
            {
                Time.timeScale = _playbackSpeed;
                if (ctrl != null)
                {
                    ctrl.paused = false;
                    ctrl.audioPaused = false;
                }
                ResumeVfxPausedTweens();
                if (conductor != null)
                {
                    float targetPitch = _basePitch * _playbackSpeed;
                    ClearScheduledHitSounds(conductor);
                    SyncConductorAndAudioToSongPos(conductor, _manualPausedSongPos, targetPitch, startPaused: false);
                    RescheduleHitSoundsFromTile(conductor, ctrl != null ? ctrl.currentSeqID : 0);
                    double countdownOffset = GetCountdownOffset(conductor);
                    SyncVideoAfterScrub(_manualPausedSongPos, countdownOffset, targetPitch, wasPaused: false);
                }
            }
        }

        public static void SetSpeed(float speed)
        {
            float clamped = Mathf.Clamp(speed, 0.1f, 3.0f);
            if (Math.Abs(_playbackSpeed - clamped) < 0.0001f)
            {
                return;
            }

            _playbackSpeed = clamped;
            if (!IsPlaying || _isPaused)
            {
                return;
            }

            var conductor = scrConductor.instance;
            if (conductor != null)
            {
                double curPos = CurrentSongPos;
                float targetPitch = _basePitch * _playbackSpeed;
                Time.timeScale = _playbackSpeed;
                ClearScheduledHitSounds(conductor);
                SyncConductorAndAudioToSongPos(conductor, curPos, targetPitch, startPaused: false);
                var ctrl = scrController.instance;
                RescheduleHitSoundsFromTile(conductor, ctrl != null ? ctrl.currentSeqID : 0);
                SyncVideoAfterScrub(curPos, GetCountdownOffset(conductor), targetPitch, wasPaused: false);
            }
        }

        public static void ResetFreeCamera()
        {
            _cameraPanOffset = Vector2.zero;
            _cameraZoomScale = 1f;
            _isDraggingCamera = false;
            _hasCameraAnchor = false;

            var cam = scrCamera.instance;
            if (cam != null && _savedOrigCamMult)
            {
                cam.userSizeMultiplier = _origCameraUserMultiplier;
                try { cam.UpdateSize(); } catch { }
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

        public static void ToggleComboCounter()
        {
            _showComboCounter = !_showComboCounter;
            ApplyDisplayOverrides();
        }

        public static void ToggleProgressBar()
        {
            _showProgressBar = !_showProgressBar;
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

            int minTile = GetRecordedStartTile();
            int maxTile = GetRecordedEndTile();
            int targetSeq = minTile + Mathf.RoundToInt(Mathf.Clamp01(normalized01) * Math.Max(0, maxTile - minTile));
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

            _awaitingGameplayStart = false;
            EnsureBaseStateCaptured(conductor, lm);
            ResetFreeCamera();

            bool wasPaused = _isPaused;
            Time.timeScale = 1f;
            ctrl.paused = false;
            ctrl.audioPaused = false;

            int maxTile = Math.Max(0, lm.listFloors.Count - 1);
            int recMin = Mathf.Clamp(GetRecordedStartTile(), 0, maxTile);
            int recMax = Mathf.Clamp(GetRecordedEndTile(), recMin, maxTile);
            int clamped = Mathf.Clamp(targetSeqId, recMin, recMax);

            try
            {
                // 1) 진행 중이던 DOTween·카메라·필터·타일·장식·VFX·히트사운드를 레벨 시작 상태로 완전 초기화합니다.
                //    PrepVfx와 ScrubToTime 내부 duration은 _basePitch(1x) 기준이므로 먼저 _basePitch로 맞춥니다.
                ClearScheduledHitSounds(conductor);
                float scrubPitch = _basePitch > 0.01f ? _basePitch : 1f;
                if (conductor.song != null)
                {
                    conductor.song.pitch = scrubPitch;
                }

                ReviveIfNeeded(ctrl);

                // 1-b) 모든 트윈·카메라·필터·배경·행성 스케일·타일·장식을 레벨 시작 상태로 초기화하고
                //      반드시 seqID=0 기준으로 전체 VFX 큐를 정렬 상태로 재구성합니다.
                //      (PrepVfx에 targetSeqId>0을 넘기면 정렬 전 ScrubToTime이 실행되고 이전 타일 이벤트가 누락됩니다.)
                ResetSceneVisualsForScrub(ctrl, lm, clamped);

                var vfx = scrVfxPlus.instance;
                List<ffxPlusBase> preparedEffects = null;
                if (vfx != null && vfx.effects != null && vfx.effects.Count > 0)
                {
                    preparedEffects = new List<ffxPlusBase>(vfx.effects);
                    vfx.effects.Clear();
                }

                // 2) ctrl.Scrub 내부의 중복 ScrubToTime/PlayHitTimes가 돌지 않게 막은 채 행성과 시퀀스만 이동합니다.
                bool prevSeparateCountdown = conductor.separateCountdownTime;
                IsScrubbing = true;
                try
                {
                    if (clamped == 0)
                    {
                        conductor.separateCountdownTime = false;
                    }
                    ctrl.Scrub(clamped, true);
                }
                finally
                {
                    conductor.separateCountdownTime = prevSeparateCountdown;
                    IsScrubbing = false;
                }
                _hasReachedEnd = false;

                int actualSeq = Mathf.Clamp(ctrl.currentSeqID, 0, maxTile);
                scrFloor actualFloor = lm.listFloors[actualSeq];
                SyncFloorGlowsUpToTile(lm, actualSeq);

                double countdownOffset = GetCountdownOffset(conductor);
                double actualTime;
                if (actualSeq == 0)
                {
                    // 0번 타일은 entryTime=0이고 angleLength에 (adjustedCountdownTicks-1)*PI가 포함되어 있으므로
                    // FirstFloorAngleSetup + lastHit=0 기준으로 카운트다운 직후 1박자 앞(t0Ready)에 정확히 정렬합니다.
                    actualTime = ComputeTileZeroStartTime(conductor, lm);
                    ApplyTileZeroPlanetState(ctrl, actualFloor);
                }
                else
                {
                    actualTime = actualFloor != null
                        ? Math.Max(actualFloor.entryTimeAfterExtraBeats, countdownOffset)
                        : 0d;
                }

                // 3) 정렬된 전체 VFX 큐를 복원하고 0초부터 actualTime까지 단 한 번만 정방향으로 ScrubToTime을 적용합니다.
                //    (공식 레벨·커스텀 레벨·에디터·0번 타일 모두 동일하게 시간순으로 이펙트/장식이 재현됩니다.)
                if (vfx != null)
                {
                    if (preparedEffects != null)
                    {
                        vfx.effects = preparedEffects;
                    }
                    vfx.ScrubToTime((float)actualTime);
                }

                ScrubPassedRunOnHitVisualEffects(lm, actualSeq, (float)actualTime);

                if (wasPaused)
                {
                    PauseVfxTweens();
                }
                else
                {
                    ResumeVfxPausedTweens();
                }

                // 4) 행성 각도 계산(Update_RefreshAngles)이 최신 songposition_minusi를 쓰도록 먼저 반영합니다.
                float targetPitch = scrubPitch * _playbackSpeed;
                conductor.hasSongStarted = true;
                conductor.songposition_minusi = actualTime;
                _manualPausedSongPos = ClampSongPos(actualTime, TotalDuration);

                // 5) MoveTrack으로 actualFloor가 이동한 경우 공 위치와 각도를 이동된 타일에 재동기화합니다.
                SyncPlanetToMovedFloor(ctrl, actualFloor);

                // 6) 모든 타일의 속도(토끼/거북이)·회전·포털 아이콘 가시성과 알파를 현재 floor.opacity 기준으로 즉시 복구합니다.
                //    (scrFloor.LateUpdate는 paused 상태에서 SetIconColor를 건너뛰고 opacityLastFrame만 덮어쓰는 문제가 있습니다.)
                RefreshAllFloorIcons(lm);

                // 7) MoveCamera 고정 카메라(followMode=false)는 존중하고 추적 모드일 때만 즉시 스냅합니다.
                SyncCameraAfterScrub(ctrl, actualFloor);

                // 8) ADOFAI 원본 항등식(calibration_i·addoffset·separateCountdownTime 포함)으로
                //    PlayScheduled 기반 0ms 오디오·dspTimeSong 동기화 및 히트사운드 정리를 수행합니다.
                ClearScheduledHitSounds(conductor);
                SyncConductorAndAudioToSongPos(conductor, actualTime, targetPitch, startPaused: wasPaused);
                if (!wasPaused)
                {
                    RescheduleHitSoundsFromTile(conductor, actualSeq);
                }

                // 9) 배경 비디오 동기화
                SyncVideoAfterScrub(actualTime, countdownOffset, targetPitch, wasPaused);

                RebuildMistakesUpToSeq(ctrl, actualSeq);
                RealignEventCursorToTile(actualSeq);
                GhostOverlay.Update(actualTime);
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 구간 이동 실패 (tile {clamped}): {ex.Message}");
            }

            if (wasPaused)
            {
                _isPaused = true;
                Time.timeScale = 0f;
                ctrl.paused = true;
                ctrl.audioPaused = true;
                ClearScheduledHitSounds(conductor);
            }
            else
            {
                _isPaused = false;
                Time.timeScale = _playbackSpeed;
                ctrl.paused = false;
                ctrl.audioPaused = false;
            }
        }

        public static void StepTile(int deltaTiles, bool pausePlayback = true)
        {
            if (!IsPlaying || _currentReplay == null || deltaTiles == 0)
            {
                return;
            }

            if (pausePlayback && !_isPaused)
            {
                SetPaused(true);
            }

            int curTile = GetLiveCurrentTile();
            int minTile = GetRecordedStartTile();
            int maxTile = GetRecordedEndTile();
            int dir = deltaTiles > 0 ? 1 : -1;
            int target = Mathf.Clamp(curTile + deltaTiles, minTile, maxTile);

            var lm = scrLevelMaker.instance;
            if (lm != null && lm.listFloors != null)
            {
                // midSpin 타일은 scrController.Scrub 내부에서 인접 타일로 보정되므로 녹화 범위 안에서 이동 방향으로 건너뜁니다.
                while (target > minTile && target < maxTile &&
                       target < lm.listFloors.Count &&
                       lm.listFloors[target] != null &&
                       lm.listFloors[target].midSpin)
                {
                    target += dir;
                }
            }

            if (target != curTile)
            {
                SeekToTile(target);
            }
        }

        public static void SeekToStart()
        {
            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            SeekToTile(GetRecordedStartTile());
        }

        public static void SeekToEnd()
        {
            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            if (!_isPaused)
            {
                SetPaused(true);
            }

            int endTile = GetRecordedEndTile();
            SeekToTile(endTile);
            _hasReachedEnd = true;
        }

        public static int GetRecordedStartTile()
        {
            return Mathf.Clamp(ResolveRecordedStartTile(_currentReplay), 0, GetLiveTotalTiles());
        }

        public static int GetRecordedEndTile()
        {
            int maxTile = GetLiveTotalTiles();
            int minTile = GetRecordedStartTile();
            if (_currentReplay == null || _currentReplay.Header == null)
            {
                return maxTile;
            }

            if (_currentReplay.Header.Result == ReplayResult.Cleared)
            {
                return maxTile;
            }

            int recorded = _currentReplay.Header.EndSeqId;
            var events = _currentReplay.Body != null ? _currentReplay.Body.Events : null;
            if (events != null && events.Count > 0)
            {
                recorded = Math.Max(recorded, events[events.Count - 1].SeqId);
            }

            return recorded > 0 ? Mathf.Clamp(recorded, minTile, maxTile) : maxTile;
        }

        private static int GetReplayStartTile() => GetRecordedStartTile();
        private static int GetReplayEndTile() => GetRecordedEndTile();

        private static int ResolveRecordedStartTile(ReplayData data)
        {
            if (data == null || data.Header == null)
            {
                return 0;
            }

            int start = Math.Max(0, Math.Max(data.Header.StartSeqId, data.Header.StartCheckpoint));
            if (start == 0 && data.Body != null && data.Body.Events != null && data.Body.Events.Count > 0)
            {
                int firstEvSeq = data.Body.Events[0].SeqId;
                if (firstEvSeq > 0)
                {
                    start = firstEvSeq;
                }
            }
            return start;
        }

        private static double ComputeTileZeroStartTime(scrConductor conductor, scrLevelMaker lm)
        {
            if (conductor == null)
            {
                return 0d;
            }

            double t0Ready = Math.Max(0d, conductor.crotchetAtStart * (conductor.adjustedCountdownTicks - 1f));
            if (lm != null && lm.listFloors != null && lm.listFloors.Count > 1 && lm.listFloors[1] != null)
            {
                double floor1Time = lm.listFloors[1].entryTime;
                if (floor1Time > 0.01d && t0Ready >= floor1Time - 0.01d)
                {
                    t0Ready = Math.Max(0d, floor1Time - Math.Min(conductor.crotchetAtStart, floor1Time * 0.5d));
                }
            }

            return t0Ready;
        }

        private static void ApplyTileZeroPlanetState(scrController ctrl, scrFloor floor0)
        {
            bool updatedAny = false;
            try
            {
                var pm = scrPlayerManager.instance;
                if (pm != null)
                {
                    foreach (scrPlayer p in pm)
                    {
                        if (p == null) continue;
                        p.lastHit = 0d;
                        var chosen = p.planetarySystem != null ? p.planetarySystem.chosenPlanet : null;
                        if (chosen != null)
                        {
                            chosen.FirstFloorAngleSetup();
                            if (floor0 != null)
                            {
                                chosen.currfloor = floor0;
                            }
                        }
                        updatedAny = true;
                    }
                }
            }
            catch
            {
                // Fall back to playerOne below.
            }

            if (!updatedAny && ctrl != null && ctrl.playerOne != null)
            {
                ctrl.playerOne.lastHit = 0d;
                var chosen = ctrl.chosenPlanet;
                if (chosen != null)
                {
                    chosen.FirstFloorAngleSetup();
                    if (floor0 != null)
                    {
                        chosen.currfloor = floor0;
                    }
                }
            }
        }

        public static void RestartReplay()
        {
            if (!IsPlaying || _currentReplay == null)
            {
                return;
            }

            SetPaused(false);
            SeekToTile(GetRecordedStartTile());
        }

        public static void ExitToHub()
        {
            // OnGUI 도중 SceneManager.LoadScene/DOTween.KillAll 호출을 피해 다음 Update에서 안전하게 씬을 전환합니다.
            StopInternal(navigateBack: true);
        }

        public static void OnLaunchLoadFailed()
        {
            ReplayRecorder.ShowToast(Loc.T("replay.error.launch_failed"), 3.5f);
            StopInternal(navigateBack: true);
        }

        public static void StopOnDisable()
        {
            _pendingReturnNavigation = false;
            StopInternal(navigateBack: false);
        }

        public static void ApplyFreeCameraLateUpdate(scrCamera cam)
        {
            if (!IsPlaying || cam == null)
            {
                return;
            }

            if (_isPaused && _hasCameraAnchor)
            {
                cam.transform.position = new Vector3(
                    _cameraAnchorPos.x + _cameraPanOffset.x,
                    _cameraAnchorPos.y + _cameraPanOffset.y,
                    cam.transform.position.z);
            }
            else if (_cameraPanOffset.sqrMagnitude > 0.0001f)
            {
                Vector3 pos = cam.transform.position;
                cam.transform.position = new Vector3(pos.x + _cameraPanOffset.x, pos.y + _cameraPanOffset.y, pos.z);
            }
        }

        private static void HandleFreeCameraInput()
        {
            if (ReplayPlaybackHUD.IsPointerOverHud)
            {
                if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2))
                {
                    _isDraggingCamera = false;
                }
                return;
            }

            var cam = scrCamera.instance;
            if (cam == null || cam.camobj == null)
            {
                return;
            }

            // 마우스 휠 줌
            float scroll = Input.mouseScrollDelta.y;
            if (Math.Abs(scroll) > 0.01f)
            {
                float factor = scroll > 0f ? 0.9f : 1.11f;
                _cameraZoomScale = Mathf.Clamp(_cameraZoomScale * factor, 0.35f, 3.5f);
                if (!_savedOrigCamMult)
                {
                    _origCameraUserMultiplier = cam.userSizeMultiplier > 0.01f ? cam.userSizeMultiplier : 1f;
                    _savedOrigCamMult = true;
                }

                cam.userSizeMultiplier = _origCameraUserMultiplier * _cameraZoomScale;
                try { cam.UpdateSize(); } catch { }
            }

            // 좌/우/중간 버튼 드래그로 화면 자유 이동
            bool dragDown = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
            bool dragHeld = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);

            if (dragDown)
            {
                _isDraggingCamera = true;
                _lastMousePos = Input.mousePosition;
                if (_isPaused && !_hasCameraAnchor)
                {
                    _cameraAnchorPos = cam.transform.position - new Vector3(_cameraPanOffset.x, _cameraPanOffset.y, 0f);
                    _hasCameraAnchor = true;
                }
            }
            else if (dragHeld && _isDraggingCamera)
            {
                Vector3 deltaPx = Input.mousePosition - _lastMousePos;
                _lastMousePos = Input.mousePosition;

                if (deltaPx.sqrMagnitude > 0.01f && Screen.height > 0)
                {
                    float worldPerPixel = (cam.camobj.orthographicSize * 2f) / Screen.height;
                    _cameraPanOffset.x -= deltaPx.x * worldPerPixel;
                    _cameraPanOffset.y -= deltaPx.y * worldPerPixel;
                }
            }
            else if (!dragHeld)
            {
                _isDraggingCamera = false;
            }
        }

        private static void SnapCameraToFloor(scrFloor floor)
        {
            var cam = scrCamera.instance;
            if (cam == null || floor == null)
            {
                return;
            }

            Vector3 p = floor.transform.position;
            Vector2 v2 = new Vector2(p.x, p.y);
            try
            {
                cam.ViewVectorInstant(v2, false);
                cam.topos = v2;
                cam.pos = v2;
                cam.SetPosition(v2);
                cam.transform.position = new Vector3(p.x, p.y, cam.transform.position.z);
                _cameraAnchorPos = cam.transform.position;
                _hasCameraAnchor = true;
            }
            catch
            {
                // Ignore camera snap failure.
            }
        }

        private static void ReviveIfNeeded(scrController ctrl)
        {
            if (ctrl == null)
            {
                return;
            }

            try
            {
                var p = ctrl.playerOne;
                if (p != null)
                {
                    p.alive = true;
                    p.responsive = true;
                    if (p.planetarySystem != null)
                    {
                        var planets = p.planetarySystem.allPlanets;
                        if (planets != null)
                        {
                            for (int i = 0; i < planets.Count; i++)
                            {
                                if (planets[i] != null && planets[i].dead)
                                {
                                    planets[i].dead = false;
                                    planets[i].planetRenderer?.Revive();
                                }
                            }
                        }
                    }
                }

                if (ctrl.state != States.PlayerControl)
                {
                    ctrl.ChangeState(States.PlayerControl);
                }
            }
            catch
            {
                // Ignore state restore error.
            }
        }

        private static void StopInternal(bool navigateBack)
        {
            if (ReplayVideoExporter.IsExporting)
            {
                ReplayVideoExporter.AbortCapture();
            }

            ResetFreeCamera();
            _savedOrigCamMult = false;

            IsPlaying = false;
            IsInjectingInput = false;
            IsTriggeringRecordedFail = false;
            IsScrubbing = false;
            _awaitingGameplayStart = false;
            _hasReachedEnd = false;
            _isLoadingYouTubeStream = false;
            _notifiedYtMissing = false;
            _notifiedYtTimeout = false;
            _capturedBasePitch = false;
            _capturedFloorSnapshots = false;
            _isPaused = false;
            _hideHudForCapture = false;
            _playbackSpeed = 1f;
            _pendingPrimary = null;
            _pendingGhost = null;
            _pendingVideoJob = null;
            _currentReplay = null;
            _nextEventIndex = 0;

            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (scrController.instance != null)
            {
                scrController.instance.paused = false;
                scrController.instance.audioPaused = false;
            }
            FloorSnapshots.Clear();
            if (scrConductor.instance != null)
            {
                ClearScheduledHitSounds(scrConductor.instance);
                if (scrConductor.instance.song != null)
                {
                    try { scrConductor.instance.song.Stop(); } catch { }
                }
            }

            DisplayModule.ReplayMetricsOverride = null;
            DisplayModule.ReplayJudgementOverride = null;
            DisplayModule.ReplayComboOverride = null;
            DisplayModule.ReplayProgressBarOverride = null;
            GhostOverlay.Destroy();
            CleanupTempEmbeddedLevel();

            if (navigateBack)
            {
                _pendingReturnNavigation = true;
            }
        }

        private static void ExecuteReturnNavigation()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GCS.internalLevelName = null;

            // 검정 화면 전환 패널이 남아 있으면 즉시 해제합니다.
            try
            {
                if (scrLoader.instance != null)
                {
                    AccessTools.Method(typeof(scrLoader), "WipeFromBlack")?.Invoke(scrLoader.instance, null);
                }
                if (scrUIController.instance != null)
                {
                    scrUIController.instance.WipeFromBlack();
                }
            }
            catch
            {
                // Ignore UI wipe cleanup failure.
            }

            ReplayOriginContext origin = _returnOrigin;
            _returnOrigin = null;

            try
            {
                if (origin == null || origin.Kind == ReplayOriginKind.Lobby)
                {
                    GCS.checkpointNum = 0;
                    GCS.customLevelPaths = null;
                    GCS.sceneToLoad = GCNS.sceneLevelSelect;
                    SceneManager.LoadScene(GCNS.sceneLevelSelect);
                    return;
                }

                GCS.difficulty = (Difficulty)origin.Difficulty;
                GCS.currentSpeedTrial = origin.SpeedMultiplier > 0.05f ? origin.SpeedMultiplier : 1f;
                GCS.speedTrialMode = Math.Abs(GCS.currentSpeedTrial - 1f) > 0.001f;
                GCS.checkpointNum = origin.CheckpointNum;

                if (origin.Kind == ReplayOriginKind.Editor)
                {
                    GCS.customLevelPaths = null;
                    if (!string.IsNullOrWhiteSpace(origin.LevelPath) && File.Exists(origin.LevelPath))
                    {
                        scnEditor.levelToOpenOnLoad = origin.LevelPath;
                    }
                    SceneManager.LoadScene("scnEditor");
                    return;
                }

                if (origin.Kind == ReplayOriginKind.Custom &&
                    !string.IsNullOrWhiteSpace(origin.LevelPath) &&
                    File.Exists(origin.LevelPath))
                {
                    GCS.loadCustomFromBundle = false;
                    GCS.customLevelId = string.Empty;
                    GCS.customLevelPaths = new[] { origin.LevelPath };
                    GCS.customLevelIndex = 0;
                    SceneManager.LoadScene("scnGame");
                    return;
                }

                if (origin.Kind == ReplayOriginKind.Official)
                {
                    if (!string.IsNullOrWhiteSpace(origin.SceneName) &&
                        !string.Equals(origin.SceneName, "scnGame", StringComparison.OrdinalIgnoreCase))
                    {
                        SceneManager.LoadScene(origin.SceneName);
                        return;
                    }

                    if (!string.IsNullOrWhiteSpace(origin.WorldString))
                    {
                        GCS.internalLevelName = origin.WorldString;
                        SceneManager.LoadScene("scnGame");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 원래 화면 복귀 실패, 로비로 이동합니다: {ex.Message}");
            }

            GCS.internalLevelName = null;
            GCS.customLevelPaths = null;
            GCS.sceneToLoad = GCNS.sceneLevelSelect;
            SceneManager.LoadScene(GCNS.sceneLevelSelect);
        }

        private static void TryAttachPendingReplay()
        {
            if (Time.unscaledTime > _launchTimeoutAt)
            {
                ReplayRecorder.ShowToast(Loc.T("replay.error.launch_failed"), 3.5f);
                StopInternal(navigateBack: true);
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
            _isLoadingYouTubeStream = false;
            _notifiedYtMissing = false;
            _notifiedYtTimeout = false;
            _capturedBasePitch = false;
            _capturedFloorSnapshots = false;
            _capturedInitialBgColor = false;
            FloorSnapshots.Clear();
            CaptureInitialSceneAndFloorSnapshots(lm);
            if (_pendingStartSeqId > 0)
            {
                ctrl.forceNoCountdown = true;
            }
            IsPlaying = true;

            EnforceRecordedDifficulty();
            try
            {
                if (scrUIController.instance != null)
                {
                    scrUIController.instance.MinimizeDifficultyContainer();
                    UpdateDifficultyUiMethod?.Invoke(scrUIController.instance, new object[] { (Difficulty)_currentReplay.Header.Difficulty });
                }
            }
            catch
            {
                // Ignore difficulty UI hide error.
            }

            ApplyDisplayOverrides();

            if (_pendingGhost != null)
            {
                GhostOverlay.Attach(_pendingGhost);
                _pendingGhost = null;
            }
        }

        private static void PumpReplayEvents(scrController ctrl, scrConductor conductor)
        {
            if (!conductor.hasSongStarted)
            {
                return;
            }

            var events = _currentReplay.Body.Events;
            if (events == null || events.Count == 0)
            {
                return;
            }

            double songPos = conductor.songposition_minusi;
            int safetyLimit = 16;

            while (_nextEventIndex < events.Count && safetyLimit-- > 0)
            {
                int evIndex = _nextEventIndex;
                ReplayEvent ev = events[evIndex];
                if (ev.SongPos > songPos + 0.002d)
                {
                    break;
                }

                _nextEventIndex++;

                if (ev.EventType == ReplayEventType.Hit)
                {
                    bool expectedAdvance = ShouldEventAdvanceTile(events, evIndex);
                    if (expectedAdvance)
                    {
                        // 이전 누락(NoFail 미스·미드스핀 등)으로 currentSeqID가 뒤처진 경우 먼저 목표 타일까지 맞춥니다.
                        CatchUpToSeqIfBehind(ctrl, ev.SeqId);
                        if (ctrl.currentSeqID <= ev.SeqId)
                        {
                            InjectHit(ctrl, ev, expectedAdvance: true);
                        }
                    }
                    else
                    {
                        // 빠름!!(TooEarly) · 비진행 느림!!(TooLate)은 해당 타일에 머물러 있을 때만 주입하고 절대 타일을 강제 진행시키지 않습니다.
                        if (ctrl.currentSeqID == ev.SeqId)
                        {
                            InjectHit(ctrl, ev, expectedAdvance: false);
                        }
                    }
                }
                else if (ev.EventType == ReplayEventType.HoldRelease)
                {
                    var p = ctrl.playerOne;
                    if (p != null && PlayerReleasedField != null)
                    {
                        PlayerReleasedField.SetValue(p, true);
                    }
                }
                else if (ev.EventType == ReplayEventType.Fail)
                {
                    bool overload = ev.HitMargin == (int)HitMargin.FailOverload;
                    try
                    {
                        IsTriggeringRecordedFail = true;
                        ctrl.FailAction(overload, false, null, false);
                    }
                    finally
                    {
                        IsTriggeringRecordedFail = false;
                    }
                    _hasReachedEnd = true;
                    if (ReplayVideoExporter.IsExporting)
                    {
                        ReplayVideoExporter.NotifyReplayEnded();
                    }
                    else
                    {
                        SetPaused(true);
                    }
                    break;
                }
            }
        }

        internal static bool ShouldEventAdvanceTile(List<ReplayEvent> events, int eventIndex)
        {
            if (events == null || eventIndex < 0 || eventIndex >= events.Count)
            {
                return false;
            }

            ReplayEvent ev = events[eventIndex];
            HitMargin hm = (HitMargin)ev.HitMargin;

            // ADOFAI에서 TooEarly(빠름!!)는 항상 타일을 진행시키지 않는 패널티 입력입니다.
            if (hm == HitMargin.TooEarly || hm == HitMargin.FailMiss || hm == HitMargin.FailOverload)
            {
                return false;
            }

            // TooLate(느림!!)는 일반 모드에서는 비진행 패널티이지만, 다음 이벤트가 더 큰 SeqId로 넘어갔다면(NoFail 등) 진행된 것으로 판단합니다.
            if (hm == HitMargin.TooLate)
            {
                for (int i = eventIndex + 1; i < events.Count; i++)
                {
                    ReplayEvent next = events[i];
                    if (next.EventType == ReplayEventType.Hit ||
                        next.EventType == ReplayEventType.Miss ||
                        next.EventType == ReplayEventType.Overload)
                    {
                        return next.SeqId > ev.SeqId;
                    }
                }

                return false;
            }

            return true;
        }

        private static void CatchUpToSeqIfBehind(scrController ctrl, int targetSeqId)
        {
            var player = ctrl.playerOne;
            if (player == null || !player.alive)
            {
                return;
            }

            int guard = 8;
            while (ctrl.currentSeqID < targetSeqId && guard-- > 0)
            {
                int before = ctrl.currentSeqID;
                try
                {
                    player.responsive = true;
                    scrPlanet chosen = player.planetarySystem != null ? player.planetarySystem.chosenPlanet : ctrl.chosenPlanet;
                    if (chosen != null)
                    {
                        double targetAngle = chosen.targetExitAngle;
                        chosen.angle = targetAngle;
                        chosen.cachedAngle = targetAngle;
                    }

                    IsInjectingInput = true;
                    HasInjectingHitMargin = false;
                    player.Hit(null, true);
                }
                catch
                {
                    break;
                }
                finally
                {
                    IsInjectingInput = false;
                    HasInjectingHitMargin = false;
                }

                if (ctrl.currentSeqID <= before)
                {
                    break;
                }
            }
        }

        private static void InjectHit(scrController ctrl, ReplayEvent ev, bool expectedAdvance)
        {
            var player = ctrl.playerOne;
            if (player == null || !player.alive)
            {
                return;
            }

            try
            {
                player.responsive = true;
                scrPlanet chosen = player.planetarySystem != null ? player.planetarySystem.chosenPlanet : ctrl.chosenPlanet;
                if (ev.PlanetAngle != 0d && chosen != null)
                {
                    // Scrub 이후 snappedLastAngle이 [0, 2π) 기준으로 재정렬되므로 누적 회전 수 차이를 2π 단위로 보정합니다.
                    double targetAngle = chosen.targetExitAngle;
                    double diff = ev.PlanetAngle - targetAngle;
                    double wrappedAngle = targetAngle + diff - Math.Round(diff / (2d * Math.PI)) * (2d * Math.PI);
                    chosen.angle = wrappedAngle;
                    chosen.cachedAngle = wrappedAngle;
                }

                int seqBefore = ctrl.currentSeqID;
                InjectingHitMargin = (HitMargin)ev.HitMargin;
                HasInjectingHitMargin = true;
                IsInjectingInput = true;
                bool ok = player.Hit(null, false);

                // 타일을 진행시켜야 하는 정상 판정(매우 빠름~매우 느림 등)이 프레임 지터로 진행되지 않았을 때만 보정 재시도합니다.
                // 빠름!!(TooEarly) · 비진행 느림!!(TooLate)에는 절대 강제 진행하지 않아 타일 밀림을 원천 차단합니다.
                if (expectedAdvance && (!ok || ctrl.currentSeqID == seqBefore) && chosen != null)
                {
                    double targetAngle = chosen.targetExitAngle;
                    chosen.angle = targetAngle;
                    chosen.cachedAngle = targetAngle;
                    HasInjectingHitMargin = false;
                    player.Hit(null, false);
                }
            }
            catch
            {
                // Ignore edge transition errors.
            }
            finally
            {
                IsInjectingInput = false;
                HasInjectingHitMargin = false;
            }
        }

        private static void KillGameplayTweens()
        {
            try
            {
                var isIndepField = IndependentUpdateField != null
                    ? IndependentUpdateField.GetValue(null) as System.Reflection.FieldInfo
                    : null;

                var tweens = new List<Tween>();
                DOTween.PlayingTweens(tweens);
                KillNonIndependentTweens(tweens, isIndepField);

                tweens.Clear();
                DOTween.PausedTweens(tweens);
                KillNonIndependentTweens(tweens, isIndepField);
            }
            catch
            {
                // Ignore tween cleanup error.
            }
        }

        private static void KillNonIndependentTweens(List<Tween> tweens, System.Reflection.FieldInfo isIndepField)
        {
            if (tweens == null || tweens.Count == 0)
            {
                return;
            }

            for (int i = 0; i < tweens.Count; i++)
            {
                Tween tween = tweens[i];
                if (tween == null)
                {
                    continue;
                }

                if (isIndepField != null)
                {
                    try
                    {
                        if ((bool)isIndepField.GetValue(tween))
                        {
                            continue;
                        }
                    }
                    catch
                    {
                        // Kill if flag unreadable.
                    }
                }

                tween.Kill(false);
            }
        }

        private static void PauseVfxTweens()
        {
            var vfx = scrVfxPlus.instance;
            if (vfx == null || vfx.pausedTweens == null)
            {
                return;
            }

            for (int i = 0; i < vfx.pausedTweens.Count; i++)
            {
                Tween tween = vfx.pausedTweens[i];
                if (tween != null && tween.IsActive())
                {
                    tween.Pause();
                }
            }
        }

        private static void ResumeVfxPausedTweens()
        {
            var vfx = scrVfxPlus.instance;
            if (vfx == null || vfx.pausedTweens == null || vfx.pausedTweens.Count == 0)
            {
                return;
            }

            for (int i = 0; i < vfx.pausedTweens.Count; i++)
            {
                Tween tween = vfx.pausedTweens[i];
                if (tween != null && tween.IsActive())
                {
                    tween.Play();
                }
            }

            vfx.pausedTweens.Clear();
        }

        private static void ResetSceneVisualsForScrub(scrController ctrl, scrLevelMaker lm, int targetSeqId)
        {
            KillGameplayTweens();

            var game = scnGame.instance;
            var cam = scrCamera.instance;
            var decManager = scnGame.suitableDecManager ?? (game != null ? game.decManager : scrDecorationManager.instance);
            var vfx = scrVfxPlus.instance;

            // 개별 컨테이너에 캐싱된 트윈들도 누락 없이 먼저 강제 종료합니다.
            KillContainerTweens(lm, decManager, vfx);

            try
            {
                ctrl.conditionalFloor = null;
                ctrl.ResetInputEventFfx();
                ctrl.EnableHallOfMirrors(false);

                if (ctrl.typingLetters != null)
                {
                    for (int i = 0; i < ctrl.typingLetters.Count; i++)
                    {
                        if (ctrl.typingLetters[i] != null)
                        {
                            UnityEngine.Object.Destroy(ctrl.typingLetters[i].gameObject);
                        }
                    }
                    ctrl.typingLetters.Clear();
                }

                if (ctrl.txtLevelName != null)
                {
                    if (ctrl.txtLevelNameOriginalPosition.HasValue)
                    {
                        ctrl.txtLevelName.rectTransform.anchoredPosition = ctrl.txtLevelNameOriginalPosition.Value;
                    }
                    if (ctrl.originalLevelName != null)
                    {
                        ctrl.txtLevelName.text = ctrl.originalLevelName;
                    }
                }

                GameObject[] missObjs = GameObject.FindGameObjectsWithTag("MissIndicator");
                if (missObjs != null)
                {
                    for (int i = 0; i < missObjs.Length; i++)
                    {
                        if (missObjs[i] != null)
                        {
                            UnityEngine.Object.Destroy(missObjs[i]);
                        }
                    }
                }
            }
            catch
            {
                // Ignore optional controller cleanup failure.
            }

            // 행성 스케일·반경·파티클 초기화 (ScalePlanets 등 잔류 효과 제거)
            ResetAllPlanetsVisualState();

            // 카메라·화면 필터·플래시·배경 초기화 (scnGame 유무와 무관하게 공식/커스텀 모두 적용)
            try
            {
                if (cam != null)
                {
                    cam.Rewind();
                    cam.transform.rotation = Quaternion.identity;
                    if (game != null && game.camParent != null)
                    {
                        game.camParent.transform.position = Vector3.zero;
                    }
                    cam.followMode = true;
                    cam.zoomSize = 1f;
                    if (_savedOrigCamMult)
                    {
                        cam.userSizeMultiplier = _origCameraUserMultiplier;
                    }
                    cam.shake = Vector2.zero;
                    cam.SetCustomFrameRate(false, 0f);
                    cam.SetHoldOffset(Vector2.zero);
                    cam.lastEventRelativePosition = Vector2.zero;
                    cam.lastUsedMovementType = 0;
                    try { cam.UpdateSize(); } catch { }

                    if (cam.Bgcamstatic != null)
                    {
                        if (game != null && game.levelData != null)
                        {
                            cam.Bgcamstatic.backgroundColor = game.levelData.backgroundColor;
                        }
                        else if (_capturedInitialBgColor)
                        {
                            cam.Bgcamstatic.backgroundColor = _initialBgColor;
                        }
                    }

                    var bloom = cam.GetComponent<VideoBloom>();
                    if (bloom != null) bloom.enabled = false;
                    var scroll = cam.GetComponent<ScreenScroll>();
                    if (scroll != null) scroll.enabled = false;
                    var tile = cam.GetComponent<ScreenTile>();
                    if (tile != null)
                    {
                        tile.enabled = false;
                        tile.tileX = 1f;
                        tile.tileY = 1f;
                    }

                    if (cam.flashPlusRendererBg != null && cam.flashPlusRendererBg.material != null)
                        cam.flashPlusRendererBg.material.color = Color.clear;
                    if (cam.flashPlusRendererFg != null && cam.flashPlusRendererFg.material != null)
                        cam.flashPlusRendererFg.material.color = Color.clear;
                    if (cam.flashEndscreen != null && cam.flashEndscreen.material != null)
                        cam.flashEndscreen.material.color = Color.clear;
                }

                if (game != null)
                {
                    game.DisableFilters();
                    game.SetStartingBG();

                    if (scrVfx.instance != null && scrVfx.instance.currentColourScheme != null &&
                        game.levelData != null && game.levelData.miscSettings != null)
                    {
                        scrVfx.instance.currentColourScheme.colourText = game.levelData.miscSettings.GetColor("defaultTextColor");
                        scrVfx.instance.currentColourScheme.colourTextShadow = game.levelData.miscSettings.GetColor("defaultTextShadowColor");
                        ffxSetDefaultText.UpdateHudTexts();
                    }

                    if (game.videoBG != null && game.videoBG.isPlaying)
                    {
                        game.videoBG.Stop();
                    }
                }
                else
                {
                    try { ffxSetFilterAdvancedPlus.ResetAllFilters(); } catch { }
                }

                if (vfx != null && vfx.videoBG != null && vfx.videoBG.isPlaying)
                {
                    vfx.videoBG.Stop();
                }
            }
            catch
            {
                // Ignore optional visual component reset failure.
            }

            try
            {
                // 1) 모든 타일을 최초 스냅샷 위치·회전·스케일·투명도로 복구합니다.
                //    (장식 SetPlacementType과 PrepVfx가 타일의 현재 transform.position을 참조하므로 반드시 먼저 실행합니다.)
                if (lm != null && lm.listFloors != null)
                {
                    for (int i = 0; i < lm.listFloors.Count; i++)
                    {
                        var floor = lm.listFloors[i];
                        if (floor == null)
                        {
                            continue;
                        }

                        if (FloorSnapshots.TryGetValue(floor.seqID, out FloorOriginalState snap))
                        {
                            floor.startPos = snap.StartPos;
                            if (snap.HasSortingOrder)
                            {
                                floor.SetSortingOrder(snap.SortingOrder);
                            }
                        }

                        floor.ResetToLevelStart();
                        floor.opacity = floor.opacityVal;
                        floor.dontChangeMySprite = false;
                        if (FloorOpacityLastFrameField != null)
                        {
                            FloorOpacityLastFrameField.SetValue(floor, float.MinValue);
                        }

                        var floorEffects = floor.GetComponents<ffxPlusBase>();
                        for (int j = 0; j < floorEffects.Length; j++)
                        {
                            if (floorEffects[j] != null)
                            {
                                floorEffects[j].Kill();
                                floorEffects[j].triggered = false;
                            }
                        }
                    }
                }

                SyncFloorGlowsUpToTile(lm, targetSeqId);

                // 2) 장식 전체를 원본 LevelEvent(위치·회전·스케일·색상·투명도·가시성·텍스트·파티클·오브젝트)로 완전 초기화합니다.
                if (decManager != null)
                {
                    decManager.ResetDecorations();
                    decManager.FinishUpdateDecorations();
                    decManager.ResetDecorationHitboxEvents();
                }

                // 3) VFX 큐 초기화 후 반드시 seqID=0으로 전체 이펙트를 시간순 정렬 상태로 준비합니다.
                if (vfx != null)
                {
                    vfx.Reset();
                    if (vfx.pausedTweens != null)
                    {
                        vfx.pausedTweens.Clear();
                    }
                }

                if (game != null)
                {
                    game.PrepVfx(0, false);
                }
                else if (vfx != null)
                {
                    RebuildOfficialLevelVfx(lm, vfx);
                }

                // 4) AnimateTrack 등장 애니메이션(ffxFloorAppearPlus)이 있는 타일의 등장 전 초기 숨김/오프셋 상태를 적용합니다.
                ApplyInitialFloorAppearSetup(lm);
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 장식/이펙트 초기화 중 오류: {ex.Message}");
            }
        }

        private static void KillContainerTweens(scrLevelMaker lm, scrDecorationManager decManager, scrVfxPlus vfx)
        {
            if (lm != null && lm.listFloors != null)
            {
                for (int i = 0; i < lm.listFloors.Count; i++)
                {
                    var floor = lm.listFloors[i];
                    if (floor == null || floor.moveTweens == null) continue;
                    foreach (var kv in floor.moveTweens)
                    {
                        kv.Value?.Kill(false);
                    }
                    floor.moveTweens.Clear();
                }
            }

            if (decManager != null && decManager.allDecorations != null)
            {
                for (int i = 0; i < decManager.allDecorations.Count; i++)
                {
                    var dec = decManager.allDecorations[i];
                    if (dec == null || dec.eventTweens == null) continue;
                    foreach (var kv in dec.eventTweens)
                    {
                        kv.Value?.Kill(false);
                    }
                    dec.eventTweens.Clear();
                }
            }

            if (vfx != null)
            {
                if (vfx.filterTween != null)
                {
                    foreach (var kv in vfx.filterTween)
                    {
                        kv.Value?.Kill(false);
                    }
                    vfx.filterTween.Clear();
                }

                if (vfx.pausedTweens != null)
                {
                    for (int i = 0; i < vfx.pausedTweens.Count; i++)
                    {
                        vfx.pausedTweens[i]?.Kill(false);
                    }
                    vfx.pausedTweens.Clear();
                }
            }
        }

        internal static float ComputeFloorPlanetRadius(float tileSize, float floorRadiusScale)
        {
            float baseTileSize = tileSize > 0.01f ? tileSize : 1f;
            float scale = floorRadiusScale > 0.001f ? floorRadiusScale : 1f;
            return baseTileSize * scale;
        }

        private static void ResetAllPlanetsVisualState()
        {
            try
            {
                var pm = scrPlayerManager.instance;
                if (pm == null)
                {
                    return;
                }

                float defaultRadius = ComputeFloorPlanetRadius(
                    scrController.instance != null ? scrController.instance.tileSize : 1f,
                    1f);

                foreach (scrPlayer p in pm)
                {
                    if (p == null) continue;
                    p.missesOnCurrFloor?.Clear();
                    var ps = p.planetarySystem;
                    if (ps == null || ps.allPlanets == null) continue;
                    for (int i = 0; i < ps.allPlanets.Count; i++)
                    {
                        var planet = ps.allPlanets[i];
                        if (planet == null) continue;
                        planet.scaleTween?.Kill(false);
                        planet.scaleTween = null;
                        planet.planetScale = 1f;
                        // ADOFAI의 ScrubToFloorNumber는 radiusScale==1인 일반 타일에서 cosmeticRadius를 다시 설정하지 않으므로
                        // 0으로 초기화하면 공전 반경이 0이 되어 두 공이 겹쳐 하나만 보이게 됩니다.
                        planet.cosmeticRadius = defaultRadius;
                        planet.transform.localScale = Vector3.one;
                        if (planet.dead)
                        {
                            planet.dead = false;
                            planet.planetRenderer?.Revive();
                        }
                        planet.planetRenderer?.ClearParticles();
                    }
                }
            }
            catch
            {
                // Ignore planet visual reset error.
            }
        }

        private static void SyncFloorGlowsUpToTile(scrLevelMaker lm, int activeSeqId)
        {
            if (lm == null || lm.listFloors == null)
            {
                return;
            }

            for (int i = 0; i < lm.listFloors.Count; i++)
            {
                var floor = lm.listFloors[i];
                if (floor == null) continue;
                if (floor.bottomGlow != null)
                {
                    floor.bottomGlow.gameObject.SetActive(false);
                }
                if (floor.topGlow != null)
                {
                    floor.topGlow.gameObject.SetActive(floor.seqID <= activeSeqId);
                }
            }
        }

        private static void RebuildOfficialLevelVfx(scrLevelMaker lm, scrVfxPlus vfx)
        {
            if (lm == null || lm.listFloors == null || vfx == null)
            {
                return;
            }

            var seen = new HashSet<ffxPlusBase>();
            var entries = new List<KeyValuePair<int, ffxPlusBase>>();
            int order = 0;

            for (int i = 0; i < lm.listFloors.Count; i++)
            {
                var floor = lm.listFloors[i];
                if (floor == null) continue;
                floor.changeTrack?.PrepFloor(false);

                if (floor.plusEffects != null)
                {
                    for (int j = 0; j < floor.plusEffects.Count; j++)
                    {
                        var fx = floor.plusEffects[j];
                        if (fx != null && seen.Add(fx))
                        {
                            RegisterOfficialFloorEffect(fx, entries, ref order);
                        }
                    }
                }

                var comps = floor.GetComponents<ffxPlusBase>();
                for (int j = 0; j < comps.Length; j++)
                {
                    var fx = comps[j];
                    if (fx != null && seen.Add(fx))
                    {
                        RegisterOfficialFloorEffect(fx, entries, ref order);
                    }
                }
            }

            entries.Sort((a, b) =>
            {
                double ta = a.Value.startTime - a.Value.startEffectOffset;
                double tb = b.Value.startTime - b.Value.startEffectOffset;
                int cmp = ta.CompareTo(tb);
                if (cmp != 0) return cmp;

                int fa = a.Value.floor != null ? a.Value.floor.seqID : a.Value.floorID;
                int fb = b.Value.floor != null ? b.Value.floor.seqID : b.Value.floorID;
                cmp = fa.CompareTo(fb);
                return cmp != 0 ? cmp : a.Key.CompareTo(b.Key);
            });

            if (vfx.effects == null)
            {
                vfx.effects = new List<ffxPlusBase>(entries.Count);
            }
            else
            {
                vfx.effects.Clear();
            }

            for (int i = 0; i < entries.Count; i++)
            {
                vfx.effects.Add(entries[i].Value);
            }
        }

        private static void RegisterOfficialFloorEffect(
            ffxPlusBase fx,
            List<KeyValuePair<int, ffxPlusBase>> entries,
            ref int order)
        {
            if (fx.runManually)
            {
                fx.triggered = true;
                return;
            }

            fx.triggered = false;
            if (!fx.runOnHit)
            {
                entries.Add(new KeyValuePair<int, ffxPlusBase>(order++, fx));
            }
            fx.PrepVfx();
        }

        private static void ApplyInitialFloorAppearSetup(scrLevelMaker lm)
        {
            if (lm == null || lm.listFloors == null)
            {
                return;
            }

            for (int i = 0; i < lm.listFloors.Count; i++)
            {
                var floor = lm.listFloors[i];
                if (floor == null) continue;
                var appears = floor.GetComponents<ffxFloorAppearPlus>();
                for (int j = 0; j < appears.Length; j++)
                {
                    if (appears[j] != null && !appears[j].triggered)
                    {
                        appears[j].FloorSetup();
                    }
                }
            }
        }

        private static void ScrubPassedRunOnHitVisualEffects(scrLevelMaker lm, int actualSeq, float actualTime)
        {
            if (lm == null || lm.listFloors == null)
            {
                return;
            }

            int limit = Math.Min(actualSeq, lm.listFloors.Count - 1);
            for (int i = 0; i <= limit; i++)
            {
                var floor = lm.listFloors[i];
                if (floor == null) continue;
                var effects = floor.GetComponents<ffxPlusBase>();
                for (int j = 0; j < effects.Length; j++)
                {
                    var fx = effects[j];
                    if (fx == null || fx.triggered || !fx.runOnHit || fx.runManually)
                    {
                        continue;
                    }

                    if (fx is ffxCamInst || fx is ffxCamMove || fx is ffxCamRestore || fx is ffxCamSetParams ||
                        fx is ffxHotTile || fx is ffxColdTile ||
                        fx is ffxSpriteMove || fx is ffxSpriteRotate || fx is ffxSpriteScale)
                    {
                        try { fx.ScrubToTime(actualTime); } catch { }
                    }
                }
            }
        }

        private static void CaptureInitialSceneAndFloorSnapshots(scrLevelMaker lm)
        {
            var cam = scrCamera.instance;
            if (!_capturedInitialBgColor && cam != null && cam.Bgcamstatic != null)
            {
                _initialBgColor = cam.Bgcamstatic.backgroundColor;
                _capturedInitialBgColor = true;
            }

            if (!_capturedFloorSnapshots && lm != null && lm.listFloors != null && lm.listFloors.Count > 0)
            {
                CaptureInitialFloorSnapshot(lm);
                _capturedFloorSnapshots = true;
            }
        }

        private static void EnsureBaseStateCaptured(scrConductor conductor, scrLevelMaker lm)
        {
            if (!_capturedBasePitch)
            {
                _basePitch = conductor != null && conductor.song != null && conductor.song.pitch > 0.01f
                    ? conductor.song.pitch
                    : (GCS.currentSpeedTrial > 0f ? GCS.currentSpeedTrial : 1f);
                _capturedBasePitch = true;
            }

            var cam = scrCamera.instance;
            if (cam != null && !_savedOrigCamMult)
            {
                _origCameraUserMultiplier = cam.userSizeMultiplier > 0.01f ? cam.userSizeMultiplier : 1f;
                _savedOrigCamMult = true;
            }

            CaptureInitialSceneAndFloorSnapshots(lm);
        }

        private static void ClearScheduledHitSounds(scrConductor conductor)
        {
            try
            {
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.StopAllSounds();
                }
            }
            catch
            {
                // Ignore AudioManager cleanup error.
            }

            if (conductor == null)
            {
                return;
            }

            try
            {
                if (conductor.extraTicksCountdown != null)
                {
                    conductor.extraTicksCountdown.Clear();
                }

                (HitSoundsDataField?.GetValue(conductor) as System.Collections.IList)?.Clear();
                (HoldSoundsDataField?.GetValue(conductor) as System.Collections.IList)?.Clear();
                NextHitSoundField?.SetValue(conductor, 0);
                NextHoldSoundField?.SetValue(conductor, 0);
                NextExtraTickField?.SetValue(conductor, 0);
            }
            catch
            {
                // Ignore hitsound list reset error.
            }
        }

        private static void RescheduleHitSoundsFromTile(scrConductor conductor, int currentSeqId)
        {
            if (conductor == null || _isPaused)
            {
                return;
            }

            int prevCheckpoint = GCS.checkpointNum;
            try
            {
                // PlayHitTimes는 GCS.checkpointNum+1부터 스케줄링하므로 현재 탐색 타일 기준으로 맞춥니다.
                GCS.checkpointNum = Math.Max(0, currentSeqId);
                conductor.PlayHitTimes();
            }
            catch
            {
                // Ignore hitsound scheduling error.
            }
            finally
            {
                GCS.checkpointNum = prevCheckpoint;
            }
        }

        private static void RefreshAllFloorIcons(scrLevelMaker lm)
        {
            if (lm == null || lm.listFloors == null)
            {
                return;
            }

            for (int i = 0; i < lm.listFloors.Count; i++)
            {
                var floor = lm.listFloors[i];
                if (floor == null)
                {
                    continue;
                }

                try
                {
                    floor.dontChangeMySprite = false;
                    floor.UpdateIconSprite(false);
                    floor.SetIconColor(new Color(1f, 1f, 1f, floor.opacity));

                    if (floor.floorRenderer != null && floor.floorRenderer.material != null)
                    {
                        floor.floorRenderer.material.SetFloat(scrFloor.ShaderProperty_Alpha, floor.opacity);
                    }

                    if (FloorOpacityLastFrameField != null)
                    {
                        FloorOpacityLastFrameField.SetValue(floor, float.MinValue);
                    }
                }
                catch
                {
                    // Ignore edge floor icon update error.
                }
            }
        }

        private static void CaptureInitialFloorSnapshot(scrLevelMaker lm)
        {
            FloorSnapshots.Clear();
            if (lm == null || lm.listFloors == null)
            {
                return;
            }

            for (int i = 0; i < lm.listFloors.Count; i++)
            {
                var floor = lm.listFloors[i];
                if (floor == null)
                {
                    continue;
                }

                Vector3 pos = floor.startPos;
                bool hasSort = floor.floorRenderer != null;
                FloorSnapshots[floor.seqID] = new FloorOriginalState
                {
                    StartPos = pos,
                    SortingOrder = hasSort ? floor.floorRenderer.sortingOrder : 0,
                    HasSortingOrder = hasSort
                };
            }
        }

        private static double GetCountdownOffset(scrConductor conductor)
        {
            if (conductor == null || !conductor.separateCountdownTime)
            {
                return 0d;
            }

            return conductor.crotchetAtStart * conductor.adjustedCountdownTicks;
        }

        private static void SyncConductorAndAudioToSongPos(scrConductor conductor, double targetSongPos, float targetPitch, bool startPaused)
        {
            if (conductor == null)
            {
                return;
            }

            float pitch = targetPitch > 0.01f ? targetPitch : 1f;
            double countdownOffset = GetCountdownOffset(conductor);
            double calibration = scrConductor.calibration_i;
            double nowDsp = AudioSettings.dspTime;

            conductor.dspTime = nowDsp;
            if (LastReportedPlayheadField != null)
            {
                try { LastReportedPlayheadField.SetValue(conductor, nowDsp); } catch { }
            }

            // ADOFAI 엔진 불변 항등식:
            //   songposition_minusi = (dspTime - dspTimeSong - calibration_i) * pitch - addoffset
            //   audioTime           = songposition_minusi + addoffset - countdownOffset + calibration_i * pitch
            double audioTime = targetSongPos + conductor.addoffset - countdownOffset + calibration * pitch;
            double scheduleBuffer = startPaused ? 0d : 0.03d;
            double startDsp = nowDsp + scheduleBuffer;
            conductor.dspTimeSong = startDsp - (targetSongPos + conductor.addoffset) / pitch - calibration;
            conductor.songposition_minusi = targetSongPos;

            if (conductor.song != null)
            {
                conductor.song.Stop();
                conductor.song.pitch = pitch;

                if (conductor.song.clip != null)
                {
                    float clipLen = conductor.song.clip.length;
                    if (audioTime < 0d)
                    {
                        conductor.song.time = 0f;
                        if (!startPaused)
                        {
                            double delay = -audioTime / pitch;
                            conductor.song.PlayScheduled(startDsp + delay);
                        }
                    }
                    else if (audioTime < clipLen - 0.02f)
                    {
                        conductor.song.time = (float)audioTime;
                        if (!startPaused)
                        {
                            conductor.song.PlayScheduled(startDsp);
                        }
                    }
                }
            }
        }

        private static void SyncPlanetToMovedFloor(scrController ctrl, scrFloor actualFloor)
        {
            if (ctrl == null || actualFloor == null)
            {
                return;
            }

            try
            {
                var chosen = ctrl.chosenPlanet;
                if (chosen == null)
                {
                    return;
                }

                float targetRadius = ComputeFloorPlanetRadius(ctrl.tileSize, actualFloor.radiusScale);
                var ps = chosen.planetarySystem;
                if (ps != null && ps.allPlanets != null)
                {
                    for (int i = 0; i < ps.allPlanets.Count; i++)
                    {
                        var pl = ps.allPlanets[i];
                        if (pl != null)
                        {
                            pl.cosmeticRadius = targetRadius;
                        }
                    }
                }
                else
                {
                    chosen.cosmeticRadius = targetRadius;
                    if (chosen.other != null)
                    {
                        chosen.other.cosmeticRadius = targetRadius;
                    }
                }

                Vector3 floorPos = actualFloor.transform.position;
                chosen.transform.position = floorPos;
                chosen.storedPosition = floorPos;
                chosen.Update_RefreshAngles();
                if (chosen.other != null)
                {
                    chosen.other.Update_RefreshAngles();
                }
            }
            catch
            {
                // Ignore planet sync edge errors.
            }
        }

        private static void SyncCameraAfterScrub(scrController ctrl, scrFloor actualFloor)
        {
            var cam = scrCamera.instance;
            if (cam == null)
            {
                return;
            }

            try
            {
                if (cam.followMode)
                {
                    var chosen = ctrl != null ? ctrl.chosenPlanet : null;
                    if (chosen != null)
                    {
                        cam.ViewObjectInstant(chosen.transform, false);
                    }
                    else if (actualFloor != null)
                    {
                        SnapCameraToFloor(actualFloor);
                        return;
                    }
                }

                _cameraAnchorPos = cam.transform.position;
                _hasCameraAnchor = true;
            }
            catch
            {
                // Ignore camera snap failure.
            }
        }

        private static void SyncVideoAfterScrub(double actualTime, double countdownOffset, float targetPitch, bool wasPaused)
        {
            var vfx = scrVfxPlus.instance;
            if (vfx == null || vfx.videoBG == null || !vfx.videoBG.gameObject.activeSelf || !vfx.videoBG.isPrepared)
            {
                return;
            }

            try
            {
                double videoTime = Math.Max(0d, actualTime - countdownOffset + vfx.vidOffset);
                vfx.videoBG.playbackSpeed = targetPitch;
                vfx.videoBG.time = videoTime;
                if (wasPaused)
                {
                    vfx.videoBG.Pause();
                }
                else
                {
                    vfx.videoBG.Play();
                }
                vfx.hasPlayed = true;
            }
            catch
            {
                // Ignore video sync error.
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

        private static void EnforceRecordedDifficulty()
        {
            if (_currentReplay == null || _currentReplay.Header == null)
            {
                return;
            }

            Difficulty recorded = (Difficulty)_currentReplay.Header.Difficulty;
            if (GCS.difficulty != recorded)
            {
                GCS.difficulty = recorded;
                try
                {
                    if (scrUIController.instance != null)
                    {
                        UpdateDifficultyUiMethod?.Invoke(scrUIController.instance, new object[] { recorded });
                    }
                }
                catch
                {
                    // Ignore UI update failure.
                }
            }
        }

        private static void ApplyDisplayOverrides()
        {
            DisplayModule.ReplayMetricsOverride = _showDisplayMetrics;
            DisplayModule.ReplayJudgementOverride = _showJudgementCounter;
            DisplayModule.ReplayComboOverride = _showComboCounter;
            DisplayModule.ReplayProgressBarOverride = _showProgressBar;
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
                    if (ev.SeqId >= seqId)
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

        private static void RealignEventCursorToTile(int currentSeqId)
        {
            var events = _currentReplay.Body.Events;
            _nextEventIndex = 0;
            if (events == null)
            {
                return;
            }

            // 녹화된 Hit 이벤트는 해당 타일에서 다음 타일로 출발할 때 기록되므로 SeqId >= currentSeqId부터 실행합니다.
            while (_nextEventIndex < events.Count)
            {
                ReplayEvent ev = events[_nextEventIndex];
                if (ev.SeqId >= currentSeqId)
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
            else if (Input.GetKeyDown(KeyCode.Home))
            {
                SeekToStart();
            }
            else if (Input.GetKeyDown(KeyCode.End))
            {
                SeekToEnd();
            }
            else if (Input.GetKeyDown(KeyCode.Comma))
            {
                StepTile(-1);
            }
            else if (Input.GetKeyDown(KeyCode.Period))
            {
                StepTile(1);
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                if (_isPaused) StepTile(-1);
                else StepTile(-10, pausePlayback: false);
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                if (_isPaused) StepTile(1);
                else StepTile(10, pausePlayback: false);
            }
            else if (Input.GetKeyDown(KeyCode.C))
            {
                ResetFreeCamera();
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

        public static int GetRecordedKpsAt(double songPos)
        {
            if (_currentReplay == null || _currentReplay.Body == null)
            {
                return 0;
            }

            var frames = _currentReplay.Body.Frames;
            if (frames != null && frames.Count > 0)
            {
                int idx = FindClosestFrameIndex(frames, songPos);
                if (idx >= 0 && idx < frames.Count && Math.Abs(frames[idx].SongPos - songPos) <= 0.25d)
                {
                    return Math.Max(0, frames[idx].Kps);
                }
            }

            var events = _currentReplay.Body.Events;
            if (events == null || events.Count == 0)
            {
                return 0;
            }

            double window = _basePitch > 0.05f ? _basePitch : 1d;
            double minPos = songPos - window;
            int count = 0;
            for (int i = 0; i < events.Count; i++)
            {
                ReplayEvent ev = events[i];
                if (ev.SongPos > songPos)
                {
                    break;
                }
                if (ev.SongPos >= minPos && (ev.EventType == ReplayEventType.Hit || ev.EventType == ReplayEventType.Overload))
                {
                    count++;
                }
            }
            return count;
        }

        private static double ClampSongPos(double raw, double maxDur)
        {
            if (double.IsNaN(raw) || double.IsInfinity(raw) || raw < 0d)
            {
                return 0d;
            }

            return maxDur > 0.1d ? Math.Min(raw, maxDur) : raw;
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
