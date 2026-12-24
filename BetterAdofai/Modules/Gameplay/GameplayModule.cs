using BetterAdofai.Core;
using HarmonyLib;
using UnityEngine;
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

    public sealed class GameplayModule : ModModule<GameplaySettings>
    {
        private const float RetryCooldownSeconds = 0.25f;
        private static float _lastRetryTime = -10f;

        private bool _capturingQuickRestartKey;

        internal static bool IsAutoRetryActive { get; private set; }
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
        }

        public override void OnUpdate(float deltaTime)
        {
            if (_capturingQuickRestartKey)
            {
                if (UnityModManager.UI.Instance == null || !UnityModManager.UI.Instance.Opened)
                {
                    _capturingQuickRestartKey = false;
                }
                return;
            }

            if (!Settings.QuickRestart || Settings.QuickRestartKey == KeyCode.None)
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
            if (ctrl == null || !ctrl.gameworld || ctrl.paused || ADOBase.isLevelSelect || ADOBase.isCLS)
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
                ctrl.StartCoroutine(ctrl.ResetCustomLevel(false));
                return true;
            }

            _lastRetryTime = Time.unscaledTime;
            ctrl.Restart(false);
            return true;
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
