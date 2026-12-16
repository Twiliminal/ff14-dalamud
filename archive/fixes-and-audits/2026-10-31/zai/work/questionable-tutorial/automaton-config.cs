using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace ComplexTweaks.Configuration;

public class Config
{
	[JsonIgnore]
	public const int CURRENT_CONFIG_VERSION = 4;

	public int Version = 4;

	public ObservableCollection<string> EnabledTweaks = new ObservableCollection<string>();

	public TweakConfigs Tweaks = new TweakConfigs();

	public bool ShowDebug;
}
