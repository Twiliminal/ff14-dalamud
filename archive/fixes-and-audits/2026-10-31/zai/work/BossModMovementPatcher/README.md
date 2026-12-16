# BossMod 7.5.7.5 自动移动网格边界修复

补丁标记：`movement-grid-bounds-20261102`。仅用于下面这对已核对的 CN 版程序集：

- 原 `BossMod.Autorotation.dll` SHA-256：`eba43854a718ec5dba0d994eb4a1fdadffe1ae601f73a8d9b2c1045113ccaa90`
- 配套 `BossMod.dll` SHA-256：`9e475cae562e80edb6982c9b54f8ab8c90e997a202226b156d5e5f08a9a13b97`

`NormalMovement.Execute` 的网格角点脱困优化直接读取当前位置、四个相邻格、四个对角格。原实现没有检查网格边界。离线执行原 IL 可在空网格、角点或过短数组中重现数组越界。

补丁在这段优化前验证完整 3×3 邻域及数组长度，使用 64 位乘法检查地图尺寸。无有效邻域时绕过这一小段优化，继续原有的移动计算；有效内部网格仍执行原逻辑。只修改 `NormalMovement.Execute` 一种方法，保留自动移动和寻路；不改技能循环、预设、配置或其他 BossMod 程序集。保留原程序集版本、引用与嵌入式调试符号。

## 构建与生成

需要 .NET 10 SDK 和对应卫月目录内的 `Mono.Cecil.dll`。设置 `DALAMUD_HOME`，也可用 MSBuild 属性 `CecilPath` 指定 Cecil 文件。

```bash
export DALAMUD_HOME="/path/to/dalamud/Hooks/15.0.3.8"
dotnet run --project Patcher.csproj -c Release -- "/path/to/original/BossMod.Autorotation.dll" "/path/to/BossMod.dll" "/path/to/output/BossMod.Autorotation.dll"
```

输入指纹不匹配或方法形状不匹配时拒绝修补。输出必须与两个原始输入文件分开。标准输出为补丁报告；验证只允许 2162 种方法中的 `NormalMovement.Execute` 发生变化。

## 回归验证

```bash
export DALAMUD_HOME="/path/to/dalamud/Hooks/15.0.3.8"
dotnet run --project Tests/Tests.csproj -c Release -- "/path/to/original/BossMod.Autorotation.dll" "/path/to/BossMod.dll" "/path/to/patched/BossMod.Autorotation.dll"
```

部署后须使用备份中的原始 Autorotation DLL 作第一个参数，不能把已修补文件当原版。测试执行从原始 DLL 和已序列化补丁 DLL 提取的真实网格段 IL，只用托管替身替换 Map/Hints 接收者和最终可观察结果；不运行游戏或完整 BossMod。17 组测试通过，覆盖原版越界复现、空/短/空值数组、边缘/外部/极端坐标、尺寸溢出、普通移动继续、四种对角脱困方向，以及有效 3×3 邻域的全部 512 种二值组合。测试结果见 `Tests/TEST-RESULTS.txt`。

离线验证不能代替游戏内验证。替换本地对应文件后只需重载 Boss Mod，无需退出游戏。重载后须继续观察发生过错误的副本和自动移动场景。此补丁不处理 Pictomancy shader 编译降级提示。
