using System;
using BetterAdofai.Core;
using HarmonyLib;
using UnityEngine;

namespace BetterAdofai.Modules.Debug
{
    // 공식 맵 체크포인트 재진입 시 바닐라 LoadCheckpointProgress가 playerHitMarginCount·xScore 복구와
    // 정확도 재계산을 누락하는 문제를 보정합니다. (Debug 옵션 활성화 시에만 동작)
    [ModulePatch(typeof(DebugModule))]
    [HarmonyPatch(typeof(scrMistakesManager), "LoadCheckpointProgress")]
    internal static class CheckpointAccuracyRestorePatch
    {
        private static void Postfix()
        {
            if (!DebugModule.IsCheckpointAccuracyFixActive)
            {
                return;
            }

            var trackers = scrMistakesManager.marginTrackers;
            if (trackers == null)
            {
                return;
            }

            for (int i = 0; i < trackers.Length; i++)
            {
                SyncTrackerCounters(trackers[i], recalculate: true);
            }
        }

        internal static void SyncTrackerCounters(scrMarginTracker tracker, bool recalculate)
        {
            if (tracker == null || tracker.hitMargins == null)
            {
                return;
            }

            int totalCount = tracker.hitMargins.Count;
            int checkpointLimit = Math.Min(tracker.lastHitMarginsSize, totalCount);
            int playerCount = 0;
            int xScore = 0;
            int checkpointPlayerCount = 0;
            int checkpointXScore = 0;

            for (int j = 0; j < totalCount; j++)
            {
                HitMargin hm = tracker.hitMargins[j];
                if (HitMarginHelper.IsPlayerHitMargin(hm))
                {
                    playerCount++;
                    if (j < checkpointLimit)
                    {
                        checkpointPlayerCount++;
                    }
                }

                int score = HitMarginHelper.ToXScore(hm);
                xScore += score;
                if (j < checkpointLimit)
                {
                    checkpointXScore += score;
                }
            }

            tracker.playerHitMarginCount = playerCount;
            tracker.lastPlayerHitMarginCount = checkpointPlayerCount;
            tracker.xScore = xScore;
            tracker.lastXScore = checkpointXScore;

            if (recalculate && totalCount > 0)
            {
                try
                {
                    tracker.CalculatePercentAcc();
                }
                catch
                {
                    // Awake 시점에 scrLevelMaker가 아직 준비되지 않았다면 RevertToLastCheckpoint에서 재계산됩니다.
                }
            }
        }
    }

    [ModulePatch(typeof(DebugModule))]
    [HarmonyPatch(typeof(scrMarginTracker), "RevertToLastCheckpoint")]
    internal static class CheckpointAccuracyRevertPatch
    {
        private static void Postfix(scrMarginTracker __instance)
        {
            if (!DebugModule.IsCheckpointAccuracyFixActive ||
                __instance == null ||
                __instance.hitMargins == null ||
                __instance.hitMargins.Count == 0)
            {
                return;
            }

            if (__instance.playerHitMarginCount == 0)
            {
                CheckpointAccuracyRestorePatch.SyncTrackerCounters(__instance, recalculate: false);
            }

            try
            {
                __instance.CalculatePercentAcc();
            }
            catch
            {
                // Ignore if level maker is not initialized yet.
            }
        }
    }

    public sealed class DebugModule : ModModule<DebugSettings>
    {
        internal static bool IsCheckpointAccuracyFixActive { get; private set; }

        public override string DisplayName => Loc.T("debug.name");
        public override string Description => Loc.T("debug.desc");
        public override ModuleCategory Category => ModuleCategory.Debug;
        public override bool AlwaysEnabled => true;

        public override void OnEnable()
        {
            IsCheckpointAccuracyFixActive = Settings.FixCheckpointAccuracy;
        }

        public override void OnDisable()
        {
            IsCheckpointAccuracyFixActive = false;
        }

        public override void OnSettingsGUI()
        {
            var ui = Main.SettingsUI;
            var theme = ui.Theme;

            GUILayout.BeginVertical(theme.WarningBanner);
            GUILayout.Label(Loc.T("debug.warning_title"), theme.WarningTitle);
            GUILayout.Space(2f);
            GUILayout.Label(Loc.T("debug.warning_desc"), theme.RowDesc);
            GUILayout.EndVertical();

            GUILayout.BeginVertical(theme.Section);
            bool fixAcc = Settings.FixCheckpointAccuracy;
            if (ui.ToggleRow(Loc.T("debug.fix_checkpoint_acc"), Loc.T("debug.fix_checkpoint_acc_desc"), ref fixAcc))
            {
                Settings.FixCheckpointAccuracy = fixAcc;
                IsCheckpointAccuracyFixActive = fixAcc;
            }
            GUILayout.EndVertical();
        }
    }
}
