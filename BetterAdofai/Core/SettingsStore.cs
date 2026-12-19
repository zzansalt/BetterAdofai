using System;
using System.IO;
using System.Text;
using System.Xml.Serialization;

namespace BetterAdofai.Core
{
    public sealed class SettingsStore
    {
        private readonly string _settingsDir;
        private readonly Action<string> _logError;

        public SettingsStore(string settingsDir, Action<string> logError = null)
        {
            _settingsDir = settingsDir ?? throw new ArgumentNullException(nameof(settingsDir));
            _logError = logError;
        }

        public ModuleSettings Load(Type settingsType, string moduleId)
        {
            if (!typeof(ModuleSettings).IsAssignableFrom(settingsType))
            {
                throw new ArgumentException($"{settingsType.Name} must inherit from {nameof(ModuleSettings)}.", nameof(settingsType));
            }

            string path = GetSettingsPath(moduleId);
            if (!File.Exists(path))
            {
                return CreateDefault(settingsType);
            }

            try
            {
                var serializer = new XmlSerializer(settingsType);
                using (var stream = File.OpenRead(path))
                {
                    if (serializer.Deserialize(stream) is ModuleSettings loaded)
                    {
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                _logError?.Invoke($"[{moduleId}] Failed to load settings, backing up corrupted file: {ex.Message}");
                BackupCorruptedFile(path);
            }

            return CreateDefault(settingsType);
        }

        public void Save(ModuleSettings settings, string moduleId)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            Directory.CreateDirectory(_settingsDir);

            string path = GetSettingsPath(moduleId);
            string tempPath = path + ".tmp";

            try
            {
                var serializer = new XmlSerializer(settings.GetType());
                using (var writer = new StreamWriter(tempPath, false, new UTF8Encoding(false)))
                {
                    serializer.Serialize(writer, settings);
                }

                // Atomic replacement prevents truncated XML if the game crashes mid-save.
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            catch (Exception ex)
            {
                _logError?.Invoke($"[{moduleId}] Failed to save settings: {ex.Message}");
                TryDelete(tempPath);
            }
        }

        private string GetSettingsPath(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId) ||
                moduleId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                moduleId.Contains(".."))
            {
                throw new ArgumentException($"Invalid module id for settings file: '{moduleId}'.", nameof(moduleId));
            }

            return Path.Combine(_settingsDir, $"{moduleId}.xml");
        }

        private static ModuleSettings CreateDefault(Type settingsType)
        {
            return (ModuleSettings)(Activator.CreateInstance(settingsType)
                ?? throw new InvalidOperationException($"Failed to instantiate {settingsType.Name}."));
        }

        private void BackupCorruptedFile(string path)
        {
            try
            {
                string backupPath = path + ".corrupted.bak";
                File.Copy(path, backupPath, overwrite: true);
            }
            catch (Exception ex)
            {
                _logError?.Invoke($"Failed to backup corrupted settings '{path}': {ex.Message}");
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Ignore cleanup failure on temporary file.
            }
        }
    }
}
