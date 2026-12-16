from pathlib import Path
import json, hashlib, shutil, zipfile
from datetime import datetime
from zoneinfo import ZoneInfo

base=Path.cwd()
out=base/'outputs'
pkg=out/'FF14卫月插件整合包_20261031'
archive=out/'FF14卫月插件整合包_20261031.zip'
backup=base/'work/skip-config-repair/before-original-skip-restore'
backup.mkdir(exist_ok=False)
sha=lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
before={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
(backup/'package-file-hashes.json').write_text(json.dumps(before,ensure_ascii=False,indent=2)+'\n')
shutil.copy2(archive,backup/archive.name)
for p in [out/'给其他Codex的卫月安装提示词_20261031.txt',out/'整合包校验记录_20261031.json',out/'NpcTalkAuto/使用说明.txt',out/'NpcTalkAuto/hosted-installation.json',out/'NpcTalkAuto/verification.json']:
 shutil.copy2(p,backup/p.name)

config_path=pkg/'payload/configs/TextAdvance/DefaultConfig.json'
config=json.loads(config_path.read_text(encoding='utf-8-sig'))
keys=['EnableTalkSkip','EnableCutsceneEsc','EnableCutsceneSkipConfirm']
assert all(config['MainConfig'][k] is False for k in keys)
for k in keys: config['MainConfig'][k]=True
config_path.write_text(json.dumps(config,ensure_ascii=False,indent=2)+'\n')

policy='原有的自动跳过由Questionable“但不跳过过场动画或对话”控制，/npctalk两个按钮只控制本扩展定时点击。新机模板默认勾选以保留剧情；想恢复自动跳过时，取消该项，保持“使用推荐设置自动配置TextAdvance”开启，再重载TextAdvance并运行主线，让Questionable按当前选择重新取得外部控制。TextAdvance的对话跳过、动画ESC与跳过确认三项底层能力均保留为true；不要再次永久改成false。切换QST选项后，已建立的外部配置可能仍是旧快照，重载TextAdvance可刷新，无需退出游戏。'

readme=pkg/'先读我.txt'
s=readme.read_text()
s=s.replace('Questionable保持“使用推荐设置自动配置TextAdvance”和“但不跳过过场动画或对话”。',policy)
s=s.replace('此前插件加载和部分对话操作已确认；最新0.1.8补点实际效果、主线答案与确认动作、RSR中文界面及跨机器组合效果仍按清单记录等待游戏内验证。','此前插件加载和部分对话操作已确认；最新0.1.8补点实际效果、主线答案与确认动作、RSR中文界面及跨机器组合效果仍按清单记录等待游戏内验证。原有跳过配置已在本机和模板恢复；切换QST选项、重载后实际自动跳过仍待用户验证，本次未改DLL或源码。')
readme.write_text(s)

prompt=pkg/'给其他Codex的安装提示词.txt'
s=prompt.read_text()
s=s.replace('Questionable保持“使用推荐设置自动配置TextAdvance”和“但不跳过过场动画或对话”，以保留scripted答案。',policy+' 安装更新时保留目标用户的QST跳过偏好，不用新机默认值覆盖；勾选时使用现有scripted答案桥接，取消时由QST恢复原有快速推进和选项处理。')
s += '\n原有跳过恢复说明（2026-11-01）：本次仅恢复TextAdvance/DefaultConfig.json的MainConfig.EnableTalkSkip、EnableCutsceneEsc、EnableCutsceneSkipConfirm为true，未修改插件DLL、挂接器或源码。不要增加“/npctalk关闭就强制跳过”的新策略，也不要篡改QST脚本答案。包内Questionable.DontSkipCutscenes=true仅为新机观看剧情默认值。来源本机恢复后的重载及实际动画跳过尚未验证，不能把配置和打包检查当作游戏效果。\n'
prompt.write_text(s)
shutil.copyfile(prompt,out/'给其他Codex的卫月安装提示词_20261031.txt')

cleanup_path=pkg/'配置清理记录.json'
cleanup=json.loads(cleanup_path.read_text())
cleanup['cleanup']['TextAdvance/DefaultConfig.json']['reset']=[f'MainConfig.{k}=true' for k in keys]
cleanup['cleanup']['TextAdvance/DefaultConfig.json']['reason']='Preserve original TextAdvance skip capabilities; Questionable DontSkipCutscenes remains the user-controlled external override. Portable QST default is true; uncheck and reload TextAdvance to refresh an already established external snapshot. NpcTalkAuto buttons control timed clicks only.'
for entry in cleanup['files']:
 if entry['path']=='payload/configs/TextAdvance/DefaultConfig.json': entry['sha256']=sha(config_path)
cleanup_path.write_text(json.dumps(cleanup,ensure_ascii=False,indent=2)+'\n')

manifest_path=pkg/'插件版本与安装清单.json'
manifest=json.loads(manifest_path.read_text())
assert manifest['final_settings']['Questionable']['DontSkipCutscenes'] is True
manifest['final_settings']['TextAdvance']={
 'MainConfig':{k:True for k in keys},
 'original_skip_control':'Questionable General.DontSkipCutscenes user preference; keep ConfigureTextAdvance enabled',
 'portable_default':'DontSkipCutscenes=true for viewing cutscenes; preserve existing target preference',
 'refresh_existing_external_control':'uncheck DontSkipCutscenes in game, reload TextAdvance, run Questionable',
 'npc_buttons_control':'timed dialogue actions only, not the original Questionable skip preference'
}
manifest['validation']['original_skip_capabilities_restored_in_template']=True
manifest['validation']['original_skip_configuration_repair_changes_code']=False
manifest['validation']['original_skip_runtime_reload_verified']=False
manifest['validation']['original_animation_skip_verified']=False
manifest['validation']['reason']='Latest bounded Talk retries await gameplay observation. Original TextAdvance skip capabilities were restored by three configuration flags only; refreshing QST external control and actual automatic cutscene skipping remain unverified.'
manifest_path.write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')

usage=out/'NpcTalkAuto/使用说明.txt'
s=usage.read_text().replace('Questionable继续保留“不跳过过场动画或对话”，以便提供scripted答案。',policy)
usage.write_text(s)

status={
 'changed_fields':{f'MainConfig.{k}':True for k in keys},
 'control':'Questionable original DontSkipCutscenes option; NpcTalkAuto toggles only control timed clicks',
 'portable_questionable_dont_skip_default':True,
 'existing_target_preference_preserved':True,
 'plugin_binaries_modified':False,
 'sources_modified':False,
 'runtime_reload_verified':False,
 'actual_animation_skip_verified':False,
 'game_exit_required':False,
 'next_step':'Uncheck QST DontSkipCutscenes, reload TextAdvance, run main quest and test skippable cutscene'
}
for n in ['hosted-installation.json','verification.json']:
 p=out/'NpcTalkAuto'/n
 d=json.loads(p.read_text())
 d['original_skip_configuration_repair']=status
 p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')

expected={'payload/configs/TextAdvance/DefaultConfig.json','先读我.txt','给其他Codex的安装提示词.txt','配置清理记录.json','插件版本与安装清单.json','SHA256SUMS.txt'}
after_no_sums={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
assert before.keys()==after_no_sums.keys()
changed={n for n,h in before.items() if after_no_sums[n]!=h}
assert changed==expected-{'SHA256SUMS.txt'}, changed
assert all(before[n]==after_no_sums[n] for n in before if n.startswith(('payload/plugins/','sources/','rollback/','payload/data/')))
qst=json.loads((pkg/'payload/configs/Questionable.json').read_text())
assert qst['General']['DontSkipCutscenes'] is True
assert before['payload/configs/NpcTalkAuto.json']==after_no_sums['payload/configs/NpcTalkAuto.json']

files=sorted(p for p in pkg.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
(pkg/'SHA256SUMS.txt').write_text(''.join(f'{sha(p)}  {p.relative_to(pkg).as_posix()}\n' for p in files))
with zipfile.ZipFile(archive.with_suffix('.zip.tmp'),'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
 for p in sorted(p for p in pkg.rglob('*') if p.is_file()): z.write(p,p.relative_to(pkg.parent).as_posix())
archive.with_suffix('.zip.tmp').replace(archive)
with zipfile.ZipFile(archive) as z:
 assert z.testzip() is None
 zip_files={n for n in z.namelist() if not n.endswith('/')}
 assert len(zip_files)==len(before)==697
 for p in pkg.rglob('*'):
  if p.is_file(): assert z.read(p.relative_to(pkg.parent).as_posix())==p.read_bytes()
 for line in (pkg/'SHA256SUMS.txt').read_text().splitlines():
  h,n=line.split('  ',1)
  assert sha(pkg/n)==h
  assert hashlib.sha256(z.read(f'{pkg.name}/{n}')).hexdigest()==h
final={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
changed={n for n,h in before.items() if final[n]!=h}
assert changed==expected, changed

verification_path=out/'整合包校验记录_20261031.json'
verification=json.loads(verification_path.read_text())
verification.update(sha256=sha(archive),bytes=archive.stat().st_size,files=len(final),zip_crc_passed=True,all_zip_files_match_sha256=True,sha256sums_entries=len(files),sha256sums_sha256=sha(pkg/'SHA256SUMS.txt'))
verification['original_skip_configuration_repair']=status|{
 'package_changed_files':sorted(changed),
 'all_plugin_binaries_unchanged':True,
 'all_sources_unchanged':True,
 'all_other_package_payloads_unchanged':True,
 'textadvance_template_sha256':sha(config_path),
 'checked_at':datetime.now(ZoneInfo('Asia/Shanghai')).isoformat()
}
verification_path.write_text(json.dumps(verification,ensure_ascii=False,indent=2)+'\n')
report=base/'work/skip-config-repair/package-sync-result.json'
report.write_text(json.dumps(verification['original_skip_configuration_repair']|{
 'archive_sha256':sha(archive),'archive_bytes':archive.stat().st_size,'archive_files':len(final),'sha256sums_entries':len(files),
 'backup_archive_sha256':sha(backup/archive.name)
},ensure_ascii=False,indent=2)+'\n')
print(report.read_text())
