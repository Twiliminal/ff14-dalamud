using System.Numerics;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Keep the public Draw entry point (replays, previews and separate hints) untouched.
static class RadarLayout
{
    const string Boss = "BossMod.BossModule";
    const string Arena = "BossMod.MiniArena";

    // MiniArena.Begin offsets its input by the rotation reserve. Offset the
    // cursor in the other direction, then pin the border just under the title.
    static Vector2 CenterRadarOrigin(Vector2 window, Vector2 size, float title,
        float radius, float margin, bool reserve, bool cardinals, bool transparent)
    {
        float extent = margin + (reserve ? 1.5f : 1f) * radius;
        float gap = cardinals ? margin + 2f : 3f;
        return new Vector2(window.X + size.X * 0.5f - extent,
            window.Y + (transparent ? 0f : title) + gap + radius - extent);
    }

    // Leave the circle still, including when an alert appears or wraps. If the
    // window is shorter than the map, overlay the footer on its lower edge.
    static float RadarFooterY(Vector2 size, float title, float radius, float margin,
        bool cardinals, bool transparent, float line, int rows, int budget, bool timers,
        bool skipGlobal, bool skipPlayer)
    {
        float top = transparent ? 0f : title;
        float bottom = top + 2f * radius + (cardinals ? 2f * margin + 6f : 9f);
        int timerRows = timers ? (budget > 0 ? (budget > rows ? budget - rows : 0) : 2) : 0;
        int count = rows + timerRows - (skipGlobal ? 1 : 0) - (skipPlayer ? 1 : 0);
        return MathF.Max(top + 2f, MathF.Min(bottom, size.Y - count * line - 4f));
    }

    static Instruction Call(MethodDefinition owner, string type, string name, OpCode opcode) =>
        owner.Body.Instructions.Single(i => i.OpCode == opcode && i.Operand is MethodReference r
            && r.DeclaringType.FullName == type && r.Name == name);

    public static string[] Install(ModuleDefinition module, MethodDefinition main)
    {
        var boss = module.GetType(Boss);
        var arena = module.GetType(Arena);
        var entry = Call(main, Boss, "Draw", OpCodes.Callvirt);
        var source = (MethodDefinition)entry.Operand;
        var draw = Copy(source, boss, "DrawMainRadar",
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
        var vector = Gui("GetWindowSize").ReturnType;
        var origin = InstallMath(boss, refs, vector, nameof(CenterRadarOrigin));
        var footer = InstallMath(boss, refs, vector, nameof(RadarFooterY));
        var il = begin.Body.GetILProcessor();
        il.Emit(OpCodes.Call, Gui("GetWindowPos"));
        il.Emit(OpCodes.Call, Gui("GetWindowSize"));
        il.Emit(OpCodes.Call, Gui("GetFrameHeight"));
        foreach (var name in new[] { "ScreenHalfSize", "ScreenMarginSize" })
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Callvirt, Getter(name));
        }
        foreach (var name in new[] { "AddSlackForRotations", "ShowCardinals", "TrishaMode" })
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, config);
            il.Emit(OpCodes.Ldfld, config.FieldType.Resolve().Fields.Single(f => f.Name == name));
        }
        il.Emit(OpCodes.Call, origin);
        il.Emit(OpCodes.Call, Gui("SetCursorScreenPos"));
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Callvirt, original);
        il.Emit(OpCodes.Ret);
        Compact(draw, source, footer, Gui);
        return [draw.FullName, begin.FullName, origin.FullName, footer.FullName];
    }

    // Specialize only the main circular view. Reuse the actual upstream actor,
    // hints, wrapping, arena and timer blocks. The public Draw stays intact.
    static void Compact(MethodDefinition draw, MethodDefinition original, MethodDefinition footer,
        Func<string, MethodReference> gui)
    {
        var boss = draw.DeclaringType;
        var module = boss.Module;
        var arena = module.GetType(Arena);
        var config = module.GetType("BossMod.BossModuleConfig");
        var il = draw.Body.GetILProcessor();
        var ins = draw.Body.Instructions.ToArray();
        var vars = draw.Body.Variables;
        var global = vars.Single(v => v.VariableType.Name == "GlobalHints");
        var player = vars.Single(v => v.VariableType.Name == "TextHints");
        var rows = vars[5];
        var budget = vars[2];
        if (rows.VariableType.MetadataType != MetadataType.Int32 || budget.VariableType.MetadataType != MetadataType.Int32
            || player.Index != 1 || global.Index != 4)
            throw new InvalidDataException("Unexpected hint locals");
        var skipGlobal = new VariableDefinition(module.TypeSystem.Boolean);
        var skipPlayer = new VariableDefinition(module.TypeSystem.Boolean);
        vars.Add(skipGlobal);
        vars.Add(skipPlayer);

        // Locate the original blocks by call and branch targets, not byte offsets.
        int Index(Instruction i) => Array.IndexOf(ins, i);
        int text = Index(Call(draw, Boss, "CalculateHintsForRaidMember", OpCodes.Call).Next.Next);
        int map = Index((Instruction)ins[text + 1].Operand);
        int timers = Index(ins.Single(i => i.OpCode == OpCodes.Stloc_S && i.Operand == rows)) + 1;
        int alerts = Index(Call(draw, "BossMod.StateMachine", "Draw", OpCodes.Callvirt).Next);
        int space = Index(Call(draw, Boss, "DrawPlayerHints", OpCodes.Call).Next);
        if (ins[text].OpCode != OpCodes.Ldarg_3 || ins[map].Operand != draw.Parameters[3]
            || ins[map + 1].Operand != ins[^1] || ins[timers + 3].Operand != ins[alerts]
            || ins[space - 4].Operand != ins[space] || ins[^2].Operand is not MethodReference { Name: "End" })
            throw new InvalidDataException("Unexpected radar block boundaries");
        draw.Body.Instructions.Clear();
        void Block(int from, int to)
        {
            for (int i = from; i < to; ++i) il.Append(ins[i]);
        }
        void Config(string name)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, boss.Fields.Single(f => f.Name == "WindowConfig"));
            il.Emit(OpCodes.Ldfld, config.Fields.Single(f => f.Name == name));
        }
        void IsEmpty(VariableDefinition list, VariableDefinition result)
        {
            var count = new MethodReference("get_Count", module.TypeSystem.Int32, list.VariableType.Resolve().BaseType)
                { HasThis = true };
            il.Emit(OpCodes.Ldloc, list);
            il.Emit(OpCodes.Callvirt, count);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Ceq);
            il.Emit(OpCodes.Stloc, result);
        }

        var fallback = Instruction.Create(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg, draw.Parameters[3]);
        il.Emit(OpCodes.Brfalse, fallback);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, boss.Properties.Single(p => p.Name == "Bounds").GetMethod);
        il.Emit(OpCodes.Isinst, module.GetType("BossMod.ArenaBoundsCircle"));
        il.Emit(OpCodes.Brtrue, ins[0]);
        il.Append(fallback);
        foreach (var p in draw.Parameters) il.Emit(OpCodes.Ldarg, p);
        il.Emit(OpCodes.Call, original);
        il.Emit(OpCodes.Ret);

        Block(0, text);                 // resolve actor and compute personal hints once
        Block(map + 2, ins.Length - 1); // draw through MiniArena.End before any text
        ins[text + 1].Operand = ins[^1];
        Block(text, timers);            // includeText, calculate global hints and wrapped row count

        // Upstream counts one placeholder row even for an empty enabled list.
        // Keep that count for the original timer budget but don't display blanks.
        var checkPlayer = Instruction.Create(OpCodes.Nop);
        var position = Instruction.Create(OpCodes.Nop);
        il.Emit(OpCodes.Ldloc, global);
        il.Emit(OpCodes.Brfalse, checkPlayer);
        IsEmpty(global, skipGlobal);
        il.Append(checkPlayer);
        Config("ShowPlayerHints");
        il.Emit(OpCodes.Brfalse, position);
        IsEmpty(player, skipPlayer);
        il.Append(position);
        il.Emit(OpCodes.Call, gui("GetWindowSize"));
        il.Emit(OpCodes.Call, gui("GetFrameHeight"));
        foreach (var name in new[] { "ScreenHalfSize", "ScreenMarginSize" })
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, boss.Fields.Single(f => f.Name == "Arena"));
            il.Emit(OpCodes.Callvirt, arena.Properties.Single(p => p.Name == name).GetMethod);
        }
        Config("ShowCardinals");
        Config("TrishaMode");
        il.Emit(OpCodes.Call, gui("GetTextLineHeightWithSpacing"));
        il.Emit(OpCodes.Ldloc, rows);
        il.Emit(OpCodes.Ldloc, budget);
        Config("ShowMechanicTimers");
        il.Emit(OpCodes.Ldloc, skipGlobal);
        il.Emit(OpCodes.Ldloc, skipPlayer);
        il.Emit(OpCodes.Call, footer);
        il.Emit(OpCodes.Call, gui("SetCursorPosY"));

        // Put the actionable personal hint first, followed by global hints and timers.
        var personal = Index(CallInSource("DrawGlobalHints")) + 1;
        var checkGlobal = Instruction.Create(OpCodes.Ldloc, skipGlobal);
        il.Emit(OpCodes.Ldloc, skipPlayer);
        il.Emit(OpCodes.Brtrue, checkGlobal);
        ins[space - 4].Operand = checkGlobal;
        Block(personal, space);
        il.Append(checkGlobal);
        il.Emit(OpCodes.Brtrue, ins[timers]);
        ins[alerts + 1].Operand = ins[timers];
        Block(alerts, personal);
        ins[timers + 3].Operand = ins[^1];
        Block(timers, alerts);
        il.Append(ins[^1]);

        Instruction CallInSource(string name) => ins.Single(i => i.Operand is MethodReference r && r.Name == name);
    }

    // Read the compiled geometry above and bind only to existing target references.
    static MethodDefinition InstallMath(TypeDefinition boss, MethodReference[] refs, TypeReference vector, string name)
    {
        using var local = ModuleDefinition.ReadModule(typeof(RadarLayout).Assembly.Location);
        var math = local.GetType(nameof(RadarLayout)).Methods.Single(m => m.Name == name);
        var system = boss.Module.TypeSystem;
        TypeReference Bind(TypeReference t) => t.FullName switch
        {
            "System.Numerics.Vector2" => vector,
            "System.Single" => system.Single,
            "System.Boolean" => system.Boolean,
            "System.Int32" => system.Int32,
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

    // Restore only the redirection in the validation copy. Verify the circular
    // path keeps one copy of each action and the unmodified fallback.
    public static void UndoForVerification(ModuleDefinition module, MethodDefinition main)
    {
        var entry = Call(main, Boss, "DrawMainRadar", OpCodes.Callvirt);
        var draw = (MethodDefinition)entry.Operand;
        entry.Operand = module.GetType(Boss).Methods.Single(m => m.Name == "Draw");
        var body = draw.Body.Instructions;
        var gate = body.Single(i => i.OpCode == OpCodes.Isinst);
        var wrapper = (MethodDefinition)Call(draw, Boss, "BeginMainRadar", OpCodes.Call).Operand;
        if (gate.Operand != module.GetType("BossMod.ArenaBoundsCircle") ||
            gate.Next.OpCode != OpCodes.Brtrue || gate.Next.Operand != Call(draw, Boss, "Draw", OpCodes.Call).Next.Next ||
            Call(wrapper, Boss, nameof(CenterRadarOrigin), OpCodes.Call).Next !=
                Call(wrapper, "Dalamud.Bindings.ImGui.ImGui", "SetCursorScreenPos", OpCodes.Call) ||
            Call(wrapper, Arena, "Begin", OpCodes.Callvirt).Next.OpCode != OpCodes.Ret)
            throw new InvalidDataException("Unexpected circular arena gate");
        var order = new[] { "CalculateHintsForRaidMember", "BeginMainRadar", "DrawArena",
            "End", "CalculateGlobalHints", nameof(RadarFooterY), "DrawPlayerHints", "DrawGlobalHints", "Draw" };
        var actual = body.Skip(body.IndexOf((Instruction)gate.Next.Operand)).Select(i => (i.Operand as MethodReference)?.Name)
            .Where(n => n != null && order.Contains(n));
        if (!actual.SequenceEqual(order))
            throw new InvalidDataException("Unexpected radar draw order");
    }
}
