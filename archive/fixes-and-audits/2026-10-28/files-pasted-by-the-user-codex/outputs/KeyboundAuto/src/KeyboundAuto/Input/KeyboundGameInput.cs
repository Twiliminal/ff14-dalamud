using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KeyboundAuto.Automation;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Detection;
using KeyboundAuto.Diagnostics;
using KeyboundAuto.Reading;

namespace KeyboundAuto.Input;

/// <summary>
/// KeyKing's user-confirmed whole-word route, with SDK component typing, current
/// addon ownership, direct buffer readback and foreground-only split-frame keys.
/// No component pointer is retained between actions or Framework frames.
/// </summary>
internal sealed class KeyboundGameInput : IKeyboundGameActions
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly int StageManagerOffset = Offset<AtkStage>(nameof(AtkStage.AtkInputManager));
    private static readonly int ManagerInputOffset = Offset<AtkInputManager>(nameof(AtkInputManager.TextInput));
    private static readonly int ManagerActiveOffset = Offset<AtkInputManager>(nameof(AtkInputManager.IsTextInputActive));
    private static readonly int ManagerFocusOffset = Offset<AtkInputManager>(nameof(AtkInputManager.FocusedNode));
    private static readonly int TargetInterfaceOffset = Offset<AtkTextInput>(nameof(AtkTextInput.TargetTextInputEventInterface));
    private static readonly int ComponentInterfaceOffset = Offset<AtkComponentTextInput>(nameof(AtkComponentTextInput.AtkTextInputEventInterface));
    private readonly IGameGui gui;
    private readonly IFramework framework;
    private readonly Func<KeyboundObservation?> observation;
    private readonly RuntimeFingerprint runtime;
    private readonly Func<nint> window;
    private readonly IKeyboundWindowMessages messages;
    private readonly KeyboundKeyChannel keys;
    private readonly Win32InputApi runtimeApi = new();
    private readonly BoundedMemoryReader memory = new();
    public string LastStatus { get; private set; } = "整词输入未执行";
    public bool IsBusy => keys.IsBusy;
    public bool IsGameFocused => messages.IsForeground(window(), out _);
    public InputRuntimeDiagnostics RuntimeDiagnostics => runtimeApi.Diagnose();

    public KeyboundGameInput(IGameGui gui, IFramework framework, Func<nint> window,
        Func<KeyboundObservation?> observation, RuntimeFingerprint runtime, IKeyboundWindowMessages? messages = null)
    {
        this.gui = gui; this.framework = framework; this.window = window;
        this.observation = observation; this.runtime = runtime;
        this.messages = messages ?? new GameWindowMessages();
        keys = new(window, this.messages);
    }

    public void Update() { RequireFramework(); keys.Update(); }
    public void Cancel() => keys.Cancel();
    public bool TryAntiAfk(out string error) => TryAuxiliary(KeyboundGameKey.Control, out error);
    public bool TryInteract(out string error)
    {
        RequireFramework();
        memory.Reset();
        var focus = ReadGlobalFocus();
        if (!focus.Known || focus.Active)
            return Deny("Text editing is active or its state is unknown; Numpad0 interaction was not sent.", out error);
        return TryAuxiliary(KeyboundGameKey.Numpad0, out error);
    }
    private bool TryAuxiliary(KeyboundGameKey key, out string error)
    {
        RequireFramework();
        memory.Reset();
        var focus = ReadGlobalFocus();
        if (!focus.Known || focus.Active)
            return Deny("A text editor is active or unknown; auxiliary Control/Numpad0 was not sent.", out error);
        var ok = keys.TryPress(key, out error);
        LastStatus = ok ? $"{key} 已发送；下一帧释放" : error;
        return ok;
    }

    public KeyboundGameState ReadState() => ReadLiveState();
    public unsafe KeyboundGameState ReadLiveState()
    {
        var now = DateTimeOffset.UtcNow;
        var focused = IsGameFocused;
        KeyboundGameState State(bool active, bool valid, string detail, ImmutableArray<WordFillCandidate> candidates = default,
            bool inputFocus = false, bool readable = false, string raw = "", string evaluated = "", bool composing = false) =>
            new(now, active, focused, inputFocus, valid, candidates.IsDefault ? [] : candidates,
                readable, raw, evaluated, composing, detail);
        if (!framework.IsInFrameworkUpdateThread) return State(false, false, "Live UI reads require the Framework thread.");
        if (!KeyboundObservationSchema.Matches(runtime)) return State(false, false, "Runtime does not match the verified CN UI schema.");
        try
        {
            memory.Reset();
            var wordAddress = gui.GetAddonByName("KTGEWord", 1).Address;
            if (wordAddress == 0) return State(false, true, "当前没有魔光键影界面");
            if (!memory.TryRead(wordAddress, out AtkUnitBase word)) return State(true, false, "Current KTGEWord header is unreadable.");
            if (!word.IsVisible) return State(false, true, "当前魔光键影界面不可见");
            if (!word.IsReady) return State(true, false, "KTGEWord is not ready.");
            var seen = observation();
            if (seen == null || seen.WordObservedAt is not { } at || at > now || now - at > TimeSpan.FromMilliseconds(500))
                return State(true, false, "Visible word capture is missing or stale.");
            var candidates = seen.Candidates.Select(c => new WordFillCandidate(c.Text,
                $"{c.AddonGeneration}:{c.Path}")).ToImmutableArray();
            if (!TryInput(out var binding, out var error, out var absent))
                return State(true, absent, absent ? "等待打开输入框" : error, candidates);
            if (!ReadBuffers(binding, out var raw, out var evaluated, out error))
                return State(true, false, error, candidates);
            var focus = ReadFocus(binding, out var focusKnown, out var otherEditor);
            if (!focusKnown) return State(true, false, "Global text-input focus roots could not be read.", candidates, readable: true, raw: raw, evaluated: evaluated);
            var comp = CompositionBytes(window(), out var imeDetail);
            var detail = $"两输入缓冲区已读取；{imeDetail}" + (otherEditor ? " 另一个文字控件当前持有输入焦点。" : "");
            return State(true, true, detail, candidates, focus, true, raw, evaluated, comp > 0);
        }
        catch (Exception ex) { return State(true, false, $"Live input read failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    public bool TryOpenInput(out string error)
    {
        RequireFramework();
        var state = ReadState();
        if (!state.IsActive || !state.DataValid || !state.HasGameFocus)
            return Deny("A current active word UI and foreground game are required.", out error);
        if (state.HasInputFocus) { error = ""; LastStatus = "输入框已聚焦；未发送额外Enter"; return true; }
        if (state.CompositionActive) return Deny("Composition is active; no Enter was sent.", out error);
        memory.Reset();
        var focus = ReadGlobalFocus();
        if (!focus.Known || focus.Active) return Deny("Another or unknown text-input context is active; no Enter was sent.", out error);
        var ok = keys.TryPress(KeyboundGameKey.Return, out error);
        LastStatus = ok ? "打开输入框的Enter已发送；下一帧释放" : error;
        return ok;
    }

    public unsafe bool TryFillWord(string text, out string error)
    {
        RequireFramework();
        if (!TargetText.TryValidate(text, out _, out var validationError) || text.Length > 512)
            return Deny(validationError ?? "Target exceeds 512 characters.", out error);
        if (IsBusy) return Deny("A key release is still pending.", out error);
        var state = ReadState();
        if (!state.IsActive || !state.DataValid || !state.HasGameFocus || !state.HasInputFocus || state.CompositionActive)
            return Deny("Fresh active input focus without detected composition is required.", out error);
        if (runtimeApi.HasPressedModifiers()) return Deny("Physical modifier keys are pressed; no buffer was changed.", out error);
        if (!state.Candidates.Any(c => c.Text == text)) return Deny("The selected word is no longer visible.", out error);
        memory.Reset();
        if (!TryInput(out var binding, out error, out _) || !Revalidate(binding, out error)) return false;
        if (!ReadFocus(binding, out var known, out _) || !known || !IsGameFocused)
            return Deny("Input/game focus changed before writing.", out error);
        // Preserve the tested KeyKing operation. Unlike it, this pointer has a verified
        // TextInput component type and current addon/node ownership; no node+192 cast.
        var editor = (AtkComponentTextInput*)binding.Component;
        editor->RawString.SetString("");
        editor->EvaluatedString.SetString("");
        editor->RawString.SetString(text);
        editor->EvaluatedString.SetString(text);
        memory.Reset();
        if (!Revalidate(binding, out error) || !ReadBuffers(binding, out var raw, out var evaluated, out error)) return false;
        if (raw != text || evaluated != text) return Deny("Whole-word buffer readback did not match; nothing will be submitted.", out error);
        LastStatus = "整词已写入Raw/Evaluated并回读一致；尚未提交"; error = ""; return true;
    }

    public bool TrySubmit(string expectedText, out string error)
    {
        RequireFramework();
        var state = ReadState();
        if (!state.IsActive || !state.DataValid || !state.HasGameFocus || !state.HasInputFocus || state.CompositionActive
            || !state.InputBufferReadable || state.RawInputText != expectedText || state.EvaluatedInputText != expectedText
            || !TargetText.TryValidate(expectedText, out _, out _))
            return Deny("Current focus and both exact full-word buffers are required before Enter.", out error);
        var ok = keys.TryPress(KeyboundGameKey.Return, out error);
        LastStatus = ok ? "提交Enter已发送；只记录提交尝试，不推断命中" : error;
        return ok;
    }

    private readonly record struct Binding(nint Addon, nint Node, nint Component, nint Collision, nint Text);
    private unsafe bool TryInput(out Binding binding, out string error, out bool absent)
    {
        binding = default; error = ""; absent = false;
        var address = gui.GetAddonByName("KTGInput", 1).Address;
        if (address == 0) { absent = true; return false; }
        if (!memory.TryRead(address, out AtkUnitBase addon)) { error = "KTGInput header is unreadable."; return false; }
        if (!addon.IsVisible) { absent = true; return false; }
        if (!addon.IsReady) { error = "KTGInput is not ready."; return false; }
        var layers = new Queue<(AtkUldManager Manager, int Depth)>();
        layers.Enqueue((addon.UldManager, 0));
        var visited = new HashSet<nint>(); var found = new List<Binding>();
        while (layers.TryDequeue(out var layer))
        {
            var count = layer.Manager.NodeListCount;
            if (count > layer.Manager.NodeListSize || count > 256) { error = "Input node list exceeds its capacity/bound."; return false; }
            for (var i = 0; i < count; i++)
            {
                if (visited.Count >= 128) { error = "Input traversal exceeds 128 nodes."; return false; }
                if (!memory.TryRead((nint)layer.Manager.NodeList + i * nint.Size, out nint nodeAddress))
                { error = "Input node pointer is unreadable."; return false; }
                if (nodeAddress == 0 || !visited.Add(nodeAddress)) continue;
                if (!memory.TryRead(nodeAddress, out AtkResNode node)) { error = "Input node is unreadable."; return false; }
                if ((int)node.Type < 1000 || (node.NodeFlags & NodeFlags.Visible) == 0) continue;
                if (!memory.TryRead(nodeAddress, out AtkComponentNode cn)
                    || !memory.TryRead((nint)cn.Component, out AtkComponentBase component))
                { error = "Input component is unreadable."; return false; }
                if ((nint)component.OwnerNode != nodeAddress) { error = "Component owner-node mismatch."; return false; }
                if (component.UldManager.BaseType != AtkUldManagerBaseType.Component
                    || !memory.TryRead((nint)component.UldManager.Objects, out AtkUldComponentInfo info))
                { error = "Component type metadata is unreadable."; return false; }
                if (info.ComponentType == ComponentType.TextInput)
                {
                    if (!memory.TryRead((nint)cn.Component, out AtkComponentInputBase input)
                        || (nint)input.OwnerNode != nodeAddress || (nint)input.OwnerAddon != address)
                    { error = "TextInput addon/node ownership mismatch."; return false; }
                    found.Add(new(address, nodeAddress, (nint)cn.Component, (nint)input.CollisionNode, (nint)input.AtkTextNode));
                }
                else if (layer.Depth < 2) layers.Enqueue((component.UldManager, layer.Depth + 1));
            }
        }
        if (found.Count != 1) { error = $"Expected exactly one live TextInput, found {found.Count}."; return false; }
        binding = found[0]; return Revalidate(binding, out error);
    }

    private unsafe bool Revalidate(Binding b, out string error)
    {
        error = "";
        if (gui.GetAddonByName("KTGInput", 1).Address != b.Addon
            || !memory.TryRead(b.Addon, out AtkUnitBase addon) || !addon.IsReady || !addon.IsVisible
            || !memory.TryRead(b.Node, out AtkComponentNode node) || (nint)node.Component != b.Component
            || !memory.TryRead(b.Component, out AtkComponentBase component)
            || (nint)component.OwnerNode != b.Node || component.UldManager.BaseType != AtkUldManagerBaseType.Component
            || !memory.TryRead((nint)component.UldManager.Objects, out AtkUldComponentInfo info) || info.ComponentType != ComponentType.TextInput
            || !memory.TryRead(b.Component, out AtkComponentInputBase input)
            || (nint)input.OwnerNode != b.Node || (nint)input.OwnerAddon != b.Addon)
        { error = "Live input ownership/lifecycle changed."; return false; }
        return true;
    }
    private unsafe bool ReadBuffers(Binding binding, out string raw, out string evaluated, out string error)
    {
        raw = evaluated = error = "";
        if (!memory.TryRead(binding.Component, out AtkComponentInputBase input)
            || (nint)input.OwnerNode != binding.Node || (nint)input.OwnerAddon != binding.Addon
            || !ReadString(input.RawString, out raw) || !ReadString(input.EvaluatedString, out evaluated))
        { error = "Bounded Raw/Evaluated UTF-8 buffer read failed."; return false; }
        return true;
    }
    private unsafe bool ReadString(Utf8String value, out string text)
    {
        text = "";
        if (value.BufUsed is < 1 or > 4097 || value.BufUsed > value.BufSize
            || !memory.TryBytes((nint)value.StringPtr.Value, (int)value.BufUsed, out var bytes) || bytes[^1] != 0) return false;
        try { text = StrictUtf8.GetString(bytes, 0, bytes.Length - 1); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    private bool ReadFocus(Binding b, out bool known, out bool otherEditor)
    {
        var f = ReadGlobalFocus(); known = f.Known;
        var interfaceMatches = f.Target == b.Component + ComponentInterfaceOffset;
        otherEditor = f.Active && !interfaceMatches;
        var nodeMatches = f.FocusedNode == 0 || f.FocusedNode == b.Node || f.FocusedNode == b.Collision || f.FocusedNode == b.Text;
        return f.Known && f.Active && interfaceMatches && nodeMatches;
    }
    private unsafe (bool Known, bool Active, nint Target, nint FocusedNode) ReadGlobalFocus()
    {
        var slot = (nint)AtkStage.StaticAddressPointers.ppInstance;
        if (!memory.TryRead(slot, out nint stage) || stage == 0
            || !memory.TryRead(stage + StageManagerOffset, out nint manager) || manager == 0
            || !memory.TryRead(manager + ManagerInputOffset, out nint input) || input == 0
            || !memory.TryRead(manager + ManagerActiveOffset, out byte active)
            || !memory.TryRead(manager + ManagerFocusOffset, out nint focused)
            || !memory.TryRead(input + TargetInterfaceOffset, out nint target)
            || !memory.TryRead(slot, out nint stageAgain) || stageAgain != stage
            || !memory.TryRead(stage + StageManagerOffset, out nint managerAgain) || managerAgain != manager
            || !memory.TryRead(manager + ManagerInputOffset, out nint inputAgain) || inputAgain != input
            || !memory.TryRead(input + TargetInterfaceOffset, out nint targetAgain) || targetAgain != target
            || !memory.TryRead(manager + ManagerActiveOffset, out byte activeAgain) || activeAgain != active)
            return default;
        return (true, active != 0, target, focused);
    }

    private void RequireFramework()
    { if (!framework.IsInFrameworkUpdateThread) throw new InvalidOperationException("Game input must execute on the Framework thread."); }
    private bool Deny(string reason, out string error) { LastStatus = error = reason; return false; }
    private static int Offset<T>(string field) where T : unmanaged => NativeFieldLayout.OffsetOf<T>(field);

    private static int? CompositionBytes(nint window, out string detail)
    {
        detail = "IME组合状态未知；直接buffer路线不会宣称Unknown=inactive，也不会修改系统IME。";
        if (!OperatingSystem.IsWindows() || window == 0) return null;
        try
        {
            var context = ImmGetContext(window);
            if (context == 0) return null;
            try
            {
                var count = ImmGetCompositionStringW(context, 0x0008, 0, 0);
                if (count < 0) return null;
                detail = count > 0 ? $"检测到未决IME组合（{count} bytes），暂停写入/提交。" : "GCS_COMPSTR当前为0 bytes。";
                return count;
            }
            finally { ImmReleaseContext(window, context); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }
    [DllImport("imm32.dll")] private static extern nint ImmGetContext(nint window);
    [DllImport("imm32.dll", ExactSpelling = true)] private static extern int ImmGetCompositionStringW(nint context, uint index, nint buffer, uint bytes);
    [DllImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ImmReleaseContext(nint window, nint context);
}

internal sealed class GameWindowMessages : IKeyboundWindowMessages
{
    private readonly Win32InputApi guard = new();
    public bool IsForeground(nint window, out string error)
    {
        error = "";
        if (!guard.IsGameFocused(out error)) return false;
        if (window == 0 || GetForegroundWindow() != window || !OwnWindow(window))
        { error = "Only the current foreground game window may receive input."; return false; }
        return true;
    }
    public bool Send(nint window, KeyboundGameKey key, bool release, out string error)
    {
        error = "";
        if (key is not KeyboundGameKey.Return and not KeyboundGameKey.Control and not KeyboundGameKey.Numpad0)
        { error = "Unsupported key."; return false; }
        if (!OperatingSystem.IsWindows() || !OwnWindow(window)) { error = "Game window is unavailable."; return false; }
        if (!release && !IsForeground(window, out error)) return false;
        if (!release && (guard.HasPressedModifiers() || (GetAsyncKeyState((int)key) & 0x8000) != 0))
        { error = "Physical modifiers or the requested physical key are already pressed."; return false; }
        var message = release ? 0x0101u : 0x0100u;
        // Keep KeyKing's direct route on the game-window thread. A cleanup on a
        // different thread must not wait on a window thread that may be unloading us.
        if (GetWindowThreadProcessId(window, out _) == GetCurrentThreadId())
            SendMessage(window, message, (nint)(ushort)key, 0);
        else if (!PostMessage(window, message, (nint)(ushort)key, 0))
        { error = $"Game-window message queue refused the event (Win32 {Marshal.GetLastPInvokeError()})."; return false; }
        return true; // Message dispatch only; never a gameplay-success acknowledgment.
    }
    private static bool OwnWindow(nint window) => window != 0 && IsWindow(window)
        && GetWindowThreadProcessId(window, out var pid) != 0 && pid == (uint)Environment.ProcessId;
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessage(nint window, uint message, nint key, nint parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint key, nint parameter);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
