using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace KeyboundAuto.Detection;

/// <summary>
/// Reads only named SDK fields while a type/ownership-checked KTG input component is live.
/// The large AtkStage is never copied. No global UI text, native method or guessed offset is used.
/// </summary>
internal sealed class InputContextInspector
{
    private static readonly int StageInput = Offset<AtkStage>(nameof(AtkStage.AtkInputManager));
    private static readonly int StageExternal = Offset<AtkStage>(nameof(AtkStage.AtkExternalInterface));
    private static readonly int ManagerInput = Offset<AtkInputManager>(nameof(AtkInputManager.TextInput));
    private static readonly int ManagerActive = Offset<AtkInputManager>(nameof(AtkInputManager.IsTextInputActive));
    private static readonly int ManagerFocus = Offset<AtkInputManager>(nameof(AtkInputManager.FocusedNode));
    private static readonly int TextTarget = Offset<AtkTextInput>(nameof(AtkTextInput.TargetTextInputEventInterface));
    private static readonly int ComponentInterface = Offset<AtkComponentTextInput>(nameof(AtkComponentTextInput.AtkTextInputEventInterface));

    public unsafe InputFocusObservation Capture(BoundedMemoryReader memory, nint componentAddress,
        nint ownerNode, nint collisionNode, nint textNode, out nint externalInterface)
    {
        externalInterface = 0;
        try
        {
            // The SDK getter supplies the address of the resolved singleton pointer,
            // not a call into the game. Copy the pointer through the bounded reader.
            var singletonSlot = (nint)AtkStage.StaticAddressPointers.ppInstance;
            if (!memory.TryRead(singletonSlot, out nint stage) || stage == 0
                || !memory.TryRead(stage + StageInput, out nint manager) || manager == 0
                || !memory.TryRead(stage + StageExternal, out nint external)
                || !memory.TryRead(manager + ManagerInput, out nint input) || input == 0
                || !memory.TryRead(manager + ManagerActive, out byte active)
                || !memory.TryRead(manager + ManagerFocus, out nint focused)
                || !memory.TryRead(input + TextTarget, out nint targetInterface))
                return Missing("Named input-context fields could not be copied within the capture budget.");

            var interfaceMatch = targetInterface == componentAddress + ComponentInterface;
            var focusedMatch = focused != 0 && (focused == ownerNode
                || (collisionNode != 0 && focused == collisionNode) || (textNode != 0 && focused == textNode));
            if (!memory.TryRead(singletonSlot, out nint stageAgain) || stageAgain != stage
                || !memory.TryRead(stage + StageInput, out nint managerAgain) || managerAgain != manager
                || !memory.TryRead(manager + ManagerInput, out nint inputAgain) || inputAgain != input
                || !memory.TryRead(input + TextTarget, out nint targetAgain) || targetAgain != targetInterface)
                return Missing("Input-context roots changed during the lifecycle capture.");
            externalInterface = external;
            return new(active != 0, interfaceMatch, focusedMatch, true,
                "SDK IsTextInputActive, target interface and focused node were copied independently; composition is a separate check.");
        }
        catch (Exception ex)
        {
            return Missing($"Input-context schema unavailable ({ex.GetType().Name}).");
        }
    }

    private static InputFocusObservation Missing(string reason) => new(null, null, null, false, reason);
    private static int Offset<T>(string field) where T : unmanaged => checked((int)Marshal.OffsetOf<T>(field));
}

/// <summary>Ephemeral native binding, dispatched only inside the current lifecycle callback. Never serialized.</summary>
internal sealed record LiveTextInputBinding(nint AddonAddress, nint ComponentAddress, nint OwnerNodeAddress,
    nint CallbackAddress, nint ExternalInterfaceAddress, long Generation, DateTimeOffset ObservedAt,
    TextInputObservation Editor, InputFocusObservation Focus);
