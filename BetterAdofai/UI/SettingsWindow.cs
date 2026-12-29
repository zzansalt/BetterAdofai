using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;
using UnityModManagerNet;

namespace BetterAdofai.UI
{
    /// <summary>
    /// BetterAdofai UMM 설정 화면. 탭 + 어두운 섹션 칸 + 좌측(이름·설명)/우측(컨트롤) 구조.
    /// </summary>
    public sealed class SettingsWindow : IDisposable
    {
        private const string RepoUrl = "https://github.com/zzansalt/BetterAdofai";
        private const string ReleasesUrl = "https://github.com/zzansalt/BetterAdofai/releases/latest";
        private const string Cafe24FontsUrl = "https://fonts.cafe24.com";
        private const string MaplestoryFontUrl = "https://maplestory.nexon.com/Media/Font";
        private static readonly string[] TabKeys = { "tab.general", "tab.modules", "tab.info" };
        // ADOFAI 불과 얼음 세계관에서 따온 절제된 추천 강조 색 프리셋 (얼음 / 불꽃 / 민트 / 기본)
        private static readonly string[] AccentPresets = { "#58A6FF", "#F06449", "#4CC38A", "#7C8CFF" };

        private readonly SettingsTheme _theme = new SettingsTheme();
        private readonly ColorPickerPanel _colorPicker = new ColorPickerPanel();
        private readonly HashSet<string> _expandedModules = new HashSet<string>();
        private readonly List<string> _filteredFontIds = new List<string>(128);
        private readonly List<string> _filteredFontLabels = new List<string>(128);

        private int _tab;
        private string _fontSearch = string.Empty;
        private Vector2 _fontScrollPos;
        private int _fontVisibleStart;
        private int _fontVisibleEnd;
        private string _accentEdit;
        private bool _updateBannerDismissed;

        public SettingsTheme Theme => _theme;
        public ColorPickerPanel ColorPicker => _colorPicker;
        public Action<string> OnFontChanged { get; set; }
        public Action OnSettingsChanged { get; set; }

        public void Draw(UnityModManager.ModEntry modEntry, GeneralSettings general, ModuleManager modules, bool isModActive)
        {
            _theme.EnsureReady(general.AccentHex, general.FontName, general.FontSize);

            GUILayout.BeginHorizontal(_theme.TabBar);
            for (int i = 0; i < TabKeys.Length; i++)
            {
                if (GUILayout.Button(Loc.T(TabKeys[i]), _tab == i ? _theme.TabOn : _theme.TabOff))
                {
                    _tab = i;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!_updateBannerDismissed && UpdateChecker.Status == UpdateStatus.UpdateAvailable)
            {
                DrawUpdateBanner(modEntry);
            }

            if (!isModActive)
            {
                GUILayout.BeginVertical(_theme.Section);
                GUILayout.Label(Loc.T("common.mod_disabled"), _theme.RowDesc);
                GUILayout.EndVertical();
                return;
            }

            switch (_tab)
            {
                case 0:
                    DrawGeneralTab(general);
                    break;
                case 1:
                    DrawModulesTab(modules);
                    break;
                default:
                    DrawInfoTab(modEntry);
                    break;
            }
        }

        public void BeginRow(string name, string desc = null, string badge = null, bool dimmed = false)
        {
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical();
            GUIStyle nameStyle = dimmed ? _theme.RowNameDim : _theme.RowName;
            if (!string.IsNullOrEmpty(badge))
            {
                GUILayout.BeginHorizontal();
                var nameContent = new GUIContent(name);
                var badgeContent = new GUIContent(badge);
                Vector2 nameSize = nameStyle.CalcSize(nameContent);
                Vector2 badgeSize = _theme.BetaBadge.CalcSize(badgeContent);
                float badgeW = Mathf.Ceil(badgeSize.x) + 4f;
                float badgeH = Mathf.Ceil(badgeSize.y);
                float slotH = Mathf.Max(Mathf.Ceil(nameSize.y), badgeH);

                GUILayout.Label(nameContent, nameStyle, GUILayout.ExpandWidth(false));
                Rect nameRect = GUILayoutUtility.GetLastRect();
                Rect badgeSlot = GUILayoutUtility.GetRect(
                    badgeW + 6f,
                    slotH,
                    GUILayout.Width(badgeW + 6f),
                    GUILayout.Height(slotH));
                if (Event.current != null && Event.current.type == EventType.Repaint)
                {
                    Rect badgeRect = new Rect(
                        Mathf.Round(badgeSlot.x + 6f),
                        Mathf.Round(nameRect.y + (nameRect.height - badgeH) * 0.5f),
                        badgeW,
                        badgeH);
                    _theme.BetaBadge.Draw(badgeRect, badgeContent, false, false, false, false);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label(name, nameStyle);
            }
            if (!string.IsNullOrEmpty(desc))
            {
                GUILayout.Label(desc, _theme.RowDesc);
            }
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
        }

        public void EndRow()
        {
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }

        public bool Pill(bool value)
        {
            if (GUILayout.Button(value ? Loc.T("common.on") : Loc.T("common.off"), value ? _theme.PillOn : _theme.PillOff))
            {
                return !value;
            }

            return value;
        }

        public bool ToggleRow(string name, string desc, ref bool value)
        {
            BeginRow(name, desc);
            bool next = Pill(value);
            EndRow();

            if (next == value)
            {
                return false;
            }

            value = next;
            return true;
        }

        public bool ColorSwatch(Color color, float size = 20f, bool clickable = false)
        {
            float slotH = Mathf.Max(size, _theme.ControlRowHeight > 0f ? _theme.ControlRowHeight : 28f);
            Rect slot = GUILayoutUtility.GetRect(size, slotH, GUILayout.Width(size), GUILayout.Height(slotH));
            Rect rect = new Rect(
                slot.x,
                slot.y + (slot.height - size) * 0.5f,
                size,
                size);
            Color prev = GUI.color;
            GUI.color = color;
            if (_theme.SwatchTexture != null)
            {
                GUI.DrawTexture(rect, _theme.SwatchTexture, ScaleMode.StretchToFill);
            }
            GUI.color = prev;

            return clickable && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        private void DrawGeneralTab(GeneralSettings general)
        {
            // 언어 섹션
            GUILayout.BeginVertical(_theme.Section);
            BeginRow(Loc.T("general.language"), Loc.T("general.language_desc"));
            var locales = Loc.AvailableLocales;
            for (int i = 0; i < locales.Count; i++)
            {
                var locale = locales[i];
                bool selected = string.Equals(Loc.CurrentCode, locale.Code, StringComparison.OrdinalIgnoreCase);
                if (GUILayout.Button(locale.DisplayName, selected ? _theme.SegOn : _theme.SegOff))
                {
                    if (!selected)
                    {
                        Loc.SetLanguage(locale.Code);
                        general.Language = locale.Code;
                        OnSettingsChanged?.Invoke();
                    }
                }
            }
            EndRow();
            GUILayout.EndVertical();

            string currentFont = FontManager.NormalizeFontId(general.FontName);

            // 폰트 섹션
            bool fontsLoaded = FontManager.HasLoadedInstalledFonts;
            GUILayout.BeginVertical(_theme.Section);
            BeginRow(Loc.T("general.font"), FontManager.GetDisplayName(currentFont));
            if (currentFont != FontManager.DefaultFontId)
            {
                if (GUILayout.Button(Loc.T("common.default"), _theme.Button))
                {
                    SetFont(general, FontManager.DefaultFontId);
                }
            }

            string loadLabel = fontsLoaded
                ? Loc.T("font.refresh_installed")
                : Loc.T("font.load_installed");
            if (GUILayout.Button(loadLabel, fontsLoaded ? _theme.Button : _theme.ButtonOn))
            {
                FontManager.RefreshInstalledFonts();
                _fontScrollPos = Vector2.zero;
            }
            EndRow();

            if (fontsLoaded)
            {
                DrawFontPicker(general, currentFont);
            }
            else
            {
                float rowHeight = Mathf.Max(32f, Mathf.Clamp(general.FontSize, 11, 22) + 18f);
                GUILayout.Space(4f);
                GUILayout.BeginVertical(_theme.ListContainer);
                for (int i = 0; i < FontManager.BundledFontIds.Length; i++)
                {
                    string bundledId = FontManager.BundledFontIds[i];
                    bool selected = string.Equals(bundledId, currentFont, StringComparison.OrdinalIgnoreCase);
                    DrawFontRow(general, bundledId, FontManager.GetDisplayName(bundledId), selected, rowHeight);
                }
                GUILayout.EndVertical();
                GUILayout.Space(4f);
                GUILayout.Label(Loc.T("font.not_loaded_hint"), _theme.RowDesc);
            }
            GUILayout.EndVertical();

            // 폰트 크기 섹션
            GUILayout.BeginVertical(_theme.Section);
            int curSize = Mathf.Clamp(general.FontSize, 11, 22);
            BeginRow(Loc.T("general.font_size"), Loc.T("general.font_size_desc"));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            int nextSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(curSize, 11f, 22f, GUILayout.Width(180f)));
            GUILayout.EndVertical();
            GUILayout.Label(nextSize + "px", _theme.Value, GUILayout.Width(48f));
            if (GUILayout.Button(Loc.T("common.default"), _theme.Button))
            {
                nextSize = 14;
            }
            EndRow();
            if (nextSize != general.FontSize)
            {
                general.FontSize = nextSize;
                OnSettingsChanged?.Invoke();
            }
            GUILayout.EndVertical();

            // 강조 색 섹션
            GUILayout.BeginVertical(_theme.Section);
            BeginRow(Loc.T("general.accent"), Loc.T("general.accent_desc"));
            if (_accentEdit == null)
            {
                _accentEdit = general.AccentHex ?? "#7C8CFF";
            }

            for (int i = 0; i < AccentPresets.Length; i++)
            {
                string presetHex = AccentPresets[i];
                if (ColorUtility.TryParseHtmlString(presetHex, out Color presetColor) &&
                    ColorSwatch(presetColor, 20f, clickable: true))
                {
                    _accentEdit = presetHex;
                    general.AccentHex = presetHex;
                    OnSettingsChanged?.Invoke();
                }
                GUILayout.Space(4f);
            }

            GUILayout.Space(4f);
            Color currentAccent = ColorUtility.TryParseHtmlString(_accentEdit, out Color ac) ? ac : new Color(0.486f, 0.549f, 1f, 1f);
            if (ColorSwatch(currentAccent, 20f, clickable: true))
            {
                _colorPicker.Toggle("general_accent", _accentEdit);
            }
            GUILayout.Space(4f);
            string nextAccent = GUILayout.TextField(_accentEdit, _theme.InputField, GUILayout.Width(96f));
            if (nextAccent != _accentEdit)
            {
                _accentEdit = nextAccent;
                if (IsValidHexColor(nextAccent))
                {
                    general.AccentHex = nextAccent;
                    OnSettingsChanged?.Invoke();
                }
            }

            if (GUILayout.Button(Loc.T("common.default"), _theme.Button))
            {
                _accentEdit = "#7C8CFF";
                general.AccentHex = "#7C8CFF";
                _colorPicker.Close();
                OnSettingsChanged?.Invoke();
            }
            EndRow();

            string pickedAccent = _accentEdit;
            if (_colorPicker.DrawIfOpen("general_accent", _theme, ref pickedAccent))
            {
                _accentEdit = pickedAccent;
                general.AccentHex = pickedAccent;
                OnSettingsChanged?.Invoke();
            }
            GUILayout.EndVertical();
        }

        private void DrawFontPicker(GeneralSettings general, string currentFont)
        {
            const float scrollViewHeight = 220f;
            GUILayout.Space(4f);

            Rect searchRect = GUILayoutUtility.GetRect(
                GUIContent.none,
                _theme.InputField,
                GUILayout.ExpandWidth(true),
                GUILayout.Height(32f));

            string nextSearch = GUI.TextField(searchRect, _fontSearch ?? string.Empty, _theme.InputField);
            if (nextSearch != _fontSearch)
            {
                _fontSearch = nextSearch;
                _fontScrollPos = Vector2.zero;
            }

            if (string.IsNullOrEmpty(_fontSearch))
            {
                GUI.Label(searchRect, Loc.T("common.search"), _theme.InputPlaceholder);
            }

            float rowHeight = Mathf.Max(32f, Mathf.Clamp(general.FontSize, 11, 22) + 18f);
            float rowStride = rowHeight + 4f;

            // Layout 패스에서만 필터 목록과 가시 구간을 갱신해 Layout/Repaint 컨트롤 수가 항상 일치하도록 보장합니다.
            if (Event.current == null || Event.current.type == EventType.Layout)
            {
                _filteredFontIds.Clear();
                _filteredFontLabels.Clear();

                for (int i = 0; i < FontManager.BundledFontIds.Length; i++)
                {
                    string bundledId = FontManager.BundledFontIds[i];
                    if (FontManager.MatchesBundledSearch(bundledId, _fontSearch))
                    {
                        _filteredFontIds.Add(bundledId);
                        _filteredFontLabels.Add(FontManager.GetDisplayName(bundledId));
                    }
                }

                string[] fonts = FontManager.GetInstalledFontNames();
                for (int i = 0; i < fonts.Length; i++)
                {
                    string fontName = fonts[i];
                    string displayName = FontManager.GetDisplayName(fontName);
                    if (MatchesSearch(fontName) ||
                        (!string.Equals(displayName, fontName, StringComparison.OrdinalIgnoreCase) && MatchesSearch(displayName)))
                    {
                        _filteredFontIds.Add(fontName);
                        _filteredFontLabels.Add(displayName);
                    }
                }

                int filteredCount = _filteredFontIds.Count;
                if (filteredCount == 0)
                {
                    _fontVisibleStart = 0;
                    _fontVisibleEnd = -1;
                }
                else
                {
                    int start = Mathf.Max(0, Mathf.FloorToInt(_fontScrollPos.y / rowStride) - 1);
                    int end = Mathf.Min(filteredCount - 1, Mathf.CeilToInt((_fontScrollPos.y + scrollViewHeight) / rowStride) + 1);
                    if (start > end)
                    {
                        start = 0;
                        end = Mathf.Min(filteredCount - 1, 8);
                    }
                    _fontVisibleStart = start;
                    _fontVisibleEnd = end;
                }
            }

            int totalCount = _filteredFontIds.Count;

            GUILayout.BeginVertical(_theme.ListContainer);
            _fontScrollPos = GUILayout.BeginScrollView(_fontScrollPos, false, false, GUILayout.Height(scrollViewHeight));

            if (totalCount == 0)
            {
                GUILayout.Label(Loc.T("common.no_results"), _theme.RowDesc);
            }
            else
            {
                int start = Mathf.Clamp(_fontVisibleStart, 0, totalCount - 1);
                int end = Mathf.Clamp(_fontVisibleEnd, start, totalCount - 1);

                if (start > 0)
                {
                    GUILayout.Space(start * rowStride);
                }

                for (int i = start; i <= end; i++)
                {
                    string fontId = _filteredFontIds[i];
                    bool selected = string.Equals(fontId, currentFont, StringComparison.OrdinalIgnoreCase);
                    DrawFontRow(general, fontId, _filteredFontLabels[i], selected, rowHeight);
                }

                int remaining = totalCount - 1 - end;
                if (remaining > 0)
                {
                    GUILayout.Space(remaining * rowStride);
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private bool MatchesSearch(string text)
        {
            return string.IsNullOrEmpty(_fontSearch) ||
                   text.IndexOf(_fontSearch, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void DrawFontRow(GeneralSettings general, string fontId, string label, bool selected, float rowHeight)
        {
            Font previewFont = FontManager.GetPreviewFont(fontId);
            GUIStyle rowStyle = _theme.GetFontRowStyle(selected, previewFont);
            if (GUILayout.Button(label, rowStyle, GUILayout.ExpandWidth(true), GUILayout.Height(rowHeight)))
            {
                SetFont(general, fontId);
            }
        }

        private void DrawModulesTab(ModuleManager modules)
        {
            if (modules == null || modules.Modules.Count == 0)
            {
                GUILayout.BeginVertical(_theme.Section);
                GUILayout.Label(Loc.T("common.no_modules"), _theme.RowDesc);
                GUILayout.EndVertical();
                return;
            }

            for (int i = 0; i < modules.Modules.Count; i++)
            {
                var module = modules.Modules[i];
                bool expanded = _expandedModules.Contains(module.Id);

                GUILayout.BeginVertical(_theme.Section);
                BeginRow(module.DisplayName, module.Description, module.Badge, dimmed: !module.AlwaysEnabled && !module.IsEnabled);

                if (!module.AlwaysEnabled)
                {
                    bool nextEnabled = Pill(module.IsEnabled);
                    if (nextEnabled != module.IsEnabled)
                    {
                        modules.SetModuleEnabled(module, nextEnabled);
                    }
                }

                if (GUILayout.Button(expanded ? Loc.T("common.settings_close") : Loc.T("common.settings_open"), expanded ? _theme.SegOn : _theme.SegOff))
                {
                    if (expanded) _expandedModules.Remove(module.Id);
                    else _expandedModules.Add(module.Id);
                }

                EndRow();

                if (expanded)
                {
                    GUILayout.Space(8f);
                    GUILayout.BeginVertical(_theme.ListContainer);
                    try
                    {
                        module.OnSettingsGUI();
                    }
                    catch (Exception ex)
                    {
                        GUILayout.Label(Loc.F("common.ui_error", ex.Message), _theme.RowDesc);
                        Main.ModEntry?.Logger.Error($"[{module.Id}] OnSettingsGUI error: {ex}");
                    }
                    GUILayout.EndVertical();
                }

                GUILayout.EndVertical();
            }
        }

        private void DrawUpdateBanner(UnityModManager.ModEntry modEntry)
        {
            GUILayout.BeginVertical(_theme.UpdateBanner);
            BeginRow(
                Loc.F("update.available", modEntry.Info.Version, UpdateChecker.LatestVersion),
                Loc.T("update.available_desc"));

            if (GUILayout.Button(Loc.T("update.open_release"), _theme.ButtonOn))
            {
                Application.OpenURL(ReleasesUrl);
            }

            if (GUILayout.Button("×", _theme.Button, GUILayout.MinWidth(32f)))
            {
                _updateBannerDismissed = true;
            }
            EndRow();
            GUILayout.EndVertical();
        }

        private void DrawInfoTab(UnityModManager.ModEntry modEntry)
        {
            GUILayout.BeginVertical(_theme.Section);
            BeginRow(Loc.T("info.mod"), modEntry.Info.DisplayName);
            EndRow();

            string updateStatus = GetUpdateStatusLabel();
            string versionDesc = string.IsNullOrEmpty(updateStatus)
                ? "v" + modEntry.Info.Version
                : "v" + modEntry.Info.Version + "  ·  " + updateStatus;
            BeginRow(Loc.T("info.version"), versionDesc);
            if (UpdateChecker.Status == UpdateStatus.UpdateAvailable)
            {
                if (GUILayout.Button(Loc.T("update.open_release"), _theme.ButtonOn))
                {
                    Application.OpenURL(ReleasesUrl);
                }
            }

            GUI.enabled = UpdateChecker.Status != UpdateStatus.Checking;
            if (GUILayout.Button(Loc.T("update.check"), _theme.Button))
            {
                _updateBannerDismissed = false;
                UpdateChecker.CheckAsync(modEntry, force: true);
            }
            GUI.enabled = true;
            EndRow();

            BeginRow(Loc.T("info.repo"), RepoUrl);
            if (GUILayout.Button(Loc.T("info.open_github"), _theme.Button))
            {
                Application.OpenURL(RepoUrl);
            }
            EndRow();
            GUILayout.EndVertical();

            GUILayout.BeginVertical(_theme.Section);
            BeginRow(Loc.T("info.font_license"), Loc.T("info.font_license_desc"));
            if (GUILayout.Button(Loc.T("info.cafe24_fonts"), _theme.Button))
            {
                Application.OpenURL(Cafe24FontsUrl);
            }
            if (GUILayout.Button(Loc.T("info.maplestory_font"), _theme.Button))
            {
                Application.OpenURL(MaplestoryFontUrl);
            }
            EndRow();
            GUILayout.EndVertical();
        }

        private static string GetUpdateStatusLabel()
        {
            switch (UpdateChecker.Status)
            {
                case UpdateStatus.Checking: return Loc.T("update.checking");
                case UpdateStatus.UpToDate: return Loc.T("update.up_to_date");
                case UpdateStatus.UpdateAvailable: return Loc.F("update.new_short", UpdateChecker.LatestVersion);
                case UpdateStatus.Failed: return Loc.T("update.failed");
                default: return string.Empty;
            }
        }

        private void SetFont(GeneralSettings general, string fontName)
        {
            if (string.Equals(general.FontName, fontName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            general.FontName = fontName;
            OnFontChanged?.Invoke(fontName);
            OnSettingsChanged?.Invoke();
        }

        private static bool IsValidHexColor(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.StartsWith("#"))
            {
                return false;
            }

            if (text.Length != 7 && text.Length != 4)
            {
                return false;
            }

            return ColorUtility.TryParseHtmlString(text, out _);
        }

        public void Dispose()
        {
            _colorPicker.Dispose();
            _theme.Dispose();
        }
    }
}
