import json,plistlib,subprocess,os,sys,time
from pathlib import Path
os.environ['OJD_RUN_REPOSITORY_CLI']='1'
bundle=Path('/Applications/RAZER驱动.app/Contents')
before=json.loads(Path('before.json').read_text())
ID=before['profile']['id']
cfg=Path.home()/'Library/Application Support/OpenJoystickDriver/Profiles'/(ID+'.plist')
appfile=bundle/'Resources/FF14QuickStop.ojdprofile.plist'
desired=plistlib.loads(appfile.read_bytes())
assert desired==plistlib.loads(Path('candidate.plist').read_bytes())
assert desired['bindings'][:2]==before['document']['bindings']
assert desired['id']==ID and desired['device']==before['document']['device']
def cmd(*a,lines=False):
    data=subprocess.check_output([str(bundle/'Helpers/ojd'),'--json','--no-input','--no-color','--timeout','4',*map(str,a)],timeout=8)
    return [json.loads(r) for r in data.splitlines()] if lines else json.loads(data)
def snapshot():
    stat=cmd('status')
    old=json.loads(Path('status-before.json').read_text())
    assert stat['service']==old['service'] and stat['controllers']==old['controllers']
    assert stat['virtualDevice']['published']==old['virtualDevice']['published']
    rep=cmd('profile','show',ID)
    return rep
def neutral():
    events=cmd('controller','watch','1532:02eb','--output','--duration','1',lines=True)
    assert events
    return all(r['input']['connection']['isConnected'] and r['input']['connection']['backend']=='RawUSB' and not r['input']['pressed'] and abs(r['input']['rightStick']['x'])<1600 and abs(r['input']['rightStick']['y'])<1600 and r['output']['leftStickX']==0 and r['output']['leftStickY']==0 for r in events)
assert cmd('profile','validate',appfile)['valid'] is True
assert snapshot()==before and plistlib.loads(cfg.read_bytes())==before['document']
for i in range(25):
    if neutral():break
else:raise SystemExit('摇杆使用中，暂缓应用')
assert plistlib.loads(cfg.read_bytes())==before['document']
print('Stick neutral; updating active profile in place.',flush=True)
try:
    response=cmd('profile','import',appfile)
    print('import',response.get('kind'),flush=True)
    time.sleep(.65)
    rep=snapshot()
    Path('after.json').write_text(json.dumps(rep,ensure_ascii=False,indent=2))
    assert rep['document']==desired and rep['profile']['active'] and rep['profile']['bindings']==3
    assert plistlib.loads(cfg.read_bytes())==desired
    subprocess.run(['./Check','--quick'],check=True)
except BaseException:
    if plistlib.loads(cfg.read_bytes())==desired and neutral():
        print('Reverting failed profile validation')
        cmd('profile','import',str(Path('original.plist').resolve()))
        assert snapshot()==before
    raise
print('Loaded and persisted; original session retained',flush=True)
