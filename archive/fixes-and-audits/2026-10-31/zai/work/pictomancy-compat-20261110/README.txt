Pictomancy Stroke compile compatibility candidate, 2026-11-10

No live plugin or game configuration was changed by this agent. Deployment is owned by the parent agent.

Problem: Wine's builtin D3DCompiler fails parsing Stroke's geometry shader syntax (lineadj / TriangleStream). DXRenderer catches the error and leaves Stroke null; DrawStroke then draws nothing. BossMod's ImGui radar/text is a separate path and is not disabled by this failure.

Fix: retain the exact HLSL literal, entry names, shader model 5.0, and compile flags. Build the three bytecodes with the original Microsoft SDK compiler at build time, then replace only the three ShaderBytecode.Compile call references in Stroke's constructor with a private ABI-compatible bytecode loader. No native compiler DLL is required at runtime, no game/Wine backend change is required, and all other Pictomancy methods/resources/assembly references remain untouched. Embedded PDB is retained.

Source DLL SHA256: 1cc749feb64ff060296b7823d4f9df56c86722a7bd206daafa28b12966474285
Candidate DLL SHA256: fffc1c9082d65911b35cbaff36c782b8da3ee6f2131a348acb3956ba40c96625
Exact HLSL SHA256: a58f4a5cd2d200b4b9f3235672795bfd8a451dbd9cdc6052cacd79af245dd70d

Evidence:
- patch-report.json: 547 original methods; only Stroke constructor changes; one new private helper; original metadata/resources/references/symbols preserved.
- Tests/TEST-RESULTS.txt: actual serialized candidate executed under official macOS x64 .NET via Rosetta; 12 assertions, three exact ShaderBytecode payloads + SharpDX CompilationResult ABI + invalid profile rejection.
- native-test-output.txt and native-loader-trace.txt: original Microsoft compiler creates all three DXBC shaders; exact copies of the current DXMT d3d11/dxgi/winemetal backend in an isolated work Wine prefix; trace confirms native backend; CreateVertex/Geometry/PixelShader succeeds, then real offscreen adjacency-line Draw and MapReadback produce 684 red+alpha pixels in a 128x128 target.
- negative-tests.json: same input/output, repeated patch input, and wrong DXBC all rejected.
- validation.json: compiler source/hash, backend hashes, parameters, runtime boundaries.

Native build helper:
compile-native.c was built using verified official Zig 0.15.2 for x86_64-windows-gnu. Microsoft compiler was extracted from the SDK CAB listed in validation.json, used only in work. The native helper uses absolute paths; the isolated process uses d3d11,dxgi native selection for its work copies. No registry, game prefix, launcher setting or user's WineEnv was changed.

Patcher reproduction:
dotnet run --project Patcher/Patcher.csproj -- original/Pictomancy.dll dxbc patched/Pictomancy.dll

Run actual candidate loader tests with a macOS x64 .NET runtime under Rosetta:
arch -x86_64 dotnet Tests/bin/Release/net10.0/Tests.dll patched/Pictomancy.dll ORIGINAL_PLUGIN_DIRECTORY dxbc

Pictomancy project source/license: https://github.com/sourpuh/ffxiv_pictomancy
Original upstream license is included in upstream-LICENSE. Exact Stroke shader source is included in stroke.exact.hlsl. This candidate has not been validated in a live game boss fight; static/native offscreen checks are distinct from game reload and encounter acceptance.
