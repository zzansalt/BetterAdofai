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
        private const float RetryCooldownSeconds = 0.25f;
        private static float _lastRetryTime = -10f;

        private static bool Prefix(scrController __instance)
        {
            if (!GameplayModule.IsAutoRetryActive || __instance == null)
            {
                return true;
            }

            if (!__instance.gameworld || __instance.paused || ADOBase.isLevelSelect || ADOBase.isCLS)
            {
                return true;
            }

            if (UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened)
            {
                return true;
            }

            if (scrUIController.instance != null && scrUIController.instance.isWipingToBlack)
            {
                return false;
            }

            if (Time.unscaledTime - _lastRetryTime < RetryCooldownSeconds)
            {
                return false;
            }

            if (ADOBase.customLevel != null)
            {
                if (ADOBase.isLevelEditor && ADOBase.editor != null && ADOBase.editor.inStrictlyEditingMode)
                {
                    return true;
                }

                _lastRetryTime = Time.unscaledTime;
                __instance.StartCoroutine(__instance.ResetCustomLevel(false));
                return false;
            }

            _lastRetryTime = Time.unscaledTime;
            __instance.Restart(false);
            return false;
        }
    }

    public sealed class GameplayModule : ModModule<GameplaySettings>
    {
        internal static bool IsAutoRetryActive { get; private set; }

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
        }

        public override void OnSettingsGUI()
        {
            var ui = Main.SettingsUI;
            var theme = ui.Theme;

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
        }
    }
}
