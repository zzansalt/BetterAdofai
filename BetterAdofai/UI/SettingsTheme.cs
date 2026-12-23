using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.UI
{
    /// <summary>
    /// UMM 설정창용 둥근 섹션·탭·토글·리스트 스타일 캐시.
    /// </summary>
    public sealed class SettingsTheme : IDisposable
    {
        private readonly List<Texture2D> _textures = new List<Texture2D>();
        private string _cacheKey;
        private GUIStyle _previewRowOn;
        private GUIStyle _previewRowOff;

        public GUIStyle Title { get; private set; }
        public GUIStyle Section { get; private set; }
        public GUIStyle ItemCard { get; private set; }
        public GUIStyle ListContainer { get; private set; }
        public GUIStyle Divider { get; private set; }
        public GUIStyle SectionLabel { get; private set; }
        public GUIStyle RowName { get; private set; }
        public GUIStyle RowDesc { get; private set; }
        public GUIStyle Value { get; private set; }
        public GUIStyle TabOn { get; private set; }
        public GUIStyle TabOff { get; private set; }
        public GUIStyle PillOn { get; private set; }
        public GUIStyle PillOff { get; private set; }
        public GUIStyle SegOn { get; private set; }
        public GUIStyle SegOff { get; private set; }
        public GUIStyle Button { get; private set; }
        public GUIStyle ButtonOn { get; private set; }
        public GUIStyle ListOn { get; private set; }
        public GUIStyle ListOff { get; private set; }
        public GUIStyle InputField { get; private set; }
        public GUIStyle InputPlaceholder { get; private set; }

        public void EnsureReady(string accentHex, string fontId, int fontSize)
        {
            string normalizedAccent = string.IsNullOrWhiteSpace(accentHex) ? "#7C8CFF" : accentHex.Trim();
            string normalizedFont = FontManager.NormalizeFontId(fontId);
            int clampedSize = Mathf.Clamp(fontSize, 11, 22);
            string key = normalizedAccent + "|" + normalizedFont + "|" + clampedSize;
            if (Title != null && _cacheKey == key)
            {
                return;
            }

            ReleaseTextures();
            _cacheKey = key;

            Color accent = ParseAccent(normalizedAccent);
            float luminance = 0.299f * accent.r + 0.587f * accent.g + 0.114f * accent.b;
            Color onAccentText = luminance > 0.6f ? new Color(0.08f, 0.08f, 0.10f, 1f) : Color.white;

            Color panelBg = new Color(0.11f, 0.115f, 0.13f, 1f);
            Color itemCardBg = new Color(0.145f, 0.15f, 0.175f, 1f);
            Color insetBg = new Color(0.08f, 0.085f, 0.10f, 1f);
            Color dividerColor = new Color(1f, 1f, 1f, 0.10f);
            Color controlBg = new Color(0.20f, 0.21f, 0.24f, 1f);
            Color listRowBg = new Color(0.16f, 0.165f, 0.19f, 1f);
            Color textPrimary = new Color(0.92f, 0.93f, 0.95f, 1f);
            Color textMuted = new Color(0.62f, 0.64f, 0.68f, 1f);
            Color textOff = new Color(0.70f, 0.72f, 0.76f, 1f);

            Title = new GUIStyle(GUI.skin.label)
            {
                fontSize = clampedSize + 4,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };
            Title.normal.textColor = accent;

            Section = MakeBoxStyle(panelBg, 8, 12, 10);
            ItemCard = MakeBoxStyle(itemCardBg, 7, 12, 8);
            ItemCard.margin = new RectOffset(2, 2, 3, 3);
            ListContainer = MakeBoxStyle(insetBg, 8, 8, 8);
            ListContainer.margin = new RectOffset(4, 4, 4, 4);

            Divider = new GUIStyle
            {
                normal = { background = MakeSolidTexture(dividerColor) },
                fixedHeight = 1f,
                margin = new RectOffset(6, 6, 10, 8)
            };

            SectionLabel = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(11, clampedSize - 1),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(6, 6, 0, 2)
            };
            SectionLabel.normal.textColor = accent;

            RowName = new GUIStyle(GUI.skin.label)
            {
                fontSize = clampedSize,
                fontStyle = FontStyle.Normal,
                wordWrap = false
            };
            RowName.normal.textColor = textPrimary;

            RowDesc = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, clampedSize - 2),
                fontStyle = FontStyle.Normal,
                wordWrap = true
            };
            RowDesc.normal.textColor = textMuted;

            Value = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(11, clampedSize - 1),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleRight
            };
            Value.normal.textColor = textPrimary;

            int btnSize = Mathf.Max(11, clampedSize - 1);
            // 고정 폭(fixedWidth)을 두지 않고 패딩으로 여백을 주어 언어나 폰트 크기가 바뀌어도 글자가 잘리지 않게 합니다.
            TabOn = MakeButtonStyle(accent, onAccentText, 8, 0, btnSize, 18, 6);
            TabOff = MakeButtonStyle(controlBg, textPrimary, 8, 0, btnSize, 18, 6);

            PillOn = MakeButtonStyle(accent, onAccentText, 12, 0, btnSize, 16, 6);
            PillOff = MakeButtonStyle(controlBg, textOff, 12, 0, btnSize, 16, 6);

            SegOn = MakeButtonStyle(accent, onAccentText, 10, 0, btnSize, 14, 6);
            SegOff = MakeButtonStyle(controlBg, textOff, 10, 0, btnSize, 14, 6);

            Button = MakeButtonStyle(controlBg, textPrimary, 8, 0, btnSize, 14, 6);
            ButtonOn = MakeButtonStyle(accent, onAccentText, 8, 0, btnSize, 14, 6);

            int listFontSize = clampedSize + 1;
            ListOn = MakeButtonStyle(accent, onAccentText, 6, 0, listFontSize, 12, 7);
            ListOn.alignment = TextAnchor.MiddleCenter;

            ListOff = MakeButtonStyle(listRowBg, textPrimary, 6, 0, listFontSize, 12, 7);
            ListOff.alignment = TextAnchor.MiddleCenter;

            InputField = new GUIStyle(GUI.skin.textField)
            {
                fontSize = btnSize,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                border = new RectOffset(6, 6, 6, 6),
                padding = new RectOffset(10, 10, 6, 6),
                margin = new RectOffset(0, 4, 2, 2)
            };
            Texture2D inputBg = MakeBorderedRoundedTexture(
                new Color(0.065f, 0.070f, 0.085f, 1f),
                new Color(1f, 1f, 1f, 0.24f),
                6,
                1.2f);
            Texture2D inputHoverBg = MakeBorderedRoundedTexture(
                new Color(0.080f, 0.086f, 0.105f, 1f),
                new Color(1f, 1f, 1f, 0.38f),
                6,
                1.2f);
            Texture2D inputFocusBg = MakeBorderedRoundedTexture(
                new Color(0.075f, 0.085f, 0.115f, 1f),
                new Color(accent.r, accent.g, accent.b, 0.90f),
                6,
                1.5f);
            InputField.normal.background = inputBg;
            InputField.hover.background = inputHoverBg;
            InputField.focused.background = inputFocusBg;
            InputField.active.background = inputFocusBg;
            InputField.normal.textColor = textPrimary;
            InputField.hover.textColor = textPrimary;
            InputField.focused.textColor = textPrimary;
            InputField.active.textColor = textPrimary;

            InputPlaceholder = new GUIStyle(GUI.skin.label)
            {
                fontSize = btnSize,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 6, 6)
            };
            InputPlaceholder.normal.textColor = new Color(0.48f, 0.50f, 0.55f, 1f);

            Font uiFont = FontManager.GetFont(normalizedFont, clampedSize + 1);
            if (uiFont != null)
            {
                GUIStyle[] allStyles =
                {
                    Title, SectionLabel, RowName, RowDesc, Value,
                    TabOn, TabOff, PillOn, PillOff, SegOn, SegOff,
                    Button, ButtonOn, ListOn, ListOff, InputPlaceholder
                };

                for (int i = 0; i < allStyles.Length; i++)
                {
                    allStyles[i].font = uiFont;
                    allStyles[i].fontStyle = FontStyle.Normal;
                }
            }

            // TextField는 Unity IMGUI가 Font.HasCharacter(c)를 검사하므로 동적 OS 폰트를 사용합니다.
            Font inputFont = FontManager.GetInputFieldFont(normalizedFont, clampedSize + 1);
            if (inputFont != null)
            {
                InputField.font = inputFont;
                InputField.fontStyle = FontStyle.Normal;
            }

            _previewRowOn = new GUIStyle(ListOn);
            _previewRowOff = new GUIStyle(ListOff);
        }

        public GUIStyle GetFontRowStyle(bool selected, Font previewFont)
        {
            GUIStyle baseStyle = selected ? ListOn : ListOff;
            GUIStyle target = selected ? _previewRowOn : _previewRowOff;
            target.font = previewFont ?? baseStyle.font;
            target.fontStyle = FontStyle.Normal;
            return target;
        }

        private GUIStyle MakeBoxStyle(Color bg, int radius, int padX, int padY)
        {
            var s = new GUIStyle(GUI.skin.box);
            s.normal.background = MakeRoundedTexture(bg, radius);
            s.border = new RectOffset(radius, radius, radius, radius);
            s.padding = new RectOffset(padX, padX, padY, padY);
            s.margin = new RectOffset(4, 4, 4, 4);
            return s;
        }

        private GUIStyle MakeButtonStyle(Color bg, Color fg, int radius, int fixedWidth, int fontSize, int padX, int padY)
        {
            var hoverBg = new Color(
                Mathf.Min(1f, bg.r + 0.06f),
                Mathf.Min(1f, bg.g + 0.06f),
                Mathf.Min(1f, bg.b + 0.06f),
                bg.a);

            var s = new GUIStyle(GUI.skin.button);
            s.normal.background = MakeRoundedTexture(bg, radius);
            s.hover.background = MakeRoundedTexture(hoverBg, radius);
            s.active.background = s.hover.background;
            s.border = new RectOffset(radius, radius, radius, radius);
            s.normal.textColor = fg;
            s.hover.textColor = fg;
            s.active.textColor = fg;
            s.alignment = TextAnchor.MiddleCenter;
            s.fontStyle = FontStyle.Normal;
            s.fontSize = fontSize;
            s.padding = new RectOffset(padX, padX, padY, padY);
            s.margin = new RectOffset(2, 2, 2, 2);
            s.fixedWidth = fixedWidth;
            return s;
        }

        private Texture2D MakeSolidTexture(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixel(0, 0, color);
            tex.Apply(false, true);
            _textures.Add(tex);
            return tex;
        }

        private Texture2D MakeBorderedRoundedTexture(Color fill, Color border, int radius, float borderWidth)
        {
            int size = radius * 2 + 8;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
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

                    float outerCov = Mathf.Clamp01(0.5f - dist);
                    if (outerCov <= 0f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float borderFactor = Mathf.Clamp01(dist + borderWidth + 0.5f);
                    Color blended = Color.Lerp(fill, border, borderFactor * border.a);
                    blended.a = Mathf.Lerp(fill.a, Mathf.Max(fill.a, border.a), borderFactor) * outerCov;
                    pixels[y * size + x] = blended;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);
            return tex;
        }

        private Texture2D MakeRoundedTexture(Color color, int radius)
        {
            int size = radius * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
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
                    float cov = Mathf.Clamp01(0.5f - dist);

                    pixels[y * size + x] = new Color(color.r, color.g, color.b, color.a * cov);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);
            return tex;
        }

        private static Color ParseAccent(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color parsed))
            {
                parsed.a = 1f;
                return parsed;
            }

            return new Color(0.486f, 0.549f, 1f, 1f);
        }

        private void ReleaseTextures()
        {
            for (int i = 0; i < _textures.Count; i++)
            {
                if (_textures[i] != null)
                {
                    UnityEngine.Object.Destroy(_textures[i]);
                }
            }

            _textures.Clear();
        }

        public void Dispose()
        {
            ReleaseTextures();
            Title = null;
            _cacheKey = null;
        }
    }
}
