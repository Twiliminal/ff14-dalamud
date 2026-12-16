using System.ComponentModel;

namespace visland;

public enum CollectStrategy {
    [Description("手动")]
    Manual,

    [Description("自动（不溢出时）")]
    NoOvercap,

    [Description("自动（允许溢出）")]
    FullAuto,
}
