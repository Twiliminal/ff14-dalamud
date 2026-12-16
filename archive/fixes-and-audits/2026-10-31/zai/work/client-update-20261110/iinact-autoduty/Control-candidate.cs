using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Common.Math;
using InteropGenerator.Runtime;
using InteropGenerator.Runtime.Attributes;

namespace FFXIVClientStructs.FFXIV.Client.Game.Control;

[StructLayout(LayoutKind.Explicit, Size = 30448)]
[GenerateInterop(false)]
public struct Control
{
	public enum FlightAllowedStatus
	{
		CanFly = 0,
		Unk1 = 1,
		Unk2 = 2,
		NotMounted = 3,
		MountedButCannotFly = 4,
		IncompleteMountFlyingConditionQuest = 5,
		DefaultCase = 7,
		PlayerOrMountNull = 8
	}

	public static class Addresses
	{
		public static readonly Address GetFlightAllowedStatus = new Address("FFXIVClientStructs.FFXIV.Client.Game.Control.Control.GetFlightAllowedStatus", "E8 ?? ?? ?? ?? 85 C0 74 ?? 32 C0 48 83 C4 38 ??", new ushort[1] { 1 }, new ulong[2] { 8412870338974580968uL, 15978666836111872uL }, new ulong[2] { 18446742974197924095uL, 72057594037927680uL }, 0);

		public static readonly Address CreateSpectatorControl = new Address("FFXIVClientStructs.FFXIV.Client.Game.Control.Control.CreateSpectatorControl", "E8 ?? ?? ?? ?? 33 DB 48 8B FD 66 90 ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 5249845865723461864uL, 2422668683uL }, new ulong[2] { 18446742974197924095uL, 4294967295uL }, 0);

		public static readonly Address FreeSpectatorControl = new Address("FFXIVClientStructs.FFXIV.Client.Game.Control.Control.FreeSpectatorControl", "E8 ?? ?? ?? ?? 33 D2 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B F0 ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[5] { 5247312590933065960uL, 65302194596875661uL, 14891859574784uL, 5188146770746015744uL, 61579uL }, new ulong[5] { 18446742974197924095uL, 71776119061282815uL, 281474959933440uL, 18374686479688335360uL, 65535uL }, 0);

		public static readonly Address Instance = new Address("FFXIVClientStructs.FFXIV.Client.Game.Control.Control.Instance", "4C 8D 35 ?? ?? ?? ?? 48 8B 09 ?? ?? ?? ?? ?? ??", new ushort[1] { 3 }, new ulong[2] { 5188146770734320972uL, 2443uL }, new ulong[2] { 18374686479688400895uL, 65535uL }, 0);

		public static readonly Address GetLocalPlayer = new Address("FFXIVClientStructs.FFXIV.Client.Game.Control.Control.GetLocalPlayer", "48 8B 2D ?? ?? ?? ?? 75 ?? ?? ?? ?? ?? ?? ?? ??", new ushort[1] { 3 }, new ulong[2] { 8430738502440553288uL, 0uL }, new ulong[2] { 18374686479688400895uL, 0uL }, 0);
	}

	public static class Delegates
	{
		public delegate FlightAllowedStatus GetFlightAllowedStatus();

		public unsafe delegate void CreateSpectatorControl(Control* thisPtr);

		public unsafe delegate void FreeSpectatorControl(Control* thisPtr);
	}

	public static class MemberFunctionPointers
	{
		public unsafe static delegate* unmanaged<FlightAllowedStatus> GetFlightAllowedStatus => (delegate* unmanaged<FlightAllowedStatus>)Addresses.GetFlightAllowedStatus.Value;

		public unsafe static delegate* unmanaged<Control*, void> CreateSpectatorControl => (delegate* unmanaged<Control*, void>)Addresses.CreateSpectatorControl.Value;

		public unsafe static delegate* unmanaged<Control*, void> FreeSpectatorControl => (delegate* unmanaged<Control*, void>)Addresses.FreeSpectatorControl.Value;
	}

	public static class StaticAddressPointers
	{
		public unsafe static Control* pInstance => (Control*)Addresses.Instance.Value;

		public unsafe static BattleChara** ppGetLocalPlayer => (BattleChara**)Addresses.GetLocalPlayer.Value;
	}

	[FieldOffset(0)]
	public CameraManager CameraManager;

	[FieldOffset(400)]
	public TargetSystem TargetSystem;

	[FieldOffset(29976)]
	public bool IsWalkingDuringAutorun;

	[FieldOffset(30263)]
	public bool IsWalking;

	[FieldOffset(30344)]
	public unsafe SpectatorSystem* SpectatorSystem;

	[FieldOffset(30360)]
	public uint LocalPlayerEntityId;

	[FieldOffset(30368)]
	public unsafe BattleChara* LocalPlayer;

	[FieldOffset(30384)]
	public Matrix4x4 ViewProjectionMatrix;

	public const int StructSize = 30448;

	public static bool CanFly => GetFlightAllowedStatus() == FlightAllowedStatus.CanFly;

	[StaticAddress("4C 8D 35 ?? ?? ?? ?? 48 8B 09", 3, false)]
	public unsafe static Control* Instance()
	{
		if (StaticAddressPointers.pInstance == null)
		{
			ThrowHelper.ThrowNullAddress("Control.Instance", "4C 8D 35 ?? ?? ?? ?? 48 8B 09");
		}
		return StaticAddressPointers.pInstance;
	}

	[StaticAddress("48 8B 2D ?? ?? ?? ?? 75", 3, true)]
	public unsafe static BattleChara* GetLocalPlayer()
	{
		if (StaticAddressPointers.ppGetLocalPlayer == null)
		{
			ThrowHelper.ThrowNullAddress("Control.GetLocalPlayer", "48 8B 2D ?? ?? ?? ?? 75");
		}
		return *StaticAddressPointers.ppGetLocalPlayer;
	}

	[MemberFunction("E8 ?? ?? ?? ?? 85 C0 74 ?? 32 C0 48 83 C4 38")]
	public unsafe static FlightAllowedStatus GetFlightAllowedStatus()
	{
		if (MemberFunctionPointers.GetFlightAllowedStatus == (delegate* unmanaged<FlightAllowedStatus>)null)
		{
			ThrowHelper.ThrowNullAddress("Control.GetFlightAllowedStatus", "E8 ?? ?? ?? ?? 85 C0 74 ?? 32 C0 48 83 C4 38");
		}
		return MemberFunctionPointers.GetFlightAllowedStatus();
	}

	[MemberFunction("E8 ?? ?? ?? ?? 33 DB 48 8B FD 66 90")]
	public unsafe void CreateSpectatorControl()
	{
		if (MemberFunctionPointers.CreateSpectatorControl == (delegate* unmanaged<Control*, void>)null)
		{
			ThrowHelper.ThrowNullAddress("Control.CreateSpectatorControl", "E8 ?? ?? ?? ?? 33 DB 48 8B FD 66 90");
		}
		MemberFunctionPointers.CreateSpectatorControl((Control*)Unsafe.AsPointer<Control>(this));
	}

	[MemberFunction("E8 ?? ?? ?? ?? 33 D2 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B F0")]
	public unsafe void FreeSpectatorControl()
	{
		if (MemberFunctionPointers.FreeSpectatorControl == (delegate* unmanaged<Control*, void>)null)
		{
			ThrowHelper.ThrowNullAddress("Control.FreeSpectatorControl", "E8 ?? ?? ?? ?? 33 D2 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B F0");
		}
		MemberFunctionPointers.FreeSpectatorControl((Control*)Unsafe.AsPointer<Control>(this));
	}
}
