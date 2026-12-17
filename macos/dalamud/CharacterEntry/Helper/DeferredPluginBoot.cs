#nullable enable

using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;

namespace Dalamud.Plugin.Internal;

internal sealed class DeferredPluginBoot
{
    private readonly object sync = new();
    private readonly Task frameworkReady;
    private readonly Func<IFramework> getFramework;
    private readonly Func<bool> isReady;
    private readonly Func<Task> load;
    private readonly TaskCompletionSource<Task> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task result;
    private IFramework? framework;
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
        this.result = this.completion.Task.Unwrap();
    }

    internal Task Run()
    {
        lock (this.sync)
        {
            if (this.started || this.stopped)
                return this.result;

            this.started = true;
            try
            {
                _ = this.frameworkReady.ContinueWith(
                    this.OnFrameworkReady,
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default);
            }
            catch (Exception exception)
            {
                this.FailLocked(exception);
            }

            return this.result;
        }
    }

    internal void Stop()
    {
        lock (this.sync)
        {
            this.CancelLocked();
        }
    }

    private void OnFrameworkReady(Task readiness)
    {
        lock (this.sync)
        {
            if (this.stopped)
                return;

            if (readiness.IsCanceled)
            {
                this.CancelLocked();
                return;
            }

            if (readiness.IsFaulted)
            {
                this.FailLocked(readiness.Exception!);
                return;
            }

            try
            {
                this.framework = this.getFramework();
                if (this.framework.IsFrameworkUnloading)
                {
                    this.CancelLocked();
                    return;
                }

                this.subscribed = true;
                this.framework.Update += this.OnFrameworkUpdate;
            }
            catch (Exception exception)
            {
                this.FailLocked(exception);
            }
        }
    }

    private void OnFrameworkUpdate(IFramework sender)
    {
        lock (this.sync)
        {
            if (this.stopped || this.queued)
                return;

            try
            {
                if (sender.IsFrameworkUnloading)
                {
                    this.CancelLocked();
                    return;
                }

                if (!this.isReady())
                {
                    this.readySince = 0;
                    return;
                }

                var now = Stopwatch.GetTimestamp();
                if (this.readySince == 0)
                {
                    this.readySince = now;
                    return;
                }

                if (Stopwatch.GetElapsedTime(this.readySince, now) < TimeSpan.FromMilliseconds(1500))
                    return;

                this.queued = true;
                this.UnsubscribeLocked();
                var task = Task.Factory.StartNew(
                    this.InvokeLoad,
                    CancellationToken.None,
                    TaskCreationOptions.DenyChildAttach,
                    TaskScheduler.Default).Unwrap();
                this.completion.TrySetResult(task);
            }
            catch (Exception exception)
            {
                this.FailLocked(exception);
            }
        }
    }

    private Task InvokeLoad()
    {
        lock (this.sync)
        {
            if (this.stopped || this.framework is null || this.framework.IsFrameworkUnloading)
                return Task.FromCanceled(new CancellationToken(true));

            return this.load();
        }
    }

    private void CancelLocked()
    {
        this.stopped = true;
        try
        {
            this.UnsubscribeLocked();
            this.completion.TrySetCanceled();
        }
        catch (Exception exception)
        {
            this.completion.TrySetException(exception);
        }
    }

    private void FailLocked(Exception exception)
    {
        this.stopped = true;
        try
        {
            this.UnsubscribeLocked();
        }
        catch (Exception unsubscribeException)
        {
            exception = new AggregateException(exception, unsubscribeException);
        }

        this.completion.TrySetException(exception);
    }

    private void UnsubscribeLocked()
    {
        if (!this.subscribed)
            return;

        this.subscribed = false;
        this.framework!.Update -= this.OnFrameworkUpdate;
    }
}
