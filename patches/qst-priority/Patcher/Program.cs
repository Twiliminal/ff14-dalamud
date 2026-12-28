using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;

try { Run(args); return 0; }
catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }

static void Run(string[] args)
{
    const string sha = "07da7389190e06c3490d10842a0da20baa1b7c767bc19a2427eda819dc958eb0";
    const string v6410 = "050104115b1bfdbdb7bcdc70718eae750442ccdc343b937c393faaa6eb7367d6";
    const string v6409 = "7770233adaf319bf0fde1ab0510778b58f4ec25dee62151c7fe75b47295e39a8";
    const string helper = "QstPriority";
    if (args.Length is not (2 or 3)) throw new ArgumentException("Questionable.dll output-dir [QstPriority.dll]");
    var input = Path.GetFullPath(args[0]);
    var output = Path.GetFullPath(Path.Combine(args[1], "Questionable.dll"));
    var digest = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(input)));
    if (output.Equals(input, StringComparison.OrdinalIgnoreCase) || digest is not (sha or v6409 or v6410))
        throw new InvalidDataException("Expected the verified CN 6401 guard build or original CN 6409/6410 and a separate output directory.");
    using var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
    resolver.AddSearchDirectory(Environment.GetEnvironmentVariable("DALAMUD_HOME")!);
    using var asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = resolver });
    var m = asm.MainModule;
    if (digest is v6409 or v6410) Credits.Attach(m);
    if (asm.Name.HasPublicKey || !m.AssemblyReferences.Any(a => a.Name == "QuestionableCreditsGuard"))
        throw new InvalidDataException("Unexpected assembly");
    var friend = new CustomAttribute(m.ImportReference(typeof(InternalsVisibleToAttribute).GetConstructor([typeof(string)])!));
    friend.ConstructorArguments.Add(new CustomAttributeArgument(m.TypeSystem.String, helper));
    asm.CustomAttributes.Add(friend);
    if (args.Length == 3)
    {
        using var runtime = AssemblyDefinition.ReadAssembly(args[2]);
        if (runtime.Name.Name != helper || runtime.Name.Version != new Version(1,0,0,0))
            throw new InvalidDataException("Unexpected helper");
        var entry = runtime.MainModule.GetType("QstPriority.Entry");
        var controller = m.GetType("Questionable.Controller.QuestController");
        var update = controller.Methods.Single(x => x.Name == "Update" && !x.HasParameters);
        var il = update.Body.GetILProcessor();
        var first = update.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
        foreach (var name in new[] {"_questFunctions", "_questRegistry", "_clientState", "_condition", "_logger", "_configuration"})
        {
            il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(first, il.Create(OpCodes.Ldfld, controller.Fields.Single(x => x.Name == name)));
        }
        il.InsertBefore(first, il.Create(OpCodes.Call, m.ImportReference(entry.Methods.Single(x => x.Name == "Tick"))));
        // The native picker still applies quest unlock and completion checks on load.
        var presets = m.GetType("Questionable.Windows.PriorityWindow").Methods.Single(x => x.Name == "GetOrCreateBuiltInPresets");
        var store = presets.Body.Instructions.Single(i => i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).Name == "_builtInPresets");
        il = presets.Body.GetILProcessor();
        il.InsertBefore(store, il.Create(OpCodes.Dup));
        il.InsertBefore(store, il.Create(OpCodes.Call, m.ImportReference(entry.Methods.Single(x => x.Name == "AddPreset"))));
    }
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    asm.Write(output);
    using var check = AssemblyDefinition.ReadAssembly(output);
    Console.WriteLine($"{check.Name} / {(args.Length == 2 ? "reference only" : "priority 1.0.3")} / {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(output)))}");
}
