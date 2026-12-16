using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 3)
    throw new ArgumentException("Usage: Patcher original-Dalamud.dll Helper.dll candidate-Dalamud.dll");

string original = Path.GetFullPath(args[0]);
string candidate = Path.GetFullPath(args[2]);
if (original == candidate || Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(original))) !=
    "e5ffe79c8565ee6a58426ec9041647c1847d7fe1d8732414ee58c5beb1f888c1")
    throw new InvalidOperationException("Expected the original 15.0.4.0 and a separate output path.");

using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(original)!);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(Task).Assembly.Location)!);
using var module = ModuleDefinition.ReadModule(original, new ReaderParameters { InMemory = true, AssemblyResolver = resolver });
using var helper = ModuleDefinition.ReadModule(args[1]);
var originalMethods = module.GetTypes().SelectMany(type => type.Methods).ToArray();
var nativeCalls = originalMethods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
    .Select(i => i.Operand).OfType<MethodReference>().ToArray();
var manager = module.GetType("Dalamud.Plugin.Internal.PluginManager");
var framework = module.GetType("Dalamud.Game.Framework");
var frameworkInterface = module.GetType("Dalamud.Plugin.Services.IFramework");
var client = module.GetType("Dalamud.Game.ClientState.ClientState");
var start = manager.Methods.Single(m => m.Name == "LoadAndStartLoadSyncPlugins");
var loadAll = manager.Methods.Single(m => m.Name == "LoadAllPlugins");
var task = loadAll.ReturnType;
var dispose = manager.Methods.Single(m => m.Name.EndsWith(".DisposeService", StringComparison.Ordinal));
var isSafeMode = manager.Methods.Single(m => m.Name == "get_SafeMode");
var log = manager.Fields.Single(f => f.Name == "Log");
var bootLog = start.Body.Instructions.Single(i => Equals(i.Operand, "Boot load started"));
var emptyLogArgs = (MethodReference)bootLog.Next.Operand;
var info = (MethodReference)bootLog.Next.Next.Operand;
if (emptyLogArgs.Name != "Empty" || info.Name != "Information" || info.Parameters.Count != 2)
    throw new InvalidOperationException("Unexpected startup log signature.");

MethodReference Service(TypeDefinition type, string name, int parameterCount = 0)
{
    var open = module.GetType("Dalamud.Service`1");
    var method = open.Methods.Single(m => m.Name == name && m.Parameters.Count == parameterCount);
    var closed = new GenericInstanceType(open);
    closed.GenericArguments.Add(type);
    var reference = new MethodReference(name, method.ReturnType, closed) { HasThis = method.HasThis };
    foreach (var p in method.Parameters) reference.Parameters.Add(new ParameterDefinition(p.ParameterType));
    return reference;
}

var gate = ImportHelper();
var gateField = new FieldDefinition("deferredPluginBoot", FieldAttributes.Private, gate);
manager.Fields.Add(gateField);

var characterReady = AddMethod(client, "IsReadyForDeferredPluginBoot", module.TypeSystem.Boolean, MethodAttributes.Assembly);
var objectTable = client.Fields.Single(f => f.Name == "objectTable");
var localPlayer = nativeCalls.First(call => call.Name == "get_LocalPlayer" && call.DeclaringType.FullName == objectTable.FieldType.FullName);
var fail = Instruction.Create(OpCodes.Ldc_I4_0);
var il = characterReady.Body.GetILProcessor();
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Call, client.Methods.Single(m => m.Name == "get_IsLoggedIn"));
il.Emit(OpCodes.Brfalse, fail);
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Ldfld, objectTable);
il.Emit(OpCodes.Callvirt, localPlayer);
il.Emit(OpCodes.Ldnull);
il.Emit(OpCodes.Cgt_Un);
il.Emit(OpCodes.Ret);
il.Append(fail);
il.Emit(OpCodes.Ret);

var isReady = AddMethod(manager, "IsCharacterReadyForDeferredPluginBoot", module.TypeSystem.Boolean);
var check = Instruction.Create(OpCodes.Callvirt, characterReady);
il = isReady.Body.GetILProcessor();
var nullableService = Service(client, "GetNullable", 1);
if (nullableService.Parameters[0].ParameterType.FullName != "Dalamud.ExceptionPropagationMode")
    throw new InvalidOperationException("Unexpected nullable service accessor.");
il.Emit(OpCodes.Ldc_I4_0);
il.Emit(OpCodes.Call, nullableService);
il.Emit(OpCodes.Dup);
il.Emit(OpCodes.Brtrue, check);
il.Emit(OpCodes.Pop);
il.Emit(OpCodes.Ldc_I4_0);
il.Emit(OpCodes.Ret);
il.Append(check);
il.Emit(OpCodes.Ret);

var getFramework = AddMethod(manager, "GetDeferredBootFramework", frameworkInterface);
il = getFramework.Body.GetILProcessor();
il.Emit(OpCodes.Call, Service(framework, "Get"));
il.Emit(OpCodes.Ret);

var loadAfterLogin = AddMethod(manager, "LoadPluginsAfterCharacterEntry", task);
il = loadAfterLogin.Body.GetILProcessor();
EmitLog(il, "Character ready; loading enabled plugins.");
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Call, loadAll);
il.Emit(OpCodes.Ret);

var startGate = AddMethod(manager, "ScheduleDeferredPluginBoot", task);
il = startGate.Body.GetILProcessor();
var schedule = Instruction.Create(OpCodes.Ldsfld, log);
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Call, isSafeMode);
il.Emit(OpCodes.Brfalse, schedule);
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Call, loadAll);
il.Emit(OpCodes.Ret);
il.Append(schedule);
il.Emit(OpCodes.Ldstr, "Enabled plugins will load after character entry.");
il.Emit(OpCodes.Call, emptyLogArgs);
il.Emit(OpCodes.Callvirt, info);
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Call, Service(framework, "GetAsync"));
var gateCtor = gate.Methods.Single(m => m.IsConstructor);
EmitCallback(il, getFramework, gateCtor.Parameters[1].ParameterType);
EmitCallback(il, isReady, gateCtor.Parameters[2].ParameterType);
EmitCallback(il, loadAfterLogin, gateCtor.Parameters[3].ParameterType);
il.Emit(OpCodes.Newobj, gateCtor);
il.Emit(OpCodes.Stfld, gateField);
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Ldfld, gateField);
il.Emit(OpCodes.Callvirt, gate.Methods.Single(m => m.Name == "Run"));
il.Emit(OpCodes.Ret);

var startCall = start.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldftn &&
    i.Operand is MethodReference method && method.FullName == loadAll.FullName);
startCall.Operand = startGate;

// Keep the original startup wait for explicit safe mode. Normal startup must allow the user to log in.
var startupWait = start.Body.Instructions.Single(i => i.Operand is MethodReference method &&
    method.Name == "get_IsResumeGameAfterPluginLoad");
il = start.Body.GetILProcessor();
var waitBranch = startupWait.Next;
il.InsertBefore(waitBranch, Instruction.Create(OpCodes.Ldarg_0));
il.InsertBefore(waitBranch, Instruction.Create(OpCodes.Call, isSafeMode));
il.InsertBefore(waitBranch, Instruction.Create(OpCodes.And));

il = dispose.Body.GetILProcessor();
var disposeStart = dispose.Body.Instructions[0];
var skipStop = Instruction.Create(OpCodes.Pop);
foreach (var instruction in new[]
{
    Instruction.Create(OpCodes.Ldarg_0),
    Instruction.Create(OpCodes.Ldfld, gateField),
    Instruction.Create(OpCodes.Dup),
    Instruction.Create(OpCodes.Brfalse, skipStop),
    Instruction.Create(OpCodes.Callvirt, gate.Methods.Single(m => m.Name == "Stop")),
    Instruction.Create(OpCodes.Br, disposeStart),
    skipStop,
})
    il.InsertBefore(disposeStart, instruction);

// Use the existing serial loader for the draw-time batch, keeping each plugin's native load policy.
var drawOrchestrator = originalMethods.Single(m => m.HasBody && m.Body.Instructions.Any(i => Equals(i.Operand, "DrawAvailableAsync")));
var drawLabel = drawOrchestrator.Body.Instructions.Single(i => Equals(i.Operand, "DrawAvailableAsync"));
var drawLoad = drawOrchestrator.Body.Instructions.SkipWhile(i => i != drawLabel).First(i =>
    i.Operand is MethodReference method && method.Name.Contains("g__LoadPluginsAsync", StringComparison.Ordinal));
var asyncLoad = (MethodReference)drawLoad.Operand;
var serialLoad = nativeCalls.First(m => m.Name.Contains("g__LoadPluginsSync", StringComparison.Ordinal) &&
    m.DeclaringType.FullName == asyncLoad.DeclaringType.FullName && m.HasThis == asyncLoad.HasThis &&
    m.ReturnType.FullName == asyncLoad.ReturnType.FullName &&
    m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(asyncLoad.Parameters.Select(p => p.ParameterType.FullName)));
drawLoad.Operand = serialLoad;

foreach (var method in new[] { start, dispose, drawOrchestrator })
{
    var offsets = new Dictionary<Instruction, int>();
    int offset = 0;
    foreach (var instruction in method.Body.Instructions)
    {
        offsets.Add(instruction, offset);
        offset += instruction.GetSize();
    }
    foreach (var instruction in method.Body.Instructions.Where(i => i.OpCode.OperandType == OperandType.ShortInlineBrTarget))
    {
        int delta = offsets[(Instruction)instruction.Operand] - offsets[instruction] - instruction.GetSize();
        if (delta < sbyte.MinValue || delta > sbyte.MaxValue)
            throw new InvalidOperationException("A short branch moved out of range.");
    }
}

Directory.CreateDirectory(Path.GetDirectoryName(candidate)!);
module.Write(candidate);
Verify();
Console.WriteLine("Verified deferred plugin startup candidate: " + candidate);

MethodDefinition AddMethod(TypeDefinition type, string name, TypeReference returnType, MethodAttributes access = MethodAttributes.Private)
{
    var method = new MethodDefinition(name, access | MethodAttributes.HideBySig, returnType);
    type.Methods.Add(method);
    return method;
}

void EmitLog(ILProcessor body, string message)
{
    body.Emit(OpCodes.Ldsfld, log);
    body.Emit(OpCodes.Ldstr, message);
    body.Emit(OpCodes.Call, emptyLogArgs);
    body.Emit(OpCodes.Callvirt, info);
}

void EmitCallback(ILProcessor body, MethodDefinition method, TypeReference delegateType)
{
    var ctor = new MethodReference(".ctor", module.TypeSystem.Void, delegateType) { HasThis = true };
    ctor.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
    ctor.Parameters.Add(new ParameterDefinition(module.TypeSystem.IntPtr));
    body.Emit(OpCodes.Ldarg_0);
    body.Emit(OpCodes.Ldftn, method);
    body.Emit(OpCodes.Newobj, ctor);
}

TypeDefinition ImportHelper()
{
    const string name = "Dalamud.Plugin.Internal.DeferredPluginBoot";
    var source = helper.GetType(name);
    if (source.HasNestedTypes || source.HasGenericParameters)
        throw new InvalidOperationException("The helper must be a single, non-generic type.");
    var target = new TypeDefinition(source.Namespace, source.Name, source.Attributes, module.TypeSystem.Object);
    module.Types.Add(target);
    var fields = new Dictionary<string, FieldDefinition>();
    var methods = new Dictionary<string, MethodDefinition>();

    TypeReference Type(TypeReference t)
    {
        if (t.FullName == source.FullName) return target;
        if (t is GenericParameter) return t;
        if (t is GenericInstanceType generic)
        {
            var g = new GenericInstanceType(Type(generic.ElementType));
            foreach (var argument in generic.GenericArguments) g.GenericArguments.Add(Type(argument));
            return g;
        }
        if (t is ByReferenceType byRef) return new ByReferenceType(Type(byRef.ElementType));
        if (t.Scope.Name == module.Assembly.Name.Name)
            return module.GetTypes().Single(x => x.FullName == t.FullName);
        return module.ImportReference(t);
    }

    MethodReference Method(MethodReference m)
    {
        if (m.DeclaringType.FullName == source.FullName) return methods[m.FullName];
        if (m is GenericInstanceMethod instance)
        {
            var g = new GenericInstanceMethod(Method(instance.ElementMethod));
            foreach (var argument in instance.GenericArguments) g.GenericArguments.Add(Type(argument));
            return g;
        }
        var result = new MethodReference(m.Name, Type(m.ReturnType), Type(m.DeclaringType))
        {
            HasThis = m.HasThis, ExplicitThis = m.ExplicitThis, CallingConvention = m.CallingConvention,
        };
        foreach (var p in m.GenericParameters) result.GenericParameters.Add(new GenericParameter(p.Name, result));
        foreach (var p in m.Parameters) result.Parameters.Add(new ParameterDefinition(Type(p.ParameterType)));
        return result;
    }

    foreach (var f in source.Fields)
    {
        var field = new FieldDefinition(f.Name, f.Attributes, Type(f.FieldType));
        if (f.HasConstant) field.Constant = f.Constant;
        target.Fields.Add(field);
        fields.Add(f.FullName, field);
    }
    foreach (var m in source.Methods)
    {
        var method = new MethodDefinition(m.Name, m.Attributes, Type(m.ReturnType));
        foreach (var p in m.Parameters) method.Parameters.Add(new ParameterDefinition(p.Name, p.Attributes, Type(p.ParameterType)));
        target.Methods.Add(method);
        methods.Add(m.FullName, method);
    }
    foreach (var m in source.Methods)
    {
        var method = methods[m.FullName];
        method.Body.InitLocals = m.Body.InitLocals;
        foreach (var local in m.Body.Variables) method.Body.Variables.Add(new VariableDefinition(Type(local.VariableType)));
        var instructions = m.Body.Instructions.ToDictionary(i => i, i => Instruction.Create(OpCodes.Nop));
        foreach (var i in m.Body.Instructions)
        {
            var copy = instructions[i];
            copy.OpCode = i.OpCode;
            copy.Operand = i.Operand switch
            {
                Instruction jump => instructions[jump],
                Instruction[] jumps => jumps.Select(jump => instructions[jump]).ToArray(),
                MethodReference called => Method(called),
                TypeReference referenced => Type(referenced),
                FieldReference field when field.DeclaringType.FullName == source.FullName => fields[field.FullName],
                FieldReference field => new FieldReference(field.Name, Type(field.FieldType), Type(field.DeclaringType)),
                ParameterDefinition param => method.Parameters[param.Index],
                VariableDefinition local => method.Body.Variables[local.Index],
                _ => i.Operand,
            };
            method.Body.Instructions.Add(copy);
        }
        foreach (var handler in m.Body.ExceptionHandlers)
        {
            Instruction? At(Instruction? i) => i == null ? null : instructions[i];
            method.Body.ExceptionHandlers.Add(new ExceptionHandler(handler.HandlerType)
            {
                CatchType = handler.CatchType == null ? null : Type(handler.CatchType),
                TryStart = At(handler.TryStart), TryEnd = At(handler.TryEnd),
                HandlerStart = At(handler.HandlerStart), HandlerEnd = At(handler.HandlerEnd), FilterStart = At(handler.FilterStart),
            });
        }
    }
    return target;
}

void Verify()
{
    using var before = ModuleDefinition.ReadModule(original);
    using var after = ModuleDefinition.ReadModule(candidate);
    var beforeMethods = before.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName);
    var afterMethods = after.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName);
    string[] expectedChanges = [start.FullName, dispose.FullName, drawOrchestrator.FullName];
    var changed = beforeMethods.Where(pair => Fingerprint(pair.Value) != Fingerprint(afterMethods[pair.Key])).Select(pair => pair.Key);
    if (!changed.Order().SequenceEqual(expectedChanges.Order()))
        throw new InvalidOperationException("An unexpected original method changed.");
    if (after.AssemblyReferences.Any(r => r.Name == helper.Assembly.Name.Name || r.Name == before.Assembly.Name.Name))
        throw new InvalidOperationException("The candidate must be self-contained.");
    if (!before.Resources.OfType<EmbeddedResource>().Select(r => (r.Name, Convert.ToHexString(SHA256.HashData(r.GetResourceData()))))
        .SequenceEqual(after.Resources.OfType<EmbeddedResource>().Select(r => (r.Name, Convert.ToHexString(SHA256.HashData(r.GetResourceData()))))))
        throw new InvalidOperationException("An embedded resource changed.");
}

static string Fingerprint(MethodDefinition method)
{
    if (!method.HasBody) return string.Empty;
    var instructions = method.Body.Instructions;
    string Operand(object? o) => o switch
    {
        Instruction i => "@" + instructions.IndexOf(i),
        Instruction[] list => string.Join(",", list.Select(instructions.IndexOf)),
        VariableDefinition local => "v" + local.Index,
        ParameterDefinition parameter => "p" + parameter.Index,
        _ => o?.ToString() ?? string.Empty,
    };
    return string.Join("\n", instructions.Select(i => i.OpCode.Name + " " + Operand(i.Operand)));
}
