namespace BossMod.AI;

[ConfigDisplay(Name = "AI配置", Order = 8)]
internal sealed class AIConfig : ConfigNode
{
	public enum Slot
	{
		One,
		Two,
		Three,
		Four
	}

	[PropertyDisplay("启用AI", uint.MaxValue, "免责声明：AI处于非常实验性的阶段，请自行承担风险！", false, null, null, null)]
	public bool Enabled;

	[PropertyDisplay("显示游戏内UI", uint.MaxValue, "", false, null, null, null)]
	public bool DrawUI;

	[PropertyDisplay("在UI中显示高级选项", uint.MaxValue, "", false, null, null, null)]
	public bool ShowExtraUIOptions = true;

	[PropertyDisplay("在游戏内UI标题栏中显示AI状态", uint.MaxValue, "", false, null, null, null)]
	public bool ShowStatusOnTitlebar = true;

	[PropertyDisplay("在服务器信息栏中显示AI状态", uint.MaxValue, "", false, null, null, null)]
	public bool ShowDTR = true;

	[PropertyDisplay("覆盖位置偏好", uint.MaxValue, "", false, null, null, null)]
	public bool OverridePositional;

	[PropertyDisplay("期望的位置偏好(Any任意,Flank侧面,Rear背面,Front正面)", uint.MaxValue, "", false, null, null, null)]
	public Positional DesiredPositional;

	[PropertyDisplay("移动延迟（秒）", uint.MaxValue, "保持此值较低！如果设置得太高，某些机制下它将无法及时移动。", false, null, null, null)]
	public float MoveDelay;

	[PropertyDisplay("跟随Slot", uint.MaxValue, "", false, null, null, null)]
	public Slot FollowSlot;

	[PropertyDisplay("覆盖跟随距离", uint.MaxValue, "", false, null, null, null)]
	public bool OverrideRange;

	[PropertyDisplay("跟随槽位距离", uint.MaxValue, "", false, null, null, null)]
	public float MaxDistanceToSlot = 1f;

	[PropertyDisplay("跟随目标", uint.MaxValue, "", false, null, null, null)]
	public bool FollowTarget;

	[PropertyDisplay("跟随目标距离", uint.MaxValue, "", false, null, null, null)]
	public float MaxDistanceToTarget = 2.6f;

	[PropertyDisplay("在活跃的boss模块期间跟随", uint.MaxValue, "", false, null, null, null)]
	public bool FollowDuringActiveBossModule;

	[PropertyDisplay("在战斗中跟随", uint.MaxValue, "", false, null, null, null)]
	public bool FollowDuringCombat;

	[PropertyDisplay("在非战斗状态下跟随", uint.MaxValue, "", false, null, null, null)]
	public bool FollowOutOfCombat;

	[PropertyDisplay("禁止移动", uint.MaxValue, "", false, null, null, null)]
	public bool ForbidMovement;

	[PropertyDisplay("禁止动作", uint.MaxValue, "", false, null, null, null)]
	public bool ForbidActions;

	[PropertyDisplay("自动攻击FATE怪物", uint.MaxValue, "", false, "0.0.0.253", null, null)]
	public bool AutoFate = true;

	[PropertyDisplay("目标设置为焦点", uint.MaxValue, "", false, null, null, null)]
	public bool FocusTargetMaster;

	[PropertyDisplay("将按键广播到其他窗口", uint.MaxValue, "", false, null, null, null)]
	public bool BroadcastToSlaves;
}
