using System;
using Dalamud.Game.ClientState.Objects.Types;
using Questionable.External;

namespace Questionable.Controller.CombatModules;

internal sealed class RotationSolverRebornModule(RotationSolverRebornIpc rotationSolverRebornIpc) : ICombatModule, IDisposable
{
	private enum StateCommandType : byte
	{
		Off,
		Auto,
		TargetOnly,
		Manual
	}

	public bool CanHandleFight(CombatController.CombatData combatData)
	{
		return rotationSolverRebornIpc.IsEnabled;
	}

	public bool Start(CombatController.CombatData combatData)
	{
		return rotationSolverRebornIpc.RotationAuto();
	}

	public bool Stop()
	{
		rotationSolverRebornIpc.RotationStop();
		return true;
	}

	public void Update(IGameObject gameObject)
	{
	}

	public bool CanAttack(IBattleNpc target)
	{
		return true;
	}

	public void Dispose()
	{
		Stop();
	}
}
