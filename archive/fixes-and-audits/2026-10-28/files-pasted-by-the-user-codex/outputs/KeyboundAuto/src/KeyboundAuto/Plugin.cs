#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Party;
using Dalamud.Game.NativeWrapper;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KeyboundAuto.Diagnostics;

namespace KeyboundAuto;

public sealed class Plugin : IDalamudPlugin, IDisposable
{
	private readonly WindowSystem _windowSystem = new WindowSystem("KeyboundAuto");

	private readonly ConfigWindow _configWindow;

	private ReadOnlyDiagnosticsSession _diagnosticsSession;

	internal ReadOnlyDiagnosticsSession DiagnosticsSession => _diagnosticsSession;

	internal int TypingStage => _state;

	internal string TargetWord => _targetWord;

	internal bool KeyboundActive => _ktgActive;

	internal string ConfigDirectory => Service.PluginInterface.GetPluginConfigDirectory();

	private readonly Action _drawAction;

	private DateTime _lastActionTime = DateTime.MinValue;

	private readonly Random _random = new Random();

	private int _state;

	private string _targetWord = string.Empty;

	private DateTime _stepTime = DateTime.MinValue;

	private DateTime _lastAfkTime = DateTime.MinValue;

	private bool _ktgActive;

	private double _currentInterval;

	private DateTime _lastDutyCheck = DateTime.MinValue;

	private DateTime _lastInteractTime = DateTime.MinValue;

	private bool _dutySubmitted;

	private DateTime _dutySubmittedTime = DateTime.MinValue;

	private DateTime _npcWaitStartTime = DateTime.MinValue;

	private const string RegistrationNpc = "报名登记员";

	private const ushort VK_RETURN = 13;

	private const ushort VK_CONTROL = 17;

	private const ushort VK_NUMPAD0 = 96;

	private const uint WM_KEYDOWN = 256u;

	private const uint WM_KEYUP = 257u;

	public string Name => "KeyboundAuto";

	private static nint GameWindowHandle => Service.PluginInterface.UiBuilder.WindowHandlePtr;

	public Plugin(IDalamudPluginInterface pluginInterface)
	{
		pluginInterface.Create<Service>(Array.Empty<object>());
		Service.Configuration = (pluginInterface.GetPluginConfig() as Configuration) ?? new Configuration();
		Service.Configuration.Initialize(pluginInterface);
		Service.Configuration.Enabled = false; // Every load starts with typing off.
		Service.CommandManager.AddHandler("/keyboundauto", new CommandInfo(OnCommand) { HelpMessage = "打开狒山词霸；start 启用，stop 停止。" });
		if (Service.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "KeyKing" && p.IsLoaded))
			Service.CommandManager.ProcessCommand("/xldisableplugin KeyKing");
		_configWindow = new ConfigWindow(this);
		_windowSystem.AddWindow(_configWindow);
		_drawAction = () =>
		{
			_windowSystem.Draw();
		};
		Service.PluginInterface.UiBuilder.Draw += _drawAction;
		Service.PluginInterface.UiBuilder.OpenMainUi += ToggleConfig;
		Service.PluginInterface.UiBuilder.OpenConfigUi += ToggleConfig;
		Service.Framework.Update += OnFrameworkUpdate;
		try { _diagnosticsSession = new ReadOnlyDiagnosticsSession(this); }
		catch (Exception ex) { Service.PluginLog.Warning(ex, "Read-only diagnostics unavailable; gameplay remains enabled independently."); }
		Service.PluginLog.Information("KeyboundAuto 0.2.4 loaded. Registration NPC confirm key is configurable; typing OFF until enabled.");
	}

	private void OnCommand(string command, string arguments)
	{
		switch (arguments.Trim().ToLowerInvariant())
		{
		case "start": case "resume": Service.Configuration.Enabled = true; Service.Configuration.Save(); break;
		case "stop": case "pause": Service.Configuration.Enabled = false; _state = 0; _targetWord = string.Empty; Service.Configuration.Save(); break;
		case "probe": _diagnosticsSession?.Queue(_diagnosticsSession.StartKeyboundProbe); _configWindow.IsOpen = true; break;
		case "export": _diagnosticsSession?.Queue(_diagnosticsSession.Export); break;
		default: _configWindow.IsOpen = true; break;
		}
	}

	private void ToggleConfig()
	{
		_configWindow.IsOpen = !_configWindow.IsOpen;
	}

	private unsafe void OnFrameworkUpdate(IFramework framework)
	{
		if (Service.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "KeyKing" && p.IsLoaded)) return;
		if (_configWindow.IsCapturingKey) return;
		if (Service.Configuration.AntiAfkEnabled && (DateTime.Now - _lastAfkTime).TotalSeconds >= (double)Service.Configuration.AntiAfkInterval)
		{
			SendKey(17);
			_lastAfkTime = DateTime.Now;
		}
		if (Service.Configuration.AutoDutyEnabled)
		{
			HandleAutoDuty();
		}
		if (!Service.Configuration.Enabled)
		{
			return;
		}
		DateTime now = DateTime.Now;
		if (_state == 0)
		{
			AtkUnitBase* ktgWord = GetAddonByName("KTGEWord");
			if (ktgWord == null)
			{
				_ktgActive = false;
				return;
			}
			List<string> words = GetVisibleWords(ktgWord);
			if (words.Count == 0)
			{
				_ktgActive = false;
			}
			else if (!_ktgActive)
			{
				_ktgActive = true;
				_currentInterval = GetRandomizedInterval();
				_lastActionTime = now;
			}
			else if (!((now - _lastActionTime).TotalMilliseconds < _currentInterval))
			{
				_targetWord = words[0];
				_currentInterval = GetRandomizedInterval();
				_lastActionTime = now;
				Service.PluginLog.Information("[KeyboundAuto] 目标: " + _targetWord);
				SendKey(13);
				_state = 1;
				_stepTime = now;
			}
			return;
		}
		double elapsed = (now - _stepTime).TotalMilliseconds;
		switch (_state)
		{
		case 1:
			if (elapsed >= 150.0)
			{
				SetInputText(_targetWord);
				_state = 2;
				_stepTime = now;
			}
			break;
		case 2:
			if (elapsed >= 100.0)
			{
				SendKey(13);
				_state = 3;
				_stepTime = now;
			}
			break;
		case 3:
			if (elapsed >= 300.0)
			{
				_state = 0;
			}
			break;
		}
	}

	private double GetRandomizedInterval()
	{
		int interval = Service.Configuration.Interval;
		double fluct = (double)Service.Configuration.IntervalFluctuation / 100.0;
		return (double)interval * (1.0 + (_random.NextDouble() * 2.0 - 1.0) * fluct);
	}

	private unsafe void HandleAutoDuty()
	{
		DateTime now = DateTime.Now;
		if ((now - _lastDutyCheck).TotalMilliseconds < 200.0)
		{
			return;
		}
		_lastDutyCheck = now;
		AtkUnitBase* enterDlg = GetAddonByName("KTGEnterDialogue");
		if (enterDlg != null && enterDlg->IsVisible)
		{
			_dutySubmitted = false;
			AtkValue* values = stackalloc AtkValue[1];
			values->Type = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType.Int;
			values->Int = 0;
			enterDlg->FireCallback(1u, values);
			_dutySubmitted = true;
			_dutySubmittedTime = now;
			Service.PluginLog.Information("[KeyboundAuto] 自动排本: 点击申请参加");
			return;
		}
		AtkUnitBase* yesno = GetAddonByName("SelectYesno");
		if (yesno != null)
		{
			if (AddonContainsText(yesno, "参加") && ClickButtonByText(yesno, "是"))
			{
				_dutySubmitted = false;
				Service.PluginLog.Information("[KeyboundAuto] 自动排本: 点击是");
			}
			return;
		}
		AtkUnitBase* confirm = GetAddonByName("ContentsFinderConfirm");
		if (confirm != null && confirm->IsVisible)
		{
			if (ClickButtonByText(confirm, "出发"))
			{
				Service.PluginLog.Information("[KeyboundAuto] 自动排本: 点击出发");
			}
			return;
		}
		AtkUnitBase* result = GetAddonByName("KTGResult");
		if (result != null && result->IsVisible)
		{
			if (ClickButtonByText(result, "退出"))
			{
				_dutySubmitted = false;
				_npcWaitStartTime = DateTime.MinValue;
				Service.PluginLog.Information("[KeyboundAuto] 自动退本: 点击退出");
			}
		}
		else if (_dutySubmitted)
		{
			if ((now - _dutySubmittedTime).TotalSeconds > 7.0)
			{
				_dutySubmitted = false;
				Service.PluginLog.Information("[KeyboundAuto] 排队超时，重新尝试");
			}
		}
		else
		{
			if (!IsPartyLeaderOrSolo() || (now - _lastInteractTime).TotalMilliseconds < 1000.0)
			{
				return;
			}
			IGameObject target = Service.TargetManager.Target;
			if (target != null && target.Name.ToString() == "报名登记员")
			{
				_npcWaitStartTime = DateTime.MinValue;
				SendKey((ushort)RegistrationConfirmKey.Normalize(Service.Configuration.RegistrationConfirmVirtualKey));
				_lastInteractTime = now;
				Service.PluginLog.Information("[KeyboundAuto] 与 NPC 交互");
			}
			else if (_npcWaitStartTime == DateTime.MinValue)
			{
				_npcWaitStartTime = now;
				Service.PluginLog.Information("[KeyboundAuto] 等待3秒后选中 NPC");
			}
			else
			{
				if ((now - _npcWaitStartTime).TotalSeconds < 3.0)
				{
					return;
				}
				_npcWaitStartTime = DateTime.MinValue;
				foreach (IGameObject obj in Service.ObjectTable)
				{
					if (obj != null && obj.Name.ToString() == "报名登记员")
					{
						Service.TargetManager.Target = obj;
						Service.PluginLog.Information("[KeyboundAuto] 自动选中: 报名登记员");
						break;
					}
				}
			}
		}
	}

	private unsafe static bool IsPartyLeaderOrSolo()
	{
		InfoProxyCrossRealm* crossRealm = InfoProxyCrossRealm.Instance();
		if (crossRealm != null && (crossRealm->IsInCrossRealmParty || crossRealm->IsCrossRealm))
		{
			bool isLeader = crossRealm->IsPartyLeader;
			Service.PluginLog.Information($"[KeyboundAuto] 跨服队伍, IsInCrossRealmParty: {crossRealm->IsInCrossRealmParty}, IsCrossRealm: {crossRealm->IsCrossRealm}, 是队长: {isLeader}");
			return isLeader;
		}
		IPartyList party = Service.PartyList;
		if (party.Length == 0)
		{
			return true;
		}
		IGameObject localPlayer = Service.ObjectTable[0];
		if (localPlayer == null)
		{
			return true;
		}
		string localName = localPlayer.Name.ToString();
		int leaderIndex = (int)party.PartyLeaderIndex;
		if (leaderIndex < 0 || leaderIndex >= party.Length)
		{
			return true;
		}
		IPartyMember leader = party[leaderIndex];
		bool isLeader2 = leader.Name.ToString() == localName;
		Service.PluginLog.Information($"[KeyboundAuto] 普通队伍, 队长: {leader.Name}, 本地: {localName}, 是队长: {isLeader2}");
		return isLeader2;
	}

	private unsafe static void ClickButton(AtkUnitBase* addon, AtkComponentButton* button)
	{
		if (button == null || addon == null)
		{
			return;
		}
		AtkComponentNode* ownerNode = button->OwnerNode;
		if (ownerNode != null)
		{
			AtkEvent* evt = ownerNode->AtkResNode.AtkEventManager.Event;
			if (evt != null)
			{
				addon->ReceiveEvent(evt->State.EventType, (int)evt->Param, evt, null);
			}
		}
	}

	private unsafe static bool AddonContainsText(AtkUnitBase* addon, string text)
	{
		List<string> strings = new List<string>();
		CollectFromUld(&addon->UldManager, strings, new HashSet<long>());
		return strings.Any((string s) => s.Contains(text));
	}

	private unsafe static bool ClickButtonByText(AtkUnitBase* addon, string text)
	{
		return ClickButtonByTextInUld(addon, &addon->UldManager, text, new HashSet<long>());
	}

	private unsafe static bool ClickButtonByTextInUld(AtkUnitBase* addon, AtkUldManager* uld, string text, HashSet<long> visited)
	{
		if (uld == null)
		{
			return false;
		}
		int count = uld->NodeListSize;
		for (int i = 0; i < count; i++)
		{
			AtkResNode* node = uld->NodeList[i];
			if (node == null || !visited.Add((long)node))
			{
				continue;
			}
			if (node->Type == NodeType.Text)
			{
				if (!node->IsVisible() || !(SafeReadText(&((AtkTextNode*)node)->NodeText) == text))
				{
					continue;
				}
				for (AtkResNode* parent = node->ParentNode; parent != null; parent = parent->ParentNode)
				{
					if ((int)parent->Type >= 1000 && parent->IsVisible())
					{
						AtkComponentBase* comp = *(AtkComponentBase**)((byte*)parent + 192);
						if (comp != null)
						{
							ClickButton(addon, (AtkComponentButton*)comp);
							return true;
						}
					}
				}
			}
			else if ((int)node->Type >= 1000)
			{
				AtkComponentBase* comp2 = *(AtkComponentBase**)((byte*)node + 192);
				if (comp2 != null && ClickButtonByTextInUld(addon, &comp2->UldManager, text, visited))
				{
					return true;
				}
			}
		}
		return false;
	}

	private unsafe static void SetInputText(string text)
	{
		AtkUnitBase* input = GetAddonByName("KTGInput");
		if (input == null)
		{
			return;
		}
		AtkUldManager* uld = &input->UldManager;
		int count = uld->NodeListSize;
		for (int i = 0; i < count; i++)
		{
			AtkResNode* node = uld->NodeList[i];
			if (node == null || (int)node->Type < 1000)
			{
				continue;
			}
			AtkComponentBase* comp = *(AtkComponentBase**)((byte*)node + 192);
			if (comp != null)
			{
				AtkComponentTextInput* textInput = (AtkComponentTextInput*)comp;
				Utf8String* evaluated = &textInput->EvaluatedString;
				if (evaluated->StringLength >= 0 && evaluated->StringLength <= 512)
				{
					textInput->RawString.SetString("");
					textInput->EvaluatedString.SetString("");
					textInput->RawString.SetString(text);
					textInput->EvaluatedString.SetString(text);
					Service.PluginLog.Information("[KeyboundAuto] 注入文本: " + text);
					return;
				}
			}
		}
		Service.PluginLog.Warning("[KeyboundAuto] 未找到 TextInput 组件");
	}

	private unsafe static AtkUnitBase* GetAddonByName(string name)
	{
		AtkUnitBasePtr addon = Service.GameGui.GetAddonByName(name);
		if (addon == null)
		{
			return null;
		}
		return (AtkUnitBase*)addon.Address;
	}

	private unsafe static List<string> GetVisibleWords(AtkUnitBase* addon)
	{
		List<string> result = new List<string>();
		if (addon == null)
		{
			return result;
		}
		CollectFromUld(&addon->UldManager, result, new HashSet<long>());
		return result;
	}

	private unsafe static void CollectFromUld(AtkUldManager* uld, List<string> result, HashSet<long> visited)
	{
		if (uld == null)
		{
			return;
		}
		int count = uld->NodeListSize;
		for (int i = 0; i < count; i++)
		{
			AtkResNode* node = uld->NodeList[i];
			if (node == null || !visited.Add((long)node))
			{
				continue;
			}
			if (node->Type == NodeType.Text)
			{
				string text = SafeReadText(&((AtkTextNode*)node)->NodeText);
				if (!string.IsNullOrEmpty(text))
				{
					result.Add(text);
				}
			}
			else if ((int)node->Type >= 1000)
			{
				AtkComponentBase* comp = *(AtkComponentBase**)((byte*)node + 192);
				if (comp != null)
				{
					CollectFromUld(&comp->UldManager, result, visited);
				}
			}
		}
	}

	private unsafe static string SafeReadText(Utf8String* s)
	{
		if (s == null)
		{
			return string.Empty;
		}
		try
		{
			ReadOnlySpan<byte> span = s->AsSpan();
			if (span.IsEmpty || span.Length > 512)
			{
				return string.Empty;
			}
			return StripColorCodes(Encoding.UTF8.GetString(span));
		}
		catch
		{
			return string.Empty;
		}
	}

	private static string StripColorCodes(string text)
	{
		StringBuilder sb = new StringBuilder();
		int i = 0;
		while (i < text.Length)
		{
			if (text[i] == '\u0002')
			{
				for (i++; i < text.Length && text[i] != '\u0003'; i++)
				{
				}
				if (i < text.Length)
				{
					i++;
				}
			}
			else
			{
				sb.Append(text[i]);
				i++;
			}
		}
		return sb.ToString();
	}

	private static void SendKey(ushort vk)
	{
		SendMessage(GameWindowHandle, 256u, vk, IntPtr.Zero);
		Thread.Sleep(1);
		SendMessage(GameWindowHandle, 257u, vk, IntPtr.Zero);
	}

	[DllImport("user32.dll")]
	private static extern nint SendMessage(nint hWnd, uint Msg, nint wParam, nint lParam);

	public void Dispose()
	{
		Service.Framework.Update -= OnFrameworkUpdate;
		try { _diagnosticsSession?.Dispose(); }
		catch (Exception ex) { Service.PluginLog.Warning(ex, "Read-only diagnostics cleanup failed."); }
		Service.PluginInterface.UiBuilder.Draw -= _drawAction;
		Service.PluginInterface.UiBuilder.OpenMainUi -= ToggleConfig;
		Service.PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
		Service.CommandManager.RemoveHandler("/keyboundauto");
		Service.Configuration.Save();
	}
}
