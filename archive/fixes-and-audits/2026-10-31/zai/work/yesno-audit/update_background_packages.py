from pathlib import Path
import hashlib, json, shutil, sys, zipfile

root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
out=root/'outputs'; bundle=out/'FF14卫月插件整合包_20261031'; npc=out/'NpcTalkAuto'
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1')
source=root/'work/NpcTalkAuto'; backup=root/'work/yesno-audit/bundle-before-background017'
expected=sys.argv[1]; tests=sys.argv[2]
current_validation='0.1.7 build: 0 warnings / 0 errors; independent source review passed; background gameplay not verified'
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

note=f'''后台对话暂停修复 0.1.7

针对切出游戏后自动对话暂停，修复了两条暂停路径：
只检测本面板间隔输入框的编辑状态，不再用全局“任意控件激活”阻挡自动对话；编辑状态仅在前台且0.5秒内有效，切到后台或Draw停止留下的旧状态不会永久挡住。
后台慢帧超过3秒时，重新读取的同一对话/选项/确认可在下一次游戏回调单次处理，不反复重置计时，也不补发积压点击；前台3秒卡顿保护仍保留。

普通/动画按钮、主线答案绑定和120秒期限、窗口及原生播放排他检查保持不变。
本机用户当前自选间隔原样保留（数值快照见hosted-installation.json）；新机模板默认0.5秒。±按钮仍步进0.5，手动输入和两位小数显示不变。
未修改游戏FPS、后台帧率或输入设置。实际后台运行取决于游戏Framework回调，不能承诺后台严格按设定秒数刷新。

只需重载TextAdvance，不退出游戏或登记新DLL。构建0.1.7、程序集ABI0.1.0.0、配置仍Version5。
NpcTalkAuto.dll、NpcTalkAuto.deps.json、TextAdvance.deps.json须配套。
构建零警告零错误、独立源审通过、完整离线检查{tests}（含10组新增后台/编辑态回归）。
最新后台实际行为、加载和UI仍待游戏内重载验证，尚不能称后台实测成功。
'''
(npc/'后台对话修复说明_0.1.7.txt').write_text(note)
manual=(npc/'使用说明.txt').read_text().replace('本地扩展 0.1.6','本地扩展 0.1.7')
manual=manual.replace('本机按本次要求设为0.5秒。','本机用户当前自选间隔原样保留。')
manual=manual.replace('构建0.1.6、程序集ABI0.1.0.0','构建0.1.7、程序集ABI0.1.0.0')
old='本次构建零警告零错误、独立只读UI/默认值审查通过。54/54为此前0.1.5检查；本次调度与桥接未变，未重复功能测试。最新0.1.6的实际加载、步长和手动输入仍待游戏内重载确认。'
new=f'0.1.7修复后台编辑态残留和慢帧重置：只以本间隔框前台新鲜编辑态暂停；后台同页最多单次处理、不补发积压点击，前台3秒卡顿保护保留。主线任务范围/期限和原生排他检查不变。未修改游戏FPS或Input设置，后台频率受实际游戏回调限制，不保证严格按设定秒数刷新。\n构建零警告零错误、独立源审通过、完整离线检查{tests}；最新加载与后台实际效果仍需游戏内重载验证。'
assert old in manual;manual=manual.replace(old,new)
(npc/'使用说明.txt').write_text(manual)
hosted=read(npc/'hosted-installation.json')
hosted.update(extension_version='0.1.7',companion_sha256=expected,config_schema=5,
    interval_seconds=actual_interval,interval_default_seconds=0.5,preserved_existing_interval=True,
    interval_snapshot_source='read current live config during packaging; config was not written',
    source_user_requested_interval_reset=False,tests=tests,runtime_verified=False,
    background_live_tested=False,background_exact_interval_guaranteed=False,
    game_fps_input_settings_changed=False,
    validation=[current_validation,tests,'10 new background/editing-state regression groups'])
write(npc/'hosted-installation.json',hosted)
verification=read(npc/'verification.json')
verification.update(build_version='0.1.7',config_schema=5,scheduler_tests=tests,
    current_validation=current_validation,background_live_tested=False,
    background_exact_interval_guaranteed=False,game_fps_input_settings_changed=False,
    ui_tests='latest background/editing-gate behavior awaits in-game verification',
    runtime_verified=False,actual_confirmation_verified=False,
    files_sha256={p.name:sha(p) for p in sorted((npc/'plugin').iterdir()) if p.is_file()})
verification.pop('previous_validation_version',None)
write(npc/'verification.json',verification)
manifest_path=bundle/'插件版本与安装清单.json';manifest=read(manifest_path)
manifest['local_extension'].update(companion_version='0.1.7',companion_sha256=expected,config_schema=5)
manifest['final_settings']['NpcTalkAuto'].update(
    background_editing_state_expires_seconds=0.5,
    background_long_frame_can_process_fresh_identity_once=True,
    foreground_long_frame_restart_seconds=3,
    queued_clicks_replayed=False,game_fps_input_settings_changed=False,
    background_exact_interval_guaranteed=False)
validation=manifest['validation']
validation.update(scheduler_tests=tests,
    reason='Latest background/editing-state fix awaits in-game TextAdvance reload and background interaction verification.',
    latest_npc_extension_0_1_7_runtime_verified=False,
    background_live_tested=False,panel_update_validation=current_validation)
validation.pop('latest_npc_extension_0_1_6_runtime_verified',None)
validation.pop('previous_validation_version',None)
write(manifest_path,manifest)
readme_path=bundle/'先读我.txt';readme=readme_path.read_text().replace('NPC对话扩展0.1.6','NPC对话扩展0.1.7')
readme=readme.replace('构建0.1.6、程序集ABI0.1.0.0','构建0.1.7、程序集ABI0.1.0.0')
marker='原生防抢跑接口的当前国服/API15静态核对及出处说明仍在sources/NpcTalkAuto/原生字幕接口说明.txt。'
assert marker in readme
readme=readme.replace(marker,marker+'\n后台暂停修复：仅本间隔输入框的前台新鲜编辑态会暂停；后台慢帧不反复重置，同一页最多单次处理、不补发积压点击，前台3秒卡顿保护保留。未改FPS/Input，实际后台间隔受游戏回调限制，不保证严格按设定秒数刷新。')
old='扩展0.1.6构建零警告零错误，独立只读UI/默认值审查通过；此前0.1.5检查54/54通过，本次调度/桥接未改且未重复功能测试。仍区分文件、离线检查和实际游戏交互。'
new=f'扩展0.1.7构建零警告零错误、独立源审通过，完整离线检查{tests}，新增10组后台/编辑态回归。仍区分文件、离线检查和实际游戏交互，尚无本版后台实测结论。'
assert old in readme;readme=readme.replace(old,new)
readme=readme.replace('最新0.1.6间隔步长和手动输入、主线答案与确认动作、RSR中文界面及跨机器组合效果',
    '最新0.1.7后台对话行为、主线答案与确认动作、RSR中文界面及跨机器组合效果')
readme_path.write_text(readme)
prompt_path=bundle/'给其他Codex的安装提示词.txt';prompt=prompt_path.read_text()
prompt=prompt.replace('当前NPC对话扩展0.1.6，配置仍Version5、程序集ABI0.1.0.0。0.1.6只改间隔默认值为0.5、±按钮步长0.5和两位小数显示，仍可直接手动输入；调度与主线桥接逻辑未改。',
    '当前NPC对话扩展0.1.7，配置仍Version5、程序集ABI0.1.0.0。普通/动画两个按钮、默认0.5、±0.5及两位小数手动输入保持不变。后台修复只检测本面板间隔输入框，不用全局IsAnyItemActive；仅前台且0.5秒内新鲜编辑态阻挡。后台慢帧超过3秒仍可对fresh同identity单次处理，不补发积压点击；前台3秒卡顿保护保留。GameFramework.WindowInactive只读，不改任何游戏FPS/Input设置，也不保证后台严格固定频率。保留目标用户当前已自选的间隔，不用旧日志值或便携模板无条件覆盖。')
prompt=prompt.replace('新增QuestDialogueHints与QuestStepSnapshot','主线桥接使用QuestDialogueHints与QuestStepSnapshot')
old='本次构建零警告零错误、独立只读UI/默认值审查通过；54/54为此前0.1.5检查，未重复功能测试。最新0.1.6间隔步长与手动输入以及主线答案/确认实际效果仍待游戏内重载验证，不宣称已实测。'
new=f'本次构建零警告零错误、独立源审通过、完整离线检查{tests}（10组新增后台/编辑态回归）；主线scope/TTL及原生排他守卫不变。最新0.1.7后台实际对话行为仍待游戏内重载验证，不宣称后台实测成功或严格固定频率。'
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
extras=[(npc/'使用说明.txt','使用说明.txt'),(npc/'后台对话修复说明_0.1.7.txt','0.1.7更新说明.txt'),
        (npc/'原生字幕接口说明.txt','原生字幕接口说明.txt'),(npc/'主线答案桥接说明.txt','主线答案桥接说明.txt')]
makezip(npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
    [(live/n,prefix+n) for n in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']]+extras)
makezip(npc/'NpcTalkAuto-后台对话修复_0.1.7.zip',
    [(live/n,prefix+n) for n in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json']]
    +[(npc/'后台对话修复说明_0.1.7.txt','更新说明.txt')])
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
    npc_extension_build='0.1.7',npc_config_schema=5,companion_sha256=expected,
    scheduler_tests=tests,panel_update_validation=current_validation,
    background_live_tested=False,background_exact_interval_guaranteed=False,
    game_fps_input_settings_changed=False,
    sha256sums_entries=len(files),sha256sums_sha256=sha(bundle/'SHA256SUMS.txt'),
    latest_npc_extension_runtime_verified=False,zip_crc_passed=True,all_zip_files_match_sha256=True)
record.pop('previous_validation_version',None)
write(out/'整合包校验记录_20261031.json',record)
print(json.dumps({'archive':str(archive),'sha256':sha(archive),'bytes':archive.stat().st_size,
    'files':len(allfiles),'sha256sums_entries':len(files),'companion_sha256':expected,
    'all_other_plugin_files_preserved':True,'zip_crc_and_entry_hashes_passed':True},ensure_ascii=False,indent=2))
