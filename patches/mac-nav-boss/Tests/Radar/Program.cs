using System.Collections;
using System.Numerics;
using BossMod.Dawntrail.Foray.FATE.Ropross;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using BossMod;
using Dalamud.Bindings.ImGui;

// Optional headless test on Windows x64 or in a separate Wine prefix.
// Uses the real MiniArena.Border vertices, without a game process or GPU backend.
if (args.Length != 3)
    throw new ArgumentException("Pass the Dalamud, staged BossMod and CN sqpack directories.");
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (var dir in args.Take(2))
    {
        var file = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(file))
            return context.LoadFromAssemblyPath(file);
    }
    return null;
};
try { Run(args[2]); }
catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }

[MethodImpl(MethodImplOptions.NoInlining)]
static unsafe void Run(string sqpack)
{
    var ctx = ImGui.CreateContext();
    try
    {
        ImGui.SetCurrentContext(ctx);
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DisplaySize = new(1920, 1080);
        io.DeltaTime = 1f / 60;
        io.FontGlobalScale = 1;
        if (!io.Fonts.Build())
            throw new Exception("Fonts unavailable");

        var start = typeof(BossModule).GetMethod("BeginMainRadar", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("Build the centered radar patch first.");
        foreach (var size in new[] { new Vector2(334, 393), new Vector2(429, 532) })
        foreach (bool reserve in new[] { true, false })
        foreach (bool main in new[] { false, true })
        {
            var cfg = new BossModuleConfig { AddSlackForRotations = reserve, ShowCardinals = false };
            var arena = new MiniArena(cfg, new WPos(79, 278),
                new ArenaBoundsCircle(40, 0.5f));
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(new(15, 36));
            ImGui.SetNextWindowSize(size);
            if (!ImGui.Begin("Radar###Boss module", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
                throw new Exception("Window collapsed");
            var window = ImGui.GetWindowPos();
            var title = ImGui.GetFrameHeight();
            var cursor = new Vector2(8, 110);
            ImGui.SetCursorScreenPos(window + cursor);
            if (main)
                start.Invoke(null, [arena, default(Angle)]);
            else
                arena.Begin(default);
            var list = ImGui.GetWindowDrawList();
            var first = list.VtxBuffer.Size;
            arena.Border(0xffffffff);
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            for (var i = first; i < list.VtxBuffer.Size; ++i)
            {
                var p = list.VtxBuffer.Data[i].Pos - window;
                min = Vector2.Min(p, min);
                max = Vector2.Max(p, max);
            }
            var count = list.VtxBuffer.Size - first;
            arena.End();
            ImGui.End();
            ImGui.Render();

            var expected = main ? new Vector2(size.X / 2, title + 153) : cursor + new Vector2(reserve ? 245 : 170);
            var center = (min + max) * 0.5f;
            Console.WriteLine($"size={size} reserve={reserve} main={main} center={center} border={min}..{max}");
            if (count == 0 || Vector2.Distance(center, expected) > 0.1f || arena.ScreenHalfSize != 150 ||
                Vector2.Distance(max - min, new Vector2(304)) > 1f ||
                (main && (min.X < 0 || min.Y < title || min.Y > title + 2 || max.X > size.X || max.Y > size.Y)))
                throw new Exception("Unexpected radar border");
        }
        FullDraw(sqpack);
        Console.WriteLine("PASS");
    }
    finally
    {
        ImGui.DestroyContext(ctx);
    }
}

[MethodImpl(MethodImplOptions.NoInlining)]
static unsafe void FullDraw(string sqpack)
{
    // Match the live 22-point title bar and 20-point row spacing.
    var style = ImGui.GetStyle();
    style.FramePadding.Y = 4.5f;
    style.ItemSpacing.Y = 7;
    var draw = typeof(BossModule).GetMethod("DrawMainRadar", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingMethodException("Main window entry missing");
    var logger = typeof(Service).GetProperty("PluginLog")!;
    logger.SetValue(null, DispatchProxy.Create(logger.PropertyType, typeof(NullLog)));
    Service.Config = new ConfigRoot(new FileInfo(Path.Combine(Path.GetTempPath(), "radar-" + Guid.NewGuid() + ".json")));
    var nodes = (IDictionary)typeof(ConfigRoot).GetField("_nodes", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Service.Config)!;
    foreach (var config in typeof(BossModule).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(ConfigNode))))
        nodes[config] = null;
    using var game = new Lumina.GameData(sqpack, new Lumina.LuminaOptions { DefaultExcelLanguage = Lumina.Data.Language.ChineseSimplified });
    Service.LuminaGameData = game;
    var world = new WorldState(1000, "radar");
    world.Frame = new(new DateTime(2026, 12, 31), 0, 0, 0, 0, 1);
    world.Execute(new ActorState.OpCreate(1, 18135, 0, 0, "Ropross", 0, ActorType.Enemy, Class.PLD, 100,
        new(-231, 0, 252, 0), 1, new(10000, 10000, 0, 10000, 10000), true, false, 0, 0));
    world.Execute(new ActorState.OpCreate(2, 0, 0, 0, "Player", 0, ActorType.Player, Class.PLD, 100,
        new(-220, 0, 252, 0), 1, new(10000, 10000, 0, 10000, 10000), true, true, 0, 0));
    world.Execute(new PartyState.OpModify(0, new(0, 2, false, default)));
    var info = BossModuleRegistry.Info.Build(typeof(Ropross)) ?? throw new Exception("Missing Ropross data");
    var target = world.Actors.Find(1)!;
    target.InCombat = true;
    using var module = new Ropross(new(world, target, info));
    module.Update();
    if (module.StateMachine.ActiveState == null || module.Components.Count == 0)
        throw new Exception("Ropross did not start");
    Console.WriteLine($"Ropross active with {module.Components.Count} components");
    module.ActivateComponent<TestAlert>();
    var alert = module.FindComponent<TestAlert>()!;
    var cfg = module.WindowConfig;
    cfg.TextHintLines = 4;
    cfg.ShowPlayerHints = cfg.ShowGlobalHints = cfg.ShowMechanicTimers = true;
    cfg.ShowCardinals = cfg.TrishaMode = false;
    cfg.AddSlackForRotations = true;
    foreach (var size in new[] { new Vector2(334, 393), new Vector2(351, 446), new Vector2(429, 532) })
    foreach (var square in new[] { false, true })
    foreach (var text in new[] { true, false })
    foreach (var personal in new[] { false, true })
    foreach (var global in new[] { false, true })
    {
        module.Arena.Bounds = square ? new ArenaBoundsSquare(40) : new ArenaBoundsCircle(40);
        alert.Personal = personal;
        alert.Global = global;
        ImGui.NewFrame();
        ImGui.SetNextWindowPos(new(15, 36));
        ImGui.SetNextWindowSize(size);
        ImGui.Begin("Ropross###Boss module", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        var window = ImGui.GetWindowPos();
        var title = ImGui.GetFrameHeight();
        var list = ImGui.GetWindowDrawList();
        var first = list.VtxBuffer.Size;
        draw.Invoke(module, [default(Angle), 0, text, true, null]);
        var center = module.Arena.ScreenCenter - window;
        float warning = float.MaxValue;
        float warningX = float.MaxValue;
        float warningEnd = float.MinValue;
        for (int i = first; i < list.VtxBuffer.Size; ++i)
        {
            var v = list.VtxBuffer.Data[i];
            if (v.Col != ArenaColor.Danger) continue;
            warning = MathF.Min(warning, v.Pos.Y - window.Y);
            warningX = MathF.Min(warningX, v.Pos.X - window.X);
            warningEnd = MathF.Max(warningEnd, v.Pos.Y - window.Y);
        }
        ImGui.End();
        ImGui.Render();
        if (!square && text && personal)
            Console.WriteLine($"size={size} circle={center} global={global} warning=({warningX}, {warning}..{warningEnd})");
        if (!square && (MathF.Abs(center.X - size.X / 2) > 0.1f || MathF.Abs(center.Y - title - 153) > 0.1f))
            throw new Exception("Map moved with alerts");
        if (square && MathF.Abs(center.X - 253) > 0.1f)
            throw new Exception("Square map was repositioned");
        if (!square && text && personal &&
            (warning < center.Y + 130 || warningX < 0 || warningX > 16 || warning >= size.Y || warningEnd >= size.Y))
            throw new Exception("Missing footer alert");
        if (!square && (!text || !personal) && warning != float.MaxValue)
            throw new Exception("Unexpected personal hint");
        if (!square && text && personal && !global && warning < center.Y + 152)
            throw new Exception("A single warning must fit below the border");
    }
}

public sealed class TestAlert(BossModule module) : BossComponent(module)
{
    public bool Personal, Global;
    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (Personal) hints.Add("Leave the danger area!", true);
    }
    public override void AddGlobalHints(GlobalHints hints)
    {
        if (Global) hints.Add("Global");
    }
}

public class NullLog : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.ReturnType is { IsValueType: true } rt && rt != typeof(void) ? Activator.CreateInstance(rt) : null;
}
