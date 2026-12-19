using System;

namespace BetterAdofai.Core
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class ModulePatchAttribute : Attribute
    {
        public Type ModuleType { get; }

        public ModulePatchAttribute(Type moduleType)
        {
            ModuleType = moduleType ?? throw new ArgumentNullException(nameof(moduleType));
        }
    }
}
