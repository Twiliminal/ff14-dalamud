from pathlib import Path
import json,hashlib,datetime,shutil
root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
p=Path('/Users/twiliminal/.xlcore_cn/pluginConfigs/TextAdvance/DefaultConfig.json')
stamp=datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=8))).strftime('%Y%m%d_%H%M%S')
out=root/'outputs/NpcTalkAuto'/('原有跳过恢复前备份_'+stamp)
out.mkdir(parents=True,exist_ok=False)
original=p.read_bytes()
shutil.copy2(p,out/p.name)
before=json.loads(original.decode('utf-8-sig'));after=json.loads(json.dumps(before))
fields=['EnableTalkSkip','EnableCutsceneEsc','EnableCutsceneSkipConfirm']
for key in fields: after['MainConfig'][key]=True
check=json.loads(json.dumps(after))
for key in fields: check['MainConfig'][key]=before['MainConfig'][key]
assert check==before
assert p.read_bytes()==original, 'Config changed during repair; retry with fresh state'
tmp=p.with_suffix('.json.skip-restore.tmp')
tmp.write_text(json.dumps(after,ensure_ascii=False,indent=2)+'\n',encoding='utf-8-sig')
tmp.replace(p)
assert json.loads(p.read_text(encoding='utf-8-sig'))==after
qst=Path('/Users/twiliminal/.xlcore_cn/pluginConfigs/Questionable.json')
npc=Path('/Users/twiliminal/.xlcore_cn/pluginConfigs/NpcTalkAuto.json')
record={'timestamp':stamp,'change':'restore original TextAdvance automatic dialogue/cutscene skip capabilities',
'config_path':str(p),'backup':str(out/p.name),
'changed_fields':{k:{'before':before['MainConfig'][k],'after':after['MainConfig'][k]} for k in fields},
'all_other_textadvance_settings_preserved':True,'questionable_config_modified':False,'npc_config_modified':False,
'questionable_saved_dont_skip_snapshot':json.loads(qst.read_text(encoding='utf-8-sig'))['General']['DontSkipCutscenes'],
'npc_interval_snapshot':json.loads(npc.read_text(encoding='utf-8-sig'))['IntervalSeconds'],
'plugin_binaries_modified':False,'game_exit_required':False,'runtime_reload_verified':False,
'actual_animation_skip_verified':False,
'next_step':'Uncheck Questionable DontSkipCutscenes in game, reload TextAdvance, run Questionable and test skippable cutscene',
'external_control_refresh':'TextAdvance reload clears old Requester/ExternalConfig; running QST reacquires using current in-memory preference',
'config_sha256':hashlib.sha256(p.read_bytes()).hexdigest()}
record_path=root/'outputs/NpcTalkAuto/原有自动跳过恢复记录_20261101.json'
record_path.write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(record,ensure_ascii=False,indent=2))
