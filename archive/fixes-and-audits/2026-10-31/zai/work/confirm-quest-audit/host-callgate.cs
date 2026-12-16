using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Ipc.Internal.Converters;
using Newtonsoft.Json;
using Serilog;

namespace Dalamud.Plugin.Ipc.Internal;

internal class CallGateChannel
{
	private readonly ThreadLocal<IpcContext> ipcExecutionContext = new ThreadLocal<IpcContext>();

	private readonly Lock subscriptionsLock = new Lock();

	private readonly HashSet<Delegate> subscriptions = new HashSet<Delegate>();

	private ImmutableList<Delegate>? subscriptionsCopy;

	public string Name { get; init; }

	public IReadOnlyList<Delegate> Subscriptions
	{
		get
		{
			ImmutableList<Delegate> immutableList = subscriptionsCopy;
			if (immutableList != null)
			{
				return immutableList;
			}
			using (subscriptionsLock.EnterScope())
			{
				return subscriptionsCopy ?? (subscriptionsCopy = subscriptions.ToImmutableList());
			}
		}
	}

	public Delegate? Action { get; set; }

	public Delegate? Func { get; set; }

	public bool IsEmpty
	{
		get
		{
			if ((object)Action == null && (object)Func == null)
			{
				return Subscriptions.Count == 0;
			}
			return false;
		}
	}

	public CallGateChannel(string name)
	{
		Name = name;
	}

	internal void Subscribe(Delegate action)
	{
		using (subscriptionsLock.EnterScope())
		{
			subscriptionsCopy = null;
			subscriptions.Add(action);
		}
	}

	internal void Unsubscribe(Delegate action)
	{
		using (subscriptionsLock.EnterScope())
		{
			subscriptionsCopy = null;
			subscriptions.Remove(action);
		}
	}

	internal void SendMessage(object?[]? args)
	{
		foreach (Delegate subscription in Subscriptions)
		{
			MethodInfo methodInfo = subscription.GetMethodInfo();
			CheckAndConvertArgs(args, methodInfo);
			subscription.DynamicInvoke(args);
		}
	}

	internal void InvokeAction(object?[]? args)
	{
		if ((object)Action == null)
		{
			throw new IpcNotReadyError(Name);
		}
		MethodInfo methodInfo = Action.GetMethodInfo();
		CheckAndConvertArgs(args, methodInfo);
		Action.DynamicInvoke(args);
	}

	internal TRet InvokeFunc<TRet>(object?[]? args)
	{
		if ((object)Func == null)
		{
			throw new IpcNotReadyError(Name);
		}
		MethodInfo methodInfo = Func.GetMethodInfo();
		CheckAndConvertArgs(args, methodInfo);
		object obj = Func.DynamicInvoke(args);
		if (typeof(TRet) != methodInfo.ReturnType)
		{
			obj = ConvertObject(obj, typeof(TRet));
		}
		return (TRet)obj;
	}

	internal void SetInvocationContext(IpcContext ipcContext)
	{
		ipcExecutionContext.Value = ipcContext;
	}

	internal IpcContext? GetInvocationContext()
	{
		if (!ipcExecutionContext.IsValueCreated)
		{
			return null;
		}
		return ipcExecutionContext.Value;
	}

	internal void ClearInvocationContext()
	{
		ipcExecutionContext.Value = null;
	}

	private void CheckAndConvertArgs(object?[]? args, MethodInfo methodInfo)
	{
		Type[] array = (from pi in methodInfo.GetParameters()
			select pi.ParameterType).ToArray();
		if (args == null)
		{
			if (array.Length != 0)
			{
				throw new IpcLengthMismatchError(Name, 0, array.Length);
			}
			return;
		}
		if (args.Length != array.Length)
		{
			throw new IpcLengthMismatchError(Name, args.Length, array.Length);
		}
		for (int num = 0; num < args.Length; num++)
		{
			object obj = args[num];
			Type paramType = array[num];
			if (obj == null)
			{
				if (paramType.IsValueType && (!paramType.IsGenericType || !(paramType.GetGenericTypeDefinition() == typeof(Nullable<>))))
				{
					throw new IpcValueNullError(Name, paramType, num);
				}
				continue;
			}
			Type type = obj.GetType();
			if (type != paramType)
			{
				IEnumerable<Type> source = GenerateTypes(type.BaseType);
				if (!source.Any((Type t) => t == paramType))
				{
					args[num] = ConvertObject(obj, paramType);
				}
			}
		}
	}

	private IEnumerable<Type> GenerateTypes(Type? type)
	{
		while (type != null && type != typeof(object))
		{
			yield return type;
			type = type.BaseType;
		}
	}

	private object? ConvertObject(object? obj, Type type)
	{
		if (obj == null)
		{
			return null;
		}
		JsonSerializerSettings jsonSerializerSettings = new JsonSerializerSettings();
		jsonSerializerSettings.Converters.Add(new GameObjectConverter());
		string value = JsonConvert.SerializeObject(obj, jsonSerializerSettings);
		try
		{
			return JsonConvert.DeserializeObject(value, type);
		}
		catch (Exception)
		{
			Log.Verbose($"Could not convert {obj.GetType().Name} to {type.Name}, will look for compatible type instead");
		}
		Type type2 = obj.GetType();
		IEnumerable<string> fieldNames = from f in type2.GetFields(BindingFlags.Instance | BindingFlags.Public)
			select f.Name;
		IEnumerable<string> propNames = from p in type2.GetProperties(BindingFlags.Instance | BindingFlags.Public)
			select p.Name;
		Type[] array = (from t in type.Assembly.GetTypes()
			where type.IsAssignableFrom(t) && type != t
			select t).ToArray();
		Type[] array2 = array;
		foreach (Type type3 in array2)
		{
			bool flag = type3.GetFields().All((FieldInfo f) => fieldNames.Contains(f.Name));
			bool flag2 = type3.GetProperties().All((PropertyInfo p) => propNames.Contains(p.Name));
			if (flag & flag2)
			{
				type = type3;
				break;
			}
		}
		try
		{
			return JsonConvert.DeserializeObject(value, type, jsonSerializerSettings);
		}
		catch (Exception ex2)
		{
			throw new IpcTypeMismatchError(Name, obj.GetType(), type, ex2);
		}
	}
}
