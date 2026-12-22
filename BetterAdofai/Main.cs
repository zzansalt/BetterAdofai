using System.IO;
using System.Reflection;
using BetterAdofai.Core;
using BetterAdofai.UI;
using UnityModManagerNet;

namespace BetterAdofai
{
    public static class Main
    {
        private const string GeneralSettingsId = "General";

        private static SettingsStore _generalStore;
        private static bool _isModActive;

        public static UnityModManager.ModEntry ModEntry { get; private set; }
        public static GeneralSettings General { get; private set; }
        public static ModuleManager Modules { get; private set; }
        public static SettingsWindow SettingsUI { get; private set; }

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;

            string settingsDir = Path.Combine(modEntry.Path, "Settings");
            _generalStore = new SettingsStore(settingsDir, msg => modEntry.Logger.Error(msg));
            General = (GeneralSettings)_generalStore.Load(typeof(GeneralSettings), GeneralSettingsId);
            Loc.Initialize(modEntry.Path, General.Language);

            Modules = new ModuleManager(modEntry.Info.Id, settingsDir, modEntry.Logger);
            Modules.DiscoverModules(Assembly.GetExecutingAssembly());

            SettingsUI = new SettingsWindow
            {
                OnSettingsChanged = SaveGeneralSettings,
                OnFontChanged = OnGlobalFontChanged
            };

            FontManager.Initialize(modEntry.Path);

            modEntry.OnToggle = OnToggle;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = OnSaveGUI;
            modEntry.OnUpdate = OnUpdate;
            modEntry.OnFixedUpdate = OnFixedUpdate;

            return true;
        }

        public static void SaveGeneralSettings()
        {
            if (_generalStore != null && General != null)
            {
                _generalStore.Save(General, GeneralSettingsId);
            }
        }

        private static void OnGlobalFontChanged(string _)
        {
            if (Modules == null)
            {
                return;
            }

            for (int i = 0; i < Modules.Modules.Count; i++)
            {
                if (Modules.Modules[i] is Modules.Display.DisplayModule display)
                {
                    display.InvalidateViews();
                }
            }
        }

        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            _isModActive = value;
            Modules.SetModActive(value);
            if (!value)
            {
                SettingsUI?.Dispose();
            }
            return true;
        }

        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            SettingsUI?.Draw(modEntry, General, Modules, _isModActive);
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
        {
            SaveGeneralSettings();
            Modules.SaveAllSettings();
        }

        private static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            Modules.OnUpdate(dt);
        }

        private static void OnFixedUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            Modules.OnFixedUpdate(dt);
        }
    }
}
