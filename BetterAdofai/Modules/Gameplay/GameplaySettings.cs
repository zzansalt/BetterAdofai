using BetterAdofai.Core;
using UnityEngine;

namespace BetterAdofai.Modules.Gameplay
{
    public sealed class GameplaySettings : ModuleSettings
    {
        public bool AutoRetry { get; set; }
        public bool QuickRestart { get; set; }
        public KeyCode QuickRestartKey { get; set; } = KeyCode.R;
    }
}
