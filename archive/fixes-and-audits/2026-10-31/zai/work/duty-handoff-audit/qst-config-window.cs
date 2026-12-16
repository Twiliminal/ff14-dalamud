using System;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Utility;
using Questionable.Utils;
using Questionable.Windows.Common;
using Questionable.Windows.Common.Ui;
using Questionable.Windows.ConfigComponents;

namespace Questionable.Windows;

internal sealed class ConfigWindow : LWindow, IPersistableWindowConfig
{
	private readonly Configuration _configuration;

	private readonly DebugConfigComponent _debugConfigComponent;

	private readonly DutyConfigComponent _dutyConfigComponent;

	private readonly GeneralConfigComponent _generalConfigComponent;

	private readonly NotificationConfigComponent _notificationConfigComponent;

	private readonly PluginConfigComponent _pluginConfigComponent;

	private readonly IDalamudPluginInterface _pluginInterface;

	private readonly SinglePlayerDutyConfigComponent _singlePlayerDutyConfigComponent;

	private readonly StopConditionComponent _stopConditionComponent;

	public WindowConfig WindowConfig => _configuration.ConfigWindowConfig;

	public ConfigWindow(IDalamudPluginInterface pluginInterface, GeneralConfigComponent generalConfigComponent, PluginConfigComponent pluginConfigComponent, DutyConfigComponent dutyConfigComponent, SinglePlayerDutyConfigComponent singlePlayerDutyConfigComponent, StopConditionComponent stopConditionComponent, NotificationConfigComponent notificationConfigComponent, DebugConfigComponent debugConfigComponent, Configuration configuration)
		: base(LocalizeShortcut._L("Config - Questionable") + "###QuestionableConfig", (ImGuiWindowFlags)0)
	{
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0118: Unknown result type (might be due to invalid IL or missing references)
		//IL_0120: Unknown result type (might be due to invalid IL or missing references)
		//IL_014a: Expected Obj, but got Unknown
		_configuration = configuration;
		_debugConfigComponent = debugConfigComponent;
		_dutyConfigComponent = dutyConfigComponent;
		_generalConfigComponent = generalConfigComponent;
		_notificationConfigComponent = notificationConfigComponent;
		_pluginConfigComponent = pluginConfigComponent;
		_pluginInterface = pluginInterface;
		_singlePlayerDutyConfigComponent = singlePlayerDutyConfigComponent;
		_stopConditionComponent = stopConditionComponent;
		((Window)this).Size = new Vector2(400f, 400f);
		((Window)this).SizeCondition = (ImGuiCond)2;
		WindowSizeConstraints value = new WindowSizeConstraints();
		value.MinimumSize = new Vector2(400f, 400f);
		value.MaximumSize = default;
		((Window)this).SizeConstraints = value;
		if (_configuration.General.HideSponsorButton)
		{
			return;
		}
		((Window)this).TitleBarButtons.Add(new TitleBarButton
		{
			Icon = (FontAwesomeIcon)61444,
			IconOffset = LWindow.TitleBarIconOffset,
			Click = (ImGuiMouseButton _) =>
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = "https://ko-fi.com/alydev",
					UseShellExecute = true
				});
			},
			Priority = -100,
			ShowTooltip = () =>
			{
				//IL_0000: Unknown result type (might be due to invalid IL or missing references)
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				//IL_0015: Unknown result type (might be due to invalid IL or missing references)
				TooltipDisposable val = ImRaii.Tooltip();
				try
				{
					ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("Sponsor QST development")));
				}
				finally
				{
					val.Dispose();
				}
			}
		});
	}

	public void SaveWindowConfig()
	{
		_pluginInterface.SavePluginConfig((IPluginConfiguration)(object)_configuration);
	}

	public override void DrawContent()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		TabBarDisposable val = ImRaii.TabBar(ImU8String.op_Implicit("QuestionableConfigTabs"));
		try
		{
			if (!val)
			{
				return;
			}
			_generalConfigComponent.DrawTab();
			_pluginConfigComponent.DrawTab();
			_dutyConfigComponent.DrawTab();
			_singlePlayerDutyConfigComponent.DrawTab();
			_stopConditionComponent.DrawTab();
			_notificationConfigComponent.DrawTab();
			_debugConfigComponent.DrawTab();
			TabItemDisposable val2 = ImRaii.TabItem(ImU8String.op_Implicit(LocalizeShortcut._L("About") + "###QuestionableConfigTabs"));
			try
			{
				if (!(!val2))
				{
					DrawAboutTab();
				}
			}
			finally
			{
				val2.Dispose();
			}
		}
		finally
		{
			val.Dispose();
		}
	}

	private void DrawAboutTab()
	{
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0285: Unknown result type (might be due to invalid IL or missing references)
		Version version = typeof(QuestionablePlugin).Assembly.GetName().Version;
		ImGui.Text(ImU8String.op_Implicit("Questionable"));
		ImGui.SameLine();
		QstWidgets.Chip("v" + version.ToString(4), QstTheme.Info);
		Vector4 textMuted = QstTheme.TextMuted;
		ImGui.TextColored(ref textMuted, ImU8String.op_Implicit(LocalizeShortcut._L("CN adaptation maintained by QianChang")));
		if (QstWidgets.SectionHeader(LocalizeShortcut._L("Description"), "AboutDescription"))
		{
			ImGui.TextWrapped(ImU8String.op_Implicit(_pluginInterface.Manifest.Description ?? string.Empty));
		}
		if (QstWidgets.SectionHeader(LocalizeShortcut._L("Information"), "AboutInfo"))
		{
			DrawAboutRow(LocalizeShortcut._L("Author"), "liza, qstxiv, & various contributors & QianChang");
			DrawAboutRow(LocalizeShortcut._L("Upstream"), "PunishXIV/Questionable (alydev & contributors)");
			DrawAboutLinkRow(LocalizeShortcut._L("Source repository"), "QianChangUwU/Questionable", "https://github.com/QianChangUwU/Questionable");
			DrawAboutLinkRow(LocalizeShortcut._L("Upstream repository"), "PunishXIV/Questionable", "https://github.com/PunishXIV/Questionable");
		}
		if (QstWidgets.SectionHeader(LocalizeShortcut._L("Support & community"), "AboutSupport"))
		{
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61444, LocalizeShortcut._L("Sponsor upstream"), null, null, null, null, "/_/Questionable/Windows/ConfigWindow.cs", 114))
			{
				Util.OpenLink("https://ko-fi.com/alydev");
			}
			ImGui.SameLine();
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61444, LocalizeShortcut._L("Sponsor QianChang (afdian)"), null, null, null, null, "/_/Questionable/Windows/ConfigWindow.cs", 117))
			{
				Util.OpenLink("https://ifdian.net/a/QianChang");
			}
			ImGui.SameLine();
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61574, LocalizeShortcut._L("QianChang's Discord"), null, null, null, null, "/_/Questionable/Windows/ConfigWindow.cs", 120))
			{
				Util.OpenLink("https://discord.gg/K36BTSGGxN");
			}
			textMuted = QstTheme.TextMuted;
			ImGui.TextColored(ref textMuted, ImU8String.op_Implicit(LocalizeShortcut._L("Join QianChang's Discord for CN support and updates.")));
		}
		if (QstWidgets.SectionHeader(LocalizeShortcut._L("Required plugins:"), "AboutRequired"))
		{
			ImGui.TextWrapped(ImU8String.op_Implicit("vnavmesh · TextAdvance · Lifestream"));
		}
	}

	private static void DrawAboutRow(string label, string value)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		float num = Math.Max(110f, ImGui.CalcTextSize(ImU8String.op_Implicit(label), false, -1f).X + 16f);
		ImGui.Text(ImU8String.op_Implicit(label));
		ImGui.SameLine(num);
		ImGui.TextWrapped(ImU8String.op_Implicit(value));
	}

	private static void DrawAboutLinkRow(string label, string display, string url)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		float num = Math.Max(110f, ImGui.CalcTextSize(ImU8String.op_Implicit(label), false, -1f).X + 16f);
		ImGui.Text(ImU8String.op_Implicit(label));
		ImGui.SameLine(num);
		ImGui.TextColored(ref QstTheme.Accent, ImU8String.op_Implicit(display));
		if (ImGui.IsItemHovered())
		{
			ImGui.SetMouseCursor((ImGuiMouseCursor)7);
			ImGui.SetTooltip(ImU8String.op_Implicit(url));
		}
		if (ImGui.IsItemClicked((ImGuiMouseButton)0))
		{
			Util.OpenLink(url);
		}
	}
}
