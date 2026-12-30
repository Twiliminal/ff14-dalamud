using System.Numerics;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Keep the public Draw entry point (replays, previews and separate hints) untouched.
static class RadarLayout
{
    const string Boss = "BossMod.BossModule";
    const string Arena = "BossMod.MiniArena";

    // MiniArena.Begin adds the reserved half-extent to its input cursor. Undo that
    // offset, not the rotation or zoom. Only yield vertical space to actual hints,
    // their configured minimum, and the compass when enabled.
    static Vector2 CenterRadarOrigin(Vector2 window, Vector2 size, Vector2 cursor,
        float radius, float margin, bool reserve, bool cardinals)
    {
        float extent = margin + (reserve ? 1.5f : 1f) * radius;
        float top = cursor.Y + radius + (cardinals ? margin : 0.1f * margin);
        return new Vector2(window.X + size.X * 0.5f - extent,
            MathF.Max(window.Y + size.Y * 0.5f, top) - extent);
    }

    static Instruction Call(MethodDefinition owner, string type, string name, OpCode opcode) =>
        owner.Body.Instructions.Single(i => i.OpCode == opcode && i.Operand is MethodReference r
            && r.DeclaringType.FullName == type && r.Name == name);

    public static string[] Install(ModuleDefinition module, MethodDefinition main)
    {
        var boss = module.GetType(Boss);
        var arena = module.GetType(Arena);
        var entry = Call(main, Boss, "Draw", OpCodes.Callvirt);
        var draw = Copy((MethodDefinition)entry.Operand, boss, "DrawMainRadar",
            MethodAttributes.Assembly, t => t, o => o);
        entry.Operand = draw;

        var invoke = Call(draw, Arena, "Begin", OpCodes.Callvirt);
        var original = (MethodReference)invoke.Operand;
        var begin = new MethodDefinition("BeginMainRadar",
            MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, module.TypeSystem.Void);
        boss.Methods.Add(begin);
        begin.Parameters.Add(new ParameterDefinition(arena));
        begin.Parameters.Add(new ParameterDefinition(original.Parameters[0].ParameterType));
        invoke.OpCode = OpCodes.Call;
        invoke.Operand = begin;

        var refs = module.GetMemberReferences().OfType<MethodReference>().ToArray();
        MethodReference Gui(string name) => refs.Single(r =>
            r.DeclaringType.FullName == "Dalamud.Bindings.ImGui.ImGui" && r.Name == name);
        MethodDefinition Getter(string name) => arena.Properties.Single(p => p.Name == name).GetMethod;
        var config = arena.Fields.Single(f => f.Name == "Config");
        var origin = InstallMath(boss, refs, Gui("GetWindowSize").ReturnType);
        var il = begin.Body.GetILProcessor();
        var start = Instruction.Create(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Callvirt, Getter("Bounds"));
        il.Emit(OpCodes.Isinst, module.GetType("BossMod.ArenaBoundsCircle"));
        il.Emit(OpCodes.Brfalse, start);
        il.Emit(OpCodes.Call, Gui("GetWindowPos"));
        il.Emit(OpCodes.Call, Gui("GetWindowSize"));
        il.Emit(OpCodes.Call, Gui("GetCursorScreenPos"));
        foreach (var name in new[] { "ScreenHalfSize", "ScreenMarginSize" })
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Callvirt, Getter(name));
        }
        foreach (var name in new[] { "AddSlackForRotations", "ShowCardinals" })
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, config);
            il.Emit(OpCodes.Ldfld, config.FieldType.Resolve().Fields.Single(f => f.Name == name));
        }
        il.Emit(OpCodes.Call, origin);
        il.Emit(OpCodes.Call, Gui("SetCursorScreenPos"));
        il.Append(start);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Callvirt, original);
        il.Emit(OpCodes.Ret);
        return [draw.FullName, begin.FullName, origin.FullName];
    }

    // Read the compiled geometry above and bind only to existing target references.
    static MethodDefinition InstallMath(TypeDefinition boss, MethodReference[] refs, TypeReference vector)
    {
        using var local = ModuleDefinition.ReadModule(typeof(RadarLayout).Assembly.Location);
        var math = local.GetType(nameof(RadarLayout)).Methods.Single(m => m.Name == nameof(CenterRadarOrigin));
        var system = boss.Module.TypeSystem;
        TypeReference Bind(TypeReference t) => t.FullName switch
        {
            "System.Numerics.Vector2" => vector,
            "System.Single" => system.Single,
            "System.Boolean" => system.Boolean,
            _ => throw new InvalidDataException(t.FullName)
        };
        object? Operand(object? value) => value switch
        {
            FieldReference f when f.DeclaringType.FullName == vector.FullName && f.Name is "X" or "Y"
                => new FieldReference(f.Name, system.Single, vector),
            MethodReference r => refs.Single(x => x.FullName == r.FullName),
            null or float or int or sbyte => value,
            _ => throw new InvalidDataException("Unexpected radar math operand: " + value)
        };
        return Copy(math, boss, math.Name, MethodAttributes.Private | MethodAttributes.Static, Bind, Operand);
    }

    static MethodDefinition Copy(MethodDefinition source, TypeDefinition owner, string name,
        MethodAttributes attributes, Func<TypeReference, TypeReference> bind, Func<object?, object?> operand)
    {
        if (source.Body.HasExceptionHandlers || source.HasGenericParameters || owner.Methods.Any(m => m.Name == name))
            throw new InvalidDataException("Unexpected radar method shape");
        var copy = new MethodDefinition(name, attributes | MethodAttributes.HideBySig, bind(source.ReturnType));
        owner.Methods.Add(copy);
        foreach (var p in source.Parameters)
            copy.Parameters.Add(new ParameterDefinition(p.Name, p.Attributes, bind(p.ParameterType)));
        copy.Body.InitLocals = source.Body.InitLocals;
        foreach (var v in source.Body.Variables)
            copy.Body.Variables.Add(new VariableDefinition(bind(v.VariableType)));
        var map = source.Body.Instructions.ToDictionary(i => i, _ => Instruction.Create(OpCodes.Nop));
        foreach (var i in source.Body.Instructions)
        {
            var n = map[i];
            n.OpCode = i.OpCode;
            n.Operand = i.Operand switch
            {
                Instruction t => map[t],
                Instruction[] targets => targets.Select(t => map[t]).ToArray(),
                VariableDefinition v => copy.Body.Variables[v.Index],
                ParameterDefinition p => copy.Parameters[p.Index],
                _ => operand(i.Operand)
            };
            copy.Body.Instructions.Add(n);
        }
        return copy;
    }

    // Restore the two call sites in a disposable verification copy for comparison.
    public static MethodDefinition UndoForVerification(ModuleDefinition module, MethodDefinition main)
    {
        var entry = Call(main, Boss, "DrawMainRadar", OpCodes.Callvirt);
        var copy = (MethodDefinition)entry.Operand;
        entry.Operand = module.GetType(Boss).Methods.Single(m => m.Name == "Draw");
        var invoke = Call(copy, Boss, "BeginMainRadar", OpCodes.Call);
        var wrapper = (MethodDefinition)invoke.Operand;
        var body = wrapper.Body.Instructions;
        if (body[2].OpCode != OpCodes.Isinst || body[2].Operand != module.GetType("BossMod.ArenaBoundsCircle")
            || body[3].OpCode != OpCodes.Brfalse || body[3].Operand != body[^4]
            || body[^5] != Call(wrapper, "Dalamud.Bindings.ImGui.ImGui", "SetCursorScreenPos", OpCodes.Call)
            || body[^6] != Call(wrapper, Boss, nameof(CenterRadarOrigin), OpCodes.Call))
            throw new InvalidDataException("Unexpected circular arena gate");
        invoke.OpCode = OpCodes.Callvirt;
        invoke.Operand = Call(wrapper, Arena, "Begin", OpCodes.Callvirt).Operand;
        return copy;
    }
}
