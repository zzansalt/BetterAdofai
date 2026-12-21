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
        private const string Cafe24FontsUrl = "https://fonts.cafe24.com";
        private static readonly string[] TabNames = { "일반", "모듈", "정보" };

        private readonly SettingsTheme _theme = new SettingsTheme();
        private readonly HashSet<string> _expandedModules = new HashSet<string>();

        private int _tab;
        private string _fontSearch = string.Empty;
        private Vector2 _fontScrollPos;
        private string _accentEdit;

        public SettingsTheme Theme => _theme;
        public Action<string> OnFontChanged { get; set; }
        public Action OnSettingsChanged { get; set; }

        public void Draw(UnityModManager.ModEntry modEntry, GeneralSettings general, ModuleManager modules, bool isModActive)
        {
            _theme.EnsureReady(general.AccentHex, general.FontName, general.FontSize);

            GUILayout.BeginHorizontal();
            for (int i = 0; i < TabNames.Length; i++)
            {
                if (GUILayout.Button(TabNames[i], _tab == i ? _theme.TabOn : _theme.TabOff))
                {
                    _tab = i;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            if (!isModActive)
            {
                GUILayout.BeginVertical(_theme.Section);
                GUILayout.Label("모드가 꺼져 있어요. 위에서 모드를 켜면 설정과 기능이 활성화됩니다.", _theme.RowDesc);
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

        public void BeginRow(string name, string desc = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical();
            GUILayout.Label(name, _theme.RowName);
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
            if (GUILayout.Button(value ? "ON" : "OFF", value ? _theme.PillOn : _theme.PillOff))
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

        private void DrawGeneralTab(GeneralSettings general)
        {
            string currentFont = FontManager.NormalizeFontId(general.FontName);

            // 폰트 섹션
            GUILayout.BeginVertical(_theme.Section);
            BeginRow("폰트", FontManager.GetDisplayName(currentFont));
            EndRow();

            DrawFontPicker(general, currentFont);
            GUILayout.EndVertical();

            // 폰트 크기 섹션
            GUILayout.BeginVertical(_theme.Section);
            int curSize = Mathf.Clamp(general.FontSize, 11, 22);
            BeginRow("폰트 크기", "설정창 텍스트 크기를 조절합니다. (11 ~ 22px)");
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            int nextSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(curSize, 11f, 22f, GUILayout.Width(180f)));
            GUILayout.EndVertical();
            GUILayout.Label(nextSize + "px", _theme.Value, GUILayout.Width(44f));
            if (GUILayout.Button("기본값", _theme.Button))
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
            BeginRow("강조 색", "설정 화면의 버튼과 탭 색이에요. #RRGGBB 형식.");
            if (_accentEdit == null)
            {
                _accentEdit = general.AccentHex ?? "#7C8CFF";
            }

            string nextAccent = GUILayout.TextField(_accentEdit, _theme.InputField, GUILayout.Width(100f));
            if (nextAccent != _accentEdit)
            {
                _accentEdit = nextAccent;
                if (IsValidHexColor(nextAccent))
                {
                    general.AccentHex = nextAccent;
                    OnSettingsChanged?.Invoke();
                }
            }

            if (GUILayout.Button("기본값", _theme.Button))
            {
                _accentEdit = "#7C8CFF";
                general.AccentHex = "#7C8CFF";
                OnSettingsChanged?.Invoke();
            }
            EndRow();
            GUILayout.EndVertical();
        }

        private void DrawFontPicker(GeneralSettings general, string currentFont)
        {
            GUILayout.Space(2f);

            Rect searchRect = GUILayoutUtility.GetRect(
                GUIContent.none,
                _theme.InputField,
                GUILayout.ExpandWidth(true),
                GUILayout.Height(30f));

            string nextSearch = GUI.TextField(searchRect, _fontSearch ?? string.Empty, _theme.InputField);
            if (nextSearch != _fontSearch)
            {
                _fontSearch = nextSearch;
                _fontScrollPos = Vector2.zero;
            }

            if (string.IsNullOrEmpty(_fontSearch))
            {
                GUI.Label(searchRect, "검색", _theme.InputPlaceholder);
            }

            string[] fonts = FontManager.GetInstalledFontNames();
            int matchCount = 0;

            GUILayout.BeginVertical(_theme.ListContainer);
            _fontScrollPos = GUILayout.BeginScrollView(_fontScrollPos, false, false, GUILayout.Height(220f));

            if (MatchesSearch("기본 (카페24 써라운드)") || MatchesSearch("Cafe24 Ssurround") || MatchesSearch("default"))
            {
                matchCount++;
                DrawFontRow(general, FontManager.DefaultFontId, "기본 (카페24 써라운드)", currentFont == FontManager.DefaultFontId);
            }

            if (MatchesSearch("게임 폰트") || MatchesSearch("game"))
            {
                matchCount++;
                DrawFontRow(general, FontManager.GameFontId, "게임 폰트", currentFont == FontManager.GameFontId);
            }

            for (int i = 0; i < fonts.Length; i++)
            {
                string fontName = fonts[i];
                if (!MatchesSearch(fontName))
                {
                    continue;
                }

                matchCount++;
                bool selected = string.Equals(fontName, currentFont, StringComparison.OrdinalIgnoreCase);
                DrawFontRow(general, fontName, fontName, selected);
            }

            if (matchCount == 0)
            {
                GUILayout.Label("검색 결과가 없어요.", _theme.RowDesc);
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private bool MatchesSearch(string text)
        {
            return string.IsNullOrEmpty(_fontSearch) ||
                   text.IndexOf(_fontSearch, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void DrawFontRow(GeneralSettings general, string fontId, string label, bool selected)
        {
            Font previewFont = FontManager.GetPreviewFont(fontId);
            GUIStyle rowStyle = _theme.GetFontRowStyle(selected, previewFont);
            if (GUILayout.Button(label, rowStyle, GUILayout.ExpandWidth(true)))
            {
                SetFont(general, fontId);
            }
        }

        private void DrawModulesTab(ModuleManager modules)
        {
            if (modules == null || modules.Modules.Count == 0)
            {
                GUILayout.BeginVertical(_theme.Section);
                GUILayout.Label("등록된 모듈이 없어요.", _theme.RowDesc);
                GUILayout.EndVertical();
                return;
            }

            for (int i = 0; i < modules.Modules.Count; i++)
            {
                var module = modules.Modules[i];
                bool expanded = _expandedModules.Contains(module.Id);

                GUILayout.BeginVertical(_theme.Section);
                BeginRow(module.DisplayName, module.Description);

                bool nextEnabled = Pill(module.IsEnabled);
                if (nextEnabled != module.IsEnabled)
                {
                    modules.SetModuleEnabled(module, nextEnabled);
                }

                if (GUILayout.Button(expanded ? "접기 ∧" : "설정 ∨", expanded ? _theme.SegOn : _theme.SegOff))
                {
                    if (expanded) _expandedModules.Remove(module.Id);
                    else _expandedModules.Add(module.Id);
                }

                EndRow();

                if (expanded)
                {
                    GUILayout.Space(6f);
                    GUILayout.BeginVertical(_theme.ListContainer);
                    try
                    {
                        module.OnSettingsGUI();
                    }
                    catch (Exception ex)
                    {
                        GUILayout.Label("UI 오류: " + ex.Message, _theme.RowDesc);
                        Main.ModEntry?.Logger.Error($"[{module.Id}] OnSettingsGUI error: {ex}");
                    }
                    GUILayout.EndVertical();
                }

                GUILayout.EndVertical();
            }
        }

        private void DrawInfoTab(UnityModManager.ModEntry modEntry)
        {
            GUILayout.BeginVertical(_theme.Section);
            BeginRow("모드", modEntry.Info.DisplayName);
            EndRow();
            BeginRow("버전", "v" + modEntry.Info.Version);
            EndRow();
            BeginRow("저장소", RepoUrl);
            if (GUILayout.Button("GitHub 열기", _theme.Button))
            {
                Application.OpenURL(RepoUrl);
            }
            EndRow();
            GUILayout.EndVertical();

            GUILayout.BeginVertical(_theme.Section);
            BeginRow("폰트 라이선스", "이 모드에는 카페24(주)이 제공한 \"카페24 써라운드\" 폰트(SIL Open Font License 1.1)가 적용되어 있습니다. 전문은 모드 폴더의 Font/OFL-Cafe24Ssurround.txt에서 확인할 수 있습니다.");
            if (GUILayout.Button("카페24 폰트", _theme.Button))
            {
                Application.OpenURL(Cafe24FontsUrl);
            }
            EndRow();
            GUILayout.EndVertical();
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
            _theme.Dispose();
        }
    }
}
