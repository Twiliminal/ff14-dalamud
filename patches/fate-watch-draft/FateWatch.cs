using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace visland.Gathering;

// Records the server-wide boss FATEs (Odin, Behemoth, ...) to a log file:
// - every chat line (Sonar relays included) that mentions one of them, with its map link
// - the FATE itself when it's active in the zone the player is in
public unsafe class FateWatch : IDisposable {
    public static readonly uint[] FateIds = [
        .. Enumerable.Range(196, 12).Select(i => (uint)i), 505, 506, .. Enumerable.Range(902, 6).Select(i => (uint)i),
        .. Enumerable.Range(1103, 6).Select(i => (uint)i), 1431, 1432, 1464, 1763, 1855, 1871, 1922,
    ];

    private readonly HashSet<uint> _ids = [.. FateIds];
    private readonly List<string> _names;
    private readonly string _file;
    private readonly HashSet<string> _recent = [];
    private long _nextScan;

    public FateWatch() {
        var sheet = Service.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Fate>();
        _names = [.. FateIds.Select(id => sheet.TryGetRow(id, out var r) ? r.Name.ExtractText() : "")
            .Where(n => n.Length > 0).Distinct()];
        _file = Path.Combine(Service.Interface.ConfigDirectory.FullName, "big-fate-log.txt");
        Service.ChatGui.ChatMessage += OnChat;
        Service.Framework.Update += OnUpdate;
        Write($"开始记录 {_names.Count} 种全服大型 FATE：{string.Join("、", _names)}");
    }

    public void Dispose() {
        Service.ChatGui.ChatMessage -= OnChat;
        Service.Framework.Update -= OnUpdate;
    }

    private void Write(string line) {
        var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}";
        Service.Log.Info($"[FateWatch] {line}");
        try { File.AppendAllText(_file, text + Environment.NewLine); }
        catch (Exception ex) { Service.Log.Error($"[FateWatch] write failed: {ex.Message}"); }
    }

    private void OnChat(Dalamud.Game.Chat.IHandleableChatMessage msg) {
        try {
            var type = msg.LogKind;
            var sender = msg.Sender;
            var message = msg.Message;
            var text = message.TextValue;
            var name = _names.FirstOrDefault(text.Contains);
            if (name == null) return;
            var link = message.Payloads.OfType<MapLinkPayload>().FirstOrDefault();
            var where = link != null ? $" 坐标：{link.PlaceName} ({link.XCoord:F1}, {link.YCoord:F1})" : "";
            var line = $"[聊天/{type}] {sender.TextValue} {text}{where}";
            if (_recent.Add(line))
                Write(line);
        }
        catch (Exception ex) {
            Service.Log.Error($"[FateWatch] chat handler failed: {ex.Message}");
        }
    }

    private void OnUpdate(IFramework _) {
        var now = Environment.TickCount64;
        if (now < _nextScan) return;
        _nextScan = now + 5000;
        var fm = FateManager.Instance();
        if (fm == null) return;
        foreach (var ctx in fm->Fates) {
            if (ctx.Value == null || !_ids.Contains(ctx.Value->FateId)) continue;
            var f = ctx.Value;
            var key = $"zone:{Service.ClientState.TerritoryType}:{f->FateId}:{f->State}";
            if (_recent.Add(key))
                Write($"[本地图] {f->Name} (FATE {f->FateId}) 状态={f->State} 进度={f->Progress}% 地图={Service.ClientState.TerritoryType}");
        }
        if (_recent.Count > 500) _recent.Clear();
    }
}
