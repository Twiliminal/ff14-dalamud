using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;
using Machina.FFXIV;
using Machina.FFXIV.Dalamud;
using Machina.FFXIV.Headers.Opcodes;
using Unscrambler;
using Unscrambler.Constants;
using Unscrambler.Unscramble;
using Unscrambler.Unscramble.Versions;

namespace IINACT.Network;

public class ZoneDownHookManager : IDisposable
{
	private unsafe delegate nuint DownPrototype(byte* data, byte* a2, nuint a3, nuint a4, nuint a5);

	private const string GenericDownSignatureGlobal = "E8 ?? ?? ?? ?? 4C 8B 4E 10 8B 46 1C 45";

	private const string GenericDownSignatureChinese = "E8 ?? ?? ?? ?? 4C 8B 47 10 44 8B 4F 1C 45";

	private const string OpcodeKeyTableSignature = "?? ?? ?? 2B C8 ?? 8B ?? 8A ?? ?? ?? ?? 41 81";

	private readonly int[] opcodeKeyTable;

	private readonly byte[] keys = new byte[3];

	private readonly INotificationManager notificationManager;

	private readonly Hook<DownPrototype> zoneDownHook;

	private readonly SimpleBuffer buffer;

	private readonly VersionConstants versionConstants;

	private readonly IUnscrambler unscrambler;

	public unsafe ZoneDownHookManager(INotificationManager notificationManager, IGameInteropProvider hooks)
	{
		this.notificationManager = notificationManager;
		buffer = new SimpleBuffer(1048576);
		MultiSigScanner multiSigScanner = new MultiSigScanner();
		nint baseAddress = multiSigScanner.Module.BaseAddress;
		string runningGameVersion = GetRunningGameVersion();
		bool flag = OpcodeManager.Instance.GameRegion == GameRegion.Global;
		if (flag && VersionConstants.Constants.ContainsKey(runningGameVersion))
		{
			versionConstants = VersionConstants.ForGameVersion(runningGameVersion);
			unscrambler = UnscramblerFactory.ForGameVersion(runningGameVersion);
		}
		else
		{
			Plugin.Log.Warning("[ZoneDownHookManager] Creating fallback Unscrambler constants dynamically", Array.Empty<object>());
			nint onReceivePacketAddress = PacketDispatcher.GetOnReceivePacketAddress();
			Plugin.Log.Debug($"[ZoneDownHookManager] GetOnReceivePacketAddress: {onReceivePacketAddress:X}", Array.Empty<object>());
			nint source = MultiSigScanner.Scan(onReceivePacketAddress, 4096, "?? ?? ?? 2B C8 ?? 8B ?? 8A ?? ?? ?? ?? 41 81");
			byte[] array = new byte[13];
			Marshal.Copy(source, array, 0, 13);
			uint num = BitConverter.ToUInt32(array, 9);
			nint source2 = baseAddress + (nint)num;
			int num2 = 4096;
			byte[] array2 = new byte[num2];
			Marshal.Copy(source2, array2, 0, num2);
			int moduleMemorySize = multiSigScanner.Module.ModuleMemorySize;
			int num3 = 0;
			while (!IsModulePointer(array2, num3, baseAddress, moduleMemorySize))
			{
				num3 += 4;
				if (num3 > num2)
				{
					throw new Exception("Opcode key table size is too large");
				}
			}
			if (array2[num3 - 1] == 0 && array2[num3 - 2] == 0 && array2[num3 - 3] == 0 && array2[num3 - 4] == 0)
			{
				Plugin.Log.Debug("Uneven padded length for opcode key table", Array.Empty<object>());
				num3 -= 4;
			}
			Plugin.Log.Debug($"[ZoneDownHookManager] opcodeKeyTableOffset {num:X}, opcodeKeyTableSize {num3:X}", Array.Empty<object>());
			versionConstants = GetFallbackVersionConstant(num, num3);
			unscrambler = new Unscrambler73();
			unscrambler.Initialize(versionConstants);
		}
		byte[] array3 = new byte[versionConstants.OpcodeKeyTableSize];
		opcodeKeyTable = new int[array3.Length / 4];
		Marshal.Copy(baseAddress + (nint)versionConstants.OpcodeKeyTableOffset, array3, 0, array3.Length);
		Plugin.Log.Debug("[ZoneDownHookManager] raw opcode key table {@Data} (length: {Length})", new object[2] { array3, array3.Length });
		for (int i = 0; i < array3.Length; i += 4)
		{
			opcodeKeyTable[i / 4] = BitConverter.ToInt32(array3, i);
		}
		zoneDownHook = hooks.HookFromAddress<DownPrototype>(multiSigScanner.ScanText(flag ? "E8 ?? ?? ?? ?? 4C 8B 4E 10 8B 46 1C 45" : "E8 ?? ?? ?? ?? 4C 8B 47 10 44 8B 4F 1C 45", 3)[2], (DownPrototype)ZoneDownDetour, (HookBackend)0);
		Enable();
	}

	private static bool IsModulePointer(ReadOnlySpan<byte> memory, int offset, nint moduleBase, long moduleSize)
	{
		if (offset + 8 > memory.Length)
		{
			return false;
		}
		ulong num = BitConverter.ToUInt64(memory.Slice(offset));
		if (num >= (ulong)moduleBase)
		{
			return num < (ulong)(moduleBase + moduleSize);
		}
		return false;
	}

	public void Enable()
	{
		UpdateKeys();
		zoneDownHook?.Enable();
	}

	private unsafe void UpdateKeys()
	{
		PacketDispatcher* instance = PacketDispatcher.GetInstance();
		if (instance != null)
		{
			uint gameRandom = instance->GameRandom;
			uint lastPacketRandom = instance->LastPacketRandom;
			byte b = 0;
			byte b2 = 0;
			byte b3 = 0;
			if (instance->Key0 >= gameRandom + lastPacketRandom)
			{
				b = (byte)(instance->Key0 - gameRandom - lastPacketRandom);
				b2 = (byte)(instance->Key1 - gameRandom - lastPacketRandom);
				b3 = (byte)(instance->Key2 - gameRandom - lastPacketRandom);
			}
			if (b != keys[0] || b2 != keys[1] || b3 != keys[2])
			{
				keys[0] = b;
				keys[1] = b2;
				keys[2] = b3;
				Plugin.Log.Debug($"[UpdateKeys] keys {instance->Key0}, {instance->Key1}, {instance->Key2}", Array.Empty<object>());
				Plugin.Log.Debug($"[UpdateKeys] game random {instance->GameRandom}, packet random {instance->LastPacketRandom}", Array.Empty<object>());
			}
		}
		else
		{
			Plugin.Log.Warning("[UpdateKeys] Dispatcher was null, so not initializing keys", Array.Empty<object>());
		}
	}

	public void Disable()
	{
		zoneDownHook?.Disable();
	}

	public void Dispose()
	{
		Disable();
		zoneDownHook?.Dispose();
	}

	private void SendNotification(string content)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Expected Obj, but got Unknown
		notificationManager.AddNotification(new Notification
		{
			Content = content,
			Title = "IINACT"
		});
		Plugin.Log.Debug("[SendNotification] " + content, Array.Empty<object>());
	}

	private unsafe nuint ZoneDownDetour(byte* data, byte* a2, nuint a3, nuint a4, nuint a5)
	{
		nuint result = zoneDownHook.Original(data, a2, a3, a4, a5);
		if (((uint*)data)[7] != 0)
		{
			return result;
		}
		try
		{
			PacketsFromFrame(*(byte**)(data + 16));
		}
		catch (Exception ex)
		{
			Plugin.Log.Error(ex, "[PacketsFromFrame] Error!", Array.Empty<object>());
		}
		return result;
	}

	private unsafe void PacketsFromFrame(byte* framePtr)
	{
		if (framePtr == null)
		{
			Plugin.Log.Error("null ptr", Array.Empty<object>());
			return;
		}
		int num = Unsafe.SizeOf<FrameHeader>();
		FrameHeader frameHeader = new Span<byte>(framePtr, num).Cast<byte, FrameHeader>();
		Span<byte> span = new Span<byte>(framePtr, (int)frameHeader.TotalSize).Slice(num, (int)frameHeader.TotalSize - num);
		if (frameHeader.Compression != CompressionType.None)
		{
			SendNotification("A frame was compressed.");
			return;
		}
		GameServerTime.SetLastServerTimestamp(frameHeader.TimeValue);
		int num2 = 0;
		for (int i = 0; i < frameHeader.Count; i++)
		{
			int num3 = Unsafe.SizeOf<PacketElementHeader>();
			Span<byte> span2 = span.Slice(num2, num3);
			PacketElementHeader packetElementHeader = span2.Cast<byte, PacketElementHeader>();
			Span<byte> span3 = span.Slice(num2 + num3, (int)packetElementHeader.Size - num3);
			ushort opcodeFromPacketAtIpcStart = OpcodeUtility.GetOpcodeFromPacketAtIpcStart(span3);
			bool flag = versionConstants.ObfuscatedOpcodes.ContainsValue(opcodeFromPacketAtIpcStart);
			buffer.Clear();
			buffer.Write(span2);
			if (flag)
			{
				UpdateKeys();
				int size = buffer.Size;
				buffer.Write(span3);
				Span<byte> input = buffer.Get(size, span3.Length);
				unscrambler.Unscramble(input, keys[0], keys[1], keys[2], opcodeKeyTable);
			}
			else
			{
				buffer.Write(span3);
			}
			EnqueueToMachina(buffer.GetBuffer());
			num2 += (int)packetElementHeader.Size;
		}
	}

	private static void EnqueueToMachina(ReadOnlySpan<byte> data)
	{
		DalamudClient.MessageQueue?.Enqueue((GameServerTime.LastSeverTimestamp, data.ToArray()));
	}

	private static string GetRunningGameVersion()
	{
		string path = Path.Combine(Directory.GetParent(Environment.ProcessPath).FullName, "ffxivgame.ver");
		if (!File.Exists(path))
		{
			return "0000.00.00.0000.0000";
		}
		return File.ReadAllText(path);
	}

	public static VersionConstants GetFallbackVersionConstant(uint opcodeKeyTableOffset, int opcodeKeyTableSize)
	{
		Dictionary<string, ushort> currentOpcodes = OpcodeManager.Instance.CurrentOpcodes;
		return new VersionConstants
		{
			GameVersion = GetRunningGameVersion(),
			UnknownObfuscationInitOpcode = 0,
			OpcodeKeyTableOffset = opcodeKeyTableOffset,
			OpcodeKeyTableSize = opcodeKeyTableSize,
			ObfuscatedOpcodes = new Dictionary<string, int>
			{
				{
					"PlayerSpawn",
					currentOpcodes["PlayerSpawn"]
				},
				{
					"NpcSpawn",
					currentOpcodes["NpcSpawn"]
				},
				{
					"NpcSpawn2",
					currentOpcodes["NpcSpawn2"]
				},
				{
					"ActionEffect01",
					currentOpcodes["Ability1"]
				},
				{
					"ActionEffect08",
					currentOpcodes["Ability8"]
				},
				{
					"ActionEffect16",
					currentOpcodes["Ability16"]
				},
				{
					"ActionEffect24",
					currentOpcodes["Ability24"]
				},
				{
					"ActionEffect32",
					currentOpcodes["Ability32"]
				},
				{
					"StatusEffectList",
					currentOpcodes["StatusEffectList"]
				},
				{
					"StatusEffectList3",
					currentOpcodes["StatusEffectList3"]
				},
				{ "Examine", 0 },
				{ "UpdateGearset", 0 },
				{ "UpdateParty", 0 },
				{
					"ActorControl",
					currentOpcodes["ActorControl"]
				},
				{
					"ActorCast",
					currentOpcodes["ActorCast"]
				},
				{ "UnknownEffect01", 0 },
				{ "UnknownEffect16", 0 },
				{ "ActionEffect02", 0 },
				{ "ActionEffect04", 0 }
			}
		};
	}
}
