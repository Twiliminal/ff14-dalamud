from pathlib import Path
import hashlib, json, shutil, zipfile

root = Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
outputs = root / 'outputs'
bundle = outputs / 'FF14卫月插件整合包_20261031'
npc = outputs / 'NpcTalkAuto'
live = Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1')
backup = root / 'work/yesno-audit/bundle-before-confirmation'
expected = 'c7d6e991946ad270d555b2ca09f77e73a043264e46a741f756cb55f0f125187f'

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p): return json.loads(p.read_text())
def write(p, data):
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n')
def preserve(p):
    if not p.exists(): return
    dest = backup / p.relative_to(outputs)
    if dest.exists(): return
    dest.parent.mkdir(parents=True, exist_ok=True)
    if p.is_dir(): shutil.copytree(p, dest)
    else: shutil.copy2(p, dest)

assert sha(live/'NpcTalkAuto.dll') == expected
assert sha(live/'TextAdvance.dll') == '969c6411ba6d9e9c8199caf909b0f9b1e6c83824faecbbc45314572d97de9ede'
for p in [bundle, npc/'Source', npc/'plugin', npc/'使用说明.txt', npc/'hosted-installation.json',
          npc/'verification.json', npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
          outputs/'FF14卫月插件整合包_20261031.zip', outputs/'整合包校验记录_20261031.json',
          outputs/'给其他Codex的卫月安装提示词_20261031.txt']:
    preserve(p)

source = root/'work/NpcTalkAuto'
for dest in [npc/'Source', bundle/'sources/NpcTalkAuto']:
    for p in source.rglob('*'):
        if p.is_file() and not {'bin', 'obj'} & set(p.relative_to(source).parts):
            target = dest/p.relative_to(source)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(p, target)

for name in ['NpcTalkAuto.dll', 'NpcTalkAuto.deps.json']:
    shutil.copy2(live/name, npc/'plugin'/name)
shutil.copy2(source/'bin/Release/NpcTalkAuto.json', npc/'plugin/NpcTalkAuto.json')
host_payload = bundle/'payload/plugins/TextAdvance/3.3.0.1'
for name in ['TextAdvance.dll', 'TextAdvance.deps.json', 'NpcTalkAuto.dll', 'NpcTalkAuto.deps.json']:
    shutil.copy2(live/name, host_payload/name)

template = bundle/'payload/configs/NpcTalkAuto.json'
config = read(template)
config.update(Version=3, ConfirmWaitForCompanions=True)
assert config['IntervalSeconds'] == 1
write(template, config)

note = '''等待同伴确认更新 0.1.2

已加入“等待同伴确认框自动点‘是’”独立开关，默认开启。
仅对完整提示“要等同伴们回来吗？”自动选择“是”，兼容显示空白和尾部中英文问号。
这不是任意“是／否”窗口的通用确认功能，购买、交易、删除、提交物品等确认框仍不自动确认。
沿用现有等待间隔；按钮未启用、窗口未就绪或正在编辑设置时不点击。新窗口重新计时，同一窗口不会连续重复发送。

只需在卫月重载 TextAdvance，然后输入 /npctalk 检查新开关；无需退出游戏或登记新 DLL。
NpcTalkAuto 构建版本0.1.2，程序集ABI保持0.1.0.0；必须配套更新 TextAdvance.deps.json。
旧 NpcTalkAuto.json 原样保留；重载会迁移到 Version3，新开关默认true，用户原有 IntervalSeconds 不变。
新电脑的去个人化模板默认1秒，可调0.1–60秒。不要用默认模板覆盖已有用户间隔。
Questionable继续保留“但不跳过过场动画或对话”，过场正文继续使用游戏原生自动播放。

编译零警告零错误；28/28计时、上下文、选项与确认保护测试通过。
文件已部署，最新0.1.2的游戏内加载、面板和实际确认动作仍需重载后验证。
'''
(npc/'等待同伴确认更新说明_0.1.2.txt').write_text(note)
manual = '''NPC 对话自动播放 — TextAdvance 本地扩展 0.1.2

直接接入已登记的 TextAdvance 3.3.0.1，不另行登记 NpcTalkAuto.dll，不需要退出游戏。
在卫月插件列表重载 TextAdvance（或停用后再启用），输入 /npctalk 打开设置。

同一面板里的功能
1. 普通 NPC 对话按间隔自动翻页。
2. 普通对话选项自动选择第一项，可独立关闭。
3. 过场对话选项自动选择第一项，可独立关闭。
4. “要等同伴们回来吗？”确认框自动点“是”，有独立开关，默认开启。
5. 剧情动画中保持显示本面板，可关闭。

新电脑默认等待1秒，可调0.1–60秒；升级时保留用户已有间隔。
过场对话正文不点击，继续使用游戏原生自动播放。
普通选择支持 SelectString、SelectIconString；过场另支持 CutSceneSelectString。
真实任务名列表交给 Questionable。接交任务、物品提交、商店及未识别的确认框不自动选择。
等待同伴功能仅匹配上述完整文案，容许空白及尾部中英文问号差异，不通用确认所有是／否框。

命令
/npctalk 打开设置
/npctalk delay 1.5 将间隔调成1.5秒
/npctalk on 开启全部自动功能
/npctalk off 关闭全部自动功能

Questionable保留“但不跳过过场动画或对话”。本扩展用独立 NpcTalkAuto.json，不覆盖 TextAdvance 配置。
更新包中的 NpcTalkAuto.dll、NpcTalkAuto.deps.json、TextAdvance.deps.json 必须配套；不要另行启用独立版。
构建0.1.2、程序集ABI0.1.0.0、配置Version3。新开关默认开启，旧配置的用户设置在加载时保留。

验证：编译零警告零错误，28/28测试通过；TextAdvance挂接构造、释放及两轮重载夹具此前通过。
最新0.1.2的游戏内加载及实际等待同伴确认动作待重载验证，不能把离线检查视为游戏内实测。
原版TextAdvance备份独立保留，路径见 hosted-installation.json，不混入跨电脑分发包。
'''
(npc/'使用说明.txt').write_text(manual)

hosted = read(npc/'hosted-installation.json')
hosted.update(extension_version='0.1.2', companion_sha256=expected, interval_seconds=0.4999999,
              interval_default_seconds=1, preserved_existing_interval=True, config_schema=3,
              confirm_wait_for_companions=True, confirmation_scope='exact screenshot prompt only',
              tests='28/28 passed', runtime_verified=False,
              validation=['build 0 warnings 0 errors', '28/28 timing, context, choice and confirmation tests',
                          'existing host constructor/dispose/reload-cycle fixture previously passed'])
write(npc/'hosted-installation.json', hosted)
write(npc/'verification.json', {
    'name':'NpcTalkAuto', 'build_version':'0.1.2', 'assembly_abi':'0.1.0.0', 'api':15,
    'install_mode':'TextAdvance companion', 'installed_files':str(live),
    'host_already_registered':True, 'registered_as_standalone':False,
    'config_schema':3, 'interval_default_seconds':1, 'preserve_existing_interval':True,
    'interval_range_seconds':[0.1,60], 'npc_dialogue':True, 'ordinary_first_choice':True,
    'cutscene_first_choice':True, 'confirm_wait_for_companions':True,
    'confirmation_prompt':'要等同伴们回来吗？', 'arbitrary_yesno_confirmation':False,
    'show_panel_during_cutscenes':True, 'build':'passed: 0 warnings, 0 errors',
    'scheduler_tests':'28/28 passed', 'runtime_verified':False,
    'actual_confirmation_verified':False,
    'files_sha256':{p.name:sha(p) for p in sorted((npc/'plugin').iterdir()) if p.is_file()}
})

manifest_path = bundle/'插件版本与安装清单.json'
manifest = read(manifest_path)
settings = manifest['final_settings']['NpcTalkAuto']
settings.update(wait_for_companions_confirmation=True, confirmation_prompt='要等同伴们回来吗？',
                confirmation_scope='exact_prompt_only', arbitrary_yes_no_confirmation=False)
manifest['local_extension'].update(companion_version='0.1.2', companion_sha256=expected, config_schema=3)
v = manifest['validation']
v.update(scheduler_tests='28/28 passed',
         reason='Latest wait-for-companions confirmation awaits in-game TextAdvance reload and interaction verification.',
         previous_npc_extension_0_1_1_runtime_loaded=True,
         latest_npc_extension_0_1_2_runtime_verified=False,
         latest_wait_for_companions_confirmation_verified=False)
v.pop('latest_npc_extension_0_1_1_runtime_verified',None)
write(manifest_path, manifest)

readme = '''FF14 卫月插件整合包 2026年10月31日

包含今天安装的10个主插件、接入TextAdvance的NPC对话扩展0.1.2、同目录依赖、去个人化配置模板、314份AutoDuty路线和Questionable公开离线任务数据。
这是国服 Dalamud API15 / .NET10 / 游戏2026.10.06环境快照；版本不同须先核对兼容性。

循环配置
主线和自动副本由RSR负责技能循环；BossMod提供移动和支持的单人任务功能。
RSR不在登录、倒计时或受攻击时自行启动，由Questionable/AutoDuty或手动命令管理。
BossMod7.5.7.5、RSR7.5.6.11及Svg/ExCSS依赖已包含；具体来源和版本见清单。

对话功能
普通NPC按间隔翻页，普通/过场对话选项分别自动选择第一项。
新增“等待同伴确认框自动点‘是’”：仅匹配“要等同伴们回来吗？”完整文案，默认开启，可独立关闭；不会通用确认任意是／否框。
过场正文继续用游戏原生自动播放，面板默认在剧情动画中保持显示。
新电脑模板默认1秒，可调0.1–60秒；升级时保留用户原有间隔。
NpcTalkAuto.dll是TextAdvance的同目录依赖，不另行登记；修改后的主DLL、deps.json及companion必须配套。
构建0.1.2、程序集ABI0.1.0.0、配置Version3。重载后旧配置自动迁移，新开关默认true。

命令
/qst、/qst start、/qst stop：主线窗口、开始、停止。
/ad：AutoDuty，模板为剧情辅助器模式；选副本后自行Run，不会登录后自动刷本。
/npctalk：对话设置；/npctalk delay 1.5调间隔；/npctalk off关闭自动对话操作。
/rotation Auto、/rotation Manual、/rotation Off、/rotation Settings：RSR自动选目标、当前目标、停止及设置。
Questionable保持“使用推荐设置自动配置TextAdvance”和“但不跳过过场动画或对话”。

RSR原生中文修复
本包已修复222项UiString原生翻译入口和中文判定依赖设置窗口的时机问题，仅改变2个界面相关方法。
没有修改战斗循环、技能判断、目标选择、用户配置、程序集引用或枚举值；部分配置和外部循环描述仍为英文，并非完整汉化。
修复DLL已在payload；原版单DLL在rollback/RotationSolver-original/7.5.6.11，补丁源码和回退说明在sources/RsrLocalizationPatcher。

给其他Codex安装
附带本ZIP和“给其他Codex的安装提示词.txt”。先读版本清单和SHA256SUMS，按目标系统/启动器/卫月目录合并安装。
payload/plugins为完整插件目录，payload/configs为去个人化模板，payload/data为公共数据。
只登记10个主DLL，不登记依赖DLL。保留原有无关插件与目标机UUID，不整份覆盖dalamudConfig.json。
已有同版本插件可在游戏内重载；不要逐个插件反复要求退出游戏。
源码在sources，原始TextAdvance和RSR单DLL在rollback。若宿主升级，应重新核对挂接和接口。

数据与验证范围
模板已清除来源角色CID、账号/角色映射、统计、多开和个人地址；未含凭据、完整根配置、任务完成日志或导航缓存。
本机回退备份不混入此便携包。新机Questionable仍需完成实际依赖检查。
扩展编译零警告零错误，28/28离线测试通过；既有挂接生命周期夹具通过。
此前插件加载和部分对话操作已确认；最新0.1.2等待同伴功能、RSR中文界面及跨机器组合效果仍按清单记录等待游戏内验证。
区分文件安装、成功加载、真实对话/寻路/战斗效果，不把静态检查称为实战通过。
'''
(bundle/'先读我.txt').write_text(readme)

prompt_path = bundle/'给其他Codex的安装提示词.txt'
prompt = prompt_path.read_text()
old = '当前 NPC 对话扩展构建版本为0.1.1，新增 SelectFirstNpcChoice=true，普通对话和过场选项可分别自动选第一项。旧配置升级时保留原有IntervalSeconds，不要恢复成模板默认1秒；程序集ABI仍0.1.0.0，继续使用已挂接的TextAdvance宿主。'
new = '当前 NPC 对话扩展构建版本为0.1.2、配置Version3；普通和过场选项可分别自动选第一项。新增 ConfirmWaitForCompanions=true，独立开关“等待同伴确认框自动点‘是’”，仅对完整提示“要等同伴们回来吗？”自动确认，兼容空白及尾部中英文问号；不要扩大为任意是／否窗口。未识别的确认、商店、物品提交和接交任务窗口仍不自动选择。旧配置升级保留原有IntervalSeconds和其它用户开关，不恢复成模板默认1秒；新字段缺失时默认true，加载时迁移Version3。程序集ABI仍0.1.0.0，继续使用已挂接的TextAdvance宿主，配套更新NpcTalkAuto.dll、NpcTalkAuto.deps.json和TextAdvance.deps.json。只需重载TextAdvance，不要求退出游戏。28/28离线测试通过；最新功能的游戏内加载及实际点击效果待核对日志和操作，不能宣称已实测。'
assert old in prompt
prompt = prompt.replace(old, new)
prompt_path.write_text(prompt)
(outputs/'给其他Codex的卫月安装提示词_20261031.txt').write_text(prompt)

cleanup_path = bundle/'配置清理记录.json'
cleanup = read(cleanup_path)
for entry in cleanup['files']:
    p=bundle/entry['path']
    assert p.exists(), entry['path']
    entry['sha256']=sha(p)
write(cleanup_path,cleanup)

def makezip(destination, pairs):
    temporary=destination.with_name(destination.name+'.tmp')
    with zipfile.ZipFile(temporary,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=6) as z:
        for p,arc in pairs: z.write(p,arc)
    with zipfile.ZipFile(temporary) as z:
        assert z.testzip() is None
        for p,arc in pairs: assert hashlib.sha256(z.read(arc)).hexdigest()==sha(p),arc
    temporary.replace(destination)

addon_prefix='TextAdvance/3.3.0.1/'
makezip(npc/'TextAdvance-NpcTalkAuto-本地扩展.zip',
        [(live/n,addon_prefix+n) for n in ['TextAdvance.dll','TextAdvance.deps.json','NpcTalkAuto.dll','NpcTalkAuto.deps.json']]
        +[(npc/'使用说明.txt','使用说明.txt'),(npc/'等待同伴确认更新说明_0.1.2.txt','0.1.2更新说明.txt')])
makezip(npc/'NpcTalkAuto-等待同伴确认更新_0.1.2.zip',
        [(live/n,addon_prefix+n) for n in ['NpcTalkAuto.dll','NpcTalkAuto.deps.json','TextAdvance.deps.json']]
        +[(npc/'等待同伴确认更新说明_0.1.2.txt','更新说明.txt')])

files=sorted(p for p in bundle.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
assert not any(p.is_symlink() for p in files)
assert not any({'bin','obj'} & set(p.relative_to(bundle).parts) for p in files)
(bundle/'SHA256SUMS.txt').write_text(''.join(f'{sha(p)}  {p.relative_to(bundle).as_posix()}\n' for p in files))
allfiles=sorted(p for p in bundle.rglob('*') if p.is_file())
archive=outputs/'FF14卫月插件整合包_20261031.zip'
makezip(archive, [(p,(Path(bundle.name)/p.relative_to(bundle)).as_posix()) for p in allfiles])
record=read(outputs/'整合包校验记录_20261031.json')
record.update(sha256=sha(archive),bytes=archive.stat().st_size,files=len(allfiles),
              npc_extension_build='0.1.2',scheduler_tests='28/28',
              sha256sums_entries=len(files),sha256sums_sha256=sha(bundle/'SHA256SUMS.txt'),
              companion_sha256=expected, npc_config_schema=3,
              wait_for_companions_confirmation=True,
              wait_for_companions_confirmation_scope='exact prompt only: 要等同伴们回来吗？',
              latest_npc_extension_runtime_verified=False,
              latest_wait_for_companions_runtime_verified=False,
              zip_crc_passed=True,all_zip_files_match_sha256=True)
write(outputs/'整合包校验记录_20261031.json',record)
print(json.dumps({'archive':str(archive),'sha256':sha(archive),'bytes':archive.stat().st_size,
                  'files':len(allfiles),'sha256sums_entries':len(files),'companion_sha256':expected,
                  'standalone_extension_zip_crc_and_hash':True,'full_zip_crc_and_hash':True},ensure_ascii=False,indent=2))
