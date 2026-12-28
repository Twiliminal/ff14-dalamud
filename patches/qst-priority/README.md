# QstPriority 1.0.3

适用于[国服 Questionable 15.756.3.6410](https://github.com/QianChangUwU/Questionable/releases/tag/v15.756.3.6410) 原版，兼容国服 6409，也可处理已接入片尾保护的指定 6401 构建。请使用未加置顶补丁的输入。工具会核对文件摘要，不支持其他构建。

附带的 QuestionableCreditsGuard 0.1.2 适配国服客户端 `2026.11.25.0000.0000`。片尾数据已释放时，保护组件只拦截对应字幕窗口的危险更新，保留原版字幕跳过与任务逻辑。遇到未确认的客户端，组件会停止注册并保留 QST 原有功能。

## 使用

- 在 QST 点击「开始」后，新接到且有可用路径的任务会移到优先列表首位。当前任务的后续沿用 QST 的接取判断，接到后继续置顶。手动停止、仅做当前任务、隐藏任务和「只接取」仍按原设置处理。
- 「优先任务 → 预设 → 非著名调查员」包含该系列 57 个任务，载入时由 QST 过滤完成状态和不可接取的任务。手动选择预设会替换当前队列。
- 如需恢复队列，先按偏好排好任务，保存为「接续优先」。接取时会同步更新这个预设的首位。登录时只在空队列中恢复仍在进行的任务。调查员系列已接取或上一环已完成且下一环可接时，也恢复预设里的后续。删除该预设可关闭恢复功能。
- 未提供路径、需要手动打本或设置了停止条件时，仍需按 QST 提示处理。补丁不会自行点击开始。

## 构建

使用 .NET 10 SDK。`QstDir` 指向解压后的完整插件目录，`DALAMUD_HOME` 指向卫月库，`DOTNET_X64` 指向 x64 版 `dotnet`，`GAME_EXE` 指向上述版本的原版 `ffxiv_dx11.exe`。Apple 芯片可通过 Rosetta 运行 x64 测试。在本目录执行以下命令。

```bash
export QstDir DALAMUD_HOME
stage=$(mktemp -d)
dotnet build -c Release Patcher -o "$stage/tool"
dotnet "$stage/tool/Patcher.dll" "$QstDir/Questionable.dll" "$stage/ref"
dotnet build -c Release CreditsGuard -o "$stage/out"
dotnet build -c Release Runtime -p:QstRef="$stage/ref" -p:QstDir="$QstDir" -o "$stage/out"
dotnet "$stage/tool/Patcher.dll" "$QstDir/Questionable.dll" "$stage/out" "$stage/out/QstPriority.dll"
dotnet build -c Release Tests -o "$stage/test"
"$DOTNET_X64" "$stage/test/Tests.dll" "$stage/out" "$QstDir" "$DALAMUD_HOME"
dotnet run -c Release --project CreditsGuard/Tests
dotnet run -c Release --project CreditsGuard/Tests/Native -- "$GAME_EXE"
```

最后一项只读取客户端文件并在测试缓冲区运行，不启动游戏。

## 安装和回退

备份插件、配置和 `Questionable/PathData`。任务停止后停用 QST。跨版本升级时先放入完整新版上游文件，保留已登记的插件路径、本机清单标识和启用状态，更新清单版本。再从 `out` 复制 `Questionable.dll`、`QstPriority.dll`、`QuestionableCreditsGuard.dll` 和 `QuestionableCreditsGuard.deps.json`。只登记主插件，`ref` 仅供编译。

启用后等待路径包更新完成。确认日志显示 `QstPriority 1.0.3 active`、`QuestionableCreditsGuard 0.1.2 active` 和成功读入的任务数。回退时停用 QST，还原同一版本的完整插件与路径包。保留新接任务的队列，除非确有需要，不要用旧配置覆盖。
