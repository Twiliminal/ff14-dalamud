using Mono.Cecil;
using Mono.Cecil.Cil;

public static class MovementPatch
{
    public const string TypeName = "BossMod.Autorotation.MiscAI.NormalMovement";

    public static void Apply(ModuleDefinition module, ModuleDefinition core)
    {
        var type = module.GetType(TypeName) ?? throw new InvalidOperationException("NormalMovement type missing");
        var execute = type.Methods.Single(m => m.Name == "Execute");
        if (execute.Body.Variables.Count <= 21) throw new InvalidOperationException("Unexpected Execute locals");
        var map = execute.Body.Variables[18];
        var x = execute.Body.Variables[19];
        var y = execute.Body.Variables[20];
        var index = execute.Body.Variables[21];
        if (map.VariableType.FullName != "BossMod.Pathfinding.Map" ||
            new[] { x, y, index }.Any(v => v.VariableType.MetadataType != MetadataType.Int32))
            throw new InvalidOperationException("Unexpected map/grid local shape");
        var instructions = execute.Body.Instructions;
        var entries = instructions.Where(i => LoadLocal(i, map) &&
            i.Next?.Operand is FieldReference f && f.FullName == "System.Single[] BossMod.Pathfinding.Map::PixelMaxG" &&
            i.Next.Next is { } load && LoadLocal(load, index) &&
            load.Next?.OpCode == OpCodes.Ldelem_R4 && load.Next.Next?.OpCode == OpCodes.Ldc_R4 &&
            (float)load.Next.Next.Operand == 0 && load.Next.Next.Next?.OpCode == OpCodes.Blt_Un).ToArray();
        if (entries.Length != 1) throw new InvalidOperationException("Expected one unguarded trapped-pixel entry");
        var entry = entries[0];
        if (entry.Previous?.Operand is not VariableDefinition prior || prior != index ||
            entry.Previous.Previous?.Operand is not MethodReference gridIndex || gridIndex.Name != "GridToIndex")
            throw new InvalidOperationException("Unexpected trapped-pixel setup");
        var firstRead = entry.Next!;
        var exit = (Instruction)entry.Next!.Next!.Next!.Next!.Next!.Operand;
        if (exit.Offset <= entry.Offset || exit.OpCode != OpCodes.Ldloca_S ||
            ((VariableDefinition)exit.Operand).VariableType.FullName != "BossMod.Pathfinding.NavigationDecision")
            throw new InvalidOperationException("Expected continuation at normal movement computation");
        var startIndex = instructions.IndexOf(entry);
        var endIndex = instructions.IndexOf(exit);
        var block = instructions.Skip(startIndex).Take(endIndex - startIndex).ToArray();
        var reads = block.Count(i => i.OpCode == OpCodes.Ldelem_R4);
        if (reads != 7) throw new InvalidOperationException($"Expected seven trapped-pixel reads, got {reads}");
        if (block.Count(i => i.OpCode == OpCodes.Ret) != 1 ||
            !block.Any(i => i.Operand is MethodReference m && m.DeclaringType.FullName == "System.Numerics.Vector3" && m.Name == ".ctor"))
            throw new InvalidOperationException("Trapped-pixel diagonal shortcut changed");
        var mapType = core.GetType("BossMod.Pathfinding.Map") ?? throw new InvalidOperationException("Map type missing");
        var width = module.ImportReference(mapType.Methods.Single(m => m.Name == "get_Width" && m.Parameters.Count == 0));
        var height = module.ImportReference(mapType.Methods.Single(m => m.Name == "get_Height" && m.Parameters.Count == 0));
        var pixels = (FieldReference)firstRead.Operand;
        var il = execute.Body.GetILProcessor();
        var guard = new List<Instruction>();
        void Add(Instruction i) => guard.Add(i);
        // The entire 3x3 neighborhood must be valid. Otherwise bypass only this
        // corner escape optimization and continue the existing movement code.
        Add(il.Create(OpCodes.Ldloc, map)); Add(il.Create(OpCodes.Callvirt, width));
        Add(il.Create(OpCodes.Ldc_I4_3)); Add(il.Create(OpCodes.Blt, exit));
        Add(il.Create(OpCodes.Ldloc, map)); Add(il.Create(OpCodes.Callvirt, height));
        Add(il.Create(OpCodes.Ldc_I4_3)); Add(il.Create(OpCodes.Blt, exit));
        foreach (var (coordinate, dimension) in new[] { (x, width), (y, height) })
        {
            Add(il.Create(OpCodes.Ldloc, coordinate)); Add(il.Create(OpCodes.Ldc_I4_0)); Add(il.Create(OpCodes.Ble, exit));
            Add(il.Create(OpCodes.Ldloc, coordinate)); Add(il.Create(OpCodes.Ldloc, map));
            Add(il.Create(OpCodes.Callvirt, dimension)); Add(il.Create(OpCodes.Ldc_I4_1)); Add(il.Create(OpCodes.Sub)); Add(il.Create(OpCodes.Bge, exit));
        }
        Add(il.Create(OpCodes.Ldloc, map)); Add(il.Create(OpCodes.Ldfld, pixels)); Add(il.Create(OpCodes.Brfalse, exit));
        Add(il.Create(OpCodes.Ldloc, map)); Add(il.Create(OpCodes.Ldfld, pixels)); Add(il.Create(OpCodes.Ldlen)); Add(il.Create(OpCodes.Conv_I8));
        Add(il.Create(OpCodes.Ldloc, map)); Add(il.Create(OpCodes.Callvirt, width)); Add(il.Create(OpCodes.Conv_I8));
        Add(il.Create(OpCodes.Ldloc, map)); Add(il.Create(OpCodes.Callvirt, height)); Add(il.Create(OpCodes.Conv_I8));
        Add(il.Create(OpCodes.Mul)); Add(il.Create(OpCodes.Blt, exit));
        foreach (var original in instructions)
        {
            if (original.Operand is Instruction target && target == entry) original.Operand = guard[0];
            else if (original.Operand is Instruction[] targets)
                for (var n = 0; n < targets.Length; n++) if (targets[n] == entry) targets[n] = guard[0];
        }
        foreach (var handler in execute.Body.ExceptionHandlers)
        {
            if (handler.TryStart == entry || handler.TryEnd == entry || handler.HandlerStart == entry ||
                handler.HandlerEnd == entry || handler.FilterStart == entry)
                throw new InvalidOperationException("Unexpected exception boundary at guard insertion");
        }
        foreach (var instruction in guard) il.InsertBefore(entry, instruction);
        // Widen short branches in this method so insertion cannot overflow a signed byte offset.
        foreach (var instruction in instructions) instruction.OpCode = Widen(instruction.OpCode);
    }

    private static bool LoadLocal(Instruction i, VariableDefinition local) =>
        (i.OpCode == OpCodes.Ldloc || i.OpCode == OpCodes.Ldloc_S) && ReferenceEquals(i.Operand, local);

    private static OpCode Widen(OpCode c) => c.Code switch
    {
        Code.Br_S => OpCodes.Br, Code.Brfalse_S => OpCodes.Brfalse, Code.Brtrue_S => OpCodes.Brtrue,
        Code.Beq_S => OpCodes.Beq, Code.Bge_S => OpCodes.Bge, Code.Bge_Un_S => OpCodes.Bge_Un,
        Code.Bgt_S => OpCodes.Bgt, Code.Bgt_Un_S => OpCodes.Bgt_Un, Code.Ble_S => OpCodes.Ble,
        Code.Ble_Un_S => OpCodes.Ble_Un, Code.Blt_S => OpCodes.Blt, Code.Blt_Un_S => OpCodes.Blt_Un,
        Code.Bne_Un_S => OpCodes.Bne_Un, Code.Leave_S => OpCodes.Leave, _ => c,
    };
}
