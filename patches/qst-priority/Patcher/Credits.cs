using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class Credits
{
    public static void Attach(ModuleDefinition module)
    {
        const string guardName = "QuestionableCreditsGuard";
        // Only use the companion built with the patcher, never a DLL supplied by the upstream zip.
        using var companion = AssemblyDefinition.ReadAssembly(Path.Combine(AppContext.BaseDirectory, guardName + ".dll"));
        if (companion.Name.Name != guardName || companion.Name.Version != new Version(0, 1, 0, 0)
            || companion.Name.HasPublicKey)
            throw new InvalidDataException("Unexpected credits helper");
        const string mainName = "Questionable.QuestionablePlugin";
        var main = module.GetType(mainName) ?? throw new InvalidOperationException("Questionable main type is missing");
        if (main.Fields.Any(f => f.Name == "_creditsGuard") || module.AssemblyReferences.Any(a => a.Name == guardName))
            throw new InvalidOperationException("Host is already patched");
        var constructor = main.Methods.Single(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 18 &&
            m.Parameters[0].ParameterType.FullName == "Dalamud.Plugin.IDalamudPluginInterface");
        var dispose = main.Methods.Single(m => m.Name == "DisposeAsync" && m.Parameters.Count == 0 &&
            m.ReturnType.FullName == "System.Threading.Tasks.ValueTask");
        if (constructor.Body.ExceptionHandlers.Count != 0 || dispose.Body.ExceptionHandlers.Count != 0)
            throw new InvalidOperationException("Unexpected constructor/disposal wrapper shape");
        var constructorReturn = constructor.Body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
        var disposeReturn = dispose.Body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
        if (disposeReturn.Previous?.Operand is not MethodReference getTask || getTask.Name != "get_Task" ||
            getTask.DeclaringType.FullName != "System.Runtime.CompilerServices.AsyncValueTaskMethodBuilder")
            throw new InvalidOperationException("Expected original asynchronous ValueTask disposal wrapper");
        var entry = companion.MainModule.GetType(guardName + ".HostEntry") ?? throw new InvalidOperationException("HostEntry missing");
        var attachDefinition = entry.Methods.Single(m => m.Name == "Attach");
        var detachDefinition = entry.Methods.Single(m => m.Name == "DetachAfter");
        if (!attachDefinition.IsStatic || attachDefinition.ReturnType.FullName != "System.IDisposable" || attachDefinition.Parameters.Count != 1 ||
            attachDefinition.Parameters[0].ParameterType.FullName != "Dalamud.Plugin.IDalamudPluginInterface" ||
            !detachDefinition.IsStatic || detachDefinition.ReturnType.FullName != "System.Threading.Tasks.ValueTask" || detachDefinition.Parameters.Count != 2 ||
            detachDefinition.Parameters[0].ParameterType.FullName != "System.Threading.Tasks.ValueTask" || detachDefinition.Parameters[1].ParameterType.FullName != "System.IDisposable")
            throw new InvalidOperationException("Unexpected companion entry ABI");
        var hostDalamud = module.AssemblyReferences.Single(a => a.Name == "Dalamud");
        var attach = module.ImportReference(attachDefinition);
        // Reuse the existing Dalamud type scope across API 15 builds.
        attach.Parameters[0].ParameterType = constructor.Parameters[0].ParameterType;
        foreach (var redundant in module.AssemblyReferences.Where(a => a.Name == "Dalamud" && !ReferenceEquals(a, hostDalamud)).ToArray())
            module.AssemblyReferences.Remove(redundant);
        var detach = module.ImportReference(detachDefinition);
        var field = new FieldDefinition("_creditsGuard", FieldAttributes.Private, module.ImportReference(attach.ReturnType));
        main.Fields.Add(field);
        var ctorIl = constructor.Body.GetILProcessor();
        foreach (var instruction in new[] { ctorIl.Create(OpCodes.Ldarg_0), ctorIl.Create(OpCodes.Ldarg_1),
            ctorIl.Create(OpCodes.Call, attach), ctorIl.Create(OpCodes.Stfld, field) }) ctorIl.InsertBefore(constructorReturn, instruction);
        // Preserve the original disposal ValueTask already on the stack. DetachAfter awaits
        // it in try/finally, so the guard stays active until QST's async services finish.
        var disposeIl = dispose.Body.GetILProcessor();
        foreach (var instruction in new[] { disposeIl.Create(OpCodes.Ldarg_0), disposeIl.Create(OpCodes.Ldfld, field),
            disposeIl.Create(OpCodes.Ldarg_0), disposeIl.Create(OpCodes.Ldnull), disposeIl.Create(OpCodes.Stfld, field),
            disposeIl.Create(OpCodes.Call, detach) }) disposeIl.InsertBefore(disposeReturn, instruction);
    }
}
