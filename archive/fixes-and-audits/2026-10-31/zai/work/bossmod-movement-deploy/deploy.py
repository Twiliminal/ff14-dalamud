from pathlib import Path
import sys,json,hashlib,datetime,shutil
root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/BossMod/7.5.7.5')
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
patched=Path(sys.argv[1]);expected_original=sys.argv[2];expected_patched=sys.argv[3];test_summary=sys.argv[4]
target=live/'BossMod.Autorotation.dll'
assert sha(target)==expected_original, 'Installed assembly changed: audit again'
assert sha(patched)==expected_patched and expected_patched!=expected_original
out=root/'outputs/BossMod移动越界修复_20261102'
out.mkdir(exist_ok=True)
stamp=datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=8))).strftime('%Y%m%d_%H%M%S')
backup=out/('修复前备份_'+stamp);backup.mkdir(exist_ok=False)
shutil.copy2(target,backup/target.name)
all_dlls={p.name:sha(p) for p in live.glob('*.dll')}
temp=target.with_suffix('.dll.movement-guard.tmp');shutil.copy2(patched,temp);temp.replace(target)
assert sha(target)==expected_patched
assert all(sha(live/name)==digest for name,digest in all_dlls.items() if name!=target.name)
shutil.copy2(target,out/target.name)
record={'local_fix':'normal-movement-grid-neighborhood-bounds-20261102',
'plugin':'BossMod','plugin_version':'7.5.7.5','target':str(target),'backup':str(backup/target.name),
'original_sha256':expected_original,'patched_sha256':expected_patched,
'change':'Skip only the optional trapped-pixel shortcut unless its whole 3x3 neighborhood fits the current map and pixel buffer; continue existing normal movement fallback.',
'other_plugin_dlls_preserved':True,'plugin_configs_modified':False,
'new_dependencies':False,'assembly_version_changed':False,'game_exit_required':False,
'offline_validation':test_summary,'runtime_reload_verified':False,'in_game_error_resolved':False,
'next_step':'Reload Boss Mod in game and retest the affected dungeon movement.'}
(out/'安装与校验记录.json').write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(record,ensure_ascii=False,indent=2))
