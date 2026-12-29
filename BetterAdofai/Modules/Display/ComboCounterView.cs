using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Display
{
    /// <summary>
    /// 화면 중앙 상단에 연속 정확(또는 절대 정확) 콤보를 표시하는 UGUI 카운터.
    /// 기본 상태에서도 0을 표시하며, 콤보 상승 시 탄성 팝 + 상향 반동 + 화이트 플래시,
    /// 초기화 시 눌림 복귀 애니메이션과 전체 타일 진행 비율(0%~100%) 기반 3단 그라데이션을 지원합니다.
    /// </summary>
    internal sealed class ComboCounterView
    {
        private const float PopDuration = 0.22f;
        private const float FlashDuration = 0.11f;
        private const float BreakDuration = 0.18f;

        private GameObject _rootObject;
        private RectTransform _rootRect;
        private RectTransform _animRect;
        private RectTransform _countRect;
        private RectTransform _labelRect;
        private CanvasGroup _canvasGroup;
        private Material _sharedEffectMaterial;
        private TextMeshProUGUI _countText;
        private TextMeshProUGUI _labelText;

        private int _lastObservedHitCount = -1;
        private int _lastObservedFatalFails = -1;
        private ComboMode _lastObservedMode = ComboMode.Perfect;
        private int _currentCombo;
        private int _maxCombo;
        private int _displayedCombo = -1;
        private string _displayedLabel;

        private float _popTimer;
        private float _popPeakScale = 1.28f;
        private float _flashTimer;
        private float _breakTimer;
        private Color _currentColor = Color.white;

        public int CurrentCombo => _currentCombo;
        public int MaxCombo => _maxCombo;
        public GameObject RootObject => _rootObject;
        public RectTransform RootRect => _rootRect;
        public Image EditBox { get; set; }
        public Image ResizeHandle { get; set; }

        public void Rebuild(RectTransform overlayRoot, ComboCounterSettings settings, TMP_FontAsset font)
        {
            Destroy();

            if (overlayRoot == null || settings == null)
            {
                return;
            }

            _rootObject = new GameObject("Display_ComboCounter", typeof(RectTransform), typeof(CanvasGroup));
            _rootObject.transform.SetParent(overlayRoot, false);

            _rootRect = _rootObject.GetComponent<RectTransform>();
            _rootRect.anchorMin = new Vector2(0.5f, 1f);
            _rootRect.anchorMax = new Vector2(0.5f, 1f);
            _rootRect.pivot = new Vector2(0.5f, 1f);
            _rootRect.anchoredPosition = new Vector2(settings.OffsetX, settings.OffsetY);

            _canvasGroup = _rootObject.GetComponent<CanvasGroup>();
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;

            var animObj = new GameObject("ComboAnimRoot", typeof(RectTransform));
            animObj.transform.SetParent(_rootRect, false);
            _animRect = animObj.GetComponent<RectTransform>();
            _animRect.anchorMin = new Vector2(0.5f, 0.5f);
            _animRect.anchorMax = new Vector2(0.5f, 0.5f);
            _animRect.pivot = new Vector2(0.5f, 0.5f);
            _animRect.anchoredPosition = Vector2.zero;

            _sharedEffectMaterial = DisplayModule.CreateTmpEffectMaterial(
                font != null ? font.material : null,
                settings.Outline,
                settings.Shadow);

            var countObj = new GameObject("ComboCount", typeof(RectTransform), typeof(TextMeshProUGUI));
            countObj.transform.SetParent(_animRect, false);
            _countRect = countObj.GetComponent<RectTransform>();
            _countRect.anchorMin = new Vector2(0.5f, 1f);
            _countRect.anchorMax = new Vector2(0.5f, 1f);
            _countRect.pivot = new Vector2(0.5f, 1f);
            _countRect.anchoredPosition = Vector2.zero;

            _countText = countObj.GetComponent<TextMeshProUGUI>();
            ConfigureText(_countText, font, settings.FontSize, Color.white);
            _countText.text = "0";

            if (settings.ShowLabel)
            {
                var labelObj = new GameObject("ComboLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelObj.transform.SetParent(_animRect, false);
                _labelRect = labelObj.GetComponent<RectTransform>();
                _labelRect.anchorMin = new Vector2(0.5f, 1f);
                _labelRect.anchorMax = new Vector2(0.5f, 1f);
                _labelRect.pivot = new Vector2(0.5f, 1f);

                _labelText = labelObj.GetComponent<TextMeshProUGUI>();
                ConfigureText(_labelText, font, ComputeLabelSize(settings.FontSize), new Color(1f, 1f, 1f, 0.78f));
                _displayedLabel = settings.LabelText ?? string.Empty;
                _labelText.text = _displayedLabel;
            }

            ApplyLayoutSizes(settings.FontSize, settings.ShowLabel);
            _displayedCombo = 0;
            _rootObject.SetActive(settings.Enabled);
        }

        public void ApplyLiveFontSize(ComboCounterSettings settings, int fontSize)
        {
            if (settings == null || _countText == null)
            {
                return;
            }

            int clamped = Mathf.Clamp(fontSize, 14, 128);
            settings.FontSize = clamped;
            _countText.fontSize = clamped;
            if (_labelText != null)
            {
                _labelText.fontSize = ComputeLabelSize(clamped);
            }

            ApplyLayoutSizes(clamped, settings.ShowLabel);
        }

        public Vector2 GetEditHitSize()
        {
            float countW = _countText != null ? _countText.preferredWidth : 80f;
            float labelW = _labelText != null && !string.IsNullOrEmpty(_labelText.text) ? _labelText.preferredWidth : 0f;
            float w = Mathf.Max(140f, Mathf.Max(countW, labelW) + 32f);
            float h = _rootRect != null ? Mathf.Max(52f, _rootRect.sizeDelta.y + 12f) : 72f;
            return new Vector2(w, h);
        }

        /// <summary>
        /// 매 프레임 판정 이력에서 콤보를 갱신하고, 0 포함 상시 표시·그라데이션 색상·애니메이션을 적용합니다.
        /// </summary>
        public void Update(ComboCounterSettings settings, bool isInGame, int totalTiles, float deltaTime, bool isEditing, bool? enabledOverride = null)
        {
            if (settings == null)
            {
                return;
            }

            int prevCombo = _currentCombo;
            SyncComboState(settings.Mode, isInGame);

            if (_rootObject == null || _countText == null)
            {
                return;
            }

            bool visible = isEditing ? settings.Enabled : (enabledOverride ?? settings.Enabled);
            if (_rootObject.activeSelf != visible)
            {
                _rootObject.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            // 편집기나 설정에서 문구가 변경된 경우 즉시 반영
            if (_labelText != null)
            {
                string targetLabel = settings.LabelText ?? string.Empty;
                if (!string.Equals(_displayedLabel, targetLabel, StringComparison.Ordinal))
                {
                    _displayedLabel = targetLabel;
                    _labelText.text = targetLabel;
                }
            }

            float dt = deltaTime > 0f && deltaTime < 0.25f ? deltaTime : Time.unscaledDeltaTime;

            if (!isEditing && _currentCombo > prevCombo)
            {
                _breakTimer = 0f;
                if (settings.AnimationEnabled)
                {
                    bool isMilestone = _currentCombo >= 50 && (_currentCombo % 50 == 0);
                    _popPeakScale = isMilestone ? 1.42f : 1.28f;
                    _popTimer = PopDuration;
                    _flashTimer = FlashDuration;
                }
                else
                {
                    _popTimer = 0f;
                    _flashTimer = 0f;
                }
            }
            else if (!isEditing && _currentCombo == 0 && prevCombo > 0)
            {
                _popTimer = 0f;
                _flashTimer = 0f;
                _breakTimer = settings.AnimationEnabled ? BreakDuration : 0f;
            }

            int shownValue = isInGame ? _currentCombo : 0;
            if (_displayedCombo != shownValue)
            {
                _displayedCombo = shownValue;
                _countText.text = shownValue.ToString();
            }

            float ratio = shownValue > 0 ? ComputeProgressRatio(shownValue, totalTiles) : 0f;
            _currentColor = EvaluateGradientColor(settings, ratio);

            if (!settings.AnimationEnabled || isEditing)
            {
                _animRect.localScale = Vector3.one;
                _animRect.anchoredPosition = Vector2.zero;
                _canvasGroup.alpha = 1f;
                ApplyColor(_currentColor);
                return;
            }

            if (_breakTimer > 0f && shownValue == 0)
            {
                _breakTimer = Mathf.Max(0f, _breakTimer - dt);
                float t = 1f - (_breakTimer / BreakDuration);
                // 0으로 초기화 시 살짝 눌렸다가 1.0 크기로 복귀 (0은 계속 유지)
                float dip = Mathf.Sin(t * Mathf.PI);
                float scale = 1f - 0.16f * dip;
                _animRect.localScale = new Vector3(scale, scale, 1f);
                _animRect.anchoredPosition = new Vector2(0f, -6f * dip);
                _canvasGroup.alpha = Mathf.Lerp(0.65f, 1f, t);
                ApplyColor(_currentColor);
                return;
            }

            _canvasGroup.alpha = 1f;

            if (_popTimer > 0f)
            {
                _popTimer = Mathf.Max(0f, _popTimer - dt);
                float norm = 1f - (_popTimer / PopDuration);
                float inv = 1f - norm;
                float scale = 1f + (_popPeakScale - 1f) * inv * inv * Mathf.Cos(norm * Mathf.PI * 0.5f);
                float kickY = 10f * inv * inv;
                _animRect.localScale = new Vector3(scale, scale, 1f);
                _animRect.anchoredPosition = new Vector2(0f, kickY);
            }
            else
            {
                _animRect.localScale = Vector3.one;
                _animRect.anchoredPosition = Vector2.zero;
            }

            Color tinted = _currentColor;
            if (_flashTimer > 0f)
            {
                _flashTimer = Mathf.Max(0f, _flashTimer - dt);
                float flashStrength = (_flashTimer / FlashDuration) * 0.42f;
                tinted = Color.Lerp(_currentColor, Color.white, flashStrength);
            }

            ApplyColor(tinted);
        }

        public void Destroy()
        {
            if (_sharedEffectMaterial != null)
            {
                UnityEngine.Object.Destroy(_sharedEffectMaterial);
                _sharedEffectMaterial = null;
            }

            if (_rootObject != null)
            {
                UnityEngine.Object.Destroy(_rootObject);
                _rootObject = null;
                _rootRect = null;
                _animRect = null;
                _countRect = null;
                _labelRect = null;
                _canvasGroup = null;
                _countText = null;
                _labelText = null;
            }

            EditBox = null;
            ResizeHandle = null;
            _displayedCombo = -1;
            _displayedLabel = null;
        }

        internal static Color EvaluateGradientColor(ComboCounterSettings settings, float t)
        {
            Color fallback = ParseHex(settings != null ? settings.StartColorHex : null, Color.white);
            if (settings == null || !settings.GradientEnabled)
            {
                return fallback;
            }

            var stops = settings.GradientStops;
            if (stops == null || stops.Count == 0)
            {
                Color mid = ParseHex(settings.MidColorHex, new Color(0.345f, 0.651f, 1f, 1f));
                Color end = ParseHex(settings.EndColorHex, new Color(0.941f, 0.392f, 0.286f, 1f));
                float clamped01 = Mathf.Clamp01(t);
                return clamped01 <= 0.5f
                    ? Color.Lerp(fallback, mid, clamped01 * 2f)
                    : Color.Lerp(mid, end, (clamped01 - 0.5f) * 2f);
            }

            if (stops.Count == 1)
            {
                return ParseHex(stops[0].ColorHex, fallback);
            }

            float pct = Mathf.Clamp01(t) * 100f;
            float lowPct = -1f;
            int lowIdx = -1;
            float highPct = 101f;
            int highIdx = -1;
            float minPct = float.MaxValue;
            int minIdx = 0;
            float maxPct = float.MinValue;
            int maxIdx = 0;

            for (int i = 0; i < stops.Count; i++)
            {
                var stop = stops[i];
                if (stop == null) continue;
                float p = Mathf.Clamp(stop.Percent, 0f, 100f);

                if (p < minPct) { minPct = p; minIdx = i; }
                if (p > maxPct) { maxPct = p; maxIdx = i; }

                if (p <= pct && p >= lowPct)
                {
                    lowPct = p;
                    lowIdx = i;
                }

                if (p >= pct && p <= highPct)
                {
                    highPct = p;
                    highIdx = i;
                }
            }

            if (lowIdx < 0)
            {
                return ParseHex(stops[minIdx].ColorHex, fallback);
            }

            if (highIdx < 0)
            {
                return ParseHex(stops[maxIdx].ColorHex, fallback);
            }

            Color lowColor = ParseHex(stops[lowIdx].ColorHex, fallback);
            if (lowIdx == highIdx || Mathf.Approximately(lowPct, highPct))
            {
                return lowColor;
            }

            Color highColor = ParseHex(stops[highIdx].ColorHex, fallback);
            float segT = Mathf.Clamp01((pct - lowPct) / (highPct - lowPct));
            return Color.Lerp(lowColor, highColor, segT);
        }

        private void ApplyLayoutSizes(int fontSize, bool showLabel)
        {
            int clamped = Mathf.Clamp(fontSize, 14, 128);
            int labelSize = ComputeLabelSize(clamped);
            float totalHeight = showLabel ? clamped + labelSize + 14f : clamped + 10f;

            if (_rootRect != null)
            {
                _rootRect.sizeDelta = new Vector2(460f, totalHeight);
            }

            if (_animRect != null)
            {
                _animRect.sizeDelta = new Vector2(460f, totalHeight);
            }

            if (_countRect != null)
            {
                _countRect.sizeDelta = new Vector2(460f, clamped + 10f);
            }

            if (_labelRect != null)
            {
                _labelRect.anchoredPosition = new Vector2(0f, -(clamped + 2f));
                _labelRect.sizeDelta = new Vector2(460f, labelSize + 8f);
            }
        }

        private static int ComputeLabelSize(int fontSize)
        {
            return Mathf.Max(12, Mathf.RoundToInt(fontSize * 0.34f));
        }

        private void ApplyColor(Color mainColor)
        {
            _countText.color = mainColor;
            if (_labelText != null)
            {
                Color sub = Color.Lerp(mainColor, Color.white, 0.35f);
                sub.a = 0.78f;
                _labelText.color = sub;
            }
        }

        private void SyncComboState(ComboMode mode, bool isInGame)
        {
            if (!isInGame)
            {
                ResetTracking(mode);
                return;
            }

            var ctrl = scrController.instance;
            if (ctrl != null && (ctrl.state == States.Fail || ctrl.state == States.Fail2))
            {
                _currentCombo = 0;
                return;
            }

            var trackers = scrMistakesManager.marginTrackers;
            List<HitMargin> hits = null;
            if (trackers != null && trackers.Length > 0 && trackers[0] != null)
            {
                hits = trackers[0].hitMargins;
            }

            int hitCount = hits != null ? hits.Count : 0;
            int fatalFails = JudgementCounterView.FatalFailTotal;

            if (hitCount == 0)
            {
                ResetTracking(mode);
                _lastObservedHitCount = 0;
                _lastObservedFatalFails = fatalFails;
                return;
            }

            if (fatalFails != _lastObservedFatalFails)
            {
                _lastObservedFatalFails = fatalFails;
                if (fatalFails > 0)
                {
                    _currentCombo = 0;
                }
            }

            bool fullRescan = _lastObservedHitCount < 0 ||
                              hitCount < _lastObservedHitCount ||
                              mode != _lastObservedMode;

            if (fullRescan)
            {
                _currentCombo = 0;
                _maxCombo = 0;
                _lastObservedMode = mode;
                for (int i = 0; i < hitCount; i++)
                {
                    ApplyHit(hits[i], mode);
                }
            }
            else if (hitCount > _lastObservedHitCount)
            {
                for (int i = _lastObservedHitCount; i < hitCount; i++)
                {
                    ApplyHit(hits[i], mode);
                }
            }

            _lastObservedHitCount = hitCount;
        }

        private void ResetTracking(ComboMode mode)
        {
            _currentCombo = 0;
            _maxCombo = 0;
            _lastObservedHitCount = -1;
            _lastObservedFatalFails = 0;
            _lastObservedMode = mode;
            _popTimer = 0f;
            _flashTimer = 0f;
            _breakTimer = 0f;
        }

        private void ApplyHit(HitMargin hit, ComboMode mode)
        {
            switch (hit)
            {
                case HitMargin.XPerfect:
                    _currentCombo++;
                    if (_currentCombo > _maxCombo) _maxCombo = _currentCombo;
                    break;
                case HitMargin.PerfectMinus:
                case HitMargin.PerfectPlus:
                    if (mode == ComboMode.Perfect)
                    {
                        _currentCombo++;
                        if (_currentCombo > _maxCombo) _maxCombo = _currentCombo;
                    }
                    else
                    {
                        _currentCombo = 0;
                    }
                    break;
                case HitMargin.Auto:
                case HitMargin.Midspin:
                case HitMargin.OverPress:
                    // 자동/미드스핀/초과 입력(비치명)은 콤보를 유지합니다.
                    break;
                default:
                    _currentCombo = 0;
                    break;
            }
        }

        private static float ComputeProgressRatio(int combo, int totalTiles)
        {
            int denom = totalTiles > 0 ? totalTiles : 100;
            return Mathf.Clamp01((float)combo / denom);
        }

        private void ConfigureText(TextMeshProUGUI text, TMP_FontAsset font, int fontSize, Color color)
        {
            text.font = font;
            text.fontSize = Mathf.Clamp(fontSize, 12, 128);
            text.alignment = TextAlignmentOptions.Top;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.color = color;

            if (_sharedEffectMaterial != null)
            {
                text.fontSharedMaterial = _sharedEffectMaterial;
                text.UpdateMeshPadding();
            }
        }

        private static Color ParseHex(string hex, Color fallback)
        {
            return !string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex.Trim(), out Color c)
                ? c
                : fallback;
        }
    }
}
