#!/usr/bin/env python3
"""Create public installation ZIPs from a fixed, verified runtime-file allowlist."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

root = Path(__file__).resolve().parents[1]
out = root.parent
version = ET.parse(root / "src/KeyboundAuto/KeyboundAuto.csproj").findtext(".//Version")
subprocess.run([sys.executable, str(root / "scripts/verify-gameplay-source.py")], check=True)
runtime = ("KeyboundAuto.dll", "KeyboundAuto.Core.dll", "KeyboundAuto.json",
           "KeyboundAuto.deps.json", "images/icon.png")
payload = {name: (root / "dist" / name).read_bytes() for name in runtime}
manifest = json.loads(payload["KeyboundAuto.json"])
assert manifest["AssemblyVersion"] == version + ".0"
assert manifest["Author"] == "踢嗷嗷" and manifest["InternalName"] == "KeyboundAuto"
assert manifest["DalamudApiLevel"] == 15
assert manifest["Description"] == manifest["Punchline"] == "狒山词霸！魔光键影自动打字！"
deps = json.loads(payload["KeyboundAuto.deps.json"])
assert "KeyboundAuto/" + version in deps["libraries"]
assert payload["images/icon.png"][:8] == b"\x89PNG\r\n\x1a\n"
assert int.from_bytes(payload["images/icon.png"][16:20], "big") == 256
assert int.from_bytes(payload["images/icon.png"][20:24], "big") == 256
payload["README_ZH.md"] = (root / "docs/DISTRIBUTION_INSTALL_ZH.md").read_bytes()
payload["README_EN.md"] = (root / "docs/DISTRIBUTION_INSTALL_EN.md").read_bytes()
payload["RELEASE_NOTES.txt"] = f"""KeyboundAuto {version}
作者：踢嗷嗷
狒山词霸！魔光键影自动打字！

新增：控制页点击“NPC 交互确认键”后，按下目标单键即可识别保存，Esc取消；默认小键盘0。
不自动读取或更改游戏绑定。设置期间暂停插件发键，结束即恢复，配置开关值不变。
此设置只影响打开报名 NPC 对话，支持单个按键；打字仍使用 Enter 提交。
保留：继续/停止按钮、四页界面、状态文字、作者、简介和图标。
玩法：13个核心方法与0.2.2基线保持一致；HandleAutoDuty仅一次固定按键替换为配置按键。
OnFrameworkUpdate仅新增设置按键期间的暂停保护；上述两处正规化后校验全部15方法。
正常使用时，打字、申请、出发、退本及防暂离流程不变。
原有配置开关、每次加载默认关闭打字的行为保持不变。正常使用无需手动采集或导出。
本安装包只含运行文件、图标及安装说明，不含个人配置、日志、诊断导出或调试PDB。
安装方法请看README_ZH.md。英文说明包只替换列表简介，不是英文客户端适配版。

Build and source checks are separate from in-game acceptance testing.
API 15 / .NET 10 / Windows x64; macOS requires a compatible Wine launcher.
Chinese-client gameplay derived from user-provided Key King 1.0.1.5 (author field: tynia).
No claim of a completed automatic round or compatibility with every client.
""".encode("utf-8")

def digest(data):
    return hashlib.sha256(data).hexdigest()

summaries = []
for variant, english in (("安装包", False), ("English-description", True)):
    files = dict(payload)
    if english:
        translated = dict(manifest)
        translated["Description"] = translated["Punchline"] = "FFXIV Wordmaster! Auto-typing for Keybound Brawler!"
        files["KeyboundAuto.json"] = (json.dumps(translated, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    files["SHA256SUMS.txt"] = "".join(f"{digest(data)}  {name}\n" for name, data in sorted(files.items())).encode("utf-8")
    archive = out / f"KeyboundAuto-v{version}-{variant}.zip"
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for name, data in sorted(files.items()):
            info = zipfile.ZipInfo("KeyboundAuto/" + name, (2026, 10, 29, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o100644 << 16
            z.writestr(info, data)
    with zipfile.ZipFile(archive) as z:
        assert set(z.namelist()) == {"KeyboundAuto/" + n for n in files}
        assert z.testzip() is None
        for name, data in files.items():
            assert z.read("KeyboundAuto/" + name) == data
            if name.endswith((".md", ".txt", ".json")):
                for private in ("/Users/twiliminal", "Z:\\Users\\twiliminal", "WorkingPluginId", "accountLinkId"):
                    assert private not in data.decode("utf-8"), (name, private)
    assert files["KeyboundAuto.dll"] == payload["KeyboundAuto.dll"]
    summaries.append({"File": archive.name, "Sha256": digest(archive.read_bytes()),
                      "Entries": len(files), "PluginSha256": digest(files["KeyboundAuto.dll"]),
                      "ManifestOnlyEnglishDescription": english})
(root / "dist/SHA256SUMS.txt").write_text("".join(f"{digest(payload[n])}  {n}\n" for n in runtime), encoding="utf-8")
print(json.dumps(summaries, ensure_ascii=False, indent=2))
