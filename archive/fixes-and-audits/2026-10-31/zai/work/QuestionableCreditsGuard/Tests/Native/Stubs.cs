using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
namespace Dalamud.Game.Addon.Lifecycle { public enum AddonEvent { PreUpdate, PostUpdate } }
namespace Dalamud.Game.Addon.Lifecycle.AddonArgTypes
{
    public readonly record struct AddonAddress(nint Address);
    public sealed class AddonArgs
    {
        public string AddonName { get; set; } = "CreditStaff";
        public AddonAddress Addon { get; set; }
        public bool Prevented { get; private set; }
        public void PreventOriginal() => Prevented = true;
    }
}
namespace Dalamud.Plugin { public interface IDalamudPluginInterface { void Create<T>(); } }
namespace Dalamud.IoC { [AttributeUsage(AttributeTargets.Property)] public sealed class PluginServiceAttribute : Attribute { } }
namespace Dalamud.Plugin.Services
{
    public interface IAddonLifecycle
    {
        void RegisterListener(AddonEvent type, string[] names, Action<AddonEvent, AddonArgs> listener);
        void RegisterListener(AddonEvent type, Action<AddonEvent, AddonArgs> listener);
        void UnregisterListener(Action<AddonEvent, AddonArgs> listener);
    }
    public interface IPluginLog
    {
        void Information(string message, params object[] values);
        void Warning(string message, params object[] values);
        void Error(Exception exception, string message);
    }
    public sealed class ModuleStub { public nint BaseAddress { get; set; } }
    public interface ISigScanner
    {
        ModuleStub Module { get; }
        int TextSectionOffset { get; } int DataSectionOffset { get; } int RDataSectionOffset { get; }
        int TextSectionSize { get; } int DataSectionSize { get; } int RDataSectionSize { get; }
        nint ScanText(string signature); nint GetStaticAddressFromSig(string signature);
    }
}
