# Codex 时代归档（2026-10 起的 FF14 工作）

这里是从「打磨光键影」（KeyKing / KeyboundAuto）开始，到卫月插件修修补补期间，**我们自己写的**源码、报告、教程和配置。

原始目录仍在 `~/Documents/Codex/`，本目录由 `tools/archive-import/import_codex.py` 生成，可重复运行（已存在的文件不覆盖）。

## 时间线（对应 Codex 会话）

| 日期 | 会话 | 产出（本归档内） |
|---|---|---|
| 2026-10-27 | 设置 Minion 自动打副本练级 | 相关笔记在 10-31 归档内 |
| 2026-10-28 | 开发 KeyboundAuto 跨平台探测器（魔光键影配套） | `2026-10-28/.../outputs/KeyboundAuto`（设计文档、API 探查、work 根目录的审计 .md/.py） |
| 2026-10-30 | 安装并检查 FF14 卫月插件 | 汇总进 `2026-10-31/zai/` |
| 2026-10-31 起 | 卫月插件维护（Questionable / AutoDuty / BossMod / RSR / TextAdvance / IINACT / 黑屏 / 音频） | `2026-10-31/zai/work/*` 与 `outputs/` |
| 2026-11-19 / 11-20 | 诊断摇杆输入、手柄选敌；Razer Tartarus 映射 | `2026-11-20/razer-tartarus-v2-pro-rz07-0552/` |

## 目录说明（`2026-10-31/zai/work/`）

**自研补丁程序**

| 目录 | 作用 |
|---|---|
| `NpcTalkAuto` | NPC 对话自动翻页 / 过场选项自动选第一项（后来并入 TextAdvance，命令 `/npctalk`） |
| `TextAdvanceExtensionPatcher` | 把上述功能接进 TextAdvance 的补丁与测试 |
| `QuestionableCreditsGuard` / `QuestionableCreditsPatcher` / `QuestionableCreditsHostPatcher` | Questionable 字幕 / 片尾崩溃规避与补丁 |
| `BossModMovementPatcher` | BossMod 移动逻辑补丁（自动战斗与副本衔接） |
| `RsrLocalizationPatcher` / `RsrLocalizationTests` | RSR（RotationSolver）中文界面修复与验证 |
| `IINACTActorCastFix` | IINACT 读条解析修复（另有 `patches/iinact-mobdata` 是后来找到的卡死根因修复） |
| `TartarusAnalog` / `TartarusWineProbe` | Tartarus 手柄映射与 Wine 下的探测工具 |

**审计与修复记录**（同名 `.md` / `.json` 为主要产出）

`black-screen-20261111`、`black-screen-20261112`、`black-screen-audit-20261111`、`native-crash-audit`、
`bossmod-movement-audit`、`duty-combat-audit`、`duty-handoff-audit`、`trial-module-audit-20261110`、
`confirm-prompt-audit`、`confirm-quest-audit`、`cutscene-autoplay-audit`、`yesno-audit`、
`background-*-audit`（点击 / 日志 / 重试 / 运行时 / 设置）、`act-audit-20261110`、
`qst-blue-quest-queue`、`qst-duty-priority-20261119`、`qst-update-20261122`、
`ad-queue-20261125`、`ad-queue-reorder-20261126`、`ad-job-leveling-20261111`、
`skip-config-repair`、`skip-restore`、`credits-*`、`bossmod-package-sync`、`rsr-localization`、
`pictomancy-compat-20261110`、`audio-source-match`。

**教程与配置**

- `autoduty-tutorial`、`rsr-tutorial`、`questionable-tutorial`：给其他 Codex / 人看的操作说明。
- `portable-configs`：去掉个人信息的插件配置模板。
- `2026-10-31/zai/outputs/`：整合包说明（`2026-11-11_v15.0.3.9.txt` 等）与 QST 蓝色任务清单。

## 刻意没有收进来的东西

| 内容 | 原因 |
|---|---|
| BossMod / Questionable / RSR / AutoDuty 的上游源码整份拷贝（`upstream/`、`*-source/`、`upgrade-*`） | 重复上游仓库，且体积大 |
| `keyking-decompiled`、`packager-decompiled` | 第三方闭源插件的反编译产物，不适合公开发布 |
| `魔光键影` 安装包里的 `KeyKing.dll` | 第三方插件二进制 |
| `*.dll / *.zip / *.dmg / *.app`、`bin/`、`obj/`、各类 `*-build` | 构建产物与打包件 |
| `gearsets`、`backups`、`launcher*`、`dalamud` | 账号数据 / 官方组件拷贝，含个人配置 |
| 音频与游戏素材（`audio-switch-20261111` 等大目录） | 素材文件，非代码 |

需要原始文件时去 `~/Documents/Codex/` 对应日期目录找；这些目录不随仓库发布。

## 重新导入

```bash
cd tools/archive-import
python3 import_codex.py --dry-run   # 看会收多少
python3 import_codex.py             # 复制（已存在的不覆盖）
```

## 归档规模

约 1800 个文件、13 MB（2026-12-16 导入）。导入后仓库总体积仍在 20 MB 以内，便于 clone 和 diff。
