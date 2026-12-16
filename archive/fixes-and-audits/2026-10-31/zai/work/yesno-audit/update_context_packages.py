from pathlib import Path
import hashlib, json, shutil, sys, zipfile

root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
out=root/'outputs'; bundle=out/'FF14卫月插件整合包_20261031'; npc=out/'NpcTalkAuto'
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1')
source=root/'work/NpcTalkAuto'; backup=root/'work/yesno-audit/bundle-before-context014'
expected=sys.argv[1]; migration_tests=sys.argv[2]
test_summary='40/40 passed: 28 existing Core guards + 7 configuration cases + 5 timed cutscene cases'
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
config.update(Version=5,NpcEnabled=True,CutsceneEnabled=True,AdvanceNpcDialogue=True,
              SelectFirstNpcChoice=True,SelectFirstCutsceneChoice=True,
              ConfirmWaitForCompanions=True,ShowDuringCutscenes=True)
assert config['IntervalSeconds']==1
write(template,config)

interface_note='''定时字幕模式的原生自动播放控制：来源与适配范围

接口线索来自 anti-matt-er/ZQOLSmartAutoAdvance：
https://github.com/anti-matt-er/ZQOLSmartAutoAdvance/blob/fd9f184ff385bb3c2659c96ab04c4cbda8b52165/SmartAutoAdvance/ClientFunctions.cs
参考其原生Toggle入口与“先读当前状态、仅在需要时切换”的控制方式；本扩展用它关闭原生自动播放，防止抢先推进，不是启用原生字幕节奏。无需安装该插件。
本扩展没有集成其声音/资源hook，也未使用已失效的旧GetAutoAdvance签名。

本机国服2026.10.06客户端和Dalamud15.0.3.8/API15已做静态核对：Toggle签名在.text唯一匹配；通过公开AtkStage.GetNumberArrayData(NumberArrayType.Talk)读状态，Talk索引36，IntArray[2]的bit0为自动字幕状态。
本地实现NativeCutsceneAutoPlay.cs使用pauseMode=2保留原pause位，按需调用Toggle并重新读取状态，不把无有效返回值的原生函数当作成功ACK。
普通和动画正文均按用户所设间隔点击下一句；选项/已识别确认沿用相同间隔。动画计时前确认原生自动播放已关，刚切换关闭状态时重新计时，点击前再核对一次，防止两套机制抢先推进。
仅在实际剧情上下文、Talk已就绪且没有选项/确认/设置阻挡时控制。关闭动画按钮后停止插件点击，原生自动播放保持关闭；不会恢复旧true状态，Dispose也不调用原生函数。
接口不可用或关闭状态无法确认时暂停动画控制，普通对话功能仍保留。

以上是当前版本静态核对和本地适配，不代表其它游戏/API版本兼容，也不代表实际剧情点击已验证。目标客户端变化时应重新核对，不能复制硬编码地址或恢复旧getter。
分发仅含本地实现和本说明，不含克隆仓库、完整游戏文件、账号或运行日志；没有新增插件或运行时依赖。
'''
(npc/'原生字幕接口说明.txt').write_text(interface_note)
for dest in [npc/'Source',bundle/'sources/NpcTalkAuto']:
    (dest/'原生字幕接口说明.txt').write_text(interface_note)
note=f'''普通对话与剧情动画分开控制更新 0.1.4

面板保留两个按钮、共享间隔和简短状态：
“普通对话：开/关”控制普通翻页、普通选项第一项和已识别的等待同伴确认。
“剧情动画：开/关”控制动画正文定时下一句、过场选项第一项和过场中的已识别确认。
普通和动画正文都按共享秒数推进；选项/确认也使用该间隔。悬停间隔可看简短提示。
面板固定在剧情动画中显示，不恢复长说明、计数和倒计时。
等待同伴范围仍只识别“要等同伴们回来吗？”完整文案，不扩大到任意是／否框。

只需重载卫月的TextAdvance，再输入 /npctalk；无需退出游戏、额外安装插件或登记新DLL。
构建0.1.4，程序集ABI0.1.0.0，配置Version5。旧v4及更旧配置：普通三项（翻页/普通选择/等待确认）OR合并成NpcEnabled；旧过场选择项迁移为CutsceneEnabled。旧字段同步保留兼容。
升级保留现有等待秒数；新电脑模板两按钮默认开启、间隔1秒。Questionable继续保留“不跳过过场动画或对话”。

原生接口仅用于先关闭游戏自带自动播放，避免抢先推进；关闭动画按钮只停插件点击，原生仍保持关闭，不恢复旧自动播放状态。接口不可用时暂停动画控制；普通对话不依赖此接口。来源与范围见“原生字幕接口说明.txt”。
构建零警告零错误；完整检查{test_summary}，其中配置迁移检查{migration_tests}。
最新0.1.4的实际按钮和定时点击行为仍需游戏内重载后验证。
'''
(npc/'普通与动画分开控制更新说明_0.1.4.txt').write_text(note)
manual=f'''NPC 对话自动播放 — TextAdvance 本地扩展 0.1.4

卫月重载TextAdvance后输入 /npctalk。面板是两个按钮、一个间隔和简短状态，动画中固定显示。
普通对话：开/关 —— 普通NPC自动翻页、普通选项第一项，以及已识别等待同伴确认。
剧情动画：开/关 —— 动画正文定时下一句、过场选项第一项，以及过场里的已识别等待同伴确认。
两个按钮独立控制各自上下文。原生接口不可用时仅动画功能不可用，普通功能仍可使用。

普通与动画正文均按共享间隔点击下一句；选项和确认也沿用此间隔。新机默认1秒，可调0.1–60秒；升级保留用户现有间隔。
确认仍仅识别“要等同伴们回来吗？”完整文案（兼容空白及尾部问号），不是任意是／否框通用确认。
普通选项支持SelectString/SelectIconString，过场另支持CutSceneSelectString；真实任务名列表交给Questionable。
接交任务、物品提交、商店和未识别确认框不自动操作。Questionable继续保留“不跳过过场动画或对话”。
/npctalk 打开设置；/npctalk on或off同时开关两项；/npctalk delay 1.5调整间隔。
构建0.1.4、程序集ABI0.1.0.0、配置Version5。旧普通三项OR迁移为NpcEnabled，旧过场选择迁移为CutsceneEnabled，旧字段同步兼容，用户间隔保留。
NpcTalkAuto.dll、NpcTalkAuto.deps.json及TextAdvance.deps.json须配套，不另行登记独立版，不需要退出游戏。

原生接口只用于先关闭游戏自带自动播放，防止抢先推进；关闭动画按钮停插件点击，原生保持关闭，不恢复旧自动播放状态。接口来源和当前国服/API15静态核对范围见“原生字幕接口说明.txt”。无需安装SmartAutoAdvance，没有新增运行时依赖。
编译零警告零错误；完整检查{test_summary}；配置迁移{migration_tests}。
最新游戏内加载和实际定时交互仍待重载确认。原版备份另存本机，不混入便携包。
'''
(npc/'使用说明.txt').write_text(manual)

hosted=read(npc/'hosted-installation.json')
hosted.update(extension_version='0.1.4',companion_sha256=expected,config_schema=5,
    unified_automation_toggle=False,independent_context_buttons=True,
    panel_visible_in_cutscenes_fixed=True,interval_seconds=0.4999999,
    native_cutscene_autoplay=False,timed_cutscene_pages=True,native_interface_static_verified=True,
    native_interface_runtime_verified=False,configuration_migration_tests=migration_tests,
    tests=test_summary,
    runtime_verified=False,validation=['0.1.4 build: 0 warnings / 0 errors',
        'native toggle unique-match/current CN executable and API15 static checks',
        f'configuration migration: {migration_tests}',
        test_summary])
hosted.pop('independent_feature_switches',None)
write(npc/'hosted-installation.json',hosted)
verification=read(npc/'verification.json')
verification.update(build_version='0.1.4',config_schema=5,unified_automation_toggle=False,
    independent_context_buttons=True,native_cutscene_autoplay=False,timed_cutscene_pages=True,
    native_interface_static_verified=True,native_interface_runtime_verified=False,
    configuration_migration_tests=migration_tests,
    scheduler_tests=test_summary,
    ui_tests='current buttons/timed cutscene pages await in-game verification',runtime_verified=False,
    actual_confirmation_verified=False,
    files_sha256={p.name:sha(p) for p in sorted((npc/'plugin').iterdir()) if p.is_file()})
verification.pop('independent_feature_switches',None)
write(npc/'verification.json',verification)
manifest_path=bundle/'插件版本与安装清单.json';manifest=read(manifest_path)
manifest['local_extension'].update(companion_version='0.1.4',companion_sha256=expected,config_schema=5)
settings=manifest['final_settings']['NpcTalkAuto']
settings.update(unified_automation_toggle=False,independent_context_buttons=True,
    npc_enabled=True,cutscene_enabled=True,panel_visible_in_cutscenes_fixed=True,
    legacy_toggle_migration='v<5: ordinary three flags OR -> NpcEnabled; cutscene choice -> CutsceneEnabled',
    panel_contents=['ordinary dialogue button','cutscene button','interval seconds','short status'],
    native_cutscene_autoplay=False,cutscene_dialogue_native_autoplay=False,
    timed_cutscene_pages=True,cutscene_text_speed='shared interval, timed Talk click',
    interval_affects=['ordinary text pages','cutscene text pages','choices','recognized confirmations'])
settings.pop('independent_feature_switches',None)
validation=manifest['validation']
validation.update(scheduler_tests=test_summary,
    configuration_migration_tests=migration_tests,
    reason='Latest context buttons and timed cutscene pages await in-game TextAdvance reload verification.',
    latest_npc_extension_0_1_4_runtime_verified=False,
    panel_update_validation='0 warnings / 0 errors; two context buttons await actual UI verification')
validation.pop('latest_npc_extension_0_1_3_runtime_verified',None)
manifest['native_cutscene_interface']={
    'source_repository':'https://github.com/anti-matt-er/ZQOLSmartAutoAdvance',
    'source_commit':'fd9f184ff385bb3c2659c96ab04c4cbda8b52165',
    'local_implementation':'sources/NpcTalkAuto/NativeCutsceneAutoPlay.cs',
    'explanation':'sources/NpcTalkAuto/原生字幕接口说明.txt',
    'target':'CN 2026.10.06 / Dalamud 15.0.3.8 API15',
    'native_toggle_signature_unique_in_current_text':True,
    'state_reader':'NumberArrayType.Talk=36; IntArray[2] bit0',
    'preserve_pause_bit':True,'obsolete_getter_not_used':True,
    'purpose':'disable native autoplay before timed Talk clicks; keep off on context button off',
    'restores_previous_native_autoplay':False,'native_call_during_dispose':False,
    'new_plugin_or_runtime_dependency':False,'live_timed_playback_verified':False}
write(manifest_path,manifest)

readme_path=bundle/'先读我.txt';readme=readme_path.read_text().replace('NPC对话扩展0.1.3','NPC对话扩展0.1.4')
start=readme.index('对话功能\n');end=readme.index('\n命令\n',start)
section='''对话功能
面板为“普通对话：开/关”“剧情动画：开/关”两个按钮、共享等待秒数及简短状态，动画中固定显示。
普通按钮控制普通翻页、普通选项第一项和特定等待同伴确认；动画按钮控制动画正文定时下一句、过场选项第一项和过场特定确认。
普通和动画正文均按共享秒数推进；选项及确认也使用同一间隔。动画计时前先关游戏原生自动播放，防止抢先推进；动画按钮关闭只停插件点击，原生保持关闭。
等待同伴只识别“要等同伴们回来吗？”完整文案，不通用确认任意是／否框。
构建0.1.4、程序集ABI0.1.0.0、配置Version5；旧普通三项OR迁移为NpcEnabled，旧过场选择迁移为CutsceneEnabled，旧字段同步兼容。
新机模板两项默认开、间隔1秒；升级保留用户间隔，两个按钮独立控制各自上下文。
NpcTalkAuto.dll是TextAdvance同目录依赖，不另登记；主DLL、deps.json及companion必须配套。
原生Toggle仅用于避免原生自动播放抢跑，参考SmartAutoAdvance并对当前国服/API15静态核对，详见sources/NpcTalkAuto/原生字幕接口说明.txt。无需安装其它插件或增加依赖。
'''
readme=readme[:start]+section+readme[end:]
old='扩展0.1.3编译零警告零错误；确认/Core逻辑未变，0.1.2已有28/28保护测试通过。本次未新增或重复低影响UI测试；既有挂接生命周期夹具此前通过。'
new=f'扩展0.1.4编译零警告零错误；原生接口已对当前CN/API15静态核对，{test_summary}，含配置迁移{migration_tests}；既有宿主生命周期检查此前通过。'
assert old in readme;readme=readme.replace(old,new)
readme=readme.replace('最新0.1.3精简面板和总开关、等待同伴实际动作、RSR中文界面及跨机器组合效果',
    '最新0.1.4双按钮和定时动画正文、等待同伴实际动作、RSR中文界面及跨机器组合效果')
readme_path.write_text(readme)
prompt_path=bundle/'给其他Codex的安装提示词.txt';paras=prompt_path.read_text().split('\n\n')
for i,p in enumerate(paras):
    if p.startswith('需要保持的交互设置：'):
        paras[i]='需要保持的交互设置：面板仅保留“普通对话：开/关”“剧情动画：开/关”两个真按钮、间隔和简短状态，动画中固定显示。普通按钮控制普通翻页、普通选项第一项和特定等待同伴确认；动画按钮控制动画正文定时下一句、过场选项第一项和过场特定确认。普通和动画正文均按共享秒数点击下一句，选项与确认也使用此间隔。动画计时前先关闭游戏原生自动播放，避免抢先推进；关闭动画按钮只停插件点击，原生保持关闭，不恢复旧true状态。新机默认1秒，可由/npctalk调整；升级保留用户间隔。Questionable保留“使用推荐设置自动配置TextAdvance”和“但不跳过过场动画或对话”。'
    if p.startswith('当前 NPC 对话扩展构建版本0.1.3'):
        paras[i]=f'当前 NPC 对话扩展构建0.1.4、配置Version5、程序集ABI0.1.0.0。新增NpcEnabled/CutsceneEnabled两个上下文开关：旧v4及更旧普通三项（翻页、普通选择、等待确认）OR迁移为NpcEnabled，旧过场选择迁移为CutsceneEnabled；旧字段同步兼容。ShowDuringCutscenes固定true。保留原IntervalSeconds，不恢复模板默认1秒。等待同伴仍只匹配完整提示“要等同伴们回来吗？”，不扩大任意是／否框。配套更新NpcTalkAuto.dll、NpcTalkAuto.deps.json及TextAdvance.deps.json，只需重载TextAdvance，不要求退出游戏。原生接口只用于先关原生自动播放以防定时点击抢跑，线索来自anti-matt-er/ZQOLSmartAutoAdvance，已对当前国服2026.10.06与API15做Toggle唯一签名/公开Talk数组静态核对；pauseMode2保留pause位，不用失效旧getter，不恢复旧原生自动播放状态，Dispose无native调用。请读sources/NpcTalkAuto/原生字幕接口说明.txt；无需安装SmartAutoAdvance，不新增插件或依赖，不分发克隆仓库或游戏文件。目标客户端/API变化时先重新核对，接口不可用时暂停动画控制。本次构建零警告零错误，完整检查{test_summary}，含配置迁移{migration_tests}；实际双按钮及定时动画正文仍待游戏内重载确认。'
prompt='\n\n'.join(paras)
assert '当前 NPC 对话扩展构建版本0.1.3' not in prompt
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
extras=[(npc/'使用说明.txt','使用说明.txt'),
        (npc/'普通与动画分开控制更新说明_0.1.4.txt','0.1.4更新说明.txt'),
        (npc/'原生字幕接口说明.txt','原生字幕接口说明.txt')]
makezip(npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
    [(live/n,prefix+n) for n in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']]+extras)
makezip(npc/'NpcTalkAuto-普通动画分开控制更新_0.1.4.zip',
    [(live/n,prefix+n) for n in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json']]
    +[(npc/'普通与动画分开控制更新说明_0.1.4.txt','更新说明.txt'),
      (npc/'原生字幕接口说明.txt','原生字幕接口说明.txt')])
files=sorted(p for p in bundle.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
assert not any(p.is_symlink() or {'bin','obj'}&set(p.relative_to(bundle).parts) for p in files)
assert not any('SmartAutoAdvance' in p.relative_to(bundle).parts for p in files)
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
    npc_extension_build='0.1.4',npc_config_schema=5,companion_sha256=expected,
    unified_automation_toggle=False,independent_context_buttons=True,
    panel_visible_in_cutscenes_fixed=True,native_cutscene_autoplay=False,timed_cutscene_pages=True,
    native_interface_static_verified=True,native_interface_runtime_verified=False,
    scheduler_tests=test_summary,
    configuration_migration_tests=migration_tests,
    panel_update_validation='0 warnings / 0 errors; two buttons/timed cutscene pages await in-game verification',
    sha256sums_entries=len(files),sha256sums_sha256=sha(bundle/'SHA256SUMS.txt'),
    latest_npc_extension_runtime_verified=False,zip_crc_passed=True,all_zip_files_match_sha256=True)
write(out/'整合包校验记录_20261031.json',record)
print(json.dumps({'archive':str(archive),'sha256':sha(archive),'bytes':archive.stat().st_size,
    'files':len(allfiles),'sha256sums_entries':len(files),'companion_sha256':expected,
    'configuration_migration_tests':migration_tests,
    'all_other_plugin_files_preserved':True,'zip_crc_and_entry_hashes_passed':True},ensure_ascii=False,indent=2))
