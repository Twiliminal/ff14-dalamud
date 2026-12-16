using System.Collections.Generic;

namespace BossMod;

[ConfigDisplay(Name = "BOSS模块与雷达", Order = 1)]
public class BossModuleConfig : ConfigNode
{
	public enum RadarCloseBehavior
	{
		[PropertyDisplay("打开设置窗口", uint.MaxValue, "", false, null, null, null)]
		Prompt,
		[PropertyDisplay("隐藏雷达", uint.MaxValue, "", false, null, null, null)]
		DisableRadar,
		[PropertyDisplay("禁用当前模块（并隐藏雷达）", uint.MaxValue, "", false, null, null, null)]
		DisableActiveModule,
		[PropertyDisplay("禁用当前模块及同分类下所有模块", uint.MaxValue, "", false, null, null, null)]
		DisableActiveModuleCategory
	}

	[PropertyDisplay("允许模块自动执行技能", uint.MaxValue, "", false, null, null, null)]
	public bool AllowAutomaticActions = true;

	[PropertyDisplay("允许模块自动交互物体", uint.MaxValue, "", false, "0.3.5.6", null, null)]
	public bool AllowAutomaticInteract = true;

	[PropertyDisplay("显示测试雷达与提示窗口", uint.MaxValue, "无需进入首领战即可配置雷达和提示窗口，非常实用", false, null, null, null)]
	public bool ShowDemo;

	[PropertyDisplay("启用未完成模块", uint.MaxValue, "未完成模块存在缺陷，可能有严重漏洞，启用风险自负", false, "7.5.0.10", null, null)]
	public bool AllowIncompleteModules;

	[PropertyDisplay("在探索模式副本中启用训练假人模块", uint.MaxValue, "", true, "7.5.0.10", null, null)]
	public bool EnableDummyModule;

	[PropertyDisplay("启用雷达", uint.MaxValue, "", false, null, null, null)]
	public bool Enable = true;

	[PropertyDisplay("关闭按钮行为", uint.MaxValue, "", false, null, null, null)]
	public RadarCloseBehavior CloseBehavior;

	[PropertyDisplay("锁定雷达与提示窗口的移动和鼠标交互", uint.MaxValue, "", false, null, null, null)]
	public bool Lock;

	[PropertyDisplay("雷达窗口背景透明", uint.MaxValue, "移除雷达的黑色窗口边框；若将雷达移至其他显示器，该功能无效", false, null, null, null)]
	public bool TrishaMode;

	[PropertyDisplay("为雷达内的战斗区域添加不透明背景", uint.MaxValue, "", false, null, null, null)]
	public bool OpaqueArenaBackground;

	[PropertyDisplay("显示雷达各类标记的轮廓与阴影", uint.MaxValue, "", false, null, null, null)]
	public bool ShowOutlinesAndShadows;

	[PropertyDisplay("雷达战斗区域缩放比例", uint.MaxValue, "雷达窗口内战斗区域的缩放大小", false, null, null, null)]
	[PropertySlider(0.1f, 10f, Speed = 0.1f, Logarithmic = true)]
	public float ArenaScale = 1f;

	[PropertyDisplay("雷达元素线条粗细缩放比例", uint.MaxValue, "全局调整雷达元素的轮廓线条粗细", false, null, null, null)]
	[PropertySlider(0.1f, 10f, Speed = 0.1f, Logarithmic = true)]
	public float ThicknessScale = 1f;

	[PropertyDisplay("雷达随镜头朝向旋转", uint.MaxValue, "", false, null, null, null)]
	public bool RotateArena = true;

	[PropertyDisplay("为旋转预留额外空间", uint.MaxValue, "启用上述设置后，为雷达侧边增加空间，避免战斗中旋转镜头时边缘被裁剪", false, null, null, null)]
	public bool AddSlackForRotations = true;

	[PropertyDisplay("显示雷达战斗区域边框", uint.MaxValue, "", false, null, null, null)]
	public bool ShowBorder = true;

	[PropertyDisplay("玩家处于危险时变更区域边框颜色", uint.MaxValue, "当你站在易被机制命中的位置时，白色边框会变为红色", false, null, null, null)]
	public bool ShowBorderRisk = true;

	[PropertyDisplay("在雷达上显示方位名称", uint.MaxValue, "", false, null, null, null)]
	public bool ShowCardinals;

	[PropertyDisplay("方位名称字体大小", uint.MaxValue, "", false, null, null, null)]
	[PropertySlider(0.1f, 100f, Speed = 1f)]
	public float CardinalsFontSize = 17f;

	[PropertyDisplay("在雷达上显示场地标记", uint.MaxValue, "", false, null, null, null)]
	public bool ShowWaymarks;

	[PropertyDisplay("在雷达上显示指令标记（攻击、束缚、无视、图形标记）", uint.MaxValue, "", false, "0.4.10.0", null, null)]
	public bool ShowSigns;

	[PropertyDisplay("始终显示所有存活的队友", uint.MaxValue, "", false, null, null, null)]
	public bool ShowIrrelevantPlayers;

	[PropertyDisplay("允许在雷达上绘制非队友玩家", uint.MaxValue, "该选项仅对部分内容生效，如探索任务", false, null, "ShowIrrelevantPlayers", null)]
	public bool ShowAllPlayers = true;

	[PropertyDisplay("雷达中无特殊颜色标记的玩家按职业职责显示颜色", uint.MaxValue, "", false, null, null, null)]
	public bool ColorPlayersBasedOnRole;

	[PropertyDisplay("始终显示焦点目标队友", uint.MaxValue, "", true, null, null, null)]
	public bool ShowFocusTargetPlayer;

	[PropertyDisplay("在独立窗口显示文字提示", uint.MaxValue, "将雷达窗口与提示窗口分离，可单独调整提示窗口位置", false, null, null, null)]
	public bool HintsInSeparateWindow;

	[PropertyDisplay("显示机制序列与计时提示", uint.MaxValue, "", false, null, null, null)]
	public bool ShowMechanicTimers = true;

	[PropertyDisplay("显示团队全局提示", uint.MaxValue, "", false, null, null, null)]
	public bool ShowGlobalHints = true;

	[PropertyDisplay("显示玩家专属提示与警告", uint.MaxValue, "", true, null, null, null)]
	public bool ShowPlayerHints = true;

	[PropertyDisplay("在游戏场景中显示移动提示", uint.MaxValue, "使用场景较少，可在游戏内显示箭头，指引部分机制的移动位置", false, null, null, null)]
	public bool ShowWorldArrows;

	public List<string> DisabledModules = new List<string>();

	public List<BossModuleInfo.Category> DisabledCategories = new List<BossModuleInfo.Category>();
}
