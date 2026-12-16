using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using FFXIVClientStructs.Attributes;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.Interop.Generated;
using InteropGenerator.Runtime;
using InteropGenerator.Runtime.Attributes;

namespace FFXIVClientStructs.FFXIV.Client.UI.Misc;

[StructLayout(LayoutKind.Explicit, Size = 46920)]
[GenerateInterop(false)]
[Inherits<UserFileManager.UserFileEvent>(0)]
[VirtualTable("48 8D 05 ?? ?? ?? ?? 48 89 7B ?? 48 8D 73", 3, 0u)]
public struct RaptureGearsetModule
{
	[Flags]
	public enum GearsetFlag : byte
	{
		None = 0,
		Exists = 1,
		Unknown02 = 2,
		MainHandMissing = 4,
		HeadgearVisible = 8,
		WeaponsVisible = 0x10,
		VisorEnabled = 0x20,
		Unknown40 = 0x40,
		Unknown80 = 0x80
	}

	[Flags]
	public enum GearsetItemFlag : byte
	{
		None = 0,
		ItemMissing = 1,
		Unknown02 = 2,
		ColorDiffers = 4,
		MateriaDiffers = 8,
		AppearanceDiffers = 0x10,
		Unknown20 = 0x20,
		Unknown40 = 0x40,
		Unknown80 = 0x80
	}

	public enum GearsetItemIndex
	{
		MainHand,
		OffHand,
		Head,
		Body,
		Hands,
		Belt,
		Legs,
		Feet,
		Ears,
		Neck,
		Wrists,
		RingRight,
		RingLeft,
		SoulStone
	}

	[StructLayout(LayoutKind.Explicit, Size = 28)]
	[GenerateInterop(false)]
	public struct GearsetItem
	{
		public const int Size = 28;

		[FieldOffset(0)]
		public uint ItemId;

		[FieldOffset(4)]
		public uint GlamourId;

		[FieldOffset(8)]
		public byte Stain0Id;

		[FieldOffset(9)]
		public byte Stain1Id;

		[FieldOffset(10)]
		[FixedSizeArray(false, false, 0)]
		internal FixedSizeArray5<ushort> _materia;

		[FieldOffset(20)]
		[FixedSizeArray(false, false, 0)]
		internal FixedSizeArray5<byte> _materiaGrades;

		[FieldOffset(25)]
		public GearsetItemFlag Flags;

		public const int StructSize = 28;

		[UnscopedRef]
		public Span<ushort> Materia => _materia;

		[UnscopedRef]
		public Span<byte> MateriaGrades => _materiaGrades;
	}

	[StructLayout(LayoutKind.Explicit, Size = 452)]
	[GenerateInterop(false)]
	public struct GearsetEntry
	{
		[FieldOffset(0)]
		public byte Id;

		[FieldOffset(1)]
		[FixedSizeArray(true, false, 0)]
		internal FixedSizeArray48<byte> _name;

		[FieldOffset(49)]
		public byte ClassJob;

		[FieldOffset(50)]
		public byte GlamourSetLink;

		[FieldOffset(52)]
		public short ItemLevel;

		[FieldOffset(54)]
		public byte BannerIndex;

		[FieldOffset(55)]
		public GearsetFlag Flags;

		[FieldOffset(56)]
		[FixedSizeArray(false, false, 0)]
		internal FixedSizeArray14<GearsetItem> _items;

		[FieldOffset(448)]
		[FixedSizeArray(false, false, 0)]
		internal FixedSizeArray2<ushort> _glassesIds;

		public const int StructSize = 452;

		[UnscopedRef]
		public Span<byte> Name => _name;

		public unsafe string NameString
		{
			get
			{
				return Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)Unsafe.AsPointer(in _name[0])));
			}
			set
			{
				if (Encoding.UTF8.GetByteCount(value) > 47)
				{
					ThrowHelper.ThrowStringSizeTooLarge("NameString", 48);
				}
				Encoding.UTF8.GetBytes(value, _name);
				_name[47] = 0;
			}
		}

		[UnscopedRef]
		public Span<GearsetItem> Items => _items;

		[UnscopedRef]
		public Span<ushort> GlassesIds => _glassesIds;

		[UnscopedRef]
		public ref GearsetItem GetItem(GearsetItemIndex index)
		{
			return ref Items[(int)index];
		}

		public unsafe BannerModuleEntry* GetBanner()
		{
			if (BannerIndex == 0)
			{
				return null;
			}
			BannerModule* ptr = BannerModule.Instance();
			int bannerIdByBannerIndex = ptr->GetBannerIdByBannerIndex(BannerIndex - 1);
			if (bannerIdByBannerIndex == -1)
			{
				return null;
			}
			return ptr->GetBannerById(bannerIdByBannerIndex);
		}
	}

	public static class Addresses
	{
		public static readonly Address GetGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.GetGearset", "E8 ?? ?? ?? ?? 4C 8B F0 48 63 CB ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 17333031153749197032uL, 13329224uL }, new ulong[2] { 18446742974197924095uL, 16777215uL }, 0);

		public static readonly Address FindGearsetIdByName = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.FindGearsetIdByName", "E8 ?? ?? ?? ?? 8B F8 81 FF ?? ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 9365388257233207528uL, 255uL }, new ulong[2] { 18446742974197924095uL, 255uL }, 0);

		public static readonly Address IsValidGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.IsValidGearset", "E9 ?? ?? ?? ?? 80 BB ?? ?? ?? ?? ?? 75 ?? 8B CF ?? ?? ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[3] { 52776558133248233uL, 14955047490125037568uL, 0uL }, new ulong[3] { 72056494526300415uL, 18446463693949501440uL, 0uL }, 0);

		public static readonly Address EquipGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.EquipGearset", "E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6 48 8B CB E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6 48 8B CB E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6 ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[6] { 256186209272040uL, 16774654382024884224uL, 1000727379968uL, 65525993679784704uL, 3909091328uL, 54923uL }, new ulong[6] { 280375465083135uL, 18446744073709486080uL, 1095216660480uL, 72057594037927680uL, 4278190080uL, 65535uL }, 0);

		public static readonly Address EquipGearsetInternal = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.EquipGearsetInternal", "40 55 53 56 57 41 57 48 8D AC 24 ?? ?? ?? ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 85 ?? ?? ?? ?? 4C 63 FA ?? ?? ?? ?? ?? ??", new ushort[0], new ulong[6] { 5212706937070900544uL, 5188146770733214861uL, 10036271769595210881uL, 14137722820083318789uL, 5476377146891274568uL, 64099uL }, new ulong[6] { 18446744073709551615uL, 18374686479688400895uL, 18446462598732906495uL, 18446742974197924095uL, 18374686479688400895uL, 65535uL }, 0);

		public static readonly Address FirstEmptyGearsetSlot = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.FirstEmptyGearsetSlot", "E8 ?? ?? ?? ?? 89 84 24 ?? ?? ?? ?? 3D ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 2631378715384217832uL, 261993005056uL }, new ulong[2] { 18446742974197924095uL, 1095216660480uL }, 0);

		public static readonly Address CreateGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.CreateGearset", "E8 ?? ?? ?? ?? EB 07 8B D5 E8 ?? ?? ?? ?? 8B E8 ?? ?? ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[3] { 10018234281341485288uL, 16756486838562121941uL, 0uL }, new ulong[3] { 18446742974197924095uL, 18446462598732906495uL, 0uL }, 0);

		public static readonly Address CreateGearsetInternal = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.CreateGearsetInternal", "48 89 74 24 ?? 57 48 83 EC ?? 48 8B F9 48 63 F2 48 8D 0D ?? ?? ?? ?? ??", new ushort[0], new ulong[3] { 9459906675414960456uL, 17465884016493723884uL, 888136uL }, new ulong[3] { 18446742978492891135uL, 18446744073709486335uL, 16777215uL }, 0);

		public static readonly Address DeleteGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.DeleteGearset", "E8 ?? ?? ?? ?? 80 BE ?? ?? ?? ?? ?? 74 ?? 48 8B 16 ?? ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[3] { 53620983063380200uL, 10036272267811356672uL, 22uL }, new ulong[3] { 72056494526300415uL, 18446463693949501440uL, 255uL }, 0);

		public static readonly Address UpdateGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.UpdateGearset", "48 89 6C 24 ?? 57 48 83 EC 20 48 8B F9 48 63 EA ?? ?? ?? ?? ?? ?? ?? ??", new ushort[0], new ulong[3] { 9459906675414436168uL, 16889423264190308588uL, 0uL }, new ulong[3] { 18446742978492891135uL, 18446744073709551615uL, 0uL }, 0);

		public static readonly Address ReassignGearsetId = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.ReassignGearsetId", "E8 ?? ?? ?? ?? 8B E8 83 F8 FE 0F 8E ?? ?? ?? ?? 80 BF ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[3] { 9504999845681692904uL, 2383412984uL, 49024uL }, new ulong[3] { 18446742974197924095uL, 4294967295uL, 65535uL }, 0);

		public static readonly Address RenameGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.RenameGearset", "E8 ?? ?? ?? ?? 48 8D 8C 24 ?? ?? ?? ?? 0F B6 F8 E8 ?? ?? ?? ?? 40 84 FF ?? ?? ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[4] { 10127830301863313640uL, 17921528259841884196uL, 18411911545341608168uL, 0uL }, new ulong[4] { 18446742974197924095uL, 18446742974197924095uL, 18446742974197924095uL, 0uL }, 0);

		public static readonly Address LinkGlamourPlate = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.LinkGlamourPlate", "E8 ?? ?? ?? ?? 48 8B 03 48 8B CB FF 50 ?? 41 C6 44 24 ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[3] { 255376968713765096uL, 14285699840884837192uL, 9284uL }, new ulong[3] { 18446742974197924095uL, 18446463698244468735uL, 65535uL }, 0);

		public static readonly Address HasLinkedGlamourPlate = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.HasLinkedGlamourPlate", "E8 ?? ?? ?? ?? 84 C0 75 0E 8B D3 ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 8484926833500881128uL, 13863694uL }, new ulong[2] { 18446742974197924095uL, 16777215uL }, 0);

		public static readonly Address GetClassJobIconForGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.GetClassJobIconForGearset", "45 33 C0 83 FA 64 ?? ??", new ushort[0], new ulong[1] { 111027115012933uL }, new ulong[1] { 281474976710655uL }, 0);

		public static readonly Address GetBannerIndex = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.GetBannerIndex", "E8 ?? ?? ?? ?? 49 8B 4E 08 0F B6 D8 ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 5659697621069988072uL, 3635810056uL }, new ulong[2] { 18446742974197924095uL, 4294967295uL }, 0);

		public static readonly Address SetBannerIndex = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.SetBannerIndex", "E8 ?? ?? ?? ?? EB 62 41 0F B6 D7 ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 4711586545415487720uL, 14136847uL }, new ulong[2] { 18446742974197924095uL, 16777215uL }, 0);

		public static readonly Address HasLinkedBanner = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.HasLinkedBanner", "E8 ?? ?? ?? ?? 84 C0 74 68 48 8B 4F 48 ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 8412869239462953192uL, 310572173416uL }, new ulong[2] { 18446742974197924095uL, 1099511627775uL }, 0);

		public static readonly Address HasLinkedBannerByEnabledIndex = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.HasLinkedBannerByEnabledIndex", "E8 ?? ?? ?? ?? 84 C0 74 4F 0F B6 D3 ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 8412869239462953192uL, 3551924047uL }, new ulong[2] { 18446742974197924095uL, 4294967295uL }, 0);

		public static readonly Address ResolveIdFromEnabledIndex = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.ResolveIdFromEnabledIndex", "E8 ?? ?? ?? ?? 33 C9 83 F8 64 ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[2] { 9496177364380418280uL, 25848uL }, new ulong[2] { 18446742974197924095uL, 65535uL }, 0);

		public static readonly Address ShowLogMessage = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.ShowLogMessage", "E8 ?? ?? ?? ?? 48 8D 8C 24 ?? ?? ?? ?? B3 ?? ??", new ushort[1] { 1 }, new ulong[2] { 10127830301863313640uL, 196812581371940uL }, new ulong[2] { 18446742974197924095uL, 280375465083135uL }, 0);

		public static readonly Address IsItemRegisteredToGearset = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.IsItemRegisteredToGearset", "E8 ?? ?? ?? ?? 0F B6 4C 24 ?? 84 C0 4C 8B 5E 28 ?? ?? ?? ?? ?? ?? ?? ??", new ushort[1] { 1 }, new ulong[3] { 5527622085318279400uL, 2908915571091570724uL, 0uL }, new ulong[3] { 18446742974197924095uL, 18446744073709486335uL, 0uL }, 0);

		public static readonly Address StaticVirtualTable = new Address("FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.StaticVirtualTable", "48 8D 05 ?? ?? ?? ?? 48 89 7B ?? 48 8D 73 ?? ??", new ushort[1] { 3 }, new ulong[2] { 5188146770731175240uL, 127050635574153uL }, new ulong[2] { 18374686479688400895uL, 281474959998975uL }, 0);
	}

	[StructLayout(LayoutKind.Explicit)]
	public struct RaptureGearsetModuleVirtualTable
	{
		[FieldOffset(8)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, bool, byte*, ushort, uint, bool> ReadFile;

		[FieldOffset(16)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, byte*, uint, uint> WriteFile;

		[FieldOffset(40)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, uint> GetFileSize;

		[FieldOffset(48)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, uint> GetDataSize;

		[FieldOffset(56)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, ushort> GetFileVersion;

		[FieldOffset(64)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, ushort> GetFileType;

		[FieldOffset(88)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, bool> GetHasChanges;

		[FieldOffset(96)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, bool> GetIsSavePending;

		[FieldOffset(104)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, ulong, void> SetCharacterContentId;

		[FieldOffset(112)]
		public unsafe delegate* unmanaged<RaptureGearsetModule*, bool, void> SaveFile;
	}

	public static class Delegates
	{
		public unsafe delegate GearsetEntry* GetGearset(RaptureGearsetModule* thisPtr, int gearsetId);

		public unsafe delegate int FindGearsetIdByName(RaptureGearsetModule* thisPtr, Utf8String* gearsetName);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool IsValidGearset(RaptureGearsetModule* thisPtr, int gearsetId);

		public unsafe delegate int EquipGearset(RaptureGearsetModule* thisPtr, int gearsetId, byte glamourPlateId);

		public unsafe delegate int EquipGearsetInternal(RaptureGearsetModule* thisPtr, int gearsetId, byte glamourPlateId);

		public unsafe delegate int FirstEmptyGearsetSlot(RaptureGearsetModule* thisPtr);

		public unsafe delegate int CreateGearset(RaptureGearsetModule* thisPtr);

		public unsafe delegate int CreateGearsetInternal(RaptureGearsetModule* thisPtr, int gearsetId);

		public unsafe delegate void DeleteGearset(RaptureGearsetModule* thisPtr, int gearsetId);

		public unsafe delegate int UpdateGearset(RaptureGearsetModule* thisPtr, int gearsetId);

		public unsafe delegate int ReassignGearsetId(RaptureGearsetModule* thisPtr, int newGearsetId, int gearsetId);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool RenameGearset(RaptureGearsetModule* thisPtr, int gearsetId, Utf8String* newGearsetName);

		public unsafe delegate void LinkGlamourPlate(RaptureGearsetModule* thisPtr, int gearsetId, byte glamourPlateId);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool HasLinkedGlamourPlate(RaptureGearsetModule* thisPtr, int gearsetId);

		public unsafe delegate int GetClassJobIconForGearset(RaptureGearsetModule* thisPtr, int gearsetId);

		public unsafe delegate sbyte GetBannerIndex(RaptureGearsetModule* thisPtr, byte gearsetId);

		public unsafe delegate void SetBannerIndex(RaptureGearsetModule* thisPtr, byte gearsetId, sbyte bannerIndex);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool HasLinkedBanner(RaptureGearsetModule* thisPtr, byte gearsetId);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool HasLinkedBannerByEnabledIndex(RaptureGearsetModule* thisPtr, byte enabledGearsetIndex);

		public unsafe delegate int ResolveIdFromEnabledIndex(RaptureGearsetModule* thisPtr, byte enabledGearsetIndex);

		public unsafe delegate void ShowLogMessage(RaptureGearsetModule* thisPtr, uint logMessageId, int gearsetId, CStringPointer gearsetName);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool IsItemRegisteredToGearset(RaptureGearsetModule* thisPtr, InventoryItem* item, void* itemRow, int equipSlotIndex);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool ReadFile(RaptureGearsetModule* thisPtr, bool decrypt, byte* ptr, ushort version, uint length);

		public unsafe delegate uint WriteFile(RaptureGearsetModule* thisPtr, byte* ptr, uint length);

		public unsafe delegate uint GetFileSize(RaptureGearsetModule* thisPtr);

		public unsafe delegate uint GetDataSize(RaptureGearsetModule* thisPtr);

		public unsafe delegate ushort GetFileVersion(RaptureGearsetModule* thisPtr);

		public unsafe delegate ushort GetFileType(RaptureGearsetModule* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool GetHasChanges(RaptureGearsetModule* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool GetIsSavePending(RaptureGearsetModule* thisPtr);

		public unsafe delegate void SetCharacterContentId(RaptureGearsetModule* thisPtr, ulong contentId);

		public unsafe delegate void SaveFile(RaptureGearsetModule* thisPtr, bool force);
	}

	public static class MemberFunctionPointers
	{
		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, GearsetEntry*> GetGearset => (delegate* unmanaged<RaptureGearsetModule*, int, GearsetEntry*>)Addresses.GetGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, Utf8String*, int> FindGearsetIdByName => (delegate* unmanaged<RaptureGearsetModule*, Utf8String*, int>)Addresses.FindGearsetIdByName.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, bool> IsValidGearset => (delegate* unmanaged<RaptureGearsetModule*, int, bool>)Addresses.IsValidGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, byte, int> EquipGearset => (delegate* unmanaged<RaptureGearsetModule*, int, byte, int>)Addresses.EquipGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, byte, int> EquipGearsetInternal => (delegate* unmanaged<RaptureGearsetModule*, int, byte, int>)Addresses.EquipGearsetInternal.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int> FirstEmptyGearsetSlot => (delegate* unmanaged<RaptureGearsetModule*, int>)Addresses.FirstEmptyGearsetSlot.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int> CreateGearset => (delegate* unmanaged<RaptureGearsetModule*, int>)Addresses.CreateGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, int> CreateGearsetInternal => (delegate* unmanaged<RaptureGearsetModule*, int, int>)Addresses.CreateGearsetInternal.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, void> DeleteGearset => (delegate* unmanaged<RaptureGearsetModule*, int, void>)Addresses.DeleteGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, int> UpdateGearset => (delegate* unmanaged<RaptureGearsetModule*, int, int>)Addresses.UpdateGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, int, int> ReassignGearsetId => (delegate* unmanaged<RaptureGearsetModule*, int, int, int>)Addresses.ReassignGearsetId.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, Utf8String*, bool> RenameGearset => (delegate* unmanaged<RaptureGearsetModule*, int, Utf8String*, bool>)Addresses.RenameGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, byte, void> LinkGlamourPlate => (delegate* unmanaged<RaptureGearsetModule*, int, byte, void>)Addresses.LinkGlamourPlate.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, bool> HasLinkedGlamourPlate => (delegate* unmanaged<RaptureGearsetModule*, int, bool>)Addresses.HasLinkedGlamourPlate.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, int, int> GetClassJobIconForGearset => (delegate* unmanaged<RaptureGearsetModule*, int, int>)Addresses.GetClassJobIconForGearset.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, byte, sbyte> GetBannerIndex => (delegate* unmanaged<RaptureGearsetModule*, byte, sbyte>)Addresses.GetBannerIndex.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, byte, sbyte, void> SetBannerIndex => (delegate* unmanaged<RaptureGearsetModule*, byte, sbyte, void>)Addresses.SetBannerIndex.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, byte, bool> HasLinkedBanner => (delegate* unmanaged<RaptureGearsetModule*, byte, bool>)Addresses.HasLinkedBanner.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, byte, bool> HasLinkedBannerByEnabledIndex => (delegate* unmanaged<RaptureGearsetModule*, byte, bool>)Addresses.HasLinkedBannerByEnabledIndex.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, byte, int> ResolveIdFromEnabledIndex => (delegate* unmanaged<RaptureGearsetModule*, byte, int>)Addresses.ResolveIdFromEnabledIndex.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, uint, int, CStringPointer, void> ShowLogMessage => (delegate* unmanaged<RaptureGearsetModule*, uint, int, CStringPointer, void>)Addresses.ShowLogMessage.Value;

		public unsafe static delegate* unmanaged<RaptureGearsetModule*, InventoryItem*, void*, int, bool> IsItemRegisteredToGearset => (delegate* unmanaged<RaptureGearsetModule*, InventoryItem*, void*, int, bool>)Addresses.IsItemRegisteredToGearset.Value;
	}

	[FieldOffset(72)]
	public unsafe UIModule* UIModulePtr;

	[FieldOffset(80)]
	[FixedSizeArray(false, false, 0)]
	internal FixedSizeArray100<GearsetEntry> _entries;

	[FieldOffset(46340)]
	public int CurrentGearsetIndex;

	[FieldOffset(46808)]
	[FixedSizeArray(false, false, 0)]
	internal FixedSizeArray100<byte> _enabledGearsetIndex2EntryIndex;

	[FieldOffset(46909)]
	public byte NumGearsets;

	public const int StructSize = 46920;

	[FieldOffset(0)]
	public unsafe RaptureGearsetModuleVirtualTable* VirtualTable;

	[FieldOffset(0)]
	public UserFileManager.UserFileEvent UserFileEvent;

	[FieldOffset(8)]
	public ulong CharacterContentId;

	[FieldOffset(16)]
	public nint UserFileManager;

	[FieldOffset(24)]
	public nint TempDataPtr;

	[FieldOffset(32)]
	public uint TempDataBytesWritten;

	[FieldOffset(68)]
	public bool HasChanges;

	[FieldOffset(69)]
	public bool IsSavePending;

	[FieldOffset(70)]
	public bool IsVirtual;

	public unsafe static RaptureGearsetModuleVirtualTable* StaticVirtualTablePointer => (RaptureGearsetModuleVirtualTable*)Addresses.StaticVirtualTable.Value;

	[UnscopedRef]
	public Span<GearsetEntry> Entries => _entries;

	[UnscopedRef]
	public Span<byte> EnabledGearsetIndex2EntryIndex => _enabledGearsetIndex2EntryIndex;

	[UnscopedRef]
	public Span<byte> FileName => UserFileEvent._fileName;

	public unsafe string FileNameString
	{
		get
		{
			return Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)Unsafe.AsPointer(in UserFileEvent._fileName[0])));
		}
		set
		{
			if (Encoding.UTF8.GetByteCount(value) > 11)
			{
				ThrowHelper.ThrowStringSizeTooLarge("FileNameString", 12);
			}
			Encoding.UTF8.GetBytes(value, UserFileEvent._fileName);
			UserFileEvent._fileName[11] = 0;
		}
	}

	public unsafe static RaptureGearsetModule* Instance()
	{
		UIModule* ptr = UIModule.Instance();
		if (ptr != null)
		{
			return ptr->GetRaptureGearsetModule();
		}
		return null;
	}

	[MemberFunction("E8 ?? ?? ?? ?? 4C 8B F0 48 63 CB")]
	public unsafe GearsetEntry* GetGearset(int gearsetId)
	{
		if (MemberFunctionPointers.GetGearset == (delegate* unmanaged<RaptureGearsetModule*, int, GearsetEntry*>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.GetGearset", "E8 ?? ?? ?? ?? 4C 8B F0 48 63 CB");
		}
		return MemberFunctionPointers.GetGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 8B F8 81 FF")]
	public unsafe int FindGearsetIdByName(Utf8String* gearsetName)
	{
		if (MemberFunctionPointers.FindGearsetIdByName == (delegate* unmanaged<RaptureGearsetModule*, Utf8String*, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.FindGearsetIdByName", "E8 ?? ?? ?? ?? 8B F8 81 FF");
		}
		return MemberFunctionPointers.FindGearsetIdByName((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetName);
	}

	[MemberFunction("E9 ?? ?? ?? ?? 80 BB ?? ?? ?? ?? ?? 75 ?? 8B CF")]
	public unsafe bool IsValidGearset(int gearsetId)
	{
		if (MemberFunctionPointers.IsValidGearset == (delegate* unmanaged<RaptureGearsetModule*, int, bool>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.IsValidGearset", "E9 ?? ?? ?? ?? 80 BB ?? ?? ?? ?? ?? 75 ?? 8B CF");
		}
		return MemberFunctionPointers.IsValidGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6 48 8B CB E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6 48 8B CB E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6")]
	public unsafe int EquipGearset(int gearsetId, byte glamourPlateId = 0)
	{
		if (MemberFunctionPointers.EquipGearset == (delegate* unmanaged<RaptureGearsetModule*, int, byte, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.EquipGearset", "E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6 48 8B CB E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6 48 8B CB E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 8B D6");
		}
		return MemberFunctionPointers.EquipGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId, glamourPlateId);
	}

	[MemberFunction("40 55 53 56 57 41 57 48 8D AC 24 ?? ?? ?? ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 85 ?? ?? ?? ?? 4C 63 FA")]
	public unsafe int EquipGearsetInternal(int gearsetId, byte glamourPlateId = 0)
	{
		if (MemberFunctionPointers.EquipGearsetInternal == (delegate* unmanaged<RaptureGearsetModule*, int, byte, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.EquipGearsetInternal", "40 55 53 56 57 41 57 48 8D AC 24 ?? ?? ?? ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 85 ?? ?? ?? ?? 4C 63 FA");
		}
		return MemberFunctionPointers.EquipGearsetInternal((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId, glamourPlateId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 89 84 24 ?? ?? ?? ?? 3D")]
	public unsafe int FirstEmptyGearsetSlot()
	{
		if (MemberFunctionPointers.FirstEmptyGearsetSlot == (delegate* unmanaged<RaptureGearsetModule*, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.FirstEmptyGearsetSlot", "E8 ?? ?? ?? ?? 89 84 24 ?? ?? ?? ?? 3D");
		}
		return MemberFunctionPointers.FirstEmptyGearsetSlot((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MemberFunction("E8 ?? ?? ?? ?? EB 07 8B D5 E8 ?? ?? ?? ?? 8B E8")]
	public unsafe int CreateGearset()
	{
		if (MemberFunctionPointers.CreateGearset == (delegate* unmanaged<RaptureGearsetModule*, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.CreateGearset", "E8 ?? ?? ?? ?? EB 07 8B D5 E8 ?? ?? ?? ?? 8B E8");
		}
		return MemberFunctionPointers.CreateGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MemberFunction("48 89 74 24 ?? 57 48 83 EC ?? 48 8B F9 48 63 F2 48 8D 0D")]
	public unsafe int CreateGearsetInternal(int gearsetId)
	{
		if (MemberFunctionPointers.CreateGearsetInternal == (delegate* unmanaged<RaptureGearsetModule*, int, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.CreateGearsetInternal", "48 89 74 24 ?? 57 48 83 EC ?? 48 8B F9 48 63 F2 48 8D 0D");
		}
		return MemberFunctionPointers.CreateGearsetInternal((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 80 BE ?? ?? ?? ?? ?? 74 ?? 48 8B 16")]
	public unsafe void DeleteGearset(int gearsetId)
	{
		if (MemberFunctionPointers.DeleteGearset == (delegate* unmanaged<RaptureGearsetModule*, int, void>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.DeleteGearset", "E8 ?? ?? ?? ?? 80 BE ?? ?? ?? ?? ?? 74 ?? 48 8B 16");
		}
		MemberFunctionPointers.DeleteGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("48 89 6C 24 ?? 57 48 83 EC 20 48 8B F9 48 63 EA")]
	public unsafe int UpdateGearset(int gearsetId)
	{
		if (MemberFunctionPointers.UpdateGearset == (delegate* unmanaged<RaptureGearsetModule*, int, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.UpdateGearset", "48 89 6C 24 ?? 57 48 83 EC 20 48 8B F9 48 63 EA");
		}
		return MemberFunctionPointers.UpdateGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 8B E8 83 F8 FE 0F 8E ?? ?? ?? ?? 80 BF")]
	public unsafe int ReassignGearsetId(int newGearsetId, int gearsetId)
	{
		if (MemberFunctionPointers.ReassignGearsetId == (delegate* unmanaged<RaptureGearsetModule*, int, int, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.ReassignGearsetId", "E8 ?? ?? ?? ?? 8B E8 83 F8 FE 0F 8E ?? ?? ?? ?? 80 BF");
		}
		return MemberFunctionPointers.ReassignGearsetId((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), newGearsetId, gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 48 8D 8C 24 ?? ?? ?? ?? 0F B6 F8 E8 ?? ?? ?? ?? 40 84 FF")]
	public unsafe bool RenameGearset(int gearsetId, Utf8String* newGearsetName)
	{
		if (MemberFunctionPointers.RenameGearset == (delegate* unmanaged<RaptureGearsetModule*, int, Utf8String*, bool>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.RenameGearset", "E8 ?? ?? ?? ?? 48 8D 8C 24 ?? ?? ?? ?? 0F B6 F8 E8 ?? ?? ?? ?? 40 84 FF");
		}
		return MemberFunctionPointers.RenameGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId, newGearsetName);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 48 8B 03 48 8B CB FF 50 ?? 41 C6 44 24")]
	public unsafe void LinkGlamourPlate(int gearsetId, byte glamourPlateId)
	{
		if (MemberFunctionPointers.LinkGlamourPlate == (delegate* unmanaged<RaptureGearsetModule*, int, byte, void>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.LinkGlamourPlate", "E8 ?? ?? ?? ?? 48 8B 03 48 8B CB FF 50 ?? 41 C6 44 24");
		}
		MemberFunctionPointers.LinkGlamourPlate((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId, glamourPlateId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 84 C0 75 0E 8B D3")]
	public unsafe bool HasLinkedGlamourPlate(int gearsetId)
	{
		if (MemberFunctionPointers.HasLinkedGlamourPlate == (delegate* unmanaged<RaptureGearsetModule*, int, bool>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.HasLinkedGlamourPlate", "E8 ?? ?? ?? ?? 84 C0 75 0E 8B D3");
		}
		return MemberFunctionPointers.HasLinkedGlamourPlate((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("45 33 C0 83 FA 64")]
	public unsafe int GetClassJobIconForGearset(int gearsetId)
	{
		if (MemberFunctionPointers.GetClassJobIconForGearset == (delegate* unmanaged<RaptureGearsetModule*, int, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.GetClassJobIconForGearset", "45 33 C0 83 FA 64");
		}
		return MemberFunctionPointers.GetClassJobIconForGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 49 8B 4E 08 0F B6 D8")]
	public unsafe sbyte GetBannerIndex(byte gearsetId)
	{
		if (MemberFunctionPointers.GetBannerIndex == (delegate* unmanaged<RaptureGearsetModule*, byte, sbyte>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.GetBannerIndex", "E8 ?? ?? ?? ?? 49 8B 4E 08 0F B6 D8");
		}
		return MemberFunctionPointers.GetBannerIndex((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? EB 62 41 0F B6 D7")]
	public unsafe void SetBannerIndex(byte gearsetId, sbyte bannerIndex)
	{
		if (MemberFunctionPointers.SetBannerIndex == (delegate* unmanaged<RaptureGearsetModule*, byte, sbyte, void>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.SetBannerIndex", "E8 ?? ?? ?? ?? EB 62 41 0F B6 D7");
		}
		MemberFunctionPointers.SetBannerIndex((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId, bannerIndex);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 84 C0 74 68 48 8B 4F 48")]
	public unsafe bool HasLinkedBanner(byte gearsetId)
	{
		if (MemberFunctionPointers.HasLinkedBanner == (delegate* unmanaged<RaptureGearsetModule*, byte, bool>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.HasLinkedBanner", "E8 ?? ?? ?? ?? 84 C0 74 68 48 8B 4F 48");
		}
		return MemberFunctionPointers.HasLinkedBanner((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), gearsetId);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 84 C0 74 4F 0F B6 D3")]
	public unsafe bool HasLinkedBannerByEnabledIndex(byte enabledGearsetIndex)
	{
		if (MemberFunctionPointers.HasLinkedBannerByEnabledIndex == (delegate* unmanaged<RaptureGearsetModule*, byte, bool>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.HasLinkedBannerByEnabledIndex", "E8 ?? ?? ?? ?? 84 C0 74 4F 0F B6 D3");
		}
		return MemberFunctionPointers.HasLinkedBannerByEnabledIndex((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), enabledGearsetIndex);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 33 C9 83 F8 64")]
	public unsafe int ResolveIdFromEnabledIndex(byte enabledGearsetIndex)
	{
		if (MemberFunctionPointers.ResolveIdFromEnabledIndex == (delegate* unmanaged<RaptureGearsetModule*, byte, int>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.ResolveIdFromEnabledIndex", "E8 ?? ?? ?? ?? 33 C9 83 F8 64");
		}
		return MemberFunctionPointers.ResolveIdFromEnabledIndex((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), enabledGearsetIndex);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 48 8D 8C 24 ?? ?? ?? ?? B3")]
	[GenerateStringOverloads]
	public unsafe void ShowLogMessage(uint logMessageId, int gearsetId, CStringPointer gearsetName)
	{
		if (MemberFunctionPointers.ShowLogMessage == (delegate* unmanaged<RaptureGearsetModule*, uint, int, CStringPointer, void>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.ShowLogMessage", "E8 ?? ?? ?? ?? 48 8D 8C 24 ?? ?? ?? ?? B3");
		}
		MemberFunctionPointers.ShowLogMessage((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), logMessageId, gearsetId, gearsetName);
	}

	[MemberFunction("E8 ?? ?? ?? ?? 0F B6 4C 24 ?? 84 C0 4C 8B 5E 28")]
	public unsafe bool IsItemRegisteredToGearset(InventoryItem* item, [CExporterExcel("Item")] void* itemRow = null, int equipSlotIndex = 14)
	{
		if (MemberFunctionPointers.IsItemRegisteredToGearset == (delegate* unmanaged<RaptureGearsetModule*, InventoryItem*, void*, int, bool>)null)
		{
			ThrowHelper.ThrowNullAddress("RaptureGearsetModule.IsItemRegisteredToGearset", "E8 ?? ?? ?? ?? 0F B6 4C 24 ?? 84 C0 4C 8B 5E 28");
		}
		return MemberFunctionPointers.IsItemRegisteredToGearset((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), item, itemRow, equipSlotIndex);
	}

	[SkipLocalsInit]
	public unsafe void ShowLogMessage(uint logMessageId, int gearsetId, string gearsetName)
	{
		int byteCount = Encoding.UTF8.GetByteCount(gearsetName);
		Span<byte> span = ((byteCount > 511) ? ((Span<byte>)new byte[byteCount + 1]) : stackalloc byte[512]);
		Span<byte> bytes = span;
		Encoding.UTF8.GetBytes(gearsetName, bytes);
		bytes[byteCount] = 0;
		fixed (byte* ptr = bytes)
		{
			ShowLogMessage(logMessageId, gearsetId, ptr);
		}
	}

	public unsafe void ShowLogMessage(uint logMessageId, int gearsetId, ReadOnlySpan<byte> gearsetName)
	{
		byte b = 0;
		fixed (byte* ptr = gearsetName)
		{
			ShowLogMessage(logMessageId, gearsetId, (ptr == null) ? (&b) : ptr);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool ReadFile(bool decrypt, byte* ptr, ushort version, uint length)
	{
		return VirtualTable->ReadFile((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), decrypt, ptr, version, length);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe uint WriteFile(byte* ptr, uint length)
	{
		return VirtualTable->WriteFile((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), ptr, length);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe uint GetFileSize()
	{
		return VirtualTable->GetFileSize((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe uint GetDataSize()
	{
		return VirtualTable->GetDataSize((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe ushort GetFileVersion()
	{
		return VirtualTable->GetFileVersion((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe ushort GetFileType()
	{
		return VirtualTable->GetFileType((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool GetHasChanges()
	{
		return VirtualTable->GetHasChanges((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool GetIsSavePending()
	{
		return VirtualTable->GetIsSavePending((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetCharacterContentId(ulong contentId)
	{
		VirtualTable->SetCharacterContentId((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), contentId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SaveFile(bool force)
	{
		VirtualTable->SaveFile((RaptureGearsetModule*)Unsafe.AsPointer<RaptureGearsetModule>(this), force);
	}
}
