using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.UI
{
    /// <summary>
    /// UMM 설정창용 다크 그래파이트 표면, 1px 헤어라인, 중첩 라운드 스타일 캐시.
    /// </summary>
    public sealed class SettingsTheme : IDisposable
    {
        private readonly List<Texture2D> _textures = new List<Texture2D>();
        private string _cacheKey;
        private GUIStyle _previewRowOn;
        private GUIStyle _previewRowOff;

        public GUIStyle TabBar { get; private set; }
        public GUIStyle SubTabBar { get; private set; }
        public GUIStyle SubTabPanel { get; private set; }
        public GUIStyle SubTabOn { get; private set; }
        public GUIStyle SubTabOff { get; private set; }
        public GUIStyle UpdateBanner { get; private set; }
        public GUIStyle WarningBanner { get; private set; }
        public GUIStyle WarningTitle { get; private set; }
        public GUIStyle Section { get; private set; }
        public GUIStyle ItemCard { get; private set; }
        public GUIStyle ListContainer { get; private set; }
        public GUIStyle Divider { get; private set; }
        public GUIStyle SectionLabel { get; private set; }
        public GUIStyle RowName { get; private set; }
        public GUIStyle RowNameDim { get; private set; }
        public GUIStyle RowDesc { get; private set; }
        public GUIStyle FieldLabel { get; private set; }
        public GUIStyle InlineLabel { get; private set; }
        public GUIStyle BetaBadge { get; private set; }
        public GUIStyle Value { get; private set; }
        public float ControlRowHeight { get; private set; }
        public GUIStyle TabOn { get; private set; }
        public GUIStyle TabOff { get; private set; }
        public GUIStyle PillOn { get; private set; }
        public GUIStyle PillOff { get; private set; }
        public GUIStyle SegOn { get; private set; }
        public GUIStyle SegOff { get; private set; }
        public GUIStyle Button { get; private set; }
        public GUIStyle ButtonOn { get; private set; }
        public GUIStyle SmallButton { get; private set; }
        public GUIStyle DangerButton { get; private set; }
        public GUIStyle ListOn { get; private set; }
        public GUIStyle ListOff { get; private set; }
        public GUIStyle InputField { get; private set; }
        public GUIStyle InputPlaceholder { get; private set; }
        public Texture2D SwatchTexture { get; private set; }

        public void EnsureReady(string accentHex, string fontId, int fontSize)
        {
            string normalizedAccent = string.IsNullOrWhiteSpace(accentHex) ? "#7C8CFF" : accentHex.Trim();
            string normalizedFont = FontManager.NormalizeFontId(fontId);
            int clampedSize = Mathf.Clamp(fontSize, 11, 22);
            string key = normalizedAccent + "|" + normalizedFont + "|" + clampedSize;
            if (Section != null && Section.normal.background != null && _cacheKey == key)
            {
                return;
            }

            ReleaseTextures();
            _cacheKey = key;

            Color accent = ParseAccent(normalizedAccent);
            float luminance = 0.299f * accent.r + 0.587f * accent.g + 0.114f * accent.b;
            Color onAccentText = luminance > 0.58f ? new Color(0.08f, 0.085f, 0.10f, 1f) : Color.white;

            // Graphite-ink neutral ramp with clear surface steps for dark-mode readability.
            Color insetBg = new Color(0.055f, 0.060f, 0.076f, 1f);
            Color panelBg = new Color(0.095f, 0.102f, 0.125f, 1f);
            Color itemCardBg = new Color(0.135f, 0.145f, 0.178f, 1f);
            Color controlBg = new Color(0.165f, 0.178f, 0.220f, 1f);
            Color raisedBg = new Color(0.185f, 0.200f, 0.245f, 1f);
            Color listRowBg = new Color(0.125f, 0.135f, 0.165f, 1f);

            Color hairlineSoft = new Color(0.93f, 0.94f, 0.96f, 0.08f);
            Color hairline = new Color(0.93f, 0.94f, 0.96f, 0.11f);
            Color hairlineControl = new Color(0.93f, 0.94f, 0.96f, 0.14f);
            Color accentHairline = new Color(accent.r, accent.g, accent.b, 0.55f);

            Color textPrimary = new Color(0.95f, 0.96f, 0.98f, 1f);
            Color textSecondary = new Color(0.56f, 0.59f, 0.66f, 1f);
            Color textMuted = new Color(0.48f, 0.51f, 0.58f, 1f);

            Color dangerBg = new Color(0.19f, 0.11f, 0.125f, 1f);
            Color dangerBorder = new Color(0.90f, 0.34f, 0.36f, 0.40f);
            Color dangerText = new Color(0.95f, 0.52f, 0.54f, 1f);

            Color betaBg = new Color(0.21f, 0.165f, 0.085f, 1f);
            Color betaBorder = new Color(0.94f, 0.72f, 0.30f, 0.45f);
            Color betaText = new Color(0.96f, 0.78f, 0.38f, 1f);

            // Nested radius: Panel 12 -> Inset 8 -> Card/Control 6~8
            TabBar = MakeBoxStyle(insetBg, hairlineSoft, 10, 4, 4, new RectOffset(4, 4, 0, 8));
            SubTabBar = MakeBoxStyle(insetBg, hairline, 10, 4, 4, new RectOffset(0, 0, 4, 4));
            SubTabPanel = MakeBoxStyle(panelBg, hairline, 10, 14, 12, new RectOffset(0, 0, 2, 4));
            UpdateBanner = MakeBoxStyle(panelBg, accentHairline, 10, 12, 8, new RectOffset(4, 4, 0, 8));
            WarningBanner = MakeBoxStyle(dangerBg, dangerBorder, 10, 14, 10, new RectOffset(4, 4, 4, 8));
            Section = MakeBoxStyle(panelBg, hairline, 12, 16, 12, new RectOffset(4, 4, 4, 8));
            ListContainer = MakeBoxStyle(insetBg, hairlineSoft, 8, 8, 8, new RectOffset(0, 0, 4, 4));
            ItemCard = MakeBoxStyle(itemCardBg, hairline, 6, 12, 8, new RectOffset(0, 0, 4, 4));

            Divider = new GUIStyle
            {
                normal = { background = MakeSolidTexture(hairlineSoft) },
                fixedHeight = 1f,
                margin = new RectOffset(2, 2, 10, 10)
            };

            SectionLabel = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(11, clampedSize - 1),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(2, 2, 0, 4)
            };
            SectionLabel.normal.textColor = Color.Lerp(textPrimary, accent, 0.38f);

            RowName = new GUIStyle(GUI.skin.label)
            {
                fontSize = clampedSize,
                fontStyle = FontStyle.Normal,
                wordWrap = false
            };
            RowName.normal.textColor = textPrimary;

            RowNameDim = new GUIStyle(RowName);
            RowNameDim.normal.textColor = textSecondary;

            WarningTitle = new GUIStyle(RowName);
            WarningTitle.normal.textColor = dangerText;

            RowDesc = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, clampedSize - 2),
                fontStyle = FontStyle.Normal,
                wordWrap = true
            };
            RowDesc.normal.textColor = textSecondary;

            BetaBadge = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(9, clampedSize - 4),
                fontStyle = FontStyle.Normal,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(7, 7, 2, 2),
                margin = new RectOffset(0, 0, 0, 0),
                border = new RectOffset(6, 6, 6, 6)
            };
            BetaBadge.normal.background = MakeRoundedTexture(betaBg, 5, betaBorder, 1f);
            BetaBadge.normal.textColor = betaText;

            Value = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(11, clampedSize - 1),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleRight
            };
            Value.normal.textColor = textPrimary;

            int btnSize = Mathf.Max(11, clampedSize - 1);
            ControlRowHeight = Mathf.Max(28f, btnSize + 15f);

            FieldLabel = new GUIStyle(RowName)
            {
                alignment = TextAnchor.MiddleLeft,
                margin = new RectOffset(0, 0, 2, 2),
                fixedHeight = ControlRowHeight
            };

            InlineLabel = new GUIStyle(RowDesc)
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                margin = new RectOffset(0, 0, 2, 2),
                fixedHeight = ControlRowHeight
            };
            // 고정 폭(fixedWidth) 없이 패딩으로 여백을 주어 언어·폰트 크기 변화에도 잘리지 않게 유지합니다.
            TabOn = MakeButtonStyle(accent, onAccentText, Color.clear, 0f, 8, btnSize, 16, 6);
            TabOff = MakeButtonStyle(new Color(0.12f, 0.125f, 0.148f, 1f), textSecondary, Color.clear, 0f, 8, btnSize, 16, 6);

            SubTabOn = MakeSubTabStyle(raisedBg, textPrimary, hairlineControl, accent, 7, btnSize, 16, 8);
            SubTabOff = MakeSubTabStyle(insetBg, textSecondary, Color.clear, Color.clear, 7, btnSize, 16, 8);

            PillOn = MakeButtonStyle(accent, onAccentText, Color.clear, 0f, 12, btnSize, 16, 6);
            PillOff = MakeButtonStyle(controlBg, textSecondary, hairlineControl, 1f, 12, btnSize, 16, 6);

            // 확장/보조 선택 상태는 액센트 채움 대신 표면 단차 + 액센트 헤어라인으로 차분하게 표현합니다.
            SegOn = MakeButtonStyle(raisedBg, textPrimary, accentHairline, 1.2f, 8, btnSize, 12, 6);
            SegOff = MakeButtonStyle(controlBg, textSecondary, hairlineControl, 1f, 8, btnSize, 12, 6);

            Button = MakeButtonStyle(controlBg, textPrimary, hairlineControl, 1f, 8, btnSize, 12, 6);
            ButtonOn = MakeButtonStyle(accent, onAccentText, Color.clear, 0f, 8, btnSize, 14, 6);
            SmallButton = MakeButtonStyle(controlBg, textPrimary, hairlineControl, 1f, 6, Mathf.Max(10, btnSize - 1), 8, 4);
            DangerButton = MakeButtonStyle(dangerBg, dangerText, dangerBorder, 1f, 8, btnSize, 12, 6);

            int listFontSize = clampedSize + 1;
            ListOn = MakeButtonStyle(accent, onAccentText, Color.clear, 0f, 6, listFontSize, 12, 8);
            ListOn.alignment = TextAnchor.MiddleCenter;

            ListOff = MakeButtonStyle(listRowBg, textPrimary, hairlineSoft, 1f, 6, listFontSize, 12, 8);
            ListOff.alignment = TextAnchor.MiddleCenter;

            InputField = new GUIStyle(GUI.skin.textField)
            {
                fontSize = btnSize,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                border = new RectOffset(8, 8, 8, 8),
                padding = new RectOffset(10, 10, 6, 6),
                margin = new RectOffset(0, 4, 2, 2)
            };
            Texture2D inputBg = MakeRoundedTexture(
                new Color(0.060f, 0.065f, 0.080f, 1f),
                6,
                new Color(0.93f, 0.94f, 0.96f, 0.18f),
                1.1f);
            Texture2D inputHoverBg = MakeRoundedTexture(
                new Color(0.075f, 0.082f, 0.100f, 1f),
                6,
                new Color(0.93f, 0.94f, 0.96f, 0.30f),
                1.1f);
            Texture2D inputFocusBg = MakeRoundedTexture(
                new Color(0.070f, 0.080f, 0.108f, 1f),
                6,
                new Color(accent.r, accent.g, accent.b, 0.85f),
                1.4f);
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
            InputPlaceholder.normal.textColor = textMuted;

            SwatchTexture = MakeRoundedTexture(Color.white, 5, new Color(1f, 1f, 1f, 0.22f), 1f);

            Font uiFont = FontManager.GetFont(normalizedFont, clampedSize + 1);
            if (uiFont != null)
            {
                GUIStyle[] allStyles =
                {
                    SectionLabel, RowName, RowNameDim, FieldLabel, InlineLabel, WarningTitle, RowDesc, BetaBadge, Value,
                    TabOn, TabOff, SubTabOn, SubTabOff, PillOn, PillOff, SegOn, SegOff,
                    Button, ButtonOn, SmallButton, DangerButton, ListOn, ListOff, InputPlaceholder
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

        private GUIStyle MakeBoxStyle(Color bg, Color border, int radius, int padX, int padY, RectOffset margin)
        {
            var s = new GUIStyle(GUI.skin.box);
            s.normal.background = MakeRoundedTexture(bg, radius, border, 1f);
            s.border = new RectOffset(radius + 2, radius + 2, radius + 2, radius + 2);
            s.padding = new RectOffset(padX, padX, padY, padY);
            s.margin = margin;
            return s;
        }

        private GUIStyle MakeButtonStyle(Color bg, Color fg, Color border, float borderWidth, int radius, int fontSize, int padX, int padY)
        {
            var hoverBg = ShiftBrightness(bg, 0.055f);
            var activeBg = ShiftBrightness(bg, -0.03f);
            var hoverBorder = borderWidth > 0f
                ? new Color(border.r, border.g, border.b, Mathf.Min(1f, border.a + 0.08f))
                : border;

            int slice = borderWidth > 0f ? radius + 2 : radius;

            var s = new GUIStyle(GUI.skin.button);
            s.normal.background = MakeRoundedTexture(bg, radius, border, borderWidth);
            s.hover.background = MakeRoundedTexture(hoverBg, radius, hoverBorder, borderWidth);
            s.active.background = MakeRoundedTexture(activeBg, radius, border, borderWidth);
            s.border = new RectOffset(slice, slice, slice, slice);
            s.normal.textColor = fg;
            s.hover.textColor = fg;
            s.active.textColor = fg;
            s.alignment = TextAnchor.MiddleCenter;
            s.fontStyle = FontStyle.Normal;
            s.fontSize = fontSize;
            s.padding = new RectOffset(padX, padX, padY, padY);
            s.margin = new RectOffset(2, 2, 2, 2);
            return s;
        }

        private GUIStyle MakeSubTabStyle(Color bg, Color fg, Color border, Color bottomAccent, int radius, int fontSize, int padX, int padY)
        {
            bool hasAccent = bottomAccent.a > 0f;
            float borderWidth = border.a > 0f ? 1f : 0f;
            var hoverBg = hasAccent ? ShiftBrightness(bg, 0.03f) : new Color(0.11f, 0.115f, 0.14f, 1f);
            var activeBg = ShiftBrightness(bg, -0.02f);
            var hoverFg = hasAccent ? fg : new Color(0.84f, 0.86f, 0.90f, 1f);
            int slice = (borderWidth > 0f || hasAccent) ? radius + 2 : radius;

            var s = new GUIStyle(GUI.skin.button);
            s.normal.background = MakeRoundedTexture(bg, radius, border, borderWidth, bottomAccent);
            s.hover.background = MakeRoundedTexture(hoverBg, radius, border, borderWidth, bottomAccent);
            s.active.background = MakeRoundedTexture(activeBg, radius, border, borderWidth, bottomAccent);
            s.border = new RectOffset(slice, slice, slice, slice);
            s.normal.textColor = fg;
            s.hover.textColor = hoverFg;
            s.active.textColor = fg;
            s.alignment = TextAnchor.MiddleCenter;
            s.fontStyle = FontStyle.Normal;
            s.fontSize = fontSize;
            s.padding = new RectOffset(padX, padX, padY, padY);
            s.margin = new RectOffset(2, 2, 0, 0);
            return s;
        }

        private static Color ShiftBrightness(Color c, float delta)
        {
            return new Color(
                Mathf.Clamp01(c.r + delta),
                Mathf.Clamp01(c.g + delta),
                Mathf.Clamp01(c.b + delta),
                c.a);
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

        private Texture2D MakeRoundedTexture(
            Color fill,
            int radius,
            Color border = default(Color),
            float borderWidth = 0f,
            Color bottomAccent = default(Color))
        {
            Texture2D tex = CreateRoundedTexture(fill, radius, border, borderWidth, bottomAccent);
            _textures.Add(tex);
            return tex;
        }

        internal static Texture2D CreateRoundedTexture(
            Color fill,
            int radius,
            Color border = default(Color),
            float borderWidth = 0f,
            Color bottomAccent = default(Color))
        {
            bool hasBorder = borderWidth > 0f && border.a > 0f;
            bool hasBottomAccent = bottomAccent.a > 0f;
            int size = radius * 2 + (hasBorder || hasBottomAccent ? 8 : 4);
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

                    if (cov <= 0f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color pixel;
                    if (hasBottomAccent && y < 3)
                    {
                        pixel = new Color(bottomAccent.r, bottomAccent.g, bottomAccent.b, bottomAccent.a * cov);
                    }
                    else if (hasBorder)
                    {
                        float borderFactor = Mathf.Clamp01(dist + borderWidth + 0.5f);
                        pixel = Color.Lerp(fill, border, borderFactor * border.a);
                        pixel.a = Mathf.Lerp(fill.a, Mathf.Max(fill.a, border.a), borderFactor) * cov;
                    }
                    else
                    {
                        pixel = new Color(fill.r, fill.g, fill.b, fill.a * cov);
                    }

                    pixels[y * size + x] = pixel;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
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
            SwatchTexture = null;
        }

        public void Dispose()
        {
            ReleaseTextures();
            Section = null;
            _cacheKey = null;
        }
    }
}
