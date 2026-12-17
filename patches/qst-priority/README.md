# QstPriority 1.0.1

适用于国服 Questionable 15.756.3.6401 的指定构建。补丁保留原有片尾保护入口。工具只接受校验值匹配的输入，不能套用到其他版本。

## 使用

- 在 QST 点击「开始」后，新接到且有可用路径的任务会移到优先列表首位。当前任务的后续沿用 QST 的接取判断，接到后继续置顶。手动停止、仅做当前任务、隐藏任务和「只接取」仍按原设置处理。
- 「优先任务 → 预设 → 非著名调查员」包含该系列 57 个任务，载入时由 QST 过滤完成状态和不可接取的任务。手动选择预设会替换当前队列。
- 如需恢复队列，先按偏好排好任务，保存为「接续优先」。接取时会同步更新这个预设的首位。登录时只在空队列中恢复仍在进行的任务。调查员系列已接取或上一环已完成且下一环可接时，也恢复预设里的后续。删除该预设可关闭恢复功能。
- 未提供路径、需要手动打本或设置了停止条件时，仍需按 QST 提示处理。补丁不会自行点击开始。

## 构建

使用 .NET 10。设置 `QstDir` 指向完整的未应用本补丁的插件目录，`DALAMUD_HOME` 指向本机卫月库目录。进入本目录运行以下命令。

```bash
export QstDir DALAMUD_HOME
stage=$(mktemp -d)
dotnet run -c Release --project Patcher -- "$QstDir/Questionable.dll" "$stage/ref"
dotnet build -c Release Runtime/QstPriority.csproj -p:QstRef="$stage/ref" -p:QstDir="$QstDir" -o "$stage/out"
dotnet run -c Release --project Patcher -- "$QstDir/Questionable.dll" "$stage/out" "$stage/out/QstPriority.dll"
dotnet build -c Release Tests
dotnet Tests/bin/Release/net10.0/Tests.dll "$stage/out" "$QstDir" "$DALAMUD_HOME"
```

完整离线测试要用 x64 版 .NET 10 运行最后一行，Apple 芯片可通过 Rosetta 运行。测试不传目录时只跑独立的排序规则。

## 安装和回退

先保存当前任务预设，备份插件和配置。停用 QST 后，把 `out` 中的 `QstPriority.dll` 和 `Questionable.dll` 一起放回插件目录，再启用 QST。`ref` 目录只用于编译。回退时在停用状态下还原备份的 `Questionable.dll`，移出 `QstPriority.dll`。更新上游插件前要重新核对版本。
