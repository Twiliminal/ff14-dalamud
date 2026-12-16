using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Logging.Internal;

namespace Dalamud.IoC.Internal;

[ServiceManager.ProvidedService]
internal class ServiceContainer : IServiceType
{
	private static readonly ModuleLog Log = ModuleLog.Create<ServiceContainer>();

	private readonly Dictionary<Type, ObjectInstance> instances = new Dictionary<Type, ObjectInstance>();

	private readonly Dictionary<Type, Type> interfaceToTypeMap = new Dictionary<Type, Type>();

	public IReadOnlyDictionary<Type, ObjectInstance> Instances => instances;

	public IReadOnlyDictionary<Type, Type> InterfaceToTypeMap => interfaceToTypeMap;

	public ServiceContainer()
	{
		instances.Add(typeof(IServiceContainer), new ObjectInstance(Task.FromResult(new WeakReference(this)), typeof(ServiceContainer), ObjectInstanceVisibility.Internal));
	}

	public void RegisterSingleton<T>(Task<T> instance, ObjectInstanceVisibility visibility)
	{
		ArgumentNullException.ThrowIfNull(instance, "instance");
		Task<WeakReference> instanceTask = instance.ContinueWith((Task<T> x) => new WeakReference(x.Result), ServiceManager.UnloadCancellationToken, TaskContinuationOptions.RunContinuationsAsynchronously, TaskScheduler.Default);
		instances[typeof(T)] = new ObjectInstance(instanceTask, typeof(T), visibility);
	}

	public void UnregisterSingleton(Type serviceType)
	{
		ArgumentNullException.ThrowIfNull(serviceType, "serviceType");
		instances.Remove(serviceType);
	}

	public void RegisterInterfaces(Type type)
	{
		IEnumerable<Type> enumerable = from x in type.GetCustomAttributes().OfType<ResolveViaAttribute>()
			select x.GetType().GetGenericArguments().First();
		foreach (Type item in enumerable)
		{
			Log.Verbose("=> {InterfaceName} provides for {TName}", item.FullName ?? "???", type.FullName ?? "???");
			interfaceToTypeMap[item] = type;
		}
	}

	public async Task<object> CreateAsync(Type objectType, ObjectInstanceVisibility allowedVisibility, object[] scopedObjects, IServiceScope? scope = null)
	{
		string errorStep = "constructor lookup";
		try
		{
			ServiceScopeImpl scopeImpl = scope as ServiceScopeImpl;
			ConstructorInfo ctor = FindApplicableCtor(objectType, scopedObjects) ?? throw new InvalidOperationException("An eligible ctor with satisfiable services could not be found");
			errorStep = "requested service resolution";
			object[] resolvedParams = await Task.WhenAll(from p in ctor.GetParameters()
				select p.ParameterType into type
				select GetService(type, scopeImpl, scopedObjects)).ConfigureAwait(continueOnCapturedContext: false);
			object instance = RuntimeHelpers.GetUninitializedObject(objectType);
			errorStep = "property injection";
			await InjectProperties(instance, scopedObjects, scope).ConfigureAwait(continueOnCapturedContext: false);
			errorStep = "ctor invocation";
			await Task.Factory.StartNew(() => ctor.Invoke(instance, resolvedParams), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(continueOnCapturedContext: false);
			return instance;
		}
		catch (Exception innerException)
		{
			throw new AggregateException($"Failed to create {objectType.FullName ?? objectType.Name} ({errorStep})", innerException);
		}
	}

	public async Task InjectProperties(object instance, object[] publicScopes, IServiceScope? scope = null)
	{
		ServiceScopeImpl scopeImpl = scope as ServiceScopeImpl;
		Type type = instance.GetType();
		PropertyInfo[] array = (from x in type.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			where x.GetCustomAttributes(typeof(PluginServiceAttribute)).Any()
			select x).ToArray();
		PropertyInfo[] array2 = array;
		foreach (PropertyInfo propertyInfo in array2)
		{
			PropertyInfo propertyInfo2 = propertyInfo;
			propertyInfo2.SetValue(instance, await GetService(propertyInfo.PropertyType, scopeImpl, publicScopes).ConfigureAwait(continueOnCapturedContext: false));
		}
	}

	public IServiceScope GetScope()
	{
		return new ServiceScopeImpl(this);
	}

	public async Task<object> GetService(Type serviceType, ServiceScopeImpl? scope, object[] scopedObjects)
	{
		if (interfaceToTypeMap.TryGetValue(serviceType, out Type value))
		{
			serviceType = value;
		}
		if (Attribute.IsDefined(serviceType, typeof(ServiceManager.ScopedServiceAttribute)))
		{
			if (scope == null)
			{
				throw new InvalidOperationException("Failed to create " + (serviceType.FullName ?? serviceType.Name) + ", is scoped but no scope provided");
			}
			return await scope.CreatePrivateScopedObject(serviceType, scopedObjects).ConfigureAwait(continueOnCapturedContext: false);
		}
		object obj = await GetSingletonService(serviceType, tryGetInterface: false).ConfigureAwait(continueOnCapturedContext: false);
		if (obj != null)
		{
			return obj;
		}
		return scopedObjects.FirstOrDefault((object o) => o.GetType().IsAssignableTo(serviceType)) ?? throw new InvalidOperationException("Requested type " + (serviceType.FullName ?? serviceType.Name) + " could not be found from scopedObjects");
	}

	private async Task<object?> GetSingletonService(Type serviceType, bool tryGetInterface = true)
	{
		if (tryGetInterface && interfaceToTypeMap.TryGetValue(serviceType, out Type value))
		{
			serviceType = value;
		}
		if (!instances.TryGetValue(serviceType, out ObjectInstance value2))
		{
			return null;
		}
		return (await value2.InstanceTask.ConfigureAwait(continueOnCapturedContext: false)).Target;
	}

	private ConstructorInfo? FindApplicableCtor(Type type, object[] scopedObjects)
	{
		Type[] validTypes = scopedObjects.Select((object o) => o.GetType()).Union(instances.Keys).ToArray();
		BindingFlags bindingFlags = BindingFlags.Instance | BindingFlags.Public;
		if (type.Assembly == Assembly.GetExecutingAssembly())
		{
			bindingFlags |= BindingFlags.NonPublic;
		}
		ConstructorInfo[] constructors = type.GetConstructors(bindingFlags);
		ConstructorInfo[] array = constructors;
		foreach (ConstructorInfo constructorInfo in array)
		{
			if (ValidateCtor(constructorInfo, validTypes))
			{
				return constructorInfo;
			}
		}
		return null;
	}

	private bool ValidateCtor(ConstructorInfo ctor, Type[] validTypes)
	{
		ParameterInfo[] parameters = ctor.GetParameters();
		ParameterInfo[] array = parameters;
		foreach (ParameterInfo parameterInfo in array)
		{
			bool flag = IsTypeValid(parameterInfo.ParameterType);
			if (!flag && interfaceToTypeMap.TryGetValue(parameterInfo.ParameterType, out Type value))
			{
				flag = IsTypeValid(value);
			}
			if (!flag)
			{
				Log.Error("Ctor from {DeclaringType}: Failed to validate {TypeName}, unable to find any services that satisfy the type", ctor.DeclaringType?.FullName ?? ctor.DeclaringType?.Name ?? "null", parameterInfo.ParameterType.FullName);
				return false;
			}
		}
		return true;
		bool IsTypeValid(Type type)
		{
			if (!validTypes.Any((Type x) => x.IsAssignableTo(type)))
			{
				return Attribute.IsDefined(type, typeof(ServiceManager.ScopedServiceAttribute));
			}
			return true;
		}
	}
}
