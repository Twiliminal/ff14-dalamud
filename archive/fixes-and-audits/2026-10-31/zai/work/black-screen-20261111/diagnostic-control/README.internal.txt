仅用于已标记的隔离 testroot，不注册到 live。

payload 三文件复制到隔离 devPlugins/DiagnosticControl/0.1.0.0；由隔离配置为它创建新注册 ID。
settings/codex-isolated-test.marker 使用 examples 中同名文件。
settings/pluginConfigs/DiagnosticControl/ 放 diagnostic-control.allow 和初始空 commands.json。
render-safe-configs/ 的树复制到 settings/pluginConfigs/。

commands.json 示例：
{"version":1,"commands":[{"sequence":1,"action":"load","plugin":"IINACT","timeoutSeconds":30}]}
只接受固定 21 InternalName、load/unload、递增唯一序号。每次最多一条在途，checkpoint 防重放。
heartbeat.json 每秒记录 frame/isLoggedIn/公开 IsLoaded；events.jsonl 记录序号、受理及状态观察。
accepted 只代表官方命令已路由。completed 只代表公开 IsLoaded 与目标匹配；尤其 unload=false 不能区分正在卸载/已卸载，仍需结合官方 loader 日志。
无 UI、截图、像素、键鼠、聊天发送、网络、游戏内存或账号读取。
