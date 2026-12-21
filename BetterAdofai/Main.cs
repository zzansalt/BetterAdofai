using System.IO;
using System.Reflection;
using BetterAdofai.Core;
using BetterAdofai.UI;
using UnityModManagerNet;

namespace BetterAdofai
{
    public static class Main
    {
        public static UnityModManager.ModEntry ModEntry { get; private set; }
        public static ModuleManager Modules { get; private set; }
        public static SettingsWindow SettingsUI { get; private set; }

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;

            string settingsDir = Path.Combine(modEntry.Path, "Settings");
            Modules = new ModuleManager(modEntry.Info.Id, settingsDir, modEntry.Logger);
            Modules.DiscoverModules(Assembly.GetExecutingAssembly());

            SettingsUI = new SettingsWindow();
            FontManager.EnsureDefaultFontInstalled(modEntry.Path);

            modEntry.OnToggle = OnToggle;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = OnSaveGUI;
            modEntry.OnUpdate = OnUpdate;
            modEntry.OnFixedUpdate = OnFixedUpdate;

            return true;
        }

        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            Modules.SetModActive(value);
            if (!value)
            {
                SettingsUI?.Dispose();
            }
            return true;
        }

        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            SettingsUI?.Draw();
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
        {
            Modules.SaveAllSettings();
        }

        private static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            if (FontManager.ProcessPendingUpdates())
            {
                SettingsUI?.RefreshFont();
            }

            Modules.OnUpdate(dt);
        }

        private static void OnFixedUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            Modules.OnFixedUpdate(dt);
        }
    }
}
