# 问题报告收集

```bash
python3 tools/issue-report/collect.py --plugin visland --problem "角色卡在墙边不动"
python3 tools/issue-report/collect.py --plugin AutoCollect --problem "错位" --lines 400
```

输出一份 Markdown：仓库提交、系统版本、已装插件版本、配置路径，以及卫月日志里与该插件相关的行（含 HITCH / 异常）。
把它贴到 GitHub Issue（`.github/ISSUE_TEMPLATE/bug_report.md` 里也写了这一步）。

只读日志，不上传任何东西；配置内容不会读入报告（只列文件名与大小），需要附配置请自己脱敏。
