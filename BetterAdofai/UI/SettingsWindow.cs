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
        private static readonly string[] TabNames = { "일반", "모듈", "정보" };

        private readonly SettingsTheme _theme = new SettingsTheme();
        private readonly HashSet<string> _expandedModules = new HashSet<string>();

        private int _tab;
        private int _fontRevision;
        private bool _fontListOpen = true;
        private string _fontSearch = string.Empty;
        private Vector2 _fontScrollPos;
        private string _accentEdit;

        public SettingsTheme Theme => _theme;
        public Action<string> OnFontChanged { get; set; }
        public Action OnSettingsChanged { get; set; }

        public void NotifyFontUpdated()
        {
            _fontRevision++;
        }

        public void Draw(UnityModManager.ModEntry modEntry, GeneralSettings general, ModuleManager modules, bool isModActive)
        {
            _theme.EnsureReady(general.AccentHex, general.FontName, _fontRevision);

            GUILayout.BeginHorizontal();
            GUILayout.Label("BetterAdofai  v" + modEntry.Info.Version, _theme.Title);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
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
            string currentFont = string.IsNullOrWhiteSpace(general.FontName)
                ? FontManager.DefaultFontName
                : general.FontName;

            // 폰트 섹션
            GUILayout.BeginVertical(_theme.Section);
            BeginRow("폰트", "현재 폰트: " + currentFont);
            if (GUILayout.Button("카페24 써라운드", _theme.Button))
            {
                SetFont(general, FontManager.DefaultFontName);
            }
            if (GUILayout.Button(_fontListOpen ? "접기 ∧" : "선택 ∨", _fontListOpen ? _theme.SegOn : _theme.SegOff))
            {
                _fontListOpen = !_fontListOpen;
                if (_fontListOpen)
                {
                    FontManager.RefreshInstalledFonts();
                }
            }
            EndRow();

            if (_fontListOpen)
            {
                DrawFontPicker(general, currentFont);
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
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();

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

            if (GUILayout.Button("새로고침", _theme.Button, GUILayout.Height(30f)))
            {
                FontManager.RefreshInstalledFonts();
            }

            GUILayout.EndHorizontal();

            string[] fonts = FontManager.GetInstalledFontNames();
            int matchCount = 0;

            GUILayout.BeginVertical(_theme.ListContainer);
            _fontScrollPos = GUILayout.BeginScrollView(_fontScrollPos, false, false, GUILayout.Height(220f));

            for (int i = 0; i < fonts.Length; i++)
            {
                string fontName = fonts[i];
                if (!string.IsNullOrEmpty(_fontSearch) &&
                    fontName.IndexOf(_fontSearch, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                matchCount++;
                bool selected = string.Equals(fontName, currentFont, StringComparison.OrdinalIgnoreCase);
                if (GUILayout.Button(fontName, selected ? _theme.ListOn : _theme.ListOff, GUILayout.ExpandWidth(true)))
                {
                    SetFont(general, fontName);
                }
            }

            if (matchCount == 0)
            {
                GUILayout.Label("검색 결과가 없어요.", _theme.RowDesc);
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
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
        }

        private void SetFont(GeneralSettings general, string fontName)
        {
            if (string.Equals(general.FontName, fontName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            general.FontName = fontName;
            _fontRevision++;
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
