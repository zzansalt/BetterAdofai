using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace BetterAdofai.Core
{
    /// <summary>
    /// 모드 폴더 내장 기본 폰트(Font/Cafe24Ssurround-v2.0.ttf) 직접 파일 로드 및
    /// IMGUI(Font) / UGUI(TMP_FontAsset) 캐싱을 관리합니다.
    /// </summary>
    public static class FontManager
    {
        public const string DefaultFontId = "Default";
        private const string BundledFontFileName = "Cafe24Ssurround-v2.0.ttf";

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

        private static readonly Dictionary<string, TMP_FontAsset> TmpFontCache =
            new Dictionary<string, TMP_FontAsset>(StringComparer.OrdinalIgnoreCase);

        private static string _bundledFontPath;
        private static Font _bundledFont;
        private static TMP_FontAsset _bundledTmpFont;
        private static TMP_FontAsset _fallbackTmpFont;
        private static Font _safeFallbackFont;
        private static string[] _installedFonts;
        private static HashSet<string> _installedFontSet;

        private static MethodInfo _tryGetSystemFontRefMethod;
        private static Type _fontReferenceType;
        private static bool _systemFontRefResolved;

        public static void Initialize(string modPath)
        {
            if (string.IsNullOrEmpty(modPath))
            {
                return;
            }

            string path = Path.Combine(modPath, "Font", BundledFontFileName);
            if (File.Exists(path))
            {
                _bundledFontPath = path;
                GetBundledDefaultFont();
            }
            else
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 내장 폰트 파일을 찾을 수 없습니다: {path}");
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
            FontEngine.InitializeFontEngine();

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

                if (!CanTextCoreLoadRegularStyle(name))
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

        /// <summary>
        /// Font/Cafe24Ssurround-v2.0.ttf 파일을 디스크에서 직접 로드한 UnityEngine.Font (Unity 6 IMGUI용).
        /// </summary>
        public static Font GetBundledDefaultFont()
        {
            if (_bundledFont != null)
            {
                return _bundledFont;
            }

            if (string.IsNullOrEmpty(_bundledFontPath) || !File.Exists(_bundledFontPath))
            {
                return null;
            }

            try
            {
                // 경로에 디렉터리가 포함되면 Unity 내부의 Internal_CreateFontFromPath가 호출되어 TTF 파일을 직접 읽습니다.
                _bundledFont = new Font(_bundledFontPath)
                {
                    hideFlags = HideFlags.DontSave
                };
                return _bundledFont;
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 내장 폰트 파일 로드 실패: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// IMGUI(설정창)용 UnityEngine.Font를 반환합니다.
        /// </summary>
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

            return GetBundledDefaultFont() ?? GetSafeFallbackFont();
        }

        /// <summary>
        /// 폰트 목록 미리보기용 UnityEngine.Font를 반환합니다.
        /// </summary>
        public static Font GetPreviewFont(string fontId)
        {
            string id = NormalizeFontId(fontId);

            if (id == DefaultFontId)
            {
                return GetBundledDefaultFont() ?? GetSafeFallbackFont();
            }

            if (FontCache.TryGetValue(id, out Font cached) && cached != null)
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

        /// <summary>
        /// 인게임 UGUI(TextMeshProUGUI)용 TMP_FontAsset을 반환합니다.
        /// 내장 카페24 써라운드 TTF 파일을 OS 설치 없이 디스크에서 직접 로드합니다.
        /// </summary>
        public static TMP_FontAsset GetTmpFont(string fontId)
        {
            string id = NormalizeFontId(fontId);

            if (id == DefaultFontId)
            {
                TMP_FontAsset bundledTmp = GetBundledTmpFont();
                if (bundledTmp != null)
                {
                    return bundledTmp;
                }
            }
            else if (IsFontInstalled(id))
            {
                if (TmpFontCache.TryGetValue(id, out TMP_FontAsset cached) && cached != null)
                {
                    return cached;
                }

                TMP_FontAsset osTmp = TryCreateOsTmpFont(id);
                if (osTmp != null)
                {
                    TmpFontCache[id] = osTmp;
                    return osTmp;
                }
            }

            return GetBundledTmpFont() ?? GetFallbackTmpFont() ?? TMP_Settings.defaultFontAsset;
        }

        private static TMP_FontAsset GetBundledTmpFont()
        {
            if (_bundledTmpFont != null)
            {
                return _bundledTmpFont;
            }

            FontEngine.InitializeFontEngine();

            Font bundledFont = GetBundledDefaultFont();
            if (bundledFont != null)
            {
                try
                {
                    _bundledTmpFont = TMP_FontAsset.CreateFontAsset(
                        bundledFont,
                        90,
                        9,
                        GlyphRenderMode.SDFAA,
                        1024,
                        1024,
                        AtlasPopulationMode.Dynamic,
                        true);
                }
                catch (Exception ex)
                {
                    Main.ModEntry?.Logger.Warning($"[FontManager] TMP Font 기반 에셋 생성 실패: {ex.Message}");
                }
            }

            if (_bundledTmpFont == null && !string.IsNullOrEmpty(_bundledFontPath) && File.Exists(_bundledFontPath))
            {
                try
                {
                    _bundledTmpFont = TMP_FontAsset.CreateFontAsset(
                        _bundledFontPath,
                        0,
                        90,
                        9,
                        GlyphRenderMode.SDFAA,
                        1024,
                        1024);
                }
                catch (Exception ex)
                {
                    Main.ModEntry?.Logger.Warning($"[FontManager] TMP 파일 경로 에셋 생성 실패: {ex.Message}");
                }
            }

            if (_bundledTmpFont != null)
            {
                ProtectTmpAsset(_bundledTmpFont);
                AttachFallbackTmpFont(_bundledTmpFont);
            }

            return _bundledTmpFont;
        }

        private static TMP_FontAsset TryCreateOsTmpFont(string familyName)
        {
            try
            {
                FontEngine.InitializeFontEngine();
                TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(familyName, "Regular", 90);
                if (asset == null)
                {
                    return null;
                }

                ProtectTmpAsset(asset);
                AttachFallbackTmpFont(asset);
                return asset;
            }
            catch
            {
                return null;
            }
        }

        private static TMP_FontAsset GetFallbackTmpFont()
        {
            if (_fallbackTmpFont != null)
            {
                return _fallbackTmpFont;
            }

            FontEngine.InitializeFontEngine();

            for (int i = 0; i < SafeFallbackFamilies.Length; i++)
            {
                string family = SafeFallbackFamilies[i];
                if (!CanTextCoreLoadRegularStyle(family))
                {
                    continue;
                }

                try
                {
                    TMP_FontAsset candidate = TMP_FontAsset.CreateFontAsset(family, "Regular", 90);
                    if (candidate != null)
                    {
                        ProtectTmpAsset(candidate);
                        _fallbackTmpFont = candidate;
                        return _fallbackTmpFont;
                    }
                }
                catch
                {
                    // Try next fallback family.
                }
            }

            return TMP_Settings.defaultFontAsset;
        }

        private static void AttachFallbackTmpFont(TMP_FontAsset target)
        {
            TMP_FontAsset fallback = GetFallbackTmpFont();
            if (fallback == null || fallback == target)
            {
                return;
            }

            if (target.fallbackFontAssetTable == null)
            {
                target.fallbackFontAssetTable = new List<TMP_FontAsset>();
            }

            if (!target.fallbackFontAssetTable.Contains(fallback))
            {
                target.fallbackFontAssetTable.Add(fallback);
            }
        }

        private static void ProtectTmpAsset(TMP_FontAsset asset)
        {
            asset.hideFlags = HideFlags.DontSave;
            if (asset.material != null)
            {
                asset.material.hideFlags = HideFlags.DontSave;
            }

            if (asset.atlasTextures != null)
            {
                for (int i = 0; i < asset.atlasTextures.Length; i++)
                {
                    if (asset.atlasTextures[i] != null)
                    {
                        asset.atlasTextures[i].hideFlags = HideFlags.DontSave;
                    }
                }
            }
        }

        /// <summary>
        /// IMGUI TextField 입력 시 Unity가 Font.HasCharacter(c)를 검사하므로,
        /// 파일 직접 로드 폰트처럼 HasCharacter가 false인 경우 동적 OS 폰트를 반환합니다.
        /// </summary>
        public static Font GetInputFieldFont(string fontId, int baseSize = 16)
        {
            Font font = GetFont(fontId, baseSize);
            if (font != null && font.dynamic && font.HasCharacter('A'))
            {
                return font;
            }

            return GetSafeFallbackFont();
        }

        private static Font GetSafeFallbackFont()
        {
            if (_safeFallbackFont != null)
            {
                return _safeFallbackFont;
            }

            for (int i = 0; i < SafeFallbackFamilies.Length; i++)
            {
                string family = SafeFallbackFamilies[i];
                if (CanTextCoreLoadRegularStyle(family))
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
                Font font = Font.CreateDynamicFontFromOSFont(fontName, baseSize);
                if (font != null)
                {
                    font.hideFlags = HideFlags.DontSave;
                }
                return font;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Unity 6 TextCore의 내부 FontEngine.TryGetSystemFontReference(familyName, "Regular", out _)를 호출해
        /// IMGUI 및 TMP에서 경고나 깨짐 없이 실제로 로드 가능한 OS 폰트만 통과시킵니다.
        /// </summary>
        private static bool CanTextCoreLoadRegularStyle(string familyName)
        {
            EnsureSystemFontReferenceResolver();
            if (_tryGetSystemFontRefMethod == null || _fontReferenceType == null)
            {
                return true;
            }

            try
            {
                object[] args = { familyName, "Regular", Activator.CreateInstance(_fontReferenceType) };
                object result = _tryGetSystemFontRefMethod.Invoke(null, args);
                return result is bool ok && ok;
            }
            catch
            {
                return true;
            }
        }

        private static void EnsureSystemFontReferenceResolver()
        {
            if (_systemFontRefResolved)
            {
                return;
            }

            _systemFontRefResolved = true;

            try
            {
                Assembly asm = typeof(FontEngine).Assembly;
                _fontReferenceType = asm.GetType("UnityEngine.TextCore.LowLevel.FontReference");
                if (_fontReferenceType != null)
                {
                    _tryGetSystemFontRefMethod = typeof(FontEngine).GetMethod(
                        "TryGetSystemFontReference",
                        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                        null,
                        new[] { typeof(string), typeof(string), _fontReferenceType.MakeByRefType() },
                        null);
                }
            }
            catch
            {
                _tryGetSystemFontRefMethod = null;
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
