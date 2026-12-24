using System;
using BetterAdofai.Core;
using HarmonyLib;
using TMPro;
using UnityEngine;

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
    /// 화면 하단 판정 표시 아래에 9개 판정별 횟수를 나란히 표시하는 UGUI 카운터.
    /// 순서: 놓침, 느림!!, 느림!, 느림, 정확, 빠름, 빠름!, 빠름!!, 과부하
    /// </summary>
    internal sealed class JudgementCounterView
    {
        private readonly struct SlotSpec
        {
            public readonly string LabelKey;
            public readonly HitMargin ColorMargin;
            public readonly Color FallbackColor;

            public SlotSpec(string labelKey, HitMargin colorMargin, string fallbackHex)
            {
                LabelKey = labelKey;
                ColorMargin = colorMargin;
                FallbackColor = ColorUtility.TryParseHtmlString(fallbackHex, out Color c) ? c : Color.white;
            }
        }

        private static readonly SlotSpec[] Slots =
        {
            new SlotSpec("display.judge.miss", HitMargin.FailMiss, "#FF4D4D"),
            new SlotSpec("display.judge.too_late", HitMargin.TooLate, "#ED3E3E"),
            new SlotSpec("display.judge.very_late", HitMargin.VeryLate, "#FF6F4E"),
            new SlotSpec("display.judge.late", HitMargin.LatePerfect, "#D6FF4E"),
            new SlotSpec("display.judge.perfect", HitMargin.XPerfect, "#62FF4E"),
            new SlotSpec("display.judge.early", HitMargin.EarlyPerfect, "#D6FF4E"),
            new SlotSpec("display.judge.very_early", HitMargin.VeryEarly, "#FF6F4E"),
            new SlotSpec("display.judge.too_early", HitMargin.TooEarly, "#ED3E3E"),
            new SlotSpec("display.judge.overload", HitMargin.FailOverload, "#FF2E63")
        };

        private static int _fatalMissCount;
        private static int _fatalOverloadCount;

        private GameObject _rootObject;
        private Material _sharedEffectMaterial;
        private readonly TextMeshProUGUI[] _labelTexts = new TextMeshProUGUI[9];
        private readonly TextMeshProUGUI[] _countTexts = new TextMeshProUGUI[9];
        private readonly int[] _lastCounts = new int[9];
        private string _lastLocaleCode;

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

            var rootRect = _rootObject.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0f);
            rootRect.anchorMax = new Vector2(0.5f, 0f);
            rootRect.pivot = new Vector2(0.5f, 0f);
            rootRect.anchoredPosition = new Vector2(settings.OffsetX, settings.OffsetY);

            int fontSize = Mathf.Clamp(settings.FontSize, 10, 64);
            int labelFontSize = Mathf.Max(10, Mathf.RoundToInt(fontSize * 0.65f));
            float spacing = Mathf.Clamp(settings.Spacing, 32f, 160f);
            float totalWidth = spacing * (Slots.Length - 1);
            float height = settings.ShowLabels ? fontSize + labelFontSize + 14f : fontSize + 10f;
            rootRect.sizeDelta = new Vector2(totalWidth + spacing, height);

            _sharedEffectMaterial = DisplayModule.CreateTmpEffectMaterial(
                font != null ? font.material : null,
                settings.Outline,
                settings.Shadow);
            _lastLocaleCode = Loc.CurrentCode;

            for (int i = 0; i < Slots.Length; i++)
            {
                float x = (i - 4) * spacing;
                Color slotColor = ResolveSlotColor(Slots[i]);

                if (settings.ShowLabels)
                {
                    var labelObj = new GameObject($"JudgeLabel_{i}", typeof(RectTransform), typeof(TextMeshProUGUI));
                    labelObj.transform.SetParent(rootRect, false);
                    var lRect = labelObj.GetComponent<RectTransform>();
                    lRect.anchorMin = new Vector2(0.5f, 0f);
                    lRect.anchorMax = new Vector2(0.5f, 0f);
                    lRect.pivot = new Vector2(0.5f, 0f);
                    lRect.anchoredPosition = new Vector2(x, fontSize + 6f);
                    lRect.sizeDelta = new Vector2(spacing + 12f, labelFontSize + 8f);

                    var lText = labelObj.GetComponent<TextMeshProUGUI>();
                    ConfigureText(lText, font, labelFontSize, slotColor);
                    lText.text = Loc.T(Slots[i].LabelKey);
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
                cRect.anchoredPosition = new Vector2(x, 0f);
                cRect.sizeDelta = new Vector2(spacing + 12f, fontSize + 8f);

                var cText = countObj.GetComponent<TextMeshProUGUI>();
                ConfigureText(cText, font, fontSize, slotColor);
                cText.text = "0";
                _countTexts[i] = cText;
                _lastCounts[i] = -1;
            }

            _rootObject.SetActive(settings.Enabled);
        }

        public void Update(JudgementCounterSettings settings, bool isInGame)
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

            if (settings.ShowLabels && !string.Equals(_lastLocaleCode, Loc.CurrentCode, StringComparison.OrdinalIgnoreCase))
            {
                _lastLocaleCode = Loc.CurrentCode;
                for (int i = 0; i < Slots.Length; i++)
                {
                    if (_labelTexts[i] != null)
                    {
                        _labelTexts[i].text = Loc.T(Slots[i].LabelKey);
                    }
                }
            }

            int[] counts = ReadCounts(isInGame);
            for (int i = 0; i < Slots.Length; i++)
            {
                if (_countTexts[i] != null && _lastCounts[i] != counts[i])
                {
                    _lastCounts[i] = counts[i];
                    _countTexts[i].text = counts[i].ToString();
                }
            }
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
            }

            for (int i = 0; i < Slots.Length; i++)
            {
                _labelTexts[i] = null;
                _countTexts[i] = null;
                _lastCounts[i] = -1;
            }
        }

        private readonly int[] _countsBuffer = new int[9];

        private int[] ReadCounts(bool isInGame)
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
                        _countsBuffer[0] += tracker.GetHits(HitMargin.FailMiss);
                        _countsBuffer[1] += tracker.GetHits(HitMargin.TooLate);
                        _countsBuffer[2] += tracker.GetHits(HitMargin.VeryLate);
                        _countsBuffer[3] += tracker.GetHits(HitMargin.LatePerfect);
                        _countsBuffer[4] += tracker.GetHits(HitMargin.PerfectMinus)
                                         + tracker.GetHits(HitMargin.XPerfect)
                                         + tracker.GetHits(HitMargin.PerfectPlus);
                        _countsBuffer[5] += tracker.GetHits(HitMargin.EarlyPerfect);
                        _countsBuffer[6] += tracker.GetHits(HitMargin.VeryEarly);
                        _countsBuffer[7] += tracker.GetHits(HitMargin.TooEarly);
                        _countsBuffer[8] += tracker.GetHits(HitMargin.FailOverload);
                    }
                    catch
                    {
                        // Ignore transiently uninitialized tracker state.
                    }
                }
            }

            _countsBuffer[0] += _fatalMissCount;
            _countsBuffer[8] += _fatalOverloadCount;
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

        private static Color ResolveSlotColor(SlotSpec spec)
        {
            try
            {
                var scheme = RDConstants.data != null ? RDConstants.data.hitMarginColoursUI : null;
                if (scheme != null)
                {
                    if (spec.ColorMargin == HitMargin.XPerfect)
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
