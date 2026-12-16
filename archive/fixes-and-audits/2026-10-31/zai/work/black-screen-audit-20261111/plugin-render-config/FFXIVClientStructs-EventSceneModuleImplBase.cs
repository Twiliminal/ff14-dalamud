using System.Runtime.InteropServices;
using InteropGenerator.Runtime.Attributes;

namespace FFXIVClientStructs.FFXIV.Client.Game.Event;

[StructLayout(LayoutKind.Explicit, Size = 16)]
[GenerateInterop(true)]
public struct EventSceneModuleImplBase
{
	[FieldOffset(8)]
	public unsafe EventSceneModule* EventSceneModule;
}
