using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using UnityEngine;

namespace BetterAdofai.Core
{
    public enum FontInstallState
    {
        Idle,
        Downloading,
        Ready,
        Failed
    }

    /// <summary>
    /// OS 폰트 조회, 캐싱 및 기본 한글 폰트(카페24 써라운드) 자동 설치를 관리합니다.
    /// </summary>
    public static class FontManager
    {
        public const string DefaultFontName = "Cafe24 Ssurround";
        private const string DefaultFontFileName = "Cafe24Ssurround.ttf";
        private const string DefaultFontRegistryName = "Cafe24 Ssurround (TrueType)";
        private const string DefaultFontDownloadUrl =
            "https://raw.githubusercontent.com/fonts-archive/Cafe24Ssurround/main/Cafe24Ssurround.ttf";

        private const uint FR_PRIVATE = 0x10;
        private const int MinimumValidFontBytes = 100 * 1024;

        private static readonly string[] FallbackCandidates =
        {
            DefaultFontName,
            "Cafe24 Ssurround OTF",
            "Malgun Gothic",
            "Noto Sans CJK KR",
            "Noto Sans KR",
            "NanumGothic",
            "Apple SD Gothic Neo",
            "Arial"
        };

        private static readonly Dictionary<string, Font> FontCache =
            new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);

        private static string[] _installedFonts;
        private static int _downloadStarted;
        private static volatile FontInstallState _state = FontInstallState.Idle;
        private static volatile string _pendingRegisterPath;
        private static volatile bool _fontsUpdated;

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int AddFontResourceExW(string lpszFilename, uint fl, IntPtr pdv);

        public static FontInstallState State => _state;

        /// <summary>
        /// 메인 스레드에서 호출되어 백그라운드 설치 완료 후 폰트 등록 및 캐시 갱신을 처리합니다.
        /// 변경 사항이 있으면 true를 반환합니다.
        /// </summary>
        public static bool ProcessPendingUpdates()
        {
            bool changed = false;

            string registerPath = Interlocked.Exchange(ref _pendingRegisterPath, null);
            if (!string.IsNullOrEmpty(registerPath) && File.Exists(registerPath))
            {
                TryAddFontToProcess(registerPath);
                RefreshInstalledFonts();
                FontCache.Clear();
                changed = true;
            }

            if (_fontsUpdated)
            {
                _fontsUpdated = false;
                RefreshInstalledFonts();
                FontCache.Clear();
                changed = true;
            }

            return changed;
        }

        public static void EnsureDefaultFontInstalled(string modPath, bool forceRetry = false)
        {
            if (IsFontInstalled(DefaultFontName))
            {
                _state = FontInstallState.Ready;
                return;
            }

            string existingPath = FindLocalDefaultFont(modPath);
            if (existingPath != null)
            {
                TryAddFontToProcess(existingPath);
                TryInstallToUserFonts(existingPath);
                RefreshInstalledFonts();
                FontCache.Clear();
                _state = FontInstallState.Ready;
                _fontsUpdated = true;
                return;
            }

            if (!forceRetry && Interlocked.CompareExchange(ref _downloadStarted, 1, 0) != 0)
            {
                return;
            }

            if (forceRetry)
            {
                Interlocked.Exchange(ref _downloadStarted, 1);
            }

            _state = FontInstallState.Downloading;

            string fontsDir = Path.Combine(modPath, "Fonts");
            ThreadPool.QueueUserWorkItem(_ => DownloadAndInstallDefaultFont(fontsDir));
        }

        public static string[] GetInstalledFontNames()
        {
            if (_installedFonts == null)
            {
                RefreshInstalledFonts();
            }

            return _installedFonts;
        }

        public static void RefreshInstalledFonts()
        {
            string[] names = Font.GetOSInstalledFontNames() ?? new string[0];
            Array.Sort(names, StringComparer.OrdinalIgnoreCase);
            _installedFonts = names;
        }

        public static bool IsFontInstalled(string fontName)
        {
            if (string.IsNullOrWhiteSpace(fontName))
            {
                return false;
            }

            string[] names = GetInstalledFontNames();
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], fontName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static Font GetFont(string requestedFontName, int baseSize = 24)
        {
            string key = string.IsNullOrWhiteSpace(requestedFontName)
                ? DefaultFontName
                : requestedFontName.Trim();

            if (FontCache.TryGetValue(key, out Font cached) && cached != null)
            {
                return cached;
            }

            var candidates = new List<string>(FallbackCandidates.Length + 1) { key };
            for (int i = 0; i < FallbackCandidates.Length; i++)
            {
                if (!string.Equals(FallbackCandidates[i], key, StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(FallbackCandidates[i]);
                }
            }

            Font font = Font.CreateDynamicFontFromOSFont(candidates.ToArray(), baseSize);
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            FontCache[key] = font;
            return font;
        }

        private static void DownloadAndInstallDefaultFont(string fontsDir)
        {
            string targetPath = Path.Combine(fontsDir, DefaultFontFileName);
            string tempPath = targetPath + ".tmp";

            try
            {
                Directory.CreateDirectory(fontsDir);
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

                using (var client = new WebClient())
                {
                    client.Headers[HttpRequestHeader.UserAgent] = "BetterAdofai/0.1";
                    client.DownloadFile(DefaultFontDownloadUrl, tempPath);
                }

                if (!IsValidTrueTypeFile(tempPath))
                {
                    throw new InvalidDataException("다운로드된 폰트 파일이 올바르지 않습니다.");
                }

                if (File.Exists(targetPath))
                {
                    File.Replace(tempPath, targetPath, null);
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }

                string registeredPath = TryInstallToUserFonts(targetPath) ?? targetPath;
                _pendingRegisterPath = registeredPath;
                _state = FontInstallState.Ready;
            }
            catch (Exception ex)
            {
                TryDelete(tempPath);
                _state = FontInstallState.Failed;
                Main.ModEntry?.Logger.Warning($"[FontManager] 카페24 써라운드 설치 실패: {ex.Message}");
            }
        }

        private static string FindLocalDefaultFont(string modPath)
        {
            string userFontPath = GetUserFontPath();
            if (!string.IsNullOrEmpty(userFontPath) && IsValidTrueTypeFile(userFontPath))
            {
                return userFontPath;
            }

            string modFontPath = Path.Combine(modPath, "Fonts", DefaultFontFileName);
            if (IsValidTrueTypeFile(modFontPath))
            {
                return modFontPath;
            }

            return null;
        }

        private static string TryInstallToUserFonts(string sourcePath)
        {
            try
            {
                string userFontPath = GetUserFontPath();
                if (string.IsNullOrEmpty(userFontPath))
                {
                    return null;
                }

                string userFontsDir = Path.GetDirectoryName(userFontPath);
                if (!Directory.Exists(userFontsDir))
                {
                    Directory.CreateDirectory(userFontsDir);
                }

                if (!string.Equals(sourcePath, userFontPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(sourcePath, userFontPath, true);
                }

                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows NT\CurrentVersion\Fonts", true))
                {
                    key?.SetValue(DefaultFontRegistryName, userFontPath, RegistryValueKind.String);
                }

                return userFontPath;
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 사용자 폰트 폴더 등록 실패: {ex.Message}");
                return null;
            }
        }

        private static string GetUserFontPath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData))
            {
                return null;
            }

            return Path.Combine(localAppData, "Microsoft", "Windows", "Fonts", DefaultFontFileName);
        }

        private static void TryAddFontToProcess(string path)
        {
            try
            {
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    AddFontResourceExW(path, FR_PRIVATE, IntPtr.Zero);
                }
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 런타임 폰트 로드 실패: {ex.Message}");
            }
        }

        private static bool IsValidTrueTypeFile(string path)
        {
            if (!File.Exists(path))
            {
                return false;
            }

            var info = new FileInfo(path);
            if (info.Length < MinimumValidFontBytes)
            {
                return false;
            }

            byte[] header = new byte[4];
            using (var fs = File.OpenRead(path))
            {
                if (fs.Read(header, 0, 4) < 4)
                {
                    return false;
                }
            }

            bool isTtf = header[0] == 0x00 && header[1] == 0x01 && header[2] == 0x00 && header[3] == 0x00;
            bool isOtf = header[0] == (byte)'O' && header[1] == (byte)'T' && header[2] == (byte)'T' && header[3] == (byte)'O';
            return isTtf || isOtf;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Ignore cleanup failure on temporary download file.
            }
        }
    }
}
