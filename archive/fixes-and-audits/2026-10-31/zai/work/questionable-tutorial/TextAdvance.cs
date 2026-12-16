using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.Toast;
using Dalamud.Plugin;
using ECommons;
using ECommons.Automation;
using ECommons.Automation.LegacyTaskManager;
using ECommons.Configuration;
using ECommons.DalamudServices;
using ECommons.DalamudServices.Legacy;
using ECommons.Events;
using ECommons.EzEventManager;
using ECommons.EzIpcManager;
using ECommons.ImGuiMethods;
using ECommons.Logging;
using ECommons.Schedulers;
using ECommons.SimpleGui;
using ECommons.Singletons;
using ECommons.SplatoonAPI;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using TextAdvance.Executors;
using TextAdvance.Navmesh;
using TextAdvance.Services;

namespace TextAdvance;

public class TextAdvance : IDalamudPlugin, IDisposable
{
	internal bool InCutscene;

	internal bool WasInCutscene;

	internal bool Enabled;

	private bool CanPressEsc;

	private Config Config;

	private bool LoggedIn;

	internal static TextAdvance P;

	internal Dictionary<uint, string> TerritoryNames = new Dictionary<uint, string>();

	internal const string BlockListNamespace = "TextAdvance.StopRequests";

	internal HashSet<string> BlockList;

	internal TaskManager TaskManager;

	internal SplatoonHandler SplatoonHandler;

	public NavmeshManager NavmeshManager;

	public Queue<Element> QueuedSplatoonElements = new Queue<Element>();

	public static Config C => P.Config;

	public string Name => "TextAdvance";

	internal bool Locked => BlockList.Count != 0;

	public void Dispose()
	{
		Svc.Commands.RemoveHandler("/at");
		GenericHelpers.Safe(ExecSkipTalk.Shutdown);
		GenericHelpers.Safe(ExecPickReward.Shutdown);
		ECommonsMain.Dispose();
		P = null;
	}

	public TextAdvance(IDalamudPluginInterface pluginInterface)
	{
		P = this;
		ECommonsMain.Init(pluginInterface, (IDalamudPlugin)(object)this, Module.SplatoonAPI);
		new TickScheduler(() =>
		{
			//IL_0062: Unknown result type (might be due to invalid IL or missing references)
			//IL_006c: Expected Obj, but got Unknown
			//IL_0067: Unknown result type (might be due to invalid IL or missing references)
			//IL_006c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0073: Unknown result type (might be due to invalid IL or missing references)
			//IL_0083: Expected Obj, but got Unknown
			EzConfig.Migrate<Config>();
			Config = EzConfig.Init<Config>();
			new EzFrameworkUpdate(Tick);
			new EzLogout(Logout);
			ProperOnLogin.RegisterAvailable(Login);
			SplatoonHandler = new SplatoonHandler();
			Svc.Commands.AddHandler("/at", new CommandInfo((HandlerDelegate)HandleCommand)
			{
				ShowInHelp = true,
				HelpMessage = "toggles TextAdvance plugin.\\n/at y|yes|e|enable - turns on TextAdvance.\r\n/at n|no|d|disable - turns off TextAdvance.\r\n/at c|config|s|settings - opens TextAdvance settings.\r\n/at g - toggles visual quest target markers\r\n/at mtq - move to the first available quest location, if present (requires navmesh integration to be enabled)\r\n/at mtqstop - cancel all pending movement tasks\r\n/at mtf - move to flag"
			});
			if (Svc.ClientState.IsLoggedIn)
			{
				LoggedIn = true;
			}
			TerritoryNames = ((IEnumerable<TerritoryType>)Svc.Data.GetExcelSheet<TerritoryType>((Nullable)null, (string)null)).Where((TerritoryType x) =>
			{
				//IL_0002: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Unknown result type (might be due to invalid IL or missing references)
				//IL_001d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0022: Unknown result type (might be due to invalid IL or missing references)
				//IL_0025: Unknown result type (might be due to invalid IL or missing references)
				//IL_002a: Unknown result type (might be due to invalid IL or missing references)
				Nullable valueNullable = x.PlaceName.ValueNullable;
				if (!valueNullable.HasValue)
				{
					return false;
				}
				PlaceName valueOrDefault = valueNullable.GetValueOrDefault();
				return ((object)valueOrDefault.Name/*cast due to constrained. prefix*/).ToString().Length > 0;
			}).ToDictionary((TerritoryType x) => x.RowId, (TerritoryType x) =>
			{
				//IL_0027: Unknown result type (might be due to invalid IL or missing references)
				//IL_002c: Unknown result type (might be due to invalid IL or missing references)
				//IL_004b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0050: Unknown result type (might be due to invalid IL or missing references)
				//IL_0054: Unknown result type (might be due to invalid IL or missing references)
				//IL_0067: Unknown result type (might be due to invalid IL or missing references)
				//IL_006c: Unknown result type (might be due to invalid IL or missing references)
				//IL_0085: Unknown result type (might be due to invalid IL or missing references)
				//IL_008a: Unknown result type (might be due to invalid IL or missing references)
				//IL_008e: Unknown result type (might be due to invalid IL or missing references)
				//IL_0093: Unknown result type (might be due to invalid IL or missing references)
				//IL_00cc: Unknown result type (might be due to invalid IL or missing references)
				//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
				//IL_00f2: Unknown result type (might be due to invalid IL or missing references)
				//IL_00f7: Unknown result type (might be due to invalid IL or missing references)
				//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(3, 3);
				defaultInterpolatedStringHandler.AppendFormatted(x.RowId);
				defaultInterpolatedStringHandler.AppendLiteral(" | ");
				Nullable valueNullable = x.PlaceName.ValueNullable;
				Nullable value;
				if (!valueNullable.HasValue)
				{
					value = null;
				}
				else
				{
					PlaceName valueOrDefault = valueNullable.GetValueOrDefault();
					value = valueOrDefault.Name;
				}
				defaultInterpolatedStringHandler.AppendFormatted(value);
				Nullable valueNullable2 = x.ContentFinderCondition.ValueNullable;
				string value3;
				if (valueNullable2.HasValue)
				{
					ContentFinderCondition valueOrDefault2 = valueNullable2.GetValueOrDefault();
					if (((object)valueOrDefault2.Name/*cast due to constrained. prefix*/).ToString().Length > 0)
					{
						DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(3, 1);
						defaultInterpolatedStringHandler2.AppendLiteral(" (");
						valueNullable2 = x.ContentFinderCondition.ValueNullable;
						Nullable value2;
						if (!valueNullable2.HasValue)
						{
							value2 = null;
						}
						else
						{
							valueOrDefault2 = valueNullable2.GetValueOrDefault();
							value2 = valueOrDefault2.Name;
						}
						defaultInterpolatedStringHandler2.AppendFormatted(value2);
						defaultInterpolatedStringHandler2.AppendLiteral(")");
						value3 = defaultInterpolatedStringHandler2.ToStringAndClear();
						goto IL_011d;
					}
				}
				value3 = string.Empty;
				goto IL_011d;
				IL_011d:
				defaultInterpolatedStringHandler.AppendFormatted(value3);
				return defaultInterpolatedStringHandler.ToStringAndClear();
			});
			BlockList = Svc.PluginInterface.GetOrCreateData<HashSet<string>>("TextAdvance.StopRequests", (Func<HashSet<string>>)(() => new HashSet<string>()));
			BlockList.Clear();
			AutoCutsceneSkipper.Init(CutsceneSkipHandler);
			TaskManager = new TaskManager
			{
				AbortOnTimeout = true
			};
			new EzTerritoryChanged(ClientState_TerritoryChanged);
			ExecSkipTalk.Init();
			ExecPickReward.Init();
			NavmeshManager = new NavmeshManager();
			SingletonServiceManager.Initialize(typeof(ServiceManager));
			EzIPC.OnSafeInvocationException += EzIPC_OnSafeInvocationException;
		}, 0L);
	}

	private void EzIPC_OnSafeInvocationException(Exception obj)
	{
		InternalLog.Error($"IPC error: {obj}");
	}

	private void ClientState_TerritoryChanged(uint obj)
	{
		SplatoonHandler.Reset();
		ExecAutoInteract.InteractedObjects.Clear();
	}

	private unsafe bool CutsceneSkipHandler(nint ptr)
	{
		if (Svc.ClientState.TerritoryType.EqualsAny(670u) && GenericHelpers.TryGetAddonByName<AtkUnitBase>("FadeMiddle", out AtkUnitBase* AddonPtr) && ((AtkUnitBase)AddonPtr).IsVisible)
		{
			return false;
		}
		if (!P.Locked && (!P.IsDisableButtonHeld() || !P.IsEnabled()) && P.IsEnabled())
		{
			return C.GetEnableCutsceneEsc();
		}
		return false;
	}

	private void Logout()
	{
		SplatoonHandler.Reset();
		if (!Config.DontAutoDisable)
		{
			Enabled = false;
		}
	}

	private void Login()
	{
		SplatoonHandler.Reset();
		LoggedIn = true;
	}

	private void HandleCommand(string command, string arguments)
	{
		//IL_0203: Unknown result type (might be due to invalid IL or missing references)
		//IL_0208: Unknown result type (might be due to invalid IL or missing references)
		//IL_020f: Unknown result type (might be due to invalid IL or missing references)
		//IL_021b: Expected Obj, but got Unknown
		if (arguments == "test")
		{
			return;
		}
		if (arguments.EqualsIgnoreCaseAny("s", "settings", "c", "config"))
		{
			EzConfigGui.Open();
			return;
		}
		if (arguments.EqualsIgnoreCaseAny("g", "gui"))
		{
			Config.QTIEnabled = !Config.QTIEnabled;
			if (Config.QTIEnabled)
			{
				Notify.Info("Quest target indicators enabled");
			}
			else
			{
				Notify.Info("Quest target indicators disabled");
			}
			return;
		}
		if (arguments.EqualsIgnoreCaseAny("mtq"))
		{
			ServiceManager.MoveManager.MoveToQuest();
			return;
		}
		if (arguments.EqualsIgnoreCaseAny("mtf"))
		{
			ServiceManager.MoveManager.MoveToFlag();
			return;
		}
		if (arguments.EqualsIgnoreCaseAny("mtqstop"))
		{
			ServiceManager.EntityOverlay.TaskManager.Abort();
			if (C.Navmesh)
			{
				P.NavmeshManager.Stop();
			}
			return;
		}
		if (arguments.EqualsIgnoreCase("d"))
		{
			if (Svc.Targets.Target != null)
			{
				GenericHelpers.Copy(new ObjectDescriptor(Svc.Targets.Target, name: true).AsCtorString());
			}
			return;
		}
		Enabled = arguments.EqualsIgnoreCaseAny("enable", "e", "yes", "y") || (!arguments.EqualsIgnoreCaseAny("disable", "d", "no", "n") && !Enabled);
		if (!C.NotifyDisableManualState)
		{
			Svc.Toasts.ShowQuest("Auto advance " + (Enabled ? "globally enabled" : "disabled (except custom territories)"), new QuestToastOptions
			{
				PlaySound = true,
				DisplayCheckmark = true
			});
		}
	}

	internal bool IsEnabled(bool pure = false)
	{
		if (Enabled || ServiceManager.IPCProvider.IsInExternalControl() || IsTerritoryEnabled() || IsEnableButtonHeld())
		{
			return !Locked | pure;
		}
		return false;
	}

	internal bool IsTerritoryEnabled()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return false;
		}
		if (C.TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.IsEnabled();
		}
		return false;
	}

	private void Tick()
	{
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Element result;
			while (QueuedSplatoonElements.TryDequeue(out result))
			{
				if (Splatoon.IsConnected() && result.IsValid())
				{
					Splatoon.DisplayOnce(result);
				}
			}
			ExecSkipTalk.IsEnabled = false;
			ExecPickReward.IsEnabled = false;
			ExecAutoSnipe.IsEnabled = false;
			if (LoggedIn && IClientStateExtensions.get_LocalPlayer(Svc.ClientState) != null)
			{
				LoggedIn = false;
				HashSet<string> autoEnableNames = Config.AutoEnableNames;
				string? text = ((object)((IGameObject)IClientStateExtensions.get_LocalPlayer(Svc.ClientState)).Name).ToString();
				Nullable valueNullable = IClientStateExtensions.get_LocalPlayer(Svc.ClientState).HomeWorld.ValueNullable;
				object obj;
				if (!valueNullable.HasValue)
				{
					obj = null;
				}
				else
				{
					World valueOrDefault = valueNullable.GetValueOrDefault();
					obj = ((object)valueOrDefault.Name/*cast due to constrained. prefix*/).ToString();
				}
				if (autoEnableNames.Contains(text + "@" + (string?)obj))
				{
					Enabled = true;
					if (!C.NotifyDisableOnLogin)
					{
						Notify.Success("Auto text advance has been automatically enabled on this character");
					}
				}
			}
			InCutscene = Svc.Condition[(ConditionFlag)35] || Svc.Condition[(ConditionFlag)78];
			if (!Locked && (!IsDisableButtonHeld() || !IsEnabled()))
			{
				if (IsEnabled())
				{
					if (Config.GetEnableCutsceneSkipConfirm() && InCutscene)
					{
						ExecConfirmCutsceneSkip.Tick();
					}
					if (Config.GetEnableAutoInteract())
					{
						ExecAutoInteract.Tick();
					}
				}
				if (IsEnabled() && (Svc.Condition[(ConditionFlag)32] || Svc.Condition[(ConditionFlag)33] || Svc.Condition[(ConditionFlag)31] || Svc.Condition[(ConditionFlag)30] || Svc.Condition[(ConditionFlag)38] || Svc.Condition[(ConditionFlag)39] || Svc.Condition[(ConditionFlag)50] || Svc.Condition[(ConditionFlag)58] || Svc.Condition[(ConditionFlag)71] || Svc.Condition[(ConditionFlag)9] || Svc.Condition[(ConditionFlag)65] || InCutscene))
				{
					if (Config.GetEnableTalkSkip())
					{
						ExecSkipTalk.IsEnabled = true;
					}
					if (Config.GetEnableQuestComplete())
					{
						ExecQuestComplete.Tick();
					}
					if (Config.GetEnableQuestAccept())
					{
						ExecQuestAccept.Tick();
					}
					if (Config.GetEnableRequestHandin())
					{
						ExecRequestComplete.Tick();
					}
					if (Config.GetEnableRequestFill())
					{
						ExecRequestFill.Tick();
					}
					if (Config.GetEnableRewardPick())
					{
						ExecPickReward.IsEnabled = true;
					}
				}
			}
			WasInCutscene = InCutscene;
		}
		catch (NullReferenceException ex)
		{
			PluginLog.Debug(ex.Message + ex.StackTrace);
		}
		catch (Exception ex2)
		{
			Svc.Chat.Print(ex2.Message + ex2.StackTrace, (string)null, (ushort?)null);
		}
	}

	internal unsafe bool IsDisableButtonHeld()
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		ImGuiIOPtr iO;
		if (Config.TempDisableButton == Button.ALT)
		{
			iO = ImGui.GetIO();
			if (iO.KeyAlt)
			{
				return !((Framework)Framework.Instance()).WindowInactive;
			}
		}
		if (Config.TempDisableButton == Button.CTRL)
		{
			iO = ImGui.GetIO();
			if (iO.KeyCtrl)
			{
				return !((Framework)Framework.Instance()).WindowInactive;
			}
		}
		if (Config.TempDisableButton == Button.SHIFT)
		{
			iO = ImGui.GetIO();
			if (iO.KeyShift)
			{
				return !((Framework)Framework.Instance()).WindowInactive;
			}
		}
		return false;
	}

	private unsafe bool IsEnableButtonHeld()
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		ImGuiIOPtr iO;
		if (Config.TempEnableButton == Button.ALT)
		{
			iO = ImGui.GetIO();
			if (iO.KeyAlt)
			{
				return !((Framework)Framework.Instance()).WindowInactive;
			}
		}
		if (Config.TempEnableButton == Button.CTRL)
		{
			iO = ImGui.GetIO();
			if (iO.KeyCtrl)
			{
				return !((Framework)Framework.Instance()).WindowInactive;
			}
		}
		if (Config.TempEnableButton == Button.SHIFT)
		{
			iO = ImGui.GetIO();
			if (iO.KeyShift)
			{
				return !((Framework)Framework.Instance()).WindowInactive;
			}
		}
		return false;
	}
}
