using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace DiagnosticControl;

public sealed class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IFramework framework;
    private readonly ICommandManager commands;
    private readonly IClientState clientState;
    private readonly string directory;
    private long frames;
    private long nextPoll;
    private long nextHeartbeat;
    private int lastSequence;
    private int inUpdate;
    private bool disposed;
    private string? lastInvalidHash;
    private DiagnosticCommand? pending;
    private long pendingStart;

    public Plugin(IDalamudPluginInterface pluginInterface, IFramework framework, ICommandManager commands, IClientState clientState)
    {
        this.pluginInterface = pluginInterface; this.framework = framework; this.commands = commands; this.clientState = clientState;
        directory = CommandPolicy.ValidateScope(pluginInterface.ConfigDirectory.FullName);
        string checkpoint = Path.Combine(directory, "checkpoint.json");
        CommandPolicy.RegularFileIfExists(checkpoint);
        if (File.Exists(checkpoint))
        {
            if (new FileInfo(checkpoint).Length > 4096) throw new InvalidDataException("checkpoint_too_large");
            using var data = JsonDocument.Parse(File.ReadAllText(checkpoint));
            lastSequence = data.RootElement.GetProperty("lastSequence").GetInt32();
            if (lastSequence is < 0 or > 1000000) throw new InvalidDataException("invalid_checkpoint");
        }
        Append(new { kind = "started", lastSequence, officialTemporaryCommandsOnly = true });
        framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        disposed = true; framework.Update -= OnUpdate;
        try { Append(new { kind = "disposed", frame = frames, lastSequence }); } catch { }
    }

    private void OnUpdate(IFramework _)
    {
        if (disposed || Interlocked.Exchange(ref inUpdate, 1) != 0) return;
        try
        {
            frames++;
            long now = Stopwatch.GetTimestamp();
            if (pending != null)
            {
                bool? loaded = Loaded(pending.Plugin);
                if (loaded == pending.DesiredLoaded) Finish("completed", loaded);
                else if (Stopwatch.GetElapsedTime(pendingStart, now).TotalSeconds >= pending.TimeoutSeconds) Finish("timeout", loaded);
            }
            if (pending == null && now >= nextPoll)
            {
                nextPoll = now + Stopwatch.Frequency / 2;
                if (commands.Commands.ContainsKey("/xlenableplugintemp") && commands.Commands.ContainsKey("/xldisableplugintemp")) Poll();
            }
            if (now >= nextHeartbeat)
            {
                nextHeartbeat = now + Stopwatch.Frequency;
                Atomic("heartbeat.json", new { utc = DateTimeOffset.UtcNow, frame = frames, isLoggedIn = clientState.IsLoggedIn, lastSequence,
                    pendingSequence = pending?.Sequence, pendingPlugin = pending?.Plugin,
                    commandsReady = commands.Commands.ContainsKey("/xlenableplugintemp") && commands.Commands.ContainsKey("/xldisableplugintemp"),
                    plugins = pluginInterface.InstalledPlugins.Where(p => CommandPolicy.AllowedPlugins.Contains(p.InternalName)).Select(p => new { plugin = p.InternalName, loaded = p.IsLoaded }).ToArray() });
            }
        }
        catch { try { Append(new { kind = "controller_error", frame = frames, lastSequence }); } catch { } }
        finally { Volatile.Write(ref inUpdate, 0); }
    }

    private bool? Loaded(string name)
    {
        var plugin = pluginInterface.InstalledPlugins.FirstOrDefault(p => p.InternalName == name);
        return plugin?.IsLoaded;
    }

    private void Poll()
    {
        string path = Path.Combine(directory, "commands.json");
        CommandPolicy.RegularFileIfExists(path);
        if (!File.Exists(path)) return;
        if (new FileInfo(path).Length > CommandPolicy.MaxBytes) { InvalidDocument("oversize"); return; }
        string text = File.ReadAllText(path);
        IReadOnlyList<DiagnosticCommand> document;
        try { document = CommandPolicy.Parse(text); }
        catch { InvalidDocument(Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))); return; }
        lastInvalidHash = null;
        var command = document.FirstOrDefault(c => c.Sequence > lastSequence);
        if (command == null) return;
        lastSequence = command.Sequence;
        // Persist intent before dispatch: a process restart/reload never replays it.
        Atomic("checkpoint.json", new { lastSequence, state = "dispatching" });
        bool? before = Loaded(command.Plugin);
        if (before == null) { Append(new { kind = "not_registered", command.Sequence, command.Action, command.Plugin, frame = frames }); return; }
        if (before == command.DesiredLoaded) { Append(new { kind = "already_in_requested_state", command.Sequence, command.Action, command.Plugin, frame = frames }); return; }
        pending = command; pendingStart = Stopwatch.GetTimestamp();
        Append(new { kind = "dispatching", command.Sequence, command.Action, command.Plugin, frame = frames });
        bool accepted;
        try { accepted = commands.ProcessCommand(command.OfficialCommand); }
        catch { Finish("dispatch_exception", Loaded(command.Plugin)); return; }
        Append(new { kind = "command_accepted", command.Sequence, command.Action, command.Plugin, accepted, frame = frames,
            note = "accepted means routed, not loaded; completion is observed separately" });
        if (!accepted) Finish("command_not_handled", Loaded(command.Plugin));
    }

    private void Finish(string result, bool? observedLoaded)
    {
        var command = pending!;
        Append(new { kind = result, command.Sequence, command.Action, command.Plugin, observedLoaded, frame = frames });
        Atomic("checkpoint.json", new { lastSequence, state = result }); pending = null;
    }

    private void InvalidDocument(string hash)
    {
        if (hash == lastInvalidHash) return;
        lastInvalidHash = hash; Append(new { kind = "invalid_document", frame = frames });
    }

    private void Append(object value)
    {
        string path = Path.Combine(directory, "events.jsonl");
        CommandPolicy.RegularFileIfExists(path);
        if (File.Exists(path) && new FileInfo(path).Length > 1048576) throw new IOException("journal_limit");
        File.AppendAllText(path, JsonSerializer.Serialize(value) + "\n");
    }

    private void Atomic(string filename, object value)
    {
        string target = Path.Combine(directory, filename); CommandPolicy.RegularFileIfExists(target);
        string temporary = Path.Combine(directory, filename + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(file, value); file.Flush(flushToDisk: true); }
            File.Move(temporary, target, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
