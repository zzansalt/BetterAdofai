using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;

namespace BetterAdofai.Core
{
    /// <summary>
    /// 모드 내장 기본 폰트(카페24 써라운드), 게임 폰트, OS 설치 폰트의 조회 및 캐싱을 관리합니다.
    /// </summary>
    public static class FontManager
    {
        public const string DefaultFontId = "Default";
        public const string GameFontId = "GameFont";
        private const string BundledFontFileName = "Cafe24Ssurround-v2.0.ttf";
        private const uint FR_PRIVATE = 0x10;

        private static readonly Dictionary<string, Font> FontCache =
            new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);

        private static string _bundledFontPath;
        private static Font _bundledFont;
        private static bool _loggedGameFont;
        private static string[] _installedFonts;
        private static HashSet<string> _installedFontSet;

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int AddFontResourceExW(string lpszFilename, uint fl, IntPtr pdv);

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
            TryAddFontToProcess(path);
            LoadBundledFont();
        }

        public static string NormalizeFontId(string fontId)
        {
            if (string.IsNullOrWhiteSpace(fontId) ||
                string.Equals(fontId, DefaultFontId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fontId, "Cafe24 Ssurround", StringComparison.OrdinalIgnoreCase))
            {
                return DefaultFontId;
            }

            if (string.Equals(fontId, GameFontId, StringComparison.OrdinalIgnoreCase))
            {
                return GameFontId;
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

            if (id == GameFontId)
            {
                return Loc.T("font.game");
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
            var uniqueSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var uniqueList = new List<string>(rawNames.Length);

            for (int i = 0; i < rawNames.Length; i++)
            {
                string trimmed = rawNames[i]?.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    continue;
                }

                if (uniqueSet.Add(trimmed))
                {
                    uniqueList.Add(trimmed);
                }
            }

            uniqueList.Sort(StringComparer.OrdinalIgnoreCase);
            _installedFonts = uniqueList.ToArray();
            _installedFontSet = uniqueSet;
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

            LoadBundledFont();
            return _bundledFont;
        }

        public static Font GetGameFont()
        {
            Font resolved = null;

            try
            {
                FontData data = RDString.GetFontDataForLanguage(RDString.language);
                resolved = ExtractSourceFont(data.fontTMP) ?? data.font;
            }
            catch
            {
                // Ignore if called before RDString is initialized.
            }

            if (resolved == null && GUI.skin != null)
            {
                resolved = GUI.skin.font;
            }

            if (resolved != null && !_loggedGameFont)
            {
                _loggedGameFont = true;
                Main.ModEntry?.Logger.Log($"[FontManager] GameFont resolved: {resolved.name}");
            }

            return resolved;
        }

        private static Font ExtractSourceFont(TMP_FontAsset tmpFont)
        {
            if (tmpFont == null)
            {
                return null;
            }

            if (tmpFont.sourceFontFile != null)
            {
                return tmpFont.sourceFontFile;
            }

            if (tmpFont.fallbackFontAssetTable != null)
            {
                for (int i = 0; i < tmpFont.fallbackFontAssetTable.Count; i++)
                {
                    TMP_FontAsset fb = tmpFont.fallbackFontAssetTable[i];
                    if (fb != null && fb.sourceFontFile != null)
                    {
                        return fb.sourceFontFile;
                    }
                }
            }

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
            else if (id == GameFontId)
            {
                Font gameFont = GetGameFont();
                if (gameFont != null)
                {
                    return gameFont;
                }
            }
            else
            {
                if (FontCache.TryGetValue(id, out Font cached) && cached != null)
                {
                    return cached;
                }

                if (IsFontInstalled(id))
                {
                    try
                    {
                        // Unity 6 IMGUI에서는 단일 OS 폰트 오버로드만 안정적으로 동작합니다.
                        Font osFont = Font.CreateDynamicFontFromOSFont(id, baseSize);
                        if (osFont != null)
                        {
                            FontCache[id] = osFont;
                            return osFont;
                        }
                    }
                    catch
                    {
                        // Fall through to bundled / game font.
                    }
                }
            }

            return GetBundledDefaultFont() ?? GetGameFont() ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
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

            if (id == GameFontId)
            {
                return GetGameFont();
            }

            if (FontCache.TryGetValue(id, out Font cached))
            {
                return cached;
            }

            if (!IsFontInstalled(id))
            {
                return null;
            }

            try
            {
                Font osFont = Font.CreateDynamicFontFromOSFont(id, 14);
                FontCache[id] = osFont;
                return osFont;
            }
            catch
            {
                FontCache[id] = null;
                return null;
            }
        }

        private static void LoadBundledFont()
        {
            if (_bundledFont != null || string.IsNullOrEmpty(_bundledFontPath) || !File.Exists(_bundledFontPath))
            {
                return;
            }

            try
            {
                _bundledFont = new Font(_bundledFontPath);
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 번들 폰트 로드 실패: {ex.Message}");
            }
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
            catch
            {
                // Non-fatal; Unity new Font(path) still loads the file directly.
            }
        }
    }
}
