using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using ECommons.Logging;
using Lumina.Excel.Sheets;
using RotationSolver.Basic;
using RotationSolver.Basic.Actions;
using RotationSolver.Basic.Attributes;
using RotationSolver.Basic.Data;
using RotationSolver.Basic.Helpers;
using RotationSolver.Basic.Rotations;
using RotationSolver.Basic.Rotations.Duties;
using RotationSolver.Helpers;

namespace RotationSolver.Updaters;

internal static class RotationUpdater
{
	internal record CustomRotationGroup(Job JobId, Job[] ClassJobIds, Type[] Rotations);

	private class SimpleGrouping<TKey, TElement>(TKey key, IEnumerable<TElement> elements) : IGrouping<TKey, TElement>, IEnumerable<TElement>, IEnumerable
	{
		private readonly IEnumerable<TElement> _elements = elements;

		public TKey Key { get; } = key;

		public IEnumerator<TElement> GetEnumerator()
		{
			return _elements.GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return _elements.GetEnumerator();
		}
	}

	private static string _curDutyRotationName = string.Empty;

	private static IEnumerable<IGrouping<string, IAction>>? _groupedActions;

	private static (ICustomRotation? Rotation, DutyRotation? Duty, bool IsPvP, Job Job) _groupedActionsKey;

	private static long _groupedActionsTick;

	private const long GroupedActionsRefreshMs = 1000L;

	internal static SortedList<JobRole, CustomRotationGroup[]> CustomRotationsDict { get; private set; } = new SortedList<JobRole, CustomRotationGroup[]>();

	internal static Dictionary<Job, Dictionary<CombatType, List<ICustomRotation>>> CustomRotationsLookup { get; private set; } = new Dictionary<Job, Dictionary<CombatType, List<ICustomRotation>>>();

	internal static CustomRotationGroup[] CustomRotations { get; set; } = Array.Empty<CustomRotationGroup>();

	internal static SortedList<uint, Type[]> DutyRotations { get; set; } = new SortedList<uint, Type[]>();

	public static IAction[] CurrentRotationActions { get; private set; } = Array.Empty<IAction>();

	public static IEnumerable<IGrouping<string, IAction>>? AllGroupedActions
	{
		get
		{
			(ICustomRotation, DutyRotation, bool, Job) tuple = (DataCenter.CurrentRotation, DataCenter.CurrentDutyRotation, DataCenter.IsPvP, DataCenter.Job);
			long tickCount = Environment.TickCount64;
			if (_groupedActions != null)
			{
				var (customRotation, dutyRotation, flag, job) = tuple;
				var (customRotation2, dutyRotation2, flag2, job2) = _groupedActionsKey;
				if (customRotation == customRotation2 && dutyRotation == dutyRotation2 && flag == flag2 && job == job2 && tickCount - _groupedActionsTick < 1000)
				{
					goto IL_0166;
				}
			}
			IAction[] array = tuple.Item1?.AllActions ?? Array.Empty<IAction>();
			IAction[] array2 = tuple.Item2?.AllActions ?? Array.Empty<IAction>();
			int num = 0;
			IAction[] array3 = new IAction[array.Length + array2.Length];
			ReadOnlySpan<IAction> readOnlySpan = new ReadOnlySpan<IAction>(array);
			readOnlySpan.CopyTo(new Span<IAction>(array3).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			ReadOnlySpan<IAction> readOnlySpan2 = new ReadOnlySpan<IAction>(array2);
			readOnlySpan2.CopyTo(new Span<IAction>(array3).Slice(num, readOnlySpan2.Length));
			num += readOnlySpan2.Length;
			_groupedActions = GroupActions(new <>z__ReadOnlyArray<IAction>(array3));
			_groupedActionsKey = tuple;
			_groupedActionsTick = tickCount;
			goto IL_0166;
			IL_0166:
			return _groupedActions;
		}
	}

	public static void LoadBuiltInRotations()
	{
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		int num = 1;
		List<Assembly> list = new List<Assembly>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = typeof(RotationUpdater).Assembly;
		DutyRotations = LoadDutyRotationGroup(list);
		CustomRotations = LoadCustomRotationGroup(list);
		Dictionary<JobRole, List<CustomRotationGroup>> dictionary = new Dictionary<JobRole, List<CustomRotationGroup>>();
		CustomRotationGroup[] customRotations = CustomRotations;
		foreach (CustomRotationGroup customRotationGroup in customRotations)
		{
			JobsAttribute? customAttribute = customRotationGroup.Rotations[0].GetType().GetCustomAttribute<JobsAttribute>(inherit: true);
			Job job = ((customAttribute != null) ? customAttribute.Jobs[0] : Job.ADV);
			JobRole jobRole = Svc.Data.GetExcelSheet<ClassJob>((Nullable)null, (string)null).GetRow((uint)job).GetJobRole();
			if (!dictionary.TryGetValue(jobRole, out var value))
			{
				value = (dictionary[jobRole] = new List<CustomRotationGroup>());
			}
			value.Add(customRotationGroup);
		}
		CustomRotationsDict = new SortedList<JobRole, CustomRotationGroup[]>();
		foreach (KeyValuePair<JobRole, List<CustomRotationGroup>> item in dictionary)
		{
			List<CustomRotationGroup> value2 = item.Value;
			for (int i = 0; i < value2.Count - 1; i++)
			{
				for (int j = i + 1; j < value2.Count; j++)
				{
					if ((int)value2[i].JobId > (int)value2[j].JobId)
					{
						List<CustomRotationGroup> list3 = value2;
						num = j;
						int index = i;
						CustomRotationGroup value3 = value2[i];
						CustomRotationGroup value4 = value2[j];
						list3[num] = value3;
						value2[index] = value4;
					}
				}
			}
			CustomRotationsDict[item.Key] = value2.ToArray();
		}
	}

	private static SortedList<uint, Type[]> LoadDutyRotationGroup(List<Assembly> assemblies)
	{
		List<Type> list = new List<Type>();
		foreach (Assembly assembly in assemblies)
		{
			Type[] array = TryGetTypes(assembly);
			foreach (Type type in array)
			{
				if (type.IsAssignableTo(typeof(DutyRotation)) && !type.IsAbstract && type.GetConstructor(Array.Empty<Type>()) != null)
				{
					list.Add(type);
				}
			}
		}
		Dictionary<uint, List<Type>> dictionary = new Dictionary<uint, List<Type>>();
		foreach (Type item in list)
		{
			uint[] array2 = item.GetCustomAttribute<DutyTerritoryAttribute>()?.TerritoryIds ?? Array.Empty<uint>();
			foreach (uint key in array2)
			{
				if (dictionary.TryGetValue(key, out var value))
				{
					value.Add(item);
					continue;
				}
				int num = 1;
				List<Type> list2 = new List<Type>(num);
				CollectionsMarshal.SetCount(list2, num);
				CollectionsMarshal.AsSpan(list2)[0] = item;
				dictionary[key] = list2;
			}
		}
		SortedList<uint, Type[]> sortedList = new SortedList<uint, Type[]>();
		foreach (KeyValuePair<uint, List<Type>> item2 in dictionary)
		{
			sortedList.Add(item2.Key, item2.Value.ToArray());
		}
		return sortedList;
	}

	private static CustomRotationGroup[] LoadCustomRotationGroup(List<Assembly> assemblies)
	{
		List<Type> list = new List<Type>();
		foreach (Assembly assembly in assemblies)
		{
			Type[] array = TryGetTypes(assembly);
			foreach (Type type in array)
			{
				bool flag = false;
				Type[] interfaces = type.GetInterfaces();
				for (int j = 0; j < interfaces.Length; j++)
				{
					if (interfaces[j] == typeof(ICustomRotation))
					{
						flag = true;
						break;
					}
				}
				if (flag && !type.IsAbstract && !type.IsInterface && type.GetConstructor(Type.EmptyTypes) != null)
				{
					list.Add(type);
				}
			}
		}
		Dictionary<Job, List<Type>> dictionary = new Dictionary<Job, List<Type>>();
		foreach (Type item in list)
		{
			JobsAttribute customAttribute = item.GetCustomAttribute<JobsAttribute>(inherit: true);
			if (customAttribute == null)
			{
				PluginLog.Information("Rotation " + item.FullName + " has no Jobs attribute");
				continue;
			}
			Job key = customAttribute.Jobs[0];
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = new List<Type>();
				dictionary.Add(key, value);
			}
			value.Add(item);
		}
		List<CustomRotationGroup> list2 = new List<CustomRotationGroup>();
		foreach (KeyValuePair<Job, List<Type>> item2 in dictionary)
		{
			Job key2 = item2.Key;
			Type[] array2 = item2.Value.ToArray();
			list2.Add(new CustomRotationGroup(key2, array2[0].GetCustomAttribute<JobsAttribute>(inherit: true).Jobs, array2));
		}
		CustomRotationsLookup = new Dictionary<Job, Dictionary<CombatType, List<ICustomRotation>>>();
		return list2.ToArray();
	}

	public static Type[] TryGetTypes(Assembly assembly)
	{
		try
		{
			return assembly.GetTypes();
		}
		catch (Exception ex)
		{
			PluginLog.Warning("Failed to load the types from " + assembly.FullName + ": " + ex.Message);
			return Array.Empty<Type>();
		}
	}

	public static IEnumerable<IGrouping<string, IAction>>? GroupActions(IEnumerable<IAction> actions)
	{
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ed: Unknown result type (might be due to invalid IL or missing references)
		if (actions == null)
		{
			return null;
		}
		Dictionary<string, List<IAction>> dictionary = new Dictionary<string, List<IAction>>();
		foreach (IAction action2 in actions)
		{
			string key = string.Empty;
			if (action2 is IBaseAction { Info: var info } baseAction)
			{
				if (info.IsSpecialAction || baseAction.Setting.IsFakeAction || baseAction.Info.IsMountAction || (baseAction.Info.IsSystemAction && baseAction.AdjustedID != 3))
				{
					continue;
				}
				if (!baseAction.Info.IsOnSlot && baseAction.ID != 14415 && baseAction.ID != 14414)
				{
					key = string.Empty;
				}
				else if (baseAction.Info.IsSystemAction)
				{
					key = "System Action";
				}
				else
				{
					Action action = baseAction.Action;
					if (action.IsRoleAction)
					{
						if (DataCenter.Job == Job.BST)
						{
							continue;
						}
						key = "Role Action";
					}
					else if (baseAction.Info.IsPvPLimitBreak && DataCenter.IsPvP)
					{
						key = "PvP Limit Break";
					}
					else if (baseAction.Info.IsLimitBreak && !DataCenter.IsPvP)
					{
						key = "Limit Break";
					}
					else if (baseAction.Info.IsDutyAction)
					{
						key = "Duty Action";
					}
					else
					{
						key = (baseAction.Info.IsRealGCD ? "GCD" : "oGCD");
						key = ((!baseAction.Setting.IsFriendly) ? (key + "-Attack") : (key + "-Friendly"));
					}
				}
			}
			else if (action2 is IBaseItem && !DataCenter.IsPvP)
			{
				key = "Item";
			}
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = new List<IAction>());
			}
			value.Add(action2);
		}
		List<string> list2 = dictionary.Keys.ToList();
		list2.Sort(StringComparer.Ordinal);
		List<IGrouping<string, IAction>> list3 = new List<IGrouping<string, IAction>>();
		foreach (string item in list2)
		{
			list3.Add(new SimpleGrouping<string, IAction>(item, dictionary[item]));
		}
		return list3;
	}

	public static ICustomRotation[] GetRotations(Job playerJob, CombatType combatType)
	{
		if (Player.Object == null || CustomRotations.Length < 22)
		{
			return Array.Empty<ICustomRotation>();
		}
		if (!CustomRotationsLookup.TryGetValue(playerJob, out Dictionary<CombatType, List<ICustomRotation>> _))
		{
			InitReferenceDict(playerJob);
		}
		if (CustomRotationsLookup.TryGetValue(playerJob, out Dictionary<CombatType, List<ICustomRotation>> value2))
		{
			if (value2.Count == 0)
			{
				PluginLog.Warning($"No valid rotations found for {playerJob}");
				return Array.Empty<ICustomRotation>();
			}
			if (value2.TryGetValue(combatType, out var value3))
			{
				return value3.ToArray();
			}
		}
		return Array.Empty<ICustomRotation>();
	}

	public static void UpdateRotation()
	{
		UpdateCustomRotation();
		UpdateDutyRotation();
	}

	private static void UpdateDutyRotation()
	{
		if (!DutyRotations.TryGetValue(Svc.ClientState.TerritoryType, out Type[] value))
		{
			if (DataCenter.CurrentDutyRotation != null)
			{
				DataCenter.CurrentDutyRotation.Dispose();
				DataCenter.CurrentDutyRotation = null;
				_curDutyRotationName = string.Empty;
			}
			return;
		}
		Service.Config.DutyRotationChoice.TryGetValue(Svc.ClientState.TerritoryType, out string value2);
		string text = value2 ?? string.Empty;
		if (!(text == _curDutyRotationName) || DataCenter.CurrentDutyRotation == null)
		{
			Type chosenType = GetChosenType(value, text);
			if (chosenType != DataCenter.CurrentDutyRotation?.GetType())
			{
				DataCenter.CurrentDutyRotation?.Dispose();
				DataCenter.CurrentDutyRotation = GetRotation(chosenType);
				_curDutyRotationName = text;
			}
		}
		static DutyRotation? GetRotation(Type? t)
		{
			if (t == null)
			{
				return null;
			}
			try
			{
				return (DutyRotation)Activator.CreateInstance(t);
			}
			catch (Exception ex)
			{
				BasicWarningHelper.AddSystemWarning("Failed to create the rotation: " + t.Name);
				PluginLog.Error("Failed to create the rotation: " + t.Name + ": " + ex.Message);
				return null;
			}
		}
	}

	private static void UpdateCustomRotation()
	{
		if (Player.Object == null || CustomRotations.Length < 22)
		{
			return;
		}
		Job job = Player.Job;
		CombatType combatType = (DataCenter.IsPvP ? CombatType.PvP : CombatType.PvE);
		ICustomRotation? currentRotation = DataCenter.CurrentRotation;
		if (currentRotation != null && currentRotation.Job == job)
		{
			ICustomRotation? currentRotation2 = DataCenter.CurrentRotation;
			if (currentRotation2 != null && currentRotation2.GetAttributes()?.Type == combatType)
			{
				return;
			}
		}
		if (!CustomRotationsLookup.TryGetValue(job, out Dictionary<CombatType, List<ICustomRotation>> _))
		{
			InitReferenceDict(job);
		}
		if (CustomRotationsLookup.TryGetValue(job, out Dictionary<CombatType, List<ICustomRotation>> value2))
		{
			if (value2.Count == 0)
			{
				PluginLog.Warning($"No valid rotations found for {job}");
				return;
			}
			if (value2.TryGetValue(combatType, out var value3))
			{
				if (value3.Count == 0)
				{
					PluginLog.Information($"No valid {combatType} rotations found for {job}");
					return;
				}
				string text = (DataCenter.IsPvP ? Service.Config.PvPRotationChoice : Service.Config.RotationChoice);
				ICustomRotation customRotation = value3[0];
				foreach (ICustomRotation item in value3)
				{
					if (item.GetType().FullName == text)
					{
						customRotation = item;
						break;
					}
				}
				if (customRotation != DataCenter.CurrentRotation)
				{
					ChangeRotation(customRotation);
				}
				return;
			}
		}
		DataCenter.CurrentRotation = null;
		CurrentRotationActions = Array.Empty<IAction>();
	}

	public static void ChangeRotation(ICustomRotation rotation)
	{
		rotation.OnTerritoryChanged();
		DataCenter.CurrentRotation = rotation;
		CurrentRotationActions = DataCenter.CurrentRotation?.AllActions ?? Array.Empty<IAction>();
	}

	private static ICustomRotation? GetRotation(Type? t)
	{
		if (t == null)
		{
			return null;
		}
		try
		{
			return (ICustomRotation)Activator.CreateInstance(t);
		}
		catch (Exception ex)
		{
			PluginLog.Error($"Failed to create the rotation: {t.Name}: {ex.Message}\n{ex.InnerException?.Message}");
			return null;
		}
	}

	private static void InitReferenceDict(Job currentJob)
	{
		CustomRotationGroup[] customRotations = CustomRotations;
		foreach (CustomRotationGroup customRotationGroup in customRotations)
		{
			bool flag = false;
			Job[] classJobIds = customRotationGroup.ClassJobIds;
			for (int j = 0; j < classJobIds.Length; j++)
			{
				if (classJobIds[j] == currentJob)
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				continue;
			}
			Job[] classJobIds2 = customRotationGroup.ClassJobIds;
			foreach (Job key in classJobIds2)
			{
				if (!CustomRotationsLookup.TryGetValue(key, out Dictionary<CombatType, List<ICustomRotation>> value))
				{
					value = new Dictionary<CombatType, List<ICustomRotation>>
					{
						{
							CombatType.PvE,
							new List<ICustomRotation>()
						},
						{
							CombatType.PvP,
							new List<ICustomRotation>()
						}
					};
					CustomRotationsLookup[key] = value;
				}
				Type[] rotations = customRotationGroup.Rotations;
				foreach (Type type in rotations)
				{
					RotationAttribute customAttribute = type.GetCustomAttribute<RotationAttribute>();
					if (customAttribute == null || customAttribute.Disabled)
					{
						continue;
					}
					CombatType? combatType = customAttribute.Type;
					if (combatType.HasValue)
					{
						ICustomRotation rotation = GetRotation(type);
						if (rotation != null)
						{
							value[combatType.Value].Add(rotation);
						}
					}
				}
			}
		}
	}

	private static Type? GetChosenType(IEnumerable<Type> types, string name)
	{
		Type type = null;
		foreach (Type type2 in types)
		{
			if (type2.FullName == name)
			{
				type = type2;
				break;
			}
		}
		if (type == null)
		{
			foreach (Type type3 in types)
			{
				if (type3.Assembly.FullName != null && type3.Assembly.FullName.Contains("DefaultRotations", StringComparison.OrdinalIgnoreCase))
				{
					type = type3;
					break;
				}
			}
		}
		if (type == null)
		{
			using IEnumerator<Type> enumerator = types.GetEnumerator();
			if (enumerator.MoveNext())
			{
				type = enumerator.Current;
			}
		}
		return type;
	}
}
