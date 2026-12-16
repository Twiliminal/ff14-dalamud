using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using FFXIVClientStructs.Attributes;
using FFXIVClientStructs.FFXIV.Common.Math;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.Interop;
using FFXIVClientStructs.STD;
using InteropGenerator.Runtime;
using InteropGenerator.Runtime.Attributes;

namespace FFXIVClientStructs.FFXIV.Client.UI;

[StructLayout(LayoutKind.Explicit, Size = 744)]
[Addon(new string[] { "SelectYesno" })]
[GenerateInterop(false)]
[Inherits<AtkUnitBase>(0)]
public struct AddonSelectYesno
{
	[StructLayout(LayoutKind.Explicit, Size = 208)]
	public struct StandardAtkValues
	{
		[FieldOffset(0)]
		public AtkValue PromptText;

		[FieldOffset(16)]
		public AtkValue Button1Text;

		[FieldOffset(32)]
		public AtkValue Button2Text;

		[FieldOffset(48)]
		public AtkValue Button3Text;
	}

	[StructLayout(LayoutKind.Explicit, Size = 256)]
	public struct CollectibleAtkValues
	{
		[FieldOffset(0)]
		public AtkValue PromptText;

		[FieldOffset(16)]
		public AtkValue Button1Text;

		[FieldOffset(32)]
		public AtkValue Button2Text;

		[FieldOffset(208)]
		public AtkValue IconId;

		[FieldOffset(224)]
		public AtkValue ItemId;

		[FieldOffset(240)]
		public AtkValue ItemName;
	}

	[StructLayout(LayoutKind.Explicit)]
	public struct AddonSelectYesnoVirtualTable
	{
		[FieldOffset(0)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, byte, AtkEventListener*> Dtor;

		[FieldOffset(8)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, AtkEventType, int, AtkEvent*, AtkEventData*, void> ReceiveGlobalEvent;

		[FieldOffset(16)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, AtkEventType, int, AtkEvent*, AtkEventData*, void> ReceiveEvent;

		[FieldOffset(24)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, uint, bool> Open;

		[FieldOffset(32)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool, bool> Close;

		[FieldOffset(40)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool, uint, void> Show;

		[FieldOffset(48)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool, bool, uint, void> Hide;

		[FieldOffset(56)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, short, short, void> SetPosition;

		[FieldOffset(64)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, short, void> SetX;

		[FieldOffset(72)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, short, void> SetY;

		[FieldOffset(80)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, short> GetX;

		[FieldOffset(88)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, short> GetY;

		[FieldOffset(96)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, short*, short*, void> GetPosition;

		[FieldOffset(104)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, byte, void> SetAlpha;

		[FieldOffset(112)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, float, bool, void> SetScale;

		[FieldOffset(120)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, ushort*, ushort*, bool, void> GetSize;

		[FieldOffset(128)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> Hide2;

		[FieldOffset(136)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, sbyte> SetScaleToHudLayoutScale;

		[FieldOffset(144)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, AtkCollisionNode*, bool> ShouldCollideWithWindow;

		[FieldOffset(160)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> OnMove;

		[FieldOffset(176)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool> HandleCursorTypeChange;

		[FieldOffset(184)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool> ShouldIgnoreInputs;

		[FieldOffset(192)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, AtkResNode*> GetRootNode;

		[FieldOffset(216)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, Bounds*, void> GetWindowBounds;

		[FieldOffset(240)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, Bounds*, void> GetRootBounds;

		[FieldOffset(248)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, uint, bool> SetDepthLayer;

		[FieldOffset(256)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool> ShouldAllowCursorFocus;

		[FieldOffset(280)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, AtkUnitBase*> GetUnitBaseForFocus;

		[FieldOffset(296)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> Focus;

		[FieldOffset(328)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> Initialize;

		[FieldOffset(336)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> Finalizer;

		[FieldOffset(344)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, float, void> Update;

		[FieldOffset(352)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> Draw;

		[FieldOffset(368)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool> LoadUldResourceHandle;

		[FieldOffset(376)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, short, short, bool> CheckWindowCollisionAtCoords;

		[FieldOffset(392)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, uint, AtkValue*, void> OnSetup;

		[FieldOffset(408)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, uint, AtkValue*, bool> OnRefresh;

		[FieldOffset(416)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, NumberArrayData**, StringArrayData**, void> OnRequestedUpdate;

		[FieldOffset(432)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> FireCloseCallback;

		[FieldOffset(448)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, float, float, void> SetSizeFromConfig;

		[FieldOffset(456)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, AtkEventData.AtkInputData*, bool> HandleCustomInput;

		[FieldOffset(472)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool, void> OnFocusChange;

		[FieldOffset(480)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, int, int, void> OnScreenSizeChange;

		[FieldOffset(488)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool, void> OnConfigLoaded;

		[FieldOffset(496)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> OnMouseOver;

		[FieldOffset(504)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, void> OnMouseOut;

		[FieldOffset(528)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, bool> IsFullyLoaded;

		[FieldOffset(536)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, int, void> PlaySoundEffect;

		[FieldOffset(552)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, int, bool, bool> HandleDPadInput;

		[FieldOffset(568)]
		public unsafe delegate* unmanaged<AddonSelectYesno*, int, bool, bool> HandleBackButtonInput;
	}

	public static class Delegates
	{
		public unsafe delegate AtkEventListener* Dtor(AddonSelectYesno* thisPtr, byte freeFlags);

		public unsafe delegate void ReceiveGlobalEvent(AddonSelectYesno* thisPtr, AtkEventType eventType, int eventParam, AtkEvent* atkEvent, AtkEventData* atkEventData);

		public unsafe delegate void ReceiveEvent(AddonSelectYesno* thisPtr, AtkEventType eventType, int eventParam, AtkEvent* atkEvent, AtkEventData* atkEventData);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool Open(AddonSelectYesno* thisPtr, uint depthLayer);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool Close(AddonSelectYesno* thisPtr, bool fireCallback);

		public unsafe delegate void Show(AddonSelectYesno* thisPtr, bool disableShowTransition, uint unsetShowHideFlags);

		public unsafe delegate void Hide(AddonSelectYesno* thisPtr, bool disableHideTransition, bool callCloseCallback, uint setShowHideFlags);

		public unsafe delegate void SetPosition(AddonSelectYesno* thisPtr, short x, short y);

		public unsafe delegate void SetX(AddonSelectYesno* thisPtr, short value);

		public unsafe delegate void SetY(AddonSelectYesno* thisPtr, short value);

		public unsafe delegate short GetX(AddonSelectYesno* thisPtr);

		public unsafe delegate short GetY(AddonSelectYesno* thisPtr);

		public unsafe delegate void GetPosition(AddonSelectYesno* thisPtr, short* outX, short* outY);

		public unsafe delegate void SetAlpha(AddonSelectYesno* thisPtr, byte alpha);

		public unsafe delegate void SetScale(AddonSelectYesno* thisPtr, float scale, bool a3);

		public unsafe delegate void GetSize(AddonSelectYesno* thisPtr, ushort* outWidth, ushort* outHeight, bool scaled);

		public unsafe delegate void Hide2(AddonSelectYesno* thisPtr);

		public unsafe delegate sbyte SetScaleToHudLayoutScale(AddonSelectYesno* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool ShouldCollideWithWindow(AddonSelectYesno* thisPtr, AtkCollisionNode* collisionNode);

		public unsafe delegate void OnMove(AddonSelectYesno* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool HandleCursorTypeChange(AddonSelectYesno* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool ShouldIgnoreInputs(AddonSelectYesno* thisPtr);

		public unsafe delegate AtkResNode* GetRootNode(AddonSelectYesno* thisPtr);

		public unsafe delegate void GetWindowBounds(AddonSelectYesno* thisPtr, Bounds* outBounds);

		public unsafe delegate void GetRootBounds(AddonSelectYesno* thisPtr, Bounds* outBounds);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool SetDepthLayer(AddonSelectYesno* thisPtr, uint depthLayerIndex);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool ShouldAllowCursorFocus(AddonSelectYesno* thisPtr);

		public unsafe delegate AtkUnitBase* GetUnitBaseForFocus(AddonSelectYesno* thisPtr);

		public unsafe delegate void Focus(AddonSelectYesno* thisPtr);

		public unsafe delegate void Initialize(AddonSelectYesno* thisPtr);

		public unsafe delegate void Finalizer(AddonSelectYesno* thisPtr);

		public unsafe delegate void Update(AddonSelectYesno* thisPtr, float delta);

		public unsafe delegate void Draw(AddonSelectYesno* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool LoadUldResourceHandle(AddonSelectYesno* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool CheckWindowCollisionAtCoords(AddonSelectYesno* thisPtr, short x, short y);

		public unsafe delegate void OnSetup(AddonSelectYesno* thisPtr, uint valueCount, AtkValue* values);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool OnRefresh(AddonSelectYesno* thisPtr, uint valueCount, AtkValue* values);

		public unsafe delegate void OnRequestedUpdate(AddonSelectYesno* thisPtr, NumberArrayData** numberArrayData, StringArrayData** stringArrayData);

		public unsafe delegate void FireCloseCallback(AddonSelectYesno* thisPtr);

		public unsafe delegate void SetSizeFromConfig(AddonSelectYesno* thisPtr, float width, float height);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool HandleCustomInput(AddonSelectYesno* thisPtr, AtkEventData.AtkInputData* inputData);

		public unsafe delegate void OnFocusChange(AddonSelectYesno* thisPtr, bool isFocused);

		public unsafe delegate void OnScreenSizeChange(AddonSelectYesno* thisPtr, int width, int height);

		public unsafe delegate void OnConfigLoaded(AddonSelectYesno* thisPtr, bool isInitialLoad);

		public unsafe delegate void OnMouseOver(AddonSelectYesno* thisPtr);

		public unsafe delegate void OnMouseOut(AddonSelectYesno* thisPtr);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool IsFullyLoaded(AddonSelectYesno* thisPtr);

		public unsafe delegate void PlaySoundEffect(AddonSelectYesno* thisPtr, int soundEffectId);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool HandleDPadInput(AddonSelectYesno* thisPtr, int inputId, bool a3);

		[return: MarshalAs(UnmanagedType.U1)]
		public unsafe delegate bool HandleBackButtonInput(AddonSelectYesno* thisPtr, int inputId, bool a3);
	}

	[FieldOffset(568)]
	public unsafe AtkTextNode* PromptText;

	[FieldOffset(576)]
	public unsafe AtkComponentButton* YesButton;

	[FieldOffset(584)]
	public unsafe AtkComponentButton* NoButton;

	[FieldOffset(592)]
	public unsafe AtkComponentButton* AtkComponentButton238;

	[FieldOffset(600)]
	public unsafe AtkResNode* AtkResNode240;

	[FieldOffset(608)]
	public unsafe AtkResNode* AtkResNode248;

	[FieldOffset(624)]
	public unsafe AtkResNode* AtkResNode258;

	[FieldOffset(632)]
	public unsafe AtkComponentButton* AtkComponentButton260;

	[FieldOffset(640)]
	public unsafe AtkComponentButton* AtkComponentButton268;

	[FieldOffset(648)]
	public unsafe AtkComponentButton* AtkComponentButton270;

	[FieldOffset(656)]
	public unsafe AtkComponentHoldButton* AtkComponentHoldButton278;

	[FieldOffset(664)]
	public unsafe AtkComponentHoldButton* AtkComponentHoldButton280;

	[FieldOffset(672)]
	public unsafe AtkComponentHoldButton* AtkComponentHoldButton288;

	[FieldOffset(680)]
	public unsafe AtkComponentCheckBox* ConfirmCheckBox;

	[FieldOffset(688)]
	public unsafe AtkTextNode* AtkTextNode298;

	[FieldOffset(696)]
	public unsafe AtkComponentBase* AtkComponentBase2A0;

	[FieldOffset(0)]
	public AtkUnitBase AtkUnitBase;

	[FieldOffset(40)]
	public AtkUldManager UldManager;

	[FieldOffset(184)]
	public AtkWidgetAlignment WidgetAlignment;

	[FieldOffset(200)]
	public unsafe AtkResNode* RootNode;

	[FieldOffset(208)]
	public unsafe AtkCollisionNode* WindowCollisionNode;

	[FieldOffset(216)]
	public unsafe AtkCollisionNode* WindowHeaderCollisionNode;

	[FieldOffset(240)]
	public unsafe AtkResNode* CursorTarget;

	[FieldOffset(248)]
	public unsafe AtkResNode* FocusNode;

	[FieldOffset(256)]
	public unsafe AtkResNode* ComponentFocusNode;

	[FieldOffset(280)]
	public unsafe AtkComponentNode* CurrentDropDownOwnerNode;

	[FieldOffset(288)]
	public unsafe AtkComponentNode* WindowNode;

	[FieldOffset(296)]
	public AtkSimpleTween RootNodeTween;

	[FieldOffset(376)]
	public unsafe AtkValue* AtkValues;

	[FieldOffset(384)]
	public StdVector<CStringPointer> CachedAtkValueStrings;

	[FieldOffset(408)]
	public uint Flags198;

	[FieldOffset(416)]
	public byte Flags1A0;

	[FieldOffset(417)]
	public byte Flags1A1;

	[FieldOffset(418)]
	public byte Flags1A2;

	[FieldOffset(419)]
	public byte Flags1A3;

	[FieldOffset(420)]
	public byte Flags1A4;

	[FieldOffset(421)]
	public byte Flags1A5;

	[FieldOffset(424)]
	public int Param;

	[FieldOffset(428)]
	public uint ShowTransitionDuration;

	[FieldOffset(432)]
	public uint HideTransitionDuration;

	[FieldOffset(436)]
	public uint Flags1B4;

	[FieldOffset(441)]
	public byte NumBlockingAddons;

	[FieldOffset(442)]
	public byte UiFlagsHideCount;

	[FieldOffset(444)]
	public float ShowTransitionScale;

	[FieldOffset(448)]
	public float HideTransitionScale;

	[FieldOffset(452)]
	public float Scale;

	[FieldOffset(456)]
	public uint Flags1C8;

	[FieldOffset(460)]
	public byte ScdResourceIndex;

	[FieldOffset(461)]
	public byte HUDScaleTableIndex;

	[FieldOffset(462)]
	public ushort VisibilityFlags;

	[FieldOffset(464)]
	public ushort DrawOrderIndex;

	[FieldOffset(466)]
	public sbyte HudAnchoringInfoIndex;

	[FieldOffset(468)]
	public short X;

	[FieldOffset(470)]
	public short Y;

	[FieldOffset(472)]
	public short ShowTransitionOffsetX;

	[FieldOffset(474)]
	public short ShowTransitionOffsetY;

	[FieldOffset(476)]
	public short HideTransitionOffsetX;

	[FieldOffset(478)]
	public short HideTransitionOffsetY;

	[FieldOffset(480)]
	public short ShowSoundEffectId;

	[FieldOffset(482)]
	public ushort AtkValuesCount;

	[FieldOffset(484)]
	public ushort Id;

	[FieldOffset(486)]
	public ushort ParentId;

	[FieldOffset(488)]
	public ushort HostId;

	[FieldOffset(490)]
	public ushort BlockedParentId;

	[FieldOffset(492)]
	public byte CursorNavigationOwnIndex;

	[FieldOffset(493)]
	public byte Alpha;

	[FieldOffset(494)]
	public byte ShowHideFlags;

	[FieldOffset(496)]
	public unsafe AtkResNode** CollisionNodeList;

	[FieldOffset(504)]
	public uint CollisionNodeListCount;

	[FieldOffset(0)]
	public unsafe AddonSelectYesnoVirtualTable* VirtualTable;

	public unsafe StandardAtkValues* StandardTypedAtkValues => (StandardAtkValues*)AtkValues;

	public unsafe bool CollectibleAtkValuesAvailable
	{
		get
		{
			if (AtkValuesCount > 15)
			{
				return AtkValues[12].Int > 0;
			}
			return false;
		}
	}

	public unsafe CollectibleAtkValues* CollectibleTypedAtkValues => (CollectibleAtkValues*)AtkValues;

	public bool IsReady => AtkUnitBase.IsReady;

	public bool ShouldFireCallbackAndHideOrClose
	{
		get
		{
			return AtkUnitBase.ShouldFireCallbackAndHideOrClose;
		}
		set
		{
			AtkUnitBase.ShouldFireCallbackAndHideOrClose = value;
		}
	}

	public bool DisableAddonConfig
	{
		get
		{
			return AtkUnitBase.DisableAddonConfig;
		}
		set
		{
			AtkUnitBase.DisableAddonConfig = value;
		}
	}

	public bool EnableTextNodePopulation
	{
		get
		{
			return AtkUnitBase.EnableTextNodePopulation;
		}
		set
		{
			AtkUnitBase.EnableTextNodePopulation = value;
		}
	}

	public bool EnableCollisionClipping
	{
		get
		{
			return AtkUnitBase.EnableCollisionClipping;
		}
		set
		{
			AtkUnitBase.EnableCollisionClipping = value;
		}
	}

	public bool EnableFilter
	{
		get
		{
			return AtkUnitBase.EnableFilter;
		}
		set
		{
			AtkUnitBase.EnableFilter = value;
		}
	}

	public bool DisableUserScaling
	{
		get
		{
			return AtkUnitBase.DisableUserScaling;
		}
		set
		{
			AtkUnitBase.DisableUserScaling = value;
		}
	}

	public bool IgnoreUIDisplayMode
	{
		get
		{
			return AtkUnitBase.IgnoreUIDisplayMode;
		}
		set
		{
			AtkUnitBase.IgnoreUIDisplayMode = value;
		}
	}

	public bool DisableCloseOnLoadScreen
	{
		get
		{
			return AtkUnitBase.DisableCloseOnLoadScreen;
		}
		set
		{
			AtkUnitBase.DisableCloseOnLoadScreen = value;
		}
	}

	public uint DepthLayer
	{
		get
		{
			return AtkUnitBase.DepthLayer;
		}
		set
		{
			AtkUnitBase.DepthLayer = value;
		}
	}

	public bool IsVisible
	{
		get
		{
			return AtkUnitBase.IsVisible;
		}
		set
		{
			AtkUnitBase.IsVisible = value;
		}
	}

	public Span<AtkValue> AtkValuesSpan => AtkUnitBase.AtkValuesSpan;

	public AtkUnitBaseVisibilityState VisibilityState
	{
		get
		{
			return AtkUnitBase.VisibilityState;
		}
		set
		{
			AtkUnitBase.VisibilityState = value;
		}
	}

	public AtkUnitBaseVisibilityState AppliedVisibilityState
	{
		get
		{
			return AtkUnitBase.AppliedVisibilityState;
		}
		set
		{
			AtkUnitBase.AppliedVisibilityState = value;
		}
	}

	public AtkUnitBaseLoadState LoadState
	{
		get
		{
			return AtkUnitBase.LoadState;
		}
		set
		{
			AtkUnitBase.LoadState = value;
		}
	}

	public bool DisableFocusability
	{
		get
		{
			return AtkUnitBase.DisableFocusability;
		}
		set
		{
			AtkUnitBase.DisableFocusability = value;
		}
	}

	public bool DisableFocusOnShow
	{
		get
		{
			return AtkUnitBase.DisableFocusOnShow;
		}
		set
		{
			AtkUnitBase.DisableFocusOnShow = value;
		}
	}

	public bool WasLoadUldByNameCalled
	{
		get
		{
			return AtkUnitBase.WasLoadUldByNameCalled;
		}
		set
		{
			AtkUnitBase.WasLoadUldByNameCalled = value;
		}
	}

	public bool DisableHideTransition
	{
		get
		{
			return AtkUnitBase.DisableHideTransition;
		}
		set
		{
			AtkUnitBase.DisableHideTransition = value;
		}
	}

	public bool DisableShowHideSoundEffects
	{
		get
		{
			return AtkUnitBase.DisableShowHideSoundEffects;
		}
		set
		{
			AtkUnitBase.DisableShowHideSoundEffects = value;
		}
	}

	public bool EnableTitleBarContextMenu
	{
		get
		{
			return AtkUnitBase.EnableTitleBarContextMenu;
		}
		set
		{
			AtkUnitBase.EnableTitleBarContextMenu = value;
		}
	}

	public bool DisableShowOnOpen
	{
		get
		{
			return AtkUnitBase.DisableShowOnOpen;
		}
		set
		{
			AtkUnitBase.DisableShowOnOpen = value;
		}
	}

	public UiFlags UiFlags
	{
		get
		{
			return AtkUnitBase.UiFlags;
		}
		set
		{
			AtkUnitBase.UiFlags = value;
		}
	}

	public bool DisableUnfocusedCloseOnEsc
	{
		get
		{
			return AtkUnitBase.DisableUnfocusedCloseOnEsc;
		}
		set
		{
			AtkUnitBase.DisableUnfocusedCloseOnEsc = value;
		}
	}

	public bool IsScalingWithGlobalUIScale
	{
		get
		{
			return AtkUnitBase.IsScalingWithGlobalUIScale;
		}
		set
		{
			AtkUnitBase.IsScalingWithGlobalUIScale = value;
		}
	}

	[UnscopedRef]
	public Span<byte> Name => AtkUnitBase._name;

	public unsafe string NameString
	{
		get
		{
			return Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)Unsafe.AsPointer(in AtkUnitBase._name[0])));
		}
		set
		{
			if (Encoding.UTF8.GetByteCount(value) > 31)
			{
				ThrowHelper.ThrowStringSizeTooLarge("NameString", 32);
			}
			Encoding.UTF8.GetBytes(value, AtkUnitBase._name);
			AtkUnitBase._name[31] = 0;
		}
	}

	[UnscopedRef]
	public Span<Pointer<AtkResNode>> AdditionalMoveableNodes => AtkUnitBase._additionalMoveableNodes;

	[UnscopedRef]
	public Span<Pointer<AtkResNode>> AdditionalFocusableNodes => AtkUnitBase._additionalFocusableNodes;

	[UnscopedRef]
	public Span<OperationGuide> OperationGuides => AtkUnitBase._operationGuides;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float GetGlobalUIScale()
	{
		return AtkUnitBase.GetGlobalUIScale();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Destructor()
	{
		AtkUnitBase.Destructor();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public float GetScale()
	{
		return AtkUnitBase.GetScale();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetSize(ushort width, ushort height)
	{
		AtkUnitBase.SetSize(width, height);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public float GetScaledWidth(bool scaled)
	{
		return AtkUnitBase.GetScaledWidth(scaled);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public float GetScaledHeight(bool scaled)
	{
		return AtkUnitBase.GetScaledHeight(scaled);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkResNode* GetNodeById(uint nodeId)
	{
		return AtkUnitBase.GetNodeById(nodeId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkTextNode* GetTextNodeById(uint nodeId)
	{
		return AtkUnitBase.GetTextNodeById(nodeId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkImageNode* GetImageNodeById(uint nodeId)
	{
		return AtkUnitBase.GetImageNodeById(nodeId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkComponentButton* GetComponentButtonById(uint nodeId)
	{
		return AtkUnitBase.GetComponentButtonById(nodeId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkComponentList* GetComponentListById(uint nodeId)
	{
		return AtkUnitBase.GetComponentListById(nodeId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkComponentBase* GetComponentByNodeId(uint nodeId)
	{
		return AtkUnitBase.GetComponentByNodeId(nodeId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool FireCallbackInt(int callbackValue)
	{
		return AtkUnitBase.FireCallbackInt(callbackValue);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool FireCallback(uint valueCount, AtkValue* values, bool close = false)
	{
		return AtkUnitBase.FireCallback(valueCount, values, close);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkValue* FireCallbackWithResult(AtkValue* returnValue, uint valueCount, AtkValue* values)
	{
		return AtkUnitBase.FireCallbackWithResult(returnValue, valueCount, values);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void UpdateCollisionNodeList(bool clearFocus)
	{
		AtkUnitBase.UpdateCollisionNodeList(clearFocus);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool SetFocusNode(AtkResNode* node, bool setCursorFocusNode = false, uint focusParam = 0u)
	{
		return AtkUnitBase.SetFocusNode(node, setCursorFocusNode, focusParam);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetComponentFocusNode(AtkComponentBase* component)
	{
		AtkUnitBase.SetComponentFocusNode(component);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SubscribeAtkArrayData(byte arrayType, byte arrayIndex)
	{
		AtkUnitBase.SubscribeAtkArrayData(arrayType, arrayIndex);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void UnsubscribeAtkArrayData(byte arrayType, byte arrayIndex, bool clean = false)
	{
		AtkUnitBase.UnsubscribeAtkArrayData(arrayType, arrayIndex, clean);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool LoadUldByName(CStringPointer name, byte a3 = 0, uint a4 = 6u)
	{
		return AtkUnitBase.LoadUldByName(name, a3, a4);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetOpenTransition(float duration, short offsetX, short offsetY, float scale)
	{
		AtkUnitBase.SetOpenTransition(duration, offsetX, offsetY, scale);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetCloseTransition(float duration, short offsetX, short offsetY, float scale)
	{
		AtkUnitBase.SetCloseTransition(duration, offsetX, offsetY, scale);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool SetAtkValues(uint valueCount, AtkValue* values)
	{
		return AtkUnitBase.SetAtkValues(valueCount, values);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool MoveDelta(short* xDelta, short* yDelta)
	{
		return AtkUnitBase.MoveDelta(xDelta, yDelta);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool ContainsNode(AtkResNode* node)
	{
		return AtkUnitBase.ContainsNode(node);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool SetOperationGuide(OperationGuide* operationGuide)
	{
		return AtkUnitBase.SetOperationGuide(operationGuide);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool SetOperationGuideEx(uint addonTransientId, OperationGuidePoint relativePoint, int index, OperationGuidePoint point, short offsetX, short offsetY)
	{
		return AtkUnitBase.SetOperationGuideEx(addonTransientId, relativePoint, index, point, offsetX, offsetY);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool ClearOperationGuide(int index)
	{
		return AtkUnitBase.ClearOperationGuide(index);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool LoadAddonConfig(short* outWidth, short* outHeight, CStringPointer name, bool isInitialLoad)
	{
		return AtkUnitBase.LoadAddonConfig(outWidth, outHeight, name, isInitialLoad);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SaveAddonConfig(CStringPointer name, bool a2, bool a3)
	{
		AtkUnitBase.SaveAddonConfig(name, a2, a3);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkEvent* RegisterEvent(AtkEventType eventType, uint param, AtkEventListener* listener, AtkResNode* node)
	{
		return AtkUnitBase.RegisterEvent(eventType, param, listener, node);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool UnregisterEvent(AtkEventType eventType, uint param, AtkEventListener* listener)
	{
		return AtkUnitBase.UnregisterEvent(eventType, param, listener);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool UpdateAppliedVisibilityState()
	{
		return AtkUnitBase.UpdateAppliedVisibilityState();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkEventListener* Dtor(byte freeFlags)
	{
		return VirtualTable->Dtor((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), freeFlags);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void ReceiveGlobalEvent(AtkEventType eventType, int eventParam, AtkEvent* atkEvent, AtkEventData* atkEventData = null)
	{
		VirtualTable->ReceiveGlobalEvent((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), eventType, eventParam, atkEvent, atkEventData);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void ReceiveEvent(AtkEventType eventType, int eventParam, AtkEvent* atkEvent, AtkEventData* atkEventData = null)
	{
		VirtualTable->ReceiveEvent((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), eventType, eventParam, atkEvent, atkEventData);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool Open(uint depthLayer)
	{
		return VirtualTable->Open((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), depthLayer);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool Close(bool fireCallback)
	{
		return VirtualTable->Close((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), fireCallback);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Show(bool disableShowTransition, uint unsetShowHideFlags)
	{
		VirtualTable->Show((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), disableShowTransition, unsetShowHideFlags);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Hide(bool disableHideTransition, bool callCloseCallback, uint setShowHideFlags)
	{
		VirtualTable->Hide((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), disableHideTransition, callCloseCallback, setShowHideFlags);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetPosition(short x, short y)
	{
		VirtualTable->SetPosition((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), x, y);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetX(short value)
	{
		VirtualTable->SetX((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), value);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetY(short value)
	{
		VirtualTable->SetY((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), value);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe short GetX()
	{
		return VirtualTable->GetX((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe short GetY()
	{
		return VirtualTable->GetY((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void GetPosition(short* outX, short* outY)
	{
		VirtualTable->GetPosition((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), outX, outY);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetAlpha(byte alpha)
	{
		VirtualTable->SetAlpha((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), alpha);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetScale(float scale, bool a3)
	{
		VirtualTable->SetScale((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), scale, a3);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void GetSize(ushort* outWidth, ushort* outHeight, bool scaled)
	{
		VirtualTable->GetSize((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), outWidth, outHeight, scaled);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Hide2()
	{
		VirtualTable->Hide2((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe sbyte SetScaleToHudLayoutScale()
	{
		return VirtualTable->SetScaleToHudLayoutScale((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool ShouldCollideWithWindow(AtkCollisionNode* collisionNode)
	{
		return VirtualTable->ShouldCollideWithWindow((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), collisionNode);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnMove()
	{
		VirtualTable->OnMove((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool HandleCursorTypeChange()
	{
		return VirtualTable->HandleCursorTypeChange((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool ShouldIgnoreInputs()
	{
		return VirtualTable->ShouldIgnoreInputs((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkResNode* GetRootNode()
	{
		return VirtualTable->GetRootNode((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void GetWindowBounds(Bounds* outBounds)
	{
		VirtualTable->GetWindowBounds((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), outBounds);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void GetRootBounds(Bounds* outBounds)
	{
		VirtualTable->GetRootBounds((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), outBounds);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool SetDepthLayer(uint depthLayerIndex)
	{
		return VirtualTable->SetDepthLayer((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), depthLayerIndex);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool ShouldAllowCursorFocus()
	{
		return VirtualTable->ShouldAllowCursorFocus((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkUnitBase* GetUnitBaseForFocus()
	{
		return VirtualTable->GetUnitBaseForFocus((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Focus()
	{
		VirtualTable->Focus((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Initialize()
	{
		VirtualTable->Initialize((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Finalizer()
	{
		VirtualTable->Finalizer((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Update(float delta)
	{
		VirtualTable->Update((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), delta);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Draw()
	{
		VirtualTable->Draw((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool LoadUldResourceHandle()
	{
		return VirtualTable->LoadUldResourceHandle((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool CheckWindowCollisionAtCoords(short x, short y)
	{
		return VirtualTable->CheckWindowCollisionAtCoords((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), x, y);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnSetup(uint valueCount, AtkValue* values)
	{
		VirtualTable->OnSetup((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), valueCount, values);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool OnRefresh(uint valueCount, AtkValue* values)
	{
		return VirtualTable->OnRefresh((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), valueCount, values);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnRequestedUpdate(NumberArrayData** numberArrayData, StringArrayData** stringArrayData)
	{
		VirtualTable->OnRequestedUpdate((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), numberArrayData, stringArrayData);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void FireCloseCallback()
	{
		VirtualTable->FireCloseCallback((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void SetSizeFromConfig(float width, float height)
	{
		VirtualTable->SetSizeFromConfig((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), width, height);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool HandleCustomInput(AtkEventData.AtkInputData* inputData)
	{
		return VirtualTable->HandleCustomInput((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), inputData);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnFocusChange(bool isFocused)
	{
		VirtualTable->OnFocusChange((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), isFocused);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnScreenSizeChange(int width, int height)
	{
		VirtualTable->OnScreenSizeChange((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), width, height);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnConfigLoaded(bool isInitialLoad)
	{
		VirtualTable->OnConfigLoaded((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), isInitialLoad);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnMouseOver()
	{
		VirtualTable->OnMouseOver((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void OnMouseOut()
	{
		VirtualTable->OnMouseOut((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool IsFullyLoaded()
	{
		return VirtualTable->IsFullyLoaded((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void PlaySoundEffect(int soundEffectId)
	{
		VirtualTable->PlaySoundEffect((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), soundEffectId);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool HandleDPadInput(int inputId, bool a3)
	{
		return VirtualTable->HandleDPadInput((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), inputId, a3);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe bool HandleBackButtonInput(int inputId, bool a3)
	{
		return VirtualTable->HandleBackButtonInput((AddonSelectYesno*)Unsafe.AsPointer<AddonSelectYesno>(this), inputId, a3);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe AtkComponentNode* GetComponentNodeById(uint nodeId)
	{
		return AtkUnitBase.GetComponentNodeById(nodeId);
	}

	[SkipLocalsInit]
	public unsafe bool LoadUldByName(string name, byte a3 = 0, uint a4 = 6u)
	{
		int byteCount = Encoding.UTF8.GetByteCount(name);
		Span<byte> span = ((byteCount > 511) ? ((Span<byte>)new byte[byteCount + 1]) : stackalloc byte[512]);
		Span<byte> bytes = span;
		Encoding.UTF8.GetBytes(name, bytes);
		bytes[byteCount] = 0;
		fixed (byte* ptr = bytes)
		{
			return LoadUldByName(ptr, a3, a4);
		}
	}

	public unsafe bool LoadUldByName(ReadOnlySpan<byte> name, byte a3 = 0, uint a4 = 6u)
	{
		byte b = 0;
		fixed (byte* ptr = name)
		{
			return LoadUldByName((ptr == null) ? (&b) : ptr, a3, a4);
		}
	}

	[SkipLocalsInit]
	public unsafe bool LoadAddonConfig(short* outWidth, short* outHeight, string name, bool isInitialLoad)
	{
		int byteCount = Encoding.UTF8.GetByteCount(name);
		Span<byte> span = ((byteCount > 511) ? ((Span<byte>)new byte[byteCount + 1]) : stackalloc byte[512]);
		Span<byte> bytes = span;
		Encoding.UTF8.GetBytes(name, bytes);
		bytes[byteCount] = 0;
		fixed (byte* ptr = bytes)
		{
			return LoadAddonConfig(outWidth, outHeight, ptr, isInitialLoad);
		}
	}

	public unsafe bool LoadAddonConfig(short* outWidth, short* outHeight, ReadOnlySpan<byte> name, bool isInitialLoad)
	{
		byte b = 0;
		fixed (byte* ptr = name)
		{
			return LoadAddonConfig(outWidth, outHeight, (ptr == null) ? (&b) : ptr, isInitialLoad);
		}
	}

	[SkipLocalsInit]
	public unsafe void SaveAddonConfig(string name, bool a2, bool a3)
	{
		int byteCount = Encoding.UTF8.GetByteCount(name);
		Span<byte> span = ((byteCount > 511) ? ((Span<byte>)new byte[byteCount + 1]) : stackalloc byte[512]);
		Span<byte> bytes = span;
		Encoding.UTF8.GetBytes(name, bytes);
		bytes[byteCount] = 0;
		fixed (byte* ptr = bytes)
		{
			SaveAddonConfig(ptr, a2, a3);
		}
	}

	public unsafe void SaveAddonConfig(ReadOnlySpan<byte> name, bool a2, bool a3)
	{
		byte b = 0;
		fixed (byte* ptr = name)
		{
			SaveAddonConfig((ptr == null) ? (&b) : ptr, a2, a3);
		}
	}
}
