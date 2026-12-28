using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using BossMod;
using Z = BossMod.Dawntrail.Trial.T04Zelenia;
using N = BossMod.Dawntrail.Trial.T05Necron;

string directory = Path.GetFullPath(args[0]);
string dalamud = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (string root in new[]
    {
        directory,
        dalamud
    })
    {
        string file = Path.Combine(root, name.Name + ".dll");
        if (File.Exists(file))
            return context.LoadFromAssemblyPath(file);
    }

    return null;
};
Runner.Run(args[2]);
public class NullLogProxy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.ReturnType is { IsValueType: true } rt && rt != typeof(void) ? Activator.CreateInstance(rt) : null;
}

internal static class Runner
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run(string sqpack)
    {
        var logger = typeof(Service).GetProperty("PluginLog")!;
        logger.SetValue(null, DispatchProxy.Create(logger.PropertyType, typeof(NullLogProxy)));
        Service.Config = new ConfigRoot(new FileInfo(Path.Combine(Path.GetTempPath(), "bossmod-compat-test-" + Guid.NewGuid() + ".json")));
        var nodes = (IDictionary)typeof(ConfigRoot).GetField("_nodes", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Service.Config)!;
        foreach (var config in typeof(BossModule).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(ConfigNode))))
            nodes[config] = null;
        using var game = new Lumina.GameData(sqpack, new Lumina.LuminaOptions { DefaultExcelLanguage = Lumina.Data.Language.ChineseSimplified });
        Service.LuminaGameData = game;
        var models = new Dictionary<Type, uint>
        {
            {
                typeof(Z.T04Zelenia),
                1030
            },
            {
                typeof(N.T05Necron),
                1061
            }
        };
        BossModuleRegistry.Reload([], [typeof(Z.T04Zelenia).Assembly]);
        foreach ((Type type, uint cfc) in models)
        {
            var info = BossModuleRegistry.Info.Build(type) ?? throw new InvalidOperationException(type.FullName);
            if (info.GroupID != cfc || info.Incomplete)
                throw new InvalidOperationException($"Wrong CFC registration for {cfc}");
            using var fixture = new Fixture(type);
            if (fixture.Module.StateMachine.ActiveState == null || fixture.Module.Components.Count == 0)
                throw new InvalidOperationException($"No active module for {cfc}");
            _ = fixture.Module.CalculateHintsForRaidMember(0, fixture.Player);
            _ = fixture.Module.CalculateGlobalHints();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                type = type.FullName,
                group = info.GroupID,
                oid = info.PrimaryActorOID,
                active = fixture.Module.StateMachine.ActiveState != null,
                components = fixture.Module.Components.Count,
                moduleAssembly = type.Assembly.GetName().Version!.ToString()
            }));
        }
    }
}

internal sealed class Fixture : IDisposable
{
    public readonly WorldState World = new(1000, "offline-regression");
    public readonly BossModule Module;
    public readonly Actor Boss;
    public readonly Actor Player;
    public Fixture(Type type)
    {
        World.Frame = new(new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc), 0, 0, 0, 0, 1);
        var info = BossModuleRegistry.Info.Build(type)!;
        Boss = Create(0x5001, info.PrimaryActorOID, ActorType.Enemy, new(100, 100));
        Boss.InCombat = true;
        _ = Create(0x5002, 0x233C, ActorType.Enemy, new(100, 100));
        _ = Create(0x5003, 0x233C, ActorType.Enemy, new(100, 100));
        for (var i = 0; i < 8; i++)
        {
            var p = Create((ulong)(0x6000 + i), 0, ActorType.Player, new(100 + i * 2, 100));
            World.Execute(new PartyState.OpModify(i, new(0, p.InstanceID, false, default)));
        }

        Player = World.Party[0]!;
        Module = info.ModuleFactory(new(World, Boss, info));
        Module.Update();
    }

    public Actor Create(ulong id, uint oid, ActorType type, WPos position)
    {
        World.Execute(new ActorState.OpCreate(id, oid, 0, 0, "synthetic", 0, type, Class.PLD, 100, new(position.X, 0, position.Z, 0), 1, new(10000, 10000, 0, 10000, 10000), true, type == ActorType.Player, 0, 0));
        return World.Actors.Find(id)!;
    }

    public void Dispose() => Module.Dispose();
}
