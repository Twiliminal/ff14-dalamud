using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Dalamud.Game.Addon.Events;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Logging.Internal;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Dalamud.Game.Addon.Lifecycle;

internal class AddonVirtualTable : IDisposable
{
	private const int VirtualTableEntryCount = 200;

	private const bool EnableLogging = false;

	private static readonly ModuleLog Log = new ModuleLog("LifecycleVT");

	private readonly AddonLifecycle lifecycleService;

	private readonly AddonSetupArgs setupArgs;

	private readonly AddonArgs finalizeArgs;

	private readonly AddonArgs drawArgs;

	private readonly AddonArgs updateArgs;

	private readonly AddonRefreshArgs refreshArgs;

	private readonly AddonRequestedUpdateArgs requestedUpdateArgs;

	private readonly AddonReceiveEventArgs receiveEventArgs;

	private readonly AddonArgs openArgs;

	private readonly AddonCloseArgs closeArgs;

	private readonly AddonShowArgs showArgs;

	private readonly AddonHideArgs hideArgs;

	private readonly AddonArgs onMoveArgs;

	private readonly AddonArgs onMouseOverArgs;

	private readonly AddonArgs onMouseOutArgs;

	private readonly AddonArgs focusArgs;

	private readonly AddonFocusChangedArgs focusChangedArgs;

	private unsafe readonly AtkUnitBase* atkUnitBase;

	private readonly AtkUnitBase.Delegates.Dtor destructorFunction;

	private readonly AtkUnitBase.Delegates.OnSetup onSetupFunction;

	private readonly AtkUnitBase.Delegates.Finalizer finalizerFunction;

	private readonly AtkUnitBase.Delegates.Draw drawFunction;

	private readonly AtkUnitBase.Delegates.Update updateFunction;

	private readonly AtkUnitBase.Delegates.OnRefresh onRefreshFunction;

	private readonly AtkUnitBase.Delegates.OnRequestedUpdate onRequestedUpdateFunction;

	private readonly AtkUnitBase.Delegates.ReceiveEvent onReceiveEventFunction;

	private readonly AtkUnitBase.Delegates.Open openFunction;

	private readonly AtkUnitBase.Delegates.Close closeFunction;

	private readonly AtkUnitBase.Delegates.Show showFunction;

	private readonly AtkUnitBase.Delegates.Hide hideFunction;

	private readonly AtkUnitBase.Delegates.OnMove onMoveFunction;

	private readonly AtkUnitBase.Delegates.OnMouseOver onMouseOverFunction;

	private readonly AtkUnitBase.Delegates.OnMouseOut onMouseOutFunction;

	private readonly AtkUnitBase.Delegates.Focus focusFunction;

	private readonly AtkUnitBase.Delegates.OnFocusChange onFocusChangeFunction;

	internal unsafe AtkUnitBase.AtkUnitBaseVirtualTable* OriginalVirtualTable { get; private set; }

	internal unsafe AtkUnitBase.AtkUnitBaseVirtualTable* ModifiedVirtualTable { get; private set; }

	internal unsafe AddonVirtualTable(AtkUnitBase* addon, AddonLifecycle lifecycleService)
	{
		atkUnitBase = addon;
		this.lifecycleService = lifecycleService;
		string nameString = addon->NameString;
		setupArgs = new AddonSetupArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		finalizeArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		drawArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		updateArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		refreshArgs = new AddonRefreshArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		requestedUpdateArgs = new AddonRequestedUpdateArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		receiveEventArgs = new AddonReceiveEventArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		openArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		closeArgs = new AddonCloseArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		showArgs = new AddonShowArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		hideArgs = new AddonHideArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		onMoveArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		onMouseOverArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		onMouseOutArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		focusArgs = new AddonArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		focusChangedArgs = new AddonFocusChangedArgs
		{
			Addon = addon,
			AddonName = nameString
		};
		OriginalVirtualTable = addon->VirtualTable;
		ModifiedVirtualTable = (AtkUnitBase.AtkUnitBaseVirtualTable*)IMemorySpace.GetUISpace()->Malloc(1600uL, 8uL);
		NativeMemory.Copy(addon->VirtualTable, ModifiedVirtualTable, 1600u);
		addon->VirtualTable = ModifiedVirtualTable;
		destructorFunction = OnAddonDestructor;
		onSetupFunction = OnAddonSetup;
		finalizerFunction = OnAddonFinalize;
		drawFunction = OnAddonDraw;
		updateFunction = OnAddonUpdate;
		onRefreshFunction = OnAddonRefresh;
		onRequestedUpdateFunction = OnRequestedUpdate;
		onReceiveEventFunction = OnAddonReceiveEvent;
		openFunction = OnAddonOpen;
		closeFunction = OnAddonClose;
		showFunction = OnAddonShow;
		hideFunction = OnAddonHide;
		onMoveFunction = OnAddonMove;
		onMouseOverFunction = OnAddonMouseOver;
		onMouseOutFunction = OnAddonMouseOut;
		focusFunction = OnAddonFocus;
		onFocusChangeFunction = OnAddonFocusChange;
		ModifiedVirtualTable->Dtor = (delegate* unmanaged<AtkUnitBase*, byte, AtkEventListener*>)Marshal.GetFunctionPointerForDelegate(destructorFunction);
		ModifiedVirtualTable->OnSetup = (delegate* unmanaged<AtkUnitBase*, uint, AtkValue*, void>)Marshal.GetFunctionPointerForDelegate(onSetupFunction);
		ModifiedVirtualTable->Finalizer = (delegate* unmanaged<AtkUnitBase*, void>)Marshal.GetFunctionPointerForDelegate(finalizerFunction);
		ModifiedVirtualTable->Draw = (delegate* unmanaged<AtkUnitBase*, void>)Marshal.GetFunctionPointerForDelegate(drawFunction);
		ModifiedVirtualTable->Update = (delegate* unmanaged<AtkUnitBase*, float, void>)Marshal.GetFunctionPointerForDelegate(updateFunction);
		ModifiedVirtualTable->OnRefresh = (delegate* unmanaged<AtkUnitBase*, uint, AtkValue*, bool>)Marshal.GetFunctionPointerForDelegate(onRefreshFunction);
		ModifiedVirtualTable->OnRequestedUpdate = (delegate* unmanaged<AtkUnitBase*, NumberArrayData**, StringArrayData**, void>)Marshal.GetFunctionPointerForDelegate(onRequestedUpdateFunction);
		ModifiedVirtualTable->ReceiveEvent = (delegate* unmanaged<AtkUnitBase*, AtkEventType, int, AtkEvent*, AtkEventData*, void>)Marshal.GetFunctionPointerForDelegate(onReceiveEventFunction);
		ModifiedVirtualTable->Open = (delegate* unmanaged<AtkUnitBase*, uint, bool>)Marshal.GetFunctionPointerForDelegate(openFunction);
		ModifiedVirtualTable->Close = (delegate* unmanaged<AtkUnitBase*, bool, bool>)Marshal.GetFunctionPointerForDelegate(closeFunction);
		ModifiedVirtualTable->Show = (delegate* unmanaged<AtkUnitBase*, bool, uint, void>)Marshal.GetFunctionPointerForDelegate(showFunction);
		ModifiedVirtualTable->Hide = (delegate* unmanaged<AtkUnitBase*, bool, bool, uint, void>)Marshal.GetFunctionPointerForDelegate(hideFunction);
		ModifiedVirtualTable->OnMove = (delegate* unmanaged<AtkUnitBase*, void>)Marshal.GetFunctionPointerForDelegate(onMoveFunction);
		ModifiedVirtualTable->OnMouseOver = (delegate* unmanaged<AtkUnitBase*, void>)Marshal.GetFunctionPointerForDelegate(onMouseOverFunction);
		ModifiedVirtualTable->OnMouseOut = (delegate* unmanaged<AtkUnitBase*, void>)Marshal.GetFunctionPointerForDelegate(onMouseOutFunction);
		ModifiedVirtualTable->Focus = (delegate* unmanaged<AtkUnitBase*, void>)Marshal.GetFunctionPointerForDelegate(focusFunction);
		ModifiedVirtualTable->OnFocusChange = (delegate* unmanaged<AtkUnitBase*, bool, void>)Marshal.GetFunctionPointerForDelegate(onFocusChangeFunction);
	}

	public unsafe void Dispose()
	{
		Interlocked.Exchange(ref *(nint*)(&atkUnitBase->VirtualTable), (nint)OriginalVirtualTable);
		IMemorySpace.Free(ModifiedVirtualTable, 1600uL);
	}

	private unsafe AtkEventListener* OnAddonDestructor(AtkUnitBase* thisPtr, byte freeFlags)
	{
		AtkEventListener* result = null;
		try
		{
			try
			{
				result = OriginalVirtualTable->Dtor(thisPtr, freeFlags);
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Dtor. This may be a bug in the game or another plugin hooking this method.");
			}
			if ((freeFlags & 1) == 1)
			{
				IMemorySpace.Free(ModifiedVirtualTable, 1600uL);
				AddonLifecycle.AllocatedTables.Remove(this);
			}
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonDestructor.");
		}
		return result;
	}

	private unsafe void OnAddonSetup(AtkUnitBase* addon, uint valueCount, AtkValue* values)
	{
		try
		{
			setupArgs.PreventOriginalRequested = false;
			setupArgs.AtkValueCount = valueCount;
			setupArgs.AtkValues = (nint)values;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreSetup, setupArgs, "OnAddonSetup");
			valueCount = setupArgs.AtkValueCount;
			values = (AtkValue*)setupArgs.AtkValues;
			try
			{
				if (!setupArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->OnSetup(addon, valueCount, values);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon OnSetup. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostSetup, setupArgs, "OnAddonSetup");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonSetup.");
		}
	}

	private unsafe void OnAddonFinalize(AtkUnitBase* thisPtr)
	{
		try
		{
			finalizeArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreFinalize, finalizeArgs, "OnAddonFinalize");
			try
			{
				if (!finalizeArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->Finalizer(thisPtr);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Finalizer. This may be a bug in the game or another plugin hooking this method.");
			}
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonFinalize.");
		}
	}

	private unsafe void OnAddonDraw(AtkUnitBase* addon)
	{
		try
		{
			drawArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreDraw, drawArgs, "OnAddonDraw");
			try
			{
				if (!drawArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->Draw(addon);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Draw. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostDraw, drawArgs, "OnAddonDraw");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonDraw.");
		}
	}

	private unsafe void OnAddonUpdate(AtkUnitBase* addon, float delta)
	{
		try
		{
			updateArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreUpdate, updateArgs, "OnAddonUpdate");
			try
			{
				if (!updateArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->Update(addon, delta);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Update. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostUpdate, updateArgs, "OnAddonUpdate");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonUpdate.");
		}
	}

	private unsafe bool OnAddonRefresh(AtkUnitBase* addon, uint valueCount, AtkValue* values)
	{
		bool result = false;
		try
		{
			refreshArgs.PreventOriginalRequested = false;
			refreshArgs.AtkValueCount = valueCount;
			refreshArgs.AtkValues = (nint)values;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreRefresh, refreshArgs, "OnAddonRefresh");
			valueCount = refreshArgs.AtkValueCount;
			values = (AtkValue*)refreshArgs.AtkValues;
			try
			{
				if (!refreshArgs.PreventOriginalRequested)
				{
					result = OriginalVirtualTable->OnRefresh(addon, valueCount, values);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon OnRefresh. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostRefresh, refreshArgs, "OnAddonRefresh");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonRefresh.");
		}
		return result;
	}

	private unsafe void OnRequestedUpdate(AtkUnitBase* addon, NumberArrayData** numberArrayData, StringArrayData** stringArrayData)
	{
		try
		{
			requestedUpdateArgs.PreventOriginalRequested = false;
			requestedUpdateArgs.NumberArrayData = (nint)numberArrayData;
			requestedUpdateArgs.StringArrayData = (nint)stringArrayData;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreRequestedUpdate, requestedUpdateArgs, "OnRequestedUpdate");
			numberArrayData = (NumberArrayData**)requestedUpdateArgs.NumberArrayData;
			stringArrayData = (StringArrayData**)requestedUpdateArgs.StringArrayData;
			try
			{
				if (!requestedUpdateArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->OnRequestedUpdate(addon, numberArrayData, stringArrayData);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon OnRequestedUpdate. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostRequestedUpdate, requestedUpdateArgs, "OnRequestedUpdate");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnRequestedUpdate.");
		}
	}

	private unsafe void OnAddonReceiveEvent(AtkUnitBase* addon, AtkEventType eventType, int eventParam, AtkEvent* atkEvent, AtkEventData* atkEventData)
	{
		try
		{
			receiveEventArgs.PreventOriginalRequested = false;
			receiveEventArgs.AtkEventType = (AddonEventType)eventType;
			receiveEventArgs.EventParam = eventParam;
			receiveEventArgs.AtkEvent = (nint)atkEvent;
			receiveEventArgs.AtkEventData = (nint)atkEventData;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreReceiveEvent, receiveEventArgs, "OnAddonReceiveEvent");
			eventType = (AtkEventType)receiveEventArgs.AtkEventType;
			eventParam = receiveEventArgs.EventParam;
			atkEvent = (AtkEvent*)receiveEventArgs.AtkEvent;
			atkEventData = (AtkEventData*)receiveEventArgs.AtkEventData;
			try
			{
				if (!receiveEventArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->ReceiveEvent(addon, eventType, eventParam, atkEvent, atkEventData);
				}
				else
				{
					atkEvent->SetEventIsHandled();
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon ReceiveEvent. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostReceiveEvent, receiveEventArgs, "OnAddonReceiveEvent");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonReceiveEvent.");
		}
	}

	private unsafe bool OnAddonOpen(AtkUnitBase* thisPtr, uint depthLayer)
	{
		bool result = false;
		try
		{
			openArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreOpen, openArgs, "OnAddonOpen");
			try
			{
				if (!openArgs.PreventOriginalRequested)
				{
					result = OriginalVirtualTable->Open(thisPtr, depthLayer);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Open. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostOpen, openArgs, "OnAddonOpen");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonOpen.");
		}
		return result;
	}

	private unsafe bool OnAddonClose(AtkUnitBase* thisPtr, bool fireCallback)
	{
		bool result = false;
		try
		{
			closeArgs.PreventOriginalRequested = false;
			closeArgs.FireCallback = fireCallback;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreClose, closeArgs, "OnAddonClose");
			fireCallback = closeArgs.FireCallback;
			try
			{
				if (!closeArgs.PreventOriginalRequested)
				{
					result = OriginalVirtualTable->Close(thisPtr, fireCallback);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Close. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostClose, closeArgs, "OnAddonClose");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonClose.");
		}
		return result;
	}

	private unsafe void OnAddonShow(AtkUnitBase* thisPtr, bool silenceOpenSoundEffect, uint unsetShowHideFlags)
	{
		try
		{
			showArgs.PreventOriginalRequested = false;
			showArgs.SilenceOpenSoundEffect = silenceOpenSoundEffect;
			showArgs.UnsetShowHideFlags = unsetShowHideFlags;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreShow, showArgs, "OnAddonShow");
			silenceOpenSoundEffect = showArgs.SilenceOpenSoundEffect;
			unsetShowHideFlags = showArgs.UnsetShowHideFlags;
			try
			{
				if (!showArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->Show(thisPtr, silenceOpenSoundEffect, unsetShowHideFlags);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Show. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostShow, showArgs, "OnAddonShow");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonShow.");
		}
	}

	private unsafe void OnAddonHide(AtkUnitBase* thisPtr, bool unkBool, bool callHideCallback, uint setShowHideFlags)
	{
		try
		{
			hideArgs.PreventOriginalRequested = false;
			hideArgs.UnknownBool = unkBool;
			hideArgs.CallHideCallback = callHideCallback;
			hideArgs.SetShowHideFlags = setShowHideFlags;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreHide, hideArgs, "OnAddonHide");
			unkBool = hideArgs.UnknownBool;
			callHideCallback = hideArgs.CallHideCallback;
			setShowHideFlags = hideArgs.SetShowHideFlags;
			try
			{
				if (!hideArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->Hide(thisPtr, unkBool, callHideCallback, setShowHideFlags);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Hide. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostHide, hideArgs, "OnAddonHide");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonHide.");
		}
	}

	private unsafe void OnAddonMove(AtkUnitBase* thisPtr)
	{
		try
		{
			onMoveArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreMove, onMoveArgs, "OnAddonMove");
			try
			{
				if (!onMoveArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->OnMove(thisPtr);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon OnMove. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostMove, onMoveArgs, "OnAddonMove");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonMove.");
		}
	}

	private unsafe void OnAddonMouseOver(AtkUnitBase* thisPtr)
	{
		try
		{
			onMouseOverArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreMouseOver, onMouseOverArgs, "OnAddonMouseOver");
			try
			{
				if (!onMouseOverArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->OnMouseOver(thisPtr);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon OnMouseOver. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostMouseOver, onMouseOverArgs, "OnAddonMouseOver");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonMouseOver.");
		}
	}

	private unsafe void OnAddonMouseOut(AtkUnitBase* thisPtr)
	{
		try
		{
			onMouseOutArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreMouseOut, onMouseOutArgs, "OnAddonMouseOut");
			try
			{
				if (!onMouseOutArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->OnMouseOut(thisPtr);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon OnMouseOut. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostMouseOut, onMouseOutArgs, "OnAddonMouseOut");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonMouseOut.");
		}
	}

	private unsafe void OnAddonFocus(AtkUnitBase* thisPtr)
	{
		try
		{
			focusArgs.PreventOriginalRequested = false;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreFocus, focusArgs, "OnAddonFocus");
			try
			{
				if (!focusArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->Focus(thisPtr);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon Focus. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostFocus, focusArgs, "OnAddonFocus");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonFocus.");
		}
	}

	private unsafe void OnAddonFocusChange(AtkUnitBase* thisPtr, bool isFocused)
	{
		try
		{
			focusChangedArgs.PreventOriginalRequested = false;
			focusChangedArgs.ShouldFocus = isFocused;
			lifecycleService.InvokeListenersSafely(AddonEvent.PreFocusChanged, focusChangedArgs, "OnAddonFocusChange");
			isFocused = focusChangedArgs.ShouldFocus;
			try
			{
				if (!focusChangedArgs.PreventOriginalRequested)
				{
					OriginalVirtualTable->OnFocusChange(thisPtr, isFocused);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Caught exception when calling original Addon OnFocusChanged. This may be a bug in the game or another plugin hooking this method.");
			}
			lifecycleService.InvokeListenersSafely(AddonEvent.PostFocusChanged, focusChangedArgs, "OnAddonFocusChange");
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Caught exception from Dalamud when attempting to process OnAddonFocusChange.");
		}
	}

	[Conditional("DEBUG")]
	private unsafe void LogEvent(bool loggingEnabled, [CallerMemberName] string caller = "")
	{
		if (loggingEnabled)
		{
			bool flag;
			switch (caller)
			{
			case "OnAddonUpdate":
			case "OnAddonDraw":
			case "OnAddonReceiveEvent":
			case "OnRequestedUpdate":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				Log.Debug("[" + caller + "]: " + atkUnitBase->NameString);
			}
		}
	}
}
