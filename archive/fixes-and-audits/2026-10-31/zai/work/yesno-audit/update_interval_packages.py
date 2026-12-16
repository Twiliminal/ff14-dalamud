from pathlib import Path
import hashlib, json, shutil, sys, zipfile

root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
out=root/'outputs'; bundle=out/'FF14卫月插件整合包_20261031'; npc=out/'NpcTalkAuto'
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1')
source=root/'work/NpcTalkAuto'; backup=root/'work/yesno-audit/bundle-before-interval016'
expected=sys.argv[1]
previous_tests='previous 0.1.5: 54/54 passed; not repeated for 0.1.6 UI/default update'
current_validation='0.1.6 build: 0 warnings / 0 errors; independent read-only UI/default review passed'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text())
def write(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def preserve(p):
    if not p.exists():return
    dest=backup/p.relative_to(out)
    if dest.exists():return
    dest.parent.mkdir(parents=True,exist_ok=True)
    if p.is_dir():shutil.copytree(p,dest)
    else:shutil.copy2(p,dest)
assert sha(live/'NpcTalkAuto.dll')==expected
assert sha(live/'TextAdvance.dll')=='969c6411ba6d9e9c8199caf909b0f9b1e6c83824faecbbc45314572d97de9ede'
for p in [bundle,npc/'Source',npc/'plugin',npc/'使用说明.txt',npc/'verification.json',
          npc/'hosted-installation.json',npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
          out/'FF14卫月插件整合包_20261031.zip',out/'整合包校验记录_20261031.json',
          out/'给其他Codex的卫月安装提示词_20261031.txt']:preserve(p)
for dest in [npc/'Source',bundle/'sources/NpcTalkAuto']:
    for p in source.rglob('*'):
        if p.is_file() and not {'bin','obj'}&set(p.relative_to(source).parts):
            target=dest/p.relative_to(source);target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,target)
for name in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json']:shutil.copy2(live/name,npc/'plugin'/name)
shutil.copy2(source/'bin/Release/NpcTalkAuto.json',npc/'plugin/NpcTalkAuto.json')
for name in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']:
    shutil.copy2(live/name,bundle/'payload/plugins/TextAdvance/3.3.0.1'/name)
template=bundle/'payload/configs/NpcTalkAuto.json';config=read(template)
assert config['Version']==5
config['IntervalSeconds']=0.5
write(template,config)

note='''间隔调整更新 0.1.6

默认间隔改为0.5秒；间隔框旁的±按钮每次调整0.5秒。
仍可点击数字直接手动输入，如0.25秒；界面显示两位小数，范围仍为0.1–60秒。
普通与动画正文、选项和已识别确认继续共用该间隔；两个上下文按钮及主线脚本答案优先功能不变。

本机按用户本次明确要求设为0.5秒；新机模板默认0.5秒。
其它电脑升级时保留已有用户自选间隔，不能无条件拿默认模板覆盖个人数值。非法非有限值回退为0.5秒。
只需重载TextAdvance，无需退出游戏或登记新DLL。构建0.1.6、程序集ABI0.1.0.0、配置仍Version5。
NpcTalkAuto.dll、NpcTalkAuto.deps.json、TextAdvance.deps.json配套更新。

本次验证：构建零警告零错误，独立只读UI/默认值审查通过。
54/54为此前0.1.5检查；本次调度和脚本桥接未改，没有重复功能测试或新增低影响UI测试。
最新0.1.6实际加载、0.5步长及手动输入效果仍待游戏内重载确认。
'''
(npc/'间隔调整更新说明_0.1.6.txt').write_text(note)
manual=(npc/'使用说明.txt').read_text().replace('本地扩展 0.1.5','本地扩展 0.1.6')
manual=manual.replace('新机默认1秒，可调0.1–60秒；升级保留用户原有间隔，当前用户已设为1.1秒。',
    '新机默认0.5秒；±按钮每次调整0.5秒，可直接手动输入如0.25，显示两位小数，范围0.1–60秒。升级保留用户自选间隔；本机按本次要求设为0.5秒。')
manual=manual.replace('构建0.1.5、程序集ABI0.1.0.0','构建0.1.6、程序集ABI0.1.0.0')
manual=manual.replace('编译零警告零错误，54/54 passed；最新加载和实际主线答案/确认效果仍需游戏内重载核对，不能用离线检查代替实测。',
    '本次构建零警告零错误、独立只读UI/默认值审查通过。54/54为此前0.1.5检查；本次调度与桥接未变，未重复功能测试。最新0.1.6的实际加载、步长和手动输入仍待游戏内重载确认。')
assert '当前用户已设为1.1秒' not in manual
(npc/'使用说明.txt').write_text(manual)
hosted=read(npc/'hosted-installation.json')
hosted.update(extension_version='0.1.6',companion_sha256=expected,config_schema=5,
    interval_seconds=0.5,interval_default_seconds=0.5,interval_button_step_seconds=0.5,
    interval_manual_input=True,interval_display_decimals=2,
    preserved_existing_interval=True,source_user_requested_interval_reset=True,
    tests=previous_tests,runtime_verified=False,
    validation=[current_validation,previous_tests,'0.1.6 runtime/UI not yet verified'])
write(npc/'hosted-installation.json',hosted)
verification=read(npc/'verification.json')
verification.update(build_version='0.1.6',config_schema=5,interval_default_seconds=0.5,
    interval_button_step_seconds=0.5,interval_manual_input=True,interval_display_decimals=2,
    scheduler_tests=previous_tests,previous_validation_version='0.1.5',
    current_validation=current_validation,
    ui_tests='latest 0.5 step and manual entry await in-game reload verification',
    runtime_verified=False,actual_confirmation_verified=False,
    files_sha256={p.name:sha(p) for p in sorted((npc/'plugin').iterdir()) if p.is_file()})
write(npc/'verification.json',verification)
manifest_path=bundle/'插件版本与安装清单.json';manifest=read(manifest_path)
manifest['local_extension'].update(companion_version='0.1.6',companion_sha256=expected,config_schema=5)
manifest['final_settings']['NpcTalkAuto'].update(interval_seconds=0.5,
    interval_button_step_seconds=0.5,interval_manual_input=True,interval_display_decimals=2)
validation=manifest['validation']
validation.update(scheduler_tests=previous_tests,previous_validation_version='0.1.5',
    reason='Latest 0.5-second step and manual input update awaits in-game TextAdvance reload verification.',
    latest_npc_extension_0_1_6_runtime_verified=False,
    panel_update_validation=current_validation)
validation.pop('latest_npc_extension_0_1_5_runtime_verified',None)
write(manifest_path,manifest)
readme_path=bundle/'先读我.txt';readme=readme_path.read_text().replace('NPC对话扩展0.1.5','NPC对话扩展0.1.6')
readme=readme.replace('构建0.1.5、程序集ABI0.1.0.0、配置Version5；原有按钮和用户间隔保留，新机模板默认1秒。',
    '构建0.1.6、程序集ABI0.1.0.0、配置Version5；原有按钮和用户自选间隔保留。新机模板默认0.5秒，±每次调整0.5秒，也可手动输入如0.25，显示两位小数。')
old='扩展0.1.5编译零警告零错误，完整离线检查54/54 passed；当前Questionable IPC/排队聊天与生命周期集成已审查，仍须区分静态/离线验证与实际游戏交互。'
new='扩展0.1.6构建零警告零错误，独立只读UI/默认值审查通过；此前0.1.5检查54/54通过，本次调度/桥接未改且未重复功能测试。仍区分文件、离线检查和实际游戏交互。'
assert old in readme;readme=readme.replace(old,new)
readme=readme.replace('最新0.1.5主线答案与确认动作、RSR中文界面及跨机器组合效果',
    '最新0.1.6间隔步长和手动输入、主线答案与确认动作、RSR中文界面及跨机器组合效果')
readme_path.write_text(readme)
prompt_path=bundle/'给其他Codex的安装提示词.txt';prompt=prompt_path.read_text()
prompt=prompt.replace('已有用户间隔必须保留，新机模板默认1秒。',
    '已有用户自选间隔必须保留，新机模板默认0.5秒；±按钮每次调整0.5秒，也可手动输入如0.25，显示两位小数，范围0.1–60秒。不要因默认值变化就覆盖目标机已有个人数值。')
prompt=prompt.replace('当前NPC对话扩展0.1.5，配置仍Version5、程序集ABI0.1.0.0。',
    '当前NPC对话扩展0.1.6，配置仍Version5、程序集ABI0.1.0.0。0.1.6只改间隔默认值为0.5、±按钮步长0.5和两位小数显示，仍可直接手动输入；调度与主线桥接逻辑未改。')
prompt=prompt.replace('构建零警告零错误、完整检查54/54 passed；最新主线答案和确认实际效果待游戏内重载验证，不宣称已实测。',
    '本次构建零警告零错误、独立只读UI/默认值审查通过；54/54为此前0.1.5检查，未重复功能测试。最新0.1.6间隔步长与手动输入以及主线答案/确认实际效果仍待游戏内重载验证，不宣称已实测。')
assert '新机模板默认1秒' not in prompt
prompt_path.write_text(prompt);(out/'给其他Codex的卫月安装提示词_20261031.txt').write_text(prompt)
cleanup_path=bundle/'配置清理记录.json';cleanup=read(cleanup_path)
for entry in cleanup['files']:entry['sha256']=sha(bundle/entry['path'])
write(cleanup_path,cleanup)

def makezip(path,pairs):
    temp=path.with_name(path.name+'.tmp')
    with zipfile.ZipFile(temp,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=6) as z:
        for p,arc in pairs:z.write(p,arc)
    with zipfile.ZipFile(temp) as z:
        assert z.testzip() is None
        for p,arc in pairs:assert hashlib.sha256(z.read(arc)).hexdigest()==sha(p),arc
    temp.replace(path)
prefix='TextAdvance/3.3.0.1/'
extras=[(npc/'使用说明.txt','使用说明.txt'),(npc/'间隔调整更新说明_0.1.6.txt','0.1.6更新说明.txt'),
        (npc/'原生字幕接口说明.txt','原生字幕接口说明.txt'),(npc/'主线答案桥接说明.txt','主线答案桥接说明.txt')]
makezip(npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
    [(live/n,prefix+n) for n in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']]+extras)
makezip(npc/'NpcTalkAuto-间隔0.5秒更新_0.1.6.zip',
    [(live/n,prefix+n) for n in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json']]
    +[(npc/'间隔调整更新说明_0.1.6.txt','更新说明.txt')])
files=sorted(p for p in bundle.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
assert not any(p.is_symlink() or {'bin','obj'}&set(p.relative_to(bundle).parts) for p in files)
(bundle/'SHA256SUMS.txt').write_text(''.join(f'{sha(p)}  {p.relative_to(bundle).as_posix()}\n' for p in files))
allfiles=sorted(p for p in bundle.rglob('*') if p.is_file())
archive=out/'FF14卫月插件整合包_20261031.zip'
makezip(archive,[(p,(Path(bundle.name)/p.relative_to(bundle)).as_posix()) for p in allfiles])
for p in (backup/bundle.name/'payload/plugins').rglob('*'):
    if not p.is_file():continue
    rel=p.relative_to(backup/bundle.name)
    if rel.parts[2]=='TextAdvance' and rel.name in {'NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json'}:continue
    assert sha(p)==sha(bundle/rel),rel
record=read(out/'整合包校验记录_20261031.json')
record.update(sha256=sha(archive),bytes=archive.stat().st_size,files=len(allfiles),
    npc_extension_build='0.1.6',npc_config_schema=5,companion_sha256=expected,
    npc_interval_default_seconds=0.5,interval_button_step_seconds=0.5,
    interval_manual_input=True,interval_display_decimals=2,
    scheduler_tests=previous_tests,previous_validation_version='0.1.5',
    panel_update_validation=current_validation,
    sha256sums_entries=len(files),sha256sums_sha256=sha(bundle/'SHA256SUMS.txt'),
    latest_npc_extension_runtime_verified=False,zip_crc_passed=True,all_zip_files_match_sha256=True)
write(out/'整合包校验记录_20261031.json',record)
print(json.dumps({'archive':str(archive),'sha256':sha(archive),'bytes':archive.stat().st_size,
    'files':len(allfiles),'sha256sums_entries':len(files),'companion_sha256':expected,
    'all_other_plugin_files_preserved':True,'zip_crc_and_entry_hashes_passed':True},ensure_ascii=False,indent=2))
