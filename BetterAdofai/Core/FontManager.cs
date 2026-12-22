using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using UnityEngine;

namespace BetterAdofai.Core
{
    /// <summary>
    /// 모드 내장 기본 폰트(카페24 써라운드) 및 OS 설치 폰트의 조회·검증·캐싱을 관리합니다.
    /// </summary>
    public static class FontManager
    {
        public const string DefaultFontId = "Default";
        private const string BundledFontFileName = "Cafe24Ssurround-v2.0.ttf";
        private const string BundledFontRegistryName = "Cafe24 Ssurround Bold (TrueType)";

        private static readonly string[] BundledFontFamilyCandidates =
        {
            "Cafe24 Ssurround Bold",
            "Cafe24 Ssurround"
        };

        private static readonly string[] SafeFallbackFamilies =
        {
            "Malgun Gothic",
            "Gulim",
            "Dotum",
            "Batang",
            "Arial"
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

        private static string _bundledFontPath;
        private static Font _bundledFont;
        private static bool _bundledFontTried;
        private static Font _safeFallbackFont;
        private static string[] _installedFonts;
        private static HashSet<string> _installedFontSet;

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int AddFontResourceW(string lpszFilename);

        public static void Initialize(string modPath)
        {
            if (string.IsNullOrEmpty(modPath))
            {
                return;
            }

            string path = Path.Combine(modPath, "Font", BundledFontFileName);
            if (!File.Exists(path))
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 기본 폰트 파일을 찾을 수 없습니다: {path}");
                return;
            }

            _bundledFontPath = path;
            EnsureBundledFontRegistered(path);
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

            var filteredSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var filteredList = new List<string>(allValid.Count);

            foreach (string name in allValid)
            {
                if (string.Equals(name, "Cafe24 Ssurround", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "Cafe24 Ssurround Bold", StringComparison.OrdinalIgnoreCase))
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

            for (int i = 0; i < BundledFontFamilyCandidates.Length; i++)
            {
                Font candidate = TryCreateVerifiedOsFont(BundledFontFamilyCandidates[i], 24);
                if (candidate != null)
                {
                    _bundledFont = candidate;
                    Main.ModEntry?.Logger.Log($"[FontManager] 기본 폰트 로드됨: {BundledFontFamilyCandidates[i]}");
                    return _bundledFont;
                }
            }

            Main.ModEntry?.Logger.Warning("[FontManager] 카페24 써라운드 OS 폰트 로드 실패 — 대체 한글 폰트를 사용합니다.");
            return null;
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
            else
            {
                if (FontCache.TryGetValue(id, out Font cached))
                {
                    if (cached != null)
                    {
                        return cached;
                    }
                }
                else if (IsFontInstalled(id))
                {
                    Font osFont = TryCreateVerifiedOsFont(id, baseSize);
                    FontCache[id] = osFont;
                    if (osFont != null)
                    {
                        return osFont;
                    }
                }
            }

            return GetBundledDefaultFont() ?? GetSafeFallbackFont();
        }

        /// <summary>
        /// 폰트 목록 미리보기용 Font를 반환합니다. 실패 시 null을 반환해 기본 폰트로 표시합니다.
        /// </summary>
        public static Font GetPreviewFont(string fontId)
        {
            string id = NormalizeFontId(fontId);

            if (id == DefaultFontId)
            {
                return GetBundledDefaultFont();
            }

            if (FontCache.TryGetValue(id, out Font cached))
            {
                return cached;
            }

            if (!IsFontInstalled(id))
            {
                return null;
            }

            Font osFont = TryCreateVerifiedOsFont(id, 16);
            FontCache[id] = osFont;
            return osFont;
        }

        private static Font GetSafeFallbackFont()
        {
            if (_safeFallbackFont != null)
            {
                return _safeFallbackFont;
            }

            for (int i = 0; i < SafeFallbackFamilies.Length; i++)
            {
                Font candidate = TryCreateVerifiedOsFont(SafeFallbackFamilies[i], 24);
                if (candidate != null)
                {
                    _safeFallbackFont = candidate;
                    return _safeFallbackFont;
                }
            }

            _safeFallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            return _safeFallbackFont;
        }

        /// <summary>
        /// Unity 6에서 실제 글리프가 생성되는 유효한 OS 동적 폰트인지 검증 후 반환합니다.
        /// </summary>
        private static Font TryCreateVerifiedOsFont(string fontName, int baseSize)
        {
            try
            {
                Font font = Font.CreateDynamicFontFromOSFont(fontName, baseSize);
                if (font == null)
                {
                    return null;
                }

                font.RequestCharactersInTexture("A0", baseSize);
                if (font.GetCharacterInfo('A', out _, baseSize) || font.GetCharacterInfo('0', out _, baseSize))
                {
                    return font;
                }

                UnityEngine.Object.Destroy(font);
                return null;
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
