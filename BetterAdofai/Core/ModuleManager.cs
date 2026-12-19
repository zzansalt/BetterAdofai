using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BetterAdofai.UI;
using HarmonyLib;
using UnityEngine;
using UnityModManagerNet;

namespace BetterAdofai.Core
{
    public sealed class ModuleManager
    {
        private readonly string _modId;
        private readonly SettingsStore _settingsStore;
        private readonly OverlayManager _overlayManager = new OverlayManager();
        private readonly UnityModManager.ModEntry.ModLogger _logger;

        private readonly List<ModModule> _modules = new List<ModModule>();
        private readonly HashSet<ModModule> _activeModules = new HashSet<ModModule>();
        private readonly Dictionary<ModModule, bool> _expandedModules = new Dictionary<ModModule, bool>();
        private readonly Dictionary<Type, List<Type>> _patchMap = new Dictionary<Type, List<Type>>();
        private readonly Dictionary<string, Harmony> _harmonies = new Dictionary<string, Harmony>();

        private bool _isModActive;

        public IReadOnlyList<ModModule> Modules => _modules;

        public ModuleManager(string modId, string settingsDir, UnityModManager.ModEntry.ModLogger logger)
        {
            _modId = modId;
            _logger = logger;
            _settingsStore = new SettingsStore(settingsDir, msg => _logger.Error(msg));
        }

        public void DiscoverModules(Assembly assembly)
        {
            var types = assembly.GetTypes();

            foreach (var type in types)
            {
                var patchAttr = type.GetCustomAttribute<ModulePatchAttribute>();
                if (patchAttr == null)
                {
                    continue;
                }

                if (!_patchMap.TryGetValue(patchAttr.ModuleType, out var list))
                {
                    list = new List<Type>();
                    _patchMap[patchAttr.ModuleType] = list;
                }

                list.Add(type);
            }

            var moduleTypes = types
                .Where(t => !t.IsAbstract && typeof(ModModule).IsAssignableFrom(t));

            foreach (var type in moduleTypes)
            {
                try
                {
                    if (!(Activator.CreateInstance(type) is ModModule module))
                    {
                        continue;
                    }

                    module.Settings = _settingsStore.Load(module.SettingsType, module.Id);
                    _modules.Add(module);
                }
                catch (Exception ex)
                {
                    _logger.Error($"Failed to initialize module '{type.FullName}': {ex}");
                }
            }

            _modules.Sort((a, b) =>
            {
                int cmp = a.Category.CompareTo(b.Category);
                if (cmp != 0) return cmp;
                cmp = a.Priority.CompareTo(b.Priority);
                return cmp != 0 ? cmp : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
        }

        public void SetModActive(bool active)
        {
            if (_isModActive == active)
            {
                return;
            }

            _isModActive = active;

            if (active)
            {
                foreach (var module in _modules)
                {
                    if (module.IsEnabled)
                    {
                        ActivateModule(module);
                    }
                }
            }
            else
            {
                foreach (var module in _activeModules.ToList())
                {
                    DeactivateModule(module);
                }

                _overlayManager.Dispose();
            }
        }

        public void SetModuleEnabled(ModModule module, bool enabled)
        {
            if (module.Settings.Enabled == enabled)
            {
                return;
            }

            module.Settings.Enabled = enabled;

            if (_isModActive)
            {
                if (enabled)
                {
                    ActivateModule(module);
                }
                else
                {
                    DeactivateModule(module);
                }
            }

            _settingsStore.Save(module.Settings, module.Id);
        }

        public void SaveAllSettings()
        {
            foreach (var module in _modules)
            {
                _settingsStore.Save(module.Settings, module.Id);
            }
        }

        public void OnUpdate(float deltaTime)
        {
            if (!_isModActive)
            {
                return;
            }

            foreach (var module in _activeModules)
            {
                try
                {
                    module.OnUpdate(deltaTime);
                }
                catch (Exception ex)
                {
                    _logger.Error($"[{module.Id}] OnUpdate error: {ex.Message}");
                }
            }
        }

        public void OnFixedUpdate(float deltaTime)
        {
            if (!_isModActive)
            {
                return;
            }

            foreach (var module in _activeModules)
            {
                try
                {
                    module.OnFixedUpdate(deltaTime);
                }
                catch (Exception ex)
                {
                    _logger.Error($"[{module.Id}] OnFixedUpdate error: {ex.Message}");
                }
            }
        }

        public void OnGUI()
        {
            if (_modules.Count == 0)
            {
                GUILayout.Label("등록된 모듈이 없습니다.");
                return;
            }

            ModuleCategory? currentCategory = null;

            foreach (var module in _modules)
            {
                if (currentCategory != module.Category)
                {
                    if (currentCategory.HasValue)
                    {
                        GUILayout.Space(8f);
                    }

                    currentCategory = module.Category;
                    GUILayout.Label($"<b>[{currentCategory}]</b>");
                }

                DrawModuleSection(module);
            }
        }

        private void DrawModuleSection(ModModule module)
        {
            _expandedModules.TryGetValue(module, out bool expanded);

            GUILayout.BeginHorizontal();
            bool newEnabled = GUILayout.Toggle(module.IsEnabled, string.Empty, GUILayout.Width(20f));
            if (newEnabled != module.IsEnabled)
            {
                SetModuleEnabled(module, newEnabled);
            }

            string arrow = expanded ? "▼" : "▶";
            if (GUILayout.Button($"{arrow} {module.DisplayName}", GUI.skin.label, GUILayout.ExpandWidth(true)))
            {
                expanded = !expanded;
                _expandedModules[module] = expanded;
            }
            GUILayout.EndHorizontal();

            if (!expanded)
            {
                return;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Space(24f);
            GUILayout.BeginVertical();

            if (!string.IsNullOrEmpty(module.Description))
            {
                GUILayout.Label(module.Description);
            }

            try
            {
                module.OnSettingsGUI();
            }
            catch (Exception ex)
            {
                GUILayout.Label($"UI 오류: {ex.Message}");
                _logger.Error($"[{module.Id}] OnSettingsGUI error: {ex}");
            }

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }

        private void ActivateModule(ModModule module)
        {
            if (!_activeModules.Add(module))
            {
                return;
            }

            try
            {
                ApplyPatches(module);
                var overlayRoot = _overlayManager.CreateModuleRoot(module.Id);
                module.AttachOverlay(overlayRoot);
                module.OnEnable();
            }
            catch (Exception ex)
            {
                _logger.Error($"[{module.Id}] Failed to enable module: {ex}");
                module.Settings.Enabled = false;
                DeactivateModule(module);
            }
        }

        private void DeactivateModule(ModModule module)
        {
            if (!_activeModules.Remove(module))
            {
                return;
            }

            try
            {
                module.OnDisable();
            }
            catch (Exception ex)
            {
                _logger.Error($"[{module.Id}] OnDisable error: {ex}");
            }
            finally
            {
                module.DetachOverlay();
                _overlayManager.DestroyModuleRoot(module.Id);
                RemovePatches(module);
            }
        }

        private void ApplyPatches(ModModule module)
        {
            if (!_patchMap.TryGetValue(module.GetType(), out var patchTypes) || patchTypes.Count == 0)
            {
                return;
            }

            if (!_harmonies.TryGetValue(module.Id, out var harmony))
            {
                harmony = new Harmony($"{_modId}.{module.Id}");
                _harmonies[module.Id] = harmony;
            }

            foreach (var patchType in patchTypes)
            {
                harmony.CreateClassProcessor(patchType).Patch();
            }
        }

        private void RemovePatches(ModModule module)
        {
            if (_harmonies.TryGetValue(module.Id, out var harmony))
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}
