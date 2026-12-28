using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Win32;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace BetterAdofai.Core
{
    /// <summary>
    /// 모드 폴더 내장 기본 폰트(카페24 써라운드, 메이플스토리 Bold) 및
    /// OS 시스템·사용자 설치 폰트의 지연 로드와 IMGUI(Font)/UGUI(TMP_FontAsset) 캐싱을 관리합니다.
    /// </summary>
    public static class FontManager
    {
        public const string DefaultFontId = "Default";
        public const string MaplestoryFontId = "Bundled:MaplestoryBold";
        private const string WindowsFontsRegistryPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";

        private sealed class BundledFontSpec
        {
            public readonly string Id;
            public readonly string FileName;
            public readonly string UnityName;
            public readonly string LocKey;
            public readonly string[] Aliases;
            public string ResolvedPath;
            public Font LoadedFont;
            public TMP_FontAsset LoadedTmp;

            public BundledFontSpec(string id, string fileName, string unityName, string locKey, params string[] aliases)
            {
                Id = id;
                FileName = fileName;
                UnityName = unityName;
                LocKey = locKey;
                Aliases = aliases;
            }
        }

        private static readonly BundledFontSpec[] BundledSpecs =
        {
            new BundledFontSpec(
                DefaultFontId,
                "Cafe24Ssurround-v2.0.ttf",
                "Cafe24 Ssurround",
                "font.default",
                "GameFont",
                "Cafe24 Ssurround",
                "Cafe24 Ssurround Bold",
                "카페24 써라운드"),
            new BundledFontSpec(
                MaplestoryFontId,
                "MaplestoryBold.ttf",
                "Maplestory Bold",
                "font.bundled.maplestory",
                "Maplestory",
                "Maplestory Bold",
                "Maplestory OTF",
                "Maplestory OTF Bold",
                "메이플스토리",
                "메이플스토리 Bold")
        };

        public static readonly string[] BundledFontIds = { DefaultFontId, MaplestoryFontId };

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

        // 사용자 설치 폰트(HKCU / LocalAppData) 이름 -> .ttf/.otf 파일 경로
        private static readonly Dictionary<string, string> UserFontFiles =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Windows GDI 세션 폰트(산돌구름 등 AddFontResource 계열) 및 한글 표시명 매핑
        private static readonly HashSet<string> GdiSessionFontSet =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> GdiKoreanNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly LinkedList<string> GdiPreviewLru = new LinkedList<string>();

        private static readonly Dictionary<string, LinkedListNode<string>> GdiPreviewNodes =
            new Dictionary<string, LinkedListNode<string>>(StringComparer.OrdinalIgnoreCase);

        private const int MaxCachedGdiPreviews = 64;
        private const int MaxGdiPreviewLoadsPerFrame = 2;

        private static TMP_FontAsset _fallbackTmpFont;
        private static Font _safeFallbackFont;

        private static string[] _installedFonts = new string[0];
        private static HashSet<string> _osFontSet;
        private static bool _userFontsIndexed;
        private static string _activeFontId = DefaultFontId;
        private static int _lastGdiPreviewFrame = -1;
        private static int _gdiPreviewLoadsThisFrame;

        private static MethodInfo _tryGetSystemFontRefMethod;
        private static Type _fontReferenceType;
        private static bool _systemFontRefResolved;

        public static bool HasLoadedInstalledFonts { get; private set; }

        public static void Initialize(string modPath)
        {
            WindowsGdiFontLoader.Initialize();

            if (string.IsNullOrEmpty(modPath))
            {
                return;
            }

            for (int i = 0; i < BundledSpecs.Length; i++)
            {
                BundledFontSpec spec = BundledSpecs[i];
                string path = Path.Combine(modPath, "Font", spec.FileName);
                if (File.Exists(path))
                {
                    spec.ResolvedPath = path;
                }
                else
                {
                    Main.ModEntry?.Logger.Warning($"[FontManager] 내장 폰트 파일을 찾을 수 없습니다: {path}");
                }
            }

            GetBundledDefaultFont();
        }

        public static string NormalizeFontId(string fontId)
        {
            if (string.IsNullOrWhiteSpace(fontId))
            {
                return DefaultFontId;
            }

            string trimmed = fontId.Trim();
            BundledFontSpec bundled = FindBundledSpec(trimmed);
            if (bundled != null)
            {
                return bundled.Id;
            }

            return trimmed;
        }

        public static bool IsBundledFont(string fontId)
        {
            return FindBundledSpecById(NormalizeFontId(fontId)) != null;
        }

        public static bool MatchesBundledSearch(string bundledId, string query)
        {
            if (string.IsNullOrEmpty(query))
            {
                return true;
            }

            BundledFontSpec spec = FindBundledSpecById(bundledId);
            if (spec == null)
            {
                return false;
            }

            string displayName = Loc.T(spec.LocKey);
            if (ContainsIgnoreCase(displayName, query) ||
                ContainsIgnoreCase(spec.UnityName, query) ||
                ContainsIgnoreCase("default", query) ||
                ContainsIgnoreCase("기본", query))
            {
                return true;
            }

            for (int i = 0; i < spec.Aliases.Length; i++)
            {
                if (ContainsIgnoreCase(spec.Aliases[i], query))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsIgnoreCase(string text, string query)
        {
            return !string.IsNullOrEmpty(text) &&
                   text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static BundledFontSpec FindBundledSpecById(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int i = 0; i < BundledSpecs.Length; i++)
            {
                if (string.Equals(BundledSpecs[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return BundledSpecs[i];
                }
            }

            return null;
        }

        private static BundledFontSpec FindBundledSpec(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            for (int i = 0; i < BundledSpecs.Length; i++)
            {
                BundledFontSpec spec = BundledSpecs[i];
                if (string.Equals(spec.Id, name, StringComparison.OrdinalIgnoreCase))
                {
                    return spec;
                }

                for (int j = 0; j < spec.Aliases.Length; j++)
                {
                    if (string.Equals(spec.Aliases[j], name, StringComparison.OrdinalIgnoreCase))
                    {
                        return spec;
                    }
                }
            }

            return null;
        }

        private static bool IsBundledAlias(string name)
        {
            return FindBundledSpec(name) != null;
        }

        public static string GetDisplayName(string fontId)
        {
            string id = NormalizeFontId(fontId);
            BundledFontSpec bundled = FindBundledSpecById(id);
            if (bundled != null)
            {
                return Loc.T(bundled.LocKey);
            }

            if (string.Equals(Loc.CurrentCode, "ko", StringComparison.OrdinalIgnoreCase) &&
                GdiKoreanNames.TryGetValue(id, out string koName) &&
                !string.IsNullOrEmpty(koName))
            {
                return koName;
            }

            return id;
        }

        public static string[] GetInstalledFontNames()
        {
            return _installedFonts;
        }

        /// <summary>
        /// 사용자가 "설치된 폰트 불러오기"를 눌렀을 때 시스템(HKLM) + 사용자 설치(HKCU) +
        /// Windows GDI 세션 폰트(산돌구름 등 AddFontResource 계열) 목록을 스캔합니다.
        /// </summary>
        public static void RefreshInstalledFonts()
        {
            FontEngine.InitializeFontEngine();
            ClearFailedFontCaches();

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

            var osFiltered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var combinedList = new List<string>(allValid.Count + 64);

            foreach (string name in allValid)
            {
                if (IsBundledAlias(name) ||
                    HasBrokenStyleSuffix(name) ||
                    IsRedundantWeightVariant(name, allValid) ||
                    !CanTextCoreLoadRegularStyle(name))
                {
                    continue;
                }

                if (osFiltered.Add(name))
                {
                    combinedList.Add(name);
                }
            }

            _osFontSet = osFiltered;

            IndexUserFontFiles(force: true);
            foreach (string userFontName in UserFontFiles.Keys)
            {
                if (!osFiltered.Contains(userFontName))
                {
                    combinedList.Add(userFontName);
                }
            }

            GdiSessionFontSet.Clear();
            GdiKoreanNames.Clear();
            List<GdiFontInfo> gdiFamilies = WindowsGdiFontLoader.EnumerateFamilies();
            for (int i = 0; i < gdiFamilies.Count; i++)
            {
                GdiFontInfo info = gdiFamilies[i];
                string name = info.Name;
                if (string.IsNullOrEmpty(name) || IsBundledAlias(name))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(info.EnglishName) && IsBundledAlias(info.EnglishName))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(info.KoreanName) && IsBundledAlias(info.KoreanName))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(info.KoreanName) &&
                    !string.Equals(info.KoreanName, name, StringComparison.OrdinalIgnoreCase))
                {
                    GdiKoreanNames[name] = info.KoreanName;
                }

                bool alreadyKnown =
                    osFiltered.Contains(name) ||
                    UserFontFiles.ContainsKey(name) ||
                    (!string.IsNullOrEmpty(info.EnglishName) &&
                        (osFiltered.Contains(info.EnglishName) || UserFontFiles.ContainsKey(info.EnglishName)));

                if (alreadyKnown)
                {
                    continue;
                }

                if (GdiSessionFontSet.Add(name))
                {
                    combinedList.Add(name);
                }
            }

            combinedList.Sort((a, b) => string.Compare(GetDisplayName(a), GetDisplayName(b), StringComparison.OrdinalIgnoreCase));
            _installedFonts = combinedList.ToArray();
            _lastGdiPreviewFrame = -1;
            _gdiPreviewLoadsThisFrame = 0;
            HasLoadedInstalledFonts = true;
        }

        private static void ClearFailedFontCaches()
        {
            var deadFonts = new List<string>();
            foreach (var pair in FontCache)
            {
                if (pair.Value == null)
                {
                    deadFonts.Add(pair.Key);
                }
            }
            for (int i = 0; i < deadFonts.Count; i++)
            {
                FontCache.Remove(deadFonts[i]);
            }

            var deadTmp = new List<string>();
            foreach (var pair in TmpFontCache)
            {
                if (pair.Value == null)
                {
                    deadTmp.Add(pair.Key);
                }
            }
            for (int i = 0; i < deadTmp.Count; i++)
            {
                TmpFontCache.Remove(deadTmp[i]);
            }
        }

        /// <summary>
        /// 모드 내장 기본 폰트(카페24 써라운드)를 디스크에서 직접 로드한 UnityEngine.Font (Unity 6 IMGUI용).
        /// </summary>
        public static Font GetBundledDefaultFont()
        {
            return GetBundledFont(DefaultFontId);
        }

        /// <summary>
        /// 지정한 내장 폰트 ID의 UnityEngine.Font를 지연 로드해 반환합니다.
        /// </summary>
        public static Font GetBundledFont(string bundledId)
        {
            BundledFontSpec spec = FindBundledSpecById(bundledId);
            if (spec == null)
            {
                return null;
            }

            if (spec.LoadedFont != null)
            {
                return spec.LoadedFont;
            }

            return spec.LoadedFont = TryLoadFontFromPath(spec.ResolvedPath, spec.UnityName);
        }

        /// <summary>
        /// IMGUI(설정창)용 UnityEngine.Font를 반환합니다.
        /// </summary>
        public static Font GetFont(string fontId, int baseSize = 16)
        {
            string id = NormalizeFontId(fontId);
            _activeFontId = id;

            if (FindBundledSpecById(id) != null)
            {
                return GetBundledFont(id) ?? GetBundledDefaultFont() ?? GetSafeFallbackFont();
            }

            Font resolved = GetOrLoadCustomFont(id, baseSize);
            if (resolved != null)
            {
                return resolved;
            }

            return GetBundledDefaultFont() ?? GetSafeFallbackFont();
        }

        /// <summary>
        /// 폰트 목록 미리보기용 UnityEngine.Font를 반환합니다.
        /// GDI 세션 폰트는 프레임당 2개씩 점진 로드하며 LRU 캐시로 메모리·임시 파일 사용량을 제한합니다.
        /// </summary>
        public static Font GetPreviewFont(string fontId)
        {
            string id = NormalizeFontId(fontId);

            if (FindBundledSpecById(id) != null)
            {
                return GetBundledFont(id) ?? GetBundledDefaultFont() ?? GetSafeFallbackFont();
            }

            if (FontCache.TryGetValue(id, out Font cached))
            {
                TouchGdiPreviewLru(id);
                return cached;
            }

            if (GdiSessionFontSet.Contains(id))
            {
                // Layout 패스에서만 신규 로드해 동일 프레임 내 Layout/Repaint 간 폰트 일관성을 유지합니다.
                if (Event.current != null && Event.current.type != EventType.Layout)
                {
                    return null;
                }

                int frame = Time.frameCount;
                if (frame != _lastGdiPreviewFrame)
                {
                    _lastGdiPreviewFrame = frame;
                    _gdiPreviewLoadsThisFrame = 0;
                }

                if (_gdiPreviewLoadsThisFrame >= MaxGdiPreviewLoadsPerFrame)
                {
                    return null;
                }

                _gdiPreviewLoadsThisFrame++;

                Font loaded = GetOrLoadCustomFont(id, 16);
                if (loaded != null)
                {
                    TrackGdiPreviewLru(id);
                    EvictGdiPreviewsIfNeeded();
                }
                return loaded;
            }

            return GetOrLoadCustomFont(id, 16);
        }

        private static void TouchGdiPreviewLru(string id)
        {
            if (GdiPreviewNodes.TryGetValue(id, out LinkedListNode<string> node) && node.List == GdiPreviewLru)
            {
                if (node != GdiPreviewLru.First)
                {
                    GdiPreviewLru.Remove(node);
                    GdiPreviewLru.AddFirst(node);
                }
            }
        }

        private static void TrackGdiPreviewLru(string id)
        {
            if (GdiPreviewNodes.TryGetValue(id, out LinkedListNode<string> existing))
            {
                TouchGdiPreviewLru(id);
                return;
            }

            LinkedListNode<string> node = GdiPreviewLru.AddFirst(id);
            GdiPreviewNodes[id] = node;
        }

        private static void EvictGdiPreviewsIfNeeded()
        {
            LinkedListNode<string> cursor = GdiPreviewLru.Last;
            while (GdiPreviewLru.Count > MaxCachedGdiPreviews && cursor != null)
            {
                LinkedListNode<string> prev = cursor.Previous;
                string evictId = cursor.Value;

                bool inUse =
                    string.Equals(evictId, _activeFontId, StringComparison.OrdinalIgnoreCase) ||
                    (TmpFontCache.TryGetValue(evictId, out TMP_FontAsset tmp) && tmp != null);

                if (!inUse)
                {
                    GdiPreviewLru.Remove(cursor);
                    GdiPreviewNodes.Remove(evictId);

                    if (FontCache.TryGetValue(evictId, out Font oldFont))
                    {
                        FontCache.Remove(evictId);
                        if (oldFont != null)
                        {
                            UnityEngine.Object.Destroy(oldFont);
                        }
                    }

                    WindowsGdiFontLoader.ReleaseTempFile(evictId);
                }

                cursor = prev;
            }
        }

        private static Font GetOrLoadCustomFont(string id, int baseSize)
        {
            if (FontCache.TryGetValue(id, out Font cached))
            {
                return cached;
            }

            Font loaded = null;

            if (IsKnownOsFont(id))
            {
                loaded = TryCreateOsFont(id, baseSize);
            }
            else if (TryGetUserFontPath(id, out string userPath))
            {
                loaded = TryLoadFontFromPath(userPath, id);
            }
            else if (GdiSessionFontSet.Contains(id))
            {
                string gdiPath = WindowsGdiFontLoader.MaterializeToTempFile(id);
                if (!string.IsNullOrEmpty(gdiPath))
                {
                    loaded = TryLoadFontFromPath(gdiPath, id);
                }
            }
            else if (!HasLoadedInstalledFonts)
            {
                // 전체 목록 스캔 전에도 저장된 OS 폰트 또는 GDI 세션 폰트 1개만 빠르게 로드합니다.
                if (CanTextCoreLoadRegularStyle(id))
                {
                    loaded = TryCreateOsFont(id, baseSize);
                }

                if (loaded == null)
                {
                    string gdiPath = WindowsGdiFontLoader.MaterializeToTempFile(id);
                    if (!string.IsNullOrEmpty(gdiPath))
                    {
                        loaded = TryLoadFontFromPath(gdiPath, id);
                    }
                }
            }

            FontCache[id] = loaded;
            return loaded;
        }

        /// <summary>
        /// 인게임 UGUI(TextMeshProUGUI)용 TMP_FontAsset을 반환합니다.
        /// </summary>
        public static TMP_FontAsset GetTmpFont(string fontId)
        {
            string id = NormalizeFontId(fontId);

            if (FindBundledSpecById(id) != null)
            {
                TMP_FontAsset bundledTmp = GetBundledTmpFont(id);
                if (bundledTmp != null)
                {
                    return bundledTmp;
                }
            }
            else
            {
                if (TmpFontCache.TryGetValue(id, out TMP_FontAsset cached))
                {
                    if (cached != null)
                    {
                        return cached;
                    }
                }
                else
                {
                    TMP_FontAsset created = null;
                    if (IsKnownOsFont(id))
                    {
                        created = TryCreateOsTmpFont(id);
                    }
                    else if (TryGetUserFontPath(id, out string userPath))
                    {
                        created = TryCreateFileTmpFont(GetOrLoadCustomFont(id, 16), userPath);
                    }
                    else if (GdiSessionFontSet.Contains(id))
                    {
                        string gdiPath = WindowsGdiFontLoader.MaterializeToTempFile(id);
                        if (!string.IsNullOrEmpty(gdiPath))
                        {
                            created = TryCreateFileTmpFont(GetOrLoadCustomFont(id, 16), gdiPath);
                        }
                    }
                    else if (!HasLoadedInstalledFonts)
                    {
                        if (CanTextCoreLoadRegularStyle(id))
                        {
                            created = TryCreateOsTmpFont(id);
                        }

                        if (created == null)
                        {
                            string gdiPath = WindowsGdiFontLoader.MaterializeToTempFile(id);
                            if (!string.IsNullOrEmpty(gdiPath))
                            {
                                created = TryCreateFileTmpFont(GetOrLoadCustomFont(id, 16), gdiPath);
                            }
                        }
                    }

                    TmpFontCache[id] = created;
                    if (created != null)
                    {
                        return created;
                    }
                }
            }

            return GetBundledTmpFont(DefaultFontId) ?? GetFallbackTmpFont() ?? TMP_Settings.defaultFontAsset;
        }

        private static bool IsKnownOsFont(string id)
        {
            return _osFontSet != null && _osFontSet.Contains(id);
        }

        private static bool TryGetUserFontPath(string fontName, out string path)
        {
            if (!_userFontsIndexed)
            {
                IndexUserFontFiles(force: false);
            }

            return UserFontFiles.TryGetValue(fontName, out path) && !string.IsNullOrEmpty(path) && File.Exists(path);
        }

        /// <summary>
        /// Windows 사용자 설치 폰트(HKCU\...\Fonts 및 %LOCALAPPDATA%\Microsoft\Windows\Fonts)를 인덱싱합니다.
        /// Unity의 GetOSInstalledFontNames()가 놓치는 사용자 설치 .ttf/.otf 폰트를 지원합니다.
        /// </summary>
        private static void IndexUserFontFiles(bool force)
        {
            if (_userFontsIndexed && !force)
            {
                return;
            }

            _userFontsIndexed = true;
            UserFontFiles.Clear();

            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return;
            }

            string localFontsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft",
                "Windows",
                "Fonts");

            var rawEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(WindowsFontsRegistryPath, false))
                {
                    if (key != null)
                    {
                        string[] valueNames = key.GetValueNames();
                        for (int i = 0; i < valueNames.Length; i++)
                        {
                            string rawName = valueNames[i];
                            string rawData = key.GetValue(rawName) as string;
                            if (string.IsNullOrWhiteSpace(rawName) || string.IsNullOrWhiteSpace(rawData))
                            {
                                continue;
                            }

                            string fullPath = Path.IsPathRooted(rawData)
                                ? rawData
                                : Path.Combine(localFontsDir, rawData);

                            if (!IsSupportedFontFile(fullPath) || !File.Exists(fullPath))
                            {
                                continue;
                            }

                            string cleanName = CleanRegistryFontName(rawName);
                            if (!string.IsNullOrEmpty(cleanName) && !rawEntries.ContainsKey(cleanName))
                            {
                                rawEntries[cleanName] = fullPath;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Registry unavailable; fall back to folder scan below.
            }

            if (rawEntries.Count == 0 && Directory.Exists(localFontsDir))
            {
                try
                {
                    string[] files = Directory.GetFiles(localFontsDir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        string file = files[i];
                        if (!IsSupportedFontFile(file))
                        {
                            continue;
                        }

                        string name = Path.GetFileNameWithoutExtension(file).Replace('_', ' ').Trim();
                        if (!string.IsNullOrEmpty(name) && !rawEntries.ContainsKey(name))
                        {
                            rawEntries[name] = file;
                        }
                    }
                }
                catch
                {
                    // Ignore inaccessible local font folder.
                }
            }

            var allNames = new HashSet<string>(rawEntries.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var pair in rawEntries)
            {
                string name = pair.Key;
                if (IsBundledAlias(name) ||
                    HasBrokenStyleSuffix(name) ||
                    IsRedundantWeightVariant(name, allNames))
                {
                    continue;
                }

                UserFontFiles[name] = pair.Value;
            }
        }

        private static bool IsSupportedFontFile(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".ttf", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".otf", StringComparison.OrdinalIgnoreCase);
        }

        private static string CleanRegistryFontName(string rawName)
        {
            string name = rawName.Trim();
            int paren = name.LastIndexOf('(');
            if (paren > 0 && name.EndsWith(")", StringComparison.Ordinal))
            {
                name = name.Substring(0, paren).TrimEnd();
            }

            if (name.EndsWith(" Regular", StringComparison.OrdinalIgnoreCase) && name.Length > 8)
            {
                name = name.Substring(0, name.Length - 8).TrimEnd();
            }

            return name;
        }

        private static Font TryLoadFontFromPath(string path, string fontName)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                // 경로에 디렉터리가 포함되면 Unity 내부의 Internal_CreateFontFromPath가 호출되어 TTF/OTF를 직접 읽습니다.
                // Unity 6 TextCore가 빈 font.name으로 FontAsset 해시가 충돌하지 않도록 고유한 이름을 부여합니다.
                return new Font(path)
                {
                    name = string.IsNullOrEmpty(fontName) ? Path.GetFileNameWithoutExtension(path) : fontName,
                    hideFlags = HideFlags.DontSave
                };
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[FontManager] 폰트 파일 로드 실패 ({Path.GetFileName(path)}): {ex.Message}");
                return null;
            }
        }

        private static TMP_FontAsset GetBundledTmpFont(string bundledId)
        {
            BundledFontSpec spec = FindBundledSpecById(bundledId);
            if (spec == null)
            {
                return null;
            }

            if (spec.LoadedTmp != null)
            {
                return spec.LoadedTmp;
            }

            spec.LoadedTmp = TryCreateFileTmpFont(GetBundledFont(spec.Id), spec.ResolvedPath);
            return spec.LoadedTmp;
        }

        private static TMP_FontAsset TryCreateFileTmpFont(Font sourceFont, string filePath)
        {
            FontEngine.InitializeFontEngine();
            TMP_FontAsset asset = null;

            if (sourceFont != null)
            {
                try
                {
                    asset = TMP_FontAsset.CreateFontAsset(
                        sourceFont,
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

            if (asset == null && !string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                try
                {
                    asset = TMP_FontAsset.CreateFontAsset(
                        filePath,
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

            if (asset != null)
            {
                ProtectTmpAsset(asset);
                AttachFallbackTmpFont(asset);
            }

            return asset;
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
