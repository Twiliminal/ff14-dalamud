using System;
using ECommons.Logging;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;

namespace Splatoon.Memory;

public static class Scene
{
	internal unsafe static byte* ActiveScene = null;

	internal unsafe static void Init()
	{
		PluginLog.Debug("Init Scene");
		nint num = (nint)EnvManager.Instance();
		if (num == IntPtr.Zero)
		{
			PluginLog.Error("EnvManager was zero");
		}
		else
		{
			ActiveScene = (byte*)(num + 36);
		}
	}
}
