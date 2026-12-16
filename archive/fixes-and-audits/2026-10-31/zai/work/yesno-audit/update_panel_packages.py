from pathlib import Path
import hashlib, json, shutil, sys, zipfile

root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
out=root/'outputs'; bundle=out/'FF14卫月插件整合包_20261031'; npc=out/'NpcTalkAuto'
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1')
source=root/'work/NpcTalkAuto'
backup=root/'work/yesno-audit/bundle-before-panel013'
expected=sys.argv[1]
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
config.update(Version=4,AdvanceNpcDialogue=True,SelectFirstNpcChoice=True,
              SelectFirstCutsceneChoice=True,ConfirmWaitForCompanions=True,ShowDuringCutscenes=True)
assert config['IntervalSeconds']==1
write(template,config)

note='''面板精简更新 0.1.3

现在面板只保留：
自动对话与选择：一个总开关，统一控制普通对话翻页、普通/过场选项第一项及等待同伴确认。
间隔（秒）：沿用已有间隔，可调0.1–60秒。
简短运行状态。

面板在剧情动画中固定保持显示。已移除分项开关、显示开关、长说明、操作计数和倒计时。
过场正文仍使用游戏原生自动播放；等待同伴仍只匹配完整提示“要等同伴们回来吗？”，不扩大到其它是／否框。
各功能统一开启/关闭，执行异常或请求失败时会统一关闭总开关。

只需在卫月重载 TextAdvance，再输入 /npctalk；无需退出游戏或登记新DLL。
构建0.1.3、程序集ABI0.1.0.0、配置Version4，配套更新companion和TextAdvance.deps.json。
旧四个开关只要有一个开启，迁移后总开关开启；旧四项全部关闭则保持关闭。用户已有等待间隔保留。
新电脑模板总开关默认开启、间隔默认1秒。不要用模板覆盖已有用户间隔。

本次为面板/总开关整合，确认识别与Core计时逻辑未变；编译零警告零错误。
0.1.2已有28/28 Core保护测试通过，本次未新增或重复低影响UI测试。
最新0.1.3的游戏内加载、面板和实际交互仍需重载后确认。
'''
(npc/'面板精简更新说明_0.1.3.txt').write_text(note)
manual='''NPC 对话自动播放 — TextAdvance 本地扩展 0.1.3

在卫月重载TextAdvance，输入 /npctalk 打开“自动对话”面板；不退出游戏，不另行登记NpcTalkAuto.dll。

面板只有一个“自动对话与选择”总开关、间隔和简短状态。
总开关统一控制普通NPC翻页、普通及过场选项自动选择第一项，以及“要等同伴们回来吗？”自动点是。
面板在剧情动画中固定显示；过场正文继续使用游戏原生自动播放。
新电脑默认1秒，可调0.1–60秒，升级时保留用户已有间隔。

确认范围未变：仅识别上述完整等待同伴文案，兼容空白及尾部中英文问号，不通用确认任意是／否窗口。
普通选项支持SelectString、SelectIconString；过场另支持CutSceneSelectString。
真实任务名列表交给Questionable；接交任务、物品提交、商店和未识别确认框不自动操作。

命令：/npctalk 打开设置；/npctalk on 或 off 统一开关；/npctalk delay 1.5 调整间隔。
Questionable继续保留“但不跳过过场动画或对话”。
构建0.1.3、程序集ABI0.1.0.0、配置Version4；旧四项任一开启则总开关开启，全关则保持关闭。
动画显示固定开启。执行异常/请求失败时统一关闭总开关，用户可在面板重新开启。
保留NpcTalkAuto.json中的用户间隔，不用默认模板覆盖。
NpcTalkAuto.dll、NpcTalkAuto.deps.json和TextAdvance.deps.json须配套，不另行启用独立版。

编译零警告零错误。确认和Core逻辑未变；此前0.1.2的28/28保护测试通过，本次未新增或重复低影响UI测试。
实际0.1.3面板和交互效果待游戏内重载确认。原版备份另存于本机，不混入跨电脑包。
'''
(npc/'使用说明.txt').write_text(manual)

hosted=read(npc/'hosted-installation.json')
hosted.update(extension_version='0.1.3',companion_sha256=expected,config_schema=4,
              unified_automation_toggle=True,independent_feature_switches=False,
              panel_visible_in_cutscenes_fixed=True,interval_seconds=0.4999999,
              tests='0.1.2 Core 28/28 passed; Core unchanged in 0.1.3; UI tests not repeated',
              runtime_verified=False,
              validation=['0.1.3 build: 0 warnings / 0 errors',
                          '0.1.2 Core 28/28 passed; confirmation/Core unchanged',
                          'low-impact UI tests not added or repeated',
                          'existing host lifecycle fixture previously passed'])
write(npc/'hosted-installation.json',hosted)
verification=read(npc/'verification.json')
verification.update(build_version='0.1.3',config_schema=4,unified_automation_toggle=True,
                    independent_feature_switches=False,panel_visible_in_cutscenes_fixed=True,
                    scheduler_tests='0.1.2 Core 28/28 passed; unchanged in 0.1.3',
                    ui_tests='not added/repeated for panel-only change',runtime_verified=False,
                    actual_confirmation_verified=False,
                    files_sha256={p.name:sha(p) for p in sorted((npc/'plugin').iterdir()) if p.is_file()})
write(npc/'verification.json',verification)
manifest_path=bundle/'插件版本与安装清单.json';manifest=read(manifest_path)
manifest['local_extension'].update(companion_version='0.1.3',companion_sha256=expected,config_schema=4)
manifest['final_settings']['NpcTalkAuto'].update(unified_automation_toggle=True,
    independent_feature_switches=False,panel_visible_in_cutscenes_fixed=True,
    legacy_toggle_migration='OR: any old toggle true enables all; all false remains off',
    panel_contents=['automation toggle','interval seconds','short status'])
validation=manifest['validation']
validation.update(scheduler_tests='0.1.2 Core 28/28 passed; Core unchanged in 0.1.3',
    reason='Latest unified panel and automation toggle await in-game TextAdvance reload verification.',
    latest_npc_extension_0_1_3_runtime_verified=False,
    panel_update_validation='0 warnings / 0 errors; low-impact UI tests not added/repeated')
validation.pop('latest_npc_extension_0_1_2_runtime_verified',None)
write(manifest_path,manifest)

readme_path=bundle/'先读我.txt';readme=readme_path.read_text()
readme=readme.replace('NPC对话扩展0.1.2','NPC对话扩展0.1.3')
start=readme.index('对话功能\n');end=readme.index('\n命令\n',start)
section='''对话功能
面板精简为一个“自动对话与选择”总开关、等待间隔和简短状态；动画中固定显示，不再显示分项开关、长说明、操作计数和倒计时。
总开关统一控制普通NPC翻页、普通/过场选项第一项及等待同伴确认；过场正文继续使用游戏原生自动播放。
等待同伴只识别“要等同伴们回来吗？”完整文案，不通用确认任意是／否框。
新机模板默认1秒，可调0.1–60秒；升级保留用户间隔。旧四项任一开启则迁移为总开关开启，全关则保持关闭。
NpcTalkAuto.dll是TextAdvance同目录依赖，不另行登记；主DLL、deps.json及companion必须配套。
构建0.1.3、程序集ABI0.1.0.0、配置Version4；失败和异常统一关闭总开关。
'''
readme=readme[:start]+section+readme[end:]
readme=readme.replace('扩展编译零警告零错误，28/28离线测试通过；既有挂接生命周期夹具通过。',
    '扩展0.1.3编译零警告零错误；确认/Core逻辑未变，0.1.2已有28/28保护测试通过。本次未新增或重复低影响UI测试；既有挂接生命周期夹具此前通过。')
readme=readme.replace('最新0.1.2等待同伴功能、RSR中文界面及跨机器组合效果',
    '最新0.1.3精简面板和总开关、等待同伴实际动作、RSR中文界面及跨机器组合效果')
readme_path.write_text(readme)

prompt_path=bundle/'给其他Codex的安装提示词.txt';prompt=prompt_path.read_text()
paras=prompt.split('\n\n')
for i,p in enumerate(paras):
    if p.startswith('需要保持的交互设置：'):
        paras[i]='需要保持的交互设置：面板只保留“自动对话与选择”总开关、间隔和简短状态，动画中固定显示。总开关统一控制普通NPC翻页、普通及过场第一选项和已识别的等待同伴确认，不恢复分项开关、计数、倒计时和长说明。新机默认1秒，可由/npctalk调整；升级保留用户间隔。过场正文交给游戏原生自动播放。Questionable保留“使用推荐设置自动配置TextAdvance”和“但不跳过过场动画或对话”。'
    if p.startswith('当前 NPC 对话扩展构建版本为0.1.2'):
        paras[i]='当前 NPC 对话扩展构建版本0.1.3、配置Version4、程序集ABI0.1.0.0。旧四个功能开关按OR合并：任一开启则迁移为总开关开启，全部关闭则保持关闭；四字段为兼容旧配置保留，面板不再提供独立开关。ShowDuringCutscenes固定true。保留原IntervalSeconds，不恢复成模板默认1秒；异常和执行失败时统一关闭总开关。等待同伴仍只匹配完整提示“要等同伴们回来吗？”，兼容空白及尾部中英文问号，不扩大到其它是／否框。配套更新NpcTalkAuto.dll、NpcTalkAuto.deps.json和TextAdvance.deps.json，只需重载TextAdvance，不要求退出游戏。本次仅精简面板和统一开关，确认/Core逻辑未变，构建零警告零错误；0.1.2已有28/28 Core保护测试通过，未新增或重复低影响UI测试。0.1.3游戏内面板和实际行为仍待验证，不得宣称已实测。'
prompt='\n\n'.join(paras)
assert '构建版本为0.1.2' not in prompt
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
makezip(npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
    [(live/n,prefix+n) for n in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']]
    +[(npc/'使用说明.txt','使用说明.txt'),(npc/'面板精简更新说明_0.1.3.txt','0.1.3更新说明.txt')])
makezip(npc/'NpcTalkAuto-面板精简更新_0.1.3.zip',
    [(live/n,prefix+n) for n in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json']]
    +[(npc/'面板精简更新说明_0.1.3.txt','更新说明.txt')])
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
    npc_extension_build='0.1.3',npc_config_schema=4,companion_sha256=expected,
    unified_automation_toggle=True,panel_visible_in_cutscenes_fixed=True,
    scheduler_tests='0.1.2 Core 28/28 passed; Core unchanged in 0.1.3',
    panel_update_validation='0 warnings / 0 errors; low-impact UI tests not added/repeated',
    sha256sums_entries=len(files),sha256sums_sha256=sha(bundle/'SHA256SUMS.txt'),
    latest_npc_extension_runtime_verified=False,zip_crc_passed=True,all_zip_files_match_sha256=True)
write(out/'整合包校验记录_20261031.json',record)
print(json.dumps({'archive':str(archive),'sha256':sha(archive),'bytes':archive.stat().st_size,
    'files':len(allfiles),'sha256sums_entries':len(files),'companion_sha256':expected,
    'all_other_plugin_files_preserved':True,'zip_crc_and_entry_hashes_passed':True},ensure_ascii=False,indent=2))
