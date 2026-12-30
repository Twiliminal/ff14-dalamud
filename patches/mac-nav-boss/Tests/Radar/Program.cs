using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using BossMod;
using Dalamud.Bindings.ImGui;

// Optional headless test on Windows x64 or in a separate Wine prefix.
// Uses the real MiniArena.Border vertices, without a game process or GPU backend.
if (args.Length != 2)
    throw new ArgumentException("Pass the Dalamud and staged BossMod directories.");
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (var dir in args)
    {
        var file = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(file))
            return context.LoadFromAssemblyPath(file);
    }
    return null;
};
Run();

[MethodImpl(MethodImplOptions.NoInlining)]
static unsafe void Run()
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
        foreach (bool square in new[] { false, true })
        foreach (bool reserve in new[] { true, false })
        foreach (bool main in new[] { false, true })
        {
            var cfg = new BossModuleConfig { AddSlackForRotations = reserve, ShowCardinals = false };
            var arena = new MiniArena(cfg, new WPos(79, 278),
                square ? new ArenaBoundsSquare(40, 0.5f) : new ArenaBoundsCircle(40, 0.5f));
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(new(15, 36));
            ImGui.SetNextWindowSize(new(429, 532));
            if (!ImGui.Begin("Radar###Boss module", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
                throw new Exception("Window collapsed");
            var window = ImGui.GetWindowPos();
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

            var expected = main && !square ? new Vector2(214.5f, 266) : cursor + new Vector2(reserve ? 245 : 170);
            var center = (min + max) * 0.5f;
            Console.WriteLine($"square={square} reserve={reserve} main={main} center={center} border={min}..{max}");
            if (count == 0 || Vector2.Distance(center, expected) > 0.1f || arena.ScreenHalfSize != 150 ||
                Vector2.Distance(max - min, new Vector2(304)) > 1f ||
                (main && !square && (min.X < 0 || min.Y < cursor.Y || max.X > 429 || max.Y > 532)))
                throw new Exception("Unexpected radar border");
        }
        Console.WriteLine("PASS");
    }
    finally
    {
        ImGui.DestroyContext(ctx);
    }
}
