using BetterAdofai.Core;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityModManagerNet;

namespace BetterAdofai.Modules.Gameplay
{
    [ModulePatch(typeof(GameplayModule))]
    [HarmonyPatch(typeof(scrController), "Fail2_Update")]
    internal static class GameplayAutoRetryPatch
    {
        private static bool Prefix(scrController __instance)
        {
            if (!GameplayModule.IsAutoRetryActive)
            {
                return true;
            }

            if (GameplayModule.IsRestartBusy)
            {
                return false;
            }

            return !GameplayModule.TryRestart(__instance);
        }
    }

    [ModulePatch(typeof(GameplayModule))]
    [HarmonyPatch(typeof(scrPressToStart), "ShowText")]
    internal static class GameplayPressToStartShowPatch
    {
        private static void Postfix()
        {
            GameplayModule.IsPressToStartVisible = true;
        }
    }

    [ModulePatch(typeof(GameplayModule))]
    [HarmonyPatch(typeof(scrPressToStart), "HideText")]
    internal static class GameplayPressToStartHidePatch
    {
        private static void Postfix()
        {
            GameplayModule.IsPressToStartVisible = false;
        }
    }

    [ModulePatch(typeof(GameplayModule))]
    [HarmonyPatch(typeof(scrPlayerManager), "AnyValidInputWasTriggered")]
    internal static class GameplayAutoStartPatch
    {
        private static void Postfix(ref bool __result)
        {
            if (!__result && GameplayModule.ConsumePendingAutoStart())
            {
                __result = true;
            }
        }
    }

    public sealed class GameplayModule : ModModule<GameplaySettings>
    {
        private const float RetryCooldownSeconds = 0.25f;
        private const float AutoStartTimeoutSeconds = 15f;

        private static float _lastRetryTime = -10f;
        private static bool _pendingAutoStart;
        private static float _pendingAutoStartUntil;

        private bool _capturingQuickRestartKey;

        internal static bool IsAutoRetryActive { get; private set; }
        internal static bool IsPressToStartVisible { get; set; }
        internal static bool IsRestartBusy =>
            (scrUIController.instance != null && scrUIController.instance.isWipingToBlack) ||
            (Time.unscaledTime - _lastRetryTime < RetryCooldownSeconds);

        public override string DisplayName => Loc.T("gameplay.name");
        public override string Description => Loc.T("gameplay.desc");
        public override ModuleCategory Category => ModuleCategory.Gameplay;

        public override void OnEnable()
        {
            IsAutoRetryActive = Settings.AutoRetry;
        }

        public override void OnDisable()
        {
            IsAutoRetryActive = false;
            _capturingQuickRestartKey = false;
            _pendingAutoStart = false;
            IsPressToStartVisible = false;
        }

        public override void OnUpdate(float deltaTime)
        {
            if (_pendingAutoStart && (ADOBase.isLevelSelect || ADOBase.isCLS))
            {
                _pendingAutoStart = false;
                IsPressToStartVisible = false;
            }

            if (_capturingQuickRestartKey)
            {
                if (UnityModManager.UI.Instance == null || !UnityModManager.UI.Instance.Opened)
                {
                    _capturingQuickRestartKey = false;
                }
                return;
            }

            if (!Settings.QuickRestart || Settings.QuickRestartKey == KeyCode.None || IsTypingInUiInput())
            {
                return;
            }

            if (Input.GetKeyDown(Settings.QuickRestartKey))
            {
                TryRestart(scrController.instance);
            }
        }

        public override void OnSettingsGUI()
        {
            var ui = Main.SettingsUI;
            var theme = ui.Theme;

            HandleKeyCapture();

            // 자동 재시작 섹션
            GUILayout.BeginVertical(theme.Section);
            bool autoRetry = Settings.AutoRetry;
            if (ui.ToggleRow(Loc.T("gameplay.auto_retry"), Loc.T("gameplay.auto_retry_desc"), ref autoRetry))
            {
                Settings.AutoRetry = autoRetry;
                if (IsEnabled)
                {
                    IsAutoRetryActive = autoRetry;
                }
            }
            GUILayout.EndVertical();

            // 빠른 재시작 단축키 섹션
            GUILayout.BeginVertical(theme.Section);
            bool quickRestart = Settings.QuickRestart;
            if (ui.ToggleRow(Loc.T("gameplay.quick_restart"), Loc.T("gameplay.quick_restart_desc"), ref quickRestart))
            {
                Settings.QuickRestart = quickRestart;
                if (!quickRestart)
                {
                    _capturingQuickRestartKey = false;
                }
            }

            ui.BeginRow(Loc.T("gameplay.quick_restart_key"), Loc.T("gameplay.quick_restart_key_desc"));
            string keyLabel = _capturingQuickRestartKey
                ? Loc.T("gameplay.key_listening")
                : FormatKeyName(Settings.QuickRestartKey);

            if (GUILayout.Button(keyLabel, _capturingQuickRestartKey ? theme.ButtonOn : theme.Button))
            {
                _capturingQuickRestartKey = !_capturingQuickRestartKey;
            }

            if (GUILayout.Button(Loc.T("common.default"), theme.Button))
            {
                Settings.QuickRestartKey = KeyCode.R;
                _capturingQuickRestartKey = false;
            }
            ui.EndRow();
            GUILayout.EndVertical();
        }

        internal static bool TryRestart(scrController ctrl)
        {
            if (Replay.ReplayPlayer.IsPlaying || Replay.ReplayHubUI.IsOpen)
            {
                return false;
            }

            if (ctrl == null || !ctrl.gameworld || ctrl.paused || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                return false;
            }

            if (ctrl.state == States.Won || ctrl.isCutscene || ctrl.exitingToMainMenu)
            {
                return false;
            }

            if (Display.DisplayModule.IsEditingOverlay)
            {
                return false;
            }

            if (UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened)
            {
                return false;
            }

            if (IsRestartBusy)
            {
                return false;
            }

            if (ADOBase.isLevelEditor)
            {
                if (ADOBase.editor == null || ADOBase.editor.inStrictlyEditingMode || !ADOBase.editor.playMode)
                {
                    return false;
                }
            }

            if (ADOBase.customLevel != null)
            {
                _lastRetryTime = Time.unscaledTime;
                RequestAutoStart();
                ctrl.StartCoroutine(ctrl.ResetCustomLevel(false));
                return true;
            }

            _lastRetryTime = Time.unscaledTime;
            RequestAutoStart();
            ctrl.Restart(false);
            return true;
        }

        internal static bool ConsumePendingAutoStart()
        {
            if (!_pendingAutoStart || Replay.ReplayPlayer.IsPlaying)
            {
                return false;
            }

            if (Time.unscaledTime > _pendingAutoStartUntil)
            {
                _pendingAutoStart = false;
                return false;
            }

            if (!IsPressToStartVisible)
            {
                return false;
            }

            var ctrl = scrController.instance;
            if (ctrl == null || !ctrl.gameworld || ctrl.paused || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                return false;
            }

            if (ctrl.state == States.Won || ctrl.isCutscene || ctrl.exitingToMainMenu)
            {
                return false;
            }

            if (Display.DisplayModule.IsEditingOverlay)
            {
                return false;
            }

            if (UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened)
            {
                return false;
            }

            if (scrUIController.instance != null && scrUIController.instance.isWipingToBlack)
            {
                return false;
            }

            if (ADOBase.customLevel != null && ADOBase.customLevel.isLoading)
            {
                return false;
            }

            _pendingAutoStart = false;
            IsPressToStartVisible = false;
            return true;
        }

        private static void RequestAutoStart()
        {
            _pendingAutoStart = true;
            _pendingAutoStartUntil = Time.unscaledTime + AutoStartTimeoutSeconds;
            IsPressToStartVisible = false;
        }

        private void HandleKeyCapture()
        {
            if (!_capturingQuickRestartKey)
            {
                return;
            }

            Event e = Event.current;
            if (e == null || e.type != EventType.KeyDown)
            {
                return;
            }

            if (e.keyCode == KeyCode.Escape)
            {
                _capturingQuickRestartKey = false;
                e.Use();
                return;
            }

            if (e.keyCode != KeyCode.None)
            {
                Settings.QuickRestartKey = e.keyCode;
                _capturingQuickRestartKey = false;
                e.Use();
            }
        }

        private static bool IsTypingInUiInput()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null)
            {
                return false;
            }

            GameObject selected = es.currentSelectedGameObject;
            return selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<InputField>() != null;
        }

        private static string FormatKeyName(KeyCode key)
        {
            if (key == KeyCode.None)
            {
                return "-";
            }

            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9)
            {
                return ((int)(key - KeyCode.Alpha0)).ToString();
            }

            return key.ToString();
        }
    }
}
