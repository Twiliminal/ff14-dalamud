using System;
using BossMod.Autorotation;

namespace BossMod.AI;

internal sealed class AIManager(RotationModuleManager autorot, ActionManagerEx amex, MovementOverride movement) : IDisposable
{
	private readonly AIController _controller = new AIController(autorot.WorldState, amex, movement);

	public readonly AIConfig Config = Service.Config.Get<AIConfig>();

	public AIBehaviour? Behaviour { get; private set; }

	public string AIStatus { get; private set; } = "";

	public string NaviStatus { get; private set; } = "";

	public int MasterSlot => (int)Config.FollowSlot;

	public WorldState WorldState => autorot.Bossmods.WorldState;

	public float ForceMovementIn => Behaviour?.ForceMovementIn ?? float.MaxValue;

	public bool Enabled
	{
		get
		{
			return Config.Enabled;
		}
		set
		{
			if (Config.Enabled != value)
			{
				Config.Enabled = value;
			}
			if (!value && Behaviour != null)
			{
				SwitchToIdle();
			}
			else if (value && Behaviour == null)
			{
				SwitchToFollow(MasterSlot);
			}
		}
	}

	public void Dispose()
	{
		SwitchToIdle();
	}

	public void Update()
	{
		Enabled = Config.Enabled;
		if (!WorldState.Party.Members[MasterSlot].IsValid())
		{
			SwitchToIdle();
		}
		if (!Config.Enabled && Behaviour != null)
		{
			SwitchToIdle();
		}
		Actor actor = WorldState.Party.Player();
		Actor actor2 = WorldState.Party[MasterSlot];
		if (Behaviour != null && actor != null && actor2 != null && !WorldState.Party.Members[0].InCutscene)
		{
			Behaviour.Execute(actor, actor2);
		}
		else
		{
			_controller.Clear();
		}
		_controller.Update(actor, autorot.Hints, WorldState.CurrentTime);
		AIStatus = "AI: " + ((Behaviour != null) ? ("on, " + $"master={actor2?.Name}[{(int)(Config.FollowSlot + 1)}]") : "off");
		float value = ((_controller.NaviTargetPos.HasValue && actor != null) ? (_controller.NaviTargetPos.Value - actor.Position).Length() : 0f);
		NaviStatus = $"Navi={_controller.NaviTargetPos?.ToString() ?? "<none>"} (d={value:f3}, max-cast={MathF.Min(Behaviour?.ForceMovementIn ?? float.MaxValue, 1000f):f3})";
	}

	public void SwitchToIdle()
	{
		Behaviour?.Dispose();
		Behaviour = null;
		Config.FollowSlot = AIConfig.Slot.One;
		_controller.Clear();
	}

	public void SwitchToFollow(int masterSlot)
	{
		SwitchToIdle();
		Config.FollowSlot = (AIConfig.Slot)masterSlot;
		Behaviour = new AIBehaviour(_controller, autorot);
	}
}
