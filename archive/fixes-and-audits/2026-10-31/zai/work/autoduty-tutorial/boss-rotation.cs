namespace BossMod.Autorotation;

[ConfigDisplay(Name = "自动循环", Order = 5)]
public sealed class AutorotationConfig : ConfigNode
{
	public enum DtrStatus
	{
		[PropertyDisplay("禁用", uint.MaxValue, "", false, null, null, null)]
		None,
		[PropertyDisplay("仅文本", uint.MaxValue, "", false, null, null, null)]
		TextOnly,
		[PropertyDisplay("带图标", uint.MaxValue, "", false, null, null, null)]
		Icon
	}

	[PropertyDisplay("显示游戏内UI", uint.MaxValue, "", false, null, null, null)]
	public bool ShowUI;

	[PropertyDisplay("在服务器信息栏中显示自动循环预设", uint.MaxValue, "", false, null, null, null)]
	public DtrStatus ShowDTR;

	[PropertyDisplay("在服务器信息栏中显示性能统计数据", uint.MaxValue, "", false, null, null, null)]
	public bool ShowStatsDTR;

	[PropertyDisplay("隐藏内置预设", uint.MaxValue, "如果您已创建自己的预设且不再需要内置的默认预设，此选项将阻止它们在自动旋转和预设编辑器窗口中显示。", false, "0.0.0.253", null, null)]
	public bool HideDefaultPreset;

	[PropertyDisplay("在游戏中显示位置提示", uint.MaxValue, "显示位置技能提示，指示移动到目标的侧面或后方", false, null, null, null)]
	public bool SuggestHealerAI = true;

	[PropertyDisplay("显示朝向提示", uint.MaxValue, "显示技能朝向相关提示，指示你移动至目标的侧面或背面", false, null, null, null)]
	public bool ShowPositionals;

	[PropertyDisplay("退出战斗时自动重新启用被强制禁用的自动循环", uint.MaxValue, "", false, null, null, null)]
	public bool ClearPresetOnCombatEnd;

	[PropertyDisplay("死亡时自动禁用自动循环", uint.MaxValue, "", false, "0.4.4.1", null, null)]
	public bool ClearPresetOnDeath = true;

	[PropertyDisplay("若引诱陷阱触发则自动禁用自动循环", uint.MaxValue, "仅适用于深层地下城", false, "0.4.4.1", null, null)]
	public bool ClearPresetOnLuring;

	[PropertyDisplay("脱离战斗时自动重新启用被强制禁用的自动循环", uint.MaxValue, "", false, null, null, null)]
	public bool ClearForceDisableOnCombatEnd = true;

	[PropertyDisplay("提前开怪阈值", uint.MaxValue, "如果有人在倒计时超过此值时进入boss战斗，则视为抢怪，自动循环将被强制禁用", false, null, null, null)]
	[PropertySlider(0f, 30f, Speed = 1f)]
	public float EarlyPullThreshold = 1.5f;
}
