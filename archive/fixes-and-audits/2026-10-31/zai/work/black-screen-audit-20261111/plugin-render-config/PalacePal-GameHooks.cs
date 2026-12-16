using System;
using System.Text;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using Dalamud.Utility.Signatures;
using ECommons.DalamudServices.Legacy;
using Microsoft.Extensions.Logging;
using Pal.Client.Floors;

namespace Pal.Client.DependencyInjection;

internal sealed class GameHooks : IDisposable
{
	private unsafe delegate nint ActorVfxCreateDelegate(char* a1, nint a2, nint a3, float a4, char a5, ushort a6, char a7);

	private readonly ILogger<GameHooks> _logger;

	private readonly IObjectTable _objectTable;

	private readonly TerritoryState _territoryState;

	private readonly FrameworkService _frameworkService;

	[Signature("40 53 55 56 57 48 81 EC ?? ?? ?? ?? 0F 29 B4 24 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 0F B6 AC 24", DetourName = "ActorVfxCreate")]
	private Hook<ActorVfxCreateDelegate> ActorVfxCreateHook { get; init; }

	public GameHooks(ILogger<GameHooks> logger, IObjectTable objectTable, TerritoryState territoryState, FrameworkService frameworkService)
	{
		_logger = logger;
		_objectTable = objectTable;
		_territoryState = territoryState;
		_frameworkService = frameworkService;
		_logger.LogDebug("Initializing game hooks");
		SignatureHelper.Initialise(this);
		ActorVfxCreateHook.Enable();
		_logger.LogDebug("Game hooks initialized");
	}

	public unsafe nint ActorVfxCreate(char* a1, nint a2, nint a3, float a4, char a5, ushort a6, char a7)
	{
		try
		{
			if (_territoryState.IsInDeepDungeon())
			{
				string text = MemoryHelper.ReadString(new IntPtr(a1), Encoding.ASCII, 256);
				IGameObject val = _objectTable.CreateObjectReference(a2);
				IBattleChara val2 = (IBattleChara)(object)((val is IBattleChara) ? val : null);
				if (val2 != null && (((ICharacter)val2).NameId == 5042 || ((ICharacter)val2).NameId == 7395) && (text == "vfx/common/eff/dk05th_stdn0t.avfx" || text == "vfx/common/eff/dk05ht_ipws0t.avfx"))
				{
					_logger.LogDebug("VFX '{Path}' playing at {Location}", text, val.Position);
					_frameworkService.NextUpdateObjects.Enqueue(val.Address);
				}
			}
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "VFX Create Hook failed");
		}
		return ActorVfxCreateHook.Original(a1, a2, a3, a4, a5, a6, a7);
	}

	public void Dispose()
	{
		_logger.LogDebug("Disposing game hooks");
		ActorVfxCreateHook.Dispose();
	}
}
