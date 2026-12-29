using System;
using System.Collections.Generic;
using BetterAdofai.Core;
using TMPro;
using UnityEngine;

namespace BetterAdofai.Modules.Display
{
    /// <summary>
    /// 화면 중앙 상단에 연속 정확(또는 절대 정확) 콤보를 표시하는 UGUI 카운터.
    /// 콤보 상승 시 탄성 팝 + 상향 반동 + 화이트 플래시 애니메이션과
    /// 전체 타일 진행 비율(0%~100%) 기반 3단 그라데이션 색상을 지원합니다.
    /// </summary>
    internal sealed class ComboCounterView
    {
        private const float PopDuration = 0.22f;
        private const float FlashDuration = 0.11f;
        private const float BreakDuration = 0.18f;

        private GameObject _rootObject;
        private RectTransform _rootRect;
        private RectTransform _animRect;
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

        private float _popTimer;
        private float _popPeakScale = 1.28f;
        private float _flashTimer;
        private float _breakTimer;
        private int _breakDisplayValue;
        private Color _currentColor = Color.white;

        public int CurrentCombo => _currentCombo;
        public int MaxCombo => _maxCombo;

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

            int fontSize = Mathf.Clamp(settings.FontSize, 14, 128);
            int labelSize = Mathf.Max(11, Mathf.RoundToInt(fontSize * 0.34f));
            float totalHeight = settings.ShowLabel ? fontSize + labelSize + 14f : fontSize + 10f;
            _rootRect.sizeDelta = new Vector2(420f, totalHeight);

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
            _animRect.sizeDelta = new Vector2(420f, totalHeight);

            _sharedEffectMaterial = DisplayModule.CreateTmpEffectMaterial(
                font != null ? font.material : null,
                settings.Outline,
                settings.Shadow);

            var countObj = new GameObject("ComboCount", typeof(RectTransform), typeof(TextMeshProUGUI));
            countObj.transform.SetParent(_animRect, false);
            var countRect = countObj.GetComponent<RectTransform>();
            countRect.anchorMin = new Vector2(0.5f, 1f);
            countRect.anchorMax = new Vector2(0.5f, 1f);
            countRect.pivot = new Vector2(0.5f, 1f);
            countRect.anchoredPosition = Vector2.zero;
            countRect.sizeDelta = new Vector2(420f, fontSize + 10f);

            _countText = countObj.GetComponent<TextMeshProUGUI>();
            ConfigureText(_countText, font, fontSize, Color.white);
            _countText.text = string.Empty;

            if (settings.ShowLabel)
            {
                var labelObj = new GameObject("ComboLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelObj.transform.SetParent(_animRect, false);
                var labelRect = labelObj.GetComponent<RectTransform>();
                labelRect.anchorMin = new Vector2(0.5f, 1f);
                labelRect.anchorMax = new Vector2(0.5f, 1f);
                labelRect.pivot = new Vector2(0.5f, 1f);
                labelRect.anchoredPosition = new Vector2(0f, -(fontSize + 2f));
                labelRect.sizeDelta = new Vector2(420f, labelSize + 8f);

                _labelText = labelObj.GetComponent<TextMeshProUGUI>();
                ConfigureText(_labelText, font, labelSize, new Color(1f, 1f, 1f, 0.78f));
                _labelText.text = "COMBO";
            }

            _displayedCombo = -1;
            _rootObject.SetActive(false);
        }

        /// <summary>
        /// 매 프레임 판정 이력에서 콤보를 갱신하고, 표시 여부·그라데이션 색상·애니메이션을 적용합니다.
        /// </summary>
        public void Update(ComboCounterSettings settings, bool isInGame, int totalTiles, float deltaTime, bool showOutsideGame)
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

            if (!settings.Enabled)
            {
                if (_rootObject.activeSelf)
                {
                    _rootObject.SetActive(false);
                }
                return;
            }

            float dt = deltaTime > 0f && deltaTime < 0.25f ? deltaTime : Time.unscaledDeltaTime;

            // 메뉴 등에서 "게임 플레이 중에만 표시"가 꺼져 있을 때 설정 확인용 샘플을 보여줍니다.
            if (!isInGame && showOutsideGame)
            {
                ApplyStaticVisual(settings, 128, 0.5f);
                return;
            }

            if (_currentCombo > prevCombo)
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
            else if (_currentCombo == 0 && prevCombo > 0)
            {
                _popTimer = 0f;
                _flashTimer = 0f;
                if (settings.AnimationEnabled)
                {
                    _breakDisplayValue = prevCombo;
                    _breakTimer = BreakDuration;
                }
                else
                {
                    _breakTimer = 0f;
                }
            }

            bool isBreaking = _breakTimer > 0f && _currentCombo == 0;
            bool visible = _currentCombo > 0 || isBreaking;

            if (_rootObject.activeSelf != visible)
            {
                _rootObject.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            int shownValue = isBreaking ? _breakDisplayValue : _currentCombo;
            if (_displayedCombo != shownValue)
            {
                _displayedCombo = shownValue;
                _countText.text = shownValue.ToString();
            }

            float ratio = ComputeProgressRatio(shownValue, totalTiles);
            _currentColor = EvaluateGradientColor(settings, ratio);

            if (!settings.AnimationEnabled)
            {
                _animRect.localScale = Vector3.one;
                _animRect.anchoredPosition = Vector2.zero;
                _canvasGroup.alpha = 1f;
                ApplyColor(_currentColor);
                return;
            }

            if (isBreaking)
            {
                _breakTimer = Mathf.Max(0f, _breakTimer - dt);
                float t = 1f - (_breakTimer / BreakDuration);
                float ease = t * t;
                float scale = Mathf.Lerp(1f, 0.72f, ease);
                _animRect.localScale = new Vector3(scale, scale, 1f);
                _animRect.anchoredPosition = new Vector2(0f, -10f * ease);
                _canvasGroup.alpha = 1f - ease;
                ApplyColor(_currentColor);

                if (_breakTimer <= 0f)
                {
                    _rootObject.SetActive(false);
                }
                return;
            }

            _canvasGroup.alpha = 1f;

            if (_popTimer > 0f)
            {
                _popTimer = Mathf.Max(0f, _popTimer - dt);
                float norm = 1f - (_popTimer / PopDuration);
                // 빠른 탄성 복귀 (cubic ease-out + 살짝 아래로 눌렸다 복원되는 감쇠)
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
                _canvasGroup = null;
                _countText = null;
                _labelText = null;
            }

            _displayedCombo = -1;
        }

        internal static Color EvaluateGradientColor(ComboCounterSettings settings, float t)
        {
            Color start = ParseHex(settings != null ? settings.StartColorHex : null, Color.white);
            if (settings == null || !settings.GradientEnabled)
            {
                return start;
            }

            Color mid = ParseHex(settings.MidColorHex, new Color(0.345f, 0.651f, 1f, 1f));
            Color end = ParseHex(settings.EndColorHex, new Color(0.941f, 0.392f, 0.286f, 1f));

            float clamped = Mathf.Clamp01(t);
            return clamped <= 0.5f
                ? Color.Lerp(start, mid, clamped * 2f)
                : Color.Lerp(mid, end, (clamped - 0.5f) * 2f);
        }

        private void ApplyStaticVisual(ComboCounterSettings settings, int sampleCombo, float sampleRatio)
        {
            if (!_rootObject.activeSelf)
            {
                _rootObject.SetActive(true);
            }

            if (_displayedCombo != sampleCombo)
            {
                _displayedCombo = sampleCombo;
                _countText.text = sampleCombo.ToString();
            }

            _animRect.localScale = Vector3.one;
            _animRect.anchoredPosition = Vector2.zero;
            _canvasGroup.alpha = 1f;
            ApplyColor(EvaluateGradientColor(settings, sampleRatio));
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
            text.fontSize = fontSize;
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
