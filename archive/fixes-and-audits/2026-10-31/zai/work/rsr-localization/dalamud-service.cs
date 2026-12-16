using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Dalamud.IoC;
using Dalamud.IoC.Internal;
using Dalamud.Utility.Timing;

namespace Dalamud;

internal static class Service<T> where T : IServiceType
{
	public class UnloadedException : InvalidOperationException
	{
		public UnloadedException()
			: base("Service is unloaded.")
		{
		}
	}

	private static readonly ServiceManager.ServiceAttribute ServiceAttribute;

	private static TaskCompletionSource<T> instanceTcs;

	private static List<Type>? dependencyServices;

	private static List<Type>? dependencyServicesForUnload;

	static Service()
	{
		instanceTcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		Type typeFromHandle = typeof(T);
		ServiceAttribute = typeFromHandle.GetCustomAttribute<ServiceManager.ServiceAttribute>(inherit: true) ?? throw new InvalidOperationException("T is missing ServiceAttribute annotations.");
		ServiceManager.UnloadCancellationToken.Register(() =>
		{
			instanceTcs.TrySetException(new UnloadedException());
		});
		bool flag = Attribute.IsDefined(typeFromHandle, typeof(PluginInterfaceAttribute));
		if (flag)
		{
			ServiceManager.Log.Debug("Service<{0}>: Static ctor called; will be exposed to plugins", typeFromHandle.Name);
		}
		else
		{
			ServiceManager.Log.Debug("Service<{0}>: Static ctor called", typeFromHandle.Name);
		}
		if (typeof(T) != typeof(ServiceContainer))
		{
			Service<ServiceContainer>.Get().RegisterSingleton(instanceTcs.Task, flag ? ObjectInstanceVisibility.ExposedToPlugins : ObjectInstanceVisibility.Internal);
		}
	}

	public static void Nop()
	{
	}

	public static void Provide(T obj)
	{
		ServiceManager.Log.Debug("Service<{0}>: Provided", typeof(T).Name);
		if (obj is IPublicDisposableService publicDisposableService)
		{
			publicDisposableService.MarkDisposeOnlyFromService();
		}
		instanceTcs.SetResult(obj);
	}

	public static void ProvideException(Exception exception)
	{
		ServiceManager.Log.Error(exception, "Service<{0}>: Error", typeof(T).Name);
		instanceTcs.SetException(exception);
	}

	public static T Get()
	{
		if (!instanceTcs.Task.IsCompleted)
		{
			instanceTcs.Task.Wait(ServiceManager.UnloadCancellationToken);
		}
		return instanceTcs.Task.Result;
	}

	public static Task<T> GetAsync()
	{
		return instanceTcs.Task;
	}

	public static T? GetNullable(ExceptionPropagationMode propagateException = ExceptionPropagationMode.PropagateNonUnloaded)
	{
		if (instanceTcs.Task.IsCompletedSuccessfully)
		{
			return instanceTcs.Task.Result;
		}
		if (instanceTcs.Task.IsFaulted && propagateException != ExceptionPropagationMode.None)
		{
			if (propagateException == ExceptionPropagationMode.PropagateNonUnloaded && instanceTcs.Task.Exception.InnerExceptions.FirstOrDefault() is UnloadedException)
			{
				return default;
			}
			throw instanceTcs.Task.Exception;
		}
		return default;
	}

	public static IReadOnlyCollection<Type> GetDependencyServices(bool includeUnloadDependencies)
	{
		if (includeUnloadDependencies && dependencyServicesForUnload != null)
		{
			return dependencyServicesForUnload;
		}
		if (dependencyServices != null)
		{
			return dependencyServices;
		}
		List<Type> list = new List<Type>();
		ServiceManager.Log.Verbose("Service<{0}>: Getting dependencies", typeof(T).Name);
		ConstructorInfo serviceConstructor = GetServiceConstructor();
		if (serviceConstructor != null)
		{
			list.AddRange(from x in serviceConstructor.GetParameters()
				select x.ParameterType into x
				where x.GetServiceKind() != ServiceManager.ServiceKind.None
				select x);
		}
		list.AddRange(from x in typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
			where x.GetCustomAttribute<ServiceManager.ServiceDependency>(inherit: true) != null
			select x.FieldType);
		list.AddRange(from x in typeof(T).GetCustomAttributes().OfType<InherentDependencyAttribute>()
			select x.GetType().GetGenericArguments().First());
		foreach (Type item in list)
		{
			ServiceManager.Log.Verbose("Service<{0}>: => Dependency: {1}", typeof(T).Name, item.Name);
		}
		List<Type> source = list.Distinct().ToList();
		if (Attribute.IsDefined(typeof(T), typeof(ServiceManager.BlockingEarlyLoadedServiceAttribute)))
		{
			Type[] array = source.Where((Type x) =>
			{
				ServiceManager.ServiceKind kind = x.GetCustomAttribute<ServiceManager.ServiceAttribute>(inherit: true).Kind;
				return kind != ServiceManager.ServiceKind.BlockingEarlyLoadedService && kind != ServiceManager.ServiceKind.ProvidedService;
			}).ToArray();
			if (array.Length != 0)
			{
				string messageTemplate = $"{typeof(T)} is a {"BlockingEarlyLoadedServiceAttribute"}; it can only depend on {"BlockingEarlyLoadedServiceAttribute"} and {"ProvidedServiceAttribute"}.\nOffending dependencies:\n" + string.Join("\n", array.Select((Type x) => "\t* " + x.Name));
				ServiceManager.Log.Error(messageTemplate);
			}
		}
		return dependencyServices = source;
	}

	internal static Task<T> StartLoader(IReadOnlyCollection<object> additionalProvidedTypedObjects)
	{
		if (instanceTcs.Task.IsCompleted)
		{
			throw new InvalidOperationException(typeof(T).Name + " is already loaded or disposed.");
		}
		Type type = ServiceAttribute.GetType();
		if (!type.IsAssignableTo(typeof(ServiceManager.EarlyLoadedServiceAttribute)))
		{
			throw new InvalidOperationException(typeof(T).Name + " is not an EarlyLoadedService");
		}
		return Task.Run(Timings.AttachTimingHandle(async () =>
		{
			List<object> list = new List<object>(additionalProvidedTypedObjects.Count + 1);
			list.AddRange(additionalProvidedTypedObjects);
			list.Add((ServiceManager.RegisterUnloadAfterDelegate)((IEnumerable<Type> additionalDependencies, string justification) =>
			{
				if (dependencyServicesForUnload == null)
				{
					dependencyServicesForUnload = new List<Type>(GetDependencyServices(includeUnloadDependencies: false));
				}
				dependencyServicesForUnload.AddRange(additionalDependencies);
			}));
			ServiceManager.Log.Debug("Service<{0}>: Begin construction", typeof(T).Name);
			try
			{
				T instance = await ConstructObject(list).ConfigureAwait(continueOnCapturedContext: false);
				instanceTcs.SetResult(instance);
				List<Task> tasks = null;
				MethodInfo[] methods = typeof(T).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				foreach (MethodInfo method in methods)
				{
					if (method.GetCustomAttribute<ServiceManager.CallWhenServicesReady>(inherit: true) != null)
					{
						ServiceManager.Log.Debug("Service<{0}>: Calling {1}", typeof(T).Name, method.Name);
						object[] array = await ResolveInjectedParameters(method.GetParameters(), Array.Empty<object>()).ConfigureAwait(continueOnCapturedContext: false);
						if (array.Length == 0)
						{
							ServiceManager.Log.Warning("Service<{0}>: Method {1} does not have any arguments. Consider merging it with the ctor.", typeof(T).Name, method.Name);
						}
						try
						{
							if (method.Invoke(instance, array) is Task item)
							{
								if (tasks == null)
								{
									tasks = new List<Task>();
								}
								tasks.Add(item);
							}
						}
						catch (Exception exception)
						{
							if (tasks == null)
							{
								tasks = new List<Task>();
							}
							tasks.Add(Task.FromException(exception));
						}
					}
				}
				if (tasks != null)
				{
					await Task.WhenAll(tasks);
				}
				ServiceManager.Log.Debug("Service<{0}>: Construction complete", typeof(T).Name);
				return instance;
			}
			catch (Exception exception2)
			{
				ServiceManager.Log.Error(exception2, "Service<{0}>: Construction failure", typeof(T).Name);
				instanceTcs.SetException(exception2);
				throw;
			}
		}));
	}

	private static void Unset()
	{
		if (!instanceTcs.Task.IsCompletedSuccessfully)
		{
			return;
		}
		try
		{
			Service<ServiceContainer>.GetNullable(ExceptionPropagationMode.None)?.UnregisterSingleton(typeof(T));
		}
		catch (Exception exception)
		{
			ServiceManager.Log.Warning(exception, "Service<{0}>: Failed to notify ServiceContainer during Unset", typeof(T).Name);
		}
		T result = instanceTcs.Task.Result;
		if (result is IInternalDisposableService internalDisposableService)
		{
			ServiceManager.Log.Debug("Service<{0}>: Disposing", typeof(T).Name);
			try
			{
				internalDisposableService.DisposeService();
				ServiceManager.Log.Debug("Service<{0}>: Disposed", typeof(T).Name);
			}
			catch (Exception exception2)
			{
				ServiceManager.Log.Warning(exception2, "Service<{0}>: Dispose failure", typeof(T).Name);
			}
		}
		else
		{
			ServiceManager.CheckServiceTypeContracts(typeof(T));
			ServiceManager.Log.Debug("Service<{0}>: Unset", typeof(T).Name);
		}
		instanceTcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		instanceTcs.SetException(new UnloadedException());
	}

	private static ConstructorInfo? GetServiceConstructor()
	{
		return typeof(T).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.CreateInstance | BindingFlags.OptionalParamBinding).SingleOrDefault((ConstructorInfo x) => x.GetCustomAttributes(typeof(ServiceManager.ServiceConstructor), inherit: true).Length != 0);
	}

	private static async Task<T> ConstructObject(IReadOnlyCollection<object> additionalProvidedTypedObjects)
	{
		ConstructorInfo ctor = GetServiceConstructor() ?? throw new Exception("Service \"" + typeof(T).FullName + "\" had no applicable constructor");
		object[] parameters = await ResolveInjectedParameters(ctor.GetParameters(), additionalProvidedTypedObjects).ConfigureAwait(continueOnCapturedContext: false);
		using (Timings.Start(typeof(T).Name + " Construct", "ConstructObject", "/_/Dalamud/Service/Service{T}.cs", 356))
		{
			return (T)ctor.Invoke(parameters);
		}
	}

	private static Task<object[]> ResolveInjectedParameters(IReadOnlyList<ParameterInfo> argDefs, IReadOnlyCollection<object> additionalProvidedTypedObjects)
	{
		Task<object>[] array = new Task<object>[argDefs.Count];
		for (int i = 0; i < argDefs.Count; i++)
		{
			Type argType = argDefs[i].ParameterType;
			ref Task<object> reference = ref array[i];
			if (Attribute.IsDefined(argType, typeof(ServiceManager.InjectableTypeAttribute)))
			{
				reference = Task.FromResult(additionalProvidedTypedObjects.Single((object x) => x.GetType() == argType));
			}
			else
			{
				reference = (Task<object>)typeof(Service<>).MakeGenericType(argType).InvokeMember("GetAsyncAsObject", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.InvokeMethod, null, null, null);
			}
		}
		return Task.WhenAll(array);
	}

	private static Task<object> GetAsyncAsObject()
	{
		return instanceTcs.Task.ContinueWith((Func<Task<T>, object>)((Task<T> r) => r.Result), ServiceManager.UnloadCancellationToken, TaskContinuationOptions.RunContinuationsAsynchronously, TaskScheduler.Default);
	}
}
