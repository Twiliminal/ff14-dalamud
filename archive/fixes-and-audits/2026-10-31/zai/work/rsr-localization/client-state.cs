using System;
using Dalamud.Game;
using Dalamud.Game.ClientState;
using Dalamud.Game.ClientState.Conditions;
using Lumina.Excel.Sheets;

namespace Dalamud.Plugin.Services;

public interface IClientState : IDalamudService
{
	public delegate void ClassJobChangeDelegate(uint classJobId);

	public delegate void LevelChangeDelegate(uint classJobId, uint level);

	public delegate void LogoutDelegate(int type, int code);

	ClientLanguage ClientLanguage { get; }

	uint TerritoryType { get; }

	uint MapId { get; }

	uint Instance { get; }

	bool IsLoggedIn { get; }

	bool IsPvP { get; }

	bool IsPvPExcludingDen { get; }

	bool IsGPosing { get; }

	event Action<ZoneInitEventArgs> ZoneInit;

	event Action<uint> TerritoryChanged;

	event Action<uint> MapIdChanged;

	event Action<uint> InstanceChanged;

	event ClassJobChangeDelegate? ClassJobChanged;

	event LevelChangeDelegate? LevelChanged;

	event System.Action Login;

	event LogoutDelegate Logout;

	event System.Action EnterPvP;

	event System.Action LeavePvP;

	event Action<ContentFinderCondition> CfPop;

	bool IsClientIdle(out ConditionFlag blockingFlag);

	bool IsClientIdle()
	{
		ConditionFlag blockingFlag;
		return IsClientIdle(out blockingFlag);
	}
}
