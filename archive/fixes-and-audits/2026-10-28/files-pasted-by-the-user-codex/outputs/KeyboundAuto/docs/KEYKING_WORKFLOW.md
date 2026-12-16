# 0.2.2：按原代码直接迁入

用户先确认Key King 1.0.1.5在本机好用，随后要求主要功能复刻；0.2.0/0.2.1改写路径出现初始化异常及失焦永久暂停。用户进一步明确要求“直接复制它的就行”。因此0.2.2的生产入口已替换为原KeyKing四个反编译C#文件，保留已提供源码的方法正文。

[核对记录](evidence/direct-keyking-source-verification.json)列出15个方法。SetInputText、SendKey、GetVisibleWords/CollectFromUld、HandleAutoDuty、ClickButton/ClickButtonByTextInUld和队长判定等正文经日志前缀规范化后相同。OnFrameworkUpdate只增加原KeyKing仍加载时暂不执行的互斥入口。没有新增输入焦点、标题或事件类型过滤挡住原流程。

外围变更：namespace和插件名称为KeyboundAuto；保留/keyboundauto命令；作者踢嗷嗷；中英文简介和自制图标；加载时打字关闭；停用来源插件避免重复操作；旧配置属性名兼容；移除捐赠按钮。默认Nullable上下文保持反编译源原状态，不借警告修改玩法。

原始整词时序为间隔后Enter、150毫秒后写入Raw/Evaluated、100毫秒后Enter、300毫秒后重新选词。SendMessage按下与释放之间保留原1毫秒间隔。自动排本、出发和结果退出保留原来的节点和事件派发方式；原防暂离每个配置周期发Ctrl。这不构成服务端活动或命中确认，也不保证避免任务搜索处罚。

0.2.1修复的SDK字段布局读取及旧安全控制器仍保存在源码测试中，但不进入本次原代码主路径。之后如需修任务搜索惩罚、范围限制或后台行为，应作为独立功能调整，不能声称此版本已经实现。
