using System;

namespace Pictomancy;

public sealed class PctContext : IDisposable
{
	private bool _disposed;

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			PctService.DisposeInternal();
		}
	}
}
