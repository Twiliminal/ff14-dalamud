using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Reflection;
using Dalamud.Common;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.Interop.Generated;
using InteropGenerator.Runtime;
using Navmesh.Movement;

namespace Navmesh;

public sealed class Plugin : IDalamudPlugin, IDisposable
{
	private WindowSystem WindowSystem = new WindowSystem("vnavmesh");

	private NavmeshManager _navmeshManager;

	private FollowPath _followPath;

	private AsyncMoveRequest _asyncMove;

	private DTRProvider _dtrProvider;

	private MainWindow _wndMain;

	private IPCProvider _ipcProvider;

	public Plugin(IDalamudPluginInterface dalamud)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Expected Obj, but got Unknown
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Expected Obj, but got Unknown
		//IL_0297: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a1: Expected Obj, but got Unknown
		//IL_029c: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a1: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b4: Expected Obj, but got Unknown
		//IL_02d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e0: Expected Obj, but got Unknown
		//IL_02db: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f8: Expected Obj, but got Unknown
		//IL_0305: Unknown result type (might be due to invalid IL or missing references)
		//IL_030f: Expected Obj, but got Unknown
		Plugin plugin = this;
		if (!dalamud.ConfigDirectory.Exists)
		{
			dalamud.ConfigDirectory.Create();
		}
		object obj = ((object)dalamud).GetType().Assembly.GetType("Dalamud.Service`1", throwOnError: true).MakeGenericType(((object)dalamud).GetType().Assembly.GetType("Dalamud.Dalamud", throwOnError: true)).GetMethod("Get")
			.Invoke(null, BindingFlags.Default, null, Array.Empty<object>(), null);
		DalamudStartInfo val = (DalamudStartInfo)(obj?.GetType().GetProperty("StartInfo", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(obj));
		Resolver.GetInstance.Setup((nint)0, ((object)val.GameVersion)?.ToString() ?? "", new FileInfo(Path.Combine(dalamud.ConfigDirectory.FullName, "cs.json")));
		Addresses.Register();
		Resolver.GetInstance.Resolve();
		dalamud.Create<Service>(Array.Empty<object>());
		Service.Config.Load(dalamud.ConfigFile);
		Service.Config.Modified += () =>
		{
			Service.Config.Save(dalamud.ConfigFile);
		};
		_navmeshManager = new NavmeshManager(new DirectoryInfo(dalamud.ConfigDirectory.FullName + "/meshcache"));
		_followPath = new FollowPath(dalamud, _navmeshManager);
		_asyncMove = new AsyncMoveRequest(_navmeshManager, _followPath);
		_dtrProvider = new DTRProvider(_navmeshManager, _asyncMove, _followPath);
		MainWindow mainWindow = new MainWindow(_navmeshManager, _followPath, _asyncMove, _dtrProvider, dalamud.ConfigDirectory.FullName);
		((Window)mainWindow).IsOpen = dalamud.IsDev;
		_wndMain = mainWindow;
		_ipcProvider = new IPCProvider(_navmeshManager, _followPath, _asyncMove, _wndMain, _dtrProvider);
		WindowSystem.AddWindow((IWindow)(object)_wndMain);
		dalamud.UiBuilder.Draw += Draw;
		dalamud.UiBuilder.OpenConfigUi += () =>
		{
			((Window)plugin._wndMain).IsOpen = true;
		};
		CommandInfo val2 = new CommandInfo((HandlerDelegate)OnCommand)
		{
			HelpMessage = "Opens the debug menu.\n/vnav moveto <X> <Y> <Z> → move to raw coordinates\n/vnav movedir <X> <Y> <Z> → move this many units over (relative to player facing)\n/vnav movetarget → move to target's position\n/vnav moveflag → move to flag position\n/vnav flyto <X> <Y> <Z> → fly to raw coordinates\n/vnav flydir <X> <Y> <Z> → fly this many units over (relative to player facing)\n/vnav flytarget → fly to target's position\n/vnav flyflag → fly to flag position\n/vnav stop → stop all movement\n/vnav reload → reload current territory's navmesh from cache\n/vnav rebuild → rebuild current territory's navmesh from scratch\n/vnav aligncamera → toggle aligning camera to movement direction\n/vnav aligncamera true|yes|enable → enable aligning camera to movement direction\n/vnav aligncamera false|no|disable → disable aligning camera to movement direction\n/vnav dtr → toggle dtr status\n/vnav collider → toggle collision debug visualization",
			ShowInHelp = true
		};
		Service.CommandManager.AddHandler("/vnav", val2);
		Service.CommandManager.AddHandler("/vnavmesh", new CommandInfo((HandlerDelegate)OnCommand)
		{
			HelpMessage = val2.HelpMessage,
			ShowInHelp = false
		});
		Service.Framework.Update += OnUpdate;
	}

	public void Dispose()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected Obj, but got Unknown
		Service.Framework.Update -= OnUpdate;
		Service.CommandManager.RemoveHandler("/vnav");
		Service.CommandManager.RemoveHandler("/vnavmesh");
		Service.PluginInterface.UiBuilder.Draw -= Draw;
		WindowSystem.RemoveAllWindows();
		_ipcProvider.Dispose();
		_wndMain.Dispose();
		_dtrProvider.Dispose();
		_asyncMove.Dispose();
		_followPath.Dispose();
		_navmeshManager.Dispose();
	}

	public static void DuoLog(Exception ex)
	{
		DuoLog(ex, ex.Message);
		throw ex;
	}

	public static void DuoLog(Exception ex, string message)
	{
		Service.ChatGui.Print("[" + Service.PluginInterface.Manifest.Name + "] " + message, (string)null, (ushort?)null);
		Service.Log.Error(ex, message, Array.Empty<object>());
	}

	private void OnUpdate(IFramework fwk)
	{
		_navmeshManager.Update();
		_followPath.Update(fwk);
		_asyncMove.Update();
		_dtrProvider.Update();
	}

	private void Draw()
	{
		_wndMain.StartFrame();
		WindowSystem.Draw();
		_wndMain.EndFrame();
	}

	private void OnCommand(string command, string arguments)
	{
		Service.Log.Debug($"cmd: '{command}', args: '{arguments}'", Array.Empty<object>());
		if (arguments.Length == 0)
		{
			MainWindow wndMain = _wndMain;
			((Window)wndMain).IsOpen = !((Window)wndMain).IsOpen;
			return;
		}
		string[] array = arguments.Split(' ');
		string text = array[0];
		if (text == null)
		{
			return;
		}
		switch (text.Length)
		{
		case 6:
			switch (text[0])
			{
			case 'r':
				if (text == "reload")
				{
					_navmeshManager.Reload(allowLoadFromCache: true);
				}
				break;
			case 'm':
				if (text == "moveto")
				{
					MoveToCommand(array, relativeToPlayer: false, fly: false);
				}
				break;
			case 'f':
				if (text == "flydir" && array.Length > 3)
				{
					MoveToCommand(array, relativeToPlayer: true, fly: true);
				}
				break;
			}
			break;
		case 7:
			switch (text[0])
			{
			case 'r':
				if (text == "rebuild")
				{
					_navmeshManager.Reload(allowLoadFromCache: false);
				}
				break;
			case 'm':
				if (text == "movedir" && array.Length > 3)
				{
					MoveToCommand(array, relativeToPlayer: true, fly: false);
				}
				break;
			case 'f':
				if (text == "flyflag")
				{
					MoveFlagCommand(fly: true);
				}
				break;
			}
			break;
		case 8:
			switch (text[0])
			{
			case 'm':
				if (text == "moveflag")
				{
					MoveFlagCommand(fly: false);
				}
				break;
			case 'c':
				if (text == "collider")
				{
					Config config3 = Service.Config;
					config3.ForceShowGameCollision = !config3.ForceShowGameCollision;
					Service.Config.NotifyModified();
				}
				break;
			}
			break;
		case 10:
			if (text == "movetarget")
			{
				IGameObject target2 = Service.TargetManager.Target;
				if (target2 != null)
				{
					_asyncMove.MoveTo(target2.Position, fly: false);
				}
			}
			break;
		case 5:
			if (text == "flyto")
			{
				MoveToCommand(array, relativeToPlayer: false, fly: true);
			}
			break;
		case 9:
			if (text == "flytarget")
			{
				IGameObject target = Service.TargetManager.Target;
				if (target != null)
				{
					_asyncMove.MoveTo(target.Position, fly: true);
				}
			}
			break;
		case 4:
			if (text == "stop")
			{
				_followPath.Stop();
			}
			break;
		case 11:
			if (text == "aligncamera")
			{
				if (array.Length == 1)
				{
					Config config2 = Service.Config;
					config2.AlignCameraToMovement = !config2.AlignCameraToMovement;
				}
				else
				{
					AlignCameraCommand(array[1]);
				}
				Service.Config.NotifyModified();
			}
			break;
		case 3:
			if (text == "dtr")
			{
				Config config = Service.Config;
				config.EnableDTR = !config.EnableDTR;
				Service.Config.NotifyModified();
			}
			break;
		}
	}

	private void MoveToCommand(string[] args, bool relativeToPlayer, bool fly)
	{
		IPlayerCharacter obj = (relativeToPlayer ? Service.ObjectTable.LocalPlayer : null);
		Vector3 vector = ((obj != null) ? ((IGameObject)obj).Position : default(Vector3));
		Vector3 vector2 = new Vector3(float.Parse(args[1], CultureInfo.InvariantCulture), float.Parse(args[2], CultureInfo.InvariantCulture), float.Parse(args[3], CultureInfo.InvariantCulture));
		_asyncMove.MoveTo(vector + vector2, fly);
	}

	private void MoveFlagCommand(bool fly)
	{
		if (_navmeshManager.Query != null)
		{
			Vector3? vector = MapUtils.FlagToPoint(_navmeshManager.Query);
			if (vector.HasValue)
			{
				_asyncMove.MoveTo(vector.Value, fly);
			}
		}
	}

	private void AlignCameraCommand(string arg)
	{
		arg = arg.ToLower();
		switch (arg)
		{
		case "true":
		case "yes":
		case "enable":
			Service.Config.AlignCameraToMovement = true;
			break;
		case "false":
		case "no":
		case "disable":
			Service.Config.AlignCameraToMovement = false;
			break;
		}
	}
}
