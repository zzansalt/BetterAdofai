using System;
using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.UI
{
    /// <summary>
    /// UMM IMGUI 설정창 내부에서 인라인으로 열리는 경량 HSV 컬러 픽커.
    /// 한 번에 하나의 픽커만 열리며, SV 2D 팔레트 + Hue 바 + 퀵 프리셋 + Hex 입력을 제공합니다.
    /// </summary>
    public sealed class ColorPickerPanel : IDisposable
    {
        private const int SvSize = 128;
        private const int HueHeight = 128;

        private static readonly string[] QuickSwatches =
        {
            "#FFFFFF", "#9AA2B1", "#58A6FF", "#7C8CFF",
            "#4CC38A", "#F5C451", "#F06449", "#FF5C8A"
        };

        private string _activeId;
        private float _h;
        private float _s = 1f;
        private float _v = 1f;
        private float _cachedHue = -1f;
        private bool _draggingSv;
        private bool _draggingHue;
        private bool _hasUncommittedDrag;
        private string _hexBuffer = "#FFFFFF";

        private Texture2D _svTex;
        private Texture2D _hueTex;
        private Texture2D _solidTex;

        public bool IsOpen(string id)
        {
            return !string.IsNullOrEmpty(id) && string.Equals(_activeId, id, StringComparison.Ordinal);
        }

        public void Toggle(string id, string currentHex)
        {
            if (IsOpen(id))
            {
                Close();
                return;
            }

            CommitPendingHistory();
            _activeId = id;
            _draggingSv = false;
            _draggingHue = false;
            _hasUncommittedDrag = false;
            LoadFromHex(currentHex);
        }

        public void Close()
        {
            CommitPendingHistory();
            _activeId = null;
            _draggingSv = false;
            _draggingHue = false;
            _hasUncommittedDrag = false;
        }

        private void CommitPendingHistory()
        {
            if (_hasUncommittedDrag && !string.IsNullOrEmpty(_hexBuffer))
            {
                RecordRecent(_hexBuffer);
                _hasUncommittedDrag = false;
            }
        }

        private static void RecordRecent(string hex)
        {
            if (Main.General != null)
            {
                Main.General.RecordRecentColor(hex);
                Main.SettingsUI?.OnSettingsChanged?.Invoke();
            }
        }

        /// <summary>
        /// 지정한 id의 컬러 픽커가 열려 있으면 인라인 카드를 그리고, 색이 바뀌면 hex를 갱신해 true를 반환합니다.
        /// </summary>
        public bool DrawIfOpen(string id, SettingsTheme theme, ref string hex)
        {
            if (!IsOpen(id))
            {
                return false;
            }

            EnsureTextures();

            bool changed = false;

            GUILayout.BeginVertical(theme.ListContainer);
            GUILayout.BeginHorizontal();

            // 1. SV 2D 팔레트
            Rect svRect = GUILayoutUtility.GetRect(SvSize, SvSize, GUILayout.Width(SvSize), GUILayout.Height(SvSize));
            UpdateSvTextureIfNeeded();
            GUI.DrawTexture(svRect, _svTex, ScaleMode.StretchToFill);
            DrawRectBorder(svRect, new Color(1f, 1f, 1f, 0.22f));

            bool wasDragging = _draggingSv || _draggingHue;
            if (HandleSquareDrag(svRect, ref _draggingSv, out float normX, out float normY))
            {
                _s = normX;
                _v = 1f - normY;
                _hasUncommittedDrag = true;
                changed = true;
            }

            DrawSvReticle(svRect, _s, _v);

            GUILayout.Space(8f);

            // 2. Hue 세로 바
            Rect hueRect = GUILayoutUtility.GetRect(20f, HueHeight, GUILayout.Width(20f), GUILayout.Height(HueHeight));
            GUI.DrawTexture(hueRect, _hueTex, ScaleMode.StretchToFill);
            DrawRectBorder(hueRect, new Color(1f, 1f, 1f, 0.22f));

            if (HandleSquareDrag(hueRect, ref _draggingHue, out _, out float hueY))
            {
                _h = Mathf.Clamp01(hueY);
                _hasUncommittedDrag = true;
                changed = true;
            }

            if (wasDragging && !_draggingSv && !_draggingHue && _hasUncommittedDrag)
            {
                CommitPendingHistory();
            }

            DrawHueIndicator(hueRect, _h);

            GUILayout.Space(12f);

            // 3. 우측 프리뷰 + Hex + 퀵 팔레트 + 닫기
            GUILayout.BeginVertical();

            Color currentColor = Color.HSVToRGB(_h, _s, _v);

            GUILayout.BeginHorizontal();
            Rect previewRect = GUILayoutUtility.GetRect(44f, 24f, GUILayout.Width(44f), GUILayout.Height(24f));
            DrawFilledSwatch(previewRect, currentColor, theme.SwatchTexture);

            GUILayout.Space(6f);
            if (changed)
            {
                _hexBuffer = "#" + ColorUtility.ToHtmlStringRGB(currentColor);
            }

            string nextHex = GUILayout.TextField(_hexBuffer, theme.InputField, GUILayout.Width(86f));
            if (nextHex != _hexBuffer)
            {
                _hexBuffer = nextHex;
                if (TryParseStrictHex(nextHex, out Color parsed))
                {
                    Color.RGBToHSV(parsed, out _h, out _s, out _v);
                    RecordRecent(nextHex);
                    _hasUncommittedDrag = false;
                    changed = true;
                }
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("common.close"), theme.SmallButton))
            {
                Close();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);

            // 퀵 색상 팔레트 (2줄 x 4개)
            for (int row = 0; row < 2; row++)
            {
                GUILayout.BeginHorizontal();
                for (int col = 0; col < 4; col++)
                {
                    string qHex = QuickSwatches[row * 4 + col];
                    if (ColorUtility.TryParseHtmlString(qHex, out Color qColor))
                    {
                        Rect qRect = GUILayoutUtility.GetRect(24f, 20f, GUILayout.Width(24f), GUILayout.Height(20f));
                        DrawFilledSwatch(qRect, qColor, theme.SwatchTexture);
                        if (GUI.Button(qRect, GUIContent.none, GUIStyle.none))
                        {
                            Color.RGBToHSV(qColor, out _h, out _s, out _v);
                            _hexBuffer = qHex;
                            RecordRecent(qHex);
                            _hasUncommittedDrag = false;
                            changed = true;
                        }
                    }
                    GUILayout.Space(4f);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (row == 0) GUILayout.Space(4f);
            }

            // 최근 사용한 색 (최대 6칸)
            var recent = Main.General != null ? Main.General.RecentColors : null;
            if (recent != null && recent.Count > 0)
            {
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T("color.recent"), theme.RowDesc, GUILayout.ExpandWidth(false));
                GUILayout.Space(6f);
                int count = Math.Min(recent.Count, GeneralSettings.MaxRecentColors);
                for (int i = 0; i < count; i++)
                {
                    string rHex = recent[i];
                    if (ColorUtility.TryParseHtmlString(rHex, out Color rColor))
                    {
                        Rect rRect = GUILayoutUtility.GetRect(20f, 18f, GUILayout.Width(20f), GUILayout.Height(18f));
                        DrawFilledSwatch(rRect, rColor, theme.SwatchTexture);
                        if (GUI.Button(rRect, GUIContent.none, GUIStyle.none))
                        {
                            Color.RGBToHSV(rColor, out _h, out _s, out _v);
                            _hexBuffer = rHex;
                            _hasUncommittedDrag = false;
                            changed = true;
                        }
                        GUILayout.Space(4f);
                    }
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }

            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            if (changed)
            {
                Color finalColor = Color.HSVToRGB(_h, _s, _v);
                string formatted = "#" + ColorUtility.ToHtmlStringRGB(finalColor);
                _hexBuffer = formatted;
                hex = formatted;
            }

            return changed;
        }

        private void LoadFromHex(string hex)
        {
            Color c = TryParseStrictHex(hex, out Color parsed) ? parsed : Color.white;
            Color.RGBToHSV(c, out _h, out _s, out _v);
            _hexBuffer = "#" + ColorUtility.ToHtmlStringRGB(c);
        }

        private static bool TryParseStrictHex(string text, out Color color)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                string t = text.Trim();
                if (t.StartsWith("#", StringComparison.Ordinal) && (t.Length == 7 || t.Length == 4))
                {
                    return ColorUtility.TryParseHtmlString(t, out color);
                }
            }

            color = Color.white;
            return false;
        }

        private static bool HandleSquareDrag(Rect rect, ref bool dragging, out float normX, out float normY)
        {
            normX = 0f;
            normY = 0f;

            Event e = Event.current;
            if (e == null)
            {
                return false;
            }

            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                dragging = true;
                GUI.FocusControl(null);
            }
            else if (e.rawType == EventType.MouseUp && dragging)
            {
                dragging = false;
                return false;
            }

            if (dragging && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                normX = Mathf.Clamp01((e.mousePosition.x - rect.x) / Mathf.Max(1f, rect.width));
                normY = Mathf.Clamp01((e.mousePosition.y - rect.y) / Mathf.Max(1f, rect.height));
                e.Use();
                return true;
            }

            return false;
        }

        private void DrawSvReticle(Rect svRect, float s, float v)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || _solidTex == null)
            {
                return;
            }

            float cx = svRect.x + Mathf.Clamp01(s) * svRect.width;
            float cy = svRect.y + (1f - Mathf.Clamp01(v)) * svRect.height;

            DrawSolidRect(new Rect(cx - 5f, cy - 5f, 10f, 10f), Color.black);
            DrawSolidRect(new Rect(cx - 4f, cy - 4f, 8f, 8f), Color.white);
            DrawSolidRect(new Rect(cx - 2f, cy - 2f, 4f, 4f), Color.HSVToRGB(_h, _s, _v));
        }

        private void DrawHueIndicator(Rect hueRect, float h)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || _solidTex == null)
            {
                return;
            }

            float cy = hueRect.y + Mathf.Clamp01(h) * hueRect.height;
            DrawSolidRect(new Rect(hueRect.x - 1f, cy - 2f, hueRect.width + 2f, 4f), Color.black);
            DrawSolidRect(new Rect(hueRect.x, cy - 1f, hueRect.width, 2f), Color.white);
        }

        private void DrawRectBorder(Rect r, Color c)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || _solidTex == null)
            {
                return;
            }

            DrawSolidRect(new Rect(r.x, r.y, r.width, 1f), c);
            DrawSolidRect(new Rect(r.x, r.yMax - 1f, r.width, 1f), c);
            DrawSolidRect(new Rect(r.x, r.y, 1f, r.height), c);
            DrawSolidRect(new Rect(r.xMax - 1f, r.y, 1f, r.height), c);
        }

        private void DrawSolidRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _solidTex);
            GUI.color = prev;
        }

        private static void DrawFilledSwatch(Rect rect, Color color, Texture2D swatchTex)
        {
            if (swatchTex == null)
            {
                return;
            }

            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, swatchTex, ScaleMode.StretchToFill);
            GUI.color = prev;
        }

        private void EnsureTextures()
        {
            if (_solidTex == null)
            {
                _solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _solidTex.SetPixel(0, 0, Color.white);
                _solidTex.Apply(false, true);
            }

            if (_hueTex == null)
            {
                _hueTex = new Texture2D(1, HueHeight, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var pixels = new Color32[HueHeight];
                for (int y = 0; y < HueHeight; y++)
                {
                    // Texture2D y=0 is bottom; GUI y=0 is top, so invert hue along y.
                    float h = 1f - (y / (float)(HueHeight - 1));
                    pixels[y] = Color.HSVToRGB(h, 1f, 1f);
                }
                _hueTex.SetPixels32(pixels);
                _hueTex.Apply(false, true);
            }

            if (_svTex == null)
            {
                _svTex = new Texture2D(SvSize, SvSize, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                _cachedHue = -1f;
            }
        }

        private void UpdateSvTextureIfNeeded()
        {
            if (_svTex == null || Mathf.Approximately(_cachedHue, _h))
            {
                return;
            }

            _cachedHue = _h;
            var pixels = new Color32[SvSize * SvSize];
            for (int y = 0; y < SvSize; y++)
            {
                float v = y / (float)(SvSize - 1);
                int rowOffset = y * SvSize;
                for (int x = 0; x < SvSize; x++)
                {
                    float s = x / (float)(SvSize - 1);
                    pixels[rowOffset + x] = Color.HSVToRGB(_h, s, v);
                }
            }

            _svTex.SetPixels32(pixels);
            _svTex.Apply(false, false);
        }

        public void Dispose()
        {
            if (_svTex != null) UnityEngine.Object.Destroy(_svTex);
            if (_hueTex != null) UnityEngine.Object.Destroy(_hueTex);
            if (_solidTex != null) UnityEngine.Object.Destroy(_solidTex);
            _svTex = null;
            _hueTex = null;
            _solidTex = null;
        }
    }
}
