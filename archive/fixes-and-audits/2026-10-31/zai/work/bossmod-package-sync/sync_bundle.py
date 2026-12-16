from pathlib import Path
import json,hashlib,shutil,zipfile
from datetime import datetime
from zoneinfo import ZoneInfo
base=Path.cwd();out=base/'outputs';pkg=out/'FF14卫月插件整合包_20261031';archive=out/'FF14卫月插件整合包_20261031.zip'
fix=out/'BossMod移动越界修复_20261102';scratch=base/'work/bossmod-package-sync';backup=scratch/'before-bundle-sync';backup.mkdir(exist_ok=False)
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
old_hash='eba43854a718ec5dba0d994eb4a1fdadffe1ae601f73a8d9b2c1045113ccaa90';new_hash='4819776d21a2087d5ccbe338cb384e5297686bcd66b61cbb5e8bf5a08012e8de'
rel='payload/plugins/BossMod/7.5.7.5/BossMod.Autorotation.dll';payload=pkg/rel
before={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
assert before[rel]==old_hash
assert sha(fix/'plugin/BossMod.Autorotation.dll')==new_hash
assert sha(scratch/'reproduced/BossMod.Autorotation.dll')==new_hash
shutil.copy2(archive,backup/archive.name)
for p in [out/'整合包校验记录_20261031.json',out/'给其他Codex的卫月安装提示词_20261031.txt']:
 shutil.copy2(p,backup/p.name)
(backup/'package-file-hashes.json').write_text(json.dumps(before,ensure_ascii=False,indent=2)+'\n')

rollback=pkg/'rollback/BossMod-original/7.5.7.5/BossMod.Autorotation.dll';rollback.parent.mkdir(parents=True,exist_ok=True)
shutil.copy2(payload,rollback);assert sha(rollback)==old_hash
shutil.copy2(fix/'plugin/BossMod.Autorotation.dll',payload)
source_dest=pkg/'sources/BossModMovementPatcher'
source_hashes=json.loads((scratch/'source-hashes.json').read_text())
for n,h in source_hashes.items():
 p=source_dest/n;p.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(fix/'Source'/n,p);assert sha(p)==h

guide='''BossMod 7.5.7.5 自动移动数组越界修复：复现与回退

本次仅修改 BossMod.Autorotation.dll 的 NormalMovement.Execute，修复角点脱困优化直接读取完整3×3邻域而未检查边界的问题。邻域、地图尺寸或数组长度不满足要求时跳过该优化，继续原有普通移动逻辑；内部有效网格行为保持。只改2162个方法中的1个，保留程序集版本、引用和嵌入调试符号，不增加依赖，不改变任何配置或其他插件。

原版Autorotation SHA256：eba43854a718ec5dba0d994eb4a1fdadffe1ae601f73a8d9b2c1045113ccaa90
修复版Autorotation SHA256：4819776d21a2087d5ccbe338cb384e5297686bcd66b61cbb5e8bf5a08012e8de
配套BossMod.dll SHA256：9e475cae562e80edb6982c9b54f8ab8c90e997a202226b156d5e5f08a9a13b97

在整合包根目录执行（需要.NET10及匹配的卫月Mono.Cecil.dll，先设置DALAMUD_HOME）：
dotnet run --project sources/BossModMovementPatcher/Patcher.csproj -c Release -- rollback/BossMod-original/7.5.7.5/BossMod.Autorotation.dll payload/plugins/BossMod/7.5.7.5/BossMod.dll /path/to/temporary-output/BossMod.Autorotation.dll
输出必须与两个输入文件分开。工具先验证原始哈希及方法形状，不兼容版本拒绝处理。已用交付源码重新生成，得到与安装版完全相同的修复DLL哈希。

测试已序列化DLL：
dotnet run --project sources/BossModMovementPatcher/Tests/Tests.csproj -c Release -- rollback/BossMod-original/7.5.7.5/BossMod.Autorotation.dll payload/plugins/BossMod/7.5.7.5/BossMod.dll payload/plugins/BossMod/7.5.7.5/BossMod.Autorotation.dll
离线17/17组回归通过，包含512种有效内部网格组合对比。测试运行真实IL片段，不是完整副本实测。

安装与回退：仅把修复DLL放回已安装的BossMod 7.5.7.5同目录，不单独登记Autorotation DLL。要回退则用rollback/BossMod-original/7.5.7.5/BossMod.Autorotation.dll还原同一文件，其他文件和配置不动。安装或回退后在卫月重载Boss Mod，无需退出游戏。

修复版实际加载及发生错误场景的自动移动仍需重载后验证；未声明游戏内异常已解决。此补丁不处理Pictomancy shader降级提示。源码、测试结果及patch-report.json均在本目录。
'''
(source_dest/'复现与回退说明.txt').write_text(guide)
(fix/'复现与回退说明.txt').write_text('''BossMod 自动移动越界修复（2026-11-02）

已安装的单DLL及本地目标见“安装与校验记录.json”。plugin/BossMod.Autorotation.dll为修复版，修复前原版在“修复前备份_20261102_164758”。Source目录包含可复现补丁器与测试；具体命令见Source/README.md。

只替换BossMod 7.5.7.5中的BossMod.Autorotation.dll，不单独登记它，不替换BossMod.dll或任何其他依赖，不修改预设或配置。卫月重载Boss Mod即可，无需退出游戏。回退时还原修复前单DLL后重载。

只修改NormalMovement.Execute的3×3网格邻域边界检查，邻域无效时继续既有普通移动。离线17/17组回归和512种内部网格组合通过；交付源码重新生成的DLL与安装版SHA256一致。实际加载及原异常消失仍待游戏内验证，Pictomancy shader降级提示不在本次范围。

修复版SHA256：4819776d21a2087d5ccbe338cb384e5297686bcd66b61cbb5e8bf5a08012e8de
原版SHA256：eba43854a718ec5dba0d994eb4a1fdadffe1ae601f73a8d9b2c1045113ccaa90
''')

patch_info={
 'local_fix':'normal-movement-grid-neighborhood-bounds-20261102','base_plugin_version':'7.5.7.5',
 'assembly':rel,'original_sha256':old_hash,'patched_sha256':new_hash,
 'matching_main_dll_sha256':before['payload/plugins/BossMod/7.5.7.5/BossMod.dll'],
 'changed_methods':['BossMod.Autorotation.MiscAI.NormalMovement.Execute'],'changed_method_count':1,'method_fingerprints_checked':2162,
 'behavior':'Guard only optional 3x3 trapped-pixel optimization; invalid neighborhood continues ordinary movement',
 'preserves_ordinary_movement':True,'configuration_changed':False,'assembly_version_changed':False,'assembly_references_preserved':True,'embedded_pdb_preserved':True,'new_dependencies':False,
 'offline_regression':'17/17 groups against serialized artifact; 512 exhaustive interior patterns',
 'delivered_source_reproduces_patched_hash':True,'source':'sources/BossModMovementPatcher',
 'rollback':'rollback/BossMod-original/7.5.7.5/BossMod.Autorotation.dll',
 'reload_required':'Boss Mod only; no game exit','runtime_reload_verified':False,'in_game_error_resolved':False
}
manifest_path=pkg/'插件版本与安装清单.json';manifest=json.loads(manifest_path.read_text())
boss=next(x for x in manifest['plugins'] if x['internal_name']=='BossMod')
boss['distribution_origin']='updated CN maintenance package with one-method local NormalMovement grid-boundary guard in BossMod.Autorotation.dll'
boss['main_dll_sha256']=before['payload/plugins/BossMod/7.5.7.5/BossMod.dll']
boss['local_patch']='normal-movement-grid-neighborhood-bounds-20261102'
boss['local_patch_assembly']=rel
boss['local_patch_assembly_sha256']=new_hash
manifest['bossmod_movement_fix']=patch_info
manifest['validation']['bossmod_movement_fix_offline']=patch_info['offline_regression']
manifest['validation']['bossmod_movement_fix_source_reproduction']=True
manifest['validation']['bossmod_movement_fix_runtime_loaded']=False
manifest['validation']['bossmod_movement_fix_actual_error_resolved']=False
manifest_path.write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
readme=pkg/'先读我.txt';s=readme.read_text()
s=s.replace('源码在sources，原始TextAdvance和RSR单DLL在rollback。若宿主升级，应重新核对挂接和接口。','源码在sources，原始TextAdvance、RSR单DLL和BossMod.Autorotation单DLL在rollback。若宿主升级，应重新核对挂接和接口。')
s += '\nBossMod自动移动越界修复（2026-11-02）\nBossMod 7.5.7.5中的BossMod.Autorotation.dll增加3×3网格邻域边界检查；邻域无效时跳过角点脱困优化，继续原有普通移动。只修改NormalMovement.Execute这1个方法，其他DLL、配置和预设保持。已通过17/17组真实IL片段回归及512种内部网格组合对比，交付源码可重现相同修复哈希。源码与回退说明见sources/BossModMovementPatcher，原版单DLL在rollback/BossMod-original/7.5.7.5。安装后只需重载Boss Mod；实际加载及原异常消失仍待游戏内验证，不处理Pictomancy shader降级提示。\n'
readme.write_text(s)
prompt=pkg/'给其他Codex的安装提示词.txt';s=prompt.read_text()
s += '\nBossMod移动修复说明（2026-11-02）：必须保留payload/plugins/BossMod/7.5.7.5/BossMod.Autorotation.dll中的局部边界修复（SHA256 4819776d21a2087d5ccbe338cb384e5297686bcd66b61cbb5e8bf5a08012e8de）。只保护NormalMovement.Execute的完整3×3网格邻域访问，无效邻域时继续既有普通移动；不要禁用自动移动、改变预设或强制改配置。BossMod主DLL及其他依赖保持原版配套，不单独登记Autorotation DLL。补丁源码、17/17组回归及512种内部组合测试在sources/BossModMovementPatcher，原版单DLL回退在rollback/BossMod-original/7.5.7.5。已用交付源码复现安装哈希，2162个方法中仅1个改变；程序集版本、引用和嵌入PDB保留。仅针对这对已知CN程序集，升级后先重新核对，禁止把补丁硬套到不匹配版本。文件安装后在卫月重载Boss Mod，无需退出游戏；实际加载及副本异常是否消失仍待验证，不能把离线回归称为实战成功。Pictomancy shader降级不属本补丁范围。\n'
prompt.write_text(s);shutil.copyfile(prompt,out/'给其他Codex的卫月安装提示词_20261031.txt')

expected_changed={rel,'先读我.txt','给其他Codex的安装提示词.txt','插件版本与安装清单.json','SHA256SUMS.txt'}
expected_added={p.relative_to(pkg).as_posix() for p in source_dest.rglob('*') if p.is_file()}|{rollback.relative_to(pkg).as_posix()}
after={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
assert set(before)-set(after)==set()
assert set(after)-set(before)==expected_added
assert {n for n in before if before[n]!=after[n]}==expected_changed-{'SHA256SUMS.txt'}
assert all(before[n]==after[n] for n in before if n.startswith(('payload/configs/','payload/data/','sources/','rollback/')))
assert all(before[n]==after[n] for n in before if n.startswith('payload/plugins/') and n!=rel)
assert not any(part in {'bin','obj','patched'} for p in source_dest.rglob('*') for part in p.relative_to(source_dest).parts)

files=sorted(p for p in pkg.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
(pkg/'SHA256SUMS.txt').write_text(''.join(f'{sha(p)}  {p.relative_to(pkg).as_posix()}\n' for p in files))
with zipfile.ZipFile(archive.with_suffix('.zip.tmp'),'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
 for p in sorted(p for p in pkg.rglob('*') if p.is_file()):z.write(p,p.relative_to(pkg.parent).as_posix())
archive.with_suffix('.zip.tmp').replace(archive)
with zipfile.ZipFile(archive) as z:
 assert z.testzip() is None
 archive_files={n for n in z.namelist() if not n.endswith('/')}
 assert len(archive_files)==len(after)
 for p in pkg.rglob('*'):
  if p.is_file():assert z.read(p.relative_to(pkg.parent).as_posix())==p.read_bytes()
 for line in (pkg/'SHA256SUMS.txt').read_text().splitlines():
  h,n=line.split('  ',1);assert sha(pkg/n)==h;assert hashlib.sha256(z.read(f'{pkg.name}/{n}')).hexdigest()==h
final={p.relative_to(pkg).as_posix():sha(p) for p in pkg.rglob('*') if p.is_file()}
assert {n for n in before if before[n]!=final[n]}==expected_changed
assert len(final)==len(before)+11==708
assert (out/'给其他Codex的卫月安装提示词_20261031.txt').read_bytes()==prompt.read_bytes()

verification_path=out/'整合包校验记录_20261031.json';verification=json.loads(verification_path.read_text())
verification.update(sha256=sha(archive),bytes=archive.stat().st_size,files=len(final),zip_crc_passed=True,all_zip_files_match_sha256=True,sha256sums_entries=len(files),sha256sums_sha256=sha(pkg/'SHA256SUMS.txt'))
verification['bossmod_movement_fix']=patch_info
verification['bossmod_movement_package_sync']={
 'modified_existing_files':sorted(expected_changed),'added_files':sorted(expected_added),
 'all_configs_unchanged':True,'all_other_plugin_files_unchanged':True,'all_existing_sources_unchanged':True,'all_existing_rollback_files_unchanged':True,
 'delivered_source_files_hash_verified':True,'archive_crc_verified':True,'all_archive_hashes_verified':True,
 'backup_archive_sha256':sha(backup/archive.name),'checked_at':datetime.now(ZoneInfo('Asia/Shanghai')).isoformat()
}
verification_path.write_text(json.dumps(verification,ensure_ascii=False,indent=2)+'\n')
report=verification['bossmod_movement_package_sync']|{'patch':patch_info,'archive_sha256':sha(archive),'archive_bytes':archive.stat().st_size,'archive_files':len(final),'sha256sums_entries':len(files)}
(fix/'整合包同步校验记录.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
(scratch/'package-sync-result.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(report,ensure_ascii=False,indent=2))
