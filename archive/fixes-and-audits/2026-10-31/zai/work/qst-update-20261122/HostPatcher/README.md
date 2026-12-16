# Questionable 字幕保护组件宿主安装器

此安装器从已核对的原版 Questionable 构建宿主，不以临时三个 `ret` 处理器方案为输入。

原版 Questionable 15.756.3.2402 SHA-256：
`3a9de82e2a0e85966fbd84c73d2e2d4c7993314c31fde6ee07088620738238bf`。

## 生成

需要 .NET 10 SDK 与当前卫月目录内的 Mono.Cecil.dll。原插件目录必须保留其依赖 DLL，供 Cecil 解析原程序集的元数据。

```bash
export DALAMUD_HOME="/path/to/dalamud/Hooks/15.0.3.8"
dotnet run --project Patcher.csproj -c Release -- "/path/to/original-backup/Questionable.dll" "/path/to/QuestionableCreditsGuard.dll" "/path/to/original-plugin-directory" "/path/to/output-directory"
```

`CecilPath` MSBuild 属性也可指定 Mono.Cecil.dll。第三个参数是完整原插件依赖目录，可以与原 DLL 备份所在目录不同。输出目录必须与原输入分开。

生成文件：

- `Questionable.dll`：原版加构造挂载、异步释放包装两个入口。
- `QuestionableCreditsGuard.dll`：保护组件。
- `QuestionableCreditsGuard.deps.json`：组件自身的依赖描述（若原组件旁存在）。

本机原版 Questionable 没有 `Questionable.deps.json`。已核对实际 API15.0.3.8 的插件加载器会按基目录寻找未列出的 DLL，因此保持此方式，不制造新的宿主依赖文件。如果其他已审查源目录带有该文件，安装器仅添加组件的对应项目条目，并核对移除此增量后与原 JSON 完全一致。

宿主原先引用 Dalamud 15.0.3.5，实际运行环境共享 API15.0.3.8。安装器保留原有 API 引用，通过原宿主的参数类型导入组件入口，不重复添加一个新 Dalamud 引用。

## 校验与安装

安装器拒绝错误原始指纹、签名程序集、重复修补、入口 ABI 或原方法结构不符。已序列化宿主的 7152 个方法中仅构造函数与 DisposeAsync 两处改变；三个原版字幕处理器、其他方法、类型、字段和签名逐项保留。只新增一个私有 IDisposable 字段和一个组件程序集引用，原版本与嵌入式 PDB 保留。

将生成的三个文件一同放入既有 Questionable 目录，仅登记主 `Questionable.dll`。不要把保护组件登记为独立插件，不要覆盖用户配置或其他依赖。若游戏正在正常运行，重载 Questionable；若游戏已经崩溃，则替换后正常启动。检查日志中的保护组件 active 信息后，再复测片尾字幕。

回退时停用 Questionable，恢复备份的原版 `Questionable.dll`，移走新增的组件 DLL 与其自身 deps 文件，再加载 Questionable。不得把已安装的临时 `ret` 版本当作原版备份。

此补丁保护已经确认的原生空指针 Update 路径，仍须游戏内验证；不是对所有潜在崩溃的无条件保证。详见相邻保护组件的 README 与测试报告。
