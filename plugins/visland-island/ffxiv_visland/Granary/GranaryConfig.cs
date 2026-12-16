using System.ComponentModel;
using visland.Helpers;

namespace visland.Granary;

public class GranaryConfig : Configuration.Node {
    public enum UpdateStrategy {
        [Description("手动")]
        Manual,

        [Description("派满，保持原目的地")]
        MaxCurrent,

        [Description("派满，并选择带回库存最少两种稀有素材的地点")]
        BestDifferent,

        [Description("派满，并让两个仓库都去带回库存最少稀有素材的地点")]
        BestSame,
    }

    public CollectStrategy Collect = CollectStrategy.Manual;
    public UpdateStrategy Reassign = UpdateStrategy.Manual;
}
