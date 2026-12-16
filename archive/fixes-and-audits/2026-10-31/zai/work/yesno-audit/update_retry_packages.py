from pathlib import Path
import hashlib,json,shutil,sys,zipfile

root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
out=root/'outputs';bundle=out/'FF14卫月插件整合包_20261031';npc=out/'NpcTalkAuto'
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1')
source=root/'work/NpcTalkAuto';backup=root/'work/yesno-audit/bundle-before-retry018'
expected=sys.argv[1];tests=sys.argv[2]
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
actual_interval=read(Path('/Users/twiliminal/.xlcore_cn/pluginConfigs/NpcTalkAuto.json'))['IntervalSeconds']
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
assert read(bundle/'payload/configs/NpcTalkAuto.json')['IntervalSeconds']==0.5

retry_text='''Talk正文增加有限补点：首点后若观察到的对话页标识仍未变化，最多再补两次，同一标识最多三次尝试。每次补点至少等待max(用户间隔,0.5秒)，并重新读取窗口、文本标识、可见/就绪态和阻挡窗口。到上限后等待响应，不无限点击。
补点只用于普通/动画Talk正文；选项、是／否确认和接交任务窗口不加重试。主线答案范围、120秒期限和原生自动播放排他检查保持。
新增限频后台诊断和普通Talk发送日志，仅记录窗口是否存在/可见/就绪、OccupiedInQuestEvent、阻挡窗口名、尝试次数和简短状态，不记录对话原文。
用户此前A/B反馈1.10秒时更稳；这是观察反馈，不是根因证明。本次保留当前实际保存的用户间隔（数值快照见hosted-installation.json），新机模板默认0.5秒，不将用户旧试验值强制写回。未改游戏FPS、输入或焦点设置，未新增UI。
此改动针对“首点未推进后一直等待”的可能路径，不能据离线检查宣称后台卡顿根因已确认或所有后台窗口均已解决；实际回调频率仍由游戏决定。'''
note=f'''Talk有限补点与后台诊断更新 0.1.8

{retry_text}

只需重载TextAdvance，不退出游戏或登记新DLL。构建0.1.8、程序集ABI0.1.0.0、配置仍Version5；两个按钮、±0.5和手动输入保持不变。
NpcTalkAuto.dll、NpcTalkAuto.deps.json、TextAdvance.deps.json须配套。
构建零警告零错误、独立源审通过、完整离线检查{tests}；新增8组补点回归并更新3处正文契约。
本次后台补点的实际效果仍待游戏内重载验证；点击发送日志不等于对话已经推进。
'''
(npc/'对话补点更新说明_0.1.8.txt').write_text(note)
manual=(npc/'使用说明.txt').read_text().replace('本地扩展 0.1.7','本地扩展 0.1.8').replace('构建0.1.7、程序集ABI0.1.0.0','构建0.1.8、程序集ABI0.1.0.0')
start=manual.index('0.1.7修复后台编辑态残留和慢帧重置：')
manual=manual[:start]+retry_text+f'\n构建零警告零错误、独立源审通过、完整离线检查{tests}；本次补点实际效果仍需重载后验证。\n'
(npc/'使用说明.txt').write_text(manual)
common={
    'talk_max_attempts_per_identity':3,'talk_max_retries':2,
    'talk_retry_interval':'max(user interval, 0.5 seconds)',
    'choice_yesno_journal_retries':False,
    'background_diagnostic_fields':['status','Talk present','visible','ready','OccupiedInQuestEvent','blocker addon names','attempt number'],
    'diagnostic_logs_dialogue_text':False,'game_fps_input_focus_settings_changed':False,
    'background_root_cause_confirmed':False,'all_background_windows_solved':False,
    'background_live_tested':False}
hosted=read(npc/'hosted-installation.json')
hosted.update(extension_version='0.1.8',companion_sha256=expected,config_schema=5,
    interval_seconds=actual_interval,interval_default_seconds=0.5,preserved_existing_interval=True,
    tests=tests,runtime_verified=False,validation=['0.1.8 build: 0 warnings / 0 errors',
        tests,'independent source review passed; actual retry effect not yet verified'],**common)
write(npc/'hosted-installation.json',hosted)
verification=read(npc/'verification.json')
verification.update(build_version='0.1.8',config_schema=5,scheduler_tests=tests,
    current_validation='0.1.8 build 0 warnings / 0 errors; independent source review passed',
    ui_tests='unchanged two-button UI; actual retry effect awaits gameplay observation',
    runtime_verified=False,actual_confirmation_verified=False,
    files_sha256={p.name:sha(p) for p in sorted((npc/'plugin').iterdir()) if p.is_file()},**common)
write(npc/'verification.json',verification)
manifest_path=bundle/'插件版本与安装清单.json';manifest=read(manifest_path)
manifest['local_extension'].update(companion_version='0.1.8',companion_sha256=expected,config_schema=5)
settings=manifest['final_settings']['NpcTalkAuto'];settings.update(common)
settings.pop('background_long_frame_can_process_fresh_identity_once',None)
settings.update(background_callback_max_dispatches=1,queued_clicks_replayed=False)
validation=manifest['validation']
validation.update(scheduler_tests=tests,
    reason='Latest bounded Talk retries and diagnostics await in-game TextAdvance reload and background observation.',
    latest_npc_extension_0_1_8_runtime_verified=False,
    background_live_tested=False,panel_update_validation='UI unchanged; build/source review passed; retries not gameplay verified')
validation.pop('latest_npc_extension_0_1_7_runtime_verified',None)
write(manifest_path,manifest)
readme_path=bundle/'先读我.txt';readme=readme_path.read_text().replace('NPC对话扩展0.1.7','NPC对话扩展0.1.8').replace('构建0.1.7、程序集ABI0.1.0.0','构建0.1.8、程序集ABI0.1.0.0')
lines=readme.split('\n')
for i,line in enumerate(lines):
    if line.startswith('后台暂停修复：'):lines[i]=retry_text
    if line.startswith('扩展0.1.7构建零警告零错误、'):
        lines[i]=f'扩展0.1.8构建零警告零错误、独立源审通过，完整离线检查{tests}，新增8组补点回归；点击发送不能当作实际推进，不宣称后台根因已确认或全部解决。'
readme='\n'.join(lines).replace('最新0.1.7后台对话行为、主线答案与确认动作、RSR中文界面及跨机器组合效果',
    '最新0.1.8补点实际效果、主线答案与确认动作、RSR中文界面及跨机器组合效果')
readme_path.write_text(readme)
prompt_path=bundle/'给其他Codex的安装提示词.txt';prompt=prompt_path.read_text()
old='当前NPC对话扩展0.1.7，配置仍Version5、程序集ABI0.1.0.0。普通/动画两个按钮、默认0.5、±0.5及两位小数手动输入保持不变。后台修复只检测本面板间隔输入框，不用全局IsAnyItemActive；仅前台且0.5秒内新鲜编辑态阻挡。后台慢帧超过3秒仍可对fresh同identity单次处理，不补发积压点击；前台3秒卡顿保护保留。GameFramework.WindowInactive只读，不改任何游戏FPS/Input设置，也不保证后台严格固定频率。保留目标用户当前已自选的间隔，不用旧日志值或便携模板无条件覆盖。'
new='当前NPC对话扩展0.1.8，配置仍Version5、程序集ABI0.1.0.0。普通/动画两个按钮、默认0.5、±0.5及手动输入保持。新增Talk-only有限补点：首点后同一identity未变化时最多补两次，总计最多三次；补点等待至少max(用户间隔,0.5秒)，每次重新读取窗口/文本标识及全部守卫。Choice、YesNo、Journal不新增重试；不回放积压点击。保留前台3秒卡顿保护、后台新鲜编辑态门控、主线scope/TTL及原生排他守卫。新增限频后台状态日志和普通Talk发送日志，只记Talk是否存在/可见/就绪、OccupiedInQuestEvent、阻挡窗口名、尝试次数和简短状态，不记对话原文；发送日志不等于实际推进。GameFramework.WindowInactive只读，未改任何FPS/Input/Focus设置，不保证后台严格固定频率。用户曾观察1.10秒更稳，但安装更新时保留目标用户当前已自选值，不用旧试验值、旧日志或模板无条件覆盖。不能宣称后台根因已实机证实或全部窗口已经解决。'
assert old in prompt;prompt=prompt.replace(old,new)
old='本次构建零警告零错误、独立源审通过、完整离线检查64/64 passed（10组新增后台/编辑态回归）；主线scope/TTL及原生排他守卫不变。最新0.1.7后台实际对话行为仍待游戏内重载验证，不宣称后台实测成功或严格固定频率。'
new=f'本次构建零警告零错误、独立源审通过、完整离线检查{tests}（新增8组补点回归并更新3处正文契约）；最新0.1.8补点实际效果仍待游戏内重载验证，不把离线检查或发送日志当作实机成功。'
assert old in prompt;prompt=prompt.replace(old,new)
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
extras=[(npc/'使用说明.txt','使用说明.txt'),(npc/'对话补点更新说明_0.1.8.txt','0.1.8更新说明.txt'),
        (npc/'原生字幕接口说明.txt','原生字幕接口说明.txt'),(npc/'主线答案桥接说明.txt','主线答案桥接说明.txt')]
makezip(npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
    [(live/n,prefix+n) for n in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']]+extras)
makezip(npc/'NpcTalkAuto-对话补点更新_0.1.8.zip',
    [(live/n,prefix+n) for n in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json']]
    +[(npc/'对话补点更新说明_0.1.8.txt','更新说明.txt')])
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
    npc_extension_build='0.1.8',npc_config_schema=5,companion_sha256=expected,
    scheduler_tests=tests,panel_update_validation='unchanged UI; build/source review passed; retry gameplay pending',
    sha256sums_entries=len(files),sha256sums_sha256=sha(bundle/'SHA256SUMS.txt'),
    latest_npc_extension_runtime_verified=False,zip_crc_passed=True,all_zip_files_match_sha256=True,**common)
write(out/'整合包校验记录_20261031.json',record)
print(json.dumps({'archive':str(archive),'sha256':sha(archive),'bytes':archive.stat().st_size,
    'files':len(allfiles),'sha256sums_entries':len(files),'companion_sha256':expected,
    'actual_interval_snapshot':actual_interval,
    'all_other_plugin_files_preserved':True,'zip_crc_and_entry_hashes_passed':True},ensure_ascii=False,indent=2))
