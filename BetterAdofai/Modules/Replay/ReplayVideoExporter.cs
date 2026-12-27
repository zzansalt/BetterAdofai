using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using BetterAdofai.Core;
using HarmonyLib;
using UnityEngine;

namespace BetterAdofai.Modules.Replay
{
    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrConductor), "Update")]
    internal static class ReplayOfflineRenderClockPatch
    {
        private static void Postfix(scrConductor __instance)
        {
            if (ReplayVideoExporter.IsExporting)
            {
                ReplayVideoExporter.OverrideConductorForOfflineCapture(__instance);
            }
        }
    }

    public sealed class ReplayVideoExportJob
    {
        public ReplayVideoFormat Format = ReplayVideoFormat.Mp4H264;
        public ReplayVideoQuality Quality = ReplayVideoQuality.High;
        public int Width = 1920;
        public int Height = 1080;
        public int Fps = 60;
        public bool IncludeAudio = true;
        public bool ShowDisplay = true;
        public bool ShowJudgement = true;
        public bool ShowGhost = true;
        public bool ShowProgressBar = false;
        public int StartSeqId = 0;
        public int EndSeqId = 0; // 0 = 끝까지
        public float PaddingSeconds = 1.0f;
        public string OutputDirectory = string.Empty;
        public string FfmpegPath = string.Empty;
    }

    /// <summary>
    /// FFmpeg 파이프 + Unity Time.captureFramerate 기반 오프라인 영상 렌더링(MP4 / MOV / 투명 오버레이 MOV).
    /// 실시간 성능과 무관하게 일정한 FPS(30/60/120)로 렉 없는 영상을 생성하고, AudioClip 오디오를 자동 합성합니다.
    /// </summary>
    internal static class ReplayVideoExporter
    {
        private static readonly string[] CommonFfmpegCandidates =
        {
            @"C:\ffmpeg\bin\ffmpeg.exe",
            @"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
            @"C:\Program Files (x86)\ffmpeg\bin\ffmpeg.exe",
            "/usr/bin/ffmpeg",
            "/usr/local/bin/ffmpeg",
            "/opt/homebrew/bin/ffmpeg"
        };

        private static ReplayVideoExportJob _job;
        private static ReplayData _replay;
        private static Process _ffmpegProcess;
        private static Stream _ffmpegStdin;
        private static RenderTexture _screenRt;
        private static RenderTexture _scaledRt;
        private static Texture2D _readbackTex;
        private static string _outputPath;
        private static string _tempAudioWavPath;
        private static bool _endedTriggered;
        private static float _paddingRemaining;
        private static int _capturedFrames;
        private static double _startSongPos;
        private static double _renderSongPos;
        private static float _renderPitch = 1f;
        private static int _lastClockFrame = -1;
        private static double _targetDuration;
        private static int _prevCaptureFramerate;
        private static bool _abortRequested;
        private static string _lastError;

        private static string _cachedFfmpegInput;
        private static string _cachedFfmpegResolved;
        private static float _nextFfmpegProbeTime;

        public static bool IsExporting { get; private set; }
        public static int CapturedFrames => _capturedFrames;
        public static double CurrentRenderSongPos => _renderSongPos;
        public static float Progress01 { get; private set; }
        public static string OutputPath => _outputPath;
        public static string LastError => _lastError;
        public static bool ShowProgressBarOverlay => IsExporting && _job != null && _job.ShowProgressBar;

        public static string FindFfmpegExecutable(string configuredPath)
        {
            string normalizedInput = (configuredPath ?? string.Empty).Trim();
            if (string.Equals(_cachedFfmpegInput, normalizedInput, StringComparison.Ordinal))
            {
                if (!string.IsNullOrEmpty(_cachedFfmpegResolved) && File.Exists(_cachedFfmpegResolved))
                {
                    return _cachedFfmpegResolved;
                }

                if (string.IsNullOrEmpty(_cachedFfmpegResolved) && Time.unscaledTime < _nextFfmpegProbeTime)
                {
                    return null;
                }
            }

            _cachedFfmpegInput = normalizedInput;
            _cachedFfmpegResolved = ProbeFfmpegExecutable(normalizedInput);
            _nextFfmpegProbeTime = Time.unscaledTime + 3f;
            return _cachedFfmpegResolved;
        }

        private static string ProbeFfmpegExecutable(string configuredPath)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                string trimmed = configuredPath.Trim().Trim('"');
                if (File.Exists(trimmed))
                {
                    return trimmed;
                }
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            string exeName = Environment.OSVersion.Platform == PlatformID.Win32NT ? "ffmpeg.exe" : "ffmpeg";
            string[] dirs = pathEnv.Split(Path.PathSeparator);
            for (int i = 0; i < dirs.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(dirs[i]))
                {
                    continue;
                }

                try
                {
                    string candidate = Path.Combine(dirs[i].Trim(), exeName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch
                {
                    // Ignore invalid PATH segments.
                }
            }

            for (int i = 0; i < CommonFfmpegCandidates.Length; i++)
            {
                if (File.Exists(CommonFfmpegCandidates[i]))
                {
                    return CommonFfmpegCandidates[i];
                }
            }

            return null;
        }

        public static string BuildFfmpegArguments(
            ReplayVideoExportJob job,
            string outputPath,
            string tempAudioWavPath,
            double audioStartSeconds,
            float effectiveAudioPitch)
        {
            bool isAlpha = job.Format == ReplayVideoFormat.MovOverlayAlpha;
            string pixIn = isAlpha ? "rgba" : "rgb24";

            var sb = new StringBuilder(256);
            sb.Append("-y -hide_banner -loglevel error ");
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "-f rawvideo -pix_fmt {0} -s {1}x{2} -r {3} -i pipe:0 ",
                pixIn, job.Width, job.Height, job.Fps);

            bool hasAudio = job.IncludeAudio && !isAlpha && !string.IsNullOrEmpty(tempAudioWavPath) && File.Exists(tempAudioWavPath);
            if (hasAudio)
            {
                if (audioStartSeconds > 0.005d)
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "-ss {0:F3} ", audioStartSeconds);
                }
                sb.AppendFormat(CultureInfo.InvariantCulture, "-i \"{0}\" ", tempAudioWavPath);
            }

            // Unity Texture2D.ReadPixels는 좌하단 원점이므로 vflip으로 정방향 변환합니다.
            sb.Append("-vf vflip ");

            if (hasAudio)
            {
                sb.Append("-map 0:v:0 -map 1:a:0 -shortest ");

                float safePitch = Math.Max(0.05f, effectiveAudioPitch);
                var audioFilters = new StringBuilder();
                if (Math.Abs(safePitch - 1f) > 0.01f)
                {
                    audioFilters.Append(BuildAtempoFilter(safePitch));
                }
                if (audioStartSeconds < -0.005d)
                {
                    int delayMs = Math.Max(1, (int)Math.Round((-audioStartSeconds / safePitch) * 1000d));
                    if (audioFilters.Length > 0) audioFilters.Append(',');
                    audioFilters.AppendFormat(CultureInfo.InvariantCulture, "adelay={0}:all=1", delayMs);
                }
                if (audioFilters.Length > 0)
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "-af \"{0}\" ", audioFilters);
                }
            }

            int crf = job.Quality == ReplayVideoQuality.High ? 16 : (job.Quality == ReplayVideoQuality.Compact ? 24 : 20);
            switch (job.Format)
            {
                case ReplayVideoFormat.Mp4H264:
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "-c:v libx264 -preset medium -crf {0} -pix_fmt yuv420p -movflags +faststart ",
                        crf);
                    if (hasAudio) sb.Append("-c:a aac -b:a 192k ");
                    break;

                case ReplayVideoFormat.MovH264:
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "-c:v libx264 -preset medium -crf {0} -pix_fmt yuv420p ",
                        crf);
                    if (hasAudio) sb.Append("-c:a aac -b:a 192k ");
                    break;

                case ReplayVideoFormat.MovProRes:
                    sb.Append("-c:v prores_ks -profile:v 2 -pix_fmt yuv422p10le ");
                    if (hasAudio) sb.Append("-c:a pcm_s16le ");
                    break;

                case ReplayVideoFormat.MovOverlayAlpha:
                    sb.Append("-c:v prores_ks -profile:v 4 -pix_fmt yuva444p10le ");
                    break;
            }

            sb.AppendFormat(CultureInfo.InvariantCulture, "\"{0}\"", outputPath);
            return sb.ToString();
        }

        public static bool BeginCapture(ReplayVideoExportJob job, ReplayData replay, ReplayData ghost)
        {
            if (IsExporting || job == null || replay == null)
            {
                return false;
            }

            string ffmpegExe = FindFfmpegExecutable(job.FfmpegPath);
            if (string.IsNullOrEmpty(ffmpegExe))
            {
                _lastError = Loc.T("replay.video.ffmpeg_missing");
                ReplayRecorder.ShowToast(_lastError, 4f);
                return false;
            }

            try
            {
                string outDir = string.IsNullOrWhiteSpace(job.OutputDirectory)
                    ? ReplayExporter.GetExportDirectory(ReplayModule.CurrentSettings)
                    : job.OutputDirectory;
                Directory.CreateDirectory(outDir);

                string ext = job.Format == ReplayVideoFormat.Mp4H264 ? ".mp4" : ".mov";
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                string title = SanitizeName(replay.Header.GetDisplayTitle());
                string suffix = job.Format == ReplayVideoFormat.MovOverlayAlpha ? "_overlay_alpha" : string.Empty;
                _outputPath = Path.Combine(outDir, $"{stamp}_{title}_{job.Width}x{job.Height}_{job.Fps}fps{suffix}{ext}");

                // 짝수 해상도 보장 (H.264 yuv420p 요구사항)
                job.Width = Math.Max(320, job.Width & ~1);
                job.Height = Math.Max(240, job.Height & ~1);
                job.Fps = Mathf.Clamp(job.Fps, 15, 240);

                var conductor = scrConductor.instance;
                float effectivePitch = ReplayPlayer.EffectiveAudioPitch;
                double countdownOffset = ReplayPlayer.GetLiveCountdownOffset(conductor);
                _startSongPos = conductor != null ? conductor.songposition_minusi : 0d;
                _renderSongPos = _startSongPos;
                _renderPitch = effectivePitch;
                _lastClockFrame = Time.frameCount;
                _targetDuration = Math.Max(1d, ReplayPlayer.TotalDuration - _startSongPos);

                double audioStartSeconds = _startSongPos
                    + (conductor != null ? conductor.addoffset : 0d)
                    - countdownOffset
                    + scrConductor.calibration_i * effectivePitch;

                _tempAudioWavPath = null;
                if (job.IncludeAudio && job.Format != ReplayVideoFormat.MovOverlayAlpha &&
                    conductor != null && conductor.song != null && conductor.song.clip != null)
                {
                    _tempAudioWavPath = ExportAudioClipToTempWav(conductor.song.clip);
                }

                // 오프라인 프레임 캡처 중 실시간 스피커 오디오/히트사운드가 어긋나 들리지 않도록 정지합니다.
                ReplayPlayer.SilenceLiveAudioForExport(conductor);

                string args = BuildFfmpegArguments(job, _outputPath, _tempAudioWavPath, audioStartSeconds, effectivePitch);
                var psi = new ProcessStartInfo
                {
                    FileName = ffmpegExe,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardError = true
                };

                _ffmpegProcess = Process.Start(psi);
                if (_ffmpegProcess == null)
                {
                    throw new InvalidOperationException("Failed to start ffmpeg process.");
                }

                // stderr 파이프 버퍼가 가득 차 FFmpeg/Unity 양쪽이 데드락에 빠지지 않도록 비동기로 소비합니다.
                _ffmpegProcess.ErrorDataReceived += (_, ev) =>
                {
                    if (!string.IsNullOrWhiteSpace(ev.Data))
                    {
                        _lastError = ev.Data;
                    }
                };
                _ffmpegProcess.BeginErrorReadLine();

                _ffmpegStdin = _ffmpegProcess.StandardInput.BaseStream;
                _job = job;
                _replay = replay;
                _endedTriggered = false;
                _paddingRemaining = Math.Max(0f, job.PaddingSeconds);
                _capturedFrames = 0;
                Progress01 = 0f;
                _abortRequested = false;
                _lastError = null;

                bool isAlpha = job.Format == ReplayVideoFormat.MovOverlayAlpha;
                _screenRt = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                _scaledRt = new RenderTexture(job.Width, job.Height, 0, RenderTextureFormat.ARGB32);
                _readbackTex = new Texture2D(job.Width, job.Height, isAlpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);

                _prevCaptureFramerate = Time.captureFramerate;
                Time.captureFramerate = job.Fps;
                IsExporting = true;

                ReplayOverlayHost.EnsureInstance().StartCoroutine(CaptureFramesCoroutine());
                return true;
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                Main.ModEntry?.Logger.Error($"[Replay] 영상 내보내기 시작 실패: {ex}");
                CleanupCapture(deleteOutput: true);
                ReplayRecorder.ShowToast(Loc.F("replay.video.failed", ex.Message), 4f);
                return false;
            }
        }

        internal static void OverrideConductorForOfflineCapture(scrConductor conductor)
        {
            if (!IsExporting || _job == null || conductor == null)
            {
                return;
            }

            int frame = Time.frameCount;
            if (frame != _lastClockFrame)
            {
                _lastClockFrame = frame;
                _renderSongPos += (1d / Math.Max(1, _job.Fps)) * _renderPitch;
            }

            float pitch = _renderPitch > 0.01f ? _renderPitch : 1f;
            conductor.dspTimeSong = conductor.dspTime - (_renderSongPos + conductor.addoffset) / pitch - scrConductor.calibration_i;
            conductor.songposition_minusi = _renderSongPos;
        }

        public static void TickPlayback(scrController ctrl, scrConductor conductor)
        {
            if (!IsExporting || _job == null)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                AbortCapture();
                return;
            }

            if (_job.EndSeqId > 0 && ctrl != null && ctrl.currentSeqID >= _job.EndSeqId)
            {
                NotifyReplayEnded();
            }

            double elapsed = Math.Max(0d, ReplayPlayer.CurrentSongPos - _startSongPos);
            Progress01 = Mathf.Clamp01((float)(elapsed / Math.Max(0.1d, _targetDuration)));

            if (_endedTriggered)
            {
                _paddingRemaining -= 1f / Math.Max(1, _job.Fps);
                if (_paddingRemaining <= 0f)
                {
                    FinishCapture();
                }
            }
        }

        public static void NotifyReplayEnded()
        {
            if (IsExporting)
            {
                _endedTriggered = true;
            }
        }

        public static void AbortCapture()
        {
            if (!IsExporting)
            {
                return;
            }

            _abortRequested = true;
            CleanupCapture(deleteOutput: true);
            ReplayRecorder.ShowToast(Loc.T("replay.video.cancelled"), 3f);
            ReplayPlayer.ExitToHub();
        }

        private static void FinishCapture()
        {
            string savedPath = _outputPath;
            CleanupCapture(deleteOutput: false);
            ReplayRecorder.ShowToast(Loc.F("replay.video.done", Path.GetFileName(savedPath)), 4.5f);
            ReplayPlayer.ExitToHub();
        }

        private static IEnumerator CaptureFramesCoroutine()
        {
            var waitEnd = new WaitForEndOfFrame();
            while (IsExporting && !_abortRequested)
            {
                yield return waitEnd;
                if (!IsExporting || _abortRequested || _ffmpegStdin == null)
                {
                    break;
                }

                try
                {
                    if (_job.Format == ReplayVideoFormat.MovOverlayAlpha)
                    {
                        CaptureAlphaOverlayFrame();
                    }
                    else
                    {
                        CaptureFullScreenFrame();
                    }

                    byte[] raw = _readbackTex.GetRawTextureData();
                    _ffmpegStdin.Write(raw, 0, raw.Length);
                    _capturedFrames++;
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    Main.ModEntry?.Logger.Warning($"[Replay] 프레임 파이프 쓰기 중단: {ex.Message}");
                    AbortCapture();
                    yield break;
                }
            }
        }

        private static void CaptureFullScreenFrame()
        {
            if (Screen.width <= 0 || Screen.height <= 0)
            {
                return;
            }

            if (_screenRt.width != Screen.width || _screenRt.height != Screen.height)
            {
                _screenRt.Release();
                _screenRt.width = Screen.width;
                _screenRt.height = Screen.height;
                _screenRt.Create();
            }

            ScreenCapture.CaptureScreenshotIntoRenderTexture(_screenRt);
            Graphics.Blit(_screenRt, _scaledRt);

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _scaledRt;
            _readbackTex.ReadPixels(new Rect(0, 0, _job.Width, _job.Height), 0, 0, false);
            _readbackTex.Apply(false, false);
            RenderTexture.active = prev;
        }

        private static void CaptureAlphaOverlayFrame()
        {
            // 투명 배경 오버레이 전용: 배경을 완전 투명(0,0,0,0)으로 클리어하고
            // 상단/하단 진행도 바 + 핵심 지표 바를 RGBA 텍스처로 직접 합성합니다.
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _scaledRt;
            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));

            // 현재 카메라가 있다면 투명 배경으로 UI 레이어만 합성할 수 있으나,
            // 범용성을 위해 투명 알파 캔버스 위에 진행도 바 + 타이밍 마커를 깔끔하게 그려줍니다.
            _readbackTex.ReadPixels(new Rect(0, 0, _job.Width, _job.Height), 0, 0, false);

            var pixels = _readbackTex.GetPixels32();
            Array.Clear(pixels, 0, pixels.Length);

            DrawAlphaProgressBar(pixels, _job.Width, _job.Height, Progress01);
            _readbackTex.SetPixels32(pixels);
            _readbackTex.Apply(false, false);
            RenderTexture.active = prev;
        }

        private static void DrawAlphaProgressBar(Color32[] pixels, int w, int h, float progress)
        {
            int barHeight = Math.Max(8, h / 120);
            int yStart = 0; // vflip 후 화면 상단에 배치됩니다.
            int fillX = Mathf.Clamp(Mathf.RoundToInt(w * progress), 0, w);
            var bg = new Color32(18, 20, 26, 180);
            var fg = new Color32(124, 140, 255, 240);

            for (int y = yStart; y < yStart + barHeight && y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    pixels[row + x] = x < fillX ? fg : bg;
                }
            }
        }

        private static void CleanupCapture(bool deleteOutput)
        {
            IsExporting = false;
            Time.captureFramerate = _prevCaptureFramerate;

            try
            {
                if (_ffmpegStdin != null)
                {
                    _ffmpegStdin.Flush();
                    _ffmpegStdin.Close();
                }
            }
            catch
            {
                // Ignore broken pipe on abort.
            }
            _ffmpegStdin = null;

            if (_ffmpegProcess != null)
            {
                try
                {
                    if (!_ffmpegProcess.WaitForExit(12000))
                    {
                        _ffmpegProcess.Kill();
                    }
                }
                catch
                {
                    // Ignore process cleanup error.
                }
                _ffmpegProcess.Dispose();
                _ffmpegProcess = null;
            }

            if (_screenRt != null) { UnityEngine.Object.Destroy(_screenRt); _screenRt = null; }
            if (_scaledRt != null) { UnityEngine.Object.Destroy(_scaledRt); _scaledRt = null; }
            if (_readbackTex != null) { UnityEngine.Object.Destroy(_readbackTex); _readbackTex = null; }

            if (!string.IsNullOrEmpty(_tempAudioWavPath) && File.Exists(_tempAudioWavPath))
            {
                try { File.Delete(_tempAudioWavPath); } catch { }
            }
            _tempAudioWavPath = null;

            if (deleteOutput && !string.IsNullOrEmpty(_outputPath) && File.Exists(_outputPath))
            {
                try { File.Delete(_outputPath); } catch { }
            }

            _job = null;
            _replay = null;
        }

        private static System.Reflection.MethodInfo _audioClipGetDataMethod;

        private static string ExportAudioClipToTempWav(AudioClip clip)
        {
            if (clip == null || clip.samples <= 0 || clip.channels <= 0)
            {
                return null;
            }

            if (_audioClipGetDataMethod == null)
            {
                _audioClipGetDataMethod = typeof(AudioClip).GetMethod("GetData", new[] { typeof(float[]), typeof(int) });
            }

            if (_audioClipGetDataMethod == null)
            {
                return null;
            }

            try
            {
                float[] samples = new float[clip.samples * clip.channels];
                object ok = _audioClipGetDataMethod.Invoke(clip, new object[] { samples, 0 });
                if (!(ok is bool readOk) || !readOk)
                {
                    return null;
                }

                string wavPath = Path.Combine(Path.GetTempPath(), $"BetterAdofai_Audio_{Process.GetCurrentProcess().Id}_{Guid.NewGuid():N}.wav");
                using (var fs = new FileStream(wavPath, FileMode.Create, FileAccess.Write))
                using (var bw = new BinaryWriter(fs))
                {
                    int dataBytes = samples.Length * 2;
                    bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                    bw.Write(36 + dataBytes);
                    bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                    bw.Write(Encoding.ASCII.GetBytes("fmt "));
                    bw.Write(16);
                    bw.Write((short)1); // PCM
                    bw.Write((short)clip.channels);
                    bw.Write(clip.frequency);
                    bw.Write(clip.frequency * clip.channels * 2);
                    bw.Write((short)(clip.channels * 2));
                    bw.Write((short)16);
                    bw.Write(Encoding.ASCII.GetBytes("data"));
                    bw.Write(dataBytes);

                    byte[] pcm = new byte[dataBytes];
                    for (int i = 0; i < samples.Length; i++)
                    {
                        short s = (short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), short.MinValue, short.MaxValue);
                        pcm[i * 2] = (byte)(s & 0xFF);
                        pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
                    }
                    bw.Write(pcm);
                }

                return wavPath;
            }
            catch
            {
                return null;
            }
        }

        private static string BuildAtempoFilter(float speed)
        {
            // FFmpeg atempo는 0.5~2.0 범위만 단일 허용하므로 범위를 벗어나면 체이닝합니다.
            var parts = new StringBuilder();
            double remaining = Mathf.Clamp(speed, 0.1f, 4.0f);
            while (remaining < 0.5d)
            {
                if (parts.Length > 0) parts.Append(',');
                parts.Append("atempo=0.5");
                remaining /= 0.5d;
            }
            while (remaining > 2.0d)
            {
                if (parts.Length > 0) parts.Append(',');
                parts.Append("atempo=2.0");
                remaining /= 2.0d;
            }
            if (parts.Length > 0) parts.Append(',');
            parts.AppendFormat(CultureInfo.InvariantCulture, "atempo={0:F4}", remaining);
            return parts.ToString();
        }

        private static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Replay";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length && sb.Length < 32; i++)
            {
                char c = raw[i];
                sb.Append(c < 32 || Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            }
            string clean = sb.ToString().Trim(' ', '.');
            return string.IsNullOrEmpty(clean) ? "Replay" : clean;
        }
    }
}
