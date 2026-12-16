namespace BossMod;

[ConfigDisplay(Name = "任务 / 副本全自动模式", Order = 6)]
public sealed class ZoneModuleConfig : ConfigNode
{
	[PropertyDisplay("加载区域模块所需的成熟度", uint.MaxValue, "", false, null, null, null)]
	public BossModuleInfo.Maturity MinMaturity = BossModuleInfo.Maturity.Contributed;

	[PropertyDisplay("自动执行讨伐任务 / 单人副本战斗", uint.MaxValue, "", false, null, null, null)]
	public bool EnableQuestBattles;

	[PropertyDisplay("在游戏世界中绘制导航点", uint.MaxValue, "", false, null, null, null)]
	public bool ShowWaypoints;

	[PropertyDisplay("导航时使用冲刺技能（速涂、回避跳跃、ETC等）", uint.MaxValue, "", false, null, null, null)]
	public bool UseDash = true;
}
