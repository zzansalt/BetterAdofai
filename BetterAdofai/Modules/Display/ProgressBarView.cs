using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Display
{
    /// <summary>
    /// 화면 최상단에 맵 전체 길이 대비 현재 진행률을 표시하는 슬림 UGUI 진행률 바.
    /// 전체 너비(화면 끝~끝) 또는 중앙 고정 너비, 타일/곡 시간 기준, 단색/그라데이션 채우기,
    /// 선택적 퍼센트 수치 표기를 지원합니다.
    /// </summary>
    internal sealed class ProgressBarView
    {
        private GameObject _rootObject;
        private RectTransform _rootRect;
        private Image _bgImage;
        private RawImage _fillImage;
        private RectTransform _fillRect;
        private RectTransform _tipRect;
        private Image _tipImage;
        private TextMeshProUGUI _percentText;
        private Material _percentMaterial;
        private Texture2D _gradientTex;
        private string _gradientKey;

        private float _displayedProgress;
        private int _lastDisplayedTenths = -1;

        public void Rebuild(RectTransform overlayRoot, ProgressBarSettings settings, TMP_FontAsset font)
        {
            Destroy();

            if (overlayRoot == null || settings == null)
            {
                return;
            }

            float height = Mathf.Clamp(settings.Height, 2f, 28f);

            _rootObject = new GameObject("Display_ProgressBar", typeof(RectTransform), typeof(Image));
            _rootObject.transform.SetParent(overlayRoot, false);

            _rootRect = _rootObject.GetComponent<RectTransform>();
            if (settings.FullWidth)
            {
                _rootRect.anchorMin = new Vector2(0f, 1f);
                _rootRect.anchorMax = new Vector2(1f, 1f);
                _rootRect.pivot = new Vector2(0.5f, 1f);
                _rootRect.offsetMin = new Vector2(0f, settings.OffsetY - height);
                _rootRect.offsetMax = new Vector2(0f, settings.OffsetY);
            }
            else
            {
                float width = Mathf.Clamp(settings.Width, 160f, 1920f);
                _rootRect.anchorMin = new Vector2(0.5f, 1f);
                _rootRect.anchorMax = new Vector2(0.5f, 1f);
                _rootRect.pivot = new Vector2(0.5f, 1f);
                _rootRect.anchoredPosition = new Vector2(settings.OffsetX, settings.OffsetY);
                _rootRect.sizeDelta = new Vector2(width, height);
            }

            _bgImage = _rootObject.GetComponent<Image>();
            _bgImage.color = ResolveBackgroundColor(settings);
            _bgImage.raycastTarget = false;

            // 진행 채우기 영역 (uvRect.width를 progress에 맞춰 그라데이션이 전체 길이에 자연스럽게 매핑되도록 처리)
            var fillObj = new GameObject("Fill", typeof(RectTransform), typeof(RawImage));
            fillObj.transform.SetParent(_rootRect, false);
            _fillRect = fillObj.GetComponent<RectTransform>();
            _fillRect.anchorMin = new Vector2(0f, 0f);
            _fillRect.anchorMax = new Vector2(0f, 1f);
            _fillRect.pivot = new Vector2(0f, 0.5f);
            _fillRect.offsetMin = Vector2.zero;
            _fillRect.offsetMax = Vector2.zero;

            _fillImage = fillObj.GetComponent<RawImage>();
            _fillImage.raycastTarget = false;
            ApplyFillAppearance(settings);

            // 진행 끝단의 2px 밝은 하이라이트 팁
            var tipObj = new GameObject("Tip", typeof(RectTransform), typeof(Image));
            tipObj.transform.SetParent(_rootRect, false);
            _tipRect = tipObj.GetComponent<RectTransform>();
            _tipRect.anchorMin = new Vector2(0f, 0f);
            _tipRect.anchorMax = new Vector2(0f, 1f);
            _tipRect.pivot = new Vector2(1f, 0.5f);
            _tipRect.sizeDelta = new Vector2(2f, 0f);
            _tipRect.anchoredPosition = Vector2.zero;

            _tipImage = tipObj.GetComponent<Image>();
            _tipImage.color = new Color(1f, 1f, 1f, 0.85f);
            _tipImage.raycastTarget = false;
            tipObj.SetActive(false);

            if (settings.ShowPercentText)
            {
                var textObj = new GameObject("PercentText", typeof(RectTransform), typeof(TextMeshProUGUI));
                textObj.transform.SetParent(_rootRect, false);
                var textRect = textObj.GetComponent<RectTransform>();
                textRect.anchorMin = new Vector2(1f, 0f);
                textRect.anchorMax = new Vector2(1f, 0f);
                textRect.pivot = new Vector2(1f, 1f);
                textRect.anchoredPosition = new Vector2(-8f, -4f);
                textRect.sizeDelta = new Vector2(120f, 24f);

                _percentText = textObj.GetComponent<TextMeshProUGUI>();
                _percentText.font = font;
                _percentText.fontSize = 14;
                _percentText.alignment = TextAlignmentOptions.TopRight;
                _percentText.textWrappingMode = TextWrappingModes.NoWrap;
                _percentText.overflowMode = TextOverflowModes.Overflow;
                _percentText.raycastTarget = false;
                _percentText.color = Color.white;
                _percentText.text = "0.0%";

                _percentMaterial = DisplayModule.CreateTmpEffectMaterial(
                    font != null ? font.material : null,
                    outline: true,
                    shadow: false);
                if (_percentMaterial != null)
                {
                    _percentText.fontSharedMaterial = _percentMaterial;
                    _percentText.UpdateMeshPadding();
                }
            }

            _displayedProgress = 0f;
            _lastDisplayedTenths = -1;
            _rootObject.SetActive(settings.Enabled);
        }

        public void Update(ProgressBarSettings settings, DisplayDataProvider data, float deltaTime, bool isEditing)
        {
            if (_rootObject == null || settings == null)
            {
                return;
            }

            if (_rootObject.activeSelf != settings.Enabled)
            {
                _rootObject.SetActive(settings.Enabled);
            }

            if (!settings.Enabled)
            {
                return;
            }

            if (_bgImage != null)
            {
                _bgImage.color = ResolveBackgroundColor(settings);
            }

            ApplyFillAppearance(settings);

            float target = ComputeTargetProgress(settings, data, isEditing);

            // 재시작/되감기처럼 진행률이 크게 줄어들면 지연 없이 즉시 스냅하고, 상승 시에는 부드럽게 보간합니다.
            if (!data.IsInGame || target < _displayedProgress - 0.02f || isEditing)
            {
                _displayedProgress = target;
            }
            else
            {
                float dt = deltaTime > 0f && deltaTime < 0.25f ? deltaTime : Time.unscaledDeltaTime;
                float blend = 1f - Mathf.Exp(-18f * dt);
                _displayedProgress = Mathf.Lerp(_displayedProgress, target, blend);
                if (Mathf.Abs(target - _displayedProgress) < 0.0005f)
                {
                    _displayedProgress = target;
                }
            }

            float p = Mathf.Clamp01(_displayedProgress);

            if (_fillRect != null)
            {
                _fillRect.anchorMax = new Vector2(p, 1f);
            }

            if (_fillImage != null)
            {
                _fillImage.uvRect = new Rect(0f, 0f, Mathf.Max(0.001f, p), 1f);
            }

            if (_tipRect != null)
            {
                bool showTip = p > 0.004f && p < 0.999f;
                if (_tipRect.gameObject.activeSelf != showTip)
                {
                    _tipRect.gameObject.SetActive(showTip);
                }

                if (showTip)
                {
                    _tipRect.anchorMin = new Vector2(p, 0f);
                    _tipRect.anchorMax = new Vector2(p, 1f);
                    _tipRect.anchoredPosition = Vector2.zero;
                }
            }

            if (_percentText != null)
            {
                int tenths = Mathf.RoundToInt(p * 1000f);
                if (tenths != _lastDisplayedTenths)
                {
                    _lastDisplayedTenths = tenths;
                    _percentText.text = (tenths * 0.1f).ToString("0.0", CultureInfo.InvariantCulture) + "%";
                }
            }
        }

        public void Destroy()
        {
            if (_percentMaterial != null)
            {
                UnityEngine.Object.Destroy(_percentMaterial);
                _percentMaterial = null;
            }

            if (_gradientTex != null)
            {
                UnityEngine.Object.Destroy(_gradientTex);
                _gradientTex = null;
                _gradientKey = null;
            }

            if (_rootObject != null)
            {
                UnityEngine.Object.Destroy(_rootObject);
                _rootObject = null;
                _rootRect = null;
                _bgImage = null;
                _fillImage = null;
                _fillRect = null;
                _tipRect = null;
                _tipImage = null;
                _percentText = null;
            }

            _displayedProgress = 0f;
            _lastDisplayedTenths = -1;
        }

        private static float ComputeTargetProgress(ProgressBarSettings settings, DisplayDataProvider data, bool isEditing)
        {
            if (isEditing || data == null || !data.IsInGame)
            {
                return isEditing ? 0.55f : 0f;
            }

            if (settings.Mode == ProgressBarMode.SongTime && data.SongLength > 0.01d)
            {
                return Mathf.Clamp01((float)(data.SongTime / data.SongLength));
            }

            if (data.TotalTiles > 0)
            {
                return Mathf.Clamp01((float)data.CurrentTile / data.TotalTiles);
            }

            return Mathf.Clamp01(data.ProgressPercent * 0.01f);
        }

        private void ApplyFillAppearance(ProgressBarSettings settings)
        {
            if (_fillImage == null)
            {
                return;
            }

            if (!settings.GradientEnabled)
            {
                _fillImage.texture = null;
                _fillImage.color = ParseHex(settings.FillColorHex, new Color(0.345f, 0.651f, 1f, 1f));
                return;
            }

            string key = (settings.FillColorHex ?? string.Empty) + "|" + (settings.EndColorHex ?? string.Empty);
            if (_gradientTex == null || _gradientKey != key)
            {
                if (_gradientTex != null)
                {
                    UnityEngine.Object.Destroy(_gradientTex);
                }

                _gradientKey = key;
                Color start = ParseHex(settings.FillColorHex, new Color(0.345f, 0.651f, 1f, 1f));
                Color end = ParseHex(settings.EndColorHex, new Color(0.941f, 0.392f, 0.286f, 1f));

                const int width = 128;
                _gradientTex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };

                var pixels = new Color32[width];
                for (int x = 0; x < width; x++)
                {
                    pixels[x] = Color.Lerp(start, end, x / (float)(width - 1));
                }

                _gradientTex.SetPixels32(pixels);
                _gradientTex.Apply(false, true);
            }

            _fillImage.texture = _gradientTex;
            _fillImage.color = Color.white;
        }

        private static Color ResolveBackgroundColor(ProgressBarSettings settings)
        {
            Color bg = ParseHex(settings.BackgroundColorHex, new Color(0.08f, 0.09f, 0.12f, 1f));
            bg.a = Mathf.Clamp01(settings.BackgroundAlpha);
            return bg;
        }

        private static Color ParseHex(string hex, Color fallback)
        {
            return !string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex.Trim(), out Color c)
                ? c
                : fallback;
        }
    }
}
