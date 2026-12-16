using System;
using System.Collections.Generic;
using System.Linq;

namespace BossMod.Autorotation;

public readonly record struct StrategyValues(List<StrategyConfig> Configs) : IStrategyCommon
{
	public readonly struct OptionRef(StrategyConfigTrack config, StrategyValueTrack value)
	{
		public readonly StrategyConfigTrack Config = config;

		public readonly StrategyValueTrack Value = value;

		public OptionType As<OptionType>() where OptionType : Enum
		{
			if (Config.OptionEnum != typeof(OptionType))
			{
				throw new ArgumentException($"Unexpected option type for {Config.InternalName}: expected {Config.OptionEnum.FullName}, got {typeof(OptionType).FullName}");
			}
			return (OptionType)(object)Value.Option;
		}

		public float Priority(float defaultPrio)
		{
			if (!float.IsNaN(Value.PriorityOverride))
			{
				return Value.PriorityOverride;
			}
			return defaultPrio;
		}

		public float Priority()
		{
			return Priority(Config.Options[Value.Option].DefaultPriority);
		}
	}

	public readonly StrategyValue[] Values = Configs.Select((StrategyConfig c) => c.CreateEmpty()).ToArray();

	public Targeting Targeting => Option(SharedTrack.Targeting).As<Targeting>();

	public AOEStrategy AOE => Option(SharedTrack.AOE).As<AOEStrategy>();

	public OptionRef Option<TrackIndex>(TrackIndex index) where TrackIndex : Enum
	{
		int num = (int)(object)index;
		if (Configs[num] is StrategyConfigTrack config)
		{
			return new OptionRef(config, (StrategyValueTrack)Values[num]);
		}
		throw new ArgumentException($"wrong type for strategy option: got {Configs[num].GetType()}/{Values[num].GetType()}, expected Track type");
	}

	public float GetFloat<TrackIndex>(TrackIndex index) where TrackIndex : Enum
	{
		int num = (int)(object)index;
		if (Configs[num] is StrategyConfigFloat)
		{
			return ((StrategyValueFloat)Values[num]).Value;
		}
		throw new ArgumentException($"wrong type for strategy option: got {Configs[num].GetType()}/{Values[num].GetType()}, expected Float type");
	}

	public long GetInt<TrackIndex>(TrackIndex index) where TrackIndex : Enum
	{
		int num = (int)(object)index;
		if (Configs[num] is StrategyConfigInt)
		{
			return ((StrategyValueInt)Values[num]).Value;
		}
		throw new ArgumentException($"wrong type for strategy option: got {Configs[num].GetType()}/{Values[num].GetType()}, expected Int type");
	}
}
