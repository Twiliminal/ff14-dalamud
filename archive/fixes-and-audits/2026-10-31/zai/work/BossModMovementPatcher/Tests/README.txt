Regression test method

The test reads the installed original NormalMovement.Execute and either applies MovementPatch in memory or reads a supplied serialized patched DLL. It extracts the actual trapped-pixel IL fragment, including every injected guard instruction and all original center/cardinal/diagonal cell reads, into executable DynamicMethods.

Small Map and Hints shims avoid loading the FF14 game runtime. Map dimension properties, float array, MaxG and GridToIndex have the same relevant layout and behavior; the unrelated Hints receiver is replaced with an observable test receiver. Existing ordinary-movement continuation becomes return 0, and the original forced diagonal movement setter remains observable before return 1. This proves branch continuation, array safety and preserved local behavior, not an entire in-game duty or pathfinding run.

17 regression groups cover empty/null/short storage, all corners and edges, out-of-map/extreme coordinates, small/negative/overflowing dimensions, all four diagonal directions, ordinary interior conditions, NaN and larger allocated storage. All 512 binary 3x3 interior patterns compare original versus patched behavior.

Run with .NET 10 and DALAMUD_HOME pointing to the matching Dalamud directory containing Mono.Cecil.dll:

dotnet run --project Tests/Tests.csproj -c Release -- original-BossMod.Autorotation.dll matching-BossMod.dll patched-BossMod.Autorotation.dll

The third argument tests the serialized artifact and is the recommended validation. Without it, tests apply the patch in memory. The first two arguments default to the user's local .xlcore_cn/devPlugins/BossMod/7.5.7.5 directory, but pass an original rollback copy after deployment.
