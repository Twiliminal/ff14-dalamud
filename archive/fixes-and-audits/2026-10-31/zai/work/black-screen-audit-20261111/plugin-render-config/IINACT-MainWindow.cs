using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using FFXIV_ACT_Plugin.Config;
using NAudio.Wave;
using RainbowMage.OverlayPlugin;
using RainbowMage.OverlayPlugin.EventSources;
using RainbowMage.OverlayPlugin.WebSocket;

namespace IINACT.Windows;

public class MainWindow : Window, IDisposable
{
	private int selectedOverlayIndex;

	private Plugin Plugin { get; }

	public IPluginConfig? OverlayPluginConfig { get; set; }

	public BuiltinEventConfig? OverlayPluginEventConfig { get; set; }

	public IReadOnlyList<IOverlayTemplate>? OverlayPresets { get; set; }

	private string[]? OverlayNames => OverlayPresets?.Select((IOverlayTemplate x) => x.Name).ToArray();

	public ServerController? Server { get; set; }

	public MainWindow(Plugin plugin)
		: base($"IINACT v{plugin.Version}")
	{
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		WindowSizeConstraints value = new WindowSizeConstraints();
		value.MinimumSize = new Vector2(307f, 207f);
		value.MaximumSize = new Vector2(float.MaxValue, float.MaxValue);
		((Window)this).SizeConstraints = value;
		Plugin = plugin;
	}

	public void Dispose()
	{
	}

	public override void Draw()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		TabBarDisposable val = ImRaii.TabBar(ImU8String.op_Implicit("settingsTabs"));
		try
		{
			if (!(!val))
			{
				DrawMainWindow();
				DrawParseSettings();
				DrawTtsSettings();
				DrawWebSocketSettings();
				DrawTTSSettings();
			}
		}
		finally
		{
			val.Dispose();
		}
	}

	private void DrawMainWindow()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_007b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0138: Unknown result type (might be due to invalid IL or missing references)
		//IL_013e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0170: Unknown result type (might be due to invalid IL or missing references)
		//IL_0364: Unknown result type (might be due to invalid IL or missing references)
		//IL_04cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_04d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_04fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_0526: Unknown result type (might be due to invalid IL or missing references)
		//IL_05bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_0570: Unknown result type (might be due to invalid IL or missing references)
		TabItemDisposable val = ImRaii.TabItem(ImU8String.op_Implicit("运行状态"));
		try
		{
			if (!val)
			{
				return;
			}
			ImGui.Spacing();
			Vector4 dalamudGrey = ImGuiColors.DalamudGrey;
			ImGui.TextColored(ref dalamudGrey, ImU8String.op_Implicit("OverlayPlugin 状态:"));
			ImGuiHelpers.ScaledRelativeSameLine(155f, -1f);
			ImGui.Text(ImU8String.op_Implicit(Plugin.OverlayPluginStatus));
			ImGui.Spacing();
			ImGui.Separator();
			ImGui.Spacing();
			dalamudGrey = ImGuiColors.DalamudGrey;
			ImGui.TextColored(ref dalamudGrey, ImU8String.op_Implicit("Overlay URI 生成器:"));
			float nextItemWidth = ImGui.GetWindowWidth() * 0.8f;
			string[]? overlayNames = OverlayNames;
			string text = ((overlayNames != null) ? overlayNames[selectedOverlayIndex] : null) ?? "";
			string text2 = Plugin.Configuration.SelectedOverlay ?? text;
			if (text2 != text)
			{
				for (int i = 0; i < OverlayNames?.Length; i++)
				{
					string[]? overlayNames2 = OverlayNames;
					if (((overlayNames2 != null) ? overlayNames2[i] : null) == text2)
					{
						selectedOverlayIndex = i;
					}
				}
			}
			ImGui.SetNextItemWidth(nextItemWidth);
			if (ImGui.BeginCombo(ImU8String.op_Implicit("悬浮窗"), ImU8String.op_Implicit(text2), (ImGuiComboFlags)0))
			{
				for (int j = 0; j < OverlayNames?.Length; j++)
				{
					string[]? overlayNames3 = OverlayNames;
					string text3 = ((overlayNames3 != null) ? overlayNames3[j] : null) ?? "";
					if (ImGui.Selectable(ImU8String.op_Implicit(text3), text3 == text2, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						selectedOverlayIndex = j;
						Plugin.Configuration.SelectedOverlay = text3;
						Plugin.Configuration.Save();
					}
				}
				ImGui.EndCombo();
			}
			IOverlayTemplate overlayTemplate = OverlayPresets?[selectedOverlayIndex];
			Uri result = null;
			if (Server?.Address != null && Server.Port.HasValue)
			{
				Uri.TryCreate($"ws://{Server.Address}:{Server.Port}/ws", UriKind.Absolute, out result);
			}
			else if (OverlayPluginConfig != null && !string.IsNullOrEmpty(OverlayPluginConfig.WSServerIP) && OverlayPluginConfig.WSServerPort > 0)
			{
				Uri.TryCreate($"ws://{OverlayPluginConfig.WSServerIP}:{OverlayPluginConfig.WSServerPort}/ws", UriKind.Absolute, out result);
			}
			string text4 = (overlayTemplate?.ToOverlayUri(result))?.ToString() ?? "<生成URI失败>";
			ImGui.SetNextItemWidth(nextItemWidth);
			ImGui.InputText(ImU8String.op_Implicit("URI"), ref text4, 1000, (ImGuiInputTextFlags)16384, (ImGuiInputTextCallbackDelegate)null);
			ImGui.Spacing();
			ImGui.Separator();
			ImGui.Spacing();
			string text5 = ((Server == null) ? "初始化中..." : "已停止");
			ServerController? server = Server;
			if (server != null && server.Running)
			{
				text5 = $"监听 {Server?.Address}:{Server?.Port}";
			}
			ServerController? server2 = Server;
			if (server2 != null && server2.Failed)
			{
				text5 = Server.LastException?.Message ?? "失败";
				if (Server.LastException is SocketException { ErrorCode: 10048 })
				{
					text5 = $"端口 {Server?.Port} 已被占用";
				}
			}
			dalamudGrey = ImGuiColors.DalamudGrey;
			ImU8String val2 = new ImU8String(13, 0);
			val2.AppendLiteral("WebSocket 服务:");
			ImGui.TextColored(ref dalamudGrey, val2);
			ImGuiHelpers.ScaledRelativeSameLine(155f, -1f);
			ImGui.Text(ImU8String.op_Implicit(text5));
			ImGui.GetWindowDpiScale();
			ServerController? server3 = Server;
			if (server3 != null && server3.Running)
			{
				if (ImGui.Button(ImU8String.op_Implicit("停止"), default(Vector2)))
				{
					Server.Stop();
					if (OverlayPluginConfig != null)
					{
						OverlayPluginConfig.WSServerRunning = false;
						OverlayPluginConfig.Save();
					}
				}
				ImGui.SameLine();
				if (ImGui.Button(ImU8String.op_Implicit("重启"), default(Vector2)))
				{
					Server.Restart();
					if (OverlayPluginConfig != null)
					{
						OverlayPluginConfig.WSServerRunning = true;
						OverlayPluginConfig.Save();
					}
				}
			}
			else if (Server != null && ImGui.Button(ImU8String.op_Implicit("启动"), default(Vector2)))
			{
				Server.Start();
				if (OverlayPluginConfig != null)
				{
					OverlayPluginConfig.WSServerRunning = true;
					OverlayPluginConfig.Save();
				}
			}
		}
		finally
		{
			val.Dispose();
		}
	}

	private void DrawParseSettings()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_0259: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_037e: Unknown result type (might be due to invalid IL or missing references)
		//IL_02fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_031f: Unknown result type (might be due to invalid IL or missing references)
		//IL_032a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0330: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_040e: Unknown result type (might be due to invalid IL or missing references)
		//IL_046c: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_052b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0572: Unknown result type (might be due to invalid IL or missing references)
		TabItemDisposable val = ImRaii.TabItem(ImU8String.op_Implicit("解析设置"));
		try
		{
			if (!val)
			{
				return;
			}
			ImGui.Spacing();
			float nextItemWidth = ImGui.GetWindowWidth() - 150f * ImGuiHelpers.GlobalScale;
			string logFilePath = Plugin.Configuration.LogFilePath;
			ImGui.SetNextItemWidth(nextItemWidth);
			ImGui.InputText(ImU8String.op_Implicit("日志文件路径"), ref logFilePath, 200, (ImGuiInputTextFlags)16384, (ImGuiInputTextCallbackDelegate)null);
			ImGui.SameLine();
			if (ImGuiComponents.DisabledButton((FontAwesomeIcon)61563, (int?)null, (Vector4?)null, (Vector4?)null, (Vector4?)null, 0.5f))
			{
				Plugin.FileDialogManager.OpenFolderDialog("选择保存日志的文件夹", (Action<bool, string>)((bool success, string path) =>
				{
					if (success)
					{
						Plugin.Configuration.LogFilePath = path;
						Plugin.Configuration.Save();
					}
				}), Plugin.Configuration.LogFilePath, false);
			}
			ImGui.Spacing();
			ImGui.SetNextItemWidth(nextItemWidth);
			if (ImGui.BeginCombo(ImU8String.op_Implicit("解析过滤器"), ImU8String.op_Implicit(GetParseFilterModeText((ParseFilterMode)Plugin.Configuration.ParseFilterMode)), (ImGuiComboFlags)0))
			{
				ParseFilterMode[] values = Enum.GetValues<ParseFilterMode>();
				foreach (ParseFilterMode parseFilterMode in values)
				{
					if (ImGui.Selectable(ImU8String.op_Implicit(GetParseFilterModeText(parseFilterMode)), Plugin.Configuration.ParseFilterMode == (int)parseFilterMode, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						Plugin.Configuration.ParseFilterMode = (int)parseFilterMode;
						Plugin.Configuration.Save();
					}
				}
				ImGui.EndCombo();
			}
			ImGui.Spacing();
			bool writeLogFile = Plugin.Configuration.WriteLogFile;
			if (ImGui.Checkbox(ImU8String.op_Implicit("写入网络日志文件"), ref writeLogFile))
			{
				Plugin.Configuration.WriteLogFile = writeLogFile;
				Plugin.Configuration.Save();
			}
			bool disablePvp = Plugin.Configuration.DisablePvp;
			if (ImGui.Checkbox(ImU8String.op_Implicit("在PvP中禁用写入网络日志文件"), ref disablePvp))
			{
				if (Plugin.ClientState.IsPvP & disablePvp)
				{
					Plugin.Configuration.DisableWritingPvpLogFile = true;
				}
				Plugin.Configuration.DisablePvp = disablePvp;
				Plugin.Configuration.Save();
			}
			bool logChatMessages = Plugin.Configuration.LogChatMessages;
			if (ImGui.Checkbox(ImU8String.op_Implicit("Include chat and echo messages in log files"), ref logChatMessages))
			{
				Plugin.Configuration.LogChatMessages = logChatMessages;
				Plugin.SetChatMessageLoggingEnabled(logChatMessages);
				Plugin.Configuration.Save();
			}
			bool autoDeleteNetworkLogs = Plugin.Configuration.AutoDeleteNetworkLogs;
			if (ImGui.Checkbox(ImU8String.op_Implicit("Automatically delete old network log files"), ref autoDeleteNetworkLogs))
			{
				Plugin.Configuration.AutoDeleteNetworkLogs = autoDeleteNetworkLogs;
				Plugin.Configuration.Save();
			}
			if (autoDeleteNetworkLogs)
			{
				int networkLogRetentionDays = Plugin.Configuration.NetworkLogRetentionDays;
				ImGui.Text(ImU8String.op_Implicit("Delete logs older than"));
				ImGui.SameLine();
				ImGui.SetNextItemWidth(30f * ImGuiHelpers.GlobalScale);
				if (ImGui.InputInt(ImU8String.op_Implicit("days"), ref networkLogRetentionDays, 0, 0, default(ImU8String), (ImGuiInputTextFlags)0))
				{
					Plugin.Configuration.NetworkLogRetentionDays = Math.Clamp(networkLogRetentionDays, 1, 3650);
					Plugin.Configuration.Save();
				}
			}
			bool disableDamageShield = Plugin.Configuration.DisableDamageShield;
			if (ImGui.Checkbox(ImU8String.op_Implicit("禁用伤害盾估计"), ref disableDamageShield))
			{
				Plugin.Configuration.DisableDamageShield = disableDamageShield;
				Plugin.Configuration.Save();
			}
			bool disableCombinePets = Plugin.Configuration.DisableCombinePets;
			if (ImGui.Checkbox(ImU8String.op_Implicit("禁用宠物合并"), ref disableCombinePets))
			{
				Plugin.Configuration.DisableCombinePets = disableCombinePets;
				Plugin.Configuration.Save();
			}
			bool endEncounterOutOfCombat = OverlayPluginEventConfig?.EndEncounterOutOfCombat ?? true;
			if (ImGui.Checkbox(ImU8String.op_Implicit("End encounter automatically after leaving combat"), ref endEncounterOutOfCombat) && OverlayPluginEventConfig != null)
			{
				OverlayPluginEventConfig.EndEncounterOutOfCombat = endEncounterOutOfCombat;
				if (OverlayPluginConfig != null)
				{
					OverlayPluginEventConfig.SaveConfig(OverlayPluginConfig);
					OverlayPluginConfig.Save();
				}
			}
			bool showDebug = Plugin.Configuration.ShowDebug;
			if (ImGui.Checkbox(ImU8String.op_Implicit("显示调试选项"), ref showDebug))
			{
				Plugin.Configuration.ShowDebug = showDebug;
				Plugin.Configuration.Save();
			}
			ImGui.Spacing();
			ImGui.Separator();
			ImGui.Spacing();
			string playerCharacterName = Plugin.Configuration.PlayerCharacterName;
			ImGui.SetNextItemWidth(nextItemWidth);
			if (ImGui.InputText(ImU8String.op_Implicit("Player name"), ref playerCharacterName, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
			{
				Plugin.Configuration.PlayerCharacterName = playerCharacterName;
				Plugin.Configuration.Save();
			}
			if (showDebug)
			{
				ImGui.Spacing();
				ImGui.Separator();
				ImGui.Spacing();
				bool simulateIndividualDoTCrits = Plugin.Configuration.SimulateIndividualDoTCrits;
				if (ImGui.Checkbox(ImU8String.op_Implicit("模拟单体 DoT 暴击"), ref simulateIndividualDoTCrits))
				{
					Plugin.Configuration.SimulateIndividualDoTCrits = simulateIndividualDoTCrits;
					Plugin.Configuration.Save();
				}
				bool showRealDoTTicks = Plugin.Configuration.ShowRealDoTTicks;
				if (ImGui.Checkbox(ImU8String.op_Implicit("显示真实 DoT Ticks"), ref showRealDoTTicks))
				{
					Plugin.Configuration.ShowRealDoTTicks = showRealDoTTicks;
					Plugin.Configuration.Save();
				}
			}
		}
		finally
		{
			val.Dispose();
		}
	}

	private void DrawTtsSettings()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_014f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0156: Unknown result type (might be due to invalid IL or missing references)
		//IL_016b: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bd: Unknown result type (might be due to invalid IL or missing references)
		TabItemDisposable val = ImRaii.TabItem(ImU8String.op_Implicit("Text to Speech"));
		try
		{
			if (!val)
			{
				return;
			}
			ImGui.Spacing();
			Vector4 dalamudGrey = ImGuiColors.DalamudGrey;
			ImGui.TextColored(ref dalamudGrey, ImU8String.op_Implicit("Google TTS:"));
			ImGui.Spacing();
			bool forceGoogleTts = Plugin.Configuration.ForceGoogleTts;
			if (ImGui.Checkbox(ImU8String.op_Implicit("Force Google TTS instead of SAPI"), ref forceGoogleTts))
			{
				Plugin.Configuration.ForceGoogleTts = forceGoogleTts;
				Plugin.Configuration.Save();
			}
			ImGui.Spacing();
			string googleTtsLanguage = Plugin.Configuration.GoogleTtsLanguage;
			ImGui.SetNextItemWidth(100f * ImGuiHelpers.GlobalScale);
			if (ImGui.InputText(ImU8String.op_Implicit("Language"), ref googleTtsLanguage, 10, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
			{
				Plugin.Configuration.GoogleTtsLanguage = googleTtsLanguage;
				Plugin.Configuration.Save();
			}
			ImGui.SameLine();
			dalamudGrey = ImGuiColors.DalamudGrey;
			ImGui.TextColored(ref dalamudGrey, ImU8String.op_Implicit("(e.g. ja, en, de, fr, ko)"));
			ImGui.Spacing();
			int deviceCount = WaveOut.DeviceCount;
			int ttsPlaybackDevice = Plugin.Configuration.TtsPlaybackDevice;
			string text = ((ttsPlaybackDevice == -1) ? "Default" : WaveOut.GetCapabilities(ttsPlaybackDevice).ProductName);
			ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
			if (!ImGui.BeginCombo(ImU8String.op_Implicit("Playback Device"), ImU8String.op_Implicit(text), (ImGuiComboFlags)0))
			{
				return;
			}
			if (ImGui.Selectable(ImU8String.op_Implicit("Default"), ttsPlaybackDevice == -1, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				Plugin.Configuration.TtsPlaybackDevice = -1;
				Plugin.Configuration.Save();
			}
			for (int i = 0; i < deviceCount; i++)
			{
				if (ImGui.Selectable(ImU8String.op_Implicit(WaveOut.GetCapabilities(i).ProductName), ttsPlaybackDevice == i, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					Plugin.Configuration.TtsPlaybackDevice = i;
					Plugin.Configuration.Save();
				}
			}
			ImGui.EndCombo();
		}
		finally
		{
			val.Dispose();
		}
	}

	private void DrawWebSocketSettings()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		TabItemDisposable val = ImRaii.TabItem(ImU8String.op_Implicit("WebSocket 服务"));
		try
		{
			if (!val)
			{
				return;
			}
			ImGui.Spacing();
			string text = OverlayPluginConfig?.WSServerIP ?? "";
			ImGui.InputText(ImU8String.op_Implicit("IP地址"), ref text, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			if (IPAddress.TryParse(text, out IPAddress address))
			{
				if (OverlayPluginConfig != null)
				{
					OverlayPluginConfig.WSServerIP = address.ToString();
				}
			}
			else if (text == "*" && OverlayPluginConfig != null)
			{
				OverlayPluginConfig.WSServerIP = "*";
			}
			string s = OverlayPluginConfig?.WSServerPort.ToString() ?? "";
			ImGui.InputText(ImU8String.op_Implicit("端口"), ref s, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			if (int.TryParse(s, out var result) && OverlayPluginConfig != null)
			{
				OverlayPluginConfig.WSServerPort = result;
			}
			OverlayPluginConfig?.Save();
		}
		finally
		{
			val.Dispose();
		}
	}

	private void DrawTTSSettings()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		TabItemDisposable val = ImRaii.TabItem(ImU8String.op_Implicit("文字转语音"));
		try
		{
			if (!val)
			{
				return;
			}
			ImGui.Spacing();
			bool useEdgeTTS = Plugin.Configuration.UseEdgeTTS;
			if (ImGui.Checkbox(ImU8String.op_Implicit("使用EdgeTTS（不勾选则使用本地TTS）"), ref useEdgeTTS))
			{
				Plugin.Configuration.UseEdgeTTS = useEdgeTTS;
				Plugin.Configuration.Save();
				Plugin.TextToSpeechProvider.SetUseEdgeTTS(useEdgeTTS);
			}
			if (useEdgeTTS)
			{
				ImGui.SameLine();
				if (ImGui.Button(ImU8String.op_Implicit("打开设置"), default(Vector2)))
				{
					Plugin.OpenEdgeTTSWindow();
				}
			}
			ImGui.Spacing();
			ImGui.Separator();
			ImGui.Spacing();
		}
		finally
		{
			val.Dispose();
		}
	}

	private string GetParseFilterModeText(ParseFilterMode mode)
	{
		return mode switch
		{
			ParseFilterMode.None => "无 (None)", 
			ParseFilterMode.Self => "仅自己 (Self)", 
			ParseFilterMode.Party => "仅小队成员 (Party)", 
			ParseFilterMode.Alliance => "仅团队成员 (Alliance)", 
			_ => mode.ToString(), 
		};
	}
}
