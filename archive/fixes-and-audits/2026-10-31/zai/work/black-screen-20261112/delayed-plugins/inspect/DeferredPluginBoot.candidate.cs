using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;

namespace Dalamud.Plugin.Internal;

internal sealed class DeferredPluginBoot
{
	private readonly object sync = new object();

	private readonly Task frameworkReady;

	private readonly Func<IFramework> getFramework;

	private readonly Func<bool> isReady;

	private readonly Func<Task> load;

	private readonly TaskCompletionSource<Task> completion = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly Task result;

	private IFramework framework;

	private bool started;

	private bool subscribed;

	private bool queued;

	private bool stopped;

	private long readySince;

	internal DeferredPluginBoot(Task frameworkReady, Func<IFramework> getFramework, Func<bool> isReady, Func<Task> load)
	{
		this.frameworkReady = frameworkReady;
		this.getFramework = getFramework;
		this.isReady = isReady;
		this.load = load;
		result = completion.Task.Unwrap();
	}

	internal Task Run()
	{
		lock (sync)
		{
			if (started || stopped)
			{
				return result;
			}
			started = true;
			try
			{
				frameworkReady.ContinueWith(OnFrameworkReady, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
			}
			catch (Exception exception)
			{
				FailLocked(exception);
			}
			return result;
		}
	}

	internal void Stop()
	{
		lock (sync)
		{
			CancelLocked();
		}
	}

	private void OnFrameworkReady(Task readiness)
	{
		lock (sync)
		{
			if (stopped)
			{
				return;
			}
			if (readiness.IsCanceled)
			{
				CancelLocked();
				return;
			}
			if (readiness.IsFaulted)
			{
				FailLocked(readiness.Exception);
				return;
			}
			try
			{
				framework = getFramework();
				if (framework.IsFrameworkUnloading)
				{
					CancelLocked();
					return;
				}
				subscribed = true;
				framework.Update += OnFrameworkUpdate;
			}
			catch (Exception exception)
			{
				FailLocked(exception);
			}
		}
	}

	private void OnFrameworkUpdate(IFramework sender)
	{
		lock (sync)
		{
			if (stopped || queued)
			{
				return;
			}
			try
			{
				if (sender.IsFrameworkUnloading)
				{
					CancelLocked();
					return;
				}
				if (!isReady())
				{
					readySince = 0L;
					return;
				}
				long timestamp = Stopwatch.GetTimestamp();
				if (readySince == 0L)
				{
					readySince = timestamp;
				}
				else if (!(Stopwatch.GetElapsedTime(readySince, timestamp) < TimeSpan.FromMilliseconds(1500L)))
				{
					queued = true;
					UnsubscribeLocked();
					Task task = Task.Factory.StartNew((Func<Task>)InvokeLoad, CancellationToken.None, TaskCreationOptions.DenyChildAttach, TaskScheduler.Default).Unwrap();
					completion.TrySetResult(task);
				}
			}
			catch (Exception exception)
			{
				FailLocked(exception);
			}
		}
	}

	private Task InvokeLoad()
	{
		lock (sync)
		{
			if (stopped || framework == null || framework.IsFrameworkUnloading)
			{
				return Task.FromCanceled(new CancellationToken(canceled: true));
			}
			return load();
		}
	}

	private void CancelLocked()
	{
		stopped = true;
		try
		{
			UnsubscribeLocked();
			completion.TrySetCanceled();
		}
		catch (Exception exception)
		{
			completion.TrySetException(exception);
		}
	}

	private void FailLocked(Exception exception)
	{
		stopped = true;
		try
		{
			UnsubscribeLocked();
		}
		catch (Exception ex)
		{
			exception = new AggregateException(exception, ex);
		}
		completion.TrySetException(exception);
	}

	private void UnsubscribeLocked()
	{
		if (subscribed)
		{
			subscribed = false;
			framework.Update -= OnFrameworkUpdate;
		}
	}
}
