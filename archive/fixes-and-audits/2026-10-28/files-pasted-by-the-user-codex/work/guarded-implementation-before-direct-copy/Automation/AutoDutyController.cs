using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KeyboundAuto.Detection;

namespace KeyboundAuto.Automation;

/// <summary>
/// Opt-in CN KTG registration/commence/result flow, adapted from the user-supplied
/// KeyKing behavior. This class sends no desktop keys: NPC interaction is an
/// injected, immediate-return operation whose owner releases its own key events.
/// Call Update on the Framework thread only. No action is performed by construction.
/// </summary>
internal sealed unsafe class AutoDutyController(
    IGameGui gui, IObjectTable objects, ITargetManager targets, IPartyList party,
    IClientState client, IFramework framework, Func<bool> hasGameFocus,
    Func<bool> tryInteract, Action<string>? log = null) : IDisposable
{
    private readonly BoundedMemoryReader memory = new();
    private readonly Dictionary<string, ActionStamp> sent = new(StringComparer.Ordinal);
    private readonly AutoDutyApplicationSchedule applicationSchedule = new();
    private DateTimeOffset lastCheck;
    private DateTimeOffset lastInteract;
    private DateTimeOffset npcWaitStarted;
    private DateTimeOffset submittedAt;
    private DateTimeOffset requestAt;
    private ushort requestAddonId;
    private int npcScanIndex;
    private bool enabledLastTick;
    private bool busy;
    private bool disposed;

    public string Status { get; private set; } = "自动排本关闭。";
    public bool HasWork => enabledLastTick && busy;
    public bool IsBusy => HasWork;

    private readonly record struct Window(string Name, nint Address, AtkUnitBase Copy);
    private readonly record struct Button(nint Address, nint OwnerNode, string Label);
    private sealed record ActionStamp(nint Address, ushort AddonId, string Signature);

    public void Update(bool enabled, DateTimeOffset now)
    {
        if (disposed) return;
        if (!enabled) { if (enabledLastTick) Stop(); return; }
        enabledLastTick = true;
        if (!framework.IsInFrameworkUpdateThread)
        { SetStatus("自动排本等待Framework线程。", false); return; }
        if (lastCheck != default && now < lastCheck)
        { Stop(); SetStatus("时钟回退，自动排本等待下一次更新。", false); return; }
        if (lastCheck != default && now - lastCheck < TimeSpan.FromMilliseconds(200)) return;
        lastCheck = now;
        busy = false;
        if (!client.IsLoggedIn || objects.LocalPlayer is null)
        { ClearFlow(); SetStatus("等待角色就绪。", false); return; }
        if (!hasGameFocus())
        { SetStatus("游戏未在前台，自动排本暂停。", false); return; }

        memory.Reset();
        try
        {
            // Results are allowed even while the old word/input UI is disappearing.
            if (TryWindow("KTGResult", out var result))
            {
                var ui = Scan(result);
                if (Find(ui.Buttons, "退出") is { } exit && CanAct(result, "退出"))
                {
                    if (Click(result, exit))
                    {
                        Mark(result, "退出"); ClearRequest(); npcWaitStarted = default;
                        SetStatus("已发送魔光键影结果页退出点击。", true);
                    }
                    else SetStatus("等待结果页退出按钮的有效点击事件。", true);
                }
                else SetStatus("等待魔光键影结果页退出按钮就绪。", true);
                return;
            }
            if (TryWindow("KTGEWord", out _) || TryWindow("KTGInput", out _))
            { ClearRequest(); SetStatus("小游戏进行中；自动排本不操作输入界面。", true); return; }

            var hasYesno = TryWindow("SelectYesno", out var yesno);
            var hasConfirm = TryWindow("ContentsFinderConfirm", out var confirm);
            var hasEnter = TryWindow("KTGEnterDialogue", out var enter);
            if (hasYesno)
            {
                if (memory.TryRead(yesno.Address, out AddonSelectYesno typed) &&
                    TryText((nint)typed.PromptText, out var prompt))
                {
                    var recent = requestAt != default && now >= requestAt && now - requestAt <= TimeSpan.FromSeconds(12);
                    var parent = requestAddonId != 0 &&
                        (yesno.Copy.ParentId == requestAddonId || yesno.Copy.HostId == requestAddonId);
                    if (AutoDutyPolicy.IsParticipationPrompt(prompt, recent, parent) &&
                        TryButton((nint)typed.YesButton, "是", out var yes) && CanAct(yesno, prompt))
                    {
                        if (Click(yesno, yes))
                        {
                            Mark(yesno, prompt); submittedAt = now;
                            SetStatus("已确认魔光键影参加提示。", true);
                        }
                        else SetStatus("参加提示已匹配，等待有效按钮事件。", true);
                    }
                    else SetStatus("未确认此是非提示属于本次魔光键影报名，保持不操作。", false);
                }
                else SetStatus("是非提示尚不可读，保持不操作。", false);
                return; // Never interact with NPC behind an unrelated modal dialog.
            }
            if (hasConfirm)
            {
                // Auto-duty is explicitly enabled by Update's caller. Match KeyKing's
                // actual commence flow: the SDK's visible/enabled CommenceButton is
                // authoritative here; a title scan can miss the modal's title or
                // consume the read deadline before the known button is inspected.
                if (memory.TryRead(confirm.Address, out AddonContentsFinderConfirm typed) &&
                    TryButton((nint)typed.CommenceButton, "出发", out var commence) && CanAct(confirm, "出发"))
                {
                    if (Click(confirm, commence))
                    {
                        Mark(confirm, "出发"); ClearRequest();
                        SetStatus("已发送出发窗口的出发按钮事件。", true);
                    }
                    else SetStatus("等待出发按钮的原始注册事件就绪。", true);
                }
                else SetStatus("等待出发窗口的可见、启用出发按钮。", true);
                return;
            }
            if (hasEnter)
            {
                var ui = Scan(enter);
                var application = Find(ui.Buttons, "申请参加") ?? Find(ui.Buttons, "参加");
                if (application is not null && applicationSchedule.CanSend(enter.Address, enter.Copy.Id, application.Value.Label, now) && Fresh(enter))
                {
                    // This callback number is the user-provided, working KeyKing
                    // registration protocol; it is not a guessed memory offset.
                    var value = new AtkValue { Type = AtkValueType.Int, Int = 0 };
                    // Unlike one-shot Yes/Commence/Exit buttons, an unanswered
                    // application window becomes eligible again after seven seconds.
                    sent.Remove(enter.Name);
                    applicationSchedule.MarkSent(enter.Address, enter.Copy.Id, application.Value.Label, now);
                    requestAt = submittedAt = now; requestAddonId = enter.Copy.Id;
                    ((AtkUnitBase*)enter.Address)->FireCallback(1u, &value);
                    SetStatus("已发送魔光键影申请回调；等待游戏确认。", true);
                }
                else SetStatus("等待魔光键影申请按钮就绪或窗口变化。", true);
                return;
            }
            if (submittedAt != default && now - submittedAt <= TimeSpan.FromSeconds(7))
            { SetStatus("等待魔光键影报名/匹配后续窗口。", true); return; }
            if (submittedAt != default) { submittedAt = default; requestAt = default; requestAddonId = 0; }
            if (!MayLeadRegistration())
            { npcWaitStarted = default; SetStatus("仅单人或队长自动联系报名登记员。", false); return; }
            if (lastInteract != default && now - lastInteract < TimeSpan.FromSeconds(1))
            { SetStatus("等待报名登记员交互响应。", true); return; }

            var target = targets.Target;
            if (target is { ObjectKind: ObjectKind.EventNpc } && target.IsValid() &&
                string.Equals(target.Name.TextValue, AutoDutyPolicy.RegistrationNpc, StringComparison.Ordinal) &&
                Near(target.Position))
            {
                // Reacquire by ID in this same Framework update; never retain wrappers.
                var id = target.GameObjectId;
                var current = objects.SearchById(id);
                if (current is { ObjectKind: ObjectKind.EventNpc } && current.GameObjectId == id &&
                    current.IsValid() && current.IsTargetable &&
                    current.Name.TextValue == AutoDutyPolicy.RegistrationNpc && Near(current.Position))
                {
                    npcWaitStarted = default;
                    if (tryInteract()) { lastInteract = now; SetStatus("已请求与报名登记员交互。", true); }
                    else SetStatus("报名登记员交互后端暂不可用。", false);
                }
                return;
            }
            if (npcWaitStarted == default)
            { npcWaitStarted = now; npcScanIndex = 0; SetStatus("等待3秒后查找附近报名登记员。", false); return; }
            if (now - npcWaitStarted < TimeSpan.FromSeconds(3)) return;
            var scanStart = Stopwatch.GetTimestamp();
            while (npcScanIndex < objects.Length && Stopwatch.GetElapsedTime(scanStart) < TimeSpan.FromMilliseconds(2))
            {
                var npc = objects[npcScanIndex++];
                if (npc is not { ObjectKind: ObjectKind.EventNpc } || !npc.IsValid() || !npc.IsTargetable ||
                    npc.Name.TextValue != AutoDutyPolicy.RegistrationNpc || !Near(npc.Position)) continue;
                targets.Target = npc;
                npcWaitStarted = default; npcScanIndex = 0;
                SetStatus("已选中附近报名登记员，等待下一次交互更新。", true);
                return;
            }
            if (npcScanIndex >= objects.Length)
            { npcWaitStarted = now; npcScanIndex = 0; SetStatus("未找到可交互的附近报名登记员。", false); }
        }
        catch (Exception ex)
        {
            SetStatus($"自动排本暂停本次更新：{ex.GetType().Name}。", false);
        }
    }

    public void Stop()
    {
        enabledLastTick = false; busy = false; lastCheck = lastInteract = npcWaitStarted = default;
        ClearFlow(); Status = "自动排本关闭；不再执行后续UI操作。";
    }

    public void Dispose() { Stop(); disposed = true; }

    private void ClearRequest() { submittedAt = requestAt = default; requestAddonId = 0; }
    private void ClearFlow() { ClearRequest(); sent.Clear(); applicationSchedule.Clear(); npcScanIndex = 0; }
    private void SetStatus(string value, bool hasWork)
    {
        busy = hasWork;
        if (Status == value) return;
        Status = value;
        try { log?.Invoke(value); } catch { /* Diagnostics cannot break the Framework update. */ }
    }

    private bool TryWindow(string name, out Window window)
    {
        window = default;
        var address = gui.GetAddonByName(name, 1).Address;
        if (address == 0) { ForgetWindow(name); return false; }
        if (!memory.TryRead(address, out AtkUnitBase addon)) return false;
        if (!addon.IsReady || !addon.IsVisible) { ForgetWindow(name); return false; }
        window = new(name, address, addon);
        return true;
    }

    private void ForgetWindow(string name)
    {
        sent.Remove(name);
        if (name == "KTGEnterDialogue") applicationSchedule.Clear();
    }

    private bool Fresh(Window window, bool requireUnblocked = true) => gui.GetAddonByName(window.Name, 1).Address == window.Address &&
        memory.TryRead(window.Address, out AtkUnitBase current) && current.Id == window.Copy.Id &&
        current.IsReady && current.IsVisible && (!requireUnblocked || current.NumBlockingAddons == 0);

    private bool CanAct(Window window, string signature) => !sent.TryGetValue(window.Name, out var old) ||
        old.Address != window.Address || old.AddonId != window.Copy.Id || old.Signature != signature;
    private void Mark(Window window, string signature) => sent[window.Name] = new(window.Address, window.Copy.Id, signature);

    private bool Near(Vector3 position)
    {
        var local = objects.LocalPlayer;
        return local != null && local.IsValid() && Vector3.DistanceSquared(local.Position, position) <= 36f;
    }

    private bool MayLeadRegistration()
    {
        var proxy = (nint)InfoProxyCrossRealm.Instance();
        if (proxy == 0 || !memory.TryRead(proxy, out InfoProxyCrossRealm cross)) return false;
        if (cross.IsInAllianceRaid || party.IsAlliance) return false;
        if (cross.IsInCrossRealmParty || cross.IsCrossRealm) return cross.IsPartyLeader;
        if (party.Length == 0) return true;
        var local = objects.LocalPlayer;
        if (local == null || !local.IsValid() || local.EntityId is 0 or 0xE0000000 || party.PartyLeaderIndex >= party.Length) return false;
        return party[(int)party.PartyLeaderIndex]?.EntityId == local.EntityId;
    }

    private bool TryText(nint pointer, out string text)
    {
        text = "";
        if (!memory.TryRead(pointer, out AtkTextNode node) || !Visible(node.AtkResNode)) return false;
        var value = node.NodeText;
        if (value.BufUsed is < 1 or > 4097 || value.BufUsed > value.BufSize ||
            !memory.TryBytes((nint)value.StringPtr.Value, (int)value.BufUsed, out var bytes) || bytes[^1] != 0) return false;
        var content = bytes.AsSpan(0, bytes.Length - 1).ToArray();
        if (ProbeText.TryPlainUtf8(content, out text)) return true;
        try { text = SeString.Parse(content).TextValue; return true; } catch { return false; }
    }

    private bool Visible(AtkResNode node)
    {
        var parents = new HashSet<nint>();
        for (var depth = 0; depth < 32; ++depth)
        {
            if ((node.NodeFlags & NodeFlags.Visible) == 0) return false;
            var parent = (nint)node.ParentNode;
            if (parent == 0) return true;
            if (!parents.Add(parent) || !memory.TryRead(parent, out node)) return false;
        }
        return false;
    }

    private bool TryButton(nint pointer, string expected, out Button button) =>
        TryAnyButton(pointer, out button) && button.Label == expected;

    private bool TryAnyButton(nint pointer, out Button button)
    {
        button = default;
        if (!memory.TryRead(pointer, out AtkComponentBase component) ||
            component.UldManager.BaseType != AtkUldManagerBaseType.Component ||
            !memory.TryRead((nint)component.UldManager.Objects, out AtkUldComponentInfo info) || info.ComponentType != ComponentType.Button ||
            !memory.TryRead(pointer, out AtkComponentButton typed) ||
            !memory.TryRead((nint)typed.OwnerNode, out AtkComponentNode owner) ||
            (nint)owner.Component != pointer || !Visible(owner.AtkResNode) ||
            (owner.AtkResNode.NodeFlags & NodeFlags.Enabled) == 0 ||
            !TryText((nint)typed.ButtonTextNode, out var label)) return false;
        button = new(pointer, (nint)typed.OwnerNode, label);
        return true;
    }

    private bool Click(Window window, Button button)
    {
        // A ready modal can report blocking addons while its actual button remains
        // enabled. The fresh instance and the button's own state govern dispatch.
        if (!Fresh(window, requireUnblocked: false) || !TryButton(button.Address, button.Label, out var current) ||
            current.OwnerNode != button.OwnerNode || !memory.TryRead(current.OwnerNode, out AtkComponentNode owner)) return false;
        var eventAddress = (nint)owner.AtkResNode.AtkEventManager.Event;
        if (eventAddress == 0 || !memory.TryRead(eventAddress, out AtkEvent evt)) return false;
        // Preserve the first event registered on this verified button, including
        // its original type/parameter. Native buttons can use SourceHandler and
        // other event types rather than ButtonClick; KeyKing forwards this same
        // event to the owning addon without inventing a replacement event type.
        ((AtkUnitBase*)window.Address)->ReceiveEvent(evt.State.EventType, unchecked((int)evt.Param), (AtkEvent*)eventAddress, null);
        return true;
    }

    private sealed record ScanResult(List<string> Texts, List<Button> Buttons);
    private ScanResult Scan(Window window)
    {
        var texts = new List<string>(); var buttons = new List<Button>();
        var groups = new Queue<(AtkUldManager Uld, int Depth)>(); groups.Enqueue((window.Copy.UldManager, 0));
        var seen = new HashSet<nint>();
        while (groups.TryDequeue(out var group) && seen.Count < 256)
        {
            if (group.Uld.NodeListCount > 2048) break;
            var nodes = new List<(nint Address, AtkResNode Node)>();
            for (var i = 0; i < Math.Min((int)group.Uld.NodeListCount, 256) && seen.Count < 256; ++i)
            {
                if (!memory.TryRead((nint)group.Uld.NodeList + i * nint.Size, out nint address)) return new(texts, buttons);
                if (address == 0 || !seen.Add(address) || !memory.TryRead(address, out AtkResNode node)) continue;
                nodes.Add((address, node));
            }
            foreach (var item in nodes.OrderBy(n => n.Node.NodeId))
            {
                if (!Visible(item.Node)) continue;
                if (item.Node.Type == NodeType.Text)
                {
                    if (TryText(item.Address, out var text)) texts.Add(text);
                }
                else if ((int)item.Node.Type >= 1000 && group.Depth < 3 &&
                    memory.TryRead(item.Address, out AtkComponentNode node) &&
                    memory.TryRead((nint)node.Component, out AtkComponentBase component))
                {
                    if (TryAnyButton((nint)node.Component, out var button) &&
                        button.Label is "申请参加" or "参加" or "退出") buttons.Add(button);
                    groups.Enqueue((component.UldManager, group.Depth + 1));
                }
            }
        }
        return new(texts, buttons);
    }

    private static Button? Find(IEnumerable<Button> buttons, string label)
    {
        foreach (var button in buttons) if (button.Label == label) return button;
        return null;
    }
}
