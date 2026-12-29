using System;
using UnityEngine;

namespace BetterAdofai.Core
{
    public enum ModuleCategory
    {
        General,
        Gameplay,
        Visual,
        Editor,
        Debug
    }

    public abstract class ModModule
    {
        public virtual string Id => GetType().Name;
        public abstract string DisplayName { get; }
        public virtual string Description => string.Empty;
        public virtual string Badge => null;
        public virtual ModuleCategory Category => ModuleCategory.General;
        public virtual int Priority => 0;
        public virtual bool AlwaysEnabled => false;

        public abstract Type SettingsType { get; }
        public ModuleSettings Settings { get; internal set; }
        public bool IsEnabled => Settings.Enabled;

        protected RectTransform OverlayRoot { get; private set; }

        public virtual void OnEnable() { }
        public virtual void OnDisable() { }
        public virtual void OnUpdate(float deltaTime) { }
        public virtual void OnFixedUpdate(float deltaTime) { }
        public virtual void OnFontChanged() { }

        /// <summary>
        /// UMM 설정창(IMGUI) 내부에 모듈 설정을 그립니다.
        /// </summary>
        public virtual void OnSettingsGUI() { }

        /// <summary>
        /// 인게임 UGUI Canvas 아래에 이 모듈 전용 오버레이 루트가 생성되었을 때 호출됩니다.
        /// </summary>
        public virtual void OnOverlayInit(RectTransform root) { }

        /// <summary>
        /// 모듈이 비활성화되어 오버레이 루트가 제거되기 직전에 호출됩니다.
        /// </summary>
        public virtual void OnOverlayDestroy() { }

        internal void AttachOverlay(RectTransform root)
        {
            OverlayRoot = root;
            OnOverlayInit(root);
        }

        internal void DetachOverlay()
        {
            if (OverlayRoot == null)
            {
                return;
            }

            OnOverlayDestroy();
            OverlayRoot = null;
        }
    }

    public abstract class ModModule<TSettings> : ModModule where TSettings : ModuleSettings, new()
    {
        public override Type SettingsType => typeof(TSettings);
        public new TSettings Settings => (TSettings)base.Settings;
    }
}
