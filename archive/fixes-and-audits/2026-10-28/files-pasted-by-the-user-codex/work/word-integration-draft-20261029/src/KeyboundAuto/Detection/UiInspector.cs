using System.Diagnostics;
using System.Globalization;
using Dalamud.Game.Text.SeStringHandling;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace KeyboundAuto.Detection;

/// <summary>No native pointer dereferences or virtual game calls: lifecycle-owned structures are bounded copies.</summary>
internal sealed class UiInspector(Action<LiveTextInputBinding>? onTextInput = null, bool enableGameInputSchema = false)
{
    private readonly BoundedMemoryReader memory = new();
    private readonly InputContextInspector inputContext = new();
    private readonly record struct NodeLocation(nint PointerAddress, string ParentPath, bool ParentVisible);
    private readonly record struct Candidate(nint Address, AtkResNode Node, string Path, bool Visible);

    public unsafe UiSnapshot Capture(string name, nint address, long generation, DateTimeOffset now)
    {
        var started = Stopwatch.GetTimestamp();
        memory.Reset();
        var texts = new List<TextObservation>();
        var values = new List<ValueObservation>();
        var textInputs = new List<TextInputObservation>();
        var seen = new HashSet<nint>();
        var capReasons = new HashSet<string>(StringComparer.Ordinal);
        var inputIssues = new HashSet<string>(StringComparer.Ordinal);
        var failures = 0;
        var visited = 0;
        var skippedHiddenComponents = 0;
        var skippedHiddenNodes = 0;
        var duplicatePointers = 0;
        using var scheduler = new UiTraversalScheduler<NodeLocation>();

        if (!Read(address, out AtkUnitBase addon)) return Finish(0, false, "AtkUnitBase copy failed.");
        if (!addon.IsReady) return Finish(addon.Id, false, "Addon is not ready.");

        // Persistent-Addon values are separate from callback arguments. No target-state
        // semantics are assumed merely because an index is present in this array.
        if (addon.AtkValuesCount > 128) capReasons.Add("AtkValues128");
        var valueCount = Math.Min((int)addon.AtkValuesCount, 128);
        for (var i = 0; i < valueCount && WithinDeadline(); ++i)
        {
            if (!Read((nint)addon.AtkValues + i * sizeof(AtkValue), out AtkValue value)) break;
            var type = value.Type;
            switch (type)
            {
                case AtkValueType.Int: values.Add(new(i, type.ToString(), null, value.Int)); break;
                case AtkValueType.UInt: values.Add(new(i, type.ToString(), null, value.UInt)); break;
                case AtkValueType.Int64: values.Add(new(i, type.ToString(), null, value.Int64)); break;
                case AtkValueType.UInt64:
                    values.Add(new(i, type.ToString(), null, value.UInt64 <= long.MaxValue ? (long)value.UInt64 : null)); break;
                case AtkValueType.Bool: values.Add(new(i, type.ToString(), null, value.Bool ? 1 : 0)); break;
                case AtkValueType.Float:
                    values.Add(float.IsFinite(value.Float)
                        ? new(i, type.ToString(), null, null, Number: value.Float)
                        : new(i, type.ToString(), value.Float.ToString("R", CultureInfo.InvariantCulture), null));
                    break;
                case AtkValueType.String:
                case AtkValueType.ManagedString:
                case AtkValueType.ConstString:
                    if (memory.TryCString((nint)value.String.Value, out var bytes))
                    {
                        var decoded = Decode(bytes);
                        values.Add(new(i, type.ToString(), decoded.Text, null, Convert.ToHexString(bytes), decoded.Plain));
                    }
                    else { Failed(64); values.Add(new(i, type.ToString(), "<unreadable>", null, PlainText: false)); }
                    break;
                default: values.Add(new(i, type.ToString(), null, null)); break;
            }
        }

        AddLayer(addon.UldManager, "root", 0, addon.IsVisible);
        while (scheduler.NextDepth is { } depth && WithinDeadline())
        {
            var candidates = new List<Candidate>();
            var nodeLimitReached = false;
            // Discover this breadth-first level fairly across component groups. Each
            // unique node-header copy attempt counts toward the global cap.
            while (scheduler.TryTake(depth, out var location))
            {
                if (visited >= 256) { capReasons.Add("TotalNodes256"); nodeLimitReached = true; break; }
                if (!WithinDeadline()) break;
                if (!Read(location.PointerAddress, out nint ptr)) continue;
                if (ptr == 0) continue;
                if (!seen.Add(ptr)) { ++duplicatePointers; continue; }
                ++visited;
                if (!Read(ptr, out AtkResNode node)) continue;
                var visible = location.ParentVisible && TreeVisible(node);
                candidates.Add(new(ptr, node, $"{location.ParentPath}/{node.NodeId}", visible));
            }

            // Copy visible small-ID content before large-ID clone containers. Child
            // groups created here are still consumed round-robin at their depth.
            foreach (var candidate in UiTraversalScheduler<NodeLocation>.VisibleFirst(candidates, c => c.Visible, c => c.Node.NodeId))
            {
                var isComponent = (int)candidate.Node.Type >= 1000;
                if (!candidate.Visible)
                {
                    // Intentional diagnostic scope restriction, not truncation.
                    if (isComponent) { ++skippedHiddenNodes; ++skippedHiddenComponents; continue; }
                    if (candidate.Node.Type != NodeType.Text) { ++skippedHiddenNodes; continue; }
                    // Hidden standalone text may still be useful diagnostic data and
                    // is read after visible content; it is not counted as skipped.
                }
                if (!WithinDeadline()) break;
                if (candidate.Node.Type == NodeType.Text)
                {
                    if (!Read(candidate.Address, out AtkTextNode textNode)) continue;
                    var s = textNode.NodeText;
                    if (s.BufUsed is < 1 or > 4097 || s.BufUsed > s.BufSize)
                    { ++failures; capReasons.Add("TextBytes4096"); continue; }
                    if (!memory.TryBytes((nint)s.StringPtr.Value, (int)s.BufUsed, out var raw)) { Failed((int)s.BufUsed); continue; }
                    if (raw[^1] != 0) { ++failures; continue; }
                    var bytes = raw.AsSpan(0, raw.Length - 1).ToArray();
                    var decoded = Decode(bytes);
                    texts.Add(new(candidate.Path, candidate.Node.NodeId, candidate.Visible,
                        decoded.Text, Convert.ToHexString(bytes), decoded.Plain));
                }
                else if (isComponent)
                {
                    if (depth >= 3) { capReasons.Add("ComponentDepth3"); continue; }
                    if (visited >= 256) { capReasons.Add("TotalNodes256"); continue; }
                    if (Read(candidate.Address, out AtkComponentNode componentNode) &&
                        Read((nint)componentNode.Component, out AtkComponentBase component))
                    {
                        InspectTextInput(candidate, (nint)componentNode.Component, component);
                        AddLayer(component.UldManager, candidate.Path, depth + 1, candidate.Visible);
                    }
                }
            }
            if (nodeLimitReached) break;
        }
        return Finish(addon.Id, addon.IsVisible);

        UiSnapshot Finish(ushort id, bool visible, string initialError = "")
        {
            if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromMilliseconds(2)) capReasons.Add("Deadline2ms");
            if (memory.DeadlineReached) capReasons.Add("Deadline2ms");
            if (memory.LastFailureReason.Contains("96 KiB", StringComparison.Ordinal)) capReasons.Add("ByteBudget96KiB");
            var error = initialError.Length > 0 ? initialError : failures == 0 ? ""
                : $"{failures} bounded reads failed; no target trusted. {memory.LastFailureReason}";
            if (inputIssues.Count > 0) error = $"{error} {string.Join(' ', inputIssues.Order(StringComparer.Ordinal))}".Trim();
            var metrics = new UiCaptureMetrics(visited, skippedHiddenComponents, skippedHiddenNodes, duplicatePointers,
                failures, memory.BytesRead, memory.ByteBudgetRemaining, capReasons.Contains("Deadline2ms"),
                capReasons.Order(StringComparer.Ordinal).ToArray(), Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return new(name, id, generation, visible, now, texts, values, capReasons.Count > 0, error, metrics,
                TextInputs: textInputs);
        }

        void InspectTextInput(Candidate candidate, nint componentAddress, AtkComponentBase component)
        {
            // Component data has no type discriminator. Only the ULD component-info
            // structure is used for classification; no GetComponentType/native call.
            if (component.UldManager.BaseType != AtkUldManagerBaseType.Component) return;
            if (!Read((nint)component.UldManager.Objects, out AtkUldComponentInfo info)) return;
            if (info.ComponentType != ComponentType.TextInput) return;

            const string type = nameof(ComponentType.TextInput);
            var ownerNodeMatch = (nint)component.OwnerNode == candidate.Address;
            if (!ownerNodeMatch)
            {
                RejectInput("TextInput owner node does not match the current lifecycle node.");
                textInputs.Add(new(candidate.Path, type, false, false, null, null, false, null, null,
                    false, null, null, null, null, "OwnerNode mismatch; buffers were not read."));
                return;
            }
            if (!Read(componentAddress, out AtkComponentInputBase input))
            {
                textInputs.Add(new(candidate.Path, type, true, false, null, null, false, null, null,
                    false, null, null, null, null, "Bounded InputBase copy failed; buffers were not read."));
                return;
            }
            // Recheck the copied prefix too; do not follow buffers from a component
            // whose ownership changed between copies, or from a different addon.
            ownerNodeMatch = (nint)input.OwnerNode == candidate.Address;
            var ownerAddonMatch = (nint)input.OwnerAddon == address;
            if (!ownerNodeMatch || !ownerAddonMatch)
            {
                RejectInput("TextInput copied owner node/addon does not match this capture.");
                textInputs.Add(new(candidate.Path, type, ownerNodeMatch, ownerAddonMatch, null, null,
                    false, null, null, false, null, null, null, null,
                    "OwnerNode/OwnerAddon mismatch; buffers were not read."));
                return;
            }

            var raw = CopyInputString(input.RawString, "RawString");
            var evaluated = CopyInputString(input.EvaluatedString, "EvaluatedString");
            var status = raw.Error.Length == 0 && evaluated.Error.Length == 0
                ? "Bounded RawString/EvaluatedString copies; cursor/selection units unknown; IsActiveCandidate is not verified focus."
                : $"{raw.Error} {evaluated.Error} Cursor/selection units unknown; IsActiveCandidate is not verified focus.".Trim();
            nint externalInterface = 0;
            var focus = enableGameInputSchema && name == "KTGInput"
                ? inputContext.Capture(memory, componentAddress, candidate.Address, (nint)input.CollisionNode,
                    (nint)input.AtkTextNode, out externalInterface) : null;
            var editor = new TextInputObservation(candidate.Path, type, true, true, raw.Text, raw.Hex, raw.Plain,
                evaluated.Text, evaluated.Hex, evaluated.Plain, input.IsActive, input.CursorPos,
                input.SelectionStart, input.SelectionEnd, status,
                CallbackEventKind: input.CallbackEventKind, HasCallback: input.Callback != null, Focus: focus);
            textInputs.Add(editor);
            if (enableGameInputSchema && name == "KTGInput" && focus != null)
                onTextInput?.Invoke(new(address, componentAddress, candidate.Address, (nint)input.Callback,
                    externalInterface, generation, now, editor, focus));
        }

        (string? Text, string? Hex, bool Plain, string Error) CopyInputString(
            FFXIVClientStructs.FFXIV.Client.System.String.Utf8String value, string label)
        {
            if (value.BufUsed is < 1 or > 4097 || value.BufUsed > value.BufSize)
            {
                ++failures;
                capReasons.Add("TextInputBytes4096");
                var error = $"{label} length/capacity invalid; buffer not read.";
                inputIssues.Add(error);
                return (null, null, false, error);
            }
            if (!memory.TryBytes((nint)value.StringPtr.Value, (int)value.BufUsed, out var bytes))
            {
                Failed((int)value.BufUsed);
                var error = $"{label} bounded read failed.";
                inputIssues.Add(error);
                return (null, null, false, error);
            }
            if (bytes[^1] != 0)
            {
                RejectInput($"{label} lacks its declared terminator.");
                return (null, null, false, $"{label} lacks its declared terminator.");
            }
            var raw = bytes.AsSpan(0, bytes.Length - 1).ToArray();
            var decoded = Decode(raw);
            return (decoded.Text, Convert.ToHexString(raw), decoded.Plain, "");
        }

        void RejectInput(string error) { ++failures; inputIssues.Add(error); }

        bool WithinDeadline()
        {
            if (Stopwatch.GetElapsedTime(started) <= TimeSpan.FromMilliseconds(2)) return true;
            capReasons.Add("Deadline2ms");
            return false;
        }

        bool Read<T>(nint pointer, out T result) where T : unmanaged
        {
            if (memory.TryRead(pointer, out result)) return true;
            Failed(System.Runtime.CompilerServices.Unsafe.SizeOf<T>());
            return false;
        }

        void Failed(int requested)
        {
            ++failures;
            if (memory.DeadlineReached) capReasons.Add("Deadline2ms");
            if (requested > memory.ByteBudgetRemaining) capReasons.Add("ByteBudget96KiB");
            if (memory.LastFailureReason.Contains("4096-byte", StringComparison.Ordinal)) capReasons.Add("CStringBytes4096");
        }

        bool TreeVisible(AtkResNode node)
        {
            var ancestors = new HashSet<nint>();
            for (var ancestorDepth = 0; ancestorDepth < 32; ++ancestorDepth)
            {
                if ((node.NodeFlags & NodeFlags.Visible) == 0) return false;
                var parent = (nint)node.ParentNode;
                if (parent == 0) return true;
                if (!ancestors.Add(parent)) { ++failures; return false; }
                if (!Read(parent, out node)) return false;
            }
            capReasons.Add("AncestorDepth32");
            ++failures;
            return false;
        }

        void AddLayer(AtkUldManager uld, string parent, int depth, bool parentVisible)
        {
            if (depth > 3) { capReasons.Add("ComponentDepth3"); return; }
            if (uld.NodeListCount > 2048) { capReasons.Add("ImplausibleLayerCount"); return; }
            var count = Math.Min((int)uld.NodeListCount, 256);
            if (uld.NodeListCount > count) capReasons.Add("LayerNodes256");
            var listAddress = (nint)uld.NodeList;
            scheduler.AddVisibleGroup(depth, parentVisible, Enumerable.Range(0, count)
                .Select(i => new NodeLocation(listAddress + i * nint.Size, parent, parentVisible)));
        }
    }

    private static (string Text, bool Plain) Decode(byte[] raw)
    {
        if (ProbeText.TryPlainUtf8(raw, out var direct)) return (direct, true);
        try { return (SeString.Parse(raw).TextValue, false); }
        catch { return ("<invalid UTF-8/SeString>", false); }
    }
}
