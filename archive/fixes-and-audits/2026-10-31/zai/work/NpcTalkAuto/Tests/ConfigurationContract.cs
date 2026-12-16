// The configuration tests need only this host contract; no game process or
// native Dalamud services are loaded by the test executable.
namespace Dalamud.Configuration;

public interface IPluginConfiguration
{
    int Version { get; set; }
}
