using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using SharpDX.Direct3D11;

namespace Pictomancy.DXDraw;

internal class RenderContext : IDisposable
{
	private class CacheEntry
	{
		public ShaderResourceView Srv;

		public int LastFrame;
	}

	private readonly Dictionary<nint, CacheEntry> _userSrvCache = new Dictionary<nint, CacheEntry>();

	private int _frameCounter;

	private const int UserSrvTtlFrames = 120;

	public Device Device { get; private set; }

	public DeviceContext Context { get; private set; }

	public unsafe RenderContext()
	{
		Device = new Device((nint)((Device)Device.Instance()).D3D11Forwarder);
		Context = new DeviceContext(Device);
	}

	public void Dispose()
	{
		foreach (CacheEntry value in _userSrvCache.Values)
		{
			value.Srv.Dispose();
		}
		_userSrvCache.Clear();
		Context.Dispose();
	}

	public void Execute()
	{
		using CommandList commandListRef = Context.FinishCommandList(restoreState: true);
		Device.ImmediateContext.ExecuteCommandList(commandListRef, true);
		Context.ClearState();
	}

	public void BeginFrame()
	{
		_frameCounter++;
		int num = _frameCounter - 120;
		List<nint> list = null;
		foreach (KeyValuePair<nint, CacheEntry> item in _userSrvCache)
		{
			if (item.Value.LastFrame < num)
			{
				(list ?? (list = new List<nint>())).Add(item.Key);
			}
		}
		if (list == null)
		{
			return;
		}
		foreach (nint item2 in list)
		{
			_userSrvCache[item2].Srv.Dispose();
			_userSrvCache.Remove(item2);
		}
	}

	public ShaderResourceView GetUserSrv(nint nativePtr)
	{
		if (!_userSrvCache.TryGetValue(nativePtr, out CacheEntry value))
		{
			Marshal.AddRef(nativePtr);
			value = new CacheEntry
			{
				Srv = new ShaderResourceView(nativePtr)
			};
			_userSrvCache[nativePtr] = value;
		}
		value.LastFrame = _frameCounter;
		return value.Srv;
	}
}
