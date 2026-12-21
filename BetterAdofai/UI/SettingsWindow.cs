using System;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.UI
{
    /// <summary>
    /// BetterAdofai 메인 설정 카드 UI (폰트 드롭다운, 검색, 설치된 폰트 목록).
    /// </summary>
    public sealed class SettingsWindow
    {
        private readonly SettingsTheme _theme = new SettingsTheme();
        private bool _fontExpanded = true;
        private string _searchQuery = string.Empty;
        private Vector2 _scrollPos;

        public string SelectedFont { get; set; } = FontManager.DefaultFontName;
        public Action<string> OnFontSelected { get; set; }

        public void RefreshFont()
        {
            _theme.RefreshFont();
        }

        public void Draw()
        {
            _theme.EnsureInitialized();

            GUILayout.BeginVertical(_theme.Card, GUILayout.MaxWidth(480f));
            GUILayout.Label("BetterAdofai", _theme.Title);

            DrawFontDropdown();

            GUILayout.EndVertical();
        }

        public void Dispose()
        {
            _theme.Dispose();
        }

        private void DrawFontDropdown()
        {
            string currentFont = string.IsNullOrWhiteSpace(SelectedFont)
                ? FontManager.DefaultFontName
                : SelectedFont;

            Rect headerRect = GUILayoutUtility.GetRect(
                GUIContent.none,
                _theme.DropdownHeader,
                GUILayout.ExpandWidth(true),
                GUILayout.Height(42f));

            if (GUI.Button(headerRect, GUIContent.none, _theme.DropdownHeader))
            {
                _fontExpanded = !_fontExpanded;
                if (_fontExpanded)
                {
                    FontManager.RefreshInstalledFonts();
                }
            }

            Rect inner = new Rect(
                headerRect.x + _theme.DropdownHeader.padding.left,
                headerRect.y,
                headerRect.width - _theme.DropdownHeader.padding.horizontal,
                headerRect.height);

            float chevronWidth = 22f;
            float labelWidth = 64f;

            GUI.Label(new Rect(inner.x, inner.y, labelWidth, inner.height), "폰트", _theme.HeaderTitle);
            GUI.Label(
                new Rect(inner.x + labelWidth, inner.y, inner.width - labelWidth - chevronWidth, inner.height),
                currentFont,
                _theme.HeaderValue);
            GUI.Label(
                new Rect(inner.xMax - chevronWidth, inner.y, chevronWidth, inner.height),
                _fontExpanded ? "∨" : "›",
                _theme.HeaderChevron);

            if (!_fontExpanded)
            {
                return;
            }

            GUILayout.BeginVertical(_theme.DropdownBody);

            DrawSearchBox();
            DrawFontList(currentFont);

            GUILayout.EndVertical();
        }

        private void DrawSearchBox()
        {
            Rect searchRect = GUILayoutUtility.GetRect(
                GUIContent.none,
                _theme.SearchField,
                GUILayout.ExpandWidth(true),
                GUILayout.Height(36f));

            string nextQuery = GUI.TextField(searchRect, _searchQuery ?? string.Empty, _theme.SearchField);
            if (nextQuery != _searchQuery)
            {
                _searchQuery = nextQuery;
                _scrollPos = Vector2.zero;
            }

            if (string.IsNullOrEmpty(_searchQuery))
            {
                GUI.Label(searchRect, "검색", _theme.SearchPlaceholder);
            }

            GUILayout.Space(8f);
        }

        private void DrawFontList(string currentFont)
        {
            string[] fonts = FontManager.GetInstalledFontNames();
            int matchCount = 0;

            GUILayout.BeginVertical(_theme.ListBox);
            _scrollPos = GUILayout.BeginScrollView(_scrollPos, false, false, GUILayout.Height(240f));

            for (int i = 0; i < fonts.Length; i++)
            {
                string fontName = fonts[i];
                if (!string.IsNullOrEmpty(_searchQuery) &&
                    fontName.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                matchCount++;
                bool isSelected = string.Equals(fontName, currentFont, StringComparison.OrdinalIgnoreCase);
                GUIStyle rowStyle = isSelected ? _theme.ListRowSelected : _theme.ListRow;

                if (GUILayout.Button(fontName, rowStyle, GUILayout.ExpandWidth(true)))
                {
                    SelectedFont = fontName;
                    OnFontSelected?.Invoke(fontName);
                }
            }

            if (matchCount == 0)
            {
                GUILayout.Label("검색 결과가 없습니다", _theme.MutedLabel);
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
