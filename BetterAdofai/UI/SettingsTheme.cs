using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.UI
{
    /// <summary>
    /// UMM IMGUI용 둥근 모서리 9-슬라이스 다크 테마 스타일 캐시.
    /// </summary>
    public sealed class SettingsTheme : IDisposable
    {
        private readonly List<Texture2D> _textures = new List<Texture2D>();
        private Font _font;
        private bool _initialized;

        public GUIStyle Card { get; private set; }
        public GUIStyle Title { get; private set; }
        public GUIStyle DropdownHeader { get; private set; }
        public GUIStyle HeaderTitle { get; private set; }
        public GUIStyle HeaderValue { get; private set; }
        public GUIStyle HeaderChevron { get; private set; }
        public GUIStyle DropdownBody { get; private set; }
        public GUIStyle SearchField { get; private set; }
        public GUIStyle SearchPlaceholder { get; private set; }
        public GUIStyle ListBox { get; private set; }
        public GUIStyle ListRow { get; private set; }
        public GUIStyle ListRowSelected { get; private set; }
        public GUIStyle MutedLabel { get; private set; }

        public void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            _font = FontManager.GetFont(FontManager.DefaultFontName, 16);
            BuildStyles();
        }

        public void RefreshFont()
        {
            _font = FontManager.GetFont(FontManager.DefaultFontName, 16);
            if (_initialized)
            {
                ApplyFont(_font);
            }
        }

        private void BuildStyles()
        {
            var cardBg = MakeRoundedRect(48, 16, Hex(0x18, 0x18, 0x1B, 245), Hex(0xFF, 0xFF, 0xFF, 22), 1.5f);
            var headerNormal = MakeRoundedRect(36, 10, Hex(0x23, 0x23, 0x28, 255), Hex(0xFF, 0xFF, 0xFF, 26), 1.25f);
            var headerHover = MakeRoundedRect(36, 10, Hex(0x2B, 0x2B, 0x31, 255), Hex(0xFF, 0xFF, 0xFF, 40), 1.25f);
            var bodyBg = MakeRoundedRect(40, 12, Hex(0x1E, 0x1E, 0x22, 255), Hex(0xFF, 0xFF, 0xFF, 20), 1.25f);
            var searchNormal = MakeRoundedRect(32, 8, Hex(0x14, 0x14, 0x17, 255), Hex(0xFF, 0xFF, 0xFF, 26), 1.25f);
            var searchFocus = MakeRoundedRect(32, 8, Hex(0x14, 0x14, 0x17, 255), Hex(0x6E, 0x9E, 0xDC, 180), 1.5f);
            var listBg = MakeRoundedRect(36, 10, Hex(0x15, 0x15, 0x18, 255), Hex(0xFF, 0xFF, 0xFF, 18), 1.0f);
            var rowNormal = MakeRoundedRect(28, 8, Hex(0x20, 0x20, 0x25, 255), Hex(0xFF, 0xFF, 0xFF, 16), 1.0f);
            var rowHover = MakeRoundedRect(28, 8, Hex(0x2C, 0x2C, 0x33, 255), Hex(0xFF, 0xFF, 0xFF, 34), 1.0f);
            var rowSelected = MakeRoundedRect(28, 8, Hex(0x2A, 0x45, 0x66, 255), Hex(0x6E, 0x9E, 0xDC, 140), 1.25f);

            var primaryText = Hex(0xF4, 0xF4, 0xF6, 255);
            var secondaryText = Hex(0xA1, 0xA1, 0xAA, 255);
            var mutedText = Hex(0x71, 0x71, 0x7A, 255);

            Card = new GUIStyle
            {
                normal = { background = cardBg },
                border = new RectOffset(16, 16, 16, 16),
                padding = new RectOffset(20, 20, 20, 20),
                margin = new RectOffset(0, 0, 4, 8)
            };

            Title = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 20,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = primaryText },
                padding = new RectOffset(2, 2, 0, 4),
                margin = new RectOffset(0, 0, 0, 12)
            };

            DropdownHeader = new GUIStyle
            {
                normal = { background = headerNormal, textColor = primaryText },
                hover = { background = headerHover, textColor = primaryText },
                active = { background = headerHover, textColor = primaryText },
                border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(14, 14, 8, 8),
                margin = new RectOffset(0, 0, 0, 0),
                fixedHeight = 42f
            };

            HeaderTitle = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = primaryText },
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0)
            };

            HeaderValue = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 12,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = secondaryText },
                margin = new RectOffset(0, 8, 0, 0),
                padding = new RectOffset(0, 0, 0, 0)
            };

            HeaderChevron = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 15,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = primaryText },
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0),
                fixedWidth = 20f
            };

            DropdownBody = new GUIStyle
            {
                normal = { background = bodyBg },
                border = new RectOffset(12, 12, 12, 12),
                padding = new RectOffset(12, 12, 12, 12),
                margin = new RectOffset(0, 0, 6, 0)
            };

            SearchField = new GUIStyle(GUI.skin.textField)
            {
                font = _font,
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                normal = { background = searchNormal, textColor = primaryText },
                hover = { background = searchNormal, textColor = primaryText },
                focused = { background = searchFocus, textColor = primaryText },
                active = { background = searchFocus, textColor = primaryText },
                border = new RectOffset(8, 8, 8, 8),
                padding = new RectOffset(12, 12, 6, 6),
                margin = new RectOffset(0, 0, 0, 10),
                fixedHeight = 36f
            };

            SearchPlaceholder = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = mutedText },
                padding = new RectOffset(12, 12, 6, 6)
            };

            ListBox = new GUIStyle
            {
                normal = { background = listBg },
                border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(8, 8, 8, 8),
                margin = new RectOffset(0, 0, 0, 0)
            };

            ListRow = new GUIStyle
            {
                font = _font,
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                normal = { background = rowNormal, textColor = primaryText },
                hover = { background = rowHover, textColor = primaryText },
                active = { background = rowSelected, textColor = primaryText },
                border = new RectOffset(8, 8, 8, 8),
                padding = new RectOffset(12, 12, 6, 6),
                margin = new RectOffset(0, 0, 0, 6),
                fixedHeight = 34f,
                clipping = TextClipping.Clip
            };

            ListRowSelected = new GUIStyle(ListRow)
            {
                normal = { background = rowSelected, textColor = primaryText },
                hover = { background = rowSelected, textColor = primaryText },
                active = { background = rowSelected, textColor = primaryText }
            };

            MutedLabel = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = mutedText },
                padding = new RectOffset(4, 4, 4, 0),
                margin = new RectOffset(0, 0, 4, 0)
            };
        }

        private void ApplyFont(Font font)
        {
            Title.font = font;
            HeaderTitle.font = font;
            HeaderValue.font = font;
            HeaderChevron.font = font;
            SearchField.font = font;
            SearchPlaceholder.font = font;
            ListRow.font = font;
            ListRowSelected.font = font;
            MutedLabel.font = font;
        }

        private Texture2D MakeRoundedRect(int size, float radius, Color32 fill, Color32 border, float borderWidth)
        {
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float innerHalf = half - radius;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - half) - innerHalf, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - half) - innerHalf, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;

                    float alphaOuter = Mathf.Clamp01(0.5f - dist);
                    if (alphaOuter <= 0f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float borderFactor = Mathf.Clamp01(dist + borderWidth + 0.5f);
                    Color cFill = fill;
                    Color cBorder = border;
                    Color blended = Color.Lerp(cFill, cBorder, borderFactor * cBorder.a);
                    blended.a = Mathf.Lerp(cFill.a, cBorder.a, borderFactor) * alphaOuter;

                    pixels[y * size + x] = blended;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);
            return tex;
        }

        private static Color32 Hex(byte r, byte g, byte b, byte a)
        {
            return new Color32(r, g, b, a);
        }

        public void Dispose()
        {
            for (int i = 0; i < _textures.Count; i++)
            {
                if (_textures[i] != null)
                {
                    UnityEngine.Object.Destroy(_textures[i]);
                }
            }

            _textures.Clear();
            _initialized = false;
        }
    }
}
