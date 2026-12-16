from pathlib import Path
import hashlib, json, shutil, sys, zipfile

root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
out=root/'outputs'; bundle=out/'FF14卫月插件整合包_20261031'; npc=out/'NpcTalkAuto'
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1')
source=root/'work/NpcTalkAuto'; backup=root/'work/yesno-audit/bundle-before-quest015'
expected=sys.argv[1]; tests=sys.argv[2]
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
assert config['Version']==5 and config['IntervalSeconds']==1

bridge='''Questionable当前任务答案桥接说明 — NpcTalkAuto 0.1.5

当前任务脚本答案优先：是／否按脚本选择；列表可选“等待”“开始”等指定项，允许不是第一项。
没有可用脚本答案时，普通/过场列表保留原来的第一项回退；确认框仅保留精确已知文案“要等同伴们回来吗？”和“要等待莱楠吗？”点是回退（兼容空白及尾部中英文问号）。不会无条件确认任意是／否框。

本地实现：Core/QuestDialogueHints.cs、QuestStepSnapshot.cs、Plugin.cs。
通过公开Questionable.IsRunning与Questionable.GetCurrentStepData IPC获取当前任务步骤范围，没有引用Questionable DLL或新增运行时依赖。
仅接收当前已加载Questionable版本的精确“[QST v版本] Question: '...', scripted: ...”输出，并要求GeneralChatType、空sender、游戏Framework线程及当前任务运行。普通玩家聊天不匹配。
一个建议仅保存在内存，最多120秒，绑定当前任务ID/序列/步骤/交互/区域与单个窗口指针及Setup-Finalize生命周期代数。PostRefresh不换生命周期。
执行前重新核对当前任务、完整问题文案、选项标签、目标项唯一性/可选态及窗口身份；脚本变更、窗口关闭重建、超时或任务变化均不能沿用旧建议。
当前API15的Questionable聊天打印先入队后派发，捕获时绑定当前生命周期；不是根据日志旧行或其它聊天推测答案。

此适配面向包内Questionable15.756.3.2402的当前IPC和scripted输出格式。Questionable/API更新后应重新核对，不假定所有未来格式都兼容。
两个按钮、Version5配置、普通/动画共享间隔、定时Talk点击及原生自动播放防抢跑控制均保留。
本说明和离线检查不代表实际游戏中已成功完成每种“开始/等待/是/否”交互。
'''
(npc/'主线答案桥接说明.txt').write_text(bridge)
for dest in [npc/'Source',bundle/'sources/NpcTalkAuto']:(dest/'主线答案桥接说明.txt').write_text(bridge)
note=f'''主线答案与确认修复 0.1.5

修复普通/动画里的“等待”“开始”和是／否确认漏点。
有当前Questionable脚本答案时优先按脚本选：可以选“否”，也可以选列表里的非第一项。
没有可用脚本答案时保留列表第一项回退；确认只保留精确“要等同伴们回来吗？”和“要等待莱楠吗？”点是回退。
已在重载前打开的“要等待莱楠吗？”窗口也可由精确回退识别；不是任意确认框通用点是。

面板仍是普通对话/剧情动画两个按钮，正文及选项按共享间隔推进；动画原生自动播放先关闭以防抢先推进。
当前用户已调整的1.1秒保留；新机模板默认1秒，不要用模板覆盖用户间隔。
只需重载TextAdvance，不退出游戏，不登记新DLL。构建0.1.5，程序集ABI0.1.0.0，配置仍Version5。
NpcTalkAuto.dll、NpcTalkAuto.deps.json、TextAdvance.deps.json必须配套。

脚本建议最多120秒、单窗口、绑定当前任务步骤；实时重新匹配完整问题和目标项。技术范围见“主线答案桥接说明.txt”。
编译零警告零错误，完整离线检查{tests}；新修复实际游戏内行为仍需重载后核对。
'''
(npc/'主线答案确认修复说明_0.1.5.txt').write_text(note)
manual=f'''NPC 对话自动播放 — TextAdvance 本地扩展 0.1.5

卫月重载TextAdvance后输入 /npctalk。面板为普通对话/剧情动画两个按钮、共享间隔及简短状态，动画中固定显示。
普通与动画正文均按设定秒数点击下一句；选项和已识别确认也使用该间隔。
有当前Questionable脚本答案时优先按脚本选择，包括“是/否”及“等待/开始”等非首项；没有脚本答案时列表保留第一项回退。
确认框无脚本时仅识别精确“要等同伴们回来吗？”和“要等待莱楠吗？”点是回退，不通用确认任意是／否框。
任务名列表仍交给Questionable；其它未匹配确认或被商店/提交窗口阻挡的交互不自动处理。

新机默认1秒，可调0.1–60秒；升级保留用户原有间隔，当前用户已设为1.1秒。
动画定时推进前确认原生自动播放已关闭，避免抢跑；关闭动画按钮只停插件点击，原生保持关闭。
Questionable继续保留“不跳过过场动画或对话”，以便提供scripted答案。
/npctalk 打开设置；on/off同时开关两项；delay 1.5调间隔。

构建0.1.5、程序集ABI0.1.0.0、配置Version5；已有两按钮配置和间隔不重置。
NpcTalkAuto.dll、NpcTalkAuto.deps.json及TextAdvance.deps.json配套更新，不另登记独立版，不需要退出游戏。
桥接说明见“主线答案桥接说明.txt”；原生防抢跑接口来源见“原生字幕接口说明.txt”。不新增插件或运行时依赖。
编译零警告零错误，{tests}；最新加载和实际主线答案/确认效果仍需游戏内重载核对，不能用离线检查代替实测。
'''
(npc/'使用说明.txt').write_text(manual)
hosted=read(npc/'hosted-installation.json')
hosted.update(extension_version='0.1.5',companion_sha256=expected,config_schema=5,
    interval_seconds=1.1,interval_default_seconds=1,preserved_existing_interval=True,
    ordinary_dialogue_first_choice='fallback when no current quest decision',
    cutscene_first_choice='fallback when no current quest decision',
    quest_script_answer_priority=True,
    confirmation_scope='current scoped quest answer or exact known prompt fallback',
    fallback_confirmation_prompts=['要等同伴们回来吗？','要等待莱楠吗？'],
    tests=tests,runtime_verified=False,
    validation=['0.1.5 build: 0 warnings / 0 errors',tests,
                'current Questionable IPC/chat and window-lifecycle integration reviewed'])
write(npc/'hosted-installation.json',hosted)
verification=read(npc/'verification.json')
verification.update(build_version='0.1.5',config_schema=5,quest_script_answer_priority=True,
    ordinary_first_choice='fallback',cutscene_first_choice='fallback',
    confirmation_prompt=['要等同伴们回来吗？','要等待莱楠吗？'],
    confirmation_scope='current scoped quest decision; otherwise exact fallback only',
    scheduler_tests=tests,quest_answer_cache_seconds=120,
    ui_tests='actual current quest answers and confirmations await in-game reload verification',
    runtime_verified=False,actual_confirmation_verified=False,
    files_sha256={p.name:sha(p) for p in sorted((npc/'plugin').iterdir()) if p.is_file()})
write(npc/'verification.json',verification)
manifest_path=bundle/'插件版本与安装清单.json';manifest=read(manifest_path)
manifest['local_extension'].update(companion_version='0.1.5',companion_sha256=expected,config_schema=5)
settings=manifest['final_settings']['NpcTalkAuto']
settings.update(ordinary_dialogue_choice='current quest answer; otherwise first option',
    cutscene_choice='current quest answer; otherwise first option',
    quest_script_answer_priority=True,
    confirmation_scope='current scoped quest answer or exact known fallback prompt',
    confirmation_prompt=['要等同伴们回来吗？','要等待莱楠吗？'])
validation=manifest['validation']
validation.update(scheduler_tests=tests,
    reason='Latest current-quest answers and confirmation fix awaits in-game TextAdvance reload verification.',
    latest_npc_extension_0_1_5_runtime_verified=False,
    latest_quest_answer_confirmation_verified=False,
    panel_update_validation='same two buttons; latest quest decisions await actual in-game verification')
validation.pop('latest_npc_extension_0_1_4_runtime_verified',None)
manifest['quest_dialogue_bridge']={
    'provider':'Questionable','snapshot_provider_version':'15.756.3.2402',
    'public_ipc':['Questionable.IsRunning','Questionable.GetCurrentStepData'],
    'decision_source':'current provider version tag + GeneralChatType + empty sender scripted output',
    'cache':'memory only, one suggestion, max 120 seconds',
    'bound_to':['current quest step','popup pointer','Setup-Finalize generation'],
    'rechecks':['full prompt','answer label','target enabled state','current scope','popup identity'],
    'explanation':'sources/NpcTalkAuto/主线答案桥接说明.txt',
    'new_runtime_dependency':False,'live_behavior_verified':False}
write(manifest_path,manifest)

readme_path=bundle/'先读我.txt';readme=readme_path.read_text().replace('NPC对话扩展0.1.4','NPC对话扩展0.1.5')
start=readme.index('对话功能\n');end=readme.index('\n命令\n',start)
section='''对话功能
面板为普通对话/剧情动画两个按钮、共享秒数和简短状态，动画中固定显示。
普通和动画正文均按所设间隔点击下一句；选项/确认沿用该间隔。动画先关原生自动播放以防抢跑；关按钮停插件点击，原生仍保持关闭。
新增当前Questionable脚本答案优先：是／否与“等待”“开始”等列表项按脚本选择，可能不是第一项；无可用脚本时列表保留第一项回退。
确认无脚本时仅识别精确“要等同伴们回来吗？”和“要等待莱楠吗？”点是回退，不自动确认任意是／否框。
建议只在内存保留最多120秒，绑定当前任务步骤与单个窗口生命周期，执行前重新核对完整文案和目标项，详见sources/NpcTalkAuto/主线答案桥接说明.txt。
构建0.1.5、程序集ABI0.1.0.0、配置Version5；原有按钮和用户间隔保留，新机模板默认1秒。
NpcTalkAuto.dll为TextAdvance同目录依赖，不另登记，DLL和deps须配套。没有新增插件或运行时依赖。
原生防抢跑接口的当前国服/API15静态核对及出处说明仍在sources/NpcTalkAuto/原生字幕接口说明.txt。
'''
readme=readme[:start]+section+readme[end:]
paras=readme.split('\n')
for i,p in enumerate(paras):
    if p.startswith('扩展0.1.4编译零警告零错误；'):
        paras[i]=f'扩展0.1.5编译零警告零错误，完整离线检查{tests}；当前Questionable IPC/排队聊天与生命周期集成已审查，仍须区分静态/离线验证与实际游戏交互。'
readme='\n'.join(paras).replace('最新0.1.4双按钮和定时动画正文、等待同伴实际动作、RSR中文界面及跨机器组合效果',
    '最新0.1.5主线答案与确认动作、RSR中文界面及跨机器组合效果')
readme_path.write_text(readme)
prompt_path=bundle/'给其他Codex的安装提示词.txt';paras=prompt_path.read_text().split('\n\n')
for i,p in enumerate(paras):
    if p.startswith('需要保持的交互设置：'):
        paras[i]='需要保持的交互设置：面板为普通对话/剧情动画两个真按钮、共享间隔和简短状态，动画中固定显示。正文按共享秒数点击下一句，选项/确认沿用间隔；先关闭原生自动播放防止抢跑。选项有当前Questionable脚本答案时优先按脚本选（含否及非首项等待/开始），没有可用脚本时列表保留第一项回退。确认无脚本时只对精确“要等同伴们回来吗？”和“要等待莱楠吗？”点是回退，不扩展成任意是／否框通用确认。已有用户间隔必须保留，新机模板默认1秒。Questionable保持“使用推荐设置自动配置TextAdvance”和“但不跳过过场动画或对话”，以保留scripted答案。'
    if p.startswith('当前 NPC 对话扩展构建0.1.4'):
        paras[i]=f'当前NPC对话扩展0.1.5，配置仍Version5、程序集ABI0.1.0.0。新增QuestDialogueHints与QuestStepSnapshot，通过公开Questionable.IsRunning/GetCurrentStepData IPC和当前版本精确tag、GeneralChatType、空sender的scripted输出获取任务答案，不额外引用Questionable DLL。建议只保留内存单项最多120秒，绑定当前任务步骤、Popup指针及Setup-Finalize代数，执行前重新匹配完整Prompt和唯一可选目标；不能利用旧日志或其它聊天猜答案。请阅读sources/NpcTalkAuto/主线答案桥接说明.txt；目标Questionable版本或API变化时重查IPC、消息格式和生命周期，不假定永久兼容。配套更新NpcTalkAuto.dll、NpcTalkAuto.deps.json和TextAdvance.deps.json，只需重载TextAdvance，不要求退出游戏。保持现有普通/动画两个按钮及用户间隔，不用模板覆盖。原生接口仍只关闭游戏自带自动播放防抢跑，不恢复旧true，Dispose无native调用。构建零警告零错误、完整检查{tests}；最新主线答案和确认实际效果待游戏内重载验证，不宣称已实测。'
prompt='\n\n'.join(paras)
assert '当前 NPC 对话扩展构建0.1.4' not in prompt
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
extras=[(npc/'使用说明.txt','使用说明.txt'),(npc/'主线答案确认修复说明_0.1.5.txt','0.1.5更新说明.txt'),
        (npc/'原生字幕接口说明.txt','原生字幕接口说明.txt'),(npc/'主线答案桥接说明.txt','主线答案桥接说明.txt')]
makezip(npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
    [(live/n,prefix+n) for n in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']]+extras)
makezip(npc/'NpcTalkAuto-主线答案确认修复_0.1.5.zip',
    [(live/n,prefix+n) for n in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json']]
    +[(npc/'主线答案确认修复说明_0.1.5.txt','更新说明.txt'),(npc/'主线答案桥接说明.txt','主线答案桥接说明.txt')])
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
    npc_extension_build='0.1.5',npc_config_schema=5,companion_sha256=expected,
    scheduler_tests=tests,quest_script_answer_priority=True,
    wait_for_companions_confirmation_scope='current scoped quest answer or exact known fallback prompts',
    quest_answer_cache_seconds=120,
    panel_update_validation='same two buttons; latest quest decisions await actual in-game verification',
    sha256sums_entries=len(files),sha256sums_sha256=sha(bundle/'SHA256SUMS.txt'),
    latest_npc_extension_runtime_verified=False,latest_quest_answer_confirmation_verified=False,
    zip_crc_passed=True,all_zip_files_match_sha256=True)
write(out/'整合包校验记录_20261031.json',record)
print(json.dumps({'archive':str(archive),'sha256':sha(archive),'bytes':archive.stat().st_size,
    'files':len(allfiles),'sha256sums_entries':len(files),'companion_sha256':expected,'tests':tests,
    'all_other_plugin_files_preserved':True,'zip_crc_and_entry_hashes_passed':True},ensure_ascii=False,indent=2))
