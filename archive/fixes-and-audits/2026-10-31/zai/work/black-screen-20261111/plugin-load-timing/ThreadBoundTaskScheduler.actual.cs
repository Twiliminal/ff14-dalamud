using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Dalamud.Utility;

internal class ThreadBoundTaskScheduler : TaskScheduler
{
	private const byte Scheduled = 0;

	private const byte Running = 1;

	private readonly ConcurrentDictionary<Task, byte> scheduledTasks = new ConcurrentDictionary<Task, byte>();

	public Thread? BoundThread { get; set; }

	public bool IsOnBoundThread => Thread.CurrentThread == BoundThread;

	public event Action TaskQueued;

	public ThreadBoundTaskScheduler(Thread? boundThread = null)
	{
		BoundThread = boundThread;
		TaskQueued += () =>
		{
		};
	}

	public void Run()
	{
		foreach (Task key in scheduledTasks.Keys)
		{
			if (scheduledTasks.TryUpdate(key, 1, 0))
			{
				TryExecuteTask(key);
			}
		}
	}

	protected override IEnumerable<Task> GetScheduledTasks()
	{
		return scheduledTasks.Keys;
	}

	protected override void QueueTask(Task task)
	{
		TaskQueued();
		scheduledTasks[task] = 0;
	}

	protected override bool TryDequeue(Task task)
	{
		if (!scheduledTasks.TryRemove(task, out var _))
		{
			return false;
		}
		return true;
	}

	protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued)
	{
		if (!IsOnBoundThread)
		{
			return false;
		}
		if (taskWasPreviouslyQueued && !scheduledTasks.TryUpdate(task, 1, 0))
		{
			return false;
		}
		TryExecuteTask(task);
		return true;
	}

	private new bool TryExecuteTask(Task task)
	{
		bool result = base.TryExecuteTask(task);
		scheduledTasks.Remove(task, out var _);
		return result;
	}
}
