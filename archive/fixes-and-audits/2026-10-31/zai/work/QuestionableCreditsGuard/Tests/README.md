# Offline guard and host-lifecycle regression tests

Run with .NET 10 SDK, without loading the game:

```bash
dotnet run --project Tests/Tests.csproj -c Release
dotnet run --project Tests/Native/Native.csproj -c Release
```

The first project compiles production `GuardPolicy.cs` and `HostEntry.cs`. Only native guard construction and the plugin interface are stubbed. It covers the policy truth table, attachment fallback, asynchronous disposal lifetime, failure/cancellation identity and cleanup exceptions.

The second project compiles production `Guard.cs`, `Services.cs` and `GuardPolicy.cs`. It bypasses the signature-scanning constructor, supplies isolated allocated addon/vtable/global-pointer buffers and invokes the actual private lifecycle callback. The stubbed lifecycle argument exposes the same `PreventOriginal()` flag behavior. Tests check matching, safe-state and data-restoration behavior, globally throttled diagnostics across alternating addon instances, disposal, and that every native buffer remains byte-identical across each callback. No game functions, input methods or real native hooks execute.

These tests validate offline behavior only. The production signature/resource fingerprints were independently checked against the installed CN executable; actual game stability still requires a controlled restart and observation.
