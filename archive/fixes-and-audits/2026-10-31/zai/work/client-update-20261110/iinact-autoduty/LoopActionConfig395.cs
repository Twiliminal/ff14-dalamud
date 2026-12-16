using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace AutoDuty.Configurations;

public abstract class LoopActionConfig
{
	public static readonly Dictionary<LoopActionCategory, List<Tuple<Type, string>>> actionCategories;

	public abstract bool Locked { get; }

	static LoopActionConfig()
	{
		actionCategories = new Dictionary<LoopActionCategory, List<Tuple<Type, string>>>();
		Type typeFromHandle = typeof(LoopActionConfig<>);
		Type[] types = typeof(LoopActionConfig<>).Assembly.GetTypes();
		foreach (Type type in types)
		{
			if (!type.IsClass || type.IsAbstract || type == typeof(LoopActionConfigBare))
			{
				continue;
			}
			Type type2 = type;
			while (type2 != null && (!type2.IsGenericType || !(type2.GetGenericTypeDefinition() == typeFromHandle)))
			{
				Type baseType = type2.BaseType;
				if ((object)baseType != null && baseType.IsGenericType && type2.BaseType.GetGenericTypeDefinition() == typeFromHandle)
				{
					RuntimeHelpers.RunClassConstructor(type2.TypeHandle);
					string item = (type.GetProperty("Name", BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy)?.GetValue(null) as string) ?? string.Empty;
					LoopActionCategory loopActionCategory = (LoopActionCategory)(type.GetProperty("LoopActionCategory", BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy)?.GetValue(null) ?? ((object)LoopActionCategory.Global));
					Tuple<Type, string> item2 = new Tuple<Type, string>(type, item);
					LoopActionCategory[] values = Enum.GetValues<LoopActionCategory>();
					foreach (LoopActionCategory loopActionCategory2 in values)
					{
						if (loopActionCategory.HasFlag(loopActionCategory2))
						{
							if (!actionCategories.ContainsKey(loopActionCategory2))
							{
								actionCategories[loopActionCategory2] = new List<Tuple<Type, string>>();
							}
							actionCategories[loopActionCategory2].Add(item2);
						}
					}
					break;
				}
				type2 = type2.BaseType;
			}
		}
	}

	public abstract void Run(ref bool queue);

	public abstract void OnGUI(bool openWhenEnabled = true);

	public abstract bool OnGUIButton();
}
