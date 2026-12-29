using System;
using BetterAdofai.Core;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Display
{
    [ModulePatch(typeof(DisplayModule))]
    [HarmonyPatch(typeof(scrController), "FailAction")]
    internal static class JudgementFailTrackPatch
    {
        private static void Postfix(scrController __instance, bool overload)
        {
            if (__instance == null || __instance.noFail)
            {
                return;
            }

            JudgementCounterView.RecordFatalFail(overload);
        }
    }

    [ModulePatch(typeof(DisplayModule))]
    [HarmonyPatch(typeof(scrMistakesManager), "Reset")]
    internal static class JudgementResetTrackPatch
    {
        private static void Postfix()
        {
            JudgementCounterView.ResetFatalFails();
        }
    }

    [ModulePatch(typeof(DisplayModule))]
    [HarmonyPatch(typeof(scrController), "Start_Rewind")]
    internal static class JudgementRewindTrackPatch
    {
        private static void Postfix()
        {
            JudgementCounterView.ResetFatalFails();
        }
    }

    /// <summary>
    /// 화면 하단 판정 표시 아래에 최대 11개 판정별 횟수를 나란히 표시하는 UGUI 카운터.
    /// 하단 판정 바와 동일한 방향(좌: 빠름 / 우: 느림):
    /// 기본: 과부하, 빠름!!, 빠름!, 빠름, 정확, 느림, 느림!, 느림!!, 놓침
    /// 절대 정확 분리 시: 과부하, 빠름!!, 빠름!, 빠름, 정확-, 절대 정확, 정확+, 느림, 느림!, 느림!!, 놓침
    /// </summary>
    internal sealed class JudgementCounterView
    {
        internal const int SlotCount = 11;
        internal const int CenterSlotIndex = 5;

        private readonly struct SlotSpec
        {
            public readonly string LabelKey;
            public readonly HitMargin ColorMargin;
            public readonly bool IsCenterSlot;
            public readonly Color FallbackColor;

            public SlotSpec(string labelKey, HitMargin colorMargin, string fallbackHex, bool isCenterSlot = false)
            {
                LabelKey = labelKey;
                ColorMargin = colorMargin;
                IsCenterSlot = isCenterSlot;
                FallbackColor = ColorUtility.TryParseHtmlString(fallbackHex, out Color c) ? c : Color.white;
            }
        }

        private static readonly SlotSpec[] Slots =
        {
            new SlotSpec("display.judge.overload", HitMargin.FailOverload, "#FF2E63"),
            new SlotSpec("display.judge.too_early", HitMargin.TooEarly, "#ED3E3E"),
            new SlotSpec("display.judge.very_early", HitMargin.VeryEarly, "#FF6F4E"),
            new SlotSpec("display.judge.early", HitMargin.EarlyPerfect, "#D6FF4E"),
            new SlotSpec("display.judge.perfect_minus", HitMargin.PerfectMinus, "#62FF4E"),
            new SlotSpec("display.judge.perfect", HitMargin.XPerfect, "#62FF4E", isCenterSlot: true),
            new SlotSpec("display.judge.perfect_plus", HitMargin.PerfectPlus, "#62FF4E"),
            new SlotSpec("display.judge.late", HitMargin.LatePerfect, "#D6FF4E"),
            new SlotSpec("display.judge.very_late", HitMargin.VeryLate, "#FF6F4E"),
            new SlotSpec("display.judge.too_late", HitMargin.TooLate, "#ED3E3E"),
            new SlotSpec("display.judge.miss", HitMargin.FailMiss, "#FF4D4D")
        };

        internal static string GetSlotLabelKey(int slotIndex, bool showXPerfect)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length)
            {
                return string.Empty;
            }

            if (slotIndex == CenterSlotIndex && showXPerfect)
            {
                return "display.judge.xperfect";
            }

            return Slots[slotIndex].LabelKey;
        }

        private static int _fatalMissCount;
        private static int _fatalOverloadCount;

        internal static int FatalFailTotal => _fatalMissCount + _fatalOverloadCount;

        private GameObject _rootObject;
        private RectTransform _rootRect;
        private Material _sharedEffectMaterial;
        private readonly TextMeshProUGUI[] _labelTexts = new TextMeshProUGUI[SlotCount];
        private readonly TextMeshProUGUI[] _countTexts = new TextMeshProUGUI[SlotCount];
        private readonly int[] _lastCounts = new int[SlotCount];
        private readonly float[] _slotWidths = new float[SlotCount];
        private readonly float[] _slotPositions = new float[SlotCount];
        private readonly int[] _visibleIndices = new int[SlotCount];
        private string _lastLocaleCode;
        private float _cachedContentWidth = 240f;

        public GameObject RootObject => _rootObject;
        public RectTransform RootRect => _rootRect;
        public Image EditBox { get; set; }
        public Image ResizeHandle { get; set; }

        internal static void RecordFatalFail(bool overload)
        {
            if (overload)
            {
                _fatalOverloadCount++;
            }
            else
            {
                _fatalMissCount++;
            }
        }

        internal static void ResetFatalFails()
        {
            _fatalMissCount = 0;
            _fatalOverloadCount = 0;
        }

        public void Rebuild(RectTransform overlayRoot, JudgementCounterSettings settings, TMP_FontAsset font)
        {
            Destroy();

            if (overlayRoot == null || settings == null)
            {
                return;
            }

            _rootObject = new GameObject("Display_JudgementCounter", typeof(RectTransform));
            _rootObject.transform.SetParent(overlayRoot, false);

            _rootRect = _rootObject.GetComponent<RectTransform>();
            var rootRect = _rootRect;
            rootRect.anchorMin = new Vector2(0.5f, 0f);
            rootRect.anchorMax = new Vector2(0.5f, 0f);
            rootRect.pivot = new Vector2(0.5f, 0f);
            rootRect.anchoredPosition = new Vector2(settings.OffsetX, settings.OffsetY);

            int fontSize = Mathf.Clamp(settings.FontSize, 10, 64);
            int labelFontSize = Mathf.Max(10, Mathf.RoundToInt(fontSize * 0.65f));
            float height = settings.ShowLabels ? fontSize + labelFontSize + 14f : fontSize + 10f;
            rootRect.sizeDelta = new Vector2(960f, height);

            _sharedEffectMaterial = DisplayModule.CreateTmpEffectMaterial(
                font != null ? font.material : null,
                settings.Outline,
                settings.Shadow);
            _lastLocaleCode = Loc.CurrentCode;

            for (int i = 0; i < Slots.Length; i++)
            {
                if (!settings.IsSlotVisible(i))
                {
                    _labelTexts[i] = null;
                    _countTexts[i] = null;
                    _lastCounts[i] = -1;
                    continue;
                }

                Color slotColor = ResolveSlotColor(i, settings);

                if (settings.ShowLabels)
                {
                    var labelObj = new GameObject($"JudgeLabel_{i}", typeof(RectTransform), typeof(TextMeshProUGUI));
                    labelObj.transform.SetParent(rootRect, false);
                    var lRect = labelObj.GetComponent<RectTransform>();
                    lRect.anchorMin = new Vector2(0.5f, 0f);
                    lRect.anchorMax = new Vector2(0.5f, 0f);
                    lRect.pivot = new Vector2(0.5f, 0f);
                    lRect.anchoredPosition = new Vector2(0f, fontSize + 6f);
                    lRect.sizeDelta = new Vector2(120f, labelFontSize + 8f);

                    var lText = labelObj.GetComponent<TextMeshProUGUI>();
                    ConfigureText(lText, font, labelFontSize, slotColor);
                    lText.text = Loc.T(GetSlotLabelKey(i, settings.ShowXPerfect));
                    _labelTexts[i] = lText;
                }
                else
                {
                    _labelTexts[i] = null;
                }

                var countObj = new GameObject($"JudgeCount_{i}", typeof(RectTransform), typeof(TextMeshProUGUI));
                countObj.transform.SetParent(rootRect, false);
                var cRect = countObj.GetComponent<RectTransform>();
                cRect.anchorMin = new Vector2(0.5f, 0f);
                cRect.anchorMax = new Vector2(0.5f, 0f);
                cRect.pivot = new Vector2(0.5f, 0f);
                cRect.anchoredPosition = Vector2.zero;
                cRect.sizeDelta = new Vector2(120f, fontSize + 8f);

                var cText = countObj.GetComponent<TextMeshProUGUI>();
                ConfigureText(cText, font, fontSize, slotColor);
                cText.text = "0";
                _countTexts[i] = cText;
                _lastCounts[i] = -1;
            }

            RepositionSlots(settings);
            _rootObject.SetActive(settings.Enabled);
        }

        public void ApplyLiveFontSize(JudgementCounterSettings settings, int fontSize)
        {
            if (settings == null || _rootRect == null)
            {
                return;
            }

            int clamped = Mathf.Clamp(fontSize, 10, 48);
            int labelFontSize = Mathf.Max(10, Mathf.RoundToInt(clamped * 0.65f));
            settings.FontSize = clamped;

            float height = settings.ShowLabels ? clamped + labelFontSize + 14f : clamped + 10f;
            _rootRect.sizeDelta = new Vector2(960f, height);

            for (int i = 0; i < Slots.Length; i++)
            {
                if (_countTexts[i] != null)
                {
                    _countTexts[i].fontSize = clamped;
                    _countTexts[i].rectTransform.sizeDelta = new Vector2(120f, clamped + 8f);
                }

                if (_labelTexts[i] != null)
                {
                    _labelTexts[i].fontSize = labelFontSize;
                    _labelTexts[i].rectTransform.sizeDelta = new Vector2(120f, labelFontSize + 8f);
                }
            }

            RepositionSlots(settings);
        }

        public Vector2 GetEditHitSize()
        {
            float w = Mathf.Max(180f, _cachedContentWidth + 32f);
            float h = _rootRect != null ? Mathf.Max(40f, _rootRect.sizeDelta.y + 12f) : 48f;
            return new Vector2(w, h);
        }

        public void Update(JudgementCounterSettings settings, bool isInGame, bool? enabledOverride = null, bool isEditing = false)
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

            bool layoutDirty = false;

            if (settings.ShowLabels && !string.Equals(_lastLocaleCode, Loc.CurrentCode, StringComparison.OrdinalIgnoreCase))
            {
                _lastLocaleCode = Loc.CurrentCode;
                for (int i = 0; i < Slots.Length; i++)
                {
                    if (_labelTexts[i] != null)
                    {
                        _labelTexts[i].text = Loc.T(GetSlotLabelKey(i, settings.ShowXPerfect));
                    }
                }
                layoutDirty = true;
            }

            int[] counts = ReadCounts(isInGame, settings.ShowXPerfect);
            for (int i = 0; i < Slots.Length; i++)
            {
                if (_countTexts[i] != null && _lastCounts[i] != counts[i])
                {
                    _lastCounts[i] = counts[i];
                    _countTexts[i].text = counts[i].ToString();
                    layoutDirty = true;
                }
            }

            if (layoutDirty)
            {
                RepositionSlots(settings);
            }
        }

        /// <summary>
        /// 켜져 있는 슬롯만 실제 렌더링 폭 기준으로 이웃 간 여백(Spacing)을 동일하게 배치합니다.
        /// 중앙 슬롯('정확' 또는 '절대 정확')이 켜져 있으면 해당 슬롯을 x=0에 고정해 좌우 대칭을 유지합니다.
        /// </summary>
        private void RepositionSlots(JudgementCounterSettings settings)
        {
            int fontSize = Mathf.Clamp(settings.FontSize, 10, 64);
            float gap = Mathf.Clamp(settings.Spacing, 2f, 80f);
            float minSlotWidth = fontSize * 0.62f;

            int visibleCount = 0;
            int centerVisPos = -1;

            for (int i = 0; i < Slots.Length; i++)
            {
                if (_countTexts[i] == null)
                {
                    continue;
                }

                float countW = _countTexts[i].preferredWidth;
                float labelW = (settings.ShowLabels && _labelTexts[i] != null) ? _labelTexts[i].preferredWidth : 0f;
                _slotWidths[i] = Mathf.Max(minSlotWidth, Mathf.Max(countW, labelW));

                if (i == CenterSlotIndex)
                {
                    centerVisPos = visibleCount;
                }

                _visibleIndices[visibleCount++] = i;
            }

            if (visibleCount == 0)
            {
                return;
            }

            if (centerVisPos >= 0)
            {
                int anchorSlot = _visibleIndices[centerVisPos];
                _slotPositions[anchorSlot] = 0f;

                for (int v = centerVisPos - 1; v >= 0; v--)
                {
                    int cur = _visibleIndices[v];
                    int right = _visibleIndices[v + 1];
                    _slotPositions[cur] = _slotPositions[right] - (_slotWidths[right] * 0.5f + gap + _slotWidths[cur] * 0.5f);
                }

                for (int v = centerVisPos + 1; v < visibleCount; v++)
                {
                    int cur = _visibleIndices[v];
                    int left = _visibleIndices[v - 1];
                    _slotPositions[cur] = _slotPositions[left] + (_slotWidths[left] * 0.5f + gap + _slotWidths[cur] * 0.5f);
                }
            }
            else
            {
                float totalWidth = 0f;
                for (int v = 0; v < visibleCount; v++)
                {
                    totalWidth += _slotWidths[_visibleIndices[v]];
                }
                totalWidth += gap * (visibleCount - 1);

                float cursor = -totalWidth * 0.5f;
                for (int v = 0; v < visibleCount; v++)
                {
                    int cur = _visibleIndices[v];
                    _slotPositions[cur] = cursor + _slotWidths[cur] * 0.5f;
                    cursor += _slotWidths[cur] + gap;
                }
            }

            float labelY = fontSize + 6f;
            float minEdge = float.MaxValue;
            float maxEdge = float.MinValue;
            for (int v = 0; v < visibleCount; v++)
            {
                int idx = _visibleIndices[v];
                float x = _slotPositions[idx];
                float halfW = _slotWidths[idx] * 0.5f;
                if (x - halfW < minEdge) minEdge = x - halfW;
                if (x + halfW > maxEdge) maxEdge = x + halfW;

                _countTexts[idx].rectTransform.anchoredPosition = new Vector2(x, 0f);

                if (_labelTexts[idx] != null)
                {
                    _labelTexts[idx].rectTransform.anchoredPosition = new Vector2(x, labelY);
                }
            }

            _cachedContentWidth = maxEdge > minEdge ? (maxEdge - minEdge) : 180f;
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
            }

            EditBox = null;
            ResizeHandle = null;

            for (int i = 0; i < Slots.Length; i++)
            {
                _labelTexts[i] = null;
                _countTexts[i] = null;
                _lastCounts[i] = -1;
            }
        }

        private readonly int[] _countsBuffer = new int[SlotCount];

        private int[] ReadCounts(bool isInGame, bool showXPerfect)
        {
            Array.Clear(_countsBuffer, 0, _countsBuffer.Length);

            if (!isInGame)
            {
                ResetFatalFails();
                return _countsBuffer;
            }

            var trackers = scrMistakesManager.marginTrackers;

            if (trackers != null)
            {
                for (int t = 0; t < trackers.Length; t++)
                {
                    var tracker = trackers[t];
                    if (tracker == null)
                    {
                        continue;
                    }

                    try
                    {
                        int pMinus = tracker.GetHits(HitMargin.PerfectMinus);
                        int xPerfect = tracker.GetHits(HitMargin.XPerfect);
                        int pPlus = tracker.GetHits(HitMargin.PerfectPlus);

                        _countsBuffer[0] += tracker.GetHits(HitMargin.FailOverload);
                        _countsBuffer[1] += tracker.GetHits(HitMargin.TooEarly);
                        _countsBuffer[2] += tracker.GetHits(HitMargin.VeryEarly);
                        _countsBuffer[3] += tracker.GetHits(HitMargin.EarlyPerfect);
                        _countsBuffer[4] += pMinus;
                        _countsBuffer[5] += showXPerfect ? xPerfect : (pMinus + xPerfect + pPlus);
                        _countsBuffer[6] += pPlus;
                        _countsBuffer[7] += tracker.GetHits(HitMargin.LatePerfect);
                        _countsBuffer[8] += tracker.GetHits(HitMargin.VeryLate);
                        _countsBuffer[9] += tracker.GetHits(HitMargin.TooLate);
                        _countsBuffer[10] += tracker.GetHits(HitMargin.FailMiss);
                    }
                    catch
                    {
                        // Ignore transiently uninitialized tracker state.
                    }
                }
            }

            _countsBuffer[0] += _fatalOverloadCount;
            _countsBuffer[10] += _fatalMissCount;
            return _countsBuffer;
        }

        private void ConfigureText(TextMeshProUGUI text, TMP_FontAsset font, int fontSize, Color color)
        {
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.Bottom;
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

        internal static Color ResolveSlotColor(int slotIndex, JudgementCounterSettings settings)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length)
            {
                return Color.white;
            }

            bool showXPerfect = settings != null && settings.ShowXPerfect;
            string customHex = settings != null ? settings.GetSlotColorHex(slotIndex, showXPerfect) : null;
            if (!string.IsNullOrWhiteSpace(customHex) &&
                ColorUtility.TryParseHtmlString(customHex.Trim(), out Color custom))
            {
                custom.a = 1f;
                return custom;
            }

            return GetDefaultSlotColor(slotIndex, showXPerfect);
        }

        internal static Color GetDefaultSlotColor(int slotIndex, bool showXPerfect)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length)
            {
                return Color.white;
            }

            SlotSpec spec = Slots[slotIndex];
            try
            {
                var scheme = RDConstants.data != null ? RDConstants.data.hitMarginColoursUI : null;
                if (scheme != null)
                {
                    if (spec.IsCenterSlot)
                    {
                        if (showXPerfect)
                        {
                            Color xp = scheme.colourXPerfect;
                            if (xp.a > 0.01f)
                            {
                                xp.a = 1f;
                                return xp;
                            }
                            return ColorUtility.TryParseHtmlString("#4EF2FF", out Color fallbackXp) ? fallbackXp : Color.cyan;
                        }

                        return scheme.colourPerfect;
                    }

                    if (spec.ColorMargin == HitMargin.PerfectMinus || spec.ColorMargin == HitMargin.PerfectPlus)
                    {
                        return scheme.colourPerfect;
                    }

                    if (spec.ColorMargin == HitMargin.FailOverload)
                    {
                        return spec.FallbackColor;
                    }

                    Color native = scheme.SelectByHitMargin(spec.ColorMargin);
                    if (native.a > 0.01f)
                    {
                        native.a = 1f;
                        return native;
                    }
                }
            }
            catch
            {
                // Fall back to static palette when RDConstants is unavailable.
            }

            return spec.FallbackColor;
        }
    }
}
