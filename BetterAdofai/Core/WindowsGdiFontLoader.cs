using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace BetterAdofai.Core
{
    internal struct GdiFontInfo
    {
        public string Name;
        public string EnglishName;
        public string KoreanName;
    }

    /// <summary>
    /// Windows GDI(InstalledFontCollection)에 등록된 세션 폰트(산돌구름 등 AddFontResource 계열)를
    /// 열거하고, Unity가 읽을 수 있도록 프로세스 수명 동안만 유지되는 임시 폰트 파일로 제공합니다.
    /// System.Drawing / gdi32 참조를 이 클래스에 격리해 비-Windows 환경에서 타입 로드 오류를 방지합니다.
    /// </summary>
    internal static class WindowsGdiFontLoader
    {
        private const string TempDirPrefix = "BetterAdofai_Fonts_";
        private const uint GdiError = 0xFFFFFFFF;
        private const uint MaxFontBytes = 64u * 1024u * 1024u;
        private const int EnglishLcid = 1033;
        private const int KoreanLcid = 1042;

        private static readonly FontStyle[] CandidateStyles =
        {
            FontStyle.Regular,
            FontStyle.Bold,
            FontStyle.Italic,
            FontStyle.Bold | FontStyle.Italic
        };

        private static readonly Dictionary<string, string> MaterializedPaths =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static string _sessionTempDir;
        private static bool _cleanupHooked;
        private static bool _enumWarned;

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern uint GetFontData(IntPtr hdc, uint dwTable, uint dwOffset, byte[] lpvBuffer, uint cbData);

        public static void Initialize()
        {
            if (!IsWindows())
            {
                return;
            }

            if (!_cleanupHooked)
            {
                _cleanupHooked = true;
                AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
            }

            CleanupStaleSessionDirs();
        }

        public static List<GdiFontInfo> EnumerateFamilies()
        {
            if (!IsWindows())
            {
                return new List<GdiFontInfo>(0);
            }

            try
            {
                return EnumerateFamiliesCore();
            }
            catch (Exception ex)
            {
                if (!_enumWarned)
                {
                    _enumWarned = true;
                    Main.ModEntry?.Logger.Warning($"[FontManager] Windows GDI 폰트 목록 조회 실패: {ex.Message}");
                }
                return new List<GdiFontInfo>(0);
            }
        }

        public static string MaterializeToTempFile(string familyName)
        {
            if (!IsWindows() || string.IsNullOrWhiteSpace(familyName))
            {
                return null;
            }

            if (MaterializedPaths.TryGetValue(familyName, out string cachedPath))
            {
                if (!string.IsNullOrEmpty(cachedPath) && File.Exists(cachedPath))
                {
                    return cachedPath;
                }
                MaterializedPaths.Remove(familyName);
            }

            try
            {
                return MaterializeCore(familyName);
            }
            catch
            {
                return null;
            }
        }

        public static void ReleaseTempFile(string familyName)
        {
            if (string.IsNullOrWhiteSpace(familyName) ||
                !MaterializedPaths.TryGetValue(familyName, out string path))
            {
                return;
            }

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                MaterializedPaths.Remove(familyName);
                return;
            }

            try
            {
                File.Delete(path);
                MaterializedPaths.Remove(familyName);
            }
            catch
            {
                // FreeType이 아직 핸들을 점유 중이면 경로를 유지하고 ProcessExit에서 정리합니다.
            }
        }

        public static void CleanupCurrentSession()
        {
            MaterializedPaths.Clear();

            string dir = _sessionTempDir;
            _sessionTempDir = null;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return;
            }

            try
            {
                Directory.Delete(dir, true);
            }
            catch
            {
                // Ignore locked files on process shutdown; next launch sweeps stale dirs.
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<GdiFontInfo> EnumerateFamiliesCore()
        {
            var list = new List<GdiFontInfo>(256);

            using (var collection = new InstalledFontCollection())
            {
                FontFamily[] families = collection.Families;
                for (int i = 0; i < families.Length; i++)
                {
                    FontFamily family = families[i];
                    if (family == null)
                    {
                        continue;
                    }

                    try
                    {
                        string name = family.Name?.Trim();
                        if (string.IsNullOrEmpty(name) || name.StartsWith("@", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        string enName = SafeGetFamilyName(family, EnglishLcid);
                        string koName = SafeGetFamilyName(family, KoreanLcid);

                        list.Add(new GdiFontInfo
                        {
                            Name = name,
                            EnglishName = enName,
                            KoreanName = koName
                        });
                    }
                    finally
                    {
                        family.Dispose();
                    }
                }
            }

            return list;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string MaterializeCore(string familyName)
        {
            using (var family = new FontFamily(familyName))
            {
                if (!TryPickAvailableStyle(family, out FontStyle style))
                {
                    return null;
                }

                byte[] fontBytes;
                using (var gdiFont = new Font(family, 16f, style, GraphicsUnit.Pixel))
                {
                    fontBytes = ReadGdiFontData(gdiFont);
                }

                if (fontBytes == null)
                {
                    return null;
                }

                string ext = DetectFontExtension(fontBytes);
                if (ext == null)
                {
                    return null;
                }

                string dir = EnsureSessionTempDir();
                if (string.IsNullOrEmpty(dir))
                {
                    return null;
                }

                string filePath = Path.Combine(dir, ComputeShortHash(familyName) + ext);
                File.WriteAllBytes(filePath, fontBytes);
                MaterializedPaths[familyName] = filePath;
                return filePath;
            }
        }

        private static byte[] ReadGdiFontData(Font gdiFont)
        {
            IntPtr hFont = gdiFont.ToHfont();
            if (hFont == IntPtr.Zero)
            {
                return null;
            }

            IntPtr hdc = CreateCompatibleDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero)
            {
                DeleteObject(hFont);
                return null;
            }

            IntPtr prevObj = SelectObject(hdc, hFont);
            try
            {
                uint size = GetFontData(hdc, 0, 0, null, 0);
                if (size == GdiError || size < 12 || size > MaxFontBytes)
                {
                    return null;
                }

                byte[] buffer = new byte[size];
                uint read = GetFontData(hdc, 0, 0, buffer, size);
                return read == size ? buffer : null;
            }
            finally
            {
                if (prevObj != IntPtr.Zero)
                {
                    SelectObject(hdc, prevObj);
                }
                DeleteDC(hdc);
                DeleteObject(hFont);
            }
        }

        private static bool TryPickAvailableStyle(FontFamily family, out FontStyle style)
        {
            for (int i = 0; i < CandidateStyles.Length; i++)
            {
                if (family.IsStyleAvailable(CandidateStyles[i]))
                {
                    style = CandidateStyles[i];
                    return true;
                }
            }

            style = FontStyle.Regular;
            return false;
        }

        private static string DetectFontExtension(byte[] data)
        {
            if (data == null || data.Length < 12)
            {
                return null;
            }

            byte b0 = data[0], b1 = data[1], b2 = data[2], b3 = data[3];
            if (b0 == 0x4F && b1 == 0x54 && b2 == 0x54 && b3 == 0x4F) // OTTO
            {
                return ".otf";
            }

            if ((b0 == 0x00 && b1 == 0x01 && b2 == 0x00 && b3 == 0x00) ||
                (b0 == 0x74 && b1 == 0x72 && b2 == 0x75 && b3 == 0x65)) // true
            {
                return ".ttf";
            }

            if (b0 == 0x74 && b1 == 0x74 && b2 == 0x63 && b3 == 0x66) // ttcf
            {
                return ".ttc";
            }

            return null;
        }

        private static string SafeGetFamilyName(FontFamily family, int lcid)
        {
            try
            {
                return family.GetName(lcid)?.Trim();
            }
            catch
            {
                return null;
            }
        }

        private static string EnsureSessionTempDir()
        {
            if (!string.IsNullOrEmpty(_sessionTempDir) && Directory.Exists(_sessionTempDir))
            {
                return _sessionTempDir;
            }

            try
            {
                int pid = Process.GetCurrentProcess().Id;
                string dir = Path.Combine(Path.GetTempPath(), TempDirPrefix + pid);
                Directory.CreateDirectory(dir);
                _sessionTempDir = dir;
                return _sessionTempDir;
            }
            catch
            {
                return null;
            }
        }

        private static void CleanupStaleSessionDirs()
        {
            try
            {
                string tempRoot = Path.GetTempPath();
                if (string.IsNullOrEmpty(tempRoot) || !Directory.Exists(tempRoot))
                {
                    return;
                }

                int currentPid = Process.GetCurrentProcess().Id;
                string[] dirs = Directory.GetDirectories(tempRoot, TempDirPrefix + "*");
                for (int i = 0; i < dirs.Length; i++)
                {
                    string folderName = Path.GetFileName(dirs[i]);
                    if (string.IsNullOrEmpty(folderName) || folderName.Length <= TempDirPrefix.Length)
                    {
                        continue;
                    }

                    string pidPart = folderName.Substring(TempDirPrefix.Length);
                    if (!int.TryParse(pidPart, out int pid) || pid == currentPid || IsProcessRunning(pid))
                    {
                        continue;
                    }

                    try
                    {
                        Directory.Delete(dirs[i], true);
                    }
                    catch
                    {
                        // Ignore inaccessible stale folder.
                    }
                }
            }
            catch
            {
                // Ignore temp root scan errors.
            }
        }

        private static bool IsProcessRunning(int pid)
        {
            try
            {
                using (Process proc = Process.GetProcessById(pid))
                {
                    return !proc.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string ComputeShortHash(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(value.ToLowerInvariant()));
                var sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static void OnProcessExit(object sender, EventArgs e)
        {
            CleanupCurrentSession();
        }

        private static bool IsWindows()
        {
            return Environment.OSVersion.Platform == PlatformID.Win32NT;
        }
    }
}
