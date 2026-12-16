from pathlib import Path
import hashlib,json,sys,shutil,datetime
root=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
live=Path('/Users/twiliminal/.xlcore_cn/devPlugins/Questionable/15.756.3.2402')
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
p=Path(sys.argv[1]);expected=sys.argv[2];newsha=sys.argv[3];summary=sys.argv[4]
target=live/'Questionable.dll'
assert sha(target)==expected and sha(p)==newsha and newsha!=expected
out=root/'outputs/Questionable字幕崩溃规避_20261102';out.mkdir(exist_ok=True)
stamp=datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=8))).strftime('%Y%m%d_%H%M%S')
backup=out/('修复前备份_'+stamp);backup.mkdir(exist_ok=False);shutil.copy2(target,backup/target.name)
others={f:sha(f) for f in live.glob('*.dll') if f!=target}
protected=[Path('/Users/twiliminal/.xlcore_cn/devPlugins/BossMod/7.5.7.5/BossMod.Autorotation.dll'),Path('/Users/twiliminal/.xlcore_cn/devPlugins/TextAdvance/3.3.0.1/NpcTalkAuto.dll')]
protected_hashes={f:sha(f) for f in protected}
temp=target.with_suffix('.dll.credits-safe.tmp');shutil.copy2(p,temp);temp.replace(target)
assert sha(target)==newsha and all(sha(f)==h for f,h in others.items()) and all(sha(f)==h for f,h in protected_hashes.items())
shutil.copy2(target,out/target.name)
record={'local_fix':'disable-forced-credits-close-20261102','scope':'Conservative mitigation for reproduced credits UI lifecycle crashes',
'plugin':'Questionable','version':'15.756.3.2402','target':str(target),'backup':str(backup/target.name),
'original_sha256':expected,'patched_sha256':newsha,
'disabled_only':['CreditScrollPostSetup forced callback -2','CreditPostSetup forced callback -2','CreditPlayerPostSetup forced Close(true)'],
'normal_quest_navigation_combat_dialogue_unchanged':True,'manual_credits_controls_preserved':True,
'configs_modified':False,'game_files_modified':False,'other_plugins_modified':False,
'evidence':{'native_fault':'C0000005 read 0x40 at ffxiv_dx11.exe+1137E52','fault_ui':'CreditStaff','reproduced_crash_times_local':['2026-11-02 22:10:02','2026-11-02 22:22:33'],'prior_event':'Questionable forced Credits closing before each crash','causal_proof':'UI ownership confirmed; exact plugin-to-null-global causality remains unproven'},
'offline_validation':summary,'runtime_load_verified':False,'crash_prevention_gameplay_verified':False,
'next_step':'Because this session has already crashed, restart normally once, let credits render and skip using game controls if desired; observe whether the same crash recurs.'}
(out/'安装与校验记录.json').write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(record,ensure_ascii=False,indent=2))
