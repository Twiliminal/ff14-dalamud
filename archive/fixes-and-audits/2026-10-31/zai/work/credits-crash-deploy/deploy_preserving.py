from pathlib import Path
import hashlib,json,datetime,shutil
root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/Questionable/15.756.3.2402')
source=root/'work/QuestionableCreditsHostPatcher/patched'
report=json.loads((root/'work/QuestionableCreditsHostPatcher/patch-report.json').read_text())
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(live/'Questionable.dll')=='8fa07a7c030ca5207f3f1aa98c48025b002ff362d112798f0a74ddc516d663dd', 'Current QST changed since temporary mitigation'
assert sha(source/'Questionable.dll')==report['patched_host_sha256']=='74ae8a9fa45a007944304f15e106c155b6efc6e5f19069c49c75512e0de94b7c'
assert sha(source/'QuestionableCreditsGuard.dll')==report['companion_sha256']=='dcb936fbe781a38f6e64203cce7e41b6ae26e16fd65de22ab9fb416daa9e89a5'
assert not (live/'Questionable.deps.json').exists() and not (source/'Questionable.deps.json').exists()
assert report['original_credits_controller_bytecode_restored'] and len(report['changed_host_methods'])==2
stamp=datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=8))).strftime('%Y%m%d_%H%M%S')
interim=root/'work/credits-crash-deploy'/('temporary_mitigation_'+stamp);interim.mkdir()
shutil.copy2(live/'Questionable.dll',interim/'Questionable.dll')
other={p:sha(p) for p in live.glob('*.dll') if p.name not in ['Questionable.dll','QuestionableCreditsGuard.dll']}
protected=[Path('/Users/twiliminal/.xlcore_cn/devPlugins/BossMod/7.5.7.5/BossMod.Autorotation.dll'),Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1/NpcTalkAuto.dll')]
protected_hashes={p:sha(p) for p in protected}
# Install the sidecar first so a concurrent fresh plugin load always has its dependency.
for name in ['QuestionableCreditsGuard.dll','QuestionableCreditsGuard.deps.json','Questionable.dll']:
 target=live/name;tmp=target.with_name(target.name+'.credits-update.tmp');shutil.copy2(source/name,tmp);tmp.replace(target)
 assert sha(target)==sha(source/name)
assert all(sha(p)==h for p,h in other.items()) and all(sha(p)==h for p,h in protected_hashes.items())
out=root/'outputs/Questionable字幕崩溃规避_20261102';out.mkdir(exist_ok=True)
for name in ['Questionable.dll','QuestionableCreditsGuard.dll','QuestionableCreditsGuard.deps.json']:shutil.copy2(live/name,out/name)
record={'local_fix':'credits-native-update-null-guard-20261102','scope':'Preserve original functionality while preventing the identified native CreditStaff null-data updates',
'plugin':'Questionable','version':'15.756.3.2402','guard_version':'0.1.0','host_path':str(live/'Questionable.dll'),
'original_backup':str(out/'修复前备份_20261102_223153/Questionable.dll'),
'original_host_sha256':report['original_host_sha256'],'patched_host_sha256':report['patched_host_sha256'],'companion_sha256':report['companion_sha256'],
'installed_files':{n:sha(live/n) for n in ['Questionable.dll','QuestionableCreditsGuard.dll','QuestionableCreditsGuard.deps.json']},
'original_automatic_credits_callbacks_restored':True,'temporary_three_handler_disable_superseded':True,
'host_bootstrap_methods_changed':2,'other_7150_host_method_bodies_preserved':True,
'guard_conditions':['Unique native CreditStaff loader identity','Native execution flag bit0','State 1 or 2','Credits singleton data pointer is NULL'],
'guard_action':'Supported AddonArgs.PreventOriginal for only that unsafe native Update; no latch; resumes immediately when data/state safe',
'other_ui_updates_preserved':True,'credits_scroll_and_cleanup_preserved':True,'normal_quest_navigation_combat_dialogue_unchanged':True,
'native_memory_writes_or_game_callbacks_added':False,'game_files_modified':False,'configs_modified':False,'other_plugins_modified':False,
'new_dalamud_registration_required':False,'host_deps_model':'original no-deps loose-DLL resolver preserved',
'offline_validation':'23 groups / 392 assertions passed; independent native flow and DLL/source review; exact original credits handlers preserved; only 2 of 7152 host methods changed; zero warnings/errors',
'evidence_ui':'CreditStaff staff credits, twice repeated native READ 0x40 at ffxiv_dx11.exe+1137E52',
'runtime_guard_verified':False,'in_game_crash_prevention_verified':False,
'next_step':'If still at crash handler: Restart normally once. If game already relaunched: reload Questionable only. Verify active guard log, original automatic credits handling and absence of same native crash.'}
(out/'安装与校验记录.json').write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(record,ensure_ascii=False,indent=2))
