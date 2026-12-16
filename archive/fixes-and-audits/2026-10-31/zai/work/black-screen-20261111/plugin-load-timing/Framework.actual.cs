using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Configuration.Internal;
using Dalamud.Hooking;
using Dalamud.Logging.Internal;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Serilog;

namespace Dalamud.Game;

[ServiceManager.EarlyLoadedService]
internal sealed class Framework : IInternalDisposableService, IServiceType, IFramework, IDalamudService
{
	private static readonly ModuleLog Log = ModuleLog.Create<Framework>();

	private static readonly Stopwatch StatsStopwatch = new Stopwatch();

	private readonly Stopwatch updateStopwatch = new Stopwatch();

	private readonly Hook<FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Delegates.Tick> updateHook;

	[ServiceManager.ServiceDependency]
	private readonly GameLifecycle lifecycle = Service<GameLifecycle>.Get();

	[ServiceManager.ServiceDependency]
	private readonly DalamudConfiguration configuration = Service<DalamudConfiguration>.Get();

	private readonly CancellationTokenSource frameworkDestroy;

	private readonly CancellationTokenSource frameworkDestroyed;

	private readonly ThreadBoundTaskScheduler frameworkThreadTaskScheduler;

	private readonly ConcurrentDictionary<TaskCompletionSource, (ulong Expire, CancellationToken CancellationToken)> tickDelayedTaskCompletionSources = new ConcurrentDictionary<TaskCompletionSource, (ulong, CancellationToken)>();

	private ulong tickCounter;

	public static bool StatsEnabled { get; set; }

	public static Dictionary<string, List<double>> StatsHistory { get; } = new Dictionary<string, List<double>>();

	public DateTime LastUpdate { get; private set; } = DateTime.MinValue;

	public DateTime LastUpdateUTC { get; private set; } = DateTime.MinValue;

	public TimeSpan UpdateDelta { get; private set; } = TimeSpan.Zero;

	public bool IsInFrameworkUpdateThread => frameworkThreadTaskScheduler.IsOnBoundThread;

	public bool IsFrameworkUnloading => frameworkDestroy.IsCancellationRequested;

	internal List<string> NonUpdatedSubDelegates { get; private set; } = new List<string>();

	internal Dictionary<string, DateTime> HitchLogHistory { get; private set; } = new Dictionary<string, DateTime>();

	internal bool DispatchUpdateEvents { get; set; } = true;

	private TaskFactory FrameworkThreadTaskFactory { get; }

	public event IFramework.OnUpdateDelegate? Update;

	internal event IFramework.OnUpdateDelegate? BeforeUpdate;

	[ServiceManager.ServiceConstructor]
	private unsafe Framework()
	{
		frameworkDestroy = new CancellationTokenSource();
		frameworkDestroyed = new CancellationTokenSource();
		frameworkThreadTaskScheduler = new ThreadBoundTaskScheduler();
		FrameworkThreadTaskFactory = new TaskFactory(frameworkDestroyed.Token, TaskCreationOptions.None, TaskContinuationOptions.None, frameworkThreadTaskScheduler);
		updateHook = Hook<FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Delegates.Tick>.FromAddress((nint)FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.StaticVirtualTablePointer->Tick, HandleFrameworkUpdate);
		updateHook.Enable();
	}

	public TaskFactory GetTaskFactory()
	{
		return FrameworkThreadTaskFactory;
	}

	public System.Threading.Tasks.Task DelayTicks(long numTicks, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (frameworkDestroyed.IsCancellationRequested)
		{
			return System.Threading.Tasks.Task.FromCanceled(frameworkDestroyed.Token);
		}
		if (numTicks <= 0 || frameworkThreadTaskScheduler.BoundThread == null)
		{
			return System.Threading.Tasks.Task.CompletedTask;
		}
		TaskCompletionSource taskCompletionSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		tickDelayedTaskCompletionSources[taskCompletionSource] = (tickCounter + (ulong)numTicks, cancellationToken);
		return taskCompletionSource.Task;
	}

	public System.Threading.Tasks.Task Run(Action action, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.StartNew(action, cancellationToken);
	}

	public Task<T> Run<T>(Func<T> action, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.StartNew(action, cancellationToken);
	}

	public System.Threading.Tasks.Task Run(Func<System.Threading.Tasks.Task> action, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.StartNew(action, cancellationToken).Unwrap();
	}

	public Task<T> Run<T>(Func<Task<T>> action, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.StartNew(action, cancellationToken).Unwrap();
	}

	public Task<T> RunOnFrameworkThread<T>(Func<T> func)
	{
		if (!IsInFrameworkUpdateThread && !frameworkDestroyed.IsCancellationRequested)
		{
			return RunOnTick(func);
		}
		return System.Threading.Tasks.Task.FromResult(func());
	}

	public System.Threading.Tasks.Task RunOnFrameworkThread(Action action)
	{
		if (IsInFrameworkUpdateThread || frameworkDestroyed.IsCancellationRequested)
		{
			try
			{
				action();
				return System.Threading.Tasks.Task.CompletedTask;
			}
			catch (Exception exception)
			{
				return System.Threading.Tasks.Task.FromException(exception);
			}
		}
		return RunOnTick(action);
	}

	public Task<T> RunOnFrameworkThread<T>(Func<Task<T>> func)
	{
		if (!IsInFrameworkUpdateThread && !frameworkDestroyed.IsCancellationRequested)
		{
			return RunOnTick(func);
		}
		return func();
	}

	public System.Threading.Tasks.Task RunOnFrameworkThread(Func<System.Threading.Tasks.Task> func)
	{
		if (!IsInFrameworkUpdateThread && !frameworkDestroyed.IsCancellationRequested)
		{
			return RunOnTick(func);
		}
		return func();
	}

	public Task<T> RunOnTick<T>(Func<T> func, TimeSpan delay = default(TimeSpan), int delayTicks = 0, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (frameworkDestroyed.IsCancellationRequested)
		{
			if (delay == default(TimeSpan) && delayTicks == 0)
			{
				return RunOnFrameworkThread(func);
			}
			return System.Threading.Tasks.Task.FromCanceled<T>(frameworkDestroyed.Token);
		}
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.ContinueWhenAll(new System.Threading.Tasks.Task[2]
		{
			System.Threading.Tasks.Task.Delay(delay, cancellationToken),
			DelayTicks(delayTicks, cancellationToken)
		}, (System.Threading.Tasks.Task[] _) => func(), cancellationToken, TaskContinuationOptions.HideScheduler, frameworkThreadTaskScheduler);
	}

	public System.Threading.Tasks.Task RunOnTick(Action action, TimeSpan delay = default(TimeSpan), int delayTicks = 0, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (frameworkDestroyed.IsCancellationRequested)
		{
			if (delay == default(TimeSpan) && delayTicks == 0)
			{
				return RunOnFrameworkThread(action);
			}
			return System.Threading.Tasks.Task.FromCanceled(frameworkDestroyed.Token);
		}
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.ContinueWhenAll(new System.Threading.Tasks.Task[2]
		{
			System.Threading.Tasks.Task.Delay(delay, cancellationToken),
			DelayTicks(delayTicks, cancellationToken)
		}, (System.Threading.Tasks.Task[] _) =>
		{
			action();
		}, cancellationToken, TaskContinuationOptions.HideScheduler, frameworkThreadTaskScheduler);
	}

	public Task<T> RunOnTick<T>(Func<Task<T>> func, TimeSpan delay = default(TimeSpan), int delayTicks = 0, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (frameworkDestroyed.IsCancellationRequested)
		{
			if (delay == default(TimeSpan) && delayTicks == 0)
			{
				return RunOnFrameworkThread(func);
			}
			return System.Threading.Tasks.Task.FromCanceled<T>(frameworkDestroyed.Token);
		}
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.ContinueWhenAll(new System.Threading.Tasks.Task[2]
		{
			System.Threading.Tasks.Task.Delay(delay, cancellationToken),
			DelayTicks(delayTicks, cancellationToken)
		}, (System.Threading.Tasks.Task[] _) => func(), cancellationToken, TaskContinuationOptions.HideScheduler, frameworkThreadTaskScheduler).Unwrap();
	}

	public System.Threading.Tasks.Task RunOnTick(Func<System.Threading.Tasks.Task> func, TimeSpan delay = default(TimeSpan), int delayTicks = 0, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (frameworkDestroyed.IsCancellationRequested)
		{
			if (delay == default(TimeSpan) && delayTicks == 0)
			{
				return RunOnFrameworkThread(func);
			}
			return System.Threading.Tasks.Task.FromCanceled(frameworkDestroyed.Token);
		}
		if (cancellationToken == default(CancellationToken))
		{
			cancellationToken = FrameworkThreadTaskFactory.CancellationToken;
		}
		return FrameworkThreadTaskFactory.ContinueWhenAll(new System.Threading.Tasks.Task[2]
		{
			System.Threading.Tasks.Task.Delay(delay, cancellationToken),
			DelayTicks(delayTicks, cancellationToken)
		}, (System.Threading.Tasks.Task[] _) => func(), cancellationToken, TaskContinuationOptions.HideScheduler, frameworkThreadTaskScheduler).Unwrap();
	}

	public IDebouncer CreateDebouncer(TimeSpan delay, Action action)
	{
		return new Debouncer(this, delay, action);
	}

	void IInternalDisposableService.DisposeService()
	{
		foreach (TaskCompletionSource key in tickDelayedTaskCompletionSources.Keys)
		{
			key.SetCanceled(frameworkDestroy.Token);
		}
		tickDelayedTaskCompletionSources.Clear();
		frameworkDestroyed.Cancel();
		updateHook.Dispose();
		updateStopwatch.Reset();
		StatsStopwatch.Reset();
	}

	internal static void AddToStats(string key, double ms)
	{
		if (!StatsHistory.ContainsKey(key))
		{
			StatsHistory.Add(key, new List<double>());
		}
		StatsHistory[key].Add(ms);
		if (StatsHistory[key].Count > 1000)
		{
			StatsHistory[key].RemoveRange(0, StatsHistory[key].Count - 1000);
		}
	}

	internal void UnloadDalamud()
	{
		if (!frameworkDestroy.IsCancellationRequested)
		{
			frameworkDestroy.Cancel();
			DispatchUpdateEvents = false;
			lifecycle.SetShuttingDown();
			lifecycle.SetUnloading();
			Service<Dalamud>.Get().Unload();
		}
	}

	internal void ProfileAndInvoke(IFramework.OnUpdateDelegate? eventDelegate, IFramework frameworkInstance, Action<Exception, string>? errorHandler = null)
	{
		foreach (IFramework.OnUpdateDelegate item in Delegate.EnumerateInvocationList(eventDelegate))
		{
			bool flag = item.Method.DeclaringType == typeof(FrameworkPluginScoped);
			long timestamp = Stopwatch.GetTimestamp();
			try
			{
				item(frameworkInstance);
			}
			catch (Exception ex)
			{
				if (errorHandler != null)
				{
					errorHandler?.InvokeSafely(ex, GetFullHandlerName(item));
				}
				else if (!flag)
				{
					Log.Error(ex, "Exception while dispatching Framework::Update event.");
				}
			}
			double totalMilliseconds = Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
			if (!flag && StatsEnabled)
			{
				string text = GetFullHandlerName(item);
				NonUpdatedSubDelegates.Remove(text);
				AddToStats(text, totalMilliseconds);
			}
			if (!flag && totalMilliseconds > configuration.FrameworkUpdateHitch)
			{
				DateTime utcNow = DateTime.UtcNow;
				TimeSpan timeSpan = TimeSpan.FromSeconds(30L);
				string text2 = GetFullHandlerName(item);
				bool flag2 = HitchLogHistory.TryGetValue(text2, out var value);
				if (!flag2 || (flag2 && utcNow - value > timeSpan))
				{
					HitchLogHistory[text2] = utcNow;
					Serilog.Log.Warning("[HITCH] Long {Name} detected, {Total}ms > {Max}ms", text2, totalMilliseconds, configuration.FrameworkUpdateHitch);
				}
				DateTime threshold = utcNow - timeSpan;
				string[] array = (from kvp in HitchLogHistory
					where kvp.Value < threshold
					select kvp.Key).ToArray();
				foreach (string key in array)
				{
					HitchLogHistory.Remove(key);
				}
			}
		}
		static string GetFullHandlerName(IFramework.OnUpdateDelegate d)
		{
			return $"{d.Method.DeclaringType?.FullName ?? d.Target}::{d.Method.Name}";
		}
	}

	private unsafe bool HandleFrameworkUpdate(FFXIVClientStructs.FFXIV.Client.System.Framework.Framework* thisPtr)
	{
		RunFrameworkTick();
		return updateHook.OriginalDisposeSafe(thisPtr);
	}

	private void RunFrameworkTick()
	{
		ThreadBoundTaskScheduler threadBoundTaskScheduler = frameworkThreadTaskScheduler;
		if (threadBoundTaskScheduler.BoundThread == null)
		{
			Thread thread = (threadBoundTaskScheduler.BoundThread = Thread.CurrentThread);
		}
		ThreadSafety.MarkMainThread();
		ProfileAndInvoke(BeforeUpdate, this);
		try
		{
			configuration.Update();
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Exception in DalamudConfiguration.Update.");
		}
		updateStopwatch.Stop();
		UpdateDelta = TimeSpan.FromMilliseconds(updateStopwatch.ElapsedMilliseconds);
		updateStopwatch.Restart();
		LastUpdate = DateTime.Now;
		LastUpdateUTC = DateTime.UtcNow;
		tickCounter++;
		foreach (KeyValuePair<TaskCompletionSource, (ulong, CancellationToken)> tickDelayedTaskCompletionSource in tickDelayedTaskCompletionSources)
		{
			tickDelayedTaskCompletionSource.Deconstruct(out var key, out var value);
			(ulong, CancellationToken) tuple = value;
			TaskCompletionSource taskCompletionSource = key;
			var (num, canceled) = tuple;
			if (canceled.IsCancellationRequested)
			{
				taskCompletionSource.SetCanceled(canceled);
			}
			else
			{
				if (num > tickCounter)
				{
					continue;
				}
				taskCompletionSource.SetResult();
			}
			tickDelayedTaskCompletionSources.Remove(taskCompletionSource, out value);
		}
		if (StatsEnabled)
		{
			StatsStopwatch.Restart();
			frameworkThreadTaskScheduler.Run();
			StatsStopwatch.Stop();
			AddToStats("frameworkThreadTaskScheduler", StatsStopwatch.Elapsed.TotalMilliseconds);
		}
		else
		{
			frameworkThreadTaskScheduler.Run();
		}
		if (!DispatchUpdateEvents)
		{
			return;
		}
		if (StatsEnabled)
		{
			NonUpdatedSubDelegates = StatsHistory.Keys.ToList();
		}
		ProfileAndInvoke(Update, this);
		if (!StatsEnabled)
		{
			return;
		}
		foreach (string nonUpdatedSubDelegate in NonUpdatedSubDelegates)
		{
			if (!(nonUpdatedSubDelegate == "FrameworkThreadTaskFactory"))
			{
				if (StatsHistory[nonUpdatedSubDelegate].Count > 0)
				{
					StatsHistory[nonUpdatedSubDelegate].RemoveAt(0);
				}
				else
				{
					StatsHistory.Remove(nonUpdatedSubDelegate);
				}
			}
		}
	}
}
