using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using UnityEngine;

namespace BetterAdofai.Core
{
    /// <summary>
    /// 모드 내장 기본 폰트(카페24 써라운드) 및 OS 설치 폰트의 조회·캐싱을 관리합니다.
    /// </summary>
    public static class FontManager
    {
        public const string DefaultFontId = "Default";
        private const string BundledFontFileName = "Cafe24Ssurround-v2.0.ttf";
        private const string BundledFontRegistryName = "Cafe24 Ssurround Bold (TrueType)";

        private static readonly string[] BundledFontFamilyCandidates =
        {
            "Cafe24 Ssurround",
            "Cafe24 Ssurround Bold"
        };

        private static readonly string[] SafeFallbackFamilies =
        {
            "Malgun Gothic",
            "Gulim",
            "Dotum",
            "Batang",
            "Arial"
        };

        // Unity 6 IMGUI(TextCore)에서 Regular 스타일을 찾지 못해 텍스트 렌더링이 깨지는 가변/특수 폰트
        private static readonly HashSet<string> IncompatibleImGuiFonts =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Cascadia Code",
                "Cascadia Mono",
                "Lucida Handwriting",
                "Moba_Font",
                "Noto Sans KR",
                "Noto Serif KR",
                "Segoe UI Emoji",
                "Sitka"
            };

        private static readonly string[] BrokenStyleSuffixes =
        {
            " Bold Italic",
            " Bold Oblique",
            " SemiBold Italic",
            " DemiBold Italic",
            " ExtraBold Italic",
            " Light Italic",
            " Medium Italic",
            " Thin Italic",
            " Black Italic",
            " Bold",
            " Italic",
            " Oblique",
            " Slanted"
        };

        private static readonly string[] WeightVariantSuffixes =
        {
            " ExtraLight",
            " UltraLight",
            " SemiLight",
            " Semilight",
            " Light",
            " Thin",
            " Regular",
            " Medium",
            " SemiBold",
            " DemiBold",
            " ExtraBold",
            " UltraBold",
            " Black",
            " Heavy",
            " Condensed",
            " Narrow"
        };

        private static readonly Dictionary<string, Font> FontCache =
            new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);

        private static Font _bundledFont;
        private static bool _bundledFontTried;
        private static Font _safeFallbackFont;
        private static string[] _installedFonts;
        private static HashSet<string> _installedFontSet;
        private static HashSet<string> _rawOsFontSet;

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int AddFontResourceW(string lpszFilename);

        public static void Initialize(string modPath)
        {
            if (string.IsNullOrEmpty(modPath))
            {
                return;
            }

            string path = Path.Combine(modPath, "Font", BundledFontFileName);
            if (File.Exists(path))
            {
                EnsureBundledFontRegistered(path);
            }

            RefreshInstalledFonts();
        }

        public static string NormalizeFontId(string fontId)
        {
            if (string.IsNullOrWhiteSpace(fontId) ||
                string.Equals(fontId, DefaultFontId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fontId, "GameFont", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fontId, "Cafe24 Ssurround", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fontId, "Cafe24 Ssurround Bold", StringComparison.OrdinalIgnoreCase))
            {
                return DefaultFontId;
            }

            return fontId.Trim();
        }

        public static string GetDisplayName(string fontId)
        {
            string id = NormalizeFontId(fontId);
            if (id == DefaultFontId)
            {
                return Loc.T("font.default");
            }

            return id;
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
            string[] rawNames = Font.GetOSInstalledFontNames() ?? new string[0];
            var allValid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < rawNames.Length; i++)
            {
                string trimmed = rawNames[i]?.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("@"))
                {
                    allValid.Add(trimmed);
                }
            }

            _rawOsFontSet = allValid;

            var filteredSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var filteredList = new List<string>(allValid.Count);

            foreach (string name in allValid)
            {
                if (string.Equals(name, "Cafe24 Ssurround", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "Cafe24 Ssurround Bold", StringComparison.OrdinalIgnoreCase) ||
                    IncompatibleImGuiFonts.Contains(name))
                {
                    continue;
                }

                if (HasBrokenStyleSuffix(name))
                {
                    continue;
                }

                if (IsRedundantWeightVariant(name, allValid))
                {
                    continue;
                }

                if (filteredSet.Add(name))
                {
                    filteredList.Add(name);
                }
            }

            filteredList.Sort(StringComparer.OrdinalIgnoreCase);
            _installedFonts = filteredList.ToArray();
            _installedFontSet = filteredSet;
        }

        public static bool IsFontInstalled(string fontName)
        {
            if (string.IsNullOrWhiteSpace(fontName))
            {
                return false;
            }

            if (_installedFontSet == null)
            {
                RefreshInstalledFonts();
            }

            return _installedFontSet.Contains(fontName);
        }

        public static Font GetBundledDefaultFont()
        {
            if (_bundledFont != null)
            {
                return _bundledFont;
            }

            if (_bundledFontTried)
            {
                return null;
            }

            _bundledFontTried = true;

            if (_rawOsFontSet == null)
            {
                RefreshInstalledFonts();
            }

            // Cafe24Ssurround-v2.0.ttf는 Bold 단일 스타일 폰트이므로 OS 등록 이름으로 로드하고 FontStyle.Bold와 함께 사용합니다.
            for (int i = 0; i < BundledFontFamilyCandidates.Length; i++)
            {
                string family = BundledFontFamilyCandidates[i];
                if (_rawOsFontSet.Contains(family))
                {
                    _bundledFont = TryCreateOsFont(family, 20);
                    if (_bundledFont != null)
                    {
                        break;
                    }
                }
            }

            return _bundledFont;
        }

        public static FontStyle GetFontStyle(string fontId)
        {
            string id = NormalizeFontId(fontId);
            if (id == DefaultFontId && GetBundledDefaultFont() != null)
            {
                return FontStyle.Bold;
            }

            return FontStyle.Normal;
        }

        public static Font GetFont(string fontId, int baseSize = 16)
        {
            string id = NormalizeFontId(fontId);

            if (id == DefaultFontId)
            {
                Font bundled = GetBundledDefaultFont();
                if (bundled != null)
                {
                    return bundled;
                }
            }
            else if (IsFontInstalled(id))
            {
                if (FontCache.TryGetValue(id, out Font cached))
                {
                    if (cached != null)
                    {
                        return cached;
                    }
                }
                else
                {
                    Font osFont = TryCreateOsFont(id, baseSize);
                    FontCache[id] = osFont;
                    if (osFont != null)
                    {
                        return osFont;
                    }
                }
            }

            return GetSafeFallbackFont();
        }

        /// <summary>
        /// 폰트 목록 미리보기용 Font를 반환합니다. 실패 시 null을 반환해 기본 폰트로 표시합니다.
        /// </summary>
        public static Font GetPreviewFont(string fontId)
        {
            string id = NormalizeFontId(fontId);

            if (id == DefaultFontId)
            {
                return GetBundledDefaultFont() ?? GetSafeFallbackFont();
            }

            if (FontCache.TryGetValue(id, out Font cached))
            {
                return cached;
            }

            if (!IsFontInstalled(id))
            {
                return null;
            }

            Font osFont = TryCreateOsFont(id, 16);
            FontCache[id] = osFont;
            return osFont;
        }

        private static Font GetSafeFallbackFont()
        {
            if (_safeFallbackFont != null)
            {
                return _safeFallbackFont;
            }

            if (_rawOsFontSet == null)
            {
                RefreshInstalledFonts();
            }

            for (int i = 0; i < SafeFallbackFamilies.Length; i++)
            {
                string family = SafeFallbackFamilies[i];
                if (_rawOsFontSet.Contains(family))
                {
                    Font candidate = TryCreateOsFont(family, 20);
                    if (candidate != null)
                    {
                        _safeFallbackFont = candidate;
                        return _safeFallbackFont;
                    }
                }
            }

            _safeFallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            return _safeFallbackFont;
        }

        private static Font TryCreateOsFont(string fontName, int baseSize)
        {
            try
            {
                return Font.CreateDynamicFontFromOSFont(fontName, baseSize);
            }
            catch
            {
                return null;
            }
        }

        private static void EnsureBundledFontRegistered(string sourcePath)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return;
            }

            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string installPath = sourcePath;

                if (!string.IsNullOrEmpty(localAppData))
                {
                    string userFontsDir = Path.Combine(localAppData, "Microsoft", "Windows", "Fonts");
                    string userFontPath = Path.Combine(userFontsDir, BundledFontFileName);

                    Directory.CreateDirectory(userFontsDir);
                    if (!File.Exists(userFontPath))
                    {
                        File.Copy(sourcePath, userFontPath, true);
                    }

                    using (var key = Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows NT\CurrentVersion\Fonts", true))
                    {
                        if (key != null && key.GetValue(BundledFontRegistryName) == null)
                        {
                            key.SetValue(BundledFontRegistryName, userFontPath, RegistryValueKind.String);
                        }
                    }

                    installPath = userFontPath;
                }

                AddFontResourceW(installPath);
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 번들 폰트 등록 중 경고: {ex.Message}");
            }
        }

        private static bool HasBrokenStyleSuffix(string fontName)
        {
            for (int i = 0; i < BrokenStyleSuffixes.Length; i++)
            {
                if (fontName.EndsWith(BrokenStyleSuffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsRedundantWeightVariant(string fontName, HashSet<string> allNames)
        {
            for (int i = 0; i < WeightVariantSuffixes.Length; i++)
            {
                string suffix = WeightVariantSuffixes[i];
                if (fontName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && fontName.Length > suffix.Length)
                {
                    string baseName = fontName.Substring(0, fontName.Length - suffix.Length).TrimEnd();
                    if (allNames.Contains(baseName))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
