using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Utility;

namespace Dalamud.IoC.Internal;

internal class ServiceScopeImpl : IServiceScope, IServiceProvider, IAsyncDisposable
{
	private readonly ServiceContainer container;

	private readonly List<object> privateScopedObjects = new List<object>();

	private readonly ConcurrentDictionary<Type, Task<object>> scopeCreatedObjects = new ConcurrentDictionary<Type, Task<object>>();

	private readonly ReaderWriterLockSlim disposeLock = new ReaderWriterLockSlim(LockRecursionPolicy.SupportsRecursion);

	private bool disposed;

	public ServiceScopeImpl(ServiceContainer container)
	{
		this.container = container;
	}

	public object? GetService(Type serviceType)
	{
		return container.GetService(serviceType, this, Array.Empty<object>()).ConfigureAwait(continueOnCapturedContext: false).GetAwaiter()
			.GetResult();
	}

	public void RegisterPrivateScopes(params object[] scopes)
	{
		disposeLock.EnterReadLock();
		try
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			privateScopedObjects.AddRange(scopes);
		}
		finally
		{
			disposeLock.ExitReadLock();
		}
	}

	public Task<object> CreateAsync(Type objectType, ObjectInstanceVisibility allowedVisibility, params object[] scopedObjects)
	{
		disposeLock.EnterReadLock();
		try
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			return container.CreateAsync(objectType, allowedVisibility, scopedObjects, this);
		}
		finally
		{
			disposeLock.ExitReadLock();
		}
	}

	public Task InjectPropertiesAsync(object instance, params object[] scopedObjects)
	{
		disposeLock.EnterReadLock();
		try
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			return container.InjectProperties(instance, scopedObjects, this);
		}
		finally
		{
			disposeLock.ExitReadLock();
		}
	}

	public Task<object> CreatePrivateScopedObject(Type objectType, params object[] scopedObjects)
	{
		disposeLock.EnterReadLock();
		try
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			return scopeCreatedObjects.GetOrAdd(objectType, (Type objectType2, (ServiceScopeImpl Scope, object[] Objects) p) => p.Scope.container.CreateAsync(objectType2, ObjectInstanceVisibility.Internal, p.Objects.Concat(p.Scope.privateScopedObjects).ToArray(), p.Scope), (this, scopedObjects));
		}
		finally
		{
			disposeLock.ExitReadLock();
		}
	}

	public async ValueTask DisposeAsync()
	{
		disposeLock.EnterWriteLock();
		disposed = true;
		disposeLock.ExitWriteLock();
		List<Exception> exceptions = null;
		while (!scopeCreatedObjects.IsEmpty)
		{
			try
			{
				await Task.WhenAll(((IEnumerable<Type>)scopeCreatedObjects.Keys).Select((Func<Type, Task>)(async (Type type) =>
				{
					if (scopeCreatedObjects.Remove(type, out Task<object> value))
					{
						object obj = await value;
						if (!(obj is IInternalDisposableService internalDisposableService))
						{
							if (!(obj is IAsyncDisposable asyncDisposable))
							{
								if (obj is IDisposable disposable)
								{
									disposable.Dispose();
								}
							}
							else
							{
								await asyncDisposable.DisposeAsync();
							}
						}
						else
						{
							internalDisposableService.DisposeService();
						}
					}
				})));
			}
			catch (AggregateException ex)
			{
				if (exceptions == null)
				{
					exceptions = new List<Exception>();
				}
				exceptions.AddRange(ex.Flatten().InnerExceptions);
			}
		}
		if (!ServiceManager.UnloadCancellationToken.IsCancellationRequested)
		{
			await (Service<Framework>.GetNullable()?.DelayTicks(1L) ?? Task.CompletedTask).SuppressException();
		}
		if (exceptions != null)
		{
			throw new AggregateException(exceptions);
		}
	}
}
