from pathlib import Path
import json,hashlib,shutil,zipfile,datetime
root=Path.cwd();out=root/'outputs';pkg=out/'FF14卫月插件整合包_20261031';archive=out/(pkg.name+'.zip')
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/Questionable/15.756.3.2402');fix=out/'Questionable字幕崩溃规避_20261102'
scratch=root/'work/credits-package-sync';backup=scratch/'before-bundle-sync';backup.mkdir(exist_ok=False)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def write(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
before={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
rel='payload/plugins/Questionable/15.756.3.2402';original='3a9de82e2a0e85966fbd84c73d2e2d4c7993314c31fde6ee07088620738238bf'
assert before[rel+'/Questionable.dll']==original
assert sha(live/'Questionable.dll')=='74ae8a9fa45a007944304f15e106c155b6efc6e5f19069c49c75512e0de94b7c'
assert sha(live/'QuestionableCreditsGuard.dll')=='6a94a111dd37325f013f974ecac115086ba098d3c2b3ca9b3ffecc7662375efd'
shutil.copy2(archive,backup/archive.name)
for name in ['整合包校验记录_20261031.json','给其他Codex的卫月安装提示词_20261031.txt']:shutil.copy2(out/name,backup/name)
write(backup/'package-file-hashes.json',before)
rollback=pkg/'rollback/Questionable-original/15.756.3.2402/Questionable.dll';rollback.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(pkg/rel/'Questionable.dll',rollback)
assert sha(rollback)==original
for name in ['Questionable.dll','QuestionableCreditsGuard.dll','QuestionableCreditsGuard.deps.json']:
 shutil.copy2(live/name,pkg/rel/name)
 dest=fix/'plugin'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(live/name,dest)
assert not (pkg/rel/'Questionable.deps.json').exists()
source_inventory={}
for source_name in ['QuestionableCreditsGuard','QuestionableCreditsHostPatcher']:
 source=root/'work'/source_name
 for p in source.rglob('*'):
  if not p.is_file() or {'bin','obj','patched'}&set(p.relative_to(source).parts):continue
  if p.suffix not in {'.cs','.csproj','.json','.md','.txt'}:continue
  r=p.relative_to(source);dest=pkg/'sources'/source_name/r;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,dest)
  local=fix/'Source'/source_name/r;local.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,local)
  source_inventory[dest.relative_to(pkg).as_posix()]=sha(p)
proof=pkg/'sources/QuestionableCreditsGuard/native-ui-proof.json';shutil.copy2(root/'work/credits-native-owner/report.json',proof)
info={
 'local_fix':'credits-native-update-null-guard-20261102','host_version':'15.756.3.2402','guard_version':'0.1.0',
 'original_host_sha256':original,'patched_host_sha256':sha(live/'Questionable.dll'),'companion_sha256':sha(live/'QuestionableCreditsGuard.dll'),
 'host_changed_methods':'only constructor and async-disposal wrapper; 2 of 7152 methods',
 'original_automatic_credits_callbacks_preserved':True,'other_features_and_configs_preserved':True,
 'guard_scope':'Unique native CreditStaff loader identity, execution flag bit0, state 1/2, NULL credits data; only unsafe Update suppressed',
 'native_memory_writes_or_new_native_callbacks':False,'game_executable_modified':False,
 'host_dependency_model':'Original no-deps loose-DLL probing preserved','register_companion_separately':False,
 'diagnostics':'Global rate limit one warning per 15 seconds across multiple credits instances',
 'offline_tests':'24 groups / 644 assertions passed; native sentinel buffers unchanged; original callbacks and all other host methods compared',
 'runtime_guard_verified':False,'actual_credits_crash_prevention_verified':False,
 'unsupported_build':'Fingerprint mismatch logs failure and preserves original Questionable; do not claim guard active without startup log',
}
manifest_path=pkg/'插件版本与安装清单.json';manifest=read(manifest_path)
row=next(r for r in manifest['plugins'] if r['internal_name']=='Questionable')
row.update(local_patch=info['local_fix'],main_dll_sha256=info['patched_host_sha256'],companion_dll=rel+'/QuestionableCreditsGuard.dll',companion_sha256=info['companion_sha256'])
manifest['questionable_credits_guard']=info
manifest['validation']['questionable_credits_guard_runtime_verified']=False
manifest['validation']['questionable_credits_guard_tests']=info['offline_tests']
write(manifest_path,manifest)
section='''
Questionable 片尾字幕崩溃保护（2026-11-02，保留功能版）
原始自动跳字幕、普通剧情跳过、任务导航与战斗功能均保留。Questionable.dll只增加保护组件的构造挂载和异步释放包装，原三个字幕回调逐字节保持原版，不使用临时禁用回调的方案。
QuestionableCreditsGuard 0.1.0是同目录依赖，不单独登记为卫月插件。必须配套放入Questionable.dll、QuestionableCreditsGuard.dll、QuestionableCreditsGuard.deps.json；原宿主没有Questionable.deps.json，继续使用已核对的同目录DLL加载方式。
保护先核对当前国服EXE签名、区段、原生代码及资源名，按唯一CreditStaff类型识别，只在原生执行位开启、状态1/2且字幕数据指针为空时，借助公开PreUpdate.PreventOriginal保护这一帧。其他窗口、状态0/3/4、字幕滚动收尾和数据恢复后的Update保持原样；不写游戏原生内存，不修改游戏文件，不新增原生关闭调用，日志全局15秒限频。
24组644项离线断言通过，包含实际回调的原生哨兵缓冲区、双窗口限频、策略和异步卸载。游戏内实际启用和消除崩溃仍需确认：启动日志应出现QuestionableCreditsGuard 0.1.0 active，再测试片尾字幕。未知版本指纹不符会告警并保留原宿主行为，不能宣称保护生效。当前版本/API不同须重新审查，不可盲用原生地址。
游戏正常运行时重载Questionable即可；已停在致命崩溃窗口时，必须正常启动一次，不能靠重载恢复已经崩溃的进程。所有配置和其他插件不变。
原版单DLL回退位于rollback/Questionable-original/15.756.3.2402；保护源码、测试和宿主补丁器位于sources/QuestionableCreditsGuard及sources/QuestionableCreditsHostPatcher。不得将先前临时三个ret版本当原版备份，不要登记保护DLL。
'''
readme=pkg/'先读我.txt';readme.write_text(readme.read_text()+section)
prompt=pkg/'给其他Codex的安装提示词.txt';prompt.write_text(prompt.read_text()+section)
(out/'给其他Codex的卫月安装提示词_20261031.txt').write_text(prompt.read_text())
(fix/'复现与回退说明.txt').write_text('''Questionable 片尾字幕崩溃保护：保留功能版

本目录三个DLL/依赖文件与plugin目录均为最终保留功能版，安装状态见安装与校验记录.json。原版主DLL备份在修复前备份_20261102_223153。
只把plugin目录三个文件放到原Questionable 15.756.3.2402目录，仅登记Questionable.dll。不要覆盖任何配置，不改其他插件，不登记QuestionableCreditsGuard。
原始字幕自动跳过、普通剧情、导航、战斗保持；只保护已识别CreditStaff Update中的空数据危险路径。当前SDK/API15及国服EXE指纹必须兼容；保护active日志和实际字幕行为需要游戏内确认。
已在游戏中时重载Questionable；进程已经崩溃时正常启动一次。回退时先停用Questionable，还原原版Questionable.dll，移走新增Guard DLL与其deps后重新启用。
Source包含两个可编译项目、测试和说明；生成宿主必须使用原版3a9de82e...，不可拿临时三个ret版本作输入。24组644项断言通过，不代表所有未来版本或所有插件组合绝无崩溃。
''')
for r,h in source_inventory.items():assert sha(pkg/r)==h
allowed={rel+'/Questionable.dll','先读我.txt','给其他Codex的安装提示词.txt','插件版本与安装清单.json','SHA256SUMS.txt'}
after={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
changed={n for n in before if before[n]!=after[n]};assert changed==allowed-{'SHA256SUMS.txt'},changed
assert not(set(before)-set(after))
assert all(before[n]==after[n] for n in before if n.startswith(('payload/configs/','payload/data/','sources/','rollback/')))
assert all(before[n]==after[n] for n in before if n.startswith('payload/plugins/') and n!=rel+'/Questionable.dll')
assert not any(p.suffix in {'.dmp','.tspack'} or 'QuestionableCreditsPatcher' in p.parts for p in pkg.rglob('*'))
files=sorted(p for p in pkg.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
(pkg/'SHA256SUMS.txt').write_text(''.join(f'{sha(p)}  {p.relative_to(pkg).as_posix()}\n' for p in files))
all_files=sorted(p for p in pkg.rglob('*') if p.is_file());temp=archive.with_name(archive.name+'.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
 for p in all_files:z.write(p,p.relative_to(pkg.parent).as_posix())
with zipfile.ZipFile(temp) as z:
 assert z.testzip() is None
 assert len(z.namelist())==len(all_files)
 for p in all_files:assert hashlib.sha256(z.read(p.relative_to(pkg.parent).as_posix())).hexdigest()==sha(p)
 for line in (pkg/'SHA256SUMS.txt').read_text().splitlines():
  h,n=line.split('  ',1);assert sha(pkg/n)==h
archive_old=sha(backup/archive.name);temp.replace(archive)
final={p.relative_to(pkg).as_posix():sha(p) for p in all_files};assert {n for n in before if before[n]!=final[n]}==allowed
verification_path=out/'整合包校验记录_20261031.json';v=read(verification_path)
v.update(sha256=sha(archive),bytes=archive.stat().st_size,files=len(final),sha256sums_entries=len(files),sha256sums_sha256=sha(pkg/'SHA256SUMS.txt'),zip_crc_passed=True,all_zip_files_match_sha256=True)
v['questionable_credits_guard']=info
sync={'archive_sha256':sha(archive),'archive_bytes':archive.stat().st_size,'archive_files':len(final),'checksum_entries':len(files),'modified_existing_files':sorted(allowed),'added_files':sorted(set(final)-set(before)),'all_configs_unchanged':True,'all_other_plugins_unchanged':True,'bossmod_guard_and_npc_extension_preserved':True,'all_existing_sources_and_rollback_unchanged':True,'source_copy_hashes_verified':True,'zip_crc_and_all_entry_hashes_verified':True,'previous_archive_sha256':archive_old,'runtime_verified':False}
v['questionable_credits_package_sync']=sync;write(verification_path,v);write(fix/'整合包同步校验记录.json',sync);write(scratch/'result.json',sync)
print(json.dumps({k:sync[k] for k in ['archive_sha256','archive_bytes','archive_files','checksum_entries','all_configs_unchanged','all_other_plugins_unchanged','zip_crc_and_all_entry_hashes_verified','runtime_verified']},ensure_ascii=False,indent=2))
