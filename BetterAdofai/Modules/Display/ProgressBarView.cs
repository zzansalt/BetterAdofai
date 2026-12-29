using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Display
{
    /// <summary>
    /// 화면 최상단에 맵 전체 길이 대비 현재 진행률을 표시하는 슬림 UGUI 진행률 바.
    /// 전체 너비(화면 끝~끝) 또는 중앙 고정 너비, 타일/곡 시간 기준, 단색/그라데이션 채우기,
    /// 체크포인트 마커, 최고 기록(Best %) 핀, 선택적 퍼센트 수치 표기를 지원합니다.
    /// </summary>
    internal sealed class ProgressBarView
    {
        private static readonly Color CheckpointMarkerColor = new Color(0.49f, 0.91f, 1.0f, 0.95f);
        private static readonly Color BestPinColor = new Color(0.96f, 0.77f, 0.32f, 1.0f);

        private GameObject _rootObject;
        private RectTransform _rootRect;
        private Image _bgImage;
        private RawImage _fillImage;
        private RectTransform _fillRect;
        private RectTransform _tipRect;
        private Image _tipImage;
        private RectTransform _checkpointContainer;
        private readonly List<RectTransform> _checkpointTicks = new List<RectTransform>();
        private readonly List<Image> _checkpointTickImages = new List<Image>();
        private RectTransform _bestPinRect;
        private Image _bestPinImage;
        private TextMeshProUGUI _percentText;
        private Material _percentMaterial;
        private Texture2D _gradientTex;
        private string _gradientKey;

        private float _displayedProgress;
        private int _lastDisplayedTenths = -1;
        private int _cachedCheckpointFloorCount = -1;
        private scrFloor _cachedFirstFloor;
        private ProgressBarMode _cachedCheckpointMode = ProgressBarMode.Tile;
        private double _cachedSongLength = -1d;

        public GameObject RootObject => _rootObject;
        public RectTransform RootRect => _rootRect;
        public Image EditBox { get; set; }
        public Image ResizeHandle { get; set; }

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
            bool isBottom = settings.Position == ProgressBarPosition.Bottom;
            float anchorY = isBottom ? 0f : 1f;

            if (settings.FullWidth)
            {
                _rootRect.anchorMin = new Vector2(0f, anchorY);
                _rootRect.anchorMax = new Vector2(1f, anchorY);
                _rootRect.pivot = new Vector2(0.5f, anchorY);
                if (isBottom)
                {
                    _rootRect.offsetMin = new Vector2(0f, settings.OffsetY);
                    _rootRect.offsetMax = new Vector2(0f, settings.OffsetY + height);
                }
                else
                {
                    _rootRect.offsetMin = new Vector2(0f, settings.OffsetY - height);
                    _rootRect.offsetMax = new Vector2(0f, settings.OffsetY);
                }
            }
            else
            {
                float width = Mathf.Clamp(settings.Width, 160f, 1920f);
                _rootRect.anchorMin = new Vector2(0.5f, anchorY);
                _rootRect.anchorMax = new Vector2(0.5f, anchorY);
                _rootRect.pivot = new Vector2(0.5f, anchorY);
                _rootRect.anchoredPosition = new Vector2(settings.OffsetX, settings.OffsetY);
                _rootRect.sizeDelta = new Vector2(width, height);
            }

            _bgImage = _rootObject.GetComponent<Image>();
            _bgImage.color = ResolveBackgroundColor(settings);
            _bgImage.raycastTarget = false;

            // 진행 채우기 영역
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

            // 체크포인트 위치 마커 컨테이너
            var cpObj = new GameObject("CheckpointMarkers", typeof(RectTransform));
            cpObj.transform.SetParent(_rootRect, false);
            _checkpointContainer = cpObj.GetComponent<RectTransform>();
            _checkpointContainer.anchorMin = Vector2.zero;
            _checkpointContainer.anchorMax = Vector2.one;
            _checkpointContainer.offsetMin = Vector2.zero;
            _checkpointContainer.offsetMax = Vector2.zero;

            // 최고 기록(Best %) 위치 핀 (금색 수직 핀)
            var bestObj = new GameObject("BestPin", typeof(RectTransform), typeof(Image));
            bestObj.transform.SetParent(_rootRect, false);
            _bestPinRect = bestObj.GetComponent<RectTransform>();
            _bestPinRect.anchorMin = new Vector2(0f, 0f);
            _bestPinRect.anchorMax = new Vector2(0f, 1f);
            _bestPinRect.pivot = new Vector2(0.5f, 0.5f);
            _bestPinRect.sizeDelta = new Vector2(3f, 6f);
            _bestPinRect.anchoredPosition = Vector2.zero;

            _bestPinImage = bestObj.GetComponent<Image>();
            _bestPinImage.color = ResolveBestPinColor(settings);
            _bestPinImage.raycastTarget = false;
            bestObj.SetActive(false);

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
                if (isBottom)
                {
                    textRect.anchorMin = new Vector2(1f, 1f);
                    textRect.anchorMax = new Vector2(1f, 1f);
                    textRect.pivot = new Vector2(1f, 0f);
                    textRect.anchoredPosition = new Vector2(-8f, 4f);
                }
                else
                {
                    textRect.anchorMin = new Vector2(1f, 0f);
                    textRect.anchorMax = new Vector2(1f, 0f);
                    textRect.pivot = new Vector2(1f, 1f);
                    textRect.anchoredPosition = new Vector2(-8f, -4f);
                }
                textRect.sizeDelta = new Vector2(120f, 24f);

                _percentText = textObj.GetComponent<TextMeshProUGUI>();
                _percentText.font = font;
                _percentText.fontSize = 14;
                _percentText.alignment = isBottom ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.TopRight;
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
            InvalidateCheckpointCache();
            _rootObject.SetActive(settings.Enabled);
        }

        public Vector2 GetEditHitSize()
        {
            if (_rootRect == null)
            {
                return new Vector2(300f, 28f);
            }

            return new Vector2(
                Mathf.Max(160f, _rootRect.sizeDelta.x + 16f),
                Mathf.Max(28f, _rootRect.sizeDelta.y + 16f));
        }

        public void ApplyLiveSize(ProgressBarSettings settings, float width, float height)
        {
            if (settings == null || _rootRect == null || settings.FullWidth)
            {
                return;
            }

            float clampedW = Mathf.Clamp(Mathf.Round(width), 160f, 1920f);
            float clampedH = Mathf.Clamp(Mathf.Round(height), 2f, 24f);
            settings.Width = clampedW;
            settings.Height = clampedH;
            _rootRect.sizeDelta = new Vector2(clampedW, clampedH);
        }

        public void Update(ProgressBarSettings settings, DisplayDataProvider data, float deltaTime, bool isEditing, bool? enabledOverride = null)
        {
            if (_rootObject == null || settings == null)
            {
                return;
            }

            bool effectiveEnabled = isEditing ? settings.Enabled : (enabledOverride ?? settings.Enabled);
            if (_rootObject.activeSelf != effectiveEnabled)
            {
                _rootObject.SetActive(effectiveEnabled);
            }

            if (!effectiveEnabled)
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

            UpdateCheckpointMarkers(settings, data, isEditing);
            UpdateBestMarker(settings, data, isEditing);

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
                _checkpointContainer = null;
                _bestPinRect = null;
                _bestPinImage = null;
                _percentText = null;
            }

            _checkpointTicks.Clear();
            _checkpointTickImages.Clear();
            EditBox = null;
            ResizeHandle = null;
            _displayedProgress = 0f;
            _lastDisplayedTenths = -1;
            InvalidateCheckpointCache();
        }

        private void InvalidateCheckpointCache()
        {
            _cachedCheckpointFloorCount = -1;
            _cachedFirstFloor = null;
            _cachedSongLength = -1d;
        }

        private void UpdateCheckpointMarkers(ProgressBarSettings settings, DisplayDataProvider data, bool isEditing)
        {
            if (_checkpointContainer == null)
            {
                return;
            }

            if (!settings.ShowCheckpointMarkers)
            {
                if (_checkpointContainer.gameObject.activeSelf)
                {
                    _checkpointContainer.gameObject.SetActive(false);
                }
                return;
            }

            if (!_checkpointContainer.gameObject.activeSelf)
            {
                _checkpointContainer.gameObject.SetActive(true);
            }

            Color cpColor = ResolveCheckpointColor(settings);
            for (int i = 0; i < _checkpointTickImages.Count; i++)
            {
                if (_checkpointTickImages[i] != null)
                {
                    _checkpointTickImages[i].color = cpColor;
                }
            }

            if (isEditing && (data == null || !data.IsInGame))
            {
                // 편집 중 맵 밖에서도 마커 모양을 확인할 수 있도록 35%, 70% 샘플 2개를 보여줍니다.
                if (_cachedCheckpointFloorCount != -99)
                {
                    _cachedCheckpointFloorCount = -99;
                    SetCheckpointPositions(new[] { 0.35f, 0.70f });
                }
                return;
            }

            var lm = scrLevelMaker.instance;
            var floors = (data != null && data.IsInGame && lm != null) ? lm.listFloors : null;
            int floorCount = floors != null ? floors.Count : 0;
            scrFloor firstFloor = floorCount > 0 ? floors[0] : null;
            double songLen = data != null ? data.SongLength : 0d;

            if (floorCount == _cachedCheckpointFloorCount &&
                firstFloor == _cachedFirstFloor &&
                settings.Mode == _cachedCheckpointMode &&
                Math.Abs(songLen - _cachedSongLength) < 0.05d)
            {
                return;
            }

            _cachedCheckpointFloorCount = floorCount;
            _cachedFirstFloor = firstFloor;
            _cachedCheckpointMode = settings.Mode;
            _cachedSongLength = songLen;

            if (floorCount <= 1)
            {
                SetCheckpointPositions(null);
                return;
            }

            var positions = new List<float>(8);
            int totalTiles = floorCount - 1;

            for (int i = 1; i < floorCount; i++)
            {
                scrFloor floor = floors[i];
                if (floor == null)
                {
                    continue;
                }

                bool isCp = false;
                try
                {
                    isCp = floor.floorIcon == FloorIcon.Checkpoint || floor.GetComponent<ffxCheckpoint>() != null;
                }
                catch
                {
                    isCp = false;
                }

                if (!isCp)
                {
                    continue;
                }

                float norm;
                if (settings.Mode == ProgressBarMode.SongTime && songLen > 0.01d && floor.entryTime > 0d)
                {
                    norm = Mathf.Clamp01((float)(floor.entryTime / songLen));
                }
                else
                {
                    norm = Mathf.Clamp01((float)i / totalTiles);
                }

                if (norm > 0.005f && norm < 0.995f)
                {
                    positions.Add(norm);
                }
            }

            SetCheckpointPositions(positions);
        }

        private void SetCheckpointPositions(IList<float> normalizedPositions)
        {
            int needed = normalizedPositions != null ? normalizedPositions.Count : 0;

            while (_checkpointTicks.Count < needed)
            {
                var tickObj = new GameObject($"CpTick_{_checkpointTicks.Count}", typeof(RectTransform), typeof(Image));
                tickObj.transform.SetParent(_checkpointContainer, false);
                var rect = tickObj.GetComponent<RectTransform>();
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(2f, 4f);
                var img = tickObj.GetComponent<Image>();
                img.color = CheckpointMarkerColor;
                img.raycastTarget = false;
                _checkpointTicks.Add(rect);
                _checkpointTickImages.Add(img);
            }

            for (int i = 0; i < _checkpointTicks.Count; i++)
            {
                bool active = i < needed;
                var rect = _checkpointTicks[i];
                if (rect.gameObject.activeSelf != active)
                {
                    rect.gameObject.SetActive(active);
                }

                if (active)
                {
                    float x = normalizedPositions[i];
                    rect.anchorMin = new Vector2(x, 0f);
                    rect.anchorMax = new Vector2(x, 1f);
                    rect.anchoredPosition = Vector2.zero;
                }
            }
        }

        private void UpdateBestMarker(ProgressBarSettings settings, DisplayDataProvider data, bool isEditing)
        {
            if (_bestPinRect == null)
            {
                return;
            }

            if (!settings.ShowBestMarker)
            {
                if (_bestPinRect.gameObject.activeSelf)
                {
                    _bestPinRect.gameObject.SetActive(false);
                }
                return;
            }

            float bestRatio = (data != null && data.IsInGame)
                ? Mathf.Clamp01(data.BestProgressPercent * 0.01f)
                : (isEditing ? 0.78f : 0f);

            bool showBest = bestRatio > 0.005f;
            if (_bestPinRect.gameObject.activeSelf != showBest)
            {
                _bestPinRect.gameObject.SetActive(showBest);
            }

            if (showBest)
            {
                _bestPinRect.anchorMin = new Vector2(bestRatio, 0f);
                _bestPinRect.anchorMax = new Vector2(bestRatio, 1f);
                _bestPinRect.anchoredPosition = Vector2.zero;
                if (_bestPinImage != null)
                {
                    _bestPinImage.color = ResolveBestPinColor(settings);
                }
            }
        }

        private static Color ResolveCheckpointColor(ProgressBarSettings settings)
        {
            Color c = ParseHex(settings != null ? settings.CheckpointColorHex : null, CheckpointMarkerColor);
            c.a = 0.95f;
            return c;
        }

        private static Color ResolveBestPinColor(ProgressBarSettings settings)
        {
            Color c = ParseHex(settings != null ? settings.BestPinColorHex : null, BestPinColor);
            c.a = 1f;
            return c;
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
